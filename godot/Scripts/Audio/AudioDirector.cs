using System;
using System.Collections.Generic;
using Godot;
using SupermarketTycoon.Core;

namespace SupermarketTycoon.Audio;

/// <summary>
/// All of the game's sound. Every sound is synthesised when the game starts, so there are no audio
/// files to ship or license: button clicks, the till, building, alerts and the murmur of a busy shop.
/// </summary>
public partial class AudioDirector : Node
{
    private const int Rate = 22050;
    private const string SettingsPath = "user://settings.cfg";

    private readonly Dictionary<string, AudioStreamWav> _sounds = new();
    private readonly List<AudioStreamPlayer> _voices = new();
    private readonly Dictionary<string, double> _lastPlayed = new();
    private AudioStreamPlayer _ambience = null!;
    private Simulation? _sim;
    private double _time;
    private float _murmur;
    private bool _enabled = true;

    public static AudioDirector? Instance { get; private set; }

    /// <summary>How many sounds have been started since the game began (for automated tests).</summary>
    public int Played { get; private set; }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (!value) _ambience.VolumeDb = -80;
            var file = new ConfigFile();
            file.Load(SettingsPath);
            file.SetValue("audio", "enabled", value);
            file.Save(SettingsPath);
        }
    }

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        Unbind();
        // Let go of the generated sounds so nothing is left behind when the game closes.
        foreach (AudioStreamPlayer voice in _voices)
        {
            voice.Stop();
            voice.Stream = null;
        }

        if (_ambience is not null)
        {
            _ambience.Stop();
            _ambience.Stream = null;
        }

        foreach (AudioStreamWav sound in _sounds.Values) sound.Dispose();
        _sounds.Clear();
    }

    public override void _Ready()
    {
        var file = new ConfigFile();
        if (file.Load(SettingsPath) == Error.Ok) _enabled = file.GetValue("audio", "enabled", true).AsBool();

        _sounds["click"] = Tone(0.045, t => Math.Sin(t * 2 * Math.PI * 1400) * Decay(t, 0.012) * 0.35);
        _sounds["place"] = Tone(0.16, t => (Math.Sin(t * 2 * Math.PI * (150 - 260 * t)) * 0.8 + Noise(t) * 0.25 * Decay(t, 0.01)) * Decay(t, 0.05) * 0.6);
        _sounds["remove"] = Tone(0.14, t => Noise(t) * Decay(t, 0.035) * 0.3 + Math.Sin(t * 2 * Math.PI * 220) * Decay(t, 0.04) * 0.25);
        _sounds["error"] = Tone(0.2, t => Math.Sign(Math.Sin(t * 2 * Math.PI * 140)) * (t < 0.18 ? 1 : 0) * 0.16);
        _sounds["till"] = Tone(0.12, t => Math.Sin(t * 2 * Math.PI * 1960) * Decay(t, 0.03) * 0.22);
        _sounds["chime"] = Tone(0.5, t => (Math.Sin(t * 2 * Math.PI * 880) * Decay(t, 0.16) + (t > 0.12 ? Math.Sin((t - 0.12) * 2 * Math.PI * 1320) * Decay(t - 0.12, 0.18) : 0)) * 0.25);
        _sounds["alert"] = Tone(0.5, t => (Math.Sin(t * 2 * Math.PI * 520) * Decay(t, 0.14) + (t > 0.16 ? Math.Sin((t - 0.16) * 2 * Math.PI * 390) * Decay(t - 0.16, 0.2) : 0)) * 0.3);
        _sounds["lorry"] = Tone(0.9, t => (Math.Sin(t * 2 * Math.PI * 55) + Math.Sin(t * 2 * Math.PI * 82.5) * 0.5 + Noise(t) * 0.2) * Math.Sin(Math.Min(1, t / 0.9) * Math.PI) * 0.28);

        for (int i = 0; i < 8; i++)
        {
            var voice = new AudioStreamPlayer { Name = $"Voice{i}" };
            AddChild(voice);
            _voices.Add(voice);
        }

        _ambience = new AudioStreamPlayer { Name = "Ambience", Stream = Murmur(), VolumeDb = -80 };
        AddChild(_ambience);
        _ambience.Play();
    }

    public void Bind(Simulation sim)
    {
        Unbind();
        _sim = sim;
        sim.Customers.Paid += OnPaid;
        sim.Construction.HistoryChanged += OnBuilt;
        sim.Market.DeliveryArrived += OnDelivery;
    }

    private void Unbind()
    {
        if (_sim is null) return;
        _sim.Customers.Paid -= OnPaid;
        _sim.Construction.HistoryChanged -= OnBuilt;
        _sim.Market.DeliveryArrived -= OnDelivery;
        _sim = null;
    }

    private void OnPaid(Core.Customers.Customer c, long pence) => Play("till", 0.12);

    private void OnBuilt() => Play("place", 0.05);

    private void OnDelivery(Core.Economy.Delivery d) => Play("lorry", 1.0);

    /// <summary>Plays a named sound, unless the same one played less than <paramref name="gap"/> seconds ago.</summary>
    public void Play(string name, double gap = 0.03)
    {
        if (!_enabled || !_sounds.TryGetValue(name, out AudioStreamWav? stream)) return;
        if (_lastPlayed.TryGetValue(name, out double last) && _time - last < gap) return;
        _lastPlayed[name] = _time;
        foreach (AudioStreamPlayer voice in _voices)
        {
            if (voice.Playing) continue;
            voice.Stream = stream;
            voice.Play();
            Played++;
            return;
        }
    }

    public override void _Process(double delta)
    {
        _time += delta;
        // The murmur follows how busy the shop is, and stops when the clock is paused.
        float target = 0;
        if (_enabled && _sim is not null && _sim.Clock.Speed > 0) target = Mathf.Clamp(_sim.Customers.Customers.Count / 60f, 0f, 1f);
        _murmur = Mathf.MoveToward(_murmur, target, (float)delta * 0.5f);
        _ambience.VolumeDb = _murmur <= 0.001f ? -80 : Mathf.LinearToDb(_murmur * 0.22f);
    }

    private static double Decay(double t, double tau) => Math.Exp(-t / tau);

    private static double Noise(double t)
    {
        // Cheap repeatable noise: good enough for a click or a thud.
        double x = Math.Sin(t * 91345.37) * 43758.5453;
        return (x - Math.Floor(x)) * 2 - 1;
    }

    private static AudioStreamWav Tone(double seconds, Func<double, double> wave)
    {
        int n = (int)(seconds * Rate);
        byte[] data = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double fade = Math.Min(1.0, (n - i) / (Rate * 0.004));   // no click at the end
            short v = (short)(Math.Clamp(wave(t) * fade, -1, 1) * short.MaxValue);
            data[i * 2] = (byte)(v & 0xff);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xff);
        }

        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
    }

    /// <summary>Four seconds of low, slowly wavering noise that loops without a seam: a room full of people.</summary>
    private static AudioStreamWav Murmur()
    {
        const double seconds = 4.0;
        int n = (int)(seconds * Rate);
        var rng = new Random(7);
        double[] raw = new double[n];
        double low = 0, lower = 0;
        // Two passes round the loop so the filter has settled where the end meets the start.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                double white = rng.NextDouble() * 2 - 1;
                low += (white - low) * 0.06;
                lower += (low - lower) * 0.02;
                double t = (double)i / Rate;
                double swell = 0.7 + 0.3 * Math.Sin(t * 2 * Math.PI * 0.5) * Math.Sin(t * 2 * Math.PI * 1.25);
                if (pass == 1) raw[i] = (low - lower) * swell * 9.0;
            }

        byte[] data = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            short v = (short)(Math.Clamp(raw[i], -1, 1) * short.MaxValue);
            data[i * 2] = (byte)(v & 0xff);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xff);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = n,
        };
    }
}
