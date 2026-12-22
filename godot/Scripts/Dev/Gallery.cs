using System;
using System.Threading.Tasks;
using Godot;
using SupermarketTycoon.Bridge;

namespace SupermarketTycoon.Dev;

/// <summary>
/// Takes a fixed set of pictures of a saved store, for judging the look of the game after an art change:
///
///     godot --path godot -- --gallery=some/folder
///
/// It loads the store that "--smoke-test --keep-save" left in the last save slot, lets it trade for a
/// moment so people are walking about, then photographs it from far, middle and close, with walls up
/// and cut away, and quits. Nothing here changes the game. "--gallery-starter" photographs the ready-built
/// store instead, by day and by night, and needs no save;
/// with "--gallery-menus" as well it photographs the title screen, menus and windows; "--only=name,name" takes just those pictures.
/// </summary>
public partial class Gallery : Node
{
    public const int Slot = 9;

    private Main _main = null!;
    private string _dir = "";
    private string[] _only = Array.Empty<string>();

    public static bool Requested => Array.Exists(OS.GetCmdlineUserArgs(), a => a.StartsWith("--gallery=", StringComparison.Ordinal));

    public override void _Ready()
    {
        _main = GetParent<Main>();
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--gallery=", StringComparison.Ordinal)) _dir = arg["--gallery=".Length..];
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        int code = 0;
        try
        {
            await Run();
        }
        catch (Exception e)
        {
            GD.PrintErr($"[gallery] {e}");
            code = 1;
        }

        GetTree().Quit(code);
    }

    private async Task Run()
    {
        System.IO.Directory.CreateDirectory(_dir);
        Note($"started at {Time.GetTicksMsec()} ms");
        await Frames(5);
        Note($"5 frames at {Time.GetTicksMsec()} ms");
        string? only = Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--only=", StringComparison.Ordinal));
        if (only is not null) _only = only["--only=".Length..].Split(',');
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--gallery-starter") >= 0)
        {
            if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--gallery-menus") >= 0) await Menus();
            else await Starter();
            return;
        }

        (string? error, _) = GameRoot.Instance.LoadFromSlot(Slot);
        if (error is not null) throw new InvalidOperationException($"no gallery store in slot {Slot}: {error}");
        Note($"loaded, pictures ready at {Time.GetTicksMsec()} ms");
        _main.UI.Visible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--gallery-ui") >= 0;
        _main.SetGrid(GridMode.Never);
        GameRoot.Instance.Sim.Clock.SetSpeed(2);
        await Frames(90);

        var shop = new Vector3(20f, 0, 14f);
        await Shot("overview", shop, 30f);
        await Shot("shop_floor", new Vector3(17f, 0, 13f), 15f);
        await Shot("aisle_close", new Vector3(15f, 0, 12f), 8f);
        await Shot("checkouts", new Vector3(14f, 0, 18f), 8f);
        await Shot("stock_room", new Vector3(32f, 0, 13f), 10f);
        await Shot("front", new Vector3(16f, 0, 21f), 12f);
        _main.CycleWallMode();
        await Shot("walls_up", shop, 30f);
        _main.CameraRig.RotateView(2);
        await Shot("walls_up_behind", shop, 30f);
        _main.CameraRig.RotateView(-1);
        _main.CycleWallMode();
        _main.CycleWallMode();
        await Shot("rotated_close", new Vector3(18f, 0, 12f), 10f);
        _main.UI.Visible = true;
        _main.SetGrid(GridMode.Building);
        _main.CameraRig.RotateView(-1);
        await Shot("with_interface", shop, 30f);
        GD.Print("[gallery] done");
    }

    private async Task Menus()
    {
        UI.UIRoot ui = _main.UI;
        GameRoot.Instance.ShowBackdrop();
        await Frames(30);
        await Picture("menu_title");
        ui.NewGame.Open();
        await Picture("menu_new_store");
        ui.NewGame.Visible = false;
        ui.Settings.Open();
        await Picture("menu_settings");
        ui.Settings.Close();
        ui.Help.Open();
        await Picture("menu_help");
        ui.Help.Close();
        GameRoot.Instance.NewGame(new Core.GameSettings { Seed = 11, Breakdowns = false }, "Maple Lane Stores", readyBuilt: true);
        Core.Simulation sim = GameRoot.Instance.Sim;
        sim.AdvanceMinutes((11.5 - sim.Clock.MinuteOfDay / 60) * 60);
        _main.CameraRig.LookAt(new Vector3(21f, 0, 17f), 27f);
        await Frames(20);
        await Picture("store_interface");
        ui.Pause.Open();
        await Picture("menu_pause");
        ui.OpenSave();
        await Picture("menu_save");
        ui.CloseSaveLoad();
        ui.Pause.Close();
        ui.Products.Open();
        await Picture("window_products");
        ui.Products.Visible = false;
        foreach (Core.Building.PlacedObject o in sim.Building.Objects.Values)
            if (sim.Building.DefOf(o).Id == "gondola_double_1000")
            {
                (_main.Build.Tool as Build.SelectTool)?.SelectObject(o.Id);
                break;
            }

        await Picture("window_shelf");
        _main.Build.SetTool(new Build.SelectTool());
        ui.Staff.Open();
        await Picture("window_staff");
        ui.Staff.Visible = false;
        ui.Finance.Open();
        await Picture("window_finance");
        ui.Finance.Visible = false;
        ui.Manage.Open();
        await Picture("window_manage");
        ui.Manage.Visible = false;
        GameRoot.Instance.NewGame(new Core.GameSettings { Seed = 11 });
        await Frames(20);
        await Picture("empty_plot_guide");
        GD.Print("[gallery] done");
    }

    private async Task Picture(string name)
    {
        if (_only.Length > 0 && Array.IndexOf(_only, name) < 0) return;
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_dir, name + ".png"));
        Note($"{name} at {Time.GetTicksMsec()} ms");
    }

    private async Task Starter()
    {
        GameRoot.Instance.NewGame(new Core.GameSettings { Seed = 11, Breakdowns = false }, "Maple Lane Stores", readyBuilt: true);
        Core.Simulation sim = GameRoot.Instance.Sim;
        _main.UI.Visible = false;
        _main.SetGrid(GridMode.Never);
        sim.AdvanceMinutes((11.5 - sim.Clock.MinuteOfDay / 60) * 60);
        sim.Clock.SetSpeed(1);
        await Frames(40);
        await Shot("day_store", new Vector3(21f, 0, 17f), 27f);
        await Shot("day_street", new Vector3(24f, 0, 18f), 52f);
        await Shot("day_shelves", new Vector3(18.5f, 0, 14.5f), 5f);
        await Shot("day_aisle", new Vector3(17f, 0, 13f), 9f);
        await Shot("day_chillers", new Vector3(12f, 0, 13f), 7f);
        await Shot("day_wall", new Vector3(17f, 0, 9.5f), 7f);
        await Shot("day_people", new Vector3(20f, 0, 18f), 5f);
        await Shot("day_front", new Vector3(17f, 0, 24f), 16f);
        _main.UI.Visible = true;
        await Shot("day_interface", new Vector3(21f, 0, 17f), 27f);
        _main.UI.Visible = false;
        sim.AdvanceMinutes((19.0 - sim.Clock.MinuteOfDay / 60) * 60);
        await Shot("dusk_store", new Vector3(21f, 0, 18f), 32f);
        sim.AdvanceMinutes((21.2 - sim.Clock.MinuteOfDay / 60) * 60);
        await Shot("night_store", new Vector3(21f, 0, 18f), 32f);
        await Shot("night_aisle", new Vector3(18f, 0, 14f), 10f);
        GD.Print("[gallery] done");
    }

    private async Task Shot(string name, Vector3 lookAt, float size)
    {
        if (_only.Length > 0 && Array.IndexOf(_only, name) < 0) return;
        _main.CameraRig.LookAt(lookAt, size);
        await Frames(24);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(_dir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_dir, name + ".png"));
        Note($"{name} at {Time.GetTicksMsec()} ms");
    }

    /// <summary>Progress goes to a file because the engine holds back console output until it quits.</summary>
    private void Note(string text) => System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "log.txt"), text + "\n");

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
