using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Building;

/// <summary>A piece of equipment standing on the plot.</summary>
public sealed record PlacedObject
{
    public required int Id { get; init; }

    /// <summary>Runtime index into <see cref="DefinitionRegistry.Equipment"/>.</summary>
    public required int DefIndex { get; init; }

    /// <summary>Minimum corner cell of the rotated footprint.</summary>
    public required CellPos Position { get; init; }

    public required Rotation Rotation { get; init; }
}

/// <summary>A door or window built into one or more consecutive wall segments.</summary>
public sealed record PlacedOpening
{
    public required int Id { get; init; }

    /// <summary>Runtime index into <see cref="DefinitionRegistry.Openings"/>.</summary>
    public required int DefIndex { get; init; }

    /// <summary>First wall segment. The opening continues along the edge axis for the definition's span.</summary>
    public required EdgePos Start { get; init; }

    /// <summary>False: the front faces the positive side of the wall. True: the negative side.</summary>
    public bool Flipped { get; init; }
}

/// <summary>A 1 m wall segment on a grid edge.</summary>
/// <param name="MaterialIndex">Finish of the face on the negative side of the edge (and of both faces by default).</param>
/// <param name="OtherFace">Finish of the face on the positive side, or -1 for the same as the negative side.</param>
public readonly record struct WallSegment(int MaterialIndex, int OtherFace = -1)
{
    public int NegativeFace => MaterialIndex;
    public int PositiveFace => OtherFace < 0 ? MaterialIndex : OtherFace;

    /// <summary>The same wall with one face refinished.</summary>
    public WallSegment WithFace(bool positive, int material)
    {
        int negative = positive ? NegativeFace : material, other = positive ? material : PositiveFace;
        return new WallSegment(negative, other == negative ? -1 : other);
    }
}

/// <summary>
/// The complete physical state of the plot: floors, walls, openings and placed objects.
/// This class only stores and indexes data. Rules live in <see cref="PlacementValidator"/> and all
/// changes should go through construction commands so that they can be undone.
/// </summary>
public sealed class BuildingModel
{
    private readonly ushort[] _floor;          // per tile: floor material index + 1, 0 = no floor
    private readonly byte[] _zone;             // per tile: ZoneType
    private readonly int[] _occupancy;         // per cell: object id, 0 = free
    private readonly ushort[] _clearance;      // per cell: number of object access zones covering it
    private readonly ushort[] _doorZone;       // per cell: number of door walk-through zones covering it
    private readonly Dictionary<EdgePos, WallSegment> _walls = new();
    private readonly Dictionary<EdgePos, int> _openingByEdge = new();
    private readonly Dictionary<int, PlacedOpening> _openings = new();
    private readonly Dictionary<int, PlacedObject> _objects = new();
    private int _nextId = 1;

    public BuildingModel(DefinitionRegistry registry, int widthTiles, int depthTiles)
    {
        if (widthTiles <= 0 || depthTiles <= 0) throw new ArgumentOutOfRangeException(nameof(widthTiles), "Plot must have a positive size.");
        Registry = registry;
        WidthTiles = widthTiles;
        DepthTiles = depthTiles;
        _floor = new ushort[widthTiles * depthTiles];
        _zone = new byte[widthTiles * depthTiles];
        int cells = WidthCells * DepthCells;
        _occupancy = new int[cells];
        _clearance = new ushort[cells];
        _doorZone = new ushort[cells];
    }

    public DefinitionRegistry Registry { get; }

    /// <summary>Plot width along X in metres / tiles.</summary>
    public int WidthTiles { get; }

    /// <summary>Plot depth along Z in metres / tiles.</summary>
    public int DepthTiles { get; }

    public int WidthCells => WidthTiles * GridConstants.CellsPerTile;
    public int DepthCells => DepthTiles * GridConstants.CellsPerTile;
    public CellRect PlotCells => new(0, 0, WidthCells, DepthCells);
    public TileRect PlotTiles => new(0, 0, WidthTiles, DepthTiles);

    public IReadOnlyDictionary<EdgePos, WallSegment> Walls => _walls;
    public IReadOnlyDictionary<int, PlacedOpening> Openings => _openings;
    public IReadOnlyDictionary<int, PlacedObject> Objects => _objects;

    // ---- change notifications (consumed by the presentation layer) ----

    /// <summary>Floor tiles inside the rectangle changed.</summary>
    public event Action<TileRect>? FloorChanged;

    /// <summary>One or more wall segments were added, removed or changed material.</summary>
    public event Action? WallsChanged;

    /// <summary>Zones inside the rectangle changed.</summary>
    public event Action<TileRect>? ZoneChanged;

    public event Action<PlacedOpening>? OpeningAdded;
    public event Action<PlacedOpening>? OpeningRemoved;
    public event Action<PlacedObject>? ObjectAdded;
    public event Action<PlacedObject>? ObjectRemoved;

    /// <summary>An object changed position or rotation. Arguments: old state, new state.</summary>
    public event Action<PlacedObject, PlacedObject>? ObjectMoved;

    // ---- queries ----

    public bool InPlot(TilePos t) => t.X >= 0 && t.Z >= 0 && t.X < WidthTiles && t.Z < DepthTiles;
    public bool InPlot(CellPos c) => c.X >= 0 && c.Z >= 0 && c.X < WidthCells && c.Z < DepthCells;

    /// <summary>True if the edge lies on or inside the plot boundary.</summary>
    public bool InPlot(EdgePos e) => e.Axis == EdgeAxis.X
        ? e.X >= 0 && e.X < WidthTiles && e.Z >= 0 && e.Z <= DepthTiles
        : e.X >= 0 && e.X <= WidthTiles && e.Z >= 0 && e.Z < DepthTiles;

    /// <summary>Floor material index at the tile, or -1 if there is no floor (or the tile is off the plot).</summary>
    public int GetFloor(TilePos t) => InPlot(t) ? _floor[t.Z * WidthTiles + t.X] - 1 : -1;

    public bool HasFloor(TilePos t) => GetFloor(t) >= 0;

    /// <summary>The zone painted on the tile (None off the plot).</summary>
    public ZoneType GetZone(TilePos t) => InPlot(t) ? (ZoneType)_zone[t.Z * WidthTiles + t.X] : ZoneType.None;

    /// <summary>True if the tile has an indoor floor (not bare ground, and not an outdoor surface).</summary>
    public bool HasIndoorFloor(TilePos t)
    {
        int material = GetFloor(t);
        return material >= 0 && !Registry.FloorMaterials[material].Outdoor;
    }

    public bool HasWall(EdgePos e) => _walls.ContainsKey(e);

    public bool TryGetWall(EdgePos e, out WallSegment wall) => _walls.TryGetValue(e, out wall);

    /// <summary>The opening occupying the wall segment, or null.</summary>
    public PlacedOpening? GetOpeningAt(EdgePos e) => _openingByEdge.TryGetValue(e, out int id) ? _openings[id] : null;

    /// <summary>Id of the object whose footprint covers the cell, or 0.</summary>
    public int GetObjectIdAt(CellPos c) => InPlot(c) ? _occupancy[c.Z * WidthCells + c.X] : 0;

    public PlacedObject? GetObjectAt(CellPos c)
    {
        int id = GetObjectIdAt(c);
        return id != 0 ? _objects[id] : null;
    }

    public int GetClearanceCount(CellPos c) => InPlot(c) ? _clearance[c.Z * WidthCells + c.X] : 0;
    public int GetDoorZoneCount(CellPos c) => InPlot(c) ? _doorZone[c.Z * WidthCells + c.X] : 0;

    public EquipmentDef DefOf(PlacedObject o) => Registry.Equipment[o.DefIndex];
    public OpeningDef DefOf(PlacedOpening o) => Registry.Openings[o.DefIndex];

    /// <summary>The cells covered by the object's body.</summary>
    public CellRect FootprintOf(PlacedObject o) => Footprints.Footprint(DefOf(o), o.Position, o.Rotation);

    /// <summary>The cells of the access zone in front of the object (may be empty).</summary>
    public CellRect ClearanceOf(PlacedObject o) => Footprints.Clearance(DefOf(o), o.Position, o.Rotation);

    /// <summary>The cells of the access zone behind the object (empty for most equipment).</summary>
    public CellRect BackClearanceOf(PlacedObject o) => Footprints.BackClearance(DefOf(o), o.Position, o.Rotation);

    /// <summary>The body plus all access zones: the whole rectangle the object needs.</summary>
    public CellRect ExtentOf(PlacedObject o) => Footprints.Extent(DefOf(o), o.Position, o.Rotation);

    /// <summary>All wall segments an opening occupies.</summary>
    public IEnumerable<EdgePos> EdgesOf(PlacedOpening o)
    {
        int span = DefOf(o).SpanTiles;
        for (int i = 0; i < span; i++) yield return o.Start.Along(i);
    }

    /// <summary>The cells kept free on both sides of an opening, clipped to the plot.</summary>
    public CellRect DoorZoneOf(PlacedOpening o) => Footprints.DoorZone(DefOf(o), o.Start).Intersection(PlotCells);

    /// <summary>True if any wall segment passes through the interior of the rectangle.</summary>
    public bool AnyWallInside(CellRect rect)
    {
        const int n = GridConstants.CellsPerTile;
        if (rect.IsEmpty || _walls.Count == 0) return false;

        int tx0 = GridMath.FloorDiv(rect.X, n), tx1 = GridMath.FloorDiv(rect.MaxX - 1, n);
        int tz0 = GridMath.FloorDiv(rect.Z, n), tz1 = GridMath.FloorDiv(rect.MaxZ - 1, n);

        // X-axis walls on z lines strictly inside the rectangle.
        for (int z = tz0 + 1; z <= tz1 + 1; z++)
        {
            int lineCell = z * n;
            if (lineCell <= rect.Z || lineCell >= rect.MaxZ) continue;
            for (int x = tx0; x <= tx1; x++)
                if (_walls.ContainsKey(new EdgePos(x, z, EdgeAxis.X))) return true;
        }

        // Z-axis walls on x lines strictly inside the rectangle.
        for (int x = tx0 + 1; x <= tx1 + 1; x++)
        {
            int lineCell = x * n;
            if (lineCell <= rect.X || lineCell >= rect.MaxX) continue;
            for (int z = tz0; z <= tz1; z++)
                if (_walls.ContainsKey(new EdgePos(x, z, EdgeAxis.Z))) return true;
        }

        return false;
    }

    /// <summary>
    /// A copy of this building on a larger plot. Everything keeps its place relative to the old plot,
    /// which sits <paramref name="addLowX"/> and <paramref name="addLowZ"/> metres in from the new plot's
    /// minimum corner. Ids are preserved.
    /// </summary>
    public BuildingModel Expanded(int addLowX, int addHighX, int addLowZ, int addHighZ)
    {
        if (addLowX < 0 || addHighX < 0 || addLowZ < 0 || addHighZ < 0)
            throw new ArgumentOutOfRangeException(nameof(addLowX), "A plot can only grow.");

        const int n = GridConstants.CellsPerTile;
        var copy = new BuildingModel(Registry, WidthTiles + addLowX + addHighX, DepthTiles + addLowZ + addHighZ);
        for (int z = 0; z < DepthTiles; z++)
            for (int x = 0; x < WidthTiles; x++)
            {
                copy._floor[(z + addLowZ) * copy.WidthTiles + x + addLowX] = _floor[z * WidthTiles + x];
                copy._zone[(z + addLowZ) * copy.WidthTiles + x + addLowX] = _zone[z * WidthTiles + x];
            }

        foreach ((EdgePos e, WallSegment w) in _walls)
            copy._walls[new EdgePos(e.X + addLowX, e.Z + addLowZ, e.Axis)] = w;

        foreach (PlacedObject o in _objects.Values)
            copy.AddObject(o with { Position = new CellPos(o.Position.X + addLowX * n, o.Position.Z + addLowZ * n) });

        foreach (PlacedOpening o in _openings.Values)
            copy.AddOpening(o with { Start = new EdgePos(o.Start.X + addLowX, o.Start.Z + addLowZ, o.Start.Axis) });

        copy._nextId = Math.Max(copy._nextId, _nextId);
        return copy;
    }

    // ---- mutations (internal: use construction commands) ----

    internal int AllocateId() => _nextId++;

    internal int NextId
    {
        get => _nextId;
        set => _nextId = Math.Max(1, value);
    }

    /// <summary>Sets one tile. <paramref name="materialIndex"/> of -1 removes the floor. Does not raise events.</summary>
    internal void SetFloorRaw(TilePos t, int materialIndex) => _floor[t.Z * WidthTiles + t.X] = (ushort)(materialIndex + 1);

    internal void NotifyFloorChanged(TileRect rect) => FloorChanged?.Invoke(rect);

    internal void SetZoneRaw(TilePos t, ZoneType zone) => _zone[t.Z * WidthTiles + t.X] = (byte)zone;

    internal void NotifyZoneChanged(TileRect rect) => ZoneChanged?.Invoke(rect);

    internal void SetWallRaw(EdgePos e, WallSegment wall) => _walls[e] = wall;

    internal bool RemoveWallRaw(EdgePos e) => _walls.Remove(e);

    internal void NotifyWallsChanged() => WallsChanged?.Invoke();

    internal void AddOpening(PlacedOpening opening)
    {
        _openings.Add(opening.Id, opening);
        foreach (EdgePos e in EdgesOf(opening)) _openingByEdge[e] = opening.Id;
        AddCounts(_doorZone, DoorZoneOf(opening), +1);
        if (opening.Id >= _nextId) _nextId = opening.Id + 1;
        OpeningAdded?.Invoke(opening);
    }

    internal void RemoveOpening(int id)
    {
        PlacedOpening opening = _openings[id];
        foreach (EdgePos e in EdgesOf(opening)) _openingByEdge.Remove(e);
        AddCounts(_doorZone, DoorZoneOf(opening), -1);
        _openings.Remove(id);
        OpeningRemoved?.Invoke(opening);
    }

    internal void AddObject(PlacedObject obj)
    {
        _objects.Add(obj.Id, obj);
        Stamp(obj, obj.Id, +1);
        if (obj.Id >= _nextId) _nextId = obj.Id + 1;
        ObjectAdded?.Invoke(obj);
    }

    internal void RemoveObject(int id)
    {
        PlacedObject obj = _objects[id];
        Stamp(obj, 0, -1);
        _objects.Remove(id);
        ObjectRemoved?.Invoke(obj);
    }

    /// <summary>Adds an object without raising an event. Used by group moves, which report once at the end.</summary>
    internal void AddObjectSilently(PlacedObject obj)
    {
        _objects.Add(obj.Id, obj);
        Stamp(obj, obj.Id, +1);
    }

    /// <summary>Removes an object without raising an event.</summary>
    internal void RemoveObjectSilently(int id)
    {
        Stamp(_objects[id], 0, -1);
        _objects.Remove(id);
    }

    internal void NotifyObjectMoved(PlacedObject before, PlacedObject after) => ObjectMoved?.Invoke(before, after);

    internal void MoveObject(int id, CellPos position, Rotation rotation)
    {
        PlacedObject old = _objects[id];
        Stamp(old, 0, -1);
        PlacedObject moved = old with { Position = position, Rotation = rotation };
        _objects[id] = moved;
        Stamp(moved, id, +1);
        ObjectMoved?.Invoke(old, moved);
    }

    private void Stamp(PlacedObject obj, int occupancyValue, int clearanceDelta)
    {
        CellRect fp = FootprintOf(obj);
        for (int z = fp.Z; z < fp.MaxZ; z++)
        {
            int row = z * WidthCells;
            for (int x = fp.X; x < fp.MaxX; x++) _occupancy[row + x] = occupancyValue;
        }

        AddCounts(_clearance, ClearanceOf(obj).Intersection(PlotCells), clearanceDelta);
        AddCounts(_clearance, BackClearanceOf(obj).Intersection(PlotCells), clearanceDelta);
    }

    private void AddCounts(ushort[] grid, CellRect rect, int delta)
    {
        for (int z = rect.Z; z < rect.MaxZ; z++)
        {
            int row = z * WidthCells;
            for (int x = rect.X; x < rect.MaxX; x++) grid[row + x] = (ushort)(grid[row + x] + delta);
        }
    }
}

/// <summary>Pure geometry helpers for rotated footprints and access zones.</summary>
public static class Footprints
{
    /// <summary>Size of the footprint in cells after rotation.</summary>
    public static (int W, int D) Size(EquipmentDef def, Rotation rotation) =>
        rotation.SwapsAxes() ? (def.DepthCells, def.WidthCells) : (def.WidthCells, def.DepthCells);

    public static CellRect Footprint(EquipmentDef def, CellPos position, Rotation rotation)
    {
        (int w, int d) = Size(def, rotation);
        return new CellRect(position.X, position.Z, w, d);
    }

    /// <summary>The strip of cells directly in front of the object.</summary>
    public static CellRect Clearance(EquipmentDef def, CellPos position, Rotation rotation) =>
        Strip(def, position, rotation, def.ClearanceCells);

    /// <summary>The strip of cells directly behind the object.</summary>
    public static CellRect BackClearance(EquipmentDef def, CellPos position, Rotation rotation) =>
        Strip(def, position, (Rotation)(((int)rotation + 2) & 3), def.BackClearanceCells);

    /// <summary>The footprint together with its access zones. Always a rectangle.</summary>
    public static CellRect Extent(EquipmentDef def, CellPos position, Rotation rotation) =>
        Footprint(def, position, rotation)
            .Union(Clearance(def, position, rotation))
            .Union(BackClearance(def, position, rotation));

    /// <summary>A strip of the given depth against the side of the footprint that <paramref name="facing"/> points to.</summary>
    private static CellRect Strip(EquipmentDef def, CellPos position, Rotation facing, int depth)
    {
        (int w, int d) = Size(def, facing);
        if (depth <= 0) return new CellRect(position.X, position.Z, 0, 0);
        return facing switch
        {
            Rotation.R0 => new CellRect(position.X, position.Z + d, w, depth),
            Rotation.R90 => new CellRect(position.X + w, position.Z, depth, d),
            Rotation.R180 => new CellRect(position.X, position.Z - depth, w, depth),
            _ => new CellRect(position.X - depth, position.Z, depth, d),
        };
    }

    /// <summary>
    /// The minimum-corner position that keeps an object's centre as close as possible to where it was
    /// when its rotation changes.
    /// </summary>
    public static CellPos PositionAfterRotation(EquipmentDef def, CellPos position, Rotation from, Rotation to)
    {
        (int w0, int d0) = Size(def, from);
        (int w1, int d1) = Size(def, to);
        return new CellPos(position.X + (w0 - w1) / 2, position.Z + (d0 - d1) / 2);
    }

    /// <summary>
    /// Where an object ends up when it is turned a quarter turn (R0 to R90) about a pivot cell corner,
    /// as part of rotating a group. Returns its new minimum corner and rotation.
    /// </summary>
    public static (CellPos Position, Rotation Rotation) RotateAbout(EquipmentDef def, CellPos position, Rotation rotation, CellPos pivot)
    {
        (int w, int d) = Size(def, rotation);
        int x = position.X - pivot.X, z = position.Z - pivot.Z;
        // A quarter turn maps (x, z) to (z, -x): the rectangle [x, x+w) x [z, z+d) becomes [z, z+d) x [-(x+w), -x).
        return (new CellPos(pivot.X + z, pivot.Z - (x + w)), rotation.Next());
    }

    /// <summary>The walk-through zone on both sides of an opening (not clipped to the plot).</summary>
    public static CellRect DoorZone(OpeningDef def, EdgePos start)
    {
        const int n = GridConstants.CellsPerTile;
        int c = def.ClearanceCells;
        if (c <= 0) return new CellRect(start.X * n, start.Z * n, 0, 0);
        return start.Axis == EdgeAxis.X
            ? new CellRect(start.X * n, start.Z * n - c, def.SpanTiles * n, 2 * c)
            : new CellRect(start.X * n - c, start.Z * n, 2 * c, def.SpanTiles * n);
    }
}
