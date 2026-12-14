#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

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
        /// <summary>The labels the label maker offers, in the order it lists them, with an English name for each.</summary>
        public static readonly ImmutableArray<(Identifier Tag, string Name)> Offered = new (string Tag, string Name)[]
        {
            ("crewcab", "Crew and personal items"),
            ("engcab", "Engineering and electrical"),
            ("storagecab", "Materials"),
            ("mineralcab", "Minerals and ores"),
            ("medcab", "Medical"),
            ("medfabcab", "Medical ingredients"),
            ("toxcab", "Toxins"),
            ("armcab", "Armory"),
            ("secarmcab", "Secure armory"),
            ("ammoboxcontainer", "Ammunition boxes"),
            ("divingcab", "Diving gear"),
            ("reactorcab", "Reactor"),
            ("foodcontainer", "Food"),
            ("fishcontainer", "Fish and meat"),
            ("plantcontainer", "Plants and produce"),
        }.Select(l => (l.Tag.ToIdentifier(), l.Name)).ToImmutableArray();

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

        /// <summary>Every identifier or tag some loaded item lists as a cabinet it belongs in (primary or secondary), minus the generic ones.</summary>
        public static ImmutableHashSet<Identifier> PreferredTags
        {
            get
            {
                //rebuilt when content packages change the set of items
                if (preferredTags == null || preferredTagsPrefabCount != ItemPrefab.Prefabs.Count())
                {
                    preferredTagsPrefabCount = ItemPrefab.Prefabs.Count();
                    preferredTags = ItemPrefab.Prefabs
                        .SelectMany(p => p.PreferredContainers)
                        .SelectMany(pc => pc.Primary.Concat(pc.Secondary))
                        .Where(t => !t.IsEmpty && !GenericTags.Contains(t))
                        .ToImmutableHashSet();
                }
                return preferredTags;
            }
        }

        public static void ClearCache()
        {
            preferredTags = null;
            preferredTagsPrefabCount = -1;
        }

        public static string GetName(Identifier tag)
        {
            string fallback = Offered.FirstOrDefault(l => l.Tag == tag).Name ?? tag.Value;
            return TextManager.Get("janitor.label." + tag.Value).Fallback(fallback).Value;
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
            return true;
        }

        /// <summary>
        /// Labels that mean "a cabinet for these things", the only ones the janitor sorts by: the ones the label maker offers,
        /// the medical and toxins cabinets' own, and any cabinet or compartment label an outpost module comes with
        /// (outpostcrewcabinet, outpostmedcab, ...). Not loaders, racks, holders or shelves for one kind of thing.
        /// </summary>
        public static bool IsCabinetLabel(Identifier tag)
        {
            if (Offered.Any(l => l.Tag == tag)) { return true; }
            string s = tag.Value;
            return s.Equals("medcontainer", System.StringComparison.OrdinalIgnoreCase) ||
                   s.Equals("toxcontainer", System.StringComparison.OrdinalIgnoreCase) ||
                   s.EndsWith("cab", System.StringComparison.OrdinalIgnoreCase) ||
                   s.EndsWith("cabinet", System.StringComparison.OrdinalIgnoreCase) ||
                   s.EndsWith("compartment", System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Storage the janitor keeps in order: a cabinet with at least one cabinet label.</summary>
        public static bool IsSortable(Item storage) => IsStorage(storage) && GetLabels(storage).Any(IsCabinetLabel);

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

        public static bool HasLabels(Item storage) => GetLabels(storage).Any();

        /// <summary>Labels that come with the storage itself (its identifier or the tags in its prefab), which can't be removed.</summary>
        public static bool IsBuiltIn(Item storage, Identifier tag) => storage.Prefab.Identifier == tag || storage.Prefab.Tags.Contains(tag);

        /// <summary>May the label maker add this tag to (or remove it from) the storage?</summary>
        public static bool CanChange(Item storage, Identifier tag, bool add)
        {
            if (tag.IsEmpty || IsBuiltIn(storage, tag)) { return false; }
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
        /// Does the item belong somewhere else? Only items that say where they belong are judged: one that lists neither
        /// this storage's identifier nor any of its tags (as a primary or secondary place) is in the wrong place.
        /// Places an item only belongs in at some condition (an empty tank belongs in the oxygen generator, a full one doesn't)
        /// count at any condition, so a tank or battery that's simply full or used up is never "misplaced".
        /// </summary>
        public static bool IsMisplaced(Item item, ItemContainer storage)
        {
            var preferences = item.Prefab.PreferredContainers;
            if (item.Removed || !preferences.Any()) { return false; }
            return !preferences.Any(pc => ItemPrefab.IsContainerPreferred(pc.Primary, storage) || ItemPrefab.IsContainerPreferred(pc.Secondary, storage));
        }
    }
}
