using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Persistence;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class SaveTests
{
    private static Simulation BuiltStore()
    {
        Simulation sim = TestWorld.Sim(30, 24);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(2, 2, 12, 10), 0)).Ok);
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(10, 2, 4, 10), 1)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 14, 12), 1)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(10, 2, 10, 12), 0)).Ok);
        Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(5, 12, EdgeAxis.X), true)).Ok);
        Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(10, 6, EdgeAxis.Z), false)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(12, 8), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(12, 20), Rotation.R90)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(44, 12), Rotation.R270)).Ok);
        return sim;
    }

    [Fact]
    public void RoundTripRestoresEverything()
    {
        Simulation original = BuiltStore();
        var when = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);
        byte[] data = SaveSystem.Save(original, "My store", when);

        LoadResult loaded = SaveSystem.Load(data, TestWorld.Registry());
        Assert.Empty(loaded.Warnings);
        Assert.Equal("My store", loaded.Meta.Name);
        Assert.Equal(when, loaded.Meta.SavedAtUtc);
        Assert.Equal(3, loaded.Meta.Objects);
        Assert.Equal(120, loaded.Meta.FloorTiles);

        BuildingModel a = original.Building, b = loaded.Simulation.Building;
        Assert.Equal(a.WidthTiles, b.WidthTiles);
        Assert.Equal(a.DepthTiles, b.DepthTiles);
        for (int z = 0; z < a.DepthTiles; z++)
            for (int x = 0; x < a.WidthTiles; x++)
                Assert.Equal(a.GetFloor(new TilePos(x, z)), b.GetFloor(new TilePos(x, z)));
        Assert.Equal(a.Walls.OrderBy(k => k.Key.ToString()), b.Walls.OrderBy(k => k.Key.ToString()));
        Assert.Equal(a.Openings.Values.OrderBy(o => o.Id), b.Openings.Values.OrderBy(o => o.Id));
        Assert.Equal(a.Objects.Values.OrderBy(o => o.Id), b.Objects.Values.OrderBy(o => o.Id));

        // Derived grids are rebuilt identically.
        for (int z = 0; z < a.DepthCells; z++)
        {
            for (int x = 0; x < a.WidthCells; x++)
            {
                var c = new CellPos(x, z);
                Assert.Equal(a.GetObjectIdAt(c), b.GetObjectIdAt(c));
                Assert.Equal(a.GetClearanceCount(c), b.GetClearanceCount(c));
                Assert.Equal(a.GetDoorZoneCount(c), b.GetDoorZoneCount(c));
            }
        }

        // New ids continue after the loaded ones.
        var place = new PlaceObjectCommand(TestWorld.Crate, new CellPos(100, 80), Rotation.R0);
        Assert.True(loaded.Simulation.Construction.Execute(place).Ok);
        Assert.True(place.ObjectId > a.Objects.Keys.Concat(a.Openings.Keys).Max());
    }

    [Fact]
    public void ContentIsMatchedByIdNotByOrder()
    {
        byte[] data = SaveSystem.Save(BuiltStore(), "x", DateTime.UtcNow);

        // A registry with the same content in a different order plus something new in front.
        var r = new DefinitionRegistry();
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "new_floor", DisplayName = "New", Color = "#000000" });
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "concrete", DisplayName = "Concrete", Color = "#888888" });
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "vinyl", DisplayName = "Vinyl", Color = "#cccccc" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "brick", DisplayName = "Brick", Color = "#aa5533" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "white", DisplayName = "White", Color = "#ffffff" });
        r.AddEquipment(new EquipmentDef { Id = "crate", DisplayName = "Crate", Category = BuildCategory.WarehouseEquipment, WidthCells = 4, DepthCells = 4, RequiresFloor = false });
        r.AddEquipment(new EquipmentDef { Id = "shelf", DisplayName = "Shelf", Category = BuildCategory.Shelving, WidthCells = 5, DepthCells = 2, ClearanceCells = 4 });
        r.AddOpening(new OpeningDef { Id = "double_door", DisplayName = "Double door", Kind = OpeningKind.Door, SpanTiles = 2 });
        r.AddOpening(new OpeningDef { Id = "door", DisplayName = "Door", Kind = OpeningKind.Door, SpanTiles = 1 });

        LoadResult loaded = SaveSystem.Load(data, r);
        Assert.Empty(loaded.Warnings);
        BuildingModel b = loaded.Simulation.Building;
        Assert.Equal("vinyl", r.FloorMaterials[b.GetFloor(new TilePos(2, 2))].Id);
        Assert.Equal("concrete", r.FloorMaterials[b.GetFloor(new TilePos(12, 2))].Id);
        Assert.Equal("brick", r.WallMaterials[b.Walls[new EdgePos(2, 2, EdgeAxis.X)].MaterialIndex].Id);
        Assert.Equal(2, b.Objects.Values.Count(o => r.Equipment[o.DefIndex].Id == "shelf"));
        Assert.Equal("double_door", r.Openings[b.GetOpeningAt(new EdgePos(6, 12, EdgeAxis.X))!.DefIndex].Id);
    }

    [Fact]
    public void MissingContentIsDroppedWithWarnings()
    {
        byte[] data = SaveSystem.Save(BuiltStore(), "x", DateTime.UtcNow);
        var r = new DefinitionRegistry();
        r.FloorMaterials.Add(new FloorMaterialDef { Id = "vinyl", DisplayName = "Vinyl", Color = "#cccccc" });
        r.WallMaterials.Add(new WallMaterialDef { Id = "white", DisplayName = "White", Color = "#ffffff" });
        r.AddEquipment(new EquipmentDef { Id = "shelf", DisplayName = "Shelf", Category = BuildCategory.Shelving, WidthCells = 5, DepthCells = 2, ClearanceCells = 4 });
        r.AddOpening(new OpeningDef { Id = "door", DisplayName = "Door", Kind = OpeningKind.Door, SpanTiles = 1 });

        LoadResult loaded = SaveSystem.Load(data, r);
        Assert.NotEmpty(loaded.Warnings);
        BuildingModel b = loaded.Simulation.Building;
        Assert.Equal(2, b.Objects.Count);
        Assert.Single(b.Openings);
        Assert.False(b.HasFloor(new TilePos(12, 2)));
        Assert.Equal(44 + 10, b.Walls.Count);   // walls survive with a fallback material
    }

    [Fact]
    public void BadDataIsRejectedCleanly()
    {
        Assert.Throws<SaveFormatException>(() => SaveSystem.Load(new byte[] { 1, 2, 3, 4 }, TestWorld.Registry()));
        Assert.Throws<SaveFormatException>(() => SaveSystem.Load(Array.Empty<byte>(), TestWorld.Registry()));

        byte[] data = SaveSystem.Save(BuiltStore(), "x", DateTime.UtcNow);
        byte[] truncated = data.Take(data.Length / 2).ToArray();
        Assert.Throws<SaveFormatException>(() => SaveSystem.Load(truncated, TestWorld.Registry()));
    }

    [Fact]
    public void SaveIsCompactForALargeStore()
    {
        Simulation sim = TestWorld.Sim(200, 200);
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 200, 200), 0));
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(0, 0, 200, 200), 0));
        for (int z = 0; z < 60; z++)
            for (int x = 0; x < 30; x++)
                Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(4 + x * 6, 4 + z * 12), Rotation.R0)).Ok);
        Assert.Equal(1800, sim.Building.Objects.Count);
        byte[] data = SaveSystem.Save(sim, "big", DateTime.UtcNow);
        Assert.True(data.Length < 64 * 1024, $"Save was {data.Length} bytes");
        Assert.Equal(1800, SaveSystem.Load(data, TestWorld.Registry()).Simulation.Building.Objects.Count);
    }
}

public class MaterialsLoaderTests
{
    [Fact]
    public void LoadsFloorsAndWalls()
    {
        var r = new DefinitionRegistry();
        BuildingMaterialsLoader.Load("""
            {
              // comment
              "floors": [ { "id": "a", "displayName": "A", "color": "#112233", "costPencePerTile": 1200 } ],
              "walls":  [ { "id": "w", "displayName": "W", "color": "#ffffff" }, ]
            }
            """, r);
        Assert.Equal(1200, r.FloorMaterials.Get("a").CostPencePerTile);
        Assert.Equal(1, r.WallMaterials.Count);
    }

    [Fact]
    public void RejectsBadColourAndDuplicates()
    {
        Assert.Throws<FormatException>(() => BuildingMaterialsLoader.Load("""{ "floors": [ { "id": "a", "displayName": "A", "color": "red" } ] }""", new DefinitionRegistry()));
        Assert.Throws<ArgumentException>(() => BuildingMaterialsLoader.Load("""{ "floors": [ { "id": "a", "displayName": "A", "color": "#000000" }, { "id": "a", "displayName": "B", "color": "#000000" } ] }""", new DefinitionRegistry()));
        Assert.Throws<FormatException>(() => BuildingMaterialsLoader.Load("{ nope", new DefinitionRegistry()));
    }
}
