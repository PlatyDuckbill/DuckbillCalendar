using DuckbillCalendar.Core;

internal static class CalendarTimeInputChecks
{
    public static void Run(Action<bool, string> check)
    {
        foreach (var (text, expected) in new (string, TimeOnly)[]
        {
            ("21:30", new(21, 30)), ("2130", new(21, 30)),
            ("9:30", new(9, 30)), ("09:30", new(9, 30)),
            ("930", new(9, 30)), ("0930", new(9, 30)),
            ("0000", new(0, 0)), ("000", new(0, 0)),
            ("2359", new(23, 59)), (" 2130 ", new(21, 30))
        })
            check(CalendarTimeInput.TryParse(text, out var time) && time == expected,
                "Clock input preserves the intended hour and minute: " + text);

        foreach (var text in new[] { null, "", " ", "24:00", "2400", "2160", "960", "-930", "21", "21:3", "12345", "21.30", "21 30", "9:30 PM" })
            check(!CalendarTimeInput.TryParse(text, out _), "Invalid or ambiguous clock input is rejected: " + text);
    }
}
