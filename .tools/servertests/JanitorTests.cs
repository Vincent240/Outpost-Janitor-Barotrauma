#nullable enable
// Tests of the janitor on a real server, run by ClaudeMonitor's test server (see run.sh). Each test starts from a fresh copy of the save.
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ServerTests
{
    public static class JanitorTests
    {
        private const double OnDutyTime = 120.0;

        // ---------- tests ----------

        /// <summary>A long shift with everything as it was saved: the janitor should stay on duty (short interruptions are fine).</summary>
        public static IEnumerable<Wait> StaysOnDuty(Game g)
        {
            foreach (Wait w in StartDuty(g, prepare: false)) { yield return w; }
            double offSince = double.NaN, longest = 0, nextNote = 0;
            yield return g.UpTo(330, () =>
            {
                if (g.Time > nextNote)
                {
                    nextNote = g.Time + 30;
                    string status = g.Command("janitorstatus").FirstOrDefault(l => l.Contains(Janitor(g).Name)) ?? "?";
                    g.Note($"{status[(status.IndexOf(Janitor(g).Name) + Janitor(g).Name.Length + 2)..]} {{{Describe(Janitor(g))}}}");
                }
                if (IsOnDuty(g)) { offSince = double.NaN; return false; }
                if (double.IsNaN(offSince)) { offSince = g.Time; }
                longest = Math.Max(longest, g.Time - offSince);
                return longest > 60;
            });
            g.Check(longest <= 60, $"never off duty for more than 60 s (longest: {longest:0} s, by {g.Time:0} s)");
        }

        public static IEnumerable<Wait> GoesOnDuty(Game g)
        {
            foreach (string line in g.Command("janitortest")) { g.Note(line); }
            foreach (Wait w in StartDuty(g)) { yield return w; }
            yield return g.Until(() => Janitor(g).CharacterHealth.GetAffliction("janitoronduty") is { Strength: > 100.0f }, 10, "the Janitor on duty buff is on");
        }

        public static IEnumerable<Wait> KillsScurrywags(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Character janitor = Janitor(g);
            Hull room = Rooms(g).Where(h => h != janitor.CurrentHull).OrderBy(h => Vector2.Distance(h.WorldPosition, janitor.WorldPosition)).First();
            var pests = Enumerable.Range(0, 2).Select(i => Character.Create("scurrywag", Floor(room) + new Vector2(i * 40, 0), $"pest{i}")).ToList();
            g.Note($"2 scurrywags in {room.DisplayName}");
            yield return g.Until(() => pests.All(p => p.Removed || p.IsDead), 240, "both scurrywags are dead");
            g.Check(!janitor.IsDead && !janitor.IsUnconscious, $"the janitor is fine (health {janitor.HealthPercentage:0}%)");
        }

        public static IEnumerable<Wait> ClearsInfestedVent(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            var vent = Vents(g).First();
            Set(vent, "IsInfested", true);
            Set(vent, "InfestationProgress", 0.5f);
            g.Check(IsInfested(vent), $"a vent in {vent.Item.CurrentHull?.DisplayName} is infested");
            yield return g.Until(() => !IsInfested(vent), 300, "the vent is clear again");
        }

        public static IEnumerable<Wait> ScrubsWalls(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Hull room = Rooms(g).Where(h => h.SupportsPaintedColors && h.BackgroundSections.Count > 0).OrderBy(h => h.BackgroundSections.Count).ElementAt(2);
            foreach (var section in room.BackgroundSections) { room.IncreaseSectionColorOrStrength(section, section.DirtColor, 0.3f, requiresUpdate: false, isCleaning: false); }
            room.AddDecal("blood".ToIdentifier(), Floor(room) + new Vector2(0, 60), 1.0f, isNetworkEvent: false, multiplyByPrefabScale: true, spriteIndex: null);
            float before = room.AverageDirtiness;
            g.Check(before > 0.2f, $"{room.DisplayName} is filthy ({before:0.00}, {room.DecalCount} decal(s))");
            yield return g.Until(() => room.AverageDirtiness < 0.03f && room.DecalCount == 0, 400, "the room is clean");
        }

        public static IEnumerable<Wait> RemovesCreatureCorpse(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Character janitor = Janitor(g);
            Hull room = Rooms(g).Where(h => h != janitor.CurrentHull).OrderBy(h => Vector2.Distance(h.WorldPosition, janitor.WorldPosition)).First();
            Character corpse = Character.Create("crawler", Floor(room), "corpse");
            corpse.Kill(CauseOfDeathType.Unknown, null);
            g.Note($"a dead crawler in {room.DisplayName}");
            yield return g.Until(() => corpse.Removed, 420, "the body is gone");
        }

        public static IEnumerable<Wait> TidiesLooseItems(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            RemoveLooseItems(g);
            var dropped = new List<Item>();
            foreach (string id in new[] { "steel", "wrench", "plastic" }) { Spawn(id, Floor(Janitor(g).CurrentHull), dropped); }
            yield return g.Until(() => dropped.Count == 3, 5, "3 items are on the floor");
            yield return g.Until(() => dropped.All(i => !i.Removed && i.ParentInventory != null && i.GetRootInventoryOwner() is Item), 420, "all of them are put away");
            foreach (Item item in dropped) { g.Note($"{item.Name} is in {item.RootContainer?.Name} [{item.RootContainer?.Tags}]"); }
        }

        /// <summary>Two cabinets in a row: the user saw the janitor stop sorting after the first job (2026-12-16).</summary>
        public static IEnumerable<Wait> SortsCabinetsTwice(Game g)
        {
            var (medical, materials) = LabelTwoCabinets(g);
            RemoveLooseItems(g);
            foreach (Wait w in StartDuty(g)) { yield return w; }
            for (int round = 1; round <= 2; round++)
            {
                var wrong = new List<Item>();
                foreach (string id in new[] { "steel", "plastic", "copper" }) { Spawn(id, medical, wrong); }
                yield return g.Until(() => wrong.Count == 3, 5, $"round {round}: 3 materials are in the medical cabinet");
                yield return g.Until(() => wrong.All(i => i.RootContainer == materials), 600, $"round {round}: they're in the materials cabinet");
            }
        }

        public static IEnumerable<Wait> EmptiesToSortingCabinet(Game g)
        {
            var (medical, materials) = LabelTwoCabinets(g);
            Item unload = Cabinets(g).First(c => c != medical && c != materials);
            Empty(unload);
            unload.Tags += ",janitorunload";
            RemoveLooseItems(g);
            foreach (Wait w in StartDuty(g)) { yield return w; }
            var steel = new List<Item>();
            var remedy = new List<Item>();
            Spawn("steel", unload, steel);
            //something for medical cabinets that nobody would take to treat a patient
            string medicalId = ItemPrefab.Prefabs.Where(p => p.PreferredContainers.Any(c => c.Primary.Contains("medcab".ToIdentifier())) &&
                !p.Tags.Contains("medical".ToIdentifier())).OrderBy(p => p.Identifier.Value).First().Identifier.Value;
            Spawn(medicalId, unload, remedy);
            yield return g.Until(() => steel.Count + remedy.Count == 2, 5, $"steel and {medicalId} are in the To Sorting cabinet");
            bool Sorted() => steel[0].RootContainer == materials && remedy[0].RootContainer == medical;
            yield return g.UpTo(200, Sorted);
            foreach (Item item in steel.Concat(remedy)) { g.Note($"{item.Name} is in {item.RootContainer?.Name} {item.RootContainer?.ID} [{item.RootContainer?.Tags}], removed: {item.Removed}"); }
            g.Check(Sorted(), "each is in the cabinet with its label");
        }

        /// <summary>
        /// A containment chamber's only switch is outside. The janitor goes in to scrub, shuts the door behind them (the game's bots
        /// do that) and can't get out: stuck for good, and the air runs out (found 2026-12-22). Leave everything as it was saved:
        /// with the other rooms cleaned and the other dwellers gone, the janitor got out in time.
        /// </summary>
        public static IEnumerable<Wait> IsNotTrappedInContainment(Game g)
        {
            Door door = Item.ItemList.Where(i => i.Submarine == g.Outpost && i.HasTag("containmentdoor".ToIdentifier()))
                .Select(i => i.GetComponent<Door>()).FirstOrDefault(d => d?.LinkedGap != null) ?? throw new TestFailedException("This outpost has no containment chamber.");
            Hull chamber = door.LinkedGap.linkedTo.OfType<Hull>().OrderBy(h => h.Volume).First();
            foreach (Wait w in StartDuty(g, prepare: false)) { yield return w; }
            var isTrap = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("OutpostJanitor.RoomExits")).First(t => t != null)!.GetMethod("IsTrap")!;
            var traps = Hull.HullList.Where(h => h.Submarine == g.Outpost && isTrap.Invoke(null, new object[] { h, Janitor(g) }) is true).ToList();
            g.Note($"rooms the janitor stays out of: {string.Join(", ", traps.Select(h => $"{h.DisplayName} #{h.ID}"))} (of {Hull.HullList.Count(h => h.Submarine == g.Outpost)})");
            g.Check(door.IsOpen && chamber.AverageDirtiness > 0.03f, $"the chamber ({chamber.DisplayName} #{chamber.ID}) is dirty ({chamber.AverageDirtiness:0.00}) and its door is open");
            bool entered = false;
            double lockedInSince = double.NaN;
            bool Trapped()
            {
                if (!entered && Janitor(g).CurrentHull == chamber) { entered = true; g.Note("the janitor goes into the chamber"); }
                if (Janitor(g).CurrentHull != chamber || door.IsOpen) { lockedInSince = double.NaN; return false; }
                if (double.IsNaN(lockedInSince)) { lockedInSince = g.Time; g.Note("the janitor is inside and the door is shut"); }
                return g.Time - lockedInSince > 45;
            }
            //once the walls are done and they've moved on to tidying, they're not going in any more
            double nextLook = 0;
            bool movedOn = false;
            bool MovedOn()
            {
                if (g.Time < nextLook) { return movedOn; }
                nextLook = g.Time + 2;
                return movedOn = !entered && string.Join("", g.Command("janitorstatus")).Contains("tidying up loose items");
            }
            yield return g.UpTo(240, () => Trapped() || MovedOn());
            g.Note($"dirt left in the chamber: {chamber.AverageDirtiness:0.00}; the janitor {(entered ? "went in" : "never went in")}");
            g.Check(!Trapped(), $"the janitor doesn't get locked in the chamber (air left: {chamber.OxygenPercentage:0}%)");
        }

        public static IEnumerable<Wait> UninstallCommandCleansUp(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Character janitor = Janitor(g);
            foreach (string line in g.Command("janitoruninstall confirm")) { g.Note(line); }
            yield return g.Until(() => !Item.ItemList.Any(i => i.Prefab.ContentPackage?.Name == "Outpost Janitor" && !i.Removed), 10, "none of the mod's items are left");
            yield return g.Until(() => janitor.CharacterHealth.GetAffliction("janitoronduty") is null or { Strength: <= 0.0f }, 10, "the buff is gone");
            g.Check(!janitor.IsDead, "the dweller is fine");
        }

        // ---------- production while away ----------

        /// <summary>
        /// The DLC's workstation_goods only tracks items a workstation has already produced. The first can made in a new outpost used to
        /// set the count to a fraction of a can, and coming back removed the cans that were there already.
        /// </summary>
        public static IEnumerable<Wait> FirstProductionKeepsCans(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Item station = Station(g);
            ForgetItem(g, "pesticidecan");
            RemoveAll(g, "pesticidecan");
            var cans = new List<Item>();
            yield return g.Pause(1);
            for (int i = 0; i < 2; i++) { Spawn("pesticidecan", station, cans); }
            yield return g.Until(() => cans.Count == 2, 5, "the outpost has 2 pesticide cans, and has never made any");
            yield return g.Pause(5);
            TripAway(g, shifts: 1);
            yield return g.Pause(2);
            int left = CountInOutpost(g, "pesticidecan");
            g.Check(left >= 2, $"both are still there after a shift away ({left})");
        }

        /// <summary>The setting adds scrap to the station's production, and the scrap that's already in the outpost stays.</summary>
        public static IEnumerable<Wait> FindsScrap(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            string Produces() => string.Join(", ", Produced(Station(g)));
            g.Check(!Produces().Contains("scrap"), $"off by default ({Produces()})");
            RemoveAll(g, "scrap");
            ForgetItem(g, "scrap");
            yield return g.Pause(1);
            Item cabinet = Cabinets(g).First();
            Empty(cabinet);
            yield return g.Pause(1);
            var scrap = new List<Item>();
            for (int i = 0; i < 5; i++) { Spawn("scrap", cabinet, scrap); }
            yield return g.Until(() => scrap.Count == 5, 5, "the outpost has 5 scrap");
            SetFindScrap(true);
            yield return g.Until(() => Produces().Contains("0.5 scrap"), 5, "turning the setting on adds 0.5 scrap per shift");
            TripAway(g, shifts: 1);
            yield return g.Pause(1);
            g.Check(CountInOutpost(g, "scrap") == 5, $"after 1 shift there are still 5 ({CountInOutpost(g, "scrap")})");
            TripAway(g, shifts: 3);
            yield return g.Pause(1);
            g.Check(CountInOutpost(g, "scrap") == 7, $"after 3 more there are 7 ({CountInOutpost(g, "scrap")})");
            //turned on while the outpost isn't loaded: only the DLC's other resources know how much scrap there is
            TripAway(g, shifts: 2, afterLeaving: () => { ForgetItem(g, "scrap"); UpdateProduction(); });
            yield return g.Pause(1);
            g.Check(CountInOutpost(g, "scrap") == 8, $"turned on while away: 2 more shifts make 8 ({CountInOutpost(g, "scrap")})");
            for (int i = 0; i < 55; i++) { Spawn("scrap", cabinet, scrap); }
            yield return g.Until(() => CountInOutpost(g, "scrap") == 63, 5, "the outpost has 63 scrap");
            TripAway(g, shifts: 8);
            yield return g.Pause(1);
            g.Check(CountInOutpost(g, "scrap") == 64, $"8 more shifts stop at 2 full stacks, 64 ({CountInOutpost(g, "scrap")})");
            SetFindScrap(false);
            yield return g.Until(() => !Produces().Contains("scrap"), 5, "turning it off stops it");
            g.Check(Produces().Contains("pesticidecan"), $"the cans are still made ({Produces()})");
        }

        // ---------- the station's locker ----------

        public static IEnumerable<Wait> LockerSlots(Game g)
        {
            yield return g.Until(() => FindJanitor(g) != null, 30, "the round is on");
            Item? station = null;
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["janitorstation"], Floor(Rooms(g).First()) + new Vector2(0, 60), g.Outpost, onSpawned: i => station = i);
            yield return g.Until(() => station != null && station.OwnInventory.AllItems.Count() == 5, 10, "a new station comes stocked with 5 items");
            Inventory inventory = station!.OwnInventory;
            string Slots() => string.Join(" | ", Enumerable.Range(0, inventory.Capacity).Select(i => string.Join("+", inventory.GetItemsAt(i).Select(it => it.Prefab.Identifier.Value))));
            g.Check(Slots() == "sprayer | ethanol+ethanol | pesticidecan | pesticidecan |  | ", $"each in its slot: {Slots()}");

            string[] ids = { "sprayer", "ethanol", "pesticidecan", "weldingtool", "weldingfueltank", "steel" };
            var locker = station.GetComponent<ItemContainer>();
            string Takes(int slot) => string.Join("+", ids.Where(id => locker.CanBeContained(ItemPrefab.Prefabs[id], slot)));
            string all = "sprayer+ethanol+pesticidecan+weldingtool+weldingfueltank";
            string expected = $"sprayer | ethanol | pesticidecan | {all} | {all} | {all}";
            string takes = string.Join(" | ", Enumerable.Range(0, 6).Select(Takes));
            g.Check(takes == expected, $"slots take: {takes}");

            //an older save with everything in the other order: can, ethanol x2, can, sprayer
            var saved = inventory.AllItems.ToList();
            Item[] cans = saved.Where(i => i.Prefab.Identifier == "pesticidecan").ToArray(), ethanol = saved.Where(i => i.Prefab.Identifier == "ethanol").ToArray();
            Item sprayer = saved.First(i => i.Prefab.Identifier == "sprayer");
            foreach (Item item in saved) { inventory.RemoveItem(item); }
            List<ushort> Ids(params Item[] items) => items.Select(i => i.ID).ToList();
            typeof(ItemContainer).GetField("itemIds", Any)!.SetValue(locker, new[] { Ids(cans[0]), Ids(sprayer), Ids(ethanol), Ids(), Ids(cans[1]), Ids() });
            station.OnMapLoaded();
            g.Note($"loaded from the older save: {Slots()}");
            g.Check(saved.All(i => i.ParentInventory == inventory), "nothing fell out");
        }

        // ---------- helpers ----------

        private static Item Station(Game g) => Item.ItemList.First(i => i.Submarine == g.Outpost && i.Prefab.Identifier == "janitorstation" && !i.Removed);

        private static int CountInOutpost(Game g, string id) =>
            Item.ItemList.Count(i => i.Prefab.Identifier == id && i.Submarine == g.Outpost && !i.Removed && i.GetRootInventoryOwner() is not Character);

        private static void RemoveAll(Game g, string id)
        {
            foreach (Item item in Item.ItemList.Where(i => i.Prefab.Identifier == id && i.Submarine == g.Outpost).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
        }

        private const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        private static object OutpostData()
        {
            Type type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("HomeAndHarbor.PersistentOutpostData")).First(t => t != null)!;
            return type.GetMethod("GetPersistentOutpostData", Any, null, new[] { typeof(Location) }, null)!.Invoke(null, new object[] { GameMain.GameSession.Campaign!.Map.CurrentLocation })!;
        }

        private static object Manager(object data) => data.GetType().GetProperty("ResourceManager", Any)!.GetValue(data)!;
        private static List<object> Resources(object data)
        {
            object manager = Manager(data);
            object? all = manager.GetType().GetProperty("Resources", Any)?.GetValue(manager) ?? manager.GetType().GetField("Resources", Any)?.GetValue(manager);
            return ((System.Collections.IEnumerable)all!).Cast<object>().ToList();
        }

        /// <summary>Item amounts by resource, for the resources that count items (in units of the resource).</summary>
        private static IEnumerable<(string Resource, Dictionary<Identifier, float> Amounts)> ItemAmounts(object data)
        {
            foreach (object resource in Resources(data).Where(r => r.GetType().Name == "ItemResource"))
            {
                yield return (resource.GetType().GetProperty("Identifier", Any)?.GetValue(resource)?.ToString() ?? resource.GetType().GetField("Identifier", Any)?.GetValue(resource)?.ToString() ?? "?",
                    (Dictionary<Identifier, float>)resource.GetType().GetField("itemAmountsByIdentifier", Any)!.GetValue(resource)!);
            }
        }

        /// <summary>As if no workstation had ever produced this.</summary>
        private static void ForgetItem(Game g, string id)
        {
            foreach (var (_, amounts) in ItemAmounts(OutpostData()).Where(r => r.Resource == "workstation_goods")) { amounts.Remove(id.ToIdentifier()); }
        }

        private static IEnumerable<string> Produced(Item station)
        {
            object generator = Generator(station);
            foreach (object entry in (System.Collections.IEnumerable)generator.GetType().GetField("ProducedResourcesList", Any)!.GetValue(generator)!)
            {
                var items = (Dictionary<Identifier, float>)entry.GetType().GetProperty("ItemResourceAddedItems", Any)!.GetValue(entry)!;
                yield return FormattableString.Invariant($"{entry.GetType().GetProperty("Amount", Any)!.GetValue(entry)} {string.Join("/", items.Keys)}");
            }
        }

        private static Type ModType(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("OutpostJanitor." + name)).First(t => t != null)!;
        private static void SetFindScrap(bool on) =>
            ((Barotrauma.Plugins.BooleanSetting)ModType("JanitorPlugin").GetField("FindScrap", Any)!.GetValue(null)!).Value = on;
        private static void UpdateProduction()
        {
            ModType("StationProduction").GetMethod("Reset", Any)!.Invoke(null, null);
            ModType("StationProduction").GetMethod("Update", Any)!.Invoke(null, null);
        }

        private static object Generator(Item station)
        {
            ItemComponent workstation = station.Components.First(c => c.GetType().Name == "WorkstationComponent");
            return workstation.GetType().GetProperty("ResourceGenerator", Any)!.GetValue(workstation)!;
        }

        /// <summary>What the DLC does to the outpost's items when you leave, work shifts pass and you come back (without unloading the outpost).</summary>
        private static void TripAway(Game g, int shifts, Action? afterLeaving = null)
        {
            object data = OutpostData();
            void Call(object resource, string method)
            {
                var info = resource.GetType().GetMethod(method, Any)!;
                info.Invoke(resource, info.GetParameters().Select((p, i) => i == 0 ? g.Outpost : i == 1 ? data : p.DefaultValue).ToArray());
            }
            foreach (object resource in Resources(data)) { Call(resource, "OnOutpostExited"); }
            afterLeaving?.Invoke();
            object generator = Generator(Station(g));
            g.Note($"generator active: {generator.GetType().GetProperty("IsActive", Any)!.GetValue(generator)}");
            for (int i = 0; i < shifts; i++)
            {
                generator.GetType().GetMethod("Tick", Any)!.Invoke(generator, new object[] { data, new Dictionary<Identifier, float>() });
            }
            foreach (var (resource, amounts) in ItemAmounts(data))
            {
                foreach (string id in new[] { "pesticidecan", "scrap" })
                {
                    if (amounts.TryGetValue(id.ToIdentifier(), out float amount)) { g.Note($"away: {resource} has {amount:0.00} {id}"); }
                }
            }
            foreach (object resource in Resources(data)) { Call(resource, "OnOutpostEntered"); }
        }


        /// <summary>Gets everything that would distract the janitor out of the way and waits until they're on duty.</summary>
        private static IEnumerable<Wait> StartDuty(Game g, bool prepare = true)
        {
            g.TraceCommand = "janitorstatus";
            if (prepare) { RemoveDistractions(g); }
            yield return g.Until(() => FindJanitor(g) != null, 30, "a dweller is assigned to the Janitor's Station");
            g.Focus = Janitor(g);
            g.TraceDetails = () => Describe(Janitor(g));
            //the save has the buff from last time
            if (Janitor(g).CharacterHealth.GetAffliction("janitoronduty") is Affliction saved) { saved.Strength = 0.0f; }
            yield return g.Until(() => IsOnDuty(g), OnDutyTime, $"{Janitor(g).Name} is on duty");
        }

        private static void RemoveDistractions(Game g)
        {
            foreach (Hull hull in Hull.HullList.Where(h => h.Submarine == g.Outpost))
            {
                Clean(hull);
            }
            foreach (var vent in Vents(g).Where(IsInfested)) { vent.GetType().GetMethod("RemoveInfestation")!.Invoke(vent, null); }
            foreach (Character pest in Character.CharacterList.Where(c => c.SpeciesName == "scurrywag").ToList()) { Entity.Spawner.AddEntityToRemoveQueue(pest); }
            //wounded dwellers keep calling the janitor (and each other) away, and use up medicine
            foreach (Character c in Character.CharacterList.Where(c => c.IsHuman && c.Submarine == g.Outpost)) { c.CharacterHealth.RemoveAllAfflictions(); }
        }

        private static void Clean(Hull hull)
        {
            foreach (var section in hull.BackgroundSections) { hull.SetSectionColorOrStrength(section, null, -1.0f); }
            if (hull.BackgroundSections.Count > 0) { hull.IncreaseSectionColorOrStrength(hull.BackgroundSections[0], null, 0.0f, requiresUpdate: false, isCleaning: true); }
            foreach (Decal decal in Decals(hull)) { decal.Clean(-1.0f); }
        }

        private static string Describe(Character c)
        {
            var ai = c.AIController as HumanAIController;
            string Rooms(IEnumerable<Hull>? hulls) => hulls == null ? "?" : string.Join("/", hulls.Select(h => $"{h.DisplayName}#{h.ID}(air {h.OxygenPercentage:0} water {h.WaterPercentage:0} fires {h.FireSources.Count})"));
            string hurt = string.Join(", ", c.CharacterHealth.GetAllAfflictions().Where(a => !a.Prefab.IsBuff && a.Strength > 1).Select(a => $"{a.Identifier} {a.Strength:0}"));
            return $"health {c.HealthPercentage:0}%, breath {c.OxygenAvailable:0}, in {c.CurrentHull?.DisplayName}#{c.CurrentHull?.ID}, wearing {string.Join("+", c.Inventory.AllItems.Where(i => c.HasEquippedItem(i)).Select(i => i.Prefab.Identifier))}, hurt: {hurt}, " +
                $"team {c.TeamID} in {c.Submarine?.Info?.Name}, objective {ai?.ObjectiveManager.CurrentObjective?.GetType().Name}, orders {ai?.ObjectiveManager.CurrentOrders.Count}, unsafe: {Rooms(ai?.UnsafeHulls)}, unreachable: {Rooms(ai?.UnreachableHulls)}";
        }

        private static bool IsOnDuty(Game g)
        {
            string line = g.Command("janitorstatus").FirstOrDefault(l => l.Contains($": {Janitor(g).Name}: ")) ?? "";
            return line.Length > 0 && !new[] { "not on duty", "off duty", "not working", ": dead" }.Any(line.Contains);
        }

        /// <summary>Things lying around that the janitor would tidy up before getting to the job a test is about.</summary>
        private static void RemoveLooseItems(Game g)
        {
            var loose = Item.ItemList.Where(i => i.Submarine == g.Outpost && i.ParentInventory == null && i.body is { Enabled: true } &&
                i.GetComponent<Pickable>() is { IsAttached: false }).ToList();
            foreach (Item item in loose) { Entity.Spawner.AddEntityToRemoveQueue(item); }
            g.Note($"removed {loose.Count} loose item(s)");
        }

        private static Character Janitor(Game g) => FindJanitor(g) ?? throw new TestFailedException("The janitor is gone.");

        /// <summary>The dweller janitorstatus names (the mod finds them the way Home &amp; Harbor stores them).</summary>
        private static Character? FindJanitor(Game g)
        {
            if (janitor is { Removed: false }) { return janitor; }
            string status = string.Join("\n", g.Command("janitorstatus"));
            return janitor = Character.CharacterList.FirstOrDefault(c => c.IsHuman && !c.IsDead && status.Contains($": {c.Name}: "));
        }
        private static Character? janitor;

        private static List<Hull> Rooms(Game g) => Hull.HullList.Where(h => h.Submarine == g.Outpost && !h.IsWetRoom && h.Volume > 50000).ToList();
        private static Vector2 Floor(Hull hull) => new(hull.WorldPosition.X, hull.WorldRect.Y - hull.WorldRect.Height + 50);

        private static IEnumerable<Decal> Decals(Hull hull) =>
            ((IEnumerable<Decal>)typeof(Hull).GetField("decals", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(hull)!).ToList();

        private static List<ItemComponent> Vents(Game g) => Item.ItemList.Where(i => i.Submarine == g.Outpost)
            .SelectMany(i => i.Components).Where(c => c.GetType().Name == "InfestableVentComponent").ToList();
        private static bool IsInfested(ItemComponent vent) => vent.SerializableProperties["isinfested".ToIdentifier()].GetValue(vent) is true;
        private static void Set(ItemComponent component, string property, object value) =>
            component.SerializableProperties[property.ToIdentifier()].TrySetValue(component, value);

        private static void Spawn(string id, Vector2 position, List<Item> into) =>
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs[id], position, onSpawned: into.Add);
        private static void Spawn(string id, Item container, List<Item> into) =>
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs[id], container.OwnInventory, onSpawned: into.Add);

        /// <summary>Plain cabinets: no machines, crates, shelves or workstations.</summary>
        private static List<Item> Cabinets(Game g) => Item.ItemList.Where(i => i.Submarine == g.Outpost && i.ParentInventory == null &&
            i.Prefab.Identifier.Value is "mediumsteelcabinet" or "suppliescabinet" or "opdeco_medcompartment3").OrderBy(i => i.ID).ToList();

        private static void Empty(Item cabinet)
        {
            foreach (Item item in cabinet.OwnInventory.AllItemsMod) { Entity.Spawner.AddEntityToRemoveQueue(item); }
        }

        /// <summary>One empty cabinet labeled Medical and one labeled Materials; every other cabinet loses its labels, so only these need sorting.</summary>
        private static (Item Medical, Item Materials) LabelTwoCabinets(Game g)
        {
            var cabinets = Cabinets(g).Where(c => c.Prefab.Identifier == "mediumsteelcabinet").ToList();
            g.Check(cabinets.Count >= 3, $"the outpost has 3 or more steel cabinets ({cabinets.Count})");
            foreach (Item cabinet in Item.ItemList.Where(i => i.Submarine == g.Outpost && i.ParentInventory == null && i.HasTag("container".ToIdentifier())).ToList())
            {
                if (cabinet.Prefab.Identifier.Value.Contains("cabinet") || cabinet.Prefab.Identifier.Value.Contains("compartment")) { cabinet.Tags = "container"; }
            }
            foreach (Item cabinet in cabinets) { Empty(cabinet); }
            cabinets[0].Tags += ",medcab";
            cabinets[1].Tags += ",storagecab";
            foreach (Item cabinet in cabinets.Take(2)) { g.Note($"{cabinet.Name} {cabinet.ID} in {cabinet.CurrentHull?.DisplayName}: [{cabinet.Tags}]"); }
            return (cabinets[0], cabinets[1]);
        }
    }
}
