using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Camera;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Core.Definitions;

namespace SupermarketTycoon.Views;

public enum WallViewMode
{
    /// <summary>Walls between the camera and the interior are lowered so the inside is always visible.</summary>
    Cutaway,

    /// <summary>All walls at full height.</summary>
    Up,

    /// <summary>All walls lowered to stubs.</summary>
    Down,
}

/// <summary>
/// Draws walls (one MultiMesh, coloured per segment by material) and the doors and windows set into them.
/// </summary>
public partial class WallView : Node3D
{
    /// <summary>Height of a lowered wall in metres.</summary>
    private const float StubHeight = 0.25f;

    /// <summary>Height of the wall below a window in the window models, in metres.</summary>
    private const float WindowSillHeight = 0.9f;

    private MultiMeshInstance3D _instance = null!;
    private MultiMesh _multiMesh = null!;
    private Node3D _openingsRoot = null!;
    private AssetRegistry _assets = null!;
    private IsometricCameraRig _camera = null!;
    private BuildingModel? _building;
    private Shader _wallShader = null!;
    private Simulation? _sim;
    private readonly List<SlidingDoor> _slidingDoors = new();
    private bool _dirty;
    private WallViewMode _mode = WallViewMode.Cutaway;

    public WallViewMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            _dirty = true;
        }
    }

    public override void _Ready()
    {
        _wallShader = GD.Load<Shader>("res://Assets/Shaders/wall_surface.gdshader");
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
        };
        _instance = new MultiMeshInstance3D
        {
            Name = "WallSegments",
            Multimesh = _multiMesh,
            MaterialOverride = new ShaderMaterial { Shader = _wallShader },
        };
        AddChild(_instance);
        _openingsRoot = new Node3D { Name = "Openings" };
        AddChild(_openingsRoot);
    }

    public void Bind(Simulation sim, AssetRegistry assets, IsometricCameraRig camera)
    {
        Unsubscribe();
        _assets = assets;
        _multiMesh.Mesh = assets.WallMesh;
        _sim = sim;
        _building = sim.Building;
        _building.WallsChanged += MarkDirty;
        _building.FloorChanged += OnFloorChanged;
        if (_camera != camera)
        {
            _camera = camera;
            _camera.ViewRotated += MarkDirty;
        }

        _dirty = true;
    }

    public override void _ExitTree() => Unsubscribe();

    private void Unsubscribe()
    {
        if (_building is null) return;
        _building.WallsChanged -= MarkDirty;
        _building.FloorChanged -= OnFloorChanged;
    }

    private void MarkDirty() => _dirty = true;

    // Which walls are cut away depends on where the floors are.
    private void OnFloorChanged(TileRect rect) => _dirty = true;

    public override void _Process(double delta)
    {
        SlideDoors((float)delta);
        if (!_dirty || _building is null) return;
        _dirty = false;
        Rebuild(_building);
    }

    /// <summary>How many automatic doors are standing open or moving (for automated tests).</summary>
    public int OpenDoors
    {
        get
        {
            int n = 0;
            foreach (SlidingDoor door in _slidingDoors)
                if (door.Open > 0f) n++;
            return n;
        }
    }

    /// <summary>Automatic doors open for anybody within a couple of metres and close behind them.</summary>
    private void SlideDoors(float delta)
    {
        if (_sim is null) return;
        const float reach = 2.2f, travel = 0.86f;
        foreach (SlidingDoor door in _slidingDoors)
        {
            bool near = false;
            foreach (Core.Customers.Customer c in _sim.Customers.Customers)
                if (near = Mathf.Abs(c.X - door.At.X) < reach && Mathf.Abs(c.Z - door.At.Z) < reach) break;
            if (!near)
                foreach (Core.Staff.Employee e in _sim.Staff.Employees)
                    if (near = StaffView.IsOnPremises(e) && Mathf.Abs(e.X - door.At.X) < reach && Mathf.Abs(e.Z - door.At.Z) < reach) break;
            float open = Mathf.MoveToward(door.Open, near ? 1f : 0f, delta * 2.4f);
            if (open == door.Open) continue;
            door.Open = open;
            float slide = Mathf.SmoothStep(0f, 1f, open) * travel;
            door.Left.Position = new Vector3(-slide, 0, 0);
            door.Right.Position = new Vector3(slide, 0, 0);
        }
    }

    private sealed class SlidingDoor
    {
        public SlidingDoor(Node3D left, Node3D right, Vector3 at) => (Left, Right, At) = (left, right, at);

        public readonly Node3D Left, Right;
        public readonly Vector3 At;
        public float Open;
    }

    /// <summary>True if the wall on this edge should be drawn lowered.</summary>
    public bool IsLowered(BuildingModel b, EdgePos e)
    {
        switch (_mode)
        {
            case WallViewMode.Up: return false;
            case WallViewMode.Down: return true;
        }

        // Cutaway: lower the wall if the tile behind it, as seen from the camera, is indoors.
        (int sx, int sz) = _camera.ViewSigns;
        int sign = e.Axis == EdgeAxis.X ? sz : sx;
        return b.HasIndoorFloor(sign > 0 ? e.PositiveTile : e.NegativeTile);
    }

    /// <summary>True if the camera looks at the face on the positive side of the wall on this edge.</summary>
    public bool CameraSeesPositiveFace(EdgePos e)
    {
        (int sx, int sz) = _camera.ViewSigns;
        return (e.Axis == EdgeAxis.X ? sz : sx) <= 0;
    }

    private void Rebuild(BuildingModel b)
    {
        // Wall segments, leaving out the ones replaced by a door or window.
        var segments = new List<(EdgePos Edge, WallSegment Wall)>(b.Walls.Count);
        foreach ((EdgePos e, WallSegment w) in b.Walls)
            if (b.GetOpeningAt(e) is null) segments.Add((e, w));

        // Each wall is drawn as two half-thickness slabs so that its two faces can have different finishes.
        _multiMesh.InstanceCount = segments.Count * 2;
        const float quarter = GridConstants.WallThickness * 0.25f;
        var negativeHalf = new Transform3D(Basis.Identity.Scaled(new Vector3(1f, 1f, 0.5f)), new Vector3(0f, 0f, -quarter));
        var positiveHalf = new Transform3D(Basis.Identity.Scaled(new Vector3(1f, 1f, 0.5f)), new Vector3(0f, 0f, quarter));
        for (int i = 0; i < segments.Count; i++)
        {
            (EdgePos e, WallSegment w) = segments[i];
            float scale = IsLowered(b, e) ? StubHeight / GridConstants.WallHeight : 1f;
            Transform3D whole = WallGeometry.Transform(b, e, scale);
            _multiMesh.SetInstanceTransform(i * 2, whole * negativeHalf);
            _multiMesh.SetInstanceColor(i * 2, _assets.WallColor(w.NegativeFace).SrgbToLinear());
            _multiMesh.SetInstanceCustomData(i * 2, new Color(_assets.WallPattern(w.NegativeFace), 0, 0, 0));
            _multiMesh.SetInstanceTransform(i * 2 + 1, whole * positiveHalf);
            _multiMesh.SetInstanceColor(i * 2 + 1, _assets.WallColor(w.PositiveFace).SrgbToLinear());
            _multiMesh.SetInstanceCustomData(i * 2 + 1, new Color(_assets.WallPattern(w.PositiveFace), 0, 0, 0));
        }

        // Doors and windows. There are few of them, so they are simply rebuilt.
        foreach (Node child in _openingsRoot.GetChildren()) child.QueueFree();
        _slidingDoors.Clear();
        foreach (PlacedOpening o in b.Openings.Values)
        {
            OpeningDefinition def = _assets.Opening(o.DefIndex);
            var node = def.Scene!.Instantiate<Node3D>();
            node.Transform = CoordinateMapper.OpeningTransform(o.Start, def.SpanTiles, o.Flipped, WallGeometry.LateralOffset(b, o.Start));
            _openingsRoot.AddChild(node);

            // The pieces of wall above (and, for a window, below) the opening follow the wall: same finish,
            // and they drop with it when the wall is lowered.
            bool lowered = IsLowered(b, o.Start);
            ShaderMaterial? finish = null;
            if (b.TryGetWall(o.Start, out WallSegment wall))
            {
                int face = CameraSeesPositiveFace(o.Start) ? wall.PositiveFace : wall.NegativeFace;
                finish = new ShaderMaterial { Shader = _wallShader };
                finish.SetShaderParameter("fixed_pattern", (int)_assets.WallPattern(face));
                finish.SetShaderParameter("fixed_colour", _assets.WallColor(face));
            }

            if (node.FindChild("LeafLeft", true, false) is Node3D left && node.FindChild("LeafRight", true, false) is Node3D right)
                _slidingDoors.Add(new SlidingDoor(left, right, node.Transform.Origin));
            if (node.FindChild("Lintel", true, false) is MeshInstance3D lintel)
            {
                lintel.Visible = !lowered;
                if (finish is not null) lintel.MaterialOverride = finish;
            }

            if (node.FindChild("Apron", true, false) is MeshInstance3D apron)
            {
                if (finish is not null) apron.MaterialOverride = finish;
                if (lowered) apron.Scale = new Vector3(1f, StubHeight / WindowSillHeight, 1f);
            }

            if (def.Kind == OpeningKind.Window && lowered && node.FindChild("Frame", true, false) is Node3D frame) frame.Visible = false;
        }
    }

    /// <summary>The opening under a ray, if any, with the distance along the ray.</summary>
    public (PlacedOpening Opening, float Distance)? Pick(Vector3 origin, Vector3 direction)
    {
        if (_building is null) return null;
        (PlacedOpening, float)? best = null;
        foreach (PlacedOpening o in _building.Openings.Values)
        {
            int span = _assets.Opening(o.DefIndex).SpanTiles;
            const float t = 0.15f, h = 2.1f;
            Vector3 min = o.Start.Axis == EdgeAxis.X ? new Vector3(o.Start.X, 0, o.Start.Z - t) : new Vector3(o.Start.X - t, 0, o.Start.Z);
            Vector3 max = o.Start.Axis == EdgeAxis.X ? new Vector3(o.Start.X + span, h, o.Start.Z + t) : new Vector3(o.Start.X + t, h, o.Start.Z + span);
            float? hit = CoordinateMapper.RayBox(origin, direction, min, max);
            if (hit is not null && (best is null || hit.Value < best.Value.Item2)) best = (o, hit.Value);
        }

        return best;
    }
}
