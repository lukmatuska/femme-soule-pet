using System.Drawing;
using System.Runtime.InteropServices;

namespace JiuguiPet;

/// <summary>
/// Any EWMH-compliant X11 window manager, through GDK's own Xlib connection.
/// X errors (windows vanishing mid-query) are swallowed with GDK error traps.
/// </summary>
internal sealed class X11Desktop : IDesktop
{
    private const string LibX11 = "libX11.so.6";
    private const string LibGdk = "libgdk-3.so.0";
    private const ulong XA_ATOM = 4, XA_CARDINAL = 6, XA_WINDOW = 33;
    private const int IsViewable = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int x, y, width, height, border_width, depth;
        public IntPtr visual;
        public ulong root;
        public int c_class, bit_gravity, win_gravity, backing_store;
        public ulong backing_planes, backing_pixel;
        public int save_under;
        public ulong colormap;
        public int map_installed, map_state;
        public long all_event_masks, your_event_mask, do_not_propagate_mask;
        public int override_redirect;
        public IntPtr screen;
    }

    [DllImport(LibX11)] private static extern ulong XDefaultRootWindow(IntPtr display);
    [DllImport(LibX11)] private static extern ulong XInternAtom(IntPtr display, string name, bool onlyIfExists);
    [DllImport(LibX11)]
    private static extern int XGetWindowProperty(IntPtr display, ulong w, ulong property, long offset, long length, bool delete,
        ulong reqType, out ulong actualType, out int actualFormat, out ulong nItems, out ulong bytesAfter, out IntPtr prop);
    [DllImport(LibX11)] private static extern int XFree(IntPtr data);
    [DllImport(LibX11)] private static extern int XGetWindowAttributes(IntPtr display, ulong w, out XWindowAttributes attributes);
    [DllImport(LibX11)]
    private static extern bool XTranslateCoordinates(IntPtr display, ulong src, ulong dest, int srcX, int srcY,
        out int destX, out int destY, out ulong child);
    [DllImport(LibX11)]
    private static extern bool XQueryPointer(IntPtr display, ulong w, out ulong root, out ulong child,
        out int rootX, out int rootY, out int winX, out int winY, out uint mask);

    [DllImport(LibGdk)] private static extern IntPtr gdk_x11_display_get_xdisplay(IntPtr gdkDisplay);
    [DllImport(LibGdk)] private static extern void gdk_x11_display_error_trap_push(IntPtr gdkDisplay);
    [DllImport(LibGdk)] private static extern void gdk_x11_display_error_trap_pop_ignored(IntPtr gdkDisplay);

    private readonly IntPtr _gdkDisplay;
    private readonly IntPtr _dpy;
    private readonly ulong _root;
    private readonly ulong _clientListStacking, _clientList, _activeWindow, _wmState, _stateHidden, _stateFullscreen,
        _wmWindowType, _typeDesktop, _typeDock, _frameExtents, _wmPid;

    public X11Desktop()
    {
        _gdkDisplay = Gdk.Display.Default.Handle;
        _dpy = gdk_x11_display_get_xdisplay(_gdkDisplay);
        _root = XDefaultRootWindow(_dpy);
        ulong A(string n) => XInternAtom(_dpy, n, false);
        _clientListStacking = A("_NET_CLIENT_LIST_STACKING");
        _clientList = A("_NET_CLIENT_LIST");
        _activeWindow = A("_NET_ACTIVE_WINDOW");
        _wmState = A("_NET_WM_STATE");
        _stateHidden = A("_NET_WM_STATE_HIDDEN");
        _stateFullscreen = A("_NET_WM_STATE_FULLSCREEN");
        _wmWindowType = A("_NET_WM_WINDOW_TYPE");
        _typeDesktop = A("_NET_WM_WINDOW_TYPE_DESKTOP");
        _typeDock = A("_NET_WM_WINDOW_TYPE_DOCK");
        _frameExtents = A("_NET_FRAME_EXTENTS");
        _wmPid = A("_NET_WM_PID");
    }

    /// <summary>Reads a format-32 property (Xlib hands those back as C longs, i.e. 8 bytes each on x86-64).</summary>
    private ulong[] GetProperty(ulong window, ulong property, ulong type)
    {
        if (XGetWindowProperty(_dpy, window, property, 0, 4096, false, type,
                out _, out int format, out ulong n, out _, out IntPtr data) != 0 || data == IntPtr.Zero)
            return Array.Empty<ulong>();
        try
        {
            if (format != 32) return Array.Empty<ulong>();
            var result = new ulong[n];
            for (int i = 0; i < (int)n; i++) result[i] = (ulong)Marshal.ReadInt64(data, i * IntPtr.Size);
            return result;
        }
        finally
        {
            XFree(data);
        }
    }

    private T Trapped<T>(Func<T> f)
    {
        gdk_x11_display_error_trap_push(_gdkDisplay);
        try { return f(); }
        finally { gdk_x11_display_error_trap_pop_ignored(_gdkDisplay); }
    }

    public List<DesktopWindow> QueryWindows() => Trapped(() =>
    {
        ulong[] ids = GetProperty(_root, _clientListStacking, XA_WINDOW);
        if (ids.Length == 0) ids = GetProperty(_root, _clientList, XA_WINDOW); // no stacking info: mapping order
        var list = new List<DesktopWindow>(ids.Length);
        for (int i = ids.Length - 1; i >= 0; i--) // stacking list is bottom-to-top
        {
            ulong w = ids[i];
            ulong[] types = GetProperty(w, _wmWindowType, XA_ATOM);
            if (types.Contains(_typeDesktop) || types.Contains(_typeDock)) continue;
            if (XGetWindowAttributes(_dpy, w, out var attr) == 0) continue;
            if (!XTranslateCoordinates(_dpy, w, _root, 0, 0, out int x, out int y, out _)) continue;
            ulong[] state = GetProperty(w, _wmState, XA_ATOM);
            ulong[] ext = GetProperty(w, _frameExtents, XA_CARDINAL); // left, right, top, bottom (title bar)
            int l = 0, r = 0, t = 0, b = 0;
            if (ext.Length == 4) (l, r, t, b) = ((int)ext[0], (int)ext[1], (int)ext[2], (int)ext[3]);
            ulong[] pid = GetProperty(w, _wmPid, XA_CARDINAL);
            list.Add(new DesktopWindow(
                (long)w,
                new Rectangle(x - l, y - t, attr.width + l + r, attr.height + t + b),
                attr.map_state == IsViewable && !state.Contains(_stateHidden),
                state.Contains(_stateFullscreen),
                pid.Length > 0 ? (int)pid[0] : 0));
        }
        return list;
    });

    public List<DesktopMonitor> QueryMonitors()
    {
        var display = Gdk.Display.Default;
        var list = new List<DesktopMonitor>();
        for (int i = 0; i < display.NMonitors; i++)
        {
            Gdk.Monitor m = display.GetMonitor(i);
            Gdk.Rectangle g = m.Geometry, wa = m.Workarea;
            list.Add(new DesktopMonitor(m.Model ?? $"Monitor {i + 1}",
                new Rectangle(g.X, g.Y, g.Width, g.Height),
                new Rectangle(wa.X, wa.Y, wa.Width, wa.Height),
                m.IsPrimary));
        }
        if (list.Count > 0 && !list.Any(m => m.Primary)) list[0] = list[0] with { Primary = true };
        return list;
    }

    public bool IsForegroundFullscreen() => Trapped(() =>
    {
        ulong[] active = GetProperty(_root, _activeWindow, XA_WINDOW);
        if (active.Length == 0 || active[0] == 0) return false;
        ulong[] pid = GetProperty(active[0], _wmPid, XA_CARDINAL);
        if (pid.Length > 0 && (int)pid[0] == Environment.ProcessId) return false;
        return GetProperty(active[0], _wmState, XA_ATOM).Contains(_stateFullscreen);
    });

    public Point? GetCursorPos() =>
        XQueryPointer(_dpy, _root, out _, out _, out int x, out int y, out _, out _, out _) ? new Point(x, y) : null;
}
