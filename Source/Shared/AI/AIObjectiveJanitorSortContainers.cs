#nullable enable
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Keeps labeled cabinets in order. Every so often the janitor looks over the outpost for something to put away:
    /// storage labeled "unload" with anything in it (<see cref="StorageLabels.UnloadTag"/>), a labeled cabinet holding an item
    /// that doesn't belong there (a label is a tag some item lists as a place it belongs: see <see cref="StorageLabels"/>). The janitor walks over, packs those items into a crate
    /// and carries it around: first to labeled cabinets the items belong in, then to cabinets without labels (they take
    /// anything), unpacking there. What's left stays in the crate, which goes onto the nearest crate shelf (or is set down by
    /// the station if there's none). An emptied crate is folded away (removed), so the janitor's crates don't pile up.
    ///
    /// One cabinet at a time. Live pests, vents and bodies interrupt it; if the crate gets dropped along the way, the janitor
    /// picks it back up when they return to the job. Server-side (or single player): the AI only runs there.
    /// </summary>
    public sealed class AIObjectiveJanitorSortContainers : AIObjective
    {
        public override Identifier Identifier { get; set; } = "janitor sort containers".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        /// <summary>A labeled cabinet is sorted once this many of its slots hold items that belong elsewhere.</summary>
        private const int MinMisplacedSlots = 1;
        private const float ScanInterval = 20.0f;
        private const float RummageTime = 2.5f;
        private const float UnpackTime = 1.0f;
        private const float MaxJobTime = 300.0f;
        private const double IgnoreAfterFailure = 600.0;
        private static readonly Identifier CratePrefab = "metalcrate".ToIdentifier();

        private enum Stage { Idle, GoToSource, Rummage, WaitForCrate, PickUpCrate, Deliver, Shelve }

        /// <summary>What's being sorted out: a labeled cabinet's misplaced items, everything in storage labeled "unload", or a crate's items that have a labeled place.</summary>
        private enum SourceKind { Unload, Cabinet, Crate }

        private readonly AIObjectiveJanitor janitor;
        private readonly Dictionary<Item, double> ignoredUntil = new Dictionary<Item, double>();
        /// <summary>Storage that took nothing when the janitor got there with the crate (this job only), so it isn't picked again.</summary>
        private readonly HashSet<Item> refusedDestinations = new HashSet<Item>();

        private Stage stage = Stage.Idle;
        private Item? source;
        private SourceKind sourceKind;
        private Item? crate;
        private Item? destination;
        private StorageLabels.Fit destinationFit;
        private bool destinationIsShelf;
        private float scanTimer = 5.0f, stageTimer, jobTime;
        private int sortedCount;

        //for janitorstatus: what the last cabinet check found, how the last job ended, and the last error (with when)
        private string lastCheck = "";
        private string lastJobEnd = "";
        private double lastJobEndTime;
        private string lastError = "";
        private double lastErrorTime;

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
                Stage.GoToSource or Stage.Rummage or Stage.WaitForCrate => sourceKind switch
                {
                    SourceKind.Unload => $"unloading {source?.Name ?? "a cabinet"}",
                    SourceKind.Crate => $"putting away what's in {source?.Name ?? "a crate"}",
                    _ => $"sorting out {source?.Name ?? "a cabinet"}"
                },
                Stage.PickUpCrate => $"picking up a crate of {inCrate} misplaced item(s)",
                Stage.Deliver => $"putting {inCrate} misplaced item(s) away" + (destination != null ? $" ({destination.Name})" : ""),
                Stage.Shelve => $"shelving a crate of {inCrate} item(s) with nowhere to go",
                _ => "checking the cabinets"
            };
        }

        /// <summary>
        /// For janitorstatus while the janitor isn't sorting: when the next cabinet check is, what the last one found (the
        /// cabinet with the most misplaced items against the limit, and labelled cabinets it skipped, and why), how the last
        /// job ended and the last error, so a janitor who never gets round to sorting can be told apart from one with nothing to sort.
        /// </summary>
        public string DescribeWaiting()
        {
            if (!(JanitorPlugin.SortCabinets?.Value ?? true)) { return "cabinet sorting is off in the settings"; }
            if (stage != Stage.Idle) { return Describe() + " (waiting for other jobs)"; }
            var parts = new List<string> { $"next cabinet check in {System.Math.Max(0, (int)System.Math.Ceiling(scanTimer))} s" };
            if (lastCheck.Length > 0) { parts.Add(lastCheck); }
            if (lastJobEnd.Length > 0) { parts.Add($"{lastJobEnd} ({Ago(lastJobEndTime)})"); }
            if (lastError.Length > 0) { parts.Add($"{lastError} ({Ago(lastErrorTime)})"); }
            return string.Join("; ", parts);
        }

        private static string Ago(double time) => $"{System.Math.Max(0, (int)(Timing.TotalTime - time))} s ago";

        /// <summary>Notes an error for janitorstatus; <see cref="JanitorSafety"/> still logs it and drops the job.</summary>
        private void Guarded(System.Action action)
        {
            try
            {
                action();
            }
            catch (System.Exception e)
            {
                lastError = $"last error: {e.GetType().Name}: {e.Message}";
                lastErrorTime = Timing.TotalTime;
                throw;
            }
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
            JanitorSafety.Run(this, () => Guarded(() => Tick(deltaTime)));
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
                if (FindJob() is (Item next, SourceKind kind))
                {
                    StartJob(next, kind);
                }
                return;
            }

            //the cabinet is this janitor's until its misplaced items are in the crate (also while walking there, when Act doesn't run)
            if (source != null && stage is (Stage.GoToSource or Stage.Rummage or Stage.WaitForCrate) &&
                !JanitorClaims.Claim(source, character) && stage != Stage.WaitForCrate)
            {
                //they were kept from it for a while (hiding from pests, say) and another janitor took over
                EndJob("another janitor took over");
                return;
            }

            jobTime += deltaTime;
            if (jobTime > MaxJobTime)
            {
                //taking far too long (unreachable cabinets, blocked doors...): set the crate down here and move on
                GiveUp(dropCrate: true, "took over 5 minutes");
                return;
            }
            if (source != null && !HasCrate && !IsStillASource(source, sourceKind))
            {
                EndJob(sourceKind == SourceKind.Crate ? "the crate was taken or removed" : "the cabinet was removed or lost its labels");
            }
            if (crate != null && crate.Removed) { EndJob("the crate disappeared"); }
        }

        protected override void Act(float deltaTime)
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Actions);
            JanitorSafety.Run(this, () => Guarded(() => DoAct(deltaTime)));
        }

        private void DoAct(float deltaTime)
        {
            if (!JanitorUtils.HasAuthority) { return; }
            switch (stage)
            {
                case Stage.GoToSource:
                    if (source == null) { EndJob(); return; }
                    if (GoTo(Outermost(source))) { stage = Stage.Rummage; stageTimer = 0.0f; }
                    break;
                case Stage.Rummage:
                    Rummage(deltaTime);
                    break;
                case Stage.WaitForCrate:
                    //the crate is being spawned (see Rummage)
                    stageTimer += deltaTime;
                    if (stageTimer > 5.0f) { GiveUp(dropCrate: false, "the crate never appeared"); }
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
            if (source == null || source.GetComponent<ItemContainer>() is not ItemContainer) { EndJob(); return; }
            SteeringManager.Reset();
            character.AnimController.UpdateUseItem(allowMovement: false, source.WorldPosition, handMoveAmount: new Vector2(0.3f, 0.2f));
            stageTimer += deltaTime;
            if (stageTimer < RummageTime) { return; }

            //only a crate's items need the list of places (to check they have one)
            var misplaced = ItemsToMove(source, sourceKind, sourceKind == SourceKind.Crate ? UsableStorage().ToList() : new List<Item>());
            if (misplaced.Count == 0) { EndJob("nothing needed moving by the time they got there"); return; }
            if (IsInUse(source) || IsInUse(Outermost(source))) { EndJob("someone had it open"); return; }
            if (ItemPrefab.FindByIdentifier(CratePrefab) is not ItemPrefab cratePrefab) { GiveUp(dropCrate: false, "no metal crate item is loaded"); return; }

            //the game picks one of the tag's lines at random (each tag has several in the text file)
            if (sourceKind == SourceKind.Unload)
            {
                JanitorUtils.Speak(character, "janitor.dialog.unloading", "Right, let's get this lot put away.", minInterval: 120.0f);
            }
            else
            {
                JanitorUtils.Speak(character, "janitor.dialog.wrongcabinet", "Does nobody read labels around here?", minInterval: 120.0f);
            }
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
                    //still where it was (in the source, or in a crate on it)
                    if (it.Removed || it.ParentInventory == null || it.GetRootInventoryOwner() != Outermost(sourceItem)) { continue; }
                    //something too big for a crate stays where it is; the rest still goes
                    crateInventory.TryPutItem(it, user: null, createNetworkEvent: true);
                }
                crate = spawned;
                sortedCount = 0;
                stage = Stage.PickUpCrate;
                //nothing fit: leave this one alone for a while, rather than coming back every check to pack nothing
                if (!CrateContents().Any()) { GiveUp(dropCrate: false, "nothing that needed moving fits in a crate"); }
            });
        }

        private void CarryCrate(float deltaTime)
        {
            if (crate == null || crate.Removed) { EndJob("the crate disappeared"); return; }
            if (!CrateContents().Any()) { FoldUpCrate(); return; }

            if (!character.HasEquippedItem(crate))
            {
                //not in our hands: just packed, or dropped for something more urgent. Pick it up (unless someone else has it).
                if (crate.ParentInventory != null && crate.ParentInventory.Owner != character)
                {
                    EndJob("someone else took the crate");
                    return;
                }
                RemoveSubObjective(ref goToObjective);
                TryAddSubObjective(ref getCrateObjective,
                    () => new AIObjectiveGetItem(character, crate, objectiveManager, equip: true) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getCrateObjective),
                    onAbandon: () => GiveUp(dropCrate: false, "couldn't pick the crate up"));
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
                    if (destination == null) { GiveUp(dropCrate: true, "no janitor's station to leave the crate at"); return; }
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
                JanitorUtils.Speak(character, "janitor.dialog.shelvedcrate", "No room anywhere for the rest. It stays in the crate for now.", minInterval: 300.0f);
                EndJob($"put {sortedCount} item(s) away; {CrateContents().Count()} had nowhere to go and were left in a crate " +
                    (shelved ? $"on {destination.Name}" : "on the floor"));
                return;
            }

            if (Unpack(destination, destinationFit))
            {
                //progress: a big unload can take a while, as long as things keep getting put away
                jobTime = 0.0f;
            }
            else
            {
                refusedDestinations.Add(destination);
            }
            destination = null;
        }

        /// <summary>
        /// Puts the items in the crate that suit this storage (and fit) into it: at a labeled one, the items it's labeled for; at one
        /// without labels (only chosen once nothing left has a labeled place), anything. Returns false if nothing went in.
        /// </summary>
        private bool Unpack(Item storage, StorageLabels.Fit fit)
        {
            if (storage.GetComponent<ItemContainer>() is not ItemContainer container) { return false; }
            StorageLabels.Fit minFit = fit == StorageLabels.Fit.Generic ? StorageLabels.Fit.Generic : StorageLabels.Fit.Secondary;
            bool any = false;
            foreach (Item it in CrateContents().ToList())
            {
                if (StorageLabels.RateHome(it, storage) < minFit) { continue; }
                if (container.Inventory.TryPutItem(it, character, createNetworkEvent: true))
                {
                    sortedCount++;
                    any = true;
                }
            }
            return any;
        }

        /// <summary>
        /// Where to take the crate next: the nearest labeled storage some item in it belongs in (an item's first choice before its
        /// second), then the nearest storage without labels that takes something; failing that, the nearest shelf that takes the crate.
        /// </summary>
        private void ChooseDestination()
        {
            destination = null;
            destinationFit = StorageLabels.Fit.None;
            destinationIsShelf = false;
            stage = Stage.Deliver;
            var contents = CrateContents().ToList();
            Item? sourceRoot = source != null ? Outermost(source) : null;
            var inUse = ItemsInUse();
            var candidates = CandidateStorage().Where(s => s != source && s != sourceRoot && !refusedDestinations.Contains(s) && !inUse.Contains(s)).ToList();
            //reach and safety are only checked for storage that would be chosen, once each
            var usable = new Dictionary<Item, bool>();
            bool IsUsable(Item storage)
            {
                if (!usable.TryGetValue(storage, out bool ok))
                {
                    ok = WhyUnusable(storage) == null;
                    usable[storage] = ok;
                }
                return ok;
            }

            float bestDist = float.MaxValue;
            foreach (Item it in contents)
            {
                Item? home = StorageLabels.FindHome(it, candidates, character.WorldPosition, out StorageLabels.Fit fit, isUsable: IsUsable);
                if (home == null || fit < destinationFit) { continue; }
                float dist = Vector2.DistanceSquared(character.WorldPosition, home.WorldPosition);
                if (fit > destinationFit || dist < bestDist)
                {
                    destination = home;
                    destinationFit = fit;
                    bestDist = dist;
                }
            }
            if (destination != null) { return; }

            //nothing left has a place: the crate goes onto the nearest shelf that takes crates (not back where it came from)
            stage = Stage.Shelve;
            bestDist = float.MaxValue;
            foreach (Item storage in candidates)
            {
                if (StorageLabels.IsUnload(storage)) { continue; }
                if (crate == null || storage.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                float dist = Vector2.DistanceSquared(character.WorldPosition, storage.WorldPosition);
                if (dist >= bestDist) { continue; }
                if (!container.CanBeContained(crate) || !container.Inventory.CanBePut(crate) || !IsUsable(storage)) { continue; }
                bestDist = dist;
                destination = storage;
                destinationIsShelf = true;
            }
        }

        private IEnumerable<Item> CrateContents()
            => crate?.OwnInventory?.AllItems ?? Enumerable.Empty<Item>();

        /// <summary>
        /// The outpost's storage the janitor can put things in: in the janitor's own outpost (not docked subs), reachable, safe, and
        /// not given up on in the last 10 minutes (couldn't get there).
        /// </summary>
        private IEnumerable<Item> UsableStorage() => CandidateStorage().Where(it => WhyUnusable(it) == null);

        /// <summary>The outpost's storage, minus what the janitor gave up on in the last 10 minutes; reach and safety not checked yet.</summary>
        private IEnumerable<Item> CandidateStorage()
        {
            if (character.Submarine is not Submarine sub) { return Enumerable.Empty<Item>(); }
            return StorageLabels.GetStorageIn(sub).Where(it => !IsIgnored(it));
        }

        private bool IsIgnored(Item item) => ignoredUntil.TryGetValue(item, out double until) && Timing.TotalTime < until;

        /// <summary>Why the janitor can't use this storage right now (null: they can). Also shown by janitorstatus.</summary>
        private string? WhyUnusable(Item storage) => StorageLabels.WhyUnusable(storage, character);

        /// <summary>What the item sits in, all the way out (the shelf a crate is on), or the item itself: where the janitor walks to.</summary>
        private static Item Outermost(Item item) => item.RootContainer ?? item;

        /// <summary>Can the janitor still sort this out? (A cabinet that lost its labels, or a crate someone picked up, can't.)</summary>
        private bool IsStillASource(Item item, SourceKind kind)
        {
            if (item.Removed) { return false; }
            return kind switch
            {
                SourceKind.Unload => StorageLabels.IsUnload(item),
                SourceKind.Crate => IsLooseCrate(item),
                //runs every update during a job: it's still storage, only its labels can change
                _ => StorageLabels.HasCabinetLabel(item) && !StorageLabels.IsUnload(item)
            };
        }

        /// <summary>
        /// A crate in the outpost that isn't in anyone's hands (on the floor, or on a shelf), of the kind bots may take things out of
        /// (allowcleanup: metal, chemical, explosive and medical crates; not secure or sealed ones).
        /// </summary>
        private bool IsLooseCrate(Item item)
            => item != crate && !item.Removed && item.HasTag(Tags.Crate) && item.HasTag(Tags.AllowCleanup) &&
               item.OwnInventory != null && item.GetRootInventoryOwner() is not Character &&
               item.Submarine == character.Submarine && Outermost(item).CurrentHull != null;

        /// <summary>
        /// What the janitor would take out of this source: from storage labeled "unload", everything (crates on it are emptied, not
        /// taken); from a labeled cabinet, the items that belong elsewhere; from a crate, the items that have a labeled place with room.
        /// </summary>
        private List<Item> ItemsToMove(Item source, SourceKind kind, List<Item> storage)
        {
            var result = new List<Item>();
            if (source.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null) { return result; }
            switch (kind)
            {
                case SourceKind.Unload:
                    foreach (Item it in container.Inventory.AllItems)
                    {
                        if (it.HasTag(Tags.Crate) && it.OwnInventory != null)
                        {
                            result.AddRange(it.OwnInventory.AllItems);
                        }
                        else
                        {
                            result.Add(it);
                        }
                    }
                    break;
                case SourceKind.Crate:
                    var hasPlace = new Dictionary<ItemPrefab, bool>();
                    foreach (Item it in container.Inventory.AllItems)
                    {
                        if (!it.Prefab.PreferredContainers.Any()) { continue; }
                        if (!hasPlace.TryGetValue(it.Prefab, out bool place))
                        {
                            place = StorageLabels.FindHome(it, storage, it.WorldPosition, out _, minFit: StorageLabels.Fit.Secondary) != null;
                            hasPlace[it.Prefab] = place;
                        }
                        if (place) { result.Add(it); }
                    }
                    break;
                default:
                    result.AddRange(container.Inventory.AllItems.Where(it => StorageLabels.IsMisplaced(it, container)));
                    break;
            }
            return result;
        }

        /// <summary>
        /// The next thing to sort out: storage labeled "unload" with anything in it first, then labeled cabinets holding misplaced
        /// items; the nearest of each kind. Crates are only emptied when they sit on "To Sorting" storage. Also notes what it found for
        /// janitorstatus: the labeled cabinet with the most misplaced items, and the ones it skipped and why.
        /// </summary>
        private (Item Source, SourceKind Kind)? FindJob()
        {
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.TargetSearch);
            if (character.Submarine is not Submarine sub)
            {
                lastCheck = "last check: the janitor wasn't in the outpost";
                return null;
            }
            (Item Source, SourceKind Kind)? best = null;
            float bestDist = float.MaxValue;
            Item? messiest = null;
            int labelled = 0, unload = 0, messiestCount = -1, messiestCapacity = 0;
            var skipped = new Dictionary<string, int>();
            var inUse = ItemsInUse();

            void Consider(Item candidate, SourceKind kind)
            {
                if (best != null && best.Value.Kind < kind) { return; }
                float dist = Vector2.DistanceSquared(character.WorldPosition, candidate.WorldPosition);
                if (best == null || best.Value.Kind > kind || dist < bestDist)
                {
                    best = (candidate, kind);
                    bestDist = dist;
                }
            }

            string? WhySkip(Item candidate)
            {
                Item outer = Outermost(candidate);
                string? skip = WhyUnusable(outer);
                if (skip == null && (IsIgnored(candidate) || IsIgnored(outer))) { skip = "paused for 10 minutes after a failed job"; }
                if (skip == null && JanitorClaims.IsClaimedByOther(candidate, character)) { skip = "taken by another janitor"; }
                if (skip == null && (inUse.Contains(candidate) || inUse.Contains(outer))) { skip = "open"; }
                if (skip != null) { skipped[skip] = skipped.TryGetValue(skip, out int n) ? n + 1 : 1; }
                return skip;
            }

            foreach (Item storage in StorageLabels.GetStorageIn(sub))
            {
                bool isUnload = StorageLabels.IsUnload(storage);
                //already known to be storage: only the labels need checking
                if (!isUnload && !StorageLabels.HasCabinetLabel(storage)) { continue; }
                if (isUnload) { unload++; } else { labelled++; }
                if (WhySkip(storage) != null) { continue; }
                if (isUnload)
                {
                    if (storage.OwnInventory?.AllItems.Any(it => !it.HasTag(Tags.Crate) || (it.OwnInventory?.AllItems.Any() ?? false)) ?? false)
                    {
                        Consider(storage, SourceKind.Unload);
                    }
                    continue;
                }
                int misplaced = CountMisplacedSlots(storage, out int capacity);
                if (misplaced > messiestCount)
                {
                    messiest = storage;
                    messiestCount = misplaced;
                    messiestCapacity = capacity;
                }
                if (misplaced >= MinMisplacedSlots) { Consider(storage, SourceKind.Cabinet); }
            }

            var found = new List<string> { labelled == 0 ? "no labelled cabinets" : $"{labelled} labelled cabinet(s)" };
            if (unload > 0) { found.Add($"{unload} marked To Sorting"); }
            if (messiest != null)
            {
                found.Add($"most misplaced: {messiest.Name} (ID {messiest.ID}), {messiestCount} of {messiestCapacity} slots " +
                    $"(sorted from {MinMisplacedSlots})");
            }
            if (skipped.Any()) { found.Add("skipped " + string.Join(", ", skipped.Select(kv => $"{kv.Value} {kv.Key}"))); }
            lastCheck = "last check: " + string.Join(", ", found);
            return best;
        }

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

        /// <summary>Everything someone else has open right now, for checking many cabinets at once (one pass over the characters).</summary>
        private HashSet<Item> ItemsInUse()
        {
            var items = new HashSet<Item>();
            foreach (Character c in Character.CharacterList)
            {
                if (c != character && !c.Removed && c.SelectedItem is Item selected) { items.Add(selected); }
            }
            return items;
        }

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
                        GiveUp(dropCrate: true, $"couldn't reach {target.Name}");
                    }
                });
            return false;
        }

        private void StartJob(Item storage, SourceKind kind)
        {
            source = storage;
            sourceKind = kind;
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
            EndJob(sortedCount > 0 ? $"put all {sortedCount} misplaced item(s) away" : "nothing needed moving");
        }

        /// <summary>The job failed: the cabinet is left alone for 10 minutes (<see cref="IgnoreAfterFailure"/>).</summary>
        private void GiveUp(bool dropCrate, string reason)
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
            EndJob($"gave up: {reason}; the cabinet is left alone for 10 minutes");
        }

        /// <summary>Ends the job; reason (if any) is shown by janitorstatus as how the last job ended.</summary>
        private void EndJob(string? reason = null)
        {
            if (reason != null)
            {
                lastJobEnd = $"last job ({source?.Name ?? "a cabinet"}{(source != null ? $", ID {source.ID}" : "")}): {reason}";
                lastJobEndTime = Timing.TotalTime;
            }
            if (source != null) { JanitorClaims.Release(source, character); }
            RemoveSubObjective(ref goToObjective);
            RemoveSubObjective(ref getCrateObjective);
            stage = Stage.Idle;
            source = crate = destination = null;
            destinationFit = StorageLabels.Fit.None;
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
