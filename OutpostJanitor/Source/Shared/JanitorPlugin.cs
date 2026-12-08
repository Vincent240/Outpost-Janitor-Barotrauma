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
        internal static BooleanSetting? RunBetweenJobs;
        internal static BooleanSetting? PesticidePsychosis;

        private readonly List<XElement> injectedCatalogEntries = new List<XElement>();

        public void Init()
        {
            JanitorServices.ComponentRegistrar.RegisterItemComponent<JanitorStation>();
            JanitorServices.ComponentRegistrar.RegisterItemComponent<PesticideMist>();
            JanitorServices.ObjectiveRegistrar.RegisterObjectiveFactory(new JanitorObjectiveFactory());
            JanitorServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            //the catalog entry is (re)checked whenever a round starts, both here and on the server: depending on the load
            //order, Home & Harbor's catalog may not exist yet when this mod's content finishes loading
            JanitorServices.Hooks.RegisterHook<PluginCampaignOnEnterOutpostDelegate>(OnEnterOutpost);
            JanitorServices.Hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            JanitorServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
            RegisterSettings();
            const string statusHelp = "janitorstatus: Shows where the Janitor's Station is in the device catalog and what each janitor is doing. " +
                "In multiplayer it asks the server, which is where the janitors' AI runs.";
#if SERVER
            Console.RegisterCommand("janitorstatus", statusHelp, CommandFlags.None,
                onCommandExecuted: args => GetStatusLines().ForEach(line => Console.NewMessage(line, Color.LightGreen)),
                onCommandExecutedByClient: (client, cursorPos, args) =>
                    GetStatusLines().ForEach(line => GameMain.Server?.SendDirectChatMessage(line, client)));
#else
            //not flagged DoNotRelayToServer: in multiplayer the command is sent to the server, which answers in the chat
            //(and if the server doesn't know the command, its copy of the mod isn't running)
            Console.RegisterCommand("janitorstatus", statusHelp, CommandFlags.None,
                args => GetStatusLines().ForEach(line => Console.NewMessage(line, Color.LightGreen)));
            //your own game's view of the catalog, to compare with the server's answer to janitorstatus
            Console.RegisterCommand("janitorcatalog", "janitorcatalog: Shows where the Janitor's Station is in your own game's device catalog.",
                CommandFlags.DoNotRelayToServer,
                args => DeviceCatalogInjector.DescribeListings().ToList().ForEach(line => Console.NewMessage("[Outpost Janitor] (local) " + line, Color.LightGreen)));
#endif
            //works from your own game's view of the outpost (wall grime, splatter and vents are all synced from the server)
            Console.RegisterCommand(CleanlinessCommand, CleanlinessHelp, CommandFlags.DoNotRelayToServer, PrintCleanliness);
        }

        private const string CleanlinessCommand = "janitorcleanliness";
        private const string CleanlinessHelp =
            "janitorcleanliness [all]: Shows how dirty each room of the outpost you're in (and any docked sub) is compared to the limit " +
            "at which Home & Harbor starts infesting its vents with scurrywags. Add \"all\" to also list clean rooms and rooms without vents.";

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
            //Home & Harbor may load after this mod, in which case its catalog isn't there yet: that's checked again at round start
            EnsureCatalogEntry(reportIfMissing: false);
        }

        private void OnEnterOutpost(CampaignMode mode, Location location, Submarine outpost)
        {
            EnsureCatalogEntry(reportIfMissing: false);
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
            EnsureCatalogEntry(reportIfMissing: true);
            try
            {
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

        private void EnsureCatalogEntry(bool reportIfMissing)
        {
            try
            {
                if (DeviceCatalogInjector.EnsureListed(injectedCatalogEntries) || !reportIfMissing) { return; }
                const string message =
                    "[Outpost Janitor] Couldn't find the Home & Harbor device catalog, so the Janitor's Station can't be bought. " +
                    "Is the Home & Harbor expansion enabled?";
                Console.AddWarning(message);
#if SERVER
                //a hosted server's console isn't easy to see, so tell the players too
                GameMain.Server?.SendChatMessage(message, Barotrauma.Networking.ChatMessageType.Server);
#endif
            }
            catch (Exception e)
            {
                Console.ThrowError("[Outpost Janitor] Failed to add the Janitor's Station to the device catalog.", e);
            }
        }

        private static void OnRoundEnded(GameSession gameSession)
        {
            JanitorClaims.Clear();
            OutpostUpkeep.Reset();
        }

        /// <summary>
        /// Runs before every game update, outside the AI update: stops the game's own combat reactions from taking over
        /// janitors that should be spraying scurrywags instead (see <see cref="AIObjectiveJanitor.HandlePestsInsteadOfFighting"/>).
        /// Bots only think on the server (or in single player), so this does nothing on multiplayer clients.
        /// </summary>
        private static void OnPreUpdate(float deltaTime)
        {
            if (!JanitorUtils.HasAuthority || GameMain.GameSession is not { IsRunning: true }) { return; }
            try
            {
                productionTimer -= deltaTime;
                if (productionTimer <= 0.0f)
                {
                    productionTimer = ProductionCheckInterval;
                    JanitorStation.UpdateAllProduction();
                }
                foreach (Character character in Character.CharacterList)
                {
                    if (character.IsDead || character.Removed || character.AIController is not HumanAIController) { continue; }
                    JanitorObjectiveFactory.TryGetActiveJanitorObjective(character)?.HandlePestsInsteadOfFighting();
                }
            }
            catch (System.Exception e)
            {
                //never let the janitor break the game loop; report once in a while instead
                if (Timing.TotalTime > nextPreUpdateErrorTime)
                {
                    nextPreUpdateErrorTime = Timing.TotalTime + 10.0;
                    JanitorServices.Console.ThrowError("[Outpost Janitor] Error while handling janitors' reactions to pests.", e);
                }
            }
        }
        private static double nextPreUpdateErrorTime;
        private static float productionTimer;
        /// <summary>How often the stations' shift production is checked (cheap; work shifts only pass between rounds anyway).</summary>
        private const float ProductionCheckInterval = 2.0f;

        public void Dispose()
        {
            JanitorServices.Hooks.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            JanitorServices.Hooks.DeregisterHook<PluginCampaignOnEnterOutpostDelegate>(OnEnterOutpost);
            JanitorServices.Hooks.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
            JanitorServices.Hooks.DeregisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
            foreach (XElement entry in injectedCatalogEntries)
            {
                entry.Remove();
            }
            injectedCatalogEntries.Clear();
            Console.DeregisterCommand("janitorstatus");
            Console.DeregisterCommand(CleanlinessCommand);
#if CLIENT
            Console.DeregisterCommand("janitorcatalog");
#endif
            JanitorClaims.Clear();
            OutpostUpkeep.Reset();
            DlcBridge.ClearCache();
            DisposeHumanCorpses = DisposePetCorpses = UseDeconstructors = JanitorChatter = RunBetweenJobs = PesticidePsychosis = null;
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
            RunBetweenJobs = AddSetting("runbetweenjobs", true,
                "Janitors run to their jobs (they always walk when idle)");
            PesticidePsychosis = AddSetting("pesticidepsychosis", true,
                "Pesticide spray gives people mild psychosis (janitors won't spray when someone's in the way)");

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

        private static List<string> GetStatusLines()
        {
#if SERVER
            const string side = "server";
#else
            const string side = "local";
#endif
            var lines = DeviceCatalogInjector.DescribeListings().Select(l => $"[Outpost Janitor] ({side}) {l}").ToList();
            var janitors = Character.CharacterList
                .Where(c => !c.Removed && c.AIController is HumanAIController)
                .Select(c => (Character: c, Objective: JanitorObjectiveFactory.TryGetActiveJanitorObjective(c)))
                .Where(t => t.Objective != null)
                .ToList();
            if (janitors.Count == 0)
            {
                lines.Add($"[Outpost Janitor] ({side}) no janitors on duty here");
            }
            foreach (var (character, objective) in janitors)
            {
                lines.Add($"[Outpost Janitor] ({side}) {character.Name}: {objective!.DescribeState()}");
            }
            foreach (JanitorStation station in JanitorStation.Instances)
            {
                lines.Add($"[Outpost Janitor] ({side}) {station.DescribeProduction()}");
                lines.Add($"[Outpost Janitor] ({side}) {station.DescribeResourceCategory()}");
            }
            return lines;
        }
    }
}
