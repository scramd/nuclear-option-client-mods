# Nuclear Option client mods

Source for regular (non-VR) BepInEx 5 client mods for Nuclear Option.
This repository holds published source snapshots and releases only, not the
private development history.

## Install

Download a ZIP from [Releases](https://github.com/scramd/nuclear-option-client-mods/releases). With BepInEx 5 installed,
extract the mod folder into `BepInEx/plugins/`. See the mod README for settings.

For a pack, import the entire `.nommpack` in NOMM. Import disables other
nonprotected mods. Full also asks NOMM for the external mods listed in
[modpack-extras.toml](tools/modpack-extras.toml). Neither pack contains satellite imagery.
Copy the `.nosat` files from the NuclearSatelliteMap release ZIP to
`BepInEx/NuclearSatelliteMap/`, replacing older copies.

## Mods

| Mod | Version | Plugin ID | Description |
| --- | --- | --- | --- |
| [<img src="NuclearChat/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearChat/) [`NuclearChat`](NuclearChat/) | 0.1.2 | `com.scramd.nuclearchat` | Scroll through chat history, expand grouped events and adjust the size and timing of chat and kill feed messages. |
| [<img src="NuclearConnectivity/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearConnectivity/) [`NuclearConnectivity`](NuclearConnectivity/) | 0.2.8 | `dev.dikka.nuclearconnectivity` | Client-side Nuclear Option mod for external integrations, currently Steam Timeline combat markers. |
| [<img src="NuclearControllerGestures/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearControllerGestures/) [`NuclearControllerGestures`](NuclearControllerGestures/) | 0.2.4 | `dev.dikka.nuclearcontrollergestures` | Configurable additive controller double-press bindings for native button actions; original controls remain available. |
| [<img src="NuclearDeathBlackout/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearDeathBlackout/) [`NuclearDeathBlackout`](NuclearDeathBlackout/) | 0.2.8 | `dev.dikka.nucleardeathblackout` | Client-side Nuclear Option mod that cuts to black and briefly mutes audio when the local main pilot dies. |
| [<img src="NuclearDelivery/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearDelivery/) [`NuclearDelivery`](NuclearDelivery/) | 0.1.10 | `dev.dikka.nucleardelivery` | Missile and bomb delivery counters on the target camera and cockpit MFD: flight, reported armor contact and lost deliveries. |
| [<img src="NuclearDualSense/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearDualSense/) [`NuclearDualSense`](NuclearDualSense/) | 0.1.6 | `com.scramd.nucleardualsense` | Client-side Nuclear Option mod for the Sony DualSense controller: touchpad movement and zoom on the expanded map, adaptive rudder triggers driven by the aircraft's live rudder force, USB HD haptics and optional gyro head look. |
| [<img src="NuclearHold/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearHold/) [`NuclearHold`](NuclearHold/) | 0.5.0 | `com.scramd.nuclearhold` | Hold altitude and heading or follow a flight path. Adjust targets with the stick. Includes terrain avoidance for planes and helicopters in forward flight. |
| [<img src="NuclearInfantry/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearInfantry/) [`NuclearInfantry`](NuclearInfantry/) | 0.1.1 | `com.scramd.nuclearinfantry` | Watch UH-90 Ibis passengers deploy in pairs, guard the perimeter during a base capture and board again. Visual only. |
| [<img src="NuclearMapFocus/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMapFocus/) [`NuclearMapFocus`](NuclearMapFocus/) | 0.1.0 | `dev.dikka.nuclearmapfocus` | Client-side Nuclear Option mod that keeps the camera still while you use the expanded map: the mouse wheel zooms only the map and the right mouse button does not turn the view. |
| [<img src="NuclearMapMarkings/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMapMarkings/) [`NuclearMapMarkings`](NuclearMapMarkings/) | 0.1.8 | `dev.dikka.nuclearmapmarkings` | Client-side Nuclear Option mod that adds pilot markings to the dynamic map and minimap: runways with approach centerlines, range rings and predicted paths, each with its own full-map and minimap switch. |
| [<img src="NuclearMapPan/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMapPan/) [`NuclearMapPan`](NuclearMapPan/) | 0.1.2 | `dev.dikka.nuclearmappan` | Zoom farther out on the expanded map and adjust controller pan speed and fine positioning. |
| [<img src="NuclearMapPlayerNames/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMapPlayerNames/) [`NuclearMapPlayerNames`](NuclearMapPlayerNames/) | 0.2.9 | `dev.dikka.nuclearmapplayernames` | Client-side Nuclear Option mod that shows multiplayer usernames next to player-controlled aircraft on the dynamic map. |
| [<img src="NuclearMapTrails/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMapTrails/) [`NuclearMapTrails`](NuclearMapTrails/) | 0.1.7 | `dev.dikka.nuclearmaptrails` | Client-side Nuclear Option mod that draws fading, altitude-shaded flight trails behind player aircraft on the dynamic map, own team only by default. |
| [<img src="NuclearMinimap/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearMinimap/) [`NuclearMinimap`](NuclearMinimap/) | 0.7.1 | `dev.dikka.nuclearminimap` | Choose the HUD minimap orientation. Zoom automatically for taxi and takeoff, or adjust the zoom by hand. |
| [<img src="NuclearNightVision/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearNightVision/) [`NuclearNightVision`](NuclearNightVision/) | 0.1.2 | `dev.dikka.nuclearnightvision` | Client-side Nuclear Option mod that fades smoothly into and out of night vision instead of switching instantly, with configurable fade times. |
| [<img src="NuclearSatelliteMap/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearSatelliteMap/) [`NuclearSatelliteMap`](NuclearSatelliteMap/) | 0.3.1 | `dev.dikka.nuclearsatellitemap` | Satellite imagery with transparent water on the native map, with per-view opacity. Includes Inverno, Heartland and Ignus at 5 m per pixel. |
| [<img src="NuclearSpectator/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearSpectator/) [`NuclearSpectator`](NuclearSpectator/) | 0.1.17 | `dev.dikka.nuclearspectator` | Client-side Nuclear Option mod that improves spectating: the HUD, cockpit screens and moving stick in the cockpit view of the aircraft you watch, correctly spinning rotors on helicopters already in flight, an info panel and next/previous aircraft keys. |
| [<img src="NuclearTargeting/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearTargeting/) [`NuclearTargeting`](NuclearTargeting/) | 0.2.9 | `dev.dikka.nucleartargeting` | Client-side alternative target selection with optional cycling and tap-selection caps. |
| [<img src="NuclearTrackAge/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearTrackAge/) [`NuclearTrackAge`](NuclearTrackAge/) | 0.2.0 | `dev.dikka.nucleartrackage` | Client-side Nuclear Option mod that annotates stale enemy target tracks with how old the last known position is. |
| [<img src="NuclearUnits/docs/assets/icon.png" alt="" width="40" align="middle">](NuclearUnits/) [`NuclearUnits`](NuclearUnits/) | 1.2.10 | `dev.dikka.nuclearunits` | Client-side Nuclear Option mod that lets players choose units per HUD readout instead of relying only on the game's global metric/imperial setting. |

## Build requirements

- The .NET 10 SDK.
- A Nuclear Option client with BepInEx 5 installed.
- The game and BepInEx reference assemblies from your own installation. They are
  proprietary, are not part of this repository, and must not be committed or
  redistributed. Point the build at them with the two settings below.

## Build

```bash
git clone https://github.com/scramd/nuclear-option-client-mods.git
cd nuclear-option-client-mods
cp .env.example .env   # then edit the paths for this machine
set -a; source .env; set +a
```

Set `NO_MANAGED_DIR` to the game `NuclearOption_Data/Managed` folder and
`NO_BEPINEX_CORE_DIR` to the `BepInEx/core` folder, as environment variables or
as the MSBuild properties `NuclearOptionManagedDir` and `BepInExCoreDir`:

```bash
dotnet build NuclearChat/NuclearChat.csproj -c Release \
  -p:NuclearOptionManagedDir="/path/to/NuclearOption_Data/Managed" \
  -p:BepInExCoreDir="/path/to/BepInEx/core"
```

Build every project listed above the same way. Building does not install
anything: copy a built plugin into `BepInEx/plugins/<ModName>/` yourself.

## Checks

The `tests/` folder holds dependency-free logic checks, a metadata check against
your own client assemblies, and runtime acceptance notes in `tests/SMOKE-TESTS.md`.
Passing offline checks does not prove in-game behavior; see the notes for what
still needs a real client.

## Licensing

This README does not grant a license. Rights in this source are governed by a
`LICENSE` file where one is supplied, and third-party material by the
`THIRD-PARTY-NOTICES.txt` files beside the affected code.
