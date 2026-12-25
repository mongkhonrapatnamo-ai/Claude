// The harbour town by itself.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --town <out.png> <hour> <Clear|Snow|Rain|Blossom> [columns] [rows above the ground] [time] [pixels per block]
using System.Globalization;
using CatPet.Engine;

static class TownScene
{
    public static void Write(string file, string[] a)
    {
        double hour = double.Parse(a[0], CultureInfo.InvariantCulture); var weather = Enum.Parse<TownWeather>(a[1]);
        int N(int i, int d) => a.Length > i ? int.Parse(a[i]) : d;
        var town = new Town(N(2, 270), N(3, 553)) { Moon = Town.MoonAt(new DateTime(2026, 12, 25, 14, 0, 0)) };
        var w = System.Diagnostics.Stopwatch.StartNew();
        town.Set(hour, weather); double set = w.Elapsed.TotalMilliseconds; w.Restart();
        double at = N(4, 5); town.Step(at); double first = w.Elapsed.TotalMilliseconds; w.Restart();
        for (int i = 0; i < 40; i++) town.Step(at + 1 + i * .1);
        double step = w.Elapsed.TotalMilliseconds / 40; town.Step(at);
        int s = N(5, 1); var sheet = new Sheet(town.Columns * s, town.Rows * s);
        for (int y = 0; y < sheet.H; y++) for (int x = 0; x < sheet.W; x++) sheet.Px[y * sheet.W + x] = town.Pixels[y / s * town.Columns + x / s];
        sheet.Save(file);
        Console.WriteLine($"{file}: {town.Columns} x {town.Rows}, painted in {set:0} ms, a step {step:0.0} ms (first {first:0.0}), moon {town.Moon:0.00}");
    }
}
