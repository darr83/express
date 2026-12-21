using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;

namespace SupermarketTycoon.Views;

/// <summary>
/// Draws every floor tile with a single MultiMesh (one draw call), coloured per tile by its material.
/// </summary>
public partial class FloorView : Node3D
{
    private MultiMeshInstance3D _instance = null!;
    private MultiMesh _multiMesh = null!;
    private ShaderMaterial _material = null!;
    private AssetRegistry _assets = null!;
    private BuildingModel? _building;
    private bool _dirty;

    public override void _Ready()
    {
        _material = new ShaderMaterial { Shader = GroundView.GridShader };
        _material.SetShaderParameter("roughness", 0.55f);
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = Vector2.One },
        };
        _instance = new MultiMeshInstance3D
        {
            Name = "FloorTiles",
            Multimesh = _multiMesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_instance);
    }

    public void Bind(Simulation sim, AssetRegistry assets)
    {
        if (_building is not null) _building.FloorChanged -= OnFloorChanged;
        _assets = assets;
        _building = sim.Building;
        _building.FloorChanged += OnFloorChanged;
        _dirty = true;
    }

    public override void _ExitTree()
    {
        if (_building is not null) _building.FloorChanged -= OnFloorChanged;
    }

    public void SetGridVisible(bool visible)
    {
        _material.SetShaderParameter("grid_strength", visible ? 0.35f : 0f);
        _material.SetShaderParameter("minor_strength", visible ? 0.12f : 0f);
    }

    private void OnFloorChanged(TileRect rect) => _dirty = true;

    public override void _Process(double delta)
    {
        if (!_dirty || _building is null) return;
        _dirty = false;
        Rebuild(_building);
    }

    private void Rebuild(BuildingModel b)
    {
        int count = 0;
        for (int z = 0; z < b.DepthTiles; z++)
            for (int x = 0; x < b.WidthTiles; x++)
                if (b.HasFloor(new TilePos(x, z))) count++;

        _multiMesh.InstanceCount = count;
        int i = 0;
        for (int z = 0; z < b.DepthTiles; z++)
        {
            for (int x = 0; x < b.WidthTiles; x++)
            {
                int material = b.GetFloor(new TilePos(x, z));
                if (material < 0) continue;
                _multiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(x + 0.5f, 0f, z + 0.5f)));
                // Instance colours are used as-is by the renderer, so convert from sRGB to linear here.
                _multiMesh.SetInstanceColor(i, _assets.FloorColor(material).SrgbToLinear());
                _multiMesh.SetInstanceCustomData(i, new Color(_assets.FloorPattern(material), 0, 0, 0));
                i++;
            }
        }
    }
}
