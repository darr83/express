using Godot;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Assets;

/// <summary>
/// Data file describing a door or window that is built into a wall. One .tres per item in
/// res://Data/Openings.
/// </summary>
[GlobalClass]
public partial class OpeningDefinition : Resource
{
    /// <summary>Stable id used in save files. Never change it once released.</summary>
    [Export] public string Id { get; set; } = "";

    [Export] public string DisplayName { get; set; } = "";

    [Export] public OpeningKind Kind { get; set; } = OpeningKind.Door;

    [Export] public int SortOrder { get; set; }

    /// <summary>Wrapper scene for the model. A child node called "Lintel" is hidden when the wall is cut away.</summary>
    [Export] public PackedScene? Scene { get; set; }

    /// <summary>Number of 1 m wall segments the opening replaces.</summary>
    [Export] public int SpanTiles { get; set; } = 1;

    /// <summary>Depth in cells kept clear on both sides.</summary>
    [Export] public int ClearanceCells { get; set; } = 4;

    [Export] public long CostPence { get; set; }

    public OpeningDef ToCore() => new()
    {
        Id = Id,
        DisplayName = DisplayName,
        Kind = Kind,
        SpanTiles = SpanTiles,
        ClearanceCells = ClearanceCells,
        CostPence = CostPence,
    };
}
