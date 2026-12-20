using System;

namespace SupermarketTycoon.Core.Time;

public enum Season
{
    Winter,
    Spring,
    Summer,
    Autumn,
}

/// <summary>
/// The game calendar and clock. One game minute passes per real second at normal speed, so a day lasts
/// 24 minutes at 1x and 3 minutes at 8x.
/// </summary>
public sealed class GameClock
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>The speeds the player can choose. 0 is paused.</summary>
    public static readonly int[] Speeds = { 0, 1, 2, 4, 8 };

    /// <summary>Day 0 of every game: a Monday.</summary>
    public static readonly DateOnly StartDate = new(2027, 1, 4);

    private double _minute = 6 * 60;

    /// <summary>Whole days since the start of the game.</summary>
    public int Day { get; private set; }

    /// <summary>Minutes since midnight, with fractions.</summary>
    public double MinuteOfDay => _minute;

    public int Hour => (int)(_minute / 60);
    public int Minute => (int)(_minute % 60);

    /// <summary>0 (paused), 1, 2, 4 or 8.</summary>
    public int Speed { get; private set; } = 0;

    public DateOnly Date => StartDate.AddDays(Day);
    public DayOfWeek DayOfWeek => Date.DayOfWeek;

    public Season Season => Date.Month switch
    {
        12 or 1 or 2 => Season.Winter,
        3 or 4 or 5 => Season.Spring,
        6 or 7 or 8 => Season.Summer,
        _ => Season.Autumn,
    };

    /// <summary>Total minutes since the start of the game.</summary>
    public double TotalMinutes => Day * (double)MinutesPerDay + _minute;

    /// <summary>Raised at midnight with the number of the day that has just begun.</summary>
    public event Action<int>? DayStarted;

    public event Action? SpeedChanged;

    public void SetSpeed(int speed)
    {
        if (Array.IndexOf(Speeds, speed) < 0) throw new ArgumentOutOfRangeException(nameof(speed));
        if (speed == Speed) return;
        Speed = speed;
        SpeedChanged?.Invoke();
    }

    /// <summary>Moves the clock on by a number of game minutes, raising <see cref="DayStarted"/> for each midnight passed.</summary>
    public void AdvanceMinutes(double minutes)
    {
        if (minutes <= 0) return;
        _minute += minutes;
        while (_minute >= MinutesPerDay)
        {
            _minute -= MinutesPerDay;
            Day++;
            DayStarted?.Invoke(Day);
        }
    }

    /// <summary>Sets the clock when a save is loaded.</summary>
    public void Restore(int day, double minuteOfDay)
    {
        Day = Math.Max(0, day);
        _minute = Math.Clamp(minuteOfDay, 0, MinutesPerDay - 0.001);
    }

    public string TimeText => $"{Hour:00}:{Minute:00}";
    public string DateText => Date.ToString("ddd d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
}
