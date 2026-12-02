using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BdoTimers.App.Controls;
using BdoTimers.App.ViewModels;
using BdoTimers.App.ViewModels.Panels;
using BdoTimers.App.Views;
using BdoTimers.App.Views.Panels;
using BdoTimers.Core.Model;
using BdoTimers.Core.Seed;

namespace BdoTimers.App.Tests;

public class TodayViewTests
{
    sealed class Host : IPanelHost
    {
        public object? Opened;
        public void OpenPanel(object panel) => Opened = panel;
        public void ClosePanel() { }
        public bool IsOpen(object panel) => true;
    }

    [Fact]
    public void Today_shows_the_next_spawn_with_names_that_open_and_one_column_when_narrow() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Today." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var host = new Host();
            var todo = new TodoViewModel(services, host);
            var today = new TodayViewModel(services, host, new CustomViewModel(services, host), todo, () => { }, () => { }, () => { });
            var view = new TodayView { DataContext = today };
            var window = new Window
            {
                Content = new Border { Padding = new Thickness(22, 18, 22, 20), Child = view }, Width = 960, Height = 720,
                Left = -10000, Top = -10000, ShowInTaskbar = false, FontSize = 13,
            };
            window.SetResourceReference(Control.BackgroundProperty, "BgBrush");
            window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            try
            {
                window.Show();
                WpfTest.Drain();
                var hero = (FrameworkElement)view.FindName("Hero");
                var buttons = PanelFocusScope.Descendants(hero).OfType<Button>().Where(b => b.DataContext is BossLink).ToList();
                Assert.Equal(today.Hero.Next.Above.Count + today.Hero.Next.Below.Count, buttons.Count);
                Assert.Contains(PanelFocusScope.Descendants(hero).OfType<TextBlock>(), t => t.IsVisible && t.Text == today.Hero.Next.Clock);
                Assert.NotEmpty(today.ComingUp.Rows);
                // Every name of Coming up is a button, and bosses that spawn together are one row of them.
                var panel = (FrameworkElement)view.FindName("ComingUpPanel");
                var listed = PanelFocusScope.Descendants(panel).OfType<Button>().Where(b => b.DataContext is ComingUpName).ToList();
                Assert.Equal(today.ComingUp.Rows.Sum(row => row.Names.Count), listed.Count);
                Assert.Contains(today.ComingUp.Rows, row => row.Names.Count > 1);
                UiCapture.Save(window, "today-view.png");

                var side = (FrameworkElement)view.FindName("SideHost");
                var narrow = (FrameworkElement)view.FindName("NarrowHost");
                Assert.True(side.IsVisible);
                Assert.False(narrow.IsVisible);

                window.Width = 700;
                WpfTest.Drain();

                Assert.False(side.IsVisible);
                Assert.True(narrow.IsVisible);
                var narrowStack = (FrameworkElement)view.FindName("NarrowStack");
                Assert.True(narrowStack.IsAncestorOf(hero));
                Assert.True(narrowStack.IsAncestorOf((FrameworkElement)view.FindName("DailyPanel")));
                Assert.True(narrowStack.IsAncestorOf((FrameworkElement)view.FindName("WeeklyPanel")));
                UiCapture.Save(window, "today-view-narrow.png");

                window.Width = 960;
                WpfTest.Drain();

                Assert.True(side.IsVisible);
                Assert.True(((FrameworkElement)view.FindName("MainHost")).IsAncestorOf(hero));
                var sideStack = (FrameworkElement)view.FindName("SideStack");
                Assert.True(sideStack.IsAncestorOf((FrameworkElement)view.FindName("DailyPanel")));
                Assert.True(sideStack.IsAncestorOf((FrameworkElement)view.FindName("WeeklyPanel")));
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void A_task_with_sub_tasks_opens_them_under_itself_and_they_are_ticked_there() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Today." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            foreach (var list in services.Todos.Current.Lists) services.Todos.SetEnabled(list.Id, true);
            var host = new Host();
            var todo = new TodoViewModel(services, host);
            var shownTodo = 0;
            var today = new TodayViewModel(services, host, new CustomViewModel(services, host), todo, () => { }, () => shownTodo++, () => { });
            var view = new TodayView { DataContext = today };
            var window = new Window { Content = new Border { Padding = new Thickness(22, 18, 22, 20), Child = view }, Width = 960, Height = 900,
                Left = -10000, Top = -10000, ShowInTaskbar = false, FontSize = 13 };
            window.SetResourceReference(Control.BackgroundProperty, "BgBrush");
            window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            try
            {
                window.Show();
                WpfTest.Drain();
                var weekly = (FrameworkElement)view.FindName("WeeklyPanel");
                var parent = today.Weekly.Tasks.First(task => task.HasChildren);
                Button Part(FrameworkElement panel, ListedTask task, string name) =>
                    PanelFocusScope.Descendants(panel).OfType<Button>().Single(b => b.Name == name && b.DataContext == task);
                CheckBox[] Sub(FrameworkElement panel, ListedTask task) => PanelFocusScope.Descendants(panel).OfType<CheckBox>()
                    .Where(c => task.Row.Children.Any(child => child.ToggleCommand == c.Command)).ToArray();

                // Closed: the line says how far along it is, and its arrow is what opens it.
                Assert.True(Part(weekly, parent, "Arrow").IsVisible);
                Assert.True(Part(weekly, parent, "OpenTask").IsVisible);
                Assert.All(Sub(weekly, parent), box => Assert.False(box.IsVisible));

                Part(weekly, parent, "Arrow").Command.Execute(null);
                WpfTest.Drain();

                var boxes = Sub(weekly, parent);
                Assert.Equal(parent.Row.Children.Count, boxes.Length);
                Assert.All(boxes, box => Assert.True(box.IsVisible));
                Assert.DoesNotContain(PanelFocusScope.Descendants(weekly).OfType<Button>(),
                    b => b.IsVisible && parent.Row.Children.Any(child => ReferenceEquals(child, b.DataContext)));
                Assert.Equal("Hide sub-tasks", Part(weekly, parent, "Arrow").ToolTip);
                UiCapture.Save(window, "today-weekly-open.png");

                // A sub-task is ticked in place; the task keeps its line and stays open.
                var first = parent.Row.Children[0];
                first.ToggleCommand.Execute(null);
                WpfTest.Drain();

                Assert.Same(parent, today.Weekly.Tasks.Single(task => task.Row.Id == parent.Row.Id));
                Assert.True(parent.IsExpanded);
                Assert.Equal($"1/{parent.Row.Children.Count}", parent.Row.PartialProgress);
                Assert.Equal($"1/{TodoOps.Progress(services.Todos.Current.Lists.First(l => l.Cadence == TodoCadence.Weekly).Rows).Total}",
                    today.Weekly.Summary);
                Assert.All(Sub(weekly, parent), box => Assert.True(box.IsVisible));

                // Its arrow closes it again.
                Part(weekly, parent, "Arrow").Command.Execute(null);
                WpfTest.Drain();

                Assert.False(parent.IsExpanded);
                Assert.All(Sub(weekly, parent), box => Assert.False(box.IsVisible));
                Assert.Equal("Show sub-tasks", Part(weekly, parent, "Arrow").ToolTip);

                // The name of a task with sub-tasks goes to To-do and leaves it closed.
                Part(weekly, parent, "OpenTask").Command.Execute(null);
                Assert.Equal(1, shownTodo);
                Assert.False(parent.IsExpanded);

                // A task with no sub-tasks has no arrow, and its name goes to To-do too.
                var daily = (FrameworkElement)view.FindName("DailyPanel");
                var plain = today.Daily.Tasks.First(task => !task.HasChildren);
                Assert.False(Part(daily, plain, "Arrow").IsVisible);
                Assert.True(Part(daily, plain, "OpenTask").IsVisible);
                Part(daily, plain, "OpenTask").Command.Execute(null);
                Assert.Equal(2, shownTodo);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void A_task_panel_heading_opens_its_list_and_the_text_of_a_task_opens_To_do() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Today." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            foreach (var list in services.Todos.Current.Lists) services.Todos.SetEnabled(list.Id, true);
            var host = new Host();
            var todo = new TodoViewModel(services, host);
            var shownTodo = 0;
            var today = new TodayViewModel(services, host, new CustomViewModel(services, host), todo, () => { }, () => shownTodo++, () => { });
            var view = new TodayView { DataContext = today };
            var window = new Window { Content = new Border { Padding = new Thickness(22, 18, 22, 20), Child = view }, Width = 960, Height = 900,
                Left = -10000, Top = -10000, ShowInTaskbar = false, FontSize = 13 };
            window.SetResourceReference(Control.BackgroundProperty, "BgBrush");
            window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            try
            {
                window.Show();
                WpfTest.Drain();
                var daily = (FrameworkElement)view.FindName("DailyPanel");

                // The button a click in the middle of an element reaches, if any.
                ButtonBase? ButtonAt(FrameworkElement element)
                {
                    var point = element.TransformToAncestor(view).Transform(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
                    return VisualTree.FindAncestor<ButtonBase>(VisualTreeHelper.HitTest(view, point)?.VisualHit, view);
                }
                Button Heading(string name) => PanelFocusScope.Descendants(view).OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);

                // With one list on, the heading opens it.
                var heading = Heading("Daily tasks");
                Assert.Same(heading, ButtonAt(PanelFocusScope.Descendants(daily).OfType<TextBlock>().First(t => t.Text == "Daily tasks")));
                Assert.Equal("Edit list", heading.ToolTip);
                heading.Command.Execute(null);
                Assert.Equal(services.Todos.Current.Lists.Single(l => l.Cadence == TodoCadence.Daily).Name,
                    Assert.IsType<TodoListPanelViewModel>(host.Opened).Name);

                // A click on the text of a task goes to To-do.
                var plain = today.Daily.Tasks.First(task => !task.HasChildren);
                var taskButton = ButtonAt(PanelFocusScope.Descendants(daily).OfType<TextBlock>().First(t => t.IsVisible && t.Text == plain.Row.Text));
                Assert.Same(plain, Assert.IsType<Button>(taskButton).DataContext);
                taskButton.Command.Execute(null);
                Assert.Equal(1, shownTodo);

                // With several lists on there is no one list to open, and the heading goes to To-do.
                services.Todos.SetEnabled(services.Todos.CreateList(TodoCadence.Weekly, services.Settings.Current), true);
                WpfTest.Drain();
                host.Opened = null;
                heading = Heading("Weekly tasks");
                Assert.Equal("To-do", heading.ToolTip);
                heading.Command.Execute(null);
                Assert.Equal(2, shownTodo);
                Assert.Null(host.Opened);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void Garmoth_has_a_panel_on_Today_only_while_the_tracker_is_on_with_a_button_for_each_kill() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Today." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var host = new Host();
            var todo = new TodoViewModel(services, host);
            var today = new TodayViewModel(services, host, new CustomViewModel(services, host), todo, () => { }, () => { }, () => { });
            var view = new TodayView { DataContext = today };
            var window = new Window { Content = new Border { Padding = new Thickness(22, 18, 22, 20), Child = view }, Width = 960, Height = 900,
                Left = -10000, Top = -10000, ShowInTaskbar = false, FontSize = 13 };
            window.SetResourceReference(Control.BackgroundProperty, "BgBrush");
            window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            try
            {
                window.Show();
                WpfTest.Drain();
                var panel = (FrameworkElement)view.FindName("GarmothPanel");
                Assert.False(panel.IsVisible);

                services.Settings.Update(s => s with { GarmothTracker = true });
                WpfTest.Drain();

                Assert.True(panel.IsVisible);
                Button Kill(int number) => PanelFocusScope.Descendants(panel).OfType<Button>()
                    .Single(b => AutomationProperties.GetName(b) == $"Garmoth kill {number}");
                Assert.All(new[] { 1, 2, 3 }, number => Assert.True(Kill(number).IsVisible));

                // A press in the middle of a ring reaches its button.
                var middle = Kill(2).TransformToAncestor(view).Transform(new Point(Kill(2).ActualWidth / 2, Kill(2).ActualHeight / 2));
                Assert.Same(Kill(2), VisualTree.FindAncestor<Button>(VisualTreeHelper.HitTest(view, middle)?.VisualHit, view));
                Kill(2).Command.Execute(null);
                WpfTest.Drain();

                Assert.Equal("2/3", today.Garmoth.Summary);
                Assert.Equal(Kill(1).Background, Kill(2).Background);
                Assert.NotEqual(Kill(2).Background, Kill(3).Background);
                UiCapture.Save(window, "today-garmoth.png");

                Kill(3).Command.Execute(null);
                WpfTest.Drain();

                var back = PanelFocusScope.Descendants(panel).OfType<TextBlock>().Single(t => t.Text.StartsWith("Back "));
                Assert.True(back.IsVisible);
                UiCapture.Save(window, "today-garmoth-done.png");

                services.Settings.Update(s => s with { GarmothTracker = false });
                WpfTest.Drain();

                Assert.False(panel.IsVisible);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void The_panel_of_running_timers_is_headed_Current_timers_and_Settings_can_switch_it_off() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Today." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var host = new Host();
            var todo = new TodoViewModel(services, host);
            var today = new TodayViewModel(services, host, new CustomViewModel(services, host), todo, () => { }, () => { }, () => { });
            var view = new TodayView { DataContext = today };
            var window = new Window { Content = new Border { Padding = new Thickness(22, 18, 22, 20), Child = view }, Width = 960, Height = 900,
                Left = -10000, Top = -10000, ShowInTaskbar = false, FontSize = 13 };
            window.SetResourceReference(Control.BackgroundProperty, "BgBrush");
            window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            try
            {
                services.Timers.Start(services.Timers.Current.Timers.First(t => t.Preset == Presets.Farm).Id, services.Clock.UtcNow.AddHours(-1));
                window.Show();
                WpfTest.Drain();
                today.Refresh(services.Clock.UtcNow);
                WpfTest.Drain();
                var panel = (FrameworkElement)view.FindName("RunningPanel");
                Assert.True(panel.IsVisible);
                Assert.Contains(PanelFocusScope.Descendants(panel).OfType<TextBlock>(), t => t.IsVisible && t.Text == "Current timers");

                // Its switch is in Settings beside the other Today panels, and starts on.
                var settings = new SettingsPanelViewModel(services);
                var sheet = new SettingsPanel { DataContext = settings };
                var sheetWindow = new Window { Content = sheet, Width = 500, Height = 900, Left = -10000, Top = -10000, ShowInTaskbar = false };
                try
                {
                    sheetWindow.Show();
                    ((RadioButton)sheet.FindName("TodayNav")).IsChecked = true;
                    WpfTest.Drain();
                    var toggle = PanelFocusScope.Descendants(sheet).OfType<ToggleButton>().Single(b => AutomationProperties.GetName(b) == "Current timers");
                    Assert.True(toggle.IsChecked);
                    toggle.IsChecked = false;
                    Assert.False(settings.ShowCurrentTimers);
                }
                finally { sheetWindow.Close(); }

                services.Settings.Update(s => s with { Today = s.Today with { ShowCurrentTimers = false } });
                WpfTest.Drain();

                Assert.False(panel.IsVisible);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });
}
