#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// The janitorperf command: measures how long the janitors' own code takes while the game runs, and times the wall cleaning
    /// in the outpost's rooms the old way and the current one. Bots only think on the server (or in single player), so that's
    /// where it measures: a multiplayer client's command goes to the server, which answers in that client's console.
    ///
    /// The plugin's pre- and post-update hooks frame each game update (60 a second), and timing points in the janitor's code
    /// (<see cref="Measure"/>) add up the time of each <see cref="Part"/>. They cost next to nothing while nothing is measured.
    /// The game's own work for the janitor (walking, finding paths, picking items up) isn't counted: it's the same for any bot.
    /// </summary>
    internal static class JanitorPerf
    {
        /// <summary>
        /// The parts of the janitor's code that are timed. <see cref="TargetSearch"/> happens inside <see cref="Update"/>, and
        /// <see cref="WallStep"/> inside <see cref="Actions"/>.
        /// </summary>
        internal enum Part
        {
            /// <summary>The plugin's pre-update hook: the on-duty buff, pest reactions, station production.</summary>
            Hook,
            /// <summary>The janitor objective's update: every duty and job, sorting them, finding targets.</summary>
            Update,
            /// <summary>The job the janitor is working on (aiming, spraying, deciding where to go).</summary>
            Actions,
            /// <summary>The duties looking for pests, vents, bodies, dirty rooms and loose items.</summary>
            TargetSearch,
            /// <summary>One wall cleaning step (<see cref="GrimeHelper.CleanAround"/>).</summary>
            WallStep
        }
        private const int PartCount = 5;

        private const double DefaultSeconds = 60.0, MinSeconds = 5.0, MaxSeconds = 600.0;
        /// <summary>How many sections per room the old way is timed on (the time per section is the same for all of a room's sections).</summary>
        private const int MaxOldWaySamples = 200;
        private const int RoomsListed = 5;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

#if SERVER
        private const string Side = " (server)";
#else
        private const string Side = "";
#endif

        /// <summary>Is a measurement running? Checked by every timing point.</summary>
        public static bool Active { get; private set; }

        private static long windowStart, windowEnd, stepStart;
        private static int steps, slowSteps, maxJanitors;
        private static long stepTotal, stepMax, modMax, slowStepModMax;
        private static readonly long[] partTotal = new long[PartCount];
        private static readonly long[] partMax = new long[PartCount];
        private static readonly long[] partThisStep = new long[PartCount];
        private static int wallSteps;
        private static long wallQuietSections, wallGameWaySections;
        private static readonly Dictionary<string, double> dutySeconds = new Dictionary<string, double>();
        private static readonly List<Client> recipients = new List<Client>();
        private static bool reportLocally;

        /// <summary>Times a stretch of code (until disposed) while a measurement runs: <c>using var timing = JanitorPerf.Measure(...);</c></summary>
        public readonly struct Scope : IDisposable
        {
            private readonly Part part;
            private readonly long start;

            public Scope(Part part)
            {
                this.part = part;
                start = Active ? Stopwatch.GetTimestamp() : 0L;
            }

            public void Dispose()
            {
                if (start == 0L) { return; }
                long ticks = Stopwatch.GetTimestamp() - start;
                partTotal[(int)part] += ticks;
                partThisStep[(int)part] += ticks;
            }
        }

        public static Scope Measure(Part part) => new Scope(part);

        /// <summary>First thing in every game update (the pre-update hook).</summary>
        public static void BeginStep()
        {
            if (!Active) { return; }
            stepStart = Stopwatch.GetTimestamp();
            Array.Clear(partThisStep);
        }

        /// <summary>Last thing in every game update (the post-update hook). Ends the measurement when its time is up.</summary>
        public static void EndStep()
        {
            if (!Active || stepStart == 0L) { return; }
            long now = Stopwatch.GetTimestamp();
            long step = now - stepStart;
            stepStart = 0L;
            steps++;
            stepTotal += step;
            stepMax = Math.Max(stepMax, step);
            for (int i = 0; i < PartCount; i++)
            {
                partMax[i] = Math.Max(partMax[i], partThisStep[i]);
            }
            long mod = partThisStep[(int)Part.Hook] + partThisStep[(int)Part.Update] + partThisStep[(int)Part.Actions];
            modMax = Math.Max(modMax, mod);
            if (step > (long)(Timing.Step * Stopwatch.Frequency))
            {
                slowSteps++;
                slowStepModMax = Math.Max(slowStepModMax, mod);
            }
            if (now >= windowEnd) { Finish(reason: null); }
        }

        /// <summary>Counts the time a janitor spends on a duty (called once per janitor per update).</summary>
        public static void SampleDuty(string duty, float deltaTime)
        {
            dutySeconds[duty] = dutySeconds.TryGetValue(duty, out double seconds) ? seconds + deltaTime : deltaTime;
        }

        public static void CountJanitors(int count) => maxJanitors = Math.Max(maxJanitors, count);

        /// <summary>One wall cleaning step: how many sections were cleaned with one room recount at the end, and how many the game's own way.</summary>
        public static void CountWallStep(int quietSections, int gameWaySections)
        {
            wallSteps++;
            wallQuietSections += quietSections;
            wallGameWaySections += gameWaySections;
        }

        public static void OnRoundEnded()
        {
            if (Active) { Finish(reason: "cut short by the end of the round"); }
        }

        public static void Reset()
        {
            Active = false;
            windowStart = windowEnd = stepStart = 0L;
            steps = slowSteps = maxJanitors = wallSteps = 0;
            stepTotal = stepMax = modMax = slowStepModMax = wallQuietSections = wallGameWaySections = 0L;
            Array.Clear(partTotal);
            Array.Clear(partMax);
            Array.Clear(partThisStep);
            dutySeconds.Clear();
            recipients.Clear();
            reportLocally = false;
        }

        /// <summary>
        /// Runs the janitorperf command. <paramref name="requester"/> is the multiplayer client who sent it (on a server), or null
        /// for the console here.
        /// </summary>
        public static void RunCommand(string[] args, Client? requester)
        {
            List<(string Text, Color Color)> lines;
            try
            {
                lines = HandleCommand(args, requester);
            }
            catch (Exception e)
            {
                JanitorServices.Console.ThrowError("[Outpost Janitor] janitorperf failed.", e);
                lines = new List<(string, Color)> { ($"[Outpost Janitor]{Side} janitorperf failed (the error is in the console).", Color.Orange) };
            }
            Send(lines, requester);
        }

        private static List<(string Text, Color Color)> HandleCommand(string[] args, Client? requester)
        {
            var lines = new List<(string Text, Color Color)>();
            string option = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "";
            if (option == "rooms")
            {
                return BenchmarkRooms(requester);
            }
            if (option == "stop")
            {
                if (!Active)
                {
                    lines.Add(($"[Outpost Janitor]{Side} Nothing is being measured.", Color.Orange));
                    return lines;
                }
                AddRecipient(requester);
                Finish(reason: "stopped early");
                return lines;
            }

            double seconds = DefaultSeconds;
            if (option.Length > 0 && !double.TryParse(option, NumberStyles.Float, Invariant, out seconds))
            {
                lines.Add(($"[Outpost Janitor] Unknown option \"{args[0]}\". Use \"janitorperf\", \"janitorperf <seconds>\", \"janitorperf stop\" or \"janitorperf rooms\".", Color.Orange));
                return lines;
            }
            seconds = Math.Clamp(seconds, MinSeconds, MaxSeconds);
            if (!JanitorUtils.HasAuthority)
            {
                lines.Add(("[Outpost Janitor] The janitors' AI runs on the server: only the server can measure it.", Color.Orange));
                return lines;
            }
            if (GameMain.GameSession is not { IsRunning: true })
            {
                lines.Add(("[Outpost Janitor] Use this during a round.", Color.Orange));
                return lines;
            }
            if (Active)
            {
                AddRecipient(requester);
                double left = Math.Max(0.0, (windowEnd - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency);
                lines.Add(($"[Outpost Janitor]{Side} Already measuring, {left:0} s left; the results will be shown here too (\"janitorperf stop\" ends it now).", Color.LightGreen));
                return lines;
            }

            Reset();
            long now = Stopwatch.GetTimestamp();
            windowStart = now;
            windowEnd = now + (long)(seconds * Stopwatch.Frequency);
            AddRecipient(requester);
            Active = true;
            lines.Add(($"[Outpost Janitor]{Side} Measuring the janitors' code for {seconds.ToString("0", Invariant)} s. The results will appear in this console " +
                "(\"janitorperf stop\" ends it early). Let the janitor work meanwhile: scrubbing a dirty room is the heaviest job.", Color.LightGreen));
            return lines;
        }

        private static void AddRecipient(Client? requester)
        {
            if (requester == null)
            {
                reportLocally = true;
            }
            else if (!recipients.Contains(requester))
            {
                recipients.Add(requester);
            }
        }

        private static void Send(IEnumerable<(string Text, Color Color)> lines, Client? recipient)
        {
#if SERVER
            if (recipient != null)
            {
                foreach (var (text, color) in lines)
                {
                    GameMain.Server?.SendConsoleMessage(text, recipient, color);
                }
                return;
            }
#endif
            foreach (var (text, color) in lines)
            {
                JanitorServices.Console.NewMessage(text, color);
            }
        }

        private static void Finish(string? reason)
        {
            if (!Active) { return; }
            Active = false;
            var lines = BuildReport(reason);
            if (reportLocally) { Send(lines, null); }
#if SERVER
            foreach (Client client in recipients)
            {
                if (GameMain.Server == null || !GameMain.Server.ConnectedClients.Contains(client)) { continue; }
                Send(lines, client);
                GameMain.Server.SendDirectChatMessage("[Outpost Janitor] janitorperf is done: the results are in your console (F3).", client);
            }
#endif
            recipients.Clear();
            reportLocally = false;
        }

        private static List<(string Text, Color Color)> BuildReport(string? reason)
        {
            var lines = new List<(string Text, Color Color)>();
            double seconds = (Stopwatch.GetTimestamp() - windowStart) / (double)Stopwatch.Frequency;
            string janitors = maxJanitors switch
            {
                0 => "no janitor on duty",
                1 => "1 janitor on duty",
                _ => $"up to {maxJanitors} janitors on duty"
            };
            string ended = reason == null ? "" : $", {reason}";
            lines.Add(($"[Outpost Janitor]{Side} Performance over {seconds.ToString("0", Invariant)} s ({steps} game updates, {janitors}{ended}):", Color.White));
            if (steps == 0)
            {
                lines.Add(("  Nothing was measured: no game update ran.", Color.Orange));
                return lines;
            }

            double budgetMs = Timing.Step * 1000.0;
            lines.Add(($"  Game update: {Ms(stepTotal / (double)steps)} on average, worst {Ms(stepMax)}. {slowSteps} of {steps} took longer than " +
                $"{budgetMs.ToString("0.0", Invariant)} ms (the time one update has, at 60 a second).", slowSteps > 0 ? Color.Yellow : Color.LightGreen));

            long modTotal = partTotal[(int)Part.Hook] + partTotal[(int)Part.Update] + partTotal[(int)Part.Actions];
            double share = stepTotal > 0 ? 100.0 * modTotal / stepTotal : 0.0;
            string slowNote = slowSteps > 0 ? $"; at most {Ms(slowStepModMax)} in the updates that were too slow" : "";
            lines.Add(($"  Janitor code: {Ms(modTotal / (double)steps)} per update on average ({share.ToString("0.0", Invariant)}% of the game's update time), " +
                $"worst {Ms(modMax)} in one update{slowNote}.", Color.LightGreen));
            lines.Add(($"    Duties and jobs (AI update): {Average(Part.Update)}; finding targets {Ms(partTotal[(int)Part.TargetSearch])} in all, " +
                $"worst {Ms(partMax[(int)Part.TargetSearch])} in one update.", Color.LightGray));
            lines.Add(($"    Working on the current job: {Average(Part.Actions)}.", Color.LightGray));
            lines.Add(($"    Pre-update (on-duty buff, pest reactions): {Average(Part.Hook)}.", Color.LightGray));

            if (wallSteps == 0)
            {
                lines.Add(("  Wall cleaning: none during the measurement.", Color.LightGray));
            }
            else
            {
                double perStep = (wallQuietSections + wallGameWaySections) / (double)wallSteps;
                double gameWayPerStep = wallGameWaySections / (double)wallSteps;
                lines.Add(($"  Wall cleaning: {wallSteps} steps, {Ms(partTotal[(int)Part.WallStep] / (double)wallSteps)} per step on average, worst " +
                    $"{Ms(partMax[(int)Part.WallStep])}; {perStep.ToString("0", Invariant)} wall sections cleaned per step " +
                    $"({gameWayPerStep.ToString("0", Invariant)} of them with splatter, cleaned the game's own, slower way).", Color.LightGray));
            }
            if (!GrimeHelper.QuietChangesAvailable)
            {
                lines.Add(("  The wall cleaning shortcut is off (this game version doesn't have what it uses): walls are cleaned the old, slower way.", Color.Orange));
            }

            if (dutySeconds.Count > 0)
            {
                string duties = string.Join(", ", dutySeconds.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value.ToString("0", Invariant)} s"));
                lines.Add(($"  Janitor time: {duties}.", Color.LightGray));
            }
            lines.Add(("  Not counted: the game's own work for the janitor (walking, finding paths, picking things up), the same as for any bot.", Color.LightGray));
            return lines;

            static string Average(Part part) =>
                $"{Ms(partTotal[(int)part] / (double)steps)} on average, worst {Ms(partMax[(int)part])}";
        }

        /// <summary>
        /// janitorperf rooms: times one wall cleaning step in the middle of each of the outpost's rooms, the old way (up to 1.6.4: the
        /// game works out the room's average dirt again after every section) and the current way (sections changed directly, one
        /// recount for the room). Both change every section by zero, so nothing on the walls changes and nothing is sent to anyone.
        /// </summary>
        private static List<(string Text, Color Color)> BenchmarkRooms(Client? requester)
        {
            var lines = new List<(string Text, Color Color)>();
            if (GameMain.GameSession is not { IsRunning: true })
            {
                lines.Add(("[Outpost Janitor] Use this during a round, at an outpost.", Color.Orange));
                return lines;
            }
#if CLIENT
            Character? viewer = Character.Controlled;
#else
            Character? viewer = requester?.Character;
#endif
            if (CleanlinessReport.FindOutpost(viewer) is not Submarine outpost)
            {
                lines.Add(("[Outpost Janitor] There's no outpost here to measure.", Color.Orange));
                return lines;
            }
            JanitorStation? station = JanitorStation.Instances.FirstOrDefault(s => !s.Item.Removed && s.Item.Submarine == outpost);
            float radius = JanitorConfig.From(station).CleanRadius;

            var rooms = new List<(Hull Hull, int Sections, int InReach, int Grimy, double OldMsPerSection, double NewMs)>();
            bool warmedUp = false;
            foreach (Hull hull in Hull.HullList)
            {
                if (hull.Removed || hull.Submarine != outpost || !hull.SupportsPaintedColors) { continue; }
                if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0) { continue; }
                var inReach = GrimeHelper.GetSectionsAround(hull.WorldPosition, hull, radius)
                    .Where(t => t.Hull == hull)
                    .Select(t => t.Section)
                    .ToList();
                if (inReach.Count == 0) { continue; }
                if (!warmedUp)
                {
                    //the first calls include compiling the code
                    TimeOldWay(hull, inReach, 5);
                    TimeNewWay(hull, inReach.Take(5).ToList());
                    warmedUp = true;
                }
                int grimy = inReach.Count(s => GrimeHelper.IsGrimy(s, 0.0f));
                rooms.Add((hull, hull.BackgroundSections.Count, inReach.Count, grimy,
                    TimeOldWay(hull, inReach, MaxOldWaySamples), TimeNewWay(hull, inReach)));
            }
            if (rooms.Count == 0)
            {
                lines.Add(($"[Outpost Janitor] {outpost.Info.DisplayName.Value} has no rooms with walls to clean.", Color.Orange));
                return lines;
            }

            lines.Add(($"[Outpost Janitor]{Side} Wall cleaning, {outpost.Info.DisplayName.Value}: one cleaning step in the middle of each room " +
                $"(everything within {(radius / 100.0f).ToString("0.#", Invariant)} m), timed the old way (up to 1.6.4) and the current way. The walls don't change.", Color.White));
            if (!GrimeHelper.QuietChangesAvailable)
            {
                lines.Add(("  The current way isn't available in this game version (the mod falls back to the old way): its times are what it would take.", Color.Orange));
            }
            foreach (var room in rooms.OrderByDescending(r => r.OldMsPerSection * r.InReach).Take(RoomsListed))
            {
                double oldFull = room.OldMsPerSection * room.InReach;
                double oldNow = room.OldMsPerSection * room.Grimy;
                lines.Add(($"  {room.Hull.DisplayName.Value}: {room.InReach} of its {room.Sections} wall sections in reach, {room.Grimy} grimy now. " +
                    $"All of them dirty: old way {Ms2(oldFull)} per step, now {Ms2(room.NewMs)}. With today's grime: old way {Ms2(oldNow)}.", Color.LightGreen));
            }
            var worst = rooms.OrderByDescending(r => r.OldMsPerSection * r.InReach).First();
            double worstOld = worst.OldMsPerSection * worst.InReach;
            double budgetMs = Timing.Step * 1000.0;
            lines.Add(($"  {rooms.Count} rooms measured. The old way cleaned every update (60 a second, {budgetMs.ToString("0.0", Invariant)} ms each): " +
                $"scrubbing a fully dirty {worst.Hull.DisplayName.Value} took {(100.0 * worstOld / budgetMs).ToString("0", Invariant)}% of each update. " +
                "Since 1.6.5 the walls are cleaned 10 times a second, the current way.", Color.LightGray));
            return lines;
        }

        /// <summary>The game's own way of changing a section, by zero: it still works out the room's averages again. Milliseconds per section.</summary>
        private static double TimeOldWay(Hull hull, List<BackgroundSection> sections, int maxSamples)
        {
            int count = Math.Min(sections.Count, maxSamples);
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < count; i++)
            {
                hull.IncreaseSectionColorOrStrength(sections[i], color: null, strength: 0.0f, requiresUpdate: false, isCleaning: false);
            }
            return ToMs(Stopwatch.GetTimestamp() - start) / count;
        }

        /// <summary>Every section changed directly, by zero, then one recount of the room's averages. Milliseconds in all.</summary>
        private static double TimeNewWay(Hull hull, List<BackgroundSection> sections)
        {
            long start = Stopwatch.GetTimestamp();
            foreach (BackgroundSection section in sections)
            {
                hull.SetSectionColorOrStrength(section, color: null, strength: 0.0f);
            }
            GrimeHelper.RefreshRoomAverages(hull);
            return ToMs(Stopwatch.GetTimestamp() - start);
        }

        private static double ToMs(double ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        /// <summary>Stopwatch ticks as milliseconds, with more decimals for small values.</summary>
        private static string Ms(double ticks) => Ms2(ToMs(ticks));

        private static string Ms2(double ms)
            => (ms >= 1.0 ? ms.ToString("0.00", Invariant) : ms.ToString("0.000", Invariant)) + " ms";
    }
}
