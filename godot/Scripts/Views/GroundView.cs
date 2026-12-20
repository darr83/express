using Godot;
using SupermarketTycoon.Core;

namespace SupermarketTycoon.Views;

/// <summary>Draws the empty plot with its construction grid, and the land around it.</summary>
public partial class GroundView : Node3D
{
    private MeshInstance3D _plot = null!;
    private MeshInstance3D _surround = null!;
    private ShaderMaterial _plotMaterial = null!;

    /// <summary>The shared grid shader, also used by the floor so the grid shows on built floors.</summary>
    public static Shader GridShader => GD.Load<Shader>("res://Assets/Shaders/grid_surface.gdshader");

    public override void _Ready()
    {
        _plotMaterial = new ShaderMaterial { Shader = GridShader };
        _plotMaterial.SetShaderParameter("base_tint", new Color("#6f8f5a"));
        _plotMaterial.SetShaderParameter("roughness", 0.95f);
        SetGridVisible(true);

        _plot = CreatePlot();
        AddChild(_plot);
        _surround = CreateSurround();
        AddChild(_surround);
    }

    private MeshInstance3D CreatePlot() => new()
    {
        Name = "Plot",
        Mesh = new PlaneMesh { Size = Vector2.One },
        MaterialOverride = _plotMaterial,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static MeshInstance3D CreateSurround() => new()
    {
        Name = "Surroundings",
        Mesh = new PlaneMesh { Size = new Vector2(2000, 2000) },
        MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#4f6b45"), Roughness = 1f },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    public void Bind(Simulation sim)
    {
        float w = sim.Building.WidthTiles, d = sim.Building.DepthTiles;
        // The plot sits just below y = 0 so floors laid at y = 0 never flicker against it.
        _plot.Scale = new Vector3(w, 1, d);
        _plot.Position = new Vector3(w * 0.5f, -0.02f, d * 0.5f);
        _surround.Position = new Vector3(w * 0.5f, -0.05f, d * 0.5f);
    }

    public void SetGridVisible(bool visible)
    {
        _plotMaterial.SetShaderParameter("grid_strength", visible ? 0.22f : 0f);
        _plotMaterial.SetShaderParameter("minor_strength", visible ? 0.08f : 0f);
    }
}
