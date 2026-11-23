using BdoTimers.Core.Model;

namespace BdoTimers.Core.Tests;

public class WindowPlacementMemoryTests
{
    static readonly WindowRect[] Monitors = [new(0, 0, 1920, 1040), new(1920, 0, 2560, 1400)];
    static readonly WindowRect[] Asleep = [new(0, 0, 1024, 728)];
    static readonly WindowRect Chosen = new(2200, 100, 1400, 1000);

    [Fact]
    public void MonitorsAsleepAndBackRestoreTheChosenPlacement()
    {
        var memory = new WindowPlacementMemory();
        memory.Choose(Chosen, Monitors);

        var requested = memory.Request(Chosen, Asleep, now: 10_000);
        var fitted = WindowGeometry.Clamp(requested, Asleep);
        memory.Applied(fitted);
        memory.Moved(fitted, Asleep, now: 10_050);

        Assert.Equal(Chosen, memory.Request(fitted, Monitors, now: 3_600_000));
    }

    [Fact]
    public void WindowsRearrangingBeforeItReportsTheChangeIsNotAChoice()
    {
        var memory = new WindowPlacementMemory();
        memory.Choose(Chosen, Monitors);

        memory.Moved(new(0, 0, 1024, 728), Asleep, now: 10_000);

        Assert.Equal(Chosen, memory.Chosen);
    }

    [Fact]
    public void WindowsRearrangingJustAfterTheChangeIsNotAChoice()
    {
        var memory = new WindowPlacementMemory();
        memory.Choose(Chosen, Monitors);
        memory.Request(Chosen, Asleep, now: 10_000);

        memory.Moved(new(0, 0, 1024, 728), Asleep, now: 10_000 + WindowPlacementMemory.SettleMilliseconds - 1);

        Assert.Equal(Chosen, memory.Chosen);
    }

    [Fact]
    public void KeyboardSnapOnSettledScreensBecomesTheChoice()
    {
        var memory = new WindowPlacementMemory();
        memory.Choose(Chosen, Monitors);
        memory.Request(Chosen, Monitors, now: 10_000);
        WindowRect snapped = new(1920, 0, 1280, 1400);

        memory.Moved(snapped, Monitors, now: 10_100);

        Assert.Equal(snapped, memory.Chosen);
    }

    [Fact]
    public void TheAppsOwnFittingIsNotAChoice()
    {
        var memory = new WindowPlacementMemory();
        memory.Choose(new(0, 0, 3000, 2000), Monitors);
        WindowRect fitted = new(0, 0, 1920, 1040);
        memory.Applied(fitted);

        memory.Moved(fitted with { Left = 0.4 }, Monitors, now: 60_000);

        Assert.Equal(new WindowRect(0, 0, 3000, 2000), memory.Chosen);
    }

    [Fact]
    public void WithNothingChosenTheCurrentPlacementIsKept()
    {
        var memory = new WindowPlacementMemory();
        WindowRect current = new(100, 100, 960, 720);

        Assert.Equal(current, memory.Request(current, Monitors, now: 0));
        Assert.Equal(current, memory.Chosen);
    }
}
