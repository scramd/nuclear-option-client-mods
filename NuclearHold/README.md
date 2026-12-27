<img src="docs/assets/icon.png" alt="NuclearHold" width="96" height="96">

# NuclearHold

`NuclearHold` flies pitch and roll for your aircraft. You control throttle or collective. Each mode has its own binding. You can also use one button for Altitude Hold and Vector Hold.

| Toggle Hold | What it holds | Small stick movements |
|---|---|---|
| One tap | Altitude above sea level and nose heading | 2 m (10 ft) up or down and 5° left or right |
| Two taps | Direction of travel over the ground, including climb or descent angle | 0.5° up or down and 1° left or right |

Repeat the active mode's gesture to disengage. Use another mode's binding or gesture to switch directly. A large stick movement gives you control immediately. In Vector Hold the diamond with three lines shows your actual flight path. The VEC readout shows the selected course and angle.

It works in planes, and in helicopters in forward flight (above 60 m/s). It does not switch on in the VL-49 Tarantula.

## Installation

Install BepInEx 5. Extract the `NuclearHold` folder from `NuclearHold.zip` into `BepInEx/plugins/`. Use Configuration Manager (F1) to change settings.

## Features

- Four optional bindings adjust the same targets as the stick. Hold one to repeat. In Altitude Hold and Terrain Follow, after about 1.5 seconds each vertical step increases to 10 m (50 ft)
- Snap To Step (default on): a step goes to the next multiple of its size. From 233° a step right gives 235°, then 240°
- Stick Adjust (default on): a small push of the stick steps the targets, left and right for the heading, back and forward for the altitude. A short flick is one step, and a held small push repeats like a held binding. A large push switches the hold off and gives you the aircraft
- Small corrections request at most 5° of bank per degree of remaining error. Large turns can use the full G Limit (default 6.5 g)
- The throttle stays with you, and in a helicopter the collective
- Helicopters (SAH-46 Chicane, UH-90 Ibis): the same hold, with the limits of a rotor. It turns with less g (about 2 g on the Ibis at 100 m/s, 1.4 g on the Chicane at 80 m/s) and climbs or descends at most 10° steep
- The hold switches itself off when it cannot reach or keep the target, on the ground, when the pilot blacks out, when the aircraft is lost, and while the game's auto hover is on
- While the hold is on, the HUD shows the target heading beside the heading number, a marker on the compass tape, and the target altitude above the climb rate. The classic HUD uses boxes. The 3D HUD uses square brackets and a caret on the tape.
- On the cockpit screen, a HOLD panel with both targets takes the place of the fuel, heat and throttle gauges. The gauges return when the hold goes off. The CI-22 Cricket has no such panel
- A short tone and a line in the game's message area when the hold switches on and off. The off line gives the reason

## How to use

1. In F1 under **Controls**, bind **Toggle Altitude Hold** and **Toggle Vector Hold** to separate HOTAS buttons. Each acts on press. For one shared button, bind **Toggle Hold** instead or use it alongside the separate buttons.
2. On the shared button, tap once to capture your heading and altitude. Hold waits 0.30 seconds after release for a second tap. If you press again within that window, it captures your flight path instead. The aircraft needs space to level out from a climb or dive.
3. Change the targets with the bindings or a small push of the stick. The classic HUD boxes flash after each change. The 3D HUD targets briefly grow.
4. Repeat the same gesture or push the stick hard to fly by hand.

Wind can make the nose point away from the direction of travel. Vector Hold follows the direction of the flight-path marker. At a fixed climb angle, the climb rate increases with ground speed.

Target altitude steps use the unit of the HUD altitude readout (metres or feet), so they follow NuclearUnits. With Snap To Step a step goes to the next multiple of its size. With it off a step adds its size.

Small pushes count only from a real stick or gamepad. The mouse stick (the game's virtual joystick) does not step the targets, because it keeps its position when the mouse stops; a large mouse-stick deflection still switches the hold off. A stick that is already pushed when you switch the hold on counts only after it has come back to the centre. While the expanded map or the radial menu is open and the mouse stick is enabled in the game settings, the game does not read the stick, so use the toggle binding there: the bindings also work on the expanded map.

The hold does not switch on when you are in the VL-49 Tarantula, in a helicopter slower than 60 m/s (`too slow`), on the ground, blacked out, in a climb or dive steeper than the Switch-On Path Limit, or while the game's auto hover is on. The message area then shows `HOLD NOT AVAILABLE` and the reason.

## RTB

In F1 under **Controls**, bind **Toggle RTB**. Press it to fly to the nearest suitable friendly runway. **Next RTB Runway** cycles through the available runways. The HUD shows the base, runway number, direct distance to the approach end and target altitude. The compass marker gives the course to fly.

If the aircraft needs more room to line up, RTB flies away from the runway first. The HUD shows **RTB ALIGN** with the base and runway number, and the cockpit tab changes from **RTB** to **ALIGN**. With **Show Messages** on, a line names the runway and explains the turn once per outbound leg. There is no extra tone. The distance readout and **RTB** tab return when the aircraft turns onto final.

RTB holds cruise altitude when possible and allows room to turn and descend. It aims to join final 6 km out, about 315 m above the runway. **Take over on final to land.** At 3 km you get a tone and a message if enabled. Toggle RTB off or use a large stick movement with Stick Disengage enabled. Small adjustments are ignored during RTB.

If you stay hands-off, RTB levels out with a target of 10 m above the runway, climbs beyond the far end and sets up another approach. It alternates ends where permitted and flies back to the same approach on a one-way runway. A missed intercept can trigger another circuit early.

You control throttle, gear and flaps. Watch speed and traffic. RTB does not reserve the runway or guarantee clearance. Terrain avoidance can interrupt the approach. Loss of the friendly base or insufficient airspeed can disengage Hold.

## Terrain Follow

In F1, bind **Controls / Toggle Terrain Follow**. Press it in flight to hold your heading and aim for **20 m on the radar altimeter**. Press it again to disengage. Use Altitude Up and Down or small stick movements to change the height. The HUD shows `TF` and your selected height. The cockpit panel shows `AGL` (above ground level).

Terrain Follow eases the climb when it sees the far side of a crest and can command down to -0.85 g. Other modes keep the -0.7 g limit.

The aircraft climbs ahead of rising ground and descends as the ground falls away. The target is approximate. Speed, bank and available lift affect how closely you can follow the terrain. You control power and must be ready to take over. The mod does not steer around obstacles or evade threats.

## Terrain avoidance

The mod checks for collisions by sweeping a box along your flight path. The box uses the aircraft definition's dimensions, rotates with the aircraft and adds 1 m on each side by default. It approximates the airframe. It does not track individual stores or moving parts. The former Terrain Clearance setting no longer applies.

The mod allows room to roll level and pull out of a descent. During recovery, `CLB` shows the temporary altitude target. Vertical adjustments pause. Push the stick hard to take over.

By default, Altitude Hold keeps the higher altitude. Enable **Flight / Return To Previous Altitude** to let it descend after the original altitude has been clear for one second. Vector Hold levels out at 0° after avoidance. It does not resume a dive. Terrain Follow returns to your selected radar height after recovery.

The scan looks along the current path. A sharp turn, a narrow obstacle, insufficient power or a steep ridge can leave too little room to climb. Watch the terrain and control your speed.

## Settings

`BepInEx/config/com.scramd.nuclearhold.cfg`, or F1 with Configuration Manager. Changes apply at once.

| Setting | Default | Meaning |
|---|---|---|
| General / Enabled | true | Off: the mod does nothing and shows nothing. A running hold switches off without a message |
| Controls / Toggle Hold | (unbound) | One tap for Altitude Hold, two for Vector Hold |
| Controls / Toggle Altitude Hold | (unbound) | Immediately toggle heading and altitude hold |
| Controls / Toggle Vector Hold | (unbound) | Immediately toggle flight-path hold |
| Controls / Double Tap Window | 0.30 s | Set to 0 to disable double taps on Toggle Hold. Separate buttons still work. |
| Controls / Vector Course Step | 1° | Horizontal adjustment in Vector Hold |
| Controls / Vector Elevation Step | 0.5° | Vertical adjustment in Vector Hold |
| Flight / Terrain Avoidance | true | Collision avoidance in Altitude and Vector Hold. Always active in Terrain Follow and RTB |
| Flight / Collision Margin (m) | 1 | Extra space on each side of the aircraft |
| Flight / Terrain Follow Height (m) | 20 | Radar height on engagement |
| Controls / Toggle RTB | Unbound | Engage or disengage return to base |
| Controls / Next RTB Runway | Unbound | Select the next suitable friendly runway during RTB |
| Controls / Toggle Terrain Follow | Unbound | Engage or disengage Terrain Follow |
| Flight / Return To Previous Altitude | false | Restore the previous altitude in Altitude Hold when safe to descend |
| Controls / Heading Left | (unbound) | Turns the target heading left by one step. Hold it to repeat |
| Controls / Heading Right | (unbound) | Turns the target heading right by one step. Hold it to repeat |
| Controls / Altitude Up | (unbound) | Raises the target altitude by one step. Hold it to repeat |
| Controls / Altitude Down | (unbound) | Lowers the target altitude by one step. Hold it to repeat |
| Controls / Heading Step | 5 | Degrees per step of the target heading (1 to 45) |
| Controls / Altitude Step (m) | 2 | Metres per step when the game shows metric units (1 to 1000) |
| Controls / Altitude Step (ft) | 10 | Feet per step when the game shows imperial units (5 to 5000) |
| Controls / Snap To Step | true | A step goes to the next multiple of the step size: with 5°, 233° goes to 235° and then 240°. Off: a step adds its size, so 233° goes to 238° |
| Controls / Fast Step Factor | 5 | Altitude only. While you hold a binding or a small push for more than about 1.5 seconds, each repeat is this many altitude steps at once (1 to 20). 1 keeps single steps |
| Stick / Stick Adjust | true | A small push of the stick changes the targets. Off: only the bindings change them |
| Stick / Stick Disengage | true | A large push of the stick switches the hold off |
| Stick / Small Push Starts At | 0.12 | Stick travel (0 to 1) at which a small push starts to count (0.03 to 0.5) |
| Stick / Large Push Starts At | 0.6 | Stick travel (0 to 1) at which the hold switches off (0.2 to 1) |
| Flight / G Limit | 6.5 | Maximum planned g in a turn or pull-up (1.5 to 9). The aircraft may have less lift available. |
| Flight / Climb Rate Limit | 50 | Rate limit in m/s for ordinary altitude changes (1 to 150). Terrain recovery, Terrain Follow and Vector Hold use the aircraft's flight-path limit of 30° in planes or 10° in helicopters. |
| Flight / Switch-On Path Limit | 20 | The hold does not switch on while your flight path climbs or descends steeper than this, in degrees (5 to 45) |
| Display / Show On HUD | true | Target heading box, compass marker and target altitude box |
| Display / Show On Cockpit Screen | true | HOLD panel in place of the fuel, heat and throttle gauges |
| Display / Show Messages | true | A line in the message area when the hold switches on, and why it switched off |
| Display / Sound | true | A tone when the hold switches on and another when it switches off |
| Display / Sound Volume | 0.5 | Volume of the tones (0 to 1) |

The key and button rows accept keys, mouse buttons and controller buttons, and you can add more than one.

## Limits

- Helicopters only in forward flight. The hold flies the altitude with the pitch stick while you keep the collective, which works only at speed: it switches on above 60 m/s and switches off below 40 m/s. A climb with the pitch stick costs speed, so for a large climb add collective: the UH-90 Ibis at full collective climbs about 8 m/s at 76 m/s. With little collective the helicopter slows down in level flight until the hold switches off
- The VL-49 Tarantula is not supported
- A steep turn costs speed, and the throttle is yours. As the speed falls the hold turns with less g, and when the wing has little lift left it stops climbing. A turn never uses more g than the aircraft's own fly-by-wire gives (the SFB-81 Darkreach: 4 g)
- It switches off when the aircraft is more than 30 m below the target and not climbing for 10 seconds, when it is too slow for 1 second (below 80% of the take-off speed, or an angle of attack above 14°), or when the aircraft is on its back or pointing steeply up or down and not returning
- Only the aircraft you pilot is held

## Compatibility

NuclearUnits changes the unit of the HUD altitude readout. The hold's altitude box follows that unit.

## Requirements

- `Nuclear Option`
- `BepInEx 5`

## Installation

1. Install BepInEx for `Nuclear Option`.
2. Build the mod or download a release archive.
3. Extract the `NuclearHold` folder into `BepInEx/plugins/`. Keep `THIRD-PARTY-NOTICES.txt` next to the DLL.

## Credits and licence

The PID controller, gain schedule, roll loop and terrain collision prediction adapt code from [NO Autopilot](https://github.com/qwerty1423/no-autopilot-mod) by qwerty1423 and contributors, under the MIT licence. Keep `THIRD-PARTY-NOTICES.txt` next to the DLL.

## Build

From the repository root:

```bash
set -a; source .env; set +a
dotnet build NuclearHold/NuclearHold.csproj -c Release
```

`scripts/install-mod.sh` builds the mod and copies it into the game's plugin folder.
