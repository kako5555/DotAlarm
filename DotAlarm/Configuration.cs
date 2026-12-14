using System;
using Dalamud.Configuration;

namespace DotAlarm;

public enum SoundSource
{
    Alarm,
    Game,
    File,
    Speech,
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool Enabled { get; set; } = true;

    /// <summary>Play the sound when this many seconds are left on the DoT.</summary>
    public float WarnSeconds { get; set; } = 3f;

    /// <summary>Off: only the enemy you DoTted last. On: every enemy with your DoT.</summary>
    public bool AllEnemies { get; set; }

    public SoundSource Source { get; set; } = SoundSource.Alarm;

    /// <summary>Index into AlarmSounds.Names.</summary>
    public int AlarmSound { get; set; }

    /// <summary>The game's chat sounds, same numbers as &lt;se.1&gt; to &lt;se.16&gt;.</summary>
    public int GameSound { get; set; } = 1;

    public string CustomSoundPath { get; set; } = string.Empty;

    /// <summary>What the voice says.</summary>
    public string SpeechText { get; set; } = "Biolysis";

    /// <summary>Windows voice name. Empty uses the Windows default.</summary>
    public string SpeechVoice { get; set; } = string.Empty;

    /// <summary>Volume for alarms, speech and custom files, 0 to 1. Game sounds follow the game's own volume.</summary>
    public float CustomVolume { get; set; } = 0.5f;
}
