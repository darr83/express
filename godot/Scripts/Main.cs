using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Build;
using SupermarketTycoon.Camera;
using SupermarketTycoon.Core;
using SupermarketTycoon.Dev;
using SupermarketTycoon.UI;
using SupermarketTycoon.Views;

namespace SupermarketTycoon;

/// <summary>
/// Root of the game scene. Creates the world (lighting, camera, views, tools, interface) and connects
/// it all to the current simulation. It contains no game rules.
/// </summary>
public partial class Main : Node3D
{
    private DirectionalLight3D _sun = null!;
    private bool _gridVisible = true;
    private int _resumeSpeed = 1;

    public IsometricCameraRig CameraRig { get; private set; } = null!;
    public GroundView Ground { get; private set; } = null!;
    public FloorView Floors { get; private set; } = null!;
    public WallView Walls { get; private set; } = null!;
    public ObjectView Objects { get; private set; } = null!;
    public ZoneView Zones { get; private set; } = null!;
    public ProductView Products { get; private set; } = null!;
    public CustomerView Customers { get; private set; } = null!;
    public StaffView Staff { get; private set; } = null!;
    public DeliveryView Deliveries { get; private set; } = null!;
    public BreakdownView Breakdowns { get; private set; } = null!;
    public SupermarketTycoon.Audio.AudioDirector Sound { get; private set; } = null!;
    public ThumbnailRenderer Thumbnails { get; private set; } = null!;
    public PreviewLayer Preview { get; private set; } = null!;
    public BuildController Build { get; private set; } = null!;
    public UIRoot UI { get; private set; } = null!;

    public bool GridVisible => _gridVisible;

    public override void _Ready()
    {
        GameRoot game = GameRoot.Instance;

        AddChild(new WorldEnvironment { Name = "Environment", Environment = CreateEnvironment() });
        _sun = new DirectionalLight3D
        {
            Name = "Sun",
            RotationDegrees = new Vector3(-52f, -25f, 0f),
            LightEnergy = 1.0f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            ShadowBlur = 1.2f,
        };
        AddChild(_sun);

        CameraRig = new IsometricCameraRig { Name = "CameraRig" };
        Ground = new GroundView { Name = "Ground" };
        Floors = new FloorView { Name = "Floors" };
        Walls = new WallView { Name = "Walls" };
        Objects = new ObjectView { Name = "Objects" };
        Zones = new ZoneView { Name = "Zones" };
        Products = new ProductView { Name = "Products" };
        Customers = new CustomerView { Name = "Customers" };
        Staff = new StaffView { Name = "Staff" };
        Thumbnails = new ThumbnailRenderer { Name = "Thumbnails" };
        Preview = new PreviewLayer { Name = "Preview" };
        Build = new BuildController { Name = "BuildController" };
        UI = new UIRoot { Name = "UI" };
        AddChild(CameraRig);
        AddChild(Ground);
        AddChild(Floors);
        AddChild(Walls);
        AddChild(Objects);
        AddChild(Zones);
        AddChild(Products);
        AddChild(Customers);
        AddChild(Staff);
        Deliveries = new DeliveryView { Name = "Deliveries" };
        AddChild(Deliveries);
        Breakdowns = new BreakdownView { Name = "Breakdowns" };
        AddChild(Breakdowns);
        Sound = new SupermarketTycoon.Audio.AudioDirector { Name = "Audio" };
        AddChild(Sound);
        AddChild(Thumbnails);
        AddChild(Preview);
        AddChild(Build);
        AddChild(UI);

        Build.Setup(game.Assets, CameraRig, Preview, Objects, Walls, Zones);
        UI.Setup(this);
        game.SimulationReplaced += BindSimulation;
        BindSimulation();

        if (SmokeTest.Requested) AddChild(new SmokeTest { Name = "SmokeTest" });
    }

    public override void _ExitTree() => GameRoot.Instance.SimulationReplaced -= BindSimulation;

    private void BindSimulation()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;
        Ground.Bind(sim);
        Floors.Bind(sim, game.Assets);
        Walls.Bind(sim, game.Assets, CameraRig);
        Objects.Bind(sim, game.Assets);
        Zones.Bind(sim, CameraRig);
        Products.Bind(sim, game.Assets, Objects);
        Customers.Bind(sim);
        Staff.Bind(sim);
        Deliveries.Bind(sim);
        Breakdowns.Bind(sim);
        Sound.Bind(sim);
        Build.Bind(sim);
        CameraRig.FramePlot(sim.Building.WidthTiles, sim.Building.DepthTiles);
        UI.BindSimulation(sim);
    }

    public override void _Process(double delta)
    {
        // A long hitch must not turn into a leap of game time.
        GameRoot.Instance.Sim.Tick(System.Math.Min(delta, 0.1));

        // Shadows must reach everything the camera can see, however far back it is.
        _sun.DirectionalShadowMaxDistance = CameraRig.Camera.Position.Z + CameraRig.Camera.Size * 1.2f;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } || !Build.InputEnabled) return;
        if (@event.IsAction(InputSetup.CycleWalls, true)) CycleWallMode();
        else if (@event.IsAction(InputSetup.ToggleGrid, true)) SetGridVisible(!_gridVisible);
        else if (@event.IsAction(InputSetup.TogglePause, true)) TogglePause();
        else if (@event.IsAction(InputSetup.Speed1, true)) GameRoot.Instance.Sim.Clock.SetSpeed(1);
        else if (@event.IsAction(InputSetup.Speed2, true)) GameRoot.Instance.Sim.Clock.SetSpeed(2);
        else if (@event.IsAction(InputSetup.Speed3, true)) GameRoot.Instance.Sim.Clock.SetSpeed(4);
        else if (@event.IsAction(InputSetup.Speed4, true)) GameRoot.Instance.Sim.Clock.SetSpeed(8);
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Pauses the clock, or resumes it at the speed it last ran at.</summary>
    public void TogglePause()
    {
        Core.Time.GameClock clock = GameRoot.Instance.Sim.Clock;
        if (clock.Speed == 0) clock.SetSpeed(_resumeSpeed);
        else
        {
            _resumeSpeed = clock.Speed;
            clock.SetSpeed(0);
        }
    }

    public void CycleWallMode()
    {
        Walls.Mode = Walls.Mode switch
        {
            WallViewMode.Cutaway => WallViewMode.Up,
            WallViewMode.Up => WallViewMode.Down,
            _ => WallViewMode.Cutaway,
        };
        UI.RefreshViewButtons();
    }

    public void SetZonesVisible(bool visible)
    {
        Zones.Shown = visible;
        UI.RefreshViewButtons();
    }

    public void SetGridVisible(bool visible)
    {
        _gridVisible = visible;
        Ground.SetGridVisible(visible);
        Floors.SetGridVisible(visible);
        UI.RefreshViewButtons();
    }

    private static Godot.Environment CreateEnvironment() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = new Color("#9cc3e0"),
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = new Color("#dfe8f2"),
        AmbientLightEnergy = 0.45f,
        TonemapMode = Godot.Environment.ToneMapper.Filmic,
        SsaoEnabled = true,
        SsaoRadius = 0.6f,
        SsaoIntensity = 1.6f,
    };
}
