using System.Text.Json.Serialization;

namespace BdoTimers.Core.Model;

public sealed record SoundAlert
{
    public bool Enabled { get; init; } = true;
    /// <summary>A sound key (see <see cref="Sounds.SoundKeys"/>); null plays the app-wide alert sound from settings.</summary>
    public string? Key { get; init; }
}

public sealed record ToastAlert
{
    public bool Enabled { get; init; } = true;
}

public sealed record TtsAlert
{
    public bool Enabled { get; init; } = true;
    public string Template { get; init; } = "{name} in {duration}";
    public string NowTemplate { get; init; } = "{name} now";
}

public sealed record OverlayAlert
{
    /// <summary>The longest lead a pop-up accepts: a day.</summary>
    public const int MaxLeadSeconds = 86400;

    public bool Enabled { get; init; }
    public int ShowMinutesBefore { get; init; } = 5;
    /// <summary>A lead that isn't whole minutes, in seconds; it replaces <see cref="ShowMinutesBefore"/>.</summary>
    public int? ShowSecondsBefore { get; init; }
    /// <summary>Set once a boss has its own pop-up setting, on or off. Until then, and unless its pop-up is on, the boss
    /// follows <see cref="OverlaySettings.Bosses"/>. Other timers always use their own.</summary>
    public bool Own { get; init; }

    /// <summary>How long before the occurrence the pop-up shows.</summary>
    [JsonIgnore]
    public TimeSpan Lead => ShowSecondsBefore is { } seconds ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromMinutes(ShowMinutesBefore);

    [JsonIgnore]
    public bool IsOwn => Own || Enabled;

    public OverlayAlert WithLead(int seconds) => seconds % 60 == 0
        ? this with { ShowMinutesBefore = seconds / 60, ShowSecondsBefore = null }
        : this with { ShowSecondsBefore = seconds };
}

public sealed record AlertConfig
{
    public static readonly IReadOnlyList<int> StandardLeadTimesMinutes = [15, 5, 1, 0];

    /// <summary>Minutes before the event; 0 means at the event. Null follows the default alert times in Settings.</summary>
    public IReadOnlyList<int>? LeadTimesMinutes { get; init; }
    public SoundAlert Sound { get; init; } = new();
    public ToastAlert Toast { get; init; } = new();
    public TtsAlert Tts { get; init; } = new();
    public OverlayAlert Overlay { get; init; } = new();

    /// <summary>The alert times in effect: the timer's own, else <paramref name="defaults"/>.</summary>
    public IReadOnlyList<int> LeadTimes(IReadOnlyList<int> defaults) => LeadTimesMinutes ?? defaults;

    /// <summary>True when the timer has its own alert times or sound, so changing the defaults in Settings won't change it.</summary>
    public bool OverridesDefaults => LeadTimesMinutes is not null || Sound.Key is not null || !Sound.Enabled;
}
