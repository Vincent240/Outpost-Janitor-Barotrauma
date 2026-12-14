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
    /// The "janitorcleanliness" command: are the outpost and your submarine dirty enough for their vents to get infested,
    /// using the same rules as Home &amp; Harbor? Without arguments it sums up both; "outpost" or "submarine" lists the dirty
    /// rooms of that one.
    ///
    /// How the DLC does it: when you arrive at your own outpost after work shifts have passed, each vent that can be infested
    /// (in the outpost and in the subs docked to it) is checked once. The room's dirt is the average wall grime plus 0.05 per
    /// splatter decal (up to 10 decals, so +0.5 at most). Rooms with a workstation or furniture need a dirt of 0.5 before
    /// anything can happen; empty rooms only 0.2. Past that, the chance is (shifts away / 5) × dirt, halved in furnished rooms.
    /// Vents in wet rooms (airlocks, flooded rooms) can't be infested. At most 1 vent (outpost and docked subs together) can be
    /// infested at once with 4-10 outpost modules, 2 with 11 or more, none with 3 or fewer (since Home &amp; Harbor 1.29.3).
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
            public bool IsInfested => Vents.Any(v => VentHelper.GetVent(v) is ItemComponent c && VentHelper.IsInfested(c));
            /// <summary>Worth listing: infested, or a room with vents at half its limit or more.</summary>
            public bool IsDirty => IsInfested || (Vents.Count > 0 && Dirt >= Limit * 0.5f);
            public float ChanceAfterReferenceShifts => Math.Clamp(ReferenceShiftsAway / 5.0f * Dirt * (Furnished ? FurnishedRoomChanceMultiplier : 1.0f), 0.0f, 1.0f);
        }

        /// <summary>The rooms of one outpost or submarine (with the parts docked to it that belong to it).</summary>
        private sealed record Group(string Name, List<RoomInfo> Rooms)
        {
            public int Vents => Rooms.Sum(r => r.Vents.Count);
            public int InfestedVents => Rooms.Sum(r => r.Vents.Count(v => VentHelper.GetVent(v) is ItemComponent c && VentHelper.IsInfested(c)));
            public int RoomsAtRisk => Rooms.Count(r => r.CanGetInfested && !r.IsInfested);
        }

        /// <param name="args">Nothing for a summary; "outpost" or "submarine" (or "sub") for the dirty rooms of that one.</param>
        public static List<Line> Build(string[] args, Character? viewer)
        {
            var lines = new List<Line>();
            string? detail = args.FirstOrDefault()?.ToLowerInvariant();
            if (detail is "sub") { detail = "submarine"; }
            if (detail != null && detail is not ("outpost" or "submarine"))
            {
                lines.Add(new Line($"[Outpost Janitor] Unknown option \"{args[0]}\". Use \"janitorcleanliness\", \"janitorcleanliness outpost\" or \"janitorcleanliness submarine\".", Color.Orange));
                return lines;
            }

            Submarine? outpost = FindOutpost(viewer);
            Submarine? submarine = FindSubmarine(viewer);
            if (outpost == null && submarine == null)
            {
                lines.Add(new Line("[Outpost Janitor] Nothing to check: use this while in a round.", Color.Orange));
                return lines;
            }
            Group? outpostGroup = outpost == null ? null : BuildGroup(outpost, sub => sub.Info.IsOutpost);
            Group? subGroup = submarine == null ? null : BuildGroup(submarine, sub => !sub.Info.IsOutpost);

            if (detail == null)
            {
                lines.Add(new Line("[Outpost Janitor] Cleanliness (vents get infested when you arrive at your own outpost after work shifts have passed):", Color.White));
                if (outpostGroup != null)
                {
                    lines.Add(Summarize(outpostGroup));
                    int infestedTotal = outpostGroup.InfestedVents + (IsDockedTo(submarine, outpost) ? subGroup?.InfestedVents ?? 0 : 0);
                    int cap = MaxInfestedVents(outpost!.OutpostModules.Count);
                    if (outpost.OutpostModules.Any())
                    {
                        lines.Add(new Line($"  The game infests at most {cap} vent(s) at a time in an outpost of {outpost.OutpostModules.Count} module(s), docked subs included" +
                            (infestedTotal >= cap ? ": the cap is reached, so no new vents get infested until these are cleared." : "."), Color.LightGray));
                    }
                }
                else
                {
                    lines.Add(new Line("  Outpost: none here.", Color.LightGray));
                }
                if (subGroup != null)
                {
                    lines.Add(Summarize(subGroup));
                    if (!IsDockedTo(submarine, outpost))
                    {
                        lines.Add(new Line("  (Your submarine's vents are only rolled for while it's docked at your own outpost.)", Color.LightGray));
                    }
                }
                lines.Add(new Line("  Use \"janitorcleanliness outpost\" or \"janitorcleanliness submarine\" to see which rooms are dirty.", Color.Gray));
                return lines;
            }

            Group? group = detail == "outpost" ? outpostGroup : subGroup;
            if (group == null)
            {
                lines.Add(new Line($"[Outpost Janitor] There's no {detail} here to check.", Color.Orange));
                return lines;
            }
            lines.Add(Summarize(group, prefix: "[Outpost Janitor] "));
            lines.Add(new Line("  Limit: 0.50 in rooms with a workstation or furniture, 0.20 in empty rooms.", Color.LightGray));
            var dirty = group.Rooms.Where(r => r.IsDirty).ToList();
            foreach (RoomInfo room in dirty)
            {
                lines.Add(DescribeRoom(room));
            }
            if (dirty.Count == 0)
            {
                lines.Add(new Line("  No dirty rooms: every room with a vent is well under half its limit.", Color.LightGreen));
            }
            return lines;
        }

        private static Group BuildGroup(Submarine root, Func<Submarine, bool> belongs)
        {
            var subs = new[] { root }.Concat(root.GetConnectedSubs().Where(belongs)).Distinct().ToList();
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
                .OrderByDescending(r => r.IsInfested)
                .ThenByDescending(r => r.Dirt / r.Limit)
                .ToList();
            return new Group(root.Info.DisplayName.Value, rooms);
        }

        private static Line Summarize(Group group, string prefix = "  ")
        {
            if (group.InfestedVents > 0)
            {
                return new Line($"{prefix}{group.Name}: INFESTED ({group.InfestedVents} of {group.Vents} vent(s)), and {group.RoomsAtRisk} more room(s) dirty enough to get infested.", InfestedColor);
            }
            if (group.RoomsAtRisk > 0)
            {
                return new Line($"{prefix}{group.Name}: dirty enough to get infested, {group.RoomsAtRisk} room(s) over the limit ({group.Vents} vent(s)).", Color.Orange);
            }
            int close = group.Rooms.Count(r => r.Vents.Count > 0 && r.Dirt >= r.Limit * 0.75f);
            return close > 0
                ? new Line($"{prefix}{group.Name}: clean enough, but {close} room(s) getting close to the limit ({group.Vents} vent(s)).", Color.Yellow)
                : new Line($"{prefix}{group.Name}: clean, no room is dirty enough to get infested ({group.Vents} vent(s)).", Color.LightGreen);
        }

        private static bool IsDockedTo(Submarine? submarine, Submarine? outpost)
            => submarine != null && outpost != null && submarine.GetConnectedSubs().Contains(outpost);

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
        internal static Submarine? FindOutpost(Character? viewer)
        {
            Submarine? viewerSub = viewer?.Submarine;
            if (viewerSub != null)
            {
                if (viewerSub.Info.IsOutpost) { return viewerSub; }
                if (viewerSub.GetConnectedSubs().FirstOrDefault(s => s.Info.IsOutpost) is Submarine docked) { return docked; }
            }
            return Level.Loaded?.StartOutpost ?? Level.Loaded?.EndOutpost;
        }

        /// <summary>Your submarine: the one the viewer is in, if it isn't an outpost, or the main submarine.</summary>
        private static Submarine? FindSubmarine(Character? viewer)
        {
            if (viewer?.Submarine is Submarine viewerSub && viewerSub.Info.IsPlayer) { return viewerSub; }
            return Submarine.MainSub;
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
