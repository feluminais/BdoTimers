namespace BdoTimers.Core.Model;

/// <summary>
/// The window placement the user chose, kept apart from where the screens let the window be. When the screens shrink (a
/// monitor asleep or unplugged, a lower resolution) the window is fitted to them, and when they come back it returns to the
/// chosen placement. A move or resize that comes with a change of screens, or the app's own fitting, is not a choice.
/// </summary>
public sealed class WindowPlacementMemory
{
    /// <summary>
    /// How long after a change of screens a move is still taken as Windows rearranging windows, which it can do before or
    /// after it reports the change.
    /// </summary>
    public const long SettleMilliseconds = 3000;

    const double Tolerance = 1;

    WindowRect[] _layout = [];
    long? _layoutChangedAt;
    WindowRect? _applied;

    public WindowRect? Chosen { get; private set; }

    /// <summary>The user or the app picked this placement on these screens: a restored saved placement, a drag or resize, a text size change.</summary>
    public void Choose(WindowRect placement, IReadOnlyList<WindowRect> workAreas)
    {
        Chosen = placement;
        _layout = [.. workAreas];
    }

    /// <summary>The placement to fit to these screens: the chosen one, or the current one while nothing is chosen yet.</summary>
    public WindowRect Request(WindowRect current, IReadOnlyList<WindowRect> workAreas, long now)
    {
        if (!SameLayout(workAreas))
        {
            _layout = [.. workAreas];
            _layoutChangedAt = now;
        }
        return Chosen ??= current;
    }

    /// <summary>The placement the app gave the window after fitting it.</summary>
    public void Applied(WindowRect placement) => _applied = placement;

    /// <summary>
    /// The window moved or resized by other means, such as a keyboard snap: that becomes the choice, unless it is the app's
    /// own fitting or it came with a change of screens.
    /// </summary>
    public void Moved(WindowRect current, IReadOnlyList<WindowRect> workAreas, long now)
    {
        if (_applied is { } applied && Near(current, applied)) return;
        if (!SameLayout(workAreas)) return;
        if (_layoutChangedAt is { } changed && now - changed < SettleMilliseconds) return;
        Chosen = current;
    }

    bool SameLayout(IReadOnlyList<WindowRect> workAreas) => _layout.SequenceEqual(workAreas);

    static bool Near(WindowRect a, WindowRect b) => Math.Abs(a.Left - b.Left) < Tolerance && Math.Abs(a.Top - b.Top) < Tolerance
        && Math.Abs(a.Width - b.Width) < Tolerance && Math.Abs(a.Height - b.Height) < Tolerance;
}
