using System;
using System.Collections.Generic;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Core.Navigation;

/// <summary>A square of the walking grid: half a metre on a side, two fine cells by two.</summary>
public readonly record struct NavCell(int X, int Z)
{
    public const float Size = 0.5f;
    public const int FineCells = 2;

    /// <summary>The middle of the square in metres.</summary>
    public (float X, float Z) Centre => ((X + 0.5f) * Size, (Z + 0.5f) * Size);

    public static NavCell At(float xMetres, float zMetres) => new((int)MathF.Floor(xMetres / Size), (int)MathF.Floor(zMetres / Size));
}

/// <summary>
/// Distances from every reachable square to one destination. Walking "downhill" from any square leads
/// to the destination by a shortest route, so any number of people can share one field.
/// </summary>
public sealed class FlowField
{
    public const int Unreachable = int.MaxValue;

    private readonly int[] _distance;
    private readonly int _width;

    internal FlowField(NavCell target, int[] distance, int width)
    {
        Target = target;
        _distance = distance;
        _width = width;
    }

    public NavCell Target { get; }

    /// <summary>Cost of the route from a square to the target: 10 per straight step, 14 per diagonal.</summary>
    public int Distance(NavCell c) => c.X < 0 || c.Z < 0 || c.X >= _width || c.Z * _width + c.X >= _distance.Length ? Unreachable : _distance[c.Z * _width + c.X];

    public bool Reaches(NavCell c) => Distance(c) != Unreachable;

    /// <summary>Route length in metres, or infinity if there is no route.</summary>
    public float Metres(NavCell c)
    {
        int d = Distance(c);
        return d == Unreachable ? float.PositiveInfinity : d * NavCell.Size / 10f;
    }
}

/// <summary>
/// The walking map of the plot, derived from the building: equipment blocks squares, walls and windows
/// block the lines between them, doors let people through. It rebuilds itself lazily after any change
/// to the building and hands out cached flow fields.
/// </summary>
public sealed class NavGrid
{
    private const int MaxCachedFields = 256;

    private static readonly (int Dx, int Dz)[] Neighbours =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
    };

    private readonly BuildingModel _building;
    private readonly Dictionary<NavCell, FlowField> _fields = new();
    private readonly Queue<NavCell> _fieldOrder = new();
    private bool[] _walkable = Array.Empty<bool>();
    private byte[] _edges = Array.Empty<byte>();   // bit 0: blocked towards +X, bit 1: blocked towards +Z
    private bool _dirty = true;

    public NavGrid(BuildingModel building)
    {
        _building = building;
        Width = building.WidthCells / NavCell.FineCells;
        Depth = building.DepthCells / NavCell.FineCells;
        building.WallsChanged += Invalidate;
        building.OpeningAdded += _ => Invalidate();
        building.OpeningRemoved += _ => Invalidate();
        building.ObjectAdded += _ => Invalidate();
        building.ObjectRemoved += _ => Invalidate();
        building.ObjectMoved += (_, _) => Invalidate();
    }

    public int Width { get; }
    public int Depth { get; }

    /// <summary>Goes up every time the map changes; anything holding a flow field should fetch it again.</summary>
    public int Version { get; private set; }

    private void Invalidate()
    {
        if (_dirty) return;
        _dirty = true;
        Version++;
    }

    public bool InGrid(NavCell c) => c.X >= 0 && c.Z >= 0 && c.X < Width && c.Z < Depth;

    public bool IsWalkable(NavCell c)
    {
        Refresh();
        return InGrid(c) && _walkable[c.Z * Width + c.X];
    }

    /// <summary>True if someone can step from a square to one of its eight neighbours.</summary>
    public bool CanStep(NavCell from, NavCell to)
    {
        Refresh();
        return CanStepRaw(from, to);
    }

    private bool CanStepRaw(NavCell from, NavCell to)
    {
        if (!InGrid(from) || !InGrid(to) || !_walkable[to.Z * Width + to.X] || !_walkable[from.Z * Width + from.X]) return false;
        int dx = to.X - from.X, dz = to.Z - from.Z;
        if (dx != 0 && dz != 0)
        {
            // A diagonal is allowed only if both ways round the corner are open, so nobody clips a wall end or a shelf corner.
            var a = new NavCell(to.X, from.Z);
            var b = new NavCell(from.X, to.Z);
            return CanStepRaw(from, a) && CanStepRaw(a, to) && CanStepRaw(from, b) && CanStepRaw(b, to);
        }

        if (dx == 1) return (_edges[from.Z * Width + from.X] & 1) == 0;
        if (dx == -1) return (_edges[to.Z * Width + to.X] & 1) == 0;
        if (dz == 1) return (_edges[from.Z * Width + from.X] & 2) == 0;
        if (dz == -1) return (_edges[to.Z * Width + to.X] & 2) == 0;
        return false;
    }

    /// <summary>The flow field leading to a square. Null if the square itself cannot be stood on.</summary>
    public FlowField? FieldTo(NavCell target)
    {
        Refresh();
        if (!InGrid(target) || !_walkable[target.Z * Width + target.X]) return null;
        if (_fields.TryGetValue(target, out FlowField? field)) return field;

        var distance = new int[Width * Depth];
        Array.Fill(distance, FlowField.Unreachable);
        // Dijkstra with two cost levels (10 and 14) done as a bucketed breadth-first search.
        var queue = new PriorityQueue<NavCell, int>();
        distance[target.Z * Width + target.X] = 0;
        queue.Enqueue(target, 0);
        while (queue.TryDequeue(out NavCell cell, out int d))
        {
            if (d > distance[cell.Z * Width + cell.X]) continue;
            foreach ((int dx, int dz) in Neighbours)
            {
                var next = new NavCell(cell.X + dx, cell.Z + dz);
                if (!CanStepRaw(next, cell)) continue;
                int nd = d + (dx != 0 && dz != 0 ? 14 : 10);
                int index = next.Z * Width + next.X;
                if (nd >= distance[index]) continue;
                distance[index] = nd;
                queue.Enqueue(next, nd);
            }
        }

        field = new FlowField(target, distance, Width);
        if (_fields.Count >= MaxCachedFields) _fields.Remove(_fieldOrder.Dequeue());
        _fields[target] = field;
        _fieldOrder.Enqueue(target);
        return field;
    }

    /// <summary>The neighbour of a square that is one step nearer the field's target; the square itself at the target or if stuck.</summary>
    public NavCell NextStep(FlowField field, NavCell from)
    {
        Refresh();
        int best = field.Distance(from);
        NavCell result = from;
        foreach ((int dx, int dz) in Neighbours)
        {
            var next = new NavCell(from.X + dx, from.Z + dz);
            int d = field.Distance(next);
            if (d >= best || !CanStepRaw(from, next)) continue;
            best = d;
            result = next;
        }

        return result;
    }

    /// <summary>The nearest walkable square to a point, searching outwards a short way. Null if there is none.</summary>
    public NavCell? NearestWalkable(NavCell c, int radius = 3)
    {
        Refresh();
        if (InGrid(c) && _walkable[c.Z * Width + c.X]) return c;
        for (int r = 1; r <= radius; r++)
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    var n = new NavCell(c.X + dx, c.Z + dz);
                    if (InGrid(n) && _walkable[n.Z * Width + n.X]) return n;
                }

        return null;
    }

    private void Refresh()
    {
        if (!_dirty) return;
        _dirty = false;
        _fields.Clear();
        _fieldOrder.Clear();
        if (_walkable.Length != Width * Depth)
        {
            _walkable = new bool[Width * Depth];
            _edges = new byte[Width * Depth];
        }

        for (int z = 0; z < Depth; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                bool free = true;
                for (int cz = 0; cz < NavCell.FineCells && free; cz++)
                    for (int cx = 0; cx < NavCell.FineCells && free; cx++)
                        free = _building.GetObjectIdAt(new CellPos(x * NavCell.FineCells + cx, z * NavCell.FineCells + cz)) == 0;
                _walkable[z * Width + x] = free;

                // Walls only stand on whole-metre lines, which is every second square boundary.
                byte edges = 0;
                int perTile = GridConstants.CellsPerTile / NavCell.FineCells;
                if ((x + 1) % perTile == 0 && Blocked(new EdgePos((x + 1) / perTile, z / perTile, EdgeAxis.Z))) edges |= 1;
                if ((z + 1) % perTile == 0 && Blocked(new EdgePos(x / perTile, (z + 1) / perTile, EdgeAxis.X))) edges |= 2;
                _edges[z * Width + x] = edges;
            }
        }
    }

    private bool Blocked(EdgePos edge)
    {
        PlacedOpening? opening = _building.GetOpeningAt(edge);
        if (opening is not null) return _building.DefOf(opening).Kind != OpeningKind.Door;
        return _building.HasWall(edge);
    }
}

public enum WalkResult
{
    Walking,
    Arrived,
    Stuck,
}

/// <summary>Moves one person along a flow field. Shared by customers and staff.</summary>
public static class NavWalk
{
    /// <summary>
    /// Walks up to <paramref name="metres"/> towards <paramref name="target"/>, updating position and facing.
    /// The field is fetched again if the map has changed since it was last used.
    /// </summary>
    public static WalkResult Step(NavGrid nav, ref float x, ref float z, ref float dirX, ref float dirZ,
        ref FlowField? field, ref int fieldVersion, NavCell target, double metres)
    {
        if (fieldVersion != nav.Version || field is null)
        {
            // The store changed under their feet. Work the route out again, and step out of any new obstacle.
            field = nav.FieldTo(target);
            fieldVersion = nav.Version;
            NavCell? free = nav.NearestWalkable(NavCell.At(x, z), 8);
            if (free is null || field is null) return WalkResult.Stuck;
            if (free.Value != NavCell.At(x, z)) (x, z) = free.Value.Centre;
        }

        double remaining = metres;
        for (int guard = 0; guard < 64 && remaining > 1e-6; guard++)
        {
            var here = NavCell.At(x, z);
            if (!field.Reaches(here)) return WalkResult.Stuck;
            NavCell next = here == target ? here : nav.NextStep(field, here);
            if (next == here && here != target) return WalkResult.Stuck;
            (float gx, float gz) = next.Centre;
            float dx = gx - x, dz = gz - z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance < 1e-4f)
            {
                if (here == target) return WalkResult.Arrived;
                continue;
            }

            dirX = dx / distance;
            dirZ = dz / distance;
            float move = (float)Math.Min(remaining, distance);
            x += dirX * move;
            z += dirZ * move;
            remaining -= move;
            if (here == target && move >= distance - 1e-4f) return WalkResult.Arrived;
        }

        return WalkResult.Walking;
    }
}
