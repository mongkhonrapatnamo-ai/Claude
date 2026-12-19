namespace CatPet.Engine;

/// <summary>A top-level window as a host sees it, front to back. Rect in world units.</summary>
/// <param name="Id">Stable id, e.g. the HWND in hex.</param>
/// <param name="Rect">Outer bounds (for Windows, DWMWA_EXTENDED_FRAME_BOUNDS).</param>
/// <param name="CanStandOn">False for windows that only hide others (maximised windows, the taskbar).</param>
public readonly record struct WindowInfo(string Id, RectD Rect, bool CanStandOn = true, SurfaceKind Kind = SurfaceKind.Window, int Monitor = 0);

/// <summary>Turns a front-to-back window list into the visible top edges cats can stand on.</summary>
public static class WindowEdges
{
    /// <summary>
    /// For each window that cats can stand on, cuts away the parts of its top edge covered by windows in front of it.
    /// The widest visible piece keeps the window's id (so cats ride it when the window moves); other pieces get "id#n".
    /// </summary>
    /// <param name="frontToBack">Windows in z-order, frontmost first (the order EnumWindows returns).</param>
    /// <param name="minWidth">Pieces narrower than this are dropped.</param>
    public static List<Surface> Visible(IReadOnlyList<WindowInfo> frontToBack, double minWidth = 60)
    {
        var result = new List<Surface>();
        for (int i = 0; i < frontToBack.Count; i++)
        {
            var w = frontToBack[i];
            if (!w.CanStandOn || w.Rect.Width < minWidth) continue;
            double y = w.Rect.Y0;
            var pieces = new List<(double X0, double X1)> { (w.Rect.X0, w.Rect.X1) };
            for (int j = 0; j < i && pieces.Count > 0; j++)
            {
                var o = frontToBack[j].Rect;
                // A window in front hides the edge if it overlaps the edge line (with a little slack above it).
                if (o.Y0 > y + 2 || o.Y1 < y - 2) continue;
                pieces = Subtract(pieces, o.X0, o.X1);
            }
            pieces.RemoveAll(p => p.X1 - p.X0 < minWidth);
            if (pieces.Count == 0) continue;
            int widest = 0;
            for (int k = 1; k < pieces.Count; k++)
                if (pieces[k].X1 - pieces[k].X0 > pieces[widest].X1 - pieces[widest].X0) widest = k;
            for (int k = 0; k < pieces.Count; k++)
                result.Add(new Surface(k == widest ? w.Id : $"{w.Id}#{k}", w.Kind, pieces[k].X0, pieces[k].X1, y, w.Monitor));
        }
        return result;
    }

    static List<(double X0, double X1)> Subtract(List<(double X0, double X1)> pieces, double a, double b)
    {
        var o = new List<(double, double)>(pieces.Count + 1);
        foreach (var (x0, x1) in pieces)
        {
            if (b <= x0 || a >= x1) { o.Add((x0, x1)); continue; }
            if (a > x0) o.Add((x0, a));
            if (b < x1) o.Add((b, x1));
        }
        return o;
    }
}
