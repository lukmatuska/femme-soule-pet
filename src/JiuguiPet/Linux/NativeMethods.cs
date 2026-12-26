using System.Drawing;
using System.Text.Json;

namespace JiuguiPet;

/// <summary>
/// Linux/Hyprland counterpart of the Win32 helpers used by PetStateMachine.
/// "HWND"s are Hyprland client addresses. Client list is cached briefly because the
/// state machine queries it every frame.
/// </summary>
internal static class NativeMethods
{
    private readonly record struct Client(long Address, Rectangle Bounds, bool Visible, bool Fullscreen, bool Floating, int FocusHistory, int Pid);

    private static readonly int CurrentPid = Environment.ProcessId;
    private static List<Client> _clients = new();
    private static long _clientsTicks = -100_000;

    private static List<Client> Clients()
    {
        // ~0.1 ms per IPC round trip: refresh every frame so a perched pet tracks dragged windows smoothly
        if (Environment.TickCount64 - _clientsTicks < 5) return _clients;
        _clientsTicks = Environment.TickCount64;
        using var doc = Hyprland.Query("clients");
        if (doc == null) return _clients;
        var list = new List<Client>();
        foreach (var c in doc.RootElement.EnumerateArray())
        {
            bool visible = c.TryGetProperty("visible", out var v)
                ? v.GetBoolean()
                : c.GetProperty("mapped").GetBoolean() && !c.GetProperty("hidden").GetBoolean();
            list.Add(new Client(
                Hyprland.ParseAddress(c.GetProperty("address").GetString()),
                Hyprland.RectOf(c),
                visible,
                c.GetProperty("fullscreen").GetInt32() != 0,
                c.GetProperty("floating").GetBoolean(),
                c.GetProperty("focusHistoryID").GetInt32(),
                c.GetProperty("pid").GetInt32()));
        }
        // Approximate Z-order: floating above tiled, then most recently focused first
        list.Sort((a, b) => a.Floating != b.Floating ? (a.Floating ? -1 : 1) : a.FocusHistory.CompareTo(b.FocusHistory));
        _clients = list;
        return list;
    }

    private static Client? Find(IntPtr hWnd)
    {
        long addr = hWnd.ToInt64();
        foreach (var c in Clients()) if (c.Address == addr) return c;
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

    public static bool IsForegroundFullscreen()
    {
        using var doc = Hyprland.Query("activewindow");
        if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("fullscreen", out var fs)) return false;
        // 1 = maximized, 2 = fullscreen, 3 = both
        return (fs.GetInt32() & 2) != 0 && doc.RootElement.GetProperty("pid").GetInt32() != CurrentPid;
    }

    public static Point? GetCursorPos()
    {
        using var doc = Hyprland.Query("cursorpos");
        if (doc == null) return null;
        return new Point(doc.RootElement.GetProperty("x").GetInt32(), doc.RootElement.GetProperty("y").GetInt32());
    }

    /// <summary>Topmost visible non-fullscreen window whose top edge is near her feet or the cursor (any row, unlike Win32).</summary>
    public static bool TryFindPerchWindow(int petCenterX, int petBottomY, int toleranceY, out IntPtr foundHwnd, out Rectangle foundBounds)
    {
        _clientsTicks = -100_000; // fresh snapshot for the drop decision
        // Top-row tiles sit right under the bar, so her feet (hanging below the cursor) can't reach their edge:
        // also accept a drop with the cursor (her collar) on the window's top edge.
        int? cursorY = GetCursorPos()?.Y;
        foreach (var c in Clients())
        {
            if (!c.Visible || c.Fullscreen || c.Pid == CurrentPid) continue;
            Rectangle r = c.Bounds;
            if (r.Width < 180 || r.Height < 100) continue;
            bool nearEdge = Math.Abs(petBottomY - r.Top) <= toleranceY
                            || (cursorY is int cy && Math.Abs(cy - r.Top) <= toleranceY);
            if (petCenterX >= r.Left + 24 && petCenterX <= r.Right - 24 && nearEdge)
            {
                foundHwnd = new IntPtr(c.Address);
                foundBounds = r;
                return true;
            }
        }
        foundHwnd = IntPtr.Zero;
        foundBounds = Rectangle.Empty;
        return false;
    }
}
