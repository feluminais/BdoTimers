using BdoTimers.Core.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BdoTimers.App.ViewModels.Panels;

/// <summary>Runs an editor's save and keeps the message to show when it fails, so the editor can stay open for a retry.</summary>
public sealed partial class EditorSave : ObservableObject
{
    [ObservableProperty] private string? _error;

    public bool Run(Action save)
    {
        Error = null;
        try { save(); return true; }
        catch (Exception ex)
        {
            Log.Error("Couldn't save editor changes", ex);
            Error = "Couldn't save changes. Try again.";
            return false;
        }
    }
}
