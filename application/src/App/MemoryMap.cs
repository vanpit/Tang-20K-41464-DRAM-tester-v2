using System.Runtime.InteropServices;
using Avalonia.Media.Immutable;

namespace DramTester.App;

internal sealed class MemoryMap : Control, IDisposable
{
    readonly WriteableBitmap image = new(new(256, 256), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
    readonly int[] pixels = new int[65536];
    readonly Pen cross = new(Ink, 1), grid = new(new ImmutableSolidColorBrush(0x552E6078), 1);
    Snapshot data = new();
    int zoom = 1, originX, originY, hot = -1, first = -1, last = -1, startX, startY;
    Point? drag;
    bool select, retention;
    public int Channel = -1, Filter;
    public event Action<string, int, int>? ActionRequested;
    public event Action<string>? Hover;
    public MemoryMap(bool interactive = true)
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        ClipToBounds = true;
        Cursor = new(StandardCursorType.Cross);
        if (interactive)
        {
            string[] actions = ["Przetestuj adres", "Przetestuj wiersz", "Przetestuj kolumnę", "Przetestuj obszar", "Testuj w pętli", "Trigger dla adresu", "Kopiuj adres", "Szczegóły"];
            ContextMenu = new()
            {
                ItemsSource = actions.Select(s =>
                {
                    var item = new MenuItem { Header = s };
                    item.Click += (_, _) => { if (last >= 0) ActionRequested?.Invoke(s, first, last); };
                    return item;
                }).ToArray()
            };
        }
        ToolTip.SetShowDelay(this, 350);
        Update(data);
    }
    public void Dispose() => image.Dispose();
    int Count => 256 / zoom;
    Rect Area
    {
        get
        {
            double size = Math.Max(1, Math.Floor(Math.Min(Bounds.Width - 40, Bounds.Height - 32)));
            return new Rect(Math.Floor((Bounds.Width - size + 24) / 2), 24, size, size);
        }
    }
    public void Reset() { zoom = 1; originX = originY = 0; first = last = -1; InvalidateVisual(); }
    public void Update(Snapshot s, bool isRetention = false)
    {
        data = s; retention = isRetention; Repaint();
    }
    public void Repaint()
    {
        for (int i = 0; i < 65536; i++)
        {
            bool error = data.Masks[i] != 0;
            int k = error ? (retention ? 3 : data.Hits[i] > 1 ? 2 : data.Dropped > 0 || data.Hits[i] == 0 ? 4 : 1) : 0;
            if ((Filter != 0 && k != Filter) || (Channel >= 0 && (data.Masks[i] & (1 << Channel)) == 0)) k = 0;
            pixels[i] = unchecked((int)0xFF000000) | (k switch
            {
                1 => 0xFFB454,
                2 => 0xFF6969,
                3 => 0xB18BFF,
                4 => 0xFF91C4, // error known, occurrence count incomplete
                _ => !error && data.Verified[i] != 0 ? data.Completed[i]!=0 && data.MapComplete ? 0x12665F : 0x23505B : data.Written[i]!=0 ? 0x2F425D : 0x1B2F40
            });
        }
        if (data.State == DeviceState.Running && data.Masks[data.Address] == 0) pixels[data.Address] = unchecked((int)0xff59ebc4);
        using (var b = image.Lock()) Marshal.Copy(pixels, 0, b.Address, pixels.Length);
        InvalidateVisual();
    }
    int At(Point p)
    {
        var r = Area;
        if (!r.Contains(p)) return -1;
        return ((originY + Math.Min(Count - 1, (int)((p.Y - r.Y) * Count / r.Height))) << 8)
               + originX + Math.Min(Count - 1, (int)((p.X - r.X) * Count / r.Width));
    }
    string Describe(int a) => $"0x{a:X4}   Y {a >> 8:X2}   X {a & 255:X2}   " + (data.Masks[a] != 0 ?
        $"DQ {Convert.ToString(data.Masks[a], 2).PadLeft(4, '0')}   błędy: {(data.Dropped>0 ? $"≥{Math.Max(1,(int)data.Hits[a])} (niepełne)" : data.Hits[a] == 0 ? "≥1" : data.Hits[a] == 255 ? "≥255" : data.Hits[a])}" :
        data.Completed[a]!=0 && data.MapComplete ? "pełny zestaw, bez błędu" : data.Verified[a]!=0 ? "porównano • wynik częściowy" : data.Written[a]!=0 ? "tylko zapis" : "brak weryfikacji");
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (drag is Point d && !select)
        {
            originX = Math.Clamp(startX - (int)((p.X - d.X) * Count / Area.Width), 0, 256 - Count);
            originY = Math.Clamp(startY - (int)((p.Y - d.Y) * Count / Area.Width), 0, 256 - Count);
        }
        hot = At(p);
        if (hot >= 0)
        {
            if (drag != null && select) last = hot;
            var text = Describe(hot);
            ToolTip.SetTip(this, text); Hover?.Invoke(text);
        }
        InvalidateVisual();
    }
    protected override void OnPointerExited(PointerEventArgs e) { hot = -1; InvalidateVisual(); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this); int a = At(p); if (a < 0) return;
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            if (first < 0 || first == last) first = last = a; return;
        }
        if (e.ClickCount == 2) { Reset(); return; }
        first = last = a; startX = originX; startY = originY; drag = p;
        select = e.KeyModifiers.HasFlag(KeyModifiers.Shift) || zoom == 1;
        e.Pointer.Capture(this); InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { drag = null; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => drag = null;
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this); int a = At(p); if (a < 0) return;
        zoom = Math.Clamp(e.Delta.Y > 0 ? zoom * 2 : zoom / 2, 1, 32);
        originX = Math.Clamp((a & 255) - (int)((p.X - Area.X) * Count / Area.Width), 0, 256 - Count);
        originY = Math.Clamp((a >> 8) - (int)((p.Y - Area.Y) * Count / Area.Height), 0, 256 - Count);
        InvalidateVisual(); e.Handled = true;
    }
    public override void Render(DrawingContext dc)
    {
        var r = Area; double unit = r.Width / Count;
        dc.DrawImage(image, new Rect(originX, originY, Count, Count), r);
        for (int i = 0; i <= Count; i++)
        {
            double x = r.X + i * unit, y = r.Y + i * unit;
            if (i % (Count / 4) == 0)
            {
                int n = Math.Min(i, Count - 1);
                DrawText(dc, (originX + n).ToString("X2"), x, 0, align: TextAlignment.Center);
                DrawText(dc, (originY + n).ToString("X2"), r.X - 8, y - 8, align: TextAlignment.Right);
            }
            if (unit >= 8 || i % (Count / 8) == 0)
            {
                dc.DrawLine(grid, new(x, r.Y), new(x, r.Bottom));
                dc.DrawLine(grid, new(r.X, y), new(r.Right, y));
            }
        }
        using (dc.PushClip(r))
        {
            Point Pos(int a) => new(r.X + ((a & 255) - originX) * unit, r.Y + ((a >> 8) - originY) * unit);
            if (first >= 0)
            {
                var a = Pos(first); var b = Pos(last);
                dc.DrawRectangle(null, cross, new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + unit, Math.Abs(a.Y - b.Y) + unit));
            }
            if (hot >= 0)
            {
                var a = Pos(hot) + new Vector(unit / 2, unit / 2);
                dc.DrawLine(cross, new(r.X, a.Y), new(r.Right, a.Y));
                dc.DrawLine(cross, new(a.X, r.Y), new(a.X, r.Bottom));
            }
        }
    }
}
