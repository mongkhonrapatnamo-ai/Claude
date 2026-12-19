using System.Runtime.InteropServices;
using CatPet.Engine;
using static CatPet.Host.Native;

namespace CatPet.Host;

/// <summary>A monitor in physical pixels.</summary>
internal sealed record MonitorData(IntPtr Handle, RECT Bounds, RECT Work, double Scale, bool Primary);

/// <summary>A window registered by the host app (a widget, the dock, the island) that cats can stand on.</summary>
internal sealed class HostSurface
{
    public required Func<IntPtr> Handle;
    public required SurfaceKind Kind;
    /// <summary>Optional: the standable rectangle in physical pixels; null = the window's frame.</summary>
    public Func<IntPtr, RECT?>? Rect;
    public string? Id;
}

/// <summary>
/// Reads monitors and top-level windows and turns them into world-unit screens and surfaces.
/// World units = physical pixels ÷ the primary monitor's scale (DIPs of the primary monitor).
/// </summary>
internal sealed class WindowScanner
{
    readonly uint _pid = (uint)Environment.ProcessId;
    readonly List<IntPtr> _z = [];
    readonly EnumWindowsProc _enum;

    public WindowScanner() => _enum = (h, _) => { _z.Add(h); return true; };

    public List<MonitorData> Monitors { get; private set; } = [];
    public double Scale { get; private set; } = 1;

    /// <summary>Re-reads the monitors; returns them as world-unit screen areas (primary first).</summary>
    public List<ScreenArea> ScanScreens()
    {
        using var dpi = DpiScope.PerMonitorV2();
        var list = new List<MonitorData>();
        MonitorEnumProc cb = (IntPtr h, IntPtr hdc, ref RECT rc, IntPtr d) =>
        {
            var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfoW(h, ref mi))
            {
                double s = 1;
                try { if (GetDpiForMonitor(h, 0, out uint dx, out _) == 0 && dx > 0) s = dx / 96.0; }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                list.Add(new MonitorData(h, mi.rcMonitor, mi.rcWork, s, (mi.dwFlags & 1) != 0));
            }
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        list.Sort((a, b) => b.Primary.CompareTo(a.Primary));
        if (list.Count > 0) { Monitors = list; Scale = list[0].Scale; }
        var screens = new List<ScreenArea>();
        for (int i = 0; i < Monitors.Count; i++)
            screens.Add(new ScreenArea(i, ToWorld(Monitors[i].Bounds), ToWorld(Monitors[i].Work)));
        return screens;
    }

    public RectD ToWorld(RECT r) => new(r.Left / Scale, r.Top / Scale, r.Right / Scale, r.Bottom / Scale);

    int MonitorIndex(IntPtr hwnd)
    {
        var m = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        for (int i = 0; i < Monitors.Count; i++) if (Monitors[i].Handle == m) return i;
        return 0;
    }

    /// <summary>
    /// Lists visible windows front to back and returns the top edges cats can stand on, with windows in front cut away.
    /// </summary>
    /// <param name="ignore">Our own cat, label and prop windows.</param>
    /// <param name="hosted">Host windows that cats stand on (they are also occluders in their z-order place).</param>
    /// <param name="climbWindows">False = only hosted surfaces, no ordinary app windows.</param>
    public List<Surface> ScanSurfaces(ICollection<IntPtr> ignore, IReadOnlyList<HostSurface> hosted, bool climbWindows)
    {
        using var dpi = DpiScope.PerMonitorV2();
        _z.Clear();
        EnumWindows(_enum, IntPtr.Zero);
        var hostedByHandle = new Dictionary<IntPtr, HostSurface>();
        foreach (var s in hosted)
        {
            var h = s.Handle();
            if (h != IntPtr.Zero) hostedByHandle[h] = s;
        }
        var infos = new List<WindowInfo>(_z.Count);
        foreach (var h in _z)
        {
            if (ignore.Contains(h) || !IsWindowVisible(h) || IsIconic(h)) continue;
            if (hostedByHandle.TryGetValue(h, out var hs))
            {
                RECT rr;
                if (hs.Rect?.Invoke(h) is RECT custom) rr = custom;
                else if (!FrameBounds(h, out rr)) continue;
                if (rr.Right - rr.Left < 20) continue;
                infos.Add(new WindowInfo(hs.Id ?? $"{hs.Kind.ToString().ToLowerInvariant()}:{h:x}", ToWorld(rr), true, hs.Kind, MonitorIndex(h)));
                continue;
            }
            if (IsCloaked(h)) continue;
            string cls = ClassName(h);
            if (cls is "Progman" or "WorkerW" or "#32768" or "tooltips_class32" or "SysShadow" or "Windows.UI.Core.CoreWindow"
                or "ForegroundStaging" or "MultitaskingViewFrame" or "XamlExplorerHostIslandWindow") continue;
            long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TRANSPARENT) != 0 && (ex & WS_EX_LAYERED) != 0) continue;   // click-through overlays
            if (!FrameBounds(h, out var r) || r.Right - r.Left < 100 || r.Bottom - r.Top < 50) continue;
            bool taskbar = cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
            GetWindowThreadProcessId(h, out uint pid);
            int mon = MonitorIndex(h);
            bool covers = mon < Monitors.Count && Covers(r, Monitors[mon].Bounds);
            bool stand = climbWindows && !taskbar && pid != _pid && !IsZoomed(h) && !covers
                         && (ex & WS_EX_TOOLWINDOW) == 0 && GetWindowTextLengthW(h) > 0;
            infos.Add(new WindowInfo($"win:{h:x}", ToWorld(r), stand, SurfaceKind.Window, mon));
        }
        var edges = WindowEdges.Visible(infos);
        var result = new List<Surface>(edges.Count);
        foreach (var e in edges)
        {
            if (e.Monitor >= Monitors.Count) continue;
            var work = ToWorld(Monitors[e.Monitor].Work);
            bool hostedEdge = e.Kind != SurfaceKind.Window;
            // A cat needs room above the edge, and an edge at or below the taskbar is just the ground.
            if (e.Y < work.Y0 + (hostedEdge ? 8 : 40) || e.Y > work.Y1 - 6) continue;
            var (x0, x1) = ClipToScreens(e.X0, e.X1, e.Y);
            if (x1 - x0 < 40) continue;
            result.Add(e with { X0 = x0, X1 = x1 });
        }
        return result;
    }

    static bool Covers(RECT r, RECT m) => r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;

    (double, double) ClipToScreens(double x0, double x1, double y)
    {
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var m in Monitors)
        {
            var b = ToWorld(m.Bounds);
            if (y < b.Y0 || y > b.Y1) continue;
            lo = Math.Min(lo, b.X0); hi = Math.Max(hi, b.X1);
        }
        return lo > hi ? (x0, x1) : (Math.Max(x0, lo), Math.Min(x1, hi));
    }

    /// <summary>True when a full-screen app, game, video or presentation is in front (cats should hide).</summary>
    public bool FullscreenInFront(ICollection<IntPtr> ignore)
    {
        try
        {
            if (SHQueryUserNotificationState(out int st) == 0 && st is 2 or 3 or 4) return true;
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }
        using var dpi = DpiScope.PerMonitorV2();
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || ignore.Contains(fg)) return false;
        string cls = ClassName(fg);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (!GetWindowRect(fg, out var r)) return false;
        int mon = MonitorIndex(fg);
        if (mon >= Monitors.Count) return false;
        long style = GetWindowLongPtr(fg, GWL_STYLE).ToInt64();
        return Covers(r, Monitors[mon].Bounds) && (style & WS_CAPTION) != WS_CAPTION;
    }
}
