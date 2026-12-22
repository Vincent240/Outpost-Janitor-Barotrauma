#nullable enable
using System;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// Adjusts what the Janitor's Stations produce through the DLC (the ResourceGenerator in the station's XML makes the pesticide cans).
    ///
    /// Scrap: with the "find scrap" setting on, a manned station also makes <see cref="JanitorStation.ScrapPerShift"/> scrap per work
    /// shift, until the outpost has <see cref="JanitorStation.ScrapMaxStacks"/> full stacks. It's added to the generators themselves, so it's produced, logged and listed in the Resources tab like the rest. Generators are
    /// created from the XML, without it, so it's added again whenever a round starts. Done on clients too: they show the amounts.
    ///
    /// Items already there: see <see cref="DlcBridge.CountProducedItems"/> (server or single player only).
    /// </summary>
    internal static class StationProduction
    {
        private static readonly Identifier StationIdentifier = "janitorstation".ToIdentifier();
        private static readonly Identifier WorkstationGoods = "workstation_goods".ToIdentifier();
        private static readonly Identifier Scrap = "scrap".ToIdentifier();

        /// <summary>The setting as last applied to the outposts that aren't loaded; null = not yet this round.</summary>
        private static bool? appliedFindScrap;

        public static void Reset() => appliedFindScrap = null;

        /// <summary>Loaded stations every time (new ones get bought); the other outposts once per round and when the setting changes.</summary>
        public static void Update()
        {
            try
            {
                if (GameMain.GameSession?.Campaign?.Map is not Map map) { return; }
                bool findScrap = JanitorPlugin.FindScrap?.Value ?? false;
                float scrapPerShift = findScrap ? JanitorPlugin.GetStationSetting(nameof(JanitorStation.ScrapPerShift), 0.5f) : 0.0f;
                int maxScrap = ItemPrefab.Prefabs.TryGet(Scrap, out ItemPrefab? scrap) && scrap != null
                    ? (int)(JanitorPlugin.GetStationSetting(nameof(JanitorStation.ScrapMaxStacks), 2.0f) * scrap.MaxStackSize) : 0;

                object? currentOutpost = map.CurrentLocation == null ? null : DlcBridge.GetExistingOutpostData(map.CurrentLocation);
                foreach (JanitorStation station in JanitorStation.Instances)
                {
                    if (!station.Item.Removed && DlcBridge.GetGenerator(station.Item) is object generator) { Apply(currentOutpost, generator, scrapPerShift, maxScrap); }
                }

                if (appliedFindScrap == findScrap) { return; }
                appliedFindScrap = findScrap;
                foreach (Location location in map.Locations)
                {
                    if (DlcBridge.GetExistingOutpostData(location) is not object outpostData) { continue; }
                    foreach (object generator in DlcBridge.GetSavedGenerators(outpostData, StationIdentifier)) { Apply(outpostData, generator, scrapPerShift, maxScrap); }
                }
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't set what the Janitor's Stations produce.", e);
            }
        }

        private static void Apply(object? outpostData, object generator, float scrapPerShift, int maxScrap)
        {
            DlcBridge.SetProduction(generator, WorkstationGoods, Scrap, scrapPerShift, maxScrap);
            if (outpostData != null && JanitorUtils.HasAuthority) { DlcBridge.CountProducedItems(outpostData, generator); }
        }
    }
}
