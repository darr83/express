using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Persistence;
using SupermarketTycoon.Persistence;

namespace SupermarketTycoon.Bridge;

/// <summary>
/// The single autoload. Owns the content registry and the current <see cref="Simulation"/>, and is the
/// place where a game is started, saved and loaded. Views and UI read the simulation from here and
/// re-bind when <see cref="SimulationReplaced"/> fires.
/// </summary>
public partial class GameRoot : Node
{
    public static GameRoot Instance { get; private set; } = null!;

    public AssetRegistry Assets { get; private set; } = null!;
    public Simulation Sim { get; private set; } = null!;

    /// <summary>Name of the store, shown in the interface and stored in saves.</summary>
    public string StoreName { get; set; } = "My Supermarket";

    /// <summary>True when the building has changed or time has passed since it was last saved, loaded or created.</summary>
    public bool HasUnsavedChanges => !IsBackdrop && (_changed || Math.Abs(Sim.Clock.TotalMinutes - _savedAtMinute) > 1);

    /// <summary>True while the simulation is only the scenery behind the title screen.</summary>
    public bool IsBackdrop { get; private set; }

    private bool _changed;
    private double _savedAtMinute;

    /// <summary>Raised after a new game is started or a save is loaded.</summary>
    public event Action? SimulationReplaced;

    public override void _EnterTree()
    {
        Instance = this;
        InputSetup.EnsureActions();
        Assets = AssetRegistry.Load();
        Adopt(new Simulation(Assets.Core, new GameSettings()));
    }

    /// <summary>Starts a new store on an empty plot, or with a ready-built shop to take over.</summary>
    public void NewGame(GameSettings settings, string? name = null, bool readyBuilt = false)
    {
        IsBackdrop = false;
        StoreName = string.IsNullOrWhiteSpace(name) ? "My Supermarket" : name.Trim();
        // Every new game plays out differently unless a seed was asked for.
        if (settings.Seed == new GameSettings().Seed) settings = settings with { Seed = (int)(Time.GetTicksUsec() & 0x7fffffff) };
        var sim = new Simulation(Assets.Core, settings);
        if (readyBuilt)
            foreach (string problem in StarterStore.Build(sim)) GD.PushWarning($"Ready-built store: {problem}");
        Adopt(sim);
        SimulationReplaced?.Invoke();
    }

    /// <summary>Puts a busy shop behind the title screen.</summary>
    public void ShowBackdrop()
    {
        var sim = new Simulation(Assets.Core, new GameSettings { UnlimitedMoney = true, Breakdowns = false });
        foreach (string problem in StarterStore.Build(sim)) GD.PushWarning($"Title screen store: {problem}");
        sim.AdvanceMinutes(4.5 * 60);
        sim.Clock.SetSpeed(1);
        IsBackdrop = true;
        Adopt(sim);
        SimulationReplaced?.Invoke();
    }

    /// <summary>Saves to the autosave slot. The player's own saves, and whether they are up to date, are unaffected.</summary>
    public string? Autosave()
    {
        if (IsBackdrop) return null;
        try
        {
            SaveSlotService.Write(SaveSlotService.AutosaveSlot, SaveSystem.Save(Sim, StoreName, DateTime.UtcNow));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushError($"Autosave failed: {e}");
            return $"The store could not be saved: {e.Message}";
        }
    }

    /// <summary>Saves the current game to a slot. Returns an error message, or null on success.</summary>
    public string? SaveToSlot(int slot, string name)
    {
        try
        {
            StoreName = string.IsNullOrWhiteSpace(name) ? StoreName : name.Trim();
            SaveSlotService.Write(slot, SaveSystem.Save(Sim, StoreName, DateTime.UtcNow));
            MarkSaved();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushError($"Save failed: {e}");
            return $"The game could not be saved: {e.Message}";
        }
    }

    /// <summary>Loads a slot. Returns an error message (null on success) and any warnings about dropped content.</summary>
    public (string? Error, IReadOnlyList<string> Warnings) LoadFromSlot(int slot)
    {
        try
        {
            LoadResult result = SaveSystem.Load(SaveSlotService.Read(slot), Assets.Core);
            IsBackdrop = false;
            StoreName = string.IsNullOrWhiteSpace(result.Meta.Name) ? "My Supermarket" : result.Meta.Name;
            Adopt(result.Simulation);
            SimulationReplaced?.Invoke();
            return (null, result.Warnings);
        }
        catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
        {
            GD.PushError($"Load failed: {e}");
            return (e is SaveFormatException ? e.Message : $"The save could not be read: {e.Message}", Array.Empty<string>());
        }
    }

    /// <summary>
    /// Enlarges the plot by the given number of metres on each side. The store keeps its layout; the
    /// construction history starts afresh. Returns an error message, or null on success.
    /// </summary>
    public string? ExpandPlot(int addLowX, int addHighX, int addLowZ, int addHighZ)
    {
        int width = Sim.Building.WidthTiles + addLowX + addHighX, depth = Sim.Building.DepthTiles + addLowZ + addHighZ;
        if (width > Simulation.MaxPlotSide || depth > Simulation.MaxPlotSide)
            return $"The plot cannot be more than {Simulation.MaxPlotSide} m long.";

        long cost = Sim.ExpansionCost(addLowX, addHighX, addLowZ, addHighZ);
        if (!Sim.Finance.TrySpend(Core.Economy.LedgerCategory.Construction, cost))
            return $"The land costs {Core.Economy.Finance.Format(cost)} and there is not the money.";

        Adopt(Sim.WithExpandedPlot(addLowX, addHighX, addLowZ, addHighZ));
        _changed = true;
        SimulationReplaced?.Invoke();
        return null;
    }

    private void Adopt(Simulation sim)
    {
        Sim = sim;
        MarkSaved();
        sim.Construction.HistoryChanged += () => _changed = true;
        sim.Stock.FixtureChanged += _ => _changed = true;
        sim.Stock.WarehouseChanged += () => _changed = true;
        sim.Stock.PriceChanged += _ => _changed = true;
        sim.Staff.TeamChanged += () => _changed = true;
    }

    private void MarkSaved()
    {
        _changed = false;
        _savedAtMinute = Sim.Clock.TotalMinutes;
    }
}
