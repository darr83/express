using System;
using Godot;

namespace SupermarketTycoon.Persistence;

public enum GraphicsQuality
{
    Low,
    Medium,
    High,
    Ultra,
}

/// <summary>
/// The player's own settings (screen, graphics, sound, saving), kept in user://settings.cfg and shared
/// by every store. Changing one applies it at once and writes the file.
/// </summary>
public static class GameOptions
{
    private const string Path = "user://settings.cfg";
    private static readonly ConfigFile File = new();
    private static bool _loaded;

    /// <summary>Raised after any setting changes.</summary>
    public static event Action? Changed;

    public static bool Fullscreen { get => Get("screen", "fullscreen", false); set => Set("screen", "fullscreen", value); }
    public static bool VSync { get => Get("screen", "vsync", true); set => Set("screen", "vsync", value); }

    /// <summary>Size of the interface: 1 is normal.</summary>
    public static float InterfaceScale { get => Mathf.Clamp(Get("screen", "interface_scale", 1f), 0.75f, 1.5f); set => Set("screen", "interface_scale", value); }

    public static GraphicsQuality Quality
    {
        get => (GraphicsQuality)Mathf.Clamp(Get("graphics", "quality", (int)GraphicsQuality.High), 0, 3);
        set => Set("graphics", "quality", (int)value);
    }

    /// <summary>The light follows the clock from dawn to night. Off keeps it at midday.</summary>
    public static bool DayAndNight { get => Get("graphics", "day_and_night", true); set => Set("graphics", "day_and_night", value); }

    public static bool SoundOn { get => Get("audio", "enabled", true); set => Set("audio", "enabled", value); }
    public static float EffectsVolume { get => Mathf.Clamp(Get("audio", "effects", 0.8f), 0f, 1f); set => Set("audio", "effects", value); }
    public static float AmbienceVolume { get => Mathf.Clamp(Get("audio", "ambience", 0.7f), 0f, 1f); set => Set("audio", "ambience", value); }
    public static float MusicVolume { get => Mathf.Clamp(Get("audio", "music", 0.45f), 0f, 1f); set => Set("audio", "music", value); }

    /// <summary>Minutes of play between autosaves. 0 turns them off.</summary>
    public static int AutosaveMinutes { get => Mathf.Clamp(Get("game", "autosave_minutes", 5), 0, 60); set => Set("game", "autosave_minutes", value); }

    public static bool ShowGuide { get => Get("game", "show_guide", true); set => Set("game", "show_guide", value); }

    private static T Get<[MustBeVariant] T>(string section, string key, T otherwise)
    {
        if (!_loaded)
        {
            _loaded = true;
            File.Load(Path);
        }

        // A hand-edited or damaged file falls back to the default instead of stopping the game.
        Variant value = File.GetValue(section, key, Variant.From(otherwise));
        Variant.Type want = Variant.From(otherwise).VariantType;
        bool number = value.VariantType is Variant.Type.Int or Variant.Type.Float && want is Variant.Type.Int or Variant.Type.Float;
        return value.VariantType == want || number ? value.As<T>() : otherwise;
    }

    private static void Set<[MustBeVariant] T>(string section, string key, T value)
    {
        Get(section, key, value);   // makes sure the file has been read before it is written
        File.SetValue(section, key, Variant.From(value));
        File.Save(Path);
        Changed?.Invoke();
    }

    /// <summary>Applies the screen settings to the window. Automated runs keep the window they asked for.</summary>
    public static void ApplyScreen(Window window)
    {
        window.ContentScaleFactor = InterfaceScale;
        if (Dev.Automation.Active) return;
        DisplayServer.WindowMode mode = Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed;
        DisplayServer.WindowMode now = DisplayServer.WindowGetMode();
        bool isFull = now is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (isFull != Fullscreen) DisplayServer.WindowSetMode(mode);
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }
}
