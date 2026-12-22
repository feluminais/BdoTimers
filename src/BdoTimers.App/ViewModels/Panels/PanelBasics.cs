using System.Windows;
using BdoTimers.App.Controls;
using BdoTimers.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>Shows one panel at a time over the main window.</summary>
public interface IPanelHost
{
    void OpenPanel(object panel);
    void ClosePanel();
    bool IsOpen(object panel);
    void CompletePanelEdits() { }
}

/// <summary>How a panel shows: a drawer from the right edge, or a centred sheet.</summary>
public enum PanelPresentation { Drawer, Sheet }

/// <summary>Optional draft validation and cleanup for a modal panel.</summary>
public interface IPanel
{
    bool CanFinish => true;
    PanelPresentation Presentation => PanelPresentation.Drawer;
    void OnClosed() { }
}

public interface IDraftPanel : IPanel
{
    bool HasChanges { get; }
    /// <summary>What the panel edits was deleted, so nothing is left to save or to ask about.</summary>
    bool IsGone => false;
    void Save();
}

/// <summary>An option in a <see cref="Controls.CycleSelector"/>; records compare by value so fresh instances still match.</summary>
public sealed record Choice(string Label, object? Value)
{
    public static IReadOnlyList<Choice> Days { get; } =
        new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }
            .Select(d => new Choice(d.ToString(), d)).ToList();

    public override string ToString() => Label;
}

/// <summary>A panel's picture editor: a point of the whole picture that the picture's crops keep in view.</summary>
/// <param name="place">Sets the point, or with null goes back to the picture's own framing.</param>
public sealed partial class PicturePlacement(Action<PicturePoint?> place) : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Point))] private ArtPicture? _picture;
    [ObservableProperty] private bool _canOpen;
    [ObservableProperty] private bool _isMoved;
    [ObservableProperty] private bool _isOpen;

    /// <summary>The point in use: the chosen one, else bundled art's focus, else the centre.</summary>
    public Point Point
    {
        get => Picture?.Focus ?? new Point(0.5, 0.5);
        set => place(new PicturePoint(value.X, value.Y).Clamped());
    }

    [RelayCommand]
    void Open() => IsOpen = true;

    [RelayCommand]
    void Close() => IsOpen = false;

    [RelayCommand]
    void Reset() => place(null);

    /// <summary>Follows the panel's picture; a placeholder has nothing to position, so the editor closes.</summary>
    public void Show(ArtPicture picture, bool canOpen, bool isMoved)
    {
        Picture = picture;
        CanOpen = canOpen;
        IsMoved = isMoved;
        if (!canOpen) IsOpen = false;
    }
}

/// <summary>An action that asks first: Ask shows the question, Confirm runs the action and Cancel drops it.</summary>
/// <param name="hideAfter">False for an action that closes the panel, so the question stays as the panel fades out.</param>
public sealed partial class Confirmation(Action action, bool hideAfter = true) : ObservableObject
{
    [ObservableProperty] private bool _isAsking;

    [RelayCommand]
    void Ask() => IsAsking = true;

    [RelayCommand]
    void Cancel() => IsAsking = false;

    [RelayCommand]
    void Confirm()
    {
        action();
        if (hideAfter) IsAsking = false;
    }
}
