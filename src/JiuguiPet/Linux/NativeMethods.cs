using System.Drawing;

namespace JiuguiPet;

/// <summary>
/// Linux counterpart of the Win32 helpers used by PetStateMachine, on top of <see cref="Desktop.Current"/>.
/// "HWND"s are window ids (Hyprland client address / X11 window). The window list is cached for one frame
/// because the state machine queries it every tick while perched.
/// </summary>
internal static class NativeMethods
{
    private static readonly int CurrentPid = Environment.ProcessId;
    private static List<DesktopWindow> _windows = new();
    private static long _windowsTicks = -100_000;

    private static List<DesktopWindow> Windows()
    {
        // ~0.1 ms per query: refresh every frame so a perched pet tracks dragged windows smoothly
        if (Environment.TickCount64 - _windowsTicks < 5) return _windows;
        _windowsTicks = Environment.TickCount64;
        _windows = Desktop.Current.QueryWindows();
        return _windows;
    }

    private static DesktopWindow? Find(IntPtr hWnd)
    {
        long id = hWnd.ToInt64();
        foreach (var w in Windows()) if (w.Id == id) return w;
        return null;
    }

    public static bool IsWindow(IntPtr hWnd) => Find(hWnd) != null;
    public static bool IsWindowVisible(IntPtr hWnd) => Find(hWnd)?.Visible == true;
    public static bool IsIconic(IntPtr hWnd) => Find(hWnd) is { Visible: false };
    public static bool IsZoomed(IntPtr hWnd) => Find(hWnd)?.Fullscreen == true;

    public static bool TryGetVisibleWindowBounds(IntPtr hWnd, out Rectangle rect)
    {
        rect = Find(hWnd)?.Bounds ?? Rectangle.Empty;
        return rect.Width > 0 && rect.Height > 0;
    }

    public static bool IsForegroundFullscreen() => Desktop.Current.IsForegroundFullscreen();

    public static Point? GetCursorPos() => Desktop.Current.GetCursorPos();

    /// <summary>Topmost visible non-fullscreen window whose top edge is near her feet or the cursor (any row, unlike Win32).</summary>
    public static bool TryFindPerchWindow(int petCenterX, int petBottomY, int toleranceY, out IntPtr foundHwnd, out Rectangle foundBounds)
    {
        _windowsTicks = -100_000; // fresh snapshot for the drop decision
        // Top-row tiles sit right under the bar, so her feet (hanging below the cursor) can't reach their edge:
        // also accept a drop with the cursor (her collar) on the window's top edge.
        int? cursorY = GetCursorPos()?.Y;
        foreach (var w in Windows())
        {
            if (!w.Visible || w.Fullscreen || w.Pid == CurrentPid) continue;
            Rectangle r = w.Bounds;
            if (r.Width < 180 || r.Height < 100) continue;
            bool nearEdge = Math.Abs(petBottomY - r.Top) <= toleranceY
                            || (cursorY is int cy && Math.Abs(cy - r.Top) <= toleranceY);
            if (petCenterX >= r.Left + 24 && petCenterX <= r.Right - 24 && nearEdge)
            {
                foundHwnd = new IntPtr(w.Id);
                foundBounds = r;
                return true;
            }
        }
        foundHwnd = IntPtr.Zero;
        foundBounds = Rectangle.Empty;
        return false;
    }
}
