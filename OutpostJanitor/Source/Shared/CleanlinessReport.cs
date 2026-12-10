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
    /// The "janitorcleanliness" command: how close each room of an outpost (and the subs docked to it) is to getting its vents
    /// infested, using the same rules as Home &amp; Harbor.
    ///
    /// How the DLC does it: when you arrive at your own outpost after work shifts have passed, each vent that can be infested
    /// is checked once. The room's dirt is the average wall grime plus 0.05 per splatter decal (up to 10 decals, so +0.5 at most).
    /// Rooms with a workstation or furniture need a dirt of 0.5 before anything can happen; empty rooms only 0.2. Past that, the
    /// chance is (shifts away / 5) × dirt, halved in furnished rooms. Vents in wet rooms (airlocks, flooded rooms) can't be
    /// infested. At most 1 vent can be infested at once in an outpost of 4-10 modules, 2 with 11 or more, none with 3 or fewer
    /// (since Home &amp; Harbor 1.29.3). Docked subs are checked along with the outpost.
    /// </summary>
    internal static class CleanlinessReport
    {
        //the DLC's own numbers (OutpostBuilder.InfestVents)
        private const float MinDirtinessEmptyRoom = 0.2f;
        private const float MinDirtinessFurnishedRoom = 0.5f;
        private const float FurnishedRoomChanceMultiplier = 0.5f;
        private const float ReferenceShiftsAway = 5.0f;
        private static readonly Identifier FurnitureTag = "furniture".ToIdentifier();

        public readonly record struct Line(string Text, Color Color);

        private sealed record RoomInfo(Hull Hull, float Dirt, float Grime, float Splatter, bool Furnished, List<Item> Vents)
        {
            public float Limit => Furnished ? MinDirtinessFurnishedRoom : MinDirtinessEmptyRoom;
            public bool CanGetInfested => Dirt >= Limit && Vents.Any(v => VentHelper.GetVent(v) is ItemComponent c && CanBeInfested(c));
            public float ChanceAfterReferenceShifts => Math.Clamp(ReferenceShiftsAway / 5.0f * Dirt * (Furnished ? FurnishedRoomChanceMultiplier : 1.0f), 0.0f, 1.0f);
        }

        /// <param name="args">"all" also lists clean rooms and rooms without vents.</param>
        public static List<Line> Build(string[] args, Character? viewer)
        {
            bool listAll = args.Any(a => a.Equals("all", StringComparison.OrdinalIgnoreCase));
            var lines = new List<Line>();

            Submarine? outpost = FindOutpost(viewer);
            if (outpost == null)
            {
                lines.Add(new Line("[Outpost Janitor] No outpost or submarine to check: use this while in a round.", Color.Orange));
                return lines;
            }

            var subs = new[] { outpost }.Concat(outpost.GetConnectedSubs()).Distinct().ToList();
            var items = subs.SelectMany(s => s.GetItems(alsoFromConnectedSubs: false)).Where(it => !it.Removed).ToList();

            var furnished = new HashSet<Hull>();
            foreach (Item it in items)
            {
                if (it.CurrentHull != null && (it.HasTag(FurnitureTag) || IsWorkstation(it))) { furnished.Add(it.CurrentHull); }
            }
            var ventsByHull = items
                .Where(it => it.CurrentHull != null && VentHelper.GetVent(it) != null)
                .GroupBy(it => it.CurrentHull!)
                .ToDictionary(g => g.Key, g => g.ToList());

            var rooms = subs.SelectMany(s => s.GetHulls(alsoFromConnectedSubs: false)).Distinct()
                .Select(h =>
                {
                    float grime = h.AverageDirtiness;
                    float splatter = (float)h.DecalCount / (Hull.MaxDecalsPerHull * 2);
                    return new RoomInfo(h, grime + splatter, grime, splatter, furnished.Contains(h),
                        ventsByHull.TryGetValue(h, out var vents) ? vents : new List<Item>());
                })
                .OrderByDescending(r => r.Vents.Count > 0)
                .ThenByDescending(r => r.Dirt / r.Limit)
                .ToList();

            var allVents = ventsByHull.Values.SelectMany(v => v).ToList();
            int infested = allVents.Count(v => VentHelper.GetVent(v) is ItemComponent c && VentHelper.IsInfested(c));
            int maxInfested = MaxInfestedVents(outpost.OutpostModules.Count);
            int atRisk = rooms.Count(r => r.CanGetInfested);

            string outpostName = outpost.Info.DisplayName.Value;
            string where = subs.Count > 1 ? $"{outpostName} (+ {subs.Count - 1} docked)" : outpostName;
            lines.Add(new Line($"[Outpost Janitor] Cleanliness of {where}:", Color.White));
            Color summaryColor = infested > 0 ? InfestedColor : atRisk > 0 ? Color.Orange : Color.LightGreen;
            string cap = outpost.OutpostModules.Any()
                ? $"{infested} of {allVents.Count} vent(s) infested; the game infests at most {maxInfested} at a time with {outpost.OutpostModules.Count} module(s)."
                : $"{infested} of {allVents.Count} vent(s) infested.";
            lines.Add(new Line($"  {cap} {atRisk} room(s) dirty enough to get infested.", summaryColor));
            if (outpost.OutpostModules.Any() && infested >= maxInfested)
            {
                lines.Add(new Line("  The cap is reached: no new vents get infested until some of these are cleared.", Color.Orange));
            }
            lines.Add(new Line("  Vents are only rolled for when you arrive after work shifts have passed. Limit: 0.50 in rooms with a workstation or furniture, 0.20 in empty rooms.", Color.LightGray));

            int shown = 0;
            foreach (RoomInfo room in rooms)
            {
                bool hasVents = room.Vents.Count > 0;
                if (!listAll && (!hasVents || room.Dirt < room.Limit * 0.5f) && !room.Vents.Any(v => VentHelper.GetVent(v) is ItemComponent c && VentHelper.IsInfested(c)))
                {
                    continue;
                }
                shown++;
                lines.Add(DescribeRoom(room));
            }
            if (shown == 0)
            {
                lines.Add(new Line("  Every room with a vent is well under half its limit. Spotless.", Color.LightGreen));
            }
            if (!listAll)
            {
                lines.Add(new Line("  (Rooms well under their limit and rooms without vents are hidden; use \"janitorcleanliness all\" to list everything.)", Color.Gray));
            }
            return lines;
        }

        private static readonly Color InfestedColor = new Color(255, 90, 80);

        private static Line DescribeRoom(RoomInfo room)
        {
            string name = room.Hull.DisplayName.Value;
            if (string.IsNullOrWhiteSpace(name)) { name = $"Room #{room.Hull.ID}"; }
            if (room.Hull.Submarine is Submarine sub && !sub.Info.IsOutpost) { name += $" ({sub.Info.DisplayName.Value})"; }

            string dirt = $"dirt {room.Dirt:0.00} (grime {room.Grime:0.00} + splatter {room.Splatter:0.00}) / limit {room.Limit:0.00} ({(room.Furnished ? "furnished" : "empty")} room)";

            var infestedVents = room.Vents.Where(v => VentHelper.GetVent(v) is ItemComponent c && VentHelper.IsInfested(c)).ToList();
            string vents;
            if (room.Vents.Count == 0)
            {
                vents = "no vents";
            }
            else if (infestedVents.Any())
            {
                vents = $"{room.Vents.Count} vent(s), INFESTED: " + string.Join(", ",
                    infestedVents.Select(v => $"{VentHelper.GetProgress(VentHelper.GetVent(v)!) * 100:0}% developed"));
            }
            else if (room.Vents.All(v => VentHelper.GetVent(v) is ItemComponent c && !CanBeInfested(c)))
            {
                vents = $"{room.Vents.Count} vent(s), can't be infested (sealed, or a wet room)";
            }
            else
            {
                vents = $"{room.Vents.Count} vent(s)";
            }

            string verdict;
            Color color;
            if (infestedVents.Any())
            {
                verdict = "INFESTED";
                color = InfestedColor;
            }
            else if (room.CanGetInfested)
            {
                verdict = $"CAN GET INFESTED (~{room.ChanceAfterReferenceShifts * 100:0}% per vent after {ReferenceShiftsAway:0} shifts away)";
                color = Color.Orange;
            }
            else if (room.Vents.Count > 0 && room.Dirt >= room.Limit * 0.75f)
            {
                verdict = "safe, but getting close";
                color = Color.Yellow;
            }
            else
            {
                verdict = "safe";
                color = Color.LightGreen;
            }
            return new Line($"  {name}: {verdict} - {dirt}, {vents}", color);
        }

        /// <summary>The outpost the viewer is in (or docked to), or the round's outpost.</summary>
        private static Submarine? FindOutpost(Character? viewer)
        {
            Submarine? viewerSub = viewer?.Submarine;
            if (viewerSub != null)
            {
                if (viewerSub.Info.IsOutpost) { return viewerSub; }
                if (viewerSub.GetConnectedSubs().FirstOrDefault(s => s.Info.IsOutpost) is Submarine docked) { return docked; }
            }
            if (Level.Loaded?.StartOutpost is Submarine start) { return start; }
            if (Level.Loaded?.EndOutpost is Submarine end) { return end; }
            return viewerSub ?? Submarine.MainSub;
        }

        private static bool IsWorkstation(Item item)
            => item.Components.Any(c =>
            {
                for (Type? t = c.GetType(); t != null && t != typeof(ItemComponent); t = t.BaseType)
                {
                    if (t.Name == "WorkstationComponent") { return true; }
                }
                return false;
            });

        /// <summary>Same as the DLC's InfestableVentComponent.CanBeInfested.</summary>
        private static bool CanBeInfested(ItemComponent vent)
            => !vent.Item.HasTag(Tags.DisallowInfesting) && !vent.Item.NonInteractable && vent.Item.CurrentHull is not { IsWetRoom: true };

        /// <summary>How many vents the DLC infests at most (OutpostBuilder.InfestVents).</summary>
        private static int MaxInfestedVents(int moduleCount) => moduleCount switch
        {
            <= 3 => 0,
            <= 10 => 1,
            _ => 2
        };
    }
}
