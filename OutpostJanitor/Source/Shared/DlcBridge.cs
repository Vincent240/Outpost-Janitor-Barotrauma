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

        /// <summary>
        /// Adds a temporary change to one of the outpost's resources that's worked out from the outpost's state (happiness is
        /// one), the same way the DLC's own events do, and writes it in the outpost's resource history under
        /// <paramref name="logTextTag"/>. Returns false (with the reason) if it couldn't.
        /// </summary>
        public static bool AddTemporaryResourceEffect(Location location, Identifier resourceId, float amount, int duration, Identifier logTextTag, out string? error)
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
            MethodInfo? addEffect = resource.GetType().GetMethod("AddTemporaryEffect", Instance);
            ParameterInfo[]? parameters = addEffect?.GetParameters();
            if (addEffect == null || parameters is not { Length: 3 } || !parameters[1].ParameterType.IsEnum)
            {
                error = $"\"{resourceId}\" can't be given temporary changes";
                return false;
            }

            float oldAmount = GetAmount(resource);
            object add = Enum.Parse(parameters[1].ParameterType, "Add", ignoreCase: true);
            addEffect.Invoke(resource, new object[] { amount, add, duration });
            float newAmount = GetAmount(resource);

            //the resource history (Resources tab); not essential, so failing here doesn't fail the change
            try
            {
                MethodInfo? create = FindType("HomeAndHarbor.EconomyLogEntrySpecial")?
                    .GetMethod("Create", Static | BindingFlags.DeclaredOnly);
                MethodInfo? store = outpostData.GetType().GetMethod("StoreResourceChangeEvent", Instance);
                if (create != null && store != null && create.GetParameters().Length >= 4)
                {
                    object?[] args = new object?[create.GetParameters().Length];
                    args[0] = logTextTag;
                    args[1] = resource;
                    args[2] = oldAmount;
                    args[3] = newAmount;
                    object? entry = create.Invoke(null, args);
                    if (entry != null) { store.Invoke(outpostData, new[] { entry }); }
                }
            }
            catch (Exception e)
            {
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't write to the outpost's resource history.", e);
            }
            return true;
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
