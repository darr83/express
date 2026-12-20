using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Build;

/// <summary>Places copies of one piece of equipment, snapped to the 0.25 m grid.</summary>
public sealed class ObjectTool : BuildTool
{
    private readonly int _defIndex;
    private Rotation _rotation;
    private Vector3? _pointer;

    public ObjectTool(int defIndex, Rotation rotation = Rotation.R0)
    {
        _defIndex = defIndex;
        _rotation = rotation;
    }

    private EquipmentDef Def => Assets.Core.Equipment[_defIndex];

    public override string Title => Def.DisplayName;
    public override string Hint => "Click to place. R rotates. Right-click or Esc to stop.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        _pointer = ground;
        if (ground is null) return;
        CellPos position = CoordinateMapper.PositionCentredOn(Def, _rotation, ground.Value);
        Run(new PlaceObjectCommand(_defIndex, position, _rotation));
        Draw();
    }

    public override void Rotate()
    {
        _rotation = _rotation.Next();
        Draw();
    }

    private void Draw()
    {
        Preview.Clear();
        if (_pointer is null) return;
        CellPos position = CoordinateMapper.PositionCentredOn(Def, _rotation, _pointer.Value);
        PlacementResult result = PlacementValidator.CanPlaceObject(Building, Def, position, _rotation);
        DrawPlacement(Preview, Assets.Equipment(_defIndex), Def, position, _rotation, result.Ok);
        if (!result.Ok) Controller.ShowMessage(result.Message, isError: true);
        else Controller.ClearMessage();
    }

    /// <summary>Shows a ghost of the object with its footprint and access zones.</summary>
    public static void DrawPlacement(PreviewLayer preview, EquipmentDefinition definition, EquipmentDef def, CellPos position, Rotation rotation, bool valid)
    {
        Color tint = valid ? PreviewLayer.Valid : PreviewLayer.Invalid;
        preview.ShowGhost(definition.Scene!, CoordinateMapper.ObjectTransform(def, position, rotation), tint);
        preview.ShowRect(Footprints.Footprint(def, position, rotation), tint, 0.5f);
        preview.ShowRect(Footprints.Clearance(def, position, rotation), PreviewLayer.Access, 0.28f);
        preview.ShowRect(Footprints.BackClearance(def, position, rotation), PreviewLayer.Access, 0.28f);
    }
}
