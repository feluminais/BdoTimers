namespace BdoTimers.Core.Model;

public enum OverlayLayout { List, Card, Bar }
public enum OverlayMouseProximity { Off, Fade, Hide }

/// <summary>A listed timer's row shows from <paramref name="Minutes"/> before its occurrence, or at any distance when
/// <paramref name="Always"/>; the minutes stay saved meanwhile.</summary>
public sealed record OverlayTimerWindow(Guid TimerId, int Minutes, bool Always = false);

/// <summary>How far ahead of its time a timed row shows: from <paramref name="Minutes"/> before, or at any distance when
/// <paramref name="Always"/>; the minutes stay saved meanwhile.</summary>
public sealed record OverlayLead(bool Always = false, int Minutes = 60)
{
    public bool Allows(TimeSpan left) => Always || left <= TimeSpan.FromMinutes(Minutes);
}

/// <summary>When the in-game overlay shows and how it looks.</summary>
public sealed record OverlaySettings
{
    public const string DefaultBackgroundColor = "#0B0B0C";

    /// <summary>Off: the overlay never shows, pop-ups included, and its hotkeys are released.</summary>
    public bool Enabled { get; init; } = true;
    public bool AlwaysShow { get; init; }
    /// <summary>Flips <see cref="AlwaysShow"/>.</summary>
    public Hotkey? AlwaysShowHotkey { get; init; } = DefaultHotkeys.AlwaysShow;
    public bool ShowOnHotkey { get; init; } = true;
    /// <summary>Shows the overlay for <see cref="ShowSeconds"/>; held only while <see cref="ShowOnHotkey"/> is on.</summary>
    public Hotkey? ShowHotkey { get; init; } = DefaultHotkeys.Show;
    public int ShowSeconds { get; init; } = 10;
    public OverlayMouseProximity MouseProximity { get; init; }
    /// <summary>Held to drag the overlay where it shows, without the Overlay settings. Mouse proximity still applies meanwhile.</summary>
    public Hotkey? MoveHotkey { get; init; } = DefaultHotkeys.Move;
    public OverlayLayout Layout { get; init; }
    public bool BossIcons { get; init; }
    public bool ShowOutline { get; init; }
    /// <summary>0.6 to 2.</summary>
    public double Scale { get; init; } = 1.0;
    /// <summary>The PC's local time.</summary>
    public bool ShowClock { get; init; } = true;
    /// <summary>The selected boss region's server time, beside the local time.</summary>
    public bool ShowServerTime { get; init; }
    /// <summary>The game world's time of day, beside the local time.</summary>
    public bool ShowGameTime { get; init; }
    public bool ShowPrevious { get; init; } = true;
    public bool ShowNext { get; init; } = true;
    /// <summary>How long before the spawn the Next boss section shows.</summary>
    public OverlayLead NextLead { get; init; } = new(Always: true);
    public bool ShowFarm { get; init; } = true;
    /// <summary>How long before the crop has grown the Farm row shows.</summary>
    public OverlayLead FarmLead { get; init; } = new(Always: true);
    public bool ShowFishing { get; init; } = true;
    /// <summary>The real time until night falls in game, or by night until day breaks.</summary>
    public bool ShowNight { get; init; }
    public bool ShowHorseRegistrations { get; init; }
    /// <summary>How long before a registration ends its row shows.</summary>
    public OverlayLead HorseLead { get; init; } = new(Always: true);
    public bool ShowCustomTimers { get; init; } = true;
    /// <summary>How long before a countdown or one-time event ends its row shows; a stopwatch has no end and always shows.
    /// A timer listed in <see cref="Timers"/> follows its own window instead.</summary>
    public OverlayLead CustomLead { get; init; } = new(Always: true);
    /// <summary>When the Guild bosses timer pops up on the overlay, in place of its own overlay alert; off until turned
    /// on.</summary>
    public OverlayAlert GuildBosses { get; init; } = new();
    /// <summary>When a boss pops up on the overlay before it spawns, for every boss without its own setting; off until
    /// turned on.</summary>
    public OverlayAlert Bosses { get; init; } = new();
    /// <summary>Timers that get a row while the overlay shows, inside a window before their next occurrence or always.
    /// Unlike a pop-up, a row never brings the overlay up; a timer that isn't listed gets none.</summary>
    public IReadOnlyList<OverlayTimerWindow> Timers { get; init; } = [];
    /// <summary>"#RRGGBB"; also used when the picture can't be read.</summary>
    public string BackgroundColor { get; init; } = DefaultBackgroundColor;
    /// <summary>A picture's file name inside the app's images folder; it replaces the colour.</summary>
    public string? BackgroundImage { get; init; }
    public PictureAlignment BackgroundImageAlignment { get; init; }
    public double BackgroundOpacity { get; init; } = 0.85;
    /// <summary>0.2 to 1.</summary>
    public double TextOpacity { get; init; } = 1.0;
}
