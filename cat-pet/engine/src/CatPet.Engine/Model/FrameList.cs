using System.Collections;

namespace CatPet.Engine;

/// <summary>
/// The frames of one animation, kept small in memory: one byte per pixel with a colour table (whole cells of a big smooth pack would
/// take 50 MB), without the empty rows above and below. Reading a frame unpacks it into a new array; changing that array does not
/// change the animation, setting the frame does.
/// </summary>
public sealed class FrameList : IReadOnlyList<uint[]>
{
    /// <summary>
    /// Pixels From..From+(count-1) of a frame of Length pixels; the rest is empty. Colors = the colour table with how many pixels have
    /// each (Uses), or the pixels themselves when Index is null.
    /// </summary>
    readonly record struct Packed(int Length, int From, byte[]? Index, uint[] Colors, int[] Uses);

    readonly List<Packed> _frames = [];

    public FrameList() { }
    public FrameList(IEnumerable<uint[]> frames) { foreach (var f in frames) Add(f); }

    public static implicit operator FrameList(List<uint[]> frames) => new(frames);

    public int Count => _frames.Count;

    /// <summary>The memory the frames take.</summary>
    internal long Bytes => _frames.Sum(f => (f.Index?.Length ?? 0) + (long)(f.Colors.Length + f.Uses.Length) * sizeof(uint));

    public uint[] this[int i]
    {
        get => Read(i, null);
        set { ArgumentNullException.ThrowIfNull(value); _frames[i] = Pack(value); }
    }

    public void Add(uint[] frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Add(frame.AsSpan());
    }

    /// <summary>Adds a frame without keeping the memory it is in, so that one buffer can serve for many.</summary>
    internal void Add(ReadOnlySpan<uint> frame) => _frames.Add(Pack(frame));

    /// <summary>The first and last column of frame i (<paramref name="width"/> wide) with something in it; last &lt; first when it is empty.</summary>
    internal (int First, int Last) Columns(int i, int width)
    {
        var f = _frames[i];
        int n = f.Index?.Length ?? f.Colors.Length, first = width, last = -1;
        var clear = f.Index is null ? null : Array.ConvertAll(f.Colors, c => c >> 24 == 0);
        for (int row = f.From / width; row * width < f.From + n; row++)
        {
            int start = Math.Max(row * width, f.From), end = Math.Min((row + 1) * width, f.From + n);
            bool Clear(int k) => clear is null ? f.Colors[k - f.From] >> 24 == 0 : clear[f.Index![k - f.From]];
            // Only what is outside the columns found so far matters.
            for (int k = start; k < end && k - row * width < first; k++) if (!Clear(k)) { first = k - row * width; break; }
            for (int k = end - 1; k >= start && k - row * width > last; k--) if (!Clear(k)) { last = k - row * width; break; }
        }
        return (first, last);
    }

    /// <summary>The first row of frame i (<paramref name="width"/> wide) with something in it; -1 when it is empty.</summary>
    internal int FirstRow(int i, int width) => _frames[i].Colors.Length == 0 ? -1 : _frames[i].From / width;

    /// <summary>The last row of frame i (<paramref name="width"/> wide) with something in it; -1 when it is empty.</summary>
    internal int LastRow(int i, int width) =>
        _frames[i] is { Colors.Length: > 0 } f ? (f.From + (f.Index?.Length ?? f.Colors.Length) - 1) / width : -1;

    /// <summary>Adds up how many pixels of all frames have each colour, without unpacking them.</summary>
    internal void AddUses(Dictionary<uint, long> into)
    {
        foreach (var f in _frames)
            if (f.Index is null) foreach (uint c in f.Colors) into[c] = into.GetValueOrDefault(c) + 1;
            else for (int k = 0; k < f.Colors.Length; k++) into[f.Colors[k]] = into.GetValueOrDefault(f.Colors[k]) + f.Uses[k];
    }

    /// <summary>Unpacks a frame with every colour changed by <paramref name="recolor"/> (null = as it is).</summary>
    internal uint[] Read(int i, Func<uint, uint>? recolor)
    {
        var (length, from, index, colors, _) = _frames[i];
        var px = new uint[length];
        if (index is null)
        {
            if (recolor is null) colors.CopyTo(px, from);
            else for (int k = 0; k < colors.Length; k++) px[from + k] = recolor(colors[k]);
            return px;
        }
        var table = recolor is null ? colors : Array.ConvertAll(colors, c => recolor(c));
        for (int k = 0; k < index.Length; k++) px[from + k] = table[index[k]];
        return px;
    }

    static Packed Pack(ReadOnlySpan<uint> px)
    {
        int from = 0, to = px.Length;
        while (from < to && px[from] == 0) from++;
        while (to > from && px[to - 1] == 0) to--;
        var table = new Dictionary<uint, byte>();
        var index = new byte[to - from];
        Span<int> uses = stackalloc int[256];
        uses.Clear();
        uint last = 0;
        byte b = 0;
        for (int k = 0; k < index.Length; k++)
        {
            uint c = px[from + k];
            if ((k == 0 || c != last) && !table.TryGetValue(c, out b))
            {
                if (table.Count == 256) return new(px.Length, from, null, px[from..to].ToArray(), []);
                table[c] = b = (byte)table.Count;
            }
            last = c;
            index[k] = b;
            uses[b]++;
        }
        var colors = new uint[table.Count];
        foreach (var (c, k) in table) colors[k] = c;
        return new(px.Length, from, index, colors, uses[..colors.Length].ToArray());
    }

    public IEnumerator<uint[]> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
