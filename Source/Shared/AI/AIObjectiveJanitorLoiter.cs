#nullable enable
using System.Linq;
using Barotrauma;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// What the janitor does when everything's clean: throws out empties (spent pesticide cans and empty cleaning-liquid bottles,
    /// from their pockets or the station's locker) into the nearest trash can or idle deconstructor, then hangs around the
    /// station's room, wandering a little now and then.
    /// Always the lowest of the janitor's duties, so any real work takes over as soon as there is some.
    /// </summary>
    public sealed class AIObjectiveJanitorLoiter : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor loiter".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => true;
        /// <summary>
        /// The game only lets dwellers work in the outpost, so a janitor who fell through the docking port into the crew's submarine had
        /// nothing they were allowed to do and stood there. Walking back to the station is allowed anywhere; the duties still aren't.
        /// </summary>
        protected override bool AllowInAnySub => true;

        private const float CloseEnoughToStation = 150.0f;

        private readonly AIObjectiveJanitor janitor;
        private AIObjectiveGoTo? goToObjective;
        private AIObjectiveContainItem? disposeObjective;
        /// <summary>After failing to throw something out (nowhere to put it, can't reach it), wait a while before trying again.</summary>
        private float disposeCooldown;
        private float wanderTimer = Rand.Range(5.0f, 15.0f);
        /// <summary>How long the janitor has spent stepping out of a doorway since they last set off somewhere.</summary>
        private float doorwayTime;

        public AIObjectiveJanitorLoiter(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = AIObjectiveJanitor.LoiterPriority;
            return Priority;
        }

        protected override bool CheckObjectiveState() => false;

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            Item? station = janitor.Station;
            if (station?.CurrentHull == null || station.Removed)
            {
                SteeringManager.Reset();
                return;
            }

            //not in the crew's submarine: just get back from there
            if (character.Submarine == station.Submarine && TryDisposeEmpties(station, deltaTime)) { return; }

            //right next to the station counts as there, whatever room the game thinks the janitor is in: right after walking
            //through a door it can still have them in the room they came from, which used to send them back to the station
            //over and over, standing still in the doorway
            float distanceToStation = Vector2.Distance(character.WorldPosition, station.WorldPosition);
            bool atStation = distanceToStation < CloseEnoughToStation * 1.5f &&
                (JanitorUtils.IsInHull(character, station.CurrentHull) || JanitorUtils.IsInDoorway(character));
            if (!atStation &&
                (!JanitorUtils.IsInHull(character, station.CurrentHull) || distanceToStation > station.CurrentHull.Rect.Width))
            {
                doorwayTime = 0.0f;
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(station, character, objectiveManager) { CloseEnough = CloseEnoughToStation, SpeakIfFails = false },
                    onAbandon: () => RemoveSubObjective(ref goToObjective),
                    onCompleted: () => RemoveSubObjective(ref goToObjective));
                return;
            }

            wanderTimer -= deltaTime;
            if (wanderTimer > 0.0f)
            {
                if (goToObjective == null)
                {
                    //don't hang around in a doorway
                    if (doorwayTime < JanitorUtils.MaxDoorwayStepTime && JanitorUtils.StepOutOfDoorway(character, station.WorldPosition, deltaTime))
                    {
                        doorwayTime += deltaTime;
                    }
                    else
                    {
                        SteeringManager.Reset();
                    }
                }
                return;
            }
            wanderTimer = Rand.Range(15.0f, 40.0f);
            doorwayTime = 0.0f;

            //stroll to a random spot in the station's room (not in a doorway)
            WayPoint? spot = WayPoint.WayPointList
                .Where(wp => wp.CurrentHull == station.CurrentHull && wp.SpawnType == SpawnType.Path && wp.Ladders == null && !wp.IsInWater &&
                             wp.ConnectedGap == null && JanitorUtils.GetDoorway(wp.WorldPosition) == null)
                .GetRandomUnsynced();
            if (spot == null) { return; }
            RemoveSubObjective(ref goToObjective);
            TryAddSubObjective(ref goToObjective,
                () => new AIObjectiveGoTo(spot, character, objectiveManager)
                {
                    CloseEnough = 80.0f,
                    AlwaysUseEuclideanDistance = false,
                    SpeakIfFails = false,
                    ForceWalkPermanently = true
                },
                onAbandon: () => RemoveSubObjective(ref goToObjective),
                onCompleted: () => RemoveSubObjective(ref goToObjective));
        }

        private bool TryDisposeEmpties(Item station, float deltaTime)
        {
            if (disposeObjective != null) { return true; }
            disposeCooldown -= deltaTime;
            if (disposeCooldown > 0.0f) { return false; }

            var config = janitor.Config;
            Item? empty =
                character.Inventory.FindItem(it => DisposalHelper.IsEmptyDisposable(it, config), recursive: false) ??
                station.GetComponent<ItemContainer>()?.Inventory.FindItem(it => DisposalHelper.IsEmptyDisposable(it, config), recursive: false);
            if (empty == null)
            {
                //nothing to throw away: look again in a few seconds rather than every frame
                disposeCooldown = 5.0f;
                return false;
            }

            var destination = DisposalHelper.FindDestination(character, empty, config, station);
            if (destination == null)
            {
                //no trash can or free deconstructor: hang on to it and look again later
                disposeCooldown = 30.0f;
                return false;
            }
            var (container, deconstructor) = destination.Value;

            RemoveSubObjective(ref goToObjective);
            TryAddSubObjective(ref disposeObjective,
                () => new AIObjectiveContainItem(character, empty, container, objectiveManager),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref disposeObjective);
                    disposeCooldown = 60.0f;
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref disposeObjective);
                    if (deconstructor != null && JanitorUtils.HasAuthority && !deconstructor.Item.Removed && !deconstructor.IsActive &&
                        deconstructor.InputContainer?.Inventory.IsEmpty() == false)
                    {
                        deconstructor.SetActive(true, character, createNetworkEvent: true);
                    }
                    JanitorUtils.Speak(character, "janitor.dialog.trash", "Empties go in the bin, not on the floor.", minInterval: 900.0f);
                });
            return true;
        }

        public override void Reset()
        {
            base.Reset();
            goToObjective = null;
            disposeObjective = null;
            doorwayTime = 0.0f;
        }
    }
}
