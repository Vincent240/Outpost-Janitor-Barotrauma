#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Finds bodies lying around the outpost — scurrywags and other creatures, and (optionally) hostile humans and pets —
    /// and hauls them away.
    /// </summary>
    public sealed class AIObjectiveJanitorDisposeCorpses : AIObjectiveLoop<Character>
    {
        public override Identifier Identifier { get; set; } = "janitor dispose corpses".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireReports => false;
        /// <summary>Only forget the targets we gave up on; don't reset (and interrupt) the job in progress.</summary>
        protected override bool ResetWhenClearingIgnoreList => false;
        protected override float IgnoreListClearInterval => 60.0f;
        protected override float TargetUpdateTimeMultiplier => 2.0f;

        /// <summary>When each body was first seen dead, for the grace period that lets players loot or revive.</summary>
        private static readonly ConditionalWeakTable<Character, StrongBox<double>> firstSeenDead = new ConditionalWeakTable<Character, StrongBox<double>>();

        private readonly AIObjectiveJanitor janitor;

        /// <summary>The body the janitor is currently dragging, if any.</summary>
        public Character? CarriedBody => (CurrentSubObjective as AIObjectiveJanitorDisposeCorpse)?.IsDragging == true
            ? ((AIObjectiveJanitorDisposeCorpse)CurrentSubObjective).Corpse
            : null;

        public AIObjectiveJanitorDisposeCorpses(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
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
            //don't get pulled away from a body halfway through dragging it
            Priority = CarriedBody != null ? AIObjectiveJanitor.CarryingBodyPriority :
                Targets.Any() ? AIObjectiveJanitor.CorpsePriority : 0.0f;
            return Priority;
        }

        protected override float GetTargetPriority() => Targets.Any() ? 100.0f : 0.0f;

        protected override IEnumerable<Character> GetList() => Character.CharacterList;

        /// <summary>The game's target search, timed for janitorperf.</summary>
        protected override void FindTargets()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            base.FindTargets();
        }

        protected override bool IsValidTarget(Character corpse)
        {
            if (corpse.Removed || !corpse.IsDead || corpse == character) { return false; }
            if (character.Submarine == null || corpse.Submarine != character.Submarine || corpse.CurrentHull == null) { return false; }
            if (!corpse.EnableDespawn) { return false; }
            if (!IsDisposableKind(corpse)) { return false; }
            //someone else is handling the body, or it's already in a deconstructor
            if (corpse.SelectedBy != null && corpse.SelectedBy != character) { return false; }
            if (corpse.SelectedItem != null) { return false; }
            if (JanitorClaims.IsClaimedByOther(corpse, character)) { return false; }
            if (corpse.CurrentHull.FireSources.Any()) { return false; }
            if (HumanAIController.UnsafeHulls.Contains(corpse.CurrentHull)) { return false; }
            if (RoomExits.IsTrap(corpse.CurrentHull, character)) { return false; }

            var deathTime = firstSeenDead.GetValue(corpse, _ => new StrongBox<double>(Timing.TotalTime));
            return Timing.TotalTime - deathTime.Value >= janitor.Config.CorpseGracePeriod;
        }

        /// <summary>
        /// Creatures are always fair game. Humans only if they were hostile (never the crew or the outpost's own people),
        /// and pets only if the server allows it.
        /// </summary>
        private bool IsDisposableKind(Character corpse)
        {
            if (corpse.IsPet)
            {
                return JanitorPlugin.DisposePetCorpses?.Value ?? false;
            }
            if (corpse.IsHuman)
            {
                if (!(JanitorPlugin.DisposeHumanCorpses?.Value ?? true)) { return false; }
                if (corpse.TeamID is CharacterTeamType.Team1 or CharacterTeamType.Team2) { return false; }
                if (corpse.TeamID == character.TeamID && !corpse.IsInstigator) { return false; }
                if (corpse.IsPlayer) { return false; }
                return true;
            }
            return true;
        }

        protected override AIObjective ObjectiveConstructor(Character target)
            => new AIObjectiveJanitorDisposeCorpse(character, objectiveManager, janitor, target) { SourceObjective = this };

        protected override void OnObjectiveCompleted(AIObjective objective, Character target) { }

        public override void OnDeselected()
        {
            base.OnDeselected();
            if (CarriedBody is Character body && character.SelectedCharacter == body)
            {
                character.DeselectCharacter();
            }
        }
    }

    /// <summary>
    /// Hauls one body away: walks to it, grabs it, drags it to a deconstructor with room (if the body fits and the server
    /// allows it) or to the janitor's station, and gets rid of it there. If the way is blocked or the drag takes too long,
    /// the janitor bags the body up where it is instead.
    /// </summary>
    public sealed class AIObjectiveJanitorDisposeCorpse : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor dispose corpse".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => true;
        protected override bool RequireBothHandsAvailable => true;

        private const float CloseEnoughToGrab = 100.0f;
        private const float BaggingTime = 4.0f;
        private const float GiveUpReachingTime = 60.0f;

        private readonly AIObjectiveJanitor janitor;
        private readonly Character corpse;

        private AIObjectiveGoTo? goToObjective;
        private Item? destination;
        private bool destinationIsDeconstructor;
        private bool disposeInPlace;
        private float reachTime, dragTime, baggingTimer;
        /// <summary>The deconstructor the body was just put in; it's started once the body appears in its input slots.</summary>
        private Deconstructor? deconstructorToStart;
        private float deconstructorWaitTimer;

        public Character Corpse => corpse;
        public bool IsDragging => character.SelectedCharacter == corpse;

        public AIObjectiveJanitorDisposeCorpse(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor, Character corpse)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
            this.corpse = corpse;
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            float distanceFactor = GetDistanceFactor(corpse.WorldPosition, factorAtMaxDistance: 0.1f, maxDistance: 5000.0f);
            Priority = 10.0f + 40.0f * distanceFactor + (IsDragging ? 50.0f : 0.0f);
            return Priority;
        }

        protected override bool CheckObjectiveState()
            => corpse.Removed || !corpse.IsDead || (corpse.SelectedItem != null && deconstructorToStart == null);

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            //another janitor got to it first: wait for the duty to drop this job at its next look around
            if (!JanitorClaims.Claim(corpse, character)) { SteeringManager.Reset(); return; }

            if (deconstructorToStart != null)
            {
                StartDeconstructor(deltaTime);
                return;
            }

            if (disposeInPlace)
            {
                BagUp(deltaTime);
                return;
            }

            if (!IsDragging)
            {
                if (corpse.SelectedBy != null && corpse.SelectedBy != character)
                {
                    //someone else grabbed it
                    Abandon = true;
                    return;
                }
                if (!character.CanInteractWith(corpse))
                {
                    RetargetGoTo(corpse);
                    TryAddSubObjective(ref goToObjective,
                        () => new AIObjectiveGoTo(corpse, character, objectiveManager)
                        {
                            CloseEnough = CloseEnoughToGrab,
                            DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachTarget,
                            TargetName = corpse.DisplayName,
                            SpeakIfFails = false
                        },
                        onAbandon: () => Abandon = true,
                        onCompleted: () => RemoveSubObjective(ref goToObjective));
                    return;
                }
                RemoveSubObjective(ref goToObjective);
                character.SelectCharacter(corpse);
                ChooseDestination();
                JanitorUtils.Speak(character, "janitor.dialog.haulingbody", "Another one for the chute.", minInterval: 120.0f);
                return;
            }

            //already holding the body (e.g. picking up where we left off after an interruption)
            if (destination == null || destination.Removed) { ChooseDestination(); }
            if (destination == null || destination.Removed || dragTime > janitor.Config.MaxDragTime)
            {
                disposeInPlace = true;
                return;
            }

            if (!character.CanInteractWith(destination, out _, checkLinked: false))
            {
                RetargetGoTo(destination);
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(destination, character, objectiveManager)
                    {
                        DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachTarget,
                        TargetName = destination.Name,
                        SpeakIfFails = false,
                        //keep hauling the body all the way there
                        requiredCondition = () => IsDragging
                    },
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goToObjective);
                        disposeInPlace = true;
                    },
                    onCompleted: () => RemoveSubObjective(ref goToObjective));
                return;
            }

            RemoveSubObjective(ref goToObjective);
            if (destinationIsDeconstructor && TryPutInDeconstructor())
            {
                return;
            }
            //at the station (or the deconstructor refused the body): down the chute
            disposeInPlace = true;
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            //only the job the janitor is on counts down (see AIObjectiveJanitor.IsDoing). Checked out here, as every job waiting its
            //turn is updated every frame too: the safety wrapper's closure is only made in TickTimersSafely, for the one job in progress
            if (janitor.IsDoing(this))
            {
                //also while walking there, when Act doesn't run
                JanitorClaims.Claim(corpse, character);
                TickTimersSafely(deltaTime);
            }
        }

        private void TickTimersSafely(float deltaTime) => JanitorSafety.Run(this, () => TickTimers(deltaTime));

        private void TickTimers(float deltaTime)
        {
            if (Abandon || IsCompleted || disposeInPlace || deconstructorToStart != null) { return; }
            //timers tick here rather than in Act, which doesn't run while walking somewhere
            if (IsDragging)
            {
                dragTime += deltaTime;
                if (dragTime > janitor.Config.MaxDragTime)
                {
                    //taking too long: stop and bag the body up right here
                    RemoveSubObjective(ref goToObjective);
                    disposeInPlace = true;
                }
            }
            else
            {
                reachTime += deltaTime;
                if (reachTime > GiveUpReachingTime) { Abandon = true; }
            }
        }

        /// <summary>Drops the current movement sub-objective if it's heading somewhere else than <paramref name="target"/>.</summary>
        private void RetargetGoTo(ISpatialEntity target)
        {
            if (goToObjective != null && goToObjective.Target != target)
            {
                RemoveSubObjective(ref goToObjective);
            }
        }

        /// <summary>Prefer an empty deconstructor (turns the body into materials), otherwise the janitor's station.</summary>
        private void ChooseDestination()
        {
            destination = janitor.Station;
            destinationIsDeconstructor = false;
            if (!(JanitorPlugin.UseDeconstructors?.Value ?? true)) { return; }
            if (!corpse.IsContainable || corpse.AnimController.RagdollParams.CanEnterSubmarine != CanEnterSubmarine.True) { return; }

            Item? best = null;
            float bestDist = float.MaxValue;
            foreach (Item item in character.Submarine?.GetItems(alsoFromConnectedSubs: false) ?? Enumerable.Empty<Item>())
            {
                if (item.Removed || item.CurrentHull == null || item.NonInteractable) { continue; }
                var deconstructor = item.GetComponent<Deconstructor>();
                if (deconstructor == null || deconstructor.InputContainer == null) { continue; }
                if (item.GetComponent<Controller>() is not { AllowPuttingInOtherCharacters: true } controller) { continue; }
                //only use an empty deconstructor, so starting it doesn't take apart anything the crew put in there
                if (controller.User != null || !deconstructor.InputContainer.Inventory.IsEmpty()) { continue; }
                if (!item.IsInteractable(character)) { continue; }
                float dist = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = item;
                }
            }
            if (best != null)
            {
                destination = best;
                destinationIsDeconstructor = true;
            }
        }

        private bool TryPutInDeconstructor()
        {
            if (destination == null || !JanitorUtils.HasAuthority) { return false; }
            //interacting with the deconstructor while dragging someone puts them in (the same thing a player does)
            destination.TryInteract(character, forceSelectKey: true);
            bool inside = corpse.SelectedItem == destination;
            character.DeselectCharacter();
            if (character.SelectedItem == destination) { character.SelectedItem = null; }
            if (!inside) { return false; }
            deconstructorToStart = destination.GetComponent<Deconstructor>();
            deconstructorWaitTimer = 0.0f;
            JanitorUtils.Speak(character, "janitor.dialog.deconstructbody", "Into the deconstructor. At least we'll get something out of it.", minInterval: 180.0f);
            return true;
        }

        /// <summary>
        /// The body only shows up in the deconstructor's input slots a moment after it's put in (the game spawns a placeholder
        /// item for it), and a deconstructor with nothing in it switches itself straight back off, so wait for it before starting.
        /// </summary>
        private void StartDeconstructor(float deltaTime)
        {
            deconstructorWaitTimer += deltaTime;
            if (deconstructorToStart == null || deconstructorToStart.Item.Removed || deconstructorWaitTimer > 5.0f)
            {
                //the body is in the deconstructor either way, the crew can start it themselves
                deconstructorToStart = null;
                IsCompleted = true;
                return;
            }
            if (deconstructorToStart.InputContainer.Inventory.IsEmpty()) { return; }
            deconstructorToStart.SetActive(true, character, createNetworkEvent: true);
            deconstructorToStart = null;
            IsCompleted = true;
        }

        private void BagUp(float deltaTime)
        {
            if (!character.CanInteractWith(corpse))
            {
                //we let go of it somewhere along the way, walk back to it
                RetargetGoTo(corpse);
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(corpse, character, objectiveManager) { CloseEnough = CloseEnoughToGrab, SpeakIfFails = false },
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref goToObjective));
                return;
            }
            RemoveSubObjective(ref goToObjective);
            SteeringManager.Reset();
            if (character.AnimController is HumanoidAnimController { InWater: false } humanoid)
            {
                humanoid.Crouch();
            }
            character.AnimController.UpdateUseItem(allowMovement: false, corpse.WorldPosition, handMoveAmount: new Vector2(0.5f, 0.25f));

            baggingTimer += deltaTime;
            if (baggingTimer < BaggingTime) { return; }

            character.DeselectCharacter();
            JanitorUtils.DisposeOfBody(corpse);
            IsCompleted = true;
        }

        protected override void OnCompleted()
        {
            base.OnCompleted();
            Release();
        }

        protected override void OnAbandon()
        {
            base.OnAbandon();
            Release();
        }

        private void Release()
        {
            JanitorClaims.Release(corpse, character);
            if (character.SelectedCharacter == corpse) { character.DeselectCharacter(); }
            SteeringManager?.Reset();
        }

        public override void Reset()
        {
            base.Reset();
            goToObjective = null;
            reachTime = dragTime = baggingTimer = 0.0f;
            disposeInPlace = false;
            destination = null;
            deconstructorToStart = null;
            if (character.SelectedCharacter == corpse) { character.DeselectCharacter(); }
        }
    }
}
