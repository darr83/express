using System;
using Godot;

namespace SupermarketTycoon.Dev;

/// <summary>Whether the game is being driven by one of the development runs rather than by a player.</summary>
public static class Automation
{
    private static readonly string[] Arguments = OS.GetCmdlineUserArgs();

    /// <summary>True for the smoke test, the gallery and the tour: no title screen, no autosaves, fixed window.</summary>
    public static bool Active { get; } = SmokeTest.Requested || Gallery.Requested;

    /// <summary>"--plain-render" turns the screen-space effects off, for machines without a graphics card.</summary>
    public static bool PlainRender { get; } = Array.IndexOf(Arguments, "--plain-render") >= 0;
}
