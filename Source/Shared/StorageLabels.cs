#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Storage labels: the tags on cabinets that tell bots which items go inside. Each item lists the cabinets it belongs in
    /// (<c>&lt;PreferredContainer primary="medcab" secondary="..."&gt;</c>), and a bot tidying up puts it in a container that has
    /// one of those as its identifier or a tag (<see cref="ItemPrefab.IsContainerPreferred(Item, ItemContainer, out bool, out bool, bool, bool)"/>).
    ///
    /// The label maker adds and removes these tags (<see cref="LabelMaker"/>), and the janitor checks labeled cabinets for
    /// items that don't belong there (<see cref="AIObjectiveJanitorSortContainers"/>).
    /// </summary>
    internal static class StorageLabels
    {
        /// <summary>
        /// The labels the label maker offers, in the order it lists them, with an English name and a short description of what
        /// goes under each (the label list's tooltip: listing the items themselves made it far too long).
        /// </summary>
        public static readonly ImmutableArray<(Identifier Tag, string Name, string Description)> Offered = new (string Tag, string Name, string Description)[]
        {
            ("crewcab", "Crew and personal items", "Clothes, hats, ID cards, instruments, books and other personal things"),
            ("engcab", "Engineering and electrical", "Tools, wires, circuit components, buttons and blueprints"),
            ("storagecab", "Materials", "Refined materials: metals, plastic, rubber, chemicals"),
            ("mineralcab", "Minerals and ores", "Raw ores and minerals, unrefined"),
            ("medcab", "Medical", "Medicine, bandages, syringes, prosthetics, health scanners"),
            ("medfabcab", "Medical ingredients", "Plants, glands and fibers that medicine is made from"),
            ("toxcab", "Toxins", "Acids and poisons"),
            ("armcab", "Armory", "Ammunition, knives, spears, handcuffs"),
            ("secarmcab", "Secure armory", "Guns, grenades, explosives and armor"),
            ("ammoboxcontainer", "Ammunition boxes", "Turret ammunition boxes and depth charges"),
            ("divingcab", "Diving gear", "Diving masks, flares, flashlights, scooters, sonar beacons"),
            ("reactorcab", "Reactor", "Fuel rods and reactor tools"),
            ("foodcontainer", "Food", "Meals and anything edible"),
            ("fishcontainer", "Fish and meat", "Raw fish and creature meat"),
            ("plantcontainer", "Plants and produce", "Fruit, plants and fertilizer"),
        }.Select(l => (l.Tag.ToIdentifier(), l.Name, l.Description)).ToImmutableArray();

        /// <summary>
        /// The "unload" label: the janitor empties storage with this label (and the crates on it) and puts everything away,
        /// so cargo can be dropped off in one place. No item lists it as a place it belongs, so nothing is put into it.
        /// </summary>
        public static readonly Identifier UnloadTag = "janitorunload".ToIdentifier();
        private const string UnloadName = "To Sorting";
        private const string UnloadDescription = "The janitor takes everything out of here (crates on it included) and puts it where it belongs";

        public static bool IsUnload(Item storage) => storage.HasTag(UnloadTag);

        /// <summary>
        /// Tags too generic to count as a label: most cabinets have them, and lots of items list them as a fallback,
        /// so a plain locker isn't "the wrong cabinet" for anything.
        /// </summary>
        private static readonly ImmutableHashSet<Identifier> GenericTags = new[]
        {
            "container", "locker", "fallbacklocker", "crate", "allowcleanup", "smallitem", "mediumitem", "largeitem", "mobilecontainer"
        }.Select(s => s.ToIdentifier()).ToImmutableHashSet();

        private static ImmutableHashSet<Identifier>? preferredTags;
        private static int preferredTagsPrefabCount = -1;
        private static double preferredTagsCheckedAt = double.MinValue;
        /// <summary>
        /// How often to check whether the set of items changed. Counting the prefabs goes through every item type in the game,
        /// and this set is read for every label check (thousands per cabinet scan), so it isn't counted on every read.
        /// </summary>
        private const double PreferredTagsCheckInterval = 10.0;

        /// <summary>Every identifier or tag some loaded item lists as a cabinet it belongs in (primary or secondary), minus the generic ones.</summary>
        public static ImmutableHashSet<Identifier> PreferredTags
        {
            get
            {
                //rebuilt when content packages change the set of items
                if (preferredTags == null || System.Math.Abs(Timing.TotalTime - preferredTagsCheckedAt) > PreferredTagsCheckInterval)
                {
                    preferredTagsCheckedAt = Timing.TotalTime;
                    int count = ItemPrefab.Prefabs.Count();
                    if (preferredTags == null || count != preferredTagsPrefabCount)
                    {
                        preferredTagsPrefabCount = count;
                        preferredTags = ItemPrefab.Prefabs
                            .SelectMany(p => p.PreferredContainers)
                            .SelectMany(pc => pc.Primary.Concat(pc.Secondary))
                            .Where(t => !t.IsEmpty && !GenericTags.Contains(t))
                            .ToImmutableHashSet();
                        cabinetLabels.Clear();
                    }
                }
                return preferredTags;
            }
        }

        public static void ClearCache()
        {
            preferredTags = null;
            preferredTagsPrefabCount = -1;
            preferredTagsCheckedAt = double.MinValue;
            cabinetLabels.Clear();
            storageCache.Clear();
        }

        public static string GetName(Identifier tag)
        {
            string fallback = tag == UnloadTag ? UnloadName : Offered.FirstOrDefault(l => l.Tag == tag).Name ?? tag.Value;
            return TextManager.Get("janitor.label." + tag.Value).Fallback(fallback).Value;
        }

        /// <summary>The label's short description (null for labels the label maker doesn't offer).</summary>
        public static string? GetDescription(Identifier tag)
        {
            string? fallback = tag == UnloadTag ? UnloadDescription : Offered.FirstOrDefault(l => l.Tag == tag).Description;
            if (fallback == null) { return null; }
            return TextManager.Get("janitor.labeldesc." + tag.Value).Fallback(fallback).Value;
        }

        /// <summary>A few of the items that belong under this label, for the label maker's tooltips.</summary>
        public static string DescribeContents(Identifier tag, int max = 6)
        {
            var names = ItemPrefab.Prefabs
                .Where(p => p.PreferredContainers.Any(pc => pc.Primary.Contains(tag)))
                //things you can buy or make first: the rest is mostly loot and creature parts
                .OrderByDescending(p => p.DefaultPrice != null || p.FabricationRecipes.Any())
                .ThenBy(p => p.Name.Value)
                .Select(p => p.Name.Value)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct()
                .ToList();
            if (names.Count == 0) { return ""; }
            string list = string.Join(", ", names.Take(max));
            return names.Count > max ? $"{list}, ..." : list;
        }

        private static readonly Identifier WorkstationTag = "workstation".ToIdentifier();
        private static readonly Identifier DontTakeItemsTag = "donttakeitems".ToIdentifier();

        /// <summary>
        /// A cabinet, shelf or locker built into the outpost or sub: an item with its own storage that sits in the world rather than
        /// in someone's hands or another container, and isn't a machine, a crate or the janitor's own station.
        ///
        /// Machines with item slots carry tags that items list as places they belong, too (an oxygen generator is where empty
        /// oxygen tanks go, a charging dock where flat battery cells go), so anything powered, a workstation, a planter, a
        /// turret or loader controller and the like is left out: what's in those slots is up to the crew, not a label.
        /// </summary>
        public static bool IsStorage(Item item)
        {
            if (item.Removed || item.ParentInventory != null || item.NonInteractable) { return false; }
            if (item.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null) { return false; }
            if (container.Capacity < 2) { return false; }
            if (item.GetComponent<Pickable>() != null) { return false; }
            if (item.HasTag(Tags.Crate) || item.HasTag(WorkstationTag) || item.HasTag(DontTakeItemsTag)) { return false; }
            foreach (ItemComponent component in item.Components)
            {
                //Powered covers oxygen generators, batteries, chargers, refilling lockers and shelves, fabricators,
                //deconstructors, reactors, pumps, turrets and anything with a light
                if (component is Powered or Controller or Door or Planter or JanitorStation) { return false; }
                if (component.GetType().Name is "WorkstationComponent" or "ResourceGeneratorComponent") { return false; }
            }
            //trash cans and bins are for trash, not a place to put anything away
            string id = item.Prefab.Identifier.Value;
            if (IsTrashName(id) || item.GetTags().Any(t => IsTrashName(t.Value))) { return false; }
            return true;
        }

        private static bool IsTrashName(string s)
            => s.Contains("trash", System.StringComparison.OrdinalIgnoreCase) ||
               s.Contains("garbage", System.StringComparison.OrdinalIgnoreCase) ||
               s.Contains("rubbish", System.StringComparison.OrdinalIgnoreCase) ||
               s.Contains("dustbin", System.StringComparison.OrdinalIgnoreCase) ||
               s.Contains("wastebin", System.StringComparison.OrdinalIgnoreCase);

        private static readonly Dictionary<Submarine, (double Time, List<Item> Items)> storageCache = new Dictionary<Submarine, (double, List<Item>)>();
        private const double StorageCacheTime = 5.0;

        /// <summary>The sub's storage (<see cref="IsStorage"/>), not counting docked subs. Kept for a few seconds: going through every item in an outpost isn't free.</summary>
        public static IEnumerable<Item> GetStorageIn(Submarine sub)
        {
            if (!storageCache.TryGetValue(sub, out var cached) || Timing.TotalTime > cached.Time + StorageCacheTime || Timing.TotalTime < cached.Time)
            {
                if (storageCache.Count > 8) { storageCache.Clear(); }
                cached = (Timing.TotalTime, sub.GetItems(alsoFromConnectedSubs: false).Where(IsStorage).ToList());
                storageCache[sub] = cached;
            }
            return cached.Items.Where(it => !it.Removed && it.ParentInventory == null);
        }

        /// <summary>
        /// Why a bot can't use this storage right now (null: it can). Shown by janitorstatus.
        /// </summary>
        public static string? WhyUnusable(Item storage, Character character)
        {
            if (storage.Removed) { return "gone"; }
            if (storage.CurrentHull == null) { return "outside the rooms"; }
            if (!storage.HasAccess(character) || !storage.IsInteractable(character)) { return "out of the janitor's reach"; }
            if (storage.CurrentHull.FireSources.Any()) { return "in a room on fire"; }
            if (character.AIController is HumanAIController ai && ai.UnsafeHulls.Contains(storage.CurrentHull)) { return "in a room bots think is unsafe"; }
            if (RoomExits.IsTrap(storage.CurrentHull, character)) { return "in a room the janitor couldn't get out of"; }
            return null;
        }

        /// <summary>How well a place suits an item, best last.</summary>
        public enum Fit
        {
            /// <summary>Not a place for it: full, the item doesn't fit, or labeled for other things.</summary>
            None = 0,
            /// <summary>Storage with no labels at all: takes anything.</summary>
            Generic = 1,
            /// <summary>Labeled with one of the item's second-choice places.</summary>
            Secondary = 2,
            /// <summary>Labeled with one of the item's first-choice places.</summary>
            Primary = 3
        }

        /// <summary>
        /// How well this storage suits the item right now (room included): labeled storage only takes the items its labels
        /// are for, storage without any label takes anything, and storage marked for unloading takes nothing.
        /// </summary>
        public static Fit RateHome(Item item, Item storage)
        {
            if (item == storage || IsUnload(storage)) { return Fit.None; }
            //the labels first (a few tag lookups), the room in it last (goes through its slots)
            Fit fit = LabelFit(item, storage);
            if (fit == Fit.None) { return Fit.None; }
            if (storage.GetComponent<ItemContainer>() is not ItemContainer container || container.Inventory == null) { return Fit.None; }
            if (!container.CanBeContained(item) || !container.Inventory.CanBePut(item)) { return Fit.None; }
            return fit;
        }

        /// <summary>How well the storage's labels suit the item, not counting room: <see cref="RateHome"/> without the slots.</summary>
        private static Fit LabelFit(Item item, Item storage)
        {
            if (!HasLabels(storage)) { return Fit.Generic; }
            var preferences = item.Prefab.PreferredContainers;
            if (preferences.Any(pc => ListsLabelOf(pc.Primary, storage))) { return Fit.Primary; }
            if (preferences.Any(pc => ListsLabelOf(pc.Secondary, storage))) { return Fit.Secondary; }
            return Fit.None;
        }

        /// <summary>Does this list of places (an item's preferred containers) name one of the storage's labels (not just a generic tag such as "locker")?</summary>
        private static bool ListsLabelOf(IEnumerable<Identifier> places, Item storage)
            => places.Any(id => !id.IsEmpty && !GenericTags.Contains(id) && (storage.Prefab.Identifier == id || storage.HasTag(id)));

        /// <summary>
        /// The best place for the item among the given storage: a labeled one it belongs in (first choice before second choice),
        /// then storage without labels (if allowed), the nearest of equals. Null if there's none.
        /// </summary>
        /// <param name="isUsable">
        /// Whether the bot can use a storage right now (reach, safety). Only asked about a candidate that would be the best so far,
        /// since it's the expensive part (access checks) and most storage is ruled out by its labels anyway.
        /// </param>
        public static Item? FindHome(Item item, IEnumerable<Item> storage, Vector2 from, out Fit fit, Fit minFit = Fit.Generic, System.Func<Item, bool>? isUsable = null)
        {
            Item? best = null;
            fit = Fit.None;
            float bestDist = float.MaxValue;
            foreach (Item candidate in storage)
            {
                if (candidate == item.Container) { continue; }
                float dist = Vector2.DistanceSquared(from, candidate.WorldPosition);
                //nothing beats a nearer first choice
                if (fit == Fit.Primary && dist >= bestDist) { continue; }
                Fit f = RateHome(item, candidate);
                if (f < minFit || f < fit) { continue; }
                if (f == fit && dist >= bestDist) { continue; }
                if (isUsable != null && !isUsable(candidate)) { continue; }
                best = candidate;
                fit = f;
                bestDist = dist;
            }
            return best;
        }

        /// <summary>
        /// Labels that mean "a cabinet for these things", the only ones the janitor sorts by: the ones the label maker offers,
        /// the medical and toxins cabinets' own, and any cabinet or compartment label an outpost module comes with
        /// (outpostcrewcabinet, outpostmedcab, ...). Not loaders, racks, holders or shelves for one kind of thing.
        /// </summary>
        public static bool IsCabinetLabel(Identifier tag)
        {
            if (cabinetLabels.TryGetValue(tag, out bool isCabinet)) { return isCabinet; }
            string s = tag.Value;
            isCabinet = tag != UnloadTag && (Offered.Any(l => l.Tag == tag) ||
                s.Equals("medcontainer", System.StringComparison.OrdinalIgnoreCase) ||
                s.Equals("toxcontainer", System.StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith("cab", System.StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith("cabinet", System.StringComparison.OrdinalIgnoreCase) ||
                s.EndsWith("compartment", System.StringComparison.OrdinalIgnoreCase));
            cabinetLabels[tag] = isCabinet;
            return isCabinet;
        }

        /// <summary>Answers of <see cref="IsCabinetLabel"/> (string checks), per tag.</summary>
        private static readonly Dictionary<Identifier, bool> cabinetLabels = new Dictionary<Identifier, bool>();

        /// <summary>Storage the janitor keeps in order: a cabinet with at least one cabinet label.</summary>
        public static bool IsSortable(Item storage) => IsStorage(storage) && HasCabinetLabel(storage);

        /// <summary><see cref="IsSortable"/> for something already known to be storage (from <see cref="GetStorageIn"/>).</summary>
        public static bool HasCabinetLabel(Item storage)
        {
            var known = PreferredTags;
            if (known.Contains(storage.Prefab.Identifier) && IsCabinetLabel(storage.Prefab.Identifier)) { return true; }
            foreach (Identifier tag in storage.GetTags())
            {
                if (known.Contains(tag) && IsCabinetLabel(tag)) { return true; }
            }
            return false;
        }

        /// <summary>The storage's labels: its identifier and tags that some item lists as a place it belongs.</summary>
        public static IEnumerable<Identifier> GetLabels(Item storage)
        {
            var known = PreferredTags;
            if (known.Contains(storage.Prefab.Identifier)) { yield return storage.Prefab.Identifier; }
            foreach (Identifier tag in storage.GetTags())
            {
                if (tag != storage.Prefab.Identifier && known.Contains(tag)) { yield return tag; }
            }
        }

        public static bool HasLabels(Item storage)
        {
            var known = PreferredTags;
            if (known.Contains(storage.Prefab.Identifier)) { return true; }
            foreach (Identifier tag in storage.GetTags())
            {
                if (known.Contains(tag)) { return true; }
            }
            return false;
        }

        /// <summary>Labels that come with the storage itself (its identifier or the tags in its prefab), which can't be removed.</summary>
        public static bool IsBuiltIn(Item storage, Identifier tag) => storage.Prefab.Identifier == tag || storage.Prefab.Tags.Contains(tag);

        /// <summary>May the label maker add this tag to (or remove it from) the storage?</summary>
        public static bool CanChange(Item storage, Identifier tag, bool add)
        {
            if (tag.IsEmpty || IsBuiltIn(storage, tag)) { return false; }
            if (tag == UnloadTag) { return true; }
            //only the labels it offers can be added (not arbitrary tags such as "donttakeitems"),
            //but any storage label can be peeled off (for example one an outpost module came with)
            return add ? Offered.Any(l => l.Tag == tag) : PreferredTags.Contains(tag) || Offered.Any(l => l.Tag == tag);
        }

        /// <summary>Adds or removes the tag. Returns true if the storage's tags changed.</summary>
        public static bool Apply(Item storage, Identifier tag, bool add)
        {
            if (!CanChange(storage, tag, add)) { return false; }
            bool has = storage.GetTags().Contains(tag);
            if (has == add) { return false; }
            var tags = storage.GetTags().Where(t => t != tag).ToList();
            if (add) { tags.Add(tag); }
            //the Tags property re-adds the prefab's tags and bumps TagsVersion, the same way loading a save does
            storage.Tags = string.Join(",", tags.Select(t => t.Value));
            return true;
        }

        /// <summary>
        /// Does the item belong somewhere else? Only items that say where they belong are judged, and only the storage's labels
        /// count: one that lists none of them (as a primary or secondary place) is in the wrong place, even if it lists a generic
        /// tag the storage has too ("locker": a few items list that as a last resort, which made a labeled locker take them).
        /// Places an item only belongs in at some condition (an empty tank belongs in the oxygen generator, a full one doesn't)
        /// count at any condition, so a tank or battery that's simply full or used up is never "misplaced".
        /// </summary>
        public static bool IsMisplaced(Item item, ItemContainer storage)
        {
            var preferences = item.Prefab.PreferredContainers;
            if (item.Removed || !preferences.Any() || !HasLabels(storage.Item)) { return false; }
            return !preferences.Any(pc => ListsLabelOf(pc.Primary, storage.Item) || ListsLabelOf(pc.Secondary, storage.Item));
        }
    }
}
