# DiceKingdoms-Continued

A fan rebuild of the game Dice Kingdoms for Windows, made by DiceModders with the permission of its developers, Fivemid Studio.
It is the same game, rebuilt in a current Unity version, with a few mods built in. It is not an official release.

## What you need

- Windows (64-bit).
- **The original Dice Kingdoms, bought on Steam**: [store page](https://store.steampowered.com/app/1501690/). This rebuild is free, but it does not
  replace the original: it only works with a Steam account that has the game in its library.
- Steam running, signed in with that account. Otherwise the game shows a message and closes.

## Install

1. Download the zip from [Releases](https://github.com/DiceModders/DiceKingdoms-Continued/releases).
2. Unpack it. The game comes in a folder of its own, `DiceKingdoms-Continued`. Never put its files into the folder of the original game: both have
   files with the same names.
3. Start `Dice-Kingdoms.exe`. Keep `steam_appid.txt` beside it; without it Steam starts the original game instead.

To remove it, delete the folder. Presets, match history and logs are in `%USERPROFILE%\AppData\LocalLow\DiceModders\Dice-Kingdoms`,
video and mod settings in the folder `GameSettings` beside the exe. Sound, key and game settings are kept in Steam Cloud and shared with
the original game.

## Playing with others

It uses the same lobbies and the same network messages as the original game (v1.0.4) and is made to play together with it. Whole matches between
the two have not been tested yet; please report what goes wrong.
Rules of the built-in mods only count when everybody in the lobby has them; players of the original game have them with the matching mods.

## Different from the original

- Built-in mods, all with their switch in Settings: lobby rules and values, building limits, technology limits, lobby presets, upkeep,
  casino, revive votes, speed-up votes, a Japanese civilization, a second look for Europe (off at first) and small interface helpers.
- The original's cheats are as they were; the training mode is not included.
- In a match it hosts, every built-in civilization can be played by everyone.
- Ukrainian language.

## Build it yourself

You need Unity **6000.3.29f1** with "Windows Build Support (IL2CPP)", and Visual Studio or its Build Tools with "Desktop development with C++"
(C++ tools and a Windows SDK). The project takes about 2.4 GB, Unity's own cache about 9 GB more.

1. Clone the repository.
2. Copy `steam_api64.dll` from the finished game (`Dice-Kingdoms_Data/Plugins/x86_64`) into `Assets/Plugins/x86_64`. It is Valve's library and
   not part of this repository.
3. Open the folder in Unity. The first start imports everything and takes a while. Two red messages with "Key: ARCHER" can come up while it
   imports; they do no harm.
4. Menu **Dice Kingdoms > Build release**. The game is then in `Builds/release`.

Without the editor window:

```
Unity.exe -batchmode -quit -projectPath <folder> -executeMethod DKRebuild.Editor.BuildPC.Release
```

`BuildPC.Dev` (menu: Build development) makes a development build without the C++ tools.

## Licence

The code written for this project is under the [MIT licence](LICENSE). The models, pictures, icons, sounds and music, the name and the logo
are **not**: they belong to the developers of Dice Kingdoms and to the authors named in [CREDITS.md](CREDITS.md) and may not be reused from here.
Details: [LICENSE-NOTES.md](LICENSE-NOTES.md). Code and fonts of others: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
