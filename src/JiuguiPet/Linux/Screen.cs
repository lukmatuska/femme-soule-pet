using System.Drawing;

namespace JiuguiPet;

/// <summary>Linux stand-in for System.Windows.Forms.Screen, backed by Hyprland monitors (logical pixels).</summary>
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
            var list = new List<(int Id, Screen S)>();
            using (var doc = Hyprland.Query("monitors"))
            {
                if (doc != null)
                {
                    foreach (var m in doc.RootElement.EnumerateArray())
                    {
                        if (m.TryGetProperty("disabled", out var dis) && dis.GetBoolean()) continue;
                        double scale = m.GetProperty("scale").GetDouble();
                        int w = (int)Math.Round(m.GetProperty("width").GetInt32() / scale);
                        int h = (int)Math.Round(m.GetProperty("height").GetInt32() / scale);
                        if (m.GetProperty("transform").GetInt32() % 2 == 1) (w, h) = (h, w);
                        var b = new Rectangle(m.GetProperty("x").GetInt32(), m.GetProperty("y").GetInt32(), w, h);
                        // reserved = [left, top, right, bottom] taken by bars (exclusive zones)
                        var r = m.GetProperty("reserved");
                        var wa = Rectangle.FromLTRB(b.Left + r[0].GetInt32(), b.Top + r[1].GetInt32(),
                                                    b.Right - r[2].GetInt32(), b.Bottom - r[3].GetInt32());
                        list.Add((m.GetProperty("id").GetInt32(), new Screen(m.GetProperty("name").GetString() ?? "", b, wa, false)));
                    }
                }
            }
            if (list.Count == 0)
            {
                if (_cache.Length > 0) return _cache;
                list.Add((0, new Screen("default", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080), true)));
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            _cache = list.Select((t, i) => i == 0 ? new Screen(t.S.DeviceName, t.S.Bounds, t.S.WorkingArea, true) : t.S).ToArray();
            _cacheTicks = Environment.TickCount64;
            return _cache;
        }
    }

    public static Screen? PrimaryScreen => AllScreens[0];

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
