#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Keeps labeled cabinets in order. Every so often the janitor looks over the outpost's storage that has a label (a tag
    /// some item lists as a place it belongs: see <see cref="StorageLabels"/>). When more than a quarter of a cabinet's slots
    /// hold items that don't belong there, the janitor walks over, packs those items into a crate and carries it around:
    /// to the nearest cabinet each item belongs in, unpacking it there. What has no matching cabinet with room stays in the
    /// crate, which goes onto the nearest crate shelf (or is set down by the station if there's none). An emptied crate is
    /// folded away (removed), so the janitor's crates don't pile up.
    ///
    /// One cabinet at a time. Live pests, vents and bodies interrupt it; if the crate gets dropped along the way, the janitor
    /// picks it back up when they return to the job. Server-side (or single player): the AI only runs there.
    /// </summary>
    public sealed class AIObjectiveJanitorSortContainers : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor sort containers".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        /// <summary>A cabinet needs sorting when more than this share of its slots hold items that belong elsewhere.</summary>
        private const float MessyFraction = 0.25f;
        private const float ScanInterval = 20.0f;
        private const float RummageTime = 2.5f;
        private const float UnpackTime = 1.0f;
        private const float MaxJobTime = 300.0f;
        private const double IgnoreAfterFailure = 600.0;
        private static readonly Identifier CratePrefab = "metalcrate".ToIdentifier();

        private enum Stage { Idle, GoToSource, Rummage, WaitForCrate, PickUpCrate, Deliver, Shelve }

        private readonly AIObjectiveJanitor janitor;
        private readonly Dictionary<Item, double> ignoredUntil = new Dictionary<Item, double>();
        /// <summary>Storage that took nothing when the janitor got there with the crate (this job only), so it isn't picked again.</summary>
        private readonly HashSet<Item> refusedDestinations = new HashSet<Item>();

        private Stage stage = Stage.Idle;
        private Item? source;
        private Item? crate;
        private Item? destination;
        private bool destinationIsShelf;
        private float scanTimer = 5.0f, stageTimer, jobTime;
        private int sortedCount;

        private AIObjectiveGoTo? goToObjective;
        private AIObjectiveGetItem? getCrateObjective;

        public AIObjectiveJanitorSortContainers(Character character, AIObjectiveManager objectiveManager, AIObjectiveJanitor janitor)
            : base(character, objectiveManager, priorityModifier: 1.0f)
        {
            this.janitor = janitor;
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>Is the janitor carrying (or about to carry) a crate around?</summary>
        public bool HasCrate => crate is { Removed: false } && stage >= Stage.PickUpCrate;

        public string Describe()
        {
            int inCrate = CrateContents().Count();
            return stage switch
            {
                Stage.GoToSource or Stage.Rummage or Stage.WaitForCrate => $"sorting out {source?.Name ?? "a cabinet"}",
                Stage.PickUpCrate => $"picking up a crate of {inCrate} misplaced item(s)",
                Stage.Deliver => $"putting {inCrate} misplaced item(s) away" + (destination != null ? $" ({destination.Name})" : ""),
                Stage.Shelve => $"shelving a crate of {inCrate} item(s) with nowhere to go",
                _ => "checking the cabinets"
            };
        }

        protected override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (!(JanitorPlugin.SortCabinets?.Value ?? true) || !JanitorUtils.HasAuthority)
            {
                Priority = 0.0f;
                return Priority;
            }
            //finish the trip once the crate is packed, but live pests, vents and bodies still come first
            Priority = HasCrate ? AIObjectiveJanitor.CarryingCratePriority :
                stage != Stage.Idle ? AIObjectiveJanitor.SortPriority : 0.0f;
            return Priority;
        }

        protected override bool CheckObjectiveState() => false;

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            JanitorSafety.Run(this, () => Tick(deltaTime));
        }

        /// <summary>Runs every update, also while walking somewhere (when Act doesn't run).</summary>
        private void Tick(float deltaTime)
        {
            if (!JanitorUtils.HasAuthority || !(JanitorPlugin.SortCabinets?.Value ?? true)) { return; }
            if (stage == Stage.Idle)
            {
                scanTimer -= deltaTime;
                if (scanTimer > 0.0f) { return; }
                scanTimer = ScanInterval;
                if (FindMessyStorage() is Item messy)
                {
                    StartJob(messy);
                }
                return;
            }

            jobTime += deltaTime;
            if (jobTime > MaxJobTime)
            {
                //taking far too long (unreachable cabinets, blocked doors...): set the crate down here and move on
                GiveUp(dropCrate: true);
                return;
            }
            if (source != null && !HasCrate && (source.Removed || !StorageLabels.IsSortable(source)))
            {
                EndJob();
            }
            if (crate != null && crate.Removed) { EndJob(); }
        }

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => DoAct(deltaTime));
        }

        private void DoAct(float deltaTime)
        {
            if (!JanitorUtils.HasAuthority) { return; }
            switch (stage)
            {
                case Stage.GoToSource:
                    if (source == null) { EndJob(); return; }
                    JanitorClaims.Claim(source, character);
                    if (GoTo(source)) { stage = Stage.Rummage; stageTimer = 0.0f; }
                    break;
                case Stage.Rummage:
                    Rummage(deltaTime);
                    break;
                case Stage.WaitForCrate:
                    //the crate is being spawned (see Rummage)
                    stageTimer += deltaTime;
                    if (stageTimer > 5.0f) { GiveUp(dropCrate: false); }
                    break;
                case Stage.PickUpCrate:
                case Stage.Deliver:
                case Stage.Shelve:
                    CarryCrate(deltaTime);
                    break;
            }
        }

        private void Rummage(float deltaTime)
        {
            if (source == null || source.GetComponent<ItemContainer>() is not ItemContainer container) { EndJob(); return; }
            SteeringManager.Reset();
            character.AnimController.UpdateUseItem(allowMovement: false, source.WorldPosition, handMoveAmount: new Vector2(0.3f, 0.2f));
            stageTimer += deltaTime;
            if (stageTimer < RummageTime) { return; }

            var misplaced = container.Inventory.AllItems.Where(it => StorageLabels.IsMisplaced(it, container)).ToList();
            if (misplaced.Count == 0 || IsInUse(source)) { EndJob(); return; }
            if (ItemPrefab.FindByIdentifier(CratePrefab) is not ItemPrefab cratePrefab) { GiveUp(dropCrate: false); return; }

            JanitorUtils.Speak(character, "janitor.dialog.wrongcabinet", "Who keeps putting this stuff in here? None of it goes in this one.", minInterval: 120.0f);
            stage = Stage.WaitForCrate;
            stageTimer = 0.0f;
            Item sourceItem = source;
            Entity.Spawner.AddItemToSpawnQueue(cratePrefab, character.WorldPosition, onSpawned: spawned =>
            {
                if (stage != Stage.WaitForCrate || source != sourceItem || spawned.OwnInventory is not Inventory crateInventory)
                {
                    Entity.Spawner.AddEntityToRemoveQueue(spawned);
                    return;
                }
                foreach (Item it in misplaced)
                {
                    if (it.Removed || it.ParentInventory != container.Inventory) { continue; }
                    if (!crateInventory.TryPutItem(it, user: null, createNetworkEvent: true)) { break; }
                }
                crate = spawned;
                sortedCount = 0;
                stage = Stage.PickUpCrate;
                if (!CrateContents().Any()) { FoldUpCrate(); }
            });
        }

        private void CarryCrate(float deltaTime)
        {
            if (crate == null || crate.Removed) { EndJob(); return; }
            if (!CrateContents().Any()) { FoldUpCrate(); return; }

            if (!character.HasEquippedItem(crate))
            {
                //not in our hands: just packed, or dropped for something more urgent. Pick it up (unless someone else has it).
                if (crate.ParentInventory != null && crate.ParentInventory.Owner != character)
                {
                    EndJob();
                    return;
                }
                RemoveSubObjective(ref goToObjective);
                TryAddSubObjective(ref getCrateObjective,
                    () => new AIObjectiveGetItem(character, crate, objectiveManager, equip: true) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getCrateObjective),
                    onAbandon: () => GiveUp(dropCrate: false));
                return;
            }
            RemoveSubObjective(ref getCrateObjective);
            if (stage == Stage.PickUpCrate) { stage = Stage.Deliver; }

            if (destination == null || destination.Removed)
            {
                stageTimer = 0.0f;
                ChooseDestination();
                if (destination == null)
                {
                    //nowhere to put the crate down: leave it by the station
                    destination = janitor.Station;
                    destinationIsShelf = false;
                    stage = Stage.Shelve;
                    if (destination == null) { GiveUp(dropCrate: true); return; }
                }
            }

            if (!GoTo(destination)) { return; }

            stageTimer += deltaTime;
            SteeringManager.Reset();
            character.AnimController.UpdateUseItem(allowMovement: false, destination.WorldPosition, handMoveAmount: new Vector2(0.3f, 0.2f));
            if (stageTimer < UnpackTime) { return; }
            stageTimer = 0.0f;

            if (stage == Stage.Shelve)
            {
                bool shelved = destinationIsShelf &&
                    destination.GetComponent<ItemContainer>()?.Inventory is Inventory shelf &&
                    shelf.TryPutItem(crate, character, createNetworkEvent: true);
                if (!shelved) { crate.Drop(character); }
                JanitorUtils.Speak(character, "janitor.dialog.shelvedcrate", "No room anywhere for the rest. The crate stays here for now.", minInterval: 300.0f);
                EndJob();
                return;
            }

            if (!Unpack(destination)) { refusedDestinations.Add(destination); }
            destination = null;
        }

        /// <summary>Puts every item in the crate that belongs in this storage (and fits) into it. Returns false if nothing went in.</summary>
        private bool Unpack(Item storage)
        {
            if (storage.GetComponent<ItemContainer>() is not ItemContainer container) { return false; }
            bool any = false;
            foreach (Item it in CrateContents().ToList())
            {
                if (!Belongs(it, container, out _)) { continue; }
                if (container.Inventory.TryPutItem(it, character, createNetworkEvent: true))
                {
                    sortedCount++;
                    any = true;
                }
            }
            return any;
        }

        /// <summary>The nearest storage some item in the crate belongs in; failing that, the nearest shelf that takes the crate.</summary>
        private void ChooseDestination()
        {
            destination = null;
            destinationIsShelf = false;
            stage = Stage.Deliver;
            var contents = CrateContents().ToList();
            var candidates = GetStorage().Where(s => s != source && !refusedDestinations.Contains(s) && !IsInUse(s)).ToList();

            float bestDist = float.MaxValue;
            bool bestIsPrimary = false;
            foreach (Item storage in candidates)
            {
                if (storage.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                foreach (Item it in contents)
                {
                    if (!Belongs(it, container, out bool isPrimary)) { continue; }
                    float dist = Vector2.DistanceSquared(character.WorldPosition, storage.WorldPosition);
                    //a place an item lists first beats one it only lists as a second choice, then the nearest
                    if ((isPrimary && !bestIsPrimary) || (isPrimary == bestIsPrimary && dist < bestDist))
                    {
                        destination = storage;
                        bestDist = dist;
                        bestIsPrimary = isPrimary;
                    }
                    break;
                }
            }
            if (destination != null) { return; }

            //nothing left has a place: the crate goes onto the nearest shelf that takes crates
            stage = Stage.Shelve;
            bestDist = float.MaxValue;
            foreach (Item storage in candidates)
            {
                if (crate == null || storage.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                if (!container.CanBeContained(crate) || !container.Inventory.CanBePut(crate)) { continue; }
                float dist = Vector2.DistanceSquared(character.WorldPosition, storage.WorldPosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    destination = storage;
                    destinationIsShelf = true;
                }
            }
        }

        /// <summary>Does the item belong in this storage (and fit)? isPrimary: it's one of the item's first-choice places.</summary>
        private static bool Belongs(Item item, ItemContainer container, out bool isPrimary)
        {
            isPrimary = false;
            if (!container.CanBeContained(item) || !container.Inventory.CanBePut(item)) { return false; }
            if (!item.IsContainerPreferred(container, out bool isPreferencesDefined, out bool isSecondary) || !isPreferencesDefined) { return false; }
            isPrimary = !isSecondary;
            return true;
        }

        private IEnumerable<Item> CrateContents()
            => crate?.OwnInventory?.AllItems ?? Enumerable.Empty<Item>();

        /// <summary>The outpost's storage the janitor can use: in the janitor's own outpost (not docked subs), reachable, safe.</summary>
        private IEnumerable<Item> GetStorage()
        {
            if (character.Submarine is not Submarine sub) { yield break; }
            foreach (Item it in sub.GetItems(alsoFromConnectedSubs: false))
            {
                if (!StorageLabels.IsStorage(it) || it.CurrentHull == null) { continue; }
                if (!it.HasAccess(character) || !it.IsInteractable(character)) { continue; }
                if (it.CurrentHull.FireSources.Any() || HumanAIController.UnsafeHulls.Contains(it.CurrentHull)) { continue; }
                yield return it;
            }
        }

        /// <summary>The nearest labeled storage where more than a quarter of the slots hold items that belong elsewhere.</summary>
        private Item? FindMessyStorage()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            Item? best = null;
            float bestDist = float.MaxValue;
            foreach (Item storage in GetStorage())
            {
                if (ignoredUntil.TryGetValue(storage, out double until) && Timing.TotalTime < until) { continue; }
                if (JanitorClaims.IsClaimedByOther(storage, character) || IsInUse(storage)) { continue; }
                if (!StorageLabels.IsSortable(storage) || !IsMessy(storage)) { continue; }
                float dist = Vector2.DistanceSquared(character.WorldPosition, storage.WorldPosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = storage;
                }
            }
            return best;
        }

        internal static bool IsMessy(Item storage) => CountMisplacedSlots(storage, out int capacity) > capacity * MessyFraction;

        /// <summary>How many of the storage's slots hold at least one item that belongs elsewhere.</summary>
        internal static int CountMisplacedSlots(Item storage, out int capacity)
        {
            capacity = 0;
            if (storage.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null) { return 0; }
            capacity = container.Inventory.Capacity;
            int misplaced = 0;
            for (int i = 0; i < capacity; i++)
            {
                if (container.Inventory.GetItemsAt(i).Any(it => StorageLabels.IsMisplaced(it, container))) { misplaced++; }
            }
            return misplaced;
        }

        /// <summary>Someone has it open: don't rummage through a cabinet a player is using.</summary>
        private bool IsInUse(Item storage)
            => Character.CharacterList.Any(c => c != character && !c.Removed && c.SelectedItem == storage);

        /// <summary>Walks to the item; returns true once the janitor can reach into it.</summary>
        private bool GoTo(Item target)
        {
            if (character.CanInteractWith(target, out _, checkLinked: false))
            {
                RemoveSubObjective(ref goToObjective);
                return true;
            }
            if (goToObjective != null && goToObjective.Target != target) { RemoveSubObjective(ref goToObjective); }
            TryAddSubObjective(ref goToObjective,
                () => new AIObjectiveGoTo(target, character, objectiveManager)
                {
                    DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachTarget,
                    TargetName = target.Name,
                    SpeakIfFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goToObjective),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goToObjective);
                    if (HasCrate && target != janitor.Station)
                    {
                        //can't get there with the crate: try somewhere else, and don't come back to this one for a while
                        ignoredUntil[target] = Timing.TotalTime + IgnoreAfterFailure;
                        destination = null;
                    }
                    else
                    {
                        GiveUp(dropCrate: true);
                    }
                });
            return false;
        }

        private void StartJob(Item storage)
        {
            source = storage;
            crate = null;
            refusedDestinations.Clear();
            destination = null;
            stage = Stage.GoToSource;
            stageTimer = jobTime = 0.0f;
            JanitorClaims.Claim(storage, character);
        }

        /// <summary>The crate is empty: fold it away.</summary>
        private void FoldUpCrate()
        {
            if (crate != null && !crate.Removed) { Entity.Spawner.AddEntityToRemoveQueue(crate); }
            if (sortedCount > 0)
            {
                JanitorUtils.Speak(character, "janitor.dialog.sorted", "There. Everything back where it belongs.", minInterval: 180.0f);
            }
            EndJob();
        }

        private void GiveUp(bool dropCrate)
        {
            if (source != null) { ignoredUntil[source] = Timing.TotalTime + IgnoreAfterFailure; }
            if (crate != null && !crate.Removed)
            {
                if (!CrateContents().Any())
                {
                    Entity.Spawner.AddEntityToRemoveQueue(crate);
                }
                else if (dropCrate && character.HasEquippedItem(crate))
                {
                    //leave it where we are: the game's own tidying (bots, players) takes crates to cargo shelves
                    crate.Drop(character);
                }
            }
            EndJob();
        }

        private void EndJob()
        {
            if (source != null) { JanitorClaims.Release(source, character); }
            RemoveSubObjective(ref goToObjective);
            RemoveSubObjective(ref getCrateObjective);
            stage = Stage.Idle;
            source = crate = destination = null;
            destinationIsShelf = false;
            stageTimer = jobTime = 0.0f;
            scanTimer = ScanInterval;
            SteeringManager?.Reset();
        }

        public override void Reset()
        {
            base.Reset();
            goToObjective = null;
            getCrateObjective = null;
        }

        public override void OnDeselected()
        {
            base.OnDeselected();
            RemoveSubObjective(ref goToObjective);
            RemoveSubObjective(ref getCrateObjective);
            //stop rummaging; the crate (if any) stays wherever it is and is picked up again when the janitor gets back to it
            if (stage is Stage.Rummage) { stage = Stage.GoToSource; stageTimer = 0.0f; }
        }
    }
}
