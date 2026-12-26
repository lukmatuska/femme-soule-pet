using System.Diagnostics;
using System.Drawing;

namespace JiuguiPet;

/// <summary>
/// One pet on Linux: owns its brain, computes the same canvas layout/transforms as the Win32 PetWindow,
/// and draws itself onto whichever monitor overlay it overlaps. Coordinates are global logical pixels.
/// </summary>
internal sealed class PetView
{
    private readonly SpriteBank _sprites;
    private readonly PetSettings _settings;
    public PetStateMachine Brain { get; }
    public bool Visible { get; set; } = true;

    private readonly Stopwatch _stepClock = Stopwatch.StartNew();
    private long _lastStepTicks;

    // Layout of the current frame (canvas-local), recomputed after every tick
    private int _spriteOffsetX, _spriteOffsetY;
    private float _pivotX, _pivotY;
    public Rectangle CanvasRect { get; private set; }
    public Rectangle HitRect { get; private set; }
    private object? _lastSignature;

    private bool _mouseDown;
    private bool _dragStarted;
    private bool _suppressNextPoke;
    private Point _downPt;

    private int CanvasSize => (int)Math.Ceiling(Brain.PetSize * 1.40);
    private int PadSide => (CanvasSize - Brain.PetSize) / 2;
    private int PadTop => CanvasSize - Brain.PetSize;

    public PetView(SpriteBank sprites, PetSettings settings, Screen screen, bool isClone = false, int? sizeOverride = null)
    {
        _sprites = sprites;
        _settings = settings;
        Brain = new PetStateMachine(sprites, settings, screen, isClone, sizeOverride);
        ResetClock();
        UpdateLayout();
    }

    public void ResetClock() => _lastStepTicks = _stepClock.ElapsedTicks;

    /// <summary>Advances the simulation; returns true when the pet needs repainting.</summary>
    public bool Step(Point cursor)
    {
        long now = _stepClock.ElapsedTicks;
        float dtSec = (float)(now - _lastStepTicks) / Stopwatch.Frequency;
        if (dtSec < 0.002f) return false;
        _lastStepTicks = now;
        Brain.Tick(dtSec, cursor);
        return UpdateLayout();
    }

    /// <summary>Recomputes canvas placement; returns true if anything visible changed.</summary>
    public bool UpdateLayout()
    {
        SpriteStateSpec spec = _sprites.GetState(Brain.State);
        int cSize = CanvasSize;
        int pSize = Brain.PetSize;

        if (spec.Anchor == "center")
        {
            _spriteOffsetX = PadSide;
            _spriteOffsetY = PadSide;
            _pivotX = _spriteOffsetX + pSize * 0.50f;
            _pivotY = _spriteOffsetY + pSize * 0.16f;
        }
        else if (spec.Anchor == "right")
        {
            _spriteOffsetX = Brain.FacingRight ? 0 : (cSize - pSize);
            _spriteOffsetY = PadSide;
            _pivotX = Brain.FacingRight ? 0 : cSize;
            _pivotY = _spriteOffsetY + pSize * 0.50f;
        }
        else
        {
            _spriteOffsetX = PadSide;
            _spriteOffsetY = PadTop;
            _pivotX = _spriteOffsetX + pSize * 0.50f;
            _pivotY = cSize;
        }

        var winPos = new Point(
            (int)MathF.Round(Brain.X - _spriteOffsetX),
            (int)MathF.Round(Brain.Y - _spriteOffsetY));
        CanvasRect = new Rectangle(winPos, new Size(cSize, cSize));

        // Click area = opaque bbox of the current frame (mirrored when facing right)
        RectangleF b = _sprites.GetOpaqueBounds(Brain.State, Brain.FrameIndex);
        float bx = Brain.FacingRight ? 1f - b.Right : b.Left;
        var hit = new Rectangle(
            (int)(winPos.X + _spriteOffsetX + Brain.VisualOffsetX + bx * pSize),
            (int)(winPos.Y + _spriteOffsetY + Brain.VisualOffsetY + b.Top * pSize),
            (int)Math.Ceiling(b.Width * pSize),
            (int)Math.Ceiling(b.Height * pSize));
        hit.Inflate(4, 4);
        HitRect = Rectangle.Intersect(hit, CanvasRect);

        var sig = (Brain.State, Brain.FrameIndex, Brain.FacingRight, pSize, _settings.Opacity, winPos,
                   Brain.VisualRotationDeg, Brain.VisualSkewX, Brain.VisualScaleX, Brain.VisualScaleY,
                   Brain.VisualOffsetX, Brain.VisualOffsetY);
        bool changed = Brain.Particles.Count > 0 || !sig.Equals(_lastSignature);
        _lastSignature = sig;
        return changed;
    }

    public double Opacity => _settings.Opacity / 255.0;

    /// <param name="applyOpacity">false when the caller applies <see cref="Opacity"/> to the whole window instead</param>
    public void Draw(Cairo.Context cr, int monX, int monY, int scaleFactor, bool applyOpacity = true)
    {
        if (!Visible) return;
        int cSize = CanvasSize;
        int pSize = Brain.PetSize;
        double opacity = applyOpacity ? Opacity : 1.0;
        SpriteStateSpec spec = _sprites.GetState(Brain.State);

        cr.Save();
        cr.Translate(CanvasRect.X - monX, CanvasRect.Y - monY);
        cr.Rectangle(0, 0, cSize, cSize);
        cr.Clip();

        Cairo.ImageSurface frame = _sprites.GetScaledFrame(Brain.State, Brain.FrameIndex, pSize * scaleFactor);
        bool needsTransform = Brain.FacingRight
            || MathF.Abs(Brain.VisualSkewX) > 0.0005f
            || MathF.Abs(Brain.VisualRotationDeg) > 0.05f
            || MathF.Abs(Brain.VisualScaleX - 1f) > 0.001f
            || MathF.Abs(Brain.VisualScaleY - 1f) > 0.001f;
        float yTuck = spec.Anchor == "bottom" ? 1f : 0f;

        cr.Save();
        if (!needsTransform)
        {
            cr.Translate(MathF.Round(_spriteOffsetX + Brain.VisualOffsetX),
                         MathF.Round(_spriteOffsetY + Brain.VisualOffsetY + yTuck));
        }
        else
        {
            // Same order as the GDI+ path: translate -> shear -> rotate -> scale/mirror
            cr.Translate(_pivotX + Brain.VisualOffsetX, _pivotY + Brain.VisualOffsetY);
            if (MathF.Abs(Brain.VisualSkewX) > 0.0005f)
                cr.Transform(new Cairo.Matrix(1, 0, Brain.VisualSkewX, 1, 0, 0));
            if (MathF.Abs(Brain.VisualRotationDeg) > 0.05f)
                cr.Rotate(Brain.VisualRotationDeg * Math.PI / 180.0);
            float sx = Brain.VisualScaleX * (Brain.FacingRight ? -1f : 1f);
            cr.Scale(sx, Brain.VisualScaleY);
            float drawX = Brain.FacingRight
                ? -(_spriteOffsetX + pSize - _pivotX)
                : (_spriteOffsetX - _pivotX);
            cr.Translate(drawX, (_spriteOffsetY - _pivotY) + yTuck);
        }
        if (scaleFactor != 1) cr.Scale(1.0 / scaleFactor, 1.0 / scaleFactor);
        cr.SetSourceSurface(frame, 0, 0);
        cr.PaintWithAlpha(opacity);
        cr.Restore();

        if (Brain.Particles.Count > 0)
        {
            double fontSize = Math.Max(11f, pSize * 0.085f);
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Bold);
            cr.SetFontSize(fontSize);
            foreach (FloatingParticle p in Brain.Particles)
            {
                float t = p.Age / p.Lifetime;
                float alpha = t < 0.25f ? (t / 0.25f) : (1f - (t - 0.25f) / 0.75f);
                double a = Math.Clamp(alpha * 235, 0, 255) / 255.0 * opacity;
                if (a <= 0.01) continue;
                double px = _spriteOffsetX + p.X;
                double py = _spriteOffsetY + p.Y + fontSize; // GDI draws from the top-left, Cairo from the baseline
                cr.SetSourceRGBA(18 / 255.0, 20 / 255.0, 28 / 255.0, a);
                cr.MoveTo(px + 1.5, py + 1.5); cr.ShowText(p.Text);
                cr.MoveTo(px - 1, py - 1); cr.ShowText(p.Text);
                cr.SetSourceRGBA(232 / 255.0, 236 / 255.0, 248 / 255.0, a);
                cr.MoveTo(px, py); cr.ShowText(p.Text);
            }
        }
        cr.Restore();
    }

    // ---- Input (global logical coordinates) ----

    public void OnLeftPress(Point p, bool isDoubleClick)
    {
        if (isDoubleClick)
        {
            // GTK: press, release, press, 2BUTTON_PRESS, release -> swallow the second release's poke
            _suppressNextPoke = true;
            if (!_dragStarted) Brain.OnPetHead();
            return;
        }
        _mouseDown = true;
        _dragStarted = false;
        _downPt = p;
    }

    public void OnMotion(Point cur)
    {
        if (!_mouseDown) return;
        if (!_dragStarted)
        {
            float dx = cur.X - _downPt.X;
            float dy = cur.Y - _downPt.Y;
            if (MathF.Sqrt(dx * dx + dy * dy) > 5f)
            {
                _dragStarted = true;
                Brain.BeginDrag(cur);
            }
        }
        if (_dragStarted) Brain.UpdateDragTarget(cur);
    }

    public void OnLeftRelease(Point p)
    {
        if (!_mouseDown) return;
        _mouseDown = false;
        if (_dragStarted)
        {
            _dragStarted = false;
            Brain.EndDrag(p);
        }
        else if (_suppressNextPoke)
        {
            _suppressNextPoke = false;
        }
        else
        {
            if (_settings.SoundEnabled) _sprites.PlayPokeSound();
            Brain.OnPoke();
        }
    }
}
