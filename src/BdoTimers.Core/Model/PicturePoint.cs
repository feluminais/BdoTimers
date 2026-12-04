namespace BdoTimers.Core.Model;

/// <summary>A point of a picture as fractions of its width and height, from (0, 0) at the top-left to (1, 1).</summary>
public readonly record struct PicturePoint(double X, double Y)
{
    /// <summary>The same point moved inside the picture.</summary>
    public PicturePoint Clamped() => new(Math.Clamp(X, 0, 1), Math.Clamp(Y, 0, 1));
}
