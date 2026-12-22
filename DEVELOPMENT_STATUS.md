# Supermarket Tycoon: Development Status

Last updated: 22 December 2026 · Version **1.0**: all eight milestones, plus a full review and polish pass for release.

## Completed systems

**Milestone 1: Core engine**

* Godot 4.8 (.NET) project, C# only, with the simulation in a separate engine-independent library.
* Isometric orthographic camera: pan (WASD, arrow keys, middle-mouse drag), zoom (wheel, + and −), rotate the view in 90° steps (Q and E).
* Consistent coordinate system: 1 unit = 1 m, 1 m floor tiles, equipment snapped to a 0.5 m grid with whole-metre widths so runs fit walls exactly.
* Walls stand on the outside edge of the room rather than half on the floor; corners close cleanly and doors follow the wall.
* Indoor and outdoor floor finishes: paving and tarmac count as outside when deciding where walls stand and which walls are cut away.
* Empty 48 × 32 m plot with a construction grid (toggle with G).
* Floors: 8 finishes, drag out rectangles, remove.
* Walls: 6 finishes, drag straight runs, Shift-drag whole rooms, remove. Repainting an existing wall changes its finish.
* Doors: single, double and automatic entrance doors, placed into walls and flippable.
* Equipment: 3 shelving units, 4 refrigeration units, 3 checkouts. Placed with a live preview showing whether and why a spot is invalid.
* Access zones: equipment keeps the space in front of it (and behind, for double-sided units) clear, and doorways stay clear, so layouts are always reachable.
* Select tool: select, drag to move, rotate, delete, duplicate. Doors can be selected, flipped and deleted.
* Undo and redo for every construction action (200 steps).
* Wall view modes: cutaway (walls in front of the interior are lowered), all up, all down (Tab).
* Save and load with 8 slots, store name, overwrite and delete confirmation, unsaved-changes warning. Saves are versioned and written atomically.
* Blender asset pipeline: generator script producing placeholder models (41 by the end of Milestone 2 part 1) as `.blend` and `.glb`, wrapper scenes, and data-driven equipment definitions.
* Interface: top bar, build menu generated from the content data, hint bar with tool help and validation messages.
* Tests: unit tests on the simulation library, plus an automated play-through of the running game.

**Milestone 2: Construction, part 1**

* Windows: 1 m and 2 m, placed into walls like doors. They take the wall's finish above and below the glass and drop with the wall in cutaway view.
* 25 more pieces of equipment, 35 in all, filling every build category: structures (column), shelving (promotional stand), department equipment (bakery oven, dough mixer, bakery display, preparation table, meat, fish and deli counters, produce display), warehouse (pallet racking, industrial shelving, pallet, roll cage), staff facilities (lockers, break table, office desk), customer facilities (baskets, trolley bay, bench), decorations (plant, litter bin) and external (bollard, trolley shelter, cycle rack). External items can stand on bare ground.
* Multi-select: drag a box on the ground or Shift-click to select several pieces of equipment.
* Group move, rotate and delete: drag any selected item to move them all, R turns the group about its middle, Delete removes them. Each is a single undo step and happens completely or not at all.
* Copy and paste: Ctrl+C copies the selection, Ctrl+V places copies (R rotates the copy first). Ctrl+D duplicates a group directly.
* Plot expansion: the Expand plot button adds 8 m of land to whichever side you point at, up to 200 × 200 m. The store keeps its layout. Expanding clears the undo history.
* The top bar counts doors and windows separately.
* Tests: 42 unit tests on the simulation library; the automated play-through now also covers windows, the new equipment, box select, Shift-click, group move and rotate, copy and paste, group delete and plot expansion with real mouse and keyboard events.

**Milestone 2: Construction, part 2**

* Zones: mark areas as sales floor, warehouse, staff area, office, toilets, bakery, fresh counters, car park or loading yard. The Zones button shows them as a coloured overlay.
* Rooms: the game works out each enclosed room, names it after its zone and shows its floor area.
* Paint walls: give one side of a wall a different finish from the other (brick outside, white inside). R switches between the side facing you and the far side.
* Blueprints: drag a box round part of a store, name it, and build it again anywhere, rotated if you like. Floors, zones, walls, wall finishes, doors, windows and equipment are all included; it builds completely or not at all, and is one undo step. Blueprints are files in the user data folder, shared by every save.
* Build menu pictures: every piece of equipment, door and window has a thumbnail rendered from its model.
* Save format version 2 (zones and two-sided walls). Version 1 saves still load.
* Tests: 48 unit tests; the play-through covers all of the above.

**Milestone 3: Products**

* Product catalogue: 734 products in the 20 departments of the specification, each with brand, tier, pack type, size, real pack dimensions, case size, wholesale cost, recommended price, shelf life, demand, quality, storage temperature and a barcode. All brands are fictional; the store's own brands are Maple Lane Basics, Maple Lane and Maple Lane Reserve. The data is one JSON file per department, written by `tools/generate_products.py`.
* Shelves hold real quantities. Each shelf of each unit has a measured width, depth and height, and how many packs fit is worked out from the pack's size: facings across, rows deep, stacked where the pack allows.
* Shelf planner: select one shelf unit, chiller, freezer or display and a panel lists every shelf with its products, facings and stock. Add a product, widen or narrow it, take it off, or let "Fill empty shelves" plan the unit from a department or subgroup.
* Temperature rules: chilled food only in chillers, frozen only in freezers, ambient products on shelves or (for drinks and the like) in chillers. The produce and bakery displays only take their own departments. Products too tall or too deep for a shelf are refused with the reason.
* Warehouse stock: racking, shelving, pallets and roll cages store ambient cases; the new stockroom chiller and stockroom freezer store chilled and frozen cases. Storage is counted in cases and deliveries are refused when it is full.
* Ordering: buy cases of any product at today's wholesale cost from the Products screen, or "Order stock" for one unit, or "Order to fill all shelves". Stock arrives at once for now.
* Restocking moves stock from the warehouse to the shelves, oldest first. Since Milestone 5 this is done by shelf stackers rather than by a button.
* Shelf life: every delivery carries its use-by day. At midnight anything out of date is thrown away, on shelves and in the warehouse, and its cost is recorded as waste.
* Prices: every product starts at its recommended price and can be changed on the Products screen, which shows cost, price and margin.
* Products are drawn on the shelves as packs of the right size and colour, one box per stack, so an emptying shelf looks empty.
* Clock and calendar: pause, 1×, 2×, 4× and 8× (Space and keys 1 to 4). One game minute is one second at 1×. The game starts paused on Monday 4 January 2027 at 06:00.
* Money: a bank balance (£75,000 to start) and a daily ledger of income and spending by category. Stock purchases are charged.
* Removing a shelf unit sends its stock back to the warehouse; undoing the removal restores its shelf plan.
* Save format version 3 adds the clock, money, ledger history, prices, warehouse stock with dates and every shelf's plan and stock. Older saves still load.
* Tests: 61 unit tests; the play-through plans 40 units, stocks 493 products, uses the planner and Products screen with real clicks, runs the clock, lets food go out of date, and saves and reloads the lot.

**Milestone 4: Customers**

* Customers are individuals. Each has a name, one of nine shopper types (bargain hunter, weekly shopper, convenience, premium, brand-loyal, budget family, impulse buyer, elderly, student), a budget, a shopping list, a walking speed, patience and a satisfaction score.
* Arrivals follow the time of day and day of the week, the number of different products you have in stock, and your reputation. The store holds one customer per 2.5 m² of indoor floor.
* Opening hours: 07:00 to 22:00, Sundays 10:00 to 16:00. Nobody arrives when the store is closed, has no checkout, has empty shelves or cannot be reached from the edge of the plot, and the top bar says which.
* Shopping lists are drawn from the whole catalogue, so things you do not sell are noticed. For each item the customer weighs every in-stock product of that kind by price against the recommended price, quality, brand tier and their own tastes.
* Merchandising matters: shelves at eye level sell about 30% better and the bottom shelf 20% worse; aisle ends and promotional stands add a further bonus and trigger more impulse buys.
* Walking: a half-metre walking grid built from the store. Equipment blocks it, walls and windows block it, doors let people through. Routes are shortest paths and are worked out again when you change the building.
* Customers take real units from the real shelf, so shelves empty as you watch. If the last one goes before they arrive they look for an alternative once.
* Checkouts: belted lanes, counter tills and self-service checkouts, each with its own scanning speed. Customers pick a checkout by queue length and distance, stand in line, and walk out if the wait beats their patience. Abandoned ambient goods go back to the warehouse; abandoned chilled and frozen goods are written off.
* Paying adds the basket to the day's takings and to the transaction and item counts.
* Reputation (0 to 100) follows the satisfaction of customers as they leave and feeds back into arrivals. It is saved.
* Customers screen: today's visitors, takings, average basket, lost sales by reason (sold out, not sold here, too expensive, could not be reached), satisfaction, each checkout's queue and count, and what customers have been saying.
* Click any customer to see who they are, what they are doing, their list, basket, budget, satisfaction and latest thought.
* Tests: 69 unit tests, including a full trading day in which every unit and every penny is accounted for; the play-through opens the test store and serves over 200 customers by midday.

**Milestone 5: Staff**

* Staff screen (the Staff button in the top bar): your team with role, shift, days off, wage, skill, morale and what each person is doing now; and today's applicants, three for each job, each with their own skill, reliability and asking wage. A new set of applicants arrives every morning.
* Four jobs can be hired now: cashier, shelf stacker, cleaner and manager. The other eight roles of the specification are listed with what they will do and open up with the systems they belong to.
* Shifts: early, day, late, long day, or open to close, and two days off a week, both changeable per person. Staff walk in from the street at the start of their shift and walk out at the end.
* Cashiers: a belted checkout or counter till only opens when a cashier is standing at it. A better cashier scans faster. When a cashier goes on a break or home, the lane closes to new customers and finishes its queue. Self-service checkouts need nobody.
* Shelf stackers: find a shelf that is short and has stock in the warehouse, walk to the nearest storage, carry up to 120 units to the shelf and fill it, oldest stock first. The "Restock" buttons are gone: stock only reaches the shelves in somebody's hands.
* Cleaners: the store gets dirtier with every customer. A cleaner on shift keeps it clean; a dirty store costs satisfaction as customers leave. Cleanliness is shown on the staff screen.
* Managers: with a manager on shift everybody works 10% faster and morale holds up.
* Breaks: after four hours of work, a 30 minute unpaid break, taken at a staff room table if there is one.
* Wages are paid for every minute worked and appear under Wages in the day's ledger. The staff screen shows what a full day costs.
* Morale rises with fair pay, a manager and a staff room, and falls with low pay and long shifts. Someone whose morale stays very low resigns.
* Sickness: each morning an unreliable employee may call in sick and miss the day.
* Pay rise (5%), training (£150, away for a day, returns more skilled) and dismissal, each from the staff screen.
* Staff are drawn in uniform colours by job, and a stacker carries a box while loaded.
* The team, their shifts, morale and cleanliness are saved. Stock in a stacker's hands goes back to the warehouse on saving.
* Tests: 77 unit tests; the play-through hires six people through the staff screen, sees the staffed tills open when the cashiers arrive, the shelves filled by hand and the wages in the ledger.

**Milestone 6: Economy**

* Nine suppliers, all invented: three general wholesalers (a dependable all-rounder, a dearer same-day cash and carry, a cheap but slow and unreliable discounter) and six specialists for dairy, produce, meat and fish, frozen, drinks and bulk ambient goods. Each has its own prices, delivery charge, minimum order, delivery time, reliability and freshness.
* Market screen, Suppliers tab: choose the supplier for each department and see today's market price level and what you pay. A four-week contract (£200) takes 6% off a supplier's prices.
* Orders are no longer instant. Everything ordered from one supplier on one day travels on one lorry, which arrives the next morning (or in three hours, or in two or three days, depending on the supplier). A delivery charge is paid per lorry and a small-order charge if the load is under the supplier's minimum.
* Unreliable suppliers sometimes arrive a day late or deliver short; what is missing is refunded. Short-life food from a low-quality supplier arrives with less life left.
* The lorry is drawn beside the plot while it unloads. Its cases appear at the goods-in point (a new item under External), or at the kerb if you have not placed one, and stay there until somebody puts them away.
* Warehouse assistants (a new job to hire) meet the lorry and carry the delivery to the right kind of storage. With no warehouse assistant on shift, a shelf stacker with nothing to fill does it.
* Wholesale prices move: every department's price level drifts day by day, inflation creeps up, and ten kinds of event change things: dairy shortage, poor harvest, fuel crisis, a supplier going into administration, an inflation jump, extreme weather, the Christmas rush, a heatwave, a product recall and a hauliers' strike. Events raise costs, change footfall, double delivery charges, delay lorries, close a supplier (its pending orders are refunded) or pull a product from your shelves with a refund.
* Events and news tab, and a news line at the bottom of the screen when something happens or a delivery arrives.
* Five competitors (ValueMart, FreshCo, MarketPlus, Budget Foods, Premium Grocers), each with a price level and quality, who run week-long price-cutting campaigns. Your prices against theirs set your share of local shoppers and raise or lower footfall.
* Construction now costs money: floors by the square metre, walls by the metre, doors, windows and equipment at their listed prices, all shown in the build menu. Building is refused if you cannot afford it. Undo refunds in full; removing something later sells it for half. Extra land costs £40 a square metre.
* Daily bills at midnight: ground rent on the plot, business rates on the indoor floor area, gas, electricity and water (more with refrigeration and tills) and insurance on the value of the building.
* Bank loans: four sizes from £10,000 to £100,000, repaid a little every midnight with interest, repayable early, up to £250,000 in all.
* Overdraft and bankruptcy: the bank allows £20,000 overdrawn. Seven midnights beyond that and it calls in the debt; you may start again or carry on in sandbox mode with the debts written off.
* Finance screen: profit and loss (sales, cost of the goods sold, gross profit, every running cost, net profit) and cash flow for today, yesterday, the last 7 and the last 28 days; a balance sheet (cash, stock, building and equipment, loans, net worth); the daily bills; and the loans.
* The top bar shows today's sales and profit. A new game starts with £250,000.
* Sandbox option on the Market screen: instant deliveries.
* Save format version 4 adds suppliers, contracts, deliveries on the way, goods at the delivery point, events, news, competitors and loans. Older saves still load.
* Tests: 91 unit tests; the play-through pays for the store it builds, orders from two suppliers, watches the same-day lorry arrive and the warehouse assistant put the load away, takes a loan, and sees the bills arrive at midnight.

**Milestone 7: Advanced systems**

* A new **Manage** screen (top bar) with five tabs: Needs attention, Opening hours, Offers and sales, Marketing, Research.
* **Alerts.** A button on the top bar counts what needs you (overdraft, breakdowns, no open checkout, unstaffed counters, sold-out shelves, deliveries waiting outside, a dirty store, theft with no guard, unhappy staff) and opens the list.
* **Calendar and opening hours.** The game knows the British year: bank holidays, Easter, Christmas, Valentine's Day, Mother's Day, Halloween, Bonfire Night and more, each with its effect on footfall. Opening and closing hours for Monday to Saturday and for Sunday can be changed. With Sunday trading rules on, a store over 280 m² may open six hours on Sunday between 10:00 and 18:00 and must close on Easter Sunday and Christmas Day; small stores are exempt. The rules can be switched off.
* **Offers.** Any product can go on 10% off, 25% off, half-price clearance, 3 for 2, buy one get one free or a loyalty-card price. Offers pull more shoppers to the product and customers really take the free units.
* **Sales analysis.** Every sale is recorded per product: sold today, the last seven days and all time. The Offers and sales tab lists everything on your shelves with cost, price, recommended price, what customers pay on offer, margin after the offer and seven-day profit.
* **Marketing.** Four advertising campaigns (social media, leaflets, local newspaper, local radio) raise footfall while they run, with diminishing returns when combined.
* **Loyalty card.** Satisfied customers sign up; card holders visit more, earn 1% back in points (a marketing cost at midnight) and get loyalty prices.
* **Research.** Seven projects, one at a time: automatic reordering at 05:00, faster checkouts, efficient refrigeration (30% off cooling bills), scan as you shop, loss prevention, preventive maintenance, loyalty analytics.
* **Serve-over counters.** Meat, fish and deli counters now hold stock, sell at a premium pull, and only serve while their butcher, fishmonger or deli assistant stands behind them.
* **In-store bakery.** A baker at an oven bakes whatever short-life bakery lines the shelves are short of, in batches of 24 every half hour, for about a third of the wholesale cost.
* **Security and theft.** A few customers walk out without paying; the loss is booked as waste. A security guard on duty stops three in four. Shoplifting can be switched off.
* **Age checks.** Alcohol at a self-service till needs a member of staff nearby to approve it, or the sale is refused.
* **Maintenance.** Tills, chillers, freezers and ovens break down now and then. A broken till closes; a broken chiller or freezer spoils its stock after three hours. A red "Out of order" marker hangs over broken equipment. Call an engineer (£180, two hours) or hire a maintenance technician who mends things for nothing. Breakdowns can be switched off.
* **Staff.** Six new jobs: baker, butcher, fishmonger, deli assistant, security guard, maintenance technician. Good staff with a week's service can be promoted to senior (12% more pay, more skill, better morale). Staff book holidays a few days ahead and are away, paid, until they return.
* News lines for breakdowns, repairs, spoiled stock, holidays, finished research and automatic orders.
* Save format version 5 adds offers, sales history, the loyalty scheme, campaigns, research, breakdowns, the sandbox rule switches, seniority and holidays. Older saves still load.
* Tests: 103 unit tests; the play-through staffs a meat counter, bakes, runs offers, a campaign, the loyalty card and research, breaks a chiller and has it mended.

**Milestone 8: Expansion and polish**

* **New store window.** The New button opens the sandbox settings: store name, starting money (£50,000 to £5,000,000), plot of land (32 × 24 m up to 200 × 200 m) and switches for unlimited money, free construction, instant deliveries, shoplifting, equipment breakdowns and Sunday trading rules.
* **Home delivery.** Switch it on in Manage. People order online while the store is open; a delivery driver (a new job) walks the shop picking each order from your shelves, carries it out and is away on the round for 40 minutes. The goods plus a £3.50 delivery charge are paid when it arrives. Orders nobody gets to by midnight are missed and cost reputation. The Home delivery tab lists every order and its state.
* **Staff-only zones.** Customers no longer shop from shelves in areas zoned Warehouse, Staff only, Office or Loading yard.
* **Personal space.** Customers slow down for whoever is just ahead instead of walking through them, so a crowded aisle moves slowly and shoppers remark on it. Nobody can become stuck.
* **Sound.** Button clicks, building, the till, news chimes and alerts, the delivery lorry and a background murmur that grows with the number of customers. Every sound is synthesised by the game at start-up, so there are no audio files. Things you cannot do (such as placing an item where it does not fit) are shown in red with no sound. A Sound button on the bottom bar turns it off, and the choice is remembered.
* **Windows build.** `godot/export_presets.cfg` holds a Windows Desktop preset (64-bit, product data included). Project > Export in Godot, or `godot --headless --path godot --export-release "Windows Desktop" ../build/windows/SupermarketTycoon.exe`, produces a folder that runs without Godot or .NET installed.
* The clock shows the season and any occasion as a tooltip. Drivers wear brown.
* Performance: an hour of game time with 300 customers in a 3,500 m² store of 240 fixtures simulates in well under a second, and a unit test now guards that.
* Save format version 6 adds the home delivery switch and count. Older saves still load.
* Tests: 108 unit tests; the play-through opens the new store window, checks nobody is shopping in the stock room, and follows an online order from the news line to the doorstep.

### Graphics overhaul (after Milestone 8)

A new look for the whole game, with no change to how it plays.

* Lighting: a warm sun with soft shadows, sky-lit shading, contact shadows (SSAO), filmic tone mapping and a gentle glow on lights and screens.
* Surfaces: floors, walls and ground are drawn by shaders that work out the pattern from the position in the world, so there are no textures to tile and nothing to stretch: sheet vinyl laid as 0.5 m tiles, ceramic tiles with grout, wood planks, concrete, paving, tarmac, mown grass; painted plaster with a skirting line, brick in half bond, profiled cladding and blockwork.
* Models: every model is regenerated with chamfered edges and face-weighted normals, so edges catch the light. Wheels, castors, bollards, bins, pots, posts and the mixer bowl are round. Plants have foliage. The lorry has round wheels, mirrors, a bumper and a wind deflector.
* People: customers and staff are one shared figure (`Assets/Models/Characters/person.glb`) with legs, arms, hair and shoes, drawn by `person.gdshader`. Each person has their own top, trousers, skin and hair colour and their own build, and their legs and arms swing in step with how far they actually move. Staff wear their uniform colour with a tabard and hold their arms out when carrying a box.
* Products: packs are drawn by shape as well as size and colour: bottles, cans, jars, tubs, bags, trays, loose produce and printed boxes (`Assets/Models/Products`, `product.gdshader`), each with a label. Only the two rows a shopper can see get the full shape.
* A gallery mode for judging the look: `godot --path godot -- --smoke-test --keep-save` leaves a busy store in a spare save slot, then `godot --path godot -- --gallery=folder` photographs it from ten set views.
* `--plain-render` turns the screen-space effects off for automated runs without a graphics card.

### Release polish (version 1.0)

A review of the whole game, then everything it showed was missing or rough.

* **Made-up brands and printed packaging.** All 734 products have their own printed label: brand name, product name, colours, a picture and small print. There are 37 pack shapes (bottles, cans, tins, jars, cartons, tubs, pouches, trays, loaves, egg boxes, multipacks, loose produce and more). The same artwork is shown on the shelves, in the shelf planner and in the products screen. Brand names that sounded too close to real ones were changed.
* **People** have faces, bending knees and elbows, eight hair styles, skirts, jackets, caps, glasses and beards. Shoppers carry a basket or push a trolley that fills up with what they buy, and arrive from several points along the edge of the plot rather than in single file.
* **The town.** Streets with traffic that keeps left, houses, gardens, hedges, trees and street lamps surround the plot. Cars park in car park zones, about one for every two shoppers, and leave bays clear where people walk. Lorries drive in and out.
* **Day and night.** The sun follows the clock; after dark the shop lights, street lamps and windows light the scene. It can be turned off in Settings.
* **Automatic doors** slide open for people.
* **Title screen** over a live store, with Continue, New store, Load, How to play and Settings.
* **A ready-built store.** A new game can start with a stocked and staffed convenience store, or an empty plot.
* **Getting started** list on an empty plot, which ticks off each step as you do it and says what to click next.
* **Pause menu** (Esc), and **Settings** for full screen, vertical sync, interface size, graphics quality, day and night, music, effects and shop sounds, and autosave. They are remembered between sessions.
* **Autosave** every few minutes and when the window is closed, in a slot of its own.
* **Music** and shop ambience, made by the game itself.
* **Interface:** one theme and typeface (Inter), icon, splash screen, and toolbars and panels that fit any window size and interface size. The grid shows only while you build (G changes that).
* **Balance:** store capacity, storage and running costs were adjusted so that a well-run small store makes a sensible profit.
* **Tests:** 115 unit tests; the play-through has a new part for all of the above, which can be run alone with `--part=release`.

## In progress

Nothing. What remains is listed under Known limitations.

## Outstanding bugs

None known.

## Known limitations

* Automated testing runs on Linux with a software renderer. The Windows build is made there too: the .exe has not been started on a Windows PC, and the frame rate has not been measured on a real graphics card.
* The brand names are invented and were checked with quick web searches only. That is not a trademark clearance, which is needed before selling the game.
* All models, labels, sounds and music are generated by scripts. The look is clean and stylised rather than hand-sculpted; a hand-modelled asset replaces a generated one file by file.
* Floor and wall patterns are worked out by shaders, so they are regular: no dirt, wear or decals.
* Single-storey only.
* Multi-select and copy and paste cover equipment only. To copy floors, walls, doors and windows as well, save a blueprint.
* The blueprint preview shows the outline, walls and equipment but only checks the plot edge and existing equipment; any other clash is reported when you click.
* A store started on an empty plot has no staff. Until you hire a cashier only self-service checkouts work, and until you hire a shelf stacker nothing moves from the warehouse to the shelves.
* Home delivery has no van on screen: the driver walks to the edge of the plot and is away for a fixed 40 minutes. Online orders in progress are not saved.
* Staff cannot be clicked on the shop floor yet; everything about them is on the staff screen.
* Customers slow for one another but can still overlap briefly when passing, and several can stand at the same shelf (they are drawn slightly apart).
* Staff-only zones stop customers shopping there, but a customer's route may still cut through one if it is the shortest way.
* Customers who are in the store when you save are not in the save; their baskets go back into stock. Loading starts with an empty shop floor.
* People do not reach for shelves or sit down. Formal complaints are not modelled beyond what customers say and the reputation score.
* Opening hours are in whole hours, one set for Monday to Saturday and one for Sunday.
* Goods wait at the delivery point without spoiling.
* Suppliers and events are defined in code (`Economy/Market.cs`), not yet in data files.
* Competitors are a price level and a quality rating; they have no stores on a map.
* Repainting a wall face or changing a floor finish charges only the difference in price. Zones and blueprints of things you cannot afford are refused whole.
* Offers are set product by product on the Manage screen; there is no multi-select or scheduled end date. Campaigns, research projects and the calendar are defined in code, not yet in data files.
* Shoplifters are ordinary customers who leave without paying; there is no chase or CCTV equipment. The guard works anywhere in the store.
* Fish and deli counters work like the meat counter. Prep tables and mixers are still decorative, and baking needs only a baker and an oven.
* Cars are scenery: they follow how busy the store is, and customers do not get in and out of them.
* Moving a shelf unit keeps its stock on it. Deleting one returns the stock to the warehouse even if storage is full.
* Only the staff-only kinds of zone change behaviour; the others are labels.
* The wall above a door or below a window takes the finish of the side facing the camera.
* The clipboard is kept only while the game is running.
* Expanding the plot cannot be undone and clears the undo history.
* Staff rooms, lockers, offices and customer facilities can be placed but do nothing yet.
* A partition between two indoor rooms is centred on its grid line, so it takes 6 cm from each room.
* Saves made before the equipment was resized (20 December) lose their equipment on loading, because the item ids changed.
* The belted checkout has no rear access zone, so a cashier position can be walled in. Such a till simply never opens.
* Rotation is in 90° steps for everything. Finer rotation for decorations comes with the decorations category.
* Floor and wall meshes are rebuilt whole when changed. This is instant at current plot sizes and will be chunked for hypermarket-scale plots.

## Next development steps

A play-test on Windows and fixes from it; measuring the frame rate on ordinary graphics cards; a trademark check of the brand names; then, for later versions, hand-modelled hero assets, a home delivery van and multi-storey buildings.

## How to run

1. Install **Godot 4.8 (.NET version)** and the **.NET 10 SDK**.
2. Open `godot/project.godot` in Godot and wait for the import to finish.
3. Click **Build** (the hammer, top right), then press **F5**.

## How to test

```
dotnet test src/SupermarketTycoon.Core.Tests
godot --path godot -- --smoke-test --screenshots=screenshots
```

Add `--part=release` or `--part=main` to run half of the play-through. Without a graphics card also add `--plain-render`; it then takes about ten minutes. For pictures of the look: `godot --path godot -- --gallery=folder --gallery-starter [--gallery-menus] [--only=night_store,day_aisle]`.

## How to make a Windows build

Install the export templates once (Editor > Manage Export Templates in Godot), then either use Project > Export > Windows Desktop > Export Project, or run:

```
godot --headless --path godot --export-release "Windows Desktop" ../build/windows/SupermarketTycoon.exe
```

Share the whole `build/windows` folder: the `.exe`, the `.pck` and the `data_SupermarketTycoon_windows_x86_64` folder must stay together.
