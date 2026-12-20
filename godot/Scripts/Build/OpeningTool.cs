using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Build;

/// <summary>Places a door or window into an existing wall.</summary>
public sealed class OpeningTool : BuildTool
{
    private readonly int _defIndex;
    private EdgePos? _edge;
    private bool _flipped;

    public OpeningTool(int defIndex) => _defIndex = defIndex;

    private OpeningDefinition Definition => Assets.Opening(_defIndex);

    public override string Title => Definition.DisplayName;
    public override string Hint => "Point at a wall and click to place. R flips which way it faces. Right-click or Esc to stop.";

    public override void PointerMoved(Vector3? ground, Vector2 screen)
    {
        _edge = ground is null ? null : CoordinateMapper.OpeningStartNear(ground.Value, Definition.SpanTiles);
        Draw();
    }

    public override void PrimaryPressed(Vector3? ground, Vector2 screen)
    {
        if (ground is null) return;
        _edge = CoordinateMapper.OpeningStartNear(ground.Value, Definition.SpanTiles);
        Run(new PlaceOpeningCommand(_defIndex, _edge.Value, _flipped));
        Draw();
    }

    public override void Rotate()
    {
        _flipped = !_flipped;
        Draw();
    }

    private void Draw()
    {
        Preview.Clear();
        if (_edge is null) return;
        OpeningDefinition def = Definition;
        PlacementResult result = PlacementValidator.CanPlaceOpening(Building, Assets.Core.Openings[_defIndex], _edge.Value);
        Color tint = result.Ok ? PreviewLayer.Valid : PreviewLayer.Invalid;
        Preview.ShowGhost(def.Scene!, CoordinateMapper.OpeningTransform(_edge.Value, def.SpanTiles, _flipped, WallGeometry.LateralOffset(Building, _edge.Value)), tint);
        Preview.ShowRect(Footprints.DoorZone(Assets.Core.Openings[_defIndex], _edge.Value).Intersection(Building.PlotCells), PreviewLayer.Access, 0.25f);
        if (!result.Ok) Controller.ShowMessage(result.Message, isError: true);
        else Controller.ClearMessage();
    }
}
