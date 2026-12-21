using System;

namespace SupermarketTycoon.Core.Time;

/// <summary>What is special about a date for a British supermarket.</summary>
/// <param name="Name">The occasion, or an empty string for an ordinary day.</param>
/// <param name="DemandFactor">Multiplier on footfall.</param>
/// <param name="LargeStoresClosed">True on the days large shops must stay shut by law.</param>
public readonly record struct CalendarDay(string Name, double DemandFactor, bool LargeStoresClosed)
{
    public bool IsSpecial => Name.Length > 0;
}

/// <summary>The trading calendar: bank holidays, seasonal occasions and school holidays.</summary>
public static class Calendar
{
    /// <summary>Easter Sunday for a year (the anonymous Gregorian algorithm).</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    private static DateOnly FirstMonday(int year, int month)
    {
        var d = new DateOnly(year, month, 1);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }

    private static DateOnly LastMonday(int year, int month)
    {
        var d = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(-1);
        return d;
    }

    public static CalendarDay For(DateOnly date)
    {
        DateOnly easter = EasterSunday(date.Year);
        if (date == easter) return new CalendarDay("Easter Sunday", 1.1, true);
        if (date.Month == 12 && date.Day == 25) return new CalendarDay("Christmas Day", 0.25, true);
        if (date == easter.AddDays(-2)) return new CalendarDay("Good Friday", 1.3, false);
        if (date == easter.AddDays(-1)) return new CalendarDay("Easter Saturday", 1.35, false);
        if (date == easter.AddDays(1)) return new CalendarDay("Easter Monday", 1.15, false);
        if (date.Month == 1 && date.Day == 1) return new CalendarDay("New Year's Day", 0.6, false);
        if (date.Month == 12 && date.Day == 26) return new CalendarDay("Boxing Day", 0.8, false);
        if (date.Month == 12 && date.Day == 31) return new CalendarDay("New Year's Eve", 1.3, false);
        if (date == FirstMonday(date.Year, 5)) return new CalendarDay("Early May bank holiday", 1.2, false);
        if (date == LastMonday(date.Year, 5)) return new CalendarDay("Spring bank holiday", 1.2, false);
        if (date == LastMonday(date.Year, 8)) return new CalendarDay("Summer bank holiday", 1.2, false);
        if (date.Month == 2 && date.Day is 13 or 14) return new CalendarDay("Valentine's Day", 1.12, false);
        if (date.Month == 10 && date.Day is >= 29 and <= 31) return new CalendarDay("Halloween", 1.12, false);
        if (date.Month == 11 && date.Day is 4 or 5) return new CalendarDay("Bonfire Night", 1.1, false);
        if (date.Month == 11 && date.Day is >= 23 and <= 29 && date.DayOfWeek == DayOfWeek.Friday) return new CalendarDay("Black Friday", 1.2, false);
        DateOnly mothers = easter.AddDays(-21);
        if (date == mothers || date == mothers.AddDays(-1)) return new CalendarDay("Mother's Day weekend", 1.15, false);
        if ((date.Month == 7 && date.Day >= 22) || date.Month == 8) return new CalendarDay("School summer holidays", 1.05, false);
        return new CalendarDay("", 1.0, false);
    }
}
