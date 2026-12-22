using System;
using Godot;
using SupermarketTycoon.Bridge;

namespace SupermarketTycoon.Camera;

/// <summary>
/// Orthographic isometric camera. The rig sits on the ground at the point being looked at; the camera
/// looks down at it at a fixed pitch from one of four compass directions.
///
///   CameraRig (this, position = focus point)
///    └─ Yaw   (rotation Y = 45° + n × 90°)
///        └─ Pitch (rotation X = −30°)
///            └─ Camera3D (orthogonal, pulled back along +Z)
/// </summary>
public partial class IsometricCameraRig : Node3D
{
    public const float PitchDegrees = 30f;
    public const float MinSize = 5f;
    public const float MaxSize = 160f;

    private Node3D _yaw = null!;
    private Node3D _pitch = null!;
    private Vector3 _focusTarget;
    private float _sizeTarget = 30f;
    private float _yawTargetDegrees = 45f;
    private int _yawStep;
    private bool _dragging;
    private Rect2 _bounds = new(0, 0, 48, 32);

    public Camera3D Camera { get; private set; } = null!;

    /// <summary>True while a menu is open, so the keyboard and mouse leave the view alone.</summary>
    public bool Locked { get; set; }

    /// <summary>Which of the four view directions is active (0 to 3).</summary>
    public int YawStep => _yawStep;

    /// <summary>Raised when the view is rotated to another of the four directions.</summary>
    public event Action? ViewRotated;

    /// <summary>
    /// The horizontal direction the camera looks in, as signs on X and Z. Used to decide which walls
    /// are in front of the interior and should be cut away.
    /// </summary>
    public (int X, int Z) ViewSigns
    {
        get
        {
            float yaw = Mathf.DegToRad(45f + _yawStep * 90f);
            return (-Mathf.Sign(Mathf.Sin(yaw)), -Mathf.Sign(Mathf.Cos(yaw)));
        }
    }

    public override void _Ready()
    {
        _yaw = new Node3D { Name = "Yaw" };
        _pitch = new Node3D { Name = "Pitch" };
        Camera = new Camera3D
        {
            Name = "Camera",
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = _sizeTarget,
            Near = 0.5f,
            Current = true,
        };
        AddChild(_yaw);
        _yaw.AddChild(_pitch);
        _pitch.AddChild(Camera);
        _yaw.RotationDegrees = new Vector3(0, _yawTargetDegrees, 0);
        _pitch.RotationDegrees = new Vector3(-PitchDegrees, 0, 0);
        ApplySize(_sizeTarget);
    }

    /// <summary>Limits panning to the plot (plus a margin) and centres the view on it.</summary>
    public void FramePlot(float widthM, float depthM)
    {
        _bounds = new Rect2(0, 0, widthM, depthM);
        _focusTarget = new Vector3(widthM * 0.5f, 0, depthM * 0.5f);
        Position = _focusTarget;
        _sizeTarget = Mathf.Clamp(Mathf.Max(widthM, depthM) * 0.68f, MinSize, MaxSize);
        ApplySize(_sizeTarget);
    }

    public void RotateView(int steps)
    {
        _yawStep = ((_yawStep + steps) % 4 + 4) % 4;
        _yawTargetDegrees += steps * 90f;
        ViewRotated?.Invoke();
    }

    /// <summary>Moves the view to look at a point on the ground and sets how many metres the view is tall.</summary>
    public void LookAt(Vector3 ground, float size)
    {
        _focusTarget = new Vector3(ground.X, 0, ground.Z);
        _sizeTarget = Mathf.Clamp(size, MinSize, MaxSize);
    }

    public void Zoom(float factor) => _sizeTarget = Mathf.Clamp(_sizeTarget * factor, MinSize, MaxSize);

    /// <summary>The point on the ground (y = 0) under a screen position, or null if the ray is parallel to it.</summary>
    public Vector3? GroundPoint(Vector2 screenPosition)
    {
        Vector3 origin = Camera.ProjectRayOrigin(screenPosition);
        Vector3 direction = Camera.ProjectRayNormal(screenPosition);
        if (Mathf.Abs(direction.Y) < 1e-5f) return null;
        float t = -origin.Y / direction.Y;
        return origin + direction * t;
    }

    public (Vector3 Origin, Vector3 Direction) Ray(Vector2 screenPosition) =>
        (Camera.ProjectRayOrigin(screenPosition), Camera.ProjectRayNormal(screenPosition));

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Keyboard panning, unless the player is typing in a text box.
        if (!Locked && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit) && !Input.IsKeyPressed(Key.Ctrl))
        {
            Vector2 input = Input.GetVector(InputSetup.PanLeft, InputSetup.PanRight, InputSetup.PanDown, InputSetup.PanUp);
            if (input != Vector2.Zero) PanScreen(input * _sizeTarget * 0.9f * dt);
            if (Input.IsActionPressed(InputSetup.ZoomIn)) Zoom(Mathf.Pow(0.3f, dt));
            if (Input.IsActionPressed(InputSetup.ZoomOut)) Zoom(Mathf.Pow(1f / 0.3f, dt));
        }

        float blend = 1f - Mathf.Exp(-14f * dt);
        Position = Position.Lerp(_focusTarget, blend);
        ApplySize(Mathf.Lerp(Camera.Size, _sizeTarget, blend));
        float yaw = Mathf.Lerp(_yaw.RotationDegrees.Y, _yawTargetDegrees, 1f - Mathf.Exp(-10f * dt));
        _yaw.RotationDegrees = new Vector3(0, yaw, 0);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Locked)
        {
            _dragging = false;
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                Zoom(0.88f);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                Zoom(1f / 0.88f);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } button:
                _dragging = button.Pressed;
                break;
            case InputEventMouseMotion motion when _dragging:
                // Convert the drag from pixels to metres on screen, then move the opposite way.
                float metresPerPixel = Camera.Size / GetViewport().GetVisibleRect().Size.Y;
                PanScreen(new Vector2(-motion.Relative.X, motion.Relative.Y) * metresPerPixel, immediate: true);
                break;
            case InputEventKey { Pressed: true, Echo: false } when @event.IsAction(InputSetup.RotateViewLeft, true):
                RotateView(-1);
                break;
            case InputEventKey { Pressed: true, Echo: false } when @event.IsAction(InputSetup.RotateViewRight, true):
                RotateView(1);
                break;
        }
    }

    /// <summary>Moves the focus by an amount given in screen-space metres (x = right, y = up).</summary>
    private void PanScreen(Vector2 screenMetres, bool immediate = false)
    {
        float yaw = Mathf.DegToRad(_yawTargetDegrees);
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        var forward = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        // The ground is foreshortened vertically on screen by sin(pitch).
        float vertical = screenMetres.Y / Mathf.Sin(Mathf.DegToRad(PitchDegrees));
        _focusTarget += right * screenMetres.X + forward * vertical;

        const float margin = 6f;
        _focusTarget.X = Mathf.Clamp(_focusTarget.X, _bounds.Position.X - margin, _bounds.End.X + margin);
        _focusTarget.Z = Mathf.Clamp(_focusTarget.Z, _bounds.Position.Y - margin, _bounds.End.Y + margin);
        if (immediate) Position = _focusTarget;
    }

    private void ApplySize(float size)
    {
        Camera.Size = size;
        // An orthographic camera shows the same picture from any distance, so it is kept far enough back
        // that neither the near plane nor tall objects ever clip, whatever the zoom.
        float distance = size * 1.2f + 40f;
        Camera.Position = new Vector3(0, 0, distance);
        Camera.Far = distance * 2f + 100f;
    }
}
