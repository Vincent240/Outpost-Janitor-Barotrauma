#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// The janitorstatus command: every Janitor's Station in the round (outpost and subs, wherever the player is), who's
    /// assigned to it and what they're doing, or why they aren't on duty. It used to list only bots whose duties were running,
    /// so an assigned dweller still walking to the station, or given another order, showed up as "no janitors on duty".
    ///
    /// Home &amp; Harbor gives the dweller an order to operate the station when they're assigned, and hands out the janitor duties
    /// only once they're at it (WorkstationComponent.CrewAIOperate), so "assigned" and "on duty" aren't the same thing.
    /// </summary>
    internal static class JanitorStatus
    {
        private const string Prefix = "[Outpost Janitor]";

        public static List<string> GetLines(string side)
        {
            var lines = new List<string>();
            var reported = new HashSet<Character>();
            var stations = JanitorStation.Instances
                .Select(s => s.Item)
                .Where(i => i is { Removed: false })
                .Distinct()
                .ToList();

            foreach (Item station in stations)
            {
                string where = station.Submarine?.Info?.IsOutpost ?? false ? "outpost" : station.Submarine?.Info?.Name ?? "outside";
                string stationName = $"{station.Name} (ID {station.ID}, {where})";
                var assigned = WorkstationHelper.GetAssignedCharacters(station).Where(c => c is { Removed: false }).ToList();
                if (!assigned.Any())
                {
                    lines.Add($"{Prefix}{side} {stationName}: {DescribeNobodyHere(station)}");
                    continue;
                }
                foreach (Character character in assigned)
                {
                    reported.Add(character);
                    lines.Add($"{Prefix}{side} {stationName}: {character.Name}: {DescribeDweller(character, station)}");
                }
            }

            //janitors on duty at a station that wasn't found above (it shouldn't happen, but they'd be missed otherwise)
            foreach (Character character in Character.CharacterList)
            {
                if (character.Removed || reported.Contains(character) || character.AIController is not HumanAIController) { continue; }
                if (JanitorObjectiveFactory.TryGetActiveJanitorObjective(character) is AIObjectiveJanitor janitor)
                {
                    lines.Add($"{Prefix}{side} {character.Name}: {janitor.DescribeState()}");
                }
            }

            if (lines.Count == 0)
            {
                lines.Add($"{Prefix}{side} No Janitor's Station in this round (outpost or submarine), and no janitors on duty.");
            }
#if CLIENT
            if (GameMain.Client != null)
            {
                //the command is normally sent to the server; this only runs if it wasn't
                lines.Add($"{Prefix}{side} In multiplayer the janitors' AI runs on the server, so your game can't see what they're doing.");
            }
#endif
            return lines;
        }

        /// <summary>Why a station has nobody working it: no one assigned, or the assigned dweller isn't in the outpost right now.</summary>
        private static string DescribeNobodyHere(Item station)
        {
            //dwellers the DLC has on record for this station who aren't walking around (away, unavailable, not spawned)
            int id = WorkstationHelper.GetWorkstationId(station);
            if (id != 0 && GameMain.GameSession?.Campaign?.Map?.CurrentLocation is Location location &&
                DlcBridge.GetExistingOutpostData(location) is object outpostData)
            {
                var names = DlcBridge.GetDwellersAssignedTo(outpostData, new[] { id });
                if (names.Any())
                {
                    return $"{string.Join(", ", names)} assigned, but not in the outpost right now";
                }
            }
            return "no one assigned (assign a dweller to it in the outpost's dweller menu)";
        }

        /// <summary>What an assigned dweller is doing: their duties if they're on duty, otherwise why not.</summary>
        private static string DescribeDweller(Character character, Item station)
        {
            if (character.IsDead) { return "dead"; }
            if (character.IsUnconscious || character.IsIncapacitated) { return "unconscious or incapacitated, so not working"; }
            if (character.AIController is not HumanAIController ai) { return "controlled by a player, so not working"; }

            if (JanitorObjectiveFactory.TryGetActiveJanitorObjective(character) is AIObjectiveJanitor janitor)
            {
                return janitor.DescribeState();
            }

            var manager = ai.ObjectiveManager;
            bool hasStationOrder =
                manager.CurrentOrders.Any(o => o.TargetEntity == station) ||
                (manager.ForcedOrder as AIObjectiveOperateItem)?.Component?.Item == station;
            if (!hasStationOrder)
            {
                var orders = manager.CurrentOrders
                    .Where(o => o.TargetEntity != station)
                    .Select(o => o.Name.Value)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToList();
                return orders.Any()
                    ? $"not on duty: following another order ({string.Join(", ", orders)}); their duties start once that order is dismissed"
                    : "not on duty: assigned, but the station hasn't given them its order yet";
            }

            //the station's order is theirs, but the duties come only once they're at the station
            float meters = Vector2.Distance(character.WorldPosition, station.WorldPosition) / 100.0f;
            string doing = manager.CurrentObjective is AIObjective current && current.SourceObjective == null && !manager.IsOrder(current)
                ? $" (busy with: {current.Identifier})"
                : "";
            return $"not on duty yet: heading to the station, {meters:0} m away{doing}; the duties start once they get there";
        }
    }
}
