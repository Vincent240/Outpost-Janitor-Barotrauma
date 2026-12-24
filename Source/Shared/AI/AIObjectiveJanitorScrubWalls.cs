#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Finds grimy rooms in the outpost (the dirt Home &amp; Harbor outposts build up over time, plus blood, oil and other
    /// splatter) and scrubs them with a sprayer. Clean rooms are less likely to get their vents infested.
    /// </summary>
    public sealed class AIObjectiveJanitorScrubWalls : AIObjectiveLoop<Hull>
    {
        public override Identifier Identifier { get; set; } = "janitor scrub walls".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireReports => false;
        /// <summary>Only forget the targets we gave up on; don't reset (and interrupt) the job in progress.</summary>
        protected override bool ResetWhenClearingIgnoreList => false;
        protected override float IgnoreListClearInterval => 60.0f;
        protected override float TargetUpdateTimeMultiplier => 3.0f;

        /// <summary>How long a room is left alone after the janitor finished it but couldn't reach every spot.</summary>
        private const double RevisitCooldown = 300.0;
        /// <summary>How long a room is left alone after the janitor finished it completely (it can't get dirty again that fast).</summary>
        private const double CleanRevisitCooldown = 60.0;

        private readonly AIObjectiveJanitor janitor;
        private readonly Dictionary<Hull, double> revisitAfter = new Dictionary<Hull, double>();

        public AIObjectiveJanitorScrubWalls(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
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
            Priority = Targets.Any() && janitor.CanUseSprayer ? AIObjectiveJanitor.WallPriority : 0.0f;
            return Priority;
        }

        protected override float GetTargetPriority() => Targets.Any() ? 100.0f : 0.0f;

        protected override IEnumerable<Hull> GetList() => Hull.HullList;

        /// <summary>The game's target search, timed for janitorperf.</summary>
        protected override void FindTargets()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            base.FindTargets();
        }

        protected override bool IsValidTarget(Hull hull)
        {
            if (hull.Removed || hull.Submarine == null || hull.Submarine != character.Submarine) { return false; }
            if (!hull.SupportsPaintedColors) { return false; }
            if (revisitAfter.TryGetValue(hull, out double time) && Timing.TotalTime < time) { return false; }
            if (hull.FireSources.Any() || hull.WaterPercentage > 30.0f) { return false; }
            if (HumanAIController.UnsafeHulls.Contains(hull)) { return false; }
            if (JanitorClaims.IsClaimedByOther(hull, character)) { return false; }
            //only dirt the janitor can do something about: splatter that can't be scrubbed would send them back to the room forever
            //(any splatter that can be cleaned is enough; without any, the room's grime has to reach the minimum)
            if (GrimeHelper.CountCleanableDecals(hull) == 0 && hull.AverageDirtiness < janitor.Config.MinRoomDirtiness) { return false; }
            if (RoomExits.IsTrap(hull, character)) { return false; }
            return !JanitorUtils.AnyEnemiesIn(character, hull);
        }

        protected override AIObjective ObjectiveConstructor(Hull target)
            => new AIObjectiveJanitorScrubRoom(character, objectiveManager, janitor, target) { SourceObjective = this };

        protected override void OnObjectiveCompleted(AIObjective objective, Hull target)
        {
            //always wait a bit before coming back, so a room that only looks dirty can't keep the janitor walking back and forth
            bool leftovers = objective is AIObjectiveJanitorScrubRoom { LeftUnreachableGrime: true };
            revisitAfter[target] = Timing.TotalTime + (leftovers ? RevisitCooldown : CleanRevisitCooldown);
        }
    }

    /// <summary>
    /// Scrubs one room: gets a sprayer loaded with a cleaning liquid, then works through the room spot by spot — walks to a
    /// spot, sprays until every wall within <see cref="JanitorConfig.CleanRadius"/> (5 m) of them is clean, and moves on.
    /// Everything in that radius is cleaned while they spray, wherever the nozzle points, so a room takes only a few stops.
    ///
    /// The sprayer only cleans walls for the player holding it (the cleaning is driven by their cursor on their own machine),
    /// so a bot's sprayer would just make a pretty mist. The janitor therefore uses the sprayer for the looks (aiming,
    /// spraying, using up the liquid) while the cleaning itself is applied to the wall sections here, on the server or in
    /// single player, with the sprayer's own cleaning strength. Painted walls are left alone.
    /// </summary>
    public sealed class AIObjectiveJanitorScrubRoom : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor scrub room".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        protected override bool RequireOneHandAvailable => true;

        private const float GiveUpTime = 240.0f;
        /// <summary>The janitor moves on from a spot after this long, even if there's still something within reach.</summary>
        private const float MaxTimePerSpot = 20.0f;
        private const float SectionCleanThreshold = 0.005f;
        /// <summary>Roughly how far above a waypoint the character's shoulder (where the sprayer is held) is.</summary>
        private const float ShoulderHeight = 40.0f;
        /// <summary>How close (horizontally and vertically) to a spot's waypoint counts as standing on it.</summary>
        private const float SpotTolerance = 80.0f;

        private readonly AIObjectiveJanitor janitor;
        private readonly Hull hull;

        private AIObjectiveGetItem? getSprayerObjective;
        /// <summary>Where the janitor is pointing the sprayer: a dirty patch within reach, changed every so often (just for the looks).</summary>
        private Vector2? aimPoint;
        private float aimTimer, sprayTime, sweepTime;
        /// <summary>How long the janitor points at one patch before turning to another.</summary>
        private const float AimInterval = 1.2f;
        /// <summary>Spray for at least this long at each stop, even if it comes clean quicker, so it reads as work.</summary>
        private const float MinSprayTime = 1.0f;
        private AIObjectiveContainItem? loadLiquidObjective;
        private AIObjectiveGoTo? goToObjective;

        private WayPoint? currentSpot;
        /// <summary>Has the janitor got to <see cref="currentSpot"/>? Stays set until they move on to the next spot.</summary>
        private bool arrivedAtSpot;
        /// <summary>How long the janitor has spent stepping out of a doorway at the current spot.</summary>
        private float doorwayTime;
        private readonly HashSet<WayPoint> badSpots = new HashSet<WayPoint>();
        /// <summary>Patches that didn't come clean in time; left alone for the rest of this visit.</summary>
        private readonly HashSet<BackgroundSection> stubbornSections = new HashSet<BackgroundSection>();
        private float timeSpent, spotTime;
        private bool finished;

        /// <summary>
        /// The walls are cleaned in steps this far apart (by the time that has passed) rather than every frame: each step goes
        /// through a few thousand wall sections around the janitor, and the result is the same.
        /// </summary>
        private const float CleanInterval = 0.1f;
        private float uncleanedTime;
        /// <summary>How often the janitor checks the room for intruders while scrubbing.</summary>
        private const float EnemyCheckInterval = 0.5f;
        private float enemyCheckTimer;

        /// <summary>Did the janitor finish with some grime they couldn't get to (too high up, blocked, etc)?</summary>
        public bool LeftUnreachableGrime { get; private set; }

        public AIObjectiveJanitorScrubRoom(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor, Hull hull)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
            this.hull = hull;
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            float distanceFactor = hull == character.CurrentHull ? 1.0f :
                GetDistanceFactor(hull.WorldPosition, factorAtMaxDistance: 0.1f, maxDistance: 5000.0f);
            float dirtiness = MathHelper.Clamp(GrimeHelper.GetDirtiness(hull), 0.0f, 1.0f);
            bool isCurrent = SourceObjective?.CurrentSubObjective == this;
            Priority = 5.0f + 25.0f * distanceFactor + 20.0f * dirtiness + (isCurrent ? 20.0f : 0.0f);
            return Priority;
        }

        protected override bool CheckObjectiveState() => finished || hull.Removed;

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            //another janitor got to it first: wait for the duty to drop this job at its next look around
            if (!JanitorClaims.Claim(hull, character)) { SteeringManager.Reset(); return; }
            enemyCheckTimer -= deltaTime;
            if (enemyCheckTimer <= 0.0f)
            {
                enemyCheckTimer = EnemyCheckInterval;
                if (JanitorUtils.AnyEnemiesIn(character, hull))
                {
                    Abandon = true;
                    return;
                }
            }

            if (!PrepareSprayer(out _, out _)) { return; }
            float reach = janitor.Config.CleanRadius;

            if (currentSpot == null)
            {
                currentSpot = ChooseSpot(reach);
                aimPoint = null;
                spotTime = sprayTime = doorwayTime = uncleanedTime = 0.0f;
                arrivedAtSpot = false;
                if (currentSpot == null)
                {
                    //nothing left that we can reach
                    var splattered = GrimeHelper.GetSplatteredSections(hull);
                    LeftUnreachableGrime = GetDirtySections().Any() || stubbornSections.Any(s => IsSectionDirty(s, splattered));
                    finished = true;
                    return;
                }
            }

            //once the janitor has got to a spot, they stay there until it's done: checking "are we there" again every frame could
            //send them back and forth (or keep them standing still, if the walk counted as finished but the check didn't agree)
            if (!arrivedAtSpot && IsAtSpot(currentSpot)) { arrivedAtSpot = true; }
            if (!arrivedAtSpot)
            {
                WayPoint spot = currentSpot;
                if (goToObjective != null && goToObjective.Target != spot) { RemoveSubObjective(ref goToObjective); }
                TryAddSubObjective(ref goToObjective,
                    () => new AIObjectiveGoTo(spot, character, objectiveManager)
                    {
                        CloseEnough = SpotTolerance,
                        AlwaysUseEuclideanDistance = false,
                        SpeakIfFails = false
                    },
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref goToObjective);
                        badSpots.Add(spot);
                        currentSpot = null;
                    },
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref goToObjective);
                        if (currentSpot == spot) { arrivedAtSpot = true; }
                    });
                return;
            }
            RemoveSubObjective(ref goToObjective);

            spotTime += deltaTime;
            if (spotTime > MaxTimePerSpot)
            {
                badSpots.Add(currentSpot);
                currentSpot = null;
                return;
            }

            //don't stand in a doorway: step into the room first
            if (doorwayTime < JanitorUtils.MaxDoorwayStepTime && JanitorUtils.StepOutOfDoorway(character, hull.WorldPosition, deltaTime))
            {
                doorwayTime += deltaTime;
                return;
            }
            SteeringManager.Reset();

            SprayAround(deltaTime);
        }

        /// <summary>
        /// Sprays at the current spot. While the janitor sprays, every dirty patch of wall within the clean radius gets cleaned,
        /// wherever the nozzle points (the game's sprayer only cleans for the player holding it, so the cleaning is done here,
        /// on the server or in single player). The janitor still points the spray at dirty patches in turn, for the looks.
        /// When nothing within reach is dirty any more, they move on to the next spot.
        /// </summary>
        private void SprayAround(float deltaTime)
        {
            var config = janitor.Config;
            Vector2 center = character.WorldPosition;
            //right after walking through a door, the game may still have the janitor in the room they came from
            Hull? currentHull = JanitorUtils.IsInHull(character, hull) ? hull : character.CurrentHull;

            aimTimer -= deltaTime;
            if (aimPoint == null || aimTimer <= 0.0f)
            {
                aimTimer = AimInterval;
                aimPoint = PickAimPoint(center, currentHull, config);
            }
            //a gentle sweep around the patch
            sweepTime += deltaTime;
            Vector2 sweep = new Vector2((float)Math.Sin(sweepTime * 2.5f), (float)Math.Cos(sweepTime * 1.7f)) * 40.0f;
            Vector2 aim = aimPoint ?? center + new Vector2(character.AnimController.Dir * 200.0f, 40.0f);
            character.CursorPosition = JanitorUtils.ToCursorPosition(character, aim + sweep);
            character.SetInput(InputType.Aim, hit: false, held: true);
            //holding the trigger makes the game use the sprayer: the spray particles and the liquid consumption
            character.SetInput(InputType.Shoot, hit: false, held: true);
            sprayTime += deltaTime;

            //clean in steps (see CleanInterval), each one by the time since the last
            uncleanedTime += deltaTime;
            if (uncleanedTime < CleanInterval) { return; }
            int remaining = GrimeHelper.CleanAround(center, currentHull, config.CleanRadius, config.CleanRate, uncleanedTime, config.MinSectionGrime);
            uncleanedTime = 0.0f;
            if (remaining == 0 && sprayTime >= MinSprayTime)
            {
                //this spot is done, find the next one
                badSpots.Add(currentSpot!);
                currentSpot = null;
            }
        }

        /// <summary>A random dirty patch within reach to point the sprayer at, or null if there's none.</summary>
        private static Vector2? PickAimPoint(Vector2 center, Hull? currentHull, JanitorConfig config)
        {
            var splatterByHull = new Dictionary<Hull, HashSet<BackgroundSection>>();
            var dirty = new List<Vector2>();
            foreach (var (h, section) in GrimeHelper.GetSectionsAround(center, currentHull, config.CleanRadius))
            {
                if (!splatterByHull.TryGetValue(h, out var splattered)) { splatterByHull[h] = splattered = GrimeHelper.GetSplatteredSections(h); }
                if (GrimeHelper.NeedsCleaning(section, splattered, config.MinSectionGrime))
                {
                    dirty.Add(GrimeHelper.GetSectionCenterWorldPos(h, section));
                }
            }
            return dirty.Count == 0 ? null : dirty[Rand.Int(dirty.Count)];
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            //only the job the janitor is on counts down (see AIObjectiveJanitor.IsDoing). Checked out here, as every job waiting its
            //turn is updated every frame too: the safety wrapper's closure is only made in TickTimersSafely, for the one job in progress
            if (janitor.IsDoing(this))
            {
                //also while walking there, when Act doesn't run
                JanitorClaims.Claim(hull, character);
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

        /// <summary>Swaps the empty bottle (kept in the janitor's pockets for the trash) for a fresh one, from the station's locker first.</summary>
        private void ReloadLiquid(ItemContainer container, ImmutableHashSet<Identifier>? liquids = null)
        {
            if (loadLiquidObjective == null && JanitorUtils.HasAuthority)
            {
                foreach (Item empty in container.Inventory.AllItemsMod.Where(it => it.Condition <= 0.0f))
                {
                    character.Inventory.TryPutItem(empty, character, CharacterInventory.AnySlot);
                }
            }
            liquids ??= janitor.Config.CleaningLiquidIdentifiers.ToImmutableHashSet();
            Item? station = janitor.Station;
            TryAddSubObjective(ref loadLiquidObjective,
                () => new AIObjectiveContainItem(character, liquids, container, objectiveManager)
                {
                    RemoveExisting = true,
                    GetItemFetchPriority = it => it.Container != null && it.Container == station ? 10.0f : 1.0f
                },
                onAbandon: () =>
                {
                    janitor.ReportMissingCleaningLiquid();
                    Abandon = true;
                },
                onCompleted: () => RemoveSubObjective(ref loadLiquidObjective));
        }

        /// <summary>Makes sure the janitor is holding a sprayer loaded with a cleaning liquid. Returns false while still sorting that out.</summary>
        private bool PrepareSprayer(out Item? sprayerItem, out ItemComponent? sprayer)
        {
            sprayerItem = character.Inventory.FindItem(it => it.Condition > 0.0f && SprayerHelper.IsSprayer(it), recursive: true);
            sprayer = sprayerItem == null ? null : SprayerHelper.GetSprayer(sprayerItem);
            if (sprayerItem == null || sprayer == null)
            {
                TryAddSubObjective(ref getSprayerObjective,
                    () => new AIObjectiveGetItem(character, janitor.Config.SprayerIdentifiers, objectiveManager, equip: true)
                    {
                        ItemFilter = SprayerHelper.IsSprayer,
                        GetItemPriority = it => it.Container == janitor.Station ? 10.0f : 1.0f,
                        SpeakIfFails = false
                    },
                    onAbandon: () =>
                    {
                        janitor.ReportMissingSprayer();
                        Abandon = true;
                    },
                    onCompleted: () => RemoveSubObjective(ref getSprayerObjective));
                return false;
            }

            //reload: when the cleaning liquid has run out (or a player left paint in it), swap in a fresh bottle
            ItemContainer? liquidContainer = SprayerHelper.GetLiquidContainer(sprayer);
            if (!SprayerHelper.HasCleaningLiquid(sprayer) && liquidContainer != null)
            {
                //keep the empty bottle (in the janitor's pockets) so it can go in the trash later
                ReloadLiquid(liquidContainer, SprayerHelper.GetCleaningLiquids(sprayer, janitor.Config.CleaningLiquidIdentifiers));
                return false;
            }

            if (!character.HasEquippedItem(sprayerItem))
            {
                Item toEquip = sprayerItem;
                TryAddSubObjective(ref getSprayerObjective,
                    () => new AIObjectiveGetItem(character, toEquip, objectiveManager, equip: true),
                    onAbandon: () => Abandon = true,
                    onCompleted: () => RemoveSubObjective(ref getSprayerObjective));
                return false;
            }
            return true;
        }

        private static bool IsSectionDirty(BackgroundSection section, HashSet<BackgroundSection> splattered)
            => GrimeHelper.IsGrimy(section, SectionCleanThreshold) || splattered.Contains(section);

        /// <summary>
        /// Grimy wall sections, plus the sections splatter (decals) covers, minus the ones that wouldn't come clean.
        ///
        /// The splatter's sections are the ones cleaning actually works on. (This used to use the decal's position instead, which
        /// the game puts above the decal itself: for bigger splatter the janitor sprayed a clean patch of wall above it, the
        /// splatter never went away, and they kept spraying that spot.)
        /// </summary>
        private IEnumerable<BackgroundSection> GetDirtySections()
        {
            if (hull.BackgroundSections == null) { yield break; }
            float threshold = janitor.Config.MinSectionGrime;
            var splattered = GrimeHelper.GetSplatteredSections(hull);
            foreach (BackgroundSection section in hull.BackgroundSections)
            {
                if (stubbornSections.Contains(section)) { continue; }
                if (GrimeHelper.NeedsCleaning(section, splattered, threshold))
                {
                    yield return section;
                }
            }
        }

        /// <summary>
        /// Picks the spot (a walkable waypoint in the room) with the most dirt within spraying distance,
        /// favoring spots close to the janitor.
        /// </summary>
        private WayPoint? ChooseSpot(float range)
        {
            var spots = WayPoint.WayPointList
                .Where(wp => wp.CurrentHull == hull && wp.SpawnType == SpawnType.Path && wp.Ladders == null && !wp.IsInWater && !badSpots.Contains(wp))
                .ToList();
            //the waypoints in doorways are where people walk through: only use them if the room has nothing else
            if (spots.Any(wp => wp.ConnectedGap == null)) { spots.RemoveAll(wp => wp.ConnectedGap != null); }
            if (spots.Count == 0) { return null; }

            var dirty = GetDirtySections().Select(s => GrimeHelper.GetSectionCenterWorldPos(hull, s)).ToList();
            if (dirty.Count == 0) { return null; }

            //where the shoulder ends up is only an estimate, leave some margin so a chosen spot really reaches its grime
            range *= 0.8f;

            WayPoint? best = null;
            float bestScore = 0.0f;
            foreach (WayPoint spot in spots)
            {
                Vector2 shoulder = spot.WorldPosition + new Vector2(0.0f, ShoulderHeight);
                int reachable = dirty.Count(p => Vector2.DistanceSquared(p, shoulder) < range * range);
                if (reachable == 0) { continue; }
                float distance = Vector2.Distance(spot.WorldPosition, character.WorldPosition);
                float score = reachable / (1.0f + distance / 300.0f);
                //spots right next to a door are a last resort too (the janitor would block it)
                if (JanitorUtils.GetDoorway(spot.WorldPosition) != null) { score *= 0.25f; }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = spot;
                }
            }
            return best;
        }

        private bool IsAtSpot(WayPoint spot)
            => JanitorUtils.IsInHull(character, hull) && !character.IsClimbing &&
               Math.Abs(character.WorldPosition.X - spot.WorldPosition.X) < SpotTolerance * 1.2f &&
               Math.Abs(character.WorldPosition.Y - spot.WorldPosition.Y) < SpotTolerance * 1.5f;

        protected override void OnCompleted()
        {
            base.OnCompleted();
            JanitorClaims.Release(hull, character);
            if (!LeftUnreachableGrime)
            {
                JanitorUtils.Speak(character, "janitor.dialog.roomclean", "There. Spotless.", minInterval: 180.0f);
            }
        }

        protected override void OnAbandon()
        {
            base.OnAbandon();
            JanitorClaims.Release(hull, character);
            SteeringManager?.Reset();
        }

        public override void Reset()
        {
            base.Reset();
            getSprayerObjective = null;
            aimPoint = null;
            aimTimer = sprayTime = sweepTime = 0.0f;
            loadLiquidObjective = null;
            goToObjective = null;
            currentSpot = null;
            arrivedAtSpot = false;
            finished = false;
            timeSpent = spotTime = doorwayTime = uncleanedTime = enemyCheckTimer = 0.0f;
        }
    }
}
