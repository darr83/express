using System;
using System.Collections.Generic;
using Godot;

namespace SupermarketTycoon.Views;

/// <summary>
/// Renders a small picture of each model for the build menu. Models are drawn one at a time in an
/// off-screen viewport with its own world, a few frames each, so start-up is not held up.
/// </summary>
public partial class ThumbnailRenderer : Node
{
    private const int SizePixels = 96;
    private const int FramesPerModel = 3;

    private readonly Queue<PackedScene> _queue = new();
    private readonly Dictionary<PackedScene, Texture2D> _done = new();
    private readonly HashSet<PackedScene> _requested = new();
    private SubViewport _viewport = null!;
    private Camera3D _camera = null!;
    private Node3D _stage = null!;
    private Node3D? _current;
    private PackedScene? _currentScene;
    private int _framesLeft;

    /// <summary>Raised when the queue has been worked through and new pictures are available.</summary>
    public event Action? Updated;

    public override void _Ready()
    {
        _viewport = new SubViewport
        {
            Name = "ThumbnailViewport",
            Size = new Vector2I(SizePixels, SizePixels),
            OwnWorld3D = true,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_viewport);
        _stage = new Node3D { Name = "Stage" };
        _viewport.AddChild(_stage);
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Near = 0.1f,
            Far = 100f,
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("#e8eef5"),
                AmbientLightEnergy = 0.7f,
            },
        };
        _viewport.AddChild(_camera);
        _viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, -30f, 0f), LightEnergy = 1.0f });
    }

    /// <summary>The picture of a model, or null if it has not been drawn yet.</summary>
    public Texture2D? Get(PackedScene? scene) => scene is not null && _done.TryGetValue(scene, out Texture2D? texture) ? texture : null;

    /// <summary>True when nothing is waiting to be drawn.</summary>
    public bool Idle => _current is null && _queue.Count == 0;

    public void Request(PackedScene? scene)
    {
        if (scene is null || !_requested.Add(scene)) return;
        _queue.Enqueue(scene);
    }

    public override void _Process(double delta)
    {
        if (_current is null)
        {
            if (_queue.Count == 0) return;
            _currentScene = _queue.Dequeue();
            _current = _currentScene.Instantiate<Node3D>();
            _stage.AddChild(_current);
            Frame(_current);
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            _framesLeft = FramesPerModel;
            return;
        }

        if (--_framesLeft > 0) return;
        Image image = _viewport.GetTexture().GetImage();
        _done[_currentScene!] = ImageTexture.CreateFromImage(image);
        _current.QueueFree();
        _current = null;
        _currentScene = null;
        if (_queue.Count > 0) return;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        Updated?.Invoke();
    }

    /// <summary>Points the camera at the model from the game's usual angle and fits it in the picture.</summary>
    private void Frame(Node3D model)
    {
        Aabb? bounds = null;
        Collect(model, Transform3D.Identity, ref bounds);
        Aabb box = bounds ?? new Aabb(Vector3.Zero, Vector3.One);
        Vector3 centre = box.GetCenter();
        Vector3 direction = new Vector3(1f, 0.82f, 1f).Normalized();
        _camera.Size = Mathf.Max(0.6f, box.Size.Length() * 1.02f);
        _camera.LookAtFromPosition(centre + direction * 30f, centre, Vector3.Up);
    }

    private static void Collect(Node node, Transform3D parent, ref Aabb? bounds)
    {
        Transform3D transform = node is Node3D spatial ? parent * spatial.Transform : parent;
        if (node is MeshInstance3D { Mesh: not null } mesh)
        {
            Aabb box = transform * mesh.Mesh.GetAabb();
            bounds = bounds is null ? box : bounds.Value.Merge(box);
        }

        foreach (Node child in node.GetChildren()) Collect(child, transform, ref bounds);
    }
}
