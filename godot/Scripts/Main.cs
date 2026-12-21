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
            RotationDegrees = new Vector3(-50f, -28f, 0f),
            LightColor = new Color("#fff4e0"),
            LightEnergy = 1.15f,
            LightAngularDistance = 0f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 260f,
            ShadowBlur = 1.3f,
            ShadowOpacity = 0.82f,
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
        if (Gallery.Requested) AddChild(new Gallery { Name = "Gallery" });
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

    /// <summary>"--plain-render" turns the screen-space effects off, for automated runs on machines without a graphics card.</summary>
    private static bool PlainRender => System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--plain-render") >= 0;

    private static Godot.Environment CreateEnvironment() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = new Color("#9cc3e0"),
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = new Color("#cfe0f5"),
        AmbientLightEnergy = 0.5f,
        // Reflections come from a soft procedural sky so metal, glass and polished floors have something to catch.
        Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color("#5d8fc9"), SkyHorizonColor = new Color("#cfe2f2"), GroundBottomColor = new Color("#56704a"), GroundHorizonColor = new Color("#cfe2f2"), SunAngleMax = 20f } },
        ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
        TonemapMode = Godot.Environment.ToneMapper.Aces,
        TonemapExposure = 0.95f,
        TonemapWhite = 6.0f,
        SsaoEnabled = !PlainRender,
        SsaoRadius = 0.9f,
        SsaoIntensity = 2.2f,
        SsaoPower = 1.4f,
        GlowEnabled = !PlainRender,
        GlowIntensity = 0.35f,
        GlowBloom = 0.02f,
        GlowHdrThreshold = 1.1f,
        AdjustmentEnabled = true,
        AdjustmentContrast = 1.06f,
        AdjustmentSaturation = 1.1f,
    };
}
