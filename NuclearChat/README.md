<img src="docs/assets/icon.png" alt="NuclearChat" width="96" height="96">

# NuclearChat

Replaces the game's chat box (chat, game messages and kill feed) with one that looks the same but gives you more control: its width, text size and how long messages stay, a history you can scroll while the chat is open, and grouping that turns bursts of similar lines into one line.

It uses the game's own text objects, so the font, colours, faction colours, clickable player names and @mentions stay as they are. The game still writes every message; the mod only decides where and how long each line shows. The game's chat voice (TTS) is not changed: it speaks a player message when it arrives, apart from the box.

## Installation

Install BepInEx 5. Extract the `NuclearChat` folder from `NuclearChat.zip` into `BepInEx/plugins/`. Use Configuration Manager (F1) to change settings.

## Use

- With the chat closed, new lines show and fade out as before. By default they stay a little longer than in the game (12 s instead of 8 s for chat, 8 s instead of 5 s for the kill feed, plus 0.2 s per character like the game).
- Open the chat (the game's Open Chat key). The box then shows the history of the last 30 minutes, newest at the bottom. Scroll it with the mouse wheel over the box, or with Page Up and Page Down. Ctrl+End goes back to the newest line. Closing the chat goes back to the newest line too. The history stays through a map change and starts empty when you connect to a server.
- In the open history, click a grouped line to show its single lines; click again to hide them.

## Grouping

Grouping is on by default. **Grouping / Enabled** switches all of it off. Your own kills and deaths always get their own line. The text of player chat stays the same except for the repeat counter.

Flood losses get a separate burst even when the same attacker also scores a combat kill. Floods keep the game's wording, including when AI Front Summary is on.

| Rule | What it does | Default |
| --- | --- | --- |
| Repeat Counter | The same line again within 60 s is not added again; the earlier line gets a counter (×3) and moves to the bottom. | On |
| Kill Bursts | Kills by the same attacker close together (Kill Burst Window, 8 s) become one line: "AFV8 APC destroyed T-90 ×2, Linebacker". With more than four different targets it shows counts by type: "… destroyed 23 targets: 14 vehicles, 6 buildings, 3 aircraft". Kills without an attacker (crashed, sank) group the same way. | On |
| Join And Leave | Joins and leaves within 30 s share one line. Players who were on the server before you show as "Already here: …", and a player who comes back within 5 minutes shows as reconnected. Your own join, and players who only stay through a map change, get no line. Players who join a faction share one line per faction. | On |
| Small Events | Repairs within 30 s share one line; aircraft deployed at the same airbase within 30 s share one line. | On |
| AI Front Summary | Kills where no player is the attacker or the target are not shown one by one; every 20 s one line shows what each side lost. | Off |
| Chat Runs | Several messages in a row from the same player show the name once; the next messages are indented under it. | Off |

A group with a single line looks exactly like the game's line.

## Settings

All settings are in the F1 menu (BepInEx Configuration Manager) and apply at once.

| Section | Setting | Default | Game's own value |
| --- | --- | --- | --- |
| General | Enabled | On | |
| Panel | Width | 600 | 600 |
| Panel | Font Size | 16 | 16 |
| Panel | Max Lines (closed chat, each of chat and kill feed) | 20 | 20 |
| Panel | History Height (open chat) | 400 | |
| Panel | History Minutes | 30 | |
| Panel | History Includes Kill Feed | On | |
| Timing | Chat Message Time | 12 s | 8 s |
| Timing | Kill Feed Time | 8 s | 5 s |
| Timing | Time Per Character | 0.2 s | 0.2 s |

Sizes are in pixels at 1080p; the game scales the box with the screen. The game's own kill feed settings (filters, minimum value, number of lines) still apply.

## Compatibility

- Do not use it together with Chat UI (`NO_ChatUI`): both take over the same box.
- NuclearCinema's Hide Chat and NuclearSpectator's Hide All UI still hide the box.
