using System.Runtime.InteropServices;
using static CatPet.Host.Native;

namespace CatPet.Host;

/// <summary>Mouse input on a layered window, in screen (physical) pixels.</summary>
internal readonly record struct WindowMouse(uint Message, int ScreenX, int ScreenY, bool IsTouch);

/// <summary>
/// A borderless, always-on-top, per-pixel-alpha Win32 window that never takes focus. Pixels with alpha 0 let clicks
/// through to whatever is behind; with <c>clickThrough</c> the whole window does. Create and use it on the UI thread.
/// </summary>
internal sealed class LayeredWindow : IDisposable
{
    const string ClassName = "CatPet.Layered";
    static readonly WndProc Proc = WindowProc;     // kept alive for the life of the process
    static readonly Dictionary<IntPtr, LayeredWindow> Live = [];
    static bool _registered;
    static IntPtr _hand;

    public IntPtr Handle { get; private set; }
    public event Action<WindowMouse>? Mouse;
    public bool Visible { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }

    IntPtr _memDc, _bmp, _oldBmp, _bits;
    int _w, _h;
    readonly bool _clickThrough;

    public LayeredWindow(bool clickThrough, string title = "CatPet")
    {
        _clickThrough = clickThrough;
        using var dpi = DpiScope.PerMonitorV2();
        Register();
        int ex = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | (clickThrough ? WS_EX_TRANSPARENT : 0);
        Handle = CreateWindowExW(ex, ClassName, title, WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (Handle == IntPtr.Zero) throw new InvalidOperationException("CreateWindowEx failed: " + Marshal.GetLastWin32Error());
        Live[Handle] = this;
        var screen = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screen);
        ReleaseDC(IntPtr.Zero, screen);
    }

    static void Register()
    {
        if (_registered) return;
        _hand = LoadCursorW(IntPtr.Zero, new IntPtr(IDC_HAND));
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
            hInstance = GetModuleHandleW(null),
            lpszClassName = ClassName,
        };
        if (RegisterClassExW(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410 /* already exists */)
            throw new InvalidOperationException("RegisterClassEx failed: " + Marshal.GetLastWin32Error());
        _registered = true;
    }

    /// <summary>Shows premultiplied BGRA pixels with the top-left at (x, y) screen pixels.</summary>
    public unsafe void Update(ReadOnlySpan<uint> pixels, int w, int h, int x, int y, byte alpha = 255)
    {
        if (Handle == IntPtr.Zero || w <= 0 || h <= 0 || pixels.Length < w * h) return;
        using var dpi = DpiScope.PerMonitorV2();
        if (w != _w || h != _h || _bmp == IntPtr.Zero)
        {
            if (_bmp != IntPtr.Zero) { SelectObject(_memDc, _oldBmp); DeleteObject(_bmp); }
            var bi = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32,
            };
            _bmp = CreateDIBSection(_memDc, ref bi, 0, out _bits, IntPtr.Zero, 0);
            if (_bmp == IntPtr.Zero) return;
            _oldBmp = SelectObject(_memDc, _bmp);
            _w = w; _h = h;
        }
        pixels[..(w * h)].CopyTo(new Span<uint>((void*)_bits, w * h));
        var dst = new POINT(x, y);
        var size = new SIZE(w, h);
        var src = new POINT(0, 0);
        var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, _memDc, ref src, 0, ref blend, ULW_ALPHA);
        X = x; Y = y;
        if (!Visible) { ShowWindow(Handle, SW_SHOWNOACTIVATE); Visible = true; }
    }

    public void Hide()
    {
        if (!Visible || Handle == IntPtr.Zero) return;
        ShowWindow(Handle, SW_HIDE);
        Visible = false;
    }

    /// <summary>Puts the window back on top of other topmost windows (the taskbar likes to cover things).</summary>
    public void BringToTop()
    {
        if (Visible) SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    public void Capture() => SetCapture(Handle);
    public void Release() { if (GetCapture() == Handle) ReleaseCapture(); }

    static IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (!Live.TryGetValue(hwnd, out var w)) return DefWindowProcW(hwnd, msg, wParam, lParam);
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return new IntPtr(MA_NOACTIVATE);
            case WM_SETCURSOR when !w._clickThrough:
                SetCursor(_hand);
                return new IntPtr(1);
            case WM_MOUSEMOVE or WM_LBUTTONDOWN or WM_LBUTTONUP or WM_RBUTTONUP or WM_CAPTURECHANGED:
            {
                long lp = lParam.ToInt64();
                int cx = (short)(lp & 0xFFFF), cy = (short)((lp >> 16) & 0xFFFF);
                long extra = GetMessageExtraInfo().ToInt64();
                bool touch = (extra & 0xFFFFFF00) == 0xFF515700 && (extra & 0x80) != 0;
                try { w.Mouse?.Invoke(new WindowMouse(msg, w.X + cx, w.Y + cy, touch)); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                return IntPtr.Zero;
            }
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        Live.Remove(Handle);
        DestroyWindow(Handle);
        Handle = IntPtr.Zero;
        if (_bmp != IntPtr.Zero) { SelectObject(_memDc, _oldBmp); DeleteObject(_bmp); _bmp = IntPtr.Zero; }
        if (_memDc != IntPtr.Zero) { DeleteDC(_memDc); _memDc = IntPtr.Zero; }
    }
}
