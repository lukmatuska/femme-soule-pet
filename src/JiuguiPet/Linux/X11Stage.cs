using System.Drawing;

namespace JiuguiPet;

/// <summary>
/// X11: one override-redirect window per pet, moved every frame (the Win32 design). The window is shaped
/// from the pet's own alpha, so clicks outside her silhouette fall through. With a compositor the window
/// is ARGB (smooth edges, opacity works); without one the bounding shape cuts her out with hard edges.
/// </summary>
internal sealed class X11Stage : IPetStage
{
    private readonly PetController _controller;
    private readonly Dictionary<PetView, X11PetWindow> _windows = new();
    private bool _clickThrough;

    public X11Stage(PetController controller) => _controller = controller;

    public void Add(PetView pet)
    {
        var win = new X11PetWindow(pet, _controller);
        _windows[pet] = win;
        win.Render(_clickThrough);
    }

    public void Remove(PetView pet)
    {
        if (_windows.Remove(pet, out var win)) win.Destroy();
    }

    public void Update(PetView pet, Rectangle before)
    {
        if (_windows.TryGetValue(pet, out var win)) win.Render(_clickThrough);
    }

    public void UpdateInput(IEnumerable<PetView> pets, bool clickThrough)
    {
        if (clickThrough == _clickThrough) return;
        _clickThrough = clickThrough;
        foreach (var win in _windows.Values) win.Render(clickThrough);
    }

    public void KeepOnTop()
    {
        // Override-redirect windows are not kept above by the WM: re-raise like Win32's HWND_TOPMOST keep-alive
        foreach (var win in _windows.Values)
            if (win.Visible) win.Window?.Raise();
    }
}

internal sealed class X11PetWindow : Gtk.Window
{
    private readonly PetView _pet;
    private readonly bool _composited;
    private Cairo.ImageSurface? _canvas;

    public X11PetWindow(PetView pet, PetController controller) : base(Gtk.WindowType.Popup)
    {
        _pet = pet;
        Decorated = false;
        AppPaintable = true;
        AcceptFocus = false;
        Title = "Femme Soule Pet";
        _composited = Screen.IsComposited;
        if (_composited && Screen.RgbaVisual is { } rgba) Visual = rgba;

        AddEvents((int)(Gdk.EventMask.ButtonPressMask | Gdk.EventMask.ButtonReleaseMask | Gdk.EventMask.PointerMotionMask));
        Drawn += OnDrawn;
        ButtonPressEvent += (_, a) => controller.OnButtonPress(Root(a.Event.XRoot, a.Event.YRoot), a.Event, _pet);
        ButtonReleaseEvent += (_, a) => controller.OnButtonRelease(Root(a.Event.XRoot, a.Event.YRoot), a.Event.Button);
        MotionNotifyEvent += (_, a) => controller.OnMotion(Root(a.Event.XRoot, a.Event.YRoot));
    }

    private static Point Root(double x, double y) => new((int)Math.Round(x), (int)Math.Round(y));

    public void Render(bool clickThrough)
    {
        if (!_pet.Visible)
        {
            if (Visible) Hide();
            return;
        }

        Rectangle r = _pet.CanvasRect;
        if (_canvas == null || _canvas.Width != r.Width)
        {
            _canvas?.Dispose();
            _canvas = new Cairo.ImageSurface(Cairo.Format.Argb32, r.Width, r.Height);
            Resize(r.Width, r.Height);
        }

        using (var cr = new Cairo.Context(_canvas))
        {
            cr.Operator = Cairo.Operator.Clear;
            cr.Paint();
            cr.Operator = Cairo.Operator.Over;
            // Full alpha here: the shape/input regions keep only >50% opaque pixels, so a faded pet would vanish
            _pet.Draw(cr, r.X, r.Y, 1, applyOpacity: false);
        }
        Opacity = _composited ? _pet.Opacity : 1.0;

        Move(r.X, r.Y);
        if (!Visible) ShowAll();

        Gdk.Window? win = Window;
        if (win != null)
        {
            using Cairo.Region silhouette = Gdk.CairoHelper.RegionCreateFromSurface(_canvas);
            if (!_composited) win.ShapeCombineRegion(silhouette, 0, 0);
            using var empty = new Cairo.Region();
            win.InputShapeCombineRegion(clickThrough ? empty : silhouette, 0, 0);
        }
        QueueDraw();
    }

    private void OnDrawn(object o, Gtk.DrawnArgs args)
    {
        Cairo.Context cr = args.Cr;
        if (_canvas != null)
        {
            cr.Operator = Cairo.Operator.Source;
            cr.SetSourceSurface(_canvas, 0, 0);
            cr.Paint();
        }
        cr.Dispose();
        args.RetVal = true;
    }

    protected override void OnDestroyed()
    {
        _canvas?.Dispose();
        _canvas = null;
        base.OnDestroyed();
    }
}
