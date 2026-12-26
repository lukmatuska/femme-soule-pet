using System.Drawing;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace JiuguiPet;

/// <summary>Hyprland desktop via its IPC socket ($XDG_RUNTIME_DIR/hypr/$HYPRLAND_INSTANCE_SIGNATURE/.socket.sock).</summary>
internal sealed class HyprlandDesktop : IDesktop
{
    private static readonly string? SocketPath = ResolveSocketPath();

    public static bool IsAvailable => SocketPath != null;

    private static string? ResolveSocketPath()
    {
        string? sig = Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE");
        if (string.IsNullOrEmpty(sig)) return null;
        string runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? $"/run/user/{Environment.GetEnvironmentVariable("UID")}";
        foreach (string dir in new[] { Path.Combine(runtime, "hypr", sig), Path.Combine("/tmp/hypr", sig) })
        {
            string p = Path.Combine(dir, ".socket.sock");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    private static JsonDocument? Query(string command)
    {
        if (SocketPath == null) return null;
        try
        {
            using var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            s.Connect(new UnixDomainSocketEndPoint(SocketPath));
            s.Send(Encoding.UTF8.GetBytes("j/" + command));
            using var ms = new MemoryStream();
            var buf = new byte[16384];
            int n;
            while ((n = s.Receive(buf)) > 0) ms.Write(buf, 0, n);
            return JsonDocument.Parse(ms.ToArray());
        }
        catch
        {
            return null;
        }
    }

    public List<DesktopWindow> QueryWindows()
    {
        var list = new List<(DesktopWindow W, bool Floating, int Focus)>();
        using var doc = Query("clients");
        if (doc == null) return new();
        foreach (var c in doc.RootElement.EnumerateArray())
        {
            bool visible = c.TryGetProperty("visible", out var v)
                ? v.GetBoolean()
                : c.GetProperty("mapped").GetBoolean() && !c.GetProperty("hidden").GetBoolean();
            JsonElement at = c.GetProperty("at"), size = c.GetProperty("size");
            string? addr = c.GetProperty("address").GetString();
            list.Add((new DesktopWindow(
                    addr != null && addr.StartsWith("0x") ? Convert.ToInt64(addr[2..], 16) : 0,
                    new Rectangle(at[0].GetInt32(), at[1].GetInt32(), size[0].GetInt32(), size[1].GetInt32()),
                    visible,
                    c.GetProperty("fullscreen").GetInt32() != 0,
                    c.GetProperty("pid").GetInt32()),
                c.GetProperty("floating").GetBoolean(),
                c.GetProperty("focusHistoryID").GetInt32()));
        }
        // Approximate Z-order: floating above tiled, then most recently focused first
        list.Sort((a, b) => a.Floating != b.Floating ? (a.Floating ? -1 : 1) : a.Focus.CompareTo(b.Focus));
        return list.Select(t => t.W).ToList();
    }

    public List<DesktopMonitor> QueryMonitors()
    {
        var list = new List<(int Id, DesktopMonitor M)>();
        using var doc = Query("monitors");
        if (doc == null) return new();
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
            list.Add((m.GetProperty("id").GetInt32(), new DesktopMonitor(m.GetProperty("name").GetString() ?? "", b, wa, false)));
        }
        // Hyprland has no primary monitor: treat the lowest id as primary
        list.Sort((a, b) => a.Id.CompareTo(b.Id));
        return list.Select((t, i) => t.M with { Primary = i == 0 }).ToList();
    }

    public bool IsForegroundFullscreen()
    {
        using var doc = Query("activewindow");
        if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("fullscreen", out var fs)) return false;
        // 1 = maximized, 2 = fullscreen, 3 = both
        return (fs.GetInt32() & 2) != 0 && doc.RootElement.GetProperty("pid").GetInt32() != Environment.ProcessId;
    }

    public Point? GetCursorPos()
    {
        using var doc = Query("cursorpos");
        if (doc == null) return null;
        return new Point(doc.RootElement.GetProperty("x").GetInt32(), doc.RootElement.GetProperty("y").GetInt32());
    }
}
