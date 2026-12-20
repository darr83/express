using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Build;

/// <summary>Lays or removes floor by dragging out a rectangle of 1 m tiles.</summary>
public sealed class FloorTool : BuildTool
{
    private readonly int _materialIndex;   // -1 removes floor
    private TilePos? _start;
    private TilePos _current;
    private bool _hasPointer;

    public FloorTool(int materialIndex) => _materialIndex = materialIndex;

    private bool Removing => _materialIndex < 0;

    public override string Title => Removing ? "Remove floor" : $"Floor: {Assets.Core.FloorMaterials[_materialIndex].DisplayName}";
    public override string Hint => "Drag to mark out an area. Right-click or Esc to cancel.";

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
        var command = new PaintFloorCommand(rect, _materialIndex);
        if (Run(command))
            Controller.ShowMessage($"{(Removing ? "Removed" : "Laid")} {command.ChangedTiles} m² of floor");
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
        Color color = Removing ? PreviewLayer.Invalid : Assets.FloorColor(_materialIndex);
        Preview.ShowRect(rect.ToCells(), color, Removing ? 0.45f : 0.75f);
        if (_start is not null) Controller.ShowMessage($"{rect.W} × {rect.D} m  ({rect.W * rect.D} m²)");
    }
}
