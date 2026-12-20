using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core;

/// <summary>Settings chosen when a new game is started.</summary>
public sealed record GameSettings
{
    /// <summary>Plot width along X in metres.</summary>
    public int PlotWidthTiles { get; init; } = 48;

    /// <summary>Plot depth along Z in metres.</summary>
    public int PlotDepthTiles { get; init; } = 32;
}

/// <summary>
/// The root of all game state and rules. It has no dependency on the game engine: the Godot layer
/// reads from it, listens to its events and sends it commands. Further systems (time, products,
/// customers, staff, economy...) are added here milestone by milestone.
/// </summary>
public sealed class Simulation
{
    public const string GameVersion = "0.1.0";

    public Simulation(DefinitionRegistry registry, GameSettings settings)
        : this(registry, new BuildingModel(registry, settings.PlotWidthTiles, settings.PlotDepthTiles))
    {
    }

    internal Simulation(DefinitionRegistry registry, BuildingModel building)
    {
        Registry = registry;
        Building = building;
        Construction = new ConstructionSystem(building);
    }

    /// <summary>Largest plot side, in metres, that expansion will allow.</summary>
    public const int MaxPlotSide = 200;

    /// <summary>
    /// A new simulation with the same store on a plot enlarged by the given number of metres on each
    /// side. The construction history does not carry over.
    /// </summary>
    public Simulation WithExpandedPlot(int addLowX, int addHighX, int addLowZ, int addHighZ) =>
        new(Registry, Building.Expanded(addLowX, addHighX, addLowZ, addHighZ));

    public DefinitionRegistry Registry { get; }
    public BuildingModel Building { get; }
    public ConstructionSystem Construction { get; }
}
