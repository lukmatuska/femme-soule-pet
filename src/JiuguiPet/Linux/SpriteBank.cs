using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace JiuguiPet;

/// <summary>GTK/Cairo version of the embedded sprite + sound bank.</summary>
internal sealed class SpriteBank : IDisposable
{
    private readonly Dictionary<string, Gdk.Pixbuf> _frames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RectangleF> _opaqueBounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string FileName, int Size), Cairo.ImageSurface> _scaledCache = new();
    private readonly string? _pokeWavPath;
    private readonly string? _player;
    public SpriteManifest Manifest { get; }

    public SpriteBank()
    {
        Assembly asm = Assembly.GetExecutingAssembly();

        using (Stream manifestStream = asm.GetManifestResourceStream("sprites/manifest.json")
               ?? throw new InvalidOperationException("Embedded sprites/manifest.json not found."))
        {
            Manifest = JsonSerializer.Deserialize<SpriteManifest>(manifestStream)
                       ?? throw new InvalidOperationException("Failed to deserialize manifest.json.");
        }

        foreach (SpriteStateSpec state in Manifest.States.Values)
        {
            foreach (string fileName in state.Frames)
            {
                if (_frames.ContainsKey(fileName)) continue;
                using Stream imgStream = asm.GetManifestResourceStream($"sprites/{fileName}")
                    ?? throw new InvalidOperationException($"Embedded sprite sprites/{fileName} not found.");
                var pb = new Gdk.Pixbuf(imgStream);
                _frames[fileName] = pb;
                _opaqueBounds[fileName] = ComputeOpaqueBounds(pb);
            }
        }

        // Sound: dump the wav once to the runtime dir and play it with whichever CLI player exists
        _player = new[] { "pw-play", "paplay", "aplay" }.FirstOrDefault(OnPath);
        using Stream? wavStream = asm.GetManifestResourceStream("audio/poke.wav");
        if (wavStream != null && _player != null)
        {
            try
            {
                string dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath();
                _pokeWavPath = Path.Combine(dir, "jiuguipet-poke.wav");
                using var fs = File.Create(_pokeWavPath);
                wavStream.CopyTo(fs);
            }
            catch { _pokeWavPath = null; }
        }
    }

    private static bool OnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(d => File.Exists(Path.Combine(d, exe)));

    /// <summary>Normalized (0..1) bounding box of pixels with alpha &gt; 24, used as the click hit area.</summary>
    private static RectangleF ComputeOpaqueBounds(Gdk.Pixbuf pb)
    {
        if (!pb.HasAlpha || pb.NChannels != 4) return new RectangleF(0, 0, 1, 1);
        int w = pb.Width, h = pb.Height, stride = pb.Rowstride;
        var bytes = new byte[stride * (h - 1) + w * 4];
        Marshal.Copy(pb.Pixels, bytes, 0, bytes.Length);
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride + 3;
            for (int x = 0; x < w; x++)
            {
                if (bytes[row + x * 4] <= 24) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                maxY = y;
            }
        }
        if (maxX < 0) return RectangleF.Empty;
        return RectangleF.FromLTRB(minX / (float)w, minY / (float)h, (maxX + 1) / (float)w, (maxY + 1) / (float)h);
    }

    public SpriteStateSpec GetState(string stateName)
    {
        return Manifest.States.TryGetValue(stateName, out var spec)
            ? spec
            : Manifest.States["walk"];
    }

    private string FrameName(string stateName, int frameIndex)
    {
        SpriteStateSpec spec = GetState(stateName);
        return spec.Frames[Math.Abs(frameIndex) % spec.Frames.Count];
    }

    public RectangleF GetOpaqueBounds(string stateName, int frameIndex) => _opaqueBounds[FrameName(stateName, frameIndex)];

    /// <summary>Pre-scaled (once, high quality) Cairo surface of a frame at the given device-pixel size.</summary>
    public Cairo.ImageSurface GetScaledFrame(string stateName, int frameIndex, int targetSize)
    {
        string fname = FrameName(stateName, frameIndex);
        var key = (fname, targetSize);
        if (_scaledCache.TryGetValue(key, out var cached)) return cached;

        if (_scaledCache.Count > 140)
        {
            foreach (var old in _scaledCache.Values) old.Dispose();
            _scaledCache.Clear();
        }

        Gdk.Pixbuf src = _frames[fname];
        using Gdk.Pixbuf? scaled = src.Width == targetSize ? null : src.ScaleSimple(targetSize, targetSize, Gdk.InterpType.Hyper);
        var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, targetSize, targetSize);
        using (var cr = new Cairo.Context(surface))
        {
            Gdk.CairoHelper.SetSourcePixbuf(cr, scaled ?? src, 0, 0);
            cr.Paint();
        }
        _scaledCache[key] = surface;
        return surface;
    }

    public void PlayPokeSound()
    {
        if (_pokeWavPath == null || _player == null) return;
        try
        {
            using var p = Process.Start(_player, new[] { _pokeWavPath });
        }
        catch
        {
            // No audio is non-fatal
        }
    }

    public void Dispose()
    {
        foreach (var s in _scaledCache.Values) s.Dispose();
        _scaledCache.Clear();
        foreach (var pb in _frames.Values) pb.Dispose();
        _frames.Clear();
    }
}
