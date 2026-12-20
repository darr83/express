using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Building;

public enum PlacementError
{
    None = 0,
    OutsidePlot,
    BlockedByObject,
    BlocksAccessZone,
    AccessZoneBlocked,
    AccessZoneOutsidePlot,
    BlocksDoorway,
    NeedsFloor,
    WallInTheWay,
    NeedsWall,
    OpeningAlreadyThere,
    ObjectNeedsThisFloor,
    NothingToDo,
    UnknownItem,
    NotEnoughMoney,
}

/// <summary>The outcome of a placement check or a construction command.</summary>
public readonly record struct PlacementResult(PlacementError Error)
{
    public static readonly PlacementResult Success = new(PlacementError.None);
    public bool Ok => Error == PlacementError.None;

    public static implicit operator PlacementResult(PlacementError error) => new(error);

    /// <summary>A short explanation suitable for showing to the player.</summary>
    public string Message => Error switch
    {
        PlacementError.None => "",
        PlacementError.OutsidePlot => "Outside the plot",
        PlacementError.BlockedByObject => "Something is in the way",
        PlacementError.BlocksAccessZone => "Blocks access to other equipment",
        PlacementError.AccessZoneBlocked => "No room in front for people to reach it",
        PlacementError.AccessZoneOutsidePlot => "The front would face off the plot",
        PlacementError.BlocksDoorway => "Blocks a doorway",
        PlacementError.NeedsFloor => "Needs a floor underneath",
        PlacementError.WallInTheWay => "A wall is in the way",
        PlacementError.NeedsWall => "Must be placed in a wall",
        PlacementError.OpeningAlreadyThere => "There is already a door or window here",
        PlacementError.ObjectNeedsThisFloor => "Equipment is standing on this floor",
        PlacementError.NothingToDo => "Nothing to change here",
        PlacementError.UnknownItem => "That item no longer exists",
        PlacementError.NotEnoughMoney => "Not enough money for this",
        _ => Error.ToString(),
    };
}

/// <summary>All the rules that decide whether something may be built. Never changes the model.</summary>
public static class PlacementValidator
{
    /// <summary>Checks whether an object may stand at the given position.</summary>
    /// <param name="ignoreObjectId">An existing object to disregard, used when moving that object.</param>
    public static PlacementResult CanPlaceObject(BuildingModel model, EquipmentDef def, CellPos position, Rotation rotation, int ignoreObjectId = 0)
    {
        CellRect footprint = Footprints.Footprint(def, position, rotation);
        CellRect clearance = Footprints.Clearance(def, position, rotation);
        CellRect backClearance = Footprints.BackClearance(def, position, rotation);
        CellRect plot = model.PlotCells;

        if (!footprint.IsInside(plot)) return PlacementError.OutsidePlot;
        if (!clearance.IsEmpty && !clearance.IsInside(plot)) return PlacementError.AccessZoneOutsidePlot;
        if (!backClearance.IsEmpty && !backClearance.IsInside(plot)) return PlacementError.AccessZoneOutsidePlot;

        PlacedObject? ignored = null;
        CellRect ignoredClearance = default, ignoredBackClearance = default;
        if (ignoreObjectId != 0 && model.Objects.TryGetValue(ignoreObjectId, out ignored))
        {
            ignoredClearance = model.ClearanceOf(ignored);
            ignoredBackClearance = model.BackClearanceOf(ignored);
        }

        for (int z = footprint.Z; z < footprint.MaxZ; z++)
        {
            for (int x = footprint.X; x < footprint.MaxX; x++)
            {
                var c = new CellPos(x, z);
                int occupant = model.GetObjectIdAt(c);
                if (occupant != 0 && occupant != ignoreObjectId) return PlacementError.BlockedByObject;

                int clearanceCount = model.GetClearanceCount(c);
                if (ignored is not null && ignoredClearance.Contains(c)) clearanceCount--;
                if (ignored is not null && ignoredBackClearance.Contains(c)) clearanceCount--;
                if (clearanceCount > 0) return PlacementError.BlocksAccessZone;

                if (model.GetDoorZoneCount(c) > 0) return PlacementError.BlocksDoorway;
            }
        }

        if (def.RequiresFloor)
        {
            TilePos t0 = new CellPos(footprint.X, footprint.Z).ToTile();
            TilePos t1 = new CellPos(footprint.MaxX - 1, footprint.MaxZ - 1).ToTile();
            for (int tz = t0.Z; tz <= t1.Z; tz++)
                for (int tx = t0.X; tx <= t1.X; tx++)
                    if (!model.HasFloor(new TilePos(tx, tz))) return PlacementError.NeedsFloor;
        }

        if (ZoneBlocked(model, clearance, ignoreObjectId) || ZoneBlocked(model, backClearance, ignoreObjectId))
            return PlacementError.AccessZoneBlocked;

        if (model.AnyWallInside(footprint.Union(clearance).Union(backClearance))) return PlacementError.WallInTheWay;

        return PlacementResult.Success;
    }

    /// <summary>Checks whether a wall segment may be built on the edge.</summary>
    public static PlacementResult CanPlaceWall(BuildingModel model, EdgePos edge)
    {
        if (!model.InPlot(edge)) return PlacementError.OutsidePlot;

        foreach (PlacedObject obj in model.Objects.Values)
        {
            if (EdgeInsideRect(edge, model.ExtentOf(obj))) return PlacementError.BlockedByObject;
        }

        foreach (PlacedOpening opening in model.Openings.Values)
        {
            (CellRect a, CellRect b) = DoorZoneHalves(model.DefOf(opening), opening.Start);
            if (EdgeInsideRect(edge, a) || EdgeInsideRect(edge, b)) return PlacementError.BlocksDoorway;
        }

        return PlacementResult.Success;
    }

    /// <summary>Checks whether the floor of a tile may be removed.</summary>
    public static PlacementResult CanRemoveFloor(BuildingModel model, TilePos tile)
    {
        if (!model.InPlot(tile)) return PlacementError.OutsidePlot;
        const int n = GridConstants.CellsPerTile;
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                PlacedObject? obj = model.GetObjectAt(new CellPos(tile.X * n + x, tile.Z * n + z));
                if (obj is not null && model.DefOf(obj).RequiresFloor) return PlacementError.ObjectNeedsThisFloor;
            }
        }

        return PlacementResult.Success;
    }

    /// <summary>Checks whether a door or window may be built into the wall starting at the edge.</summary>
    public static PlacementResult CanPlaceOpening(BuildingModel model, OpeningDef def, EdgePos start)
    {
        for (int i = 0; i < def.SpanTiles; i++)
        {
            EdgePos e = start.Along(i);
            if (!model.InPlot(e)) return PlacementError.OutsidePlot;
            if (!model.HasWall(e)) return PlacementError.NeedsWall;
            if (model.GetOpeningAt(e) is not null) return PlacementError.OpeningAlreadyThere;
        }

        (CellRect a, CellRect b) = DoorZoneHalves(def, start);
        CellRect zone = Footprints.DoorZone(def, start).Intersection(model.PlotCells);
        for (int z = zone.Z; z < zone.MaxZ; z++)
            for (int x = zone.X; x < zone.MaxX; x++)
                if (model.GetObjectIdAt(new CellPos(x, z)) != 0) return PlacementError.BlockedByObject;

        if (model.AnyWallInside(a) || model.AnyWallInside(b)) return PlacementError.WallInTheWay;

        return PlacementResult.Success;
    }

    private static bool ZoneBlocked(BuildingModel model, CellRect zone, int ignoreObjectId)
    {
        for (int z = zone.Z; z < zone.MaxZ; z++)
        {
            for (int x = zone.X; x < zone.MaxX; x++)
            {
                int occupant = model.GetObjectIdAt(new CellPos(x, z));
                if (occupant != 0 && occupant != ignoreObjectId) return true;
            }
        }

        return false;
    }

    /// <summary>True if the wall edge passes through the interior of the rectangle.</summary>
    public static bool EdgeInsideRect(EdgePos edge, CellRect rect)
    {
        if (rect.IsEmpty) return false;
        const int n = GridConstants.CellsPerTile;
        if (edge.Axis == EdgeAxis.X)
        {
            int line = edge.Z * n;
            int from = edge.X * n, to = from + n;
            return line > rect.Z && line < rect.MaxZ && from < rect.MaxX && to > rect.X;
        }
        else
        {
            int line = edge.X * n;
            int from = edge.Z * n, to = from + n;
            return line > rect.X && line < rect.MaxX && from < rect.MaxZ && to > rect.Z;
        }
    }

    /// <summary>The two halves of a door zone, one on each side of the wall line.</summary>
    private static (CellRect Negative, CellRect Positive) DoorZoneHalves(OpeningDef def, EdgePos start)
    {
        CellRect zone = Footprints.DoorZone(def, start);
        if (zone.IsEmpty) return (zone, zone);
        return start.Axis == EdgeAxis.X
            ? (new CellRect(zone.X, zone.Z, zone.W, zone.D / 2), new CellRect(zone.X, zone.Z + zone.D / 2, zone.W, zone.D / 2))
            : (new CellRect(zone.X, zone.Z, zone.W / 2, zone.D), new CellRect(zone.X + zone.W / 2, zone.Z, zone.W / 2, zone.D));
    }
}
