<img src="docs/assets/icon.png" alt="NuclearSpectator" width="96" height="96">

# NuclearSpectator

`NuclearSpectator` is a client-side `Nuclear Option` BepInEx mod that improves spectating other aircraft.

## Features

- **Cockpit view with a working cockpit:** when you have no aircraft of your own and look from another aircraft's cockpit, the mod builds that aircraft's native cockpit displays, the same ones its pilot sees. Its HUD is off by default (Show HUD):
  - HUD: compass, pitch ladder, flight path marker, the helmet speed/altitude/heading readouts, the aircraft's own HUD gauges and its damage display. In 0.35, Show HUD also controls the 3D overlay. Moving outside the aircraft or hiding the game interface hides that overlay even with Show HUD on. It returns when you are back inside with the interface visible.
  - Cockpit screens: the MFD radar screen, clock and the aircraft's instrument pages.
  - The cockpit stick and throttle move with the pilot's inputs.
  - A target camera on the cockpit screens, aimed at the pilot's first selected target. Other players' aircraft have no native target camera on your client, so the mod builds one from the game's own camera rig. The game's target information overlay is not shown. Older versions of NuclearMinimap can take this screen if their cockpit map is enabled.
  - The weapon and target HUD (target boxes, weapon reticles) stays hidden: it is built around your own target selection.
  - Leaving the cockpit view, switching aircraft or spawning your own aircraft removes all of it again.
- **Move around in the cockpit view:** while you spectate from a cockpit, the free-camera move controls (left stick, or WASD) move your view relative to where you look; on a gamepad the right trigger moves up and the left trigger down. The view stays attached to the aircraft, up to 25 m away. Speed follows a curve: slow near the stick centre for fine moves, 10 m/s at full stick. Hold Fast Move (Left Shift or the gamepad's A button) for four times the speed; it eases in and out. Beyond 1.5 m you see the aircraft's outside and its pilot instead of the cockpit interior. The view reset control (Center) glides back to the pilot's eye point in under a second; moving stops the glide. A binding (Return To Seat, unbound by default) does the same glide in addition to Center, without resetting where you look. A binding (Lock Horizon, unbound by default; a key, gamepad button or joystick button) switches to a level view: it follows the aircraft's heading but not its pitch or roll, and mouse look and head tracking turn, tilt and roll relative to the horizon. Locking and unlocking turn the view smoothly over 0.6 s instead of jumping.
- **Rotors that spin:** a helicopter (or propeller aircraft) that is already flying when it first appears on your client, for example after you join a server or start spectating, now starts with its rotors at flight speed. Without the mod, the game starts them folded and stopped, and they take about half a minute to spin up while the aircraft flies, which looks broken in every view. This applies only while you spectate; nothing changes while you fly.
- **No empty HUD:** while you have no aircraft, the game no longer shows its HUD with placeholder text (weapon name, ammo), for example after you close the map in a cockpit view.
- **Hide UI in steps (F10):** each press goes to the next step, for clean video and screenshots: first the game's interface (HUD, chat, kill feed, map, panels) is hidden and this mod's info panel stays; then everything is hidden; then everything shows again. Cockpit screens stay on. It works only while you spectate: while you fly it does nothing, and getting an aircraft shows everything again. The pause menu and full map still show.
- **Info panel:** pilot, aircraft type, speed, altitude (sea level and above ground) and heading of the aircraft you follow, at the bottom of the screen. Off in the cockpit view by default (Show In Cockpit View).
- **Cockpit view first:** when you start following an aircraft without one of your own (from the map, the scoreboard, the game's spectate controls or the aircraft keys), you see it from the cockpit instead of from outside. Switching from the outside view of one aircraft to another stays outside, and switching from a cockpit view stays in the cockpit.
- **Manual switching only.** If the aircraft you follow is lost, the mod waits for you to choose another aircraft.
- **Next/previous aircraft keys:** follow the next or previous aircraft, players sorted by name, optionally AI after them. From the cockpit view you stay in the cockpit view. Players in a team cycle through their own team. They are unbound by default; bind them in Configuration Manager (F1).

Everything uses the game's own prefabs and units. Nothing applies while you fly your own aircraft, and nothing is sent to the server.

## Requirements

- `Nuclear Option`
- `BepInEx 5`

## Installation

1. Install BepInEx for `Nuclear Option`.
2. Build the mod or download a release archive.
3. Extract the `NuclearSpectator` folder into `BepInEx/plugins/`.

```text
BepInEx/
  plugins/
    NuclearSpectator/
      NuclearSpectator.dll
```

## Configuration

Config entries are created automatically after the mod loads.

Main config file:

- `BepInEx/config/dev.dikka.nuclearspectator.cfg`

Bindings (Hide All UI, Fast Move, Lock Horizon, Return To Seat, Next Aircraft, Previous Aircraft): in F1, select **Add binding** and press a key (with Ctrl, Shift or Alt for a combination), a mouse button, a gamepad button, trigger or D-pad direction, or a joystick button, hat or axis direction. **Remove** deletes one control. A gamepad binding works on any gamepad; a joystick binding belongs to that device and waits while it is disconnected. Bindings add to the game's own bindings. They do nothing while you type, in the pause menu, with F1 open or without focus; Lock Horizon also waits while the full map is open. The first time a bound control fires, the log records it (`Binding 'Lock Horizon' fired from ...`).

Defaults:

```ini
[General]
Enabled = true
Hide All UI = F10

[Cockpit View]
Show HUD = false
Show Cockpit Screens = true
Animate Stick And Throttle = true
Show Target Camera = true
Hide Empty HUD = true

[Cockpit Movement]
Enabled = true
## Metres per second at full stick
Move Speed = 10
## 1 is linear
Stick Curve = 2
Fast Move = LeftShift; Gamepad:ButtonSouth
Fast Move Multiplier = 4
## Metres
Max Distance = 25
Show Exterior Beyond = 1.5
Triggers Move Up And Down = true
Lock Horizon =
Return To Seat =

[Rotors]
Fix Rotors Of Aircraft Already In Flight = true

[Info Panel]
Show Info Panel = true
Show In Cockpit View = false
Font Size = 22

[Aircraft Cycling]
Next Aircraft =
Previous Aircraft =
Include AI Aircraft = false
Keep Cockpit View = true

[Following]
Start In Cockpit View = true
```

All values apply live through Configuration Manager. Changing a cockpit setting rebuilds the current cockpit view.

## How it works

The game creates an aircraft's HUD gauges and damage display (`AircraftParameters.StatusDisplay` and `HUDExtras`) only for your own aircraft, and its cockpit creates the MFD screen (`TacScreen`) only for the aircraft on your `CombatHUD`. While you spectate in a cockpit, the mod instantiates the same prefabs for the followed aircraft and enables its `Cockpit` animation.

Several native components look up their aircraft through `CombatHUD.aircraft` or `GameManager.GetLocalAircraft`, which are empty while you spectate. Harmony transpilers rewrite exactly those reads in the HUD and MFD app managers, the artificial horizon, the pylon, engine and radar-warning displays and the helmet display. The rewritten read returns the native value, or the spectated aircraft only while one of the mod's own copies (or the helmet display, during a spectator cockpit view) runs. `CombatHUD.aircraft` itself is never written, so targeting, input and other mods see no change.

Some native components never unsubscribe from aircraft events, because they normally live until the aircraft is disabled. Before the mod removes its copies early, it removes every event handler that points to them, so a later aircraft event cannot fail on a destroyed component.

`CameraStateManager.SetFollowingUnit` always switches to the outside (orbit) view. A postfix switches to the cockpit view when you have no aircraft and the view before was nothing (or a lost aircraft) or another aircraft's cockpit. After a loss the game can follow the ejected pilot or return to the free camera. The mod never picks another aircraft for you.

Remote aircraft choose their rotor and propeller start state in `Unit.onInitialize`, at their spawn point and before the first network position arrives. The first network position calls `Aircraft.SpawnedInPosition`, which measures the real radar altitude and already warm-starts the turbines. The mod repeats the native rotor and propeller start at that moment, with the game's own airborne test.

The game log lists, once per aircraft type, which native components the spectator cockpit created. It also reports any failure once, with its stack, and disables only the affected part.

## Local Development Install

For local installs during development:

1. Copy the workspace `.env.example` to `.env`
2. Set `STEAMAPPS_DIR`
3. Run:

```bash
./scripts/install-mod.sh -v
```

## Building

```bash
dotnet build NuclearSpectator.csproj -c Release
```

Build output:

- `bin/Release/NuclearSpectator.dll`
