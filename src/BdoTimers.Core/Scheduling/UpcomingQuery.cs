using BdoTimers.Core.Model;
using BdoTimers.Core.Seed;

namespace BdoTimers.Core.Scheduling;

public sealed record UpcomingItem(TimerDef Timer, DateTimeOffset AtUtc);

public static class UpcomingQuery
{
    /// <summary>How far ahead <see cref="OverlayStart"/> looks: a week and a day, so weekly times are always found.</summary>
    static readonly TimeSpan Reach = TimeSpan.FromDays(8);

    /// <summary>Unmuted occurrences of timers with an overlay pop-up inside each one's "show N minutes before" window.</summary>
    public static IReadOnlyList<UpcomingItem> ForOverlay(AppData data, OverlaySettings settings, DateTimeOffset now)
    {
        var muted = GarmothTracker.Silenced(data);
        return PopUpTimers(data, settings)
            .SelectMany(p => OccurrenceSource.Between(p.Timer, now, now + p.Window)
                .Where(at => !muted.Contains(new MutedOccurrence(p.Timer.Id, at)) && NewWindow(data, p.Timer, at, p.Window))
                .Select(at => new UpcomingItem(p.Timer, at)))
            .OrderBy(i => i.AtUtc)
            .ThenBy(i => BossOrder.Priority(i.Timer))
            .ThenBy(i => i.Timer.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The next unmuted occurrence of each timer in <see cref="OverlaySettings.Timers"/> that falls inside its
    /// window, or the next at all for an Always one, whether or not the timer's alerts are on. These rows don't bring the
    /// overlay up.</summary>
    public static IReadOnlyList<UpcomingItem> Listed(AppData data, OverlaySettings settings, DateTimeOffset now)
    {
        if (settings.Timers.Count == 0) return [];
        var muted = GarmothTracker.Silenced(data);
        return settings.Timers
            .Where(w => w.Always || w.Minutes > 0)
            .Select(w => (Timer: data.Timers.FirstOrDefault(t => t.Id == w.TimerId), w.Minutes, w.Always))
            .Where(p => p.Timer is not null && BossRegions.IsEligible(data, p.Timer))
            .Select(p => (p.Always ? OccurrenceSource.From(p.Timer!, now) : OccurrenceSource.Between(p.Timer!, now, now + TimeSpan.FromMinutes(p.Minutes)))
                .Where(at => !muted.Contains(new MutedOccurrence(p.Timer!.Id, at)))
                .Select(at => new UpcomingItem(p.Timer!, at)).FirstOrDefault())
            .OfType<UpcomingItem>()
            .DistinctBy(i => i.Timer.Id)
            .OrderBy(i => i.AtUtc)
            .ThenBy(i => i.Timer.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The earliest instant from <paramref name="now"/> on at which <see cref="ForOverlay"/> can return anything while
    /// the data and settings stay the same; at or before <paramref name="now"/> when a pop-up may be due now, null when no
    /// timer has overlay pop-ups. A timer with nothing in <see cref="Reach"/> counts as starting when the end of it enters
    /// its window.
    /// </summary>
    public static DateTimeOffset? OverlayStart(AppData data, OverlaySettings settings, DateTimeOffset now)
    {
        var muted = GarmothTracker.Silenced(data);
        DateTimeOffset? earliest = null;
        foreach (var (t, window) in PopUpTimers(data, settings))
            if (PopUpStart(data, muted, t, window, now) is { } start && (earliest is null || start < earliest))
                earliest = start;
        return earliest;
    }

    /// <summary>When <paramref name="t"/>'s pop-up can first show, or null when it never will.</summary>
    static DateTimeOffset? PopUpStart(AppData data, HashSet<MutedOccurrence> muted, TimerDef t, TimeSpan window, DateTimeOffset now)
    {
        if (t.Kind == TimerKind.OneTime || t.Scheduled is { StartDate: not null } or { EndDate: not null } or { EveryWeeks: > 1 })
        {
            var next = OccurrenceSource.From(t, now)
                .Where(at => !muted.Contains(new MutedOccurrence(t.Id, at)) && NewWindow(data, t, at, window))
                .Cast<DateTimeOffset?>().FirstOrDefault();
            return next - window;
        }
        var first = OccurrenceSource.Between(t, now, now + Reach)
            .Where(at => !muted.Contains(new MutedOccurrence(t.Id, at)))
            .Where(at => NewWindow(data, t, at, window))
            .Cast<DateTimeOffset?>()
            .FirstOrDefault();
        return (first ?? now + Reach) - window;
    }

    /// <summary>Timers with alerts on and an overlay pop-up, with how long before an occurrence it shows.</summary>
    static IEnumerable<(TimerDef Timer, TimeSpan Window)> PopUpTimers(AppData data, OverlaySettings settings) =>
        data.Timers
            .Where(t => BossRegions.IsEligible(data, t) && t.Enabled)
            .Select(t => (Timer: t, PopUp: PopUp(t, settings)))
            .Where(p => p.PopUp.Enabled)
            .Select(p => (p.Timer, p.PopUp.Lead));

    /// <summary>The pop-up setting <paramref name="timer"/> goes by: the Guild bosses timer and a boss without its own
    /// follow the Overlay settings; other timers have their own.</summary>
    public static OverlayAlert PopUp(TimerDef timer, OverlaySettings settings) =>
        timer.Preset == Presets.GuildBosses ? settings.GuildBosses
        : timer.IsBuiltIn && !timer.Alerts.Overlay.IsOwn ? settings.Bosses
        : timer.Alerts.Overlay;

    static bool NewWindow(AppData data, TimerDef timer, DateTimeOffset at, TimeSpan window) =>
        !AlertPlanner.SuppressedAfterRegionSwitch(timer, at - window, data.BossAlertsAfterUtc);
}

/// <summary>
/// Whether an overlay pop-up can be due, worked out once per data and settings instance and kept until the earliest one
/// can start, so a tick with nothing else to show the overlay for can skip building it. Not thread-safe.
/// </summary>
public sealed class OverlayPopUpGate
{
    AppData? _data;
    OverlaySettings? _settings;
    DateTimeOffset _checkedAt;
    DateTimeOffset? _start;

    /// <summary>False only when <see cref="UpcomingQuery.ForOverlay"/> is empty for <paramref name="data"/> and
    /// <paramref name="settings"/> at <paramref name="now"/>.</summary>
    public bool MayBeDue(AppData data, OverlaySettings settings, DateTimeOffset now)
    {
        if (!ReferenceEquals(data, _data) || !ReferenceEquals(settings, _settings) || now < _checkedAt || _start <= now)
        {
            _data = data;
            _settings = settings;
            _checkedAt = now;
            _start = UpcomingQuery.OverlayStart(data, settings, now);
        }
        return _start <= now;
    }
}
