# Outpost Janitor

A companion mod for **Barotrauma: Home & Harbor**. It adds a **Janitor's Station**, a workstation for player-owned outposts. Assign a dweller to it and they become the outpost's janitor, and the station makes 0.2–0.5 **Pesticide Cans** per work shift. The cans kill scurrywags and burn their nests out of vents; people caught in the spray only get a touch of psychosis. While you're away, a manned station keeps the outpost clean, and now and then the clean outpost cheers the dwellers up. The janitor's duties, most urgent first:

1. **Kills scurrywags** with pesticide cans. The janitor chases them down and sprays them; a scurrywag dies in under a second of spray.
2. **Clears scurrywag nests** out of infested vents with a pesticide can (a welding tool only if there's no pesticide), since infested vents keep spawning pests.
3. **Hauls away bodies**: scurrywags, other creatures, and (optionally) dead hostile humans. Small bodies go into an empty deconstructor if the outpost has one. Everything else is dragged to the station and disposed of there. Any belongings are dropped in a duffel bag, the same way the game handles despawned bodies.
4. **Sprays grime off the walls** with a sprayer and ethanol: the grime outposts build up over time, plus blood, oil and other splatter. Clean rooms are less likely to get their vents infested in the first place. While the janitor sprays, every wall within **5 meters** of them gets cleaned, wherever they're aiming, so a room only takes a few stops. When the sprayer runs dry, they reload it with a fresh bottle of ethanol (from the station's locker first).
5. **Tidies loose items** into the right cabinets and storage containers. This uses the game's own "clean up items" behaviour and only touches the outpost, never docked subs.

The janitor runs to jobs and walks when idle. When everything is clean, they throw out their empties (spent pesticide cans and empty ethanol bottles) into the nearest trash can or idle deconstructor, then hang around the station. Fires, leaks, intruders and other emergencies still take priority, through the game's normal AI.

## Requirements

- Barotrauma **1.15.34.1** or newer (the DLC Companion Update, which added code-mod plugins)
- The **Home & Harbor** expansion

## Installing

**Single player:** copy the `OutpostJanitor` folder into Barotrauma's `LocalMods` folder, then enable *Outpost Janitor* in the mod list. The mod declares Home & Harbor as a dependency, so the game sorts it below the DLC. The game will warn that the mod contains code. That's expected for plugin mods.

**Multiplayer:** the game only installs code mods from the Steam Workshop, never downloads them from a server. To play this mod in multiplayer, publish it to the Workshop (from the in-game Workshop menu) and have everyone subscribe to it. The server and every client need the mod.

## Using it in game

1. In an outpost you own, open the building menu and get the **device catalog**. The Janitor's Station is listed with the DLC's other workstations. It costs 50 mk, 2 steel bars and 1 plastic.
2. Place it, then assign a dweller to it in the dweller management screen. Their title becomes *Janitor*.
3. The station is also a small supply locker (3 slots wide, 2 tall). The first time it's placed it comes stocked with a **sprayer**, two bottles of **ethanol** and two **pesticide cans**. Stations placed with an older version get whichever of the sprayer and the pesticide cans they're missing the first time a janitor works there. The janitor takes tools from this locker first. Keep ethanol coming, or the janitor will look elsewhere in the outpost (and say so when they can't find any).
4. **Production:** for every work shift that passes while a janitor is assigned, the station makes a random 0.2–0.5 pesticide cans. Whole cans appear in the locker when you're at the outpost; the fractions carry over. If the locker is full, up to 10 cans wait in the station until there's room. The cans themselves aren't a DLC resource, but the station is listed in the outpost's **Resources** tab, in the Workstations section of **Basic supplies**.
5. **While you're away:** Home & Harbor dirties your outpost for the time you were gone (pets and flooding grime the walls, machines get oil splatter), then rolls for vent infestations based on how dirty each room is. If a janitor was assigned when you left, the station cleans all of it up in between: you come back to clean walls, and the infestation roll sees clean rooms. Paint is left alone. Docked submarines aren't cleaned (yours was away with you).
6. **Happiness:** for every work shift a janitor is assigned, there's a **5% chance** the clean outpost cheers the dwellers up: **+2 happiness** for 10 work shifts. It shows up in the outpost's resource history. (Happiness in Home & Harbor is worked out from the outpost's state, so a change to it always lasts a set number of shifts, like the DLC's own events.)

### Pesticide Can

A one-handed aerosol can for scurrywags. It only kills creatures the game treats as outpost pests (the scurrywags); walls and items are untouched. People caught in the spray get a little **psychosis** (2 per second of spraying, never pushed above 25 out of 100), unless you turn that setting off; janitors hold fire while someone's in the way. It also clears infested vents, like a welding tool: a fully developed nest takes about 5 seconds of spray. A full can sprays for about 25 seconds. Empty cans can be refilled, or thrown out.

| Recipe (fabricator) | Materials |
|---|---|
| Pesticide Can | 1 aluminium, 1 chlorine |
| Pesticide Can (refill) | 1 pesticide can at 90% or less, 1 chlorine |

Players can use it too: hold aim and fire, like a welding tool. The spray looks like a fire extinguisher's, tinted green.

### Commands

Type `janitorcleanliness` in the debug console (F3) to see how close each room of the outpost you're in (and any docked sub) is to getting its vents infested. For each room it shows the dirt level against the limit Home & Harbor uses, how many vents it has, and whether they're infested. Add `all` to list clean rooms too.

How Home & Harbor decides: when you arrive at your own outpost after work shifts have passed, each vent gets one roll. A room's dirt is its average wall grime plus 0.05 per splatter (blood, oil, up to +0.5). A room with a workstation or furniture needs a dirt of **0.5** before its vents can be infested; an empty room only **0.2**. Past that, the chance is (shifts away ÷ 5) × dirt, halved in furnished rooms. At most half as many vents as the outpost has modules are infested at once.

Type `janitorstatus` in the debug console (F3) to see where the station is in the device catalog and what each janitor is doing. In multiplayer, the command goes to the server, which answers in the chat, because the janitors' AI runs on the server. If the server answers that it doesn't know the command, the mod isn't running on the server. `janitorcatalog` shows your own game's copy of the catalog for comparison: the position numbers must match the server's.

## Settings

In the mod settings menu (the server's settings apply in multiplayer):

| Setting | Default |
|---|---|
| Dispose of dead hostile humans (pirates, raiders) | On |
| Dispose of dead pets | Off |
| Feed small bodies into the outpost's deconstructor | On |
| Janitor comments on their work | On |
| Janitors run to their jobs (they always walk when idle) | On |
| Pesticide spray gives people mild psychosis (janitors won't spray when someone's in the way) | On |

You can tune more in `Content/Items/JanitorStation.xml`, on the `<JanitorStation>` element:

- `SprayerItems`, `CleaningLiquids`, `VentTools`, `PesticideSprayers`: which items the janitor uses (identifiers or tags). `VentTools` is in order of preference. Any item with a sprayer component counts as a wall sprayer, and any liquid the sprayer treats as a cleaner counts as a cleaning liquid.
- `CleanRadius`, `CleanRate`: how far around the janitor the walls get cleaned while they spray (500 = 5 meters), and how fast (0.25 per second; 0.7 is the thickest grime).
- `TrashContainers`: identifiers or tags of trash cans. Any container whose identifier or tag contains "trash", "garbage" or "rubbish" also counts.
- `ProducedItem`, `ProducedPerShiftMin`, `ProducedPerShiftMax`, `MaxBankedItems`: the station's shift production.
- `MinRoomDirtiness`: how dirty a room must be before the janitor scrubs it. This is on the same 0–1 scale the DLC uses for infestation chances.
- `MinSectionGrime`: below this, a patch of wall counts as clean.
- `CorpseGracePeriod`: how many seconds a body is left alone, so players can loot or revive first (default 30).
- `MaxDragTime`: how long the janitor drags a body before bagging it up on the spot.
- `CleansWhileAway`: whether a manned station cleans the outpost while you're away (default true).
- `HappinessChance`, `HappinessBonus`, `HappinessDuration`: the chance per work shift (0.05), how much happiness (2) and for how many work shifts (10).
- `ResourceCategory`: the resource the station is listed under in the Resources tab (default `basicsupplies`; the name shown in game works too).
- `<DeviceCatalogEntry>`: the price and materials in the device catalog.

## Good to know

- **Painted walls are left alone.** The janitor only scrubs grime and splatter, never the crew's paint.
- Grime the janitor can't reach (high up a shaft, behind obstacles) is skipped. The janitor checks that room again after a few minutes.
- Against scurrywags the janitor always uses a pesticide can, never a gun or their fists. Normally the game makes a bot that sees or gets bitten by a hostile creature fight it with its best weapon (or flee), and treats rooms with pests as unsafe. While the janitor can get pesticide and is above 35% health, the mod cancels those reactions to pests. If there's no pesticide to be had, or the janitor is badly hurt, the game's normal reactions apply. Reactions to anything other than pests are left alone.
- Live scurrywags always come first. If the janitor is dragging a body when one turns up, they drop it and come back for it afterwards.
- The janitor won't go near a vent in a room with **three or more live pests**, since scurrywags attack in larger groups. They come back once it has calmed down.
- Bodies get a 30-second grace period, and the janitor never touches crew members or the outpost's own people.
- Only empty, idle deconstructors are used (for bodies and empties), so starting one never takes apart something the crew put in it. A deconstructed pesticide can gives back its aluminium.
- If there's no trash can or free deconstructor, the janitor keeps the empties and tries again later.
- `janitorstatus` also says where the station is listed in the Resources tab. If it can't find the resource named in `ResourceCategory`, it lists the outpost resources there are.

## How it works (for modders)

The station is a normal DLC `WorkstationComponent` that gives its dweller a hidden `janitorduties` order (`Content/Orders/JanitorOrders.xml`). The plugin registers an objective factory for that order. The resulting objective keeps five duties and re-sorts them by priority. The plugin doesn't reference the DLC's assembly at compile time. The infested vents and the sprayer are read through the game's serializable properties, and the few parts of the DLC's economy it uses (happiness, the resource history and the Resources tab) through reflection; each of those fails quietly if a DLC update changes them.

A few points that differ from a pure content mod:

- **Sprayer cleaning is applied by the mod.** In the base game, a sprayer only cleans walls for the player holding it: the cleaning follows their cursor on their own machine. So a bot's sprayer would just spray mist. The janitor aims and sprays normally, which gives the visuals and uses up the ethanol. The actual cleaning is applied by the mod, on the server or in single player, to every wall within the clean radius of the janitor (in their room and rooms joined to it by an open doorway, never through a wall), and syncs to clients like any other wall change.
- **Pests vs. the game's combat AI:** a pre-update hook removes the game's fight objectives against pests from the janitor (before they can act) and keeps the "find a safe room" objective from building up when pests are the only danger in sight.
- **Shift production** isn't part of the DLC's resource economy (which needs resource definitions this mod can't see). The station saves the campaign's work-shift count and whether it was manned each time it's checked, and when you come back, credits the shifts in between if it was manned when you left. Dwellers can only be reassigned while you're there, so that's exact.
- **`janitorcleanliness`** reimplements Home & Harbor's own infestation check (OutpostBuilder.InfestVents) read-only, so the numbers match what the game rolls against.
- **Running:** the game makes bots run only when their current objective's priority is above 50, and a workstation's order sits far below that. While the janitor has a job, their objective reports a priority just above that line. That value only affects walking vs. running, not what the janitor chooses to do.
- **The psychosis side effect** is a small item component on the can (`PesticideMist`), because a status effect can't be switched by a setting. While the can is used, it traces the spray's path the same way the game aims it (from the nozzle, along the can, as far as it reaches, stopping at walls) and doses anyone in it, on the server or in single player. Its strength, cap and width are attributes in the can's XML.
- **Pesticide is plain item XML** (`Content/Items/PesticideItems.xml`): a repair tool whose status effects only apply to pests, and whose own condition is the amount of pesticide left. The refill is a second fabricator recipe that takes a used can. The janitor sprays it like any player would. If a scurrywag keeps dodging the spray while in plain view, the janitor's hits are applied directly at the sprayer's rate, as with the vents below.
- **Vents are cleared by the tool's normal hit logic** (the pesticide can's spray or a welding tool's beam): the vent loses infestation in proportion to the tool's fire damage. If the spray keeps missing the vent for a few seconds, the infestation is worn down directly at the same rate instead.
- **Work while you're away:** Home & Harbor dirties the outpost in its "entered outpost" hook and rolls for infested vents in its "round started" hook, and the order in which different mods' hooks run isn't fixed. So the plugin cleans the outpost in both of those hooks: the second clean always comes after the DLC's dirt. Cleaned splatter is taken off the room right away (the game would otherwise only drop it at the room's next update, after the roll). If the DLC's vent roll ran before the second clean, vents it infested in rooms that are now below its dirt limit are cleared again; pests only come out of an infested vent after a while, so nothing has spawned yet. Happiness is rolled from the campaign seed, the station and the shift, so the server and every client get the same result.
- **Resources tab:** the station's `WorkstationComponent` gets the DLC's `ResourceUIIdentifier` at load, resolved from `ResourceCategory` (an identifier or the name shown in game), so a wrong name just leaves it unlisted instead of breaking anything.
- **Device catalog:** the DLC's catalog isn't overridden. Once all content has loaded, the plugin adds the station entry to the catalog category that holds the DLC's own workstations. Only basic placement rules (standing on the floor, not over doors) are borrowed from a DLC workstation. The price, materials and limits come from `<DeviceCatalogEntry>`, and the entry always uses the catalog's normal blueprint. If the catalog can't be found, a warning appears in the console.

`Source/` contains the C# code. To rebuild against your own install:

```
dotnet build Source/Client/OutpostJanitorClient.csproj -c Release -p:GameDir="<path to Barotrauma>"
dotnet build Source/Server/OutpostJanitorServer.csproj -c Release -p:GameDir="<path to Barotrauma>"
```

The server project references `DedicatedServer.dll`, which is in the game folder next to `Barotrauma.dll`. One client DLL works on Windows, Linux and macOS.

## Changes

**1.5.0:** A manned Janitor's Station now keeps the outpost clean while you're away: the grime and splatter Home & Harbor adds for the time you were gone are cleaned up before it rolls for infested vents. Each work shift a janitor is assigned has a 5% chance of +2 happiness for 10 shifts (shown in the resource history). The station is listed in the Resources tab, in the Workstations section of Basic supplies. `janitorstatus` shows where.

**1.4.1:** Fixes the janitor standing still in doorways, mostly at small rooms. Right after walking through a door, the game can still count a character as being in the room they came from; the janitor took that to mean they hadn't arrived yet, kept "walking" to the spot they were already standing on, and never started work (wall scrubbing), or kept walking back to the station (when idle). Arriving now counts once the walk is done, and being inside the room's walls counts as being in the room. The janitor also no longer picks doorways as spots to scrub, wander to or work from: if a job ends with them in a doorway, they step into the room first.

**1.4.0:** The Janitor's Station now costs 50 mk (plus 2 steel bars and 1 plastic). While the janitor sprays ethanol, every wall within **5 meters** of them gets cleaned, wherever they aim, so they only stop a few times per room. The pesticide can's spray now looks like a fire extinguisher's, tinted green, and gives people caught in it a little psychosis (a setting, on by default; janitors hold fire while someone's in the way). New stations come with a sprayer, two bottles of ethanol and two pesticide cans; a station without a sprayer gets one the first time a janitor works there.

**1.3.1:** Fixes the janitor getting stuck spraying one spot. Wall scrubbing aimed at the position the game gives for splatter (blood, oil), which sits above the splatter itself, so bigger splatter was never cleaned; it now targets the wall the splatter covers. The backup for a spray that keeps missing a scurrywag or a vent now stays on until the job is done (it used to switch off after one frame), and finishes the job outright if it takes too long. Wall patches that won't come clean within 5 seconds are skipped, spots are left after 40 seconds, and finished rooms wait at least a minute before the janitor checks them again.

**1.3.0:** New `janitorcleanliness` command. Pesticide cans clear infested vents, so the janitor no longer needs a welder (it's still used as a fallback, and is no longer in the starter kit; ethanol is). The station makes 0.2–0.5 pesticide cans per work shift while manned. The janitor reloads the wall sprayer more reliably (keeps the empty bottle, takes ethanol from the locker first, also accepts any liquid the sprayer treats as a cleaner) and throws empty cans and bottles into the nearest trash can or idle deconstructor instead of returning them to the locker. The locker opens in a framed panel like a storage container.

**1.2.1:** The janitor no longer gets pulled into the game's own fight-or-flee reactions when they see or get bitten by scurrywags (which could mean drawing a revolver, punching, or running off). While pesticide is available, the pest duty and its spray can deal with them.

**1.2.0:** The Pesticide Sprayer and Pesticide Canister are replaced by a single **Pesticide Can**: made from aluminium and chlorine, refilled at a fabricator with chlorine. In old saves, sprayers and canisters turn into cans. The janitor drops empty cans off in the station locker. The locker is now 2 rows of 3 slots, like the DLC's other workstations.

**1.1.0:** The janitor now runs to jobs (setting, on by default). New **Pesticide Sprayer** and **Pesticide Canister**, and a new top duty: killing live scurrywags with them. Duties are now ordered: scurrywags, nests, bodies, walls, loose items. Existing stations get a pesticide sprayer and two canisters the first time a janitor works there.

**1.0.2:** Fixed the Janitor's Station placing a different workstation when hosting. Multiplayer purchases refer to catalog entries by their position. The hosted server could load the mod before Home & Harbor, before the catalog existed, so its copy of the catalog didn't have the station and the positions didn't line up. The entry is now checked again whenever a round starts, both in your game and on the server. If the server still can't find the catalog, it says so in the chat. `janitorstatus` now asks the server in multiplayer, and `janitorcatalog` was added for comparison.

**1.0.1:** Fixed the Janitor's Station turning into a Guard Post when placed. The catalog entry copied every setting from a DLC workstation's entry, including that workstation's own blueprint. It now copies only basic placement rules and always uses the catalog's normal blueprint.

## Status

The plugin compiles cleanly against the game's open-source code (1.15.34.1 with the Home & Harbor source). It hasn't been playtested yet. If something misbehaves, `janitorstatus` and the debug console are the first things to check. Errors in the janitor's AI are caught and logged instead of crashing the game.
