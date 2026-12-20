# Supermarket Tycoon: Development Status

Last updated: 20 December 2026 · Current milestone: **2 (Construction), part 1 complete, part 2 to do**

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

## In progress

**Milestone 2 part 2**, not yet started: saved blueprints of rooms and sections, rooms and zones, separate inside and outside wall finishes, picture thumbnails in the build menu.

## Outstanding bugs

None known.

## Known limitations

* Automated testing runs on Linux with a software renderer. Each milestone is play-tested on Windows by Darren; Milestone 2 part 1 has not had that play-test yet.
* All models are generated placeholders: correct size and proportions, flat colours, no textures. Hand-modelled art replaces them file by file.
* Floors and walls are flat colours rather than textured materials.
* One finish per wall segment (the same on both faces). Separate inside and outside finishes are planned for Milestone 2 part 2.
* Single-storey only.
* Multi-select covers equipment only. Floors, walls, doors and windows are not copied with a group; that arrives with blueprints in Milestone 2 part 2.
* The clipboard is kept only while the game is running.
* Every new game starts on a 48 × 32 m plot, which can then be expanded. A choice of starting plot arrives with the sandbox settings.
* Expanding the plot cannot be undone and clears the undo history. Land costs nothing until money arrives in Milestone 6.
* The new department, warehouse and facility equipment can be placed but does nothing yet. Each becomes functional in the milestone that needs it.
* Equipment prices exist in the data but nothing is charged: money arrives in Milestone 6.
* A partition between two indoor rooms is centred on its grid line, so it takes 6 cm from each room.
* Saves made before the equipment was resized (20 December) lose their equipment on loading, because the item ids changed.
* The belted checkout has no rear access zone, so a cashier position can be walled in. This is revisited when staff pathfinding arrives in Milestone 5.
* The build menu shows names and sizes, not picture thumbnails.
* Rotation is in 90° steps for everything. Finer rotation for decorations comes with the decorations category.
* Floor and wall meshes are rebuilt whole when changed. This is instant at current plot sizes and will be chunked for hypermarket-scale plots.
* No Windows export preset yet: the game is run from the Godot editor. When one is added it must include `*.json` in its resource filter.
* No sound.

## Next development milestone

**Milestone 2 part 2: Construction.** Saved blueprints of rooms and sections; rooms and zones (sales floor, warehouse, staff areas); separate inner and outer wall finishes; picture thumbnails in the build menu. Then Milestone 3 (products and shelves).

## How to run

1. Install **Godot 4.8 (.NET version)** and the **.NET 10 SDK**.
2. Open `godot/project.godot` in Godot and wait for the import to finish.
3. Click **Build** (the hammer, top right), then press **F5**.

## How to test

```
dotnet test src/SupermarketTycoon.Core.Tests
godot --path godot -- --smoke-test --screenshots=screenshots
```
