using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using SupermarketTycoon.Assets;
using SupermarketTycoon.Bridge;
using SupermarketTycoon.Core;
using SupermarketTycoon.Core.Building;
using SupermarketTycoon.Persistence;
using SupermarketTycoon.Views;

namespace SupermarketTycoon.Dev;

/// <summary>
/// Checks of what turned the simulation into a finished game: packaging, the ready-built store, the title
/// screen, menus, settings, autosave, the guide, daylight and the car park. "--smoke-test --part=release" runs only these.
/// </summary>
public partial class SmokeTest
{
    private static bool ReleaseOnly => Array.IndexOf(OS.GetCmdlineUserArgs(), "--part=release") >= 0;
    private static bool MainOnly => Array.IndexOf(OS.GetCmdlineUserArgs(), "--part=main") >= 0;

    private async Task ReleaseChecks()
    {
        PackagingChecks();
        await TitleAndMenuChecks();
        await StarterStoreChecks();
    }

    private void PackagingChecks()
    {
        AssetRegistry assets = GameRoot.Instance.Assets;
        int products = assets.Core.Products.Count, plain = 0, noPicture = 0;
        var shapes = new HashSet<int>();
        var brands = new HashSet<string>();
        for (int i = 0; i < products; i++)
        {
            if (!assets.Packaging.HasLabel(i)) plain++;
            if (assets.Packaging.PictureOf(i) is null) noPicture++;
            shapes.Add(assets.Packaging.ShapeOf(i));
            brands.Add(assets.Core.Products[i].Brand);
        }

        Check(plain == 0 && noPicture == 0, $"every one of the {products} products has a printed label and a menu picture ({plain} plain, {noPicture} without a picture)");
        Check(shapes.Count == PackagingLibrary.Shapes.Length, $"all {PackagingLibrary.Shapes.Length} pack shapes are used ({shapes.Count})");
        Check(brands.Count >= 45, $"{brands.Count} brands are on sale");
    }

    private async Task TitleAndMenuChecks()
    {
        GameRoot game = GameRoot.Instance;
        UI.UIRoot ui = _main.UI;
        game.ShowBackdrop();
        await Frames(3);
        Check(ui.Title.Visible && !_main.Build.InputEnabled && _main.CameraRig.Locked, "the title screen shows and the world behind it cannot be touched");
        Check(!game.HasUnsavedChanges && game.Sim.Customers.Customers.Count > 0, "a busy store trades behind the title screen");
        await ClickButton("How to play");
        Check(ui.Help.Visible, "How to play opens");
        await Key(Godot.Key.Escape);
        Check(!ui.Help.Visible && ui.Title.Visible, "and Esc closes it");
        await ClickButton("New store");
        Check(ui.NewGame.Visible && ui.NewGame.ReadyBuilt, "New store offers the ready-built shop first");
        ui.NewGame.ChooseStart(readyBuilt: false);
        await ClickButton("Start new store");
        await Frames(35);
        Check(!ui.Title.Visible && !game.IsBackdrop && game.Sim.Building.Objects.Count == 0 && _main.Build.InputEnabled, "starting an empty plot leaves the title screen");
        bool guide = GameOptions.ShowGuide;
        try
        {
            GameOptions.ShowGuide = true;
            await Frames(35);
            Check(ui.Guide.Visible && ui.Guide.DoneCount == 0, $"the getting-started list shows on an empty plot ({ui.Guide.DoneCount} ticked)");
            if (_screenshotDir is not null) await Screenshot("14_guide");
        }
        finally
        {
            GameOptions.ShowGuide = guide;
        }

        // Esc goes to the pause menu, which stops the clock and starts it again.
        game.Sim.Clock.SetSpeed(2);
        await Key(Godot.Key.Escape);
        Check(ui.Pause.Visible && game.Sim.Clock.Speed == 0 && !_main.Build.InputEnabled, "Esc pauses the game and opens the menu");
        await Key(Godot.Key.Escape);
        Check(!ui.Pause.Visible && game.Sim.Clock.Speed == 2, "Esc again carries on at the same speed");
        game.Sim.Clock.SetSpeed(0);

        // Settings are kept in the file and applied at once.
        float music = GameOptions.MusicVolume;
        GraphicsQuality quality = GameOptions.Quality;
        try
        {
            GameOptions.MusicVolume = 0.2f;
            GameOptions.Quality = GraphicsQuality.Low;
            var file = new ConfigFile();
            Check(file.Load("user://settings.cfg") == Error.Ok && Mathf.IsEqualApprox(file.GetValue("audio", "music").AsSingle(), 0.2f), "settings are written to their file");
        }
        finally
        {
            GameOptions.MusicVolume = music;
            GameOptions.Quality = quality;
        }
    }

    private async Task StarterStoreChecks()
    {
        GameRoot game = GameRoot.Instance;
        byte[]? kept = System.IO.File.Exists(SaveSlotService.PathOf(SaveSlotService.AutosaveSlot)) ? SaveSlotService.Read(SaveSlotService.AutosaveSlot) : null;
        try
        {
            game.NewGame(new GameSettings { Seed = 11, Breakdowns = false }, "Smoke Stores", readyBuilt: true);
            await Frames(3);
            Simulation sim = game.Sim;
            Check(sim.Building.Objects.Count > 60 && sim.Staff.Employees.Count >= 12 && sim.Finance.Balance == new GameSettings().StartingMoneyPence,
                $"the ready-built store has {sim.Building.Objects.Count} pieces of equipment and {sim.Staff.Employees.Count} staff, and the money is untouched");
            Check(_main.CarPark.Count.Bays >= 8, $"{_main.CarPark.Count.Bays} parking bays are marked out");

            sim.AdvanceMinutes((12 - sim.Clock.MinuteOfDay / 60) * 60);
            sim.Clock.SetSpeed(4);
            await Frames(25);
            Check(_main.Daylight.Night < 0.01f, "it is broad daylight at midday");
            (int trolleys, int baskets) = _main.Customers.Drawn;
            Check(trolleys > 0 && baskets > 0, $"shoppers have {trolleys} trolleys and {baskets} baskets");
            Check(_main.CarPark.Count.Cars > 0, $"{_main.CarPark.Count.Cars} cars are parked");
            Check(_main.Walls.OpenDoors > 0, "the automatic doors are open for people coming in");
            if (_screenshotDir is not null) await Screenshot("15_ready_built");

            // Autosave, spoil the store, and come back to it from the title screen.
            sim.Clock.SetSpeed(0);
            Check(game.Autosave() is null, "the store autosaves");
            int objects = sim.Building.Objects.Count, minute = (int)sim.Clock.TotalMinutes;
            game.ShowBackdrop();
            await Frames(3);
            await ClickButton("Continue");
            Check(!game.IsBackdrop && game.StoreName == "Smoke Stores" && game.Sim.Building.Objects.Count == objects && (int)game.Sim.Clock.TotalMinutes == minute,
                "Continue on the title screen picks the store up where it was");
            game.Sim.AdvanceMinutes((22.5 - game.Sim.Clock.MinuteOfDay / 60) * 60);
            await Frames(3);
            Check(_main.Daylight.Night > 0.95f, "it is dark at half past ten");
            if (_screenshotDir is not null) await Screenshot("16_night");
        }
        finally
        {
            if (kept is not null) SaveSlotService.Write(SaveSlotService.AutosaveSlot, kept);
            else SaveSlotService.Delete(SaveSlotService.AutosaveSlot);
        }
    }
}
