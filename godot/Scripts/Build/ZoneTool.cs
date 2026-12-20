using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Build;

/// <summary>Marks what an area is for (sales floor, warehouse, staff area...) by dragging out a rectangle.</summary>
public sealed class ZoneTool : BuildTool
{
    private readonly ZoneType _zone;   // None clears
    private TilePos? _start;
    private TilePos _current;
    private bool _hasPointer;

    public ZoneTool(ZoneType zone) => _zone = zone;

    public override string Title => _zone == ZoneType.None ? "Clear zone" : $"Zone: {ZoneInfo.Name(_zone)}";
    public override string Hint => "Drag to mark out an area. Right-click or Esc to cancel.";

    public override void Activate() => Controller.Zones.ToolActive = true;

    public override void Deactivate() => Controller.Zones.ToolActive = false;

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
        TileRect rect = TileRect.FromCorners(_start.Value, _current);
        _start = null;
        if (Run(new PaintZoneCommand(rect, _zone)))
            Controller.ShowMessage(_zone == ZoneType.None ? "Zone cleared" : $"Marked as {ZoneInfo.Name(_zone).ToLowerInvariant()}");
        Draw();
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
        Preview.ShowRect(rect.ToCells(), _zone == ZoneType.None ? PreviewLayer.Invalid : ZoneView.ColorOf(_zone), 0.6f, 0.06f);
        if (_start is not null) Controller.ShowMessage($"{rect.W} × {rect.D} m  ({rect.W * rect.D} m²)");
    }
}
