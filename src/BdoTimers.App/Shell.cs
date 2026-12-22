using System.Diagnostics;
using System.Windows;
using BdoTimers.Core.Diagnostics;

namespace BdoTimers.App;

/// <summary>Opens links, folders and Windows settings pages in whatever program handles them, for a click in the app.</summary>
static class Shell
{
    /// <summary>Says so when nothing can open <paramref name="target"/>, such as a link on a PC without a browser.</summary>
    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            Log.Error($"Couldn't open {target}", ex);
            MessageBox.Show($"Couldn't open {target}", "BDO Timers", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
