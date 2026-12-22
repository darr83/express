using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Core.Common;
using SupermarketTycoon.Dev;
using SupermarketTycoon.Persistence;

namespace SupermarketTycoon.Views;

/// <summary>
/// Sunlight, sky and the lights inside the store. The sun follows the clock from a low, warm dawn through
/// white midday to dusk; at night the store is lit from its own ceiling lights and the street from its
/// lamps. Shadows and brightness are kept within limits so the store can always be read and built in.
/// </summary>
public partial class DaylightView : Node3D
{
    /// <summary>Metres between ceiling lights, and how many there may be at most.</summary>
    private const int LightSpacing = 5, MaxLights = 40;

    // Hour, height of the sun, its strength and colour, the ambient light's strength and colour, and the sky.
    private static readonly (float Hour, float Height, float Sun, Color SunColour, float Ambient, Color AmbientColour, Color Sky)[] Hours =
    {
        (0f, 52f, 0.10f, new("#9db8ff"), 0.34f, new("#6f86bd"), new("#121a2e")),
        (4f, 52f, 0.10f, new("#9db8ff"), 0.34f, new("#6f86bd"), new("#141d33")),
        (5.25f, 28f, 0.45f, new("#ffb27a"), 0.42f, new("#a9b4d6"), new("#8d8fb0")),
        (6f, 32f, 0.92f, new("#ffd09c"), 0.48f, new("#c2cde8"), new("#a0b4d2")),
        (7.5f, 38f, 1.06f, new("#ffe4bf"), 0.49f, new("#c9d6ee"), new("#a0c1de")),
        (10f, 48f, 1.18f, new("#fff1dc"), 0.50f, new("#cfe0f5"), new("#9cc3e0")),
        (14f, 52f, 1.18f, new("#fff5e6"), 0.50f, new("#cfe0f5"), new("#9cc3e0")),
        (18f, 38f, 1.02f, new("#ffe0b0"), 0.47f, new("#cbd3e6"), new("#a5bfd8")),
        (19.75f, 27f, 0.74f, new("#ffab74"), 0.48f, new("#bdb6d2"), new("#b08d93")),
        (21f, 40f, 0.14f, new("#8f9fe0"), 0.36f, new("#7c8cc0"), new("#2b3355")),
        (24f, 52f, 0.10f, new("#9db8ff"), 0.34f, new("#6f86bd"), new("#121a2e")),
    };

    private DirectionalLight3D _sun = null!;
    private Godot.Environment _environment = null!;
    private NeighbourhoodView _town = null!;
    private Simulation? _sim;
    private readonly List<OmniLight3D> _ceiling = new();
    private bool _roomsDirty;

    /// <summary>0 by day, 1 at night.</summary>
    public float Night { get; private set; }

    public void Setup(NeighbourhoodView town) => _town = town;

    public override void _Ready()
    {
        _environment = CreateEnvironment();
        AddChild(new WorldEnvironment { Name = "Environment", Environment = _environment });
        _sun = new DirectionalLight3D
        {
            Name = "Sun", LightAngularDistance = 0f, ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 260f, ShadowBlur = 1.3f, ShadowOpacity = 0.85f,
        };
        AddChild(_sun);
        ApplyQuality();
        GameOptions.Changed += ApplyQuality;
    }

    public void Bind(Simulation sim)
    {
        Unsubscribe();
        _sim = sim;
        sim.Building.FloorChanged += OnFloors;
        _roomsDirty = true;
        Light();
    }

    public override void _ExitTree()
    {
        GameOptions.Changed -= ApplyQuality;
        Unsubscribe();
    }

    private void Unsubscribe()
    {
        if (_sim is not null) _sim.Building.FloorChanged -= OnFloors;
    }

    private void OnFloors(TileRect _) => _roomsDirty = true;

    /// <summary>Shadows must reach everything the camera can see, however far back it is.</summary>
    public void SetShadowReach(float metres) => _sun.DirectionalShadowMaxDistance = metres;

    public override void _Process(double delta)
    {
        if (_sim is null) return;
        if (_roomsDirty)
        {
            _roomsDirty = false;
            HangLights(_sim.Building);
        }

        Light();
    }

    private void Light()
    {
        float hour = GameOptions.DayAndNight && _sim is not null ? (float)(_sim.Clock.MinuteOfDay / 60) : 13f;
        int i = 0;
        while (i < Hours.Length - 2 && Hours[i + 1].Hour <= hour) i++;
        var (a, b) = (Hours[i], Hours[i + 1]);
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((hour - a.Hour) / (b.Hour - a.Hour), 0f, 1f));

        // The sun crosses from the east to the west; the moon keeps to one side.
        float across = Mathf.Clamp((hour - 6f) / 14f, 0f, 1f);
        float heading = Mathf.Lerp(38f, -62f, across);
        _sun.RotationDegrees = new Vector3(-Mathf.Lerp(a.Height, b.Height, t), heading, 0f);
        _sun.LightColor = a.SunColour.Lerp(b.SunColour, t);
        _sun.LightEnergy = Mathf.Lerp(a.Sun, b.Sun, t);
        _environment.AmbientLightColor = a.AmbientColour.Lerp(b.AmbientColour, t);
        _environment.AmbientLightEnergy = Mathf.Lerp(a.Ambient, b.Ambient, t);
        _environment.BackgroundColor = a.Sky.Lerp(b.Sky, t);

        Night = 1f - Mathf.Clamp((_sun.LightEnergy - 0.14f) / 0.6f, 0f, 1f);
        _town.SetNight(Night);
        // Shop lights are always on; they only matter once the daylight goes.
        foreach (OmniLight3D light in _ceiling)
        {
            light.LightEnergy = 0.10f + 1.15f * Night;
            light.Visible = Night > 0.01f;
        }
    }

    /// <summary>Spreads ceiling lights evenly over the indoor floor.</summary>
    private void HangLights(BuildingModel b)
    {
        foreach (OmniLight3D light in _ceiling) light.QueueFree();
        _ceiling.Clear();
        int spacing = LightSpacing;
        List<Vector3> places;
        do
        {
            places = new List<Vector3>();
            for (int z = 0; z < b.DepthTiles; z += spacing)
                for (int x = 0; x < b.WidthTiles; x += spacing)
                {
                    // One light over the middle of whatever indoor floor there is in this square.
                    float sx = 0, sz = 0;
                    int n = 0;
                    for (int j = z; j < Mathf.Min(z + spacing, b.DepthTiles); j++)
                        for (int i = x; i < Mathf.Min(x + spacing, b.WidthTiles); i++)
                            if (b.HasIndoorFloor(new TilePos(i, j)))
                            {
                                sx += i + 0.5f;
                                sz += j + 0.5f;
                                n++;
                            }

                    if (n * 4 >= spacing * spacing) places.Add(new Vector3(sx / n, 3.3f, sz / n));
                }

            spacing++;
        }
        while (places.Count > MaxLights);

        foreach (Vector3 at in places)
        {
            var light = new OmniLight3D
            {
                Position = at, LightColor = new Color("#fff3df"), OmniRange = (spacing - 1) * 1.55f, OmniAttenuation = 0.9f, LightSpecular = 0.25f, ShadowEnabled = false,
            };
            _ceiling.Add(light);
            AddChild(light);
        }
    }

    private void ApplyQuality()
    {
        GraphicsQuality quality = Automation.Active ? GraphicsQuality.High : GameOptions.Quality;
        bool effects = !Automation.PlainRender;
        _environment.SsaoEnabled = effects && quality >= GraphicsQuality.Medium;
        _environment.SsilEnabled = effects && quality == GraphicsQuality.Ultra;
        _environment.GlowEnabled = effects && quality >= GraphicsQuality.Medium;
        _sun.ShadowEnabled = true;
        int shadows = quality switch { GraphicsQuality.Low => 2048, GraphicsQuality.Medium => 4096, _ => 8192 };
        RenderingServer.DirectionalShadowAtlasSetSize(shadows, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(quality switch
        {
            GraphicsQuality.Low => RenderingServer.ShadowQuality.Hard,
            GraphicsQuality.Medium => RenderingServer.ShadowQuality.SoftLow,
            GraphicsQuality.High => RenderingServer.ShadowQuality.SoftMedium,
            _ => RenderingServer.ShadowQuality.SoftUltra,
        });
        Viewport view = GetViewport();
        view.Msaa3D = quality switch { GraphicsQuality.Low => Viewport.Msaa.Disabled, GraphicsQuality.Medium => Viewport.Msaa.Msaa2X, GraphicsQuality.High => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Msaa8X };
        view.ScreenSpaceAA = quality == GraphicsQuality.Low ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        view.Scaling3DScale = quality == GraphicsQuality.Low ? 0.8f : 1f;
    }

    private static Godot.Environment CreateEnvironment() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        // Reflections come from a soft, neutral sky so steel, glass and polished floors have something to catch
        // without taking on a colour of their own.
        Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color("#8fa9c4"), SkyHorizonColor = new Color("#dfe5ea"), GroundBottomColor = new Color("#8a8884"), GroundHorizonColor = new Color("#cfd0d0"), SunAngleMax = 20f } },
        ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
        TonemapMode = Godot.Environment.ToneMapper.Aces,
        TonemapExposure = 0.80f,
        TonemapWhite = 6.0f,
        SsaoRadius = 0.9f,
        SsaoIntensity = 2.2f,
        SsaoPower = 1.4f,
        SsilRadius = 3f,
        SsilIntensity = 0.7f,
        GlowIntensity = 0.35f,
        GlowBloom = 0.02f,
        GlowHdrThreshold = 1.1f,
        AdjustmentEnabled = true,
        AdjustmentContrast = 1.05f,
        AdjustmentSaturation = 1.08f,
    };
}
