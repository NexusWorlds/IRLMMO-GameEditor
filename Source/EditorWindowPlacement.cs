using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;

namespace IRLMMO.GameEditor;

/// <summary>Normal (unmaximized) window bounds in Win32 workspace coordinates.</summary>
internal sealed record WindowPlacementPreference(int Left, int Top, int Right, int Bottom, bool Maximized)
{
    // Reject corrupt or implausible rectangles before passing them to the window manager.
    internal bool IsValid =>
        Left is >= -100_000 and <= 100_000 && Top is >= -100_000 and <= 100_000 &&
        Right is >= -100_000 and <= 100_000 && Bottom is >= -100_000 and <= 100_000 &&
        (long)Right - Left is >= 100 and <= 32_768 && (long)Bottom - Top is >= 100 and <= 32_768;

    internal static WindowPlacementPreference? Read(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 4096)
                return null;
            var placement = JsonSerializer.Deserialize<WindowPlacementPreference>(File.ReadAllText(path));
            return placement is { IsValid: true } ? placement : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            Trace.TraceWarning("Could not restore editor window: {0}", error.Message);
            return null;
        }
    }

    internal bool Write(string path)
    {
        if (!IsValid)
            return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ContentFiles.WriteAtomic(path, temporary => File.WriteAllText(temporary,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Window preferences must never prevent the editor closing or saving a draft.
            Trace.TraceWarning("Could not save editor window: {0}", error.Message);
            return false;
        }
    }

    // Keep valid normal placements unchanged. When displays are removed or their resolution
    // changes, fit the old size to the selected display's usable work area.
    internal WindowPlacementPreference FitTo(NativeWindowPlacement.Rect work, bool detached)
    {
        if (work.Right <= work.Left || work.Bottom <= work.Top)
            return this;
        int width = Math.Min(Right - Left, work.Right - work.Left);
        int height = Math.Min(Bottom - Top, work.Bottom - work.Top);
        int x = detached ? work.Left + (work.Right - work.Left - width) / 2
            : Math.Clamp(Left, work.Left, work.Right - width);
        int y = detached ? work.Top + (work.Bottom - work.Top - height) / 2
            : Math.Clamp(Top, work.Top, work.Bottom - height);
        return new(x, y, x + width, y + height, Maximized);
    }
}

/// <summary>Use Windows' native placement API so DPI, maximized restoration and taskbars
/// are handled in the same coordinate system as the saved normal rectangle.</summary>
internal static class NativeWindowPlacement
{
    private const uint ShowNormal = 1, ShowMinimized = 2, ShowMaximized = 3;
    private const uint RestoreToMaximized = 2;
    private const uint MonitorDefaultToNull = 0, MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rect(int left, int top, int right, int bottom) =>
            (Left, Top, Right, Bottom) = (left, top, right, bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { internal int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        internal uint Length, Flags, ShowCommand;
        internal Point MinPosition, MaxPosition;
        internal Rect NormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal uint Size;
        internal Rect Monitor, Work;
        internal uint Flags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(nint window, ref Placement placement);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(nint window, ref Placement placement);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromRect(ref Rect rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    internal static bool ShouldRestoreMaximized(uint showCommand, uint flags, bool previouslyMaximized) =>
        showCommand == ShowMaximized ||
        (showCommand == ShowMinimized && ((flags & RestoreToMaximized) != 0 || previouslyMaximized));

    internal static WindowPlacementPreference? Capture(nint handle, bool previouslyMaximized)
    {
        if (handle == 0)
            return null;
        var state = new Placement { Length = (uint)Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(handle, ref state))
            return null;
        var rect = state.NormalPosition;
        var preference = new WindowPlacementPreference(rect.Left, rect.Top, rect.Right, rect.Bottom,
            ShouldRestoreMaximized(state.ShowCommand, state.Flags, previouslyMaximized));
        return preference.IsValid ? preference : null;
    }

    internal static WindowPlacementPreference FitToConnectedMonitor(WindowPlacementPreference preference)
    {
        var rect = new Rect(preference.Left, preference.Top, preference.Right, preference.Bottom);
        var monitor = MonitorFromRect(ref rect, MonitorDefaultToNull);
        bool detached = monitor == 0;
        if (detached)
            monitor = MonitorFromRect(ref rect, MonitorDefaultToNearest);
        if (monitor == 0)
            return preference;
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
            return preference;

        // WINDOWPLACEMENT.rcNormalPosition is in workspace coordinates (not raw screen
        // coordinates); remove the offset introduced by a top/left taskbar.
        var work = new Rect(info.Monitor.Left, info.Monitor.Top,
            info.Monitor.Left + info.Work.Right - info.Work.Left,
            info.Monitor.Top + info.Work.Bottom - info.Work.Top);
        return preference.FitTo(work, detached);
    }

    internal static bool Restore(nint handle, WindowPlacementPreference preference)
    {
        if (handle == 0 || !preference.IsValid)
            return false;
        var safe = FitToConnectedMonitor(preference);
        var state = new Placement { Length = (uint)Marshal.SizeOf<Placement>(),
            ShowCommand = safe.Maximized ? ShowMaximized : ShowNormal,
            NormalPosition = new Rect(safe.Left, safe.Top, safe.Right, safe.Bottom) };
        return SetWindowPlacement(handle, ref state);
    }
}

public partial class MainWindow
{
    private bool placementWasMaximized;

    private void InitializeWindowPlacement()
    {
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
                placementWasMaximized = WindowState == WindowState.Maximized;
        };
        var saved = WindowPlacementPreference.Read(storage.WindowPlacementPath);
        if (saved is null)
            return; // First launch: retain the existing centred 1390x880 default.

        // SourceInitialized runs after the native HWND exists but before the initial display.
        WindowStartupLocation = WindowStartupLocation.Manual;
        placementWasMaximized = saved.Maximized;
        SourceInitialized += (_, _) =>
        {
            if (!NativeWindowPlacement.Restore(new WindowInteropHelper(this).Handle, saved))
                WindowState = saved.Maximized ? WindowState.Maximized : WindowState.Normal;
        };
    }

    private void SaveWindowPlacement()
    {
        var saved = NativeWindowPlacement.Capture(new WindowInteropHelper(this).Handle, placementWasMaximized);
        saved?.Write(storage.WindowPlacementPath);
    }
}
