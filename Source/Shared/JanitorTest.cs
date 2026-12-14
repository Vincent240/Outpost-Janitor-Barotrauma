#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;

namespace OutpostJanitor
{
    /// <summary>
    /// The "janitortest" command: is the mod installed and working, and can the Janitor's Station be bought?
    /// Checks this side only; in multiplayer the client runs it in its own game and asks the server to run it too.
    /// </summary>
    internal static class JanitorTest
    {
        public readonly record struct Line(string Text, bool Problem);

        public static List<Line> Run()
        {
            var lines = new List<Line>();
            void Add(string text, bool problem = false) => lines.Add(new Line("[Outpost Janitor] " + text, problem));

            //the code: this DLL's version, and the content package's (they differ if the game still has an old DLL loaded)
            Version? dll = typeof(JanitorPlugin).Assembly.GetName().Version;
            string codeVersion = dll == null ? "?" : $"{dll.Major}.{dll.Minor}.{dll.Build}";
            ContentPackage? package = ContentPackageManager.EnabledPackages.All.FirstOrDefault(p => p.Name == "Outpost Janitor");
            Add($"Outpost Janitor {codeVersion} is running ({Side}).");
            if (package == null)
            {
                Add("The \"Outpost Janitor\" content package isn't enabled, although its code is running.", problem: true);
            }
            else if (!string.IsNullOrEmpty(package.ModVersion) && package.ModVersion != codeVersion)
            {
                Add($"The mod's content is version {package.ModVersion} but its code is {codeVersion}: restart the game.", problem: true);
            }

            //the station and the rest of the mod's content
            if (!ItemPrefab.Prefabs.ContainsKey("janitorstation".ToIdentifier()))
            {
                Add("The Janitor's Station isn't loaded (Content/Items/JanitorStation.xml).", problem: true);
            }
            if (!AfflictionPrefab.Prefabs.ContainsKey(AIObjectiveJanitor.OnDutyAffliction))
            {
                Add("The \"Janitor on duty\" buff isn't loaded (Content/Afflictions/JanitorAfflictions.xml).", problem: true);
            }
            if (!ItemPrefab.Prefabs.ContainsKey("labelmaker".ToIdentifier()))
            {
                Add("The Label Maker isn't loaded (Content/Items/LabelMaker.xml).", problem: true);
            }
            if (ItemPrefab.FindByIdentifier("metalcrate".ToIdentifier()) == null)
            {
                Add("There's no metal crate item, so the janitor can't sort cabinets.", problem: true);
            }

            //the device catalog: what the DLC lists, then each catalog that exists right now
            if (DeviceCatalog.IsListed(out string catalogProblem))
            {
                Add("The Janitor's Station is in the Home & Harbor device catalog.");
            }
            else
            {
                Add(catalogProblem, problem: true);
            }
            foreach (var (text, problem) in DeviceCatalog.DescribeLiveCatalogs())
            {
                Add(text, problem);
            }

            //the stations in this round, and the outpost's Squeaky Clean buff
            foreach (JanitorStation station in JanitorStation.Instances.Where(s => !s.Item.Removed))
            {
                Add(station.DescribeProduction());
                string category = station.DescribeResourceCategory();
                Add(category, problem: !category.Contains("is listed in the Resources tab"));
            }
            if (GameMain.GameSession?.Campaign?.Map?.CurrentLocation is Location location &&
                JanitorPlugin.DescribeSqueakyClean(location) is var (squeakyClean, squeakyProblem))
            {
                Add(squeakyClean, squeakyProblem);
            }

            int problems = lines.Count(l => l.Problem);
            Add(problems == 0 ? $"All good ({Side})." : $"{problems} problem(s) found ({Side}).", problems > 0);
            return lines;
        }

        private static string Side
        {
            get
            {
#if SERVER
                return "server";
#else
                return GameMain.Client == null ? "single player" : "your game";
#endif
            }
        }
    }
}
