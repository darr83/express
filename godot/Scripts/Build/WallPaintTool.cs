using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;

namespace SupermarketTycoon.Build;

/// <summary>
/// Refinishes one face of existing walls: the face you can see, or with R the far one. Drag along the
/// wall; hold Shift to go round a whole room.
/// </summary>
public sealed class WallPaintTool : BuildTool
{
    private readonly int _materialIndex;
    private readonly List<(EdgePos Edge, Color Color)> _previewSegments = new();
    private Vector2I? _start;
    private Vector2I _current;
    private bool _hasPointer;
    private bool _farFace;

    public WallPaintTool(int materialIndex) => _materialIndex = materialIndex;

    public override string Title => $"Paint walls: {Assets.Core.WallMaterials[_materialIndex].DisplayName}";
    public override string Hint => $"Drag along a wall to paint the side {(_farFace ? "facing away from" : "facing")} you. R switches sides. Shift goes round a room.";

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
        var positive = new List<EdgePos>();
        var negative = new List<EdgePos>();
        foreach (EdgePos e in CurrentEdges())
        {
            if (!Building.HasWall(e)) continue;
            (PaintsPositiveFace(e) ? positive : negative).Add(e);
        }

        _start = null;
        var commands = new List<IBuildCommand>();
        if (positive.Count > 0) commands.Add(new PaintWallFaceCommand(positive, true, _materialIndex));
        if (negative.Count > 0) commands.Add(new PaintWallFaceCommand(negative, false, _materialIndex));
        if (commands.Count == 0) Controller.ShowMessage("There is no wall there to paint", isError: true);
        else if (Run(commands.Count == 1 ? commands[0] : new CompositeCommand("Paint wall", commands)))
            Controller.ShowMessage($"Painted {positive.Count + negative.Count} m of wall");
        Draw();
    }

    public override void Rotate()
    {
        _farFace = !_farFace;
        Controller.RefreshToolText();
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

    private bool PaintsPositiveFace(EdgePos e) => Controller.Walls.CameraSeesPositiveFace(e) != _farFace;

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
        var corner = new CellRect(_current.X * GridConstants.CellsPerTile - 1, _current.Y * GridConstants.CellsPerTile - 1, 2, 2);
        Preview.ShowRect(corner, PreviewLayer.Valid, 0.9f, 0.04f);
        if (_start is null) return;

        _previewSegments.Clear();
        foreach (EdgePos e in CurrentEdges())
            if (Building.HasWall(e)) _previewSegments.Add((e, Assets.WallColor(_materialIndex)));
        Preview.ShowWalls(Building, _previewSegments);
        Controller.ShowMessage($"{_previewSegments.Count} m of wall");
    }
}
