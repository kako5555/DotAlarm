using System;
using System.Collections.Generic;

namespace DotAlarm;

/// <summary>Built-in alarm sounds, generated in code so there are no sound files to ship. Mono floats, -1 to 1.</summary>
public static class AlarmSounds
{
    public const int SampleRate = 44100;

    /// <summary>The config stores the index, so add new sounds at the end.</summary>
    public static readonly string[] Names =
    [
        "Alarm clock",
        "Siren",
        "Air horn",
        "Sonar ping",
        "Doorbell",
        "Rising chime",
        "Retro coin",
        "Red alert",
    ];

    public static float[] Create(int index)
    {
        var s = new List<float>();
        switch (index)
        {
            case 1: // Siren: two up-and-down sweeps
                Tone(s, 0, 1.4f, t => 950 + 450 * MathF.Sin(MathF.Tau * (t / 0.7f - 0.25f)), Buzz);
                break;
            case 2: // Air horn: three blasts of a rough chord
                foreach (var (start, length) in new[] { (0f, 0.14f), (0.2f, 0.14f), (0.4f, 0.6f) })
                {
                    Tone(s, start, length, _ => 466, Saw);
                    Tone(s, start, length, _ => 470, Saw);
                    Tone(s, start, length, _ => 587, Saw);
                }
                break;
            case 3: // Sonar ping: one ping and its echo
                Tone(s, 0, 1.1f, _ => 1400, Sine, 1f, 4f);
                Tone(s, 0.45f, 1.1f, _ => 1400, Sine, 0.4f, 4f);
                break;
            case 4: // Doorbell: ding-dong
                Tone(s, 0, 1.0f, _ => 1319, Bell, 1f, 4f);
                Tone(s, 0.4f, 1.3f, _ => 1047, Bell, 1f, 3.5f);
                break;
            case 5: // Rising chime: four quick notes up
                float[] notes = [1047, 1319, 1568, 2093];
                for (var i = 0; i < notes.Length; i++)
                {
                    var note = notes[i];
                    Tone(s, i * 0.11f, 0.8f, _ => note, Bell, 1f, 5f);
                }
                break;
            case 6: // Retro coin
                Tone(s, 0, 0.09f, _ => 988, Square);
                Tone(s, 0.09f, 0.6f, _ => 1319, Square, 1f, 5f);
                break;
            case 7: // Red alert: three whoops
                for (var i = 0; i < 3; i++)
                    Tone(s, i * 0.42f, 0.36f, t => 500 + 2200 * t, Buzz);
                break;
            default: // Alarm clock: two sets of four beeps
                for (var set = 0; set < 2; set++)
                {
                    for (var i = 0; i < 4; i++)
                        Tone(s, set * 0.65f + i * 0.12f, 0.07f, _ => 2050, Buzz);
                }
                break;
        }
        return Level(s);
    }

    // Wave shapes: phase counts whole cycles.
    private static float Sine(float phase) => MathF.Sin(MathF.Tau * phase);
    private static float Bell(float phase) => Sine(phase) + 0.35f * Sine(phase * 2) + 0.15f * Sine(phase * 3);
    private static float Buzz(float phase) => Sine(phase) + 0.4f * Sine(phase * 3) + 0.2f * Sine(phase * 5);
    private static float Square(float phase) => Sine(phase) + Sine(phase * 3) / 3 + Sine(phase * 5) / 5 + Sine(phase * 7) / 7;

    private static float Saw(float phase)
    {
        var sum = 0f;
        for (var n = 1; n <= 10; n++)
            sum += Sine(phase * n) / n;
        return sum;
    }

    /// <summary>Mixes a note in. decay 0 holds it steady; higher fades it faster, like a bell.</summary>
    private static void Tone(List<float> into, float start, float length, Func<float, float> pitch, Func<float, float> wave, float volume = 1f, float decay = 0f)
    {
        const float fade = 0.006f; // short fades stop clicks at each end
        var first = (int)(start * SampleRate);
        var count = (int)(length * SampleRate);
        while (into.Count < first + count)
            into.Add(0);

        var phase = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / SampleRate;
            var edge = Math.Min(1f, Math.Min(t, length - t) / fade);
            into[first + i] += wave(phase) * volume * edge * MathF.Exp(-decay * t);
            phase = (phase + pitch(t) / SampleRate) % 1f;
        }
    }

    /// <summary>Same peak for every sound, so switching doesn't jump in volume.</summary>
    private static float[] Level(List<float> samples)
    {
        var peak = 0.001f;
        foreach (var x in samples)
            peak = Math.Max(peak, Math.Abs(x));
        var result = samples.ToArray();
        for (var i = 0; i < result.Length; i++)
            result[i] *= 0.9f / peak;
        return result;
    }
}
