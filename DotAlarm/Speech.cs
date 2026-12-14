using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DotAlarm;

/// <summary>Turns text into sound with the voices built into Windows.</summary>
public static class Speech
{
    public const int SampleRate = 44100;

    // Windows speech (SAPI) constants.
    private const int Format44kHz16BitMono = 34;
    private const int PlainText = 16;

    /// <summary>Names of the installed voices, and which one Windows uses by default.</summary>
    public static (string[] Names, string Default) GetVoices()
    {
        dynamic voice = Create("SAPI.SpVoice");
        try
        {
            var names = new List<string>();
            var tokens = voice.GetVoices();
            for (var i = 0; i < (int)tokens.Count; i++)
                names.Add((string)tokens.Item(i).GetDescription());
            return (names.ToArray(), names.Count > 0 ? (string)voice.Voice.GetDescription() : string.Empty);
        }
        finally
        {
            Marshal.FinalReleaseComObject(voice);
        }
    }

    /// <param name="voiceName">One of GetVoices; anything else uses the Windows default voice.</param>
    public static float[] Create(string text, string voiceName)
    {
        dynamic voice = Create("SAPI.SpVoice");
        dynamic stream = Create("SAPI.SpMemoryStream");
        try
        {
            var tokens = voice.GetVoices();
            for (var i = 0; i < (int)tokens.Count; i++)
            {
                if ((string)tokens.Item(i).GetDescription() == voiceName)
                    voice.Voice = tokens.Item(i);
            }

            stream.Format.Type = Format44kHz16BitMono;
            voice.AllowAudioOutputFormatChangesOnNextSet = false;
            voice.AudioOutputStream = stream;
            voice.Speak(text, PlainText);

            return ToSamples(stream.GetData() as byte[] ?? []);
        }
        finally
        {
            Marshal.FinalReleaseComObject(voice);
            Marshal.FinalReleaseComObject(stream);
        }
    }

    private static object Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)!)!;

    /// <summary>16-bit audio to floats, raised to the same peak as the alarms.</summary>
    private static float[] ToSamples(byte[] data)
    {
        var samples = new float[data.Length / 2];
        var peak = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;
            peak = Math.Max(peak, Math.Abs(samples[i]));
        }
        if (peak < 0.001f)
            throw new InvalidOperationException("Windows speech made no sound for that text.");
        for (var i = 0; i < samples.Length; i++)
            samples[i] *= 0.9f / peak;
        return samples;
    }
}
