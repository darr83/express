using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Views;

/// <summary>
/// Marks out parking bays wherever the player has painted a car park zone, and fills them with customers'
/// cars: roughly one for every two people in the store. Cars turn in from the street when the bays are
/// beside one, and leave the same way.
/// </summary>
public partial class CarParkView : Node3D
{
    private const float BayWidth = 2.5f, BayDepth = 5f, Aisle = 6f;
    private const int MaxCars = 120;

    private sealed class Bay
    {
        public Vector3 Centre;
        public float Yaw;           // the way a parked car faces
        public Vector3? Street;     // where on the street to turn in, when the bay backs on to one
        public Node3D? Car;
        public float Progress;      // 0 on the street, 1 parked
        public bool Leaving;
        public bool Walkway;        // people cut across it on foot, so it is kept clear
    }

    private readonly List<Bay> _bays = new();
    private readonly Random _random = new(77);
    private NeighbourhoodView _town = null!;
    private MultiMesh _lines = null!;
    private Simulation? _sim;
    private bool _dirty;

    /// <summary>How many bays are marked out, and how many have a car in or on its way (for automated tests).</summary>
    public (int Bays, int Cars) Count
    {
        get
        {
            int cars = 0;
            foreach (Bay bay in _bays)
                if (bay.Car is not null) cars++;
            return (_bays.Count, cars);
        }
    }

    public void Setup(NeighbourhoodView town) => _town = town;

    public override void _Ready()
    {
        var paint = new StandardMaterial3D { AlbedoColor = new Color("#d9d9d2"), Roughness = 0.9f };
        _lines = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = Vector3.One, Material = paint } };
        AddChild(new MultiMeshInstance3D { Name = "BayLines", Multimesh = _lines, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Bind(Simulation sim)
    {
        Unsubscribe();
        _sim = sim;
        sim.Building.ZoneChanged += OnChanged;
        sim.Building.ObjectAdded += OnObject;
        sim.Building.ObjectRemoved += OnObject;
        sim.Building.ObjectMoved += OnMoved;
        _dirty = true;
        foreach (Bay bay in _bays) bay.Car?.QueueFree();
        _bays.Clear();
    }

    public override void _ExitTree() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_sim is null) return;
        _sim.Building.ZoneChanged -= OnChanged;
        _sim.Building.ObjectAdded -= OnObject;
        _sim.Building.ObjectRemoved -= OnObject;
        _sim.Building.ObjectMoved -= OnMoved;
    }

    private void OnChanged(TileRect _) => _dirty = true;
    private void OnObject(PlacedObject _) => _dirty = true;
    private void OnMoved(PlacedObject _, PlacedObject __) => _dirty = true;

    private void MarkOut(BuildingModel b)
    {
        foreach (Bay bay in _bays) bay.Car?.QueueFree();
        _bays.Clear();
        var lines = new List<Transform3D>();
        foreach (TileRect area in Areas(b)) Fill(b, area, lines);
        _lines.InstanceCount = lines.Count;
        for (int i = 0; i < lines.Count; i++) _lines.SetInstanceTransform(i, lines[i]);

        KeepWalkwaysClear();
        // Whoever is already shopping has already parked.
        for (int i = Wanted(); i > 0; i--)
            if (FreeBay() is { } bay) Arrive(bay, parked: true);
    }

    /// <summary>Splits the car park zones into rectangles, largest strips first.</summary>
    private static List<TileRect> Areas(BuildingModel b)
    {
        var areas = new List<TileRect>();
        var used = new HashSet<TilePos>();
        bool Free(int x, int z) => b.GetZone(new TilePos(x, z)) == ZoneType.CarPark && !b.HasIndoorFloor(new TilePos(x, z)) && !used.Contains(new TilePos(x, z));
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
            {
                if (!Free(x, z)) continue;
                int w = 1, d = 1;
                while (Free(x + w, z)) w++;
                bool Row(int row)
                {
                    for (int i = 0; i < w; i++)
                        if (!Free(x + i, row)) return false;
                    return true;
                }

                while (Row(z + d)) d++;
                for (int j = 0; j < d; j++)
                    for (int i = 0; i < w; i++) used.Add(new TilePos(x + i, z + j));
                areas.Add(new TileRect(x, z, w, d));
            }

        return areas;
    }

    /// <summary>Rows of bays along the longer side, with 6 m aisles between pairs of rows.</summary>
    private void Fill(BuildingModel b, TileRect area, List<Transform3D> lines)
    {
        bool alongX = area.W >= area.D;
        float length = alongX ? area.W : area.D, across = alongX ? area.D : area.W;
        int perRow = (int)(length / BayWidth);
        if (perRow < 1 || across < BayDepth) return;
        float start = (length - perRow * BayWidth) * 0.5f;

        float streetHigh = (alongX ? b.DepthTiles - area.Z : b.WidthTiles - area.X) - across, streetLow = alongX ? area.Z : area.X;
        bool single = across < BayDepth * 2 + Aisle;
        for (int row = 0; _bays.Count < MaxCars; row++)
        {
            // Rows come in pairs that share an aisle: the first opens towards it, the second faces back.
            float edge = row / 2 * (2 * BayDepth + Aisle) + (row % 2 == 0 ? 0f : BayDepth + Aisle);
            bool opensHigh = row % 2 == 0;
            Vector3? street = null;
            if (single)
            {
                // A single row opens on to the nearest street.
                if (row > 0) break;
                opensHigh = streetHigh <= streetLow;
                edge = opensHigh ? across - BayDepth : 0f;
                if (alongX && Mathf.Min(streetHigh, streetLow) <= 4)
                    street = new Vector3(0, 0, opensHigh ? b.DepthTiles + NeighbourhoodView.NearLane : -NeighbourhoodView.NearLane);
            }

            if (edge + BayDepth > across + 0.01f) break;
            for (int i = 0; i <= perRow; i++) Line(lines, area, alongX, start + i * BayWidth, edge + BayDepth * 0.5f, 0.10f, BayDepth);
            // Cars are parked nose in, away from the aisle.
            float yaw = alongX ? (opensHigh ? Mathf.Pi : 0f) : (opensHigh ? -Mathf.Pi / 2 : Mathf.Pi / 2);
            for (int i = 0; i < perRow; i++)
            {
                (float x, float z) = Place(area, alongX, start + (i + 0.5f) * BayWidth, edge + BayDepth * 0.5f);
                if (Blocked(b, x, z, alongX)) continue;
                _bays.Add(new Bay { Centre = new Vector3(x, 0.01f, z), Yaw = yaw, Street = street is { } s ? new Vector3(x, 0, s.Z) : null });
            }
        }
    }

    private static (float X, float Z) Place(TileRect area, bool alongX, float along, float across) =>
        alongX ? (area.X + along, area.Z + across) : (area.X + across, area.Z + along);

    private static void Line(List<Transform3D> lines, TileRect area, bool alongX, float along, float across, float width, float length)
    {
        (float x, float z) = Place(area, alongX, along, across);
        var size = alongX ? new Vector3(width, 0.006f, length) : new Vector3(length, 0.006f, width);
        lines.Add(new Transform3D(Basis.FromScale(size), new Vector3(x, 0.006f, z)));
    }

    /// <summary>True when something the player has placed stands in the bay.</summary>
    private static bool Blocked(BuildingModel b, float x, float z, bool alongX)
    {
        float hw = (alongX ? BayWidth : BayDepth) * 0.5f - 0.2f, hd = (alongX ? BayDepth : BayWidth) * 0.5f - 0.2f;
        foreach (PlacedObject o in b.Objects.Values)
        {
            CellRect r = b.FootprintOf(o);
            const float c = GridConstants.CellSize;
            if (r.X * c < x + hw && r.MaxX * c > x - hw && r.Z * c < z + hd && r.MaxZ * c > z - hd) return true;
        }

        return false;
    }

    private int Wanted() => Math.Min(_bays.Count(b => !b.Walkway), (_sim!.Customers.Customers.Count + 1) / 2);

    private Bay? FreeBay()
    {
        int free = 0;
        foreach (Bay bay in _bays)
            if (bay.Car is null && !bay.Walkway) free++;
        if (free == 0) return null;
        int pick = _random.Next(free);
        foreach (Bay bay in _bays)
            if (bay.Car is null && !bay.Walkway && pick-- == 0) return bay;
        return null;
    }

    /// <summary>A bay that shoppers walk through is not used for parking, so nobody walks through a car.</summary>
    private void KeepWalkwaysClear()
    {
        foreach (Core.Customers.Customer c in _sim!.Customers.Customers)
            foreach (Bay bay in _bays)
            {
                if (bay.Walkway) continue;
                bool across = Mathf.Abs(Mathf.Sin(bay.Yaw)) > 0.5f;
                float dx = Mathf.Abs(c.X - bay.Centre.X), dz = Mathf.Abs(c.Z - bay.Centre.Z);
                if ((across ? dz : dx) > 1.05f || (across ? dx : dz) > 2.4f) continue;
                bay.Walkway = true;
                bay.Car?.QueueFree();
                bay.Car = null;
                break;
            }
    }

    private void Arrive(Bay bay, bool parked)
    {
        string[] models = { "car_hatch", "car_saloon", "car_estate", "car_hatch" };
        bay.Car = _town.MakeCar(models[_random.Next(models.Length)], NeighbourhoodView.Paint[_random.Next(NeighbourhoodView.Paint.Length)]);
        bay.Progress = parked ? 1f : 0f;
        bay.Leaving = false;
        AddChild(bay.Car);
        Pose(bay);
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        if (_dirty)
        {
            _dirty = false;
            MarkOut(_sim.Building);
        }

        if (_bays.Count == 0 || _sim.Clock.Speed == 0) return;
        KeepWalkwaysClear();
        float step = (float)delta * (1f + 0.4f * (_sim.Clock.Speed - 1));
        int here = 0;
        bool turning = false;
        foreach (Bay bay in _bays)
        {
            if (bay.Car is null) continue;
            if (!bay.Leaving) here++;
            bool moving = bay.Leaving || bay.Progress < 1f;
            if (!moving) continue;
            turning = true;
            bay.Progress = Mathf.MoveToward(bay.Progress, bay.Leaving ? 0f : 1f, step / (bay.Street is null ? 1.2f : 7f));
            if (bay.Leaving && bay.Progress <= 0f)
            {
                bay.Car.QueueFree();
                bay.Car = null;
                continue;
            }

            Pose(bay);
        }

        // One car manoeuvres at a time, so they never drive through each other.
        if (turning) return;
        int wanted = Wanted();
        if (here < wanted && FreeBay() is { } free) Arrive(free, parked: false);
        else if (here > wanted)
        {
            int pick = _random.Next(here);
            foreach (Bay bay in _bays)
                if (bay.Car is not null && !bay.Leaving && pick-- == 0) bay.Leaving = true;
        }
    }

    /// <summary>
    /// Puts a car where it should be. From the street it comes along the near lane, turns, and pulls straight in;
    /// leaving, it backs out and drives on. A bay with no street beside it just fades up.
    /// </summary>
    private static void Pose(Bay bay)
    {
        Node3D car = bay.Car!;
        if (bay.Street is not { } street)
        {
            car.Scale = Vector3.One * Mathf.Max(0.05f, Mathf.SmoothStep(0f, 1f, bay.Progress));
            car.Position = bay.Centre;
            car.Rotation = new Vector3(0, bay.Yaw, 0);
            return;
        }

        const float approach = 55f, radius = 3.4f;
        float inward = Mathf.Sign(bay.Centre.Z - street.Z);              // from the street towards the bay
        float straight = Mathf.Abs(bay.Centre.Z - street.Z) - radius;
        float arc = radius * Mathf.Pi / 2, total = approach + arc + straight;
        // Slow down for the turn and the bay.
        float done = total * (1f - Mathf.Pow(1f - bay.Progress, 1.8f));
        // Traffic keeps left, so the lane beside the plot runs east in front of it and west behind.
        float way = inward > 0 ? -1f : 1f;
        Vector3 at;
        float yaw;
        float roadYaw = way > 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2;
        if (bay.Leaving && done < approach)
        {
            // Having backed out, drive off forwards.
            at = new Vector3(street.X - way * radius + way * (approach - done), 0, street.Z);
            yaw = roadYaw;
        }
        else if (done < approach)
        {
            at = new Vector3(street.X - way * radius - way * (approach - done), 0, street.Z);
            yaw = roadYaw;
        }
        else if (done < approach + arc)
        {
            float t = (done - approach) / arc * Mathf.Pi / 2;
            at = new Vector3(street.X - way * radius + way * radius * Mathf.Sin(t), 0, street.Z + inward * radius * (1f - Mathf.Cos(t)));
            float target = inward > 0 ? 0f : Mathf.Pi;
            yaw = Mathf.LerpAngle(roadYaw, target, t / (Mathf.Pi / 2));
        }
        else
        {
            at = new Vector3(street.X, 0, street.Z + inward * (radius + done - approach - arc));
            yaw = inward > 0 ? 0f : Mathf.Pi;
        }

        car.Scale = Vector3.One;
        car.Position = at + new Vector3(0, 0.01f, 0);
        car.Rotation = new Vector3(0, yaw, 0);
    }
}
