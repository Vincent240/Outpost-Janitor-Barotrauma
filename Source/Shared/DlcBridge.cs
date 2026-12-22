#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

namespace OutpostJanitor
{
    /// <summary>
    /// The parts of Home &amp; Harbor's economy the mod uses: outpost resources (happiness and the Resources tab's categories)
    /// and the outpost's resource history. The DLC isn't referenced at compile time (it's a separate plugin, and most of
    /// these types are internal), so everything goes through reflection, and every call copes with the DLC not being there.
    /// </summary>
    internal static class DlcBridge
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();
        private static readonly Dictionary<string, Identifier> resolvedCategories = new Dictionary<string, Identifier>();

        /// <summary>Forget everything looked up (types belong to the DLC's assembly, which can be unloaded along with this mod).</summary>
        public static void ClearCache()
        {
            types.Clear();
            resolvedCategories.Clear();
        }

        private static Type? FindType(string fullName)
        {
            if (types.TryGetValue(fullName, out Type? cached)) { return cached; }
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type? type;
                try { type = assembly.GetType(fullName, throwOnError: false); }
                catch { continue; }
                if (type == null) { continue; }
                types[fullName] = type;
                return type;
            }
            //not cached when missing: the DLC may simply not have been loaded yet
            return null;
        }

        private static object? GetOutpostData(Location location)
        {
            MethodInfo? get = FindType("HomeAndHarbor.PersistentOutpostData")?
                .GetMethod("GetPersistentOutpostData", Static, binder: null, new[] { typeof(Location) }, modifiers: null);
            return get?.Invoke(null, new object[] { location });
        }

        private static object? GetResource(object outpostData, Identifier resourceId)
        {
            object? manager = outpostData.GetType().GetProperty("ResourceManager", Instance)?.GetValue(outpostData);
            MethodInfo? tryGet = manager?.GetType().GetMethod("TryGetResource", Instance);
            if (manager == null || tryGet == null) { return null; }
            object?[] args = { resourceId, null };
            return tryGet.Invoke(manager, args) is true ? args[1] : null;
        }

        private static float GetAmount(object resource)
            => resource.GetType().GetProperty("Amount", Instance)?.GetValue(resource) is float amount ? amount : 0.0f;

        /// <summary>The amount of one of the outpost's resources, or null if the outpost or the resource can't be found.</summary>
        public static float? GetResourceAmount(Location location, Identifier resourceId)
        {
            object? outpostData = GetOutpostData(location);
            object? resource = outpostData == null ? null : GetResource(outpostData, resourceId);
            return resource == null ? null : GetAmount(resource);
        }

        /// <summary>
        /// Raises one of the outpost's resources to <paramref name="amount"/>, if it's lower (a plain resource the mod defines
        /// itself, such as the Squeaky Clean counter). Returns false (with the reason) if it couldn't.
        /// </summary>
        public static bool TryRaiseResourceTo(Location location, Identifier resourceId, float amount, out string? error)
        {
            error = null;
            object? outpostData = GetOutpostData(location);
            if (outpostData == null)
            {
                error = "Home & Harbor's outpost data isn't available";
                return false;
            }
            object? resource = GetResource(outpostData, resourceId);
            if (resource == null)
            {
                error = $"the outpost has no \"{resourceId}\" resource";
                return false;
            }
            if (GetAmount(resource) >= amount) { return true; }
            PropertyInfo? property = resource.GetType().GetProperty("Amount", Instance);
            if (property == null || !property.CanWrite)
            {
                error = $"\"{resourceId}\" can't be changed";
                return false;
            }
            property.SetValue(resource, amount);
            return true;
        }

        /// <summary>
        /// Sets one of the outpost's resources to <paramref name="amount"/> (a plain resource the mod defines itself, such as the
        /// Squeaky Clean counter) through the DLC's ResourceManager.SetResource. On a server that also sends the outpost's
        /// resources to the clients, so they see the change mid-round. Returns false (with the reason) if it couldn't.
        /// </summary>
        public static bool TrySetResource(Location location, Identifier resourceId, float amount, out string? error)
        {
            error = null;
            object? outpostData = GetOutpostData(location);
            if (outpostData == null)
            {
                error = "Home & Harbor's outpost data isn't available";
                return false;
            }
            if (GetResource(outpostData, resourceId) == null)
            {
                error = $"the outpost has no \"{resourceId}\" resource";
                return false;
            }
            object? manager = outpostData.GetType().GetProperty("ResourceManager", Instance)?.GetValue(outpostData);
            MethodInfo? set = manager?.GetType().GetMethod("SetResource", Instance, binder: null,
                new[] { typeof(Identifier), typeof(float), typeof(bool), typeof(bool) }, modifiers: null);
            if (manager == null || set == null)
            {
                error = "Home & Harbor's ResourceManager.SetResource wasn't found";
                return false;
            }
            //createNetworkEvent: sync to clients (server only, the DLC ignores it elsewhere); no UI notification for a hidden counter
            set.Invoke(manager, new object[] { resourceId, amount, true, false });
            return true;
        }

        /// <summary>Finds one of the DLC's resource prefabs (happiness, say) by identifier.</summary>
        private static Prefab? FindResourcePrefab(Identifier identifier)
        {
            if (FindType("HomeAndHarbor.ResourcePrefab")?.GetField("Prefabs", Static)?.GetValue(null) is not IEnumerable prefabs) { return null; }
            foreach (object? prefab in prefabs)
            {
                if (prefab is Prefab basePrefab && basePrefab.Identifier == identifier) { return basePrefab; }
            }
            return null;
        }

        /// <summary>
        /// Adds a setter to the happiness resource that adds <paramref name="bonus"/> while <paramref name="counterResource"/> is
        /// above zero, listed in the happiness breakdown under <paramref name="logTextTag"/>. The DLC's happiness is worked out
        /// from setters defined in its resource prefab, which each outpost's happiness reads when it's created (as a campaign
        /// loads), so the setter is added to the prefab's XML once content has loaded. Returns false if happiness isn't there yet.
        /// </summary>
        public static bool EnsureHappinessSetter(Identifier counterResource, float bonus, Identifier logTextTag, List<XElement> injected)
        {
            if (FindResourcePrefab("happiness".ToIdentifier()) is not Prefab happiness) { return false; }
            if (happiness.GetType().GetField("OriginalElement", Instance)?.GetValue(happiness) is not ContentXElement element) { return false; }
            XElement root = element.Element;
            if (root.Elements().Any(e => e.Name.LocalName.Equals("Setter", StringComparison.OrdinalIgnoreCase) &&
                                         ((string?)e.Attribute("LogTextTag"))?.ToIdentifier() == logTextTag))
            {
                return true;
            }
            var setter = new XElement("Setter",
                new XAttribute("LogTextTag", logTextTag.Value),
                new XElement("Conditional", new XAttribute("resource", counterResource.Value), new XAttribute("condition", "gt 0")),
                new XElement("Add", new XAttribute("constant", bonus.ToString(CultureInfo.InvariantCulture))));
            root.Add(setter);
            injected.Add(setter);
            return true;
        }

        /// <summary>Is the setter for <paramref name="logTextTag"/> part of the happiness of the outpost at this location?</summary>
        public static bool HasHappinessSetter(Location location, Identifier logTextTag)
        {
            object? outpostData = GetOutpostData(location);
            object? happiness = outpostData == null ? null : GetResource(outpostData, "happiness".ToIdentifier());
            if (happiness?.GetType().GetField("setters", Instance)?.GetValue(happiness) is not IEnumerable setters) { return false; }
            foreach (object? setter in setters)
            {
                if (setter?.GetType().GetField("LogTextTag", Instance)?.GetValue(setter) is Identifier tag && tag == logTextTag) { return true; }
            }
            return false;
        }

        /// <summary>Every outpost resource the DLC defines: identifier and display name.</summary>
        public static List<(Identifier Identifier, string Name)> GetResourceDefinitions()
        {
            var list = new List<(Identifier, string)>();
            if (FindType("HomeAndHarbor.ResourcePrefab")?.GetField("Prefabs", Static)?.GetValue(null) is not IEnumerable prefabs) { return list; }
            foreach (object? prefab in prefabs)
            {
                //resource prefabs are ordinary game prefabs, whose identifier is a field on the base class
                if (prefab is not Prefab basePrefab || basePrefab.Identifier.IsEmpty) { continue; }
                Identifier id = basePrefab.Identifier;
                string name = prefab.GetType().GetField("Name", Instance)?.GetValue(prefab) is LocalizedString localized ? localized.Value : id.Value;
                list.Add((id, name));
            }
            return list;
        }

        /// <summary>
        /// Finds the outpost resource a setting refers to, by identifier or by its name in the game ("Basic supplies" and
        /// "basicsupplies" both work; case, spaces and punctuation don't matter). Empty if there's no such resource.
        /// </summary>
        public static Identifier ResolveResource(string nameOrIdentifier)
        {
            string key = Normalize(nameOrIdentifier);
            if (key.Length == 0) { return Identifier.Empty; }
            if (resolvedCategories.TryGetValue(key, out Identifier cached)) { return cached; }

            var resources = GetResourceDefinitions();
            if (resources.Count == 0) { return Identifier.Empty; }
            Identifier found =
                resources.FirstOrDefault(r => Normalize(r.Identifier.Value) == key).Identifier is { IsEmpty: false } byId ? byId :
                resources.FirstOrDefault(r => Normalize(r.Name) == key).Identifier is { IsEmpty: false } byName ? byName :
                Identifier.Empty;
            resolvedCategories[key] = found;
            return found;
        }

        private static string Normalize(string text)
            => new string((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        /// <summary>
        /// Lists a workstation in the outpost's Resources tab under the given resource (the DLC's ResourceUIIdentifier, which
        /// puts the workstation in that resource's Workstations section).
        /// </summary>
        public static bool SetResourceCategory(Item item, Identifier resourceId)
        {
            if (resourceId.IsEmpty || WorkstationHelper.GetWorkstation(item) is not ItemComponent workstation) { return false; }
            PropertyInfo? property = workstation.GetType().GetProperty("ResourceUIIdentifier", Instance);
            if (property == null || !property.CanWrite) { return false; }
            if (property.GetValue(workstation) is Identifier current && current == resourceId) { return true; }
            property.SetValue(workstation, resourceId);
            return true;
        }

        //---- workstation production (see StationProduction) ----

        private const string ProducedResourceElement = "ProducedResource";

        /// <summary>What the item's workstation produces (the DLC's ResourceGenerator), or null.</summary>
        public static object? GetGenerator(Item item)
            => WorkstationHelper.GetWorkstation(item) is ItemComponent workstation
                ? workstation.GetType().GetProperty("ResourceGenerator", Instance)?.GetValue(workstation) : null;

        /// <summary>The generators in an outpost's data that belong to items with this identifier: what produces while it isn't loaded.</summary>
        public static List<object> GetSavedGenerators(object outpostData, Identifier itemIdentifier)
            => outpostData.GetType().GetField("ResourceGenerators", Instance)?.GetValue(outpostData) is IEnumerable generators
                ? generators.Cast<object>().Where(g => g.GetType().GetProperty("ItemPrefabIdentifier", Instance)?.GetValue(g) is Identifier id && id == itemIdentifier).ToList()
                : new List<object>();

        /// <summary>Has the generator produce this many of an item per work shift, on top of what's in the station's XML, while the outpost has fewer than the maximum (0 or less per shift = doesn't produce it).</summary>
        public static void SetProduction(object generator, Identifier resourceId, Identifier item, float amountPerShift, int maxItemCount)
        {
            if (generator.GetType().GetField("ProducedResourcesList", Instance)?.GetValue(generator) is not IList produced) { return; }
            for (int i = produced.Count - 1; i >= 0; i--)
            {
                var (resource, items) = DescribeProduced(produced[i]!);
                if (resource != resourceId || items.Count != 1 || items[0] != item) { continue; }
                if (amountPerShift > 0.0f) { return; }
                produced.RemoveAt(i);
            }
            if (amountPerShift <= 0.0f) { return; }
            var element = new XElement(ProducedResourceElement,
                new XAttribute("identifier", resourceId.Value),
                new XAttribute("amount", amountPerShift.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("MaxItemCount", maxItemCount),
                new XElement("ItemResourceItem", new XAttribute("item", item.Value)));
            object entry = produced.GetType().GetGenericArguments().Single()
                .GetMethod("FromXml", Static, binder: null, new[] { typeof(XElement), typeof(string) }, modifiers: null)?
                .Invoke(null, new object[] { element, "Outpost Janitor" })
                ?? throw new MissingMethodException("Home & Harbor's ProducedResource.FromXml is missing.");
            produced.Add(entry);
        }

        private static (Identifier Resource, List<Identifier> Items) DescribeProduced(object produced)
        {
            Type type = produced.GetType();
            return (type.GetProperty("Identifier", Instance)?.GetValue(produced) is Identifier resource ? resource : Identifier.Empty,
                type.GetProperty("ItemResourceAddedItems", Instance)?.GetValue(produced) is Dictionary<Identifier, float> items ? items.Keys.ToList() : new List<Identifier>());
        }

        /// <summary>
        /// Makes sure the outpost's resources know how many there are of the items a generator produces. A resource without a list of
        /// items of its own (workstation_goods) only counts an item once it has produced some. The first time it does, it takes
        /// the outpost to have none: the DLC then removes the ones that were there when you come back (its other resources that count
        /// the item are set to the same number, too). An item it already has an entry for is counted whenever you leave.
        /// </summary>
        public static void CountProducedItems(object outpostData, object generator)
        {
            if (generator.GetType().GetField("ProducedResourcesList", Instance)?.GetValue(generator) is not IList produced) { return; }
            foreach (object entry in produced)
            {
                var (resourceId, items) = DescribeProduced(entry);
                if (items.Count == 0 || GetResource(outpostData, resourceId) is not object resource || GetItemAmounts(resource) is not { } amounts) { continue; }
                foreach (Identifier item in items)
                {
                    if (!amounts.ContainsKey(item)) { amounts[item] = CountStoredItems(outpostData, item) / GetItemRatio(resource); }
                }
            }
        }

        /// <summary>How many of an item the outpost had when it was left: the DLC's count if one of its resources has one, or else the saved items.</summary>
        private static float CountStoredItems(object outpostData, Identifier item)
        {
            object? manager = outpostData.GetType().GetProperty("ResourceManager", Instance)?.GetValue(outpostData);
            object? resources = manager?.GetType().GetProperty("Resources", Instance)?.GetValue(manager) ?? FindField(manager?.GetType(), "Resources")?.GetValue(manager);
            float? counted = null;
            foreach (object resource in (resources as IEnumerable ?? Array.Empty<object>()).Cast<object>())
            {
                if (GetItemAmounts(resource)?.TryGetValue(item, out float amount) is true) { counted = Math.Max(counted ?? 0.0f, amount * GetItemRatio(resource)); }
            }
            if (counted != null) { return counted.Value; }
            return outpostData.GetType().GetField("OutpostEntitiesElement", Instance)?.GetValue(outpostData) is XElement entities
                ? entities.Descendants().Count(e => e.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase) && ((string?)e.Attribute("identifier"))?.ToIdentifier() == item)
                : 0.0f;
        }

        /// <summary>The items an ItemResource counts, in units of the resource; null for other kinds of resources.</summary>
        private static Dictionary<Identifier, float>? GetItemAmounts(object resource)
            => FindField(resource.GetType(), "itemAmountsByIdentifier")?.GetValue(resource) as Dictionary<Identifier, float>;

        /// <summary>How many items one unit of the resource stands for.</summary>
        private static float GetItemRatio(object resource)
            => resource.GetType().GetProperty("ItemRatio", Instance)?.GetValue(resource) is float ratio && ratio > 0.0f ? ratio : 1.0f;

        //---- getting a campaign ready for removing the mod (janitoruninstall) ----

        /// <summary>
        /// Home &amp; Harbor's data for the outpost at a location, if the DLC has any. Unlike the DLC's GetPersistentOutpostData,
        /// this never creates it: the DLC keeps it in the location's plugin extra fields under "PersistentOutpostData", and
        /// extra fields are kept per plugin assembly, so they're read as the DLC's.
        /// </summary>
        public static object? GetExistingOutpostData(Location location)
        {
            if (FindType("HomeAndHarbor.PersistentOutpostData") is not Type dataType) { return null; }
            return Barotrauma.Plugins.ExtraFieldExtensions.GetExtraFields(location, dataType.Assembly)
                .TryGet("PersistentOutpostData", out object? data) && dataType.IsInstanceOfType(data) ? data : null;
        }

        /// <summary>The amount of one of an outpost's resources, or null if it has none (doesn't create the outpost's data).</summary>
        public static float? GetResourceAmount(object outpostData, Identifier resourceId)
            => GetResource(outpostData, resourceId) is object resource ? GetAmount(resource) : null;

        /// <summary>
        /// The workstation ids (the DLC saves them as "GeneratorId" on the component) of the items with this identifier among an
        /// outpost's saved items. The DLC keeps the items of outposts that aren't loaded as XML (OutpostEntitiesElement).
        /// </summary>
        public static List<int> FindSavedGeneratorIds(object outpostData, Identifier itemIdentifier)
        {
            var ids = new List<int>();
            if (outpostData.GetType().GetField("OutpostEntitiesElement", Instance)?.GetValue(outpostData) is not XElement entities)
            {
                return ids;
            }
            foreach (XElement item in entities.Descendants().Where(e => e.Name.LocalName.Equals("Item", StringComparison.OrdinalIgnoreCase)))
            {
                if (((string?)item.Attribute("identifier"))?.ToIdentifier() != itemIdentifier) { continue; }
                foreach (XElement component in item.Elements())
                {
                    string? id = component.Attributes()
                        .FirstOrDefault(a => a.Name.LocalName.Equals("GeneratorId", StringComparison.OrdinalIgnoreCase))?.Value;
                    if (int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value != 0) { ids.Add(value); }
                }
            }
            return ids;
        }

        private static object? GetDwellerManager(object outpostData)
            => outpostData.GetType().GetField("DwellerManager", Instance)?.GetValue(outpostData);

        private static IEnumerable<object> GetDwellerInfos(object manager)
            => manager.GetType().GetProperty("DwellerInfos", Instance)?.GetValue(manager) is IEnumerable infos
                ? infos.Cast<object?>().Where(i => i != null).Cast<object>().ToList()
                : Enumerable.Empty<object>();

        private static int GetAssignedWorkstationId(object dwellerInfo)
            => dwellerInfo.GetType().GetProperty("AssignedWorkstationId", Instance)?.GetValue(dwellerInfo) is int id ? id : 0;

        /// <summary>The names of an outpost's dwellers assigned to one of these workstations (by the DLC's workstation id).</summary>
        public static List<string> GetDwellersAssignedTo(object outpostData, ICollection<int> workstationIds)
        {
            if (GetDwellerManager(outpostData) is not object manager) { return new List<string>(); }
            return GetDwellerInfos(manager)
                .Where(info => workstationIds.Contains(GetAssignedWorkstationId(info)))
                .Select(info => info.GetType().GetProperty("Name", Instance)?.GetValue(info) as string ?? "a dweller")
                .ToList();
        }

        /// <summary>
        /// Unassigns an outpost's dwellers from these workstations. Spawned dwellers go through the DLC's own
        /// AssignCharacterToWorkstation(character, 0, ...) (0 = no workstation): it unassigns them from the workstation, which
        /// drops the order it gave them, and tells the clients. Dwellers of outposts that aren't loaded only have the
        /// assignment in their saved info, which is cleared directly. Returns how many were unassigned.
        /// </summary>
        public static int UnassignDwellers(object outpostData, ICollection<int> workstationIds)
        {
            if (GetDwellerManager(outpostData) is not object manager) { return 0; }
            Type managerType = manager.GetType();
            int count = 0;
            MethodInfo? assign = managerType.GetMethod("AssignCharacterToWorkstation", Instance);
            MethodInfo? findInfo = managerType.GetMethod("FindDwellerInfo", Instance, binder: null, new[] { typeof(Character) }, modifiers: null);
            if (assign != null && findInfo != null && assign.GetParameters().Length == 4 &&
                managerType.GetProperty("SpawnedCharacters", Instance)?.GetValue(manager) is IEnumerable spawned)
            {
                foreach (Character character in spawned.OfType<Character>().ToList())
                {
                    if (findInfo.Invoke(manager, new object[] { character }) is not object info ||
                        !workstationIds.Contains(GetAssignedWorkstationId(info)))
                    {
                        continue;
                    }
                    //(character, newWorkstationId: 0 = none, createNetworkEvent, client: null = not asked for by a client)
                    assign.Invoke(manager, new object?[] { character, 0, true, null });
                    count++;
                }
            }
            foreach (object info in GetDwellerInfos(manager))
            {
                if (!workstationIds.Contains(GetAssignedWorkstationId(info))) { continue; }
                info.GetType().GetProperty("AssignedWorkstationId", Instance)?.SetValue(info, 0);
                count++;
            }
            return count;
        }

        /// <summary>
        /// Takes a resource the mod defines (the Squeaky Clean counter) out of an outpost's resources, and the happiness setter
        /// that reads it out of the outpost's happiness, when <paramref name="apply"/> is set; returns whether the outpost has
        /// either. Without the mod, the DLC can't load a saved resource it has no prefab for and logs an error every time the
        /// campaign loads. The setter goes first: happiness asking for a resource that's missing logs errors too.
        /// </summary>
        public static bool RemoveModResource(object outpostData, Identifier resourceId, Identifier setterLogTag, bool apply)
        {
            bool found = false;
            object? happiness = GetResource(outpostData, "happiness".ToIdentifier());
            FieldInfo? settersField = happiness == null ? null : FindField(happiness.GetType(), "setters");
            if (happiness != null && settersField?.GetValue(happiness) is IEnumerable setters)
            {
                List<object?> all = setters.Cast<object?>().ToList();
                List<object?> kept = all
                    .Where(s => !(s?.GetType().GetField("LogTextTag", Instance)?.GetValue(s) is Identifier tag && tag == setterLogTag))
                    .ToList();
                if (kept.Count < all.Count)
                {
                    found = true;
                    if (apply) { settersField.SetValue(happiness, CreateLike(settersField.FieldType, kept)); }
                }
            }
            object? manager = outpostData.GetType().GetProperty("ResourceManager", Instance)?.GetValue(outpostData);
            if (manager?.GetType().GetField("ResourcesByIdentifier", Instance)?.GetValue(manager) is IDictionary resources &&
                resources.Contains(resourceId))
            {
                found = true;
                if (apply) { resources.Remove(resourceId); }
            }
            return found;
        }

        /// <summary>A field declared on the type or any base type (GetField doesn't find a base type's private fields).</summary>
        private static FieldInfo? FindField(Type? type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                if (type.GetField(name, Instance | BindingFlags.DeclaredOnly) is FieldInfo field) { return field; }
            }
            return null;
        }

        /// <summary>
        /// A new collection of <paramref name="collectionType"/> (a List&lt;T&gt; or an ImmutableArray&lt;T&gt;, as the DLC uses)
        /// holding <paramref name="items"/>. ImmutableArray comes from the field type's own assembly: the game ships a newer
        /// System.Collections.Immutable than the one the mod is built against.
        /// </summary>
        private static object CreateLike(Type collectionType, List<object?> items)
        {
            Type elementType = collectionType.GetGenericArguments().Single();
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
            items.ForEach(item => list.Add(item));
            if (collectionType.IsAssignableFrom(list.GetType())) { return list; }
            MethodInfo createRange = collectionType.Assembly.GetType("System.Collections.Immutable.ImmutableArray")?
                .GetMethods(Static)
                .FirstOrDefault(m => m.Name == "CreateRange" && m.GetParameters().Length == 1 &&
                                     m.GetParameters()[0].ParameterType.IsGenericType &&
                                     m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>))?
                .MakeGenericMethod(elementType)
                ?? throw new MissingMethodException($"Can't make a {collectionType.Name}.");
            return createRange.Invoke(null, new object[] { list })!;
        }
    }
}
