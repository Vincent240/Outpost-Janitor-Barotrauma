#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// The Janitor's Station in the Home &amp; Harbor device catalog.
    ///
    /// The station lists itself: its item XML has a &lt;CatalogItem catalog="devicecatalog" category="farming"&gt; element,
    /// which Home &amp; Harbor (1.29.3 and later) adds to every device catalog as the catalog is created. Both the game and the
    /// server build the same list from the same content, in the same order, which matters because multiplayer purchases
    /// refer to catalog entries by their position in the list. (Before 1.29.3 this mod added the entry to the catalog's XML at
    /// runtime, which could leave a catalog created earlier without it on one side and make purchases place the wrong item.)
    ///
    /// This class only checks and reports; it never changes a catalog.
    /// </summary>
    internal static class DeviceCatalog
    {
        private const string CatalogComponentName = "ItemCatalog";
        private const string ItemDefinedEntriesMethod = "GetCatalogItemElementsDefinedInItems";
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static HashSet<Identifier> GetStationIds()
            => ItemPrefab.Prefabs
                .Where(p => p.ConfigElement?.GetChildElement(nameof(JanitorStation)) != null)
                .Select(p => p.Identifier)
                .ToHashSet();

        private static List<ItemPrefab> GetCatalogPrefabs()
            => ItemPrefab.Prefabs.Where(p => p.ConfigElement?.GetChildElement(CatalogComponentName) != null).ToList();

        /// <summary>
        /// The DLC's ItemCatalog.GetCatalogItemElementsDefinedInItems (Home &amp; Harbor 1.29.3+), or null if this version of the
        /// DLC doesn't read catalog entries from items (or isn't loaded).
        /// </summary>
        private static MethodInfo? FindItemDefinedEntriesMethod()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray()!; }
                catch { continue; }
                foreach (Type type in types)
                {
                    if (type.Name != CatalogComponentName || !typeof(ItemComponent).IsAssignableFrom(type)) { continue; }
                    if (type.GetMethod(ItemDefinedEntriesMethod, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) is MethodInfo method)
                    {
                        return method;
                    }
                }
            }
            return null;
        }

        /// <summary>The items the DLC adds to <paramref name="catalogPrefab"/> from their own CatalogItem elements.</summary>
        private static List<Identifier> GetItemDefinedEntries(MethodInfo method, ItemPrefab catalogPrefab)
        {
            var ids = new List<Identifier>();
            if (method.Invoke(null, new object[] { catalogPrefab }) is not IEnumerable entries) { return ids; }
            foreach (object? entry in entries)
            {
                //a (ItemPrefab ItemToPlace, ContentXElement Element) tuple
                if (entry?.GetType().GetField("Item1")?.GetValue(entry) is ItemPrefab prefab) { ids.Add(prefab.Identifier); }
            }
            return ids;
        }

        /// <summary>
        /// Is every janitor station in a catalog? Returns false, with the reason, if there's a station that can't be bought
        /// (Home &amp; Harbor isn't loaded, or is too old to read catalog entries from items).
        /// </summary>
        public static bool IsListed(out string problem)
        {
            problem = string.Empty;
            var stationIds = GetStationIds();
            if (stationIds.Count == 0) { return true; }

            var catalogs = GetCatalogPrefabs();
            if (catalogs.Count == 0)
            {
                problem = "Couldn't find the Home & Harbor device catalog, so the Janitor's Station can't be bought. Is the Home & Harbor expansion enabled?";
                return false;
            }
            if (FindItemDefinedEntriesMethod() is not MethodInfo method)
            {
                problem = "This version of Home & Harbor doesn't let mods add items to its catalogs (needs 1.29.3 or later), so the Janitor's Station can't be bought. Update the game.";
                return false;
            }
            var listed = catalogs.SelectMany(c => GetItemDefinedEntries(method, c)).ToHashSet();
            var missing = stationIds.Where(id => !listed.Contains(id)).ToList();
            if (missing.Any())
            {
                problem = $"{string.Join(", ", missing)} isn't in any catalog, so it can't be bought.";
                return false;
            }
            return true;
        }

        /// <summary>The catalog components of existing items made from <paramref name="catalogPrefab"/>.</summary>
        private static IEnumerable<ItemComponent> GetLiveCatalogs(ItemPrefab catalogPrefab)
            => Item.ItemList
                .Where(i => !i.Removed && i.Prefab == catalogPrefab)
                .SelectMany(i => i.Components.Where(c => c.GetType().Name == CatalogComponentName));

        /// <summary>The identifiers of the items a catalog component lists, in the order purchases refer to them.</summary>
        private static List<Identifier>? GetLiveListing(ItemComponent catalog)
        {
            if (catalog.GetType().GetField("catalogItems", InstanceFlags)?.GetValue(catalog) is not IList items) { return null; }
            var ids = new List<Identifier>();
            foreach (object? entry in items)
            {
                ids.Add(entry?.GetType().GetProperty("ItemToPlace", InstanceFlags)?.GetValue(entry) is ItemPrefab prefab ? prefab.Identifier : Identifier.Empty);
            }
            return ids;
        }

        /// <summary>
        /// Where the janitor stations are listed: whether the DLC lists them, and their position in each catalog that exists right
        /// now. Multiplayer purchases refer to catalog entries by position, so the game and the server must report the same thing.
        /// </summary>
        public static IEnumerable<string> DescribeListings()
        {
            var stationIds = GetStationIds();
            if (!IsListed(out string problem)) { yield return problem; }

            bool any = false;
            foreach (ItemPrefab catalogPrefab in GetCatalogPrefabs())
            {
                foreach (ItemComponent catalog in GetLiveCatalogs(catalogPrefab))
                {
                    var live = GetLiveListing(catalog);
                    if (live == null) { continue; }
                    any = true;
                    var positions = live.Select((id, i) => (id, i)).Where(t => stationIds.Contains(t.id)).Select(t => (t.i + 1).ToString()).ToList();
                    yield return positions.Any()
                        ? $"{catalogPrefab.Identifier} #{catalog.Item.ID}: Janitor's Station at position {string.Join(", ", positions)} of {live.Count}"
                        : $"{catalogPrefab.Identifier} #{catalog.Item.ID}: NO Janitor's Station ({live.Count} items)";
                }
            }
            if (!any) { yield return "no catalogs exist right now (pick one up to check it)"; }
        }
    }
}
