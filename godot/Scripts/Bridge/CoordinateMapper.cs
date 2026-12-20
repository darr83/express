using System;
using Godot;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Bridge;

/// <summary>
/// The only place where simulation grid coordinates are converted to and from Godot world space.
/// World: 1 unit = 1 metre, Y up. Cell (x, z) has its minimum corner at (x * 0.25, 0, z * 0.25).
/// </summary>
public static class CoordinateMapper
{
    private const float Cell = GridConstants.CellSize;

    public static Vector3 CellCorner(CellPos c) => new(c.X * Cell, 0f, c.Z * Cell);

    public static CellPos WorldToCell(Vector3 world) =>
        new(Mathf.FloorToInt(world.X / Cell), Mathf.FloorToInt(world.Z / Cell));

    public static TilePos WorldToTile(Vector3 world) => new(Mathf.FloorToInt(world.X), Mathf.FloorToInt(world.Z));

    /// <summary>The nearest grid corner, in tile (metre) units.</summary>
    public static Vector2I WorldToCorner(Vector3 world) => new(Mathf.RoundToInt(world.X), Mathf.RoundToInt(world.Z));

    /// <summary>The wall edge nearest to a point on the ground.</summary>
    public static EdgePos NearestEdge(Vector3 world)
    {
        float fx = world.X - Mathf.Floor(world.X), fz = world.Z - Mathf.Floor(world.Z);
        int tx = Mathf.FloorToInt(world.X), tz = Mathf.FloorToInt(world.Z);
        float dx = Mathf.Min(fx, 1f - fx), dz = Mathf.Min(fz, 1f - fz);
        return dz <= dx
            ? new EdgePos(tx, fz < 0.5f ? tz : tz + 1, EdgeAxis.X)
            : new EdgePos(fx < 0.5f ? tx : tx + 1, tz, EdgeAxis.Z);
    }

    /// <summary>Centre and size of a cell rectangle in world space.</summary>
    public static (Vector3 Centre, Vector2 Size) RectToWorld(CellRect r) =>
        (new Vector3((r.X + r.W * 0.5f) * Cell, 0f, (r.Z + r.D * 0.5f) * Cell), new Vector2(r.W * Cell, r.D * Cell));

    /// <summary>World transform for an object whose model origin is at the centre of its footprint.</summary>
    public static Transform3D ObjectTransform(EquipmentDef def, CellPos position, Rotation rotation)
    {
        (int w, int d) = Footprints.Size(def, rotation);
        var origin = new Vector3((position.X + w * 0.5f) * Cell, 0f, (position.Z + d * 0.5f) * Cell);
        return new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(rotation.Degrees())), origin);
    }

    /// <summary>
    /// The minimum-corner cell for an object so that its footprint is centred as closely as the grid
    /// allows on a world point.
    /// </summary>
    public static CellPos PositionCentredOn(EquipmentDef def, Rotation rotation, Vector3 world)
    {
        (int w, int d) = Footprints.Size(def, rotation);
        return SnapForPlacement(new CellPos(Mathf.RoundToInt(world.X / Cell - w * 0.5f), Mathf.RoundToInt(world.Z / Cell - d * 0.5f)));
    }

    /// <summary>Rounds a cell position to the 0.5 m placement grid.</summary>
    public static CellPos SnapForPlacement(CellPos c)
    {
        const int n = GridConstants.PlacementSnapCells;
        return new CellPos(Mathf.RoundToInt(c.X / (float)n) * n, Mathf.RoundToInt(c.Z / (float)n) * n);
    }

    /// <summary>
    /// World transform for a wall segment model (1 m long, origin at the middle of the edge).
    /// </summary>
    /// <param name="heightScale">Vertical scale, used to lower walls in cutaway view.</param>
    /// <param name="lateral">Sideways shift in metres, towards the positive side of the edge.</param>
    /// <param name="extendStart">Extra length in metres at the low end of the edge, to close a corner.</param>
    /// <param name="extendEnd">Extra length in metres at the high end of the edge.</param>
    public static Transform3D EdgeTransform(EdgePos e, float heightScale = 1f, float lateral = 0f, float extendStart = 0f, float extendEnd = 0f)
    {
        float length = 1f + extendStart + extendEnd;
        float along = 0.5f + (extendEnd - extendStart) * 0.5f;
        if (e.Axis == EdgeAxis.X)
        {
            Basis basis = Basis.Identity.Scaled(new Vector3(length, heightScale, 1f));
            return new Transform3D(basis, new Vector3(e.X + along, 0f, e.Z + lateral));
        }
        else
        {
            // Rotated a quarter turn: the model's length (local X) runs along world -Z, which makes no
            // difference to a symmetrical wall segment.
            Basis basis = new Basis(Vector3.Up, Mathf.Pi * 0.5f) * Basis.Identity.Scaled(new Vector3(length, heightScale, 1f));
            return new Transform3D(basis, new Vector3(e.X + lateral, 0f, e.Z + along));
        }
    }

    /// <summary>World transform for a door or window model, whose origin is the middle of its span.</summary>
    /// <param name="lateral">Sideways shift in metres, towards the positive side of the wall line.</param>
    public static Transform3D OpeningTransform(EdgePos start, int spanTiles, bool flipped, float lateral = 0f)
    {
        float half = spanTiles * 0.5f;
        float angle = (start.Axis == EdgeAxis.X ? 0f : Mathf.Pi * 0.5f) + (flipped ? Mathf.Pi : 0f);
        Vector3 origin = start.Axis == EdgeAxis.X
            ? new Vector3(start.X + half, 0f, start.Z + lateral)
            : new Vector3(start.X + lateral, 0f, start.Z + half);
        return new Transform3D(new Basis(Vector3.Up, angle), origin);
    }

    /// <summary>
    /// The first edge of an opening of the given span so that the opening is centred as closely as possible
    /// on the cursor, on the wall line nearest to it.
    /// </summary>
    public static EdgePos OpeningStartNear(Vector3 world, int spanTiles)
    {
        EdgePos nearest = NearestEdge(world);
        float along = nearest.Axis == EdgeAxis.X ? world.X : world.Z;
        int start = Mathf.RoundToInt(along - spanTiles * 0.5f);
        return nearest.Axis == EdgeAxis.X ? new EdgePos(start, nearest.Z, EdgeAxis.X) : new EdgePos(nearest.X, start, EdgeAxis.Z);
    }

    /// <summary>Ray against an axis-aligned box. Returns the distance along the ray, or null if it misses.</summary>
    public static float? RayBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max)
    {
        float tMin = 0f, tMax = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = origin[axis], d = direction[axis];
            if (Math.Abs(d) < 1e-8f)
            {
                if (o < min[axis] || o > max[axis]) return null;
                continue;
            }

            float t1 = (min[axis] - o) / d, t2 = (max[axis] - o) / d;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = Math.Max(tMin, t1);
            tMax = Math.Min(tMax, t2);
            if (tMin > tMax) return null;
        }

        return tMin;
    }
}
