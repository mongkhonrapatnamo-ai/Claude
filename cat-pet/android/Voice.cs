using Android.Content;
using Android.Media;
using Android.OS;
using Android.Runtime;
using CatPet.Engine;

namespace Mewander;

/// <summary>Meows (only when the phone is not on silent), and a purr that is felt rather than heard while a cat is stroked.</summary>
sealed class Voice
{
    static readonly double[] Pitches = [.85, 1, 1.2];
    readonly Context _ctx;
    readonly AudioManager? _audio;
    readonly Vibrator? _vibrator;
    SoundPool? _pool;
    readonly int[] _meows = new int[Pitches.Length];
    bool _purring;

    /// <summary>A finger is on a cat.</summary>
    public bool Finger;

    public Voice(Context c)
    {
        _ctx = c;
        _audio = c.GetSystemService(Context.AudioService).JavaCast<AudioManager>();
        _vibrator = OperatingSystem.IsAndroidVersionAtLeast(31)
            ? c.GetSystemService(Context.VibratorManagerService).JavaCast<VibratorManager>()?.DefaultVibrator
#pragma warning disable CA1422
            : c.GetSystemService(Context.VibratorService).JavaCast<Vibrator>();
#pragma warning restore CA1422
        var pool = _pool = new SoundPool.Builder().SetMaxStreams(2)!
            .SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.AssistanceSonification)!.SetContentType(AudioContentType.Sonification)!.Build())!.Build()!;
        // The engine makes the sounds; a sound pool reads them from files.
        Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < Pitches.Length; i++)
                {
                    string file = System.IO.Path.Combine(c.CacheDir!.AbsolutePath, $"meow{i}.wav");
                    if (!File.Exists(file)) File.WriteAllBytes(file, SoundSynth.Meow(Pitches[i]));
                    _meows[i] = pool.Load(file, 1);
                }
            }
            catch (IOException) { }
        });
    }

    public void Play(IReadOnlyList<CatEvent> events, Options o, bool purring)
    {
        foreach (var e in events)
        {
            // Snow is felt: a tick for each bit that sticks to the ball, a firmer one when a snowman stands.
            if (e.Kind == CatEventKind.Snow && o.Purr && !_purring && e.Pitch > 0) Tick(e.Pitch);
            if (e.Kind != CatEventKind.Meow || !o.Sounds || _audio?.RingerMode != RingerMode.Normal) continue;
            int i = Enumerable.Range(0, Pitches.Length).MinBy(k => Math.Abs(Pitches[k] - e.Pitch));
            if (_meows[i] != 0) _pool?.Play(_meows[i], .45f, .45f, 1, 0, (float)Math.Clamp(e.Pitch / Pitches[i], .5, 2));
        }
        bool purr = purring && Finger && o.Purr;
        if (purr == _purring) return;
        _purring = purr;
        if (purr) StartPurr(); else _vibrator?.Cancel();
    }

    void Tick(double strength)
    {
        if (_vibrator is not { HasVibrator: true } v) return;
        long now = Android.OS.SystemClock.UptimeMillis();
        if (now < _nextTick) return;
        _nextTick = now + 60;
        v.Vibrate(VibrationEffect.CreateOneShot((long)(8 + 26 * strength), (int)Math.Clamp(50 + 160 * strength, 1, 255)));
    }
    long _nextTick;

    void StartPurr()
    {
        if (_vibrator is not { HasVibrator: true } v) return;
        // Little ticks 25 times a second that swell and fade like breathing.
        const int N = 36;
        var times = new long[N * 2]; var power = new int[N * 2];
        for (int i = 0; i < N; i++)
        {
            double breath = Math.Sin(Math.PI * (i + .5) / N);
            (times[i * 2], power[i * 2]) = (12, (int)(25 + 60 * breath));
            (times[i * 2 + 1], power[i * 2 + 1]) = (28, 0);
        }
        v.Vibrate(VibrationEffect.CreateWaveform(times, power, 0)!);
    }

    public void Quiet()
    {
        if (_purring) _vibrator?.Cancel();
        _purring = false;
    }

    public void Close() { Quiet(); _pool?.Release(); _pool = null; }
}
