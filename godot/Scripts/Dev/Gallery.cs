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
/// and cut away, and quits. Nothing here changes the game.
/// </summary>
public partial class Gallery : Node
{
    public const int Slot = 9;

    private Main _main = null!;
    private string _dir = "";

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
        (string? error, _) = GameRoot.Instance.LoadFromSlot(Slot);
        if (error is not null) throw new InvalidOperationException($"no gallery store in slot {Slot}: {error}");
        Note($"loaded, pictures ready at {Time.GetTicksMsec()} ms");
        _main.UI.Visible = Array.IndexOf(OS.GetCmdlineUserArgs(), "--gallery-ui") >= 0;
        _main.SetGridVisible(false);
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
        _main.SetGridVisible(true);
        _main.CameraRig.RotateView(-1);
        await Shot("with_interface", shop, 30f);
        GD.Print("[gallery] done");
    }

    private async Task Shot(string name, Vector3 lookAt, float size)
    {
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
