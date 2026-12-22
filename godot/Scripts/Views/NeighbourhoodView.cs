using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;

namespace SupermarketTycoon.Views;

/// <summary>
/// The town around the plot: a street on every side, houses with gardens and hedges, trees, street lamps and
/// passing traffic. It is scenery only: nothing in the simulation knows about it. Everything still is laid
/// out afresh when the plot changes size, from the same distances as Assets/Shaders/surroundings.gdshader.
/// </summary>
public partial class NeighbourhoodView : Node3D
{
    /// <summary>Middle of the lane next to the plot and of the lane across the road, in metres beyond the plot.</summary>
    public const float NearLane = 2.3f, FarLane = 5.9f;
    private const float PathEnd = 9.8f;
    private const float StreetLength = 95f;

    private static readonly string[] CarModels = { "car_hatch", "car_saloon", "car_estate", "van" };

    /// <summary>Paint colours of the town's cars.</summary>
    public static readonly Color[] Paint =
    {
        new("#d8dadc"), new("#1b1d21"), new("#7d8288"), new("#1f4c8a"), new("#9c1f24"), new("#3f4650"), new("#f2f2ee"), new("#2c5a48"), new("#b9b1a0"), new("#5a87a8"),
    };

    private sealed class Car
    {
        public Node3D Node = null!;
        public float Along, Speed;
        public bool FarSide;
    }

    private readonly List<Car> _traffic = new();
    private readonly List<OmniLight3D> _lampLights = new();
    private readonly Dictionary<string, Mesh> _meshes = new();
    private Node3D _still = null!;
    private Node3D _moving = null!;
    private MeshInstance3D _land = null!;
    private ShaderMaterial _landMaterial = null!;
    private StandardMaterial3D? _windows, _lampHeads;
    private Simulation? _sim;
    private float _width, _depth;
    private float _night = -1f;

    public override void _Ready()
    {
        _landMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/surroundings.gdshader") };
        _land = new MeshInstance3D
        {
            Name = "Land", Mesh = new PlaneMesh { Size = new Vector2(2000, 2000) }, MaterialOverride = _landMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_land);
        _still = new Node3D { Name = "Still" };
        AddChild(_still);
        _moving = new Node3D { Name = "Traffic" };
        AddChild(_moving);
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        float w = sim.Building.WidthTiles, d = sim.Building.DepthTiles;
        if (w == _width && d == _depth) return;
        (_width, _depth) = (w, d);
        _landMaterial.SetShaderParameter("plot", new Vector2(w, d));
        _land.Position = new Vector3(w * 0.5f, -0.05f, d * 0.5f);
        LayOut();
    }

    private Mesh Model(string path)
    {
        if (_meshes.TryGetValue(path, out Mesh? mesh)) return mesh;
        mesh = ModelMesh.Load($"res://Assets/Models/{path}.glb");
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            if (mesh.SurfaceGetMaterial(i) is not StandardMaterial3D material) continue;
            // One copy of each glowing material, shared by every model, so the whole town lights up together.
            if (material.ResourceName == "M_HouseWindow") mesh.SurfaceSetMaterial(i, _windows ??= Glowing(material, new Color("#ffc873")));
            if (material.ResourceName == "M_LampHead") mesh.SurfaceSetMaterial(i, _lampHeads ??= Glowing(material, new Color("#ffd9a0")));
        }

        return _meshes[path] = mesh;
    }

    private static StandardMaterial3D Glowing(StandardMaterial3D from, Color light)
    {
        var copy = (StandardMaterial3D)from.Duplicate();
        copy.EmissionEnabled = true;
        copy.Emission = light;
        copy.EmissionEnergyMultiplier = 0f;
        return copy;
    }

    private void LayOut()
    {
        foreach (Node child in _still.GetChildren()) child.QueueFree();
        _lampLights.Clear();
        var places = new Dictionary<string, List<Transform3D>>();
        void Put(string model, float x, float z, float yaw, float size = 1f)
        {
            if (!places.TryGetValue(model, out List<Transform3D>? list)) places[model] = list = new List<Transform3D>();
            list.Add(new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * size), new Vector3(x, -0.05f, z)));
        }

        var random = new Random(20270104);
        float R(float low, float high) => low + (float)random.NextDouble() * (high - low);
        string[] trees = { "Nature/tree_oak", "Nature/tree_round", "Nature/tree_birch", "Nature/tree_round", "Nature/tree_pine" };

        // Four sides, each worked out as distance beyond the plot (out) and position along the street.
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side < 2;
            float length = alongX ? _width : _depth;
            // Facing back towards the plot: models look along +Z.
            float yaw = side switch { 0 => 0f, 1 => Mathf.Pi, 2 => Mathf.Pi / 2, _ => -Mathf.Pi / 2 };
            int here = side;
            Vector2 At(float along, float beyond) => here switch
            {
                0 => new Vector2(along, -beyond),
                1 => new Vector2(along, _depth + beyond),
                2 => new Vector2(-beyond, along),
                _ => new Vector2(_width + beyond, along),
            };

            for (float a = -StreetLength * 0.75f; a < length + StreetLength * 0.75f; a += 15.5f)
            {
                // Leave the junctions clear, and the corner blocks to the streets that run along X.
                bool corner = a > -18f && a < -1f || a > length + 1f && a < length + 18f;
                bool block = a < -1f || a > length + 1f;
                if (corner || block && !alongX) continue;
                Vector2 p = At(a, PathEnd + 9.5f);
                bool semi = random.Next(5) < 3;
                Put(semi ? "Nature/house_semi" : "Nature/house_detached", p.X, p.Y, yaw);
                // Front hedge with a gap for the path, a tree or bushes in the garden, and trees behind.
                for (float h = -6.6f; h <= 6.7f; h += 2.0f)
                {
                    if (Mathf.Abs(h) < 1.2f) continue;
                    Vector2 q = At(a + h, PathEnd + 0.7f);
                    Put("Nature/hedge", q.X, q.Y, yaw);
                }

                Vector2 bush = At(a + R(3.5f, 5.5f) * (random.Next(2) * 2 - 1), PathEnd + R(2.6f, 3.6f));
                Put("Nature/bush", bush.X, bush.Y, R(0, 6), R(0.8f, 1.2f));
                Vector2 garden = At(a + 7.75f, PathEnd + R(8f, 13f));
                Put(trees[random.Next(trees.Length)], garden.X, garden.Y, R(0, 6), R(0.8f, 1.05f));
                for (int k = 0; k < 2; k++)
                {
                    Vector2 back = At(a + R(-7f, 7f), PathEnd + R(19f, 24f));
                    Put(trees[random.Next(trees.Length)], back.X, back.Y, R(0, 6), R(0.9f, 1.25f));
                }
            }

            // Woodland beyond the houses.
            for (int i = 0; i < 46; i++)
            {
                Vector2 p = At(R(-StreetLength, length + StreetLength), PathEnd + R(27f, 75f));
                if (InStreet(p)) continue;
                Put(trees[random.Next(trees.Length)], p.X, p.Y, R(0, 6), R(0.9f, 1.4f));
            }

            // Street lamps on the far pavement, their arms over the road.
            for (float a = 6f; a < length; a += 18f)
            {
                Vector2 p = At(a, PathEnd - 1.6f);
                Put("Nature/street_lamp", p.X, p.Y, yaw);
                Vector2 under = At(a, PathEnd - 2.9f);
                var light = new OmniLight3D
                {
                    Position = new Vector3(under.X, 4.9f, under.Y), LightColor = new Color("#ffcf94"), OmniRange = 11f, OmniAttenuation = 1.1f, LightEnergy = 0f, Visible = false,
                    LightSpecular = 0.2f,
                };
                _lampLights.Add(light);
                _still.AddChild(light);
            }

            // A few cars parked by the far kerb of the side streets.
            if (alongX) continue;
            for (float a = 5f; a < length - 4f; a += 6.2f)
                if (random.Next(3) == 0)
                {
                    Vector2 p = At(a, FarLane + 0.6f);
                    AddStill(CarModels[random.Next(3)], new Vector3(p.X, -0.05f, p.Y), random.Next(2) == 0 ? 0 : Mathf.Pi, Paint[random.Next(Paint.Length)]);
                }
        }

        foreach ((string model, List<Transform3D> list) in places)
        {
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Model(model), InstanceCount = list.Count };
            for (int i = 0; i < list.Count; i++) multi.SetInstanceTransform(i, list[i]);
            _still.AddChild(new MultiMeshInstance3D { Name = model.Replace('/', '_'), Multimesh = multi });
        }

        StartTraffic(random);
        _night = -1f;
    }

    private bool InStreet(Vector2 p)
    {
        float x = Mathf.Max(-p.X, p.X - _width), z = Mathf.Max(-p.Y, p.Y - _depth);
        return x > -3f && x < PathEnd + 3f || z > -3f && z < PathEnd + 3f;
    }

    /// <summary>A car model in the given colour, looking along +Z.</summary>
    public Node3D MakeCar(string model, Color paint)
    {
        Mesh mesh = Model($"Vehicles/{model}");
        var node = new MeshInstance3D { Mesh = mesh };
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
            if (mesh.SurfaceGetMaterial(i) is StandardMaterial3D { ResourceName: "M_CarPaint" } original)
            {
                var own = (StandardMaterial3D)original.Duplicate();
                own.AlbedoColor = paint;
                own.ClearcoatEnabled = true;
                own.Clearcoat = 0.6f;
                node.SetSurfaceOverrideMaterial(i, own);
            }

        return node;
    }

    private void AddStill(string model, Vector3 at, float yaw, Color paint)
    {
        Node3D car = MakeCar(model, paint);
        car.Position = at;
        car.Rotation = new Vector3(0, yaw, 0);
        _still.AddChild(car);
    }

    /// <summary>Traffic keeps to the streets in front of and behind the plot, on the side away from the lorry's.</summary>
    private void StartTraffic(Random random)
    {
        foreach (Car car in _traffic) car.Node.QueueFree();
        _traffic.Clear();
        float length = _width + 2 * StreetLength;
        for (int i = 0; i < 8; i++)
        {
            Node3D node = MakeCar(CarModels[random.Next(CarModels.Length)], Paint[random.Next(Paint.Length)]);
            _moving.AddChild(node);
            _traffic.Add(new Car { Node = node, FarSide = i % 2 == 0, Along = (i / 2 + (float)random.NextDouble() * 0.6f) * length / 4f, Speed = 8.4f });
        }
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        // Traffic stops with the clock and hurries a little, but not absurdly, when time runs fast.
        float pace = _sim.Clock.Speed == 0 ? 0f : 1f + 0.25f * (_sim.Clock.Speed - 1);
        int hour = _sim.Clock.Hour;
        int wanted = hour is >= 7 and < 20 ? 8 : hour is >= 5 and < 23 ? 4 : 1;
        float length = _width + 2 * StreetLength;
        for (int i = 0; i < _traffic.Count; i++)
        {
            Car car = _traffic[i];
            car.Along += car.Speed * pace * (float)delta;
            if (car.Along > length)
            {
                car.Along -= length;
                car.Node.Visible = i < wanted;
            }

            if (i >= wanted && car.Along < 2f) car.Node.Visible = false;
            // Keeping left: west along the far lane in front of the store, east along the one behind it.
            float x = car.FarSide ? _width + StreetLength - car.Along : car.Along - StreetLength;
            float z = car.FarSide ? _depth + FarLane : -FarLane;
            car.Node.Position = new Vector3(x, -0.05f, z);
            car.Node.Rotation = new Vector3(0, car.FarSide ? -Mathf.Pi / 2 : Mathf.Pi / 2, 0);
        }
    }

    /// <summary>Lights the windows and street lamps: 0 by day, 1 at night.</summary>
    public void SetNight(float night)
    {
        if (Mathf.Abs(night - _night) < 0.01f) return;
        _night = night;
        if (_windows is not null) _windows.EmissionEnergyMultiplier = night * 1.1f;
        if (_lampHeads is not null) _lampHeads.EmissionEnergyMultiplier = night * 4f;
        foreach (OmniLight3D light in _lampLights)
        {
            light.LightEnergy = night * 2.2f;
            light.Visible = night > 0.02f;
        }
    }
}
