#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// What a manned Janitor's Station does for the outpost while you're away, settled when you come back.
    ///
    /// Dirt: Home &amp; Harbor dirties your outpost for the time you were away (pets and flooding grime the walls, machines get
    /// oil splatter) in its "entered outpost" hook, then rolls for vent infestations based on how dirty each room is in its
    /// "round started" hook. A station that was manned takes away half of that new dirt (<see cref="JanitorStation.AwayDirtReduction"/>),
    /// leaving the rest for the janitor to scrub while you're there. To tell new dirt from old, the walls are recorded as the
    /// outpost loads (before any hook runs); the dirt is reduced in our "round started" hook, which always runs after the DLC's
    /// "entered outpost" one. Hooks of different mods run in no fixed order, so the DLC's vent roll may already have happened
    /// on the dirtier walls: each vent it infested is then kept with the chance it would have had on the cleaner walls (pests
    /// only come out of an infested vent after a while, so nothing has spawned yet).
    ///
    /// Squeaky Clean: for every work shift a station was manned, a 15% chance (<see cref="JanitorStation.SqueakyCleanChance"/>)
    /// that the outpost earns the "Squeaky Clean" buff: +5 happiness for 8 shifts, shown by name in the happiness breakdown.
    /// The buff is a counter resource of the mod's own (Content/Economy/JanitorResources.xml) that counts down one per shift,
    /// plus a happiness setter that adds the bonus while it's above zero (<see cref="DlcBridge.EnsureSqueakyCleanSetter"/>).
    /// Rolled the same way on the server and every client (from the campaign seed, the outpost and the shift).
    /// </summary>
    internal static class OutpostUpkeep
    {
        //the DLC's numbers (OutpostBuilder.InfestVents)
        private const float MinDirtinessEmptyRoom = 0.2f;
        private const float MinDirtinessFurnishedRoom = 0.5f;
        private const float FurnishedRoomChanceMultiplier = 0.5f;
        private static readonly Identifier FurnitureTag = "furniture".ToIdentifier();

        /// <summary>The counter resource behind the Squeaky Clean buff: how many work shifts it has left.</summary>
        public static readonly Identifier SqueakyCleanResource = "janitorsqueakyclean".ToIdentifier();

        /// <summary>The outpost's walls as they were loaded, before the DLC added the dirt for the time you were away.</summary>
        private static Dictionary<Hull, GrimeHelper.WallSnapshot>? wallsOnLoad;
        /// <summary>The vents that were already infested when the outpost loaded (before the DLC's vent roll).</summary>
        private static HashSet<Item>? ventsInfestedOnLoad;

        /// <summary>The outpost waiting for its dirt to be reduced when the round starts, and how.</summary>
        private static Submarine? pendingOutpost;
        private static int pendingShifts;
        private static float pendingReduction;

        public static void Reset()
        {
            wallsOnLoad = null;
            ventsInfestedOnLoad = null;
            pendingOutpost = null;
        }

        /// <summary>
        /// Records the outpost's walls and infested vents as it loads (called by the stations, before any of the round's hooks run).
        /// Server or single player only, campaigns only, once per load.
        /// </summary>
        public static void RecordOutpostOnLoad()
        {
            if (wallsOnLoad != null || !JanitorUtils.HasAuthority || GameMain.GameSession?.Campaign == null) { return; }
            wallsOnLoad = new Dictionary<Hull, GrimeHelper.WallSnapshot>();
            foreach (Hull hull in Hull.HullList)
            {
                if (hull.Removed || hull.Submarine?.Info?.Type != SubmarineType.Outpost) { continue; }
                if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0) { continue; }
                wallsOnLoad[hull] = new GrimeHelper.WallSnapshot(hull);
            }
            ventsInfestedOnLoad = Item.ItemList
                .Where(i => !i.Removed && i.Submarine?.Info?.Type == SubmarineType.Outpost && VentHelper.GetVent(i) is ItemComponent vent && VentHelper.IsInfested(vent))
                .ToHashSet();
        }

        /// <summary>Arriving at an outpost (PluginCampaignOnEnterOutpost). Runs on the server and every client.</summary>
        public static void OnEnterOutpost(Location location, Submarine outpost)
        {
            pendingOutpost = null;
            var stations = GetStations(outpost);
            if (stations.Count == 0) { return; }

            RollSqueakyClean(location, stations);

            if (!JanitorUtils.HasAuthority) { return; }
            var working = stations
                .Where(s => s.AwayDirtReduction > 0.0f)
                .Select(s => (Station: s, Shifts: s.GetWorkedShifts()))
                .Where(t => t.Shifts != null)
                .ToList();
            if (working.Count == 0) { return; }
            pendingOutpost = outpost;
            pendingShifts = working.Max(t => t.Shifts!.Value.Last - t.Shifts!.Value.First + 1);
            pendingReduction = Math.Min(working.Max(t => t.Station.AwayDirtReduction), 1.0f);
        }

        /// <summary>The round has started (PluginRoundStarted): takes away part of the new dirt, and undoes infestations the cleaner rooms would have avoided.</summary>
        public static void OnRoundStarted()
        {
            Submarine? outpost = pendingOutpost;
            var walls = wallsOnLoad;
            var infestedBefore = ventsInfestedOnLoad;
            int shifts = pendingShifts;
            float reduction = pendingReduction;
            Reset();
            if (outpost == null || outpost.Removed || walls == null || !JanitorUtils.HasAuthority) { return; }

            var dirtBefore = new Dictionary<Hull, float>();
            int rooms = 0;
            foreach (var (hull, snapshot) in walls)
            {
                if (hull.Removed || !IsOutpostHull(hull, outpost)) { continue; }
                dirtBefore[hull] = GrimeHelper.GetDirtiness(hull);
                if (GrimeHelper.ReduceNewDirt(hull, snapshot, reduction)) { rooms++; }
            }

            //vents the DLC's roll infested already (if it ran before this): keep each with the chance it would have had now
            var furnished = GetFurnishedRooms(outpost);
            int cleared = 0;
            foreach (var (item, vent) in GetVents(outpost))
            {
                if (!VentHelper.IsInfested(vent) || (infestedBefore?.Contains(item) ?? false)) { continue; }
                Hull? hull = item.CurrentHull;
                if (hull == null || !dirtBefore.TryGetValue(hull, out float before)) { continue; }
                bool isFurnished = furnished.Contains(hull);
                float chanceBefore = InfestationChance(before, shifts, isFurnished);
                float chanceNow = InfestationChance(GrimeHelper.GetDirtiness(hull), shifts, isFurnished);
                if (chanceBefore <= 0.0f || chanceNow >= chanceBefore) { continue; }
                if (Rand.Range(0.0f, 1.0f, Rand.RandSync.Unsynced) < chanceNow / chanceBefore) { continue; }
                VentHelper.RemoveInfestation(vent);
                cleared++;
            }

            if (rooms > 0)
            {
                JanitorServices.Console.NewMessage(
                    $"[Outpost Janitor] Your janitor kept on top of things while you were away: {reduction:0%} of the new grime is gone ({rooms} room(s)).", Color.LightGreen);
            }
            if (cleared > 0)
            {
                JanitorServices.Console.NewMessage($"[Outpost Janitor] {cleared} vent(s) stayed clear thanks to the cleaner rooms.", Color.LightGreen);
            }
        }

        /// <summary>The DLC's chance of infesting a vent in a room this dirty, after this many shifts (OutpostBuilder.InfestVents).</summary>
        private static float InfestationChance(float dirtiness, int shifts, bool furnished)
        {
            if (dirtiness < (furnished ? MinDirtinessFurnishedRoom : MinDirtinessEmptyRoom)) { return 0.0f; }
            float chance = shifts / 5.0f * dirtiness;
            if (furnished) { chance *= FurnishedRoomChanceMultiplier; }
            return Math.Min(chance, 1.0f);
        }

        private static List<JanitorStation> GetStations(Submarine outpost)
            => JanitorStation.Instances
                .Where(s => !s.Item.Removed && s.Item.Submarine != null && (s.Item.Submarine == outpost || outpost.GetConnectedSubs().Contains(s.Item.Submarine)))
                .ToList();

        /// <summary>
        /// The outpost's own rooms: those of the outpost and any other outpost parts docked to it, but not docked submarines
        /// (yours was away with you, so the janitor had no way to clean it).
        /// </summary>
        private static bool IsOutpostHull(Hull hull, Submarine outpost)
            => hull.Submarine != null && (hull.Submarine == outpost || hull.Submarine.Info?.Type == SubmarineType.Outpost);

        private static IEnumerable<(Item Item, ItemComponent Vent)> GetVents(Submarine outpost)
        {
            foreach (Item item in outpost.GetItems(alsoFromConnectedSubs: true))
            {
                if (item.Removed || VentHelper.GetVent(item) is not ItemComponent vent) { continue; }
                yield return (item, vent);
            }
        }

        /// <summary>Rooms with a workstation or furniture (the DLC needs them dirtier before their vents can be infested).</summary>
        private static HashSet<Hull> GetFurnishedRooms(Submarine outpost)
        {
            var rooms = new HashSet<Hull>();
            foreach (Item item in outpost.GetItems(alsoFromConnectedSubs: true))
            {
                if (item.CurrentHull == null) { continue; }
                if (item.HasTag(FurnitureTag) || WorkstationHelper.IsWorkstation(item)) { rooms.Add(item.CurrentHull); }
            }
            return rooms;
        }

        /// <summary>
        /// For each work shift a station in the outpost was manned, a <see cref="JanitorStation.SqueakyCleanChance"/> chance that the
        /// outpost earns the Squeaky Clean buff. It doesn't stack: the latest success sets how many shifts it has left (counting
        /// the shifts that have passed since), and only if that's longer than what's left of the current one.
        /// </summary>
        private static void RollSqueakyClean(Location location, List<JanitorStation> stations)
        {
            if (GameMain.GameSession?.Campaign?.Map is not Map map) { return; }
            int now = map.WorldStepCount;
            int latestSuccess = -1, duration = 0;
            foreach (JanitorStation station in stations)
            {
                if (station.SqueakyCleanChance <= 0.0f || station.SqueakyCleanDuration <= 0) { continue; }
                var worked = station.GetWorkedShifts();
                if (worked == null) { continue; }
                var (first, last) = worked.Value;
                for (int shift = Math.Max(first, last - station.SqueakyCleanDuration + 1); shift <= last; shift++)
                {
                    if (Roll(map.Seed, location, shift) >= station.SqueakyCleanChance) { continue; }
                    if (shift > latestSuccess || (shift == latestSuccess && station.SqueakyCleanDuration > duration))
                    {
                        latestSuccess = shift;
                        duration = station.SqueakyCleanDuration;
                    }
                }
            }
            if (latestSuccess < 0) { return; }
            int remaining = duration - (now - latestSuccess);
            if (remaining <= 0) { return; }
            if (!DlcBridge.TryRaiseResourceTo(location, SqueakyCleanResource, remaining, out string? error))
            {
                JanitorServices.Console.AddWarning($"[Outpost Janitor] Couldn't give the outpost the Squeaky Clean buff: {error}.");
            }
        }

        /// <summary>A random number in [0, 1) that's the same on the server and every client for the same campaign, outpost and shift.</summary>
        private static double Roll(string? campaignSeed, Location location, int shift)
            => new Random(ToolBox.StringToInt($"{campaignSeed}:janitorsqueakyclean:{location.NameIdentifier}:{location.MapPosition.X:0},{location.MapPosition.Y:0}:{shift}")).NextDouble();
    }
}
