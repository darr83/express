using System;

namespace SupermarketTycoon.Core.Common;

/// <summary>
/// Constants for the single, consistent coordinate system used by the whole game.
/// 1 world unit = 1 metre. X and Z are the ground plane, Y is up.
/// </summary>
public static class GridConstants
{
    /// <summary>Size of one fine grid cell in metres. All placed objects snap to this.</summary>
    public const float CellSize = 0.25f;

    /// <summary>
    /// Equipment is placed on every second cell (0.5 m), and all equipment footprints are multiples of
    /// 0.5 m, so runs of equipment line up with the visible grid and with each other.
    /// </summary>
    public const int PlacementSnapCells = 2;

    /// <summary>Number of fine cells along one side of a 1 m floor tile.</summary>
    public const int CellsPerTile = 4;

    /// <summary>Size of a floor tile and of a wall segment in metres.</summary>
    public const float TileSize = 1.0f;

    /// <summary>Default wall height in metres.</summary>
    public const float WallHeight = 3.0f;

    /// <summary>Wall thickness in metres. Walls are centred on grid lines.</summary>
    public const float WallThickness = 0.12f;
}

/// <summary>A fine grid cell (0.25 m). Cell (x, z) covers world [x*0.25, (x+1)*0.25) on each axis.</summary>
public readonly record struct CellPos(int X, int Z)
{
    public TilePos ToTile() => new(GridMath.FloorDiv(X, GridConstants.CellsPerTile), GridMath.FloorDiv(Z, GridConstants.CellsPerTile));

    public static CellPos operator +(CellPos a, CellPos b) => new(a.X + b.X, a.Z + b.Z);
    public static CellPos operator -(CellPos a, CellPos b) => new(a.X - b.X, a.Z - b.Z);
    public override string ToString() => $"({X},{Z})";
}

/// <summary>A 1 m floor tile. Tile (x, z) covers world [x, x+1) metres on each axis.</summary>
public readonly record struct TilePos(int X, int Z)
{
    public override string ToString() => $"[{X},{Z}]";
}

public enum EdgeAxis : byte
{
    /// <summary>The edge runs along the X axis: from (X, Z) to (X+1, Z) metres.</summary>
    X = 0,

    /// <summary>The edge runs along the Z axis: from (X, Z) to (X, Z+1) metres.</summary>
    Z = 1,
}

/// <summary>
/// A 1 m segment of a grid line. Walls, doors and windows live on edges, between tiles,
/// not inside them.
/// </summary>
public readonly record struct EdgePos(int X, int Z, EdgeAxis Axis)
{
    /// <summary>The edge <paramref name="steps"/> metres further along its own axis.</summary>
    public EdgePos Along(int steps) => Axis == EdgeAxis.X ? new EdgePos(X + steps, Z, Axis) : new EdgePos(X, Z + steps, Axis);

    /// <summary>The tile on the negative side of the edge (smaller Z for X edges, smaller X for Z edges).</summary>
    public TilePos NegativeTile => Axis == EdgeAxis.X ? new TilePos(X, Z - 1) : new TilePos(X - 1, Z);

    /// <summary>The tile on the positive side of the edge.</summary>
    public TilePos PositiveTile => new(X, Z);

    public override string ToString() => $"{Axis}@({X},{Z})";
}

/// <summary>
/// Rotation in 90 degree steps about the vertical axis. At R0 the front of an object
/// faces +Z. Each step turns the front towards +X, then -Z, then -X (Godot rotation Y = +90 degrees per step).
/// </summary>
public enum Rotation : byte
{
    R0 = 0,
    R90 = 1,
    R180 = 2,
    R270 = 3,
}

public static class RotationExtensions
{
    public static Rotation Next(this Rotation r) => (Rotation)(((int)r + 1) & 3);
    public static Rotation Previous(this Rotation r) => (Rotation)(((int)r + 3) & 3);
    public static bool SwapsAxes(this Rotation r) => r is Rotation.R90 or Rotation.R270;
    public static float Degrees(this Rotation r) => (int)r * 90f;

    /// <summary>Unit vector (x, z) pointing out of the front of an object with this rotation.</summary>
    public static (int X, int Z) Front(this Rotation r) => r switch
    {
        Rotation.R0 => (0, 1),
        Rotation.R90 => (1, 0),
        Rotation.R180 => (0, -1),
        _ => (-1, 0),
    };
}

/// <summary>An axis-aligned rectangle of fine cells. Covers [X, X+W) by [Z, Z+D).</summary>
public readonly record struct CellRect(int X, int Z, int W, int D)
{
    public int MaxX => X + W;
    public int MaxZ => Z + D;
    public bool IsEmpty => W <= 0 || D <= 0;

    public bool Contains(CellPos c) => c.X >= X && c.X < MaxX && c.Z >= Z && c.Z < MaxZ;

    public bool Intersects(CellRect o) => X < o.MaxX && o.X < MaxX && Z < o.MaxZ && o.Z < MaxZ;

    public bool IsInside(CellRect outer) => X >= outer.X && Z >= outer.Z && MaxX <= outer.MaxX && MaxZ <= outer.MaxZ;

    public CellRect Union(CellRect o)
    {
        if (IsEmpty) return o;
        if (o.IsEmpty) return this;
        int x = Math.Min(X, o.X), z = Math.Min(Z, o.Z);
        return new CellRect(x, z, Math.Max(MaxX, o.MaxX) - x, Math.Max(MaxZ, o.MaxZ) - z);
    }

    public CellRect Intersection(CellRect o)
    {
        int x = Math.Max(X, o.X), z = Math.Max(Z, o.Z);
        int w = Math.Min(MaxX, o.MaxX) - x, d = Math.Min(MaxZ, o.MaxZ) - z;
        return w <= 0 || d <= 0 ? new CellRect(x, z, 0, 0) : new CellRect(x, z, w, d);
    }
}

/// <summary>An axis-aligned rectangle of 1 m tiles. Covers [X, X+W) by [Z, Z+D).</summary>
public readonly record struct TileRect(int X, int Z, int W, int D)
{
    public int MaxX => X + W;
    public int MaxZ => Z + D;
    public bool IsEmpty => W <= 0 || D <= 0;

    public static TileRect FromCorners(TilePos a, TilePos b)
    {
        int x = Math.Min(a.X, b.X), z = Math.Min(a.Z, b.Z);
        return new TileRect(x, z, Math.Abs(a.X - b.X) + 1, Math.Abs(a.Z - b.Z) + 1);
    }

    public TileRect Intersection(TileRect o)
    {
        int x = Math.Max(X, o.X), z = Math.Max(Z, o.Z);
        int w = Math.Min(MaxX, o.MaxX) - x, d = Math.Min(MaxZ, o.MaxZ) - z;
        return w <= 0 || d <= 0 ? new TileRect(x, z, 0, 0) : new TileRect(x, z, w, d);
    }

    public CellRect ToCells() => new(X * GridConstants.CellsPerTile, Z * GridConstants.CellsPerTile,
                                     W * GridConstants.CellsPerTile, D * GridConstants.CellsPerTile);
}

public static class GridMath
{
    /// <summary>Integer division that rounds towards negative infinity.</summary>
    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
}
