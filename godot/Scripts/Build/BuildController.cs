using System;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Camera;
using SupermarketTycoon.Core;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Build;

/// <summary>
/// Owns the active construction tool and turns raw input into tool calls. It uses unhandled input,
/// so anything the interface has already dealt with (a click on a button, typing in a text box) never
/// reaches the tools.
/// </summary>
public partial class BuildController : Node
{
    private BuildTool _tool = null!;
    private Vector2 _lastScreen;
    private Vector2 _pressScreen;

    public Simulation Sim { get; private set; } = null!;
    public AssetRegistry Assets { get; private set; } = null!;
    public IsometricCameraRig Camera { get; private set; } = null!;
    public PreviewLayer Preview { get; private set; } = null!;
    public ObjectView Objects { get; private set; } = null!;
    public WallView Walls { get; private set; } = null!;
    public ZoneView Zones { get; private set; } = null!;

    /// <summary>The tool that is currently active.</summary>
    public BuildTool Tool => _tool;

    /// <summary>False while a dialog is open, so tools ignore the keyboard and mouse.</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>True while the current click should add to the selection (Shift or Ctrl held).</summary>
    public bool AddToSelection { get; private set; }

    /// <summary>The equipment last copied with Ctrl+C. It survives tool changes, new games and loads.</summary>
    public ObjectGroup? Clipboard { get; set; }

    public event Action? ToolChanged;

    /// <summary>Esc was pressed with nothing to cancel, so it is free to close a window or open the menu.</summary>
    public event Action? EscapeUnused;

    /// <summary>A plain click (no drag) with the Select tool that selected nothing: the screen position.</summary>
    public event Action<Vector2>? EmptyClick;

    /// <summary>A message for the hint bar: text and whether it is an error. Empty text clears it.</summary>
    public event Action<string, bool>? MessageChanged;

    public void Setup(AssetRegistry assets, IsometricCameraRig camera, PreviewLayer preview, ObjectView objects, WallView walls, ZoneView zones)
    {
        Assets = assets;
        Camera = camera;
        Preview = preview;
        Objects = objects;
        Walls = walls;
        Zones = zones;
        Preview.SetWallMesh(assets.WallMesh);
    }

    public void Bind(Simulation sim)
    {
        if (Sim is not null) Sim.Construction.HistoryChanged -= OnHistoryChanged;
        Sim = sim;
        Sim.Construction.HistoryChanged += OnHistoryChanged;
        SetTool(new SelectTool());
    }

    public void SetTool(BuildTool tool)
    {
        _tool?.Deactivate();
        Preview.Clear();
        ClearMessage();
        _tool = tool;
        _tool.Attach(this);
        _tool.Activate();
        ToolChanged?.Invoke();
        _tool.PointerMoved(Camera.GroundPoint(_lastScreen), _lastScreen);
    }

    /// <summary>Tells the interface that the active tool's title or hint changed.</summary>
    public void RefreshToolText() => ToolChanged?.Invoke();

    public void ShowMessage(string text, bool isError = false) => MessageChanged?.Invoke(text, isError);

    public void ClearMessage() => MessageChanged?.Invoke("", false);

    public void Undo()
    {
        if (Sim.Construction.Undo()) ShowMessage("Undone");
    }

    public void Redo()
    {
        if (Sim.Construction.Redo()) ShowMessage("Redone");
    }

    /// <summary>Starts placing a copy of whatever was last copied.</summary>
    public void Paste()
    {
        if (Clipboard is null) ShowMessage("Nothing has been copied yet", isError: true);
        else SetTool(new PasteTool(Clipboard));
    }

    private void OnHistoryChanged()
    {
        // Selections and half-finished drags may refer to things that no longer exist.
        _tool.Refresh();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled || _tool is null) return;

        switch (@event)
        {
            case InputEventMouseMotion motion:
                _lastScreen = motion.Position;
                _tool.PointerMoved(Camera.GroundPoint(motion.Position), motion.Position);
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _lastScreen = button.Position;
                AddToSelection = button.ShiftPressed || button.CtrlPressed;
                if (button.Pressed)
                {
                    _pressScreen = button.Position;
                    _tool.PrimaryPressed(Camera.GroundPoint(button.Position), button.Position);
                }
                else
                {
                    _tool.PrimaryReleased(Camera.GroundPoint(button.Position), button.Position);
                    if (_tool is SelectTool { Selection.Count: 0 } && _pressScreen.DistanceTo(button.Position) < 5f) EmptyClick?.Invoke(button.Position);
                }
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
                CancelOrSelect();
                GetViewport().SetInputAsHandled();
                break;

            case InputEventKey { Pressed: true } key:
                HandleKey(key);
                break;
        }
    }

    private void HandleKey(InputEventKey key)
    {
        // Undo and redo repeat while held; everything else acts once per press.
        if (key.IsAction(InputSetup.Undo, true)) Undo();
        else if (key.IsAction(InputSetup.Redo, true)) Redo();
        else if (key.Echo) return;
        else if (key.IsAction(InputSetup.RotateObject, true)) _tool.Rotate();
        else if (key.IsAction(InputSetup.DeleteObject, true)) _tool.Delete();
        else if (key.IsAction(InputSetup.Duplicate, true)) _tool.Duplicate();
        else if (key.IsAction(InputSetup.Copy, true)) _tool.Copy();
        else if (key.IsAction(InputSetup.Paste, true)) Paste();
        else if (key.IsAction(InputSetup.Cancel, true))
        {
            if (!CancelOrSelect()) EscapeUnused?.Invoke();
        }
        else return;

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Cancels what the tool is doing; if it was doing nothing, goes back to the Select tool. False if there was nothing to do.</summary>
    private bool CancelOrSelect()
    {
        if (_tool.Cancel()) return true;
        if (_tool is SelectTool) return false;
        SetTool(new SelectTool());
        return true;
    }

    public override void _Process(double delta)
    {
        // Keep the preview under the pointer while the camera moves beneath a stationary mouse.
        if (!InputEnabled || _tool is null) return;
        if (Input.IsActionPressed(InputSetup.PanLeft) || Input.IsActionPressed(InputSetup.PanRight) ||
            Input.IsActionPressed(InputSetup.PanUp) || Input.IsActionPressed(InputSetup.PanDown))
        {
            _tool.PointerMoved(Camera.GroundPoint(_lastScreen), _lastScreen);
        }
    }
}
