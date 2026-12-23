using System.Collections;

namespace CatPet.Engine;

/// <summary>
/// The frames of one animation, kept small in memory: one byte per pixel with a colour table (whole cells of a big smooth pack would
/// take 50 MB), without the empty rows above and below. Reading a frame unpacks it into a new array; changing that array does not
/// change the animation, setting the frame does.
/// </summary>
public sealed class FrameList : IReadOnlyList<uint[]>
{
    /// <summary>Pixels From..From+(count-1) of a frame of Length pixels; the rest is empty. Colors = the colour table, or the pixels themselves when Index is null.</summary>
    readonly record struct Packed(int Length, int From, byte[]? Index, uint[] Colors);

    readonly List<Packed> _frames = [];

    public FrameList() { }
    public FrameList(IEnumerable<uint[]> frames) { foreach (var f in frames) Add(f); }

    public static implicit operator FrameList(List<uint[]> frames) => new(frames);

    public int Count => _frames.Count;

    /// <summary>The memory the frames take.</summary>
    internal long Bytes => _frames.Sum(f => (f.Index?.Length ?? 0) + (long)f.Colors.Length * sizeof(uint));

    public uint[] this[int i]
    {
        get => Read(i, null);
        set => _frames[i] = Pack(value);
    }

    public void Add(uint[] frame) => _frames.Add(Pack(frame));

    /// <summary>Unpacks a frame with every colour changed by <paramref name="recolor"/> (null = as it is).</summary>
    internal uint[] Read(int i, Func<uint, uint>? recolor)
    {
        var (length, from, index, colors) = _frames[i];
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

    static Packed Pack(uint[] px)
    {
        ArgumentNullException.ThrowIfNull(px);
        int from = 0, to = px.Length;
        while (from < to && px[from] == 0) from++;
        while (to > from && px[to - 1] == 0) to--;
        var table = new Dictionary<uint, byte>();
        var index = new byte[to - from];
        uint last = 0;
        byte b = 0;
        for (int k = 0; k < index.Length; k++)
        {
            uint c = px[from + k];
            if ((k == 0 || c != last) && !table.TryGetValue(c, out b))
            {
                if (table.Count == 256) return new(px.Length, from, null, px[from..to]);
                table[c] = b = (byte)table.Count;
            }
            last = c;
            index[k] = b;
        }
        return new(px.Length, from, index, [.. table.OrderBy(kv => kv.Value).Select(kv => kv.Key)]);
    }

    public IEnumerator<uint[]> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
