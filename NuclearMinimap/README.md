<img src="docs/assets/icon.png" alt="NuclearMinimap" width="96" height="96">

# NuclearMinimap

The HUD minimap stays centered on your aircraft. It shows 2.5 km in each direction while taxiing. By default, at 58 kt (108 km/h) or liftoff, whichever comes first, it zooms out to fit the 10 km range ring. By default it returns to the taxi view on the ground below 29 kt (54 km/h). Manual zoom stays until the next switch or aircraft change.

In the F1 configuration menu:

- **Display / Automatic Zoom** is on by default. It works with or without NuclearMapMarkings, which draws the range rings.
- **Display / Zoom Out Speed (m/s)** sets the ground speed for automatic zoom-out. The default is **30**. Set it to **20** for the previous behavior. The taxi view returns below 15 m/s or 75% of your setting, whichever is lower.
- **Display / Starting Zoom** applies when Automatic Zoom is off. The default is **1.5**. Set it to **2** for the stock scale. Changing it resets the manual zoom.
- **Display / Minimap Orientation** offers **NorthUp** (default) or **HeadingUp** (rotates with your aircraft).
- **General / Enabled** restores stock controls, scale and orientation when off.

## Zoom controls

**Controls / Zoom In** and **Controls / Zoom Out** are bindings in the F1 Configuration Manager menu, with the same editor as every other key and button setting in these mods (see `Shared/NuclearBindings/README.md`). Defaults are gamepad **D-pad up** and **D-pad down**; on an assigned controller without a gamepad layout they use its D-pad or POV hat.

Select **Add binding** and press the control: a key (with Ctrl, Shift or Alt for a combination), a mouse button, a gamepad control, or a joystick button, hat direction or axis direction past halfway. Several controls per direction and several devices work together, including a stick and throttle. Let axes settle first; a button already held when capture starts must be released and pressed again, so maintained switches can stay on. Relative mouse movement and wheel pulses cannot be held and are not captured. Axis zoom uses a fixed halfway threshold; it does not scale the zoom rate with deflection.

Each row shows its device and control. **Remove** deletes that row; the reset button restores the D-pad defaults. A joystick row belongs to that device (Rewired's persistent device GUID, or a unique hardware match without one) and stays saved while it is disconnected. A joystick row replaces the gamepad defaults **on that joystick only**. The same control cannot zoom in and out.

Version 0.5.0 moved the earlier **Hold Zoom In / Out**, **Controller Hold Zoom In / Out** and **Device Zoom Bindings** settings into these two bindings once, keeping every saved control.
The zoom range extends eight times farther out and 60% closer in than earlier versions. Hold past **Zoom Hold Delay** (default **0.3 seconds**) to zoom continuously; release stops immediately. Opposing directions cancel. **Zoom Speed** adjusts the rate.

These controls work on the minimized HUD map. They pause during menus, text entry, the F1 configuration window and loss of focus. The expanded map keeps its native orientation, controls and opening zoom; returning to the minimap restores your chosen zoom.

**Controls / Consume Zoom Bindings** defaults to **on**: a **short tap** triggers the normal game binding on release; a **long hold** zooms without triggering that binding, including when released. For example, tap D-pad down for gear and hold it for zoom out. Normal taps wait until release so the mod can distinguish them from holds. **Zoom Hold Delay** is adjustable from 0.1 to 1 second. Other controls bound to the same action still work. Keyboard chords reserve their main key during the press; modifiers remain available. Turn consumption off to allow the native action during zoom holds too. Saved game assignments are preserved, and menus and the expanded map use their normal bindings.

For custom axis directions, consumption applies only to native **button actions** mapped to that same axis direction. Full-axis and analog actions remain active while zooming; the editor marks these shared axes. For example, binding a flight-stick axis to zoom also leaves its flight control active. A device without a native game assignment can still zoom, but has no native tap action to replay. Learning controls happens in the configuration menu; its normal game input rules still apply.

Install with NOMM Import Modpack or place `NuclearMinimap.dll` in a BepInEx 5 plugins folder. Configuration is generated as `dev.dikka.nuclearminimap.cfg` after loading.

This replaces NuclearMfdMap. Remove or disable its old DLL before loading NuclearMinimap; the plugins are declared incompatible to prevent duplicate map/input patches. On first load, all saved values from `dev.dikka.nuclearmfdmap.cfg` migrate if the new configuration is absent or contains only headers/comments/sections. Any saved setting in the new configuration prevents import; existing new preferences always win. The original configuration is retained unchanged.
