using System.Drawing;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace JiuguiPet;

/// <summary>Minimal Hyprland IPC client ($XDG_RUNTIME_DIR/hypr/$HYPRLAND_INSTANCE_SIGNATURE/.socket.sock).</summary>
internal static class Hyprland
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

    public static JsonDocument? Query(string command)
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

    public static Rectangle RectOf(JsonElement client)
    {
        JsonElement at = client.GetProperty("at"), size = client.GetProperty("size");
        return new Rectangle(at[0].GetInt32(), at[1].GetInt32(), size[0].GetInt32(), size[1].GetInt32());
    }

    public static long ParseAddress(string? hex) =>
        hex != null && hex.StartsWith("0x") ? Convert.ToInt64(hex[2..], 16) : 0;
}
