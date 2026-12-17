#nullable enable
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// The janitor's job, given by the Janitor's Station to the dweller assigned to it.
    ///
    /// It never completes: it keeps one sub-objective per duty and re-sorts them by priority, so the janitor always works on
    /// the most pressing thing — live scurrywags first (sprayed with pesticide), then infested vents (they breed more), then bodies,
    /// then grimy walls, then loose items, then labeled cabinets full of things that belong elsewhere — and hangs around their
    /// station when there's nothing to do. Emergencies (fires, leaks,
    /// intruders) are handled by the game's own autonomous objectives, which outrank the workstation.
    ///
    /// The janitor runs only after live scurrywags (or always, with the "haul ass" setting): the game makes bots run when the
    /// current objective's priority is above <see cref="AIObjectiveManager.RunPriority"/>, and the workstation's own priority is
    /// far below that, so this objective raises its own priority then (that value only feeds the walk/run decision).
    /// Everywhere else they walk, 20% faster than normal thanks to the "Janitor on duty" buff (<see cref="MaintainOnDutyBuff"/>).
    /// </summary>
    public sealed class AIObjectiveJanitor : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor duties".ToIdentifier();
        public override bool AllowSubObjectiveSorting => true;
        public override bool AllowAutomaticItemUnequipping => false;
        public override bool CanBeCompleted => true;

        // Relative priorities of the duties. These only decide which duty the janitor picks;
        // how the janitor's job ranks against everything else is set by the workstation's ObjectivePriority.
        internal const float PestPriority = 70.0f;
        /// <summary>Finishing a drag outranks starting on a vent, but live pests still interrupt it (the body is dropped and picked up later).</summary>
        internal const float CarryingBodyPriority = 60.0f;
        internal const float VentPriority = 50.0f;
        internal const float CorpsePriority = 40.0f;
        /// <summary>Once the crate of misplaced items is packed, the janitor finishes putting it away before scrubbing walls or tidying.</summary>
        internal const float CarryingCratePriority = 35.0f;
        internal const float WallPriority = 30.0f;
        internal const float ItemPriority = 20.0f;
        internal const float SortPriority = 15.0f;
        internal const float LoiterPriority = 1.0f;

        /// <summary>The priority this objective reports while working, just enough to make the game run instead of walk.</summary>
        private const float RunningPriority = AIObjectiveManager.RunPriority + 5.0f;

        private const float SortInterval = 1.0f;
        private const double MissingToolCooldown = 120.0;
        private const double MissingPesticideCooldown = 60.0;

        /// <summary>The station the janitor works at (the item the workstation order targets).</summary>
        public Item? Station { get; private set; }
        internal JanitorConfig Config { get; private set; } = JanitorConfig.Default;
        private JanitorStation? stationComponent;

        private readonly AIObjectiveJanitorKillPests pests;
        private readonly AIObjectiveJanitorClearVents vents;
        private readonly AIObjectiveJanitorDisposeCorpses corpses;
        private readonly AIObjectiveJanitorCleanupItems items;
        private readonly AIObjectiveJanitorScrubWalls walls;
        private readonly AIObjectiveJanitorSortContainers cabinets;
        private readonly AIObjectiveJanitorLoiter loiter;

        private float sortTimer;
        private double sprayerMissingUntil, ventToolMissingUntil, pesticideMissingUntil;

        public AIObjectiveJanitor(Character character, AIObjectiveManager objectiveManager, float priorityModifier)
            : base(character, objectiveManager, priorityModifier)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            AbandonIfDisallowed = false;
            pests = new AIObjectiveJanitorKillPests(character, objectiveManager, this);
            vents = new AIObjectiveJanitorClearVents(character, objectiveManager, this);
            corpses = new AIObjectiveJanitorDisposeCorpses(character, objectiveManager, this);
            items = new AIObjectiveJanitorCleanupItems(character, objectiveManager);
            walls = new AIObjectiveJanitorScrubWalls(character, objectiveManager, this);
            cabinets = new AIObjectiveJanitorSortContainers(character, objectiveManager, this);
            loiter = new AIObjectiveJanitorLoiter(character, objectiveManager, this);
            EnsureDuties();
        }

        /// <summary>Is the janitor assigned to a station right now (the objective is part of a workstation order)?</summary>
        public bool IsOnDuty =>
            SourceObjective is { Abandon: false, IsCompleted: false } source &&
            source.SubObjectives.Contains(this) &&
            (objectiveManager.CurrentOrders.Any(o => o.Objective == source) || objectiveManager.ForcedOrder == source);

        /// <summary>Is the janitor working on their duties at this very moment (rather than e.g. fleeing or idling)?</summary>
        public bool IsWorking => IsOnDuty && objectiveManager.CurrentObjective == SourceObjective;

        /// <summary>
        /// Is this one job (a room, a pest, a vent, a body: one of a duty's sub-objectives) what the janitor is doing right now?
        /// A duty keeps a job for every target it has found and the game updates all of them every frame, so the jobs' give-up
        /// timers only count while the janitor is actually on that job. (They used to count down for every job waiting its turn:
        /// every waiting room gave up after 4 minutes and every waiting pest after 30 seconds, each one stopping the janitor's
        /// walk to work out a new path, and those targets were then ignored for a while.)
        /// </summary>
        internal bool IsDoing(AIObjective job)
            => job.SourceObjective is AIObjective duty && duty.CurrentSubObjective == job &&
               CurrentSubObjective == duty && IsWorking;

        public bool CanUseSprayer => Timing.TotalTime > sprayerMissingUntil;
        public bool CanUseVentTool => Timing.TotalTime > ventToolMissingUntil;
        public bool CanUsePesticide => Timing.TotalTime > pesticideMissingUntil;

        /// <summary>Below this health the janitor is left to the game's own reactions (which may mean running away).</summary>
        private const float MinHealthToStandAgainstPests = 35.0f;

        /// <summary>
        /// The game's own AI treats scurrywags like any other hostile creature: on sight or when bitten, a bot starts a fight,
        /// using its best weapon (a revolver, say) or its fists, or runs away if it's unarmed. Rooms with pests also count as
        /// unsafe, which sends bots looking for a safer room. The pesticide can isn't a weapon as far as those fights are concerned.
        ///
        /// So while the janitor can get pesticide and isn't badly hurt, this cancels fights against pests and stops pests alone
        /// from making a room "unsafe", leaving them to the pest duty (the top priority) and its pesticide can.
        /// If no pesticide can be found, the pest duty reports it and goes quiet for a minute, and the game's own reactions
        /// apply again in the meantime. Fights against anything other than pests are never touched.
        ///
        /// Called from the plugin's pre-update hook, outside the AI update, where the objective list can be changed safely.
        /// </summary>
        internal void HandlePestsInsteadOfFighting()
        {
            if (!CanUsePesticide || character.IsIncapacitated || character.HealthPercentage < MinHealthToStandAgainstPests) { return; }

            var objectives = objectiveManager.Objectives;
            bool removedFight = false;
            for (int i = objectives.Count - 1; i >= 0; i--)
            {
                if (objectives[i] is AIObjectiveCombat { Enemy: Character enemy } &&
                    PestHelper.IsPest(enemy) && !enemy.IsDead && pests.CanHandle(enemy))
                {
                    objectives.RemoveAt(i);
                    removedFight = true;
                }
            }
            if (removedFight) { objectiveManager.SortObjectives(); }

            if (pests.Targets.Any() &&
                objectiveManager.GetObjective<AIObjectiveFindSafety>() is AIObjectiveFindSafety findSafety && findSafety.Priority > 0.0f &&
                OnlyPestsMakeRoomUnsafe())
            {
                findSafety.Priority = 0.0f;
            }
        }

        /// <summary>
        /// A rough version of the game's room-safety check without the pests: no fire, not flooding, breathable air,
        /// and no hostile creature or person in sight other than pests.
        /// </summary>
        private bool OnlyPestsMakeRoomUnsafe()
        {
            if (character.CurrentHull is not Hull hull) { return false; }
            if (hull.FireSources.Any() || hull.WaterPercentage > 50.0f || hull.OxygenPercentage < 30.0f || character.IsLowInOxygen) { return false; }
            var visibleHulls = character.AIController?.VisibleHulls;
            foreach (Character other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
                if (other.CurrentHull == null || PestHelper.IsPest(other)) { continue; }
                bool inSight = other.CurrentHull == hull || (visibleHulls?.Contains(other.CurrentHull) ?? false);
                if (inSight && !HumanAIController.IsFriendly(character, other)) { return false; }
            }
            return true;
        }

        /// <summary>The "Janitor on duty" affliction (Content/Afflictions/JanitorAfflictions.xml): 20% faster movement, shown with its own icon.</summary>
        internal static readonly Identifier OnDutyAffliction = "janitoronduty".ToIdentifier();
        /// <summary>
        /// The buff's strength is the seconds it has left: it fades by one point per second from its max strength (120). While the
        /// janitor works it's topped up whenever it has faded by more than this, so it stays at 99-100% instead of jumping between
        /// 0 and 100, and it lingers for its full duration after they stop.
        /// </summary>
        private const float OnDutyRefreshMargin = 1.0f;

        /// <summary>
        /// Keeps the "Janitor on duty" buff at full strength while the janitor is working on their duties (whether they're walking
        /// or running). It wears off by itself 120 seconds after they stop: when they're unassigned, flee, fight a fire and so on.
        /// Called from the plugin's pre-update hook, on the server or in single player; the game syncs afflictions to clients.
        /// </summary>
        internal void MaintainOnDutyBuff()
        {
            if (!IsWorking || character.IsDead) { return; }
            if (!AfflictionPrefab.Prefabs.TryGet(OnDutyAffliction, out AfflictionPrefab? prefab) || prefab == null) { return; }
            float strength = character.CharacterHealth.GetAffliction(OnDutyAffliction)?.Strength ?? 0.0f;
            if (strength > prefab.MaxStrength - OnDutyRefreshMargin) { return; }
            //applied strength is added to the existing one and capped at the max, but scaled down for characters with more than 100
            //max vitality, so apply the full max rather than exactly what's missing
            character.CharacterHealth.ApplyAffliction(character.AnimController.MainLimb, prefab.Instantiate(prefab.MaxStrength));
        }

        public void ReportMissingPesticide()
        {
            pesticideMissingUntil = Timing.TotalTime + MissingPesticideCooldown;
            JanitorUtils.Speak(character, "janitor.dialog.nopesticide", "Scurrywags, and I'm out of pesticide. Someone refill my cans!", minInterval: 180.0f);
        }

        public void ReportMissingSprayer()
        {
            sprayerMissingUntil = Timing.TotalTime + MissingToolCooldown;
            JanitorUtils.Speak(character, "janitor.dialog.nosprayer", "I can't scrub these walls without a sprayer and some ethanol.", minInterval: 300.0f);
        }

        public void ReportMissingCleaningLiquid()
        {
            sprayerMissingUntil = Timing.TotalTime + MissingToolCooldown;
            JanitorUtils.Speak(character, "janitor.dialog.noliquid", "My sprayer's empty, and there's no ethanol to refill it with.", minInterval: 300.0f);
        }

        public void ReportMissingVentTool()
        {
            ventToolMissingUntil = Timing.TotalTime + MissingToolCooldown * 0.5;
            JanitorUtils.Speak(character, "janitor.dialog.nowelder", "Something's nesting in the vents, and I've got no pesticide or welder to get rid of it.", minInterval: 300.0f);
        }

        public override void Update(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Update);
            JanitorSafety.Run(this, () => UpdateDuties(deltaTime));
        }

        private void UpdateDuties(float deltaTime)
        {
            ResolveStation();
            EnsureDuties();
            base.Update(deltaTime);

            sortTimer -= deltaTime;
            if (sortTimer <= 0.0f)
            {
                sortTimer = SortInterval;
                SortSubObjectives();
            }

            //run after live scurrywags, walk to everything else (on duty, the janitor walks a bit faster: see MaintainOnDutyBuff);
            //with the "haul ass" setting on, always run
            bool chasingPests = CurrentSubObjective == pests && pests.Priority > 0.0f;
            bool haulAss = JanitorPlugin.HaulAss?.Value ?? false;
            Priority = chasingPests || haulAss ? RunningPriority : 0.0f;

            //stations placed before the pesticide cans existed, or stocked without a sprayer, get them (only does anything once per station)
            stationComponent?.EnsureKits(character);

            //if something else took over (combat, fleeing, the dweller being reassigned), let go of any body we were dragging
            if (!IsWorking && corpses.CarriedBody is Character body && character.SelectedCharacter == body)
            {
                character.DeselectCharacter();
            }
        }

        protected override void Act(float deltaTime) { }

        /// <summary>The priority is set in Update (see the class summary); don't let a recalculation reset it.</summary>
        protected override float GetPriority() => Priority;

        protected override bool CheckObjectiveState() => false;

        public override void Reset()
        {
            base.Reset();
            EnsureDuties();
        }

        /// <summary>Puts any duty that got removed (e.g. by a reset) back in the list.</summary>
        private void EnsureDuties()
        {
            AddDuty(pests);
            AddDuty(vents);
            AddDuty(corpses);
            AddDuty(walls);
            AddDuty(items);
            AddDuty(cabinets);
            AddDuty(loiter);

            void AddDuty(AIObjective duty)
            {
                if (subObjectives.Contains(duty)) { return; }
                duty.SourceObjective = this;
                subObjectives.Add(duty);
            }
        }

        private void ResolveStation()
        {
            Item? station = (SourceObjective as AIObjectiveOperateItem)?.Component?.Item;
            if (station == Station) { return; }
            Station = station;
            stationComponent = station?.GetComponent<JanitorStation>();
            Config = JanitorConfig.From(stationComponent);
        }

        /// <summary>A short name for the duty the janitor is on right now (janitorperf adds up the time spent on each).</summary>
        internal string CurrentDutyName => !IsWorking ? "interrupted" : CurrentSubObjective switch
        {
            AIObjectiveJanitorKillPests => "pests",
            AIObjectiveJanitorClearVents => "vents",
            AIObjectiveJanitorDisposeCorpses => "bodies",
            AIObjectiveJanitorScrubWalls => "walls",
            AIObjectiveJanitorCleanupItems => "loose items",
            AIObjectiveJanitorSortContainers => "sorting cabinets",
            _ => "idle"
        };

        public string DescribeState()
        {
            if (!IsOnDuty) { return "off duty"; }
            var current = CurrentSubObjective;
            string doing = current switch
            {
                AIObjectiveJanitorKillPests => $"spraying scurrywags ({pests.Targets.Count} left)",
                AIObjectiveJanitorClearVents => $"clearing infested vents ({vents.Targets.Count} left)",
                AIObjectiveJanitorDisposeCorpses => corpses.CarriedBody != null ? $"hauling away {corpses.CarriedBody.DisplayName}" : $"disposing of bodies ({corpses.Targets.Count} left)",
                AIObjectiveJanitorCleanupItems => $"tidying up loose items ({items.Targets.Count} left)",
                AIObjectiveJanitorScrubWalls => $"scrubbing walls ({walls.Targets.Count} grimy rooms)",
                AIObjectiveJanitorSortContainers => cabinets.Describe(),
                _ => $"taking a break (cabinets: {cabinets.DescribeWaiting()})"
            };
            if (!IsWorking) { doing += " [interrupted]"; }
            else if (Priority >= AIObjectiveManager.RunPriority) { doing += " [running]"; }
            if (!CanUsePesticide) { doing += " [no pesticide]"; }
            if (!CanUseSprayer) { doing += " [no sprayer or cleaning liquid]"; }
            if (!CanUseVentTool) { doing += " [nothing to clear vents with]"; }
            return doing;
        }
    }

    /// <summary>Settings the janitor works with, read from the station's JanitorStation component (or defaults).</summary>
    internal sealed class JanitorConfig
    {
        public static readonly JanitorConfig Default = new JanitorConfig();

        public ImmutableArray<Identifier> SprayerIdentifiers { get; private init; } = ImmutableArray.Create("sprayer".ToIdentifier());
        public ImmutableArray<Identifier> CleaningLiquidIdentifiers { get; private init; } = ImmutableArray.Create("ethanol".ToIdentifier());
        public ImmutableArray<Identifier> VentToolIdentifiers { get; private init; } = ImmutableArray.Create("pesticidecan".ToIdentifier(), "weldingequipment".ToIdentifier());
        public ImmutableArray<Identifier> TrashContainerIdentifiers { get; private init; } =
            new[] { "trashcan", "trashbin", "garbagecan", "garbagebin", "wastebin", "dustbin", "rubbishbin" }.Select(s => s.ToIdentifier()).ToImmutableArray();
        public ImmutableArray<Identifier> PesticideSprayerIdentifiers { get; private init; } = ImmutableArray.Create("pesticidecan".ToIdentifier());
        public float CleanRadius { get; private init; } = 500.0f;
        public float CleanRate { get; private init; } = 0.25f;
        public float MinRoomDirtiness { get; private init; } = 0.03f;
        public float MinSectionGrime { get; private init; } = 0.02f;
        public float CorpseGracePeriod { get; private init; } = 30.0f;
        public float MaxDragTime { get; private init; } = 120.0f;

        /// <summary>Every loaded item with a Sprayer component (vanilla's and any modded ones), so the janitor finds one whatever it's called.</summary>
        private static ImmutableArray<Identifier> AllSprayerPrefabs()
            => ItemPrefab.Prefabs
                .Where(p => p.ConfigElement?.GetChildElement(SprayerHelper.ComponentName) != null)
                .Select(p => p.Identifier)
                .ToImmutableArray();

        public static JanitorConfig From(JanitorStation? station)
        {
            var sprayers = (station == null || station.SprayerIdentifiers.IsDefaultOrEmpty ? Default.SprayerIdentifiers : station.SprayerIdentifiers)
                .Union(AllSprayerPrefabs())
                .ToImmutableArray();
            if (station == null) { return new JanitorConfig { SprayerIdentifiers = sprayers }; }
            return new JanitorConfig
            {
                SprayerIdentifiers = sprayers,
                CleaningLiquidIdentifiers = station.CleaningLiquidIdentifiers.IsDefaultOrEmpty ? Default.CleaningLiquidIdentifiers : station.CleaningLiquidIdentifiers,
                VentToolIdentifiers = station.VentToolIdentifiers.IsDefaultOrEmpty ? Default.VentToolIdentifiers : station.VentToolIdentifiers,
                PesticideSprayerIdentifiers = station.PesticideSprayerIdentifiers.IsDefaultOrEmpty ? Default.PesticideSprayerIdentifiers : station.PesticideSprayerIdentifiers,
                CleanRadius = station.CleanRadius > 0.0f ? station.CleanRadius : Default.CleanRadius,
                CleanRate = station.CleanRate > 0.0f ? station.CleanRate : Default.CleanRate,
                TrashContainerIdentifiers = station.TrashContainerIdentifiers.IsDefaultOrEmpty ? Default.TrashContainerIdentifiers : station.TrashContainerIdentifiers,
                MinRoomDirtiness = station.MinRoomDirtiness,
                MinSectionGrime = station.MinSectionGrime,
                CorpseGracePeriod = station.CorpseGracePeriod,
                MaxDragTime = station.MaxDragTime
            };
        }
    }
}
