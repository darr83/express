using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Customers;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws every customer as a walking figure in their own clothes, skin and hair colour, with a basket
/// on their arm for a small shop or a trolley to push for a big one, filling up as they go round. A few
/// MultiMeshes cover the whole crowd, so hundreds of people cost a handful of draw calls.
/// </summary>
public partial class CustomerView : Node3D
{
    private static readonly Color[] Clothes =
    {
        new("#3b6ea5"), new("#a54a3b"), new("#4f8a55"), new("#8a6d3b"), new("#6b4f8a"), new("#3b8a85"),
        new("#c27c2c"), new("#5a5f6b"), new("#a53b72"), new("#2f4858"), new("#7a8f3b"), new("#b0a08a"),
    };

    private static readonly Color[] PackColours =
    {
        new("#c9202c"), new("#f0c13a"), new("#2f7fc0"), new("#f4f1ea"), new("#3f8f45"), new("#e07a1a"), new("#7a4a2a"), new("#d9d2bd"),
    };

    private MultiMesh _bodies = null!;
    private const int ShoppingShown = 6;
    private readonly Gait _gait = new();
    private readonly Dictionary<int, Vector2> _nudges = new();
    private readonly Dictionary<(int, int), List<int>> _cells = new();
    private readonly List<Vector2> _places = new(), _crowd = new();
    private MultiMesh _baskets = null!;
    private MultiMesh _trolleys = null!;
    private MultiMesh _shopping = null!;
    private readonly Dictionary<int, float> _aside = new();
    private MeshInstance3D _marker = null!;
    private Simulation? _sim;

    /// <summary>The customer with the marker under their feet, or 0.</summary>
    public int HighlightedId { get; set; }

    public override void _Ready()
    {
        _bodies = PersonFigure.AddCrowd(this, "Bodies");
        _baskets = Add("Baskets", ModelMesh.Load("res://Assets/Models/Props/shopping_basket.glb"));
        _trolleys = Add("Trolleys", ModelMesh.Load("res://Assets/Models/Props/shopping_trolley.glb"));
        var goods = new BoxMesh { Size = Vector3.One };
        goods.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.5f });
        _shopping = Add("Shopping", goods, true);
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

    private MultiMesh Add(string name, Mesh mesh, bool colours = false)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colours, Mesh = mesh };
        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multi,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            // People move every frame; a huge fixed box saves recomputing bounds.
            CustomAabb = new Aabb(new Vector3(-10, -1, -10), new Vector3(420, 6, 420)),
        });
        return multi;
    }

    public void Bind(Simulation sim)
    {
        _sim = sim;
        HighlightedId = 0;
        _aside.Clear();
        _nudges.Clear();
    }

    /// <summary>
    /// Eases people who are standing on top of one another apart, by up to a step. The simulation lets them share
    /// a spot; this only changes where they are drawn, and settles smoothly so nobody jumps.
    /// </summary>
    private void Spread(float delta)
    {
        var customers = _sim!.Customers.Customers;
        _places.Clear();
        _crowd.Clear();
        foreach (List<int> cell in _cells.Values) cell.Clear();
        foreach (Customer c in customers)
        {
            _nudges.TryGetValue(c.Id, out Vector2 nudge);
            _crowd.Add(nudge);
            Vector3 at = PositionOf(c);
            var place = new Vector2(at.X, at.Z) + nudge;
            (int, int) key = ((int)place.X, (int)place.Y);
            if (!_cells.TryGetValue(key, out List<int>? cell)) _cells[key] = cell = new List<int>();
            cell.Add(_places.Count);
            _places.Add(place);
        }

        const float apart = 0.52f, most = 0.42f;
        float ease = Mathf.Min(1f, delta * 5f);
        _nudges.Clear();
        for (int i = 0; i < customers.Count; i++)
        {
            Vector2 push = Vector2.Zero;
            Vector2 me = _places[i];
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!_cells.TryGetValue(((int)me.X + dx, (int)me.Y + dz), out List<int>? cell)) continue;
                    foreach (int j in cell)
                    {
                        if (j == i) continue;
                        Vector2 away = me - _places[j];
                        float distance = away.Length();
                        if (distance >= apart) continue;
                        push += (distance > 0.01f ? away / distance : Vector2.Right.Rotated(i)) * (apart - distance);
                    }
                }

            // Drift back to the true position when there is room again.
            Vector2 nudge = _crowd[i] + (push * 1.2f - _crowd[i] * 0.35f) * ease;
            _nudges[customers[i].Id] = nudge.LimitLength(most);
        }
    }

    /// <summary>Where a customer is being drawn at the moment.</summary>
    private Vector3 DrawnAt(Customer c)
    {
        Vector3 at = PositionOf(c);
        return _nudges.TryGetValue(c.Id, out Vector2 nudge) ? at + new Vector3(nudge.X, 0, nudge.Y) : at;
    }

    /// <summary>Where a customer stands: their place on the walking grid, nudged a little so people sharing a spot do not merge.</summary>
    public static Vector3 PositionOf(Customer c)
    {
        uint h = (uint)c.Id * 2654435761u;
        float angle = (h & 0xffff) / 65535f * Mathf.Tau;
        float radius = c.State is CustomerState.Queueing or CustomerState.Paying ? 0.05f : 0.16f;
        return new Vector3(c.X + Mathf.Cos(angle) * radius, 0f, c.Z + Mathf.Sin(angle) * radius);
    }

    /// <summary>True for somebody doing a big enough shop to take a trolley.</summary>
    public static bool HasTrolley(Customer c) => c.ListLength >= 9 || c.UnitsBought >= 12;

    /// <summary>How many trolleys and baskets were drawn last frame (for automated tests).</summary>
    public (int Trolleys, int Baskets) Drawn { get; private set; }

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        var customers = _sim.Customers.Customers;
        int count = customers.Count;
        Ensure(_bodies, count);
        if (_sim.Clock.Speed != 0) Spread((float)delta);
        _gait.BeginFrame();
        Ensure(_baskets, count);
        Ensure(_trolleys, count);
        Ensure(_shopping, count * ShoppingShown);
        if (_aside.Count > count * 2 + 64) _aside.Clear();

        int baskets = 0, trolleys = 0, shopping = 0;
        bool marked = false;
        for (int i = 0; i < count; i++)
        {
            Customer c = customers[i];
            Vector3 at = DrawnAt(c);
            float yaw = Mathf.Atan2(c.DirX, c.DirZ);
            var basis = new Basis(Vector3.Up, yaw);
            uint h = (uint)c.Id * 2246822519u;
            (int hair, PersonFigure.Extras extras) = PersonFigure.Look((uint)c.Id);
            bool trolley = HasTrolley(c), basket = !trolley && c.BasketUnits > 0;
            // In a queue the trolley is drawn in beside its owner, because people stand closer than it is long.
            float aside = 0f;
            if (trolley)
            {
                _aside.TryGetValue(c.Id, out aside);
                _aside[c.Id] = aside = Mathf.MoveToward(aside, c.State is CustomerState.Queueing or CustomerState.Paying ? 1f : 0f, (float)delta * 2f);
            }

            PersonFigure.Pose pose = trolley && aside < 0.5f ? PersonFigure.Pose.PushingTrolley : basket ? PersonFigure.Pose.HoldingBasket : PersonFigure.Pose.Walking;
            _bodies.SetInstanceTransform(i, new Transform3D(PersonFigure.Build(yaw, h), at));
            _bodies.SetInstanceColor(i, PersonFigure.Top(Clothes[h % (uint)Clothes.Length], longSleeves: (h >> 13 & 1) == 0));
            _bodies.SetInstanceCustomData(i, PersonFigure.Custom(
                PersonFigure.Trousers[(h >> 4) % (uint)PersonFigure.Trousers.Length],
                PersonFigure.Skin[(h >> 8) % (uint)PersonFigure.Skin.Length],
                PersonFigure.Hair[(h >> 16) % (uint)PersonFigure.Hair.Length],
                _gait.Advance(c.Id, at, (float)delta), pose, hair, extras));

            Vector3 load = at;
            if (trolley)
            {
                Vector3 place = at + basis * new Vector3(0.52f * aside, 0, 0.36f - 0.10f * aside);
                _trolleys.SetInstanceTransform(trolleys++, new Transform3D(basis, place));
                load = place + basis * new Vector3(0, 0.58f, 0.48f);
            }
            else if (basket)
            {
                Vector3 hand = at + basis * new Vector3(0.27f, 0.86f, 0.06f);
                _baskets.SetInstanceTransform(baskets++, new Transform3D(basis, hand));
                load = hand + new Vector3(0, -0.28f, 0);
            }

            int packs = trolley || basket ? Math.Min(ShoppingShown, trolley ? (c.BasketUnits + 1) / 2 : c.BasketUnits) : 0;
            for (int k = 0; k < packs; k++)
            {
                uint g = (h ^ (uint)k * 2654435761u) * 2246822519u;
                float size = trolley ? 1f : 0.55f;
                var pack = new Vector3(0.12f + (g & 15) / 15f * 0.08f, 0.14f + (g >> 4 & 15) / 15f * 0.14f, 0.12f + (g >> 8 & 15) / 15f * 0.10f) * size;
                var spot = new Vector3(((k % 2) - 0.5f) * 0.20f, 0, ((k / 2) - 1) * 0.21f) * (trolley ? 1f : 0.5f);
                _shopping.SetInstanceTransform(shopping, new Transform3D(basis * Basis.FromScale(pack), load + basis * spot + new Vector3(0, pack.Y * 0.5f, 0)));
                _shopping.SetInstanceColor(shopping++, PackColours[g >> 12 & 7].SrgbToLinear());
            }

            if (c.Id != HighlightedId) continue;
            marked = true;
            _marker.Position = at + new Vector3(0, 0.04f, 0);
        }

        _bodies.VisibleInstanceCount = count;
        _baskets.VisibleInstanceCount = baskets;
        _trolleys.VisibleInstanceCount = trolleys;
        _shopping.VisibleInstanceCount = shopping;
        Drawn = (trolleys, baskets);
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
            Vector3 at = DrawnAt(c);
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
