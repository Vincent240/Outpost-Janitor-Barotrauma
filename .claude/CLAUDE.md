# Outpost Janitor: notes for Claude

A Barotrauma **code mod** (C# plugin + content XML) for the **Home & Harbor** DLC. It adds a Janitor's Station
workstation: the dweller assigned to it becomes the outpost's janitor and kills scurrywags, clears infested vents,
disposes of corpses, scrubs grime off walls and tidies items. The janitor runs only after live pests (walks elsewhere, with
a visible 20% "Janitor on duty" speed buff). The station produces pesticide cans into Basic Supplies each work shift (DLC ResourceGenerator),
takes away half the dirt the outpost gets while the player is away, and can earn the outpost the "Squeaky Clean" happiness buff.

The user plays and **hosts multiplayer** (campaign on their own server), publishes the mod on the Steam Workshop, and
tests in game themselves. Claude can test the server side with `.tools/servertests/run.sh` (see "Server tests"); anything
players see (GUI, outlines, sprites) and MP syncing is only ever tested by the user.

## Layout

The git repository is the mod folder itself (`LocalMods/OutpostJanitor`); every mod in `LocalMods` gets its own repo
inside its own folder, never one repo for `LocalMods`. Development-only files go in dot-folders (`.git`, `.tools`,
`.claude`): the game skips names starting with a dot when it publishes to the Workshop (`Workshop.CopyDirectory`).
A server hosting the mod from `LocalMods` sends players the *whole* folder (`ModSender` -> `SaveUtil.CompressDirectory`,
dot-folders included), so keep them small.

- `filelist.xml`: content package (modversion), depends on Home & Harbor with `order="Above"` (mod above the DLC in
  the list = DLC loads first; the list loads bottom to top, and `Below` made the mod load first). Keep `steamworkshopid="3852501511"`:
  it ties the mod to its Workshop item, so updates publish to the same page.
- `PluginInfo.xml`: client and server plugin assemblies (`bin/Client`, `bin/Server`, tracked in git because the mod
  ships them; rebuild before committing source changes).
- `Content/Items/JanitorStation.xml`: the station (DLC `WorkstationComponent` with a DLC `ResourceGenerator` for production
  + `JanitorStation` component + 3x2 `ItemContainer` locker (top row dedicated: sprayer = main container, ethanol and can = `SubContainer`s; bottom row any supply) + item-level `CatalogItem` for the device catalog, cost 50 mk). Most tuning is attributes
  on `<JanitorStation>`.
- `Content/Afflictions/JanitorAfflictions.xml`: `janitoronduty` buff (1.2 speed multiplier), icon `JanitorOnDuty.png`
  (128x128, user-supplied), default buff colour (strength-based gradient). Strength = seconds left (max 120, -1/s);
  `MaintainOnDutyBuff` tops it up to max whenever it's faded by >1, so it stays at 99-100% and lingers 120 s off duty.
- `Content/Economy/JanitorResources.xml`: `janitorsqueakyclean` counter (DLC `OutpostResources` content type).
- `Content/Items/PesticideItems.xml`: the pesticide can (RepairTool that only hurts pests, `PesticideMist`
  component for the optional psychosis, fabricator recipes incl. refill).
- `Content/Items/LabelMaker.xml` + `LabelMaker.png` (drawn by `.tools/make_label_maker.py`): the label maker (`LabelMaker`
  component, fabricator plastic+copper, merchants 40 mk).
- `Content/Orders/JanitorOrders.xml`: hidden `janitorduties` order the workstation gives its dweller.
- `Content/Texts/English/JanitorEnglish.xml`: all player-facing text.
- `README.md`: player/modder documentation **and the changelog** (section "Changes").
- `Source/`: `Client`/`Server` csproj (same shared code, `SERVER`/`CLIENT` defines), `OutpostJanitor.props` (version).
- `.tools/`: `build.sh`, sprite/preview generator scripts (Python + Pillow), `build-env/` (building without a game install),
  `refdump/`, and a README for developers.
- `.claude/CLAUDE.md`: this file.

### Source/Shared

- `JanitorPlugin.cs`: entry point. Settings (`ISettingsService` BooleanSettings, server-authoritative), hooks
  (RoundStarted, RoundEnded, CampaignOnEnterOutpost, OnPreUpdate, OnPostUpdate), console commands (`RegisterCommands`, all registered
  on both sides): `janitortest` (`JanitorTest.cs`; runs locally and, as an MP client, also `SendConsoleCommand`s it to the
  server, which answers in chat), `janitorstatus` (`JanitorStatus.cs`: per `JanitorStation.Instances` station, the DLC's live assignees via `WorkstationHelper.GetAssignedCharacters`
  (reflection on the DLC property of that name), else dwellers on record by workstation id; off-duty reason = no station order
  (other order) / order but duties not handed out yet (the DLC adds the `janitorduties` objective only in `CrewAIOperate`, i.e.
  once the dweller is at the station) / dead / unconscious; relayed to the server), `janitorcleanliness
  [outpost|submarine]` (local), `janitorsqueakyclean [shifts]` (cheat; server sets the counter via the DLC's
  `ResourceManager.SetResource(id, amount, createNetworkEvent: true, ...)`, which syncs resources to clients),
  `janitoruninstall [confirm]` (`JanitorUninstall.cs`; server-authoritative, relayed, answers in chat).
- `JanitorPerf.cs`: `janitorperf [seconds|stop|rooms]` (relayed to the server, which replies into the client's console with
  `GameServer.SendConsoleMessage`, plus one chat line when done). A timed window framed by the pre/post-update hooks (one fixed
  60 Hz update each); `using var timing = JanitorPerf.Measure(Part)` scopes (free while inactive) in the hook, the janitor
  objective's Update, the jobs' Acts, the duties' `FindTargets` overrides and `CleanAround`; duty time sampled per update.
  `rooms` times `IncreaseSectionColorOrStrength(.., 0, requiresUpdate: false)` (the old way; changes nothing, sends nothing) against
  `SetSectionColorOrStrength(.., 0)` + one recount. The game's own work for the janitor (GoTo, path finding, vanilla Acts) isn't timed.
- `JanitorUninstall.cs`: `janitoruninstall [confirm]` gets a campaign ready for removing the mod (preview without
  "confirm"): unassigns dwellers from Janitor's Stations at every outpost (live stations by `WorkstationHelper.GetWorkstationId`,
  unloaded outposts by `GeneratorId` in their saved entity XML), drops non-mod contents of the mod's items and removes the items
  (`Entity.Spawner.AddItemToRemoveQueue`), takes off `janitoronduty`, and removes the Squeaky Clean resource + its happiness setter
  from every outpost. The DLC reflection for it is in `DlcBridge` (bottom).
- `JanitorTest.cs`: `janitortest`: DLL vs content version, station/buff content loaded, catalog listing (`DeviceCatalog`),
  live catalog positions, stations' Resources-tab listing, Squeaky Clean state and setter.
- `JanitorStation.cs`: the station component: kits, worked shifts (saved `LastWorkShift`, `WasManned`; `ProductionBank`
  only delivers cans banked by pre-1.6 versions), Resources-tab category, records the outpost's walls in `OnMapLoaded`,
  `WorkstationHelper` (reflection on the DLC workstation).
- `StationProduction.cs`: adds scrap (`ScrapPerShift`, up to `ScrapMaxStacks` = 2 full stacks as the DLC's `MaxItemCount`, setting `findscrap`, off by default) to the stations' DLC generators at run time
  (loaded stations every 2 s, saved generators of other outposts at round start and when the setting changes; clients too, for the UI),
  and keeps `workstation_goods` counting what they make (`DlcBridge.CountProducedItems`, see "Home & Harbor" below).
- `OutpostUpkeep.cs`: work done while away, settled on arrival (halving new dirt + vent re-roll, Squeaky Clean roll).
- `DlcBridge.cs`: reflection into the DLC's economy (outpost data, resource amounts, resource prefabs, the happiness
  setter injected for Squeaky Clean, `ResourceUIIdentifier`).
- `DeviceCatalog.cs`: read-only check/report of the station's device catalog entry (the DLC adds it from the item's `CatalogItem`).
- `CleanlinessReport.cs`: `janitorcleanliness`, a read-only copy of the DLC's infestation check (summary of outpost and
  submarine; `outpost`/`submarine` lists dirty rooms).
- `PathRescue.cs`: gets assigned janitors who are stuck on a ladder hatch going again, gives a dropped station order again, and completes the
  path map of those who fell through the docking port.
- `JanitorUtils.cs`: helpers: claims, `VentHelper`, `GrimeHelper`, `SprayerHelper`, `PestHelper`, `DisposalHelper`,
  `JanitorSafety`, `JanitorUtils` (authority, doorways, spray path, ...).
- `RoomExits.cs`: `IsTrap(room, character)`: could the janitor get from that room back to the one they're in, using only door
  switches in rooms they reach on the way (same rules as the game's `CanAccessDoor`)? Checked by every duty's target search and
  `StorageLabels.WhyUnusable`; cached 5 s. Pests in such rooms still count for `CanHandle`, or the game's combat AI goes in.
- `PesticideMist.cs`: psychosis for people in the spray's path.
- `StorageLabels.cs`: storage labels = container tags that items list in `PreferredContainer` primary/secondary (offered list,
  `IsStorage`, `IsMisplaced`, `Apply` via the `Tags` property, which always keeps prefab tags). Machines carry preferred
  tags too (oxygen generator = `oxygengenerator`, where *empty* tanks go; chargers, refilling shelves, loaders, H&H
  workstations like the fisher's `fishcontainer`), so `IsStorage` excludes anything `Powered`/Controller/Door/Planter/
  workstation (and trash cans), the janitor only sorts storage with a cabinet label (`IsSortable`: offered labels, med/toxcontainer,
  *cab/*cabinet/*compartment), and `IsMisplaced` ignores condition ranges. First in-game test of 1.7.0: the janitor
  emptied full oxygen tanks out of an oxygen generator into a supplies cabinet (fixed this way).
  Where an item goes (sorting and the janitor's tidying): `RateHome`/`FindHome` = labeled storage whose labels the item lists
  (primary > secondary; generic tags like "locker" never count, also in `IsMisplaced`) > storage with no labels at all
  (takes anything) > none; storage tagged `janitorunload` (the "To Sorting" label, user renamed it from Unload; offered first in the list, not an item preference)
  takes nothing and is emptied by the janitor. Each offered label has a short hand-written description (tooltip; user: the
  generated item lists were too long). `GetStorageIn(sub)` caches the sub's storage for 5 s (the label maker's outlines
  read it too). `PreferredTags` counts `ItemPrefab.Prefabs` (enumerates every item type) at most every 10 s, not per read;
  `RateHome` checks labels before room, `FindHome` takes a lazy `isUsable` (access checks only for a would-be winner).
  The game's own tidying (`HumanAIController.FindSuitableContainer`) scores containers with restrictions 10, primary 5,
  secondary 2, no preferences 1, fallbacklocker 0.5, times a distance factor, so a near wrong cabinet often won (user: "tidying
  ignores labels"); `AIObjectiveJanitorCleanupItems.JanitorCleanupItem` sets `PreferredContainer` from `FindHome` instead.
- `LabelMaker.cs`: item component (registered in `Init` like every plugin component), modelled on H&H's `LinkToolComponent`
  (`DLC/Home & Harbor/{Shared,Client,Server}Source/.../LinkToolComponent.cs` in the game repo; user asked for that
  behaviour): `GetEquippedItemHighlights` outlines the sub's storage, `Update` hit-tests the cursor (WorldRect with
  Y -= Height) and pulses the hovered one via `ExternalHighlight` + `HighlightColor`, `Use` (item has requireaimtouse +
  isshootable) opens the label list at the cursor; list + cursor hint are GUI components added from `AddToGUIUpdateList`
  (called every frame for equipped items with `DrawHudWhenEquipped`), not `GuiFrame`. No IDrawableComponent/DrawHUD:
  those need MonoGame's SpriteBatch, and the client csproj deliberately doesn't reference MonoGame (one DLL, all platforms).
  Server checks holder + same sub + 5 m (+150 slack). MP: `IClientSerializable` component event -> server
  validates, sets `Tags`, syncs with `IGameNetwork.CreateVanillaEntityEvent(item, Item.ChangePropertyEventData)`
  (`GameServer.CreateEntityEvent` itself is internal).
- `AI/`: `AIObjectiveJanitor` (the order's objective; re-sorts duties by priority: pests 70 > carrying body 60 > vents 50 >
  corpses 40 > carrying crate 35 > walls 30 > items 20 > sorting cabinets 15 > loiter 1) and one objective per duty.
  `AIObjectiveJanitorSortContainers` is a plain AIObjective state machine (not an AIObjectiveLoop: a loop drops the
  sub-objective as soon as its target stops being valid, i.e. right after the cabinet is emptied into the crate). Sources, in
  order: Unload storage with anything in it (crates on it emptied, not taken), labeled cabinets with >= 1 misplaced slot
  (user found "more than a quarter" too high). Loose crates elsewhere are not sorted (user: only To Sorting).

## Build

```
.tools/build.sh "<Barotrauma install or reference-assembly folder>"
```

Run from the mod folder; builds both DLLs into `bin/`. No game install in a cloud session: see `.tools/build-env/README.md`
(game source is public at github.com/FakeFishGames/Barotrauma, including `DLC/Home & Harbor`). Always build **both**
client and server; check there are no new warnings.

On the user's machine: `.tools/build.sh "P:/SteamLibrary/steamapps/common/Barotrauma"` with the .NET 11 SDK (11.0.101; it
targets net8.0 by restoring Microsoft.NETCore.App.Ref 8.0 from NuGet). Set `DOTNET_CLI_TELEMETRY_OPTOUT=1`. Since 1.15.38 the
game references System.Collections.Immutable/System.Reflection.Metadata 9.0 (newer than the net8.0 ref pack: CS1705), so
`OutpostJanitor.props` references the game's own copies (when present in GameDir). 1.6.1 is the first SDK build done here;
1.6.0's DLLs came from a throwaway Roslyn host (game's Roslyn 4.14 + runtime implementation assemblies) and referenced
`System.Private.CoreLib` instead of `System.Runtime`.

## Server tests

`.tools/servertests/run.sh [--only Name] [--repeat 4]` runs `JanitorTests.cs` on real, isolated dedicated servers (tool:
`ClaudeMonitor/.tools/testserver`, a sibling mod folder). It uses a copy of the user's save "TEST HARBOUR - Janitor"
(`JANITOR_TEST_SAVE` for another one). Build first. All 35 tests pass on 1.7.4 (2026-12-24); the whole suite takes about 8 minutes with `--jobs 6 --timeout 420`.

Added in 1.7.2: `LockerSlots`, `FindsScrap`, `FirstProductionKeepsCans` (`TripAway` calls the DLC's own leave/tick/arrive steps on the loaded
outpost; it doesn't unload it or go through a save). All 14 tests pass on 1.7.2 (2026-12-22).

Falling through the docking port (1.7.4, 2026-12-24; found by `ThreeJanitorsTwoShifts`, also in 1.7.3): a janitor climbing down the central shaft can
drop into `DockingPort_extension` (a submarine of its own, type OutpostModule) or on into the docked sub, and stood there for the rest of the round.
Two causes: (1) dwellers' `PathFinder`s are made before the extension's waypoints are linked to each other, so their map only had the hatch
waypoints added on docking; `PathRescue.CheckPathMap` completes it (the game's private `WaypointLinksChanged`, waypoint by waypoint from the
outpost's edge) once they're outside the station's sub. (2) `AIObjective.IsAllowed` is false for dwellers in a player sub, so every duty
and the loiter had priority 0; the loiter (the walk back to the station) now has `AllowInAnySub`, the duties don't. Tests:
`ReturnsFromDockingExtension`, `ReturnsFromDockedSub`. `RoomExits.IsTrap` still calls every outpost room a trap from in there
(harmless: they walk back first). Bodies that fall in there stay (see below).

Stacking cans (1.7.4, 2026-12-24): 8 per slot in storage, crates and belts, but 1 in a character's own slots, like welding fuel. A held
item is the first (emptiest) of its slot, so with a stack in the hand an empty can would block the full ones. The game only stacks
full with full and empty with empty. Tests: `CansStack` (with a real save and load), `TakesCanFromStack`.

Scrap over real rounds (`g.NextRound(shifts)`: end round, shifts pass, save, load that save; 2026-12-23, 1.7.2). Passing:
`ScrapOverRealRounds`, `NoScrapWhenOff`, `NoScrapWithoutJanitor`, `ScrapStopsAtTwoStacks`. Known and
left as it is (user, 2026-12-23: "Leave it"; no test for it): on leaving, the DLC (`ItemResource.SetResourceToMatchItems`) sets the count to
the whole items if that number changed during the round, dropping the fraction. So a round in which the crew takes or adds scrap loses the
half in progress; with one-shift rounds nothing is made (0 instead of 2 in 4 rounds). The DLC does it for every fractional product, so
the pesticide cans must have it too (not tested).

Several janitors (2026-12-23, 1.7.2; 3 stations = `maxPerOutpost`; dwellers are moved from other workstations, as nobody is free in the
test save). `ThreeJanitorsProduction` passes, and in `ThreeJanitorsTwoShifts` (20 game minutes, real round end; about 4.5 real minutes, needs
`--timeout 420`) the 2 shifts, scrap, same dwellers and back on duty next round are right. Three bugs these tests found, fixed in 1.7.3
(2026-12-24):
- *Claims ran out on the way* (2+ janitors): they were made in the jobs' `Act`, which doesn't run while walking, and last 10 s, so another
  janitor took the job and the first turned back, over and over (`ThreeJanitorsFarBody`: 16-24 takeovers, body still there after 400 s).
  Jobs now renew their claim in `Update` while `janitor.IsDoing(this)`, `Claim` never takes another janitor's live claim (returns false:
  the job waits to be dropped; don't Abandon, that puts the target on the ignore list), and loose items have claims too. A cabinet job
  ends if another janitor took over while they were kept from it (hiding from pests, say; `LeavesATakenOverCabinet`).
- *Frozen on a hatch* (also one janitor): the game's path following can't leave a waypoint straight above that's out of reach
  (`LeavesTheHatch`: 12 of 12 before). `PathRescue` skips it after 3 s. Shaft pieces between two hatches have no waypoints: with both
  hatches shut there's no path at all and the game drops the station's order for good, as the DLC only gives it on assignment. So it
  also opens the hatches, and after 10 s without any order has the station give it again (`WorkstationHelper.GiveOrderAgain`:
  unassign + assign, minus the "put things away, change clothes" jobs unassigning adds; remove only those two kinds, as the game renews
  the whole objective list when the last order goes and crashes without its AIObjectiveIdle, `GetsDroppedOrderBack`). Covers janitors who are off duty.
- *Vents behind a wall* (also one janitor): the walk counted as done within reach, wall or not. It now needs a clear view or the vent's own
  room, and paths end in that room. Right at a vent a welder never "faces" it, so it never fired: it fires anyway after 2 s; after 15 s of firing the
  fallback damage starts even if the flame grazes the vent now and then. Vents in
  shaft pieces (4540, 4929, 5242) can't be walked up to and are cleared from the next room, up to 3.5 m away, through the wall.

Known and left as it is (user, 2026-12-24: "Leave it"): *bodies can fall into the docked sub.* A janitor hauling a body through the central
ladder shaft lets go of it when a scurrywag turns up (killing pests outranks hauling); it falls down the shaft, through the docking port
into the sub, where janitors don't clean. Seen in 4 of 9 `ThreeJanitorsTwoShifts` runs. The tests count such a body as done and
note its last seconds (`LEFT`). Keeping a body valid while it's in hand did not help (nobody holds it by then).

Passing on 1.7.1 (2026-12-22): on duty + buff + `janitortest`, killing scurrywags, clearing a vent, scrubbing a room, a creature's
corpse, tidying, two cabinet sorting jobs in a row, To Sorting, `janitoruninstall confirm` (the live round only, not
reloading the save without the mod).

Found by these tests and fixed in 1.7.1 (2026-12-22; 1.6.5 on the Workshop has no such check): the janitor scrubbed a containment
chamber (door tag `containmentdoor`, only switch outside), the door was shut behind them, every path was unreachable from then
on, the station's order got dropped and the air ran down ("couldn't reach <cabinet>", then "assigned, but the station hasn't given
them its order yet"). `RoomExits.IsTrap` now keeps every duty out of rooms the janitor couldn't get back from
(`IsNotTrappedInContainment`; failed 3 of 4 runs before, 0 of 4 after).

## Releasing (the user's routine)

- Bump the version in **both** `filelist.xml` (`modversion`) and `Source/OutpostJanitor.props`
  (`<Version>`), rebuild, and add an entry at the top of "Changes" in `README.md`.
- Bug fixes: patch version; features: minor version. Don't renumber a version the user may already have published.
- The user wants Workshop change notes in **Steam BBCode** (`[h2]`, `[b]`, `[list][*]`), short.
- Deliverable for the user is usually a zip of the mod folder (without `obj/` and the dot-folders).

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
- `ApplyAffliction` adds to an existing affliction's strength (capped at its max), scaled by 100 / MaxVitality and by
  resistances, so to top a buff up, apply its full max strength rather than exactly what's missing.
- MP console commands: a client refuses any command it knows unless the server granted it (`HasConsoleCommandPermission`;
  the host/owner gets every command the *server* has registered). So a client-only command (`DoNotRelayToServer`) must
  also be registered on the server, or it's "not permitted" even for the host. Unknown commands are relayed to the server.
  A known command is either relayed (not `DoNotRelayToServer`) or run locally, never both (`DebugConsole.ExecuteCommand`);
  `GameServer.SendConsoleMessage(text, client, color)` answers in that client's console.
  `CommandFlags.IsCheat` commands need `enablecheats` (checked on the client and on the server).
- Right after walking through a door, `Character.CurrentHull` can still be the previous room; door waypoints sit in
  the doorway. Use `JanitorUtils.IsInHull` / `StepOutOfDoorway`, and latch "arrived" instead of re-checking each frame.
- Decal `WorldPosition` is above the decal; use the sections it affects. Cleaned decals are only dropped from a hull at
  its next update (`GrimeHelper.CleanWholeHull` drops them immediately).
- A bot's sprayer doesn't clean (sprayer cleaning follows the local player's cursor), so the mod applies the cleaning.
- `AIObjective.Update` updates **every** sub-objective every frame, not just the current one, and a loop objective keeps
  one job per target it found. So a job's timers tick while it waits its turn (1.6.5: `AIObjectiveJanitor.IsDoing` gates
  them), and setting `Abandon = true` calls `OnAbandon` at once (our `OnAbandon`s reset the janitor's steering).
- The bot code keeps diving gear on if *any* objective under the current one has `KeepDivingGearOn`
  (`GetSubObjectivesRecursive`), idle duties included. Vanilla `AIObjectiveCleanupItems`/`CleanupItem` return true, so before
  1.6.5 a janitor never took a diving suit off while on duty (one died of low oxygen in it, 2026-12-13).
- Wall sections are 16x16 px (`Hull.BackgroundSectionSize`): a room has thousands, a 5 m spray radius covers ~3000. Decals
  know their sections (`Decal.affectedSections`, private HashSet, read by reflection in `GrimeHelper`); scanning a room's
  sections per decal was the main per-frame cost of scrubbing. Cleaning runs in 0.1 s steps (`CleanInterval`).
- `Hull.CleanSection` -> `IncreaseSectionColorOrStrength` recomputes the room's averages (private
  `RefreshAveragePaintedColorAndDirtiness`, a loop over all its sections) after **every** section changed: cleaning K sections
  cost K x room size. `SetSectionColorOrStrength` makes the same change without that or the network marking, so `GrimeHelper`
  (`TryChangeGrimeQuietly`/`FinishQuietChanges`) refreshes once per room and adds the changed sectors (`section.Index /
  Hull.BackgroundSectionsPerNetworkEvent`) to the private `pendingSectorUpdates` HashSet<int> that the server's `Hull.Update`
  sends; sections with splatter still go through `CleanSection` (it fades the decals). Falls back to the game's way if a member
  is missing. Members and the call chain checked in both installed DLLs (incl. IL) on 2026-12-14.

Home & Harbor (DLC source: `DLC/Home & Harbor/SharedSource` in the game repo)
- The DLC assembly is **not referenced**; everything goes through serializable properties or reflection (`DlcBridge`,
  `WorkstationHelper`, `VentHelper`), each failing quietly.
- On arriving at a player outpost: `OutpostBuilder.DirtyHulls` (CampaignOnEnterOutpost; pets/flooding grime, oil
  splatter on machines) then `InfestVents` (RoundStarted). Dirt = AverageDirtiness + DecalCount / (MaxDecalsPerHull*2);
  limit 0.5 furnished / 0.2 empty room; chance = shifts/5 x dirt, halved when furnished. Since 1.29.3: max infested vents
  0 (<=3 modules) / 1 (4-10) / 2 (11+), no infestation in wet rooms (`Hull.IsWetRoom`), dirt scaled by OutpostSettings.xml
  multipliers, staffed workstations with `MachinesMaintained` (mechanic's: 20) keep machines free of oil.
  Infested vents only release pests after their progress grows, so an infestation removed at round start spawned nothing.
- Happiness is a `VariableResource` computed from the outpost's state; it can only be changed by temporary effects
  (value + duration in world steps), which tick in the DLC's ProgressWorld hook.
- A workstation appears in the Resources tab under a resource via `ResourceGeneratorBaseComponent.ResourceUIIdentifier`.
- Workstation production = `<ResourceGenerator><ProducedResource identifier="workstation_goods" AmountAtMinSkill=..
  AmountAtMaxSkill=..><ItemResourceItem item=../>` inside `WorkstationComponent` (with `SkillIdentifier`). `workstation_goods`
  is part of the `producedgoods` CombinedResource; produced items are spawned in the outpost (preferred containers first).
  Since 1.29.3 `MaxItemCount` on `ProducedResource` pauses production while the outpost has that many of the items.
- **`workstation_goods` deletes items it hasn't counted.** It has no item list, so it only counts items it already has an entry for
  (`itemAmountsByIdentifier`). The first production of an item starts that entry at the fraction produced (and overwrites the count in
  other resources that list the item: scrap is in `security_weaponammo`), and on arrival the DLC removes everything above the count. A new
  outpost's 2 starter cans vanished this way (1.6.0 to 1.7.1; test `FirstProductionKeepsCans`), and scrap would have taken the
  crew's stock. Give an entry to anything a generator makes before the first production; leaving the outpost then counts the real items.
- `ItemContainer.OnMapLoaded` puts saved items back by slot index and drops what the slot doesn't take: changing slot rules needs the
  saved `itemIds` rearranged first (`JanitorStation.MoveItemsToAllowedSlots`; components load in XML order, so it must stay above `ItemContainer`).
- Happiness = `VariableResource` whose value comes from `<Setter>`s in its prefab XML (read when each outpost's resource is
  created, i.e. at campaign load); setters with a `LogTextTag` are listed by name in the happiness breakdown while active.
  Temporary effects (`AddTemporaryEffect`) are anonymous. A `SimpleResource` with `<Generation><Subtract constant="1"/>`
  counts down one per world step (the DLC's `nestmissioncooldown`); new resource prefabs are added to existing saves.
- `OutpostResources` is a DLC-registered content type (`ContentFileRegistrar`, global `PluginData.DynamicTypes`). If the
  mod loads before the DLC's plugin, that file fails ("Invalid content type"), and any error while a package loads unloads
  the whole package (ContentPackage.LoadContentEnumerable). A client that updates only the mod keeps the DLC loaded and
  doesn't see it; a fresh (hosted) server did, ran without the mod, and catalog purchases landed one entry off.
- Mod list order: top = highest priority, loaded last. `Dependency order="Below"` puts the dependency above the mod
  (loaded after it), `order="Above"` puts the mod above it (dependency loaded first). `AutoOrderModList` (on for the user)
  re-sorts at startup on client and server.
- Round start order (GameSession.StartRound): `Level.Generate` loads the outpost (items' `OnMapLoaded`) before the
  CampaignOnEnterOutpost hooks, so `OnMapLoaded` sees the walls before the DLC's `DirtyHulls`.
- Catalog (device catalog) categories are flat. Since H&H 1.29.3 an item can list itself: `<CatalogItem catalog="devicecatalog"
  category="farming" ...>` as a direct child of `<Item>` (no identifier); `ItemCatalog` adds those (ordered by prefab UintIdentifier)
  when it's created, identically on client and server. 1.6.1 switched to this; before, the mod injected into the catalog XML.
- An `ItemCatalog` component builds its lists (`catalogItems`, `categories`, client GUI) once, when the item is created.
  MP purchases send the index into `catalogItems`, so the two sides' lists must match (pre-1.6.1 runtime injection could
  break that: purchases landed one entry off, on the Mechanic's Workstation).
- Debug: `infestvent` (DLC console command) forces an infestation.
- Removing a workstation item does **not** unassign its dwellers (`WorkstationComponent.RemoveComponentSpecific` only drops it
  from the static list). Unassign = `OutpostDwellerManager.AssignCharacterToWorkstation(character, 0, createNetworkEvent, client)`
  (0 = none; unassigns from the old workstation, broadcasts). Dwellers point at `ResourceGeneratorBaseComponent.UniqueId`
  (saved as `GeneratorId` on the component, campaign-wide counter) via `OutpostDwellerInfo.AssignedWorkstationId` (settable).
  Manager: `PersistentOutpostData.DwellerManager` (field); unloaded outposts' items: `PersistentOutpostData.OutpostEntitiesElement`.
- `PersistentOutpostData.GetPersistentOutpostData(location)` **creates** the data if there is none. It's stored in the
  location's plugin extra fields (`Barotrauma.Plugins.ExtraFieldExtensions`; kept per calling assembly) under
  "PersistentOutpostData": read it with `GetExtraFields(location, dlcAssembly).TryGet(...)` to look without creating.
- Without its prefab, a saved resource fails to load (`ResourceManager.Load`: "Failed to load resource from element", a
  ThrowError on every load) and `HasResource` on a missing one errors ("Failed to compare resource"). `ResourcesByIdentifier`
  is a public Dictionary; a happiness `VariableResource` keeps its setters in a private `ImmutableArray` (`setters`).
- The DLC's content XML isn't in the public repo, but it is in the user's install:
  `P:\SteamLibrary\steamapps\common\Barotrauma\DLC\Home & Harbor\Content` (Economy/Resources.xml, Items/Workstations.xml,
  Texts/English/EnglishDLCFinal.xml). Look identifiers up there instead of guessing.
- "Basic Supplies" is the resource `producedgoods` (the DLC's own workstations use `ResourceUIIdentifier="producedgoods"`);
  `happiness` is a `VariableResource` in Economy/ResourcesHappiness.xml.

## Open questions / unverified

("Untested in game" below predates the server tests above; what those cover has now run on a server.)

- (Not reproduced by `SortsCabinetsTwice`, 2026-12-22.) 1.7.0 sorting stalls (user, 2026-12-16): after the first job (02:29-02:30, ended "No room anywhere for the rest") the
  janitor stayed "taking a break" although cabinet 4385 was messy by the rules (6+ of 20 slots misplaced, whatever its
  labels) and they were reassigned twice. Cause unknown; not abandonment (the game resets an objective in `OnSelected`).
  Suspects: the cabinet skipped (10 min after a failed job, `HumanAIController.UnsafeHulls`, `HasAccess`) or an exception
  in the scan (server console only). `janitorstatus` now says, while taking a break, when the next check is, the most
  misplaced labelled cabinet vs the limit, skipped cabinets and why, how the last job ended and the last error.
- 1.7.2 is untested in game: the slot icons, the scrap line in the Resources tab, the setting reaching MP clients.
- 1.7.0 sorting rework (user's list, 2026-12-17) is untested in game: tidying by labels (PreferredContainer), the To Sorting label (crate shelves too), labeled > unlabeled > crate order, threshold 1,
  short label descriptions. Watch for churn between the janitor and other bots' vanilla tidying.
- The per-station `janitorstatus` (1.7.0) is untested in game: assignees found by reflection, the off-duty reasons. The user
  saw "no janitors on duty" with a janitor assigned (2026-12-17), cause not pinned down (likely not at the station yet).
- `janitoruninstall` (1.7.0) is untested in game: the preview, unassigning live and unloaded dwellers, contents dropping
  next to the station, removals syncing in MP, and that the save then loads without the mod with no errors.
- 1.6.6 is untested in game: `janitorperf` (the report reaching a client's console, the numbers themselves, `rooms`).
- 1.6.5 is untested in game: the performance changes (scrubbing in 0.1 s steps, one room recount per step: check that cleaned
  walls show up for other players in MP, vent list cache, slower item scan) and the diving suit fix.
- 1.6.2/1.6.3 are untested in game: the visible Janitor on duty icon and colour, the 1.2 speed multiplier, the 120 s linger.
- 1.7.0 is untested in game: the link-tool-style label maker (outline, hover pulse, aim+click opening the list, cursor
  hint, the list's position and closing), the client->server component event and
  the Tags sync, the janitor picking up the spawned metal crate with `AIObjectiveGetItem` (two-handed, while holding tools),
  unpacking into cabinets, shelving on crate shelves (H&H outposts may have none: falls back to the station).
- 1.6.4 is untested in game: the reworked commands (`janitortest` asking the server via `SendConsoleCommand`).
- 1.6.1 is untested in game: `janitorsqueakyclean`, the item-level `CatalogItem` (station in the device catalog, right item placed in MP),
  `MaxItemCount="8"` on the station's production.
- 1.6.0 is untested in game: a mod's filelist using the DLC's `OutpostResources` type, the injected happiness setter
  showing as "Squeaky Clean", cans spawning in the station locker via `PreferredContainer`, the speed buff on bots,
  halving the new dirt (wall snapshot in `OnMapLoaded`).
- The production skill (`mechanical`, `SkillIncreasePerWorldStep="100"`) was Claude's choice; the user asked for production
  "like other workstations".
- Pesticide can uses the `extinguisher` particle (tinted green); not checked in game.
- The 1.4.1 doorway fix and the 1.5.0 Resources-tab listing are untested in game.
