using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Build;

/// <summary>
/// Draws everything that is a preview rather than part of the building: placement ghosts, footprint and
/// access-zone highlights, drag rectangles and wall outlines. Tools call <see cref="Clear"/> and then
/// describe what should be shown.
/// </summary>
public partial class PreviewLayer : Node3D
{
    public static readonly Color Valid = new(0.25f, 0.9f, 0.35f);
    public static readonly Color Invalid = new(0.95f, 0.2f, 0.15f);
    public static readonly Color Selected = new(1.0f, 0.8f, 0.15f);
    public static readonly Color Access = new(0.3f, 0.6f, 1.0f);

    private readonly List<MeshInstance3D> _rects = new();
    private readonly Dictionary<Color, StandardMaterial3D> _flatMaterials = new();
    private readonly Dictionary<Color, StandardMaterial3D> _overlayMaterials = new();
    private int _rectsUsed;
    private MultiMeshInstance3D _walls = null!;
    private MultiMesh _wallMesh = null!;
    private readonly Dictionary<PackedScene, GhostPool> _ghosts = new();
    private PlaneMesh _plane = null!;

    public override void _Ready()
    {
        _plane = new PlaneMesh { Size = Vector2.One };
        _wallMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true };
        _walls = new MultiMeshInstance3D
        {
            Name = "WallPreview",
            Multimesh = _wallMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        AddChild(_walls);
    }

    public void SetWallMesh(Mesh mesh) => _wallMesh.Mesh = mesh;

    /// <summary>Hides all previews. Called by a tool before it describes the current frame's preview.</summary>
    public void Clear()
    {
        for (int i = 0; i < _rectsUsed; i++) _rects[i].Visible = false;
        _rectsUsed = 0;
        _wallMesh.VisibleInstanceCount = 0;
        foreach (GhostPool pool in _ghosts.Values)
        {
            for (int i = 0; i < pool.Used; i++) pool.Nodes[i].Visible = false;
            pool.Used = 0;
        }
    }

    /// <summary>A flat translucent rectangle on the ground covering the given cells.</summary>
    public void ShowRect(CellRect rect, Color color, float alpha = 0.45f, float height = 0.03f)
    {
        if (rect.IsEmpty) return;
        if (_rectsUsed == _rects.Count)
        {
            var created = new MeshInstance3D { Mesh = _plane, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(created);
            _rects.Add(created);
        }

        MeshInstance3D mesh = _rects[_rectsUsed++];
        (Vector3 centre, Vector2 size) = CoordinateMapper.RectToWorld(rect);
        mesh.Position = centre + new Vector3(0, height, 0);
        mesh.Scale = new Vector3(size.X, 1, size.Y);
        mesh.MaterialOverride = FlatMaterial(new Color(color, alpha));
        mesh.Visible = true;
    }

    /// <summary>Translucent wall segments, each with its own colour.</summary>
    public void ShowWalls(BuildingModel building, IReadOnlyList<(EdgePos Edge, Color Color)> segments)
    {
        if (_wallMesh.InstanceCount < segments.Count) _wallMesh.InstanceCount = Mathf.Max(64, segments.Count * 2);
        for (int i = 0; i < segments.Count; i++)
        {
            _wallMesh.SetInstanceTransform(i, CoordinateMapper.EdgeTransform(segments[i].Edge, 1f, WallGeometry.LateralOffset(building, segments[i].Edge)));
            _wallMesh.SetInstanceColor(i, new Color(segments[i].Color.SrgbToLinear(), 0.55f));
        }

        _wallMesh.VisibleInstanceCount = segments.Count;
    }

    /// <summary>
    /// A tinted copy of a model, used to show where something will be placed. Each call between two
    /// <see cref="Clear"/> calls shows another ghost; the instances are kept and reused.
    /// </summary>
    public void ShowGhost(PackedScene scene, Transform3D transform, Color tint)
    {
        if (!_ghosts.TryGetValue(scene, out GhostPool? pool))
        {
            pool = new GhostPool();
            _ghosts[scene] = pool;
        }

        if (pool.Used == pool.Nodes.Count)
        {
            var created = scene.Instantiate<Node3D>();
            DisableCollisionAndShadows(created);
            AddChild(created);
            pool.Nodes.Add(created);
        }

        Node3D ghost = pool.Nodes[pool.Used++];
        ghost.Transform = transform;
        ghost.Visible = true;
        ObjectView.ApplyOverlay(ghost, OverlayMaterial(tint));
    }

    /// <summary>A flat translucent rectangle between two points on the ground, for drag selection.</summary>
    public void ShowWorldRect(Vector3 a, Vector3 b, Color color, float alpha = 0.3f)
    {
        const float cell = GridConstants.CellSize;
        int x0 = Mathf.FloorToInt(Mathf.Min(a.X, b.X) / cell), x1 = Mathf.CeilToInt(Mathf.Max(a.X, b.X) / cell);
        int z0 = Mathf.FloorToInt(Mathf.Min(a.Z, b.Z) / cell), z1 = Mathf.CeilToInt(Mathf.Max(a.Z, b.Z) / cell);
        ShowRect(new CellRect(x0, z0, x1 - x0, z1 - z0), color, alpha, 0.05f);
    }

    /// <summary>A translucent tint that can be laid over any model (selection, hover, validity).</summary>
    public StandardMaterial3D OverlayMaterial(Color tint)
    {
        if (_overlayMaterials.TryGetValue(tint, out StandardMaterial3D? material)) return material;
        material = new StandardMaterial3D
        {
            AlbedoColor = new Color(tint, 0.45f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _overlayMaterials[tint] = material;
        return material;
    }

    private StandardMaterial3D FlatMaterial(Color color)
    {
        if (_flatMaterials.TryGetValue(color, out StandardMaterial3D? material)) return material;
        material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = false,
        };
        _flatMaterials[color] = material;
        return material;
    }

    private static void DisableCollisionAndShadows(Node node)
    {
        if (node is GeometryInstance3D geometry) geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        if (node is CollisionObject3D body) body.ProcessMode = ProcessModeEnum.Disabled;
        foreach (Node child in node.GetChildren()) DisableCollisionAndShadows(child);
    }

    private sealed class GhostPool
    {
        public readonly List<Node3D> Nodes = new();
        public int Used;
    }
}
