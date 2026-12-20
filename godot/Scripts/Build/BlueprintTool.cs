using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>Places a saved blueprint: floors, zones, walls, doors, windows and equipment in one go.</summary>
public sealed class BlueprintTool : BuildTool
{
    private readonly List<(EdgePos Edge, Color Color)> _previewSegments = new();
    private Blueprint _blueprint;
    private Vector3? _pointer;

    public BlueprintTool(Blueprint blueprint) => _blueprint = blueprint;

    public override string Title => $"Blueprint: {_blueprint.Name}";
    public override string Hint => "Click to build it. R rotates. Right-click or Esc to stop.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        if (ground is null) return;
        TilePos origin = Origin(ground.Value);
        if (!Fits(origin))
        {
            Controller.ShowMessage("Outside the plot", isError: true);
            return;
        }

        if (Run(_blueprint.ToCommand(Assets.Core, origin))) Controller.ShowMessage($"Built '{_blueprint.Name}'");
        Draw(keepMessage: true);
    }

    public override void Rotate()
    {
        _blueprint = _blueprint.Rotated(Assets.Core);
        Draw();
    }

    /// <summary>The tile for the design's minimum corner so that it is centred on the pointer.</summary>
    private TilePos Origin(Vector3 ground) =>
        new(Mathf.RoundToInt(ground.X - _blueprint.Width * 0.5f), Mathf.RoundToInt(ground.Z - _blueprint.Depth * 0.5f));

    private bool Fits(TilePos origin) =>
        origin.X >= 0 && origin.Z >= 0 && origin.X + _blueprint.Width <= Building.WidthTiles && origin.Z + _blueprint.Depth <= Building.DepthTiles;

    private void Draw(bool keepMessage = false)
    {
        Preview.Clear();
        if (_pointer is null) return;
        const int n = GridConstants.CellsPerTile;
        TilePos origin = Origin(_pointer.Value);
        bool fits = Fits(origin);
        Color tint = fits ? PreviewLayer.Valid : PreviewLayer.Invalid;
        Preview.ShowRect(new TileRect(origin.X, origin.Z, _blueprint.Width, _blueprint.Depth).ToCells(), tint, 0.22f, 0.04f);

        DefinitionRegistry reg = Assets.Core;
        _previewSegments.Clear();
        foreach (Blueprint.WallItem w in _blueprint.Walls)
        {
            Color color = fits && reg.WallMaterials.TryGetIndex(w.Negative, out int material) ? Assets.WallColor(material) : PreviewLayer.Invalid;
            _previewSegments.Add((new EdgePos(origin.X + w.X, origin.Z + w.Z, (EdgeAxis)w.Axis), color));
        }

        Preview.ShowWalls(Building, _previewSegments);

        foreach (Blueprint.ObjectItem o in _blueprint.Objects)
        {
            if (!reg.Equipment.TryGetIndex(o.Def, out int index)) continue;
            EquipmentDef def = reg.Equipment[index];
            var position = new CellPos(origin.X * n + o.X, origin.Z * n + o.Z);
            var rotation = (Rotation)(o.Rot & 3);
            bool free = fits && !Occupied(Footprints.Footprint(def, position, rotation));
            Preview.ShowGhost(Assets.Equipment(index).Scene!, CoordinateMapper.ObjectTransform(def, position, rotation), free ? PreviewLayer.Valid : PreviewLayer.Invalid);
        }

        if (keepMessage) return;
        if (!fits) Controller.ShowMessage("Outside the plot", isError: true);
        else Controller.ShowMessage($"{_blueprint.Width} × {_blueprint.Depth} m");
    }

    private bool Occupied(CellRect footprint)
    {
        for (int z = footprint.Z; z < footprint.MaxZ; z++)
            for (int x = footprint.X; x < footprint.MaxX; x++)
                if (Building.GetObjectIdAt(new CellPos(x, z)) != 0) return true;
        return false;
    }
}
