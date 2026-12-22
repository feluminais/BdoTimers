using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using BdoTimers.App.Views;
using BdoTimers.App.Views.Panels;
using BdoTimers.App.Art;
using BdoTimers.App.ViewModels;
using BdoTimers.App.ViewModels.Panels;
using BdoTimers.Core.Model;
using BdoTimers.Core.Scheduling;
using BdoTimers.Core.Seed;

namespace BdoTimers.App.Tests;

public sealed class RepeatTimerTests
{
    [Fact]
    public void Calendar_uses_the_label_for_the_selected_occurrence()
    {
        var timer = Presets.Create().Single(t => t.Preset == Presets.WarOfTheRoses);
        var item = new CalendarItem(CalendarKind.Weekly, new(2026, 10, 4, 15, 0, 0, TimeSpan.Zero), timer, CellState.Upcoming);
        Assert.Equal("War of the Roses · Battle", new CalendarRowViewModel(item, _ => { }, (_, _) => { }).Name);
    }

    [Fact]
    public void Panel_saves_repeat_explicitly_validates_all_fields_and_reload_restores_region_defaults() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Roses." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var timer = services.Timers.Current.Timers.Single(t => t.Preset == Presets.WarOfTheRoses);
            services.Timers.Modify(timer.Id, t => t with { Alerts = t.Alerts with { Tts = t.Alerts.Tts with { Enabled = false } } });
            timer = services.Timers.Current.Timers.Single(t => t.Id == timer.Id);
            var panel = new CustomPanelViewModel(services, new PanelHost(), timer);
            var view = new CustomPanel { DataContext = panel };
            var window = new Window { Content = view, Width = 460, Height = 900, Left = -10000, Top = -10000, ShowInTaskbar = false };
            // The window stands in for the main window, which is what Save is routed to.
            window.CommandBindings.Add(new CommandBinding(PanelCommands.Finish, (_, _) => { }));
            try
            {
                window.Show();
                WpfTest.Drain();
                var repeat = PanelFocusScope.Descendants(view).OfType<TextBox>()
                    .Single(b => new TextBoxAutomationPeer(b).GetName() == "Repeat every weeks");
                repeat.Text = "3";
                repeat.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Assert.Equal("3", panel.EveryWeeksText);
                Assert.True(panel.Slots!.HasLabels);
                panel.EveryWeeksText = "3";
                panel.WeekAnchorText = "2026-10-04";
                Assert.Equal(2, services.Timers.Current.Timers.Single(t => t.Id == timer.Id).Scheduled!.EveryWeeks);
                panel.Save();
                var saved = services.Timers.Current.Timers.Single(t => t.Id == timer.Id).Scheduled!;
                Assert.Equal(3, saved.EveryWeeks);
                Assert.Equal(new DateOnly(2026, 10, 4), saved.WeekAnchor);
                panel.EveryWeeksText = "53";
                Assert.False(panel.ScheduleValid);
                panel.StartDateText = "2026-10-01";
                Assert.False(panel.ScheduleValid);
                panel.EveryWeeksText = "3";
                panel.WeekAnchorText = "bad";
                Assert.False(panel.ScheduleValid);
                panel.EveryWeeksText = "4";
                Assert.False(panel.ScheduleValid);
                panel.WeekAnchorText = "2026-10-04";
                panel.EndDateText = "2026-09-01";
                Assert.False(panel.ScheduleValid);
                panel.WeekAnchorText = "2026-10-18";
                Assert.False(panel.ScheduleValid);
                panel.ResetTimes.AskCommand.Execute(null);
                panel.ResetTimes.CancelCommand.Execute(null);
                Assert.Equal(3, services.Timers.Current.Timers.Single(t => t.Id == timer.Id).Scheduled!.EveryWeeks);
                services.Timetable.SelectRegion(BossRegions.NorthAmerica);
                Assert.Contains("NA", panel.ResetTimesLabel);
                panel.ResetTimes.AskCommand.Execute(null);
                panel.ResetTimes.ConfirmCommand.Execute(null);
                Assert.True(panel.ScheduleValid);
                Assert.Equal("2", panel.EveryWeeksText);
                Assert.Equal("2026-09-20", panel.WeekAnchorText);
                Assert.Equal("", panel.StartDateText);
                Assert.Equal("", panel.EndDateText);
                Assert.Equal(new[] { "13:05", "15:00" }, panel.Slots.Rows.Select(r => r.TimeText));
                Assert.Equal("Battle", panel.Slots.Rows[1].LabelText);
                WpfTest.Drain();
                Assert.Equal("2", repeat.Text);
                Assert.Contains(PanelFocusScope.Descendants(view).OfType<TextBox>(), b => b.Text == "13:05");
                Assert.Contains(PanelFocusScope.Descendants(view).OfType<TextBox>(), b => b.Text == "Battle" && b.IsVisible);
                if (Environment.GetEnvironmentVariable("BDOTIMERS_TEST_CAPTURE") is { Length: > 0 } capture)
                {
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight,
                        96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var stream = File.Create(capture);
                    encoder.Save(stream);
                }
                var finish = PanelFocusScope.Descendants(view).OfType<Button>().Single(b => Equals(b.Content, "Save") && b.DataContext == panel);
                Assert.True(finish.IsEnabled);
                panel.Slots.Rows[1].TimeText = "bad";
                WpfTest.Drain();
                Assert.False(finish.IsEnabled);
                panel.Slots.Rows[1].TimeText = "16:00";
                WpfTest.Drain();
                Assert.True(finish.IsEnabled);
                panel.Save();
                Assert.Equal(new TimeOnly(16, 0), services.Timers.Current.Timers.Single(t => t.Id == timer.Id).Scheduled!.Slots[1].Time);
            }
            finally { window.Close(); panel.OnClosed(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void Removing_an_event_boss_discards_pending_edits_and_undo_restores_saved_name() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.BossEdits." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var boss = BdoTimers.Core.Seed.BossEdits.Create(services.Timers.Current);
            services.Timers.Upsert(boss);
            var name = new TextBox();
            var panel = new BossPanelViewModel(services, new PanelHost(() => PanelEdits.Complete(name)), boss);
            name.SetBinding(TextBox.TextProperty, new System.Windows.Data.Binding(nameof(panel.Name))
            {
                Source = panel, Mode = System.Windows.Data.BindingMode.TwoWay,
                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged, Delay = 300,
            });
            name.Text = "Event boss";
            Assert.Equal(boss.Name, panel.Name);
            panel.Remove.AskCommand.Execute(null);
            panel.Remove.ConfirmCommand.Execute(null);
            services.Undo.UndoCommand.Execute(null);
            Assert.Equal(boss.Name, services.Timers.Current.Timers.Single(t => t.Id == boss.Id).Name);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void Boss_grid_refreshes_when_an_event_boss_date_limit_changes() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.BossDates." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var boss = BdoTimers.Core.Seed.BossEdits.Create(services.Timers.Current);
            services.Timers.Upsert(boss);
            services.Timers.Modify(boss.Id, t => t with
            {
                Scheduled = new ScheduledSpec { TimeZoneId = "UTC", Slots = [new(DayOfWeek.Thursday, new(20, 0))] },
            });
            var now = new DateTimeOffset(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);
            var board = new BossesViewModel(services, new PanelHost());
            board.Refresh(now);
            Assert.Contains(board.Rows.SelectMany(r => r.Cells).SelectMany(c => c.Entries), e => e.Name == boss.Name);
            services.Timers.Modify(boss.Id, t => t with { Scheduled = t.Scheduled! with { EndDate = new DateOnly(2026, 10, 7) } });
            board.Refresh(now);
            Assert.DoesNotContain(board.Rows.SelectMany(r => r.Cells).SelectMany(c => c.Entries), e => e.Name == boss.Name);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void The_week_grid_draws_its_now_rule_above_the_next_row_and_below_the_last_when_none_is_left() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Rule." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var board = new BossesViewModel(services, new PanelHost());
            var day = new DateTimeOffset(new DateTime(2026, 10, 7), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 10, 7)));

            // A spawn at midnight itself has passed, and which zone the rows are in decides whether there is one.
            board.Refresh(day);
            var today = board.Rows.Select(row => row.Cells.Single(cell => cell.IsToday)).ToList();
            Assert.True(today[board.Rows.ToList().FindIndex(row => row.Time != "00:00")].NowAbove);
            Assert.Equal(1, today.Count(cell => cell.NowAbove) + today.Count(cell => cell.NowBelow));

            board.Refresh(day.AddHours(23).AddMinutes(59));
            Assert.True(today[^1].NowBelow);
            Assert.DoesNotContain(today, cell => cell.NowAbove);

            board.Refresh(day.AddHours(12));
            var above = today.FindIndex(cell => cell.NowAbove);
            Assert.True(above > 0 && string.CompareOrdinal(board.Rows[above].Time, "12:00") > 0
                && string.CompareOrdinal(board.Rows[above - 1].Time, "12:00") <= 0);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void Timer_tile_identifies_the_next_label_and_empty_schedule() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Roses." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var timer = services.Timers.Current.Timers.Single(t => t.Preset == Presets.WarOfTheRoses);
            var tile = new TimerTileViewModel(timer, services, new PanelHost(), new(2026, 10, 4, 14, 0, 0, TimeSpan.Zero));
            Assert.StartsWith("Next Battle · ", tile.Detail);
            tile.SetTimer(timer with { Scheduled = timer.Scheduled! with { Slots = [] } }, services.Clock.UtcNow);
            Assert.Equal("No times set", tile.Detail);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void Timer_cards_show_start_at_rest_and_stop_and_skip_next_are_buttons_that_appear_on_hover() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Cards." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var buffsTimer = new TimerDef { Name = "Buffs", Kind = TimerKind.Countdown, Countdown = new() };
            services.Timers.Upsert(buffsTimer);
            var timers = new CustomViewModel(services, new PanelHost());
            var tiles = timers.Items.ToList();
            var buffs = tiles.Single(t => t.Name == "Buffs");
            var weekly = tiles.First(t => t.HasNextOccurrence);
            Assert.Contains(tiles, tile => tile.HasControls);
            var view = new CustomView { DataContext = timers };
            var window = new Window { Content = view, Width = 960, Height = 720, Left = -10000, Top = -10000, ShowInTaskbar = false };
            try
            {
                window.Show();
                WpfTest.Drain();
                Button Find(Func<Button, bool> match) => BdoTimers.App.Controls.VisualTree.FindDescendant<Button>(view, match)!;
                var newTimer = Find(b => b.Command == timers.NewTimerCommand);
                Assert.Equal("New tracker", new ButtonAutomationPeer(newTimer).GetName());
                foreach (var tile in tiles.Where(t => t.HasControls))
                {
                    var start = Find(b => b.Command == tile.StartPauseCommand);
                    Assert.True(start.IsVisible && start.Opacity == 1 && start.IsHitTestVisible, $"{tile.Name}: start is there without hover");
                    Assert.Equal(0, Find(b => b.Command == tile.PickStartCommand).Opacity);
                }
                // A card has no menu: its actions are buttons.
                Assert.All(tiles, tile => Assert.Null(Find(b => b.Command == tile.OpenCommand).ContextMenu));

                // At rest there is nothing to stop; once it runs, Stop is a square button that waits for the pointer.
                var stop = Find(b => b.Command == buffs.ResetCommand);
                Assert.False(buffs.CanStop);
                Assert.False(stop.IsVisible);
                var play = Find(b => b.Command == buffs.StartPauseCommand);
                var icon = Assert.IsType<BdoTimers.App.Controls.PlayPauseIcon>(play.Content);
                Assert.False(icon.ShowsPause);
                var (ring, ink) = (play.BorderBrush, play.Foreground);
                services.Timers.Start(buffsTimer.Id, services.Clock.UtcNow);
                WpfTest.Drain();
                timers.Refresh(services.Clock.UtcNow);
                WpfTest.Drain();
                // Running, the button says Pause and keeps the gold it has at rest.
                Assert.True(icon.ShowsPause);
                Assert.Equal((ring, ink), (play.BorderBrush, play.Foreground));
                Assert.True(buffs.CanStop);
                Assert.True(stop.IsVisible);
                Assert.Equal(0, stop.Opacity);
                Assert.Equal("Stop", stop.ToolTip);
                Assert.Equal(stop.ActualWidth, stop.ActualHeight);
                buffs.ResetCommand.Execute(null);
                WpfTest.Drain();
                timers.Refresh(services.Clock.UtcNow);
                Assert.False(buffs.CanStop);

                // A weekly card has no Start, so its Skip next sits in the middle and says what it will do.
                var skip = Find(b => b.Command == weekly.ToggleSkipNextCommand);
                Assert.True(skip.IsVisible);
                Assert.Equal(0, skip.Opacity);
                Assert.Equal("Skip next", skip.ToolTip);
                var glyph = weekly.SkipGlyph;
                weekly.ToggleSkipNextCommand.Execute(null);
                WpfTest.Drain();
                timers.Refresh(services.Clock.UtcNow);
                WpfTest.Drain();
                Assert.Equal("Unskip next", skip.ToolTip);
                Assert.NotEqual(glyph, weekly.SkipGlyph);

                // The card stays lit while its start is being picked, the pointer being in the picker.
                var card = Find(b => b.Command == buffs.OpenCommand);
                var border = (Border)card.Template.FindName("Card", card);
                var rest = border.BorderBrush;
                buffs.PickStartCommand.Execute(null);
                WpfTest.Drain();
                Assert.NotEqual(rest, border.BorderBrush);
                Assert.Equal(Application.Current.Resources["AccentSoftBrush"], border.BorderBrush);
                buffs.CancelStartCommand.Execute(null);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Theory]
    [InlineData(Presets.WarOfTheRoses, 351, 318)]
    [InlineData(Presets.GuildBosses, 1600, 900)]
    public void Preset_loads_bundled_picture_without_error(string preset, int width, int height) => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Roses." + Guid.NewGuid().ToString("N"));
        try
        {
            BdoTimers.Core.Diagnostics.Log.Init(path, new FixedClock());
            var art = new ArtLibrary(path);
            var picture = art.For(Presets.Create().Single(t => t.Preset == preset));
            var logs = Directory.GetFiles(path, "*.log");
            Assert.True(logs.Length == 0, string.Join(Environment.NewLine, logs.Select(File.ReadAllText)));
            var bitmap = Assert.IsType<System.Windows.Media.Imaging.BitmapImage>(picture.Source);
            Assert.Equal(width, bitmap.PixelWidth);
            Assert.Equal(height, bitmap.PixelHeight);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    sealed class FixedClock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
    sealed class PanelHost(Action? complete = null) : IPanelHost
    {
        public void OpenPanel(object panel) { }
        public void ClosePanel() { }
        public bool IsOpen(object panel) => true;
        public void CompletePanelEdits() => complete?.Invoke();
    }
}
