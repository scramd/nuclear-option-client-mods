<img src="docs/assets/icon.png" alt="NuclearSatelliteMap" width="96" height="96">

# NuclearSatelliteMap

`NuclearSatelliteMap` is a client-side `Nuclear Option` BepInEx mod that replaces the in-game map image with satellite imagery. Water is transparent, so the sea shows the map background (expanded map) or the world behind the HUD (minimized map).

The imagery is rendered from the game's own terrain, roads, buildings and trees. The default data has four times the native map resolution: 5 m per pixel instead of 20 m, so it stays sharp when you zoom in.

## Features

- Satellite imagery on the expanded map and the HUD minimap
- Water fully transparent, with a soft coastline
- Separate opacity for the expanded and minimized map, applied live
- Optional native map behind the imagery, visible through water and transparency
- Map icons, grid lines, labels and other map mods (trails, player names) stay above the imagery
- Imagery is chosen by the map's size and native image size; unknown maps keep the native map

## Requirements

- `Nuclear Option`
- `BepInEx 5`

## Installation

The release ZIP includes Inverno, Heartland and Ignus at 5 m per pixel (about 637 MiB of data). Bridges stay visible over transparent water.

**Modpack users** get the plugin only. Copy the three `.nosat` files from the ZIP's `NuclearSatelliteMap/maps/` folder to `BepInEx/NuclearSatelliteMap/`. Replace older files for those maps.

For a manual installation without a modpack:

1. Install BepInEx for `Nuclear Option`.
2. Extract the `NuclearSatelliteMap` folder into `BepInEx/plugins/`.

```text
BepInEx/
  plugins/
    NuclearSatelliteMap/
      NuclearSatelliteMap.dll
      DATA-NOTICE.md
      maps/
        heartland-035.nosat
        ignus-035.nosat
        inverno-035.nosat
```

A custom `Data Folder` overrides both default locations. With that setting empty, the mod searches `BepInEx/NuclearSatelliteMap/` before the plugin’s `maps/` folder. Remove older copies of the same maps to avoid loading stale imagery.

The map data is derived from Nuclear Option game data and is not covered by the GPL license of the code. See `DATA-NOTICE.md`.

## Configuration

Config file: `BepInEx/config/dev.dikka.nuclearsatellitemap.cfg`. All values apply while playing through Configuration Manager.

```ini
[General]
Enabled = true
Data Folder =
## Full (5 m per pixel) or Half (10 m per pixel, a quarter of the GPU memory)
Texture Detail = Full

[Visibility]
Use On Expanded Map = true
Use On Minimized Map = true
## Overall opacity of the satellite layer; water is always transparent
Expanded Map Opacity = 0.8
Minimized Map Opacity = 1
## Native map image behind the satellite layer
Native Map Opacity = 0
```

Tuning tips:

- Minimized map hides too much of the view: lower `Minimized Map Opacity`.
- You want a sea back: raise `Native Map Opacity` to show the native map's sea through the transparent water.
- Low on GPU memory or loading stutters: set `Texture Detail` to `Half`.

Version 0.1.1 changes the `Expanded Map Opacity` default from 1 to 0.8. An existing config keeps its saved value. It also removes the land/water opacity and color settings: imagery shows in its original colors, land is opaque and water is transparent. Old entries left in an existing config are ignored.

## Memory

The data files are deflate-compressed: about 106 MiB for Heartland, 24 MiB for Ignus and 507 MiB for Inverno. When a mission loads its map, a worker thread reads and inflates the file. The main thread then uploads it as BC3 (DXT5) GPU textures with full mip chains.

| Map | Image | Textures | GPU memory, Full | GPU memory, Half |
|---|---|---|---|---|
| Heartland | 16384 x 16384 | 1 | 341 MiB | 85 MiB |
| Ignus | 32768 x 16384 | 2 (west/east halves) | 683 MiB | 171 MiB |
| Inverno | 32768 x 32768 | 4 | 1365 MiB | 341 MiB |

GPUs limit one texture to 16384 pixels per side, so larger maps are split into tiles. The tiles' mip levels are cut from one pyramid of the whole map, so the tiles meet without a visible seam. The upload can cause a short hitch, normally during mission loading. Only the current map is kept, and later missions on the same map reuse it. Files from older versions (10 m, one texture) still load.

## Data sources

The 0.35 files use 1 m renders downsampled to 5 m per pixel. The older `tools/build_satellite_data.py` uses the tile catalog and terrain geometry. That workflow can miss bridges and does not reproduce the bundled images.

Keep game-derived data out of source and packs. The release tool checks each file in `dist/satellite-maps/v2/` against the SHA-256 values in `tools/nomnom-mirrors.toml` before adding it to the ZIP. A rebuild requires new pins and a version bump.

## Local development install

```bash
./scripts/install-mod.sh -v
```

The install script copies only the plugin. Copy the data files to `BepInEx/NuclearSatelliteMap/` yourself.

## Building

```bash
dotnet build NuclearSatelliteMap.csproj -c Release
```
