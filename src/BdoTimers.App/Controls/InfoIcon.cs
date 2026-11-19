using System.Windows;
using System.Windows.Media;

namespace BdoTimers.App.Controls;

/// <summary>
/// An "i" in a ring, with the ring's outer edge, the dot and the stem on whole device pixels.
/// <see cref="PixelIcon.Size"/> is the ring's outer diameter.
/// </summary>
public sealed class InfoIcon : PixelIcon
{
    protected override void Draw(DrawingContext drawing, double scale, Point origin)
    {
        var diameter = Math.Max(5, Math.Round(Size * scale));
        var stroke = Math.Max(1, Math.Round(diameter / 13));
        // The stem has the ring's weight; the same parity centres it in the ring. Down, so the ring stays inside the icon.
        if ((diameter - stroke) % 2 != 0) diameter--;
        var (centreX2, centreY2) = CentreDoubled(origin, scale);
        var left = Math.Round((centreX2 - diameter) / 2);
        var top = Math.Round((centreY2 - diameter) / 2);

        var pen = new Pen(Foreground, stroke / scale);
        pen.Freeze();
        var radius = (diameter - stroke) / 2;
        drawing.DrawEllipse(null, pen, Local(origin, scale, left + diameter / 2, top + diameter / 2), radius / scale, radius / scale);

        var stemLeft = left + (diameter - stroke) / 2;
        var dotTop = top + Math.Round(diameter * 0.26);
        var stemTop = dotTop + stroke + Math.Max(1, Math.Round(diameter * 0.08));
        var stemBottom = top + diameter - Math.Round(diameter * 0.26);
        drawing.DrawRectangle(Foreground, null, Local(origin, scale, stemLeft, dotTop, stroke, stroke));
        drawing.DrawRectangle(Foreground, null, Local(origin, scale, stemLeft, stemTop, stroke, stemBottom - stemTop));
    }
}
