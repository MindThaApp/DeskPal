using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace DeskPal;

// The capture run's own render of a window's content to a PNG (debug runs only), for when the display composes nothing (a locked
// screen) and the window cannot be copied from the screen. It draws the XAML tree with the XAML renderer; it sends no input.
internal static class QaSnapshot
{
    // Renders root to outPath (a PNG) and writes outPath + ".done" ("ok" or "error:<why>").
    public static async Task SaveAsync(FrameworkElement root, string outPath)
    {
        try
        {
            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(root);
            var w = rtb.PixelWidth;
            var h = rtb.PixelHeight;
            var pixels = (await rtb.GetPixelsAsync()).ToArray();
            if (w <= 0 || h <= 0 || pixels.Length < w * h * 4) return;

            var dark = root.ActualTheme == ElementTheme.Dark;
            try { File.WriteAllLines(outPath + ".contrast.txt", ContrastProbe.Run(root, pixels, w, h, dark ? 0x202020u : 0xF3F3F3u, Path.GetFileName(outPath) + "/app=" + root.ActualTheme)); } catch (Exception ex) { File.WriteAllText(outPath + ".contrast.txt", "PROBE ERROR " + ex.Message); }
            byte bg = dark ? (byte)0x20 : (byte)0xF3;
            for (var i = 0; i + 3 < pixels.Length; i += 4)
            {
                var a = pixels[i + 3];
                if (a < 255)
                {
                    var inv = 255 - a;
                    pixels[i] = (byte)Math.Min(255, pixels[i] + (bg * inv) / 255);
                    pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + (bg * inv) / 255);
                    pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + (bg * inv) / 255);
                    pixels[i + 3] = 255;
                }
            }

            using (var ms = new InMemoryRandomAccessStream())
            {
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ms);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)w, (uint)h, 96, 96, pixels);
                await encoder.FlushAsync();
                ms.Seek(0);
                using var outStream = File.Create(outPath);
                await ms.AsStreamForRead().CopyToAsync(outStream);
            }

            File.WriteAllText(outPath + ".done", "ok");
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(outPath + ".done", "error:" + ex.Message); } catch { }
        }
    }
}

