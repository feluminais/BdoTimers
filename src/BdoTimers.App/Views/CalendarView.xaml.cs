using System.Windows;
using System.Windows.Controls;

namespace BdoTimers.App.Views;

public partial class CalendarView : UserControl
{
    /// <summary>The least a day cell needs for its number, three lines and the boss count, uncut.</summary>
    const double CellWidth = 72, CellHeight = 88;
    const double FilterGap = 12;

    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(CalendarView));

    public CalendarView() => InitializeComponent();

    /// <summary>The day cells are too small for lines of text and show dots.</summary>
    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); private set => SetValue(IsCompactProperty, value); }

    void Days_SizeChanged(object sender, SizeChangedEventArgs e) =>
        IsCompact = e.NewSize.Width / 7 < CellWidth || e.NewSize.Height / 6 < CellHeight;

    /// <summary>The filters get a row of their own when they don't fit beside the month.</summary>
    void Header_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Filters.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // Without the margin set below: counting it, some widths would fit and not fit in turn without end.
        var width = Filters.DesiredSize.Width - Filters.Margin.Left;
        var fits = MonthBar.DesiredSize.Width + FilterGap + width <= e.NewSize.Width;
        DockPanel.SetDock(MonthBar, fits ? Dock.Left : Dock.Top);
        Filters.HorizontalAlignment = fits ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Filters.Margin = new Thickness(fits ? FilterGap : 0, 5, 0, 0);
    }
}
