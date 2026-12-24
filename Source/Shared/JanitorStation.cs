#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// Marks an item as a janitor's station and holds the settings the janitor works with.
    /// The station itself is a Home &amp; Harbor workstation (WorkstationComponent); this component only adds
    /// configuration. (The station's device catalog entry is a CatalogItem element on the item itself, see <see cref="DeviceCatalog"/>.)
    /// </summary>
    public sealed class JanitorStation : ItemComponent
    {
        [Serialize("sprayer", IsPropertySaveable.No, description: "Identifiers or tags of the items the janitor cleans walls with (items with a Sprayer component).")]
        public string SprayerItems { get; set; } = "sprayer";

        [Serialize("ethanol", IsPropertySaveable.No, description: "Identifiers or tags of the cleaning liquids the janitor loads into the sprayer.")]
        public string CleaningLiquids { get; set; } = "ethanol";

        [Serialize("pesticidecan,weldingequipment", IsPropertySaveable.No,
            description: "Identifiers or tags of the tools the janitor clears vent infestations with, most preferred first (items with a RepairTool component that does fire damage).")]
        public string VentTools { get; set; } = "pesticidecan,weldingequipment";

        [Serialize("trashcan,trashbin,garbagecan,garbagebin,wastebin,dustbin,rubbishbin", IsPropertySaveable.No,
            description: "Identifiers or tags of trash cans the janitor throws empty pesticide cans and liquid bottles into. " +
                         "Any container whose identifier or a tag contains \"trash\", \"garbage\" or \"rubbish\" counts too.")]
        public string TrashContainers { get; set; } = "trashcan,trashbin,garbagecan,garbagebin,wastebin,dustbin,rubbishbin";

        [Serialize("pesticidecan", IsPropertySaveable.No,
            description: "What the station's own production made, before version 1.6 (now the DLC's ResourceGenerator in the WorkstationComponent produces). " +
                         "Only used to deliver what's still banked in stations from older versions.")]
        public string ProducedItem { get; set; } = "pesticidecan";

        [Serialize(0.0f, IsPropertySaveable.Yes,
            description: "Production banked by versions before 1.6 and not yet delivered to the locker (whole items are delivered as soon as there's room).")]
        public float ProductionBank { get; set; }

        [Serialize(-1, IsPropertySaveable.Yes, description: "The campaign's work shift (world step) count the last time production was checked. -1 = never.")]
        public int LastWorkShift { get; set; } = -1;

        [Serialize(false, IsPropertySaveable.Yes, description: "Was a janitor assigned to the station at the last check? Assignments can only change while you're in the outpost, so this tells whether the shifts since then were worked.")]
        public bool WasManned { get; set; }

        [Serialize(0.5f, IsPropertySaveable.No,
            description: "How much of the dirt the outpost gets while you're away a manned station takes away (0-1): when you arrive after work " +
                         "shifts have passed, this share of the new grime and splatter is gone (before the game decides which vents get infested). " +
                         "The rest is left for the janitor. 0 = off.")]
        public float AwayDirtReduction { get; set; } = 0.5f;

        [Serialize(0.15f, IsPropertySaveable.No,
            description: "Chance per work shift (while manned and you're away) that the outpost earns the Squeaky Clean buff.")]
        public float SqueakyCleanChance { get; set; } = 0.15f;

        [Serialize(5.0f, IsPropertySaveable.No,
            description: "How much happiness the Squeaky Clean buff gives. Read once, when content loads (it's part of the outposts' happiness).")]
        public float SqueakyCleanBonus { get; set; } = 5.0f;

        [Serialize(8, IsPropertySaveable.No, description: "How many work shifts the Squeaky Clean buff lasts.")]
        public int SqueakyCleanDuration { get; set; } = 8;

        [Serialize(0.5f, IsPropertySaveable.No,
            description: "How much scrap a manned station finds per work shift, if the \"Janitors find scrap\" setting is on (see StationProduction).")]
        public float ScrapPerShift { get; set; } = 0.5f;

        [Serialize(2.0f, IsPropertySaveable.No,
            description: "The janitor stops finding scrap while the outpost has this many full stacks of it (all the scrap in the outpost counts).")]
        public float ScrapMaxStacks { get; set; } = 2.0f;

        [Serialize("producedgoods", IsPropertySaveable.No,
            description: "The resource the station is listed under in the outpost's Resources tab (in its Workstations section): " +
                         "a resource identifier, or its name as shown in the game.")]
        public string ResourceCategory { get; set; } = "producedgoods";

        [Serialize("pesticidecan", IsPropertySaveable.No, description: "Identifiers or tags of the items the janitor sprays scurrywags with (items with a RepairTool component that empty as they're used).")]
        public string PesticideSprayers { get; set; } = "pesticidecan";

        [Serialize(500.0f, IsPropertySaveable.No,
            description: "How far around the janitor the walls get cleaned while they spray, in pixels (100 = 1 meter), wherever they aim.")]
        public float CleanRadius { get; set; } = 500.0f;

        [Serialize(0.25f, IsPropertySaveable.No,
            description: "How fast the spray cleans each patch of wall in that radius, per second (0.7 takes off the thickest grime in a second).")]
        public float CleanRate { get; set; } = 0.25f;

        [Serialize("sprayer", IsPropertySaveable.No,
            description: "Items put in the supply locker of a station that has no sprayer (once, the first time a janitor works there).")]
        public string SprayerKit { get; set; } = "sprayer";

        [Serialize(false, IsPropertySaveable.Yes, description: "Has this station been checked for a sprayer yet? Saved, so the kit is only handed out once.")]
        public bool SprayerKitChecked { get; set; }

        [Serialize("pesticidecan,pesticidecan", IsPropertySaveable.No,
            description: "Items put in the supply locker of a station that was placed before pesticide existed (once, the first time a janitor works there).")]
        public string PesticideKit { get; set; } = "pesticidecan,pesticidecan";

        [Serialize(false, IsPropertySaveable.Yes, description: "Has this station been checked for pesticide yet? Saved, so the kit is only handed out once.")]
        public bool PesticideKitChecked { get; set; }

        [Serialize(0.03f, IsPropertySaveable.No, description: "How dirty a room has to be (0-1, same scale as the game's own dirtiness value) before the janitor starts scrubbing it.")]
        public float MinRoomDirtiness { get; set; } = 0.03f;

        [Serialize(0.02f, IsPropertySaveable.No, description: "Wall sections with less grime than this (0-0.7) are considered clean.")]
        public float MinSectionGrime { get; set; } = 0.02f;

        [Serialize(30.0f, IsPropertySaveable.No, description: "How many seconds a body has to have been dead before the janitor hauls it away (gives players time to loot or revive).")]
        public float CorpseGracePeriod { get; set; } = 30.0f;

        [Serialize(120.0f, IsPropertySaveable.No, description: "How long the janitor tries to drag a body to the disposal point before disposing of it where it lies.")]
        public float MaxDragTime { get; set; } = 120.0f;

        public ImmutableArray<Identifier> SprayerIdentifiers { get; private set; } = ImmutableArray<Identifier>.Empty;
        public ImmutableArray<Identifier> CleaningLiquidIdentifiers { get; private set; } = ImmutableArray<Identifier>.Empty;
        public ImmutableArray<Identifier> VentToolIdentifiers { get; private set; } = ImmutableArray<Identifier>.Empty;
        public ImmutableArray<Identifier> PesticideSprayerIdentifiers { get; private set; } = ImmutableArray<Identifier>.Empty;
        public ImmutableArray<Identifier> TrashContainerIdentifiers { get; private set; } = ImmutableArray<Identifier>.Empty;

        /// <summary>Every janitor's station that currently exists (in the loaded outpost).</summary>
        public static readonly List<JanitorStation> Instances = new List<JanitorStation>();
        private double lastDelivery;

        /// <summary>
        /// A newly bought station gets its starter supplies (SpawnWithId) a moment after it's placed; wait this long before
        /// deciding the station needs the pesticide kit, so new stations don't get it twice.
        /// </summary>
        private const double KitCheckDelay = 10.0;
        private readonly double createdTime;

        public JanitorStation(Item item, ContentXElement element) : base(item, element)
        {
            IsActive = false;
            canBeSelected = false;
            createdTime = Timing.TotalTime;
            RefreshIdentifiers();
            Instances.Add(this);
        }

        protected override void RemoveComponentSpecific()
        {
            base.RemoveComponentSpecific();
            Instances.Remove(this);
        }

        public static void UpdateAllProduction()
        {
            //copy: delivering items can't remove stations, but be safe against the list changing mid-loop
            foreach (JanitorStation station in Instances.ToArray())
            {
                if (station.item.Removed) { continue; }
                station.UpdateProduction();
            }
        }

        /// <summary>
        /// Keeps track of the work shifts the station was manned for (the work it does while you're away, see <see cref="GetWorkedShifts"/>).
        /// The pesticide cans themselves are made by the DLC's own ResourceGenerator in the station's WorkstationComponent, like any
        /// other workstation, into the outpost's Basic Supplies.
        ///
        /// Shifts only pass while you're away, and dwellers can only be (un)assigned while you're here, so the station remembers
        /// the shift count and whether it was manned at its last check (both saved with the outpost). When you come back, the
        /// shifts in between count as worked if it was manned when you left. Runs on the server / in single player, in campaigns only.
        /// </summary>
        public void UpdateProduction()
        {
            if (!JanitorUtils.HasAuthority) { return; }
            if (GameMain.GameSession?.Campaign?.Map is not Map map) { return; }
            //give newly bought stations and loading dwellers a moment to settle
            if (Timing.TotalTime - createdTime < KitCheckDelay) { return; }

            LastWorkShift = map.WorldStepCount;
            WasManned = WorkstationHelper.GetAssignedCount(item) > 0;

            //cans banked by older versions of the mod
            DeliverProduction();
        }

        /// <summary>Puts whole items banked by older versions in the locker while there's room; the rest stays banked.</summary>
        private void DeliverProduction()
        {
            if (ProductionBank < 1.0f) { return; }
            //the spawn queue is processed between frames: don't queue the same items again before the last ones arrived
            if (Timing.TotalTime - lastDelivery < 5.0) { return; }
            if (Entity.Spawner is not { Removed: false }) { return; }
            if (!ItemPrefab.Prefabs.TryGet(ProducedItem.ToIdentifier(), out ItemPrefab? prefab) || prefab == null) { return; }
            var locker = item.GetComponent<ItemContainer>();
            if (locker?.Inventory == null) { return; }

            int room = locker.Inventory.HowManyCanBePut(prefab);
            int count = Math.Min((int)ProductionBank, room);
            if (count <= 0) { return; }
            for (int i = 0; i < count; i++)
            {
                Entity.Spawner.AddItemToSpawnQueue(prefab, locker.Inventory, spawnIfInventoryFull: false);
            }
            ProductionBank -= count;
            lastDelivery = Timing.TotalTime;
        }

        public string DescribeProduction()
        {
            string manned = WorkstationHelper.GetAssignedCount(item) > 0
                ? "manned (produces into Basic Supplies each work shift, like the DLC's workstations)"
                : "not manned (produces nothing)";
            if (JanitorPlugin.FindScrap is { Value: true }) { manned += $", finds {ScrapPerShift:0.##} scrap per work shift while manned"; }
            string banked = "";
            if (ProductionBank >= 1.0f)
            {
                string name = ItemPrefab.Prefabs.TryGet(ProducedItem.ToIdentifier(), out ItemPrefab? prefab) && prefab != null ? prefab.Name.Value : ProducedItem;
                banked = $", {(int)ProductionBank} {name} left over from an older version (they go in the locker when there's room)";
            }
            return $"Janitor's Station #{item.ID}: {manned}{banked}";
        }

        /// <summary>
        /// Stations placed before version 1.1 of the mod were stocked without pesticide, and a station can end up without a
        /// sprayer; starter supplies are only ever spawned once. The first time a janitor works at such a station, put the
        /// missing kit in its supply locker (unless the locker or the janitor already has one).
        /// Runs on the server / in single player only.
        /// </summary>
        public void EnsureKits(Character janitor)
        {
            if (!JanitorUtils.HasAuthority || (PesticideKitChecked && SprayerKitChecked)) { return; }
            if (Timing.TotalTime - createdTime < KitCheckDelay) { return; }
            if (Entity.Spawner is not { Removed: false }) { return; }

            if (!PesticideKitChecked)
            {
                PesticideKitChecked = true;
                HandOutKitIfMissing(janitor, PesticideSprayerIdentifiers, PesticideKit);
            }
            if (!SprayerKitChecked)
            {
                SprayerKitChecked = true;
                HandOutKitIfMissing(janitor, SprayerIdentifiers, SprayerKit);
            }
        }

        private void HandOutKitIfMissing(Character janitor, ImmutableArray<Identifier> lookFor, string kit)
        {
            var container = item.GetComponent<ItemContainer>();
            if (container?.Inventory == null) { return; }
            bool Matches(Item it) => lookFor.Any(id => it.Prefab.Identifier == id || it.HasTag(id));
            if (container.Inventory.FindItem(Matches, recursive: true) != null) { return; }
            if (janitor.Inventory?.FindItem(Matches, recursive: true) != null) { return; }

            foreach (string id in kit.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab? prefab) && prefab != null)
                {
                    Entity.Spawner.AddItemToSpawnQueue(prefab, container.Inventory);
                }
            }
        }

        /// <summary>
        /// The outpost has loaded, before any of the round's hooks run: the moment to record its walls, so the dirt the DLC adds
        /// for the time you were away can be told apart from the dirt that was already there (see <see cref="OutpostUpkeep"/>).
        /// </summary>
        public override void OnMapLoaded()
        {
            base.OnMapLoaded();
            try
            {
                MoveItemsToAllowedSlots();
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't rearrange a Janitor's Station's locker for its new slots.", e);
            }
            try
            {
                OutpostUpkeep.RecordOutpostOnLoad();
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't record the outpost's walls as it loaded.", e);
            }
        }

        private static readonly FieldInfo? savedSlotsField = typeof(ItemContainer).GetField("itemIds", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The locker's top row only takes certain items (since 1.7.2), and the game puts saved items back in the slot they were in,
        /// or drops them if it doesn't take them. So before the locker loads (it's after this component in the XML), move what
        /// an older save has in the wrong slot to a free one. Runs on the server and clients alike: they load the same save.
        /// </summary>
        private void MoveItemsToAllowedSlots()
        {
            var locker = item.GetComponent<ItemContainer>();
            if (locker == null || savedSlotsField?.GetValue(locker) is not List<ushort>[] slots) { return; }
            bool Allowed(List<ushort> ids, int slot) => ids.All(id => Entity.FindEntityByID(id) is not Item it || locker.CanBeContained(it, slot));

            int count = Math.Min(slots.Length, locker.Inventory.Capacity);
            var misplaced = new List<List<ushort>>();
            for (int i = 0; i < count; i++)
            {
                if (slots[i] == null || slots[i].Count == 0 || Allowed(slots[i], i)) { continue; }
                misplaced.Add(slots[i]);
                slots[i] = new List<ushort>();
            }
            foreach (List<ushort> ids in misplaced)
            {
                int free = Enumerable.Range(0, count).FirstOrDefault(i => (slots[i] == null || slots[i].Count == 0) && Allowed(ids, i), -1);
                //no room: leave them to be dropped, the janitor tidies them up
                if (free >= 0) { slots[free] = ids; }
            }
        }

        public override void OnItemLoaded()
        {
            base.OnItemLoaded();
            RefreshIdentifiers();
            ApplyResourceCategory();
        }

        /// <summary>
        /// Lists the station in the outpost's Resources tab, in the Workstations section of <see cref="ResourceCategory"/>
        /// (Basic supplies by default). Done here rather than in the item's XML so the category can be given by name too,
        /// and so a wrong name doesn't break anything: the station just isn't listed (janitorstatus says why).
        /// </summary>
        public void ApplyResourceCategory()
        {
            try
            {
                DlcBridge.SetResourceCategory(item, DlcBridge.ResolveResource(ResourceCategory));
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't list the Janitor's Station in the Resources tab.", e);
            }
        }

        public string DescribeResourceCategory()
        {
            Identifier resolved = DlcBridge.ResolveResource(ResourceCategory);
            if (!resolved.IsEmpty)
            {
                string name = DlcBridge.GetResourceDefinitions().FirstOrDefault(r => r.Identifier == resolved).Name ?? resolved.Value;
                return $"Janitor's Station #{item.ID} is listed in the Resources tab under \"{name}\" ({resolved})";
            }
            var known = DlcBridge.GetResourceDefinitions();
            return known.Count == 0
                ? $"Janitor's Station #{item.ID}: Home & Harbor's resources aren't loaded, so it isn't listed in the Resources tab"
                : $"Janitor's Station #{item.ID}: no resource called \"{ResourceCategory}\" (ResourceCategory in JanitorStation.xml), so it isn't listed in the Resources tab. " +
                  $"Resources: {string.Join(", ", known.Select(r => $"{r.Identifier} ({r.Name})"))}";
        }

        /// <summary>
        /// The work shifts that have passed since the station was last checked, if it was manned then: the same shifts its
        /// production is credited for. Null if there are none. Shifts only pass between rounds, so this is the time since the
        /// outpost was last loaded (mostly, the time you were away).
        /// </summary>
        public (int First, int Last)? GetWorkedShifts()
        {
            if (GameMain.GameSession?.Campaign?.Map is not Map map) { return null; }
            int now = map.WorldStepCount;
            if (!WasManned || LastWorkShift < 0 || now <= LastWorkShift) { return null; }
            return (LastWorkShift + 1, now);
        }

        private void RefreshIdentifiers()
        {
            SprayerIdentifiers = Parse(SprayerItems);
            CleaningLiquidIdentifiers = Parse(CleaningLiquids);
            VentToolIdentifiers = Parse(VentTools);
            PesticideSprayerIdentifiers = Parse(PesticideSprayers);
            TrashContainerIdentifiers = Parse(TrashContainers);

            static ImmutableArray<Identifier> Parse(string value)
                => value.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries)
                        .Select(s => s.ToIdentifier()).ToImmutableArray();
        }
    }

    /// <summary>Reads Home &amp; Harbor's workstation component (not referenced at compile time) by reflection.</summary>
    internal static class WorkstationHelper
    {
        private static PropertyInfo? assignedCountProperty;

        public static ItemComponent? GetWorkstation(Item item)
            => item.Components.FirstOrDefault(c => IsWorkstationType(c.GetType()));

        /// <summary>Does the item have Home &amp; Harbor's workstation component (or one derived from it)?</summary>
        public static bool IsWorkstation(Item item) => GetWorkstation(item) != null;

        private static bool IsWorkstationType(Type? type)
        {
            for (; type != null && type != typeof(ItemComponent); type = type.BaseType)
            {
                if (type.Name == "WorkstationComponent") { return true; }
            }
            return false;
        }

        /// <summary>The DLC's id of the item's workstation (what dwellers' assignments point at), or 0.</summary>
        public static int GetWorkstationId(Item item)
            => GetWorkstation(item) is ItemComponent workstation &&
               workstation.GetType().GetProperty("UniqueId", BindingFlags.Instance | BindingFlags.Public)?.GetValue(workstation) is int id
                ? id : 0;

        /// <summary>
        /// The characters assigned to the item's workstation and spawned in this round (the DLC's GetAssignedCharacters, a property
        /// despite its name). Empty if the DLC's member is missing.
        /// </summary>
        public static IEnumerable<Character> GetAssignedCharacters(Item item)
        {
            if (GetWorkstation(item) is not ItemComponent workstation) { return Enumerable.Empty<Character>(); }
            return workstation.GetType().GetProperty("GetAssignedCharacters", BindingFlags.Instance | BindingFlags.Public)?.GetValue(workstation)
                is IEnumerable<Character> characters ? characters.ToList() : Enumerable.Empty<Character>();
        }

        /// <summary>
        /// Has the workstation give an assigned character its order again after the game dropped it (it only does so when a dweller is
        /// assigned). The assignment itself stays as it is, so there's nothing to tell clients.
        /// </summary>
        public static void GiveOrderAgain(Item item, Character character)
        {
            if (GetWorkstation(item) is not ItemComponent workstation) { return; }
            MethodInfo? unassign = workstation.GetType().GetMethod("UnassignCharacter", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Character) }, null);
            MethodInfo? assign = workstation.GetType().GetMethod("AssignCharacter", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Character) }, null);
            //only ever both: without the second, the dweller would lose the station
            if (unassign == null || assign == null) { return; }
            AIObjectiveManager? manager = (character.AIController as HumanAIController)?.ObjectiveManager;
            List<AIObjective>? before = manager?.Objectives.ToList();
            try
            {
                unassign.Invoke(workstation, new object[] { character });
            }
            finally
            {
                //unassigning also has them put their work things away and change clothes: they're not leaving the job. Only those: losing
                //an order can also make the game renew their whole list, and it crashes without the basic ones (idling)
                if (before != null) { manager?.Objectives.RemoveAll(o => o is AIObjectiveCleanupItem or AIObjectiveGetItem && !before.Contains(o)); }
                assign.Invoke(workstation, new object[] { character });
            }
        }

        public static int GetAssignedCount(Item item)
        {
            if (GetWorkstation(item) is not ItemComponent workstation) { return 0; }
            assignedCountProperty ??= workstation.GetType().GetProperty("AssignedNPCCount", BindingFlags.Instance | BindingFlags.Public);
            return assignedCountProperty?.GetValue(workstation) is int count ? count : 0;
        }
    }
}
