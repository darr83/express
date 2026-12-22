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
        new("#e3b48c"), new("#e0ac84"), new("#c68a5e"), new("#9a623c"), new("#6e4326"), new("#ebc3a0"),
    };

    public static readonly Color[] Hair =
    {
        new("#1c1612"), new("#3a2a1c"), new("#5b3d22"), new("#8a6236"), new("#b08a4c"), new("#8f8d8a"), new("#6b3520"), new("#111111"),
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

    /// <summary>What somebody's arms are doing.</summary>
    public enum Pose
    {
        Walking,
        CarryingBox,
        PushingTrolley,
        HoldingBasket,
    }

    /// <summary>Optional things a figure can wear. The bits match the part groups in the model.</summary>
    [Flags]
    public enum Extras
    {
        None = 0,
        Skirt = 1,
        Jacket = 2,
        Cap = 4,
        Glasses = 8,
        Beard = 16,
    }

    /// <summary>The instance colour: the top in linear colour, and a tabard colour, short sleeves or long ones in alpha.</summary>
    public static Color Top(Color top, Color? tabard = null, bool longSleeves = false)
    {
        Color linear = top.SrgbToLinear();
        linear.A = tabard is { } t ? Mathf.Max(2f, Pack(t)) : longSleeves ? 0f : 1f;
        return linear;
    }

    /// <summary>The instance custom data: trousers, skin, hair, and the walk cycle with the person's look packed in.</summary>
    public static Color Custom(Color trousers, Color skin, Color hair, Gait.Step step, Pose pose, int hairStyle, Extras extras)
    {
        int phase = Mathf.Clamp((int)(step.Phase / Mathf.Tau * 128f), 0, 127), stride = Mathf.Clamp(Mathf.RoundToInt(step.Stride * 15f), 0, 15);
        return new Color(Pack(trousers), Pack(skin), Pack(hair), phase + (stride << 7) + ((int)pose << 11) + (hairStyle << 13) + ((int)extras << 16));
    }

    /// <summary>A lasting choice of hair style (1 to 5: short, long, bun, curly, thin) and extras for one person.</summary>
    public static (int Hair, Extras Extras) Look(uint id, bool uniform = false)
    {
        // A different mix of bits from the ones the colours use, so hair and clothes vary independently.
        uint h = (id * 3266489917u ^ id >> 3) * 668265263u;
        h ^= h >> 15;
        int hair = (h & 15) switch { < 5 => 1, < 9 => 2, < 11 => 3, < 14 => 4, _ => 5 };
        bool shortHair = hair is 1 or 5;
        Extras extras = Extras.None;
        if ((h >> 4 & 7) == 0) extras |= Extras.Glasses;
        if (shortHair && (h >> 7 & 3) == 0) extras |= Extras.Beard;
        if (uniform) return (hair, extras);
        if (!shortHair && (h >> 9 & 3) == 0) extras |= Extras.Skirt;
        if ((h >> 11 & 3) == 0) extras |= Extras.Jacket;
        if (shortHair && (h >> 13 & 7) == 0) extras |= Extras.Cap;
        return (hair, extras);
    }

    /// <summary>A person's own build: slightly taller, shorter, broader or slimmer than the next.</summary>
    public static Basis Build(float yaw, uint hash)
    {
        float height = 0.93f + (hash >> 12 & 0xff) / 255f * 0.14f;
        float width = 0.94f + (hash >> 20 & 0xff) / 255f * 0.16f;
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
