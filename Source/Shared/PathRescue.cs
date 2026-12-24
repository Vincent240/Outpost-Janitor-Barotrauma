#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Gets janitors going again who stand still under a waypoint they can't get up to. The game's path following only moves on to the
    /// next waypoint once the character is at the current one, so on a path like "up the ladder above this hatch, then down the one
    /// below it", with the upper ladder out of reach, they stood on the hatch for the rest of the round, "heading to the station".
    /// Skipping that waypoint is enough: the next one is the way they need to go.
    ///
    /// The bits of a ladder shaft between two hatches have no waypoints of their own. With both hatches shut there's none in sight
    /// either, so a janitor in there finds no way anywhere, and the station's order is dropped as impossible: the hatches are opened
    /// for them. And as the DLC doesn't give a dropped order again until the dweller is reassigned (or the next round), that's done too.
    ///
    /// Janitors who fall through the docking port couldn't get back up either: their map of the waypoints is made before the docking
    /// extension's own are linked to each other, so it only has the one at the hatch. It's completed when they end up in there.
    ///
    /// Covers everyone assigned to a station, not just janitors on duty: it mostly happened on the way back to it.
    /// </summary>
    internal static class PathRescue
    {
        private const float CheckInterval = 0.5f;
        /// <summary>How long a janitor may stand still under a waypoint before it's skipped.</summary>
        private const double MaxStandstill = 3.0;
        /// <summary>How long a janitor may be shut in: less than it takes the game to give up on the walk (and the order with it).</summary>
        private const double MaxShutIn = 1.0;
        /// <summary>How long a janitor may be without any order before the station's is given to them again.</summary>
        private const double MaxWithoutOrder = 10.0;
        /// <summary>Moving less than this counts as standing still.</summary>
        private const float MinMovement = 30.0f;
        /// <summary>The waypoint has to be right above (or below) them: otherwise they're held up by something else, a door, say.</summary>
        private const float MaxHorizontalDistance = 50.0f;

        private sealed class Standstill { public Vector2 Position; public double Since; public double HadOrder; public Submarine? MapCheckedIn; }
        private static readonly ConditionalWeakTable<Character, Standstill> standstills = new ConditionalWeakTable<Character, Standstill>();
        private static float timer;

        /// <summary>Called before every game update where bots think (the server or single player).</summary>
        public static void Update(float deltaTime)
        {
            timer -= deltaTime;
            if (timer > 0.0f) { return; }
            timer = CheckInterval;
            foreach (JanitorStation station in JanitorStation.Instances)
            {
                if (station.Item.Removed) { continue; }
                foreach (Character character in WorkstationHelper.GetAssignedCharacters(station.Item))
                {
                    if (character is not { Removed: false, IsDead: false } || character.AIController is not HumanAIController) { continue; }
                    Standstill standstill = standstills.GetValue(character, c =>
                        new Standstill { Position = c.WorldPosition, Since = Timing.TotalTime, HadOrder = Timing.TotalTime });
                    CheckPathMap(character, station.Item, standstill);
                    CheckOrder(character, station.Item, standstill);
                    CheckStandstill(character, standstill);
                }
            }
        }

        private static readonly FieldInfo? pathFinderField = typeof(IndoorsSteeringManager).GetField("pathFinder", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo? linksChangedMethod = typeof(PathFinder).GetMethod("WaypointLinksChanged", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(WayPoint) });

        /// <summary>Not in the station's outpost (fell through the docking port): once per visit, make sure their map has the waypoints there.</summary>
        private static void CheckPathMap(Character character, Item station, Standstill state)
        {
            if (character.Submarine == state.MapCheckedIn) { return; }
            state.MapCheckedIn = character.Submarine;
            if (character.Submarine == null || station.Submarine == null || character.Submarine == station.Submarine) { return; }
            if (((HumanAIController)character.AIController).SteeringManager is not IndoorsSteeringManager steering) { return; }
            if (linksChangedMethod == null || pathFinderField?.GetValue(steering) is not PathFinder pathFinder) { return; }

            //the game's own update for a waypoint whose links changed: adds what's missing for a waypoint the map already has. So start
            //from the outpost's waypoints that lead out of it, and go on from there
            var queue = new Queue<WayPoint>(WayPoint.WayPointList.Where(w => w.Submarine == station.Submarine && w.linkedTo.Any(IsOutside)));
            var visited = new HashSet<WayPoint>(queue);
            var args = new object[1];
            while (queue.TryDequeue(out WayPoint? waypoint))
            {
                args[0] = waypoint;
                linksChangedMethod.Invoke(pathFinder, args);
                foreach (WayPoint linked in waypoint.linkedTo.Where(IsOutside).Cast<WayPoint>())
                {
                    if (visited.Add(linked)) { queue.Enqueue(linked); }
                }
            }

            bool IsOutside(MapEntity e) => e is WayPoint { Removed: false, SpawnType: SpawnType.Path, Submarine: Submarine sub } && sub != station.Submarine;
        }

        private static void CheckOrder(Character character, Item station, Standstill state)
        {
            AIObjectiveManager manager = ((HumanAIController)character.AIController).ObjectiveManager;
            //any order counts, not just the station's: someone may have given them something else to do
            if (character.IsIncapacitated || manager.ForcedOrder != null || manager.CurrentOrders.Any(o => !o.IsDismissal))
            {
                state.HadOrder = Timing.TotalTime;
                return;
            }
            if (Timing.TotalTime - state.HadOrder < MaxWithoutOrder) { return; }
            state.HadOrder = Timing.TotalTime;
            WorkstationHelper.GiveOrderAgain(station, character);
        }

        private static void CheckStandstill(Character character, Standstill state)
        {
            SteeringPath? path = GetPathWithWaypointOutOfReach(character);
            bool shutIn = path == null && IsShutIn(character);
            if ((path == null && !shutIn) ||
                Vector2.DistanceSquared(character.WorldPosition, state.Position) > MinMovement * MinMovement)
            {
                state.Position = character.WorldPosition;
                state.Since = Timing.TotalTime;
                return;
            }
            if (Timing.TotalTime - state.Since < (shutIn ? MaxShutIn : MaxStandstill)) { return; }
            state.Since = Timing.TotalTime;
            if (path != null) { path.SkipToNextNode(); }
            else { OpenHatches(character); }
        }

        /// <summary>On their feet in a room without waypoints, behind a shut hatch, with no way to go anywhere.</summary>
        private static bool IsShutIn(Character character)
        {
            if (character.IsClimbing || character.IsIncapacitated || character.AnimController.InWater) { return false; }
            if (character.CurrentHull is not Hull hull || !hull.ConnectedGaps.Any(IsShutHatch)) { return false; }
            if ((character.AIController as HumanAIController)?.SteeringManager is IndoorsSteeringManager { CurrentPath: { Unreachable: false, Finished: false } }) { return false; }
            return !WayPoint.WayPointList.Any(w => w.CurrentHull == hull);
        }

        private static bool IsShutHatch(Gap gap) => gap.ConnectedDoor is Door { IsHorizontal: true, CanBeTraversed: false };

        private static void OpenHatches(Character character)
        {
            foreach (Gap gap in character.CurrentHull.ConnectedGaps.Where(IsShutHatch).ToList())
            {
                Door hatch = gap.ConnectedDoor;
                if (hatch.IsStuck || hatch.IsJammed || !hatch.HasAccess(character)) { continue; }
                //not onto a flooded or burning room
                if (gap.linkedTo.OfType<Hull>().Any(h => h.WaterPercentage > 30.0f || h.FireSources.Any())) { continue; }
                hatch.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true);
            }
        }

        /// <summary>The path the character is following, if they're on their feet and its current waypoint is straight above or below them.</summary>
        private static SteeringPath? GetPathWithWaypointOutOfReach(Character character)
        {
            if (character.IsClimbing || character.IsIncapacitated || character.AnimController.InWater) { return null; }
            if ((character.AIController as HumanAIController)?.SteeringManager is not IndoorsSteeringManager { CurrentPath: SteeringPath path }) { return null; }
            if (path.Unreachable || path.Finished || path.NextNode == null || path.CurrentNode is not WayPoint waypoint) { return null; }
            //they do want to go somewhere (an old path stays around after they've stopped following it)
            if (character.AnimController.TargetMovement.LengthSquared() < 0.01f) { return null; }
            if (waypoint.ConnectedDoor is Door { CanBeTraversed: false }) { return null; }
            return Math.Abs(waypoint.WorldPosition.X - character.WorldPosition.X) < MaxHorizontalDistance ? path : null;
        }
    }
}
