#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Barotrauma;

namespace OutpostJanitor
{
    /// <summary>
    /// Adds the Janitor's Station to the Home &amp; Harbor device catalog.
    ///
    /// The DLC defines its catalogs as items with an "ItemCatalog" component whose categories list "CatalogItem" entries,
    /// and every catalog item instance reads that list from the prefab's XML when it's created. We don't override the DLC's
    /// catalog file (that would break whenever the DLC updates it); instead, once all content is loaded, we find the category
    /// that holds the DLC's own workstations and append an entry for each janitor station to it. A few basic placement rules
    /// (whether it stands on the floor, can't go over doors, etc.) are borrowed from a DLC workstation; everything else
    /// (price, materials, limits) comes from the station's own "DeviceCatalogEntry" element. The entry always uses the
    /// catalog's normal blueprint, so the blueprint places the Janitor's Station and nothing else.
    /// </summary>
    internal static class DeviceCatalogInjector
    {
        private const string CatalogComponentName = "ItemCatalog";
        private const string WorkstationComponentName = "WorkstationComponent";

        /// <summary>
        /// Makes sure every janitor station is listed in the device catalog, adding the entries that are missing.
        /// Safe to call any number of times. Returns false if there's a station to list but no device catalog to list it in
        /// (Home &amp; Harbor's content isn't loaded, or hasn't been loaded yet).
        /// </summary>
        /// <param name="addedEntries">The entries added by this call, so they can be removed when the plugin unloads.</param>
        public static bool EnsureListed(List<XElement> addedEntries)
        {
            var stations = ItemPrefab.Prefabs
                .Where(p => p.ConfigElement?.GetChildElement(nameof(JanitorStation))?.GetChildElement("DeviceCatalogEntry") != null)
                .ToList();
            if (stations.Count == 0) { return true; }

            var catalogs = ItemPrefab.Prefabs
                .Select(p => (Prefab: p, Catalog: p.ConfigElement?.GetChildElement(CatalogComponentName)))
                .Where(t => t.Catalog != null)
                .ToList();

            bool listed = false;
            foreach (var (catalogPrefab, catalogElement) in catalogs)
            {
                XElement? category = FindWorkstationCategory(catalogElement!.Element, out XElement? template);
                if (category == null) { continue; }

                foreach (ItemPrefab station in stations)
                {
                    listed = true;
                    bool alreadyListed = category.Elements()
                        .Any(e => e.Name.LocalName.Equals("CatalogItem", StringComparison.OrdinalIgnoreCase) &&
                                  GetAttribute(e, "identifier")?.Value.ToIdentifier() == station.Identifier);
                    if (alreadyListed) { continue; }

                    //appended at the end of the category: the game and the server must end up with the exact same list,
                    //because multiplayer purchases refer to catalog entries by their position in it
                    XElement entry = CreateEntry(station, template);
                    category.Add(entry);
                    addedEntries.Add(entry);
                    JanitorServices.Console.NewMessage(
                        $"[Outpost Janitor] Added {station.Identifier} to the catalog \"{catalogPrefab.Identifier}\".", Microsoft.Xna.Framework.Color.LightGreen);
                }
            }
            return listed;
        }

        /// <summary>
        /// Where the janitor stations are listed, as "catalog: position N of M" lines. Multiplayer purchases refer to catalog
        /// entries by position, so the game and the server must report the same thing.
        /// </summary>
        public static IEnumerable<string> DescribeListings()
        {
            var stationIds = ItemPrefab.Prefabs
                .Where(p => p.ConfigElement?.GetChildElement(nameof(JanitorStation)) != null)
                .Select(p => p.Identifier)
                .ToHashSet();
            bool any = false;
            foreach (ItemPrefab catalogPrefab in ItemPrefab.Prefabs)
            {
                XElement? catalogElement = catalogPrefab.ConfigElement?.GetChildElement(CatalogComponentName)?.Element;
                if (catalogElement == null) { continue; }
                //same order the catalog itself builds its list in
                var entries = catalogElement.Elements()
                    .Where(e => e.Name.LocalName.Equals("Category", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(c => c.Elements().Where(e => e.Name.LocalName.Equals("CatalogItem", StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                for (int i = 0; i < entries.Count; i++)
                {
                    Identifier id = GetAttribute(entries[i], "identifier")?.Value.ToIdentifier() ?? Identifier.Empty;
                    if (!stationIds.Contains(id)) { continue; }
                    any = true;
                    yield return $"{id} is in the catalog \"{catalogPrefab.Identifier}\" at position {i + 1} of {entries.Count}";
                }
            }
            if (!any) { yield return "the Janitor's Station is NOT in any catalog"; }
        }

        /// <summary>
        /// Placement rules that are safe to borrow from a DLC workstation's catalog entry. Anything else on that entry
        /// (above all OverrideBlueprintItem, which makes the purchase spawn a blueprint pre-made for that one workstation)
        /// is specific to that workstation and must not be copied.
        /// </summary>
        private static readonly string[] CopiedPlacementAttributes =
        [
            "attachesToFloor",
            "allowAttachInsideDoors",
            "allowInGameSpriteDepthEditing",
            "allowInGameFlipping",
            "DisallowAttachingOverTags"
        ];

        /// <summary>
        /// Finds the catalog category that lists the most workstations (items with a WorkstationComponent), and one of
        /// those workstation entries to copy the placement rules from, preferring one that uses the catalog's normal blueprint.
        /// </summary>
        private static XElement? FindWorkstationCategory(XElement catalogElement, out XElement? template)
        {
            template = null;
            XElement? bestCategory = null;
            int bestCount = 0;
            foreach (XElement category in catalogElement.Elements().Where(e => e.Name.LocalName.Equals("Category", StringComparison.OrdinalIgnoreCase)))
            {
                var workstations = category.Elements()
                    .Where(e => e.Name.LocalName.Equals("CatalogItem", StringComparison.OrdinalIgnoreCase) && IsDlcWorkstation(e))
                    .ToList();
                if (workstations.Count <= bestCount) { continue; }
                bestCount = workstations.Count;
                bestCategory = category;
                template =
                    workstations.FirstOrDefault(e => string.IsNullOrWhiteSpace(GetAttribute(e, "OverrideBlueprintItem")?.Value)) ??
                    workstations.First();
            }
            return bestCategory;
        }

        private static bool IsDlcWorkstation(XElement catalogEntry)
        {
            Identifier id = GetAttribute(catalogEntry, "identifier")?.Value.ToIdentifier() ?? Identifier.Empty;
            if (id.IsEmpty || !ItemPrefab.Prefabs.TryGet(id, out ItemPrefab? prefab) || prefab == null) { return false; }
            return prefab.ConfigElement?.GetChildElement(WorkstationComponentName) != null &&
                   prefab.ConfigElement.GetChildElement(nameof(JanitorStation)) == null;
        }

        private static XElement CreateEntry(ItemPrefab station, XElement? template)
        {
            XElement config = station.ConfigElement.GetChildElement(nameof(JanitorStation))!.GetChildElement("DeviceCatalogEntry")!.Element;

            var entry = new XElement("CatalogItem");
            if (template != null)
            {
                //borrow the placement rules of a DLC workstation (nothing else: see CopiedPlacementAttributes)
                foreach (string name in CopiedPlacementAttributes)
                {
                    if (GetAttribute(template, name) is XAttribute attribute)
                    {
                        SetAttribute(entry, name, attribute.Value);
                    }
                }
            }
            //the station's own settings take precedence
            foreach (XAttribute attribute in config.Attributes())
            {
                SetAttribute(entry, attribute.Name.LocalName, attribute.Value);
            }
            SetAttribute(entry, "identifier", station.Identifier.Value);
            foreach (XElement child in config.Elements())
            {
                entry.Add(new XElement(child));
            }
            return entry;
        }

        /// <summary>Sets an attribute, replacing any existing one with the same name in a different case (the game reads attributes case-insensitively).</summary>
        private static void SetAttribute(XElement element, string name, string value)
        {
            element.Attributes().Where(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList().ForEach(a => a.Remove());
            element.SetAttributeValue(name, value);
        }

        private static XAttribute? GetAttribute(XElement element, string name)
            => element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
