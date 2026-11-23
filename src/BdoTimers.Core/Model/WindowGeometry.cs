namespace BdoTimers.Core.Model;

/// <summary>A window or monitor work area in one consistent coordinate system.</summary>
public readonly record struct WindowRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public bool IsValid => double.IsFinite(Left) && double.IsFinite(Top)
        && double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;
}

/// <summary>The edge or corner of a window a point grabs to resize it.</summary>
public enum ResizeEdge { None, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

public static class WindowGeometry
{
    /// <summary>
    /// Which edge a point on a window of the given size resizes, the point taken from the window's top-left corner. Each
    /// side grabs a band <paramref name="edge"/> deep (<paramref name="top"/> at the top, so the caption keeps its room), and
    /// each corner reaches <paramref name="corner"/> along both sides that meet in it, as Windows' own frame does.
    /// </summary>
    public static ResizeEdge ResizeEdgeAt(double width, double height, double x, double y, double edge, double top, double corner)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return ResizeEdge.None;
        bool left = x < edge, right = x >= width - edge, upper = y < top, lower = y >= height - edge;
        bool nearLeft = x < corner, nearRight = x >= width - corner, nearTop = y < corner, nearBottom = y >= height - corner;
        if ((upper && nearLeft) || (left && nearTop)) return ResizeEdge.TopLeft;
        if ((upper && nearRight) || (right && nearTop)) return ResizeEdge.TopRight;
        if ((lower && nearLeft) || (left && nearBottom)) return ResizeEdge.BottomLeft;
        if ((lower && nearRight) || (right && nearBottom)) return ResizeEdge.BottomRight;
        if (left) return ResizeEdge.Left;
        if (right) return ResizeEdge.Right;
        if (upper) return ResizeEdge.Top;
        return lower ? ResizeEdge.Bottom : ResizeEdge.None;
    }

    /// <summary>Choose the monitor with most overlap, or the nearest work area when the saved monitor is gone.</summary>
    public static WindowRect WorkAreaFor(WindowRect window, IReadOnlyList<WindowRect> workAreas)
    {
        if (!window.IsValid) throw new ArgumentException("Invalid window bounds", nameof(window));
        var candidates = workAreas.Where(r => r.IsValid).ToArray();
        if (candidates.Length == 0) throw new ArgumentException("No monitor work areas", nameof(workAreas));
        return candidates.OrderByDescending(r => Overlap(window, r)).ThenBy(r => Distance(window, r)).First();
    }

    public static WindowRect Clamp(WindowRect window, IReadOnlyList<WindowRect> workAreas)
    {
        var work = WorkAreaFor(window, workAreas);
        var width = Math.Min(window.Width, work.Width);
        var height = Math.Min(window.Height, work.Height);
        return new WindowRect(Math.Clamp(window.Left, work.Left, work.Right - width),
            Math.Clamp(window.Top, work.Top, work.Bottom - height), width, height);
    }

    public static WindowRect Resize(WindowRect window, double width, double height) =>
        new(window.Left + (window.Width - width) / 2, window.Top + (window.Height - height) / 2, width, height);

    static double Overlap(WindowRect a, WindowRect b) =>
        Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left))
        * Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));

    static double Distance(WindowRect a, WindowRect b)
    {
        var x = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
        var y = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return x * x + y * y;
    }
}
