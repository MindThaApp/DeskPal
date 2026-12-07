using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using SkiaSharp;
using Svg.Skia;

namespace DeskPal;

public sealed record LoopInfo(int Frames, int FrameMs, int[]? HoldMs)
{
    public int MsFor(int frame) => HoldMs is { } h && frame < h.Length ? h[frame] : FrameMs;
}

// Renders the tray SVG frames to icons once per loop and keeps them for the app's lifetime.
public sealed class TrayIcons : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private const int Size = 32;
    private readonly string _dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Tray");
    private readonly Dictionary<string, LoopInfo> _loops = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Icon[]> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Icon Icon, IntPtr Handle)> _owned = [];
    private readonly object _renderGate = new();
    private bool _disposed;
    private string _fill = "7FB3E8", _stroke = "5E93C8", _tintKey = "";

    // Bloop's body colours are authored in blue. They are re-tinted from the app accent and the taskbar theme
    // (the surface the icon sits on), so the icon reads on a light or a dark taskbar and follows the accent.
    private const string AuthoredFill = "#7FB3E8", AuthoredStroke = "#5E93C8";

    // Returns true when the accent or taskbar theme changed since the last call; frames are then re-rendered on demand.
    // Old icons stay alive until Dispose because the tray may still be showing one of them.
    public bool SyncTint()
    {
        lock (_renderGate)
        {
            if (_disposed) return false;
            var (r, g, b) = Appearance.AccentRgb();
            var lightBar = TaskbarIsLight();
            var key = $"{r:X2}{g:X2}{b:X2}{(lightBar ? 'L' : 'D')}";
            if (key == _tintKey) return false;
            _tintKey = key;
            var (h, s, _) = ToHsl(r, g, b);
            s = Math.Clamp(s, 0.45, 0.8);
            _fill = FromHsl(h, s, lightBar ? 0.60 : 0.72);
            _stroke = FromHsl(h, s, lightBar ? 0.36 : 0.54);
            _icons.Clear();
            return true;
        }
    }

    private static bool TaskbarIsLight()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    private static (double H, double S, double L) ToHsl(byte r8, byte g8, byte b8)
    {
        double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 1e-6) return (0.6, 0, l);
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h / 6, s, l);
    }

    private static string FromHsl(double h, double s, double l)
    {
        var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p = 2 * l - q;
        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        return $"{(int)Math.Round(Hue(p, q, h + 1.0 / 3) * 255):X2}{(int)Math.Round(Hue(p, q, h) * 255):X2}{(int)Math.Round(Hue(p, q, h - 1.0 / 3) * 255):X2}";
    }

    public TrayIcons()
    {
        try
        {
            var json = File.ReadAllText(Path.Combine(_dir, "manifest.json"));
            var parsed = JsonSerializer.Deserialize<Dictionary<string, Manifest>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (parsed is not null)
                foreach (var (name, m) in parsed)
                    _loops[name] = new LoopInfo(m.Frames, m.FrameMs, m.HoldMs);
        }
        catch (Exception ex) { Logger.Log("tray manifest failed: " + ex.Message); }
    }

    private sealed record Manifest(int Frames, int FrameMs, int[]? HoldMs);

    public IEnumerable<string> LoopNames => _loops.Keys;

    public LoopInfo? Info(string loop) => _loops.TryGetValue(loop, out var i) ? i : null;

    /// <summary>Pre-renders a loop's SVG frames (safe to call from a background thread).</summary>
    public void WarmLoop(string loop) => _ = Get(loop);

    public Icon[]? Get(string loop)
    {
        lock (_renderGate)
        {
            if (_disposed) return null;
            if (_tintKey.Length == 0) SyncTint();
            if (_icons.TryGetValue(loop, out var cached)) return cached;
            if (!_loops.TryGetValue(loop, out var info)) return null;
            var list = new List<Icon>();
            for (var n = 1; n <= info.Frames; n++)
            {
                var icon = Render(Path.Combine(_dir, $"{loop}-{n}.svg"));
                if (icon is null) return null;
                list.Add(icon);
            }
            return _icons[loop] = list.ToArray();
        }
    }

    private Icon? Render(string path)
    {
        try
        {
            using var svg = new SKSvg();
            var text = File.ReadAllText(path)
                .Replace(AuthoredFill, "#" + _fill, StringComparison.OrdinalIgnoreCase)
                .Replace(AuthoredStroke, "#" + _stroke, StringComparison.OrdinalIgnoreCase);
            if (svg.FromSvg(text) is not { } picture) return null;
            var cull = picture.CullRect;
            using var skBmp = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            using (var canvas = new SKCanvas(skBmp))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Scale(Size / cull.Width, Size / cull.Height);
                canvas.DrawPicture(picture);
            }
            using var bmp = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { Marshal.Copy(skBmp.Bytes, 0, data.Scan0, Size * Size * 4); }
            finally { bmp.UnlockBits(data); }
            var handle = bmp.GetHicon();
            var icon = Icon.FromHandle(handle);
            _owned.Add((icon, handle));
            return icon;
        }
        catch (Exception ex)
        {
            Logger.Log("tray frame render failed: " + ex.Message);
            return null;
        }
    }

    public void Dispose()
    {
        lock (_renderGate)
        {
            _disposed = true;
            foreach (var (icon, handle) in _owned)
            {
                icon.Dispose();
                DestroyIcon(handle);
            }
            _owned.Clear();
            _icons.Clear();
        }
    }
}
