#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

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

        protected override bool IsValidTarget(Item target)
            => !JanitorClaims.IsClaimedByOther(target, character) && base.IsValidTarget(target) && !RoomExits.IsTrap(target.CurrentHull, character);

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

        /// <summary>
        /// The game's "clean up item" job, keeping diving gear on only while the janitor is actually doing it, and choosing where the
        /// item goes by the storage labels: the game's own choice weighs a matching label against distance (a nearer cabinet
        /// labeled for something else, or one the item only lists as a last resort, often won), so the janitor's tidying
        /// seemed to ignore labels. The janitor takes the item to the nearest cabinet labeled for it (its first-choice places
        /// before its second), then to the nearest storage without labels; only if neither has room does the game choose.
        /// </summary>
        private sealed class JanitorCleanupItem : AIObjectiveCleanupItem
        {
            /// <summary>Places tried for this item that didn't work out (full by the time the janitor got there, out of reach).</summary>
            private readonly HashSet<Item> triedPlaces = new HashSet<Item>();
            /// <summary>The place the janitor is taking the item to right now (handed to the game's job as its PreferredContainer).</summary>
            private Item? chosenPlace;
            /// <summary>No labeled or unlabeled place left: the game chooses.</summary>
            private bool leftToGame;

            public JanitorCleanupItem(Item item, Character character, AIObjectiveManager objectiveManager, float priorityModifier)
                : base(item, character, objectiveManager, priorityModifier) { }

            public override bool KeepDivingGearOn => IsBeingDone;

            private bool IsBeingDone => SourceObjective?.SourceObjective is AIObjectiveJanitor janitor && janitor.IsDoing(this);

            public override void Update(float deltaTime)
            {
                base.Update(deltaTime);
                //so that no other janitor comes for the same item (also while walking there, when Act doesn't run)
                if (IsBeingDone) { JanitorClaims.Claim(item, character); }
            }

            protected override void Act(float deltaTime)
            {
                //another janitor got to it first: wait for the duty to drop this job at its next look around
                if (!JanitorClaims.Claim(item, character)) { SteeringManager.Reset(); return; }
                if (!SubObjectives.Any() && !leftToGame)
                {
                    JanitorSafety.Run(this, ChoosePlace);
                }
                base.Act(deltaTime);
            }

            /// <summary>
            /// Picks where the item goes before the game's job does (it uses PreferredContainer when it can put the item there).
            /// No sub-objective while a place was chosen means the trip there failed: try the next place.
            /// </summary>
            private void ChoosePlace()
            {
                if (chosenPlace != null)
                {
                    triedPlaces.Add(chosenPlace);
                    chosenPlace = null;
                }
                Item? place = null;
                if ((item.Submarine ?? character.Submarine) is Submarine sub)
                {
                    //reach and safety are only checked for a place that would be chosen
                    var storage = StorageLabels.GetStorageIn(sub).Where(s => !triedPlaces.Contains(s));
                    place = StorageLabels.FindHome(item, storage, item.WorldPosition, out _,
                        isUsable: s => StorageLabels.WhyUnusable(s, character) == null);
                }
                if (place?.GetComponent<ItemContainer>() is ItemContainer container)
                {
                    chosenPlace = place;
                    PreferredContainer = container;
                }
                else
                {
                    PreferredContainer = null;
                    leftToGame = true;
                }
            }

            public override void Reset()
            {
                base.Reset();
                //interrupted: pick again (the same place, most likely) when the janitor gets back to it
                chosenPlace = null;
                PreferredContainer = null;
                leftToGame = false;
            }
        }
    }
}
