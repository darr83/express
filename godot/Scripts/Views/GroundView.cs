using Godot;
using SupermarketTycoon.Core;

namespace SupermarketTycoon.Views;

/// <summary>Draws the empty plot with its construction grid. The land around it is the <see cref="NeighbourhoodView"/>.</summary>
public partial class GroundView : Node3D
{
    private MeshInstance3D _plot = null!;
    private ShaderMaterial _plotMaterial = null!;

    /// <summary>The shared grid shader, also used by the floor so the grid shows on built floors.</summary>
    public static Shader GridShader => GD.Load<Shader>("res://Assets/Shaders/grid_surface.gdshader");

    public override void _Ready()
    {
        _plotMaterial = new ShaderMaterial { Shader = GridShader };
        _plotMaterial.SetShaderParameter("base_tint", new Color("#5c8242"));
        _plotMaterial.SetShaderParameter("roughness", 0.95f);
        _plotMaterial.SetShaderParameter("fixed_pattern", 6);
        SetGridVisible(true);

        _plot = CreatePlot();
        AddChild(_plot);
    }

    private MeshInstance3D CreatePlot() => new()
    {
        Name = "Plot",
        Mesh = new PlaneMesh { Size = Vector2.One },
        MaterialOverride = _plotMaterial,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    public void Bind(Simulation sim)
    {
        float w = sim.Building.WidthTiles, d = sim.Building.DepthTiles;
        // The plot sits just below y = 0 so floors laid at y = 0 never flicker against it.
        _plot.Scale = new Vector3(w, 1, d);
        _plot.Position = new Vector3(w * 0.5f, -0.02f, d * 0.5f);
    }

    public void SetGridVisible(bool visible)
    {
        _plotMaterial.SetShaderParameter("grid_strength", visible ? 0.13f : 0f);
        _plotMaterial.SetShaderParameter("minor_strength", visible ? 0.04f : 0f);
    }
}
