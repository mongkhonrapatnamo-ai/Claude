using System.Collections.Concurrent;
using Android.Content;
using CatPet.Engine;

namespace Mewander;

/// <summary>The cat models that come with the app (Assets/cats/&lt;id&gt;.auracat, the same files as on the computer).</summary>
static class Models
{
    public sealed record Entry(string Id, string En, string Th, string NameEn, string NameTh, int Picture)
    {
        public string Label => Lang.T(En, Th);
    }

    public static readonly Entry[] All =
    [
        new("saimai-smooth", "Saimai 3D", "สายไหม 3D", "Saimai", "สายไหม", Resource.Drawable.model_saimai),
        new("bualoy-smooth", "Bualoy 3D", "บัวลอย 3D", "Bualoy", "บัวลอย", Resource.Drawable.model_bualoy),
        new("kalamae-smooth", "Kalamae 3D", "กะละแม 3D", "Kalamae", "กะละแม", Resource.Drawable.model_kalamae),
        new("bualoy-3d", "Furry Bualoy", "บัวลอยขนฟู", "Bualoy", "บัวลอย", Resource.Drawable.model_furry),
        new("moji-ai", "Pixel cat", "แมวพิกเซล", "Cha Yen", "ชาเย็น", Resource.Drawable.model_pixel),
        new("bualoy-pixel", "Pixel Bualoy", "บัวลอยพิกเซล", "Bualoy", "บัวลอย", Resource.Drawable.model_bualoy_pixel),
    ];

    /// <summary>The one that was added to everybody's cats once.</summary>
    public static Entry Pixel => All.First(e => e.Id == "moji-ai");

    static readonly ConcurrentDictionary<string, Task<ModelPack>> Packs = new();

    /// <summary>Reads a model in the background (once).</summary>
    public static Task<ModelPack> Load(Context c, string id)
    {
        var assets = (c.ApplicationContext ?? c).Assets!;
        return Packs.GetOrAdd(id, key => Task.Run(() =>
        {
            using var file = assets.Open($"cats/{key}.auracat");
            using var all = new MemoryStream();
            file.CopyTo(all);
            all.Position = 0;
            var pack = ModelPack.LoadZip(all);
            pack.Prepare();             // so that putting on a hat does not hold up the screen
            return pack;
        }));
    }

    /// <summary>Puts the models these cats need into a world.</summary>
    public static async Task Ready(Context c, CatWorld w, IEnumerable<Pet> cats)
    {
        foreach (var id in cats.Select(p => p.Look.Model).Where(m => All.Any(e => e.Id == m)).Distinct().ToArray())
        {
            if (w.Models.Get(id) is not null) continue;
            var pack = await Load(c, id);
            if (w.Models.Get(id) is null) w.Models.Add(pack);
        }
    }

    /// <summary>A new cat of a model, in the model's own colours.</summary>
    public static Pet NewCat(Entry e) => new() { Look = new CatProfile { Model = e.Id, Name = Lang.T(e.NameEn, e.NameTh) } };
}
