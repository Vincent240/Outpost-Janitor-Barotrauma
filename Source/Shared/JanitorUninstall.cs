#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;

namespace OutpostJanitor
{
    /// <summary>
    /// <c>janitoruninstall [confirm]</c>: gets a campaign ready for removing the mod. Without the mod, the game drops what it can't
    /// load (the mod's items with everything inside them, the on-duty buff), and Home &amp; Harbor keeps dwellers assigned to
    /// stations that are gone and logs an error for the Squeaky Clean counter every time the campaign loads. This takes all of
    /// that out beforehand, the way the game and the DLC do it themselves, so the save is clean once the round ends.
    /// Without "confirm" it only lists what it would do. Runs on the server / in single player.
    /// </summary>
    internal static class JanitorUninstall
    {
        public const string Command = "janitoruninstall";
        public const string Help =
            "janitoruninstall [confirm]: Gets this campaign ready for removing Outpost Janitor. Lists what it would do; add \"confirm\" " +
            "to do it: unassign the janitors from their Janitor's Stations (at every outpost), remove the mod's items here (Janitor's " +
            "Stations, Pesticide Cans, Label Makers; anything else inside them is dropped on the floor), the Janitor on duty buff and " +
            "the Squeaky Clean buff (at every outpost). Then end the round to save, and turn the mod off. In multiplayer the server does it.";

        private const string Prefix = "[Outpost Janitor] ";
        private static readonly Identifier StationIdentifier = "janitorstation".ToIdentifier();

        /// <summary>The items the mod adds (everything else it hands out, such as the sprayer and ethanol, is the game's own).</summary>
        private static readonly HashSet<Identifier> ModItems = new HashSet<Identifier>
        {
            StationIdentifier, "pesticidecan".ToIdentifier(), "labelmaker".ToIdentifier()
        };

        /// <summary>Runs the command. Returns what to tell the user.</summary>
        public static List<string> Run(string[] args)
        {
            var lines = new List<string>();
            bool apply = args.Length > 0 && args[0].Equals("confirm", StringComparison.OrdinalIgnoreCase);
            if (args.Length > 0 && !apply)
            {
                lines.Add($"{Prefix}Unknown option \"{args[0]}\". Usage: {Help}");
                return lines;
            }
            if (!JanitorUtils.HasAuthority)
            {
                lines.Add($"{Prefix}Only the server can do this.");
                return lines;
            }
            if (GameMain.GameSession?.Campaign is not CampaignMode campaign || campaign.Map == null)
            {
                lines.Add($"{Prefix}This only works during a campaign round (the campaign is what gets saved).");
                return lines;
            }

            try
            {
                lines.Add(apply
                    ? $"{Prefix}Removing Outpost Janitor from this campaign:"
                    : $"{Prefix}What \"{Command} confirm\" would do (nothing has changed yet):");
                int changes = 0;
                changes += UnassignDwellers(campaign, apply, lines);
                changes += RemoveItems(apply, lines);
                changes += RemoveOnDutyBuff(apply, lines);
                changes += RemoveSqueakyClean(campaign, apply, lines);
                if (changes == 0)
                {
                    lines.Add("  Nothing to do: there's nothing of the mod's here that the game would have to drop.");
                }
                lines.Add("  Cabinet labels stay as they are: they're the game's own storage tags.");

                if (!apply)
                {
                    if (changes > 0) { lines.Add($"{Prefix}Type \"{Command} confirm\" to do it."); }
                }
                else
                {
                    lines.Add($"{Prefix}Done. Now end the round (that saves the campaign), then turn Outpost Janitor off in the Mods " +
                              "menu before you play on. Until then the mod still runs: a station bought in the meantime needs this again.");
                }
            }
            catch (Exception e)
            {
                JanitorServices.Console.ThrowError($"{Prefix}{Command} failed.", e);
                lines.Add($"{Prefix}{Command} failed partway (see the console). Don't save if you can avoid it: reload the campaign instead.");
            }
            return lines;
        }

        /// <summary>
        /// Dwellers assigned to a Janitor's Station, at every outpost. Removing a workstation doesn't unassign anyone in
        /// Home &amp; Harbor (its dwellers would keep pointing at a station that's gone), so this goes through the DLC's own
        /// unassign. Stations here are found by their live workstation; at other outposts, by the outpost's saved items.
        /// </summary>
        private static int UnassignDwellers(CampaignMode campaign, bool apply, List<string> lines)
        {
            var liveStationIds = new HashSet<int>(Item.ItemList
                .Where(i => !i.Removed && i.Prefab.Identifier == StationIdentifier)
                .Select(WorkstationHelper.GetWorkstationId)
                .Where(id => id != 0));
            Location? loadedOutpost = Level.Loaded?.Type == LevelData.LevelType.Outpost ? campaign.Map.CurrentLocation : null;

            int count = 0;
            foreach (Location location in campaign.Map.Locations)
            {
                if (DlcBridge.GetExistingOutpostData(location) is not object outpostData) { continue; }
                List<int> savedStationIds = DlcBridge.FindSavedGeneratorIds(outpostData, StationIdentifier);
                //workstation ids are unique across the campaign, so the live ones can be looked for everywhere
                var stationIds = new HashSet<int>(savedStationIds);
                stationIds.UnionWith(liveStationIds);

                List<string> names = DlcBridge.GetDwellersAssignedTo(outpostData, stationIds);
                if (names.Any())
                {
                    if (apply) { DlcBridge.UnassignDwellers(outpostData, stationIds); }
                    lines.Add($"  {location.DisplayName}: {(apply ? "unassigned" : "unassign")} {string.Join(", ", names)} " +
                              $"from the Janitor's Station.");
                    count += names.Count;
                }
                //stations at outposts that aren't loaded can't be emptied from here (their items are only saved data)
                if (location != loadedOutpost && savedStationIds.Any())
                {
                    lines.Add($"  {location.DisplayName}: {savedStationIds.Count} Janitor's Station(s) that aren't loaded right now. " +
                              "They'll be gone once the mod is off, with everything in their lockers: to keep that, run this there.");
                }
            }
            return count;
        }

        /// <summary>
        /// The mod's items in the loaded world (outpost, submarines, inventories). Whatever else is inside them (the station's
        /// sprayer and ethanol, say) is dropped where they are first, as the game would otherwise delete it along with them.
        /// </summary>
        private static int RemoveItems(bool apply, List<string> lines)
        {
            List<Item> modItems = Item.ItemList.Where(i => !i.Removed && ModItems.Contains(i.Prefab.Identifier)).ToList();
            if (!modItems.Any()) { return 0; }
            List<Item> contents = modItems
                .SelectMany(i => i.OwnInventories.SelectMany(inventory => inventory.AllItems))
                .Where(contained => !ModItems.Contains(contained.Prefab.Identifier))
                .Distinct()
                .ToList();

            string itemList = string.Join(", ", modItems.GroupBy(i => i.Prefab.Identifier).Select(g => $"{g.Count()} {g.First().Name}"));
            lines.Add($"  {(apply ? "Removed" : "Remove")} {itemList}.");
            if (contents.Any())
            {
                lines.Add($"  {(apply ? "Dropped" : "Drop")} what's inside them on the floor: {contents.Count} item(s) " +
                          $"({string.Join(", ", contents.Select(i => i.Name).Distinct())}).");
            }
            if (apply)
            {
                foreach (Item item in contents)
                {
                    item.Drop(dropper: null, createNetworkEvent: true);
                }
                foreach (Item item in modItems)
                {
                    Entity.Spawner?.AddItemToRemoveQueue(item);
                }
            }
            return modItems.Count;
        }

        /// <summary>The Janitor on duty buff, on everyone who has it (it lingers for 2 minutes after the janitor stops).</summary>
        private static int RemoveOnDutyBuff(bool apply, List<string> lines)
        {
            List<Character> buffed = Character.CharacterList
                .Where(c => !c.Removed && c.CharacterHealth.GetAffliction(AIObjectiveJanitor.OnDutyAffliction) != null)
                .ToList();
            if (!buffed.Any()) { return 0; }
            if (apply)
            {
                foreach (Character character in buffed)
                {
                    character.CharacterHealth.ReduceAfflictionOnAllLimbs(AIObjectiveJanitor.OnDutyAffliction, 1000.0f, null, null);
                }
            }
            lines.Add($"  {(apply ? "Took" : "Take")} the Janitor on duty buff off {string.Join(", ", buffed.Select(c => c.Name))}.");
            return buffed.Count;
        }

        /// <summary>The Squeaky Clean counter and the happiness bonus that reads it, at every outpost.</summary>
        private static int RemoveSqueakyClean(CampaignMode campaign, bool apply, List<string> lines)
        {
            int outposts = 0;
            var active = new List<string>();
            foreach (Location location in campaign.Map.Locations)
            {
                if (DlcBridge.GetExistingOutpostData(location) is not object outpostData) { continue; }
                float shiftsLeft = DlcBridge.GetResourceAmount(outpostData, OutpostUpkeep.SqueakyCleanResource) ?? 0.0f;
                if (!DlcBridge.RemoveModResource(outpostData, OutpostUpkeep.SqueakyCleanResource, JanitorPlugin.SqueakyCleanLogTag, apply))
                {
                    continue;
                }
                outposts++;
                if (shiftsLeft > 0.0f) { active.Add($"{location.DisplayName} ({shiftsLeft:0} work shift(s) left)"); }
            }
            if (outposts == 0) { return 0; }
            lines.Add($"  {(apply ? "Removed" : "Remove")} the Squeaky Clean counter from {outposts} outpost(s)" +
                      (active.Any() ? $", ending the buff at {string.Join(", ", active)}." : " (the buff isn't active anywhere)."));
            return outposts;
        }
    }
}
