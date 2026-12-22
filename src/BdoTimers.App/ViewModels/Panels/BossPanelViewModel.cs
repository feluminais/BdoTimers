using BdoTimers.App.Controls;
using BdoTimers.Core.Model;
using BdoTimers.Core.Scheduling;
using BdoTimers.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>
/// A boss's alerts, spawn times and picture. Any boss can be removed; a boss the player added can also be renamed and
/// limited to dates, for event bosses.
/// </summary>
public sealed partial class BossPanelViewModel : ObservableObject, IDraftPanel
{
    readonly AppServices _services;
    readonly IPanelHost _host;
    readonly Guid _id;
    readonly TimerEditor _editor;
    public bool HasChanges => _editor.HasChanges;
    public bool IsGone { get; private set; }
    public void Save() => _editor.Save();
    public void OnClosed() => _editor.Close();

    [ObservableProperty] private bool _alertsOn;
    [ObservableProperty] private bool _showTimes;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AppliesText)), NotifyPropertyChangedFor(nameof(CanFinish))] private string _name;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanFinish))] private bool _nameInvalid;
    [ObservableProperty] private IReadOnlyList<ArtPicture> _images;
    [ObservableProperty] private bool _hasPicture;
    [ObservableProperty] private string? _pictureError;
    [ObservableProperty] private string _startDateText = "";
    [ObservableProperty] private string _endDateText = "";
    [ObservableProperty] private bool _startDateInvalid;
    [ObservableProperty] private bool _endDateInvalid;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ScheduleValid)), NotifyPropertyChangedFor(nameof(CanFinish))] private string _scheduleError = "";

    public bool IsAdded { get; }
    public string NextText { get; }
    public string AppliesText => $"Applies to every {Name} spawn";
    public AlertRowsViewModel Alerts { get; }
    public SlotListViewModel Slots { get; }
    public string TimeZoneNote { get; }
    public bool CanFinish => !NameInvalid && ScheduleValid && Slots.IsValid && !Alerts.VoiceLineInvalid;
    public bool ScheduleValid => ScheduleError.Length == 0;
    public Func<DateTime> TodayProvider { get; }
    public bool CanRemove { get; }
    public Confirmation Remove { get; }
    public string? RemoveTooltip => IsAdded ? null : "Settings → Bosses → Reset bosses brings it back";

    TimerDef Boss => _editor.Current;

    /// <param name="isNew">The boss is stored when the panel is saved; closing it unsaved leaves nothing behind.</param>
    public BossPanelViewModel(AppServices services, IPanelHost host, TimerDef boss, bool isNew = false)
    {
        _services = services;
        _host = host;
        _id = boss.Id;
        _editor = new(services, boss, isNew);
        CanRemove = !isNew;
        _alertsOn = boss.Enabled;
        _name = boss.Name;
        _images = [services.Art.For(boss)];
        _hasPicture = boss.ImageFile is not null;
        Placement = new PicturePlacement(SetPictureFocus);
        ShowPlacement();
        IsAdded = boss.AddedByUser;
        // A boss the player added is mostly its spawn times.
        _showTimes = IsAdded;
        NextText = NextSpawnText(boss, services.Clock.UtcNow);
        Alerts = new AlertRowsViewModel(services, boss, _editor);
        var spec = boss.Scheduled ?? new ScheduledSpec();
        _startDateText = spec.StartDate is { } start ? Parsing.FormatDate(start) : "";
        _endDateText = spec.EndDate is { } end ? Parsing.FormatDate(end) : "";
        Slots = new SlotListViewModel(spec.Slots,
            slots => _editor.Modify(t => t with { Scheduled = (t.Scheduled ?? spec) with { Slots = slots } }),
            defaults: services.Timetable.BundledSchedule(boss)?.Slots);
        TimeZoneNote = $"Server time ({TimeZoneInfo.FindSystemTimeZoneById(spec.TimeZoneId).StandardName})";
        Alerts.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanFinish));
        Slots.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanFinish));
        var zone = TimeZoneInfo.FindSystemTimeZoneById(spec.TimeZoneId);
        TodayProvider = () => TimeZoneInfo.ConvertTime(services.Clock.UtcNow, zone).Date;
        Remove = new Confirmation(RemoveBoss, hideAfter: false);
    }

    partial void OnAlertsOnChanged(bool value) => _editor.Modify(t => t with { Enabled = value });

    partial void OnNameChanged(string value)
    {
        if (!IsAdded) return;
        var name = value.Trim();
        NameInvalid = name.Length == 0 || !BdoTimers.Core.Seed.BossEdits.IsNameFree(_services.Timers.Current,
            BdoTimers.Core.Seed.BossRegions.RegionOf(Boss), name, _id);
        if (NameInvalid) return;
        _editor.Modify(t => t with { Name = name });
        Images = [_services.Art.For(Boss)];
        ShowPlacement();
    }

    partial void OnStartDateTextChanged(string value) => ApplyDateRange();
    partial void OnEndDateTextChanged(string value) => ApplyDateRange();

    void ApplyDateRange()
    {
        if (!IsAdded) return;
        StartDateInvalid = !Parsing.TryParseOptionalDate(StartDateText, out var first);
        EndDateInvalid = !Parsing.TryParseOptionalDate(EndDateText, out var last);
        ScheduleError = StartDateInvalid || EndDateInvalid ? "Enter a date (YYYY-MM-DD)." : "";
        if (!ScheduleValid) return;
        try { _editor.Modify(t => t with { Scheduled = t.Scheduled! with { StartDate = first, EndDate = last } }); }
        catch (ArgumentException ex) { ScheduleError = ex.Message; EndDateInvalid = true; }
    }

    [RelayCommand]
    void ToggleTimes() => ShowTimes = !ShowTimes;

    public PicturePlacement Placement { get; }
    /// <summary>A drag sets the point many times; the draft keeps only the last.</summary>
    const string PictureFocusKey = "picture-focus";

    [RelayCommand]
    void ChoosePicture()
    {
        var (file, error) = _services.Files.ChoosePicture();
        PictureError = error;
        if (file is not null) ReplacePicture(file);
    }

    [RelayCommand]
    void RemovePicture()
    {
        PictureError = null;
        ReplacePicture(null);
    }

    void ReplacePicture(string? file)
    {
        // A new picture starts with its own framing.
        _editor.Modify(t => t with { ImageFile = file, ImageFocus = null });
        Images = [_services.Art.For(Boss)];
        HasPicture = file is not null;
        ShowPlacement();
    }

    void SetPictureFocus(PicturePoint? point)
    {
        _editor.Modify(t => t with { ImageFocus = point }, PictureFocusKey);
        Images = [_services.Art.For(Boss)];
        ShowPlacement();
    }

    void ShowPlacement() => Placement.Show(Images[0], !_services.Art.IsPlaceholder(Images[0]), Boss.ImageFocus is not null);

    void RemoveBoss()
    {
        _host.CompletePanelEdits();
        _services.Undo.DeleteBoss(_id);
        IsGone = true;
        _host.ClosePanel();
    }

    internal static string NextSpawnText(TimerDef timer, DateTimeOffset now)
    {
        var next = OccurrenceSource.Next(timer, now);
        return next is { } at
            ? $"Next · {Formats.DayTime(at)} · in {DurationFormat.Countdown(at - now)}"
            : "No upcoming spawns";
    }
}
