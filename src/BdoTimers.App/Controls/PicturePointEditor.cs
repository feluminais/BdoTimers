using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace BdoTimers.App.Controls;

/// <summary>
/// Shows a whole picture with a marker on <see cref="Point"/>, the part its crops keep in view. Dragging or clicking
/// moves the marker; arrow keys nudge it, further with Shift. Sized to the picture's shape within the space it gets.
/// </summary>
public sealed class PicturePointEditor : FrameworkElement
{
    const double MarkerRadius = 8;

    public static readonly DependencyProperty PictureProperty = DependencyProperty.Register(
        nameof(Picture), typeof(ArtPicture), typeof(PicturePointEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PointProperty = DependencyProperty.Register(
        nameof(Point), typeof(Point), typeof(PicturePointEditor),
        new FrameworkPropertyMetadata(new Point(0.5, 0.5),
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly Pen MarkerPen = Frozen(new Pen(Brushes.White, 2));
    static readonly Pen MarkerShadow = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)), 4));

    public PicturePointEditor()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Focusable = true;
        Cursor = Cursors.Hand;
        AutomationProperties.SetName(this, "Picture position");
        SetResourceReference(FocusVisualStyleProperty, "KeyboardFocusVisual");
    }

    public ArtPicture? Picture
    {
        get => (ArtPicture?)GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    /// <summary>Fractions of the picture's width and height.</summary>
    public Point Point
    {
        get => (Point)GetValue(PointProperty);
        set => SetValue(PointProperty, value);
    }

    Size Source => Picture?.Source is { Width: > 0, Height: > 0 } s ? new Size(s.Width, s.Height) : Size.Empty;

    protected override Size MeasureOverride(Size available)
    {
        if (Source.IsEmpty) return new Size(0, 0);
        var scale = Math.Min(available.Width / Source.Width, available.Height / Source.Height);
        // An unbounded side leaves the other to decide; both unbounded shows the picture at its own size.
        if (double.IsInfinity(scale)) scale = 1;
        return new Size(Source.Width * scale, Source.Height * scale);
    }

    /// <summary>Where the picture is drawn: as large as fits, centred.</summary>
    Rect Frame()
    {
        if (Source.IsEmpty) return Rect.Empty;
        var scale = Math.Min(ActualWidth / Source.Width, ActualHeight / Source.Height);
        var size = new Size(Source.Width * scale, Source.Height * scale);
        return new Rect(new Point((ActualWidth - size.Width) / 2, (ActualHeight - size.Height) / 2), size);
    }

    protected override void OnRender(DrawingContext dc)
    {
        // A transparent fill so clicks beside a narrow picture still land here.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var frame = Frame();
        if (frame.IsEmpty || Picture is null) return;
        dc.DrawImage(Picture.Source, frame);
        var centre = new Point(frame.X + Point.X * frame.Width, frame.Y + Point.Y * frame.Height);
        dc.DrawEllipse(null, MarkerShadow, centre, MarkerRadius, MarkerRadius);
        dc.DrawEllipse(null, MarkerPen, centre, MarkerRadius, MarkerRadius);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Frame().IsEmpty) return;
        CaptureMouse();
        MoveTo(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) MoveTo(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.02;
        var (dx, dy) = e.Key switch
        {
            Key.Left => (-step, 0.0), Key.Right => (step, 0.0), Key.Up => (0.0, -step), Key.Down => (0.0, step), _ => (0.0, 0.0),
        };
        if (dx == 0 && dy == 0) return;
        Point = Clamp(new Point(Point.X + dx, Point.Y + dy));
        e.Handled = true;
    }

    void MoveTo(Point position)
    {
        var frame = Frame();
        Point = Clamp(new Point((position.X - frame.X) / frame.Width, (position.Y - frame.Y) / frame.Height));
    }

    static Point Clamp(Point p) => new(Math.Clamp(p.X, 0, 1), Math.Clamp(p.Y, 0, 1));

    static Pen Frozen(Pen pen)
    {
        pen.Freeze();
        return pen;
    }
}
