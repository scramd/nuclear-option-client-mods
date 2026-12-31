<img src="docs/assets/icon.png" alt="NuclearDualSense" width="96" height="96">

# NuclearDualSense

`NuclearDualSense` is a client-side `Nuclear Option` mod for the Sony DualSense controller. The touchpad controls the third-person orbit camera and moves and zooms the expanded map, L2/R2 push back like rudder pedals with live forces from your aircraft's physics, USB HD haptics drive the voice-coil actuators on channels 3 and 4, and (optionally) turning the controller turns your cockpit view.

## Features

- In third-person orbit view, swipe with one finger to look around your aircraft. Lift to stop turning. The camera keeps its angle. Swipes respect the game's pitch inversion and slow down at high zoom. Pinch two fingers together to pull back. Spread them to move closer. Orbit starts at the closest distance. Fixed chase views are unchanged.
- Click the touchpad to open and close the expanded map (same rules as the game's Map key, including the mission editor's map tab)
- Pinch zoom uses the expanded map's normal limits. With NuclearMapPan 0.1.2 installed, it also follows that mod's Minimum Zoom setting.
- Two touchpad map modes:
  - **CenteredReticle** (default): one finger moves the map under a small aim mark in the middle, two fingers pinch or spread to zoom. The game's controller Select button picks what is under the mark. When you move the mouse, Select uses the mouse again until you touch the pad.
  - **MousePointer**: one finger moves the mouse pointer; two fingers move the map and pinch or spread to zoom.
- Adaptive rudder triggers: L2 is the left rudder pedal, R2 the right one. The resistance is the game's own live physics force on your yaw parts, scaled to each aircraft, with no airspeed setting.
  - Fixed-wing aircraft: the aerodynamic force the game computes for each rudder. Right rudder loads R2 and left rudder loads L2, so the pedal you hold stiffens as the rudder takes load, more at high speed and in thick air. Split rudders add their real drag on their own pedal. Losing a rudder makes the triggers go slack; on twin-tail aircraft the side that lost its tail feels lighter.
  - Helicopters and VTOL aircraft: the live thrust of tail rotors and yaw fans, the side force of yaw nozzles and the thrust of split-thrust engines; damage lowers it.
  - On the ground: a light steering feel from the load on the steering wheels.
  - Optional fixed, even trigger resistance when the adaptive triggers are off.
  - While the rudder has any force, every zone of the pull keeps at least the lowest resistance level; only no force (a lost rudder, triggers off) leaves the trigger free. Rounding error carries from zone to zone, so in-between strengths alternate between the two nearest of the controller's 8 levels instead of all rounding the same way.
  - Test Strength Override sends one raw level (1 to 8) along the whole pull, to feel each hardware step.
- The triggers go free whenever you are not flying: no aircraft or a destroyed one, the pause menu, the game window not focused, the mod switched off, leaving a mission and quitting.
- Gyro head look (off by default): turn or tilt the controller to look around the cockpit. It adds to the right stick, the mouse and a head tracker such as TrackIR, and never switches them off. Hold (default), Toggle or AlwaysOn; a recenter binding and the game's own view reset (Center) glide it back. Presets: **Normal** for full cockpit look, **TrackIRFine** for small corrections on top of a head tracker, **Custom** for your own limits.
- USB HD haptics (Windows, USB connection): streams synthesized 48 kHz stereo haptics to the DualSense voice-coil actuators on channels 3 and 4 while keeping speaker channels 1 and 2 strictly silent. Covers gun fire, AoA/transonic buffet, damage hits and explosions, touchdown thumps, engine/rotor hum, and runway wheel roll, plus an F1 test pulse button. Stays safely inactive over Bluetooth or when Windows does not expose a 4-channel DualSense endpoint.
- No in-flight touchpad gestures, and the touchpad never selects or deselects anything on its own.

## Settings

`BepInEx/config/com.scramd.nucleardualsense.cfg`, or F1 with Configuration Manager. Changes apply at once.

| Setting | Default | Meaning |
|---|---|---|
| General / Enabled | true | Master switch for everything below |
| Touchpad Look / Enabled | true | Swipe to look and pinch to zoom in orbit view |
| Touchpad Look / Zoom Sensitivity | 1.5 | Pinch and spread sensitivity, independent of the map |
| Touchpad Look / Sensitivity | 1 | At normal zoom, a full-width swipe turns 180 degrees at 1 |
| Touchpad Map / Enabled | true | Touchpad on the expanded map |
| Touchpad Map / Click Toggles Map | true | Touchpad click opens and closes the expanded map |
| Touchpad Map / Cursor Mode | CenteredReticle | `CenteredReticle` or `MousePointer` (see above) |
| Touchpad Map / Pan Sensitivity | 1 | How far the map moves; 1 is about one map width for a swipe across the pad (0.2 to 4) |
| Touchpad Map / Zoom Sensitivity | 1.5 | How much a pinch or spread zooms (0.25 to 4) |
| Touchpad Map / Pointer Sensitivity | 1 | MousePointer mode: 1 moves the pointer one screen width for a swipe across the pad (0.2 to 4) |
| Touchpad Map / Invert Pan | false | Off: your finger moves the view across the map like a stick. On: the map follows your finger like a phone screen |
| Touchpad Map / Reticle Size | 1 | Size of the aim mark (0.5 to 2.5) |
| Touchpad Map / Reticle Opacity | 0.7 | Visibility of the aim mark; it fades further while the mouse is in use (0.1 to 1) |
| Adaptive Triggers / Enabled | true | Rudder-pedal resistance from the live aircraft |
| Adaptive Triggers / Overall Strength | 1 | Firmness at full load (0 to 1); 1 reaches level 8 of 8, 0.8 stopped at about 6. A saved 0.8 from an earlier build moves to 1 once (`[Internal] Defaults Revision` 1) |
| Adaptive Triggers / Stiffness Curve | 1.5 | 1 rises evenly along the pull; higher keeps the start light and the end stiff (0.5 to 3) |
| Adaptive Triggers / Minimum Resistance | 0.12 | Light resistance that stays while the rudder works, even when slow (0 to 0.5) |
| Adaptive Triggers / Ground Steering Feel | 0.3 | Resistance while taxiing; 0 turns it off (0 to 1) |
| Adaptive Triggers / Linear Triggers When Disabled | false | With Adaptive Triggers off: a fixed, even resistance while flying instead of free triggers |
| Adaptive Triggers / Linear Trigger Strength | 0.45 | Firmness of that fixed resistance (0 to 1) |
| Adaptive Triggers / Test Strength Override | 0 | Feel test: 1 to 8 sends that raw level on all ten zones of both triggers while flying, with or without Adaptive Triggers; 0 is off |
| Gyro Head Look / Enabled | false | Turn the cockpit view with the controller's motion sensor |
| Gyro Head Look / Activation Mode | Hold | `Hold`: works while Activate Binding is held, glides back on release (needs a binding). `Toggle`: each press switches it on or off; off glides back. `AlwaysOn`: always works in the cockpit view |
| Gyro Head Look / Activate Binding | (unbound) | Control for Hold and Toggle. Unbound so it cannot take a flight control; pick one you do not fly with (the game still does its own action for it) |
| Gyro Head Look / Recenter Binding | (unbound) | Glides the gyro offset back to the centre. The game's Center action does this too |
| Gyro Head Look / Feel Preset | Normal | `Normal`: the sliders below, limited to the game's own look range (±165° yaw, ±65° pitch). `TrackIRFine`: sensitivities × 0.35, limited to ±25° / ±15°, smoothing × 2 + 0.03 s. `Custom`: every slider as set, including Max Yaw and Max Pitch |
| Gyro Head Look / Yaw Sensitivity | 2 | View degrees per controller degree, left/right (0.1 to 8) |
| Gyro Head Look / Pitch Sensitivity | 2 | View degrees per controller degree, up/down (0.1 to 8) |
| Gyro Head Look / Invert Yaw | false | Turn the other way |
| Gyro Head Look / Invert Pitch | false | Tilt the other way |
| Gyro Head Look / Max Yaw | 165 | Custom only: yaw limit in degrees (5 to 165) |
| Gyro Head Look / Max Pitch | 65 | Custom only: pitch limit in degrees (5 to 89); the total view never passes straight up or down |
| Gyro Head Look / Smoothing | 0.04 | Follow time constant in seconds; 0 follows at once (0 to 0.5) |
| Gyro Head Look / Deadzone | 1 | Turn rates below this (deg/s) are ignored, against tremor and drift; faster turns lose this amount (0 to 10) |
| Gyro Head Look / Recenter Time | 0.3 | Seconds to glide about 95% back to the centre; 0 snaps (0 to 2). Gyro input is ignored during the glide |
| USB HD Haptics / Enabled | true | Stream synthesized HD haptics to the USB DualSense 4-channel audio device (channels 3 and 4; speaker channels 1 and 2 stay silent) |
| USB HD Haptics / Overall Strength | 0.8 | Master gain for all USB HD haptic effects (0 to 1) |
| USB HD Haptics / Weapons Strength | 0.9 | Strength of gun fire pulses (0 to 1) |
| USB HD Haptics / Buffet And Damage Strength | 0.85 | Strength of AoA/transonic buffet, explosions, hits and touchdown thumps (0 to 1) |
| USB HD Haptics / Engine Strength | 0.35 | Subtle continuous engine and rotor texture tied to RPM (0 to 1) |
| USB HD Haptics / Ground Roll Strength | 0.5 | Runway rolling texture while wheels have weight on them (0 to 1) |
| USB HD Haptics / Test Haptic Pulse | button | Plays a short left-then-right test sweep on channels 3 and 4 |

## Requirements

- `Nuclear Option`
- `BepInEx 5`
- Rewired's internal DualSense driver (USB or Bluetooth) provides touch gestures, gyro and adaptive triggers. With DirectInput on Windows, a single standard USB DualSense supports orbit swipes, map clicks, dragging and pinch zoom. Gyro and trigger resistance still require the internal driver. USB audio haptics run separately. If Steam Input presents a virtual Xbox controller, the mod cannot identify the pad as a DualSense.

## How it works

- Rewired supplies the touchpad button. Its `DualSenseExtension` also provides touch positions and trigger effects. When DirectInput identifies the controller without this extension, the mod reads the two touch positions from USB input report 0x01 while the expanded map or orbit view accepts input. This shared, read-only connection closes when both stop requesting positions. The reader keeps only the latest contacts. It skips ambiguous setups with multiple USB DualSense controllers.
- A prefix on `DynamicMap.MapControls` (expanded map only) moves the map's private position offset and calls the game's `SetZoomLevel`, clamped to the game's 1 to 40 range. The game's own code then keeps the map inside its edges. A transpiler on `DynamicMap.SelectFromMap` swaps its one mouse-position read for the reticle centre while the touchpad owns the selection point.
- The trigger force reads the local aircraft's live forces each frame, in newtons:
  - Rudders (`ControlSurface` with a yaw range): the force the game's aero job computed for the attached `AeroPart` in the last physics step (`AeroPart.JobFields` → `AeroPartFields.force`, used only while `hasForce` is set; a freed or missing pointer reads as no force). Its yaw moment about the centre of mass, divided by the arm, gives a signed yaw force: nose-right force loads R2, nose-left force loads L2. Full load is `0.5 × 1.225 × cornerSpeed² × wingArea × 1` (lift coefficient 1 at the aircraft's own corner speed in sea-level air).
  - Split rudders: the game's split drag, `splitAmount × splitDrag × air density × airspeed²`, against the same drag fully open at corner speed, on the pedal given by `yawSplitFactor`.
  - Tail rotors (`RotorShaft` with yaw collective): `GetThrust()` against the ideal hover thrust of the disc at nominal power, `(2 × 1.225 × π × bladeLength² × nominalPower²)^(1/3)`. Yaw fans (`DuctedFan`): `GetThrust() / GetMaxThrust()`.
  - `Turbofan`/`Turbojet`: split-thrust engines `GetThrust() / GetMaxThrust()` on their pedal; yaw nozzles the side force `thrust × sin(nozzleAngles.y)` against full thrust at full deflection.
  - `LandingGear` (steering or differential brakes) on the ground: spring plus damping force against the force at half suspension travel, times Ground Steering Feel.
  - Damage still counts through the minimum resistance: `AeroPart` effectiveness, rotor condition, part hit points; detached, locked or dead parts give nothing.
  - Once per aircraft the log lists the yaw parts with their full-load forces, then the first non-zero and the first strong force sample (newtons, loads and zone bytes).
- The ten-zone `DualSenseTriggerEffectMultiplePositionFeedback` effect is sent only when its quantized value changes, at most 30 times per second. Zone levels use error diffusion (round half down, carry the rest into the next zone) with a floor of level 1 whenever the force is above zero; a force that quantizes to zero (below 1/64) turns the trigger off.
- Gyro head look reads `DualSenseExtension.GetGyroscopeValue()`. In Rewired's DualSense driver this is not a rate: it sums, over the input reports since Rewired's last update, the raw value × 2000/32767 (deg/s per count) × each report's sensor time step, with x and y negated. So it is the degrees turned during the frame, in Unity axes; the mod reads +y as turn right and −x as tilt up, and divides by the frame time only for the deadzone. The log prints the first non-zero reading (degrees, frame time, implied deg/s, the raw value) to confirm this on real hardware.
- A Harmony prefix and postfix on `CameraCockpitState.UpdateState`. The game writes the native look (stick or mouse pan and tilt, or `HeadTrackerManager.GetOffset` with a head tracker) to the camera's local rotation; the postfix adds the gyro yaw about the cockpit's up axis and the gyro pitch about the view's right axis. The prefix puts the game's own rotation back first, because the game smooths from the camera's current angles and must not see the offset. The gyro freezes (keeps its offset, reads no input) while flight controls are off, on the expanded map, in a menu or without window focus, and resets when the view leaves the cockpit or the pilot dies.
- USB HD haptics opens the active Windows WASAPI `"Wireless Controller"` / `"DualSense"` render endpoint (requiring 4+ channels at 48 kHz) from a background worker thread, writing zero on channels 1–2 and synthesized haptics on channels 3–4. A defensive Harmony postfix on Rewired's `DualSenseDriver` HID output builder clears `HapticsSelect` (`0x02`) and `CompatibleVibrationMode` (`0x01`/`0x04`) while streaming so adaptive trigger updates do not switch the firmware off USB audio haptics.

## Installation

1. Install BepInEx for `Nuclear Option`.
2. Build the mod or download a release archive.
3. Extract the `NuclearDualSense` folder into `BepInEx/plugins/`.

## Build

From the repository root:

```bash
set -a; source .env; set +a
dotnet build NuclearDualSense/NuclearDualSense.csproj -c Release
```

`scripts/install-mod.sh` builds the mod and copies it into the game's plugin folder.

The engine-independent math checks (touch gestures, pan and zoom, trigger profile and dithering, rudder damage, gyro look) run with:

```bash
dotnet run --project NuclearDualSense/tests/LogicChecks -c Release
```
