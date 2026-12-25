namespace CatPet.Engine;

/// <summary>
/// How a page of the home screen looks, very roughly: the colours of what stands on it. It is enough to tell whether two pictures show the
/// same page, also when all pages have their icons in the same places. It is kept only while the pages are gone through.
/// </summary>
public sealed class HomeFace
{
    /// <summary>The size of a spot (dp), and how far two colours may be apart and still be the same.</summary>
    const double Spot = 6, Near = 54;
    readonly int _w, _h;
    readonly uint[] _color;
    readonly bool[] _on;
    readonly int _count;

    /// <param name="px">The page as it is, 0xAARRGGBB.</param>
    /// <param name="marks">What was found on it, without the lowest row: that is the same on all pages.</param>
    public HomeFace(uint[] px, int width, int height, double density, IEnumerable<HomeMark> marks)
    {
        (_w, _h) = ((int)(width / density / Spot), (int)(height / density / Spot));
        (_color, _on) = (new uint[_w * _h], new bool[_w * _h]);
        var all = marks.ToList();
        for (int j = 0; j < _h; j++)
            for (int i = 0; i < _w; i++)
            {
                double x = (i + .5) * Spot, y = (j + .5) * Spot;
                if (!all.Any(m => x > m.X0 + 2 && x < m.X1 - 2 && y > m.TopAt(x) + 2 && y < m.LowAt(x) - 2)) continue;
                _on[j * _w + i] = true; _count++;
                _color[j * _w + i] = Usual(px, width, height, density, i, j);
            }
    }

    /// <summary>The colour of a spot, all in all.</summary>
    static uint Usual(uint[] px, int width, int height, double density, int i, int j)
    {
        int r = 0, g = 0, b = 0, n = 0, size = Math.Max(1, (int)(Spot * density)), step = Math.Max(1, size / 5);
        for (int y = (int)(j * Spot * density), y1 = Math.Min(height, y + size); y < y1; y += step)
            for (int x = (int)(i * Spot * density), x1 = Math.Min(width, x + size); x < x1; x += step)
            {
                uint c = px[y * width + x];
                r += (int)(c >> 16 & 255); g += (int)(c >> 8 & 255); b += (int)(c & 255); n++;
            }
        return n == 0 ? 0 : (uint)(r / n << 16 | g / n << 8 | b / n);
    }

    static bool Alike(uint a, uint b) =>
        Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255)) <= Near;

    /// <summary>Whether a picture of the screen shows this page, by the places where something stands on it.</summary>
    public bool Shows(uint[] px, int width, int height, double density)
    {
        int other = 0;
        for (int j = 0; j < _h; j++)
            for (int i = 0; i < _w; i++)
                if (_on[j * _w + i] && !Alike(_color[j * _w + i], Usual(px, width, height, density, i, j))) other++;
        return other <= .22 * _count;
    }

    /// <summary>Whether it is the same page. A clock on it may have gone on, a number of messages may have changed.</summary>
    public bool IsLike(HomeFace o)
    {
        if (_w != o._w || _h != o._h) return false;
        if (_count == 0 || o._count == 0) return _count == o._count;
        int either = 0, other = 0;
        for (int i = 0; i < _on.Length; i++)
        {
            if (!_on[i] && !o._on[i]) continue;
            either++;
            if (_on[i] != o._on[i] || !Alike(_color[i], o._color[i])) other++;
        }
        return other < .22 * either;
    }
}

/// <summary>
/// Goes through the pages of a home screen while the user turns them. The number of the page in front is only what the fingers say, and a
/// swipe may have been too weak or gone beyond the end; what the page looks like tells which one it really is, and when all have been seen.
/// </summary>
public sealed class HomeTour
{
    readonly SortedDictionary<int, HomeFace> _faces = [];

    /// <summary>How many pages have been seen, and the last of them (-1 = none yet).</summary>
    public int Count => _faces.Count;
    public int Last => _faces.Count == 0 ? -1 : _faces.Keys.Last();
    public bool Has(int page) => _faces.ContainsKey(page);
    public HomeFace? Face(int page) => _faces.GetValueOrDefault(page);

    /// <summary>
    /// Which page it really is that looks like this, where page <paramref name="page"/> should be. Known: it was seen before. End: the user
    /// wanted to go on from the last page, and there is none.
    /// </summary>
    /// <param name="way">Where the fingers went last: less than 0 = back.</param>
    public (int Page, bool Known, bool End) Place(int page, int way, HomeFace face)
    {
        // Alike pages (such as empty ones) are most likely the one it should be.
        foreach (int q in _faces.Keys.OrderBy(q => Math.Abs(q - page)))
            if (_faces[q].IsLike(face)) return (q, true, page > Last);
        if (!_faces.ContainsKey(page)) return (page, false, false);
        // The page was turned, but the fingers did not seem to do so.
        int next = page;
        while (next >= 0 && _faces.ContainsKey(next)) next += way < 0 ? -1 : 1;
        return (next < 0 ? Last + 1 : next, false, false);
    }

    public void Add(int page, HomeFace face) => _faces[page] = face;
}
