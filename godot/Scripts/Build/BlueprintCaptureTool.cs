using System;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Build;

/// <summary>Drag a rectangle round part of the store to save it as a blueprint.</summary>
public sealed class BlueprintCaptureTool : BuildTool
{
    private readonly Action<Blueprint> _onCaptured;
    private TilePos? _start;
    private TilePos _current;
    private bool _hasPointer;

    /// <param name="onCaptured">Called with the captured design; the caller asks for a name and saves it.</param>
    public BlueprintCaptureTool(Action<Blueprint> onCaptured) => _onCaptured = onCaptured;

    public override string Title => "Save a blueprint";
    public override string Hint => "Drag a box round the rooms and equipment to save. Right-click or Esc to cancel.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _hasPointer = ground is not null;
        if (ground is not null) _current = CoordinateMapper.WorldToTile(ground.Value);
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        if (ground is null) return;
        _current = CoordinateMapper.WorldToTile(ground.Value);
        _start = _current;
        Draw();
    }

    public override void PrimaryReleased(Vector3? ground, Vector2 screen)
    {
        if (_start is null) return;
        TileRect rect = TileRect.FromCorners(_start.Value, _current).Intersection(Building.PlotTiles);
        _start = null;
        Draw();
        if (rect.IsEmpty) return;
        Blueprint blueprint = Blueprint.Capture(Building, rect, "");
        if (blueprint.IsEmpty) Controller.ShowMessage("There is nothing in that area to save", isError: true);
        else _onCaptured(blueprint);
    }

    public override bool Cancel()
    {
        if (_start is null) return false;
        _start = null;
        Draw();
        return true;
    }

    public override void Refresh() => _start = null;

    private void Draw()
    {
        Preview.Clear();
        if (!_hasPointer && _start is null) return;
        TileRect rect = TileRect.FromCorners(_start ?? _current, _current).Intersection(Building.PlotTiles);
        if (rect.IsEmpty) return;
        Preview.ShowRect(rect.ToCells(), PreviewLayer.Selected, 0.35f, 0.06f);
        if (_start is not null) Controller.ShowMessage($"{rect.W} × {rect.D} m");
    }
}
