using System.Drawing;

namespace JiuguiPet;

/// <summary>Linux stand-in for System.Windows.Forms.Screen, backed by <see cref="Desktop.Current"/> monitors.</summary>
internal sealed class Screen
{
    public string DeviceName { get; }
    public Rectangle Bounds { get; }
    public Rectangle WorkingArea { get; }
    public bool Primary { get; }

    private Screen(string name, Rectangle bounds, Rectangle workingArea, bool primary)
    {
        DeviceName = name;
        Bounds = bounds;
        WorkingArea = workingArea;
        Primary = primary;
    }

    private static Screen[] _cache = Array.Empty<Screen>();
    private static long _cacheTicks;

    public static Screen[] AllScreens
    {
        get
        {
            if (_cache.Length > 0 && Environment.TickCount64 - _cacheTicks < 2000) return _cache;
            var list = Desktop.Current.QueryMonitors()
                .Select(m => new Screen(m.Name, m.Bounds, m.WorkingArea, m.Primary)).ToList();
            if (list.Count == 0)
            {
                if (_cache.Length > 0) return _cache;
                var fallback = new Rectangle(0, 0, 1920, 1080);
                list.Add(new Screen("default", fallback, fallback, true));
            }
            _cache = list.ToArray();
            _cacheTicks = Environment.TickCount64;
            return _cache;
        }
    }

    public static Screen? PrimaryScreen => AllScreens.FirstOrDefault(s => s.Primary) ?? AllScreens[0];

    public static Screen FromPoint(Point p)
    {
        Screen[] all = AllScreens;
        return all.FirstOrDefault(s => s.Bounds.Contains(p))
            ?? all.MinBy(s => DistanceSq(s.Bounds, p))!;
    }

    public static Screen FromRectangle(Rectangle r)
    {
        Screen[] all = AllScreens;
        return all.MaxBy(s => { var i = Rectangle.Intersect(s.Bounds, r); return i.Width * (long)i.Height; }) is { } best
               && Rectangle.Intersect(best.Bounds, r) != Rectangle.Empty
            ? best
            : FromPoint(new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
    }

    private static long DistanceSq(Rectangle r, Point p)
    {
        long dx = Math.Max(Math.Max(r.Left - p.X, 0), p.X - r.Right);
        long dy = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
        return dx * dx + dy * dy;
    }
}
