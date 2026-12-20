using System.Linq;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Construction;
using Xunit;

namespace SupermarketTycoon.Core.Tests;

public class GridTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 1)]
    [InlineData(-1, -1)]
    [InlineData(-4, -1)]
    [InlineData(-5, -2)]
    public void CellToTileRoundsDown(int cell, int tile) => Assert.Equal(tile, new CellPos(cell, 0).ToTile().X);

    [Fact]
    public void RotationCyclesThroughFourSteps()
    {
        Rotation r = Rotation.R0;
        for (int i = 0; i < 4; i++) r = r.Next();
        Assert.Equal(Rotation.R0, r);
        Assert.Equal(Rotation.R270, Rotation.R0.Previous());
        Assert.Equal((1, 0), Rotation.R90.Front());
    }

    [Fact]
    public void ClearanceIsInFrontForEveryRotation()
    {
        var def = TestWorld.Registry().Equipment[TestWorld.Shelf];
        var p = new CellPos(20, 20);
        Assert.Equal(new CellRect(20, 22, 5, 4), Footprints.Clearance(def, p, Rotation.R0));
        Assert.Equal(new CellRect(22, 20, 4, 5), Footprints.Clearance(def, p, Rotation.R90));
        Assert.Equal(new CellRect(20, 16, 5, 4), Footprints.Clearance(def, p, Rotation.R180));
        Assert.Equal(new CellRect(16, 20, 4, 5), Footprints.Clearance(def, p, Rotation.R270));
    }
}

public class FloorTests
{
    [Fact]
    public void PaintAndUndoFloor()
    {
        Simulation sim = TestWorld.Sim();
        Assert.True(sim.Construction.Execute(new PaintFloorCommand(new TileRect(2, 2, 5, 4), 0)).Ok);
        Assert.Equal(0, sim.Building.GetFloor(new TilePos(2, 2)));
        Assert.Equal(0, sim.Building.GetFloor(new TilePos(6, 5)));
        Assert.Equal(-1, sim.Building.GetFloor(new TilePos(7, 5)));

        Assert.True(sim.Construction.Execute(new PaintFloorCommand(new TileRect(4, 3, 10, 1), 1)).Ok);
        Assert.Equal(1, sim.Building.GetFloor(new TilePos(4, 3)));

        sim.Construction.Undo();
        Assert.Equal(0, sim.Building.GetFloor(new TilePos(4, 3)));
        Assert.Equal(-1, sim.Building.GetFloor(new TilePos(10, 3)));
        sim.Construction.Undo();
        Assert.Equal(-1, sim.Building.GetFloor(new TilePos(2, 2)));
        Assert.True(sim.Construction.Redo());
        Assert.Equal(0, sim.Building.GetFloor(new TilePos(2, 2)));
    }

    [Fact]
    public void OutdoorSurfacesAreNotIndoorFloor()
    {
        var r = TestWorld.Registry();
        r.FloorMaterials.Add(new Definitions.FloorMaterialDef { Id = "paving", DisplayName = "Paving", Color = "#bbbbbb", Outdoor = true });
        var sim = new Simulation(r, new GameSettings { PlotWidthTiles = 10, PlotDepthTiles = 10 });
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 2, 1), 0));
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(1, 0, 1, 1), r.FloorMaterials.IndexOf("paving")));
        Assert.True(sim.Building.HasIndoorFloor(new TilePos(0, 0)));
        Assert.True(sim.Building.HasFloor(new TilePos(1, 0)));
        Assert.False(sim.Building.HasIndoorFloor(new TilePos(1, 0)));
        Assert.False(sim.Building.HasIndoorFloor(new TilePos(5, 5)));
    }

    [Fact]
    public void PaintIsClippedToPlotAndRejectsNoChange()
    {
        Simulation sim = TestWorld.Sim(10, 10);
        var cmd = new PaintFloorCommand(new TileRect(8, 8, 5, 5), 0);
        Assert.True(sim.Construction.Execute(cmd).Ok);
        Assert.Equal(4, cmd.ChangedTiles);
        Assert.Equal(PlacementError.NothingToDo, sim.Construction.Execute(new PaintFloorCommand(new TileRect(8, 8, 2, 2), 0)).Error);
        Assert.Equal(PlacementError.OutsidePlot, sim.Construction.Execute(new PaintFloorCommand(new TileRect(20, 20, 2, 2), 0)).Error);
    }

    [Fact]
    public void FloorUnderEquipmentCannotBeRemoved()
    {
        Simulation sim = TestWorld.Sim();
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 10, 10), 0));
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(8, 8), Rotation.R0)).Ok);

        var remove = new PaintFloorCommand(new TileRect(0, 0, 10, 10), -1);
        Assert.True(sim.Construction.Execute(remove).Ok);
        Assert.True(sim.Building.HasFloor(new TilePos(2, 2)));   // under the shelf: kept
        Assert.True(sim.Building.HasFloor(new TilePos(3, 2)));   // shelf spans cells 8..12 => tiles 2 and 3
        Assert.False(sim.Building.HasFloor(new TilePos(5, 5)));
        Assert.Equal(98, remove.ChangedTiles);

        Assert.Equal(PlacementError.ObjectNeedsThisFloor, sim.Construction.Execute(new PaintFloorCommand(new TileRect(2, 2, 1, 1), -1)).Error);
    }
}

public class ObjectTests
{
    private static Simulation Floored()
    {
        Simulation sim = TestWorld.Sim();
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 20, 20), 0));
        sim.Construction.ClearHistory();
        return sim;
    }

    [Fact]
    public void ObjectNeedsFloor()
    {
        Simulation sim = TestWorld.Sim();
        Assert.Equal(PlacementError.NeedsFloor, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(8, 8), Rotation.R0)).Error);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(8, 8), Rotation.R0)).Ok);
    }

    [Fact]
    public void ObjectsCannotOverlapOrBlockAccess()
    {
        Simulation sim = Floored();
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 20), Rotation.R0)).Ok);

        // Overlapping the body.
        Assert.Equal(PlacementError.BlockedByObject, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(22, 19), Rotation.R0)).Error);
        // Standing in the access zone in front (z 22..25).
        Assert.Equal(PlacementError.BlocksAccessZone, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 22), Rotation.R0)).Error);
        // Directly behind is fine.
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 16), Rotation.R0)).Ok);
        // A second shelf facing the first across a shared aisle is fine: access zones may overlap.
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 26), Rotation.R180)).Ok);
        // A shelf whose own access zone would be blocked by the crate behind the first shelf.
        Assert.Equal(PlacementError.AccessZoneBlocked, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 12), Rotation.R0)).Error);
    }

    [Fact]
    public void ObjectMustStayOnPlotWithItsAccessZone()
    {
        Simulation sim = Floored();
        Assert.Equal(PlacementError.OutsidePlot, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(78, 10), Rotation.R0)).Error);
        Assert.Equal(PlacementError.AccessZoneOutsidePlot, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(10, 0), Rotation.R180)).Error);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(10, 0), Rotation.R0)).Ok);
    }

    [Fact]
    public void MoveRotateAndUndo()
    {
        Simulation sim = Floored();
        var place = new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 20), Rotation.R0);
        sim.Construction.Execute(place);
        int id = place.ObjectId;

        // Sliding by one cell overlaps its own old footprint and access zone: allowed.
        Assert.True(sim.Construction.Execute(new MoveObjectCommand(id, new CellPos(21, 21), Rotation.R0)).Ok);
        Assert.Equal(id, sim.Building.GetObjectIdAt(new CellPos(25, 22)));
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(20, 20)));

        Assert.True(sim.Construction.Execute(new MoveObjectCommand(id, new CellPos(21, 21), Rotation.R90)).Ok);
        Assert.Equal(new CellRect(21, 21, 2, 5), sim.Building.FootprintOf(sim.Building.Objects[id]));
        Assert.Equal(1, sim.Building.GetClearanceCount(new CellPos(23, 21)));

        Assert.Equal(PlacementError.NothingToDo, sim.Construction.Execute(new MoveObjectCommand(id, new CellPos(21, 21), Rotation.R90)).Error);

        sim.Construction.Undo();
        sim.Construction.Undo();
        Assert.Equal(new CellPos(20, 20), sim.Building.Objects[id].Position);
        Assert.Equal(0, sim.Building.GetClearanceCount(new CellPos(23, 21)));
        Assert.Equal(1, sim.Building.GetClearanceCount(new CellPos(20, 22)));

        sim.Construction.Undo();
        Assert.Empty(sim.Building.Objects);
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(20, 20)));
        Assert.Equal(0, sim.Building.GetClearanceCount(new CellPos(20, 22)));

        Assert.True(sim.Construction.Redo());
        Assert.Equal(id, sim.Building.Objects.Keys.Single());
    }

    [Fact]
    public void RemoveObjectAndUndoRestoresSameId()
    {
        Simulation sim = Floored();
        var place = new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 20), Rotation.R0);
        sim.Construction.Execute(place);
        Assert.True(sim.Construction.Execute(new RemoveObjectCommand(place.ObjectId)).Ok);
        Assert.Empty(sim.Building.Objects);
        sim.Construction.Undo();
        Assert.True(sim.Building.Objects.ContainsKey(place.ObjectId));
        Assert.Equal(PlacementError.UnknownItem, sim.Construction.Execute(new RemoveObjectCommand(999)).Error);
    }

    [Fact]
    public void DoubleSidedEquipmentKeepsBothSidesClear()
    {
        Simulation sim = Floored();
        var place = new PlaceObjectCommand(TestWorld.Island, new CellPos(20, 20), Rotation.R90);
        Assert.True(sim.Construction.Execute(place).Ok);
        PlacedObject island = sim.Building.Objects[place.ObjectId];
        Assert.Equal(new CellRect(20, 20, 4, 8), sim.Building.FootprintOf(island));
        Assert.Equal(new CellRect(24, 20, 4, 8), sim.Building.ClearanceOf(island));
        Assert.Equal(new CellRect(16, 20, 4, 8), sim.Building.BackClearanceOf(island));
        Assert.Equal(new CellRect(16, 20, 12, 8), sim.Building.ExtentOf(island));

        Assert.Equal(PlacementError.BlocksAccessZone, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(16, 22), Rotation.R0)).Error);
        Assert.Equal(PlacementError.BlocksAccessZone, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(24, 22), Rotation.R0)).Error);
        Assert.Equal(PlacementError.AccessZoneOutsidePlot, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Island, new CellPos(0, 40), Rotation.R90)).Error);

        // Moving it by one cell must not be blocked by its own two access zones.
        Assert.True(sim.Construction.Execute(new MoveObjectCommand(place.ObjectId, new CellPos(21, 20), Rotation.R90)).Ok);
        sim.Construction.Undo();
        sim.Construction.Undo();
        Assert.Equal(0, sim.Building.GetClearanceCount(new CellPos(16, 22)));
        Assert.Equal(0, sim.Building.GetClearanceCount(new CellPos(25, 22)));
    }

    [Fact]
    public void RotationKeepsCentre()
    {
        var def = TestWorld.Registry().Equipment[TestWorld.Shelf];
        CellPos p = Footprints.PositionAfterRotation(def, new CellPos(20, 20), Rotation.R0, Rotation.R90);
        Assert.Equal(new CellPos(21, 19), p);
    }

    [Fact]
    public void CompositeRollsBackOnFailure()
    {
        Simulation sim = Floored();
        var composite = new CompositeCommand("Two shelves", new IBuildCommand[]
        {
            new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 20), Rotation.R0),
            new PlaceObjectCommand(TestWorld.Shelf, new CellPos(21, 20), Rotation.R0),
        });
        Assert.False(sim.Construction.Execute(composite).Ok);
        Assert.Empty(sim.Building.Objects);
        Assert.False(sim.Construction.CanUndo);
    }
}

public class WallTests
{
    [Fact]
    public void LineAndRectangleEdges()
    {
        Assert.Equal(5, ConstructionSystem.EdgesAlongLine(2, 3, 7, 4).Count);
        Assert.All(ConstructionSystem.EdgesAlongLine(2, 3, 7, 4), e => Assert.Equal(new EdgePos(e.X, 3, EdgeAxis.X), e));
        Assert.Equal(3, ConstructionSystem.EdgesAlongLine(2, 6, 2, 3).Count);
        Assert.Equal(2 * 4 + 2 * 3, ConstructionSystem.EdgesAroundRect(0, 0, 4, 3).Count);
        Assert.Empty(ConstructionSystem.EdgesAlongLine(2, 2, 2, 2));
    }

    [Fact]
    public void BuildRemoveAndUndoWalls()
    {
        Simulation sim = TestWorld.Sim();
        var room = ConstructionSystem.EdgesAroundRect(2, 2, 8, 6);
        Assert.True(sim.Construction.Execute(new BuildWallsCommand(room, 0)).Ok);
        Assert.Equal(20, sim.Building.Walls.Count);

        // Repainting some of them in another material changes only those.
        var repaint = new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(2, 2, 8, 2), 1);
        Assert.True(sim.Construction.Execute(repaint).Ok);
        Assert.Equal(6, repaint.ChangedSegments);
        Assert.Equal(1, sim.Building.Walls[new EdgePos(3, 2, EdgeAxis.X)].MaterialIndex);
        Assert.Equal(PlacementError.NothingToDo, sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(2, 2, 8, 2), 1)).Error);

        Assert.True(sim.Construction.Execute(new RemoveWallsCommand(ConstructionSystem.EdgesAlongLine(2, 2, 5, 2))).Ok);
        Assert.Equal(17, sim.Building.Walls.Count);
        sim.Construction.Undo();
        Assert.Equal(20, sim.Building.Walls.Count);
        Assert.Equal(1, sim.Building.Walls[new EdgePos(3, 2, EdgeAxis.X)].MaterialIndex);
        sim.Construction.Undo();
        Assert.Equal(0, sim.Building.Walls[new EdgePos(3, 2, EdgeAxis.X)].MaterialIndex);
        sim.Construction.Undo();
        Assert.Empty(sim.Building.Walls);
    }

    [Fact]
    public void WallsOutsidePlotAreSkipped()
    {
        Simulation sim = TestWorld.Sim(10, 10);
        var cmd = new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(8, 10, 14, 10), 0);
        Assert.True(sim.Construction.Execute(cmd).Ok);
        Assert.Equal(2, cmd.ChangedSegments);   // the plot boundary itself is allowed
        Assert.Equal(PlacementError.OutsidePlot, sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(0, 11, 4, 11), 0)).Error);
    }

    [Fact]
    public void WallsAndObjectsCannotCross()
    {
        Simulation sim = TestWorld.Sim();
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 20, 20), 0));
        // Shelf body at cells x 20..24, z 20..21; access zone z 22..25.
        sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(20, 20), Rotation.R0));

        // A wall along z = 6 m (cell line 24) cuts through the access zone.
        Assert.Equal(PlacementError.BlockedByObject, PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(5, 6, EdgeAxis.X)).Error);
        // A wall along z = 5 m (cell line 20) is flush with the back: fine.
        Assert.True(PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(5, 5, EdgeAxis.X)).Ok);
        // A wall along x = 6 m (cell line 24) passes through the body (x 20..24 means interior line 24 < 25).
        Assert.Equal(PlacementError.BlockedByObject, PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(6, 5, EdgeAxis.Z)).Error);
        // A wall along x = 5 m (cell line 20) is flush with the side.
        Assert.True(PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(5, 5, EdgeAxis.Z)).Ok);

        // And the reverse: an object cannot be placed across an existing wall.
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(10, 10, 14, 10), 0));
        Assert.Equal(PlacementError.WallInTheWay, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(42, 38), Rotation.R0)).Error);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(42, 36), Rotation.R0)).Ok);
        // A shelf backing onto the wall is fine, but one facing straight into it is not.
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(46, 40), Rotation.R0)).Ok);
        Assert.Equal(PlacementError.WallInTheWay, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(51, 36), Rotation.R0)).Error);
    }
}

public class OpeningTests
{
    private static Simulation Room()
    {
        Simulation sim = TestWorld.Sim();
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(2, 2, 8, 6), 0));
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 10, 8), 0));
        sim.Construction.ClearHistory();
        return sim;
    }

    [Fact]
    public void DoorNeedsWallAndCannotOverlapAnother()
    {
        Simulation sim = Room();
        Assert.Equal(PlacementError.NeedsWall, sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(4, 4, EdgeAxis.X), false)).Error);
        Assert.True(sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(4, 2, EdgeAxis.X), false)).Ok);
        Assert.Equal(PlacementError.OpeningAlreadyThere, sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(3, 2, EdgeAxis.X), false)).Error);
        Assert.True(sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(5, 2, EdgeAxis.X), true)).Ok);
        // A double door that would run past the end of the wall.
        Assert.Equal(PlacementError.NeedsWall, sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(9, 8, EdgeAxis.X), false)).Error);
    }

    [Fact]
    public void DoorwaysStayClear()
    {
        Simulation sim = Room();
        var door = new PlaceOpeningCommand(TestWorld.Door, new EdgePos(4, 2, EdgeAxis.X), false);
        Assert.True(sim.Construction.Execute(door).Ok);

        // Just inside the door (cells x 16..19, z 8..11) nothing may be placed.
        Assert.Equal(PlacementError.BlocksDoorway, sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(16, 8), Rotation.R0)).Error);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 8), Rotation.R0)).Ok);

        // A door cannot be added where something already stands in the way.
        Assert.Equal(PlacementError.BlockedByObject, sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(5, 2, EdgeAxis.X), false)).Error);

        // A wall cannot be built across the doorway, but one alongside it can.
        // The door is at x 4..5 m on the line z = 2 m. With a double door a wall down its middle would block it;
        // for a single door the walls at x = 4 m and x = 5 m only run alongside.
        Assert.True(PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(5, 2, EdgeAxis.Z)).Ok);
        Assert.True(PlacementValidator.CanPlaceWall(sim.Building, new EdgePos(4, 2, EdgeAxis.Z)).Ok);
    }

    [Fact]
    public void RemovingWallRemovesDoorAndUndoRestoresBoth()
    {
        Simulation sim = Room();
        var door = new PlaceOpeningCommand(TestWorld.DoubleDoor, new EdgePos(4, 2, EdgeAxis.X), false);
        sim.Construction.Execute(door);
        Assert.Equal(1, sim.Building.GetDoorZoneCount(new CellPos(16, 8)));

        Assert.True(sim.Construction.Execute(new RemoveWallsCommand(new[] { new EdgePos(5, 2, EdgeAxis.X) })).Ok);
        Assert.Empty(sim.Building.Openings);
        Assert.Null(sim.Building.GetOpeningAt(new EdgePos(4, 2, EdgeAxis.X)));
        Assert.Equal(0, sim.Building.GetDoorZoneCount(new CellPos(16, 8)));
        Assert.True(sim.Building.HasWall(new EdgePos(4, 2, EdgeAxis.X)));

        sim.Construction.Undo();
        Assert.Equal(door.OpeningId, sim.Building.GetOpeningAt(new EdgePos(5, 2, EdgeAxis.X))!.Id);
        Assert.Equal(1, sim.Building.GetDoorZoneCount(new CellPos(16, 8)));

        Assert.True(sim.Construction.Execute(new RemoveOpeningCommand(door.OpeningId)).Ok);
        Assert.True(sim.Building.HasWall(new EdgePos(5, 2, EdgeAxis.X)));
        sim.Construction.Undo();
        Assert.Single(sim.Building.Openings);
    }

    [Fact]
    public void DoorOnPlotBoundaryClipsItsZone()
    {
        Simulation sim = TestWorld.Sim(10, 10);
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAlongLine(0, 0, 10, 0), 0));
        Assert.True(sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(3, 0, EdgeAxis.X), false)).Ok);
        Assert.Equal(1, sim.Building.GetDoorZoneCount(new CellPos(12, 0)));
    }
}

public class GroupTests
{
    private static Simulation Floored()
    {
        Simulation sim = TestWorld.Sim();
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 20, 20), 0));
        sim.Construction.ClearHistory();
        return sim;
    }

    [Fact]
    public void GroupMovesTogetherEvenThroughItsOwnSpace()
    {
        Simulation sim = Floored();
        var a = new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 20), Rotation.R0);
        var b = new PlaceObjectCommand(TestWorld.Crate, new CellPos(24, 20), Rotation.R0);
        sim.Construction.Execute(a);
        sim.Construction.Execute(b);

        // Shift both by one crate width: A lands exactly where B was.
        var move = new TransformObjectsCommand(new[]
        {
            (a.ObjectId, new CellPos(24, 20), Rotation.R0),
            (b.ObjectId, new CellPos(28, 20), Rotation.R0),
        });
        Assert.True(sim.Construction.Execute(move).Ok);
        Assert.Equal(a.ObjectId, sim.Building.GetObjectIdAt(new CellPos(24, 20)));
        Assert.Equal(b.ObjectId, sim.Building.GetObjectIdAt(new CellPos(28, 20)));
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(20, 20)));

        sim.Construction.Undo();
        Assert.Equal(a.ObjectId, sim.Building.GetObjectIdAt(new CellPos(20, 20)));
        Assert.Equal(b.ObjectId, sim.Building.GetObjectIdAt(new CellPos(24, 20)));
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(28, 20)));
        Assert.True(sim.Construction.Redo());
        Assert.Equal(b.ObjectId, sim.Building.GetObjectIdAt(new CellPos(28, 20)));
    }

    [Fact]
    public void ValidatingAGroupMoveChangesNothing()
    {
        Simulation sim = Floored();
        var a = new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 20), Rotation.R0);
        var b = new PlaceObjectCommand(TestWorld.Crate, new CellPos(24, 20), Rotation.R0);
        sim.Construction.Execute(a);
        sim.Construction.Execute(b);
        int moved = 0;
        sim.Building.ObjectMoved += (_, _) => moved++;

        var move = new TransformObjectsCommand(new[]
        {
            (a.ObjectId, new CellPos(24, 20), Rotation.R0),
            (b.ObjectId, new CellPos(28, 20), Rotation.R0),
        });
        Assert.True(move.Validate(sim.Building).Ok);
        Assert.Equal(new CellPos(20, 20), sim.Building.Objects[a.ObjectId].Position);
        Assert.Equal(a.ObjectId, sim.Building.GetObjectIdAt(new CellPos(20, 20)));
        Assert.Equal(b.ObjectId, sim.Building.GetObjectIdAt(new CellPos(24, 20)));
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(28, 20)));
        Assert.Equal(0, moved);
    }

    [Fact]
    public void GroupMoveIsAllOrNothing()
    {
        Simulation sim = Floored();
        var a = new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 20), Rotation.R0);
        var b = new PlaceObjectCommand(TestWorld.Crate, new CellPos(24, 20), Rotation.R0);
        var blocker = new PlaceObjectCommand(TestWorld.Crate, new CellPos(40, 20), Rotation.R0);
        sim.Construction.Execute(a);
        sim.Construction.Execute(b);
        sim.Construction.Execute(blocker);

        var move = new TransformObjectsCommand(new[]
        {
            (a.ObjectId, new CellPos(34, 20), Rotation.R0),
            (b.ObjectId, new CellPos(38, 20), Rotation.R0),   // overlaps the blocker
        });
        Assert.Equal(PlacementError.BlockedByObject, sim.Construction.Execute(move).Error);
        Assert.Equal(new CellPos(20, 20), sim.Building.Objects[a.ObjectId].Position);
        Assert.Equal(a.ObjectId, sim.Building.GetObjectIdAt(new CellPos(20, 20)));
        Assert.Equal(b.ObjectId, sim.Building.GetObjectIdAt(new CellPos(24, 20)));
        Assert.Equal(0, sim.Building.GetObjectIdAt(new CellPos(34, 20)));

        Assert.Equal(PlacementError.NothingToDo, sim.Construction.Execute(new TransformObjectsCommand(new[] { (a.ObjectId, new CellPos(20, 20), Rotation.R0) })).Error);
    }

    [Fact]
    public void FourQuarterTurnsAboutAPivotReturnToTheStart()
    {
        var def = TestWorld.Registry().Equipment[TestWorld.Island];
        var pivot = new CellPos(30, 30);
        (CellPos p, Rotation r) = (new CellPos(34, 26), Rotation.R0);
        (CellPos p1, Rotation r1) = Footprints.RotateAbout(def, p, r, pivot);
        // Footprint 8 x 4 at (34, 26) relative to the pivot is x 4..12, z -4..0; turned it is x -4..0, z -12..-4.
        Assert.Equal(new CellPos(26, 18), p1);
        Assert.Equal(Rotation.R90, r1);
        Assert.Equal(new CellRect(26, 18, 4, 8), Footprints.Footprint(def, p1, r1));
        for (int i = 0; i < 3; i++) (p1, r1) = Footprints.RotateAbout(def, p1, r1, pivot);
        Assert.Equal(p, p1);
        Assert.Equal(r, r1);
    }
}

public class PlotTests
{
    [Fact]
    public void ExpandingKeepsEverythingInPlace()
    {
        Simulation sim = TestWorld.Sim(10, 10);
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(1, 1, 6, 6), 0));
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(1, 1, 7, 7), 1));
        var door = new PlaceOpeningCommand(TestWorld.Door, new EdgePos(3, 7, EdgeAxis.X), true);
        sim.Construction.Execute(door);
        var shelf = new PlaceObjectCommand(TestWorld.Shelf, new CellPos(8, 8), Rotation.R0);
        sim.Construction.Execute(shelf);

        Simulation bigger = sim.WithExpandedPlot(4, 2, 8, 0);
        BuildingModel b = bigger.Building;
        Assert.Equal(16, b.WidthTiles);
        Assert.Equal(18, b.DepthTiles);
        Assert.True(b.HasFloor(new TilePos(5, 9)));
        Assert.False(b.HasFloor(new TilePos(1, 1)));
        Assert.Equal(1, b.Walls[new EdgePos(5, 9, EdgeAxis.X)].MaterialIndex);
        Assert.Equal(sim.Building.Walls.Count, b.Walls.Count);
        Assert.Equal(new EdgePos(7, 15, EdgeAxis.X), b.Openings[door.OpeningId].Start);
        Assert.True(b.Openings[door.OpeningId].Flipped);
        Assert.Equal(new CellPos(8 + 16, 8 + 32), b.Objects[shelf.ObjectId].Position);
        Assert.Equal(shelf.ObjectId, b.GetObjectIdAt(new CellPos(24, 40)));
        Assert.Equal(1, b.GetClearanceCount(new CellPos(24, 42)));
        Assert.Equal(1, b.GetDoorZoneCount(new CellPos(28, 60)));

        // New things get fresh ids, and the new land is usable.
        var crate = new PlaceObjectCommand(TestWorld.Crate, new CellPos(0, 0), Rotation.R0);
        Assert.True(bigger.Construction.Execute(crate).Ok);
        Assert.True(crate.ObjectId > shelf.ObjectId && crate.ObjectId > door.OpeningId);
    }
}

public class WindowTests
{
    [Fact]
    public void WindowsNeedAWallButNoClearSpace()
    {
        var r = TestWorld.Registry();
        r.AddOpening(new Definitions.OpeningDef { Id = "window", DisplayName = "Window", Kind = Definitions.OpeningKind.Window, SpanTiles = 1, ClearanceCells = 0 });
        var sim = new Simulation(r, new GameSettings { PlotWidthTiles = 12, PlotDepthTiles = 12 });
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(2, 2, 6, 6), 0));
        sim.Construction.Execute(new BuildWallsCommand(ConstructionSystem.EdgesAroundRect(2, 2, 8, 8), 0));
        int window = r.Openings.IndexOf("window");

        // Equipment may stand right in front of a window, and a window may go in behind equipment.
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Shelf, new CellPos(8, 8), Rotation.R0)).Ok);
        Assert.True(sim.Construction.Execute(new PlaceOpeningCommand(window, new EdgePos(2, 2, EdgeAxis.X), false)).Ok);
        Assert.True(sim.Construction.Execute(new PlaceOpeningCommand(window, new EdgePos(5, 2, EdgeAxis.X), false)).Ok);
        Assert.True(sim.Construction.Execute(new PlaceObjectCommand(TestWorld.Crate, new CellPos(20, 8), Rotation.R0)).Ok);
        Assert.Equal(PlacementError.NeedsWall, sim.Construction.Execute(new PlaceOpeningCommand(window, new EdgePos(5, 5, EdgeAxis.X), false)).Error);
        Assert.Equal(PlacementError.OpeningAlreadyThere, sim.Construction.Execute(new PlaceOpeningCommand(TestWorld.Door, new EdgePos(5, 2, EdgeAxis.X), false)).Error);
    }
}

public class HistoryTests
{
    [Fact]
    public void RedoIsClearedByNewCommandAndHistoryIsCapped()
    {
        Simulation sim = TestWorld.Sim(40, 40);
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(0, 0, 1, 1), 0));
        sim.Construction.Undo();
        Assert.True(sim.Construction.CanRedo);
        sim.Construction.Execute(new PaintFloorCommand(new TileRect(1, 0, 1, 1), 0));
        Assert.False(sim.Construction.CanRedo);

        for (int i = 0; i < ConstructionSystem.MaxHistory + 50; i++)
            sim.Construction.Execute(new PaintFloorCommand(new TileRect(i % 40, 1 + i / 40, 1, 1), 0));
        int undone = 0;
        while (sim.Construction.Undo()) undone++;
        Assert.Equal(ConstructionSystem.MaxHistory, undone);
    }
}
