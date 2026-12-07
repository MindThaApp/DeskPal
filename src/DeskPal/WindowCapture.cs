using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace DeskPal;

/// <summary>
/// Captures a PNG screenshot of Desk Pal's own window handle ONLY via Win32 <c>PrintWindow</c>.
/// Never captures the desktop, other windows, or the full screen.
/// </summary>
internal static class WindowCapture
{
    private const uint PwRenderFullContent = 0x00000002;
    private const uint BiRgb = 0;
    private const uint DibRgbColors = 0;
    private const int MaxDimension = 4096;

    public static async Task<byte[]?> CaptureWindowPngAsync(nint hWnd)
    {
        if (hWnd == 0) return null;

        var raw = CaptureBgraPixels(hWnd);
        if (raw is null) return null;

        try
        {
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                (uint)raw.Value.Width,
                (uint)raw.Value.Height,
                96,
                96,
                raw.Value.Pixels);
            await encoder.FlushAsync();

            if (stream.Size == 0 || stream.Size > Core.FeedbackPayloadBuilder.MaxScreenshotBytes)
            {
                return null;
            }

            stream.Seek(0);
            var bytes = new byte[stream.Size];
            var buffer = bytes.AsBuffer();
            await stream.ReadAsync(buffer, (uint)bytes.Length, InputStreamOptions.None);
            return bytes;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Log("window screenshot encode failed: " + ex.Message);
            return null;
        }
    }

    private static (int Width, int Height, byte[] Pixels)? CaptureBgraPixels(nint hWnd)
    {
        if (!GetWindowRect(hWnd, out var rect)) return null;

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension)
        {
            return null;
        }

        nint memDc = 0;
        nint hBitmap = 0;
        nint oldBitmap = 0;
        try
        {
            memDc = CreateCompatibleDC(0);
            if (memDc == 0) return null;

            var bmi = new BitmapInfoHeader
            {
                BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                BiWidth = width,
                BiHeight = -height, // Top-down DIB so rows match BitmapEncoder order.
                BiPlanes = 1,
                BiBitCount = 32,
                BiCompression = BiRgb,
            };

            hBitmap = CreateDIBSection(memDc, ref bmi, DibRgbColors, out var bits, 0, 0);
            if (hBitmap == 0 || bits == 0) return null;

            oldBitmap = SelectObject(memDc, hBitmap);
            if (oldBitmap == 0) return null;

            // PrintWindow on Desk Pal's own HWND only — never full screen.
            if (!PrintWindow(hWnd, memDc, PwRenderFullContent) && !PrintWindow(hWnd, memDc, 0))
            {
                return null;
            }

            var byteCount = checked(width * height * 4);
            var pixels = new byte[byteCount];
            Marshal.Copy(bits, pixels, 0, byteCount);
            return (width, height, pixels);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Log("window screenshot capture failed: " + ex.Message);
            return null;
        }
        finally
        {
            if (memDc != 0 && oldBitmap != 0) SelectObject(memDc, oldBitmap);
            if (hBitmap != 0) DeleteObject(hBitmap);
            if (memDc != 0) DeleteDC(memDc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hWnd, out Rect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(nint hWnd, nint hdcBlt, uint nFlags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(
        nint hdc,
        ref BitmapInfoHeader pbmi,
        uint iUsage,
        out nint ppvBits,
        nint hSection,
        uint dwOffset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint hdc, nint hgdiobj);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint hdc);
}
