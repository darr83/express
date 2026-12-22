using Godot;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Build;
using SupermarketTycoon.Camera;
using SupermarketTycoon.Core;
using SupermarketTycoon.Dev;
using SupermarketTycoon.Persistence;
using SupermarketTycoon.UI;
using SupermarketTycoon.Views;

namespace SupermarketTycoon;

/// <summary>
/// Root of the game scene. Creates the world (daylight, town, camera, views, tools, interface) and connects
/// it all to the current simulation. It contains no game rules.
/// </summary>
public partial class Main : Node3D
{
    private bool? _gridShown;
    private int _resumeSpeed = 1;
    private double _sinceAutosave;
    private double _drift;

    public IsometricCameraRig CameraRig { get; private set; } = null!;
    public DaylightView Daylight { get; private set; } = null!;
    public NeighbourhoodView Town { get; private set; } = null!;
    public CarParkView CarPark { get; private set; } = null!;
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

    /// <summary>Whether the grid shows always, never, or only while something is being built or moved.</summary>
    public GridMode Grid { get; private set; } = GridMode.Building;

    public override void _Ready()
    {
        GameRoot game = GameRoot.Instance;

        // Closing the window saves the store first: see _Notification.
        GetTree().AutoAcceptQuit = false;
        GameOptions.ApplyScreen(GetWindow());
        GameOptions.Changed += OnOptions;

        Daylight = new DaylightView { Name = "Daylight" };
        Town = new NeighbourhoodView { Name = "Town" };
        CarPark = new CarParkView { Name = "CarPark" };
        Daylight.Setup(Town);
        CarPark.Setup(Town);
        AddChild(Daylight);
        AddChild(Town);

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
        AddChild(CarPark);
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
        if (Automation.Active) BindSimulation();
        else game.ShowBackdrop();

        if (SmokeTest.Requested) AddChild(new SmokeTest { Name = "SmokeTest" });
        if (Gallery.Requested) AddChild(new Gallery { Name = "Gallery" });
    }

    public override void _ExitTree()
    {
        GameRoot.Instance.SimulationReplaced -= BindSimulation;
        GameOptions.Changed -= OnOptions;
    }

    private void OnOptions() => GameOptions.ApplyScreen(GetWindow());

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        if (GameRoot.Instance.IsBackdrop || Automation.Active) GetTree().Quit();
        else UI.LeaveStore(quit: true);
    }

    private void BindSimulation()
    {
        GameRoot game = GameRoot.Instance;
        Simulation sim = game.Sim;
        _sinceAutosave = 0;
        Daylight.Bind(sim);
        Town.Bind(sim);
        CarPark.Bind(sim);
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
        if (!game.IsBackdrop) return;

        // The title screen looks across the shop floor from the right of the menu.
        _drift = 0;
        CameraRig.LookAt(BackdropView(0), 19f);
    }

    /// <summary>A slow wander round the shop for the title screen.</summary>
    private static Vector3 BackdropView(double time) =>
        new(14.5f + 3.5f * Mathf.Sin((float)time * 0.05f), 0, 17f + 2.5f * Mathf.Cos((float)time * 0.037f));

    public override void _Process(double delta)
    {
        // A long hitch must not turn into a leap of game time.
        GameRoot.Instance.Sim.Tick(System.Math.Min(delta, 0.1));

        Daylight.SetShadowReach(CameraRig.Camera.Position.Z + CameraRig.Camera.Size * 1.2f);
        if (GameRoot.Instance.IsBackdrop)
        {
            _drift += delta;
            CameraRig.LookAt(BackdropView(_drift), 19f);
            ShowGrid(false);
            return;
        }

        ShowGrid(Grid == GridMode.Always || (Grid == GridMode.Building && Build.Tool is not SelectTool { IsMoving: false }));
        AutosaveWhenDue(delta);
    }

    private void AutosaveWhenDue(double delta)
    {
        if (Automation.Active || GameOptions.AutosaveMinutes == 0) return;
        _sinceAutosave += delta;
        if (_sinceAutosave < GameOptions.AutosaveMinutes * 60) return;
        _sinceAutosave = 0;
        if (!GameRoot.Instance.HasUnsavedChanges) return;
        UI.Notify(GameRoot.Instance.Autosave() ?? "Autosaved.");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } || !Build.InputEnabled) return;
        if (@event.IsAction(InputSetup.CycleWalls, true)) CycleWallMode();
        else if (@event.IsAction(InputSetup.ToggleGrid, true)) CycleGrid();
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

    public void CycleGrid() => SetGrid((GridMode)(((int)Grid + 1) % 3));

    public void SetGrid(GridMode mode)
    {
        Grid = mode;
        UI.RefreshViewButtons();
    }

    private void ShowGrid(bool visible)
    {
        if (_gridShown == visible) return;
        _gridShown = visible;
        Ground.SetGridVisible(visible);
        Floors.SetGridVisible(visible);
    }
}

public enum GridMode { Building, Always, Never }
