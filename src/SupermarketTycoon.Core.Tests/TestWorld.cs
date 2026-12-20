using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Tests;

/// <summary>Builds a small registry and simulation for tests.</summary>
internal static class TestWorld
{
    public static DefinitionRegistry Registry()
    {
        var r = new DefinitionRegistry();
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "vinyl", DisplayName = "Vinyl", Color = "#cccccc" });
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "concrete", DisplayName = "Concrete", Color = "#888888" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "white", DisplayName = "White", Color = "#ffffff" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "brick", DisplayName = "Brick", Color = "#aa5533" });
        // A 5 x 2 cell shelf with a 1 m access zone in front (odd width on purpose, to test rotation).
        r.AddEquipment(new EquipmentDef { Id = "shelf", DisplayName = "Shelf", Category = BuildCategory.Shelving, WidthCells = 5, DepthCells = 2, ClearanceCells = 4, HeightM = 1.8f });
        // 1 m x 1 m crate with no access zone and no floor needed.
        r.AddEquipment(new EquipmentDef { Id = "crate", DisplayName = "Crate", Category = BuildCategory.WarehouseEquipment, WidthCells = 4, DepthCells = 4, RequiresFloor = false });
        // 2 m x 1 m island freezer reached from both long sides.
        r.AddEquipment(new EquipmentDef { Id = "island", DisplayName = "Island", Category = BuildCategory.Refrigeration, WidthCells = 8, DepthCells = 4, ClearanceCells = 4, BackClearanceCells = 4 });
        r.AddOpening(new OpeningDef { Id = "door", DisplayName = "Door", Kind = OpeningKind.Door, SpanTiles = 1 });
        r.AddOpening(new OpeningDef { Id = "double_door", DisplayName = "Double door", Kind = OpeningKind.Door, SpanTiles = 2 });
        return r;
    }

    public static Simulation Sim(int width = 20, int depth = 20) =>
        new(Registry(), new GameSettings { PlotWidthTiles = width, PlotDepthTiles = depth });

    public const int Shelf = 0;
    public const int Crate = 1;
    public const int Island = 2;
    public const int Door = 0;
    public const int DoubleDoor = 1;
}
