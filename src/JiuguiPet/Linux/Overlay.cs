using System.Drawing;
using System.Runtime.InteropServices;

namespace JiuguiPet;

internal static class LayerShell
{
    private const string Lib = "libgtk-layer-shell.so.0";
    public const int LayerOverlay = 3;
    public const int EdgeLeft = 0, EdgeRight = 1, EdgeTop = 2, EdgeBottom = 3;

    [DllImport(Lib)] public static extern bool gtk_layer_is_supported();
    [DllImport(Lib)] public static extern void gtk_layer_init_for_window(IntPtr window);
    [DllImport(Lib)] public static extern void gtk_layer_set_namespace(IntPtr window, string nameSpace);
    [DllImport(Lib)] public static extern void gtk_layer_set_layer(IntPtr window, int layer);
    [DllImport(Lib)] public static extern void gtk_layer_set_monitor(IntPtr window, IntPtr monitor);
    [DllImport(Lib)] public static extern void gtk_layer_set_anchor(IntPtr window, int edge, bool anchorToEdge);
    [DllImport(Lib)] public static extern void gtk_layer_set_exclusive_zone(IntPtr window, int exclusiveZone);
    [DllImport(Lib)] public static extern void gtk_layer_set_keyboard_mode(IntPtr window, int mode);
}

/// <summary>How pets get onto the screen: layer-shell overlays (Wayland) or one window per pet (X11).</summary>
internal interface IPetStage
{
    void Add(PetView pet);
    void Remove(PetView pet);
    /// <summary>Pixels, position or visibility changed; <paramref name="before"/> is the previous canvas rect.</summary>
    void Update(PetView pet, Rectangle before);
    void UpdateInput(IEnumerable<PetView> pets, bool clickThrough);
    void KeepOnTop();
}

/// <summary>Wayland (Hyprland): one <see cref="Overlay"/> per monitor, all pets painted into them.</summary>
internal sealed class LayerShellStage : IPetStage
{
    private readonly List<Overlay> _overlays = new();

    public LayerShellStage(PetController controller)
    {
        Gdk.Display display = Gdk.Display.Default;
        for (int i = 0; i < display.NMonitors; i++)
        {
            var ov = new Overlay(display.GetMonitor(i), controller);
            ov.ShowAll();
            _overlays.Add(ov);
        }
    }

    private void Damage(Rectangle r)
    {
        foreach (var ov in _overlays) ov.Damage(r);
    }

    public void Add(PetView pet) => Damage(pet.CanvasRect);
    public void Remove(PetView pet) => Damage(pet.CanvasRect);

    public void Update(PetView pet, Rectangle before)
    {
        Damage(before);
        Damage(pet.CanvasRect);
    }

    public void UpdateInput(IEnumerable<PetView> pets, bool clickThrough)
    {
        Rectangle[] hits = clickThrough
            ? Array.Empty<Rectangle>()
            : pets.Where(p => p.Visible).Select(p => p.HitRect).ToArray();
        foreach (var ov in _overlays) ov.UpdateInputRegion(hits);
    }

    public void KeepOnTop() { } // OVERLAY layer is always on top
}

/// <summary>
/// Transparent full-monitor layer-shell surface on the OVERLAY layer. Wayland clients cannot place their
/// own windows, so every pet is painted into these overlays; the input region is shrunk to the pets'
/// hit boxes so clicks everywhere else fall through to the desktop.
/// </summary>
internal sealed class Overlay : Gtk.Window
{
    private readonly PetController _controller;
    public Rectangle Geo { get; }
    private Rectangle[] _lastInput = Array.Empty<Rectangle>();
    private bool _inputInit;

    public Overlay(Gdk.Monitor monitor, PetController controller) : base(Gtk.WindowType.Toplevel)
    {
        _controller = controller;
        Gdk.Rectangle g = monitor.Geometry;
        Geo = new Rectangle(g.X, g.Y, g.Width, g.Height);

        Decorated = false;
        AppPaintable = true;
        Title = "Femme Soule Pet";
        if (Screen.RgbaVisual is { } rgba) Visual = rgba;

        LayerShell.gtk_layer_init_for_window(Handle);
        LayerShell.gtk_layer_set_namespace(Handle, "jiuguipet");
        LayerShell.gtk_layer_set_layer(Handle, LayerShell.LayerOverlay);
        LayerShell.gtk_layer_set_monitor(Handle, monitor.Handle);
        foreach (int edge in new[] { LayerShell.EdgeLeft, LayerShell.EdgeRight, LayerShell.EdgeTop, LayerShell.EdgeBottom })
            LayerShell.gtk_layer_set_anchor(Handle, edge, true);
        LayerShell.gtk_layer_set_exclusive_zone(Handle, -1); // cover bars too (side peek uses full bounds)
        LayerShell.gtk_layer_set_keyboard_mode(Handle, 0);

        AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask));
        Drawn += OnDrawn;
        ButtonPressEvent += (_, a) => _controller.OnButtonPress(ToGlobal(a.Event.X, a.Event.Y), a.Event, null);
        ButtonReleaseEvent += (_, a) => _controller.OnButtonRelease(ToGlobal(a.Event.X, a.Event.Y), a.Event.Button);
        MotionNotifyEvent += (_, a) => _controller.OnMotion(ToGlobal(a.Event.X, a.Event.Y));
        Mapped += (_, _) => UpdateInputRegion(Array.Empty<Rectangle>(), force: true);
    }

    public Point ToGlobal(double x, double y) => new(Geo.X + (int)Math.Round(x), Geo.Y + (int)Math.Round(y));

    private void OnDrawn(object o, Gtk.DrawnArgs args)
    {
        Cairo.Context cr = args.Cr;
        cr.Save();
        cr.Operator = Cairo.Operator.Source;
        cr.SetSourceRGBA(0, 0, 0, 0);
        cr.Paint();
        cr.Restore();
        foreach (PetView pet in _controller.AllPets)
        {
            if (pet.Visible && pet.CanvasRect.IntersectsWith(Geo))
                pet.Draw(cr, Geo.X, Geo.Y, ScaleFactor);
        }
        cr.Dispose();
        args.RetVal = true;
    }

    public void Damage(Rectangle globalRect)
    {
        Rectangle r = Rectangle.Intersect(globalRect, Geo);
        if (r.IsEmpty) return;
        QueueDrawArea(r.X - Geo.X, r.Y - Geo.Y, r.Width, r.Height);
    }

    /// <summary>Only the given (global) rects receive pointer input; empty = fully click-through.</summary>
    public void UpdateInputRegion(Rectangle[] globalRects, bool force = false)
    {
        Gdk.Window? win = Window;
        if (win == null) return;
        Rectangle[] local = globalRects
            .Select(r => Rectangle.Intersect(r, Geo))
            .Where(r => !r.IsEmpty)
            .Select(r => new Rectangle(r.X - Geo.X, r.Y - Geo.Y, r.Width, r.Height))
            .ToArray();
        if (!force && _inputInit && local.SequenceEqual(_lastInput)) return;
        _inputInit = true;
        _lastInput = local;
        using var region = new Cairo.Region();
        foreach (Rectangle r in local)
            region.UnionRectangle(new Cairo.RectangleInt { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height });
        win.InputShapeCombineRegion(region, 0, 0);
        // GDK only sends the input region on the next commit; an overlay without pets would never repaint
        QueueDrawArea(0, 0, 1, 1);
    }
}
