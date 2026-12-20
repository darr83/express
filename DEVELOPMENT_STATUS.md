# Supermarket Tycoon: Development Status

Last updated: 20 December 2026 · Current milestone: **1 (Core engine) complete, awaiting play-test on Windows**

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
* Blender asset pipeline: generator script producing 14 placeholder models as `.blend` and `.glb`, wrapper scenes, and data-driven equipment definitions.
* Interface: top bar, build menu generated from the content data, hint bar with tool help and validation messages.
* Tests: 36 unit tests on the simulation library, plus an automated play-through of the running game.

## In progress

Nothing. Milestone 2 has not been started.

## Outstanding bugs

None known.

## Known limitations

* **Not yet run on Windows.** Everything was built, tested and screenshotted on Linux with a software renderer. It needs a play-test on a real Windows PC and graphics card for feel, performance and anything platform-specific.
* All models are generated placeholders: correct size and proportions, flat colours, no textures. Hand-modelled art replaces them file by file.
* Floors and walls are flat colours rather than textured materials.
* One finish per wall segment (the same on both faces). Separate inside and outside finishes are planned for Milestone 2.
* Single-storey only.
* Selection is one object at a time. Multi-select, copy and paste of sections, and saved room blueprints are Milestone 2.
* No windows yet (Milestone 2).
* The plot is a fixed 48 × 32 m. Plot size options arrive with the sandbox settings.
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

**Milestone 2: Construction.** Windows; the remaining build categories (warehouse, department, staff and customer facilities, decorations, external); multi-select, copy, paste and blueprints; rooms and zones; separate inner and outer wall finishes; plot expansion; picture thumbnails in the build menu.

## How to run

1. Install **Godot 4.8 (.NET version)** and the **.NET 10 SDK**.
2. Open `godot/project.godot` in Godot and wait for the import to finish.
3. Click **Build** (the hammer, top right), then press **F5**.

## How to test

```
dotnet test src/SupermarketTycoon.Core.Tests
godot --path godot -- --smoke-test --screenshots=screenshots
```
