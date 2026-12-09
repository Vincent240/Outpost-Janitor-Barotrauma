# Outpost Janitor: notes for Claude

A Barotrauma **code mod** (C# plugin + content XML) for the **Home & Harbor** DLC. It adds a Janitor's Station
workstation: the dweller assigned to it becomes the outpost's janitor and kills scurrywags, clears infested vents,
disposes of corpses, scrubs grime off walls and tidies items. The station also makes pesticide cans each work shift,
cleans the outpost while the player is away, and has a small chance per shift to raise happiness.

The user plays and **hosts multiplayer** (campaign on their own server), publishes the mod on the Steam Workshop, and
tests in game themselves. Nothing has been tested in game by Claude; treat behaviour claims accordingly.

## Layout

- `OutpostJanitor/`: the mod folder (what goes into `LocalMods` / the Workshop). Keep anything that isn't part of the
  mod out of it.
  - `filelist.xml`: content package (modversion), depends on Home & Harbor. Keep `steamworkshopid="3852501511"`:
    it ties the mod to its Workshop item, so updates publish to the same page.
  - `PluginInfo.xml`: client and server plugin assemblies (`bin/Client`, `bin/Server`, tracked in git because the mod
    ships them; rebuild before committing source changes).
  - `Content/Items/JanitorStation.xml`: the station (DLC `WorkstationComponent` + `JanitorStation` component + 3x2
    `ItemContainer` locker + `DeviceCatalogEntry`, cost 50 mk). Most tuning is attributes on `<JanitorStation>`.
  - `Content/Items/PesticideItems.xml`: the pesticide can (RepairTool that only hurts pests, `PesticideMist`
    component for the optional psychosis, fabricator recipes incl. refill).
  - `Content/Orders/JanitorOrders.xml`: hidden `janitorduties` order the workstation gives its dweller.
  - `Content/Texts/English/JanitorEnglish.xml`: all player-facing text.
  - `README.md`: player/modder documentation **and the changelog** (section "Changes").
  - `Source/`: `Client`/`Server` csproj (same shared code, `SERVER`/`CLIENT` defines), `OutpostJanitor.props` (version).
- `tools/`: `build.sh`, sprite/preview generator scripts (Python + Pillow), `build-env/` (building without a game install).

### Source/Shared

- `JanitorPlugin.cs`: entry point. Settings (`ISettingsService` BooleanSettings, server-authoritative), hooks
  (RoundStarted, RoundEnded, CampaignOnEnterOutpost, OnPreUpdate), console commands `janitorstatus` (relayed to the
  server), `janitorcatalog`, `janitorcleanliness`.
- `JanitorStation.cs`: the station component: kits, shift production (saved `LastWorkShift`, `WasManned`,
  `ProductionBank`), Resources-tab category, `WorkstationHelper` (reflection on the DLC workstation).
- `OutpostUpkeep.cs`: work done while away, settled on arrival (cleaning + happiness).
- `DlcBridge.cs`: reflection into the DLC's economy (outpost data, resources, temporary effects, resource history,
  resource prefabs, `ResourceUIIdentifier`).
- `DeviceCatalogInjector.cs`: adds the station to the DLC's device catalog at runtime (catalog isn't overridden).
- `CleanlinessReport.cs`: `janitorcleanliness`, a read-only copy of the DLC's infestation check.
- `JanitorUtils.cs`: helpers: claims, `VentHelper`, `GrimeHelper`, `SprayerHelper`, `PestHelper`, `DisposalHelper`,
  `JanitorSafety`, `JanitorUtils` (authority, doorways, spray path, ...).
- `PesticideMist.cs`: psychosis for people in the spray's path.
- `AI/`: `AIObjectiveJanitor` (the order's objective; re-sorts duties by priority: pests > vents > corpses > walls >
  items > loiter) and one objective per duty.

## Build

```
tools/build.sh "<Barotrauma install or reference-assembly folder>"
```

Builds both DLLs into `OutpostJanitor/bin`. No game install in a cloud session: see `tools/build-env/README.md`
(game source is public at github.com/FakeFishGames/Barotrauma, including `DLC/Home & Harbor`). Always build **both**
client and server; check there are no new warnings.

## Releasing (the user's routine)

- Bump the version in **both** `OutpostJanitor/filelist.xml` (`modversion`) and `OutpostJanitor/Source/OutpostJanitor.props`
  (`<Version>`), rebuild, and add an entry at the top of "Changes" in `OutpostJanitor/README.md`.
- Bug fixes: patch version; features: minor version. Don't renumber a version the user may already have published.
- The user wants Workshop change notes in **Steam BBCode** (`[h2]`, `[b]`, `[list][*]`), short.
- Deliverable for the user is usually a zip of the `OutpostJanitor/` folder (without `obj/`).

## Facts learned the hard way

Game / plugin API
- Units: 100 px = 1 m. World rects have Y at the **top** edge and extend downwards (`Submarine.RectContains`).
- Hooks from different plugins run in **no fixed order** (`PluginData` builds an `ImmutableHashSet`). Never rely on
  running before/after the DLC's hook; `OutpostUpkeep` cleans in two hooks for that reason.
- `Prefab.Identifier` is a **field**, not a property (reflection with `GetProperty` silently finds nothing).
- In multiplayer the AI runs on the server only; world changes need `JanitorUtils.HasAuthority`. Clients wait for the
  latest campaign save before a round starts, so a roll seeded from (campaign seed, item ID, shift) matches everywhere.
- Status effects: `UseTarget` conditionals are checked per target, but `NearbyCharacters` conditionals pass if *any*
  target matches, so use `targets=` to filter. `TargetSelf` conditionals only work for attacks.
- Bots run only when their objective's priority is >= 50; AI inputs are cleared every update.
- Right after walking through a door, `Character.CurrentHull` can still be the previous room; door waypoints sit in
  the doorway. Use `JanitorUtils.IsInHull` / `StepOutOfDoorway`, and latch "arrived" instead of re-checking each frame.
- Decal `WorldPosition` is above the decal; use the sections it affects. Cleaned decals are only dropped from a hull at
  its next update (`GrimeHelper.CleanWholeHull` drops them immediately).
- A bot's sprayer doesn't clean (sprayer cleaning follows the local player's cursor), so the mod applies the cleaning.

Home & Harbor (DLC source: `DLC/Home & Harbor/SharedSource` in the game repo)
- The DLC assembly is **not referenced**; everything goes through serializable properties or reflection (`DlcBridge`,
  `WorkstationHelper`, `VentHelper`), each failing quietly.
- On arriving at a player outpost: `OutpostBuilder.DirtyHulls` (CampaignOnEnterOutpost; pets/flooding grime, oil
  splatter on machines) then `InfestVents` (RoundStarted). Dirt = AverageDirtiness + DecalCount / (MaxDecalsPerHull*2);
  limit 0.5 furnished / 0.2 empty room; chance = shifts/5 x dirt, halved when furnished; max vents = modules / 2.
  Infested vents only release pests after their progress grows, so an infestation removed at round start spawned nothing.
- Happiness is a `VariableResource` computed from the outpost's state; it can only be changed by temporary effects
  (value + duration in world steps), which tick in the DLC's ProgressWorld hook.
- A workstation appears in the Resources tab under a resource via `ResourceGeneratorBaseComponent.ResourceUIIdentifier`.
- Catalog (device catalog) categories are flat; the station is injected next to the DLC's workstations.
- Debug: `infestvent` (DLC console command) forces an infestation.

## Open questions / unverified

- The identifier of the "Basic supplies" resource isn't in the public source (content XML isn't public). The station
  resolves `ResourceCategory="basicsupplies"` by identifier or display name; `janitorstatus` lists all resources if it
  doesn't match.
- Happiness bonus duration (10 shifts) was Claude's choice; the user only specified 5% / +2.
- Pesticide can uses the `extinguisher` particle (tinted green); not checked in game.
- The 1.5.0 features (cleaning while away, happiness, Resources tab) and the 1.4.1 doorway fix are untested in game.
