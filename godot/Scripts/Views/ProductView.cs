using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Definitions;
using SupermarketTycoon.Core.Products;
using SupermarketTycoon.Core.Stock;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws the stock on every shelf as simple packs of the right size and colour: one box for each stack
/// of units, so what you see is exactly what the simulation holds. Each fixture gets one MultiMesh,
/// attached to the fixture's own model so it moves, hides and disappears with it.
/// </summary>
public partial class ProductView : Node
{
    private const string NodeName = "Products";

    private readonly HashSet<int> _dirty = new();
    private readonly List<(Transform3D Transform, Color Color)> _scratch = new();
    private BoxMesh _box = null!;
    private Simulation? _sim;
    private AssetRegistry _assets = null!;
    private ObjectView _objects = null!;

    public override void _Ready()
    {
        _box = new BoxMesh
        {
            Size = Vector3.One,
            Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.65f },
        };
    }

    public void Bind(Simulation sim, AssetRegistry assets, ObjectView objects)
    {
        Unsubscribe();
        _sim = sim;
        _assets = assets;
        _objects = objects;
        sim.Stock.FixtureChanged += MarkDirty;
        sim.Building.ObjectAdded += OnObjectAdded;
        _dirty.Clear();
        foreach (int id in sim.Stock.Fixtures.Keys) _dirty.Add(id);
    }

    public override void _ExitTree() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_sim is null) return;
        _sim.Stock.FixtureChanged -= MarkDirty;
        _sim.Building.ObjectAdded -= OnObjectAdded;
    }

    private void MarkDirty(int objectId) => _dirty.Add(objectId);

    private void OnObjectAdded(PlacedObject o) => _dirty.Add(o.Id);

    public override void _Process(double delta)
    {
        if (_dirty.Count == 0 || _sim is null) return;
        foreach (int id in _dirty) Rebuild(id);
        _dirty.Clear();
    }

    /// <summary>How many packs are drawn on a fixture right now (for tests).</summary>
    public int DrawnBoxes(int objectId) =>
        _objects.NodeOf(objectId)?.GetNodeOrNull<MultiMeshInstance3D>(NodeName)?.Multimesh.VisibleInstanceCount ?? 0;

    private void Rebuild(int objectId)
    {
        Node3D? host = _objects.NodeOf(objectId);
        if (host is null || _sim is null) return;
        var instance = host.GetNodeOrNull<MultiMeshInstance3D>(NodeName);

        _scratch.Clear();
        FixtureStock? fixture = _sim.Stock.FixtureOf(objectId);
        if (fixture is not null && _sim.Building.Objects.TryGetValue(objectId, out PlacedObject? obj))
            Collect(_sim.Building.DefOf(obj), fixture);

        if (_scratch.Count == 0)
        {
            if (instance is not null) instance.Multimesh.VisibleInstanceCount = 0;
            return;
        }

        if (instance is null)
        {
            instance = new MultiMeshInstance3D
            {
                Name = NodeName,
                Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = _box },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            host.AddChild(instance);
        }

        MultiMesh mm = instance.Multimesh;
        if (mm.InstanceCount < _scratch.Count)
        {
            mm.VisibleInstanceCount = -1;
            mm.InstanceCount = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)_scratch.Count);
        }

        for (int i = 0; i < _scratch.Count; i++)
        {
            mm.SetInstanceTransform(i, _scratch[i].Transform);
            mm.SetInstanceColor(i, _scratch[i].Color);
        }

        mm.VisibleInstanceCount = _scratch.Count;
    }

    /// <summary>Works out one box per stack of units, in the fixture's own space (front towards +Z).</summary>
    private void Collect(EquipmentDef def, FixtureStock fixture)
    {
        ProductCatalog catalog = _sim!.Stock.Catalog;
        float halfDepth = def.DepthCells * Core.Common.GridConstants.CellSize * 0.5f;
        for (int shelf = 0; shelf < fixture.Shelves.Length; shelf++)
        {
            (ShelfLevelDef level, bool back) = StoreStock.ShelfOf(def, shelf);
            float side = back ? -1f : 1f;
            float front = halfDepth - level.FrontOffsetM;
            float cursor = -def.ShelfWidthM * 0.5f;
            foreach (ShelfFacing facing in fixture.Shelves[shelf])
            {
                ProductDef p = catalog[facing.Product];
                float pitch = (p.WidthMm + 4) / 1000f, w = p.WidthMm / 1000f, h = p.HeightMm / 1000f, d = p.DepthMm / 1000f;
                int perColumn = facing.Capacity / Math.Max(1, facing.Facings);
                int rows = Math.Max(1, (int)(level.DepthM * 1000f / p.DepthMm));
                int stack = Math.Max(1, perColumn / rows);
                Color color = _assets.ProductColor(facing.Product).SrgbToLinear();
                int units = facing.Stock.Total;

                for (int column = 0; column < facing.Facings && units > 0; column++)
                {
                    // Stock is shared evenly between the facings and kept pulled forward, as staff would face it up.
                    int here = units / (facing.Facings - column);
                    if (units % (facing.Facings - column) != 0) here++;
                    units -= here;
                    float x = cursor + (column + 0.5f) * pitch;
                    for (int row = 0; row < rows && here > 0; row++)
                    {
                        int n = Math.Min(stack, here);
                        here -= n;
                        float z = front - (row + 0.5f) * d;
                        var basis = Basis.FromScale(new Vector3(w * 0.94f, n * h - 0.004f, d * 0.94f));
                        // Alternate rows are a shade darker so separate packs can be told apart.
                        Color shade = (row + column) % 2 == 0 ? color : color.Darkened(0.08f);
                        _scratch.Add((new Transform3D(basis, new Vector3(side * x, level.HeightM + n * h * 0.5f, side * z)), shade));
                    }
                }

                cursor += facing.Facings * pitch;
            }
        }
    }
}
