using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>
/// Puts down copies of a group of equipment (from Ctrl+C / Ctrl+V, or Ctrl+D on a selection). The whole
/// group is placed as one undo step, and only if every piece fits.
/// </summary>
public sealed class PasteTool : BuildTool
{
    private ObjectGroup _group;
    private Vector3? _pointer;

    public PasteTool(ObjectGroup group) => _group = group;

    public override string Title => _group.Items.Count == 1 ? "Paste 1 item" : $"Paste {_group.Items.Count} items";
    public override string Hint => "Click to place the copy. R rotates. Right-click or Esc to stop.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        if (ground is null) return;
        CellPos anchor = Anchor(ground.Value);
        var commands = new List<IBuildCommand>(_group.Items.Count);
        foreach (ObjectGroup.Item item in _group.Items)
            commands.Add(new PlaceObjectCommand(item.DefIndex, new CellPos(anchor.X + item.Offset.X, anchor.Z + item.Offset.Z), item.Rotation));
        string description = commands.Count == 1 ? "Paste object" : $"Paste {commands.Count} objects";
        Run(new CompositeCommand(description, commands));
        Draw();
    }

    public override void Rotate()
    {
        _group = _group.Rotated(Assets.Core);
        Draw();
    }

    /// <summary>The minimum corner of the group so that it is centred on the pointer, on the placement grid.</summary>
    private CellPos Anchor(Vector3 ground)
    {
        const float cell = GridConstants.CellSize;
        return CoordinateMapper.SnapForPlacement(new CellPos(
            Mathf.RoundToInt(ground.X / cell - _group.WidthCells * 0.5f),
            Mathf.RoundToInt(ground.Z / cell - _group.DepthCells * 0.5f)));
    }

    private void Draw()
    {
        Preview.Clear();
        if (_pointer is null) return;
        CellPos anchor = Anchor(_pointer.Value);
        PlacementResult firstFailure = PlacementResult.Success;
        foreach (ObjectGroup.Item item in _group.Items)
        {
            EquipmentDef def = Assets.Core.Equipment[item.DefIndex];
            var position = new CellPos(anchor.X + item.Offset.X, anchor.Z + item.Offset.Z);
            PlacementResult result = PlacementValidator.CanPlaceObject(Building, def, position, item.Rotation);
            if (!result.Ok && firstFailure.Ok) firstFailure = result;
            Color tint = result.Ok ? PreviewLayer.Valid : PreviewLayer.Invalid;
            Preview.ShowGhost(Assets.Equipment(item.DefIndex).Scene!, CoordinateMapper.ObjectTransform(def, position, item.Rotation), tint);
            Preview.ShowRect(Footprints.Footprint(def, position, item.Rotation), tint, 0.5f);
        }

        if (!firstFailure.Ok) Controller.ShowMessage(firstFailure.Message, isError: true);
        else Controller.ClearMessage();
    }
}
