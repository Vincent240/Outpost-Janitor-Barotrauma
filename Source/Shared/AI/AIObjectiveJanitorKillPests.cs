#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// The janitor's most urgent duty: hunts down live scurrywags (and any other outpost pests) in the outpost
    /// and sprays them with pesticide. The pesticide only hurts pests, so it's safe to spray past people.
    /// </summary>
    public sealed class AIObjectiveJanitorKillPests : AIObjectiveLoop<Character>
    {
        public override Identifier Identifier { get; set; } = "janitor kill pests".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireReports => false;
        /// <summary>Only forget the pests we gave up on; don't reset (and interrupt) the chase in progress.</summary>
        protected override bool ResetWhenClearingIgnoreList => false;
        protected override float IgnoreListClearInterval => 20.0f;

        private readonly AIObjectiveJanitor janitor;

        public AIObjectiveJanitorKillPests(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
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
            Priority = Targets.Any() && janitor.CanUsePesticide ? AIObjectiveJanitor.PestPriority : 0.0f;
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

        protected override bool IsValidTarget(Character pest)
            => IsReachablePest(pest) && !RoomExits.IsTrap(pest.CurrentHull, character);

        private bool IsReachablePest(Character pest)
        {
            if (pest.Removed || pest.IsDead || pest == character) { return false; }
            if (!PestHelper.IsPest(pest)) { return false; }
            if (character.Submarine == null || pest.Submarine != character.Submarine || pest.CurrentHull == null) { return false; }
            if (JanitorClaims.IsClaimedByOther(pest, character)) { return false; }
            //a fire will take care of them, and the janitor shouldn't run into it
            if (pest.CurrentHull.FireSources.Any()) { return false; }
            return true;
        }

        /// <summary>
        /// Can this duty deal with the pest (or is another janitor already on it)? One in a room the janitor couldn't get out of counts
        /// too: otherwise the game's own combat behavior would send them in after it.
        /// </summary>
        internal bool CanHandle(Character pest) => IsReachablePest(pest) || JanitorClaims.IsClaimedByOther(pest, character);

        protected override AIObjective ObjectiveConstructor(Character target)
            => new AIObjectiveJanitorKillPest(character, objectiveManager, janitor, target) { SourceObjective = this };

        protected override void OnObjectiveCompleted(AIObjective objective, Character target) { }
    }

    /// <summary>
    /// Kills one pest: fetches a pesticide can with some pesticide left (from the station's locker first),
    /// chases the pest down and sprays it until it's dead. When the can runs dry, it fetches another one.
    /// </summary>
    public sealed class AIObjectiveJanitorKillPest : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor kill pest".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        private const float GiveUpTime = 30.0f;
        /// <summary>If the pest doesn't get hurt after this many seconds of spraying it in plain view, the ray is missing it.</summary>
        private const float NoDamageFallbackTime = 1.5f;
        /// <summary>If the pest still isn't dead after this long with the fallback on, it's killed outright.</summary>
        private const float FallbackKillTime = 3.0f;

        private readonly AIObjectiveJanitor janitor;
        private readonly Character pest;

        private AIObjectiveGetItem? getToolObjective;
        private AIObjectiveGoTo? goToObjective;

        private float timeSpent, noDamageTime, fallbackTime, doorwayTime;
        private float lastVitality = float.MaxValue;
        /// <summary>
        /// Once the spray has been missing, the fallback stays on until the pest is dead. (It used to switch off as soon as the
        /// pest took any damage, which meant one frame of damage every couple of seconds: the janitor kept spraying one spot.)
        /// </summary>
        private bool fallbackActive;

        public Character Pest => pest;

        public AIObjectiveJanitorKillPest(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor, Character pest)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
            this.pest = pest;
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            //nearest pest first, but don't flip-flop between two that are about as close
            float distanceFactor = GetDistanceFactor(pest.WorldPosition, factorAtMaxDistance: 0.1f, maxDistance: 4000.0f);
            bool isCurrent = SourceObjective?.CurrentSubObjective == this;
            Priority = 10.0f + 40.0f * distanceFactor + (isCurrent ? 15.0f : 0.0f);
            return Priority;
        }

        protected override bool CheckObjectiveState() => pest.Removed || pest.IsDead;

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            //another janitor got to it first: wait for the duty to drop this job at its next look around
            if (!JanitorClaims.Claim(pest, character)) { SteeringManager.Reset(); return; }
            var config = janitor.Config;

            //use a can that still has some pesticide in it; an empty one in hand is pushed into the inventory when a full one is equipped
            Item? tool = character.Inventory.FindItem(it => PestHelper.IsPesticideSprayer(it, config) && PestHelper.HasPesticideLeft(it), recursive: true);
            if (tool == null)
            {
                TryAddSubObjective(ref getToolObjective,
                    () => new AIObjectiveGetItem(character, config.PesticideSprayerIdentifiers, objectiveManager, equip: true)
                    {
                        ItemFilter = it => it.GetComponent<RepairTool>() != null && PestHelper.HasPesticideLeft(it),
                        GetItemPriority = it => it.Container == janitor.Station ? 10.0f : 1.0f,
                        SpeakIfFails = false
                    },
                    onAbandon: () =>
                    {
                        janitor.ReportMissingPesticide();
                        Abandon = true;
                    },
                    onCompleted: () => RemoveSubObjective(ref getToolObjective));
                return;
            }

            if (!character.HasEquippedItem(tool))
            {
                TryAddSubObjective(ref getToolObjective,
                    () => new AIObjectiveGetItem(character, tool, objectiveManager, equip: true),
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref getToolObjective));
                return;
            }

            JanitorUtils.Speak(character, "janitor.dialog.pests", "Scurrywags! Hold still, you little pests...", minInterval: 120.0f);

            var repairTool = tool.GetComponent<RepairTool>()!;
            float reach = repairTool.CalculateReach(character);
            Vector2 toPest = pest.WorldPosition - character.AnimController.AimSourceWorldPos;
            bool inRange = toPest.LengthSquared() < reach * reach * 0.7f && character.CanSeeTarget(pest);
            if (!inRange)
            {
                //chase the pest itself (not where it was), so the path follows it as it runs
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(pest, character, objectiveManager)
                    {
                        UseDistanceRelativeToAimSourcePos = true,
                        CloseEnough = reach * 0.6f,
                        DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachTarget,
                        TargetName = pest.DisplayName,
                        SpeakIfFails = false
                    },
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref goToObjective));
                return;
            }
            RemoveSubObjective(ref goToObjective);
            //don't spray from a doorway (blocking it): step through first, towards the pest
            if (doorwayTime < JanitorUtils.MaxDoorwayStepTime && JanitorUtils.StepOutOfDoorway(character, pest.WorldPosition, deltaTime))
            {
                doorwayTime += deltaTime;
                return;
            }
            SteeringManager.Reset();

            //scurrywags scuttle along the floor: crouch to get the nozzle down to them when they're close
            if (character.AnimController is HumanoidAnimController { InWater: false } humanoid &&
                Math.Abs(toPest.X) < 200.0f && toPest.Y < -40.0f)
            {
                humanoid.Crouch();
            }

            character.CursorPosition = JanitorUtils.ToCursorPosition(character, pest.WorldPosition);
            if (tool.RequireAimToUse)
            {
                character.SetInput(InputType.Aim, hit: false, held: true);
            }

            //the pesticide only kills pests, so keep spraying even while the arm is still swinging round;
            //but hold fire while someone's in the way if the spray would give them psychosis
            if (!PestHelper.WouldDosePeople(tool, character))
            {
                character.SetInput(InputType.Shoot, hit: false, held: true);
            }

            if (JanitorUtils.HasAuthority)
            {
                float vitality = pest.Vitality;
                noDamageTime = vitality < lastVitality - 0.01f ? 0.0f : noDamageTime + deltaTime;
                lastVitality = vitality;
                if (noDamageTime > NoDamageFallbackTime) { fallbackActive = true; }
                if (fallbackActive)
                {
                    PestHelper.ApplyFallbackDamage(pest, character, deltaTime);
                    fallbackTime += deltaTime;
                    if (fallbackTime > FallbackKillTime) { PestHelper.KillOutright(pest, character); }
                }
            }
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            //only the job the janitor is on counts down (see AIObjectiveJanitor.IsDoing). Checked out here, as every job waiting its
            //turn is updated every frame too: the safety wrapper's closure is only made in TickTimersSafely, for the one job in progress
            if (janitor.IsDoing(this))
            {
                //also while walking there, when Act doesn't run
                JanitorClaims.Claim(pest, character);
                TickTimersSafely(deltaTime);
            }
        }

        private void TickTimersSafely(float deltaTime) => JanitorSafety.Run(this, () => TickTimers(deltaTime));

        private void TickTimers(float deltaTime)
        {
            //ticks here rather than in Act, which doesn't run while walking somewhere
            timeSpent += deltaTime;
            if (timeSpent > GiveUpTime && !Abandon && !IsCompleted) { Abandon = true; }
        }

        protected override void OnCompleted()
        {
            base.OnCompleted();
            JanitorClaims.Release(pest, character);
            if (pest.IsDead)
            {
                JanitorUtils.Speak(character, "janitor.dialog.pestkilled", "Got one.", minInterval: 60.0f);
            }
        }

        protected override void OnAbandon()
        {
            base.OnAbandon();
            JanitorClaims.Release(pest, character);
            SteeringManager?.Reset();
        }

        public override void Reset()
        {
            base.Reset();
            getToolObjective = null;
            goToObjective = null;
            timeSpent = noDamageTime = fallbackTime = doorwayTime = 0.0f;
            lastVitality = float.MaxValue;
            fallbackActive = false;
        }
    }
}
