using System.Runtime.InteropServices;

namespace DramTester.App;

// Only the --demo --verify-ui --audit-layout process uses this. Send the
// per-monitor DPI notification to our own HWND, never alter Windows settings.
internal static class WindowCapture
{
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern nint SendMessageW(nint hwnd, uint msg, nuint wParam, ref NativeRect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, int[] info, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);

    static nint Handle(Window window) => window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("Brak HWND");

    public static void Resize(Window window, int width, int height, int dpi)
    {
        var monitor = window.Screens.Primary!.Bounds;
        var w = width * dpi / 96;
        var h = height * dpi / 96;
        int left = monitor.X + (monitor.Width - w) / 2, top = monitor.Y + (monitor.Height - h) / 2;
        var suggested = new NativeRect { Left = left, Top = top, Right = left + w, Bottom = top + h };
        SendMessageW(Handle(window), 0x02E0, (nuint)(dpi | dpi << 16), ref suggested); // WM_DPICHANGED
        window.Width = width;
        window.Height = height;
        // Also resize when the logical size did not change across scales.
        if (!SetWindowPos(Handle(window), 0, left, top, w, h, 0x14))
            throw new InvalidOperationException("SetWindowPos");
    }

    public static void Save(Window window, string path)
    {
        var hwnd = Handle(window);
        if (!GetClientRect(hwnd, out var r)) throw new InvalidOperationException("GetClientRect");
        int w = r.Right, h = r.Bottom;
        if (w != Math.Round(window.ClientSize.Width * window.RenderScaling) ||
            h != Math.Round(window.ClientSize.Height * window.RenderScaling))
            throw new InvalidOperationException($"Niezgodny rozmiar klienta {w}x{h}");
        var dc = CreateCompatibleDC(0);
        // Top-down 32-bit BI_RGB, restricted to this app's client area.
        var bitmap = CreateDIBSection(dc, [40, w, -h, 0x00200001, 0, 0, 0, 0, 0, 0], 0, out var pixels, 0, 0);
        var previous = SelectObject(dc, bitmap);
        try
        {
            if (pixels == 0 || !PrintWindow(hwnd, dc, 3)) throw new InvalidOperationException("PrintWindow");
            using var image = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, pixels, new PixelSize(w,h), new Vector(96,96), w*4);
            image.Save(path);
            if (Enumerable.Range(1, 100).Select(i => Marshal.ReadInt32(pixels, 4 * (i * (w * h / 101))) & 0xffffff).Distinct().Count() < 3)
                throw new InvalidOperationException("Pusty zrzut okna: " + path);
        }
        finally
        {
            SelectObject(dc, previous);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
}
