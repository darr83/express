using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Build;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Dev;

/// <summary>
/// Automated end-to-end check of the running game, used during development and by CI. It is only active
/// when the game is started with the user argument "--smoke-test":
///
///     godot --path godot -- --smoke-test [--screenshots=some/folder]
///
/// It builds a small store through the real tools and commands, checks the result, saves and reloads
/// it, optionally writes screenshots, and exits with code 0 on success or 1 on failure.
/// </summary>
public partial class SmokeTest : Node
{
    private readonly List<string> _failures = new();
    private Main _main = null!;
    private string? _screenshotDir;

    public static bool Requested => Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke-test") >= 0;

    public override void _Ready()
    {
        _main = GetParent<Main>();
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--screenshots=", StringComparison.Ordinal)) _screenshotDir = arg["--screenshots=".Length..];
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await Frames(3);
            await Run();
        }
        catch (Exception e)
        {
            _failures.Add($"Exception: {e}");
        }

        foreach (string failure in _failures) GD.PrintErr($"[smoke] FAIL: {failure}");
        GD.Print(_failures.Count == 0 ? "[smoke] PASSED" : $"[smoke] FAILED ({_failures.Count})");
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        GameRoot game = GameRoot.Instance;
        BuildController build = _main.Build;
        var reg = game.Assets.Core;

        await RealInputChecks();
        BuildingModel b = game.Sim.Building;

        // --- floors, through the floor tool ---
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("vinyl_light")), new Vector3(8.5f, 0, 6.5f), new Vector3(27.5f, 0, 19.5f));
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("concrete")), new Vector3(28.5f, 0, 6.5f), new Vector3(35.5f, 0, 19.5f));
        Drag(new FloorTool(reg.FloorMaterials.IndexOf("paving")), new Vector3(8.5f, 0, 20.5f), new Vector3(35.5f, 0, 23.5f));
        Check(b.HasFloor(new TilePos(8, 6)) && b.HasFloor(new TilePos(35, 19)) && !b.HasFloor(new TilePos(7, 6)), "floors laid by the floor tool");

        // --- walls, through the wall tool (straight lines) and commands (room outline) ---
        int brick = reg.WallMaterials.IndexOf("brick_red");
        Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(8, 6, 36, 20), brick));
        Drag(new WallTool(reg.WallMaterials.IndexOf("plaster_white")), new Vector3(28f, 0, 6f), new Vector3(28f, 0, 20f));
        Check(b.Walls.Count == 2 * 28 + 2 * 14 + 14, $"wall count was {b.Walls.Count}");

        // --- doors, through the door tool ---
        Click(new OpeningTool(reg.Openings.IndexOf("door_auto_entrance")), new Vector3(14.4f, 0, 20.05f));
        Click(new OpeningTool(reg.Openings.IndexOf("door_single")), new Vector3(28.05f, 0, 12.5f));
        Click(new OpeningTool(reg.Openings.IndexOf("door_double")), new Vector3(36.04f, 0, 10.2f));
        Check(b.Openings.Count == 3, $"door count was {b.Openings.Count}");

        // --- equipment ---
        int single = reg.Equipment.IndexOf("gondola_single_1000");
        int dbl = reg.Equipment.IndexOf("gondola_double_1000");
        int end = reg.Equipment.IndexOf("gondola_end_1000");
        for (int i = 0; i < 8; i++) Place(single, new CellPos(36 + i * 4, 24), Rotation.R0);                 // along the back wall
        for (int aisle = 0; aisle < 3; aisle++)
        {
            int x = 44 + aisle * 20;
            for (int i = 0; i < 4; i++) Place(dbl, new CellPos(x, 40 + i * 4), Rotation.R90);
            Place(end, new CellPos(x, 56), Rotation.R0);
        }

        int chiller = reg.Equipment.IndexOf("chiller_multideck_1000");
        for (int i = 0; i < 5; i++) Place(chiller, new CellPos(32, 36 + i * 4), Rotation.R90);               // along the left wall
        Place(reg.Equipment.IndexOf("chiller_drinks_glassdoor_1000"), new CellPos(32, 56), Rotation.R90);
        Place(reg.Equipment.IndexOf("chiller_drinks_glassdoor_1000"), new CellPos(32, 60), Rotation.R90);
        int upright = reg.Equipment.IndexOf("freezer_upright_glassdoor_1000");
        for (int i = 0; i < 4; i++) Place(upright, new CellPos(108, 28 + i * 4), Rotation.R270);             // along the right wall
        Place(reg.Equipment.IndexOf("freezer_chest_island_2000"), new CellPos(96, 56), Rotation.R90);
        Place(reg.Equipment.IndexOf("checkout_belt_3000"), new CellPos(68, 66), Rotation.R90);
        Place(reg.Equipment.IndexOf("checkout_kiosk_2000"), new CellPos(84, 66), Rotation.R270);
        Place(reg.Equipment.IndexOf("self_checkout_1000"), new CellPos(96, 72), Rotation.R180);
        Place(reg.Equipment.IndexOf("self_checkout_1000"), new CellPos(102, 72), Rotation.R180);
        int placed = b.Objects.Count;
        Check(placed == 8 + 15 + 5 + 2 + 4 + 1 + 4, $"equipment count was {placed}");

        // --- object tool: ghost, rotation, a valid and an invalid placement ---
        var objectTool = new ObjectTool(single);
        build.SetTool(objectTool);
        objectTool.PointerMoved(new Vector3(31f, 0, 17f), Vector2.Zero);
        objectTool.Rotate();
        objectTool.PrimaryPressed(new Vector3(31f, 0, 17f), Vector2.Zero);
        Check(b.Objects.Count == placed + 1, "object tool placed a shelf in the stock room");
        objectTool.PrimaryPressed(new Vector3(31f, 0, 17f), Vector2.Zero);
        Check(b.Objects.Count == placed + 1, "object tool refused to place a shelf on top of another");

        // --- select tool: select, rotate, move by dragging, delete, undo ---
        var select = new SelectTool();
        build.SetTool(select);
        PlacedObject kiosk = FindObject(b, "checkout_kiosk_2000");
        Vector3 kioskCentre = CoordinateMapper.ObjectTransform(b.DefOf(kiosk), kiosk.Position, kiosk.Rotation).Origin;
        Vector2 kioskScreen = _main.CameraRig.Camera.UnprojectPosition(kioskCentre + new Vector3(0, 0.4f, 0));
        select.PointerMoved(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.PrimaryPressed(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.PrimaryReleased(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        select.Rotate();
        Check(b.Objects[kiosk.Id].Rotation == kiosk.Rotation.Next(), "select tool rotated the counter till");
        build.Undo();
        Check(b.Objects[kiosk.Id].Rotation == kiosk.Rotation, "undo restored the rotation");

        select.PrimaryPressed(_main.CameraRig.GroundPoint(kioskScreen), kioskScreen);
        Vector2 target = _main.CameraRig.Camera.UnprojectPosition(kioskCentre + new Vector3(0.5f, 0.4f, 0f));
        select.PointerMoved(_main.CameraRig.GroundPoint(target), target);
        await Frames(2);
        if (_screenshotDir is not null) await Screenshot("3_moving");
        select.PrimaryReleased(_main.CameraRig.GroundPoint(target), target);
        Check(b.Objects[kiosk.Id].Position != kiosk.Position, "select tool moved the counter till by dragging");

        select.Delete();
        Check(!b.Objects.ContainsKey(kiosk.Id), "select tool deleted the counter till");
        build.Undo();
        Check(b.Objects.ContainsKey(kiosk.Id), "undo restored the deleted counter till");
        build.SetTool(new SelectTool());

        // --- views ---
        await Frames(4);
        if (_screenshotDir is not null) await Screenshot("1_cutaway");
        _main.CycleWallMode();
        await Frames(3);
        if (_screenshotDir is not null) await Screenshot("2_walls_up");
        _main.CycleWallMode();
        _main.CycleWallMode();
        _main.CameraRig.RotateView(1);
        _main.CameraRig.Zoom(0.45f);
        await Frames(60);
        if (_screenshotDir is not null) await Screenshot("4_rotated_zoomed");
        _main.CameraRig.RotateView(1);
        _main.CameraRig.Zoom(0.5f);
        await Frames(60);
        if (_screenshotDir is not null) await Screenshot("5_close");

        // --- save and load round trip through the real slot files ---
        int floors = CountFloors(b), walls = b.Walls.Count, doors = b.Openings.Count, objects = b.Objects.Count;
        string slotPath = Persistence.SaveSlotService.PathOf(Persistence.SaveSlotService.SlotCount);
        byte[]? previous = System.IO.File.Exists(slotPath) ? System.IO.File.ReadAllBytes(slotPath) : null;
        try
        {
            Check(game.SaveToSlot(Persistence.SaveSlotService.SlotCount, "Smoke test store") is null, "saved to a slot");
            game.NewGame(new GameSettings());
            await Frames(2);
            Check(game.Sim.Building.Objects.Count == 0 && game.Sim.Building.Walls.Count == 0, "new game is empty");
            (string? error, IReadOnlyList<string> warnings) = game.LoadFromSlot(Persistence.SaveSlotService.SlotCount);
            Check(error is null, $"load error: {error}");
            Check(warnings.Count == 0, $"load warnings: {string.Join("; ", warnings)}");
            BuildingModel loaded = game.Sim.Building;
            Check(CountFloors(loaded) == floors && loaded.Walls.Count == walls && loaded.Openings.Count == doors && loaded.Objects.Count == objects,
                "loaded store matches what was saved");
            Check(game.StoreName == "Smoke test store", "store name restored");
            await Frames(4);
            if (_screenshotDir is not null) await Screenshot("6_reloaded");
        }
        finally
        {
            if (previous is not null) System.IO.File.WriteAllBytes(slotPath, previous);
            else Persistence.SaveSlotService.Delete(Persistence.SaveSlotService.SlotCount);
        }
    }

    /// <summary>
    /// Drives the game with genuine mouse and keyboard events, so the whole chain is covered:
    /// interface buttons, unhandled input reaching the tools, and dialogs blocking the world.
    /// </summary>
    private async Task RealInputChecks()
    {
        GameRoot game = GameRoot.Instance;
        BuildingModel b = game.Sim.Building;

        await ClickButton("Floors");
        await ClickButton("Grey vinyl");
        Check(_main.Build.Tool is FloorTool, "build menu selected the floor tool");

        Vector2 from = ScreenOf(new Vector3(2.5f, 0, 2.5f)), to = ScreenOf(new Vector3(5.5f, 0, 4.5f));
        await Mouse(from, MouseButton.Left, true);
        await MouseMove(to);
        await Mouse(to, MouseButton.Left, false);
        Check(b.HasFloor(new TilePos(2, 2)) && b.HasFloor(new TilePos(5, 4)) && !b.HasFloor(new TilePos(6, 4)), "dragging with the mouse laid a 4 x 3 m floor");

        await ClickButton("Shelving");
        if (_screenshotDir is not null) await Screenshot("0_build_menu");
        await ClickButton("Single-sided gondola 1 m");
        Vector2 spot = ScreenOf(new Vector3(4f, 0, 3f));
        await MouseMove(spot);
        await Key(Godot.Key.R);
        await Mouse(spot, MouseButton.Left, true);
        await Mouse(spot, MouseButton.Left, false);
        Check(b.Objects.Count == 1, "clicking with the mouse placed a shelf");
        foreach (PlacedObject o in b.Objects.Values)
        {
            Check(o.Rotation == Rotation.R90, "the R key rotated the shelf before placing");
            Check(o.Position.X % GridConstants.PlacementSnapCells == 0 && o.Position.Z % GridConstants.PlacementSnapCells == 0, "the shelf snapped to the half-metre grid");
        }

        await Mouse(spot, MouseButton.Right, true);
        Check(_main.Build.Tool is SelectTool, "right-click returned to the select tool");

        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 0, "Ctrl+Z removed the shelf");
        await Key(Godot.Key.Y, ctrl: true);
        Check(b.Objects.Count == 1, "Ctrl+Y put it back");

        // While the save window is open, clicks and keys must not reach the world.
        await ClickButton("Save");
        if (_screenshotDir is not null) await Screenshot("0_save_dialog");
        Check(!_main.Build.InputEnabled, "tools are disabled while the save window is open");
        await Mouse(spot, MouseButton.Left, true);
        await Mouse(spot, MouseButton.Left, false);
        await Key(Godot.Key.Z, ctrl: true);
        Check(b.Objects.Count == 1, "input did not leak through the save window");
        await Key(Godot.Key.Escape);
        Check(_main.Build.InputEnabled, "Esc closed the save window");

        // Start the scripted build from a clean plot.
        game.NewGame(new GameSettings());
        await Frames(2);
    }

    private Vector2 ScreenOf(Vector3 world) => _main.CameraRig.Camera.UnprojectPosition(world);

    private async Task ClickButton(string text)
    {
        Button? button = FindButton(_main.UI, text);
        if (button is null)
        {
            _failures.Add($"no button '{text}'");
            return;
        }

        Vector2 centre = button.GetGlobalRect().GetCenter();
        await MouseMove(centre);
        await Mouse(centre, MouseButton.Left, true);
        await Mouse(centre, MouseButton.Left, false);
    }

    private static Button? FindButton(Node node, string text)
    {
        if (node is Button { Visible: true } button && button.IsVisibleInTree())
        {
            if (button.Text == text) return button;
            foreach (Node inner in button.FindChildren("*", "Label", true, false))
                if (inner is Label label && label.Text == text) return button;
        }

        foreach (Node child in node.GetChildren())
        {
            Button? found = FindButton(child, text);
            if (found is not null) return found;
        }

        return null;
    }

    private async Task Mouse(Vector2 position, MouseButton button, bool pressed)
    {
        Input.ParseInputEvent(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = button, Pressed = pressed });
        await Frames(2);
    }

    private async Task MouseMove(Vector2 position)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        await Frames(2);
    }

    private async Task Key(Key key, bool ctrl = false)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = false });
        await Frames(1);
    }

    // ---- helpers ----

    private void Check(bool condition, string what)
    {
        if (condition) GD.Print($"[smoke] ok: {what}");
        else _failures.Add(what);
    }

    private void Execute(IBuildCommand command)
    {
        PlacementResult r = GameRoot.Instance.Sim.Construction.Execute(command);
        if (!r.Ok) _failures.Add($"{command.Description} failed: {r.Message}");
    }

    private void Place(int defIndex, CellPos position, Rotation rotation)
    {
        PlacementResult r = GameRoot.Instance.Sim.Construction.Execute(new PlaceObjectCommand(defIndex, position, rotation));
        if (!r.Ok) _failures.Add($"placing {GameRoot.Instance.Assets.Core.Equipment[defIndex].Id} at {position} failed: {r.Message}");
    }

    private void Drag(BuildTool tool, Vector3 from, Vector3 to)
    {
        _main.Build.SetTool(tool);
        tool.PointerMoved(from, Vector2.Zero);
        tool.PrimaryPressed(from, Vector2.Zero);
        tool.PointerMoved(to, Vector2.Zero);
        tool.PrimaryReleased(to, Vector2.Zero);
    }

    private void Click(BuildTool tool, Vector3 at)
    {
        _main.Build.SetTool(tool);
        tool.PointerMoved(at, Vector2.Zero);
        tool.PrimaryPressed(at, Vector2.Zero);
        tool.PrimaryReleased(at, Vector2.Zero);
    }

    private static PlacedObject FindObject(BuildingModel b, string defId)
    {
        foreach (PlacedObject o in b.Objects.Values)
            if (b.DefOf(o).Id == defId) return o;
        throw new InvalidOperationException($"No {defId} in the store.");
    }

    private static int CountFloors(BuildingModel b)
    {
        int n = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasFloor(new TilePos(x, z))) n++;
        return n;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Screenshot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = GetViewport().GetTexture().GetImage();
        System.IO.Directory.CreateDirectory(_screenshotDir!);
        string path = System.IO.Path.Combine(_screenshotDir!, name + ".png");
        Error error = image.SavePng(path);
        if (error != Error.Ok) _failures.Add($"could not write {path}: {error}");
    }
}
