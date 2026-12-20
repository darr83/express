using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Views;

/// <summary>
/// Works out where a wall segment is drawn relative to its grid line.
///
/// In the simulation a wall is simply "on" an edge between two tiles. When it is drawn, a wall with
/// indoor floor on only one side stands wholly on the other side of the line, so it never eats into the room
/// and equipment can stand flush against it. A wall with floor on both sides (a partition) or on
/// neither side is centred on the line. Each end is stretched just far enough to pass through the
/// thickness of any wall meeting it at right angles, which closes corners without gaps or overhangs.
/// </summary>
public static class WallGeometry
{
    private const float T = GridConstants.WallThickness;

    /// <summary>
    /// Sideways shift of the wall from its grid line, in metres towards the positive side of the edge.
    /// </summary>
    public static float LateralOffset(BuildingModel b, EdgePos e)
    {
        bool positive = b.HasIndoorFloor(e.PositiveTile), negative = b.HasIndoorFloor(e.NegativeTile);
        if (positive == negative) return 0f;
        return positive ? -T * 0.5f : T * 0.5f;
    }

    /// <summary>The full drawing transform for the wall on an edge.</summary>
    public static Transform3D Transform(BuildingModel b, EdgePos e, float heightScale = 1f)
    {
        float lateral = LateralOffset(b, e);
        // Corner positions along this wall's axis: the low end and the high end of the edge.
        int x0 = e.X, z0 = e.Z;
        int x1 = e.Axis == EdgeAxis.X ? e.X + 1 : e.X, z1 = e.Axis == EdgeAxis.X ? e.Z : e.Z + 1;
        float start = Mathf.Max(0f, -ReachOfCrossWalls(b, e, x0, z0).Low);
        float end = Mathf.Max(0f, ReachOfCrossWalls(b, e, x1, z1).High);
        return CoordinateMapper.EdgeTransform(e, heightScale, lateral, start, end);
    }

    /// <summary>
    /// How far the walls crossing this wall's line at a grid corner reach along this wall's axis,
    /// measured from the corner: Low is the furthest reach backwards (zero or negative), High forwards.
    /// </summary>
    private static (float Low, float High) ReachOfCrossWalls(BuildingModel b, EdgePos e, int cornerX, int cornerZ)
    {
        float low = 0f, high = 0f;
        // The two perpendicular edges that touch the corner.
        EdgePos first = e.Axis == EdgeAxis.X ? new EdgePos(cornerX, cornerZ - 1, EdgeAxis.Z) : new EdgePos(cornerX - 1, cornerZ, EdgeAxis.X);
        EdgePos second = e.Axis == EdgeAxis.X ? new EdgePos(cornerX, cornerZ, EdgeAxis.Z) : new EdgePos(cornerX, cornerZ, EdgeAxis.X);
        foreach (EdgePos cross in new[] { first, second })
        {
            if (!b.HasWall(cross)) continue;
            float centre = LateralOffset(b, cross);   // the cross wall's shift is along this wall's axis
            low = Mathf.Min(low, centre - T * 0.5f);
            high = Mathf.Max(high, centre + T * 0.5f);
        }

        return (low, high);
    }
}
