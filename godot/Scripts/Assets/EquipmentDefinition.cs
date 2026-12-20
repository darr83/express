using Godot;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Assets;

/// <summary>
/// Data file describing one piece of placeable equipment. One .tres per item in res://Data/Equipment.
/// Adding a file there adds the item to the game and to the build menu: no code changes are needed.
/// </summary>
[GlobalClass]
public partial class EquipmentDefinition : Resource
{
    /// <summary>Stable id used in save files. Never change it once released.</summary>
    [Export] public string Id { get; set; } = "";

    [Export] public string DisplayName { get; set; } = "";

    [Export] public BuildCategory Category { get; set; } = BuildCategory.Shelving;

    /// <summary>Position within its category in the build menu (lower first).</summary>
    [Export] public int SortOrder { get; set; }

    /// <summary>Wrapper scene for the model, from res://Scenes/Fixtures.</summary>
    [Export] public PackedScene? Scene { get; set; }

    /// <summary>Width (X) and depth (Z) in 0.25 m cells, with the front facing +Z.</summary>
    [Export] public Vector2I FootprintCells { get; set; } = new(4, 4);

    [Export] public float HeightM { get; set; } = 1.0f;

    /// <summary>Depth in cells of the access zone kept clear in front.</summary>
    [Export] public int ClearanceCells { get; set; }

    /// <summary>Depth in cells of the access zone kept clear behind, for double-sided equipment.</summary>
    [Export] public int BackClearanceCells { get; set; }

    [Export] public bool RequiresFloor { get; set; } = true;

    [Export] public TemperatureClass Temperature { get; set; } = TemperatureClass.Ambient;

    /// <summary>Purchase price in pence.</summary>
    [Export] public long CostPence { get; set; }

    /// <summary>Converts to the engine-independent form used by the simulation.</summary>
    public EquipmentDef ToCore() => new()
    {
        Id = Id,
        DisplayName = DisplayName,
        Category = Category,
        WidthCells = FootprintCells.X,
        DepthCells = FootprintCells.Y,
        HeightM = HeightM,
        ClearanceCells = ClearanceCells,
        BackClearanceCells = BackClearanceCells,
        RequiresFloor = RequiresFloor,
        Temperature = Temperature,
        CostPence = CostPence,
    };
}
