using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using BdoTimers.App.ViewModels;
using BdoTimers.App.Views;

namespace BdoTimers.App.Tests;

public class RowSkipTests
{
    /// <summary>The skip button of a spawn in a list or grid is part of the spawn's own button and shows only with it.</summary>
    [Theory]
    [InlineData("TodayTab", null)]
    [InlineData("ScheduleTab", "MonthToggle")]
    [InlineData("ScheduleTab", "WeekToggle")]
    public void A_spawn_shows_its_skip_button_while_it_has_the_keyboard(string tab, string? view) => WpfTest.Run(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "BdoTimers.Skip." + Guid.NewGuid());
        try
        {
            using var services = new AppServices(Application.Current, root);
            using var main = new MainViewModel(services);
            var window = new MainWindow(main, services) { Width = 960, Height = 720, Left = -10000, Top = -10000, ShowInTaskbar = false };
            try
            {
                window.Show();
                main.SetShown(true);
                ((RadioButton)window.FindName(tab)).IsChecked = true;
                WpfTest.Drain();
                if (view is not null) PanelFocusScope.Descendants(window).OfType<RadioButton>().First(b => b.Name == view).IsChecked = true;
                if (view == "MonthToggle") main.Schedule.Month.Days.Last(d => d.InMonth).SelectCommand.Execute(null);
                WpfTest.Drain();
                Button[] Skips() => PanelFocusScope.Descendants(window).OfType<Button>()
                    .Where(b => b.Style == window.FindResource("RowSkipButton") && b.IsVisible).ToArray();
                var skip = Skips()[^1];
                Assert.Equal("Skip", skip.ToolTip);
                Assert.Equal(0, skip.Opacity);
                Assert.False(skip.IsHitTestVisible);

                var row = BdoTimers.App.Controls.VisualTree.FindAncestor<Button>(System.Windows.Media.VisualTreeHelper.GetParent(skip), window)!;
                Keyboard.Focus(row);
                WpfTest.Drain();
                Assert.True(row.IsKeyboardFocusWithin);
                Assert.Equal(1, skip.Opacity);
                Assert.True(skip.IsHitTestVisible);

                ((IInvokeProvider)new ButtonAutomationPeer(skip).GetPattern(PatternInterface.Invoke)).Invoke();
                WpfTest.Drain();
                main.SetShown(false);
                main.SetShown(true);
                WpfTest.Drain();
                Assert.Single(services.Timers.Current.Muted);
                Assert.Null(main.Panel);
                Assert.Single(Skips(), b => (string)b.ToolTip == "Unskip");
            }
            finally
            {
                typeof(AppServices).GetField("<IsQuitting>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(services, true);
                window.Close();
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    });
}
