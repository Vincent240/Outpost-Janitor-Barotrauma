#nullable enable
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Plugins;

namespace OutpostJanitor
{
    /// <summary>
    /// Creates the janitor objective for the "janitorduties" order the Janitor's Station assigns.
    ///
    /// The workstation re-issues its orders whenever the dweller comes back to it (e.g. after fleeing a fire), which would
    /// normally create a fresh objective and lose track of what the janitor was doing. We hand back the same objective
    /// instead, so the janitor picks up where they left off.
    /// </summary>
    internal sealed class JanitorObjectiveFactory : IOrderObjectiveFactory
    {
        private static readonly ConditionalWeakTable<Character, AIObjectiveJanitor> objectives = new ConditionalWeakTable<Character, AIObjectiveJanitor>();

        public AIObjective? CreateObjectiveFromOrder(AIObjectiveManager objectiveManager, Order order, Character character, float priorityModifier)
        {
            if (order.Identifier != JanitorPlugin.JanitorOrderIdentifier) { return null; }

            if (objectives.TryGetValue(character, out AIObjectiveJanitor? existing) &&
                existing.objectiveManager == objectiveManager && !existing.Abandon && !existing.IsCompleted)
            {
                return existing;
            }

            var objective = new AIObjectiveJanitor(character, objectiveManager, priorityModifier);
            objectives.AddOrUpdate(character, objective);
            return objective;
        }

        /// <summary>Returns the character's janitor objective if it's currently part of their objectives (i.e. they're on duty).</summary>
        public static AIObjectiveJanitor? TryGetActiveJanitorObjective(Character character)
        {
            if (!objectives.TryGetValue(character, out AIObjectiveJanitor? objective)) { return null; }
            return objective.IsOnDuty ? objective : null;
        }
    }
}
