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
    }
}
