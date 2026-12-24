#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace OutpostJanitor
{
    /// <summary>
    /// Keeps several janitors in the same outpost from going after the same vent, body or room.
    /// A claim expires if the claimant stops refreshing it (dies, gets reassigned, etc).
    /// </summary>
    internal static class JanitorClaims
    {
        private const double ClaimDuration = 10.0;
        private static readonly Dictionary<object, (Character Owner, double Time)> claims = new Dictionary<object, (Character, double)>();

        public static bool IsClaimedByOther(object target, Character character)
        {
            if (!claims.TryGetValue(target, out var claim)) { return false; }
            if (claim.Owner == character) { return false; }
            if (claim.Owner.Removed || claim.Owner.IsDead || Timing.TotalTime - claim.Time > ClaimDuration)
            {
                claims.Remove(target);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Claims the target or keeps the claim going; false (and nothing changes) if another janitor has it. Jobs call this while
        /// they're being done, walking included: a claim left alone runs out, and on a long walk another janitor used to take the
        /// job, turning the first one back, over and over.
        /// </summary>
        public static bool Claim(object target, Character character)
        {
            if (IsClaimedByOther(target, character)) { return false; }
            claims[target] = (character, Timing.TotalTime);
            return true;
        }

        public static void Release(object target, Character character)
        {
            if (claims.TryGetValue(target, out var claim) && claim.Owner == character) { claims.Remove(target); }
        }

        public static void Clear() => claims.Clear();
    }

    /// <summary>
    /// Reads Home &amp; Harbor's infested vents without a compile-time dependency on the DLC assembly,
    /// so the mod doesn't break when the DLC's code changes. The vent component exposes its state through
    /// the game's serializable properties (the same ones that get saved), which is a stable interface.
    /// </summary>
    internal static class VentHelper
    {
        public const string VentComponentName = "InfestableVentComponent";
        private static readonly ConditionalWeakTable<Item, ItemComponent?> cache = new ConditionalWeakTable<Item, ItemComponent?>();

        public static ItemComponent? GetVent(Item item)
        {
            if (cache.TryGetValue(item, out ItemComponent? vent)) { return vent; }
            vent = item.Components.FirstOrDefault(c => c.GetType().Name == VentComponentName);
            cache.AddOrUpdate(item, vent);
            return vent;
        }

        /// <summary>How long the list of a submarine's vents is reused before it's looked up again (in case vents are added or removed).</summary>
        private const double VentListLifetime = 10.0;
        private static Submarine? ventListSub;
        private static double ventListTime = double.MinValue;
        private static readonly List<Item> ventList = new List<Item>();

        /// <summary>
        /// The submarine's (outpost's) items that are vents. Looking through every item in the outpost for vents every second
        /// (a few thousand of them) adds up, so the list is kept for a few seconds.
        /// </summary>
        public static IReadOnlyList<Item> GetVentItems(Submarine sub)
        {
            if (sub != ventListSub || Timing.TotalTime - ventListTime > VentListLifetime || ventList.Any(it => it.Removed))
            {
                ventListSub = sub;
                ventListTime = Timing.TotalTime;
                ventList.Clear();
                foreach (Item item in sub.GetItems(alsoFromConnectedSubs: false))
                {
                    if (!item.Removed && GetVent(item) != null) { ventList.Add(item); }
                }
            }
            return ventList;
        }

        public static void ClearCache()
        {
            ventListSub = null;
            ventList.Clear();
        }

        public static bool IsInfested(ItemComponent vent) => GetValue(vent, "isinfested") is true;

        public static float GetProgress(ItemComponent vent) => GetValue(vent, "infestationprogress") is float f ? f : 0.0f;

        public static float GetDamageMultiplier(ItemComponent vent) => GetValue(vent, "infestationdamagemultiplier") is float f ? f : 0.01f;

        /// <summary>
        /// Wears the infestation down directly, at the same rate the vent's own repair tool handler does.
        /// Only used as a fallback when the tool's ray keeps missing the vent's collider.
        /// </summary>
        public static void ApplyDamage(ItemComponent vent, float fireDamage, float deltaTime)
        {
            if (!vent.SerializableProperties.TryGetValue("infestationprogress".ToIdentifier(), out SerializableProperty? property)) { return; }
            float progress = GetProgress(vent) - fireDamage * deltaTime * GetDamageMultiplier(vent);
            property.TrySetValue(vent, progress);
        }

        /// <summary>Clears the vent the way the DLC itself does (InfestableVentComponent.RemoveInfestation, which also tells clients).</summary>
        public static void RemoveInfestation(ItemComponent vent)
        {
            if (!IsInfested(vent)) { return; }
            vent.GetType().GetMethod("RemoveInfestation", BindingFlags.Instance | BindingFlags.Public)?.Invoke(vent, null);
        }

        private static object? GetValue(ItemComponent vent, string propertyName)
            => vent.SerializableProperties.TryGetValue(propertyName.ToIdentifier(), out SerializableProperty? property) ? property.GetValue(vent) : null;
    }

    /// <summary>
    /// Wall grime and decals. Grime lives in each room's background sections; decals (blood, oil, vomit...) are kept
    /// in a private list on the hull, which we read through reflection, falling back to the public decal count.
    /// </summary>
    internal static class GrimeHelper
    {
        private static readonly FieldInfo? decalsField = typeof(Hull).GetField("decals", BindingFlags.Instance | BindingFlags.NonPublic);

        public static IReadOnlyList<Decal> GetDecals(Hull hull)
            => decalsField?.GetValue(hull) as IReadOnlyList<Decal> ?? Array.Empty<Decal>();

        /// <summary>Is the section grimy (and not painted)? Painted sections are left alone so the janitor doesn't scrub off the crew's paint jobs.</summary>
        public static bool IsGrimy(BackgroundSection section, float threshold)
            => section.ColorStrength > threshold && section.Color == section.DirtColor;

        /// <summary>
        /// Decals fainter than this still count as dirt to the game (until it removes them at 0.001), so they're scrubbed until gone.
        /// </summary>
        public const float DecalCleanAlpha = 0.002f;

        /// <summary>
        /// Splatter the sprayer can actually clean: still there, and covering at least one wall section. (Cleaning works on the
        /// sections a decal covers. A decal that covers none, say one stuck on a room's edge, can't be scrubbed by anyone.)
        /// </summary>
        public static List<Decal> GetCleanableDecals(Hull hull)
        {
            var cleanable = new List<Decal>();
            if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0) { return cleanable; }
            foreach (Decal decal in GetDecals(hull))
            {
                if (IsCleanable(decal, hull)) { cleanable.Add(decal); }
            }
            return cleanable;
        }

        /// <summary>How many of the room's splatter marks can be cleaned (<see cref="GetCleanableDecals"/>, without making a list).</summary>
        public static int CountCleanableDecals(Hull hull)
        {
            if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0) { return 0; }
            int count = 0;
            foreach (Decal decal in GetDecals(hull))
            {
                if (IsCleanable(decal, hull)) { count++; }
            }
            return count;
        }

        public static bool HasCleanableDecals(Hull hull) => CountCleanableDecals(hull) > 0;

        private static bool IsCleanable(Decal decal, Hull hull) => decal.BaseAlpha > DecalCleanAlpha && CoversAnySection(decal, hull);

        /// <summary>The wall sections a decal covers (Decal.affectedSections, worked out once when the decal is made).</summary>
        private static readonly FieldInfo? affectedSectionsField =
            typeof(Decal).GetField("affectedSections", BindingFlags.Instance | BindingFlags.NonPublic) is FieldInfo sectionsField &&
            typeof(IEnumerable<BackgroundSection>).IsAssignableFrom(sectionsField.FieldType) ? sectionsField : null;

        /// <summary>
        /// Does the decal cover at least one of the room's wall sections? Reads the decal's own set of covered sections; checking
        /// every section of the room against it (the fallback, if the game's field is ever renamed) costs a couple of thousand
        /// lookups per decal.
        /// </summary>
        private static bool CoversAnySection(Decal decal, Hull hull)
        {
            if (affectedSectionsField != null)
            {
                return affectedSectionsField.GetValue(decal) is ICollection<BackgroundSection> { Count: > 0 };
            }
            return hull.BackgroundSections.Any(decal.AffectsSection);
        }

        /// <summary>
        /// The room's wall sections covered by splatter stronger than <paramref name="minAlpha"/>, as one set, so checking a section
        /// is one lookup rather than one per splatter mark. The default is the splatter that can still be cleaned (<see cref="GetCleanableDecals"/>).
        /// </summary>
        public static HashSet<BackgroundSection> GetSplatteredSections(Hull hull, float minAlpha = DecalCleanAlpha)
        {
            var splattered = new HashSet<BackgroundSection>();
            if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0) { return splattered; }
            foreach (Decal decal in GetDecals(hull))
            {
                if (decal.BaseAlpha <= minAlpha) { continue; }
                if (affectedSectionsField == null)
                {
                    //the game's field is gone: check every section of the room
                    foreach (BackgroundSection section in hull.BackgroundSections)
                    {
                        if (decal.AffectsSection(section)) { splattered.Add(section); }
                    }
                }
                else if (affectedSectionsField.GetValue(decal) is IEnumerable<BackgroundSection> sections)
                {
                    splattered.UnionWith(sections);
                }
            }
            return splattered;
        }

        /// <summary>
        /// The wall sections within <paramref name="range"/> of a point, in its room and the rooms joined to it by open gaps
        /// (so the spray reaches through an open doorway, but never through a wall).
        /// </summary>
        public static IEnumerable<(Hull Hull, BackgroundSection Section)> GetSectionsAround(Vector2 worldPos, Hull? hull, float range)
        {
            if (hull == null) { yield break; }
            float rangeSqr = range * range;
            foreach (Hull h in hull.GetConnectedHulls(includingThis: true, searchDepth: 1, ignoreClosedGaps: true))
            {
                if (h.BackgroundSections == null || h.BackgroundSections.Count == 0 || !h.SupportsPaintedColors) { continue; }
                //the bounding box of the circle, in the hull-relative coordinates the section grid uses (y up, top edge = 0)
                Rectangle worldRect = h.WorldRect;
                int left = (int)(worldPos.X - range) - worldRect.X;
                int top = (int)(worldPos.Y + range) - worldRect.Y;
                int size = (int)(range * 2);
                foreach (BackgroundSection section in h.GetBackgroundSectionsViaContaining(new Rectangle(left, top - size, size, size)))
                {
                    if (Vector2.DistanceSquared(GetSectionCenterWorldPos(h, section), worldPos) <= rangeSqr)
                    {
                        yield return (h, section);
                    }
                }
            }
        }

        /// <summary>
        /// Grime the janitor cleans (dirt-colored, not paint), or a section covered by splatter that can still be cleaned
        /// (<paramref name="splattered"/>: <see cref="GetSplatteredSections"/>).
        /// </summary>
        public static bool NeedsCleaning(BackgroundSection section, HashSet<BackgroundSection> splattered, float minGrime)
            => IsGrimy(section, minGrime) || splattered.Contains(section);

        /// <summary>
        /// Cleans every dirty wall section within range of a point, at <paramref name="strengthPerSecond"/> (0.7 = a fully grimy
        /// section in a second), along with any splatter on them. Paint is left alone unless there's splatter on it.
        /// Only does anything on the server or in single player; the game syncs the walls to everyone else.
        /// </summary>
        /// <returns>How many sections in range still need cleaning.</returns>
        public static int CleanAround(Vector2 worldPos, Hull? hull, float range, float strengthPerSecond, float deltaTime, float minGrime)
        {
            if (hull == null) { return 0; }
            using var timing = JanitorPerf.Measure(JanitorPerf.Part.WallStep);
            bool hasAuthority = JanitorUtils.HasAuthority;
            float cleanVal = -strengthPerSecond * deltaTime;
            //per room: the splatter that still counts as dirt, and any splatter at all (the game's own cleaning fades that too)
            var splatterByHull = new Dictionary<Hull, (HashSet<BackgroundSection> Cleanable, HashSet<BackgroundSection> All)>();
            var quietChanges = new Dictionary<Hull, HashSet<int>>();
            int remaining = 0, quietCount = 0, gameWayCount = 0;
            foreach (var (h, section) in GetSectionsAround(worldPos, hull, range))
            {
                if (!splatterByHull.TryGetValue(h, out var splatter))
                {
                    splatterByHull[h] = splatter = (GetSplatteredSections(h), GetSplatteredSections(h, DecalRemoveAlpha));
                }
                bool hasSplatter = splatter.Cleanable.Contains(section);
                //grime and splatter, but not paint
                if (!hasSplatter && !IsGrimy(section, 0.0f)) { continue; }
                if (hasAuthority)
                {
                    if (!splatter.All.Contains(section) && TryChangeGrimeQuietly(h, section, cleanVal, quietChanges))
                    {
                        quietCount++;
                    }
                    else
                    {
                        //the game's own cleaning, which also fades the splatter on the section
                        h.CleanSection(section, cleanVal, updateRequired: true);
                        gameWayCount++;
                    }
                }
                if (NeedsCleaning(section, splatter.Cleanable, minGrime)) { remaining++; }
            }
            foreach (var (h, sectors) in quietChanges) { FinishQuietChanges(h, sectors); }
            if (JanitorPerf.Active) { JanitorPerf.CountWallStep(quietCount, gameWayCount); }
            return remaining;
        }

        /*
         * The game's way of changing a wall section (Hull.IncreaseSectionColorOrStrength, which Hull.CleanSection uses) works out
         * the whole room's average dirt and painted color again after every section, going through all of the room's sections
         * (a couple of thousand) each time: cleaning 2000 sections of a dirty room meant some 5 million section reads per step.
         * So grime is changed with Hull.SetSectionColorOrStrength (the same change, without that bookkeeping), and the bookkeeping
         * is done once per room afterwards: the room's averages, and on a server queuing the changed parts of the wall (sectors
         * of Hull.BackgroundSectionsPerNetworkEvent sections) to be sent to the players, as the game itself does.
         * If the game's private members used for that are gone, the game's own way is used.
         */
        private static readonly MethodInfo? refreshAveragesMethod =
            typeof(Hull).GetMethod("RefreshAveragePaintedColorAndDirtiness", BindingFlags.Instance | BindingFlags.NonPublic, binder: null, types: Type.EmptyTypes, modifiers: null);
        private static readonly FieldInfo? pendingSectorUpdatesField =
            typeof(Hull).GetField("pendingSectorUpdates", BindingFlags.Instance | BindingFlags.NonPublic) is FieldInfo sectorsField &&
            sectorsField.FieldType == typeof(HashSet<int>) ? sectorsField : null;
        private static readonly FieldInfo? networkUpdatePendingField =
            typeof(Hull).GetField("networkUpdatePending", BindingFlags.Instance | BindingFlags.NonPublic) is FieldInfo pendingField &&
            pendingField.FieldType == typeof(bool) ? pendingField : null;
        private static bool quietChangesFailed;

        /// <summary>Are walls cleaned with one room recount per step (see the comment above)? Shown by janitorperf.</summary>
        internal static bool QuietChangesAvailable => !quietChangesFailed && refreshAveragesMethod != null && pendingSectorUpdatesField != null;

        /// <summary>Works out the room's average dirt and painted color again, as the game does after changing a section. False if it can't.</summary>
        internal static bool RefreshRoomAverages(Hull hull)
        {
            if (refreshAveragesMethod == null) { return false; }
            refreshAveragesMethod.Invoke(hull, null);
            return true;
        }

        /// <summary>
        /// Changes a wall section's grime by <paramref name="strength"/>, leaving the room's bookkeeping to <see cref="FinishQuietChanges"/>
        /// (once per room in <paramref name="changes"/>). Returns false without changing anything if that isn't possible.
        /// </summary>
        private static bool TryChangeGrimeQuietly(Hull hull, BackgroundSection section, float strength, Dictionary<Hull, HashSet<int>> changes)
        {
            if (quietChangesFailed || refreshAveragesMethod == null || pendingSectorUpdatesField == null) { return false; }
            if (!changes.TryGetValue(hull, out var sectors)) { changes[hull] = sectors = new HashSet<int>(); }
            hull.SetSectionColorOrStrength(section, color: null, strength);
            sectors.Add(section.Index / Hull.BackgroundSectionsPerNetworkEvent);
            return true;
        }

        /// <summary>What the game does after changing a section, done once for all of a room's changes (see the comment above).</summary>
        private static void FinishQuietChanges(Hull hull, HashSet<int> sectors)
        {
            try
            {
                refreshAveragesMethod!.Invoke(hull, null);
                if (GameMain.NetworkMember != null)
                {
                    if (pendingSectorUpdatesField!.GetValue(hull) is not HashSet<int> pending)
                    {
                        throw new InvalidOperationException("The room's list of wall updates to send is missing.");
                    }
                    pending.UnionWith(sectors);
                    networkUpdatePendingField?.SetValue(hull, true);
                }
            }
            catch (Exception e)
            {
                //use the game's own way from now on (its next change works out the room's averages again)
                quietChangesFailed = true;
                JanitorSafety.LogOnce("[Outpost Janitor] Couldn't update a room's walls in one go; cleaning them section by section from now on.", e);
            }
        }

        /// <summary>How many sections within range of a point still need cleaning (without cleaning anything).</summary>
        public static int CountDirtyAround(Vector2 worldPos, Hull? hull, float range, float minGrime)
        {
            if (hull == null) { return 0; }
            var splatterByHull = new Dictionary<Hull, HashSet<BackgroundSection>>();
            int count = 0;
            foreach (var (h, section) in GetSectionsAround(worldPos, hull, range))
            {
                if (!splatterByHull.TryGetValue(h, out var splattered)) { splatterByHull[h] = splattered = GetSplatteredSections(h); }
                if (NeedsCleaning(section, splattered, minGrime)) { count++; }
            }
            return count;
        }

        /// <summary>Like <see cref="GetDirtiness"/>, but only counting splatter the janitor can do something about.</summary>
        public static float GetCleanableDirtiness(Hull hull)
            => hull.AverageDirtiness + (float)CountCleanableDecals(hull) / (Hull.MaxDecalsPerHull * 2);

        /// <summary>The same measure Home &amp; Harbor uses when deciding whether a room's vents get infested.</summary>
        public static float GetDirtiness(Hull hull)
            => hull.AverageDirtiness + (float)hull.DecalCount / (Hull.MaxDecalsPerHull * 2);

        public static Vector2 GetSectionCenterWorldPos(Hull hull, BackgroundSection section)
            => hull.GetBackgroundSectionWorldPos(section) + new Vector2(section.Rect.Width / 2.0f, -section.Rect.Height / 2.0f);

        /// <summary>The game removes decals faded below this (Hull.DecalAlphaRemoveThreshold).</summary>
        private const float DecalRemoveAlpha = 0.001f;
        private static readonly FieldInfo? decalUpdatePendingField =
            typeof(Hull).GetField("decalUpdatePending", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>A room's walls at one moment: each section's grime (-1 for a painted section) and the splatter on them.</summary>
        public sealed class WallSnapshot
        {
            public readonly float[] Grime;
            public readonly HashSet<Decal> Decals;

            public WallSnapshot(Hull hull)
            {
                var sections = hull.BackgroundSections;
                Grime = new float[sections?.Count ?? 0];
                for (int i = 0; i < Grime.Length; i++)
                {
                    BackgroundSection section = sections![i];
                    Grime[i] =
                        section.Color == section.DirtColor ? section.ColorStrength :
                        section.ColorStrength <= 0.0f ? 0.0f :
                        -1.0f;
                }
                Decals = new HashSet<Decal>(GetDecals(hull));
            }
        }

        /// <summary>
        /// Takes away <paramref name="fraction"/> of the dirt a room got since <paramref name="before"/>: that share of the grime
        /// added to each wall section, and that share of the new splatter (rounded at random). Dirt that was already there is
        /// left alone, and so is paint. Cleaned splatter is taken off the room straight away rather than at its next update, so
        /// it no longer counts towards the room's dirt for the DLC's infestation roll. Only does anything on the server or in
        /// single player; the game syncs the walls to everyone else.
        /// </summary>
        /// <returns>Was anything cleaned?</returns>
        public static bool ReduceNewDirt(Hull hull, WallSnapshot before, float fraction)
        {
            if (!JanitorUtils.HasAuthority || fraction <= 0.0f) { return false; }
            if (hull.BackgroundSections == null || hull.BackgroundSections.Count == 0 || !hull.SupportsPaintedColors) { return false; }
            fraction = Math.Min(fraction, 1.0f);

            bool cleanedAny = false;
            var sections = hull.BackgroundSections;
            //the room's bookkeeping is done once at the end (see TryChangeGrimeQuietly)
            var quietChanges = new Dictionary<Hull, HashSet<int>>();
            for (int i = 0; i < sections.Count && i < before.Grime.Length; i++)
            {
                BackgroundSection section = sections[i];
                //painted before, or since: not grime
                if (before.Grime[i] < 0.0f || section.Color != section.DirtColor) { continue; }
                float added = section.ColorStrength - before.Grime[i];
                if (added <= 0.0001f) { continue; }
                if (!TryChangeGrimeQuietly(hull, section, -added * fraction, quietChanges))
                {
                    hull.IncreaseSectionColorOrStrength(section, color: null, -added * fraction, requiresUpdate: true, isCleaning: true);
                }
                cleanedAny = true;
            }
            foreach (var (h, sectors) in quietChanges) { FinishQuietChanges(h, sectors); }

            var newDecals = GetDecals(hull).Where(d => !before.Decals.Contains(d) && d.BaseAlpha > DecalRemoveAlpha).ToList();
            float share = newDecals.Count * fraction;
            int toRemove = (int)share;
            if (Rand.Range(0.0f, 1.0f, Rand.RandSync.Unsynced) < share - toRemove) { toRemove++; }
            foreach (Decal decal in newDecals.OrderBy(_ => Rand.Int(int.MaxValue, Rand.RandSync.Unsynced)).Take(toRemove))
            {
                decal.Clean(-1000.0f);
                cleanedAny = true;
            }
            if (toRemove > 0) { RemoveFadedDecals(hull); }
            return cleanedAny;
        }

        /// <summary>Does what the room's own update would do a moment later: drops the splatter that has faded away (and, on a server, tells the clients).</summary>
        private static void RemoveFadedDecals(Hull hull)
        {
            if (decalsField?.GetValue(hull) is not List<Decal> list) { return; }
            int removed = list.RemoveAll(d => d.BaseAlpha <= DecalRemoveAlpha);
            if (removed > 0 && decalUpdatePendingField != null)
            {
                decalUpdatePendingField.SetValue(hull, true);
            }
        }

        /// <summary>The sections around (and including) the given one, like the sprayer's widest (3x3) spray setting.</summary>
        public static IEnumerable<BackgroundSection> GetSprayArea(Hull hull, BackgroundSection center)
        {
            int columns = hull.xBackgroundMax;
            int column = center.Index % columns;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = column + dx;
                    if (x < 0 || x >= columns) { continue; }
                    int index = center.Index + dx + dy * columns;
                    if (index < 0 || index >= hull.BackgroundSections.Count) { continue; }
                    yield return hull.BackgroundSections[index];
                }
            }
        }
    }

    /// <summary>
    /// The game's Sprayer component is internal, so it's accessed through its serializable properties and reflection.
    /// The liquid it sprays sits in the sprayer item's own ItemContainer.
    /// </summary>
    internal static class SprayerHelper
    {
        public const string ComponentName = "Sprayer";
        private static FieldInfo? liquidColorsField;

        /// <summary>An item's components never change, so the lookup (run on every item the janitor carries, every frame while scrubbing) is cached.</summary>
        private static readonly ConditionalWeakTable<Item, ItemComponent?> cache = new ConditionalWeakTable<Item, ItemComponent?>();

        public static ItemComponent? GetSprayer(Item item)
        {
            if (cache.TryGetValue(item, out ItemComponent? sprayer)) { return sprayer; }
            sprayer = item.Components.FirstOrDefault(c => c.GetType().Name == ComponentName);
            cache.AddOrUpdate(item, sprayer);
            return sprayer;
        }

        public static bool IsSprayer(Item item) => GetSprayer(item) != null;

        public static float GetRange(ItemComponent sprayer)
            => sprayer.SerializableProperties.TryGetValue("range".ToIdentifier(), out var p) && p.GetValue(sprayer) is float f ? f : 0.0f;

        public static float GetCleanStrength(ItemComponent sprayer)
            => sprayer.SerializableProperties.TryGetValue("cleanstrength".ToIdentifier(), out var p) && p.GetValue(sprayer) is float f ? f : 10.0f;

        public static ItemContainer? GetLiquidContainer(ItemComponent sprayer) => sprayer.Item.GetComponent<ItemContainer>();

        /// <summary>
        /// The liquids the janitor may load into this sprayer: the station's list, plus whatever the sprayer itself treats as a
        /// cleaner (its paint list gives cleaning solvents like ethanol a fully transparent color).
        /// </summary>
        public static ImmutableHashSet<Identifier> GetCleaningLiquids(ItemComponent sprayer, IEnumerable<Identifier> configured)
        {
            var liquids = new HashSet<Identifier>(configured);
            liquidColorsField ??= sprayer.GetType().GetField("LiquidColors", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (liquidColorsField?.GetValue(sprayer) is IReadOnlyDictionary<Identifier, Color> colors)
            {
                foreach (var (liquid, color) in colors)
                {
                    if (color.A == 0) { liquids.Add(liquid); }
                }
            }
            return liquids.ToImmutableHashSet();
        }

        /// <summary>Is the sprayer loaded with something that cleans rather than paints? (Cleaning liquids have no paint color.)</summary>
        public static bool HasCleaningLiquid(ItemComponent sprayer)
        {
            Item? liquid = GetLiquidContainer(sprayer)?.Inventory.AllItems.FirstOrDefault();
            if (liquid == null || liquid.Condition <= 0.0f) { return false; }
            liquidColorsField ??= sprayer.GetType().GetField("LiquidColors", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (liquidColorsField?.GetValue(sprayer) is not IReadOnlyDictionary<Identifier, Color> colors) { return true; }
            return !colors.TryGetValue(liquid.Prefab.Identifier, out Color color) || color.A == 0;
        }
    }

    /// <summary>
    /// Outpost pests (Home &amp; Harbor's scurrywags) and the pesticide cans used on them.
    /// The DLC spawns every creature tagged "outpostpest" from infested vents, so that tag is what counts as a pest
    /// (with the scurrywag species name as a fallback); the sprayer's own XML uses the same test.
    /// </summary>
    internal static class PestHelper
    {
        public static readonly Identifier PestTag = "outpostpest".ToIdentifier();
        public static readonly Identifier ScurrywagSpecies = "scurrywag".ToIdentifier();

        /// <summary>Strength of the burns applied per second by the fallback, as a percentage of the pest's max vitality.</summary>
        private const float FallbackDamagePerSecond = 120.0f;

        public static bool IsPest(Character c) => c.Params.HasTag(PestTag) || c.SpeciesName == ScurrywagSpecies;

        /// <summary>A pesticide can, full or empty.</summary>
        /// <summary>
        /// Would spraying this can right now give someone a dose of psychosis? (Only while that setting is on.) The janitor
        /// holds fire then; a scurrywag or vent that can't be sprayed is still dealt with by the jobs' fallbacks.
        /// </summary>
        public static bool WouldDosePeople(Item tool, Character user)
            => (JanitorPlugin.PesticidePsychosis?.Value ?? true) &&
               tool.GetComponent<PesticideMist>() is PesticideMist mist &&
               JanitorUtils.PeopleInSpray(tool, user, mist.Width).Any();

        public static bool IsPesticideSprayer(Item item, JanitorConfig config)
            => item.GetComponent<RepairTool>() != null &&
               config.PesticideSprayerIdentifiers.Any(id => item.Prefab.Identifier == id || item.HasTag(id));

        /// <summary>A can with some pesticide left (cans empty as they spray; an empty can has condition 0 and can't be used).</summary>
        public static bool HasPesticideLeft(Item item) => item.Condition > 0.0f;

        /// <summary>
        /// Burns the pest directly, at about the sprayer's own rate. Only used when the janitor has been spraying a pest
        /// in plain view for a while without hurting it, i.e. the sprayer's ray keeps missing a small, fast target.
        /// </summary>
        public static void ApplyFallbackDamage(Character pest, Character janitor, float deltaTime)
        {
            if (pest.Removed || pest.IsDead || pest.AnimController?.MainLimb is not Limb limb) { return; }
            float strength = FallbackDamagePerSecond * deltaTime * pest.MaxVitality / 100.0f;
            pest.CharacterHealth.ApplyAffliction(limb, AfflictionPrefab.Burn.Instantiate(strength, source: janitor));
        }

        /// <summary>Last resort for a pest that somehow shrugs off the fallback damage, so the janitor never sprays it forever.</summary>
        public static void KillOutright(Character pest, Character janitor)
        {
            if (pest.Removed || pest.IsDead) { return; }
            pest.Kill(CauseOfDeathType.Affliction, AfflictionPrefab.Burn.Instantiate(100.0f, source: janitor));
        }
    }

    /// <summary>
    /// Getting rid of empties: spent pesticide cans and empty cleaning-liquid bottles go in the nearest trash can, or into the
    /// nearest idle, empty deconstructor (which the janitor then starts, turning the can back into aluminium).
    /// </summary>
    internal static class DisposalHelper
    {
        /// <summary>Containers whose identifier or a tag contains one of these count as trash cans, whatever the mod calls them.</summary>
        private static readonly string[] TrashWords = { "trash", "garbage", "rubbish" };

        public static bool IsEmptyDisposable(Item item, JanitorConfig config)
            => item.Condition <= 0.0f && !item.Removed &&
               (PestHelper.IsPesticideSprayer(item, config) ||
                config.CleaningLiquidIdentifiers.Any(id => item.Prefab.Identifier == id || item.HasTag(id)));

        public static bool IsTrashCan(Item item, JanitorConfig config)
        {
            if (item.GetComponent<ItemContainer>() == null || item.GetComponent<Deconstructor>() != null) { return false; }
            if (config.TrashContainerIdentifiers.Any(id => item.Prefab.Identifier == id || item.HasTag(id))) { return true; }
            static bool HasTrashWord(string s) => TrashWords.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
            return HasTrashWord(item.Prefab.Identifier.Value) || item.GetTags().Any(t => HasTrashWord(t.Value));
        }

        /// <summary>The closest trash can or idle empty deconstructor in the janitor's outpost that will take the item.</summary>
        public static (ItemContainer Container, Deconstructor? Deconstructor)? FindDestination(Character janitor, Item empty, JanitorConfig config, Item? station)
        {
            bool allowDeconstructors = (JanitorPlugin.UseDeconstructors?.Value ?? true) && empty.Prefab.AllowDeconstruct;
            (ItemContainer, Deconstructor?)? best = null;
            float bestDistSqr = float.MaxValue;
            foreach (Item it in Item.ItemList)
            {
                if (it.Removed || it == station || it.ParentInventory != null || it.Submarine == null || it.Submarine != janitor.Submarine) { continue; }
                if (it.NonInteractable || !it.IsInteractable(janitor)) { continue; }

                ItemContainer? target = null;
                Deconstructor? deconstructor = null;
                if (IsTrashCan(it, config))
                {
                    target = it.GetComponent<ItemContainer>();
                }
                else if (allowDeconstructors && it.GetComponent<Deconstructor>() is Deconstructor d && !d.IsActive &&
                         d.InputContainer?.Inventory is Inventory input && input.IsEmpty())
                {
                    //only an empty one, so starting it can't take apart anything the crew put in there
                    target = d.InputContainer;
                    deconstructor = d;
                }
                if (target?.Inventory == null || !target.CanBeContained(empty) || !target.Inventory.CanBePut(empty)) { continue; }

                float distSqr = Vector2.DistanceSquared(janitor.WorldPosition, it.WorldPosition);
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    best = (target, deconstructor);
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Keeps a bug in the janitor's AI from taking the game down: the failing task is dropped (the janitor moves on to
    /// something else) and the error is logged to the console, at most every few seconds.
    /// </summary>
    internal static class JanitorSafety
    {
        private static double lastReportTime = double.MinValue;

        public static void Run(AIObjective objective, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                if (Timing.TotalTime - lastReportTime > 10.0)
                {
                    lastReportTime = Timing.TotalTime;
                    JanitorServices.Console.ThrowError($"[Outpost Janitor] {objective.character?.Name}: \"{objective.DebugTag}\" failed and was dropped.", e);
                }
                if (objective is not AIObjectiveJanitor) { objective.Abandon = true; }
            }
        }

        /// <summary>Logs an error to the console, at most every few seconds (for code that runs every frame).</summary>
        public static void LogOnce(string message, Exception e)
        {
            if (Timing.TotalTime - lastReportTime > 10.0)
            {
                lastReportTime = Timing.TotalTime;
                JanitorServices.Console.ThrowError(message, e);
            }
        }
    }

    internal static class JanitorUtils
    {
        /// <summary>Can this game instance change the world (single player or the server)? Clients just see the results.</summary>
        public static bool HasAuthority => GameMain.NetworkMember == null || GameMain.NetworkMember.IsServer;

        /// <summary>Converts a world position to the character's cursor coordinates (relative to the submarine the character is in).</summary>
        public static Vector2 ToCursorPosition(Character character, Vector2 worldPosition)
            => worldPosition - (character.Submarine?.Position ?? Vector2.Zero);

        public static void Speak(Character character, string tag, string fallback, float minInterval = 90.0f)
        {
            if (JanitorPlugin.JanitorChatter is { Value: false }) { return; }
            if (!HasAuthority) { return; }
            character.Speak(TextManager.Get(tag).Fallback(fallback).Value, delay: Rand.Range(0.5f, 1.5f),
                identifier: tag.ToIdentifier(), minDurationBetweenSimilar: minInterval);
        }

        /// <summary>
        /// People (living humans other than the user) in the path of a spray tool right now: any part of them within
        /// <paramref name="width"/> pixels of the line from the nozzle, along the tool's direction, as far as it reaches,
        /// with no wall or closed door in between. The path is worked out the same way the game aims a repair tool.
        /// </summary>
        public static IEnumerable<Character> PeopleInSpray(Item tool, Character user, float width)
        {
            if (tool.GetComponent<RepairTool>() is not RepairTool spray || tool.body == null) { yield break; }
            Vector2 start = tool.WorldPosition + spray.TransformedBarrelPos;
            float angle = tool.body.Rotation + MathHelper.ToRadians(spray.BarrelRotation);
            Vector2 end = start + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * spray.Range * tool.body.Dir;
            float reachSqr = (spray.Range + 150.0f) * (spray.Range + 150.0f);
            float widthSqr = width * width;
            foreach (Character person in Character.CharacterList)
            {
                if (person == user || person.Removed || person.IsDead || !person.IsHuman || !person.Enabled) { continue; }
                if (person.Submarine != tool.Submarine) { continue; }
                if (Vector2.DistanceSquared(person.WorldPosition, start) > reachSqr) { continue; }
                if (!person.AnimController.Limbs.Any(l => !l.IsSevered && DistanceToSegmentSquared(l.WorldPosition, start, end) < widthSqr)) { continue; }
                //the spray stops at walls (and closed doors)
                if (Submarine.PickBody(tool.SimPosition, person.SimPosition, collisionCategory: Physics.CollisionWall) != null) { continue; }
                yield return person;
            }
        }

        private static float DistanceToSegmentSquared(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSqr = ab.LengthSquared();
            if (lengthSqr < 0.0001f) { return Vector2.DistanceSquared(point, a); }
            float t = MathHelper.Clamp(Vector2.Dot(point - a, ab) / lengthSqr, 0.0f, 1.0f);
            return Vector2.DistanceSquared(point, a + ab * t);
        }

        public static bool AnyEnemiesIn(Character character, Hull? hull)
        {
            if (hull == null) { return false; }
            foreach (Character other in Character.CharacterList)
            {
                if (other == character || other.CurrentHull != hull) { continue; }
                if (!HumanAIController.IsActive(other) || other.IsDead) { continue; }
                if (!HumanAIController.IsFriendly(character, other)) { return true; }
            }
            return false;
        }

        /// <summary>How far either side of a door frame (and above or below it) still counts as standing in the doorway.</summary>
        public const float DoorwayMargin = 35.0f;
        /// <summary>The longest the janitor tries to step out of a doorway before getting on with the job anyway (something may be in the way).</summary>
        public const float MaxDoorwayStepTime = 2.0f;

        /// <summary>
        /// The door (in a wall, not a hatch) whose doorway this position is in, or null. A character standing here blocks the
        /// door, and the game may still count them as being in the room they came from.
        /// </summary>
        public static Gap? GetDoorway(Vector2 worldPos, float margin = DoorwayMargin)
        {
            foreach (Gap gap in Gap.GapList)
            {
                if (gap.Removed || gap.ConnectedDoor == null || !gap.IsHorizontal) { continue; }
                Rectangle r = gap.WorldRect;
                //world rects have their Y at the top edge and extend downwards
                var zone = new Rectangle(r.X - (int)margin, r.Y + (int)margin, r.Width + (int)(margin * 2), r.Height + (int)(margin * 2));
                if (Submarine.RectContains(zone, worldPos, inclusive: true)) { return gap; }
            }
            return null;
        }

        public static bool IsInDoorway(Character character) => GetDoorway(character.WorldPosition) != null;

        /// <summary>
        /// Is the character in this room? Also true when they're inside the room's walls but the game still has them in the
        /// room next door (which happens right after walking through a doorway).
        /// </summary>
        public static bool IsInHull(Character character, Hull? hull)
            => hull != null && (character.CurrentHull == hull || Submarine.RectContains(hull.WorldRect, character.WorldPosition, inclusive: true));

        /// <summary>
        /// If the character is standing in a doorway, walks them out of it on the side facing <paramref name="towardWorldPos"/>
        /// and returns true; returns false once they're clear of it.
        /// </summary>
        public static bool StepOutOfDoorway(Character character, Vector2 towardWorldPos, float deltaTime)
        {
            if (character.AIController?.SteeringManager is not SteeringManager steering) { return false; }
            if (character.IsClimbing || character.AnimController.InWater) { return false; }
            Gap? door = GetDoorway(character.WorldPosition);
            if (door == null) { return false; }
            float dir = Math.Sign(towardWorldPos.X - door.WorldPosition.X);
            if (dir == 0.0f) { dir = Math.Sign(character.WorldPosition.X - door.WorldPosition.X); }
            if (dir == 0.0f) { dir = character.AnimController.Dir; }
            steering.SteeringManual(deltaTime, new Vector2(dir, 0.0f));
            return true;
        }

        /// <summary>
        /// Removes a body the same way the game does when it despawns a corpse: a human's belongings go into a duffel bag
        /// (or the species' own despawn container, if it has one), and the body is removed through the entity spawner
        /// so the removal is synced in multiplayer.
        /// </summary>
        public static void DisposeOfBody(Character corpse)
        {
            if (!HasAuthority || corpse.Removed || Entity.Spawner == null) { return; }

            Identifier containerId = corpse.IsHuman ? Tags.DespawnContainer : corpse.Params.DespawnContainer;
            bool hasBelongings = corpse.Inventory != null && corpse.Inventory.AllItems.Any();
            ItemPrefab? containerPrefab = null;
            if (hasBelongings && !containerId.IsEmpty)
            {
                containerPrefab =
                    MapEntityPrefab.FindByIdentifier(containerId) as ItemPrefab ??
                    ItemPrefab.Prefabs.Find(p => p?.Tags != null && p.Tags.Contains(containerId)) ??
                    MapEntityPrefab.FindByIdentifier("metalcrate".ToIdentifier()) as ItemPrefab;
            }

            if (containerPrefab == null)
            {
                Entity.Spawner.AddEntityToRemoveQueue(corpse);
                return;
            }

            Entity.Spawner.AddItemToSpawnQueue(containerPrefab, corpse.WorldPosition, onSpawned: container =>
            {
                if (corpse.Removed) { return; }
                container.UpdateTransform();
                container.AddTag("name:" + corpse.Name);
                var itemContainer = container.GetComponent<ItemContainer>();
                if (corpse.Inventory != null)
                {
                    foreach (Item belonging in corpse.Inventory.AllItemsMod)
                    {
                        if (itemContainer == null || !itemContainer.Inventory.TryPutItem(belonging, user: null, createNetworkEvent: true))
                        {
                            belonging.Drop(dropper: corpse, createNetworkEvent: true);
                        }
                    }
                }
                Entity.Spawner.AddEntityToRemoveQueue(corpse);
            });
        }
    }
}
