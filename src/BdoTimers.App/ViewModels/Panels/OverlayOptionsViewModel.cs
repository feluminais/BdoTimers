using System.Windows.Media;
using System.Windows.Threading;
using BdoTimers.App.Art;
using BdoTimers.App.Controls;
using BdoTimers.App.Overlay;
using BdoTimers.Core.Model;
using BdoTimers.Core.Scheduling;
using BdoTimers.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>
/// The Overlay options in Settings. While they show, the overlay is a draggable preview, and every change applies at
/// once, apart from Settings' own Save.
/// </summary>
public sealed partial class OverlayOptionsViewModel : ObservableObject
{
    static readonly string[] SwatchColors = ["#0B0B0C", "#2A2118", "#3A1417", "#141B2E", "#16261C", "#23272B", "#2B1E33", "#3B3222"];

    readonly AppServices _services;
    readonly Action _showRegion;
    // Picking in the colour square changes the colour many times a second; it's saved once the picking pauses.
    readonly DispatcherTimer _colorSave = new() { Interval = TimeSpan.FromMilliseconds(150) };
    bool _syncing;
    bool _closed;
    OverlaySettings _lastSettings;

    [ObservableProperty] private bool _pickerOpen;
    [ObservableProperty] private Color _customColor;
    [ObservableProperty] private bool _isCustomColor;
    [ObservableProperty] private string? _pictureError;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(PicturePreview))]
    private ImageSource? _picture;

    public IReadOnlyList<Choice> SecondsChoices { get; } = new[] { 5, 10, 15, 30, 60 }.Select(s => new Choice($"{s} s", s)).ToList();
    public IReadOnlyList<Choice> Layouts { get; } = Enum.GetValues<OverlayLayout>().Select(l => new Choice(l.ToString(), l)).ToList();
    public IReadOnlyList<Choice> MouseProximityChoices { get; } = Enum.GetValues<OverlayMouseProximity>().Select(m => new Choice(m.ToString(), m)).ToList();
    public IReadOnlyList<Swatch> Swatches { get; }
    /// <summary>The timed rows the overlay can show, each with when it shows. Fixed while Settings is open, as timers can't
    /// change under it.</summary>
    public IReadOnlyList<OverlayTimedRow> Timers { get; }
    public bool HasPicture => Picture is not null;
    public ArtPicture? PicturePreview =>
        Picture is null ? null : new ArtPicture(Picture, alignment: ArtLibrary.Anchor(Current.BackgroundImageAlignment));
    public IReadOnlyList<Choice> PicturePositions { get; } =
        Enum.GetValues<PictureAlignment>().Select(a => new Choice(a.ToString(), a)).ToList();
    public Choice PicturePosition
    {
        get => PicturePositions.First(c => (PictureAlignment)c.Value! == Current.BackgroundImageAlignment);
        set => Modify(o => o with { BackgroundImageAlignment = (PictureAlignment)value.Value! });
    }
    public HotkeyService Hotkeys => _services.Overlay.Hotkeys;
    /// <summary>The combos the other hotkeys hold, which each hotkey field may not repeat.</summary>
    public HotkeyTarget AlwaysShowTarget => new(HotkeyAction.AlwaysShow);
    public HotkeyTarget ShowTarget => new(HotkeyAction.Show);
    public HotkeyTarget MoveTarget => new(HotkeyAction.MoveOverlay);
    public IReadOnlyList<Hotkey> TakenForAlwaysShow => HotkeyCatalog.OtherKeys(_services.Timers.Current, Current, AlwaysShowTarget);
    public IReadOnlyList<Hotkey> TakenForShow => HotkeyCatalog.OtherKeys(_services.Timers.Current, Current, ShowTarget);
    public IReadOnlyList<Hotkey> TakenForMove => HotkeyCatalog.OtherKeys(_services.Timers.Current, Current, MoveTarget);
    /// <summary>The boss region whose server time the overlay shows.</summary>
    public string ServerRegion => _services.Region.Label;

    /// <param name="showRegion">Shows where the boss region is set, which gives the overlay's server time.</param>
    public OverlayOptionsViewModel(AppServices services, Action showRegion)
    {
        _services = services;
        _showRegion = showRegion;
        Swatches = SwatchColors.Select(hex => new Swatch(hex, PickSwatch)).ToList();
        var o = Current;
        Timers =
        [
            Section("Next boss", o.ShowNext, o.NextLead, (s, on, lead) => s with { ShowNext = on, NextLead = lead }),
            Section("Farm", o.ShowFarm, o.FarmLead, (s, on, lead) => s with { ShowFarm = on, FarmLead = lead }),
            Section("Horse registrations", o.ShowHorseRegistrations, o.HorseLead,
                (s, on, lead) => s with { ShowHorseRegistrations = on, HorseLead = lead }),
            Section("Custom timers", o.ShowCustomTimers, o.CustomLead,
                (s, on, lead) => s with { ShowCustomTimers = on, CustomLead = lead }, "Countdowns and events; stopwatches always show"),
            .. services.Timers.Current.Timers.Where(Listable).Select(t =>
            {
                var saved = o.Timers.FirstOrDefault(w => w.TimerId == t.Id);
                return new OverlayTimedRow(t.Name, saved is not null, saved?.Always ?? false, saved?.Minutes ?? 0,
                    (on, always, minutes) => SetRow(t.Id, on ? new OverlayTimerWindow(t.Id, minutes, always) : null));
            }),
        ];
        _colorSave.Tick += (_, _) => SaveCustomColor();
        _lastSettings = o;
        if (RgbColor.TryParseHex(o.BackgroundColor, out var rgb)) _customColor = Color.FromRgb(rgb.R, rgb.G, rgb.B);
        _picture = o.BackgroundImage is { } file ? services.Art.UserPicture(file) : null;
        MarkColor(_picture is null ? o.BackgroundColor : null);
        services.Settings.Changed += OnSettingsChanged;
        services.Timers.Changed += OnTimersChanged;
    }

    OverlaySettings Current => _services.Settings.Current.Overlay;

    /// <summary>The overlay shows as a draggable preview while its options are in view.</summary>
    public bool Previewing { get; private set; }

    public void ShowPreview(bool show)
    {
        if (_closed || show == Previewing) return;
        Previewing = show;
        if (show) _services.Overlay.BeginPreview();
        else _services.Overlay.EndPreview();
    }

    public bool Enabled { get => Current.Enabled; set => Modify(o => o with { Enabled = value }); }
    public bool AlwaysShow { get => Current.AlwaysShow; set => Modify(o => o with { AlwaysShow = value }); }
    public Hotkey? AlwaysShowHotkey { get => Current.AlwaysShowHotkey; set => Modify(o => o with { AlwaysShowHotkey = value }); }
    public bool ShowOnHotkey { get => Current.ShowOnHotkey; set => Modify(o => o with { ShowOnHotkey = value }); }
    public Hotkey? ShowHotkey { get => Current.ShowHotkey; set => Modify(o => o with { ShowHotkey = value }); }
    public Hotkey? MoveHotkey { get => Current.MoveHotkey; set => Modify(o => o with { MoveHotkey = value }); }
    public Choice ShowSeconds
    {
        get => SecondsChoices.FirstOrDefault(c => (int)c.Value! == Current.ShowSeconds) ?? SecondsChoices[1];
        set => Modify(o => o with { ShowSeconds = (int)value.Value! });
    }
    public Choice Layout
    {
        get => Layouts.First(c => (OverlayLayout)c.Value! == Current.Layout);
        set => Modify(o => o with { Layout = (OverlayLayout)value.Value! });
    }
    public Choice MouseProximity
    {
        get => MouseProximityChoices.FirstOrDefault(c => (OverlayMouseProximity)c.Value! == Current.MouseProximity) ?? MouseProximityChoices[0];
        set => Modify(o => o with { MouseProximity = (OverlayMouseProximity)value.Value! });
    }
    public double Scale { get => Current.Scale; set => Modify(o => o with { Scale = Math.Round(value, 2) }); }
    public bool Outline { get => Current.ShowOutline; set => Modify(o => o with { ShowOutline = value }); }
    public bool BossIcons { get => Current.BossIcons; set => Modify(o => o with { BossIcons = value }); }
    public bool ShowClock { get => Current.ShowClock; set => Modify(o => o with { ShowClock = value }); }
    public bool ShowServerTime { get => Current.ShowServerTime; set => Modify(o => o with { ShowServerTime = value }); }
    public bool ShowGameTime { get => Current.ShowGameTime; set => Modify(o => o with { ShowGameTime = value }); }
    public bool ShowPrevious { get => Current.ShowPrevious; set => Modify(o => o with { ShowPrevious = value }); }
    public bool ShowFishing { get => Current.ShowFishing; set => Modify(o => o with { ShowFishing = value }); }
    public bool ShowNight { get => Current.ShowNight; set => Modify(o => o with { ShowNight = value }); }
    public double BackgroundOpacity
    {
        get => Current.BackgroundOpacity;
        set => Modify(o => o with { BackgroundOpacity = Math.Round(value, 2) });
    }
    public double TextOpacity { get => Current.TextOpacity; set => Modify(o => o with { TextOpacity = Math.Round(value, 2) }); }

    [RelayCommand]
    void OpenRegionSettings() => _showRegion();

    /// <summary>Settings also change from outside the panel: Always show by its hotkey.</summary>
    void OnSettingsChanged()
    {
        if (_closed) return;
        if (!System.Windows.Application.Current.Dispatcher.CheckAccess())
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(OnSettingsChanged);
            return;
        }
        var previous = _lastSettings;
        var next = _lastSettings = Current;
        foreach (var (property, value) in Watched)
            if (!Equals(value(previous), value(next))) OnPropertyChanged(property);
        OnTimersChanged();
    }

    /// <summary>The panel properties backed by a single overlay setting, by the setting they read.</summary>
    static readonly (string Property, Func<OverlaySettings, object?> Value)[] Watched =
    [
        (nameof(Enabled), o => o.Enabled),
        (nameof(AlwaysShow), o => o.AlwaysShow),
        (nameof(ShowOnHotkey), o => o.ShowOnHotkey),
        (nameof(AlwaysShowHotkey), o => o.AlwaysShowHotkey),
        (nameof(ShowHotkey), o => o.ShowHotkey),
        (nameof(MoveHotkey), o => o.MoveHotkey),
        (nameof(ShowSeconds), o => o.ShowSeconds),
        (nameof(Layout), o => o.Layout),
        (nameof(MouseProximity), o => o.MouseProximity),
        (nameof(PicturePosition), o => o.BackgroundImageAlignment),
        (nameof(PicturePreview), o => o.BackgroundImageAlignment),
        (nameof(Scale), o => o.Scale),
        (nameof(Outline), o => o.ShowOutline),
        (nameof(BossIcons), o => o.BossIcons),
        (nameof(ShowClock), o => o.ShowClock),
        (nameof(ShowServerTime), o => o.ShowServerTime),
        (nameof(ShowGameTime), o => o.ShowGameTime),
        (nameof(ShowPrevious), o => o.ShowPrevious),
        (nameof(ShowFishing), o => o.ShowFishing),
        (nameof(ShowNight), o => o.ShowNight),
        (nameof(BackgroundOpacity), o => o.BackgroundOpacity),
        (nameof(TextOpacity), o => o.TextOpacity),
    ];

    void OnTimersChanged()
    {
        if (_closed) return;
        if (!System.Windows.Application.Current.Dispatcher.CheckAccess())
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(OnTimersChanged);
            return;
        }
        OnPropertyChanged(nameof(TakenForAlwaysShow));
        OnPropertyChanged(nameof(TakenForShow));
        OnPropertyChanged(nameof(TakenForMove));
    }

    /// <summary>Scheduled and one-time timers of the player's own and the presets; boss timetable entries, Farm, horse
    /// registrations and custom countdowns have a row of their own above.</summary>
    static bool Listable(TimerDef t) =>
        !t.IsBuiltIn && (t.Kind == TimerKind.Scheduled || t is { Kind: TimerKind.OneTime, OneTime.Finished: false });

    OverlayTimedRow Section(string name, bool on, OverlayLead lead, Func<OverlaySettings, bool, OverlayLead, OverlaySettings> apply,
        string? tip = null) =>
        new(name, on, lead.Always, lead.Minutes,
            (isOn, always, minutes) => Modify(o => apply(o, isOn, new OverlayLead(always, minutes))), tip);

    void SetRow(Guid id, OverlayTimerWindow? window) => Modify(o =>
    {
        var others = o.Timers.Where(w => w.TimerId != id);
        return o with { Timers = (window is null ? others : others.Append(window)).ToList() };
    });

    void Modify(Func<OverlaySettings, OverlaySettings> change) =>
        _services.Settings.Update(s => change(s.Overlay) is var next && next != s.Overlay ? s with { Overlay = next } : s);

    partial void OnCustomColorChanged(Color value)
    {
        if (_syncing) return;
        MarkColor(null);
        IsCustomColor = true;
        _colorSave.Stop();
        _colorSave.Start();
    }

    void SaveCustomColor()
    {
        _colorSave.Stop();
        SetColor(new RgbColor(CustomColor.R, CustomColor.G, CustomColor.B).ToHex());
    }

    [RelayCommand]
    void OpenCustomColor() => PickerOpen = true;

    void PickSwatch(Swatch swatch)
    {
        PickerOpen = false;
        MarkColor(swatch.Hex);
        _syncing = true;
        CustomColor = swatch.Color;
        _syncing = false;
        SetColor(swatch.Hex);
    }

    /// <summary>A colour replaces the picture.</summary>
    void SetColor(string hex)
    {
        Modify(o => o with { BackgroundColor = hex });
        ReplacePicture(null);
    }

    /// <summary>Rings the swatch for <paramref name="hex"/>, or Custom… for a colour no swatch has; null rings none.</summary>
    void MarkColor(string? hex)
    {
        foreach (var s in Swatches) s.IsSelected = hex is not null && string.Equals(s.Hex, hex, StringComparison.OrdinalIgnoreCase);
        IsCustomColor = hex is not null && !Swatches.Any(s => s.IsSelected);
    }

    [RelayCommand]
    void ChoosePicture()
    {
        var (file, error) = _services.Files.ChoosePicture();
        PictureError = error;
        if (file is null) return;
        PickerOpen = false;
        MarkColor(null);
        ReplacePicture(file);
    }

    [RelayCommand]
    void RemovePicture()
    {
        PictureError = null;
        ReplacePicture(null);
        MarkColor(_services.Settings.Current.Overlay.BackgroundColor);
    }

    void ReplacePicture(string? file)
    {
        var old = _services.Settings.Current.Overlay.BackgroundImage;
        if (file == old) return;
        // A new picture starts centred.
        Modify(o => o with { BackgroundImage = file, BackgroundImageAlignment = PictureAlignment.Center });
        _services.Undo.ReleasePicture(old);
        Picture = file is null ? null : _services.Art.UserPicture(file);
    }

    public void OnClosed()
    {
        if (_colorSave.IsEnabled) SaveCustomColor();
        ShowPreview(false);
        _closed = true;
        _services.Settings.Changed -= OnSettingsChanged;
        _services.Timers.Changed -= OnTimersChanged;
    }
}

/// <summary>A row of the Overlay options' Timers block: whether the overlay shows it, and whether always or only from a
/// time before its own time, typed as a number and a unit.</summary>
public sealed partial class OverlayTimedRow : ObservableObject
{
    const int DefaultMinutes = 60;
    /// <summary>The longest lead a saved overlay accepts: a week.</summary>
    const int MaxMinutes = 10080;

    readonly Action<bool, bool, int> _apply;
    int _minutes;

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private bool _always;
    [ObservableProperty] private string _amount;
    [ObservableProperty] private Choice _unit;
    [ObservableProperty] private bool _amountInvalid;

    public OverlayTimedRow(string name, bool isOn, bool always, int minutes, Action<bool, bool, int> apply, string? tip = null)
    {
        _apply = apply;
        Name = name;
        Tip = tip;
        _minutes = minutes > 0 ? minutes : DefaultMinutes;
        _isOn = isOn;
        _always = always;
        var hours = _minutes % 60 == 0;
        _amount = (hours ? _minutes / 60 : _minutes).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _unit = Units[hours ? 1 : 0];
    }

    public string Name { get; }
    public string? Tip { get; }
    public IReadOnlyList<Choice> Units { get; } = [new("min", 1), new("h", 60)];

    partial void OnIsOnChanged(bool value) => Save();

    partial void OnAlwaysChanged(bool value) => Save();

    partial void OnAmountChanged(string value) => ReadLead();

    partial void OnUnitChanged(Choice value) => ReadLead();

    /// <summary>A lead that doesn't read keeps the last good one saved.</summary>
    void ReadLead()
    {
        var valid = int.TryParse(Amount, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount)
            && amount >= 1 && amount * (int)Unit.Value! is var minutes && minutes <= MaxMinutes;
        AmountInvalid = !valid;
        if (!valid) return;
        _minutes = amount * (int)Unit.Value!;
        Save();
    }

    void Save() => _apply(IsOn, Always, _minutes);
}

/// <summary>A background colour in the Overlay options; the chosen one is ringed.</summary>
public sealed partial class Swatch : ObservableObject
{
    readonly Action<Swatch> _pick;

    [ObservableProperty] private bool _isSelected;

    public Swatch(string hex, Action<Swatch> pick)
    {
        _pick = pick;
        Hex = hex;
        RgbColor.TryParseHex(hex, out var c);
        Color = Color.FromRgb(c.R, c.G, c.B);
        Brush = new SolidColorBrush(Color);
        Brush.Freeze();
    }

    public string Hex { get; }
    public Color Color { get; }
    public SolidColorBrush Brush { get; }

    [RelayCommand]
    void Pick() => _pick(this);
}
