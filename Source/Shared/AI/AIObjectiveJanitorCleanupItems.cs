#nullable enable
using System.Linq;
using Barotrauma;

namespace OutpostJanitor
{
    /// <summary>
    /// Loose items: the game's own "clean up items" behavior already knows how to carry items to the right cabinets, lockers
    /// and storage containers (and only touches the outpost, not docked subs), so the janitor uses it as-is, just slotted
    /// into the janitor's duty list with a fixed priority.
    /// </summary>
    public sealed class AIObjectiveJanitorCleanupItems : AIObjectiveCleanupItems
    {
        public override Identifier Identifier { get; set; } = "janitor cleanup items".ToIdentifier();

        public AIObjectiveJanitorCleanupItems(Character character, AIObjectiveManager objectiveManager)
            : base(character, objectiveManager, prioritizedItem: null) { }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = Targets.Any() ? AIObjectiveJanitor.ItemPriority : 0.0f;
            return Priority;
        }
    }
}
