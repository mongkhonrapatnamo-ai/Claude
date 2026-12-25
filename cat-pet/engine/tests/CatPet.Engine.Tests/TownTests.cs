using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class TownTests
{
    static Town At(double hour, TownWeather weather, double time = 40, int columns = 270, int above = 553)
    {
        var t = new Town(columns, above) { Moon = .4 };
        t.Set(hour, weather);
        t.Step(time);
        return t;
    }
    static double Light(uint p) => ((p >> 16 & 255) * .3 + (p >> 8 & 255) * .59 + (p & 255) * .11) / 255;
    static double Light(Town t) => t.Pixels.Average(Light);

    [Theory]
    [InlineData(270, 553), InlineData(360, 732), InlineData(780, 318), InlineData(40, 90)]
    public void Fills_a_screen_of_any_shape(int columns, int above)
    {
        foreach (var weather in Enum.GetValues<TownWeather>())
        {
            var t = At(18.4, weather, columns: columns, above: above);
            Assert.True(t.Columns >= columns && t.Ground >= above);
            Assert.Equal(t.Ground + Town.Under, t.Rows);
            Assert.Equal(t.Columns * t.Rows, t.Pixels.Length);
            Assert.All(t.Pixels, p => Assert.Equal(0xFFu, p >> 24));
        }
    }

    [Fact]
    public void Is_the_same_for_the_same_moment()
    {
        var (a, b) = (At(21.3, TownWeather.Rain), At(9, TownWeather.Clear));
        b.Set(21.3, TownWeather.Rain); b.Step(40);
        Assert.Equal(a.Pixels, b.Pixels);
    }

    [Fact]
    public void Moves_ten_times_a_second()
    {
        var t = At(12, TownWeather.Clear, 0);
        Assert.Equal(30, Enumerable.Range(1, 180).Count(i => t.Step(i / 60.0 + .001)));
    }

    [Fact]
    public void Follows_the_day()
    {
        double night = Light(At(1, TownWeather.Clear)), morning = Light(At(7, TownWeather.Clear)), noon = Light(At(12, TownWeather.Clear)), evening = Light(At(18.6, TownWeather.Clear));
        Assert.True(night < evening && evening < morning && morning < noon * 1.15, $"{night:0.00} {evening:0.00} {morning:0.00} {noon:0.00}");
        Assert.True(noon > night * 3);
        // What stands before it is lit the same way.
        Assert.True(At(1, TownWeather.Clear).Shade.G < At(12, TownWeather.Clear).Shade.G - 30);
    }

    [Fact]
    public void Has_snow_on_its_roofs_only_when_it_snows()
    {
        // White on the hill, where the houses are.
        static int White(Town t)
        {
            int n = 0;
            for (int y = t.Ground - 250; y < t.Ground - 140; y++) for (int x = t.Columns * 2 / 3; x < t.Columns; x++) if (t.Pixels[y * t.Columns + x] is var p && (p >> 16 & 255) > 205 && (p >> 8 & 255) > 210 && (p & 255) > 215) n++;
            return n;
        }
        int snow = White(At(12, TownWeather.Snow)), clear = White(At(12, TownWeather.Clear));
        Assert.True(snow - clear > 400, $"{snow} with snow, {clear} without");
    }

    [Fact]
    public void Has_the_weather_of_the_season()
    {
        Assert.Equal(TownWeather.Snow, Town.WeatherAt(new(2026, 7, 1, 12, 0, 0), snow: true));
        Assert.Equal(TownWeather.Clear, Town.WeatherAt(new(2026, 12, 25, 12, 0, 0), snow: false));
        Assert.Equal(TownWeather.Blossom, Town.WeatherAt(new(2027, 3, 20, 12, 0, 0), snow: false));
        var july = Enumerable.Range(0, 31 * 24).Select(h => Town.WeatherAt(new DateTime(2027, 7, 1).AddHours(h), snow: false)).ToList();
        Assert.InRange(july.Count(w => w == TownWeather.Rain) / (double)july.Count, .15, .45);
        Assert.All(july, w => Assert.True(w is TownWeather.Rain or TownWeather.Clear));
        // Rain does not come and go every hour.
        Assert.All(july.Chunk(3), three => Assert.Single(three.Distinct()));
    }
}
