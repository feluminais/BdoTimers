using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using BdoTimers.App.Alerts;
using BdoTimers.App.Theme;
using BdoTimers.Core.Agent;
using BdoTimers.Core.Diagnostics;
using BdoTimers.Core.Model;
using BdoTimers.Core.Scheduling;
using BdoTimers.Core.Seed;
using BdoTimers.Core.Sounds;
using BdoTimers.Core.Storage;
using BdoTimers.Core.Updates;
using BdoTimers.Core.Text;
using CheckStatus = BdoTimers.Core.Updates.UpdateStatus;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels.Panels;

public sealed partial class SettingsPanelViewModel : ObservableObject, IDraftPanel
{
    readonly AppServices _services;
    readonly EditDraft<AppSettings> _draft;
    public bool RegionSaved => (string)Region.Value! == _services.Timers.Current.SelectedBossRegion;
    public bool HasChanges => _draft.HasChanges || !RegionSaved || DstMaintenanceChanged;
    bool _closed;
    bool _previewingTheme;
    AppSettings _lastSettings;
    PreparedRestore? _preparedRestore;

    [ObservableProperty] private Choice _region;
    [ObservableProperty] private string? _regionError;
    [ObservableProperty] private string _dstMaintenanceText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DstMaintenanceInvalid))] private string? _dstMaintenanceError;
    [ObservableProperty] private string? _autostartError;
    [ObservableProperty] private string? _agentError;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AlertSound))] private IReadOnlyList<Choice> _alertSounds = [];
    [ObservableProperty] private string? _soundError;
    [ObservableProperty] private bool _hasDeletedTodoDefaults;
    [ObservableProperty] private bool _needsTimetableReview;
    [ObservableProperty] private bool _reviewingTimetable;
    [ObservableProperty] private bool _confirmingRestore;
    [ObservableProperty] private string? _restoreDescription;
    [ObservableProperty] private string? _dataStatus;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportBackupCommand), nameof(ChooseRestoreCommand), nameof(ConfirmRestoreCommand))]
    private bool _dataBusy;
    [ObservableProperty] private string? _updateStatus;
    [ObservableProperty] private string? _availableVersion;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _updateChecking;
    Uri? _releasePage;

    public IReadOnlyList<Choice> Themes { get; } =
        [new("Classic", AppSettings.ClassicTheme), .. ThemeCatalog.Presets.Select(preset => new Choice(preset.Name, preset.Id))];
    public Choice SelectedTheme
    {
        get => Themes.FirstOrDefault(choice => Equals(choice.Value, Current.ThemeId)) ?? Themes[0];
        set
        {
            if (value?.Value is not string id) return;
            UpdateSettings(settings => settings with { ThemeId = id });
            _previewingTheme = true;
            _services.PreviewTheme(id);
        }
    }

    public IReadOnlyList<Choice> TextSizes { get; } = new[] { 1d, 1.1, 1.25, 1.5 }
        .Select(scale => new Choice($"{scale:P0}", scale)).ToList();
    public AppHealth Health => _services.Health;
    public Choice TextSize
    {
        get => TextSizes.MinBy(choice => Math.Abs((double)choice.Value! - Current.TextScale))!;
        set => UpdateSettings(settings => settings with { TextScale = (double)value.Value! });
    }
    public IReadOnlyList<Choice> Regions { get; } = BossRegions.All.Select(r => new Choice(r.Label, r.Id)).ToList();
    public IReadOnlyList<Choice> Voices { get; } = KokoroEngine.Voices.Select(v => new Choice(v.Label, v.Id)).ToList();
    public ObservableCollection<UserSoundRow> UserSounds { get; } = [];
    public LeadChipsViewModel DefaultLeads { get; }
    /// <summary>The overlay pop-up of every boss without its own.</summary>
    public PopUpLeadViewModel BossPopUp { get; }
    public TodoScheduleEditorViewModel DailyTodoReset { get; }
    public TodoScheduleEditorViewModel WeeklyTodoReset { get; }
    public Confirmation AlertReset { get; }
    public Confirmation TimetableReset { get; }
    public string Version { get; } = ProductVersion.Number;
    public string TimetableVerified => $"{_services.Region.ShortLabel} · Verified {_services.Seed.VerifiedOn ?? "unknown"}";
    public string? TimetableSource => string.Join('\n', new[] { _services.Seed.Source }
        .Concat(_services.Seed.SourceUrls ?? []).Where(s => s is not null));
    public string TimetableZone => $"Times in {_services.Seed.TimeZoneId}";
    public string ResetTimetableLabel => $"Reset bosses to the {_services.Region.ShortLabel} timetable";
    public string ResetTimetableConfirmation => $"{ResetTimetableLabel}?";
    public string ResetAlertLabel => $"Reset {_services.Region.ShortLabel} boss alert settings";
    public string ResetAlertConfirmation => $"{ResetAlertLabel}?";
    public ObservableCollection<TimetableChangeRow> TimetableChanges { get; } = [];
    public bool CanUseData => !DataBusy;
    /// <summary>The overlay's options. They apply at once and are no part of the draft that Save keeps.</summary>
    public OverlayOptionsViewModel Overlay { get; }
    /// <summary>The category to open on, such as "Bosses", whose Region sets the overlay's server time; General when null.</summary>
    public string? OpenAt { get; init; }
    /// <summary>The sheet is asked to switch to a category, ending any search.</summary>
    public event Action<string>? CategoryRequested;
    public void ShowCategory(string category) => CategoryRequested?.Invoke(category);

    public SettingsPanelViewModel(AppServices services)
    {
        _services = services;
        Overlay = new OverlayOptionsViewModel(services, () => ShowCategory("Bosses"));
        services.Updates.Changed += UpdateCheckChanged;
        RefreshUpdateCheck();
        var s = services.Settings.Current;
        _draft = new(s);
        _lastSettings = s;
        _region = Regions.Single(r => (string)r.Value! == services.Timers.Current.SelectedBossRegion);
        ReloadSounds();
        // So Test voice speaks without first waiting for the model.
        services.Tts.Warm(s.TtsVoice);
        DefaultLeads = new LeadChipsViewModel(s.DefaultLeadTimesMinutes,
            leads => UpdateSettings(x => x with { DefaultLeadTimesMinutes = leads }));
        BossPopUp = new PopUpLeadViewModel(s.Overlay.Bosses,
            popUp => UpdateSettings(x => x with { Overlay = x.Overlay with { Bosses = popUp } }));
        DailyTodoReset = new TodoScheduleEditorViewModel(TodoCadence.Daily, s.DailyTodoReset,
            schedule => UpdateSettings(x => x with { DailyTodoReset = schedule }));
        WeeklyTodoReset = new TodoScheduleEditorViewModel(TodoCadence.Weekly, s.WeeklyTodoReset,
            schedule => UpdateSettings(x => x with { WeeklyTodoReset = schedule }));
        DailyTodoReset.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanFinish));
        WeeklyTodoReset.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanFinish));
        AlertReset = new Confirmation(services.Timers.ResetBossAlerts);
        TimetableReset = new Confirmation(() => { services.Timetable.Reset(); RefreshTimetable(); });
        HasDeletedTodoDefaults = services.Todos.Current.Lists.Any(list => list.IsBuiltIn && list.Deleted)
            || services.Todos.Current.Lists.All(list => list.Id != TodoSeed.DailyId)
            || services.Todos.Current.Lists.All(list => list.Id != TodoSeed.WeeklyId);
        RefreshTimetable();
        LoadDstMaintenance();
        services.Settings.Changed += OnSettingsChanged;
    }

    AppSettings Current => _draft.Current;
    void UpdateSettings(Func<AppSettings, AppSettings> change) { _draft.Update(change); OnSettingsChanged(); }

    public bool Autostart
    {
        get => Current.Autostart;
        set
        {
            AutostartError = null;
            UpdateSettings(s => s with { Autostart = value });
        }
    }

    partial void OnRegionChanged(Choice value)
    {
        ReviewingTimetable = false;
        TimetableReset.IsAsking = AlertReset.IsAsking = false;
        OnPropertyChanged(nameof(RegionSaved));
        LoadDstMaintenance();
    }

    public bool DstMaintenanceInvalid => DstMaintenanceError is not null;
    public Func<DateTime> TodayProvider => () => _services.Clock.UtcNow.LocalDateTime;
    string RegionId => (string)Region.Value!;
    DateOnly? SavedDstMaintenance => BossRegions.ActiveDstMaintenance(_services.Timers.Current, RegionId, _services.Clock.UtcNow);
    bool DstMaintenanceChanged => Parsing.TryParseOptionalDate(DstMaintenanceText, out var day) && day != SavedDstMaintenance;

    void LoadDstMaintenance()
    {
        DstMaintenanceText = SavedDstMaintenance is { } day ? Parsing.FormatDate(day) : "";
        // The same text can mean a different check in another region.
        OnDstMaintenanceTextChanged(DstMaintenanceText);
    }

    partial void OnDstMaintenanceTextChanged(string value)
    {
        DstMaintenanceError = !Parsing.TryParseOptionalDate(value, out var day) ? "Enter a date (YYYY-MM-DD)."
            : day is { } d && ScheduleMath.ServerSwitch(d, BossRegions.Find(RegionId).TimeZoneId) is null ? "No clock change near this date"
            : null;
        OnPropertyChanged(nameof(CanFinish));
    }

    public bool CloseToTray
    {
        get => Current.CloseToTray;
        set => UpdateSettings(s => s with { CloseToTray = value });
    }

    public bool GarmothTracker
    {
        get => Current.GarmothTracker;
        set => UpdateSettings(s => s with { GarmothTracker = value });
    }

    public bool AgentAccess
    {
        get => Current.AgentAccess;
        set => UpdateSettings(s => s with { AgentAccess = value });
    }

    [RelayCommand]
    void CopyMcpCommand()
    {
        try
        {
            Clipboard.SetText(AgentSetup.ClaudeCodeCommand(AppContext.BaseDirectory, App.InstanceName));
            AgentError = null;
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't copy the MCP command", ex);
            AgentError = "Couldn't copy";
        }
    }

    public bool ShowCurrentTimers
    {
        get => Current.Today.ShowCurrentTimers;
        set => UpdateSettings(s => s with { Today = s.Today with { ShowCurrentTimers = value } });
    }

    public bool ShowDaily
    {
        get => Current.Today.ShowDaily;
        set => UpdateSettings(s => s with { Today = s.Today with { ShowDaily = value } });
    }

    public bool ShowWeekly
    {
        get => Current.Today.ShowWeekly;
        set => UpdateSettings(s => s with { Today = s.Today with { ShowWeekly = value } });
    }

    public bool ShowGarmoth
    {
        get => Current.Today.ShowGarmoth;
        set => UpdateSettings(s => s with { Today = s.Today with { ShowGarmoth = value } });
    }

    public bool ShowNight
    {
        get => Current.Today.ShowNight;
        set => UpdateSettings(s => s with { Today = s.Today with { ShowNight = value } });
    }

    /// <summary>The saved app-wide sound, or the default when it's gone.</summary>
    public Choice? AlertSound
    {
        get => AlertSounds.FirstOrDefault(c => (string)c.Value! == Current.AlertSound) ?? AlertSounds[0];
        set
        {
            if (value?.Value is string key) UpdateSettings(s => s with { AlertSound = key });
        }
    }

    public double Volume { get => Current.Volume; set => UpdateSettings(s => s with { Volume = (float)value }); }

    public double VoiceVolume { get => Current.VoiceVolume; set => UpdateSettings(s => s with { VoiceVolume = (float)value }); }

    public Choice? Voice
    {
        get => Voices.FirstOrDefault(v => (string)v.Value! == Current.TtsVoice)
               ?? Voices.FirstOrDefault(v => (string)v.Value! == KokoroEngine.Default.Id)
               ?? Voices.FirstOrDefault();
        set
        {
            UpdateSettings(s => s with { TtsVoice = value?.Value as string });
            // A UK voice needs the model loaded for British English, and a US one for American.
            _services.Tts.Warm(value?.Value as string);
        }
    }

    public double SpeechRate
    {
        get => Current.TtsRate;
        set => UpdateSettings(s => s with { TtsRate = (int)Math.Round(value) });
    }

    public bool CanFinish => !DailyTodoReset.InvalidTime && !WeeklyTodoReset.InvalidTime && !DstMaintenanceInvalid;
    public PanelPresentation Presentation => PanelPresentation.Sheet;

    public async Task SaveAsync()
    {
        var region = (string)Region.Value!;
        var data = _services.Timers.Current;
        var seeded = SeedService.ApplyIfNeeded(data, SeedService.LoadEmbedded(region), new AlertConfig(), region);
        var enabled = seeded.Timers.Where(t => !t.IsBuiltIn || BossRegions.RegionOf(t) == region)
            .Select(t => t.Preset == Presets.WarOfTheRoses && Presets.IsDefaultWarOfTheRoses(t.Scheduled, data.SelectedBossRegion)
                ? t with { Scheduled = Presets.WarOfTheRosesSchedule(region) } : t);
        await _services.Tts.GenerateLinesAsync(SpeechLines.ForTimers(enabled, Current.DefaultLeadTimesMinutes, _services.Clock), Current.TtsVoice, Current.TtsRate);
        var previous = _services.Settings.Current;
        var next = _draft.Apply(previous);
        try
        {
            if (next.Autostart != previous.Autostart) BdoTimers.App.Autostart.Apply(next.Autostart);
            _services.Todos.Reconcile(next);
            _services.Settings.Update(_draft.Apply);
        }
        catch
        {
            try
            {
                if (next.Autostart != previous.Autostart) BdoTimers.App.Autostart.Apply(previous.Autostart);
                _services.Todos.Reconcile(previous);
            }
            catch (Exception ex) { Log.Error("Couldn't restore settings after save failed", ex); }
            throw;
        }
        if (DstMaintenanceChanged && Parsing.TryParseOptionalDate(DstMaintenanceText, out var maintenance))
            _services.Timers.SetDstMaintenance(region, maintenance);
        if (!RegionSaved) _services.Timetable.SelectRegion(region);
    }

    void OnSettingsChanged()
    {
        var previous = _lastSettings;
        var next = _lastSettings = Current;
        foreach (var (value, properties) in Watched)
            if (!Equals(value(previous), value(next)))
                foreach (var property in properties) OnPropertyChanged(property);
    }

    /// <summary>The panel properties that follow a setting changed from outside, by the setting they read.</summary>
    static readonly (Func<AppSettings, object?> Value, string[] Properties)[] Watched =
    [
        (s => s.Autostart, [nameof(Autostart)]),
        (s => s.CloseToTray, [nameof(CloseToTray)]),
        (s => s.GarmothTracker, [nameof(GarmothTracker)]),
        (s => s.AgentAccess, [nameof(AgentAccess)]),
        (s => s.Today, [nameof(ShowCurrentTimers), nameof(ShowDaily), nameof(ShowWeekly), nameof(ShowGarmoth), nameof(ShowNight)]),
        (s => s.ThemeId, [nameof(SelectedTheme)]),
        (s => s.TextScale, [nameof(TextSize)]),
        (s => s.AlertSound, [nameof(AlertSound), nameof(HasAlertSound)]),
        (s => s.Volume, [nameof(Volume)]),
        (s => s.VoiceVolume, [nameof(VoiceVolume)]),
        (s => s.TtsVoice, [nameof(Voice)]),
        (s => s.TtsRate, [nameof(SpeechRate)]),
    ];

    /// <summary>Rebuilds the sound list and the "Your sounds" rows.</summary>
    void ReloadSounds()
    {
        AlertSounds = SoundChoices.ForApp(_services.Sounds);
        UserSounds.Clear();
        foreach (var key in _services.Sounds.Keys())
            UserSounds.Add(new UserSoundRow(SoundChoices.Label(key), key, _services.Audio.PlaySound, RemoveSound));
    }

    [RelayCommand]
    void AddSound()
    {
        var (key, error) = _services.Files.AddSound();
        SoundError = error;
        if (key is not null) ReloadSounds();
    }

    void RemoveSound(string key)
    {
        SoundError = _services.Files.RemoveSound(key);
        if (SoundError is null && Current.AlertSound == key) UpdateSettings(s => s with { AlertSound = new AppSettings().AlertSound });
        ReloadSounds();
    }

    /// <summary>False while the app-wide sound is No sound, so its Test button and volume have nothing to act on.</summary>
    public bool HasAlertSound => Current.AlertSound != SoundKeys.None;

    [RelayCommand]
    void PreviewSound() => _services.Audio.PlaySound(Current.AlertSound, Current.Volume);

    [RelayCommand]
    void TestAlert() => _services.Support.SendTestAlert(Current);

    /// <summary>Two respelled boss names, so the test also shows pronunciation.</summary>
    [RelayCommand]
    void TestVoice() => _services.Audio.Speak("Kzarka and Uturi in 5 minutes", Current);


    [RelayCommand]
    void OpenNotificationSettings() => ToastChannel.OpenWindowsNotificationSettings();

    [RelayCommand]
    void RestoreTodoDefaults()
    {
        _services.Todos.RestoreDefaults(_services.Settings.Current);
        HasDeletedTodoDefaults = false;
    }

    void RefreshTimetable()
    {
        var review = TimetableUpdates.Review(_services.Timers.Current, _services.Seed);
        NeedsTimetableReview = review.NeedsReview;
        TimetableChanges.Clear();
        foreach (var change in review.Changes) TimetableChanges.Add(new(change));
    }

    [RelayCommand]
    void ReviewTimetable()
    {
        RefreshTimetable();
        ReviewingTimetable = true;
    }

    [RelayCommand]
    void CancelTimetable() => ReviewingTimetable = false;

    [RelayCommand]
    void ApplyTimetable()
    {
        _services.Timetable.Apply(TimetableChanges.Where(c => c.Apply).Select(c => c.Change.Name));
        ReviewingTimetable = false;
        RefreshTimetable();
    }

    [RelayCommand]
    void KeepTimetable()
    {
        _services.Timetable.Apply([]);
        ReviewingTimetable = false;
        RefreshTimetable();
    }

    [RelayCommand(CanExecute = nameof(CanUseData))]
    async Task ExportBackup()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export backup", Filter = "BDO Timers backup (*.zip)|*.zip", DefaultExt = ".zip",
            FileName = $"BdoTimers-backup-{_services.Clock.UtcNow.ToLocalTime():yyyy-MM-dd}.zip",
        };
        if (dialog.ShowDialog() != true) return;
        DataBusy = true;
        DataStatus = "Saving backup…";
        try
        {
            await Task.Run(() => _services.ExportBackup(dialog.FileName, Version));
            DataStatus = "Backup saved";
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't export backup", ex);
            DataStatus = $"Couldn't save backup: {ex.Message}";
        }
        finally { DataBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanUseData))]
    async Task ChooseRestore()
    {
        var dialog = new OpenFileDialog { Title = "Restore backup", Filter = "BDO Timers backup (*.zip)|*.zip" };
        if (dialog.ShowDialog() != true) return;
        CancelRestore();
        DataBusy = true;
        DataStatus = "Checking backup…";
        try
        {
            var prepared = await Task.Run(() => _services.PrepareRestore(dialog.FileName));
            if (_closed) { BackupArchive.Discard(prepared); return; }
            _preparedRestore = prepared;
            RestoreDescription = $"{Path.GetFileName(dialog.FileName)} · {prepared.Manifest.CreatedAtUtc.ToLocalTime():g}";
            ConfirmingRestore = true;
            DataStatus = null;
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't prepare backup restore", ex);
            DataStatus = $"Couldn't restore backup: {ex.Message}";
        }
        finally { DataBusy = false; }
    }

    [RelayCommand]
    void CancelRestore()
    {
        if (_preparedRestore is { } prepared)
        {
            try { BackupArchive.Discard(prepared); }
            catch (Exception ex) { Log.Error("Couldn't remove prepared restore", ex); }
        }
        _preparedRestore = null;
        ConfirmingRestore = false;
    }

    [RelayCommand(CanExecute = nameof(CanUseData))]
    void ConfirmRestore()
    {
        if (_preparedRestore is not { } prepared) return;
        _preparedRestore = null;
        ConfirmingRestore = false;
        _services.RestartForRestore(prepared);
    }

    public void OnClosed()
    {
        if (_previewingTheme) _services.PreviewTheme(null);
        Overlay.OnClosed();
        _services.Settings.Changed -= OnSettingsChanged;
        _closed = true;
        _services.Updates.Changed -= UpdateCheckChanged;
        CancelRestore();
    }

    void UpdateCheckChanged() => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        if (!_closed) RefreshUpdateCheck();
    });

    void RefreshUpdateCheck()
    {
        var result = _services.Updates.Current;
        UpdateChecking = result.Status == CheckStatus.Checking;
        UpdateStatus = result.Status switch
        {
            CheckStatus.Checking => "Checking",
            CheckStatus.UpToDate => "Up to date",
            CheckStatus.UpdateAvailable => "Update available",
            CheckStatus.CouldNotCheck => "Couldn't check",
            _ => null,
        };
        AvailableVersion = result.Release?.Number;
        _releasePage = result.Release?.Page;
    }

    bool CanCheckForUpdates() => !UpdateChecking;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    async Task CheckForUpdates()
    {
        UpdateChecking = true;
        UpdateStatus = "Checking";
        AvailableVersion = null;
        _releasePage = null;
        await Task.Run(() => _services.Updates.CheckAsync());
        if (!_closed) RefreshUpdateCheck();
    }

    [RelayCommand]
    void OpenRelease()
    {
        if (_releasePage is not { } page) return;
        try { Open(page.AbsoluteUri); }
        catch (Exception ex)
        {
            Log.Error("Couldn't open the release page", ex);
            UpdateStatus = "Couldn't open release";
        }
    }

    [RelayCommand]
    void OpenDataFolder() => _services.Support.OpenDataFolder();

    [RelayCommand]
    void OpenLogs() => _services.Support.OpenLogs();

    [RelayCommand]
    void CopyDiagnostics() => _services.Support.CopyDiagnostics();

    /// <summary>The GPL asks that the source be offered to everyone who gets the app.</summary>
    [RelayCommand]
    void OpenSource() => Open(GitHubReleaseSource.Repository);

    [RelayCommand]
    void OpenLicenses() => Open(Path.Combine(AppContext.BaseDirectory, "licenses"));

    static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}

/// <summary>A line in Settings' "Your sounds": the sound's name with play and remove buttons.</summary>
public sealed partial class UserSoundRow(string name, string key, Action<string> play, Action<string> remove)
{
    public string Name => name;

    [RelayCommand]
    void Play() => play(key);

    [RelayCommand]
    void Remove() => remove(key);
}
