using System;

namespace SupermarketTycoon.Audio;

/// <summary>
/// The music that plays quietly over the shop's speakers: an easy bossa in C, written out here as notes
/// and turned into sound when the game starts, so there is no recording to license.
/// </summary>
public static class ShopMusic
{
    public const int Rate = 32000;
    private const double BeatsPerMinute = 104;

    // Two bars of each chord, as semitones above middle C.
    private static readonly int[][] Chords =
    {
        new[] { 0, 4, 7, 11 }, new[] { -3, 0, 4, 7 }, new[] { 2, 5, 9, 12 }, new[] { -5, -1, 2, 5 },
        new[] { 4, 7, 11, 14 }, new[] { -3, 1, 4, 7 }, new[] { 2, 5, 9, 12 }, new[] { -5, -1, 2, 9 },
    };

    private static readonly int[] Roots = { -24, -27, -22, -29, -20, -27, -22, -29 };

    // The tune: (beat, length in beats, semitone above middle C), over thirty-two bars of two chords' worth each.
    private static readonly (double Beat, double Length, int Note)[] Tune =
    {
        (0.5, 1, 16), (1.5, 0.5, 14), (2.5, 1.5, 12), (4.5, 1, 11), (6, 1.5, 7),
        (8.5, 1, 12), (9.5, 0.5, 11), (10.5, 1.5, 9), (12.5, 0.5, 7), (13.5, 2, 4),
        (16.5, 1, 9), (17.5, 0.5, 12), (18.5, 1.5, 14), (20.5, 1, 17), (22, 1.5, 16),
        (24.5, 1, 14), (25.5, 0.5, 11), (26.5, 1.5, 7), (28.5, 2.5, 9),
        (32.5, 1, 19), (33.5, 0.5, 16), (34.5, 1.5, 14), (36.5, 1, 16), (38, 1.5, 11),
        (40.5, 1, 13), (41.5, 0.5, 16), (42.5, 1.5, 19), (44.5, 0.5, 16), (45.5, 2, 13),
        (48.5, 1, 14), (49.5, 0.5, 17), (50.5, 1.5, 21), (52.5, 1, 19), (54, 1.5, 17),
        (56.5, 1, 14), (57.5, 0.5, 11), (58.5, 1, 9), (60, 3, 12),
    };

    /// <summary>The whole loop as 16-bit stereo samples. It ends exactly where it begins.</summary>
    public static byte[] Compose()
    {
        double beat = 60.0 / BeatsPerMinute;
        int beats = Chords.Length * 8;
        int n = (int)(beats * beat * Rate);
        var left = new float[n];
        var right = new float[n];

        for (int c = 0; c < Chords.Length; c++)
        {
            double at = c * 8;
            // Guitar: the bossa pattern over two bars.
            foreach (double hit in new[] { 0.0, 1.5, 3.0, 4.5, 5.5, 7.0 })
                for (int v = 0; v < 4; v++) Pluck(left, right, (at + hit) * beat + v * 0.006, 1.1, Chords[c][v], 0.075, 0.35);
            // Bass on one and three.
            foreach ((double hit, int up) in new[] { (0.0, 0), (1.5, 7), (2.0, 7), (4.0, 0), (5.5, 7), (6.0, 7) })
                Bass(left, right, (at + hit) * beat, 0.8, Roots[c] + up, 0.2);
            // Soft shaker on the off beats.
            for (int s = 0; s < 16; s++) Shaker(left, right, (at + s * 0.5) * beat, s % 2 == 1 ? 0.018 : 0.009);
            // Warm electric piano behind.
            for (int v = 0; v < 4; v++) Pad(left, right, at * beat, 8 * beat, Chords[c][v], 0.022);
        }

        foreach ((double b, double length, int note) in Tune) Vibes(left, right, b * beat, length * beat, note, 0.12);

        var data = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            Write(data, i * 4, left[i]);
            Write(data, i * 4 + 2, right[i]);
        }

        return data;
    }

    private static void Write(byte[] data, int at, float value)
    {
        short v = (short)(Math.Tanh(value * 1.1) * 30000);
        data[at] = (byte)(v & 0xff);
        data[at + 1] = (byte)((v >> 8) & 0xff);
    }

    private static double Frequency(int semitone) => 261.63 * Math.Pow(2, semitone / 12.0);

    /// <summary>Adds a note, wrapping its tail round to the start so the loop has no seam.</summary>
    private static void Add(float[] left, float[] right, double start, double seconds, double pan, Func<double, double> wave)
    {
        int from = (int)(start * Rate), count = (int)(seconds * Rate);
        float l = (float)Math.Cos(pan * Math.PI / 2), r = (float)Math.Sin(pan * Math.PI / 2);
        for (int i = 0; i < count; i++)
        {
            float v = (float)wave((double)i / Rate);
            int at = (from + i) % left.Length;
            left[at] += v * l;
            right[at] += v * r;
        }
    }

    private static void Pluck(float[] left, float[] right, double start, double seconds, int note, double level, double pan)
    {
        double w = 2 * Math.PI * Frequency(note);
        Add(left, right, start, seconds, pan, t =>
            level * Math.Min(1, t * 400) * Math.Exp(-t * 4.5) * (Math.Sin(w * t) + 0.45 * Math.Exp(-t * 5) * Math.Sin(2 * w * t) + 0.25 * Math.Exp(-t * 9) * Math.Sin(3 * w * t)));
    }

    private static void Bass(float[] left, float[] right, double start, double seconds, int note, double level)
    {
        double w = 2 * Math.PI * Frequency(note);
        Add(left, right, start, seconds, 0.5, t => level * Math.Min(1, t * 150) * Math.Exp(-t * 3.2) * (Math.Sin(w * t) + 0.3 * Math.Sin(2 * w * t)));
    }

    private static void Vibes(float[] left, float[] right, double start, double seconds, int note, double level)
    {
        double w = 2 * Math.PI * Frequency(note);
        Add(left, right, start, seconds + 1.4, 0.62, t =>
        {
            double release = t > seconds ? Math.Exp(-(t - seconds) * 5) : 1;
            return level * Math.Min(1, t * 300) * Math.Exp(-t * 1.5) * release * (1 + 0.18 * Math.Sin(t * 2 * Math.PI * 5.2)) *
                   (Math.Sin(w * t) + 0.16 * Math.Exp(-t * 6) * Math.Sin(4 * w * t));
        });
    }

    private static void Pad(float[] left, float[] right, double start, double seconds, int note, double level)
    {
        double w = 2 * Math.PI * Frequency(note);
        Add(left, right, start, seconds + 0.6, 0.45, t =>
        {
            double envelope = Math.Min(1, t * 2.5) * Math.Clamp((seconds + 0.6 - t) / 0.6, 0, 1);
            return level * envelope * (Math.Sin(w * t) + 0.5 * Math.Sin(w * 1.003 * t) + 0.2 * Math.Sin(2 * w * t));
        });
    }

    private static void Shaker(float[] left, float[] right, double start, double level)
    {
        var noise = new Random((int)(start * 1000));
        double last = 0;
        Add(left, right, start, 0.07, 0.7, t =>
        {
            double white = noise.NextDouble() * 2 - 1, high = white - last;
            last = white;
            return level * Math.Min(1, t * 120) * Math.Exp(-t * 55) * high;
        });
    }
}
