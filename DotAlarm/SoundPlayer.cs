using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DotAlarm;

/// <summary>Plays built-in alarms, speech and sound files (wav, mp3, m4a, wma...) off the game thread. A new sound cuts off the last one.</summary>
public sealed class SoundPlayer : IDisposable
{
    // So picking a whole song by accident doesn't play a whole song.
    private static readonly TimeSpan MaxLength = TimeSpan.FromSeconds(10);

    private readonly object gate = new();
    private WaveOutEvent? output;
    private volatile Phrase? lastSpeech;
    private bool disposed;

    /// <param name="onError">Called from a background thread if the sound can't be played.</param>
    public void PlayFile(string path, float volume, Action<Exception> onError) =>
        Play(() => Load(path), volume, onError);

    /// <inheritdoc cref="PlayFile"/>
    public void PlayAlarm(int index, float volume, Action<Exception> onError) =>
        Play(() => new Clip(WaveFormat.CreateIeeeFloatWaveFormat(AlarmSounds.SampleRate, 1), AlarmSounds.Create(index)), volume, onError);

    /// <inheritdoc cref="PlayFile"/>
    public void PlaySpeech(string text, string voice, float volume, Action<Exception> onError) =>
        Play(() => LoadSpeech(text, voice), volume, onError);

    private void Play(Func<Clip> load, float volume, Action<Exception> onError) => Task.Run(() =>
    {
        try
        {
            var clip = load(); // outside the lock: speech can take a moment
            lock (gate)
            {
                if (disposed)
                    return;
                StopCurrent();
                output = new WaveOutEvent { DesiredLatency = 150 };
                // Failures while playing only show up here, not as an exception from Play.
                output.PlaybackStopped += (_, e) =>
                {
                    if (e.Exception != null)
                        onError(e.Exception);
                };
                output.Init(new VolumeSampleProvider(clip) { Volume = Math.Clamp(volume, 0f, 1f) });
                output.Play();
            }
        }
        catch (Exception ex)
        {
            onError(ex);
        }
    });

    public void Stop()
    {
        lock (gate)
            StopCurrent();
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            StopCurrent();
        }
    }

    private void StopCurrent()
    {
        output?.Dispose();
        output = null;
    }

    /// <summary>Keeps the last phrase, so the alarm itself plays without waiting on the voice.</summary>
    private Clip LoadSpeech(string text, string voice)
    {
        var last = lastSpeech;
        if (last == null || last.Text != text || last.Voice != voice)
            lastSpeech = last = new Phrase(text, voice, Speech.Create(text, voice));
        return new Clip(WaveFormat.CreateIeeeFloatWaveFormat(Speech.SampleRate, 1), last.Samples);
    }

    private sealed record Phrase(string Text, string Voice, float[] Samples);

    /// <summary>Reads the clip into memory, so cutting a sound off never closes a file that's still being read.</summary>
    private static Clip Load(string path)
    {
        using var reader = new MediaFoundationReader(path);
        var source = reader.ToSampleProvider();
        var format = source.WaveFormat;
        var max = (int)(format.SampleRate * MaxLength.TotalSeconds) * format.Channels;
        var samples = new List<float>();
        var buffer = new float[format.SampleRate * format.Channels];
        int read;
        while (samples.Count < max && (read = source.Read(buffer, 0, Math.Min(buffer.Length, max - samples.Count))) > 0)
            samples.AddRange(buffer.AsSpan(0, read));
        return new Clip(format, samples.ToArray());
    }

    private sealed class Clip(WaveFormat format, float[] samples) : ISampleProvider
    {
        private int position;

        public WaveFormat WaveFormat => format;

        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, samples.Length - position);
            // Not Array.Copy: NAudio passes a byte[] dressed up as a float[], and Array.Copy throws on that.
            for (var i = 0; i < n; i++)
                buffer[offset + i] = samples[position + i];
            position += n;
            return n;
        }
    }
}
