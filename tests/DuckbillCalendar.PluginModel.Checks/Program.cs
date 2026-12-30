using System.Net;
using System.Text.Json;
using DuckbillCalendar.Core;
using DuckbillCalendar.Infrastructure;
using DuckbillCalendar.Plugin;

CalendarModel OfflineModel(CalendarWorkspace workspace)
{ var model = new CalendarModel(workspace); model.SetAutomaticUpdateState(false, null); model.SetCalendarVisible(CalendarGroup.Housing, false); return model; }
var checks = 0;
void Check(bool valid, string message) { if (!valid) throw new Exception(message); checks++; }
static async Task Settle(CalendarModel model, CalendarWorkspace workspace, DateTimeOffset time)
{
    for (var i = 0; i < 8; i++)
    {
        model.Tick(time);
        await workspace.FlushAsync();
        model.Tick(time);
        if (!workspace.IsBusy) return;
    }
    throw new Exception("ModelDidNotSettle");
}
var repository = new DirectoryInfo(AppContext.BaseDirectory);
while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "DuckbillCalendar.slnx"))) repository = repository.Parent;
if (repository is null) throw new Exception("RepositoryNotFound");
var root = Path.Combine(repository.FullName, ".preview", "model-checks", Guid.NewGuid().ToString("N"));
var example = File.ReadAllBytes(Path.Combine(repository.FullName, "data", "contracts", "v2", "revisions", "000001.json"));
var now = new DateTimeOffset(2026, 11, 11, 20, 0, 0, TimeSpan.FromHours(9));

var firstPath = Path.Combine(root, "shutdown");
var workspace = new CalendarWorkspace(firstPath, example);
var model = OfflineModel(workspace);
model.Tick(now);
Check(model.Events.Count == 0, "Default is an empty real feed, no fictional records");
Check(model.TodayFrontline?.IsKnown == false && model.TomorrowFrontline?.IsKnown == false, "Unknown frontline never invents maps");
var entry = new PersonalEntry { Id = "local-model", Title = "Manual subscription", Kind = "subscription", When = CalendarBoundary.Date(new(2026, 11, 18)) };
model.SaveEntry(entry);
Check(workspace.State.Entries.Count == 0, "Draw command queues instead of doing IO immediately");
var drainErrors = 0;
model.DrainPendingActions(_ => drainErrors++);
Check(drainErrors == 0 && workspace.State.Entries.Count == 1, "Unload transfers last-frame edit to the durable queue");
workspace.Dispose();
await workspace.FlushAsync();
using (var restored = new CalendarWorkspace(firstPath, example))
{
    Check(restored.State.Entries.Single().Title == entry.Title, "Last-frame entry survives unload and restart");
    var next = OfflineModel(restored);
    next.Tick(now);
    Check(next.Events.Any(e => e.IsPersonal && e.Id == entry.Id), "Personal subscription projection selects active profile");
    next.SelectDate(new(2026, 11, 18)); next.Tick(now);
    Check(next.DayBoundaryItems.Count == 1 && next.PanelMode == CalendarPanelMode.Day && next.SelectedEventId is null && next.SelectedPhaseId is null,
        "Date selection opens complete day agenda without choosing an event for the user");
    var localEvent = next.Events.Single();
    next.ToggleAlert(localEvent, localEvent.Phases[0], "end"); next.Tick(now);
    Check(next.HasAlert(localEvent) && restored.State.Alerts.Single().ProfileId == "default", "Alarm choice has account scope");
    next.UpdateView(v => v with { ExampleMode = true }); next.Tick(now);
    Check(next.Events.Any(e => e.Id == "kr:pvp:series:12"), "Explicit example mode projects public sample");
    var series = next.Events.Single(e => e.Id == "kr:pvp:series:12");
    next.SetQuery("nonmatching", 4, true); next.Tick(now);
    next.JumpToStart(series); next.Tick(now);
    Check(next.Year == 2026 && next.MonthNumber == 9 && next.SelectedDate == new DateOnly(2026, 9, 8) && next.SelectedPhaseId == "series", "Milestone jump resets query and focuses correct date/phase");
    Check(next.Search == "" && next.CategoryFilter == 0 && !next.OnlyAlerts, "Milestone clears conflicting filters");
    next.GoToday(); next.Tick(now);
    Check(next.SelectedDate == new DateOnly(2026, 11, 11) && next.MonthNumber == 11, "Today restores current calendar month");
    next.Tick(now.AddHours(5));
    Check(next.Today == new DateOnly(2026, 11, 12), "KST midnight refreshes today independently of visible month");
    await restored.FlushAsync(); restored.Pump();
    Check(!restored.HasUnsavedChanges, "Durable save completion clears unsaved indicator");
}

var clock = now;
using (var defaultHandler = new FailureHandler())
using (var defaultClient = new HttpClient(defaultHandler))
using (var defaultOnline = new CalendarWorkspace(Path.Combine(root, "default-online"), example, defaultClient, () => clock))
{
    var defaultModel = new CalendarModel(defaultOnline); await Settle(defaultModel, defaultOnline, clock);
    Check(defaultOnline.State.View.RemoteUpdatesEnabled && defaultHandler.Requests == 1 && defaultOnline.StatusCode == "Http503",
        "Fresh settings automatically check the default approved endpoint even when the stored address is empty");
}
var handler = new FailureHandler();
using var client = new HttpClient(handler);
using var remote = new CalendarWorkspace(Path.Combine(root, "retry"), example, client, () => clock);
remote.UpdateState(remote.State with { View = remote.State.View with { RemoteUpdatesEnabled = false } });
var remoteModel = new CalendarModel(remote);
remoteModel.Tick(clock);
Check(handler.Requests == 0, "Opt-out model starts no request");
remoteModel.UpdateView(v => v with { RemoteUpdatesEnabled = true, CurrentUrl = BoundedFeedTransport.CurrentAddress });
await Settle(remoteModel, remote, clock);
Check(handler.Requests == 1 && remote.StatusCode == "Http503", "Opt-in failure is reported without fabricated data");
clock = clock.AddMinutes(14); remoteModel.Tick(clock);
await Settle(remoteModel, remote, clock);
Check(handler.Requests == 1, "Automatic retry honors workspace backoff");
clock = clock.AddMinutes(1); remoteModel.Tick(clock);
await Settle(remoteModel, remote, clock);
Check(handler.Requests == 2, "15-minute recovery is not blocked by a duplicate hourly UI timer");
remoteModel.UpdateView(v => v with { RemoteUpdatesEnabled = false }); remoteModel.Tick(clock);
await remote.FlushAsync(); remote.Pump();
clock = clock.AddHours(2); remoteModel.Tick(clock);
Check(handler.Requests == 2, "Permission revocation stops model-driven refresh");
CalendarBoundary KnownDate(int year, int month, int day) => CalendarBoundary.Date(new(year, month, day)) with { EvidenceIds = ["fixture:evidence"] };
EventPhase Point(string id, CalendarBoundary date) => new() { Id = id, Label = id, Point = true, Start = date, End = new() { Reason = "not-announced" } };
var futureFeed = new FeedDocument
{
    ContentRevision = 1, GeneratedAt = now,
    Evidence = [new() { Id = "fixture:evidence", SourceId = "kr-curated:fixture", Url = "https://www.ff14.co.kr/events/2026/NovShop", ObservedAt = now, SourceSnapshotSha256 = new string('a', 64) }],
    Events = [
        new() { Id = "kr:fixture:expansion", Title = "Expansion fixture", Category = "patch", Phases = [
            Point("release", KnownDate(2027, 2, 23)),
            Point("early-access", CalendarBoundary.Instant(new(2027, 2, 19, 18, 0, 0, TimeSpan.FromHours(9))) with { EvidenceIds = ["fixture:evidence"] })] },
        new() { Id = "kr:fixture:notice", Title = "Notice fixture", Category = "notice", Phases = [Point("published", KnownDate(2026, 11, 11))] },
        new() { Id = "kr:fixture:cc", Title = "CC fixture", Category = "pvp-season", Phases = [Point("season", KnownDate(2026, 12, 1))] },
        new() { Id = "kr:fixture:pending", Title = "Unknown series fixture", Category = "pvp-series", Phases = [new() { Id = "pending", Label = "TBA", Start = new() { Reason = "not-announced" }, End = new() { Reason = "not-announced" } }] },
        new() { Id = "kr:curated:competition-fixture", Title = "Competition fixture", Category = "notice", Phases = [
            Point("published", KnownDate(2026, 11, 5)),
            new() { Id = "registration", Label = "Registration", Start = KnownDate(2026, 12, 8), End = KnownDate(2026, 12, 28), EndInclusion = "inclusive-unit" },
            Point("preliminary", KnownDate(2027, 1, 30)), Point("final", KnownDate(2027, 3, 14))] },
        new() { Id = "kr:fixture:sale", Title = "Sale fixture", Category = "sale", Phases = [new() { Id = "sale", Label = "Sale", Start = KnownDate(2026, 11, 4), End = KnownDate(2026, 12, 31), EndInclusion = "inclusive-unit" }] }
    ]
};
using (var futureHttp = new HttpClient(new FailureHandler()))
using (var futureWorkspace = new CalendarWorkspace(Path.Combine(root, "future-presentation"), example, futureHttp, bundledFeed: JsonSerializer.SerializeToUtf8Bytes(futureFeed, CalendarJson.Options)))
{
    var futureModel = OfflineModel(futureWorkspace); futureModel.Tick(now);
    Check(!futureWorkspace.State.View.PeriodBars && futureModel.Calendar!.Weeks.All(w => w.Bars.Count == 0), "First use defaults to start/end markers instead of continuous bars");
    Check(futureModel.FilteredEvents.Any(e => e.Id == "kr:fixture:notice") && futureModel.CalendarEvents.All(e => e.Id != "kr:fixture:notice"), "Notice remains in news while publication markers stay off calendar by default");
    Check(futureModel.UpcomingHighlights.Count == 8 && futureModel.UpcomingHighlights[0].Event.Category == "pvp-season", "Upcoming milestones sort real starts and sale deadlines across year boundary");
    Check(futureModel.CalendarEvents.Single(e => e.Id == "kr:curated:competition-fixture").Phases.Count == 3 && futureModel.UpcomingHighlights.Count(h => h.Event.Id == "kr:curated:competition-fixture") == 4,
        "Hiding publication dates preserves every actual competition phase even when its event category is notice");
    Check(futureModel.UpcomingHighlights.Single(h => h.Event.Category == "sale").Edge == "end", "Sale milestone uses deadline rather than purchase opening");
    Check(futureModel.PendingHighlights.Single().Id == "kr:fixture:pending" && futureModel.UpcomingHighlights.All(h => h.Event.Id != "kr:fixture:pending"), "Unannounced PvP start stays pending without fabricated calendar date");
    var release = futureModel.UpcomingHighlights.Single(h => h.Phase.Id == "release");
    var early = futureModel.UpcomingHighlights.Single(h => h.Phase.Id == "early-access");
    Check(release.Boundary.Kind == "date" && early.Boundary.Kind == "instant", "Release date-only precision remains distinct from exact early access time");
    futureModel.JumpToHighlight(release); futureModel.Tick(now);
    Check(futureModel.Year == 2027 && futureModel.MonthNumber == 2 && futureModel.SelectedDate == new DateOnly(2027, 2, 23) && futureModel.SelectedPhaseId == "release", "Release shortcut selects exact phase and February day instead of first phase");
    Check(futureModel.Calendar!.Weeks.SelectMany(w => w.Days).SelectMany(d => d.Items).Any(i => i.Phase.Id == "early-access" && i.Date == new DateOnly(2027, 2, 19)) &&
        futureModel.Calendar.Weeks.SelectMany(w => w.Days).SelectMany(d => d.Items).Any(i => i.Phase.Id == "release" && i.Date == new DateOnly(2027, 2, 23)), "February grid contains both actual milestone dates as separate point markers");
    futureModel.JumpToHighlight(early); futureModel.Tick(now);
    Check(futureModel.SelectedDate == new DateOnly(2027, 2, 19) && futureModel.SelectedPhaseId == "early-access", "Early-access shortcut selects exact instant phase");
    futureModel.GoToMonth(2027, 1); futureModel.Tick(now);
    Check(futureModel.Year == 2027 && futureModel.MonthNumber == 1, "Direct month navigation reaches next year without repeated arrow clicks");
    futureModel.GoToMonth(2101, 13); futureModel.Tick(now);
    Check(futureModel.Year == 2027 && futureModel.MonthNumber == 1, "Invalid direct year/month never changes visible calendar");
    futureModel.SetNewsQuery("", 5); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.Any(e => e.Category == "patch") && futureModel.CalendarEvents.All(e => e.Phases.All(p => !CalendarModel.IsPublicationPhase(p))) && futureModel.NewsEvents.All(e => e.Category == "notice"), "News category filter does not override independent calendar checkboxes");
    futureModel.SetNewsQuery("", 0); futureModel.UpdateView(v => v with { ShowNoticePublications = true }); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.All(e => e.Id != "kr:fixture:notice"), "Legacy publication setting cannot put announcement dates back on the calendar");
    futureModel.GoToMonth(2026, 12); futureModel.SetPeriodBars(true); futureModel.Tick(now);
    Check(futureModel.Calendar!.Weeks.Any(w => w.Bars.Count > 0) && futureWorkspace.State.View.PeriodBarsConfigured, "Continuous bars remain an explicit persisted display option");
    futureModel.SetPeriodBars(false); futureModel.Tick(now);
    var boundaryDays = futureModel.Calendar!.Weeks.SelectMany(w => w.Days).ToArray();
    Check(futureModel.Calendar.Weeks.All(w => w.Bars.Count == 0) &&
        boundaryDays.Single(d => d.Date == new DateOnly(2026, 12, 8)).Items.Any(i => i.Phase.Id == "registration" && i.Edge == "start") &&
        boundaryDays.Single(d => d.Date == new DateOnly(2026, 12, 28)).Items.Any(i => i.Phase.Id == "registration" && i.Edge == "end") &&
        boundaryDays.Single(d => d.Date == new DateOnly(2026, 12, 15)).Items.All(i => i.Phase.Id != "registration"), "Endpoint mode shows both edges and leaves intermediate days free of period markers");
    futureWorkspace.UpdateState(futureWorkspace.State with { Alerts = [new() { EventId = "kr:fixture:expansion", PhaseId = "release", Edge = "start" }] });
    futureModel.SetCalendarVisible(CalendarGroup.Patches, false); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.All(e => e.Category != "patch") && futureModel.UpcomingHighlights.All(h => h.Event.Category != "patch"), "Unchecked patch calendar hides release and early-access milestones together");
    Check(futureModel.NewsEvents.Any(e => e.Category == "patch") && futureWorkspace.State.Alerts.Count == 1 && futureModel.Events.Count == futureFeed.Events.Count, "Visibility never deletes source data, news or reminder selections");
    futureModel.SetCalendarVisible(CalendarGroup.Pvp, false); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.All(e => e.Category is not ("pvp-season" or "pvp-series")) && futureModel.PendingHighlights.Count == 0, "PvP checkbox also hides undated series and upcoming entries");
    futureModel.SetCalendarVisible(CalendarGroup.Notices, false); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.Any(e => e.Id == "kr:curated:competition-fixture") && futureModel.CalendarEvents.All(e => e.Phases.All(p => !CalendarModel.IsPublicationPhase(p))), "Notice checkbox hides only publication dates while competition periods remain visible");
    futureModel.SetCalendarVisible(CalendarGroup.Notices, true); futureModel.SetCalendarVisible(CalendarGroup.Competitions, false); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.All(e => e.Id != "kr:curated:competition-fixture"), "Hiding competitions does not leave behind their publication dates");
    futureModel.SetAllCalendars(false); futureModel.Tick(now);
    Check(futureModel.CalendarEvents.Count == 0 && futureModel.UpcomingHighlights.Count == 0 && futureModel.PendingHighlights.Count == 0 && futureModel.NewsEvents.Count > 0, "Hide-all clears calendar and highlights while news remains accessible");
    futureModel.SetAllCalendars(true); futureModel.Tick(now);
    Check(Enum.GetValues<CalendarGroup>().Where(g => g != CalendarGroup.Notices).All(futureModel.IsCalendarVisible) && futureModel.CalendarEvents.Count == futureFeed.Events.Count - 1, "Select-all restores calendars without manufacturing housing event cards");
    futureModel.SetCalendarVisible(CalendarGroup.Patches, false); futureModel.SetPeriodBars(true); futureModel.Tick(now);
    await futureWorkspace.FlushAsync(); futureWorkspace.Pump();
    using var persisted = new CalendarWorkspace(Path.Combine(root, "future-presentation"), example, futureHttp, bundledFeed: JsonSerializer.SerializeToUtf8Bytes(futureFeed, CalendarJson.Options));
    var persistedModel = OfflineModel(persisted); persistedModel.Tick(now);
    Check(!persistedModel.IsCalendarVisible(CalendarGroup.Patches) && persisted.State.View.PeriodBars && persisted.State.View.PeriodBarsConfigured, "Category choices and explicit bar option survive restart");
}

using (var legacyHttp = new HttpClient(new FailureHandler()))
using (var legacy = new CalendarWorkspace(Path.Combine(root, "legacy-bars"), example, legacyHttp))
{
    legacy.UpdateState(legacy.State with { View = legacy.State.View with { PeriodBars = true, PeriodBarsConfigured = false } });
    await legacy.FlushAsync(); legacy.Pump();
    var legacyModel = OfflineModel(legacy); legacyModel.Tick(now);
    Check(!legacy.State.View.PeriodBars && legacy.State.View.PeriodBarsConfigured, "Previous default-on settings switch once to requested endpoint default");
    legacyModel.SetPeriodBars(true); legacyModel.Tick(now); await legacy.FlushAsync(); legacy.Pump();
    var reloadedModel = OfflineModel(legacy);
    Check(legacy.State.View.PeriodBars, "Explicitly re-enabling bars is not reset by another model load");
}

// Product flows use the actual combined snapshot: the same day has an early-access
// start and two purchase-related ends, while date-only release and conditional PvP
// periods must keep their distinct meanings throughout navigation and refresh.
var realSnapshot = CalendarJson.Parse<FeedDocument>(File.ReadAllBytes(Path.Combine(repository.FullName, "data", "live", "kr-calendar.snapshot.json")));
using (var uxHttp = new HttpClient(new FailureHandler()))
using (var uxWorkspace = new CalendarWorkspace(Path.Combine(root, "product-flows"), example, uxHttp,
    bundledFeed: JsonSerializer.SerializeToUtf8Bytes(realSnapshot, CalendarJson.Options)))
{
    var ux = OfflineModel(uxWorkspace); ux.Tick(now);
    ux.GoToMonth(2027, 2); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Month && !ux.HasDateFocus && ux.SelectedDate == new DateOnly(2027, 2, 1) && ux.SelectedEventId is null,
        "Entering February opens a month overview instead of retaining November selection");
    Check(ux.MonthAgenda.Count == 4 && ux.MonthAgenda.Count(h => h.Date == new DateOnly(2027, 2, 19)) == 3 &&
        ux.MonthAgenda.Count(h => h.Date == new DateOnly(2027, 2, 23)) == 1 && ux.MonthAgenda.All(h => h.Date.Year == 2027 && h.Date.Month == 2),
        "February agenda contains all three February 19 boundaries and release, without unrelated December deadlines");
    var february19 = ux.MonthAgenda.Where(h => h.Date == new DateOnly(2027, 2, 19)).ToArray();
    Check(february19.Count(h => h.Edge == "end") == 2 && february19.Last().Phase.Id == "early-access" &&
        ux.MonthAgenda.Last().Phase.Id == "release" && ux.MonthAgenda.Last().Boundary.Kind == "date",
        "Month agenda preserves simultaneous purchase ends and exact early start, then date-only release");
    foreach (var adjacentDate in new[] { new DateOnly(2027, 1, 31), new DateOnly(2027, 3, 1) })
    {
        ux.SelectDate(adjacentDate); ux.Tick(now);
        Check(ux.Year == 2027 && ux.MonthNumber == 2 && ux.Calendar!.Month == 2 &&
            ux.SelectedDate == adjacentDate && ux.PanelMode == CalendarPanelMode.Day && ux.HasDateFocus &&
            ux.DayItems.SequenceEqual(CalendarEngine.DayEvents(ux.CalendarEvents, adjacentDate, includeOngoing: true)),
            "Selecting an adjacent date keeps February visible and projects the selected date's own agenda");
        ux.ShowMonthOverview(); ux.Tick(now);
        Check(ux.Year == 2027 && ux.MonthNumber == 2 && !ux.HasDateFocus && ux.SelectedEventId is null && ux.SelectedPhaseId is null && ux.SelectedEdge is null,
            "Clearing adjacent-date focus returns to the displayed month overview");
    }
    ux.SelectDate(new(2027, 2, 19)); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Day && ux.HasDateFocus && ux.SelectedEventId is null && ux.SelectedPhaseId is null &&
        ux.DayBoundaryItems.Count == 3 && ux.DayBoundaryItems.All(i => !i.Ongoing),
        "Clicking February 19 opens its complete three-item day agenda without silently selecting one event");
    var reservationEnd = ux.MonthAgenda.Single(h => h.Event.Id == "kr:curated:v8-reservation-items" && h.Edge == "end");
    ux.SelectAgenda(reservationEnd); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Event && ux.PreviousPanelMode == CalendarPanelMode.Day &&
        ux.SelectedEventId == reservationEnd.Event.Id && ux.SelectedPhaseId == reservationEnd.Phase.Id && ux.SelectedEdge == "end" && ux.SelectedDate == reservationEnd.Date,
        "Explicit purchase-end selection opens the precise phase and edge within day context");
    ux.BackToAgenda(); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Day && ux.SelectedDate == new DateOnly(2027, 2, 19) && ux.SelectedEventId is null && ux.DayBoundaryItems.Count == 3,
        "Back from event restores the day agenda and its other two choices");
    ux.ShowMonthOverview(); ux.Tick(now);
    var actualEarly = ux.MonthAgenda.Single(h => h.Phase.Id == "early-access");
    ux.SelectAgenda(actualEarly); ux.Tick(now); ux.BackToAgenda(); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Month && !ux.HasDateFocus && ux.SelectedEventId is null && ux.MonthAgenda.Count == 4,
        "Back from a month-agenda event restores month overview without auto-choosing a day");
    ux.SelectAgenda(actualEarly); ux.Tick(now); ux.ChangeMonth(1); ux.Tick(now);
    Check(ux.Year == 2027 && ux.MonthNumber == 3 && ux.SelectedDate == new DateOnly(2027, 3, 1) && ux.PanelMode == CalendarPanelMode.Month &&
        ux.SelectedEventId is null && ux.SelectedPhaseId is null && ux.SelectedEdge is null,
        "Wheel/button month change clears event details and stale February date together");
    ux.GoToMonth(2027, 2); ux.SelectDate(new(2027, 2, 24)); ux.Tick(now);
    Check(ux.PanelMode == CalendarPanelMode.Day && ux.HasDateFocus && ux.DayItems.Count == 0 && ux.SelectedEventId is null,
        "An empty day remains an explicit complete day state instead of falling into arbitrary event details");
    Check(ux.UndatedEvents.Any(e => e.Id == "kr:curated:pvp-series-12" && e.Phases.Any(p => p.End.Kind == "condition" && p.End.Condition?.TargetId == "kr:target:v8-maintenance-start")) &&
        ux.UndatedEvents.All(e => e.Phases.All(p => !p.Point)) && ux.UndatedEvents.All(e => e.Id is not ("kr:curated:v8-release" or "kr:curated:v8-early-access")),
        "Conditional PvP end stays unresolved while valid point schedules are never mislabeled as undated periods");
    uxWorkspace.UpdateState(uxWorkspace.State with { Entries = [new() { Id = "ux-subscription", Title = "Local expiry", Kind = "subscription", When = CalendarBoundary.Date(new(2027, 2, 28)) }] });
    ux.Tick(now);
    Check(ux.UndatedEvents.All(e => e.Id != "ux-subscription") && ux.CalendarEvents.Any(e => e.Id == "ux-subscription"),
        "A personal expiry's intentionally unknown start does not send the known expiry into undated agenda");
    ux.ShowUndatedAgenda(); ux.Tick(now);
    var seriesPeriod = ux.UndatedEvents.Single(e => e.Id == "kr:curated:pvp-series-12");
    ux.Select(seriesPeriod, seriesPeriod.Phases.First()); ux.Tick(now); ux.BackToAgenda(); ux.Tick(now);
    Check(ux.ViewMode == CalendarViewMode.Undated && ux.PanelMode == CalendarPanelMode.Undated && !ux.HasDateFocus && ux.SelectedEventId is null,
        "Back from a conditional-period detail returns to undated agenda");
    ux.SetQuery("백은", 4, false); ux.SetCalendarVisible(CalendarGroup.Patches, false); ux.GoToday(); ux.Tick(now);
    Check(ux.ViewMode == CalendarViewMode.Grid && ux.PanelMode == CalendarPanelMode.Day && ux.SelectedDate == ux.Today &&
        ux.Year == ux.Today.Year && ux.MonthNumber == ux.Today.Month && ux.Search == "백은" && ux.CategoryFilter == 4 && !ux.IsCalendarVisible(CalendarGroup.Patches),
        "Today exits undated mode and restores today's date without discarding search or visibility choices");
    ux.GoToMonth(2027, 2); ux.SetListView(true); ux.Tick(now);
    Check(ux.ViewMode == CalendarViewMode.Agenda && ux.PanelMode == CalendarPanelMode.Month && ux.MonthAgenda.Count > 0 &&
        ux.MonthAgenda.All(h => h.Event.Category != "patch" && h.Event.Title.Contains("백은", StringComparison.Ordinal)),
        "Month agenda keeps calendar checkboxes and query while remaining independent of news category focus");
    ux.SetAllCalendars(true); ux.SetQuery("", 0, false); ux.SetListView(false); ux.GoToMonth(2027, 2); ux.Tick(now);
    ux.SelectDate(new(2027, 2, 19)); ux.Tick(now);
    ux.SelectAgenda(ux.MonthAgenda.Single(h => h.Phase.Id == "early-access")); ux.Tick(now);
    var refreshPath = Path.Combine(root, "product-refresh.json");
    var refreshed = realSnapshot with { ContentRevision = realSnapshot.ContentRevision + 1, GeneratedAt = DateTimeOffset.UtcNow,
        Events = realSnapshot.Events.Select(e => e.Id == "kr:notice:3162" ? e with { Title = e.Title + " (refresh fixture)" } : e).ToArray() };
    await File.WriteAllBytesAsync(refreshPath, JsonSerializer.SerializeToUtf8Bytes(refreshed, CalendarJson.Options));
    uxWorkspace.ImportFile(refreshPath); await uxWorkspace.FlushAsync(); ux.Tick(now.AddMinutes(2));
    Check(ux.Feed.ContentRevision == refreshed.ContentRevision && ux.ViewMode == CalendarViewMode.Grid && ux.PanelMode == CalendarPanelMode.Event &&
        ux.SelectedEventId == "kr:curated:v8-early-access" && ux.SelectedPhaseId == "early-access" && ux.SelectedEdge == "start" && ux.SelectedDate == new DateOnly(2027, 2, 19),
        "A completed source refresh updates data without replacing the user's explicit event focus");
    var withdrawn = refreshed with { ContentRevision = refreshed.ContentRevision + 1,
        Events = refreshed.Events.Where(e => e.Id != "kr:curated:v8-early-access").ToArray(),
        Withdrawals = refreshed.Withdrawals.Append("kr:curated:v8-early-access").Distinct(StringComparer.Ordinal).ToArray() };
    var withdrawnPath = Path.Combine(root, "product-withdrawal.json");
    await File.WriteAllBytesAsync(withdrawnPath, JsonSerializer.SerializeToUtf8Bytes(withdrawn, CalendarJson.Options));
    uxWorkspace.ImportFile(withdrawnPath); await uxWorkspace.FlushAsync(); ux.Tick(now.AddMinutes(3));
    Check(ux.PanelMode == CalendarPanelMode.Day && ux.ViewMode == CalendarViewMode.Grid && ux.SelectedDate == new DateOnly(2027, 2, 19) &&
        ux.SelectedEventId is null && ux.SelectedPhaseId is null && ux.SelectedEdge is null && ux.DayBoundaryItems.Count == 2,
        $"Withdrawing the selected event restores its day agenda with the two remaining choices instead of an orphaned detail panel (panel={ux.PanelMode}, previous={ux.PreviousPanelMode}, view={ux.ViewMode}, id={ux.SelectedEventId}, phase={ux.SelectedPhaseId}, edge={ux.SelectedEdge}, date={ux.SelectedDate}, day={ux.DayBoundaryItems.Count}, status={uxWorkspace.StatusCode})");
}

using (var revisionHttp = new HttpClient(new FailureHandler()))
using (var revisionWorkspace = new CalendarWorkspace(Path.Combine(root, "redesign"), example, revisionHttp, bundledFeed: JsonSerializer.SerializeToUtf8Bytes(realSnapshot, CalendarJson.Options)))
{
    var revisionModel = OfflineModel(revisionWorkspace); revisionModel.Tick(now);
    revisionModel.GoToMonth(2026, 11); revisionModel.Tick(now);
    var calendarIds = revisionModel.CalendarEvents.Select(e => e.Id).ToArray();
    revisionModel.SetNewsQuery("웹젠", 5); revisionModel.Tick(now);
    Check(revisionModel.NewsEvents.All(e => e.Title.Contains("웹젠")) && calendarIds.SequenceEqual(revisionModel.CalendarEvents.Select(e => e.Id)), "News search does not filter or mutate the calendar");
    Check(revisionModel.CalendarEvents.All(e => e.Phases.All(p => !CalendarContentPolicy.IsPublication(p))) && revisionModel.CalendarEvents.All(e => !e.Title.Contains("웹젠")), "Real feed cannot put PC cafe notices or publication dates onto the calendar");
    Check(revisionModel.CalendarEvents.Any(e => e.Id == "kr:maintenance:game:v7-58:2026-11-10"), "Real V7.58 game downtime remains on November 10");
    var local = new PersonalEntry { Id = "renewal", Kind = "subscription", Title = "Old custom title", When = CalendarBoundary.Date(new(2026, 12, 13)) };
    revisionModel.SaveSubscription(local); revisionModel.Tick(now);
    Check(revisionModel.MonthNumber == 11 && revisionWorkspace.State.Entries.Single().Title == "정액제", "Registering a service uses its type name and keeps the visible month");
    revisionModel.ExtendSubscription(local.Id, 90); revisionModel.Tick(now);
    Check(revisionWorkspace.State.Entries.Single().When.Value == "2027-03-13" && revisionModel.MonthNumber == 11, "90-day renewal adds to existing expiry without navigating the calendar");
    revisionModel.ExtendSubscription("missing", 90); revisionModel.Tick(now);
    Check(revisionWorkspace.State.Entries.Count == 1, "Renewing a missing service cannot create a duplicate");
    revisionModel.SetEntryReminder(local.Id, true); revisionModel.SetEntryReminder(local.Id, true); revisionModel.Tick(now);
    Check(revisionWorkspace.State.Alerts.Count == 1 && revisionWorkspace.State.Alerts[0].Edge == "end", "Expiry reminder selection survives renewal and cannot duplicate itself");
    revisionModel.SetEntryReminder(local.Id, false); revisionModel.Tick(now);
    Check(revisionWorkspace.State.Alerts.Count == 0, "Disabling an entry reminder removes its preference");
    revisionModel.SetNewsQuery("", 0); revisionModel.Tick(now);
    Check(revisionModel.NewsEvents.Select(CalendarModel.NewsDate).SequenceEqual(revisionModel.NewsEvents.Select(CalendarModel.NewsDate).OrderByDescending(d => d)), "News uses the same date for sorting and display");
    revisionWorkspace.UpdateState(revisionWorkspace.State with { View = revisionWorkspace.State.View with { Language = "en", Theme = "paper", ShowNoticePublications = true } });
    var migrated = OfflineModel(revisionWorkspace); migrated.Tick(now);
    Check(revisionWorkspace.State.View is { Language: "ko", Theme: "pearl", ShowNoticePublications: false } && revisionWorkspace.State.Entries.Count == 1, "Legacy language/theme/publication settings migrate without deleting local services");
    revisionModel.GoToMonth(2027, 2); revisionModel.SelectDate(new(2027, 2, 19)); revisionModel.SetEventHidden("kr:curated:v8-reservation-items", true); revisionModel.Tick(now);
    Check(revisionModel.CalendarEvents.All(e => e.Id != "kr:curated:v8-reservation-items") && revisionModel.DayDisplayEntries.All(e => e.Members.All(i => i.Event.Id != "kr:curated:v8-reservation-items")), "Per-event hide applies before month/day grouping");
    Check(revisionModel.NewsEvents.Any(e => e.Id == "kr:curated:v8-reservation-items") && revisionModel.Events.Any(e => e.Id == "kr:curated:v8-reservation-items"), "Calendar hide keeps news links and original public data");
    revisionModel.SetEventHidden("kr:curated:v8-reservation-items", true); revisionModel.Tick(now);
    Check(revisionWorkspace.State.View.HiddenEventIds.Count == 1, "Repeated hide actions cannot duplicate stored preferences");
    await Settle(revisionModel, revisionWorkspace, now);
    using (var hiddenReload = new CalendarWorkspace(Path.Combine(root, "redesign"), example, revisionHttp, bundledFeed: JsonSerializer.SerializeToUtf8Bytes(realSnapshot, CalendarJson.Options)))
    {
        var restored = OfflineModel(hiddenReload); restored.Tick(now);
        Check(restored.State.View.HiddenEventIds.Contains("kr:curated:v8-reservation-items") && restored.CalendarEvents.All(e => e.Id != "kr:curated:v8-reservation-items"), "Hidden events remain hidden after workspace restart");
        restored.SetEventHidden("kr:curated:v8-reservation-items", false); restored.Tick(now);
        Check(restored.CalendarEvents.Any(e => e.Id == "kr:curated:v8-reservation-items"), "Individual restore returns an event without refetching or recreating it");
        restored.SetEventHidden("kr:event:771", true); restored.SetEventHidden("kr:event:772", true); restored.Tick(now); restored.RestoreHiddenEvents(); restored.Tick(now);
        Check(restored.State.View.HiddenEventIds.Count == 0 && restored.CalendarEvents.Any(e => e.Id == "kr:event:772"), "Restore-all clears per-event visibility choices");
    }
}
var preferencePath = Path.Combine(root, "display-preferences");
using (var preferences = new CalendarWorkspace(preferencePath, example))
{
    var prefModel = OfflineModel(preferences); prefModel.Tick(now);
    Check(prefModel.State.View.FrontlineUpdatesEnabled && !prefModel.State.View.ShowFrontlineInCalendar, "Today/tomorrow loading defaults on independently of optional date-cell labels");
    prefModel.SaveEntry(new() { Id = "preserved-local", Title = "공대", When = CalendarBoundary.Date(new(2026, 11, 15)) });
    prefModel.UpdateView(v => v with { RemoteRefreshMinutes = 180, ShowFrontlineInCalendar = true,
        CalendarAppearances = [new() { Group = CalendarGroup.Personal, Icon = "Flag", Color = "#123ABC" }] });
    await Settle(prefModel, preferences, now);
    Check(prefModel.State.Entries.Count == 1 && prefModel.CalendarEvents.Any(e => e.Id == "preserved-local"), "Changing display preferences keeps the user's calendar entries");
}
using (var preferences = new CalendarWorkspace(preferencePath, example))
{
    var prefModel = OfflineModel(preferences); prefModel.Tick(now);
    Check(prefModel.State.View.RemoteRefreshMinutes == 180 && prefModel.State.View.ShowFrontlineInCalendar &&
        prefModel.State.View.CalendarAppearances.Single() is { Icon: "Flag", Color: "#123ABC" } && prefModel.State.Entries.Count == 1,
        "Cadence, optional frontline labels, custom icon/color and personal entries survive workspace restart together");
}
checks += await BehaviorChecks.Run(root, example, realSnapshot);
checks += await NotificationBehaviorChecks.Run(root, example);
checks += await WeeklyScheduleBehaviorChecks.Run(root, example);
checks += await HousingBehaviorChecks.Run(root, example);
checks += await CalendarSearchBehaviorChecks.Run(root, example, File.ReadAllBytes(Path.Combine(repository.FullName,"data","live","kr-calendar.snapshot.json")));
Console.WriteLine($"PASS: {checks} actual CalendarModel checks; localization is stubbed, no ImGui/game runtime is exercised.");

sealed class FailureHandler : HttpMessageHandler
{
    public int Requests { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request });
    }
}
