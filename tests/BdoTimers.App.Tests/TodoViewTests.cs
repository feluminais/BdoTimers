using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using BdoTimers.App.Controls;
using BdoTimers.App.ViewModels;
using BdoTimers.App.ViewModels.Panels;
using BdoTimers.App.Views;
using BdoTimers.Core.Model;

namespace BdoTimers.App.Tests;

public sealed class TodoViewTests
{
    sealed class Host : IPanelHost
    {
        public void OpenPanel(object panel) { }
        public void ClosePanel() { }
        public bool IsOpen(object panel) => true;
    }

    [Fact]
    public void Lists_that_are_off_sit_apart_from_active_ones_and_a_switch_turns_one_on() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Todo." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var todo = new TodoViewModel(services, new Host());
            Assert.NotEmpty(todo.WeeklyOff);
            Assert.Empty(todo.WeeklyOn);
            var view = new TodoView { DataContext = todo };
            var window = new Window { Content = view, Width = 960, Height = 720, Left = -10000, Top = -10000, ShowInTaskbar = false };
            try
            {
                window.Show();
                WpfTest.Drain();
                var list = todo.WeeklyOff[0];
                var on = VisualTree.FindDescendant<ToggleButton>(view, b => b.DataContext == list)!;
                Assert.False(on.IsChecked);
                on.IsChecked = true;
                WpfTest.Drain();
                Assert.Single(todo.WeeklyOn);
                Assert.Empty(todo.WeeklyOff);
                Assert.True(services.Todos.Current.Lists.Single(l => l.Id == list.Id).Enabled);
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void The_open_editor_keeps_a_task_added_by_an_agent() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Todo." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var list = services.Todos.Current.Lists.First(l => l.Rows.Count > 1);
            TodoList Saved() => services.Todos.Current.Lists.Single(l => l.Id == list.Id);
            var panel = new TodoListPanelViewModel(services, new Host(), list.Id);
            var typedIn = panel.Rows[0];
            void AgentAdds(string text) => services.Todos.Modify(list.Id, l => l with { Rows = [.. l.Rows, new TodoRow { Text = text }] });

            AgentAdds("From an agent");
            typedIn.Text = "Edited";
            WpfTest.Drain();
            Assert.Same(typedIn, panel.Rows[0]);
            Assert.Equal("From an agent", panel.Rows[^1].Text);

            panel.Remove(panel.Rows[1].Id);
            AgentAdds("Another");
            panel.Rows[0].Text = "Edited again";
            panel.OnClosed();

            Assert.Equal("Edited again", Saved().Rows[0].Text);
            Assert.DoesNotContain(Saved().Rows, r => r.Id == list.Rows[1].Id);
            Assert.Equal(["From an agent", "Another"], Saved().Rows.TakeLast(2).Select(r => r.Text));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });

    [Fact]
    public void A_list_card_reports_how_far_along_it_is() => WpfTest.Run(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "BdoTimers.Todo." + Guid.NewGuid().ToString("N"));
        try
        {
            using var services = new AppServices(Application.Current, path);
            var weekly = services.Todos.Current.Lists.First(l => l.Cadence == BdoTimers.Core.Model.TodoCadence.Weekly);
            services.Todos.SetEnabled(weekly.Id, true);
            var todo = new TodoViewModel(services, new Host());
            var card = todo.WeeklyOn.Single();
            Assert.Equal(0, card.Fraction);
            services.Todos.Toggle(weekly.Id, weekly.Rows[0].Id);
            WpfTest.Drain();
            var total = TodoOps.Progress(weekly.Rows).Total;
            Assert.Equal($"1/{total}", card.Summary);
            Assert.Equal(1.0 / total, card.Fraction, 3);
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    });
}
