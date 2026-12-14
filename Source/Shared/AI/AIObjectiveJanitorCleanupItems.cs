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

        /// <summary>
        /// The game's version keeps a bot's diving gear on as long as the objective exists. The janitor always has this duty
        /// (even with nothing to tidy, or while doing something else), so a janitor who once put on a diving suit never took it
        /// off again, and could suffocate in it when its tank ran dry. Only the item the janitor is carrying away right now keeps
        /// the gear on (see <see cref="JanitorCleanupItem"/>); walking through water still needs it, and the game sees to that.
        /// </summary>
        public override bool KeepDivingGearOn => false;

        /// <summary>
        /// The game looks for loose items about every second (going through every item that can be tidied up, checking each
        /// against everyone in its room); tidying up is the janitor's lowest duty, so every few seconds is plenty.
        /// </summary>
        protected override float TargetUpdateTimeMultiplier => 3.0f;

        /// <summary>The game's target search, timed for janitorperf.</summary>
        protected override void FindTargets()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            base.FindTargets();
        }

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

        protected override AIObjective ObjectiveConstructor(Item item)
            => new JanitorCleanupItem(item, character, objectiveManager, PriorityModifier)
            {
                IsPriority = prioritizedItems.Contains(item),
                SourceObjective = this
            };

        /// <summary>The game's "clean up item" job, keeping diving gear on only while the janitor is actually doing it.</summary>
        private sealed class JanitorCleanupItem : AIObjectiveCleanupItem
        {
            public JanitorCleanupItem(Item item, Character character, AIObjectiveManager objectiveManager, float priorityModifier)
                : base(item, character, objectiveManager, priorityModifier) { }

            public override bool KeepDivingGearOn => SourceObjective?.SourceObjective is AIObjectiveJanitor janitor && janitor.IsDoing(this);
        }
    }
}
