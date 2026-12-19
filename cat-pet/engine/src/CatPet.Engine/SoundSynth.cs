using System.Buffers.Binary;

namespace CatPet.Engine;

/// <summary>
/// Makes the prototype's sounds as 16-bit mono WAV files in memory (no audio files to ship).
/// Play them with any WAV player, e.g. <c>System.Media.SoundPlayer</c> (Play / PlayLooping) or NAudio.
/// </summary>
public static class SoundSynth
{
    public const int SampleRate = 44100;

    /// <summary>
    /// A meow: a sawtooth sliding 430→760→500 Hz × <paramref name="pitch"/>, through a moving band-pass filter, 0.6 s.
    /// Use the pitch from <see cref="CatEventKind.Meow"/> events (small cats are higher).
    /// </summary>
    public static byte[] Meow(double pitch = 1, double volume = 1)
    {
        int n = (int)(SampleRate * .6);
        var s = new float[n];
        double phase = 0;
        var bp = new Biquad();
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            double f = (t < .18 ? M.Lerp(430, 760, t / .18) : t < .5 ? M.Lerp(760, 500, (t - .18) / .32) : 500) * pitch;
            double dtp = f / SampleRate;
            phase += dtp;
            if (phase >= 1) phase -= 1;
            double saw = 2 * phase - 1 - PolyBlep(phase, dtp);
            double fc = t < .2 ? M.Lerp(900, 1800, t / .2) : t < .5 ? M.Lerp(1800, 1000, (t - .2) / .3) : 1000;
            if ((i & 15) == 0) bp.BandPass(fc, 3.5);
            double g = t < .05 ? M.Lerp(0, .2, t / .05) : t < .35 ? M.Lerp(.2, .12, (t - .05) / .3) : t < .55 ? M.Lerp(.12, 0, (t - .35) / .2) : 0;
            s[i] = (float)(bp.Process(saw) * g * 2.2 * volume);
        }
        return Wav(s);
    }

    /// <summary>
    /// A seamless 2-second purr loop: low-passed noise (300 Hz) with a 24 Hz flutter. Play it looped while
    /// <see cref="CatWorld.IsPurring"/> is true.
    /// </summary>
    public static byte[] PurrLoop(double volume = 1, int seed = 7)
    {
        int n = SampleRate * 2;
        var rng = new Random(seed);
        var noise = new double[n];
        for (int i = 0; i < n; i++) noise[i] = rng.NextDouble() * 2 - 1;
        var lp = new Biquad();
        lp.LowPass(300, .707);
        for (int i = 0; i < n; i++) lp.Process(noise[i]);   // warm the filter on one period so the loop has no seam
        var s = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / SampleRate;
            double am = .5 + .5 * Math.Sin(2 * Math.PI * 24 * t);
            s[i] = (float)(lp.Process(noise[i]) * am * .22 * 3.2 * volume);
        }
        return Wav(s);
    }

    static double PolyBlep(double t, double dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }

    /// <summary>Encodes samples (-1..1) as a 16-bit mono PCM WAV file.</summary>
    public static byte[] Wav(ReadOnlySpan<float> samples, int sampleRate = SampleRate)
    {
        int dataLen = samples.Length * 2;
        var b = new byte[44 + dataLen];
        var w = b.AsSpan();
        "RIFF"u8.CopyTo(w); BinaryPrimitives.WriteInt32LittleEndian(w[4..], 36 + dataLen);
        "WAVE"u8.CopyTo(w[8..]); "fmt "u8.CopyTo(w[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(w[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(w[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(w[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(w[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(w[28..], sampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(w[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(w[34..], 16);
        "data"u8.CopyTo(w[36..]); BinaryPrimitives.WriteInt32LittleEndian(w[40..], dataLen);
        for (int i = 0; i < samples.Length; i++)
        {
            float v = Math.Clamp(samples[i], -1f, 1f);
            BinaryPrimitives.WriteInt16LittleEndian(w[(44 + i * 2)..], (short)Math.Round(v * 32767));
        }
        return b;
    }

    /// <summary>RBJ biquad filter.</summary>
    sealed class Biquad
    {
        double _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

        public void BandPass(double f, double q) => Set(f, q, band: true);
        public void LowPass(double f, double q) => Set(f, q, band: false);

        void Set(double f, double q, bool band)
        {
            double w0 = 2 * Math.PI * f / SampleRate, cs = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q), a0 = 1 + alpha;
            if (band) { _b0 = alpha / a0; _b1 = 0; _b2 = -alpha / a0; }
            else { _b0 = (1 - cs) / 2 / a0; _b1 = (1 - cs) / a0; _b2 = (1 - cs) / 2 / a0; }
            _a1 = -2 * cs / a0; _a2 = (1 - alpha) / a0;
        }

        public double Process(double x)
        {
            double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
    }
}
