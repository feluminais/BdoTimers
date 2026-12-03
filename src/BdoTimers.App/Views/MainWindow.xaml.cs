using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using BdoTimers.App.Overlay;
using BdoTimers.App.ViewModels;
using BdoTimers.App.ViewModels.Panels;
using BdoTimers.Core.Diagnostics;
using BdoTimers.Core.Model;
using BdoTimers.Core.Storage;

namespace BdoTimers.App.Views;

public partial class MainWindow : Window
{
    const double BaseMinWidth = 700, BaseMinHeight = 360, BaseCaptionHeight = 44;
    // In unscaled units: the window width from which the paused notice fits, the room the next boss needs, and the width
    // below which the tabs are set closer so the buttons keep their room.
    const double PausedNoticeWidth = 930, ChipRoom = 170, CompactTabsWidth = 740;
    /// <summary>Milliseconds after the alerts menu closes in which a press on the bell still belongs to the press that closed it.</summary>
    const int BellMenuPressGrace = 250;

    static readonly DependencyProperty UiScaleProperty = DependencyProperty.Register(nameof(UiScale), typeof(ScaleTransform),
        typeof(MainWindow), new PropertyMetadata(null, (d, e) => ((MainWindow)d).UiScaleChanged((ScaleTransform?)e.OldValue)));

    readonly MainViewModel _vm;
    readonly AppServices _services;
    readonly PanelFocusScope _panelFocus;
    HwndSource? _source;
    bool _placementPending;
    long _bellMenuClosedAt;
    bool _compactTabs;
    // The placement the user chose, which the screens may hold back: a monitor asleep shrinks the window, and it returns
    // to this when the monitor wakes; a text size change scales this, so a smaller text size restores the earlier window.
    readonly WindowPlacementMemory _placement = new();
    bool _inMoveLoop, _applying;
    DispatcherTimer? _settleCheck;

    public MainWindow(MainViewModel viewModel, AppServices services)
    {
        InitializeComponent();
        DataContext = _vm = viewModel;
        _services = services;
        _panelFocus = new PanelFocusScope(this, MainContent, PanelLayer, _vm.ClosePanel);
        HandlePanelCommand(PanelCommands.Close, _vm.ClosePanelCommand);
        HandlePanelCommand(PanelCommands.Finish, _vm.FinishPanelCommand);
        viewModel.CompletingPanelEdits += () => PanelEdits.Complete(PanelContent);
        // Button commands (including previews) use the current draft, even inside a binding's debounce interval.
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) => CompleteEditsBeforeCommand(e)));
        TrackBellMenuClose();
        SetResourceReference(UiScaleProperty, "UiScaleTransform");
        WindowIcon.Attach(this);
        SourceInitialized += (_, _) =>
        {
            _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _source?.AddHook(WindowMessages);
            RestorePlacement(services.Settings.Current.Window);
        };
        Loaded += (_, _) => QueuePlacementCheck();
        DpiChanged += (_, _) => QueuePlacementCheck();
        PreviewKeyDown += UndoKeyDown;
        viewModel.PropertyChanged += (_, e) => OnViewModelChanged(e.PropertyName);
        viewModel.Today.Hero.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HeroViewModel.HasNext)) UpdateTopBar();
        };
        SizeChanged += (_, _) => { UpdateTopBar(); NoteMoved(); };
        LocationChanged += (_, _) => NoteMoved();
        StateChanged += (_, _) => OnStateChanged();
        IsVisibleChanged += (_, _) => { FollowShown(); if (IsVisible) QueuePlacementCheck(); };
    }

    void CompleteEditsBeforeCommand(RoutedEventArgs e)
    {
        if (_vm.Panel is not null && e.OriginalSource is ButtonBase { Command: not null } button
            && PanelContent.IsAncestorOf(button)) PanelEdits.Complete(PanelContent);
    }

    void TrackBellMenuClose()
    {
        if (BellButton.ContextMenu is not { } bellMenu) return;
        DependencyPropertyDescriptor.FromProperty(ContextMenu.IsOpenProperty, typeof(ContextMenu)).AddValueChanged(bellMenu,
            (_, _) => { if (!bellMenu.IsOpen) _bellMenuClosedAt = Environment.TickCount64; });
    }

    void OnViewModelChanged(string? property)
    {
        if (property == nameof(MainViewModel.Panel)) ShowPanel(_vm.Panel);
        if (property == nameof(MainViewModel.SelectedTab))
        {
            TabOf(_vm.SelectedTab).IsChecked = true;
            UpdateTopBar();
        }
        if (property == nameof(MainViewModel.IsPaused)) UpdateTopBar();
        if (property == nameof(MainViewModel.AskingDiscard) && _vm.AskingDiscard)
            Dispatcher.BeginInvoke(() => PanelFocusScope.Descendants(PanelLayer).OfType<Button>()
                .FirstOrDefault(b => Equals(b.Content, "Keep editing"))?.Focus());
    }

    void OnStateChanged()
    {
        var maximized = WindowState == WindowState.Maximized;
        // A maximized frameless window overhangs the screen by the resize border.
        Frame.Margin = new Thickness(maximized ? 7 : 0);
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        AutomationProperties.SetName(MaximizeButton, maximized ? "Restore" : "Maximize");
        FollowShown();
        if (WindowState == WindowState.Normal) QueuePlacementCheck();
    }

    void HandlePanelCommand(RoutedCommand routed, ICommand command) => CommandBindings.Add(new CommandBinding(routed,
        (_, _) => command.Execute(null), (_, e) => e.CanExecute = command.CanExecute(null)));

    /// <summary>Hidden to the tray or minimized, the window's screens stop ticking and the process runs with EcoQoS.</summary>
    void FollowShown()
    {
        var shown = IsVisible && WindowState != WindowState.Minimized;
        _vm.SetShown(shown);
        EcoQos.Set(!shown);
        if (shown) ResumeWarmUp();
    }

    void PanelLayer_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyPanelBounds();

    /// <summary>
    /// The frame lays out in unscaled units under the UI scale, so its caps are the window's size over the scale. It's read
    /// from the content the layer covers, which has a size while the layer doesn't.
    /// </summary>
    void ApplyPanelBounds()
    {
        var sheet = _vm.PanelPresentation == PanelPresentation.Sheet;
        PanelFrame.MaxWidth = Math.Max(300, (MainContent.ActualWidth - 48) / UiScale);
        PanelFrame.MaxHeight = sheet ? Math.Max(160, (MainContent.ActualHeight - 48) / UiScale) : double.PositiveInfinity;
    }

    void Dim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _vm.ClosePanel();

    /// <summary>The tab is the user's pick; a command that shows another screen picks it by setting the view model.</summary>
    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.SelectedTab = Enum.Parse<MainTab>((string)((RadioButton)sender).Tag);
        UpdateTopBar();
        EaseIn(ScreenOf(_vm.SelectedTab));
    }

    FrameworkElement ScreenOf(MainTab tab) => tab switch
    {
        MainTab.Today => TodayScreen,
        MainTab.Schedule => ScheduleScreen,
        MainTab.Timers => CustomScreen,
        _ => TodoScreen,
    };

    RadioButton TabOf(MainTab tab) => tab switch
    {
        MainTab.Today => TodayTab,
        MainTab.Schedule => ScheduleTab,
        MainTab.Timers => CustomTab,
        _ => TodoTab,
    };

    /// <summary>
    /// The paused notice shows when the window is wide enough for it beside the tabs and the buttons. The next boss shows on
    /// every screen but Today, in the room that is left. The tabs sit closer in a narrow window, so the buttons stay in it.
    /// </summary>
    void UpdateTopBar()
    {
        if (_vm is null) return;
        var compact = ActualWidth / UiScale < CompactTabsWidth;
        if (compact != _compactTabs)
        {
            _compactTabs = compact;
            Resources["TabPadding"] = compact ? new Thickness(7, 0, 7, 0) : new Thickness(13, 0, 13, 0);
        }
        PausedBlock.Visibility = Shown(_vm.IsPaused && ActualWidth / UiScale >= PausedNoticeWidth);
        NextChip.Visibility = Shown(_vm.SelectedTab != MainTab.Today && _vm.Today.Hero.HasNext && ChipHost.ActualWidth >= ChipRoom);
    }

    static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    void ChipHost_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTopBar();

    /// <summary>The alerts menu opens under the bell on a click, not only on a right click.</summary>
    void Bell_Click(object sender, RoutedEventArgs e)
    {
        if (BellButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = BellButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>
    /// A press on the bell while its menu is open closes the menu and does no more. A press outside a menu closes it, and the
    /// bell can see that same press before or after, so a press just after the menu closed is that one: it would otherwise click
    /// the bell and open the menu again. The menu's Closed event comes later still, so it is the change of IsOpen that is timed.
    /// </summary>
    void Bell_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (BellButton.ContextMenu is not { } menu) return;
        if (!menu.IsOpen && Environment.TickCount64 - _bellMenuClosedAt >= BellMenuPressGrace) return;
        menu.IsOpen = false;
        e.Handled = true;
    }

    void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    void ToggleMaximize()
    {
        if (_vm.Panel is not null) return;
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void UndoKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm.Panel is not null || e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control) return;
        // Text controls retain their native undo stack, including editable combo boxes.
        if (e.OriginalSource is TextBoxBase || Keyboard.FocusedElement is TextBoxBase) return;
        if (!_vm.Undo.UndoCommand.CanExecute(null)) return;
        _vm.Undo.UndoCommand.Execute(null);
        e.Handled = true;
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Tray_Click(object sender, RoutedEventArgs e) => HideToTray();

    /// <summary>
    /// Hides the window and leaves the app running in the tray, whatever the Close to tray setting says; like closing, it
    /// first asks about unsaved changes in an open panel, and goes on once they are discarded.
    /// </summary>
    void HideToTray()
    {
        if (!_vm.RequestLeave(HideToTray, runImmediately: false)) return;
        SavePlacement();
        _vm.ClosePanel();
        Hide();
    }

    /// <summary>Text size and Windows' text scaling, which every screen and panel is drawn at.</summary>
    double UiScale => GetValue(UiScaleProperty) is ScaleTransform { ScaleX: > 0 and var scale } ? scale : 1;

    /// <summary>The window grows and shrinks with the text, so each screen keeps its layout.</summary>
    void UiScaleChanged(ScaleTransform? previous)
    {
        ApplyPanelBounds();
        WindowChrome.GetWindowChrome(this).CaptionHeight = BaseCaptionHeight * UiScale;
        if (_source is null || previous is not { ScaleX: > 0 } || WindowState != WindowState.Normal)
        {
            QueuePlacementCheck();
            return;
        }
        var ratio = UiScale / previous.ScaleX;
        var chosen = _placement.Chosen ?? NormalBounds();
        var target = WindowGeometry.Resize(chosen, chosen.Width * ratio, chosen.Height * ratio);
        _placement.Choose(target, VirtualScreen.WorkAreas(this));
        ApplyPlacement(target);
    }

    WindowRect NormalBounds() => new(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);

    /// <summary>A move or resize other than a drag, such as a keyboard snap; drags are taken when they end.</summary>
    void NoteMoved()
    {
        if (_source is null || _inMoveLoop || _applying || WindowState != WindowState.Normal || !IsVisible) return;
        var current = NormalBounds();
        if (!current.IsValid) return;
        _placement.Moved(current, VirtualScreen.WorkAreas(this), Environment.TickCount64);
    }

    void RestorePlacement(WindowPlacement? placement)
    {
        if (placement is { } saved)
        {
            var requested = new WindowRect(saved.Left, saved.Top, saved.Width, saved.Height);
            if (requested.IsValid)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                _placement.Choose(requested, VirtualScreen.WorkAreas(this));
                ApplyPlacement(requested);
                return;
            }
        }
        Width *= UiScale;
        Height *= UiScale;
        QueuePlacementCheck();
    }

    void QueuePlacementCheck()
    {
        if (_placementPending) return;
        _placementPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _placementPending = false;
            if (_source is null || WindowState == WindowState.Minimized) return;
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (bounds.IsEmpty || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top)) return;
            var current = new WindowRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            ApplyPlacement(_placement.Request(current, VirtualScreen.WorkAreas(this), Environment.TickCount64));
        });
    }

    /// <summary>
    /// After a change of screens, checks again once Windows has rearranged its windows, which can come after the change
    /// is reported and would leave the window where Windows put it.
    /// </summary>
    void QueueSettleCheck()
    {
        _settleCheck ??= new DispatcherTimer(TimeSpan.FromMilliseconds(WindowPlacementMemory.SettleMilliseconds),
            DispatcherPriority.Background, (_, _) => { _settleCheck!.Stop(); QueuePlacementCheck(); }, Dispatcher);
        _settleCheck.Stop();
        _settleCheck.Start();
    }

    void ApplyPlacement(WindowRect requested)
    {
        var areas = VirtualScreen.WorkAreas(this);
        var work = WindowGeometry.WorkAreaFor(requested, areas);
        MinWidth = Math.Min(BaseMinWidth * UiScale, work.Width);
        MinHeight = Math.Min(BaseMinHeight * UiScale, work.Height);
        var clamped = WindowGeometry.Clamp(requested with
        {
            Width = Math.Max(requested.Width, MinWidth), Height = Math.Max(requested.Height, MinHeight)
        }, areas);
        if (WindowState != WindowState.Normal) return;
        _placement.Applied(clamped);
        // Each setter moves the window on its own, through placements between the old one and this.
        _applying = true;
        try
        {
            Left = clamped.Left;
            Top = clamped.Top;
            Width = clamped.Width;
            Height = clamped.Height;
        }
        finally
        {
            _applying = false;
        }
    }

    IntPtr WindowMessages(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmDisplayChange = 0x007E, WmSettingChange = 0x001A, WmNcHitTest = 0x0084;
        const int WmEnterSizeMove = 0x0231, WmExitSizeMove = 0x0232;
        const int HtMaxButton = 9;
        if (message is WmDisplayChange or WmSettingChange)
        {
            QueuePlacementCheck();
            QueueSettleCheck();
        }
        if (message == WmEnterSizeMove) _inMoveLoop = true;
        if (message == WmExitSizeMove)
        {
            _inMoveLoop = false;
            // After the last layout pass, so the size is the one the drag ended at.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (WindowState == WindowState.Normal && NormalBounds() is { IsValid: true } dragged)
                    _placement.Choose(dragged, VirtualScreen.WorkAreas(this));
            });
        }
        if (message == WmNcHitTest && MainContent.IsEnabled)
        {
            var packed = lParam.ToInt64();
            var point = new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff));
            if (ResizeHit(point) is { } resize)
            {
                handled = true;
                return new IntPtr(resize);
            }
            if (MaximizeButton.IsVisible && CaptionMaximize.Bounds(MaximizeButton).Contains(point))
            {
                handled = true;
                return new IntPtr(HtMaxButton);
            }
        }
        if (CaptionMaximize.Handle(MaximizeButton, message, wParam, lParam, ToggleMaximize))
        {
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// The resize hit for a screen point, ahead of WindowChrome: its corners are only as big as the border, and the caption
    /// buttons in the top-right corner would take them over. Null away from the edges and while the window can't be resized.
    /// </summary>
    int? ResizeHit(Point screen)
    {
        const double Edge = 8, Top = 5, Corner = 24;
        if (WindowState != WindowState.Normal || ResizeMode is not (ResizeMode.CanResize or ResizeMode.CanResizeWithGrip))
            return null;
        // All in device pixels, as the hit-test point comes.
        if (_source is null || !NativeMethods.GetWindowRect(_source.Handle, out var bounds)) return null;
        var scale = NativeMethods.GetDpiForWindow(_source.Handle) / 96.0;
        if (scale <= 0) scale = 1;
        var edge = WindowGeometry.ResizeEdgeAt(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top,
            screen.X - bounds.Left, screen.Y - bounds.Top, Edge * scale, Top * scale, Corner * scale);
        return edge switch
        {
            ResizeEdge.Left => 10, ResizeEdge.Right => 11, ResizeEdge.Top => 12, ResizeEdge.TopLeft => 13,
            ResizeEdge.TopRight => 14, ResizeEdge.Bottom => 15, ResizeEdge.BottomLeft => 16, ResizeEdge.BottomRight => 17,
            _ => null,
        };
    }

    void SavePlacement()
    {
        // The chosen placement, so a window the screens hold back opens next time at the size it was given.
        var bounds = _placement.Chosen is { IsValid: true } chosen ? new Rect(chosen.Left, chosen.Top, chosen.Width, chosen.Height)
            : WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (bounds.IsEmpty) return;
        try
        {
            _services.Settings.Update(s => s with { Window = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height) });
        }
        catch (StateSaveException ex)
        {
            Log.Error("Couldn't save window placement", ex);
            _services.Health.Failed("Saving", ex);
        }
    }

    /// <summary>Hiding to the tray is opt-in; explicit Quit always closes the window.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_services.IsQuitting && !_vm.RequestLeave(Close, runImmediately: false))
        {
            e.Cancel = true;
            base.OnClosing(e);
            return;
        }
        SavePlacement();
        _vm.ClosePanel();
        if (!_services.IsQuitting && _services.Settings.Current.CloseToTray)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _source?.RemoveHook(WindowMessages);
        _source = null;
        base.OnClosed(e);
        if (!_services.IsQuitting) _services.Quit();
    }
}
