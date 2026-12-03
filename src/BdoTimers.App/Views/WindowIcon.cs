using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using BdoTimers.Core.Diagnostics;

namespace BdoTimers.App.Views;

/// <summary>
/// Gives a window the exe's icon at the sizes its monitor's scale asks for. WPF hands Windows the unscaled 16 and
/// 32 px icons, so at 150 % the taskbar stretched the 16 px frame into its larger slot and the icon looked blurry.
/// </summary>
sealed partial class WindowIcon
{
    const int WM_SETICON = 0x0080;
    const int ICON_SMALL = 0;
    const int ICON_BIG = 1;
    const int SM_CXICON = 11;
    const int SM_CXSMICON = 49;
    // The SDK embeds <ApplicationIcon> in the exe under this id (IDI_APPLICATION).
    const int AppIconId = 32512;
    const uint ImageIcon = 1;

    readonly Window _window;
    IntPtr _big, _small;

    WindowIcon(Window window) => _window = window;

    /// <summary>Sets the icons once the window has a handle, and again when it moves to a monitor with another scale.</summary>
    public static void Attach(Window window)
    {
        var icon = new WindowIcon(window);
        window.SourceInitialized += (_, _) => icon.TryUpdate();
        window.DpiChanged += (_, _) => icon.TryUpdate();
        window.Closed += (_, _) => icon.Release();
    }

    // A missing icon must never stop the window from opening; WPF's default icon stays.
    void TryUpdate()
    {
        try { Update(); }
        catch (Exception ex) { Log.Error("Couldn't set the window icon", ex); }
    }

    void Update()
    {
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var dpi = GetDpiForWindow(hwnd);
        if (dpi == 0) dpi = 96;
        var big = Load(GetSystemMetricsForDpi(SM_CXICON, dpi));
        var small = Load(GetSystemMetricsForDpi(SM_CXSMICON, dpi));
        if (big == IntPtr.Zero || small == IntPtr.Zero)
        {
            Destroy(big);
            Destroy(small);
            return;
        }
        SendMessage(hwnd, WM_SETICON, ICON_BIG, big);
        SendMessage(hwnd, WM_SETICON, ICON_SMALL, small);
        Release();
        (_big, _small) = (big, small);
    }

    // LoadImage picks the .ico frame closest to the size; LoadIconWithScaleDown would need comctl32 v6, which the
    // app's manifest doesn't load.
    static IntPtr Load(int size)
    {
        var icon = LoadImage(GetModuleHandle(null), AppIconId, ImageIcon, size, size, 0);
        if (icon == IntPtr.Zero)
            Log.Error($"Couldn't load the {size} px window icon", new Win32Exception(Marshal.GetLastPInvokeError()));
        return icon;
    }

    void Release()
    {
        Destroy(_big);
        Destroy(_small);
        _big = _small = IntPtr.Zero;
    }

    static void Destroy(IntPtr icon)
    {
        if (icon != IntPtr.Zero) DestroyIcon(icon);
    }

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", SetLastError = true)]
    private static partial IntPtr LoadImage(IntPtr instance, nint name, uint type, int cx, int cy, uint load);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, EntryPoint = "GetModuleHandleW")]
    private static partial IntPtr GetModuleHandle(string? moduleName);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial IntPtr SendMessage(IntPtr hwnd, int msg, nint wParam, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr icon);
}
