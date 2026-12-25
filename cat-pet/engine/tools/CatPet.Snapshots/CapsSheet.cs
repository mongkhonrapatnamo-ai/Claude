// Snow on icons that are little pictures of their own: above on their very edge, below on the line it is laid on (HomeMark.Lie).
// Usage: dotnet run --project tools/CatPet.Snapshots -- --caps <out.png>
using CatPet.Engine;

static class CapsSheet
{
    /// <summary>Upper edges as they are found on such icons (dp from the left end, dp down).</summary>
    static readonly (string Name, (double X, double Y)[] Top)[] Things =
    [
        ("camera", [(0, 0), (7.2, -7.2), (15.5, -12.8), (25.8, -16.5), (35, -22.3), (41.3, -21), (46.5, -14.5), (52.7, -7.2)]),
        ("camera, own edge", [(0, 0), (2, -7), (6, -10.5), (32, -11.5), (34, -20), (37, -22.3), (41, -21.5), (43.5, -12), (49, -11), (52.7, -5)]),
        ("headphones", [(0, 0), (6.7, -4.8), (14.3, -8.6), (20, -14.3), (29.5, -17.1), (37, -15.2), (42.9, -9.5), (52.4, -5.7), (59.4, -7.6)]),
        ("tile", [(0, 0), (7.2, -1.9), (18.7, -8.6), (29.7, -13.3), (39.6, -8.6), (49.1, -2.9), (58.7, -1.9)]),
        ("phone", [(0, 0), (11.8, 3.8), (23, 3.8), (34.7, 0), (42.3, 2.9), (56.6, 8.6)]),
        ("ears", [(0, 0), (6, -16), (16, -6), (40, -6), (50, -16), (56, 0)]),
        ("round", [.. Enumerable.Range(0, 29).Select(i => (i * 2.0, -Math.Sqrt(Math.Max(0, 28 * 28 - (i * 2 - 28) * (i * 2 - 28)))))]),
        ("usual", [.. Enumerable.Range(0, 30).Select(i => (i * 2.0, HomeMark.FromBox(new RectD(0, 0, 58, 58), 20).TopAt(i * 2)))]),
    ];

    public static void Write(string file)
    {
        const double S = 5.25, Cell = 84, High = 92;
        var sheet = new Sheet((int)(Cell * Things.Length * S), (int)(High * 3 * S));
        sheet.Clear(0xFF2C4270u);
        for (int row = 0; row < 3; row++)
        {
            var w = new CatWorld(4, () => new DateTime(2026, 12, 25, 20, 0, 0)) { Scale = .8 };
            w.SetScreens([new ScreenArea(0, new RectD(0, 0, Cell * Things.Length, High), new RectD(0, 0, Cell * Things.Length, High))]);
            w.Snow.Style = row == 2 ? SnowStyle.Pixel : SnowStyle.Soft; w.Snow.Caps = SnowCaps.Front;
            var marks = Things.Select((q, k) =>
            {
                double wide = q.Top[^1].X, x0 = k * Cell + (Cell - wide) / 2, y0 = 42; int n = (int)Math.Round(wide / 2);
                float Edge(int i) { double x = i * wide / n; int j = 1; while (j < q.Top.Length - 1 && q.Top[j].X < x) j++; var (a, b) = (q.Top[j - 1], q.Top[j]); return (float)(y0 + a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X)); }
                float[] top = [.. Enumerable.Range(0, n + 1).Select(Edge)];
                return HomeMark.FromEdges(x0, wide / n, top, [.. top.Select(_ => (float)(y0 + 42))])!;
            }).ToList();
            w.SetSurfaces([.. marks.Select((m, k) => row > 0 ? m.ToSurface("m" + k) : new Surface("m" + k, SurfaceKind.Widget, m.X0, m.X1, m.Y0) { Edge = [.. m.Top.Select(y => (float)(y - m.Y0))] })]);
            w.Snow.On = true; w.Snow.Lay(); w.Step(1 / 60.0);
            int oy = (int)(row * High * S);
            foreach (var m in marks) for (int x = (int)(m.X0 * S); x < m.X1 * S; x++) sheet.Fill(x, oy + (int)(m.TopAt(x / S) * S), x + 1, oy + (int)(m.Y1 * S), 0xFFE8D9DFu);
            foreach (var b in w.Snow.Banks) if (!b.IsGround && Sprites.Snow(b, S) is { } sp) { var (px, py) = sp.DevicePosition(b.X, b.Y, S); sheet.Blit(sp.Pixels, sp.Width, sp.Height, px, py + oy); }
        }
        sheet.Save(file);
    }
}
