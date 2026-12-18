<img src="docs/assets/icon.png" alt="NuclearNightVision" width="96" height="96">

# NuclearNightVision

`NuclearNightVision` is a client-side `Nuclear Option` mod. Night vision fades in and out smoothly instead of switching instantly. You set how long each fade takes.

## Features

- Smooth fade into night vision (default 0.6 s) and back to the normal view (default 0.4 s)
- Gentle start and end of each fade (smoothstep)
- Works for every way night vision switches: the Night Vis binding, the radial menu and automatic night vision when you change camera at night
- Pressing night vision again during a fade switches back immediately
- A fade time of 0 keeps the game's instant switch

## Settings

`BepInEx/config/dev.dikka.nuclearnightvision.cfg`, or F1 with Configuration Manager. Changes apply at once.

| Setting | Default | Meaning |
|---|---|---|
| Night Vision / Enabled | true | Fade instead of switching instantly |
| Night Vision / Fade In Seconds | 0.6 | Normal view to night vision, 0 to 5 s |
| Night Vision / Fade Out Seconds | 0.4 | Night vision to normal view, 0 to 5 s |

## How it works

The game switches between a night vision volume and the level's normal volume. The mod briefly enables both and blends their weights. Before a second toggle, it restores the game's selected state so the game can read which way to switch. The game still controls night vision brightness.

During a fade into night vision, the cockpit screens keep their normal brightness until the fade ends; the game dims them only when the normal volume is off.

## Requirements

- `Nuclear Option`
- `BepInEx 5`

## Installation

1. Install BepInEx for `Nuclear Option`.
2. Build the mod or download a release archive.
3. Extract the `NuclearNightVision` folder into `BepInEx/plugins/`.

## Build

From the repository root:

```bash
set -a; source .env; set +a
dotnet build NuclearNightVision/NuclearNightVision.csproj -c Release
```

`scripts/install-mod.sh` builds the mod and copies it into the game's plugin folder.
