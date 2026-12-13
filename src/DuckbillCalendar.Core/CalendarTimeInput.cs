using System.Globalization;

namespace DuckbillCalendar.Core;

/// <summary>Parses a 24-hour clock entered with or without a colon.</summary>
public static class CalendarTimeInput
{
    public static bool TryParse(string? text, out TimeOnly time)
    {
        var clock = text?.Trim();
        if (clock is { Length: 3 or 4 } && clock.All(c => c is >= '0' and <= '9'))
            clock = clock.Insert(clock.Length - 2, ":");
        return TimeOnly.TryParseExact(clock, ["HH:mm", "H:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }
}
