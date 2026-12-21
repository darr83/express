using System;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Staff;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws the staff who are on the premises. They are the same simple figures as customers but wear a
/// uniform in their job's colour with a pale tabard, so they can be told apart at a glance. Stackers
/// carrying stock hold a cardboard box.
/// </summary>
public partial class StaffView : Node3D
{
    private MultiMesh _bodies = null!;
    private MultiMesh _heads = null!;
    private MultiMesh _tabards = null!;
    private MultiMesh _boxes = null!;
    private Simulation? _sim;

    public static Color UniformOf(StaffRole role) => role switch
    {
        StaffRole.Cashier => new Color("#0f7b6c"),
        StaffRole.ShelfStacker => new Color("#1f3a6e"),
        StaffRole.Cleaner => new Color("#6b6f7a"),
        StaffRole.Manager => new Color("#1c1c22"),
        StaffRole.WarehouseAssistant => new Color("#d9731a"),
        StaffRole.Baker => new Color("#f4f1ea"),
        StaffRole.Butcher => new Color("#a3262e"),
        StaffRole.Fishmonger => new Color("#2b7fb8"),
        StaffRole.DeliAssistant => new Color("#4f8a3c"),
        StaffRole.Security => new Color("#11151c"),
        StaffRole.Maintenance => new Color("#c7a51a"),
        StaffRole.Driver => new Color("#7a4a1e"),
        _ => new Color("#5a3d7a"),
    };

    public override void _Ready()
    {
        _bodies = Add("Bodies", new CapsuleMesh { Radius = 0.19f, Height = 1.5f, RadialSegments = 10, Rings = 3 }, true);
        _heads = Add("Heads", new SphereMesh { Radius = 0.135f, Height = 0.27f, RadialSegments = 10, Rings = 5 }, true);
        _tabards = Add("Tabards", new BoxMesh { Size = new Vector3(0.36f, 0.5f, 0.42f) }, false);
        _boxes = Add("Boxes", new BoxMesh { Size = new Vector3(0.42f, 0.3f, 0.32f) }, false);
    }

    private MultiMesh Add(string name, Mesh mesh, bool shadows)
    {
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.8f });
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multi,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-10, -1, -10), new Vector3(420, 6, 420)),
        });
        return multi;
    }

    public void Bind(Simulation sim) => _sim = sim;

    /// <summary>How many staff were drawn last frame.</summary>
    public int DrawnCount { get; private set; }

    public static bool IsOnPremises(Employee e) => !e.Away && e.State is StaffState.Working or StaffState.OnBreak or StaffState.Leaving or StaffState.Arriving;

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        var team = _sim.Staff.Employees;
        Ensure(_bodies, team.Count);
        Ensure(_heads, team.Count);
        Ensure(_tabards, team.Count);
        Ensure(_boxes, team.Count);

        int shown = 0, boxes = 0;
        foreach (Employee e in team)
        {
            if (!IsOnPremises(e)) continue;
            var at = new Vector3(e.X, 0, e.Z);
            var basis = new Basis(Vector3.Up, Mathf.Atan2(e.DirX, e.DirZ));
            _bodies.SetInstanceTransform(shown, new Transform3D(basis, at + new Vector3(0, 0.75f, 0)));
            _bodies.SetInstanceColor(shown, UniformOf(e.Role).SrgbToLinear());
            _heads.SetInstanceTransform(shown, new Transform3D(basis, at + new Vector3(0, 1.6f, 0)));
            _heads.SetInstanceColor(shown, new Color("#e0ac84").SrgbToLinear());
            _tabards.SetInstanceTransform(shown, new Transform3D(basis, at + new Vector3(0, 1.05f, 0)));
            _tabards.SetInstanceColor(shown, (e.Role == StaffRole.Manager || e.Senior ? new Color("#c9a227") : e.Role == StaffRole.Security ? new Color("#d8e830") : new Color("#f2e9c9")).SrgbToLinear());
            shown++;
            if (e.CarriedUnits <= 0) continue;
            _boxes.SetInstanceTransform(boxes, new Transform3D(basis, at + basis * new Vector3(0, 0.95f, 0.36f)));
            _boxes.SetInstanceColor(boxes, new Color("#b98c56").SrgbToLinear());
            boxes++;
        }

        DrawnCount = shown;
        _bodies.VisibleInstanceCount = shown;
        _heads.VisibleInstanceCount = shown;
        _tabards.VisibleInstanceCount = shown;
        _boxes.VisibleInstanceCount = boxes;
    }

    private static void Ensure(MultiMesh multi, int count)
    {
        if (multi.InstanceCount >= count) return;
        multi.VisibleInstanceCount = -1;
        multi.InstanceCount = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(count, 32));
    }
}
