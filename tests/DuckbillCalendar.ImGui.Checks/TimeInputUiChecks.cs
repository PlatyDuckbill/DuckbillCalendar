using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using DuckbillCalendar.Core;
using DuckbillCalendar.Infrastructure;
using DuckbillCalendar.Plugin;

internal static class TimeInputUiChecks
{
    public static unsafe void Run()
    {
        var root = Directory.GetCurrentDirectory();
        while (!File.Exists(Path.Combine(root, "DuckbillCalendar.slnx")))
            root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Workspace not found");
        var artifacts = Path.Combine(root, ".preview", "time-input-checks", Guid.NewGuid().ToString("N"));
        var example = File.ReadAllBytes(Path.Combine(root, "data/contracts/v2/revisions/000001.json"));
        var now = new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.FromHours(9));
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var checks = 0;
        void Check(bool valid, string label)
        {
            if (!valid) throw new InvalidOperationException("FAIL: " + label);
            checks++;
        }
        foreach (var scale in new[] { 1f, 1.5f, 2f })
        {
            var context = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO(); io.DisplaySize = new(1920, 1440); io.DeltaTime = 1f / 60; io.IniFilename = null; io.LogFilename = null;
                io.Fonts.AddFontFromFileTTF(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "malgun.ttf"), 17 * scale);
                byte* pixels; int width, height; io.Fonts.GetTexDataAsRGBA32(0, &pixels, &width, &height);
                using var workspace = new CalendarWorkspace(Path.Combine(artifacts, scale.ToString(System.Globalization.CultureInfo.InvariantCulture)), example);
                var model = new CalendarModel(workspace); model.SetAutomaticUpdateState(false, null); model.Tick(now);
                var main = new MainWindow(model);
                void Field(string name, object value) => typeof(MainWindow).GetField(name, flags)!.SetValue(main, value);
                object? Call(string name, params object?[] values) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(main, values);
                void Frame(Action? beforeDraw = null)
                {
                    model.Tick(now); ImGui.NewFrame();
                    using (new ThemeScope(workspace.State.View.Theme))
                    {
                        ImGui.SetNextWindowPos(new(10, 10), ImGuiCond.Always); ImGui.SetNextWindowSize(new(1320, 1050), ImGuiCond.Always);
                        ImGui.Begin("Time input check host"); beforeDraw?.Invoke(); main.Draw(); ImGui.End(); main.DrawFloatingWindows();
                    }
                    ImGui.Render(); model.Tick(now);
                }
                void TypeClock(string id, string text)
                {
                    ImGuiWindowPtr body = default;
                    for (var i = 0; i < context.Windows.Size; i++)
                        if (context.Windows[i].Active && (Marshal.PtrToStringUTF8((nint)context.Windows[i].Name) ?? "").Contains("EditorBody", StringComparison.Ordinal)) body = context.Windows[i];
                    Check(body.Handle != null, $"Clock input is visible at {scale}x");
                    Frame(() =>
                    {
                        context.NavWindow = body; context.NavActivateId = body.GetID(id);
                        context.NavActivateInputId = context.NavActivateId; context.NavActivateFlags = ImGuiActivateFlags.PreferInput;
                    });
                    io.AddKeyEvent(ImGuiKey.ModCtrl, true); io.AddKeyEvent(ImGuiKey.A, true); Frame();
                    io.AddKeyEvent(ImGuiKey.A, false); io.AddKeyEvent(ImGuiKey.ModCtrl, false); Frame();
                    io.AddKeyEvent(ImGuiKey.Backspace, true); Frame(); io.AddKeyEvent(ImGuiKey.Backspace, false); Frame();
                    foreach (var c in text) io.AddInputCharacter(c);
                    Frame(); Frame();
                }
                PersonalEntry Create()
                {
                    object?[] args = [null];
                    var saved = (bool)Call("TryCreateEntry", args)!;
                    Check(saved, $"Clock input can be saved at {scale}x: {typeof(MainWindow).GetField("editorError", flags)!.GetValue(main)} (input={typeof(MainWindow).GetField("editTime", flags)!.GetValue(main)})");
                    return (PersonalEntry)args[0]!;
                }
                foreach (var subscription in new[] { false, true })
                foreach (var text in new[] { "21:30", "2130", "930" })
                {
                    Field("editorOpen", false); Frame(); Call("OpenEditor", null, subscription);
                    Field("chargeMode", false); Field("editDateOnly", false); Field("editDate", "2026-11-20"); Field("editName", "시간 입력 검사"); Field("editTime", "");
                    for (var i = 0; i < 4; i++) Frame();
                    TypeClock("###entryTime", text);
                    var entry = Create();
                    Check(CalendarEngine.StartInstant(entry.When) == new DateTimeOffset(2026, 11, 20, text == "930" ? 9 : 21, 30, 0, TimeSpan.FromHours(9)),
                        $"Native {(subscription ? "expiry" : "personal")} input {text} keeps its exact Korean time at {scale}x");
                    model.SaveEntry(entry); model.Tick(now); Call("OpenEditor", entry, subscription);
                    Check((string)typeof(MainWindow).GetField("editTime", flags)!.GetValue(main)! == (text == "930" ? "09:30" : "21:30"), $"Reopening displays a colon-separated clock at {scale}x");
                    foreach (var invalid in new[] { "2400", "2160" })
                    {
                        Field("chargeMode", false); Field("editTime", invalid); object?[] args = [null];
                        Check(!(bool)Call("TryCreateEntry", args)!, $"Invalid {invalid} cannot be saved at {scale}x");
                    }
                }
                Field("editorOpen", false); Frame();
                var dateOnly = new PersonalEntry { Id = "date-only-expiry", Kind = "subscription", Title = "정액제", When = CalendarBoundary.Date(new(2026, 11, 20)) };
                model.SaveSubscription(dateOnly); model.Tick(now);
                Call("OpenEditor", dateOnly, true); Field("chargeMode", true); Field("chargeDays", 0); Field("chargeHours", 6); Field("chargeBasisTime", "");
                for (var i = 0; i < 4; i++) Frame();
                TypeClock("###chargeBasisTime", "2130");
                Check(CalendarEngine.StartInstant(Create().When) == new DateTimeOffset(2026, 11, 21, 3, 30, 0, TimeSpan.FromHours(9)), $"Compact expiry basis carries renewal into the next date at {scale}x");
                Field("editorOpen", false); Frame(); Call("OpenWeeklyRaidPlanner", new DateOnly(2026, 11, 16));
                Field("weeklySelected", new[] { true, false, false, false, false, false, true });
                Field("weeklyTimes", new[] { "2130", "20:00", "20:00", "20:00", "20:00", "20:00", "930" });
                for (var i = 0; i < 4; i++) Frame();
                Check(main.WeeklyPreviewCount == 8, $"Weekly preview accepts compact clocks at {scale}x");
                model.RegisterWeeklySchedules((WeeklyScheduleRequest)Call("WeeklyRequest")!); model.Tick(now);
                Check(model.LastWeeklyRegistration is { Registered: 8, Errors.Count: 0 }, $"Weekly registration saves compact clocks at {scale}x");
            }
            finally { ImGui.DestroyContext(context); }
        }
        Console.WriteLine($"PASS: {checks} time input UI checks at 1x, 1.5x and 2x.");
    }
}
