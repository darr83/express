using System;
using System.Collections.Generic;
using Godot;

namespace SupermarketTycoon.Views;

/// <summary>
/// The shared figure that customers and staff are drawn with: one mesh, one shader, one MultiMesh per
/// crowd. Colours and the walk cycle travel as per-instance data (see Assets/Shaders/person.gdshader).
/// </summary>
public static class PersonFigure
{
    public const string ModelPath = "res://Assets/Models/Characters/person.glb";
    public const string ShaderPath = "res://Assets/Shaders/person.gdshader";

    public static readonly Color[] Skin =
    {
        new("#f1c9a5"), new("#e0ac84"), new("#c68a5e"), new("#9a623c"), new("#6e4326"), new("#f5d7bd"),
    };

    public static readonly Color[] Hair =
    {
        new("#1c1612"), new("#3a2a1c"), new("#5b3d22"), new("#8a6236"), new("#c9a25c"), new("#9c9c9c"), new("#7a2f1a"), new("#111111"),
    };

    public static readonly Color[] Trousers =
    {
        new("#2c3e5c"), new("#1d1f26"), new("#4a4f5a"), new("#6f6248"), new("#34495e"), new("#3d2f2a"), new("#5c6b7a"),
    };

    /// <summary>A MultiMesh of figures added under the parent, with room for per-person colours.</summary>
    public static MultiMesh AddCrowd(Node3D parent, string name)
    {
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = LoadMesh(),
        };
        parent.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multi,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            // People move every frame; a huge fixed box saves recomputing bounds.
            CustomAabb = new Aabb(new Vector3(-10, -1, -10), new Vector3(420, 6, 420)),
        });
        return multi;
    }

    private static Mesh LoadMesh() => ModelMesh.Load(ModelPath);

    /// <summary>Packs an sRGB colour into one float, seven bits a channel, the way the shader unpacks it.</summary>
    public static float Pack(Color c) =>
        Mathf.Round(Mathf.Clamp(c.R, 0, 1) * 127f) * 16384f + Mathf.Round(Mathf.Clamp(c.G, 0, 1) * 127f) * 128f + Mathf.Round(Mathf.Clamp(c.B, 0, 1) * 127f);

    /// <summary>The instance colour: the top in linear colour, and a tabard colour or none in alpha.</summary>
    public static Color Top(Color top, Color? tabard = null)
    {
        Color linear = top.SrgbToLinear();
        linear.A = tabard is { } t ? Mathf.Max(2f, Pack(t)) : 1f;
        return linear;
    }

    /// <summary>The instance custom data: trousers, skin, hair and the walk cycle.</summary>
    public static Color Custom(Color trousers, Color skin, Color hair, Gait.Step step, bool carrying = false) =>
        new(Pack(trousers), Pack(skin), Pack(hair), step.Phase + 10f * Mathf.Floor(step.Stride * 100f) + (carrying ? 2000f : 0f));

    /// <summary>A person's own build: slightly taller, shorter, broader or slimmer than the next.</summary>
    public static Basis Build(float yaw, uint hash)
    {
        float height = 0.93f + (hash >> 12 & 0xff) / 255f * 0.14f;
        float width = 0.92f + (hash >> 20 & 0xff) / 255f * 0.20f;
        return new Basis(Vector3.Up, yaw).Scaled(new Vector3(width, height, width));
    }
}

/// <summary>Takes the mesh out of an imported model, for drawing many copies with a MultiMesh.</summary>
public static class ModelMesh
{
    public static Mesh Load(string path)
    {
        Node scene = GD.Load<PackedScene>(path).Instantiate();
        Mesh? mesh = Find(scene);
        scene.Free();
        return mesh ?? throw new InvalidOperationException($"{path} has no mesh");
    }

    private static Mesh? Find(Node node)
    {
        if (node is MeshInstance3D { Mesh: not null } instance) return instance.Mesh;
        foreach (Node child in node.GetChildren())
            if (Find(child) is { } mesh)
                return mesh;
        return null;
    }
}

/// <summary>
/// Turns how far each person has moved into a walk cycle, so legs swing only while someone is actually
/// walking, in step with their speed, and stop when the game is paused.
/// </summary>
public sealed class Gait
{
    public readonly record struct Step(float Phase, float Stride);

    private struct State
    {
        public Vector3 Last;
        public float Phase;
        public float Stride;
        public ulong Frame;
    }

    private readonly Dictionary<int, State> _states = new();
    private ulong _frame;

    /// <summary>Call once a frame before the people are stepped.</summary>
    public void BeginFrame()
    {
        _frame++;
        if (_frame % 600 != 0) return;
        // Forget people who have left.
        List<int>? gone = null;
        foreach ((int id, State s) in _states)
            if (_frame - s.Frame > 2)
                (gone ??= new List<int>()).Add(id);
        if (gone is null) return;
        foreach (int id in gone) _states.Remove(id);
    }

    public Step Advance(int id, Vector3 at, float delta)
    {
        if (!_states.TryGetValue(id, out State s)) s = new State { Last = at };
        float moved = new Vector2(at.X - s.Last.X, at.Z - s.Last.Z).Length();
        if (moved > 2f) moved = 0f;      // teleported (loaded game), not walked
        s.Phase = (s.Phase + moved * 4.4f) % Mathf.Tau;
        float target = moved > 0.0005f ? 1f : 0f;
        s.Stride = Mathf.MoveToward(s.Stride, target, delta * 5f);
        s.Last = at;
        s.Frame = _frame;
        _states[id] = s;
        return new Step(s.Phase, s.Stride);
    }
}
