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

        /// <summary>Scrap over real rounds: the outpost is unloaded, saved and loaded again between them (unlike FindsScrap).</summary>
        public static IEnumerable<Wait> ScrapOverRealRounds(Game g)
        {
            foreach (Wait w in ReadyForScrap(g, on: true)) { yield return w; }
            double expected = CountInOutpost(g, "scrap");
            foreach (int shifts in new[] { 1, 1, 5 })
            {
                yield return g.NextRound(shifts);
                yield return g.Pause(3);
                expected += shifts * 0.5;
                NoteScrap(g, $"after a round of {shifts} shift(s)");
                g.Check(CountInOutpost(g, "scrap") == (int)expected, $"{expected} expected: {CountInOutpost(g, "scrap")} whole scrap in the outpost");
            }

            //the crew uses some
            foreach (Item item in ScrapIn(g).Take(3)) { Entity.Spawner.AddEntityToRemoveQueue(item); }
            yield return g.Pause(1);
            expected -= 3;
            yield return g.NextRound(2);
            yield return g.Pause(3);
            expected += 1;
            NoteScrap(g, "after the crew took 3 and 2 more shifts");
            g.Check(CountInOutpost(g, "scrap") == (int)expected, $"used scrap stays used: {expected} expected, {CountInOutpost(g, "scrap")} found");
        }

        /// <summary>The control: with the setting off, the same rounds leave the outpost's scrap alone.</summary>
        public static IEnumerable<Wait> NoScrapWhenOff(Game g)
        {
            foreach (Wait w in ReadyForScrap(g, on: false)) { yield return w; }
            int before = CountInOutpost(g, "scrap");
            foreach (int shifts in new[] { 1, 5 })
            {
                yield return g.NextRound(shifts);
                yield return g.Pause(3);
                NoteScrap(g, $"after a round of {shifts} shift(s)");
                g.Check(CountInOutpost(g, "scrap") == before, $"still {before} ({CountInOutpost(g, "scrap")})");
            }
        }

        /// <summary>Nobody assigned to the station: no scrap, even with the setting on.</summary>
        public static IEnumerable<Wait> NoScrapWithoutJanitor(Game g)
        {
            foreach (Wait w in ReadyForScrap(g, on: true)) { yield return w; }
            int before = CountInOutpost(g, "scrap");
            object manager = OutpostData().GetType().GetField("DwellerManager", Any)!.GetValue(OutpostData())!;
            manager.GetType().GetMethod("AssignCharacterToWorkstation", Any)!.Invoke(manager, new object?[] { Janitor(g), 0, true, null });
            yield return g.Pause(3);
            g.Note($"generator active: {Generator(Station(g)).GetType().GetProperty("IsActive", Any)!.GetValue(Generator(Station(g)))}");
            yield return g.NextRound(5);
            yield return g.Pause(3);
            NoteScrap(g, "after 5 shifts with nobody assigned");
            g.Check(CountInOutpost(g, "scrap") == before, $"still {before} ({CountInOutpost(g, "scrap")})");
        }

        /// <summary>Stops at 2 full stacks, and leaves alone what's above that.</summary>
        public static IEnumerable<Wait> ScrapStopsAtTwoStacks(Game g)
        {
            foreach (Wait w in ReadyForScrap(g, on: true)) { yield return w; }
            int max = 2 * ItemPrefab.Prefabs["scrap"].MaxStackSize;
            foreach (Wait w in AddScrap(g, max - 1 - CountInOutpost(g, "scrap"))) { yield return w; }
            yield return g.NextRound(5);
            yield return g.Pause(3);
            NoteScrap(g, "after 5 shifts from one below the limit");
            g.Check(CountInOutpost(g, "scrap") == max, $"stops at {max} ({CountInOutpost(g, "scrap")})");
            foreach (Wait w in AddScrap(g, 20)) { yield return w; }
            yield return g.NextRound(5);
            yield return g.Pause(3);
            NoteScrap(g, "after 5 shifts from 20 above it");
            g.Check(CountInOutpost(g, "scrap") == max + 20, $"the crew's own scrap above the limit stays: {max + 20} ({CountInOutpost(g, "scrap")})");
        }

        private static IEnumerable<Wait> ReadyForScrap(Game g, bool on)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            g.Note($"scrap in the save: {CountInOutpost(g, "scrap")}");
            foreach (Wait w in AddScrap(g, 5)) { yield return w; }
            SetFindScrap(on);
            yield return g.Pause(3);
            NoteScrap(g, $"the setting is {(on ? "on" : "off")}");
        }

        private static IEnumerable<Wait> AddScrap(Game g, int count)
        {
            var added = new List<Item>();
            Item cabinet = Cabinets(g).OrderByDescending(c => c.OwnInventory.HowManyCanBePut(ItemPrefab.Prefabs["scrap"], null)).First();
            for (int i = 0; i < count; i++) { Spawn("scrap", cabinet, added); }
            yield return g.Until(() => added.Count == count, 5, $"added {count} scrap to {cabinet.Name} {cabinet.ID}");
        }

        private static List<Item> ScrapIn(Game g) => Item.ItemList.Where(i => i.Prefab.Identifier == "scrap" && i.Submarine == g.Outpost && !i.Removed && i.GetRootInventoryOwner() is not Character).ToList();

        private static void NoteScrap(Game g, string when)
        {
            string places = string.Join(", ", ScrapIn(g).GroupBy(i => i.ParentInventory == null ? $"the floor of {i.CurrentHull?.DisplayName}" : $"{i.RootContainer?.Name} {i.RootContainer?.ID}").Select(p => $"{p.Count()} in {p.Key}"));
            string counted = string.Join(", ", ItemAmounts(OutpostData()).Where(r => r.Amounts.ContainsKey("scrap".ToIdentifier())).Select(r => $"{r.Resource} {r.Amounts["scrap".ToIdentifier()]:0.00}"));
            g.Note($"{when}: {CountInOutpost(g, "scrap")} scrap ({places}); DLC counts: {counted}; station makes: {string.Join(", ", Produced(Station(g)))}");
        }

        // ---------- several janitors (3 stations: the most the device catalog allows in one outpost) ----------

        /// <summary>Two whole work shifts (20 minutes) with new work every minute, then a real round end: everyone keeps working, nobody doubles up.</summary>
        public static IEnumerable<Wait> ThreeJanitorsTwoShifts(Game g)
        {
            foreach (Wait w in StartTeam(g)) { yield return w; }
            SetFindScrap(true);
            var log = new TeamLog(g, team);
            var problems = new List<string>();
            void Expect(bool ok, string what) { g.Note((ok ? "GOOD " : "PROBLEM ") + what); if (!ok) { problems.Add(what); } }
            var jobs = new List<Job>();
            double start = g.Time, nextJob = start + 5, nextNote = start + 120;
            var bodies = new Dictionary<Character, BodyWatch>();
            yield return g.UpTo(1205, () =>
            {
                log.Sample();
                foreach (Character body in Character.CharacterList.Where(b => b.IsDead && b.SpeciesName == "crawler"))
                {
                    if (!bodies.TryGetValue(body, out BodyWatch? bodyWatch)) { bodies[body] = bodyWatch = new BodyWatch(g, body, $"body {bodies.Count + 1}"); }
                    bodyWatch.Sample();
                }
                foreach (Job job in jobs.Where(j => j.DoneAt < 0 && j.IsDone())) { job.DoneAt = g.Time; }
                if (g.Time >= nextJob && g.Time - start < 900) { nextJob += 60; jobs.Add(AddJob(g, jobs.Count)); }
                if (g.Time >= nextNote) { nextNote += 120; g.Note($"{(g.Time - start) / 60:0} min: {string.Join(" | ", team.Select(c => $"{c.Name}: {State(c)}"))}"); }
                return false;
            });
            foreach (Character body in Character.CharacterList.Where(b => b.IsDead && !b.Removed && b.SpeciesName == "crawler").ToList())
            {
                foreach (Character c in team) { g.Note("left: " + WhyNot(c, body)); }
            }
            log.Report();
            foreach (Job job in jobs) { g.Note($"{job.What}: {(job.DoneAt < 0 ? $"NOT DONE ({job.State()})" : $"done after {job.DoneAt - job.AddedAt:0} s")}"); }
            Expect(jobs.All(j => j.DoneAt >= 0), $"all {jobs.Count} jobs got done ({jobs.Count(j => j.DoneAt < 0)} left)");
            foreach (Character c in team) { Expect(!c.IsDead && log.Share(c) > 0.8, $"{c.Name} worked {log.Share(c):P0} of the time (health {c.HealthPercentage:0}%)"); }
            Expect(log.LongestTogether < 5, $"no two janitors on the same target for 5 s or more (longest {log.LongestTogether:0.0} s: {log.TogetherOn})");
            int shifts = CampaignMode.GetElapsedWholeWorldStepsInCurrentRound();
            Expect(shifts == 2, $"the game counts {shifts} work shifts for this round");

            int scrap = CountInOutpost(g, "scrap");
            string[] names = team.Select(c => c.Name).OrderBy(n => n).ToArray();
            yield return g.NextRound(shifts);
            janitor = null;
            g.TraceCommand = null;
            yield return g.UpTo(OnDutyTime, () => FindTeam(g).Count == 3 && FindTeam(g).All(c => Duties(c) != null));
            Expect(FindTeam(g).Count == 3 && FindTeam(g).All(c => Duties(c) != null), "all 3 are back on duty in the next round");
            Expect(FindTeam(g).Select(c => c.Name).OrderBy(n => n).SequenceEqual(names), $"the same dwellers: {string.Join(", ", names)}");
            Expect(CountInOutpost(g, "scrap") == scrap + 3, $"3 stations x 2 shifts x 0.5 = 3 more scrap ({scrap} -> {CountInOutpost(g, "scrap")})");
            g.Check(problems.Count == 0, $"no problems ({string.Join("; ", problems)})");
        }

        /// <summary>Lots of work at once, of every kind: it's shared out.</summary>
        public static IEnumerable<Wait> ThreeJanitorsShareWork(Game g)
        {
            foreach (Wait w in StartTeam(g)) { yield return w; }
            var log = new TeamLog(g, team);
            var jobs = Enumerable.Range(0, 15).Select(i => AddJob(g, i)).ToList();
            yield return g.UpTo(600, () =>
            {
                log.Sample();
                foreach (Job job in jobs.Where(j => j.DoneAt < 0 && j.IsDone())) { job.DoneAt = g.Time; }
                return jobs.All(j => j.DoneAt >= 0);
            });
            log.Report();
            foreach (Job job in jobs) { g.Note($"{job.What}: {(job.DoneAt < 0 ? $"NOT DONE ({job.State()})" : $"done after {job.DoneAt - job.AddedAt:0} s")}"); }
            g.Check(jobs.All(j => j.DoneAt >= 0), $"all {jobs.Count} jobs got done ({jobs.Count(j => j.DoneAt < 0)} left)");
            foreach (Character c in team) { g.Check(log.Targets(c) >= 2, $"{c.Name} took on {log.Targets(c)} jobs"); }
            g.Check(log.LongestTogether < 5, $"no two janitors on the same target for 5 s or more (longest {log.LongestTogether:0.0} s: {log.TogetherOn})");
        }

        /// <summary>The control for ThreeJanitorsShareWork: the same jobs for one janitor.</summary>
        public static IEnumerable<Wait> OneJanitorSameWork(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            RemoveLooseItems(g);
            var log = new TeamLog(g, new List<Character> { Janitor(g) });
            var jobs = Enumerable.Range(0, 15).Select(i => AddJob(g, i)).ToList();
            yield return g.UpTo(1200, () =>
            {
                log.Sample();
                foreach (Job job in jobs.Where(j => j.DoneAt < 0 && j.IsDone())) { job.DoneAt = g.Time; }
                return jobs.All(j => j.DoneAt >= 0);
            });
            log.Report();
            foreach (Job job in jobs) { g.Note($"{job.What}: {(job.DoneAt < 0 ? $"NOT DONE ({job.State()})" : $"done after {job.DoneAt - job.AddedAt:0} s")}"); }
            g.Check(jobs.All(j => j.DoneAt >= 0), $"all {jobs.Count} jobs got done ({jobs.Count(j => j.DoneAt < 0)} left)");
        }

        /// <summary>One janitor, every vent of the outpost in turn (a third per test): can each be cleared?</summary>
        public static IEnumerable<Wait> ClearsEveryVent1(Game g) => ClearVents(g, 0);
        public static IEnumerable<Wait> ClearsEveryVent2(Game g) => ClearVents(g, 1);
        public static IEnumerable<Wait> ClearsEveryVent3(Game g) => ClearVents(g, 2);
        private static IEnumerable<Wait> ClearVents(Game g, int part)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            var stuck = new List<string>();
            var watch = new StuckWatch(g, Janitor(g));
            foreach (var vent in Vents(g).OrderBy(v => v.Item.ID).Where((v, i) => i % 3 == part))
            {
                Set(vent, "IsInfested", true);
                Set(vent, "InfestationProgress", 0.5f);
                double from = g.Time, next = g.Time + 25;
                yield return g.UpTo(130, () =>
                {
                    watch.Sample();
                    if (g.Time >= next) { next += 25; g.Note($"vent {vent.Item.ID}: {DescribeVent(vent)}; {State(Janitor(g))}"); }
                    return !IsInfested(vent);
                });
                bool cleared = !IsInfested(vent);
                g.Note($"vent {vent.Item.ID} in {vent.Item.CurrentHull?.DisplayName}: {(cleared ? $"cleared after {g.Time - from:0} s" : "NOT CLEARED")}");
                if (!cleared) { stuck.Add($"{vent.Item.ID} in {vent.Item.CurrentHull?.DisplayName}"); vent.GetType().GetMethod("RemoveInfestation")!.Invoke(vent, null); }
            }
            g.Check(stuck.Count == 0, $"every vent can be cleared (not: {string.Join(", ", stuck)})");
        }

        /// <summary>
        /// Janitors sometimes froze on an open hatch in the central shaft (2026-12-23), "heading to the station" for the rest of the round.
        /// Puts one on that spot (measured in this save's outpost) and sends them back to their station.
        /// </summary>
        public static IEnumerable<Wait> LeavesTheHatch(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            Hull shaft = Hull.HullList.First(h => h.ID == 4536);
            Character c = Janitor(g);
            int station = (int)ModType("WorkstationHelper").GetMethod("GetWorkstationId", Any)!.Invoke(null, new object[] { Station(g) })!;
            int frozen = 0;
            for (int i = 0; i < 3; i++)
            {
                Assign(c, 0);
                yield return g.Pause(1);
                c.SelectedSecondaryItem = null;
                c.TeleportTo(shaft.WorldPosition + new Vector2(10, 36));
                Assign(c, station);
                Vector2 from = c.WorldPosition;
                var watch = new StuckWatch(g, c);
                double start = g.Time;
                double nextLook = 0;
                int looks = 0;
                yield return g.UpTo(40, () =>
                {
                    watch.Sample();
                    if (g.Time >= nextLook && looks++ < 12)
                    {
                        nextLook = g.Time + 0.5;
                        var ai = (HumanAIController)c.AIController;
                        var path = (ai.SteeringManager as IndoorsSteeringManager)?.CurrentPath;
                        var chain = new List<string>();
                        for (AIObjective? o = ai.ObjectiveManager.CurrentObjective; o != null; o = o.CurrentSubObjective) { chain.Add(o.GetType().Name.Replace("AIObjective", "")); }
                        string Ladder(WayPoint? n) => n?.Ladders is Ladder l ? $" ladder {l.Item.ID} {(c.CanInteractWith(l.Item) ? "in reach" : "out of reach")}" : "";
                        g.Note($"look: at {c.WorldPosition - shaft.WorldPosition}, moving {c.AnimController.TargetMovement}, climbing {(c.IsClimbing ? c.SelectedSecondaryItem?.ID.ToString() : "no")}, {string.Join("/", chain)}; path {path?.Nodes.Count} at {path?.CurrentIndex} unreachable {path?.Unreachable}: " +
                            $"now {(path?.CurrentNode?.WorldPosition - c.WorldPosition)}{Ladder(path?.CurrentNode)}, next {(path?.NextNode?.WorldPosition - c.WorldPosition)}{Ladder(path?.NextNode)}");
                    }
                    return Duties(c) != null;
                });
                g.Note($"try {i + 1}: {(Duties(c) != null ? $"back on duty after {g.Time - start:0} s" : $"still off duty after 40 s, {Vector2.Distance(from, c.WorldPosition) / 100:0.0} m from the hatch, longest standstill {watch.Longest:0} s")}");
                if (Duties(c) == null) { frozen++; }
            }
            g.Check(frozen == 0, $"gets back to the station from the hatch (frozen {frozen} of 3 times)");
        }

        /// <summary>The vents in the bits of shaft between two hatches: no waypoints in there, so they're cleared from the next room. With the welder, whose reach is the shortest.</summary>
        public static IEnumerable<Wait> ClearsShaftVents(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            RemoveAll(g, "pesticidecan");
            foreach (var vent in Vents(g).Where(v => WayPoint.WayPointList.All(w => w.CurrentHull != v.Item.CurrentHull)).ToList())
            {
                Set(vent, "IsInfested", true);
                Set(vent, "InfestationProgress", 0.5f);
                yield return g.Until(() => !IsInfested(vent), 200, $"vent {vent.Item.ID} in {vent.Item.CurrentHull?.DisplayName} is clear");
            }
        }

        /// <summary>The station's order got dropped (the game does that when it finds no way there): the station gives it again.</summary>
        public static IEnumerable<Wait> GetsDroppedOrderBack(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Character c = Janitor(g);
            foreach (Order order in ((HumanAIController)c.AIController).ObjectiveManager.CurrentOrders.ToList()) { if (order.Objective != null) { order.Objective.Abandon = true; } }
            yield return g.Until(() => Duties(c) == null, 5, "the order is gone");
            yield return g.Until(() => Duties(c) != null, 60, "back on duty by themselves");
            g.Check(!((HumanAIController)c.AIController).ObjectiveManager.Objectives.Any(o => o is AIObjectiveGetItem or AIObjectiveCleanupItem),
                "not sent off to change clothes or put their things away");
            yield return g.Pause(15);
            //the other way to lose it: dismissed
            foreach (Order order in ((HumanAIController)c.AIController).ObjectiveManager.CurrentOrders.ToList()) { c.SetOrder(order.GetDismissal(), false, false, true); }
            yield return g.Until(() => ((HumanAIController)c.AIController).ObjectiveManager.CurrentOrders.All(o => o.IsDismissal), 5, "dismissed");
            yield return g.Until(() => Duties(c) != null, 60, "back on duty again");
            yield return g.Pause(15);
            g.Check(Duties(c) != null && ((HumanAIController)c.AIController).ObjectiveManager.GetObjective<AIObjectiveIdle>() != null, "still on duty 15 s later");
        }

        private static string DescribeVent(ItemComponent vent)
        {
            var progress = vent.SerializableProperties["infestationprogress".ToIdentifier()].GetValue(vent);
            var near = Character.CharacterList.Where(c => c.IsHuman && Duties(c) != null).Select(c =>
            {
                var tool = c.HeldItems.FirstOrDefault();
                AIObjective? job = Duties(c)!.CurrentSubObjective?.CurrentSubObjective;
                return $"{c.Name} {Vector2.Distance(c.AnimController.AimSourceWorldPos, vent.Item.WorldPosition) / 100:0.0} m away in {c.CurrentHull?.DisplayName}, sees it: {c.CanSeeTarget(vent.Item)}, holds {tool?.Name} ({tool?.Condition:0}%), " +
                    $"reach {(tool?.GetComponent<RepairTool>() is RepairTool t ? t.CalculateReach(c) / 100 : 0):0.0} m, doing {job?.GetType().Name}/{job?.CurrentSubObjective?.GetType().Name}";
            });
            return $"infestation {progress}, at {vent.Item.WorldPosition - (vent.Item.CurrentHull?.WorldPosition ?? Vector2.Zero)} from the middle of a {vent.Item.CurrentHull?.Rect.Width}x{vent.Item.CurrentHull?.Rect.Height} room; {string.Join("; ", near)}";
        }

        /// <summary>
        /// One dead crawler at the far end of the outpost. Claims last 10 s and aren't renewed while walking, so several janitors kept taking
        /// the job from each other and turning back (2026-12-23). The control has one janitor; the other keeps the claims fresh from outside.
        /// </summary>
        public static IEnumerable<Wait> ThreeJanitorsFarBody(Game g) => FarBody(g, three: true);
        public static IEnumerable<Wait> OneJanitorFarBody(Game g) => FarBody(g, three: false);

        private static IEnumerable<Wait> FarBody(Game g, bool three)
        {
            foreach (Wait w in three ? StartTeam(g) : StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            RemoveLooseItems(g);
            if (!three) { team = new List<Character> { Janitor(g) }; }
            Hull room = Rooms(g).OrderByDescending(h => team.Min(c => Vector2.Distance(h.WorldPosition, c.WorldPosition))).First(h => h.DisplayName.Value == "Farms");
            Character corpse = Character.Create("crawler", Floor(room), "corpse");
            corpse.Kill(CauseOfDeathType.Unknown, null);
            g.Note($"a dead crawler in {room.DisplayName}, {team.Min(c => Vector2.Distance(room.WorldPosition, c.WorldPosition)) / 100:0} m from the nearest janitor");
            var claims = (Dictionary<object, (Character Owner, double Time)>)ModType("JanitorClaims").GetField("claims", Any)!.GetValue(null)!;
            Character? owner = null;
            int takeovers = 0;
            double start = g.Time, grabbed = -1;
            yield return g.UpTo(400, () =>
            {
                if (claims.TryGetValue(corpse, out var claim))
                {
                    if (owner != null && claim.Owner != owner)
                    {
                        if (++takeovers <= 6) { g.Note($"{claim.Owner.Name} takes the job from {owner.Name}, who was {Vector2.Distance(owner.WorldPosition, corpse.WorldPosition) / 100:0} m from the body"); }
                    }
                    owner = claim.Owner;
                }
                if (grabbed < 0 && corpse.SelectedBy != null) { grabbed = g.Time - start; }
                return corpse.Removed;
            });
            g.Note($"{takeovers} takeover(s); body first picked up after {grabbed:0} s; {(corpse.Removed ? $"gone after {g.Time - start:0} s" : "STILL THERE after 400 s")}");
            g.Check(corpse.Removed, "the body is gone");
        }

        /// <summary>Notes the last seconds before a body leaves the outpost, and how a haul that takes long is going.</summary>
        private sealed class BodyWatch
        {
            private readonly Game g;
            private readonly Character corpse;
            private readonly string name;
            private readonly double start;
            private readonly Queue<string> recent = new Queue<string>();
            private Character? holder;
            private double nextLook, nextSlow;
            public bool Left { get; private set; }
            public BodyWatch(Game g, Character corpse, string name) { this.g = g; this.corpse = corpse; this.name = name; start = g.Time; nextSlow = start + 140; }

            public void Sample()
            {
                if (corpse.Removed || Left) { return; }
                bool changed = corpse.SelectedBy != holder;
                bool slow = g.Time > nextSlow && g.Time < start + 300;
                if (g.Time >= nextLook || changed || slow || corpse.Submarine != g.Outpost)
                {
                    nextLook = g.Time + 0.15;
                    string held = changed ? $" HOLDER {holder?.Name ?? "nobody"} -> {corpse.SelectedBy?.Name ?? "nobody"}" : "";
                    Character? c = corpse.SelectedBy ?? holder ?? Character.CharacterList.Where(o => Duties(o) != null).MinBy(o => Vector2.DistanceSquared(o.WorldPosition, corpse.WorldPosition));
                    holder = corpse.SelectedBy;
                    string by = "";
                    if (c != null)
                    {
                        var path = ((c.AIController as HumanAIController)?.SteeringManager as IndoorsSteeringManager)?.CurrentPath;
                        by = $"; {c.Name} {c.WorldPosition - corpse.WorldPosition} from it in {c.CurrentHull?.DisplayName}/{c.Submarine?.Info?.Name}, climbing {c.IsClimbing}, moving {c.AnimController.TargetMovement}, {State(c)}, path {path?.CurrentIndex}/{path?.Nodes.Count} to {(path?.CurrentNode?.WorldPosition - c.WorldPosition)} door {path?.CurrentNode?.ConnectedDoor?.IsOpen} next {(path?.NextNode?.WorldPosition - c.WorldPosition)} door {path?.NextNode?.ConnectedDoor?.IsOpen}";
                    }
                    string line = $"{name} {g.Time - start:0.0} s: at {corpse.WorldPosition} speed {corpse.AnimController.MainLimb.LinearVelocity} in {corpse.CurrentHull?.DisplayName}/{corpse.Submarine?.Info?.Name}, simple {corpse.AnimController.SimplePhysicsEnabled}{by}{held}";
                    recent.Enqueue(line);
                    while (recent.Count > 16) { recent.Dequeue(); }
                    if (slow) { nextSlow = g.Time + 20; g.Note("SLOW " + line); }
                }
                if (corpse.Submarine != g.Outpost)
                {
                    Left = true;
                    foreach (string line in recent) { g.Note("LEFT " + line); }
                }
            }
        }

        /// <summary>A janitor who was kept from a cabinet job while another took it over leaves it to them.</summary>
        public static IEnumerable<Wait> LeavesATakenOverCabinet(Game g)
        {
            foreach (Wait w in StartTeam(g)) { yield return w; }
            Character? sorter = null;
            yield return g.Until(() => (sorter = team.FirstOrDefault(c => State(c).StartsWith("sorting out"))) != null, 120, "someone sorts a cabinet");
            var cabinet = (Item)Target(sorter!)!;
            Character other = team.First(c => c != sorter);
            var claims = (Dictionary<object, (Character Owner, double Time)>)ModType("JanitorClaims").GetField("claims", Any)!.GetValue(null)!;
            claims[cabinet] = (other, Timing.TotalTime);
            yield return g.Pause(0.5);
            g.Check(Target(sorter!) != cabinet, $"{sorter!.Name} lets go of it ({State(sorter)})");
            g.Check(claims.TryGetValue(cabinet, out var claim) && claim.Owner == other, "it's still the other janitor's");
        }

        /// <summary>What a janitor makes of a body: the things the duty looks at.</summary>
        private static string WhyNot(Character c, Character corpse)
        {
            Hull? room = corpse.CurrentHull;
            var ai = (HumanAIController)c.AIController;
            object? duties = Duties(c);
            string ignored = duties == null ? "no duties" : string.Join(", ", ((AIObjective)duties).GetSubObjectivesRecursive().Select(o => o.GetType().Name).Distinct().Take(6));
            bool trap = room != null && (bool)ModType("RoomExits").GetMethod("IsTrap")!.Invoke(null, new object[] { room, c })!;
            return $"body in {room?.DisplayName.Value ?? "no room"} of {corpse.Submarine?.Info?.Name} (water {room?.WaterPercentage:0}%, oxygen {room?.OxygenPercentage:0}%, held by {corpse.SelectedBy?.Name ?? "nobody"}); {c.Name} in {c.CurrentHull?.DisplayName}, {Vector2.Distance(c.WorldPosition, corpse.WorldPosition) / 100:0} m away: " +
                $"{State(c)}; trap {trap}, unsafe {ai.UnsafeHulls.Contains(room)}, unreachable {ai.UnreachableHulls.Contains(room)}, claims {(Target(c) == corpse ? "on it" : "not on it")}; {ignored}";
        }

        /// <summary>What 3 manned stations make in 2 shifts, and after one of the janitors is taken off.</summary>
        public static IEnumerable<Wait> ThreeJanitorsProduction(Game g)
        {
            foreach (Wait w in StartTeam(g)) { yield return w; }
            g.TraceCommand = null;
            SetFindScrap(true);
            RemoveAll(g, "pesticidecan");
            yield return g.Pause(3);
            double Goods(string id) => ItemAmounts(OutpostData()).Where(r => r.Resource == "workstation_goods").Select(r => (double)r.Amounts.GetValueOrDefault(id.ToIdentifier())).Sum();
            int before = CountInOutpost(g, "scrap");
            yield return g.NextRound(2);
            yield return g.Pause(3);
            NoteScrap(g, "3 stations, 2 shifts");
            g.Check(CountInOutpost(g, "scrap") == before + 3, $"3 more scrap ({before} -> {CountInOutpost(g, "scrap")})");
            g.Note($"pesticide cans: {CountInOutpost(g, "pesticidecan")} in the outpost, DLC count {Goods("pesticidecan"):0.00}");
            g.Check(Goods("pesticidecan") is >= 1.2 and <= 3.01, "3 stations x 2 shifts x 0.2-0.5 = 1.2 to 3 cans");

            janitor = null;
            var assigned = FindTeam(g);
            g.Check(assigned.Count == 3, $"still 3 assigned ({assigned.Count})");
            Assign(assigned[2], 0);
            yield return g.Pause(3);
            before = CountInOutpost(g, "scrap");
            yield return g.NextRound(2);
            yield return g.Pause(3);
            NoteScrap(g, "2 of 3 stations manned, 2 shifts");
            g.Check(CountInOutpost(g, "scrap") == before + 2, $"2 more scrap ({before} -> {CountInOutpost(g, "scrap")})");
        }

        private static List<Character> team = new();

        /// <summary>Two more stations in nearby rooms, each with a dweller who had no workstation, and all 3 on duty.</summary>
        private static IEnumerable<Wait> StartTeam(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            RemoveLooseItems(g);
            Item first = Station(g);
            float height = first.WorldPosition.Y - (first.CurrentHull.WorldRect.Y - first.CurrentHull.WorldRect.Height);
            var added = new List<Item>();
            foreach (Hull room in Rooms(g).Where(h => h != first.CurrentHull).OrderBy(h => Vector2.Distance(h.WorldPosition, first.WorldPosition)).Take(2))
            {
                Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["janitorstation"], new Vector2(room.WorldPosition.X, room.WorldRect.Y - room.WorldRect.Height + height) - g.Outpost.Position, g.Outpost, onSpawned: added.Add);
            }
            yield return g.Until(() => added.Count == 2 && added.All(s => s.OwnInventory.AllItems.Count() == 5), 10, "2 more stations, stocked");
            g.Check(added.All(s => s.CurrentHull != null), $"they stand in {string.Join(" and ", added.Select(s => s.CurrentHull?.DisplayName.Value ?? "no room"))}");
            object manager = OutpostData().GetType().GetField("DwellerManager", Any)!.GetValue(OutpostData())!;
            var dwellers = ((IEnumerable<Character>)manager.GetType().GetProperty("SpawnedCharacters", Any)!.GetValue(manager)!).Where(c => c is { Removed: false, IsDead: false } && c != Janitor(g)).ToList();
            object? Info(Character c) => manager.GetType().GetMethod("FindDwellerInfo", Any, null, new[] { typeof(Character) }, null)!.Invoke(manager, new object[] { c });
            object? Get(object info, string name) => info.GetType().GetProperty(name, Any)?.GetValue(info) ?? info.GetType().GetField(name, Any)?.GetValue(info);
            string Current(Character c) => Item.ItemList.FirstOrDefault(i => i.Components.Any(w => w.GetType().Name == "WorkstationComponent") &&
                ((IEnumerable<Character>)ModType("WorkstationHelper").GetMethod("GetAssignedCharacters", Any)!.Invoke(null, new object[] { i })!).Contains(c))?.Name ?? "no workstation";
            g.Note("other dwellers: " + string.Join(", ", dwellers.Select(c => $"{c.Name} ({c.Info.Job?.Prefab.Identifier}, {Current(c)}, " +
                (Info(c) is object info ? $"station {Get(info, "AssignedWorkstationId")}, unavailable {Get(info, "IsUnavailableForWork")}" : "no dweller info") + ")")));
            //those without a job first; everyone may have one, then they're moved like a player would
            var free = dwellers.Where(c => Info(c) is object info && Get(info, "IsUnavailableForWork") is false && c.Info.Job?.Prefab.Identifier.Value.StartsWith("dweller_") != true).OrderBy(c => Current(c) == "no workstation" ? 0 : 1).ToList();
            g.Check(free.Count >= 2, $"2 dwellers can be assigned ({free.Count})");
            for (int i = 0; i < 2; i++)
            {
                int id = (int)ModType("WorkstationHelper").GetMethod("GetWorkstationId", Any)!.Invoke(null, new object[] { added[i] })!;
                g.Note($"station {id} in {added[i].CurrentHull?.DisplayName}: {free[i].Name}");
                Assign(free[i], id);
            }
            yield return g.Until(() => FindTeam(g).Count == 3 && FindTeam(g).All(c => Duties(c) != null), OnDutyTime, "all 3 are on duty");
            team = FindTeam(g);
            foreach (Character c in team) { c.CharacterHealth.RemoveAllAfflictions(); }
        }

        private static void Assign(Character character, int station)
        {
            object manager = OutpostData().GetType().GetField("DwellerManager", Any)!.GetValue(OutpostData())!;
            manager.GetType().GetMethod("AssignCharacterToWorkstation", Any)!.Invoke(manager, new object?[] { character, station, true, null });
        }

        private static List<Character> FindTeam(Game g) => Item.ItemList.Where(i => i.Submarine == g.Outpost && i.Prefab.Identifier == "janitorstation" && !i.Removed).OrderBy(i => i.ID)
            .SelectMany(s => (IEnumerable<Character>)ModType("WorkstationHelper").GetMethod("GetAssignedCharacters", Any)!.Invoke(null, new object[] { s })!)
            .Where(c => c is { Removed: false }).ToList();

        /// <summary>The janitor's duties objective while they're on duty.</summary>
        private static AIObjective? Duties(Character c) => ModType("JanitorObjectiveFactory").GetMethod("TryGetActiveJanitorObjective", Any)!.Invoke(null, new object[] { c }) as AIObjective;
        private static string State(Character c) => Duties(c) is AIObjective duties
            ? (string)duties.GetType().GetMethod("DescribeState", Any)!.Invoke(duties, null)!
            : $"NOT ON DUTY ({(c.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective?.GetType().Name})";

        /// <summary>The room, pest, vent, body or item a janitor is dealing with right now (null: none, or something else came up).</summary>
        private static object? Target(Character c)
        {
            if (Duties(c) is not AIObjective duties || duties.GetType().GetProperty("IsWorking", Any)!.GetValue(duties) is not true) { return null; }
            AIObjective? duty = duties.CurrentSubObjective;
            foreach (object? from in new object?[] { duty?.CurrentSubObjective, duty })
            {
                if (from == null) { continue; }
                foreach (string name in new[] { "hull", "pest", "corpse", "ventItem", "source", "item" })
                {
                    if (from.GetType().GetField(name, Any)?.GetValue(from) is Entity target) { return target; }
                }
            }
            return null;
        }

        /// <summary>Notes everything about how a janitor is moving once they haven't budged for a while though they have somewhere to go.</summary>
        private sealed class StuckWatch
        {
            private readonly Game g;
            private readonly Character c;
            private Vector2 at;
            private double since;
            private bool noted;
            public StuckWatch(Game g, Character c) { this.g = g; this.c = c; at = c.WorldPosition; since = g.Time; }
            public double Longest { get; private set; }
            public string Where { get; private set; } = "";

            public void Sample()
            {
                bool walking = false;
                for (AIObjective? o = (c.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective; o != null; o = o.CurrentSubObjective) { walking |= o is AIObjectiveGoTo; }
                if (!walking || Vector2.Distance(at, c.WorldPosition) > 60) { at = c.WorldPosition; since = g.Time; noted = false; return; }
                if (g.Time - since > Longest) { Longest = g.Time - since; Where = $"{c.CurrentHull?.DisplayName}#{c.CurrentHull?.ID}"; }
                if (g.Time - since < 30 || noted) { return; }
                noted = true;
                var path = ((c.AIController as HumanAIController)?.SteeringManager as IndoorsSteeringManager)?.CurrentPath;
                string Node(WayPoint? n) => n == null ? "none" : $"#{n.ID} at {n.WorldPosition - c.WorldPosition} ladder {n.Ladders?.Item.ID} door {n.ConnectedDoor?.Item.ID} open {n.ConnectedDoor?.IsOpen} stuck {n.ConnectedDoor?.IsStuck} in {n.CurrentHull?.DisplayName}#{n.CurrentHull?.ID}";
                g.Note($"STUCK {c.Name} for 30 s in {c.CurrentHull?.DisplayName}#{c.CurrentHull?.ID} ({c.WorldPosition - (c.CurrentHull?.WorldPosition ?? Vector2.Zero)} from its middle, {c.CurrentHull?.Rect.Width}x{c.CurrentHull?.Rect.Height}): climbing {c.IsClimbing} on {c.SelectedSecondaryItem?.Name}#{c.SelectedSecondaryItem?.ID}, holds {string.Join("+", c.HeldItems.Select(i => i.Name))}, " +
                    $"dragging {c.SelectedCharacter?.Name}, simple physics {c.AnimController.SimplePhysicsEnabled}, on ground {c.AnimController.OnGround}, speed {c.AnimController.Collider.LinearVelocity}, target movement {c.AnimController.TargetMovement}, steering {c.AIController.Steering}; " +
                    $"path: {path?.Nodes.Count} nodes, unreachable {path?.Unreachable}, finished {path?.Finished}, now {Node(path?.CurrentNode)}, next {Node(path?.NextNode)}; near: " +
                    string.Join(", ", Character.CharacterList.Where(o => o != c && Vector2.Distance(o.WorldPosition, c.WorldPosition) < 200).Select(o => $"{o.Name}{(o.IsDead ? " (dead)" : "")} {o.WorldPosition - c.WorldPosition}")));
            }
        }

        /// <summary>Who did what, sampled during every update.</summary>
        private sealed class TeamLog
        {
            private readonly Game g;
            private readonly List<Character> team;
            private readonly Dictionary<Character, Dictionary<string, double>> time = new();
            private readonly Dictionary<Character, HashSet<object>> targets = new();
            private readonly Dictionary<(Character, Character), double> togetherSince = new();
            private double last, total;
            private readonly List<StuckWatch> watches = new();
            public double LongestTogether { get; private set; }
            public string TogetherOn { get; private set; } = "never";

            public TeamLog(Game g, List<Character> team)
            {
                this.g = g; this.team = team; last = g.Time;
                foreach (Character c in team) { time[c] = new(); targets[c] = new(); watches.Add(new StuckWatch(g, c)); }
            }

            public void Sample()
            {
                double step = g.Time - last;
                last = g.Time;
                total += step;
                foreach (StuckWatch watch in watches) { watch.Sample(); }
                foreach (Character c in team)
                {
                    string duty = Duties(c) is AIObjective d ? (string)d.GetType().GetProperty("CurrentDutyName", Any)!.GetValue(d)! : "off duty";
                    time[c][duty] = time[c].GetValueOrDefault(duty) + step;
                    if (Target(c) is object target) { targets[c].Add(target); }
                }
                for (int a = 0; a < team.Count; a++)
                {
                    for (int b = a + 1; b < team.Count; b++)
                    {
                        var pair = (team[a], team[b]);
                        if (Target(team[a]) is not object target || target != Target(team[b])) { togetherSince.Remove(pair); continue; }
                        if (!togetherSince.TryGetValue(pair, out double since)) { togetherSince[pair] = since = g.Time; }
                        if (g.Time - since <= LongestTogether) { continue; }
                        LongestTogether = g.Time - since;
                        TogetherOn = $"{target} by {team[a].Name} and {team[b].Name}";
                    }
                }
            }

            public int Targets(Character c) => targets[c].Count;
            public double Share(Character c) => 1.0 - (time[c].GetValueOrDefault("off duty") + time[c].GetValueOrDefault("interrupted")) / total;
            public void Report()
            {
                foreach (Character c in team) { g.Note($"{c.Name}: {targets[c].Count} targets; {string.Join(", ", time[c].OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value / total:P0}"))}"); }
            }
        }

        private sealed class Job { public string What = ""; public double AddedAt, DoneAt = -1; public Func<bool> IsDone = () => true; public Func<string> State = () => ""; }

        /// <summary>The next piece of work, of a different kind and in a different room each time.</summary>
        private static Job AddJob(Game g, int number)
        {
            var rooms = Rooms(g).Where(h => h.SupportsPaintedColors && h.BackgroundSections.Count > 0).OrderBy(h => h.ID).ToList();
            Hull room = rooms[number * 7 % rooms.Count];
            var job = new Job { AddedAt = g.Time };
            switch (number % 5)
            {
                case 0:
                    Character pest = Character.Create("scurrywag", Floor(room), $"pest{number}");
                    job.What = $"scurrywag in {room.DisplayName}";
                    job.IsDone = () => pest.Removed || pest.IsDead;
                    break;
                case 1:
                    foreach (var section in room.BackgroundSections) { room.IncreaseSectionColorOrStrength(section, section.DirtColor, 0.3f, requiresUpdate: false, isCleaning: false); }
                    job.What = $"dirty walls in {room.DisplayName} ({room.BackgroundSections.Count} sections)";
                    job.IsDone = () => room.AverageDirtiness < 0.03f;
                    break;
                case 2:
                    var vents = Vents(g).Where(v => !IsInfested(v)).ToList();
                    var vent = vents[number % vents.Count];
                    Set(vent, "IsInfested", true);
                    Set(vent, "InfestationProgress", 0.5f);
                    job.What = $"infested vent {vent.Item.ID} in {vent.Item.CurrentHull?.DisplayName}";
                    job.State = () => DescribeVent(vent);
                    job.IsDone = () => !IsInfested(vent);
                    break;
                case 3:
                    var dropped = new List<Item>();
                    foreach (string id in new[] { "steel", "wrench", "plastic" }) { Spawn(id, Floor(room), dropped); }
                    job.What = $"3 loose items in {room.DisplayName}";
                    job.State = () => string.Join(", ", dropped.Select(i => $"{i.Name}: {(i.Removed ? "removed" : i.GetRootInventoryOwner() is Character c ? $"carried by {c.Name}" : i.RootContainer?.Name ?? $"loose in {i.CurrentHull?.DisplayName}")}"));
                    job.IsDone = () => dropped.Count == 3 && dropped.All(i => i.Removed || i.GetRootInventoryOwner() is Item owner && owner != i);
                    break;
                default:
                    Character corpse = Character.Create("crawler", Floor(room), $"corpse{number}");
                    corpse.Kill(CauseOfDeathType.Unknown, null);
                    job.What = $"dead crawler in {room.DisplayName}";
                    job.IsDone = () => corpse.Removed || (corpse.Submarine != null && corpse.Submarine != g.Outpost) /*fell into the docked sub: left as it is, see CLAUDE.md*/;
                    job.State = () => $"in {corpse.CurrentHull?.DisplayName}, dragged by {corpse.SelectedBy?.Name ?? "nobody"}";
                    break;
            }
            return job;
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
            g.Check(Slots() == "sprayer | ethanol+ethanol | pesticidecan+pesticidecan |  |  | ", $"each in its slot: {Slots()}");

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

        /// <summary>The only cans are a stack of 8 in the station's locker: the janitor takes one of them to clear a vent and kill a pest.</summary>
        public static IEnumerable<Wait> TakesCanFromStack(Game g)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            Character c = Janitor(g);
            foreach (Item item in Item.ItemList.Where(i => i.Prefab.Identifier == "pesticidecan" || i.HasTag("weldingequipment".ToIdentifier())).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
            yield return g.Pause(1);
            Inventory locker = Station(g).OwnInventory;
            for (int i = 0; i < 8; i++) { Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["pesticidecan"], locker); }
            yield return g.Pause(1);
            g.Check(locker.GetItemsAt(2).Count() == 8, $"a stack of 8 in the locker ({locker.GetItemsAt(2).Count()})");

            var vent = Vents(g).First(v => WayPoint.WayPointList.Any(w => w.CurrentHull == v.Item.CurrentHull));
            Set(vent, "IsInfested", true);
            Set(vent, "InfestationProgress", 0.5f);
            yield return g.Until(() => !IsInfested(vent), 200, "the vent is clear");
            var carried = c.Inventory.AllItems.Where(i => i.Prefab.Identifier == "pesticidecan").Distinct().ToList();
            int left = locker.AllItems.Count(i => i.Prefab.Identifier == "pesticidecan");
            g.Check(carried.Count == 1 && carried[0].Condition < 100 && left == 7, $"took and used one: carries {string.Join("+", carried.Select(i => $"{i.Condition:0}"))}, {left} left in the locker");
        }

        /// <summary>
        /// Fell down the shaft, through the docking port, into the docking extension: their map of the waypoints only had the one at its hatch,
        /// so they stood there for the rest of the round (2026-12-24).
        /// </summary>
        public static IEnumerable<Wait> ReturnsFromDockingExtension(Game g) => ReturnsFrom(g, h => h.Submarine.Info.Name.Contains("DockingPort_extension") && h.WayPoints().Any());

        /// <summary>The same, all the way down into the docked submarine.</summary>
        public static IEnumerable<Wait> ReturnsFromDockedSub(Game g) => ReturnsFrom(g, h => h.Submarine == Submarine.MainSub && h.DisplayName.Value == "Airlock");

        private static IEnumerable<WayPoint> WayPoints(this Hull hull) => WayPoint.WayPointList.Where(w => w.CurrentHull == hull && w.SpawnType == SpawnType.Path);

        private static IEnumerable<Wait> ReturnsFrom(Game g, Func<Hull, bool> room)
        {
            foreach (Wait w in StartDuty(g)) { yield return w; }
            g.TraceCommand = null;
            Character c = Janitor(g);
            Hull hull = Hull.HullList.Where(h => h.Submarine != null && room(h)).OrderByDescending(h => h.WayPoints().Count()).First();
            int station = (int)ModType("WorkstationHelper").GetMethod("GetWorkstationId", Any)!.Invoke(null, new object[] { Station(g) })!;
            for (int i = 1; i <= 3; i++)
            {
                //the last time off duty, with only the station's order to get there
                bool offDuty = i == 3;
                if (offDuty) { Assign(c, 0); yield return g.Pause(1); }
                c.SelectedSecondaryItem = null;
                c.TeleportTo(hull.WorldPosition);
                if (offDuty) { Assign(c, station); g.Check(Duties(c) == null, "off duty now"); }
                yield return g.Until(() => c.Submarine != g.Outpost, 5, $"try {i}: in {hull.DisplayName} of {hull.Submarine.Info.Name}");
                yield return g.Until(() => c.Submarine == g.Outpost && Vector2.Distance(c.WorldPosition, Station(g).WorldPosition) < 400, 90, $"try {i}: back at the station");
                yield return g.Until(() => Duties(c) != null, 15, $"try {i}: on duty");
                yield return g.Pause(3);
                g.Check(Duties(c) != null && c.Submarine == g.Outpost, $"try {i}: still there and on duty");
            }
        }

        /// <summary>Full cans stack to 8 in storage, crates and belts, one per slot on a character; used ones don't stack; stacks survive save and load.</summary>
        public static IEnumerable<Wait> CansStack(Game g)
        {
            yield return g.Until(() => FindJanitor(g) != null, 30, "the round is on");
            ItemPrefab prefab = ItemPrefab.Prefabs["pesticidecan"];
            Vector2 floor = Floor(Rooms(g).First()) + new Vector2(0, 60);
            Item? station = null, crate = null, belt = null;
            var cans = new List<Item>();
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["janitorstation"], floor, g.Outpost, onSpawned: i => station = i);
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["metalcrate"], floor, g.Outpost, onSpawned: i => crate = i);
            Entity.Spawner.AddItemToSpawnQueue(ItemPrefab.Prefabs["toolbelt"], floor, g.Outpost, onSpawned: i => belt = i);
            for (int i = 0; i < 12; i++) { Entity.Spawner.AddItemToSpawnQueue(prefab, floor, g.Outpost, onSpawned: cans.Add); }
            yield return g.Until(() => station != null && crate != null && belt != null && cans.Count == 12 && station.OwnInventory.AllItems.Count() == 5, 10, "everything spawned");

            foreach (Item item in station!.OwnInventory.AllItems.ToList()) { station.OwnInventory.RemoveItem(item); Entity.Spawner.AddEntityToRemoveQueue(item); }
            int Fill(Inventory inventory, int slot, IEnumerable<Item> items) => items.Count(c => inventory.TryPutItem(c, slot, false, false, null));
            foreach ((string name, Inventory inventory, int slot) in new[] { ("crate", crate!.OwnInventory, 0), ("tool belt", belt!.OwnInventory, 0), ("locker's can slot", station.OwnInventory, 2) })
            {
                int fit = Fill(inventory, slot, cans.Take(9));
                g.Check(fit == 8 && inventory.GetItemsAt(slot).Count() == 8, $"{name}: 8 of 9 cans fit in one slot ({fit})");
            }

            Inventory locker = station.OwnInventory;
            Item part = cans[9], empty1 = cans[10], empty2 = cans[11];
            part.Condition = 50; empty1.Condition = 0; empty2.Condition = 0;
            locker.RemoveItem(cans[0]);
            g.Check(!locker.CanBePutInSlot(part, 2) && !locker.CanBePutInSlot(empty1, 2) && locker.CanBePutInSlot(cans[0], 2), "7 full cans take another full one, not a half-used or empty one");
            g.Check(Fill(locker, 3, new[] { empty1, empty2 }) == 2, "two empties share a slot");
            g.Check(Fill(locker, 2, new[] { cans[0] }) == 1 && Fill(locker, 4, new[] { part }) == 1, "8 full ones back, the half-used one in its own slot");

            Inventory pockets = Janitor(g).Inventory;
            g.Check(prefab.GetMaxStackSize(pockets) == 1, $"one per slot on a character ({prefab.GetMaxStackSize(pockets)})");

            string Cans(Item s) => string.Join(" | ", Enumerable.Range(0, s.OwnInventory.Capacity).Select(i => string.Join("+", s.OwnInventory.GetItemsAt(i).Where(c => c.Prefab == prefab).Select(c => $"{c.Condition:0}"))));
            string before = Cans(station);
            Vector2 at = station.Position;
            yield return g.NextRound(1);
            Item? loaded = Item.ItemList.Where(i => i.Prefab.Identifier == "janitorstation" && i.Submarine == g.Outpost).OrderBy(i => Vector2.Distance(i.Position, at)).FirstOrDefault();
            string after = loaded == null ? "station gone" : Cans(loaded);
            g.Check(after == before, $"same after saving and loading: {before} -> {after}");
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
