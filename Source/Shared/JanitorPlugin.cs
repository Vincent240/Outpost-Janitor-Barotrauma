#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// The game's plugin services. Kept out of the plugin class on purpose: a plugin's services can only be looked up
    /// once the game has registered the plugin, which happens after the plugin class has been instantiated.
    /// </summary>
    internal static class JanitorServices
    {
        public static readonly IDebugConsole Console = PluginServiceProvider.GetService<IDebugConsole>();
        public static readonly IAIObjectiveRegistrar ObjectiveRegistrar = PluginServiceProvider.GetService<IAIObjectiveRegistrar>();
        public static readonly IItemComponentRegistrar ComponentRegistrar = PluginServiceProvider.GetService<IItemComponentRegistrar>();
        public static readonly ISettingsService SettingsService = PluginServiceProvider.GetService<ISettingsService>();
        public static readonly ISimpleHookService Hooks = PluginServiceProvider.GetService<ISimpleHookService>();
        public static readonly IGameNetwork Network = PluginServiceProvider.GetService<IGameNetwork>();
    }

    /// <summary>
    /// Entry point of the Outpost Janitor code mod.
    /// Registers the janitor's order objective, the JanitorStation item component and the mod settings,
    /// and adds the Janitor's Station to the Home &amp; Harbor device catalog once all content has loaded.
    /// </summary>
    public sealed class JanitorPlugin : IBarotraumaPlugin
    {
        private static IDebugConsole Console => JanitorServices.Console;

        /// <summary>Identifier of the (hidden) order the Janitor's Station gives to the dweller assigned to it.</summary>
        public static readonly Identifier JanitorOrderIdentifier = "janitorduties".ToIdentifier();

        internal static BooleanSetting? DisposeHumanCorpses;
        internal static BooleanSetting? DisposePetCorpses;
        internal static BooleanSetting? UseDeconstructors;
        internal static BooleanSetting? JanitorChatter;
        internal static BooleanSetting? HaulAss;
        internal static BooleanSetting? PesticidePsychosis;
        internal static BooleanSetting? SortCabinets;
        internal static BooleanSetting? FindScrap;


        public void Init()
        {
            JanitorServices.ComponentRegistrar.RegisterItemComponent<JanitorStation>();
            JanitorServices.ComponentRegistrar.RegisterItemComponent<PesticideMist>();
            JanitorServices.ComponentRegistrar.RegisterItemComponent<LabelMaker>();
            JanitorServices.ObjectiveRegistrar.RegisterObjectiveFactory(new JanitorObjectiveFactory());
            JanitorServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            //the catalog entry is (re)checked whenever a round starts, both here and on the server: depending on the load
            //order, Home & Harbor's catalog may not exist yet when this mod's content finishes loading
            JanitorServices.Hooks.RegisterHook<PluginCampaignOnEnterOutpostDelegate>(OnEnterOutpost);
            JanitorServices.Hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            JanitorServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
            JanitorServices.Hooks.RegisterHook<PluginOnPostUpdateDelegate>(OnPostUpdate);
            RegisterSettings();
            RegisterCommands();
        }

        private const string TestCommand = "janitortest";
        private const string TestHelp =
            "janitortest: Checks that Outpost Janitor is installed and working and that the Janitor's Station is in the device catalog. " +
            "In multiplayer it also asks the server, which answers in the chat (if the server says it doesn't know the command, or your " +
            "game says you're not permitted to use it, the server isn't running the mod).";
        private const string StatusCommand = "janitorstatus";
        private const string StatusHelp =
            "janitorstatus: Shows what each janitor is doing. In multiplayer it asks the server, which is where the janitors' AI runs.";
        private const string CleanlinessCommand = "janitorcleanliness";
        private const string CleanlinessHelp =
            "janitorcleanliness [outpost|submarine]: Shows whether the outpost and your submarine are dirty enough for Home & Harbor " +
            "to infest their vents with scurrywags. Add \"outpost\" or \"submarine\" to list the dirty rooms of that one.";
        private const string PerfCommand = "janitorperf";
        private const string PerfHelp =
            "janitorperf [seconds|stop|rooms]: Measures how much time the janitors' code takes, for 60 seconds (or the given number, " +
            "up to 600), then shows the results; \"stop\" ends it early. \"rooms\" times one wall cleaning step in each of the outpost's " +
            "rooms, the old way and the current one, without changing anything. In multiplayer the server measures (the janitors' AI " +
            "runs there) and answers in your console.";

        /// <summary>
        /// The mod's console commands. In multiplayer a client refuses any command it knows unless the server has granted it,
        /// and the host is granted every command the server has registered, so every command is registered on both sides.
        /// </summary>
        private void RegisterCommands()
        {
#if SERVER
            Console.RegisterCommand(TestCommand, TestHelp, CommandFlags.None,
                onCommandExecuted: args => PrintTest(),
                onCommandExecutedByClient: (client, cursorPos, args) =>
                    JanitorTest.Run().ForEach(line => GameMain.Server?.SendDirectChatMessage(line.Text, client)));
            Console.RegisterCommand(StatusCommand, StatusHelp, CommandFlags.None,
                onCommandExecuted: args => GetStatusLines().ForEach(line => Console.NewMessage(line, Color.LightGreen)),
                onCommandExecutedByClient: (client, cursorPos, args) =>
                    GetStatusLines().ForEach(line => GameMain.Server?.SendDirectChatMessage(line, client)));
            //server-authoritative: the server sets the counter and sends the outpost's resources to the clients
            Console.RegisterCommand(SqueakyCleanCommand, SqueakyCleanHelp, CommandFlags.IsCheat,
                onCommandExecuted: args => SetSqueakyClean(args).ForEach(line => Console.NewMessage(line, Color.LightGreen)),
                onCommandExecutedByClient: (client, cursorPos, args) =>
                    SetSqueakyClean(args).ForEach(line => GameMain.Server?.SendDirectChatMessage(line, client)));
            Console.RegisterCommand(PerfCommand, PerfHelp, CommandFlags.None,
                onCommandExecuted: args => JanitorPerf.RunCommand(args, requester: null),
                onCommandExecutedByClient: (client, cursorPos, args) => JanitorPerf.RunCommand(args, client));
            //server-authoritative: it removes items and changes the campaign, and the server's save is the one that counts
            Console.RegisterCommand(JanitorUninstall.Command, JanitorUninstall.Help, CommandFlags.None,
                onCommandExecuted: args => JanitorUninstall.Run(args).ForEach(line => Console.NewMessage(line, Color.LightGreen)),
                onCommandExecutedByClient: (client, cursorPos, args) =>
                    JanitorUninstall.Run(args).ForEach(line => GameMain.Server?.SendDirectChatMessage(line, client)));
#else
            //runs here, and in multiplayer also asks the server to run its own check (the mod has to work on both sides,
            //and the device catalogs on both sides have to match)
            Console.RegisterCommand(TestCommand, TestHelp, CommandFlags.DoNotRelayToServer, args =>
            {
                PrintTest();
                if (GameMain.Client != null)
                {
                    Console.NewMessage("[Outpost Janitor] Asking the server: its answer appears in the chat.", Color.LightGray);
                    GameMain.Client.SendConsoleCommand(TestCommand);
                }
            });
            //not flagged DoNotRelayToServer: in multiplayer these are sent to the server, which answers in the chat
            //(the janitors' AI runs there; Squeaky Clean is set there and synced to everyone)
            Console.RegisterCommand(StatusCommand, StatusHelp, CommandFlags.None,
                args => GetStatusLines().ForEach(line => Console.NewMessage(line, Color.LightGreen)));
            Console.RegisterCommand(SqueakyCleanCommand, SqueakyCleanHelp, CommandFlags.IsCheat,
                args => SetSqueakyClean(args).ForEach(line => Console.NewMessage(line, Color.LightGreen)));
            //sent to the server in multiplayer (the janitors' AI runs there), run here in single player
            Console.RegisterCommand(PerfCommand, PerfHelp, CommandFlags.None, args => JanitorPerf.RunCommand(args, requester: null));
            //sent to the server in multiplayer (it answers in the chat), run here in single player
            Console.RegisterCommand(JanitorUninstall.Command, JanitorUninstall.Help, CommandFlags.None,
                args => JanitorUninstall.Run(args).ForEach(line => Console.NewMessage(line, Color.LightGreen)));
#endif
            //works from your own game's view (wall grime, splatter and vents are all synced from the server)
            Console.RegisterCommand(CleanlinessCommand, CleanlinessHelp, CommandFlags.DoNotRelayToServer, PrintCleanliness);
        }

        private static void PrintTest()
        {
            try
            {
                foreach (var line in JanitorTest.Run())
                {
                    Console.NewMessage(line.Text, line.Problem ? Color.Orange : Color.LightGreen);
                }
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] The self-test failed.", e);
            }
        }

        private const string SqueakyCleanCommand = "janitorsqueakyclean";
        private const string SqueakyCleanHelp =
            "janitorsqueakyclean [shifts]: (cheat) Gives the outpost you're at the Squeaky Clean buff for that many work shifts " +
            "(default: the station's SqueakyCleanDuration, 8), to test it. 0 ends it. In multiplayer the server applies it.";

        /// <summary>The janitorsqueakyclean command: sets the current outpost's Squeaky Clean counter. Returns what to tell the user.</summary>
        private static List<string> SetSqueakyClean(string[] args)
        {
            var lines = new List<string>();
            try
            {
                if (GameMain.GameSession?.Campaign?.Map?.CurrentLocation is not Location location)
                {
                    lines.Add("[Outpost Janitor] Squeaky Clean can only be set in a campaign, at an outpost.");
                    return lines;
                }
                float shifts = GetStationSetting(nameof(JanitorStation.SqueakyCleanDuration), 8.0f);
                if (args.Length > 0 && (!float.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out shifts) || shifts < 0.0f))
                {
                    lines.Add($"[Outpost Janitor] \"{args[0]}\" isn't a number of work shifts. Usage: {SqueakyCleanHelp}");
                    return lines;
                }
                if (!JanitorUtils.HasAuthority)
                {
                    lines.Add("[Outpost Janitor] Only the server can change Squeaky Clean.");
                    return lines;
                }
                if (!DlcBridge.TrySetResource(location, OutpostUpkeep.SqueakyCleanResource, (float)Math.Round(shifts), out string? error))
                {
                    lines.Add($"[Outpost Janitor] Couldn't set Squeaky Clean at {location.DisplayName}: {error}.");
                    return lines;
                }
                lines.Add($"[Outpost Janitor] {DescribeSqueakyClean(location).Text}");
                if (DlcBridge.GetResourceAmount(location, "happiness".ToIdentifier()) is float happiness)
                {
                    lines.Add($"[Outpost Janitor] {location.DisplayName}: happiness is now {happiness:0}.");
                }
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to set Squeaky Clean.", e);
                lines.Add("[Outpost Janitor] Failed to set Squeaky Clean (see the console).");
            }
            return lines;
        }

        /// <summary>An attribute of the Janitor's Station's &lt;JanitorStation&gt; element (the first station prefab found).</summary>
        internal static float GetStationSetting(string attribute, float defaultValue)
        {
            foreach (ItemPrefab prefab in ItemPrefab.Prefabs)
            {
                if (prefab.ConfigElement?.GetChildElement(nameof(JanitorStation)) is ContentXElement element)
                {
                    return element.GetAttributeFloat(attribute, defaultValue);
                }
            }
            return defaultValue;
        }

        private static void PrintCleanliness(string[] args)
        {
            try
            {
#if CLIENT
                Character? viewer = Character.Controlled;
#else
                Character? viewer = null;
#endif
                foreach (var line in CleanlinessReport.Build(args, viewer))
                {
                    Console.NewMessage(line.Text, line.Color);
                }
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to check the outpost's cleanliness.", e);
            }
        }

        public void OnContentLoaded()
        {
            try
            {
                SanitizeStarterSupplies();
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to check the Janitor's Station's starter supplies.", e);
            }
            EnsureSqueakyCleanSetter();
        }

        /// <summary>Identifier of the text the Squeaky Clean buff is listed under in the happiness breakdown.</summary>
        internal static readonly Identifier SqueakyCleanLogTag = "janitor.economylog.squeakyclean".ToIdentifier();
        private readonly List<XElement> injectedHappinessSetters = new List<XElement>();

        /// <summary>
        /// Adds the Squeaky Clean bonus to Home &amp; Harbor's happiness (see <see cref="OutpostUpkeep"/>). The bonus is the
        /// SqueakyCleanBonus attribute of the station's &lt;JanitorStation&gt; element. Outposts pick it up as the campaign loads.
        /// </summary>
        private void EnsureSqueakyCleanSetter()
        {
            try
            {
                float bonus = GetStationSetting(nameof(JanitorStation.SqueakyCleanBonus), 5.0f);
                if (bonus == 0.0f) { return; }
                DlcBridge.EnsureHappinessSetter(OutpostUpkeep.SqueakyCleanResource, bonus, SqueakyCleanLogTag, injectedHappinessSetters);
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to add the Squeaky Clean buff to the outposts' happiness.", e);
            }
        }

        private void OnEnterOutpost(CampaignMode mode, Location location, Submarine outpost)
        {
            try
            {
                OutpostUpkeep.OnEnterOutpost(location, outpost);
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to settle the janitor's work while you were away.", e);
            }
        }

        private void OnRoundStarted(GameSession gameSession)
        {
            CheckCatalogEntry();
            //in case Home & Harbor's resources weren't loaded yet at content load (only helps outposts loaded after this)
            EnsureSqueakyCleanSetter();
            try
            {
                StationProduction.Reset();
                StationProduction.Update();
                OutpostUpkeep.OnRoundStarted();
                foreach (JanitorStation station in JanitorStation.Instances)
                {
                    if (!station.Item.Removed) { station.ApplyResourceCategory(); }
                }
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to finish settling the janitor's work while you were away.", e);
            }
        }

        /// <summary>Warns if the Janitor's Station can't be bought (the DLC adds it to its device catalog, see <see cref="DeviceCatalog"/>).</summary>
        private static void CheckCatalogEntry()
        {
            try
            {
                if (DeviceCatalog.IsListed(out string problem)) { return; }
                string message = "[Outpost Janitor] " + problem;
                Console.AddWarning(message);
#if SERVER
                //a hosted server's console isn't easy to see, so tell the players too
                GameMain.Server?.SendChatMessage(message, Barotrauma.Networking.ChatMessageType.Server);
#endif
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to check the Janitor's Station's device catalog entry.", e);
            }
        }

        private static void OnRoundEnded(GameSession gameSession)
        {
            JanitorPerf.OnRoundEnded();
            JanitorClaims.Clear();
            OutpostUpkeep.Reset();
            VentHelper.ClearCache();
        }

        /// <summary>
        /// Runs before every game update, outside the AI update: stops the game's own combat reactions from taking over
        /// janitors that should be spraying scurrywags instead (see <see cref="AIObjectiveJanitor.HandlePestsInsteadOfFighting"/>).
        /// Bots only think on the server (or in single player), so this does nothing on multiplayer clients.
        /// </summary>
        private static void OnPreUpdate(float deltaTime)
        {
            JanitorPerf.BeginStep();
            stationTimer -= deltaTime;
            if (stationTimer <= 0.0f)
            {
                stationTimer = ProductionCheckInterval;
                StationProduction.Update();
            }
            if (!JanitorUtils.HasAuthority || GameMain.GameSession is not { IsRunning: true }) { return; }
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.Hook);
            try
            {
                productionTimer -= deltaTime;
                if (productionTimer <= 0.0f)
                {
                    productionTimer = ProductionCheckInterval;
                    JanitorStation.UpdateAllProduction();
                }
                PathRescue.Update(deltaTime);
                int janitorCount = 0;
                foreach (Character character in Character.CharacterList)
                {
                    if (character.IsDead || character.Removed || character.AIController is not HumanAIController) { continue; }
                    if (JanitorObjectiveFactory.TryGetActiveJanitorObjective(character) is not AIObjectiveJanitor janitor) { continue; }
                    janitor.HandlePestsInsteadOfFighting();
                    janitor.MaintainOnDutyBuff();
                    janitorCount++;
                    if (JanitorPerf.Active) { JanitorPerf.SampleDuty(janitor.CurrentDutyName, deltaTime); }
                }
                if (JanitorPerf.Active) { JanitorPerf.CountJanitors(janitorCount); }
            }
            catch (System.Exception e)
            {
                //never let the janitor break the game loop; report once in a while instead
                if (Timing.TotalTime > nextPreUpdateErrorTime)
                {
                    nextPreUpdateErrorTime = Timing.TotalTime + 10.0;
                    JanitorServices.Console.ThrowError("[Outpost Janitor] Error while looking after the janitors.", e);
                }
            }
        }
        private static double nextPreUpdateErrorTime;
        private static float productionTimer;
        private static float stationTimer;
        /// <summary>How often the stations' shift production is checked (cheap; work shifts only pass between rounds anyway).</summary>
        private const float ProductionCheckInterval = 2.0f;

        /// <summary>Runs after every game update: closes the update's janitorperf measurement (see <see cref="JanitorPerf"/>).</summary>
        private static void OnPostUpdate(float deltaTime)
        {
            try
            {
                JanitorPerf.EndStep();
            }
            catch (Exception e)
            {
                JanitorPerf.Reset();
                JanitorSafety.LogOnce("[Outpost Janitor] janitorperf failed and stopped.", e);
            }
        }

        public void Dispose()
        {
            JanitorServices.Hooks.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            JanitorServices.Hooks.DeregisterHook<PluginCampaignOnEnterOutpostDelegate>(OnEnterOutpost);
            JanitorServices.Hooks.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            JanitorServices.Hooks.DeregisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
            JanitorServices.Hooks.DeregisterHook<PluginOnPostUpdateDelegate>(OnPostUpdate);
            foreach (XElement setter in injectedHappinessSetters)
            {
                setter.Remove();
            }
            injectedHappinessSetters.Clear();
            Console.DeregisterCommand(TestCommand);
            Console.DeregisterCommand(StatusCommand);
            Console.DeregisterCommand(CleanlinessCommand);
            Console.DeregisterCommand(SqueakyCleanCommand);
            Console.DeregisterCommand(PerfCommand);
            Console.DeregisterCommand(JanitorUninstall.Command);
            JanitorPerf.Reset();
            JanitorClaims.Clear();
            OutpostUpkeep.Reset();
            VentHelper.ClearCache();
            DlcBridge.ClearCache();
            DisposeHumanCorpses = DisposePetCorpses = UseDeconstructors = JanitorChatter = HaulAss = PesticidePsychosis = SortCabinets = FindScrap = null;
            StorageLabels.ClearCache();
        }

        private static void RegisterSettings()
        {
            DisposeHumanCorpses = AddSetting("disposehumancorpses", true,
                "Janitors dispose of dead hostile humans (pirates, raiders)");
            DisposePetCorpses = AddSetting("disposepetcorpses", false,
                "Janitors dispose of dead pets");
            UseDeconstructors = AddSetting("usedeconstructors", true,
                "Janitors feed small corpses into the outpost's deconstructor when one has room");
            JanitorChatter = AddSetting("chatter", true,
                "Janitors comment on their work");
            HaulAss = AddSetting("haulass", false,
                "Haul ass: the janitor is always running");
            PesticidePsychosis = AddSetting("pesticidepsychosis", true,
                "Pesticide spray gives people mild psychosis (janitors won't spray when someone's in the way)");
            SortCabinets = AddSetting("sortcabinets", true,
                "Janitors put misplaced items in labeled cabinets, storage labeled \"To Sorting\" where they belong");
            FindScrap = AddSetting("findscrap", false,
                "Janitors find scrap while they work (0.5 per work shift)");

            static BooleanSetting AddSetting(string id, bool defaultValue, string fallbackLabel)
            {
                var setting = new BooleanSetting(("janitor." + id).ToIdentifier(), defaultValue,
                    TextManager.Get("janitor.setting." + id).Fallback(fallbackLabel))
                {
                    SyncMode = SettingSyncMode.ServerAuthority,
                    ShowInUI = true
                };
                JanitorServices.SettingsService.RegisterSetting(setting);
                return setting;
            }
        }

        /// <summary>
        /// The station's supply closet can be configured to spawn with tools (SpawnWithId). Drop any identifier that
        /// doesn't exist in the loaded content, so a renamed vanilla item doesn't cause errors every time a station is placed.
        /// </summary>
        private static void SanitizeStarterSupplies()
        {
            foreach (ItemPrefab prefab in ItemPrefab.Prefabs)
            {
                if (prefab.ConfigElement?.GetChildElement(nameof(JanitorStation)) == null) { continue; }
                foreach (var containerElement in prefab.ConfigElement.GetChildElements(nameof(ItemContainer)))
                {
                    XAttribute? attribute = containerElement.Element.Attributes()
                        .FirstOrDefault(a => a.Name.LocalName.Equals("spawnwithid", StringComparison.OrdinalIgnoreCase));
                    if (attribute == null) { continue; }
                    var ids = attribute.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var valid = ids.Where(id => ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier())).ToArray();
                    if (valid.Length != ids.Length)
                    {
                        Console.AddWarning($"[Outpost Janitor] {prefab.Identifier}: skipping unknown starter supplies: {string.Join(", ", ids.Except(valid))}");
                        attribute.Value = string.Join(",", valid);
                    }
                }
            }
        }

        /// <summary>The outpost's Squeaky Clean buff, and whether something's wrong with it (Problem).</summary>
        internal static (string Text, bool Problem) DescribeSqueakyClean(Location location)
        {
            if (DlcBridge.GetResourceAmount(location, OutpostUpkeep.SqueakyCleanResource) is not float shiftsLeft)
            {
                //only player outposts have the counter (LocationTypes="playeroutpost")
                return ($"Squeaky Clean: {location.DisplayName} has no Squeaky Clean counter (only your own outposts have one).", false);
            }
            string state = shiftsLeft > 0.0f ? $"active, {shiftsLeft:0} work shift(s) left" : "not active";
            if (!DlcBridge.HasHappinessSetter(location, SqueakyCleanLogTag))
            {
                return ($"Squeaky Clean at {location.DisplayName}: {state}, but the happiness bonus isn't part of this outpost's happiness " +
                    "(it's added when content loads, so reload the campaign).", true);
            }
            return ($"Squeaky Clean at {location.DisplayName}: {state}.", false);
        }

        /// <summary>The janitorstatus command: what each janitor is doing.</summary>
        private static List<string> GetStatusLines()
        {
#if SERVER
            const string side = " (server)";
#else
            string side = GameMain.Client == null ? "" : " (your game)";
#endif
            return JanitorStatus.GetLines(side);
        }
    }
}
