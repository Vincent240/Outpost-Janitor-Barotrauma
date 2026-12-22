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

        // ---------- helpers ----------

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
