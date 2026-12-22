#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// Keeps the janitor out of rooms they couldn't let themselves out of, such as a containment chamber whose only switch is
    /// outside. The game's bots shut doors behind them, so a janitor who went in to scrub locked themselves in for good.
    /// </summary>
    internal static class RoomExits
    {
        private const double CacheTime = 5.0;
        private static readonly Dictionary<(Hull From, Hull To, Character Character), bool> results = new Dictionary<(Hull, Hull, Character), bool>();
        private static readonly Dictionary<Door, List<Controller>> switches = new Dictionary<Door, List<Controller>>();
        private static double cachedAt = double.MinValue;

        /// <summary>
        /// Would the character be stuck in the room if the doors shut behind them? (Could they not get from there back to the room
        /// they're in now?)
        /// </summary>
        public static bool IsTrap(Hull? room, Character character)
        {
            if (room == null || character.CurrentHull is not Hull here || room == here) { return false; }
            if (Timing.TotalTime > cachedAt + CacheTime || Timing.TotalTime < cachedAt)
            {
                results.Clear();
                switches.Clear();
                cachedAt = Timing.TotalTime;
            }
            var key = (room, here, character);
            if (!results.TryGetValue(key, out bool canGetBack))
            {
                canGetBack = CanGetTo(room, here, character);
                results[key] = canGetBack;
            }
            return !canGetBack;
        }

        private static bool CanGetTo(Hull from, Hull to, Character character)
        {
            var reached = new HashSet<Hull> { from };
            //a switch in one room can open a door in another, so go over the rooms again until nothing new opens up
            bool foundMore = true;
            while (foundMore)
            {
                foundMore = false;
                foreach (Hull room in reached.ToList())
                {
                    foreach (Gap gap in room.ConnectedGaps)
                    {
                        if (!gap.linkedTo.Any(e => e is Hull h && !reached.Contains(h))) { continue; }
                        if (!CanPass(gap, reached, character)) { continue; }
                        foreach (Hull next in gap.linkedTo.OfType<Hull>())
                        {
                            if (next == to) { return true; }
                            foundMore |= reached.Add(next);
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>Can the character go through, even if someone shuts the door first, using only switches in the rooms they can reach?</summary>
        private static bool CanPass(Gap gap, HashSet<Hull> reached, Character character)
        {
            if (gap.ConnectedDoor is not Door door) { return gap.Open > 0.9f; }
            if (door.Impassable) { return false; }
            if (door.IsBroken) { return true; }
            if (!door.HasIntegratedButtons)
            {
                var controls = GetSwitches(door);
                if (controls.Count > 0)
                {
                    return controls.Any(c => c.HasAccess(character) && (c.Item.CurrentHull is not Hull hull || reached.Contains(hull)));
                }
            }
            //buttons on the door itself, or no switch at all (then nobody shuts it either)
            return door.IsOpen || door.HasAccess(character);
        }

        /// <summary>The door's switches, found the way the game's bots find them: wired to its toggle or set_state, or linked to it.</summary>
        private static List<Controller> GetSwitches(Door door)
        {
            if (!switches.TryGetValue(door, out var found))
            {
                found = door.Item.GetConnectedComponents<Controller>(recursive: true, allowTraversingBackwards: true,
                    connectionFilter: c => c.Name is "toggle" or "set_state").ToList();
                found.AddRange(door.Item.linkedTo.OfType<Item>().Select(it => it.GetComponent<Controller>()).Where(c => c != null)!);
                switches[door] = found;
            }
            return found;
        }
    }
}
