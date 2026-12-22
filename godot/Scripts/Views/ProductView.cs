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
/// Draws the stock on every shelf as packs of the right size, shape and colour (bottles, cans, jars,
/// tubs, bags, trays, boxes) with the product's own printed label, so what you see is exactly what the simulation holds. Each fixture gets
/// one MultiMesh per pack shape it holds, attached to the fixture's own model so it moves, hides and
/// disappears with it.
/// </summary>
public partial class ProductView : Node
{
    private const string NodeName = "Products";

    private readonly HashSet<int> _dirty = new();
    private readonly List<(Transform3D Transform, Color Shade, Color Data)>[] _scratch = new List<(Transform3D, Color, Color)>[PackagingLibrary.Shapes.Length];
    private readonly Mesh[] _meshes = new Mesh[PackagingLibrary.Shapes.Length];
    private ShaderMaterial _material = null!;
    private Simulation? _sim;
    private AssetRegistry _assets = null!;
    private ObjectView _objects = null!;

    public override void _Ready()
    {
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/product.gdshader") };
        for (int i = 0; i < _meshes.Length; i++)
        {
            _meshes[i] = ModelMesh.Load($"res://Assets/Models/Products/product_{PackagingLibrary.Shapes[i]}.glb");
            _scratch[i] = new List<(Transform3D, Color, Color)>();
        }
    }

    public void Bind(Simulation sim, AssetRegistry assets, ObjectView objects)
    {
        Unsubscribe();
        _sim = sim;
        _assets = assets;
        _objects = objects;
        assets.Packaging.Apply(_material);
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

    private static string NodeNameOf(int shape) => shape == 0 ? NodeName : $"{NodeName}_{PackagingLibrary.Shapes[shape]}";

    /// <summary>How many packs are drawn on a fixture right now (for tests).</summary>
    public int DrawnBoxes(int objectId)
    {
        Node3D? host = _objects.NodeOf(objectId);
        if (host is null) return 0;
        int n = 0;
        for (int shape = 0; shape < _meshes.Length; shape++)
            n += host.GetNodeOrNull<MultiMeshInstance3D>(NodeNameOf(shape))?.Multimesh.VisibleInstanceCount ?? 0;
        return n;
    }

    private void Rebuild(int objectId)
    {
        Node3D? host = _objects.NodeOf(objectId);
        if (host is null || _sim is null) return;

        foreach (var list in _scratch) list.Clear();
        FixtureStock? fixture = _sim.Stock.FixtureOf(objectId);
        if (fixture is not null && _sim.Building.Objects.TryGetValue(objectId, out PlacedObject? obj))
            Collect(_sim.Building.DefOf(obj), fixture);

        for (int shape = 0; shape < _meshes.Length; shape++)
        {
            var packs = _scratch[shape];
            var instance = host.GetNodeOrNull<MultiMeshInstance3D>(NodeNameOf(shape));
            if (packs.Count == 0)
            {
                if (instance is not null) instance.Multimesh.VisibleInstanceCount = 0;
                continue;
            }

            if (instance is null)
            {
                instance = new MultiMeshInstance3D
                {
                    Name = NodeNameOf(shape),
                    Multimesh = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        UseColors = true,
                        UseCustomData = true,
                        Mesh = _meshes[shape],
                    },
                    MaterialOverride = _material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                host.AddChild(instance);
            }

            MultiMesh mm = instance.Multimesh;
            if (mm.InstanceCount < packs.Count)
            {
                mm.VisibleInstanceCount = -1;
                mm.InstanceCount = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)packs.Count);
            }

            for (int i = 0; i < packs.Count; i++)
            {
                mm.SetInstanceTransform(i, packs[i].Transform);
                mm.SetInstanceColor(i, packs[i].Shade);
                mm.SetInstanceCustomData(i, packs[i].Data);
            }

            mm.VisibleInstanceCount = packs.Count;
        }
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
                int shape = _assets.Packaging.ShapeOf(facing.Product);
                bool square = PackagingLibrary.IsBlock(shape);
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
                        // Alternate packs are a touch darker so neighbours can be told apart.
                        float tone = (row + column) % 2 == 0 ? 1f : 0.93f;
                        var shade = new Color(tone, tone, tone);
                        // Packs on the back of a double gondola are turned round, so they face their own shopper.
                        Vector3 facingScale = new(side, 1f, side);
                        // Boxes stack flush, so one tall box printed once per unit stands for the whole stack. Only the
                        // two rows a shopper can see get their true shape; the packs behind are plain blocks too.
                        if (square || row >= 2)
                        {
                            var basis = Basis.FromScale(new Vector3(w * 0.96f, n * h - 0.004f, d * 0.95f) * facingScale);
                            _scratch[0].Add((new Transform3D(basis, new Vector3(side * x, level.HeightM + n * h * 0.5f, side * z)), shade, new Color(n, facing.Product, 0, 0)));
                            continue;
                        }

                        for (int unit = 0; unit < n; unit++)
                        {
                            var basis = Basis.FromScale(new Vector3(w * 0.96f, h - 0.003f, d * 0.95f) * facingScale);
                            _scratch[shape].Add((new Transform3D(basis, new Vector3(side * x, level.HeightM + (unit + 0.5f) * h, side * z)), shade, new Color(1, facing.Product, 0, 0)));
                        }
                    }
                }

                cursor += facing.Facings * pitch;
            }
        }
    }
}
