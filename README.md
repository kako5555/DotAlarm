# DoT Alarm

A Dalamud plugin for FFXIV that plays a sound when your Scholar DoT (Bio, Bio II or Biolysis) is about to run out.

- Choose how many seconds before it runs out to be warned (0.5 to 15).
- Pick a built-in alarm, a spoken word, one of the game's sounds, or your own sound file.
- Follows the last enemy you put your DoT on, or every enemy with your DoT.

## Install

1. In game: `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, add:
   ```
   https://raw.githubusercontent.com/kako5555/DotAlarm/main/pluginmaster.json
   ```
   Tick **Enabled**, then **Save and Close**.
2. `/xlplugins` → search **DoT Alarm** → Install.

## Use

`/dotalarm` opens settings. `/dotalarm on`, `/dotalarm off`, `/dotalarm toggle` and `/dotalarm test` also work.

## Credits

Sound playback uses [NAudio](https://github.com/naudio/NAudio) (MIT license).
