using Godot;

namespace SupermarketTycoon.Bridge;

/// <summary>
/// Declares the game's input actions in one place. They are registered in code so they are plain to read
/// and review, and can later be exposed for rebinding in the settings menu.
/// </summary>
public static class InputSetup
{
    public const string PanLeft = "camera_pan_left";
    public const string PanRight = "camera_pan_right";
    public const string PanUp = "camera_pan_up";
    public const string PanDown = "camera_pan_down";
    public const string ZoomIn = "camera_zoom_in";
    public const string ZoomOut = "camera_zoom_out";
    public const string RotateViewLeft = "camera_rotate_left";
    public const string RotateViewRight = "camera_rotate_right";
    public const string RotateObject = "build_rotate";
    public const string DeleteObject = "build_delete";
    public const string Cancel = "build_cancel";
    public const string Duplicate = "build_duplicate";
    public const string Copy = "build_copy";
    public const string Paste = "build_paste";
    public const string Undo = "build_undo";
    public const string Redo = "build_redo";
    public const string CycleWalls = "view_cycle_walls";
    public const string ToggleGrid = "view_toggle_grid";
    public const string TogglePause = "time_toggle_pause";
    public const string Speed1 = "time_speed_1";
    public const string Speed2 = "time_speed_2";
    public const string Speed3 = "time_speed_3";
    public const string Speed4 = "time_speed_4";

    public static void EnsureActions()
    {
        Add(PanLeft, Key(Godot.Key.A), Key(Godot.Key.Left));
        Add(PanRight, Key(Godot.Key.D), Key(Godot.Key.Right));
        Add(PanUp, Key(Godot.Key.W), Key(Godot.Key.Up));
        Add(PanDown, Key(Godot.Key.S), Key(Godot.Key.Down));
        Add(ZoomIn, Key(Godot.Key.Equal), Key(Godot.Key.KpAdd));
        Add(ZoomOut, Key(Godot.Key.Minus), Key(Godot.Key.KpSubtract));
        Add(RotateViewLeft, Key(Godot.Key.Q));
        Add(RotateViewRight, Key(Godot.Key.E));
        Add(RotateObject, Key(Godot.Key.R));
        Add(DeleteObject, Key(Godot.Key.Delete), Key(Godot.Key.Backspace));
        Add(Cancel, Key(Godot.Key.Escape));
        Add(Duplicate, Key(Godot.Key.D, ctrl: true));
        Add(Copy, Key(Godot.Key.C, ctrl: true));
        Add(Paste, Key(Godot.Key.V, ctrl: true));
        Add(Undo, Key(Godot.Key.Z, ctrl: true));
        Add(Redo, Key(Godot.Key.Y, ctrl: true), Key(Godot.Key.Z, ctrl: true, shift: true));
        Add(CycleWalls, Key(Godot.Key.Tab));
        Add(ToggleGrid, Key(Godot.Key.G));
        Add(TogglePause, Key(Godot.Key.Space));
        Add(Speed1, Key(Godot.Key.Key1));
        Add(Speed2, Key(Godot.Key.Key2));
        Add(Speed3, Key(Godot.Key.Key3));
        Add(Speed4, Key(Godot.Key.Key4));
    }

    private static InputEventKey Key(Key key, bool ctrl = false, bool shift = false) =>
        new() { PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift };

    private static void Add(string action, params InputEvent[] events)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (InputEvent e in events) InputMap.ActionAddEvent(action, e);
    }
}
