using System;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Customers;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws every customer as a simple figure: a body in their own colour, a head, and a basket once they
/// are carrying something. Three MultiMeshes cover the whole crowd, so hundreds of people cost three
/// draw calls. The figures are placeholders until the character models arrive.
/// </summary>
public partial class CustomerView : Node3D
{
    private static readonly Color[] Clothes =
    {
        new("#3b6ea5"), new("#a54a3b"), new("#4f8a55"), new("#8a6d3b"), new("#6b4f8a"), new("#3b8a85"),
        new("#c27c2c"), new("#5a5f6b"), new("#a53b72"), new("#2f4858"), new("#7a8f3b"), new("#b0a08a"),
    };

    private static readonly Color[] Skin = { new("#f1c9a5"), new("#e0ac84"), new("#c68a5e"), new("#9a623c"), new("#6e4326"), new("#f5d7bd") };

    private MultiMesh _bodies = null!;
    private MultiMesh _heads = null!;
    private MultiMesh _baskets = null!;
    private MeshInstance3D _marker = null!;
    private Simulation? _sim;

    /// <summary>The customer with the marker under their feet, or 0.</summary>
    public int HighlightedId { get; set; }

    public override void _Ready()
    {
        _bodies = Add("Bodies", new CapsuleMesh { Radius = 0.19f, Height = 1.5f, RadialSegments = 10, Rings = 3 }, true);
        _heads = Add("Heads", new SphereMesh { Radius = 0.135f, Height = 0.27f, RadialSegments = 10, Rings = 5 }, true);
        _baskets = Add("Baskets", new BoxMesh { Size = new Vector3(0.34f, 0.2f, 0.24f) }, false);
        _marker = new MeshInstance3D
        {
            Name = "Marker",
            Mesh = new TorusMesh { InnerRadius = 0.32f, OuterRadius = 0.42f, Rings = 24, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#ffd866"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_marker);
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
            // People move every frame; a huge fixed box saves recomputing bounds.
            CustomAabb = new Aabb(new Vector3(-10, -1, -10), new Vector3(420, 6, 420)),
        });
        return multi;
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        HighlightedId = 0;
    }

    /// <summary>Where a customer is drawn: their place on the walking grid, nudged a little so people sharing a spot do not merge.</summary>
    public static Vector3 PositionOf(Customer c)
    {
        uint h = (uint)c.Id * 2654435761u;
        float angle = (h & 0xffff) / 65535f * Mathf.Tau;
        float radius = c.State is CustomerState.Queueing or CustomerState.Paying ? 0.05f : 0.16f;
        return new Vector3(c.X + Mathf.Cos(angle) * radius, 0f, c.Z + Mathf.Sin(angle) * radius);
    }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        var customers = _sim.Customers.Customers;
        int count = customers.Count;
        Ensure(_bodies, count);
        Ensure(_heads, count);
        Ensure(_baskets, count);

        int baskets = 0;
        bool marked = false;
        for (int i = 0; i < count; i++)
        {
            Customer c = customers[i];
            Vector3 at = PositionOf(c);
            float yaw = Mathf.Atan2(c.DirX, c.DirZ);
            var basis = new Basis(Vector3.Up, yaw);
            uint h = (uint)c.Id * 2246822519u;
            _bodies.SetInstanceTransform(i, new Transform3D(basis, at + new Vector3(0, 0.75f, 0)));
            _bodies.SetInstanceColor(i, Clothes[h % (uint)Clothes.Length].SrgbToLinear());
            _heads.SetInstanceTransform(i, new Transform3D(basis, at + new Vector3(0, 1.6f, 0)));
            _heads.SetInstanceColor(i, Skin[(h >> 8) % (uint)Skin.Length].SrgbToLinear());
            if (c.BasketUnits > 0)
            {
                Vector3 hand = at + basis * new Vector3(0.26f, 0.72f, 0.18f);
                _baskets.SetInstanceTransform(baskets, new Transform3D(basis, hand));
                _baskets.SetInstanceColor(baskets, new Color("#2f6fb5").SrgbToLinear());
                baskets++;
            }

            if (c.Id != HighlightedId) continue;
            marked = true;
            _marker.Position = at + new Vector3(0, 0.04f, 0);
        }

        _bodies.VisibleInstanceCount = count;
        _heads.VisibleInstanceCount = count;
        _baskets.VisibleInstanceCount = baskets;
        _marker.Visible = marked;
    }

    private static void Ensure(MultiMesh multi, int count)
    {
        if (multi.InstanceCount >= count) return;
        multi.VisibleInstanceCount = -1;
        multi.InstanceCount = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(count, 64));
    }

    /// <summary>The customer drawn nearest a screen position, within a few pixels of their body. Null if none.</summary>
    public Customer? Pick(Camera3D camera, Vector2 screen, float maxPixels = 26f)
    {
        if (_sim is null) return null;
        Customer? best = null;
        float bestDistance = maxPixels;
        foreach (Customer c in _sim.Customers.Customers)
        {
            Vector3 at = PositionOf(c);
            // Test against the middle and the head so a click anywhere on the figure counts.
            float d = Mathf.Min(camera.UnprojectPosition(at + new Vector3(0, 0.8f, 0)).DistanceTo(screen),
                camera.UnprojectPosition(at + new Vector3(0, 1.5f, 0)).DistanceTo(screen));
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = c;
        }

        return best;
    }
}
