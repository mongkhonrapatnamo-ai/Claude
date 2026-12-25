namespace CatPet.Engine;

/// <summary>When the user's own pictures take turns behind the icons.</summary>
public enum PictureTurn { Never, Wake, Hour, Day, Times }

/// <summary>Which of the user's own pictures is to be seen, and which part of it.</summary>
public static class Album
{
    /// <summary>The four times of the day: 0 morning, 1 day, 2 evening, 3 night.</summary>
    public static int TimeOf(DateTime now) => now.Hour switch { >= 5 and < 10 => 0, >= 10 and < 16 => 1, >= 16 and < 19 => 2, _ => 3 };

    /// <summary>The times that so many pictures are for until the user says otherwise.</summary>
    public static int[] Usual(int count) => count switch { 1 => [1], 2 => [1, 3], 3 => [0, 1, 3], _ => [.. Enumerable.Range(0, Math.Max(0, count)).Select(i => i % 4)] };

    /// <summary>The place of the picture to be seen among all of them; -1 = there are none.</summary>
    /// <param name="times">The time of the day each is for.</param>
    /// <param name="chosen">The one the user tapped last. The turns begin with it.</param>
    /// <param name="since">When that was.</param>
    /// <param name="wakes">How often the screen has come on since.</param>
    public static int Pick(PictureTurn turn, IReadOnlyList<int> times, int chosen, DateTime since, long wakes, DateTime now)
    {
        int n = times.Count;
        if (n == 0) return -1;
        chosen = Math.Clamp(chosen, 0, n - 1);
        int On(long by) => (int)(((chosen + by) % n + n) % n);
        // A new day begins when one gets up, not in the middle of the night.
        static long Day(DateTime t) => t.AddHours(-5).Ticks / TimeSpan.TicksPerDay;
        switch (turn)
        {
            case PictureTurn.Wake: return On(wakes);
            case PictureTurn.Hour: return On(now.Ticks / TimeSpan.TicksPerHour - since.Ticks / TimeSpan.TicksPerHour);
            case PictureTurn.Day: return On(Day(now) - Day(since));
            case PictureTurn.Times:
                // Where no picture is for this time, the one of the time before stays.
                for (int back = 0; back < 4; back++)
                {
                    int time = (TimeOf(now) - back + 4) % 4;
                    var fit = Enumerable.Range(0, n).Where(i => times[i] == time).ToArray();
                    if (fit.Length > 0) return fit[Day(now) % fit.Length];
                }
                return chosen;
            default: return chosen;
        }
    }

    /// <summary>
    /// The part of a picture that fills a screen: its left upper corner and its size, in pixels of the picture. It never reaches beyond the
    /// picture's edges.
    /// </summary>
    /// <param name="x">The place of the picture (0..1 across it, <paramref name="y"/> down it) that is to be in the middle of the screen.</param>
    /// <param name="zoom">1 = as much of the picture as fits, more = closer.</param>
    public static (double X, double Y, double Width, double Height) Part(double width, double height, double screenWidth, double screenHeight, double x, double y, double zoom)
    {
        double k = Math.Max(screenWidth / width, screenHeight / height) * Math.Max(1, zoom), w = Math.Min(width, screenWidth / k), h = Math.Min(height, screenHeight / k);
        return (Math.Clamp(x * width - w / 2, 0, width - w), Math.Clamp(y * height - h / 2, 0, height - h), w, h);
    }
}
