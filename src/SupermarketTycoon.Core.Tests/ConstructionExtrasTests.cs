using System;
using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using SupermarketTycoon.Core.Persistence;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class ZoneAndRoomTests
{
    /// <summary>A 12 x 10 m building split by a partition at x = 10 with a door in it.</summary>
    private static Simulation TwoRooms()
    {
        Simulation sim = TestWorld.Sim(30, 24);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(2, 2, 12, 10), 0)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 14, 12), 1)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(10, 2, 10, 12), 0)).Ok);
        Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(10, 6, EdgeAxis.Z), false)).Ok);
        return sim;
    }

    [Fact]
    public void ZonesPaintAndUndo()
    {
        Simulation sim = TwoRooms();
        int events = 0;
        sim.Building.ZoneChanged += _ => events++;
        Assert.True(sim.Construction.Execute(new PaintZoneCommand(new TileRect(2, 2, 8, 10), ZoneType.SalesFloor)).Ok);
        Assert.Equal(ZoneType.SalesFloor, sim.Building.GetZone(new TilePos(5, 5)));
        Assert.Equal(ZoneType.None, sim.Building.GetZone(new TilePos(11, 5)));
        Assert.Equal(PlacementError.NothingToDo, sim.Construction.Execute(new PaintZoneCommand(new TileRect(2, 2, 8, 10), ZoneType.SalesFloor)).Error);
        Assert.True(sim.Construction.Undo());
        Assert.Equal(ZoneType.None, sim.Building.GetZone(new TilePos(5, 5)));
        Assert.Equal(2, events);
    }

    [Fact]
    public void RoomsAreSeparatedByWallsAndNamedByTheirZone()
    {
        Simulation sim = TwoRooms();
        sim.Construction.Execute(new PaintZoneCommand(new TileRect(2, 2, 8, 10), ZoneType.SalesFloor));
        sim.Construction.Execute(new PaintZoneCommand(new TileRect(10, 2, 4, 7), ZoneType.Warehouse));
        var rooms = RoomFinder.Find(sim.Building).OrderByDescending(r => r.AreaM2).ToList();
        Assert.Equal(2, rooms.Count);
        Assert.Equal(80, rooms[0].AreaM2);
        Assert.Equal("Sales floor", rooms[0].Name);
        Assert.Equal(40, rooms[1].AreaM2);
        Assert.Equal(ZoneType.Warehouse, rooms[1].Zone);
        Assert.Contains(rooms[1].LabelTile, rooms[1].Tiles);
    }

    [Fact]
    public void WallFacesCanDifferAndSurviveSaving()
    {
        Simulation sim = TwoRooms();
        var edge = new EdgePos(4, 2, EdgeAxis.X);
        Assert.True(sim.Construction.Execute(new PaintWallFaceCommand(new[] { edge }, true, 0)).Ok);
        Assert.True(sim.Building.TryGetWall(edge, out WallSegment wall));
        Assert.Equal(1, wall.NegativeFace);
        Assert.Equal(0, wall.PositiveFace);
        Assert.Equal(PlacementError.NeedsWall, sim.Construction.Execute(new PaintWallFaceCommand(new[] { new EdgePos(20, 20, EdgeAxis.X) }, true, 0)).Error);

        sim.Construction.Execute(new PaintZoneCommand(new TileRect(2, 2, 8, 10), ZoneType.SalesFloor));
        LoadResult loaded = SaveSystem.Load(SaveSystem.Save(sim, "x", DateTime.UtcNow), TestWorld.Registry());
        Assert.Empty(loaded.Warnings);
        Assert.True(loaded.Simulation.Building.TryGetWall(edge, out WallSegment restored));
        Assert.Equal(wall, restored);
        Assert.Equal(ZoneType.SalesFloor, loaded.Simulation.Building.GetZone(new TilePos(3, 3)));
        Assert.Equal(ZoneType.None, loaded.Simulation.Building.GetZone(new TilePos(12, 3)));

        Assert.True(sim.Construction.Undo());
        Assert.True(sim.Construction.Undo());
        Assert.True(sim.Building.TryGetWall(edge, out WallSegment undone));
        Assert.Equal(1, undone.PositiveFace);
    }
}

public class BlueprintTests
{
    private static Simulation Source()
    {
        Simulation sim = TestWorld.Sim(40, 30);
        ConstructionSystem c = sim.Construction;
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(2, 2, 6, 4), 0)).Ok);
        Assert.True(c.Execute(new PaintFloorCommand(new TileRect(6, 2, 2, 4), 1)).Ok);
        Assert.True(c.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 8, 6), 1)).Ok);
        Assert.True(c.Execute(new PaintWallFaceCommand(ConstructionSystem.EdgesAlongLine(2, 2, 8, 2), true, 0)).Ok);
        Assert.True(c.Execute(new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(3, 6, EdgeAxis.X), false)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(10, 8), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(26, 10), Rotation.R0)).Ok);
        Assert.True(c.Execute(new PaintZoneCommand(new TileRect(2, 2, 4, 4), ZoneType.Warehouse)).Ok);
        return sim;
    }

    [Fact]
    public void CaptureAndPlaceElsewhere()
    {
        Simulation sim = Source();
        Blueprint bp = Blueprint.Capture(sim.Building, new TileRect(2, 2, 6, 4), "Stock room");
        Assert.Equal(24, bp.Floors.Count);
        Assert.Equal(20, bp.Walls.Count);
        Assert.Single(bp.Openings);
        Assert.Equal(2, bp.Objects.Count);

        Blueprint? reread = Blueprint.FromJson(bp.ToJson());
        Assert.NotNull(reread);
        BuildingModel b = sim.Building;
        int walls = b.Walls.Count, objects = b.Objects.Count;
        Assert.True(sim.Construction.Execute(reread!.ToCommand(sim.Registry, new TilePos(20, 10))).Ok);
        Assert.Equal(walls + 20, b.Walls.Count);
        Assert.Equal(objects + 2, b.Objects.Count);
        Assert.Equal(1, b.GetFloor(new TilePos(24, 10)));
        Assert.Equal(ZoneType.Warehouse, b.GetZone(new TilePos(20, 10)));
        Assert.True(b.TryGetWall(new EdgePos(21, 10, EdgeAxis.X), out WallSegment w));
        Assert.Equal(0, w.PositiveFace);
        Assert.Equal(1, w.NegativeFace);
        Assert.NotNull(b.GetOpeningAt(new EdgePos(22, 14, EdgeAxis.X)));

        Assert.True(sim.Construction.Undo());
        Assert.Equal(walls, b.Walls.Count);
        Assert.Equal(objects, b.Objects.Count);
        Assert.False(b.HasFloor(new TilePos(24, 10)));
        Assert.Equal(ZoneType.None, b.GetZone(new TilePos(20, 10)));
    }

    [Fact]
    public void PlacingOnTopOfEquipmentBuildsNothing()
    {
        Simulation sim = Source();
        Blueprint bp = Blueprint.Capture(sim.Building, new TileRect(2, 2, 6, 4), "Stock room");
        int walls = sim.Building.Walls.Count;
        // One tile to the right: the copied shelf would land on the original crate.
        Assert.False(sim.Construction.Execute(bp.ToCommand(sim.Registry, new TilePos(3, 2))).Ok);
        Assert.Equal(walls, sim.Building.Walls.Count);
        Assert.False(sim.Building.HasFloor(new TilePos(8, 3)));
    }

    [Fact]
    public void FourQuarterTurnsGiveTheSameDesign()
    {
        Simulation sim = Source();
        Blueprint bp = Blueprint.Capture(sim.Building, new TileRect(2, 2, 6, 4), "Stock room");
        Blueprint once = bp.Rotated(sim.Registry);
        Assert.Equal(4, once.Width);
        Assert.Equal(6, once.Depth);
        Blueprint full = once.Rotated(sim.Registry).Rotated(sim.Registry).Rotated(sim.Registry);
        Assert.Equal(Normal(bp), Normal(full));

        // The turned design can be built, and the door still has its wall.
        Assert.True(sim.Construction.Execute(once.ToCommand(sim.Registry, new TilePos(20, 10))).Ok);
        Assert.Equal(1, sim.Building.Openings.Count(o => o.Value.Start.Axis == EdgeAxis.Z));
    }

    private static string Normal(Blueprint b)
    {
        var parts = b.Floors.Select(f => f.ToString())
            .Concat(b.Zones.Select(z => z.ToString()))
            .Concat(b.Walls.Select(w => w.ToString()))
            .Concat(b.Openings.Select(o => o.ToString()))
            .Concat(b.Objects.Select(o => o.ToString()))
            .OrderBy(s => s, StringComparer.Ordinal);
        return $"{b.Width}x{b.Depth}|" + string.Join("|", parts);
    }
}
