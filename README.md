# Outpost Janitor

A companion mod for **Barotrauma: Home & Harbor**. It adds a **Janitor's Station**, a workstation for player-owned outposts. Assign a dweller to it and they become the outpost's janitor, and the station adds 0.2–0.5 **Pesticide Cans** per work shift to the outpost's Basic Supplies, like the DLC's own workstations. The cans kill scurrywags and burn their nests out of vents; people caught in the spray only get a touch of psychosis. While you're away, a manned station keeps half the dirt off the outpost, and now and then earns it the **Squeaky Clean** buff (+5 happiness). The janitor's duties, most urgent first:

1. **Kills scurrywags** with pesticide cans. The janitor chases them down and sprays them; a scurrywag dies in under a second of spray.
2. **Clears scurrywag nests** out of infested vents with a pesticide can (a welding tool only if there's no pesticide), since infested vents keep spawning pests.
3. **Hauls away bodies**: scurrywags, other creatures, and (optionally) dead hostile humans. Small bodies go into an empty deconstructor if the outpost has one. Everything else is dragged to the station and disposed of there. Any belongings are dropped in a duffel bag, the same way the game handles despawned bodies.
4. **Sprays grime off the walls** with a sprayer and ethanol: the grime outposts build up over time, plus blood, oil and other splatter. Clean rooms are less likely to get their vents infested in the first place. While the janitor sprays, every wall within **5 meters** of them gets cleaned, wherever they're aiming, so a room only takes a few stops. When the sprayer runs dry, they reload it with a fresh bottle of ethanol (from the station's locker first).
5. **Tidies loose items** into the right cabinets and storage containers. This uses the game's own "clean up items" behaviour and only touches the outpost, never docked subs.
6. **Sorts labeled cabinets.** When a labeled cabinet holds something that belongs elsewhere, the janitor packs it into a crate and carries it around the outpost, unpacking each item into the nearest cabinet labeled for it, then into cabinets without labels. Whatever's left stays in the crate, which goes onto the nearest crate shelf (or by the station if there's none). Storage labeled **To Sorting** is emptied completely (crates on it too): drop cargo there and the janitor puts it all away. Label cabinets with the new **Label Maker**; tidying up loose items follows the labels too.

The janitor only runs after live scurrywags. Everything else they walk to, but 20% faster than normal while on duty (the "Janitor on duty" buff, shown with its own icon in their health interface and by health scanners). The buff lingers for 2 minutes after they stop working. Turn on **Haul ass** in the settings and they run everywhere. When everything is clean, they throw out their empties (spent pesticide cans and empty ethanol bottles) into the nearest trash can or idle deconstructor, then hang around the station. Fires, leaks, intruders and other emergencies still take priority, through the game's normal AI.

## Requirements

- Barotrauma **1.15.38.1** or newer, with Home & Harbor **1.29.3** or newer (the station lists itself in the device catalog, which needs that patch)
- The **Home & Harbor** expansion

## Installing

**Single player:** copy the `OutpostJanitor` folder into Barotrauma's `LocalMods` folder, then enable *Outpost Janitor* in the mod list. The mod declares Home & Harbor as a dependency, so the game sorts it **above** the DLC in the mod list (the list loads bottom to top, so the DLC loads first). Keep it there if you order your mods by hand: loaded before the DLC, the mod fails to load. The game will warn that the mod contains code. That's expected for plugin mods.

**Multiplayer:** the game only installs code mods from the Steam Workshop, never downloads them from a server. To play this mod in multiplayer, publish it to the Workshop (from the in-game Workshop menu) and have everyone subscribe to it. The server and every client need the mod.

## Removing the mod from a campaign

Without the mod, the game drops what it can't load: the Janitor's Stations, Pesticide Cans and Label Makers, with everything inside them. Home & Harbor would also keep dwellers assigned to stations that are gone, and show an error for the Squeaky Clean counter every time the campaign loads. To leave a clean save:

1. Back up the save.
2. At your outpost, open the console (F3) and type `janitoruninstall`: it lists what it would do. Type `janitoruninstall confirm` to do it. If you have Janitor's Stations at other outposts too and want to keep what's in their lockers, do this at each of them.
3. End the round, so the campaign is saved, then turn Outpost Janitor off in the mod list.

Cabinet labels stay: they're the game's own storage tags.

## Using it in game

1. In an outpost you own, open the building menu and get the **device catalog**. The Janitor's Station is listed with the DLC's other workstations. It costs 50 mk, 2 steel bars and 1 plastic.
2. Place it, then assign a dweller to it in the dweller management screen. Their title becomes *Janitor*.
3. The station is also a small supply locker (3 slots wide, 2 tall). The top row has a slot each for a **sprayer**, **ethanol** and a **pesticide can**; the bottom row takes any of the janitor's supplies (those, welding tools and welding fuel). A slot holds up to 8 full cans. The first time it's placed it comes stocked with a **sprayer**, two bottles of **ethanol** and two **pesticide cans**. Stations placed with an older version get whichever of the sprayer and the pesticide cans they're missing the first time a janitor works there. The janitor takes tools from this locker first. Keep ethanol coming, or the janitor will look elsewhere in the outpost (and say so when they can't find any).
4. **Production:** the station works like the DLC's own workstations. For every work shift that passes while a janitor is assigned, it adds 0.2–0.5 pesticide cans to the outpost's **Basic Supplies**, until the outpost has 8 cans (0.2 at 0 mechanical skill, 0.5 at 100; the job trains the janitor's mechanical skill like other workstations train theirs). It's listed in the **Resources** tab, in the Workstations section of Basic Supplies, with what it produces. The cans appear in the outpost like other produced goods: in the station's locker while it has room. With the **Janitors find scrap** setting on (it's off by default), a manned station also finds 0.5 **scrap** per work shift until the outpost has two full stacks (64, counting all the scrap you keep there), which turns up in storage with your other materials. Once it's found some, the scrap you keep in the outpost counts towards Basic Supplies too.
5. **While you're away:** Home & Harbor dirties your outpost for the time you were gone (pets and flooding grime the walls, machines get oil splatter), then rolls for vent infestations based on how dirty each room is. If a janitor was assigned when you left, the station takes away **half** of that new dirt in between, so the infestation roll sees cleaner rooms and the janitor still has some scrubbing to do when you dock. Dirt that was already there when you left, and paint, are left alone. Docked submarines aren't cleaned (yours was away with you).
6. **Squeaky Clean:** for every work shift a janitor is assigned while you're away, there's a **15% chance** the outpost earns the **Squeaky Clean** buff: **+5 happiness** for 8 work shifts. It's listed by name in the outpost's happiness breakdown while it lasts. It doesn't stack: earning it again only resets it to 8 shifts.

### Pesticide Can

A one-handed aerosol can for scurrywags. It only kills creatures the game treats as outpost pests (the scurrywags); walls and items are untouched. People caught in the spray get a little **psychosis** (2 per second of spraying, never pushed above 25 out of 100), unless you turn that setting off; janitors hold fire while someone's in the way. It also clears infested vents, like a welding tool: a fully developed nest takes about 2 seconds of spray. A full can sprays for about 25 seconds. Empty cans can be refilled, or thrown out. Full cans **stack up to 8** in cabinets, crates and tool belts; carried in your own slots it's one per slot, like welding fuel.

| Recipe (fabricator) | Materials |
|---|---|
| Pesticide Can | 1 aluminium, 1 chlorine |
| Pesticide Can (refill) | 1 pesticide can at 90% or less, 1 chlorine |

Players can use it too: hold aim and fire, like a welding tool. The spray looks like a fire extinguisher's, tinted green.

### Label Maker

Cabinets carry labels (tags) that tell bots which items go inside: every item lists the cabinets it belongs in, such as medical, engineering or crew cabinets. The Label Maker changes them, and works like Home & Harbor's link tool. While you hold it, every cabinet, shelf and locker in the sub is outlined, and the one under your cursor pulses blue (red if it's more than 5 meters away) with its current labels shown next to the cursor. Aim, click it, and a small list of labels opens beside the cursor, without opening the cabinet's inventory: tick one and bots tidying up (and the janitor) put matching items there; untick it to peel it off. Hover over a label for a short description of what goes under it. Click anywhere else, press the X, or walk away to close it. Machines with item slots (oxygen generators, chargers and so on) can't be labeled. Labels a cabinet came with (a medical cabinet is always medical) can't be removed. Labels are saved with the outpost or sub, and in multiplayer the server checks each change and sends it to everyone.

| Recipe (fabricator) | Materials |
|---|---|
| Label Maker | 1 plastic, 1 copper |

It's also sold by outpost and city merchants for 40 mk.

The labels on offer: crew and personal items, engineering and electrical, materials, minerals and ores, medical, medical ingredients, toxins, armory, secure armory, ammunition boxes, diving gear, reactor, food, fish and meat, plants and produce. At the top of the list, **To Sorting** (works on crate shelves too) has the janitor take everything out, crates on it included, and put it away; nothing is ever put into it.

**How the janitor sorts:** every 20 seconds, with nothing more urgent to do, the janitor looks for something to put away, in this order: storage labeled To Sorting with anything in it (crates on it are emptied), then a labeled cabinet holding a misplaced item. Other crates are left alone. An item is misplaced when it lists the cabinets it belongs in and none of this cabinet's labels is among them (as a first or second choice); generic tags such as "locker" don't count, items that don't say where they belong are never moved, and a place an item only belongs in at some condition counts at any condition (a full oxygen tank isn't "misplaced" because empty ones go elsewhere). One misplaced item is enough. Only cabinets are sorted: racks, holders and loaders aren't, and neither is anything with power or a job of its own (oxygen generators, chargers, refilling lockers and shelves, workstations, planters) or a trash can, whatever its tags say; those are never unpacked into either. The janitor rummages through it, packs what needs moving into a fresh metal crate (up to 20 stacks) and carries it off: first to the nearest cabinet labeled for something in the crate (an item's first choice before its second), unpacking everything that belongs there, then on to the next; once nothing left has a labeled place, to the nearest storage without any labels, which takes anything that fits. An emptied crate is folded away. Live pests, vents and bodies interrupt the trip; the janitor picks the crate up again afterwards. A cabinet someone has open is left alone.

**Tidying up loose items** uses the same order: the nearest cabinet labeled for the item (first choice before second), then the nearest storage without labels; only when neither has room does the game choose, as it does for other bots.

### Commands

Type these in the debug console (F3). In multiplayer they need console permission: the host has it, other players need it granted.

- **`janitortest`**: checks that the mod is installed and working: its version, that the Janitor's Station is in the device catalog (and where, in each catalog that exists right now), the stations here and whether they're listed in the Resources tab, and the outpost's Squeaky Clean buff. It ends with "All good" or the number of problems. In multiplayer it checks your game and asks the server to check too; the server answers in the chat, and the catalog positions on both sides must match. If your game says you're not permitted to use it, or the server says it doesn't know it, the server isn't running the mod.
- **`janitorcleanliness`**: says whether the outpost and your submarine are dirty enough for their vents to get infested. `janitorcleanliness outpost` or `janitorcleanliness submarine` lists the dirty rooms of that one, with each room's dirt against the limit, its vents and whether they're infested.
- **`janitorstatus`**: lists every Janitor's Station in the round (wherever you are) with the dweller assigned to it and what they're doing, including which cabinet they're sorting and where the crate is going. If they aren't on duty it says why: no one assigned, assigned but not in the outpost, still walking to the station (Home & Harbor only hands out the duties once they're there), following another order, or dead or unconscious. In multiplayer the server answers in the chat, because the janitors' AI runs there.
- **`janitorperf [seconds]`**: measures how much time the janitors' code takes, for 60 seconds (or the number you give, up to 600), then lists the results in the console: how long the game's updates take, the janitors' share of them (their AI, the job they're on, wall cleaning steps) and how long they spent on each duty. Let the janitor work meanwhile: scrubbing a dirty room is the heaviest job. `janitorperf stop` ends it early. `janitorperf rooms` times one wall cleaning step in each of the outpost's rooms, the old way (up to 1.6.4) and the current one, without changing the walls. In multiplayer the server measures, because the janitors' AI runs there, and answers in your console. Walking, path finding and carrying things are the game's own work, the same as for any bot, and aren't counted.
- **`janitorsqueakyclean [shifts]`** (cheat: type `enablecheats` first): gives the outpost you're at the Squeaky Clean buff for 8 work shifts, or that many (`0` ends it), and tells you the outpost's happiness, to test the buff. In multiplayer the server applies it and sends it to everyone.
- **`janitoruninstall [confirm]`**: gets the campaign ready for removing the mod (see *Removing the mod from a campaign*). On its own it lists what it would do; with `confirm` it unassigns the janitors from their stations (at every outpost), removes the mod's items here (dropping whatever else is inside them on the floor), the Janitor on duty buff, and the Squeaky Clean counter (at every outpost). In multiplayer the server does it and answers in the chat.

How Home & Harbor decides: when you arrive at your own outpost after work shifts have passed, each vent gets one roll. A room's dirt is its average wall grime plus 0.05 per splatter (blood, oil, up to +0.5). A room with a workstation or furniture needs a dirt of **0.5** before its vents can be infested; an empty room only **0.2**. Past that, the chance is (shifts away ÷ 5) × dirt, halved in furnished rooms. Vents in wet rooms (airlocks, flooded rooms) can't be infested. At most 1 vent is infested at once in an outpost with 4–10 modules, 2 with 11 or more, and none with 3 or fewer.

## Settings

In the mod settings menu (the server's settings apply in multiplayer):

| Setting | Default |
|---|---|
| Dispose of dead hostile humans (pirates, raiders) | On |
| Dispose of dead pets | Off |
| Feed small bodies into the outpost's deconstructor | On |
| Janitor comments on their work | On |
| Haul ass: the janitor is always running (otherwise they only run after scurrywags) | Off |
| Pesticide spray gives people mild psychosis (janitors won't spray when someone's in the way) | On |
| Janitors put misplaced items in labeled cabinets, storage labeled "To Sorting" where they belong | On |
| Janitors find scrap while they work (0.5 per work shift) | Off |

You can tune more in `Content/Items/JanitorStation.xml`, on the `<JanitorStation>` element:

- `SprayerItems`, `CleaningLiquids`, `VentTools`, `PesticideSprayers`: which items the janitor uses (identifiers or tags). `VentTools` is in order of preference. Any item with a sprayer component counts as a wall sprayer, and any liquid the sprayer treats as a cleaner counts as a cleaning liquid.
- `CleanRadius`, `CleanRate`: how far around the janitor the walls get cleaned while they spray (500 = 5 meters), and how fast (0.25 per second; 0.7 is the thickest grime).
- `TrashContainers`: identifiers or tags of trash cans. Any container whose identifier or tag contains "trash", "garbage" or "rubbish" also counts.
- `MinRoomDirtiness`: how dirty a room must be before the janitor scrubs it. This is on the same 0–1 scale the DLC uses for infestation chances.
- `MinSectionGrime`: below this, a patch of wall counts as clean.
- `CorpseGracePeriod`: how many seconds a body is left alone, so players can loot or revive first (default 30).
- `MaxDragTime`: how long the janitor drags a body before bagging it up on the spot.
- `AwayDirtReduction`: how much of the dirt the outpost gets while you're away a manned station takes away (0.5 = half; 0 turns it off).
- `SqueakyCleanChance`, `SqueakyCleanBonus`, `SqueakyCleanDuration`: the chance per work shift (0.15), how much happiness (5) and for how many work shifts (8). The bonus is read when the game loads its content.
- `ScrapPerShift`: how much scrap a manned station finds per work shift with the setting on (0.5).
- `ScrapMaxStacks`: the janitor stops finding scrap while the outpost has this many full stacks of it (2, which is 64).
- `ResourceCategory`: the resource the station is listed under in the Resources tab (default `producedgoods`, which is Basic Supplies; the name shown in game works too).
- `<CatalogItem catalog="devicecatalog" category="farming">` (on the item itself, not in `<JanitorStation>`): the price, materials and placement rules in the device catalog.

Production is the `<ResourceGenerator>` in the station's `<WorkstationComponent>`, in the DLC's own format (`AmountAtMinSkill`, `AmountAtMaxSkill`, `SkillIdentifier`).

## Good to know

- **Painted walls are left alone.** The janitor only scrubs grime and splatter, never the crew's paint.
- Grime the janitor can't reach (high up a shaft, behind obstacles) is skipped. The janitor checks that room again after a few minutes.
- Against scurrywags the janitor always uses a pesticide can, never a gun or their fists. Normally the game makes a bot that sees or gets bitten by a hostile creature fight it with its best weapon (or flee), and treats rooms with pests as unsafe. While the janitor can get pesticide and is above 35% health, the mod cancels those reactions to pests. If there's no pesticide to be had, or the janitor is badly hurt, the game's normal reactions apply. Reactions to anything other than pests are left alone.
- Live scurrywags always come first. If the janitor is dragging a body when one turns up, they drop it and come back for it afterwards.
- The janitor won't go near a vent in a room with **three or more live pests**, since scurrywags attack in larger groups. They come back once it has calmed down.
- Bodies get a 30-second grace period, and the janitor never touches crew members or the outpost's own people.
- Only empty, idle deconstructors are used (for bodies and empties), so starting one never takes apart something the crew put in it. A deconstructed pesticide can gives back its aluminium.
- If there's no trash can or free deconstructor, the janitor keeps the empties and tries again later.
- `janitortest` also says where the station is listed in the Resources tab. If it can't find the resource named in `ResourceCategory`, it lists the outpost resources there are.

## How it works (for modders)

The station is a normal DLC `WorkstationComponent` that gives its dweller a hidden `janitorduties` order (`Content/Orders/JanitorOrders.xml`). The plugin registers an objective factory for that order. The resulting objective keeps five duties and re-sorts them by priority. The plugin doesn't reference the DLC's assembly at compile time. The infested vents and the sprayer are read through the game's serializable properties, and the few parts of the DLC's economy it uses (happiness, the resource history and the Resources tab) through reflection; each of those fails quietly if a DLC update changes them.

A few points that differ from a pure content mod:

- **Sprayer cleaning is applied by the mod.** In the base game, a sprayer only cleans walls for the player holding it: the cleaning follows their cursor on their own machine. So a bot's sprayer would just spray mist. The janitor aims and sprays normally, which gives the visuals and uses up the ethanol. The actual cleaning is applied by the mod, on the server or in single player, to every wall within the clean radius of the janitor (in their room and rooms joined to it by an open doorway, never through a wall), and syncs to clients like any other wall change.
- **Pests vs. the game's combat AI:** a pre-update hook removes the game's fight objectives against pests from the janitor (before they can act) and keeps the "find a safe room" objective from building up when pests are the only danger in sight.
- **Production** is the DLC's own: a `ResourceGenerator` that adds pesticide cans to `workstation_goods`, part of Basic Supplies, like the mechanic's and electrician's workstations. The pesticide can's preferred container is the station, so produced cans are spawned in its locker when there's room.
- **Worked shifts:** the station saves the campaign's work-shift count and whether it was manned each time it's checked, and when you come back, counts the shifts in between as worked if it was manned when you left. Dwellers can only be reassigned while you're there, so that's exact.
- **`janitorcleanliness`** reimplements Home & Harbor's own infestation check (OutpostBuilder.InfestVents) read-only, so the numbers match what the game rolls against.
- **Running:** the game makes bots run only when their current objective's priority is above 50, and a workstation's order sits far below that. While the janitor goes after live scurrywags (or always, with Haul ass), their objective reports a priority just above that line. That value only affects walking vs. running, not what the janitor chooses to do.
- **Janitor on duty:** an affliction (`Content/Afflictions/JanitorAfflictions.xml`, a 1.2 speed multiplier with the icon `Content/Afflictions/JanitorOnDuty.png`, in the usual buff colour). Its strength is the seconds it has left (max 120, fading one per second); the plugin keeps it at full strength while the janitor works on their duties, so it stays steady instead of flickering, and wears off 2 minutes after they stop.
- **The psychosis side effect** is a small item component on the can (`PesticideMist`), because a status effect can't be switched by a setting. While the can is used, it traces the spray's path the same way the game aims it (from the nozzle, along the can, as far as it reaches, stopping at walls) and doses anyone in it, on the server or in single player. Its strength, cap and width are attributes in the can's XML.
- **Pesticide is plain item XML** (`Content/Items/PesticideItems.xml`): a repair tool whose status effects only apply to pests, and whose own condition is the amount of pesticide left. The refill is a second fabricator recipe that takes a used can. The janitor sprays it like any player would. If a scurrywag keeps dodging the spray while in plain view, the janitor's hits are applied directly at the sprayer's rate, as with the vents below.
- **Vents are cleared by the tool's normal hit logic** (the pesticide can's spray or a welding tool's beam): the vent loses infestation in proportion to the tool's fire damage. If the spray keeps missing the vent for a few seconds, the infestation is worn down directly at the same rate instead.
- **Work while you're away:** Home & Harbor dirties the outpost in its "entered outpost" hook and rolls for infested vents in its "round started" hook, and the order in which different mods' hooks run isn't fixed. The station records the outpost's walls as it loads, before any hook runs, and the plugin takes away half of what was added since in its own "round started" hook, which always comes after the DLC's dirt. Cleaned splatter is taken off the room right away (the game would otherwise only drop it at the room's next update, after the roll). If the DLC's vent roll ran first, each vent it infested is kept with the chance it would have had on the cleaner walls; pests only come out of an infested vent after a while, so nothing has spawned yet.
- **Squeaky Clean** is a counter resource of the mod's own (`Content/Economy/JanitorResources.xml`, in the DLC's `OutpostResources` format) that counts down one per work shift, plus a setter the plugin adds to the DLC's happiness resource when content loads: +5 while the counter is above zero, listed under its own text in the happiness breakdown. It's rolled from the campaign seed, the outpost and the shift, so the server and every client get the same result.
- **Resources tab:** the station's `WorkstationComponent` gets the DLC's `ResourceUIIdentifier` at load, resolved from `ResourceCategory` (an identifier or the name shown in game), so a wrong name just leaves it unlisted instead of breaking anything.
- **Labels** are the item's own `Tags` property, the same thing the submarine editor sets, so bots, the game's tidying and saves all pick them up. The Label Maker (`LabelMaker` component) works like the DLC's `LinkToolComponent`: equipped-item highlights for every storage in the sub, the game's item highlight (pulsing colour) on the one under the cursor, `Use` (aim + click) to open the label list; only the game's GUI components are used on the client, no MonoGame types, so one client DLL still serves every platform. It sends each change to the server as a component event; the server checks that the sender holds the label maker within 5 m (plus some slack) of that cabinet in the same sub and that the label is one it offers (any storage label can be removed, but only the offered ones added), then syncs the `Tags` property like an edited item property. The prefab's own tags can't be removed: the game puts them back on load. The janitor's sorting is `AIObjectiveJanitorSortContainers`; where an item goes (sorting and tidying) is `StorageLabels.RateHome`/`FindHome`: labeled storage only takes items that list one of its labels (generic tags such as "locker" don't count), storage without labels takes anything, storage labeled To Sorting (tag `janitorunload`) nothing. The janitor's tidying hands its choice to the game's job as `PreferredContainer`.
- **Device catalog:** the station lists itself with a `<CatalogItem catalog="devicecatalog" category="farming">` element in its item XML, which Home & Harbor (1.29.3+) adds to the catalog itself, so the DLC's catalog isn't overridden or changed at runtime. The game and the server build the catalog's list from the same content, so multiplayer purchases (which refer to entries by position) always place the right item. If the station can't be bought (Home & Harbor missing or too old), a warning appears in the console and, on a server, in the chat.

`Source/` contains the C# code. To rebuild against your own install:

```
dotnet build Source/Client/OutpostJanitorClient.csproj -c Release -p:GameDir="<path to Barotrauma>"
dotnet build Source/Server/OutpostJanitorServer.csproj -c Release -p:GameDir="<path to Barotrauma>"
```

The server project references `DedicatedServer.dll`, which is in the game folder next to `Barotrauma.dll`. One client DLL works on Windows, Linux and macOS.

## Changes

**1.7.4:** Full pesticide cans stack up to 8 in cabinets, crates and tool belts (one per slot in your own inventory, like welding fuel). Partly used cans don't stack. Fixes janitors who fell down the ladder shaft into the docking port (or on into your submarine) standing there for the rest of the round: they climb back up to their station.

**1.7.3:** Three janitor fixes. With several janitors, they no longer take each other's jobs on the way there (a body far away could stay for good, as each one turned back when the next set off), and no two go for the same loose item. A janitor no longer stands on a ladder hatch for the rest of the round: they find another way, open the hatches if they're shut in between two of them, and get their station's order back within seconds if the game dropped it. Vents behind a wall and in ladder shafts now get cleared, and the welding tool works on vents right in front of the janitor.

**1.7.2:** The Janitor's Station's locker has its own slots for a sprayer, ethanol and a pesticide can in the top row, with icons; the bottom row takes any of the supplies. Lockers in existing saves are rearranged to fit when they load. New setting **Janitors find scrap** (off by default): a manned station finds 0.5 scrap per work shift, until the outpost has two full stacks. Fixes the pesticide cans in a new outpost disappearing the first time you came back to it: Home & Harbor didn't count them until the station had made one.

**1.7.1:** Fixes the janitor locking themselves in containment chambers (and running out of air there): they now stay out of rooms whose only door switch is on the outside, so dirt, bodies and loose items in there are left alone.

**1.7.0:** New **Label Maker**: aim it at a cabinet and click to choose which items go inside, like the link tool (no inventory opens) (fabricator: 1 plastic, 1 copper, or 40 mk from merchants). The janitor now keeps labeled cabinets in order: when a cabinet holds something that belongs elsewhere, they pack it into a crate, carry it around the outpost and unpack each item into the nearest cabinet it belongs in, then into cabinets without labels, shelving whatever's left in the crate. One misplaced item is enough. Storage labeled **To Sorting** is emptied completely (crates on it too), so cargo dropped there gets put away. Tidying up loose items follows the labels as well. Each label in the list has a short description. New setting to turn the sorting off. `janitorstatus` lists every Janitor's Station with its assigned dweller and says why they're off duty when they are, instead of "No janitors on duty here". `janitortest` also checks the Label Maker is loaded. New `janitoruninstall` command gets a campaign ready for removing the mod. The janitor's sorting remarks have several variations each, and emptying To Sorting storage has its own. The pesticide can burns nests out of vents faster (about 2 seconds instead of 5) and hits ballast flora harder.

**1.6.6:** New `janitorperf` command to check the mod's performance in game: how much of each game update the janitors' code takes (and how long the updates take in all), the wall cleaning steps, and the time spent on each duty. `janitorperf rooms` compares the old and the current wall cleaning in each of the outpost's rooms.

**1.6.5:** Performance and a diving suit fix. Scrubbing walls costs far less: the janitor cleans the walls around them in small steps (ten a second) instead of every frame, the game no longer works out the whole room's dirt again after every bit of wall cleaned (once per room and step instead), and a room's splatter is checked without going through every wall section for each mark. Taking away dirt while you were away uses the same shortcut when you arrive. Looking for infested vents no longer goes through every item in the outpost each second, looking for loose items happens every few seconds instead of every second, and an idle janitor no longer checks their pockets for empties every frame. Jobs waiting their turn (other rooms, other pests, other vents) no longer count down their give-up timers: before, every waiting room was given up after 4 minutes and every waiting pest after 30 seconds, each one stopping the janitor mid-walk to work out a new path. Fixed a janitor who put on a diving suit never taking it off while on duty, which could leave them suffocating in it once its tank ran out: tidying up loose items kept diving gear on even when there was nothing to tidy.

**1.6.4:** Tidied up the console commands. New `janitortest` checks that the mod is installed and the station is in the device catalog (in your game and on the server); it replaces `janitorcatalog`. `janitorcleanliness` now sums up whether the outpost and your submarine are dirty enough to get infested, and `janitorcleanliness outpost` / `submarine` lists the dirty rooms. `janitorstatus` only shows what each janitor is doing.

**1.6.3:** The "Janitor on duty" icon uses the same colour as other buffs, and the buff stays at full strength while the janitor works and lingers for 2 minutes after they stop, instead of jumping between 0 and 100%.

**1.6.2:** "Janitor on duty" is now a visible buff with its own icon (in the janitor's health interface and on health scanners), and makes the janitor 20% faster instead of 15%.

**1.6.1:** Updated for Barotrauma 1.15.38.1 and Home & Harbor 1.29.3. The station now lists itself in the device catalog the way the patch allows mods to (a `CatalogItem` in its own XML), instead of the mod adding it to the catalog at runtime, which ends the station turning into the Mechanic's Workstation in multiplayer for good. Production now pauses while the outpost has 8 or more pesticide cans, like the DLC's own workstations since the patch. `janitorcleanliness` follows the patch's new vent rules (no infestations in wet rooms, at most 0–2 infested vents depending on the outpost's size). Needs the patched game. New cheat command `janitorsqueakyclean [shifts]` to test the Squeaky Clean buff. Fixed `janitorcatalog` being refused in multiplayer ("not permitted"): the server didn't know the command, and a client may only run commands the server knows.

**1.6.0:** The janitor only runs after live scurrywags; to everything else they walk, 15% faster while on duty (a hidden "Janitor on duty" buff). New setting **Haul ass** (off by default) has them run everywhere. It replaces "Janitors run to their jobs". While you're away, a manned station now takes away half the dirt the outpost gets instead of all of it, so there's still cleaning to do when you dock. The happiness bonus is now the **Squeaky Clean** buff: a 15% chance per work shift while you're away of +5 happiness for 8 shifts, shown by name in the happiness breakdown. Production works like the DLC's own workstations: 0.2–0.5 pesticide cans per work shift go into the outpost's Basic Supplies (more with the janitor's mechanical skill) and are listed in the Resources tab; the cans still turn up in the station's locker. The station is now listed under Basic Supplies by its identifier (`producedgoods`) instead of by name. Fixed the Janitor's Station turning into the Mechanic's Workstation when bought in multiplayer from a device catalog that already existed before the mod added the station to the catalog (for example one kept in the outpost): such catalogs now get the station too, so the game and the server agree on every entry's position. `janitorstatus` and `janitorcatalog` also list the catalogs that exist right now. Fixed the mod failing to load when it was loaded before Home & Harbor (which a fresh server always did, so in multiplayer the server ran without the mod and the station turned into the Mechanic's Workstation): the mod now sorts above the DLC in the mod list, so the DLC loads first.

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

The plugin compiles cleanly against the game's open-source code (1.15.38.1 with the Home & Harbor 1.29.3 source). It hasn't been playtested yet. If something misbehaves, `janitorstatus` and the debug console are the first things to check. Errors in the janitor's AI are caught and logged instead of crashing the game.
