#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// What a manned Janitor's Station does for the outpost while you're away, settled when you come back.
    ///
    /// Cleaning: Home &amp; Harbor dirties your outpost for the time you were away (pets and flooding grime the walls, machines
    /// get oil splatter) as you arrive, then rolls for vent infestations based on how dirty each room is. A station that was
    /// manned cleans all of that up in between. The DLC does its part in two hooks (dirt on arriving at the outpost, vents when
    /// the round starts) and the order in which hooks of different mods run isn't fixed, so the outpost is cleaned in both of
    /// ours: whatever order they run in, the second clean comes after the DLC's dirt. If the DLC's vent roll happened to run
    /// before our second clean, any vent it infested in a room that's now too clean to be infested is cleared again (the
    /// pests only come out of an infested vent after a while, so nothing has spawned yet).
    ///
    /// Happiness: for every work shift a station was manned, a small chance (5%) that the dwellers are cheered up by the clean
    /// outpost (+2 happiness for a few shifts, in the outpost's resource history as the janitor's doing). Rolled the same way on
    /// the server and every client (from the campaign seed, the station and the shift), so everyone sees the same happiness.
    /// </summary>
    internal static class OutpostUpkeep
    {
        //the DLC's numbers (OutpostBuilder.InfestVents)
        private const float MinDirtinessEmptyRoom = 0.2f;
        private const float MinDirtinessFurnishedRoom = 0.5f;
        private static readonly Identifier FurnitureTag = "furniture".ToIdentifier();
        private static readonly Identifier HappinessResource = "happiness".ToIdentifier();
        private static readonly Identifier HappinessLogTag = "janitor.economylog.happiness".ToIdentifier();

        /// <summary>The outpost cleaned on arrival, waiting for its second clean when the round starts.</summary>
        private static Submarine? pendingOutpost;
        /// <summary>The vents that were already infested when we arrived (before the DLC's vent roll).</summary>
        private static HashSet<Item>? ventsInfestedOnArrival;

        public static void Reset()
        {
            pendingOutpost = null;
            ventsInfestedOnArrival = null;
        }

        /// <summary>Arriving at an outpost (PluginCampaignOnEnterOutpost). Runs on the server and every client.</summary>
        public static void OnEnterOutpost(Location location, Submarine outpost)
        {
            Reset();
            var stations = GetStations(outpost);
            if (stations.Count == 0) { return; }

            RollHappiness(location, stations);

            if (!JanitorUtils.HasAuthority) { return; }
            if (!stations.Any(s => s.CleansWhileAway && s.GetWorkedShifts() != null)) { return; }

            ventsInfestedOnArrival = GetVents(outpost).Where(v => VentHelper.IsInfested(v.Vent)).Select(v => v.Item).ToHashSet();
            int rooms = CleanOutpost(outpost);
            pendingOutpost = outpost;
            if (rooms > 0)
            {
                JanitorServices.Console.NewMessage($"[Outpost Janitor] Your janitor kept the outpost clean while you were away ({rooms} room(s) scrubbed).", Color.LightGreen);
            }
        }

        /// <summary>The round has started (PluginRoundStarted): the second clean, and undoing infestations the clean would have prevented.</summary>
        public static void OnRoundStarted()
        {
            Submarine? outpost = pendingOutpost;
            HashSet<Item>? infestedBefore = ventsInfestedOnArrival;
            Reset();
            if (outpost == null || outpost.Removed || !JanitorUtils.HasAuthority) { return; }

            CleanOutpost(outpost);

            var furnished = GetFurnishedRooms(outpost);
            int cleared = 0;
            foreach (var (item, vent) in GetVents(outpost))
            {
                if (!VentHelper.IsInfested(vent) || (infestedBefore?.Contains(item) ?? false)) { continue; }
                //infested just now, by the DLC's roll: would it have been, with the room clean?
                Hull? hull = item.CurrentHull;
                if (hull == null || !IsOutpostHull(hull, outpost)) { continue; }
                float limit = furnished.Contains(hull) ? MinDirtinessFurnishedRoom : MinDirtinessEmptyRoom;
                if (GrimeHelper.GetDirtiness(hull) >= limit) { continue; }
                VentHelper.RemoveInfestation(vent);
                cleared++;
            }
            if (cleared > 0)
            {
                JanitorServices.Console.NewMessage($"[Outpost Janitor] {cleared} vent(s) stayed clear thanks to the clean rooms.", Color.LightGreen);
            }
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

        private static int CleanOutpost(Submarine outpost)
        {
            int rooms = 0;
            foreach (Hull hull in outpost.GetHulls(alsoFromConnectedSubs: true).Distinct().ToList())
            {
                if (hull.Removed || !IsOutpostHull(hull, outpost)) { continue; }
                if (GrimeHelper.CleanWholeHull(hull)) { rooms++; }
            }
            return rooms;
        }

        private static IEnumerable<(Item Item, Barotrauma.Items.Components.ItemComponent Vent)> GetVents(Submarine outpost)
        {
            foreach (Item item in outpost.GetItems(alsoFromConnectedSubs: true))
            {
                if (item.Removed || VentHelper.GetVent(item) is not Barotrauma.Items.Components.ItemComponent vent) { continue; }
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
        /// For each work shift each station was manned, a <see cref="JanitorStation.HappinessChance"/> chance of cheering the
        /// dwellers up. Shifts that passed long enough ago that the cheer would already have worn off are skipped; the rest add
        /// the bonus for what's left of its duration.
        /// </summary>
        private static void RollHappiness(Location location, List<JanitorStation> stations)
        {
            if (GameMain.GameSession?.Campaign?.Map is not Map map) { return; }
            int now = map.WorldStepCount;
            foreach (JanitorStation station in stations)
            {
                if (station.HappinessChance <= 0.0f || station.HappinessBonus == 0.0f || station.HappinessDuration <= 0) { continue; }
                var worked = station.GetWorkedShifts();
                if (worked == null) { continue; }
                var (first, last) = worked.Value;
                for (int shift = Math.Max(first, last - station.HappinessDuration + 1); shift <= last; shift++)
                {
                    if (Roll(map.Seed, station.Item.ID, shift) >= station.HappinessChance) { continue; }
                    int remaining = station.HappinessDuration - (now - shift);
                    if (remaining <= 0) { continue; }
                    if (!DlcBridge.AddTemporaryResourceEffect(location, HappinessResource, station.HappinessBonus, remaining, HappinessLogTag, out string? error))
                    {
                        JanitorServices.Console.AddWarning($"[Outpost Janitor] Couldn't raise the outpost's happiness: {error}.");
                        return;
                    }
                }
            }
        }

        /// <summary>A random number in [0, 1) that's the same on the server and every client for the same campaign, station and shift.</summary>
        private static double Roll(string? campaignSeed, ushort stationId, int shift)
            => new Random(ToolBox.StringToInt($"{campaignSeed}:janitorhappiness:{stationId}:{shift}")).NextDouble();
    }
}
