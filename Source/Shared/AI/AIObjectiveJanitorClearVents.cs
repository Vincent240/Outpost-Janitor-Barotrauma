#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Finds vents infested by scurrywags in the janitor's outpost and burns the infestations out.
    /// </summary>
    public sealed class AIObjectiveJanitorClearVents : AIObjectiveLoop<Item>
    {
        public override Identifier Identifier { get; set; } = "janitor clear vents".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireReports => false;
        /// <summary>Only forget the targets we gave up on; don't reset (and interrupt) the job in progress.</summary>
        protected override bool ResetWhenClearingIgnoreList => false;
        protected override float IgnoreListClearInterval => 45.0f;
        protected override float TargetUpdateTimeMultiplier => 3.0f;

        /// <summary>Don't walk into a room with this many live pests — scurrywags only attack in larger groups.</summary>
        internal const int MaxPestsInRoom = 3;

        private readonly AIObjectiveJanitor janitor;

        public AIObjectiveJanitorClearVents(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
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
            Priority = Targets.Any() && janitor.CanUseVentTool ? AIObjectiveJanitor.VentPriority : 0.0f;
            return Priority;
        }

        protected override float GetTargetPriority() => Targets.Any() ? 100.0f : 0.0f;

        protected override IEnumerable<Item> GetList()
            => character.Submarine is Submarine sub ? VentHelper.GetVentItems(sub) : Enumerable.Empty<Item>();

        /// <summary>The game's target search, timed for janitorperf.</summary>
        protected override void FindTargets()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            base.FindTargets();
        }

        protected override bool IsValidTarget(Item item)
        {
            if (item.Removed || item.CurrentHull == null) { return false; }
            if (item.Submarine == null || item.Submarine != character.Submarine) { return false; }
            if (VentHelper.GetVent(item) is not ItemComponent vent || !VentHelper.IsInfested(vent)) { return false; }
            if (JanitorClaims.IsClaimedByOther(item, character)) { return false; }
            if (item.CurrentHull.FireSources.Any()) { return false; }
            if (CountPests(character, item.CurrentHull) >= MaxPestsInRoom) { return false; }
            return !RoomExits.IsTrap(item.CurrentHull, character);
        }

        internal static int CountPests(Character character, Hull hull)
            => Character.CharacterList.Count(c =>
                c != character && c.CurrentHull == hull && !c.IsDead && HumanAIController.IsActive(c) && !HumanAIController.IsFriendly(character, c));

        protected override AIObjective ObjectiveConstructor(Item target)
            => new AIObjectiveJanitorClearVent(character, objectiveManager, janitor, target) { SourceObjective = this };

        protected override void OnObjectiveCompleted(AIObjective objective, Item target) { }
    }

    /// <summary>
    /// Burns out a single infested vent: fetches a welding tool (and fuel), walks within reach, aims and fires
    /// until the infestation is gone. The vent itself takes the damage through the game's normal repair tool logic.
    /// </summary>
    public sealed class AIObjectiveJanitorClearVent : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor clear vent".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireOneHandAvailable => true;

        private const float GiveUpTime = 90.0f;
        /// <summary>If the infestation doesn't shrink after this many seconds of firing, the tool's ray is probably missing the vent.</summary>
        private const float NoProgressFallbackTime = 3.0f;
        /// <summary>If the vent still isn't clear after this long with the fallback on, the infestation is removed outright.</summary>
        /// <summary>A vent that's hit properly is clear well within this.</summary>
        private const float MaxFiringTime = 15.0f;
        private const float FallbackClearTime = 10.0f;
        private const float FallbackFireDamage = 10.0f;
        /// <summary>From how far a vent in a room without waypoints is cleared (the rooms around it are just beyond a welder's reach).</summary>
        private const float ReachIntoShaft = 350.0f;
        /// <summary>How long a welder may try to get pointed at the vent before it's used anyway.</summary>
        private const float MaxAimTime = 2.0f;

        private readonly AIObjectiveJanitor janitor;
        private readonly Item ventItem;
        private readonly ItemComponent? vent;

        private AIObjectiveGetItem? getToolObjective;
        private AIObjectiveContainItem? refuelObjective;
        private AIObjectiveGoTo? goToObjective;

        private float timeSpent, noProgressTime, fallbackTime, sinTime, doorwayTime, aimTime, firingTime;
        private float lastProgress = float.MaxValue;
        /// <summary>
        /// Once the spray has been missing, the fallback stays on until the vent is clear. (It used to switch off as soon as the
        /// infestation shrank at all, so it only worked one frame every few seconds, slower than the nest grows back: the janitor
        /// was left spraying the same spot until they gave up.)
        /// </summary>
        private bool fallbackActive;

        public Item Vent => ventItem;

        public AIObjectiveJanitorClearVent(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor, Item ventItem)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
            this.ventItem = ventItem;
            vent = VentHelper.GetVent(ventItem);
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            float distanceFactor = GetDistanceFactor(ventItem.WorldPosition, factorAtMaxDistance: 0.1f, maxDistance: 5000.0f);
            bool isCurrent = SourceObjective?.CurrentSubObjective == this;
            Priority = 10.0f + 40.0f * distanceFactor + (isCurrent ? 20.0f : 0.0f);
            return Priority;
        }

        protected override bool CheckObjectiveState()
            => ventItem.Removed || vent == null || !VentHelper.IsInfested(vent);

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            if (vent == null) { Abandon = true; return; }
            //another janitor got to it first: wait for the duty to drop this job at its next look around
            if (!JanitorClaims.Claim(ventItem, character)) { SteeringManager.Reset(); return; }

            if (ventItem.CurrentHull != null && AIObjectiveJanitorClearVents.CountPests(character, ventItem.CurrentHull) >= AIObjectiveJanitorClearVents.MaxPestsInRoom)
            {
                Abandon = true;
                return;
            }

            Item? tool = FindTool();
            if (tool == null)
            {
                TryAddSubObjective(ref getToolObjective,
                    () => new AIObjectiveGetItem(character, janitor.Config.VentToolIdentifiers, objectiveManager, equip: true)
                    {
                        ItemFilter = IsUsableTool,
                        //tools earlier in the list first (pesticide before a welder), and the station's locker before the rest of the outpost
                        GetItemPriority = it => ToolPreference(it) * (it.Container == janitor.Station ? 10.0f : 1.0f),
                        SpeakIfFails = false
                    },
                    onAbandon: () =>
                    {
                        janitor.ReportMissingVentTool();
                        Abandon = true;
                    },
                    onCompleted: () => RemoveSubObjective(ref getToolObjective));
                return;
            }

            //pesticide cans hold their own pesticide; welders need a fuel tank
            bool isPesticide = PestHelper.IsPesticideSprayer(tool, janitor.Config);
            if (!isPesticide && tool.OwnInventory != null && tool.OwnInventory.AllItems.None(i => i.HasTag(Tags.WeldingFuel) && i.Condition > 0.0f))
            {
                var container = tool.GetComponent<ItemContainer>();
                if (container != null)
                {
                    TryAddSubObjective(ref refuelObjective,
                        () => new AIObjectiveContainItem(character, Tags.WeldingFuel, container, objectiveManager) { RemoveExisting = true },
                        onAbandon: () =>
                        {
                            janitor.ReportMissingVentTool();
                            Abandon = true;
                        },
                        onCompleted: () => RemoveSubObjective(ref refuelObjective));
                    return;
                }
            }

            if (!character.HasEquippedItem(tool))
            {
                TryAddSubObjective(ref getToolObjective,
                    () => new AIObjectiveGetItem(character, tool, objectiveManager, equip: true),
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref getToolObjective));
                return;
            }

            var repairTool = tool.GetComponent<RepairTool>()!;
            float reach = repairTool.CalculateReach(character);
            Vector2 toVent = ventItem.WorldPosition - character.AnimController.AimSourceWorldPos;
            //nobody can walk up to a vent in a room without waypoints (a bit of ladder shaft between two hatches): it's done from the next room
            if (!RoomHasWaypoints) { reach = Math.Max(reach, ReachIntoShaft); }
            bool inRange = toVent.LengthSquared() < reach * reach * 0.8f && HasClearView();
            if (!inRange)
            {
                //head for the vent's position rather than the vent item itself: walking to an item only counts as
                //arriving once the character can interact with it, which you can't do with a vent
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(new OrderTarget(ventItem.WorldPosition, ventItem.CurrentHull), character, objectiveManager)
                    {
                        UseDistanceRelativeToAimSourcePos = true,
                        CloseEnough = reach * 0.7f,
                        //near isn't enough: the vent may be on the other side of a wall (the janitor used to stand there, "arriving"
                        //again and again, until they gave up). Walk on into its room.
                        requiredCondition = HasClearView,
                        endNodeFilter = InVentRoomFilter(),
                        DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachTarget,
                        TargetName = ventItem.Name,
                        SpeakIfFails = false
                    },
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref goToObjective));
                return;
            }
            RemoveSubObjective(ref goToObjective);
            //don't work from a doorway (blocking it): step into the vent's room first
            if (doorwayTime < JanitorUtils.MaxDoorwayStepTime &&
                JanitorUtils.StepOutOfDoorway(character, ventItem.CurrentHull?.WorldPosition ?? ventItem.WorldPosition, deltaTime))
            {
                doorwayTime += deltaTime;
                return;
            }
            SteeringManager.Reset();

            if (character.AnimController is HumanoidAnimController { InWater: false } humanoid &&
                Math.Abs(toVent.X) < 100.0f && toVent.Y < 0.0f)
            {
                humanoid.Crouch();
            }

            //aim at the vent, with a slight sweep like the game's own repair AI
            sinTime += deltaTime * 5.0f;
            character.CursorPosition = JanitorUtils.ToCursorPosition(character, ventItem.WorldPosition);
            if (tool.body != null)
            {
                character.CursorPosition += VectorExtensions.Forward(tool.body.TransformedRotation + MathF.Sin(sinTime) / 4, toVent.Length() / 2);
            }
            if (tool.RequireAimToUse)
            {
                character.SetInput(InputType.Aim, hit: false, held: true);
            }

            //standing right at the vent, a welder may never come to point at it: after a moment of aiming, fire anyway (if the flame
            //misses, the fallback below does the work, but only while firing)
            bool aimed = isPesticide || IsFacingTarget(tool);
            aimTime = aimed ? 0.0f : aimTime + deltaTime;

            bool firing = false;
            //a pesticide can keeps spraying (unless it would dose someone with psychosis);
            //a welder waits until it faces the vent (see above) with nobody in the way
            if (isPesticide ? !PestHelper.WouldDosePeople(tool, character) : ((aimed || aimTime > MaxAimTime) && !WouldHitFriendly(tool)))
            {
                //holding the trigger makes the game use the tool, which damages whatever the ray hits (the vent)
                character.SetInput(InputType.Shoot, hit: false, held: true);
                firing = true;
            }

            if (firing && JanitorUtils.HasAuthority)
            {
                float progress = VentHelper.GetProgress(vent);
                noProgressTime = progress < lastProgress - 0.0001f ? 0.0f : noProgressTime + deltaTime;
                lastProgress = progress;
                firingTime += deltaTime;
                //a flame that only grazes the vent now and then makes progress too, but never enough
                if (noProgressTime > NoProgressFallbackTime || firingTime > MaxFiringTime) { fallbackActive = true; }
                if (fallbackActive)
                {
                    VentHelper.ApplyDamage(vent, repairTool.FireDamage > 0.0f ? repairTool.FireDamage : FallbackFireDamage, deltaTime);
                    fallbackTime += deltaTime;
                    if (fallbackTime > FallbackClearTime) { VentHelper.RemoveInfestation(vent); }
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
                JanitorClaims.Claim(ventItem, character);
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

        /// <summary>The most preferred usable tool the janitor is carrying (a can with pesticide left before a welder).</summary>
        private Item? FindTool()
        {
            Item? best = null;
            float bestPreference = 0.0f;
            foreach (Item it in character.Inventory.FindAllItems(IsUsableTool, recursive: true))
            {
                float preference = ToolPreference(it);
                if (preference > bestPreference) { best = it; bestPreference = preference; }
            }
            return best;
        }

        /// <summary>A vent tool from the station's list that can still be used (pesticide cans empty as they spray).</summary>
        private bool IsUsableTool(Item it)
            => it.Condition > 0.0f &&
               it.GetComponent<RepairTool>() != null &&
               janitor.Config.VentToolIdentifiers.Any(id => it.Prefab.Identifier == id || it.HasTag(id));

        /// <summary>Higher for tools earlier in the station's VentTools list.</summary>
        private float ToolPreference(Item it)
        {
            var ids = janitor.Config.VentToolIdentifiers;
            for (int i = 0; i < ids.Length; i++)
            {
                if (it.Prefab.Identifier == ids[i] || it.HasTag(ids[i])) { return ids.Length - i; }
            }
            return 0.0f;
        }

        /// <summary>Can the janitor get at the vent from here: do they see it, or are they at least in its room (if that can be walked into)?</summary>
        private bool HasClearView() => !RoomHasWaypoints || JanitorUtils.IsInHull(character, ventItem.CurrentHull) || character.CanSeeTarget(ventItem);

        /// <summary>Makes a path end in the vent's own room, not at whichever waypoint is nearest through the wall (null if the room has none).</summary>
        private Func<PathNode, bool>? InVentRoomFilter()
        {
            if (!RoomHasWaypoints || ventItem.CurrentHull is not Hull room) { return null; }
            return node => node.Waypoint.CurrentHull == room;
        }

        private bool? roomHasWaypoints;
        private bool RoomHasWaypoints => roomHasWaypoints ??= WayPoint.WayPointList.Any(w => w.CurrentHull == ventItem.CurrentHull);

        private bool IsFacingTarget(Item tool)
        {
            if (tool.body == null) { return true; }
            Vector2 fromToolToVent = ventItem.WorldPosition - tool.WorldPosition;
            return VectorExtensions.Angle(VectorExtensions.Forward(tool.body.TransformedRotation), fromToolToVent) < MathHelper.PiOver4;
        }

        private bool WouldHitFriendly(Item tool)
            => Submarine.PickBodies(tool.SimPosition, ventItem.SimPosition, collisionCategory: Physics.CollisionCharacter)
                .Any(body => body.UserData is Character c && c != character && HumanAIController.IsFriendly(character, c));

        protected override void OnCompleted()
        {
            base.OnCompleted();
            JanitorClaims.Release(ventItem, character);
            JanitorUtils.Speak(character, "janitor.dialog.ventcleared", "That's the last of the nest in this vent.");
        }

        protected override void OnAbandon()
        {
            base.OnAbandon();
            JanitorClaims.Release(ventItem, character);
            SteeringManager?.Reset();
        }

        public override void Reset()
        {
            base.Reset();
            getToolObjective = null;
            refuelObjective = null;
            goToObjective = null;
            timeSpent = noProgressTime = 0.0f;
            lastProgress = float.MaxValue;
            fallbackActive = false;
            fallbackTime = doorwayTime = 0.0f;
        }
    }
}
