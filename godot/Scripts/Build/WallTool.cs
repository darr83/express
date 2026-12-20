using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Build;

/// <summary>
/// Builds or removes walls. Drag along a grid line for a straight wall; hold Shift while dragging to
/// outline a whole rectangular room.
/// </summary>
public sealed class WallTool : BuildTool
{
    private readonly int _materialIndex;   // -1 removes walls
    private readonly List<(EdgePos Edge, Color Color)> _previewSegments = new();
    private Vector2I? _start;
    private Vector2I _current;
    private bool _hasPointer;

    public WallTool(int materialIndex) => _materialIndex = materialIndex;

    private bool Removing => _materialIndex < 0;

    public override string Title => Removing ? "Remove walls" : $"Wall: {Assets.Core.WallMaterials[_materialIndex].DisplayName}";
    public override string Hint => "Drag along the grid for a wall. Hold Shift to outline a room. Right-click or Esc to cancel.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _hasPointer = ground is not null;
        if (ground is not null) _current = CoordinateMapper.WorldToCorner(ground.Value);
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        if (ground is null) return;
        _current = CoordinateMapper.WorldToCorner(ground.Value);
        _start = _current;
        Draw();
    }

    public override void PrimaryReleased(Vector3? ground, Vector2 screen)
    {
        if (_start is null) return;
        List<EdgePos> edges = CurrentEdges();
        _start = null;
        if (edges.Count > 0)
        {
            if (Removing)
            {
                var command = new RemoveWallsCommand(edges);
                if (Run(command)) Controller.ShowMessage($"Removed {command.RemovedSegments} m of wall");
            }
            else
            {
                var command = new BuildWallsCommand(edges, _materialIndex);
                if (Run(command)) Controller.ShowMessage($"Built {command.ChangedSegments} m of wall");
            }
        }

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

    private List<EdgePos> CurrentEdges()
    {
        if (_start is null) return new List<EdgePos>();
        Vector2I a = _start.Value, b = _current;
        return Input.IsKeyPressed(Key.Shift)
            ? ConstructionSystem.EdgesAroundRect(a.X, a.Y, b.X, b.Y)
            : ConstructionSystem.EdgesAlongLine(a.X, a.Y, b.X, b.Y);
    }

    private void Draw()
    {
        Preview.Clear();
        if (!_hasPointer && _start is null) return;

        // A small marker on the grid corner the wall will start from or run to.
        var corner = new CellRect(_current.X * GridConstants.CellsPerTile - 1, _current.Y * GridConstants.CellsPerTile - 1, 2, 2);
        Preview.ShowRect(corner, Removing ? PreviewLayer.Invalid : PreviewLayer.Valid, 0.9f, 0.04f);
        if (_start is null) return;

        _previewSegments.Clear();
        int count = 0;
        foreach (EdgePos e in CurrentEdges())
        {
            if (Removing)
            {
                if (!Building.HasWall(e)) continue;
                _previewSegments.Add((e, PreviewLayer.Invalid));
                count++;
            }
            else
            {
                bool ok = Building.HasWall(e) || PlacementValidator.CanPlaceWall(Building, e).Ok;
                _previewSegments.Add((e, ok ? Assets.WallColor(_materialIndex) : PreviewLayer.Invalid));
                if (ok) count++;
            }
        }

        Preview.ShowWalls(Building, _previewSegments);
        Controller.ShowMessage($"{count} m of wall");
    }
}
