using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Views;

/// <summary>Keeps one scene instance in the world for every placed piece of equipment.</summary>
public partial class ObjectView : Node3D
{
    private readonly Dictionary<int, Node3D> _nodes = new();
    private AssetRegistry _assets = null!;
    private BuildingModel? _building;

    public void Bind(Simulation sim, AssetRegistry assets)
    {
        Unsubscribe();
        foreach (Node3D node in _nodes.Values) node.QueueFree();
        _nodes.Clear();

        _assets = assets;
        _building = sim.Building;
        _building.ObjectAdded += OnAdded;
        _building.ObjectRemoved += OnRemoved;
        _building.ObjectMoved += OnMoved;
        foreach (PlacedObject o in _building.Objects.Values) OnAdded(o);
    }

    public override void _ExitTree() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_building is null) return;
        _building.ObjectAdded -= OnAdded;
        _building.ObjectRemoved -= OnRemoved;
        _building.ObjectMoved -= OnMoved;
    }

    private void OnAdded(PlacedObject o)
    {
        EquipmentDefinition def = _assets.Equipment(o.DefIndex);
        var node = def.Scene!.Instantiate<Node3D>();
        node.Name = $"{def.Id}_{o.Id}";
        node.Transform = TransformOf(o);
        AddChild(node);
        _nodes[o.Id] = node;
    }

    private void OnRemoved(PlacedObject o)
    {
        if (!_nodes.Remove(o.Id, out Node3D? node)) return;
        node.QueueFree();
    }

    private void OnMoved(PlacedObject before, PlacedObject after)
    {
        if (_nodes.TryGetValue(after.Id, out Node3D? node)) node.Transform = TransformOf(after);
    }

    private Transform3D TransformOf(PlacedObject o) =>
        CoordinateMapper.ObjectTransform(_building!.DefOf(o), o.Position, o.Rotation);

    /// <summary>Shows or hides the object's model, e.g. while a moving preview stands in for it.</summary>
    public void SetObjectVisible(int id, bool visible)
    {
        if (_nodes.TryGetValue(id, out Node3D? node)) node.Visible = visible;
    }

    /// <summary>False while the object's model is hidden, or if there is no such object.</summary>
    public bool IsObjectVisible(int id) => _nodes.TryGetValue(id, out Node3D? node) && node.Visible;

    /// <summary>Tints the object with an overlay, or clears the tint when <paramref name="overlay"/> is null.</summary>
    public void SetOverlay(int id, Material? overlay)
    {
        if (_nodes.TryGetValue(id, out Node3D? node)) ApplyOverlay(node, overlay);
    }

    /// <summary>The scene instance standing for an object, or null if there is none.</summary>
    public Node3D? NodeOf(int id) => _nodes.TryGetValue(id, out Node3D? node) ? node : null;

    public static void ApplyOverlay(Node node, Material? overlay)
    {
        if (node is MultiMeshInstance3D) return;   // products on the shelves keep their own colours
        if (node is GeometryInstance3D geometry) geometry.MaterialOverlay = overlay;
        foreach (Node child in node.GetChildren()) ApplyOverlay(child, overlay);
    }

    /// <summary>The object under a ray, if any, with the distance along the ray.</summary>
    public (PlacedObject Object, float Distance)? Pick(Vector3 origin, Vector3 direction)
    {
        if (_building is null) return null;
        (PlacedObject, float)? best = null;
        foreach (PlacedObject o in _building.Objects.Values)
        {
            EquipmentDef def = _building.DefOf(o);
            CellRect r = _building.FootprintOf(o);
            const float c = GridConstants.CellSize;
            float? hit = CoordinateMapper.RayBox(origin, direction,
                new Vector3(r.X * c, 0, r.Z * c), new Vector3(r.MaxX * c, def.HeightM, r.MaxZ * c));
            if (hit is not null && (best is null || hit.Value < best.Value.Item2)) best = (o, hit.Value);
        }

        return best;
    }
}
