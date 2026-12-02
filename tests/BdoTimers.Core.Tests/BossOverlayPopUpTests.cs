using BdoTimers.Core.Model;
using BdoTimers.Core.Scheduling;
using static BdoTimers.Core.Tests.TestTimes;

namespace BdoTimers.Core.Tests;

public class BossOverlayPopUpTests
{
    static readonly OverlaySettings Off = new()
    {
        ShowClock = false, ShowPrevious = false, ShowNext = false, ShowFarm = false, ShowFishing = false, ShowCustomTimers = false,
    };
    static readonly OverlaySettings AllBosses = Off with { Bosses = new OverlayAlert { Enabled = true }.WithLead(90) };

    /// <summary>Tuesday 12:20 in Berlin, 20 minutes after <see cref="BerlinNoon"/>.</summary>
    static readonly TimerDef Kzarka = TestTimers.Boss("Kzarka", DayOfWeek.Tuesday, 12, 20);
    static readonly DateTimeOffset Spawn = BerlinNoon.AddMinutes(20);

    static TimerDef With(TimerDef t, OverlayAlert popUp) => t with { Alerts = t.Alerts with { Overlay = popUp } };

    [Fact]
    public void A_boss_without_its_own_setting_pops_up_by_the_bosses_setting_to_the_second()
    {
        var data = new AppData { Timers = [Kzarka] };

        Assert.Null(UpcomingQuery.OverlayStart(data, Off, BerlinNoon));
        Assert.Equal(Spawn.AddSeconds(-90), UpcomingQuery.OverlayStart(data, AllBosses, BerlinNoon));
        Assert.Empty(UpcomingQuery.ForOverlay(data, AllBosses, Spawn.AddSeconds(-91)));
        Assert.Equal(Kzarka.Id, Assert.Single(UpcomingQuery.ForOverlay(data, AllBosses, Spawn.AddSeconds(-90))).Timer.Id);
        Assert.True(new OverlayPopUpGate().MayBeDue(data, AllBosses, Spawn.AddSeconds(-90)));
    }

    [Fact]
    public void A_boss_with_its_own_setting_ignores_the_bosses_setting()
    {
        var early = With(Kzarka, new OverlayAlert { Enabled = true, ShowMinutesBefore = 10 });
        var never = With(Kzarka, new OverlayAlert { Own = true });

        Assert.Equal(Spawn.AddMinutes(-10), UpcomingQuery.OverlayStart(new AppData { Timers = [early] }, AllBosses, BerlinNoon));
        Assert.Equal(Spawn.AddMinutes(-10), UpcomingQuery.OverlayStart(new AppData { Timers = [early] }, Off, BerlinNoon));
        Assert.Null(UpcomingQuery.OverlayStart(new AppData { Timers = [never] }, AllBosses, BerlinNoon));
    }

    [Fact]
    public void The_bosses_setting_leaves_other_timers_alone()
    {
        var weekly = TestTimers.Scheduled("Weekly", DayOfWeek.Tuesday, 12, 20);

        Assert.Null(UpcomingQuery.OverlayStart(new AppData { Timers = [weekly] }, AllBosses, BerlinNoon));
    }

    [Fact]
    public void A_lead_keeps_whole_minutes_as_minutes()
    {
        var popUp = new OverlayAlert { ShowSecondsBefore = 45 };

        Assert.Equal(TimeSpan.FromSeconds(45), popUp.Lead);
        Assert.Equal(new OverlayAlert { ShowMinutesBefore = 2 }, popUp.WithLead(120));
        Assert.Equal(TimeSpan.FromSeconds(30), popUp.WithLead(120).WithLead(30).Lead);
    }
}
