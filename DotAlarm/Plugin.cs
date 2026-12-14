using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace DotAlarm;

/// <summary>Plays a sound when your Scholar DoT is about to run out.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/dotalarm";
    private const int GameSoundCount = 16;
    private const long CheckEveryMs = 100;

    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IObjectTable objects;
    private readonly IChatGui chat;
    private readonly IPluginLog log;
    private readonly Configuration config;

    private readonly AlarmTracker tracker = new();
    private readonly SoundPlayer player = new();
    private readonly FileDialogManager fileDialog = new();
    private readonly List<DotInfo> dots = [];

    private bool settingsOpen;
    private volatile VoiceList voices = new([], string.Empty); // filled in the background at startup
    private long lastCheck;

    // Set from the sound thread, read on the game thread.
    private volatile string? soundError;
    private volatile bool playFallback;

    public Plugin(
        IDalamudPluginInterface pi,
        ICommandManager commands,
        IFramework framework,
        IObjectTable objects,
        IChatGui chat,
        IPluginLog log)
    {
        this.pi = pi;
        this.commands = commands;
        this.framework = framework;
        this.objects = objects;
        this.chat = chat;
        this.log = log;
        config = pi.GetPluginConfig() as Configuration ?? new Configuration();

        Task.Run(LoadVoices);

        commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open settings. '/dotalarm on', '/dotalarm off', '/dotalarm toggle', '/dotalarm test'.",
        });
        framework.Update += OnUpdate;
        pi.UiBuilder.Draw += Draw;
        pi.UiBuilder.OpenConfigUi += OpenSettings;
        pi.UiBuilder.OpenMainUi += OpenSettings;
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        pi.UiBuilder.Draw -= Draw;
        pi.UiBuilder.OpenConfigUi -= OpenSettings;
        pi.UiBuilder.OpenMainUi -= OpenSettings;
        commands.RemoveHandler(Command);
        player.Dispose();
    }

    private void OpenSettings() => settingsOpen = true;

    private void Save() => pi.SavePluginConfig(config);

    private void OnCommand(string cmd, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "on": SetEnabled(true); break;
            case "off": SetEnabled(false); break;
            case "toggle": SetEnabled(!config.Enabled); break;
            case "test": PlayAlarm(); break;
            default: settingsOpen = !settingsOpen; break;
        }
    }

    private void SetEnabled(bool on)
    {
        config.Enabled = on;
        Save();
        chat.Print($"[DoT Alarm] {(on ? "On" : "Off")}");
    }

    private void OnUpdate(IFramework _)
    {
        if (playFallback)
        {
            playFallback = false;
            PlayGameSound(config.GameSound);
        }

        var now = Environment.TickCount64;
        if (now - lastCheck < CheckEveryMs)
            return;
        lastCheck = now;

        dots.Clear();
        var me = objects.LocalPlayer;
        if (!config.Enabled || me == null || me.IsDead)
            return;

        FindMyDots(me.EntityId);
        if (tracker.Update(dots, config.WarnSeconds, config.AllEnemies))
            PlayAlarm();
    }

    private void FindMyDots(uint myId)
    {
        foreach (var obj in objects)
        {
            // StatusList is never null but can point at nothing (cutscenes, some actors), and reading it then throws.
            if (obj is not IBattleNpc { IsDead: false, StatusList: { Address: not 0 } statuses } enemy)
                continue;

            foreach (var status in statuses)
            {
                if (status.SourceId != myId || !IsScholarDot(status.StatusId))
                    continue;
                // The game reports the time as negative for a moment right after it lands.
                dots.Add(new DotInfo(enemy.GameObjectId, enemy.Name.TextValue, Math.Abs(status.RemainingTime), enemy.IsTargetable));
                break;
            }
        }
    }

    private static bool IsScholarDot(uint statusId) => statusId is
        179        // Bio
        or 189     // Bio II
        or 1895;   // Biolysis

    private void PlayAlarm()
    {
        soundError = null;
        switch (config.Source)
        {
            case SoundSource.Alarm:
                player.PlayAlarm(config.AlarmSound, config.CustomVolume, OnSoundError);
                break;
            case SoundSource.Speech:
                player.PlaySpeech(config.SpeechText, config.SpeechVoice, config.CustomVolume, OnSoundError);
                break;
            case SoundSource.File when File.Exists(config.CustomSoundPath):
                player.PlayFile(config.CustomSoundPath, config.CustomVolume, OnSoundError);
                break;
            case SoundSource.File:
                soundError = "Sound file not found. Using a game sound instead.";
                PlayGameSound(config.GameSound);
                break;
            default:
                PlayGameSound(config.GameSound);
                break;
        }
    }

    private void OnSoundError(Exception ex)
    {
        log.Error(ex, "Couldn't play the sound");
        soundError = "Couldn't play that sound. Using a game sound instead.";
        playFallback = true;
    }

    private static void PlayGameSound(int number) =>
        UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(number, 1, GameSoundCount));

    private void Draw()
    {
        fileDialog.Draw();
        if (!settingsOpen)
            return;

        if (ImGui.Begin("DoT Alarm", ref settingsOpen, ImGuiWindowFlags.AlwaysAutoResize))
            DrawSettings();
        ImGui.End();
    }

    private void DrawSettings()
    {
        var enabled = config.Enabled;
        if (ImGui.Checkbox("Play a sound when my Scholar DoT is about to run out", ref enabled))
        {
            config.Enabled = enabled;
            Save();
        }

        var seconds = config.WarnSeconds;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("Seconds before it runs out", ref seconds, 0.5f, 15f, "%.1f"))
            config.WarnSeconds = Math.Clamp(seconds, 0.5f, 25f);
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();

        var all = config.AllEnemies;
        if (ImGui.Checkbox("Warn for every enemy with my DoT", ref all))
        {
            config.AllEnemies = all;
            Save();
        }
        ImGui.TextDisabled("Off: only the enemy you put it on last.");

        ImGui.Separator();
        DrawSoundSettings();

        ImGui.Separator();
        if (!config.Enabled)
            ImGui.TextDisabled("Alarm is off.");
        else if (AlarmTracker.Newest(dots) is { } dot)
            ImGui.TextUnformatted($"{dot.EnemyName}: {dot.Remaining:0.0}s left");
        else
            ImGui.TextDisabled("Your DoT isn't on anything right now.");
    }

    private void DrawSoundSettings()
    {
        SourceButton("Alarms", SoundSource.Alarm);
        ImGui.SameLine();
        SourceButton("Voice", SoundSource.Speech);
        ImGui.SameLine();
        SourceButton("Game sounds", SoundSource.Game);
        ImGui.SameLine();
        SourceButton("My own sound file", SoundSource.File);

        switch (config.Source)
        {
            case SoundSource.Alarm:
                DrawAlarmPicker();
                DrawVolume();
                break;
            case SoundSource.Speech:
                DrawSpeechSettings();
                DrawVolume();
                break;
            case SoundSource.Game:
                DrawGameSoundPicker();
                ImGui.TextDisabled("Same sounds as <se.1> to <se.16>. Uses the game's volume.");
                break;
            case SoundSource.File:
                DrawFilePicker();
                DrawVolume();
                ImGui.TextDisabled("Plays up to the first 10 seconds.");
                break;
        }

        if (ImGui.Button("Test sound"))
            PlayAlarm();
        ImGui.SameLine();
        if (ImGui.Button("Stop"))
            player.Stop();

        if (soundError is { } error)
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.45f, 1f), error);
    }

    private void SourceButton(string label, SoundSource source)
    {
        if (!ImGui.RadioButton(label, config.Source == source))
            return;
        config.Source = source;
        Save();
    }

    private void DrawAlarmPicker()
    {
        var current = Math.Clamp(config.AlarmSound, 0, AlarmSounds.Names.Length - 1);
        ImGui.SetNextItemWidth(260);
        if (!ImGui.BeginCombo("Sound", AlarmSounds.Names[current]))
            return;
        for (var i = 0; i < AlarmSounds.Names.Length; i++)
        {
            if (!ImGui.Selectable(AlarmSounds.Names[i], i == current))
                continue;
            config.AlarmSound = i;
            Save();
            PlayAlarm();
        }
        ImGui.EndCombo();
    }

    private void DrawSpeechSettings()
    {
        var text = config.SpeechText;
        ImGui.SetNextItemWidth(260);
        if (ImGui.InputText("Say this", ref text, 100))
            config.SpeechText = text;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();

        // Nothing to choose with a single voice, so don't show a picker.
        var list = voices;
        if (list.Names.Length > 1)
        {
            var current = Array.IndexOf(list.Names, config.SpeechVoice) >= 0 ? config.SpeechVoice : list.Default;
            foreach (var voice in list.Names)
            {
                if (ImGui.RadioButton(ShortName(voice), voice == current))
                    PickVoice(voice);
            }
        }
        ImGui.TextDisabled("If it says a word wrong, spell it how it sounds.");
    }

    private void PickVoice(string voice)
    {
        config.SpeechVoice = voice;
        Save();
        PlayAlarm();
    }

    /// <summary>"Microsoft David Desktop - English (United States)" becomes "David - English (United States)".</summary>
    private static string ShortName(string voice) => voice.Replace("Microsoft ", "").Replace(" Desktop", "");

    private void LoadVoices()
    {
        try
        {
            var (names, standard) = Speech.GetVoices();
            voices = new VoiceList(names, standard);
            log.Info($"Windows voices: {string.Join(", ", names)} (default: {standard})");
        }
        catch (Exception ex)
        {
            log.Error(ex, "Couldn't list the Windows voices");
        }
    }

    private sealed record VoiceList(string[] Names, string Default);

    private void DrawGameSoundPicker()
    {
        ImGui.SetNextItemWidth(260);
        if (!ImGui.BeginCombo("Sound", $"Sound {config.GameSound}"))
            return;
        for (var i = 1; i <= GameSoundCount; i++)
        {
            if (!ImGui.Selectable($"Sound {i}", i == config.GameSound))
                continue;
            config.GameSound = i;
            Save();
            PlayAlarm();
        }
        ImGui.EndCombo();
    }

    private void DrawFilePicker()
    {
        var path = config.CustomSoundPath;
        ImGui.SetNextItemWidth(260);
        if (ImGui.InputText("##path", ref path, 512))
            config.CustomSoundPath = path.Trim().Trim('"');
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();
        ImGui.SameLine();
        if (!ImGui.Button("Browse..."))
            return;
        fileDialog.OpenFileDialog("Pick a sound", "Sounds{.wav,.mp3,.m4a,.wma}", (ok, picked) =>
        {
            if (!ok)
                return;
            config.CustomSoundPath = picked;
            Save();
        });
    }

    private void DrawVolume()
    {
        var volume = config.CustomVolume * 100f;
        ImGui.SetNextItemWidth(260);
        if (ImGui.SliderFloat("Volume", ref volume, 0f, 100f, "%.0f%%"))
            config.CustomVolume = Math.Clamp(volume / 100f, 0f, 1f);
        if (ImGui.IsItemDeactivatedAfterEdit())
            Save();
    }
}
