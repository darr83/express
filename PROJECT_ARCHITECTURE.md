# Supermarket Tycoon: Project Architecture

Status: **agreed 20 December 2026**. Kept up to date alongside `DEVELOPMENT_STATUS.md`. Section 12 lists what exists in code today; sections 1 to 11 are the design for the whole game.

Engine: Godot 4.8 (.NET edition) · Language: C# only, .NET 10 (required by Godot 4.8) · Art: Blender → GLB · Target: Windows PC

---

## 0. Guiding principles

1. **The simulation is a plain C# library that knows nothing about Godot.** It owns all game state and rules. Godot renders it, feeds it player input, and plays sounds. This is the single most important decision: it keeps sim and presentation separate (rule 13), lets the simulation run faster than the frame rate at 8x speed, makes save/load a matter of serialising one object graph, and lets us unit-test the economy, stock, customers and staff with `dotnet test`, with no editor needed.
2. **Everything that is content is data.** Products, equipment, departments, suppliers, staff roles, market events, research nodes, holidays and competitors live in data files. Adding the 3,000th product, or a new freezer, never touches code.
3. **Fixed-step, deterministic simulation.** The sim advances in fixed ticks with a seeded random number generator, so bugs are reproducible and saves are consistent.
4. **Commands in, events out.** The player and UI change the world only through commands (which gives undo/redo and validation for free). The sim reports changes through events, which the view and UI listen to.
5. **Performance by design.** Dense arrays and integer ids in hot paths, simulation levels of detail, MultiMesh instancing for repeated objects, and no per-frame allocation in the tick loop.

---

## 1. Technical architecture

### 1.1 Layers

```
┌───────────────────────────────────────────────────────────────┐
│ PRESENTATION (Godot, C#)                                      │
│  Views: BuildingView, FixtureView, ProductShelfRenderer,      │
│         AgentView (customers/staff/vehicles), Overlays        │
│  UI: HUD, menus, dashboards, inspectors (Godot Control nodes) │
│  Input: CameraRig, BuildTool state machine, SelectionTool     │
├───────────────────────────────────────────────────────────────┤
│ BRIDGE (Godot, C#)                                            │
│  GameRoot (single autoload) — owns SimulationHost,            │
│  runs ticks from _Process, forwards sim events to views,      │
│  converts grid ↔ world coordinates                            │
├───────────────────────────────────────────────────────────────┤
│ SIMULATION CORE (pure C# class library, no Godot reference)   │
│  World state + managers/systems + commands + events           │
├───────────────────────────────────────────────────────────────┤
│ DATA (JSON + Godot Resources)                                 │
│  Definitions loaded once into immutable registries            │
└───────────────────────────────────────────────────────────────┘
```

### 1.2 Solution layout

| Project | Type | References | Purpose |
|---|---|---|---|
| `SupermarketTycoon.Core` | .NET class library | none (BCL only) | All game rules and state. |
| `SupermarketTycoon.Core.Tests` | xUnit | Core | Unit and soak tests for the simulation. |
| `SupermarketTycoon` (Godot project) | Godot .NET | Core | Presentation, input, UI, asset loading. |

The Godot `.csproj` references `Core` as a project reference, so a single build compiles both.

### 1.3 Managers

The spec's manager list maps onto the core like this. Managers are **plain C# classes owned by a `Simulation` object**, not a dozen Godot autoloads. Only `GameRoot` is an autoload. This avoids hidden global state and initialisation-order bugs.

| Spec manager | Lives in | Responsibility |
|---|---|---|
| GameManager | Core `Simulation` + Godot `GameRoot` | Composition root, owns every system, game mode and sandbox settings, tick loop. |
| TimeManager | Core `TimeSystem` | Calendar, clock, speed, scheduled callbacks, trading hours. |
| ConstructionManager | Core `ConstructionSystem` | Validates and applies build commands; undo/redo stack; blueprints. |
| BuildingManager | Core `BuildingModel` | Floors, walls, openings, rooms, placed objects, occupancy grid. |
| ProductDatabase | Core `ProductCatalog` | Immutable product hierarchy and SKUs, loaded from data. |
| InventoryManager | Core `InventorySystem` | Stock lots in every location, transfers, expiry, waste, shrinkage. |
| SupplierManager | Core `SupplierSystem` | Suppliers, contracts, orders, delivery scheduling. |
| MarketManager | Core `MarketSystem` | Commodity indices, wholesale prices, weather, market events. |
| EconomyManager | Core `DemandSystem` + `CompetitorSystem` | Town catchment, customer demand, competitor chains. |
| FinanceManager | Core `FinanceSystem` | Double-entry ledger, reports, loans, bankruptcy. |
| CustomerManager | Core `CustomerSystem` | Customer spawning, decisions, journeys, satisfaction. |
| StaffManager | Core `StaffSystem` + `TaskBoard` | Employees, shifts, job tasks, AI. |
| ReputationManager | Core `ReputationSystem` | Reputation components, complaints, marketing effects. |
| ResearchManager | Core `ResearchSystem` | Research tree, unlocks, modifiers. |
| SaveManager | Core `SaveSystem` + Godot `SaveSlotService` | Serialise and version the world; slot files on disk. |
| UIManager | Godot `UIRoot` | Screens, panels, modal stack, notifications. |

Additional core systems that the spec implies: `NavigationSystem` (grid pathfinding), `PricingSystem` (price rules, promotions), `MerchandisingSystem` (shelf allocations and placement effects), `ProductionSystem` (bakery and fresh counters), `LogisticsSystem` (vehicles, bays, unloading), `CheckoutSystem` (tills, self-checkout, scan-as-you-shop), `EventBus`.

### 1.4 The tick loop

* **Simulation tick:** fixed 10 ticks per in-game minute (configurable). Each system has an update cadence: movement every tick, customer decisions every few ticks, inventory expiry every in-game hour, market prices once per in-game day, finance close at end of day.
* **Time speed:** 1x/2x/4x/8x just changes how many ticks run per real second. `GameRoot._Process` accumulates real time and runs as many ticks as are owed, with a per-frame cap so a slow frame degrades speed rather than freezing.
* **Default pace (tunable):** at 1x, one in-game minute = 1 real second, so a store day from 06:00 to 23:00 takes about 17 minutes. Overnight can be fast-forwarded automatically when the store is closed.
* **Rendering** interpolates agent positions between the last two ticks for smooth movement at any speed.

### 1.5 Commands and events

```csharp
public interface IGameCommand {
    ValidationResult Validate(Simulation sim);
    void Execute(Simulation sim);
    void Undo(Simulation sim);            // construction commands only
}
```

* UI and tools create commands (`PlaceObjectCommand`, `SetShelfAllocationCommand`, `SetPriceCommand`, `HireEmployeeCommand`…) and submit them to `Simulation.Submit()`. Commands run at the start of the next tick, never mid-tick.
* Systems publish typed events through `EventBus` (`ObjectPlaced`, `StockDepleted`, `CustomerComplaint`, `DayEnded`…). Views and UI subscribe. Events are queued and dispatched once per frame on the Godot side, so a burst of 500 events costs one dispatch pass.

### 1.6 How the systems interact (the core loop)

```
MarketSystem ──daily wholesale prices──▶ SupplierSystem ──deliveries──▶ LogisticsSystem
      ▲                                        │                              │ vehicle at bay
      │ commodity shocks, weather              │ invoices                     ▼
      │                                        ▼                       StaffSystem (unload, check,
  Calendar/Weather ──seasonal demand──▶ DemandSystem                    put away, replenish)
                                          │  footfall & basket                │
  CompetitorSystem ──price comparison──▶  │  composition                      ▼
                                          ▼                           InventorySystem (lots move:
  ReputationSystem ◀──satisfaction── CustomerSystem ──purchases──▶     bay → warehouse → shelf → basket)
         │                                │                                   │
         └──footfall modifier─────────────┘                                   │
                                          ▼                                   ▼
                                    CheckoutSystem ──sales──▶ FinanceSystem ◀── wages, energy, rent,
                                                                              waste, loan interest
  ConstructionSystem/BuildingModel ── layout, fixtures, nav grid ──▶ everything that moves
  ResearchSystem ── modifiers & unlocks ──▶ every system that reads ModifierStack
```

All numerical tuning (prices, speeds, multipliers) flows through a shared `ModifierStack`, so research, sandbox settings, events and difficulty all adjust the same values in one consistent way.

---

## 2. Godot project folder structure

```
SupermarketTycoon/                      ← repository root
├─ PROJECT_ARCHITECTURE.md
├─ DEVELOPMENT_STATUS.md
├─ README.md
├─ .gitattributes  .gitignore
├─ src/
│  ├─ SupermarketTycoon.Core/           ← pure C# simulation
│  │  ├─ Simulation.cs  GameSettings.cs  SandboxSettings.cs
│  │  ├─ Common/        (GridPos, Money, Ids, DeterministicRandom, ModifierStack, EventBus)
│  │  ├─ Time/          (GameClock, Calendar, UkHolidays, TradingRules)
│  │  ├─ Building/      (BuildingModel, FloorLayer, WallGraph, Opening, PlacedObject, OccupancyGrid, Rooms)
│  │  ├─ Construction/  (Commands/, PlacementValidator, UndoStack, Blueprint)
│  │  ├─ Definitions/   (EquipmentDef, ProductDef, DepartmentDef, SupplierDef, StaffRoleDef, …, Registries)
│  │  ├─ Products/      (ProductCatalog, Sku, Hierarchy)
│  │  ├─ Merchandising/ (ShelfAllocation, Facing, PlacementEffects)
│  │  ├─ Inventory/     (StockLot, StockLocation, InventorySystem, Waste, Shrinkage)
│  │  ├─ Market/        (CommodityIndex, MarketSystem, Weather, MarketEvents)
│  │  ├─ Suppliers/     Logistics/  Pricing/  Finance/  Competitors/  Demand/
│  │  ├─ Agents/        (AgentStore, Navigation/, Customers/, Staff/, Tasks/)
│  │  ├─ Production/    Checkout/  Reputation/  Research/
│  │  └─ Persistence/   (SaveSystem, SaveDto/, Migrations/)
│  └─ SupermarketTycoon.Core.Tests/
├─ godot/                               ← Godot project (project.godot lives here)
│  ├─ project.godot  SupermarketTycoon.csproj  SupermarketTycoon.sln   ← the game and Core (tests are built separately)
│  ├─ Scripts/
│  │  ├─ Bridge/        (GameRoot, SimulationHost, CoordinateMapper, EventDispatcher)
│  │  ├─ Camera/        (IsometricCameraRig, CameraInput, CutawayController)
│  │  ├─ Build/         (BuildToolController, tools per category, PlacementPreview, SelectionController)
│  │  ├─ Views/         (BuildingView, WallView, FloorView, FixtureView, ShelfProductRenderer, AgentViews)
│  │  ├─ UI/            (UIRoot, Hud/, Menus/, Panels/, Dashboards/, Widgets/)
│  │  ├─ Assets/        (AssetRegistry, ModelLibrary, MaterialLibrary)
│  │  └─ Persistence/   (SaveSlotService)
│  ├─ Scenes/           (Main.tscn, World.tscn, UI/*.tscn, Fixtures/*.tscn wrappers)
│  ├─ Data/
│  │  ├─ Equipment/     (*.tres EquipmentDefinition resources, one per item)
│  │  ├─ Products/      (one JSON file per department: soft_drinks.json, alcohol.json, …)
│  │  ├─ Hierarchy/     (departments.json → categories → subgroups)
│  │  ├─ Suppliers/  StaffRoles/  MarketEvents/  Commodities/  Research/  Competitors/  Calendar/
│  │  └─ Brands/        (fictional brands)
│  ├─ Assets/
│  │  ├─ Models/        (GLB exports, mirrored from Blender folder layout)
│  │  ├─ Materials/     (shared .tres StandardMaterial3D / ShaderMaterial)
│  │  ├─ Textures/  Shaders/  Audio/  Fonts/  UI/
│  └─ Tests/            (scene-level smoke tests, run headless)
└─ art/                                 ← source art, not imported by Godot
   └─ Blender/
      ├─ Buildings/ Shelving/ Refrigeration/ Checkout/ Products/
      ├─ Characters/ Vehicles/ Warehouse/ Decorations/ Departments/
      ├─ _Library/      (shared materials, trim sheets, rigs)
      └─ _Scripts/      (Blender Python: batch export, validation, parametric generators)
```

The spec's `Assets/Blender` and `Assets/Exports` split is kept, but the `.blend` sources sit **outside** the Godot project folder (`art/Blender/`) and exports go to `godot/Assets/Models/<same category>/`. If `.blend` files were inside the Godot folder, Godot would try to import them itself, which needs Blender installed on every machine and slows imports.

---

## 3. Isometric camera and coordinate system

### 3.1 World units

* **1 Godot unit = 1 metre.** Y is up. Blender is set to metric, unit scale 1.0, so models arrive at true scale.
* **Fine grid: 0.25 m.** This is the resolution of the occupancy grids, kept for small items later.
* **Placement grid: 0.5 m.** Equipment snaps to every second cell, every footprint is a multiple of 0.5 m, and widths are whole metres (1 m gondola and chiller bays), so runs of equipment fill a wall exactly and line up with the visible grid.
* **Walls are drawn outside the room.** In the simulation a wall is on the grid line between two tiles. When drawn, a wall with indoor floor on one side only stands wholly on the other side of the line, so rooms keep their full size and equipment sits flush against the wall. Partitions with indoor floor on both sides are centred on the line. Outdoor surfaces (paving, tarmac) count as outside. See `WallGeometry`.
* **Major grid: 1.0 m.** Floors are laid in 1 m tiles. Walls run along the 1 m grid lines in 1 m segments.
* **Levels:** the building is a single storey for now. Upper floors are planned for Milestone 8 and will arrive with a save-format migration.

```csharp
public readonly record struct CellPos(int X, int Z);                // a 0.25 m cell
public readonly record struct TilePos(int X, int Z);                // a 1 m floor tile
public readonly record struct EdgePos(int X, int Z, EdgeAxis Axis); // a 1 m wall segment on a grid line
public enum Rotation : byte { R0, R90, R180, R270 }                 // front faces +Z, +X, -Z, -X
```

* Simulation stores **integer grid coordinates** only. Agents moving through the store use `float` metres in sim space (x, z), but anything placed is integer. This avoids floating-point drift in saves.
* `CoordinateMapper` in the bridge is the only place that converts grid ↔ Godot world positions.
* Objects that need finer rotation (decorations, promotional stands, some displays) store an extra `float FreeYaw` and use their bounding box for collision, rather than the cell footprint mask.

### 3.2 Camera rig

```
CameraRig (Node3D)           ← position = focus point on ground; handles pan
 └─ Yaw (Node3D)             ← rotation Y = 45° + n×90°
     └─ Pitch (Node3D)       ← rotation X = −30°  (classic "game isometric", 2:1 dimetric)
         └─ Camera3D         ← Projection = Orthogonal, offset back along local Z by ~100 m
```

* **Projection:** `Camera3D.Projection = Orthogonal`. Zoom = changing `Camera3D.Size` (visible height in metres), clamped from about 6 m (close-up on a shelf) to 150 m (whole hypermarket plot), smoothed with exponential easing.
* **Angle:** pitch −30° with yaw 45°. The angle is fixed, as the spec asks. Rotating in 90° steps (Q/E) is offered because in a walled interior the player will otherwise be unable to see behind fixtures; it can be disabled in settings.
* **Pan:** WASD/arrow keys, screen-edge scrolling (optional), middle-mouse drag, right-mouse drag. Movement is in camera-relative ground directions and clamped to the plot bounds.
* **Near/far:** the camera sits far back with a generous far plane; since it is orthographic, distance doesn't change apparent size, so this only avoids clipping.
* **Mouse picking:** a ray from `Camera3D.ProjectRayOrigin/Normal` intersected with the plane `y = level × 4.0` gives the ground point without physics; snapping then rounds to the grid. Physics raycasts are used only to pick objects (collision shapes on fixtures).

### 3.3 Seeing inside the store

* **Wall cutaway modes:** Walls Up / Cutaway (default) / Walls Down, toggled with a key and HUD button.
  * In Cutaway, wall segments whose outward normal faces the camera (computed from the current yaw) render as a 0.3 m stub, while the others stay full height. Doors and windows on cut walls show their frame only.
  * A `CutawayController` also fades walls inside a screen-space ellipse around the mouse cursor, for the occasional internal wall that hides something.
* **Layers:** ceilings, roof, lighting fixtures, external props and overlays each have their own `VisualInstance3D.Layers` bit. The camera's `CullMask` toggles them. Ceilings are hidden by default.
* **Overlays** (later milestones): heatmaps for footfall, sales density, cleanliness, temperature, drawn as a single texture-projected decal over the floor.

---

## 4. Blender → Godot workflow

### 4.1 Authoring standards (checked by a Blender validation script)

| Rule | Standard |
|---|---|
| Units | Metric, unit scale 1.0, model at real size. A 2 m drinks chiller is 2 m tall. |
| Up/forward | Blender +Z up. The **front of every object faces Blender −Y**. The glTF exporter converts to Godot Y-up, where the front faces +Z. Godot rotation `R0` = front facing +Z. |
| Origin | At floor level, at the **centre of the footprint**, for every asset. Rotation then never shifts the model, and the game places it at the centre of its rotated footprint. Wall segments and doors have their origin at the middle of the wall edge they sit on. |
| Footprint | Grid objects are exact multiples of 0.5 m, with whole-metre widths. A custom property `footprint = "5x3"` (cells) is stored on the root object and exported into glTF extras. |
| Transforms | Applied (scale 1, rotation 0) before export. |
| Naming | `SM_<Category>_<Name>` for meshes, `M_<Name>` for materials. Example: `SM_Refrigeration_ChillerMultideck_1000`. |
| Collision | A simplified mesh named with Godot's import suffix `-convcolonly` (convex) or `-colonly` (trimesh). Never the render mesh. |
| Poly budget | Products ≤ 300 tris; small fixtures ≤ 3k; large fixtures ≤ 10k; characters ≤ 8k with LODs generated by Godot. |
| UVs | UV0 for textures; trim sheets and a shared atlas wherever possible. |
| Materials | From a shared library `.blend` (`_Library/Materials.blend`). Few, reused materials; colour variation via vertex colour or per-instance shader parameters, not new materials. |
| Attach points | Empties named `ATTACH_Shelf_0..n`, `ATTACH_Customer`, `ATTACH_Staff`, `ATTACH_Door` mark shelf surfaces, interaction spots and door swings. They export as `Node3D`s, and the game reads them to know where products sit and where people stand. |

### 4.2 Pipeline

1. Model in `art/Blender/<Category>/<Asset>.blend`.
2. Export GLB to `godot/Assets/Models/<Category>/<Asset>.glb` with apply-modifiers, +Y up and custom properties on. The placeholder generator (4.3) does the validation and export itself; a batch `export_all.py` for hand-made files comes with the first hand-made asset.
3. Godot imports the GLB using **import presets** per category (`.import` defaults): generate LODs, shadow meshes, light baking off, physics from `-col` meshes.
4. Each GLB is wrapped in a small `.tscn` (an "inherited scene" or a scene instancing the GLB) in `Scenes/Fixtures/`. Game data references **the wrapper**, never the GLB directly, so re-exporting a model never breaks references or overrides.
5. An `EquipmentDefinition` resource (`Data/Equipment/*.tres`) points to the wrapper scene and holds gameplay data: id, category, cost, footprint, power usage, shelf count, temperature class, staff required, research unlock, and so on.

### 4.3 Placeholder art for early milestones

So that the game is playable before hand-modelled art exists, a **parametric Blender Python generator** (`art/Blender/_Scripts/generate_placeholders.py`, run with `blender -b --factory-startup -P art/Blender/_Scripts/generate_placeholders.py`) produces clean, correctly-scaled, correctly-pivoted low-poly models for walls, doors, gondolas, chillers, freezers and checkouts. They follow every rule above, so swapping in hand-made art later is a re-export, not a code change.

The generator has since grown into the art pipeline for the whole game. Its `MeshBuilder` gives every box a chamfer and the finished mesh face-weighted normals, has cylinders, lofted round forms and rounded blobs, and nudges each box a fraction of a millimetre so two never share a face. It also builds the shared person figure and the pack shapes for products; those mark their parts through UVs that the `person.gdshader` and `product.gdshader` shaders read, so one MultiMesh draws a crowd or a shelf of stock with per-instance colours. Floors, walls and ground get their patterns from world-space shaders (`grid_surface.gdshader`, `wall_surface.gdshader`), chosen per tile or wall face through MultiMesh custom data.

### 4.4 Products at scale

A full hypermarket can show 50,000+ individual product items on shelves. They cannot be individual nodes.

* Each **package type** (can, 500 ml bottle, 2 l bottle, carton, tin, jar, box S/M/L, bag, tray…) is one small mesh.
* Product looks come from a **label atlas** texture plus per-instance custom data (atlas index, tint, scale) in a `MultiMeshInstance3D`.
* One MultiMesh per package type per **store chunk** (e.g. 16 × 16 m), rebuilt only when that chunk's shelves change. This keeps draw calls in the low hundreds.
* When zoomed far out, shelves switch to a "filled shelf" impostor (a single textured box showing fill level), and individual items are hidden.

---

## 5. Construction system

### 5.1 Building model (simulation side)

```
BuildingModel
 ├─ Plot              bounds, buildable mask, external zones
 ├─ Floor             dense ushort array: floor material per 1 m tile (0 = none)
 ├─ Walls             Dictionary<EdgePos, WallSegment{ material }>  (separate inner/outer finishes: Milestone 2)
 ├─ Openings          doors/windows attached to wall segments (id, def, edges spanned, swing side)
 ├─ PlacedObjects     Dictionary<ObjectId, PlacedObject{ defId, GridPos, Rotation, FreeYaw?, state }>
 ├─ Occupancy grids   per 0.25 m cell: object id, access-zone count, doorway-zone count
 ├─ Rooms             derived by flood fill inside walls (shop floor, warehouse, staff room, toilets…)
 └─ Zones             player-painted zones: department areas, staff-only, external parking, loading yard
```

* **Floors** are one dense array per level: fast to edit and tiny to save.
* **Walls** sit on grid lines (edges), not cells. This is how The Sims and Planet Coaster style builders avoid "thick wall" problems. A wall stroke from A to B splits into 1 m segments, each independently removable and able to host a door or window.
* **Rooms** are recomputed only when walls change, by flood fill. Rooms get a type from the player or from their contents (a room with an oven and preparation tables is a bakery).

### 5.2 Placement and validation

`PlacementValidator` checks, in order:

1. Inside plot and buildable area.
2. Footprint cells free in `OccupancyGrid` (footprint mask rotated by `Rotation`).
3. **Clearance cells**: every fixture definition declares an access zone in front of it (e.g. 1.2 m aisle in front of a gondola, a queue lane behind a till). They can overlap other clearance zones but not solid objects. This is what stops players from building unreachable shelves.
4. Context rules from the definition: needs a wall behind (wall-mounted units), needs to be in a wall (doors and windows), needs a floor, needs indoor/outdoor, needs a room type (oven inside bakery), needs a power-capable floor, and so on.
5. Research/sandbox restrictions and cost.

The result is a `ValidationResult` with the reason for any failure, which drives the red/green placement preview and its tooltip.

### 5.3 Tools (presentation side)

`BuildToolController` is a state machine with one tool active at a time: `FloorPaintTool`, `WallTool` (drag to draw lines, drag rectangle to draw rooms), `OpeningTool`, `ObjectPlaceTool`, `SelectTool`, `ZoneTool`, `DemolishTool`, `BlueprintTool`.

* **Preview:** a ghost instance of the wrapper scene with a translucent override material (green valid / red invalid), plus highlighted footprint and clearance cells.
* **Rotation:** R / Shift+R rotate 90°. Objects flagged `AllowsFreeRotation` rotate in 15° steps with Ctrl held.
* **Move, duplicate, delete, multi-select (box and shift-click), highlight** all go through `SelectTool`.
* **Undo/redo:** every build action is a command with `Undo()`. Multi-step drags are wrapped in a `CompositeCommand` so one Ctrl+Z undoes one drag. History depth 200.
* **Copy/paste and blueprints:** a selection serialises to a `Blueprint` (floors, walls, openings and objects with coordinates relative to the selection's corner). Paste uses the same placement preview and rotates the whole blueprint. Blueprints save as files in the user data folder, so room designs can be reused across saves.

### 5.4 Rendering the building

* Floors: one MultiMesh for all tiles, coloured per instance (one draw call).
* Walls: one MultiMesh of the 1 m wall segment, coloured per instance; cut-away walls are the same mesh scaled down to a stub.
* Fixtures: normal scene instances (hundreds, not tens of thousands, so this is fine).
* Today each MultiMesh is rebuilt whole when its data changes, at most once per frame. Splitting them into chunks, so only the touched chunk is rebuilt, is planned for when plots grow in Milestone 8; textured materials will bring one MultiMesh per material.

### 5.5 Construction categories

The spec's 12 categories map directly to `EquipmentDefinition.Category`; the build menu is generated from the definitions, so adding a new item appears in the menu automatically.

---

## 6. Product database architecture

### 6.1 Hierarchy

```
Department  (e.g. DRINKS)
 └─ Category    (SOFT_DRINKS)
     └─ Subgroup    (COLA)
         └─ ProductLine   (Fizzco Cola — brand + recipe, shared demand traits)
             └─ Sku (variant)  (Fizzco Cola 500ml bottle — the stocked, priced, shelved unit)
```

The spec's four levels (Department → Category → Subgroup → Product) are kept. **ProductLine** is a grouping inside the subgroup so that "Cola 330ml can" and "Cola 2l bottle" share brand appeal and substitution rules while each **Sku** has its own price, cost, dimensions and stock, as section 6 of the spec requires.

> Note on the spec's department list: the 20 numbered departments mix Department and Category level (e.g. "Soft Drinks" and "Alcohol" are both under a natural "Drinks" department). I propose keeping the player-facing list exactly as written (20 departments), and treating the spec's subgroup lists as subgroups, with one category per department where the spec gives none (Fruit & Veg gets two: Fruit and Vegetables). We can regroup later in data without code changes.

### 6.2 Data format

Products are **JSON files per department**, not one Godot `.tres` per product. Thousands of `.tres` files are slow to load and painful to edit; JSON is easy to generate, diff and validate, and could later be produced from a spreadsheet.

```jsonc
// Data/Products/soft_drinks.json
{
  "department": "SOFT_DRINKS",
  "lines": [
    {
      "id": "fizzco_cola",
      "subgroup": "COLA",
      "brand": "fizzco",               // → Data/Brands/brands.json (tier: Budget/Standard/Premium own-brand, Branded)
      "storage": "Ambient",           // Ambient | Chilled | Frozen | Fresh
      "baseDemand": 1.0,
      "quality": 0.72,
      "commodityExposure": { "sugar": 0.25, "aluminium": 0.15, "energy": 0.1, "transport": 0.1 },
      "variants": [
        { "sku": "fizzco_cola_330_can", "barcode": "auto", "package": "can_330",
          "size": "330ml", "dims_mm": [66,115,66], "caseSize": 24,
          "baseCost": 0.38, "rrp": 0.85, "shelfLifeDays": 270, "ageRestricted": false },
        { "sku": "fizzco_cola_2000_btl", "package": "bottle_2000", "size": "2L",
          "dims_mm": [105,325,105], "caseSize": 6, "baseCost": 0.95, "rrp": 1.95, "shelfLifeDays": 180 }
      ]
    }
  ]
}
```

* **Barcodes:** generated as valid EAN-13 numbers in a fictional range with correct check digits, unless given explicitly.
* **Package types** (`Data/Products/package_types.json`) define the 3D mesh, default dimensions and how items stack.
* **Fields from spec section 6** split into **static** (definition data: id, barcode, name, brand, hierarchy, package, size, dimensions, model ref, storage, shelf life, base cost, quality, base demand) and **dynamic** (game state: current wholesale price, retail price, margin, supplier, popularity, reorder threshold, min/max stock). Static data never goes in save files; dynamic data always does.

### 6.3 Runtime representation

* At load, `ProductCatalog` validates every file (unknown subgroup, duplicate id, bad dimensions → clear error with file and line), then assigns each SKU a dense `int` index.
* Hot data for simulation is held as **struct-of-arrays** indexed by SKU index (`float[] RetailPrice`, `float[] Popularity`, `int[] WarehouseQty` …). Customers deciding between 40 colas then touch a few cache lines instead of chasing 40 objects.
* Save files store **string SKU ids** (stable across versions); indices are rebuilt on load.

### 6.4 Merchandising

```
Fixture (placed object with shelves from its definition)
 └─ ShelfLevel  (height, depth, width, temperature class, eye-level band)
     └─ Allocation  — either a Subgroup (auto-fill with SKUs the player stocks) or explicit SKU facings
         └─ Facing { skuIndex, facings (items wide), depth capacity (computed from dims), qty on shelf, price label }
```

* Capacity is computed from the SKU's real dimensions and the shelf's real dimensions, which is why the spec's realistic dimensions matter.
* **Placement effects** (data-driven multipliers): eye level 1.2–1.5 m bonus, bottom shelf penalty, end-of-aisle and promotional stands boost impulse, gaps and empty facings penalise the subgroup, adjacency effects (e.g. crisps near beer).

### 6.5 Inventory

Stock is tracked as **lots** (`StockLot { sku, qty, expiryDate, location }`) so that expiry, FIFO rotation, reduced-to-clear and waste are real, not faked. Locations are: in transit, delivery bay, warehouse slot, roll cage/staff carrying, shelf facing, customer basket. `InventorySystem` is the only thing allowed to move stock, and every move is logged into daily aggregates for reports and shrinkage.

---

## 7. Customer AI architecture

### 7.1 Three scales of simulation

1. **Town (abstract).** A catchment of population zones around the store with demographics. Each in-game day the `DemandSystem` estimates how many shopping trips each zone makes, and a store-choice model splits them between the player's store and competitors (see section 9). No agents exist yet.
2. **Arrivals.** Trips allocated to the player's store become customer agents spawned over the day according to time-of-day curves (morning commuters, lunch rush, evening peak, weekend family shop), by car (car park) or on foot.
3. **In-store agents.** A customer is an entity in `AgentStore` with persona data and a state machine.

### 7.2 Customer data

Persona types (bargain hunter, weekly shopper, convenience, premium, brand-loyal, budget family, impulse, elderly, student) are **data** (`Data/Customers/personas.json`): price sensitivity, brand tier preferences, list size distribution, patience, walking speed, basket vs trolley, impulse rate, preferred checkout type, visit time preferences. Individual customers sample from their persona with variation, and **regulars persist** across days (name, loyalty, favourite products, memory of last visit) so satisfaction carries over.

### 7.3 Shopping list and decisions

* The list is generated at spawn from persona + household needs + season/weather/holiday modifiers: a list of **subgroup needs**, not specific SKUs (e.g. "Milk – Semi-skimmed", "Cola", "Bread").
* At the shelf, the customer scores each stocked SKU in that subgroup with a utility function:
  `utility = brandAffinity + qualityWeight×quality − priceSensitivity×(price / referencePrice) + promoBonus + placementBonus + favouriteBonus + noise`
  where `referencePrice` includes what competitors charge, so expensive milk feels expensive.
* If the subgroup is empty or every option is below the customer's walk-away threshold, they log a **disappointment** (feeds complaints, satisfaction and lost-sales reports) and may substitute to a neighbouring subgroup.
* Impulse purchases are rolled when passing promotional displays and end caps.

### 7.4 In-store state machine

```
Arrive → (Park) → Enter → TakeBasketOrTrolley → PlanRoute
  → [ GoToSubgroup → Browse → Choose → PickUp ]*   (ordered by a route planner over the list)
  → ChooseCheckout (shortest expected wait by type: staffed / self / SAYS)
  → Queue → Pay (age check if needed) → ReturnTrolley → Leave → (Drive away)
Interrupts: patience exhausted (abandon basket → complaint), store closing, toilet/café visit (big stores)
```

The route planner orders the list by department location (a cheap nearest-neighbour route), which gives realistic "aisle by aisle" walking.

### 7.5 Navigation

* `NavigationSystem` (core, no Godot) maintains a **0.5 m walkability grid** derived from the occupancy grid (fixtures block, clearance zones are walkable, staff-only areas are flagged).
* **Flow fields** are precomputed to high-traffic targets (each checkout bank, exits, trolley bay) so hundreds of customers heading to tills cost almost nothing. Point-to-point trips (to a specific shelf) use **A\*** with a path cache keyed by (from-region, to-fixture).
* Walkability changes only on construction commands, and only the changed chunks are recomputed.
* Light local avoidance (separation steering with a spatial hash) prevents agents overlapping. Queues are explicit slot lists, not physics.
* I'm deliberately not using Godot's `NavigationServer3D` for the core, because it would tie the simulation to Godot, make headless tests harder, and its navmesh rebakes are slower than an incremental grid for a builder game where the layout changes constantly. It stays available for anything purely visual.

### 7.6 Simulation level of detail

| LOD | When | Behaviour |
|---|---|---|
| Full | On screen and zoomed in | Every-tick movement, animation, interaction anims (picking up items). |
| Reduced | Off screen or zoomed far out | Path followed at ¼ tick rate, no animation, view hidden or shown as low-poly. |
| Abstract | Outside the store, and competitor shoppers | No agent at all; statistical trips and baskets. |

### 7.7 Presentation

`AgentView` pools character scenes and assigns them to visible agents; customer appearance is assembled from a few bodies + clothing colour variations via shader parameters. Basket/trolley contents show as a few generic items, not real SKU meshes.

---

## 8. Staff AI architecture

### 8.1 Employees

`Employee` holds the attributes from the spec (name, age, role(s), wage, experience, skill per task type, speed, reliability, happiness, energy, attendance, training level) plus contract (hours, rate), shift schedule and holiday/sickness records. Roles and their permitted task types, minimum wages, required training and certifications (e.g. butchery) are **data** (`Data/StaffRoles/*.json`).

### 8.2 Task board

The heart of staff AI is a **job/task system**, not per-role hard-coded scripts:

* Systems **post tasks** to a central `TaskBoard`:
  * `InventorySystem` → `ReplenishFacing(fixture, shelf, sku, qty)` when a facing drops below its trigger.
  * `LogisticsSystem` → `UnloadVehicle(bay)`, `CheckDelivery`, `PutAway(lot, slot)`.
  * `CheckoutSystem` → `StaffTill(till)` when queues build, `AssistSelfCheckout(unit)`, `AgeCheck`.
  * `CleanlinessSystem` → `CleanSpill(cell)`, `RoutineClean(zone)`.
  * `ProductionSystem` → `BakeBatch(oven, recipe)`, `ServeCounter(counter)`.
  * `MaintenanceSystem` → `Repair(fixture)`.
  * Expiry → `ReduceToClear(lot)`, `RemoveExpired(lot)`.
* Each task has type, location, priority, required skill, estimated duration and a reservation so two staff never take the same job.
* **Idle staff pick tasks** they are allowed to do (by role) using a score: `priority × urgency × skillMatch / travelDistance`. Managers can bias priorities per zone/department (this is where "Store Management" UI hooks in).
* Tasks execute as a small sequence of steps (walk to warehouse slot → pick roll cage → walk to fixture → fill facings over time → return cage), each with timing based on the employee's speed and skill.

### 8.3 Shifts and needs

* `StaffScheduler` builds weekly rotas from player-defined shift patterns (or auto-fill), respecting contract hours and holidays. Sickness and lateness are rolled from reliability/happiness.
* Needs: energy decreases while working; breaks are scheduled by law-ish rules (UK: 20 minutes per 6 hours, sandbox-adjustable) and taken in the staff room, which must exist.
* Happiness reacts to wage vs market rate, workload, break facilities, training and management quality, and drives attendance and quitting.

### 8.4 Understaffing is emergent

No special code is needed for "insufficient staffing creates problems": if tasks are posted faster than staff clear them, shelves stay empty, queues grow, deliveries wait at the bay and floors get dirty, and customers react to all of those. The Staff dashboard shows the task backlog per type so the player can see why.

---

## 9. Grocery market simulation

### 9.1 Commodity layer

Rather than simulating each of thousands of SKUs' prices independently, the market simulates about **25–35 commodity and cost indices**: wheat, dairy, beef, pork, poultry, fish, potatoes, fresh produce (several), sugar, cocoa, coffee, vegetable oil, aluminium/packaging, paper, plastics, fuel/diesel, energy, UK labour, import/FX, plus general inflation (CPI).

* Each index is a **mean-reverting random walk** (Ornstein–Uhlenbeck process) around a slowly drifting long-term level, plus a **seasonal curve** (e.g. British strawberries cheap in June, dear in January) and active **event shocks**.
* Volatility per index is scaled by the sandbox "market volatility" setting.
* Updated once per in-game day; history kept at daily resolution for a year and weekly beyond that (for the market dashboard graphs).

### 9.2 From commodities to wholesale prices

```
supplierWholesale(sku, supplier, day) =
    sku.baseCost
  × Σ(exposure_i × index_i / index_i_base) + (1 − Σexposure)   // commodity pass-through
  × CPI(day)
  × supplier.priceFactor × contractDiscount(volume, term)
  × availabilityPremium (shortages)
deliveryCharge = supplier.baseFee × fuelIndex × distance × vehicleType factor
```

Pass-through is lagged (supplier prices follow commodities with a delay of days to weeks), as in real supply chains. The player never sets wholesale prices; they choose **who** to buy from and on **what contract**.

### 9.3 Suppliers

Suppliers are data with: product coverage (subgroups/brands they carry), base price factor, delivery fee, minimum order, lead time, reliability (chance of late/short deliveries), quality factor (affects fresh shelf life and product quality score), contract templates (spot, 3/6/12-month fixed price, volume discounts, exclusivity). **Negotiation** is a simple offer/counter-offer model weighted by order volume and the player's reputation and payment history. Suppliers can go bankrupt (event), forcing a switch.

### 9.4 Weather, calendar and demand

* `WeatherSystem` generates daily UK weather from monthly climate norms (temperature, rain, heatwaves, cold snaps).
* `DemandSystem` computes per-subgroup demand multipliers from season, weather (heatwave → water, ice cream, BBQ; cold → soup, porridge), holidays and events (Christmas, Easter, Halloween, back to school, bank holidays, January sales), all as **data curves** in `Data/Calendar/`.
* Easter is computed per year; Christmas and other dates are fixed in data.
* Sunday trading: in England and Wales, stores with more than 280 m² sales area may open for at most 6 continuous hours between 10:00 and 18:00 on Sundays and must close on Easter Sunday and Christmas Day. `TradingRules` enforces this based on the store's measured sales-floor area, and sandbox settings can disable it.

### 9.5 Market events

Events (`Data/MarketEvents/*.json`) declare: trigger conditions (season, probability per day, prerequisites, cooldown), duration, and effects on indices, suppliers, demand curves or regulations. Examples from the spec map directly: `dairy_shortage` → dairy index +25–40% over 3 weeks, supply availability −30%; `fuel_crisis` → fuel index spike, delivery charges up, possible late deliveries; `food_recall` → a brand or lot must be removed from shelves (real stock and loss); `transport_strike` → lead times up, reliability down. The HUD and market dashboard announce events with news-style headlines.

### 9.6 Competitors

* Fictional chains (ValueMart, FreshCo, MarketPlus, Budget Foods, Premium Grocers) as data: positioning (price index vs market, range breadth, quality, service), promotion style, expansion appetite.
* Each owns abstract stores on the town map with size, range, price index per category, stock availability and performance. They are simulated **statistically** (no agents), updating weekly: they react to market costs, run promotions, and open, expand or close stores based on profit.
* **Store choice model** (multinomial logit), per population zone and shopper persona:
  `U(store) = −a×travelTime + b×perceivedPrice + c×range + d×reputation + e×loyalty + promoPull`
  Perceived price is based on a basket of **known-value items** (milk, bread, bananas, cola…), which is how real shoppers judge price, so selling milk much dearer than FreshCo really does lose customers.

---

## 10. Technical challenges and how we handle them

| Challenge | Approach |
|---|---|
| Hundreds of agents + thousands of SKUs at 8x speed | Pure C# sim with struct-of-arrays hot data, update cadences, sim LOD, flow fields, no allocations in the tick; profiling soak tests from Milestone 4. |
| Rendering tens of thousands of shelf items | Package-type meshes + label atlas + MultiMesh per chunk; impostors when zoomed out. |
| Constant layout changes breaking navigation | Incremental grid nav per chunk; agents re-path lazily when their path crosses a changed chunk. |
| Agents stuck after player builds over them | Validation forbids building on occupied cells during trading hours; otherwise agents are nudged to nearest walkable cell. |
| Unreachable fixtures/tills/doors | Clearance zones + a reachability check (flood fill from entrance) that flags warnings in build mode. |
| Save file size and speed with big stores | Only dynamic state saved; dense arrays for floors; stock aggregated by lot; gzip. Background-thread save with atomic write (temp file then rename). |
| Save compatibility across development | Every save has a schema version; migrations step old saves forward; static content is referenced by stable string ids. |
| Economic balance (runaway profit or impossible starts) | All tuning in data; headless "autoplay" soak tests run a year of simulated trading in seconds and report KPIs, so balance changes are measured, not guessed. |
| Godot C# specifics | Avoid Godot API calls from the sim thread; avoid per-frame `GD.Print`/string allocs; use `StringName` caches; signals only at UI level, C# events in core. |
| Scope | Strict milestone gates: each must be playable and documented in DEVELOPMENT_STATUS.md before the next starts. |
| Art volume | Parametric placeholder generators first, then hand-modelled assets replace them category by category without code changes. |
| Licensing/IP | Fictional brands and packaging only; no real logos. Chain names in the spec are fictional; we avoid look-alike branding. |

---

## 11. Milestone plan

Each milestone ends with a playable build, a `DEVELOPMENT_STATUS.md` update and passing tests. Sizes are relative (S/M/L/XL) since calendar time depends on how much we iterate together.

| # | Milestone | Size | Deliverable |
|---|---|---|---|
| 1 | Core engine | L | Empty plot; camera; floors, walls, doors, shelving, chillers, freezers, checkouts; rotate/move/delete; undo/redo; save/load. |
| 2 | Construction | L | All 12 build categories, windows, multi-select, copy/paste, blueprints, rooms and zones, wall cutaway polish, plot expansion. |
| 3 | Products | L | Full catalogue loaded from data (starting with ~600 SKUs across all 20 departments, expandable), shelf allocation UI, capacities, pricing, warehouse inventory with lots and expiry. |
| 4 | Customers | XL | Spawning, personas, lists, nav grid and flow fields, product choice, baskets, queues, staffed tills and self-checkout, satisfaction. |
| 5 | Staff | L | Recruitment, rotas, task board, cashiers, shelf stackers, warehouse operatives, cleaners. |
| 6 | Economy | XL | Commodity market, suppliers and contracts, deliveries with vehicles and bays, competitors and store choice, events, P&L, loans, bankruptcy. |
| 7 | Advanced systems | XL | Bakery and fresh counters, scan-as-you-shop, promotions and loyalty, marketing, research, reputation, advanced logistics. |
| 8 | Expansion and polish | XL | Hypermarket scale, car parks and delivery yards, final art, animation, audio, balance, optimisation. |

### Milestone 1 breakdown (proposed order)

1. Repository, solution, Godot .NET project, Core + tests projects, `.gitattributes` with LFS, CI build (GitHub Actions: `dotnet build` + `dotnet test` + Godot headless export check).
2. Core: `GridPos`/`EdgePos`/`Rotation`, `BuildingModel` (floors, walls, openings, placed objects, occupancy), `PlacementValidator`, command + undo stack, `EquipmentDefinition` registry, save/load with schema version. Unit tests for all of it.
3. Blender generator scripts and first placeholder assets: wall segment set, single/double door, automatic entrance door, 1 m gondola (single and double-sided), multideck drinks chiller, chest freezer, upright freezer, checkout counter with belt; export to GLB with collision.
4. Godot: `GameRoot`, `CoordinateMapper`, camera rig (pan, zoom, 90° rotation), grid overlay, mouse picking.
5. Views: floor and wall rendering with chunked MultiMesh, cutaway modes, fixture instancing with pooling.
6. Tools: floor paint, wall draw (line + rectangle), door place, object place with ghost preview and validity colours, select/move/rotate/delete, undo/redo.
7. UI: basic HUD (date placeholder, balance placeholder hidden until economy), build menu generated from definitions, save/load dialog with multiple slots.
8. Stabilisation: fix all warnings, test pass, `DEVELOPMENT_STATUS.md` and this file updated.

### How I'll verify each build

* `dotnet build` with warnings as errors, and `dotnet test` on the Core library, run in my environment on every change.
* Godot headless import and export check in CI to catch scene and resource errors.
* Visual checks (does it look right, does it feel right) need a run on your Windows PC; I'll list exactly what to try for each milestone.

---

## Appendix A: Key data definitions (sketch)

```csharp
// Godot Resource (presentation + gameplay), one .tres per item
[GlobalClass] public partial class EquipmentDefinition : Resource {
    [Export] public string Id;                    // "chiller_multideck_1000"
    [Export] public string DisplayName;
    [Export] public EquipmentCategory Category;
    [Export] public PackedScene Scene;            // wrapper .tscn
    [Export] public Vector2I FootprintCells;      // 5×3 at 0.25 m
    [Export] public Vector2I[] ClearanceCells;    // relative to R0
    [Export] public PlacementRules Rules;         // flags: NeedsWallBehind, InWall, IndoorOnly…
    [Export] public bool AllowsFreeRotation;
    [Export] public int Cost;                     // pence
    [Export] public float PowerKw;
    [Export] public TemperatureClass Temperature;
    [Export] public ShelfSpec[] Shelves;          // read from ATTACH_Shelf empties at import if empty
}
```

The Core library cannot see Godot `Resource`s, so at startup the bridge converts each `EquipmentDefinition` into a plain Core `EquipmentDef` record. All other definition types (products, suppliers, events…) are JSON read directly by Core.

## Appendix B: Money and numbers

* Money is stored as `long` pence (`Money` struct) everywhere, never `float`, so accounts always balance.
* Finance uses a small double-entry ledger (accounts: cash, stock, equipment, loans, revenue, COGS, wages, utilities…), which makes the P&L, cash flow and balance sheet reports exact by construction.


---

## 12. What exists today (Milestones 1 to 8)

### Core library (`src/SupermarketTycoon.Core`, no Godot reference)

| Class | File | Role |
|---|---|---|
| `Simulation`, `GameSettings` | `Simulation.cs` | Root of game state: owns the registry, the building and the construction system. `WithExpandedPlot` returns the same store on a larger plot (up to 200 m a side). |
| `CellPos`, `TilePos`, `EdgePos`, `CellRect`, `TileRect`, `Rotation`, `GridConstants` | `Common/GridTypes.cs` | The coordinate system. |
| `EquipmentDef`, `OpeningDef`, `FloorMaterialDef`, `WallMaterialDef`, `DefTable<T>`, `DefinitionRegistry` | `Definitions/Definitions.cs` | Static content, looked up by stable string id (saves) or dense index (runtime). |
| `BuildingMaterialsLoader` | `Definitions/BuildingMaterialsLoader.cs` | Reads floor and wall finishes from JSON. |
| `BuildingModel`, `PlacedObject`, `PlacedOpening`, `WallSegment`, `Footprints` | `Building/BuildingModel.cs` | Floors, walls, openings, objects and the occupancy grids derived from them. Raises change events. |
| `PlacementValidator`, `PlacementResult`, `PlacementError` | `Building/PlacementValidator.cs` | Every construction rule, with a player-readable reason for each refusal. |
| `IBuildCommand` and `PaintFloorCommand`, `BuildWallsCommand`, `RemoveWallsCommand`, `PlaceOpeningCommand`, `RemoveOpeningCommand`, `PlaceObjectCommand`, `RemoveObjectCommand`, `MoveObjectCommand`, `TransformObjectsCommand`, `CompositeCommand` | `Construction/Commands.cs` | Reversible changes to the building. `TransformObjectsCommand` moves and rotates a group atomically (lift all, put all down, or change nothing) and has a `Validate` dry run for live previews. |
| `ConstructionSystem` | `Construction/ConstructionSystem.cs` | Runs commands; undo and redo history (200 steps); wall line and room outline helpers. |
| `ProductCatalog`, `ProductDef`, `DepartmentDef`, `SubgroupDef` | `Products/ProductCatalog.cs` | The product database, loaded and validated from one JSON file per department. EAN-13 helpers. |
| `GameClock` | `Time/GameClock.cs` | Day, minute, speed (0, 1, 2, 4, 8), calendar date and season. Raises `DayStarted` at midnight. |
| `Finance`, `DayLedger`, `LedgerCategory` | `Economy/Finance.cs` | Balance in pence and one ledger per day of income and expense by category. |
| `MarketSystem`, `SupplierDef`, `MarketEventDef`, `Competitor`, `Delivery`, `MarketSnapshot` | `Economy/Market.cs` | Wholesale price levels, suppliers and contracts, orders grouped into deliveries, market events and news, competitors and the footfall that follows. |
| `BuildingValue`, `DailyOverheads` | `Economy/Overheads.cs` | What the building cost, and the bills it runs up each day. |
| `LoanOffer`, `Loan` | `Economy/Finance.cs` | Bank loans; `Finance` also holds the overdraft count and bankruptcy. |
| `StoreStock`, `FixtureStock`, `ShelfFacing`, `StockResult` | `Stock/StoreStock.cs` | The only code that moves stock: shelf plans (facings), capacities from pack and shelf sizes, warehouse storage, ordering, restocking, taking from shelf, expiry, prices. |
| `LotList`, `StockLot` | `Stock/StockLots.cs` | Quantities with use-by days, first in first out. |
| `NavGrid`, `NavCell`, `FlowField` | `Navigation/NavGrid.cs` | The 0.5 m walking grid derived from the building, and cached shortest-path fields to any square. |
| `CustomerSystem`, `Customer`, `CheckoutLane`, `CustomerStats` | `Customers/CustomerSystem.cs` | Arrivals, shopping lists, product choice, walking, queues, payment, reputation. |
| `StaffSystem`, `Employee`, `Applicant`, `RoleInfo`, `ShiftPattern`, `StackerJob` | `Staff/StaffSystem.cs` | Recruitment, shifts, breaks, sickness, wages, morale; cashiers open staffed lanes, stackers carry stock, cleaners keep the store clean. |
| `NavWalk` | `Navigation/NavGrid.cs` | The one walking step shared by customers and staff. |
| `CustomerProfile`, `PersonNames` | `Customers/CustomerProfiles.cs` | The nine shopper types and invented names. |
| `SaveSystem`, `SaveMeta`, `LoadResult` | `Persistence/SaveSystem.cs` | Versioned gzip-JSON saves; content matched by id; missing content dropped with warnings. |

### Godot project (`godot/Scripts`)

| Class | Folder | Role |
|---|---|---|
| `GameRoot` (the only autoload) | `Bridge` | Owns the asset registry and the current `Simulation`; new game, save, load, expand plot. |
| `CoordinateMapper` | `Bridge` | The only grid ↔ world conversion; ray/box picking maths. |
| `InputSetup` | `Bridge` | Declares all input actions. |
| `EquipmentDefinition`, `OpeningDefinition` (Godot Resources), `AssetRegistry` | `Assets` | Loads `.tres` and JSON content, feeds the Core registry, keeps scenes and colours by the same index. |
| `IsometricCameraRig` | `Camera` | Orthographic camera: pan, zoom, 90° rotation, ground picking. |
| `GroundView`, `FloorView`, `WallView`, `WallGeometry`, `ObjectView` | `Views` | Draw the plot, floors, walls and doors (with cutaway), and equipment. Listen to `BuildingModel` events. |
| `BuildController`, `BuildTool`, `SelectTool`, `FloorTool`, `WallTool`, `OpeningTool`, `ObjectTool`, `PasteTool`, `ExpandPlotTool`, `ObjectGroup`, `PreviewLayer` | `Build` | Tool state machine, the seven tools, the clipboard, and all placement previews (pooled ghosts, so a whole group can be previewed). |
| `CustomerView` | `Views` | Draws all customers, their baskets, trolleys and shopping with MultiMeshes; picks a customer under the mouse. |
| `DeliveryView` | `Views` | The lorry beside the plot and the cases waiting at the delivery point. |
| `MarketWindow`, `FinanceWindow` | `UI` | The market screen (suppliers, deliveries, events and news, competitors) and the finance screen (profit and cash, balance sheet and bills, loans). |
| `StaffView` | `Views` | Draws staff on the premises in uniform colours with MultiMeshes; a loaded stacker carries a box. |
| `StaffWindow` | `UI` | The staff screen: team, shifts, pay, training, dismissal, applicants and hiring. |
| `CustomersWindow`, `CustomerCard` | `UI` | The customers screen and the card shown when a customer is clicked. |
| `ProductView` | `Views` | Draws shelf stock: MultiMeshes attached to the fixture's model, one per pack shape, with each product's printed label. |
| `UIRoot`, `BuildMenu`, `SaveLoadDialog`, `ProductsWindow`, `FixturePanel` | `UI` | Top bar with clock, speed and money; data-driven build menu; hint bar; save/load window; products screen; shelf planner. |
| `SaveSlotService` | `Persistence` | Save slot files in `user://saves`, written atomically. |
| `SmokeTest` | `Dev` | Automated play-through, run with `-- --smoke-test`. |
| `Main` | (root) | Builds the scene and binds everything to the simulation. |

### How a click becomes a wall

1. `BuildController._UnhandledInput` receives the mouse event (the interface has had first refusal) and asks `IsometricCameraRig.GroundPoint` where on the ground it is.
2. The active `WallTool` turns the drag into a list of `EdgePos` and previews them through `PreviewLayer`, colouring each by `PlacementValidator.CanPlaceWall`.
3. On release the tool submits a `BuildWallsCommand` to `Simulation.Construction.Execute`.
4. The command validates, changes `BuildingModel` and the model raises `WallsChanged`.
5. `WallView` marks itself dirty and rebuilds its MultiMesh on the next frame; `UIRoot` refreshes the undo button and statistics from `HistoryChanged`.

Nothing in steps 3 and 4 touches Godot, which is why the same path is covered by plain unit tests.

### Selecting and moving groups

* `SelectTool` holds an ordered list of object ids. A click replaces it, Shift or Ctrl-click toggles one object, and a drag that starts on empty ground selects every object whose footprint touches the box.
* Dragging any selected object moves the whole selection by one offset snapped to the 0.5 m grid. While dragging, the real models are hidden and ghosts are drawn; validity comes from `TransformObjectsCommand.Validate`, so members of the group never block each other.
* R turns one object about its own centre and a group about the middle of its bounding box (`Footprints.RotateAbout`). The pivot is remembered while the selection is unchanged, so four quarter turns return exactly to the start.
* Ctrl+C stores an `ObjectGroup` (definition index, offset from the group's corner, rotation) on the `BuildController`. Ctrl+V starts `PasteTool`, which places the group as one `CompositeCommand`, all or nothing. Ctrl+D on a group goes straight to `PasteTool` without touching the clipboard.

### Windows

A window is an `OpeningDefinition` with `Kind = Window` and no clearance. Its model has three named parts: `Frame` (frame and glass), `Apron` (wall below the sill) and `Lintel` (wall above). `WallView` paints the apron and lintel in the wall's finish and, when the wall is lowered in cutaway view, hides the frame and lintel and shrinks the apron to the stub height.

### Plot expansion

`ExpandPlotTool` highlights an 8 m strip beside the side of the plot nearest the pointer; a click calls `GameRoot.ExpandPlot`. `BuildingModel.Expanded` copies floors, walls, openings and objects (ids kept) into a larger model, offset when land is added on a low side. The simulation is replaced, so views re-bind and the undo history starts afresh.

### Zones, rooms, wall faces and blueprints

* `BuildingModel` stores one `ZoneType` byte per tile (`PaintZoneCommand`). `RoomFinder.Find` flood-fills indoor floor between walls (doors and windows count as wall) and names each room after its majority zone. `ZoneView` draws the overlay and keeps a 2D label over each room.
* `WallSegment(MaterialIndex, OtherFace)` holds the finish of the negative-side face and, if different, the positive-side face. `PaintWallFaceCommand` changes one face. `WallView` draws every wall as two half-thickness slabs.
* `Blueprint` (Core, `Construction/Blueprint.cs`) captures a tile rectangle by content id, rotates in quarter turns, serialises to JSON and turns into one `CompositeCommand`. `BlueprintService` keeps the files in `user://blueprints`. `BlueprintCaptureTool` and `BlueprintTool` are the two tools.
* `ThumbnailRenderer` draws each model once in an off-screen `SubViewport` with its own world; `BuildMenu` shows the results.
* Save format 2 adds `zonePalette`, `zoneTiles` and a fifth integer per wall; `wallStride` tells the loader which layout a file uses.

### Products, shelves and stock (Milestone 3)

* An `EquipmentDef` may carry `Shelves` (height, usable depth, distance from the front of the footprint, clear height), `ShelfWidthM`, `DoubleSided`, `AllowedDepartments` and `StorageCases`. The numbers are measured from the Blender models and live in the equipment `.tres` files.
* A shelf index is the level, plus the number of levels for the back of a double-sided unit. Each shelf holds a list of `ShelfFacing` (product, facings, capacity, `LotList`). Capacity per facing is rows deep × stack height, from `StoreStock.UnitsPerFacing`.
* `StoreStock` listens to `BuildingModel.ObjectRemoved` and `ObjectAdded`: removing a fixture returns its stock to the warehouse and parks its plan, so an undo brings the plan back.
* Warehouse capacity is the sum of `StorageCases` of placed equipment per temperature class; use is the sum of units ÷ case size, so part cases share space.
* `Simulation.Tick(realSeconds)` is called once per frame from `Main`. It advances the clock in half-minute steps; at midnight `Finance.StartDay` opens a new ledger and `StoreStock.RemoveExpired` throws out dated stock.
* `Simulation.WithExpandedPlot` carries the clock, finance and stock over to the larger plot (`StoreStock.AdoptState`).
* `ProductView` only draws; it rebuilds a fixture's boxes when `StoreStock.FixtureChanged` fires for it. Selection overlays skip MultiMesh nodes so packs keep their colours.
* Save format 3 adds a `game` section: clock, balance, ledger history, changed prices, warehouse lots and each fixture's facings and lots. Files without it load as a new game state on the saved building.

### Customers and walking (Milestone 4)

* `NavGrid` squares are two fine cells on a side. A square is walkable when no equipment stands on it; a step between squares is refused when it crosses a wall or window (doors are open), and a diagonal step needs both ways round the corner to be open. The grid rebuilds lazily after any wall, opening or equipment change and bumps `Version`.
* `NavGrid.FieldTo(target)` runs Dijkstra once from the target and caches the distances (up to 256 fields). Any number of people share a field: each simply steps to the neighbour with the smallest distance. Customers refetch their field when `Version` changes.
* `CustomerSystem.Update(minutes)` is called from `Simulation.AdvanceMinutes` in steps of at most 0.1 game minutes. Speeds are metres per game minute; one game minute is one real second at 1×, so people walk at a natural pace on screen.
* A customer's life: `Enter` (write list, choose products with `Choose`, order the stops nearest-first) → `Shopping`/`Browsing` per stop (`StoreStock.TakeFromShelf`) → `ToCheckout` → `Queueing` → `Paying` (`Finance.Earn(Sales)`) → `Leaving` → `Depart` (reputation).
* `Choose` weighs each in-stock product of the wanted subgroup: base demand × tier liking × exp(−price sensitivity × how far over RRP) × quality term × `ShelfAppeal` (eye level, bottom shelf, `MerchandisingBonus`).
* Customers appear at the plot-edge square with the shortest walk to a checkout (`FindStreet`). Equipment definitions gained `Checkout`, `ItemsPerMinute`, `PaymentMinutes` and `MerchandisingBonus`.
* Randomness comes from one seeded `Random` (`GameSettings.Seed`), so tests are repeatable; the game picks a fresh seed for each new store.
* Saves store reputation, lifetime customers served and opening hours. People are not saved; `SaveSystem` writes their basket contents as warehouse stock.

### Data files

* `godot/Data/Products/<department>.json`: department name, storage class, subgroups and products. Regenerate with `python3 tools/generate_products.py`; hand edits to the JSON are also fine as long as ids stay stable.

* `godot/Data/Equipment/*.tres`: one `EquipmentDefinition` per item (id, name, category, scene, footprint in cells, height, front and back access zones, temperature class, cost).
* `godot/Data/Openings/*.tres`: one `OpeningDefinition` per door or window (id, name, kind, scene, span in wall segments, clearance, cost).
* `godot/Data/Building/materials.json`: floor and wall finishes (id, name, colour, cost).
* `godot/Scenes/Fixtures/<Category>/*.tscn`: wrapper scenes around each GLB.

### Save format (version 1)

Gzip-compressed JSON: `formatVersion`, `meta` (name, time, counts) and `building` (plot size, floor palette + one byte per tile, wall palette + flat integer list, openings, objects, next id). A 200 × 200 m store with 1,800 fixtures saves in under 64 KB.

### Testing

* `dotnet test src/SupermarketTycoon.Core.Tests`: 115 unit tests on the Core library.
* `godot --path godot -- --smoke-test [--screenshots=<folder>]`: runs the real game, drives it with mouse and keyboard events and through the tools, saves, reloads, and exits 0 or 1.

### Staff (Milestone 5)

* `Simulation.AdvanceMinutes` steps the clock, then `StaffSystem.Update`, then `CustomerSystem.Update`, in slices of at most 0.1 game minutes.
* A `CheckoutLane` that is `Staffed` is open only while `StaffSystem` has a cashier `AtPost` on it. The staff system sets `IsOpen`, `Closing` and `SpeedFactor`; the customer system only reads them, and reroutes a queue whose lane has shut.
* A stacker's job is claimed per fixture side (`_claimed`), so two stackers never fill the same shelf. Stock is moved with `StoreStock.TakeFromWarehouse` and `PutOnShelf`, which keep use-by dates; while it is carried it belongs to the `StackerJob` and is counted by `StaffSystem.CarriedUnits`, so every unit is always accounted for.
* Wages accrue in fractions of a penny per update and are posted to `LedgerCategory.Wages` in whole pence.
* Cleanliness (0 to 100) lives on `CustomerSystem` because customers both cause and feel it; cleaners raise it through `Clean`.
* Saves gain `staff` (employees with shift, days off, wage, skill, morale) and `cleanliness` in the `game` section. Positions are not saved: on loading, anyone whose shift is running walks in again.


### Economy (Milestone 6)

* **One price per product.** `StoreStock.CostPrice` stays the single wholesale price everything reads. `MarketSystem.RefreshCosts` sets it to catalogue cost × department price level × inflation × event factors × the chosen supplier's factor (× contract discount), every morning and whenever a supplier or event changes.
* **Orders.** `StoreStock.OrderCases` checks storage and takes the money, then hands the order to `OrderRoute`. The market's route books it onto the open `Delivery` for that supplier (one per supplier per day; the same-day supplier keeps a lorry open for 30 minutes). With `OrderRoute` null (the instant-deliveries sandbox option) stock goes straight into the warehouse as before.
* **Stock in transit is still counted.** `StoreStock` tracks units on order and units at the delivery point (`goods in`) per product. Both count against storage capacity and against `CasesToFill`, so nothing is ordered twice and nothing arrives without a place to go.
* **Arrival.** `MarketSystem.Update` runs every simulation step. When a delivery is due it rolls the supplier's reliability (late by a day, or short with a refund), charges a small-order fee if under the minimum, and moves each line from on-order to goods-in with a use-by day shortened by the supplier's quality.
* **Putting away.** `StaffSystem.WorkGoodsIn` sends a warehouse assistant (or an idle stacker) to `DeliveryCell`, loads up to 360 units of one temperature class, walks to the nearest reachable storage of that class and calls `StoreStock.PutAway`.
* **Paying for building.** `ConstructionSystem` values the building before and after each command (`BuildingValue.Of`). A rise is charged and the command is rolled back if it cannot be paid; a fall refunds half. Each command remembers what it was charged, so undo and redo reverse the money exactly.
* **The day's end.** `Simulation.OnDayStarted` charges `DailyOverheads` to the day just ended, runs `Finance.EndDay` (loan interest and capital, overdraft count, bankruptcy), opens the new ledger and then calls `MarketSystem.StartDay` (price drift, events, competitors).
* **Profit.** `DayLedger.CostOfSales` is added at the till, so `NetProfit` is sales less the cost of what was sold less running costs. Stock purchases, construction and loan capital are cash movements only.
* **Footfall.** `MarketSystem.RefreshDemand` compares the store's price index with the competitors' and multiplies in event effects; the result is `CustomerSystem.DemandFactor`, one multiplier on arrivals.
* Save format 4 stores a `MarketSnapshot` (ids, not indices), loans, and goods-in lots.

### Advanced systems (Milestone 7)

New Core classes: `MarketingSystem`, `CampaignDef`, `ResearchSystem`, `ResearchDef` (`Economy/Marketing.cs`); `MaintenanceSystem`, `Breakdown` (`Operations/Maintenance.cs`); `Calendar`, `CalendarDay` (`Time/Calendar.cs`); `Promotion`, `PromotionInfo` (`Stock/StoreStock.cs`). New Godot classes: `UI/ManageWindow.cs`, `Views/BreakdownView.cs`.

* **Systems talk through plain properties, wired in one place.** `Simulation.Wire` connects events, and `Simulation.ApplyModifiers` pushes research, settings and staffing into numbers the other systems read (`CustomerSystem.TheftChance`, `CheckoutSpeedBonus`, `ScanAsYouShopShare`, `CardShare`; `MaintenanceSystem.BreakdownFactor`). Nothing in `CustomerSystem` knows research exists.
* **Footfall is still one multiplier.** `MarketSystem.RefreshDemand` multiplies in `ExternalDemand`, which `Simulation` sets to marketing × the calendar day's factor.
* **Offers live with prices.** `StoreStock.SellingPrice(product, hasCard)` is the price everything charges; `PromotionInfo.Pull` scales how strongly a product attracts a shopper. Multi-buys are taken at the shelf (`CustomerSystem.TakeOfferExtras`) as zero-price basket lines, so stock, cost of sales and the sales history all stay right.
* **Sales history** is a seven-slot ring per product in `StoreStock`, indexed by day modulo 7 and cleared for the new day at midnight, plus an all-time total.
* **Staffed fixtures.** `EquipmentDef.ServedBy` names the role a fixture needs. `StaffSystem.WorkPost` sends that role to stand at the fixture's rear access cell; `StaffSystem.UpdateFloor` tells `CustomerSystem` which counters have nobody (`UnstaffedCounters`), how many staff are about (age checks) and whether a guard is on duty.
* **Breakdowns.** `MaintenanceSystem` holds the broken set. `CustomerSystem.OutOfOrder` is the same set, so customers skip broken fixtures and lanes; refrigeration left broken for 180 minutes calls `StoreStock.SpoilFixture`. A technician (`StaffSystem.WorkRepairs`) or a paid engineer calls `Repair`.
* **The law.** `CustomerSystem.ApplySundayLaw` clamps Sunday hours for large stores and `ClosedByLawToday` keeps the doors shut on Easter Sunday and Christmas Day.
* **Alerts.** `Simulation.Alerts()` builds the list on demand from the state of every system; the top bar and the Manage screen both read it.
* Save format 5 stores all of the above by id.

### Expansion and polish (Milestone 8)

New Core class: `HomeDeliverySystem`, `OnlineOrder` (`Operations/HomeDelivery.cs`). New Godot classes: `UI/NewGameDialog.cs`, `Audio/AudioDirector.cs`. New file: `godot/export_presets.cfg`.

* **Home delivery reuses the shop.** An `OnlineOrder` is a list of products and quantities. `StaffSystem.WorkDeliveries` walks a driver to a reachable shelf for each line and takes the units with `StoreStock.TakeFromShelf`, exactly as a customer would. Picked units belong to the order (and count in `StaffSystem.CarriedUnits`) until `HomeDeliverySystem.Complete` posts the sale, the cost of sales and the delivery charge, so stock and money stay accounted for at every step. If the driver's shift ends mid-pick, `PutBack` returns the goods.
* **Staff-only zones** are one test in `CustomerSystem.Choose`: a shelf whose access square lies in a staff zone is never offered to a shopper.
* **Personal space** is density, not collision. `CustomerSystem.CountCrowd` counts customers per square metre once per step; `SpaceFactor` slows a walker by how many people are in the square just ahead. It costs O(customers) and cannot deadlock.
* **Settings** are a `GameSettings` record built by `NewGameDialog` and passed to `GameRoot.NewGame`. Each switch maps to one property on one system, the same properties the Manage and Market screens toggle during play.
* **Sound** is one node. `AudioDirector` builds short `AudioStreamWav` buffers from formulas at start-up, plays them from a pool of eight players with a per-sound minimum gap, and listens to simulation events (`Customers.Paid`, `Construction.HistoryChanged`, `Market.DeliveryArrived`) and to UI buttons and news lines.
* **Export.** The preset's include filter adds `*.json`, because product and material data are read as plain files. `AssetRegistry` already strips the `.remap` suffix that exported resources are listed with.
* Save format 6.

### Release polish (version 1.0)

**Asset scripts.** Everything can be made again from source, in this order:

| Script | Makes |
|---|---|
| `tools/generate_products.py` | Product JSON, one file per department. `RENAMED` maps old brand names to new ones; ids never change, so saves keep working. |
| `tools/generate_packaging.py` | `Assets/Packaging/labels.webp` (one label per product, imported as a texture array), `pictures.webp` (interface pictures) and `packaging.json`. |
| `art/Blender/_Scripts/product_packs.py` | The 37 pack shapes. The second UV coordinate carries which part (label, cap, glass) a face belongs to. |
| `art/Blender/_Scripts/world_models.py` | The person, trolley, basket, cars, van, trees, hedge, houses and street lamp. |
| `art/Blender/_Scripts/generate_placeholders.py` | Equipment, doors, windows and walls. |
| `tools/generate_branding.py` | Icon and splash screen. |

**New classes.**

| Class | Folder | Role |
|---|---|---|
| `StarterStore` | Core | Builds, stocks and staffs the ready-built store through the same commands and systems the player uses. |
| `PackagingLibrary` | `Assets` | Which pack shape and label a product uses; interface pictures. |
| `PersonFigure` | `Views` | Pose, clothing and look of a person as MultiMesh instance data for `person.gdshader`. Used by customers and staff. |
| `NeighbourhoodView` | `Views` | Streets, houses, trees, lamps and traffic around the plot. |
| `CarParkView` | `Views` | Finds bays in car park zones and fills them to match the number of shoppers. A bay that a shopper walks through becomes a walkway. |
| `DaylightView` | `Views` | Sun, sky and shop lights by the clock; applies the graphics quality. |
| `GameOptions` | `Persistence` | The player's settings, in `user://settings.cfg`. Separate from saves. |
| `Automation` | `Dev` | True while a test or the gallery is driving, so autosave and the title screen keep out of the way. |
| `MenuScreens`, `GuidePanel`, `GameTheme` | `UI` | Title, pause, settings and help screens; the getting-started list; the one place colours, fonts and control styles are set. |
| `ShopMusic` | `Audio` | Music written note by note in code. |

**Rules worth knowing.**

* The town, car park, daylight, trolleys and doors only read the simulation. Nothing in Core depends on them, and none of them is saved.
* `CustomerSystem.FindWaysIn` picks up to five squares, at least 4 m apart and clear of car park zones, along the edge where the shortest way in is. A customer's id decides which one they use, so it needs no saved state and costs at most five flow fields.
* Autosave is slot 0. It is offered by Continue and Load, never as a slot to save to.
* `UIRoot.FitPanels` keeps the side panels between the two bars, whatever their height; the build menu scrolls when there is not enough room.
