# Client compatibility and smoke tests

Use three checks for a game update: linked-source logic tests, a build against that client's assemblies, and a game smoke test. A successful restore or logic run alone does not establish compatibility. Keep test logs, reference hashes and decompiled snippets in ignored `.dev/local/` or `.dev/tmp/`.

## Logic and compilation

Run the command in [README.md](README.md) for the logic checks. Supply the current Windows client's full `NuclearOption_Data/Managed` directory and matching BepInEx 5 core assemblies through the local `.env`. Build all active projects in Release. Do not substitute dedicated-server assemblies, add test stubs to production projects, or distribute game DLLs.

Record the game version/Steam build ID, mod source commit, BepInEx version and SHA-256 of `Assembly-CSharp.dll` and direct reference DLLs. Repeat the build when those references change. After rebuilding, run the [metadata preflight](ClientApiCheck/README.md) to verify Harmony target resolution and typed/reflected fields. Inspect current classes with ILSpy when a referenced method or private field changes; a compiling private-field lookup may still fail at runtime.

Prioritize these hook/member boundaries:

| Mod | Current-client inspection |
| --- | --- |
| ControllerGestures | Native user-assignable button-action enumeration; exact named gamepad controls; ReInput.UserData/custom-controller definitions and private saved-map array; explicit nongeneric GetAllMapSaveData selector |
| Delivery | Missile launch/detonation/removal lifetime, hitArmor result contract, local owner identity, TargetScreenUI.SetupCamera and exact TacScreen ownership |
| Units | CombatHUD, HUD flight readouts, MFD/landing and target display update hooks; layout objects |
| TrackAge | TrackingInfo.lastSpottedTime, faction tracking/accuracy APIs and four display refresh hooks |
| MapPlayerNames | UnitMapIcon lifecycle, aircraft pilot/player name access, map maximize state |
| MapPan | DynamicMap.MapControls transpiler (exactly two Move Map GetAxis reads), Rewired Player.GetCurrentInputSources and InputActionSourceData.controllerType |
| MapMarkings | DynamicMap.Update postfix, FactionRegistry airbase lookup, Airbase runways (Start/End/Landing/Reversable/width), map icon list and selections, CombatHUD target list, HQ tracking data, theme map icon colors |
| Spectator | Aircraft.SpawnedInPosition postfix with private RotorShaft/ConstantSpeedProp start methods; HUD/MFD app manager, artificial horizon, pylon, engine telemetry, radar warning and helmet display Start/Update/Refresh scope plus local-aircraft read transpilers; Cockpit tacScreen prefab/instance and StatusDisplay damage source fields; CameraStateManager states and following unit |
| NightVision | NightVision.Toggle and SetActive prefixes, Update postfix, private postProcessing volume and LevelInfo.PostProcessing volume |
| MapTrails | DynamicMap.Update postfix, map icon list, faction mode, HQ tracking data, theme map icon colors |
| Targeting | Target-selection hooks and newest-first target list ordering; alternative selector configuration and optional designation event |
| DeathBlackout | CombatHUD aircraft identity, mainPilot death/ejection state, UnitDisabled/RemoveUnit order |
| Connectivity | KillDisplay.DisplayKill attribution, local aircraft loss lifecycle, Steam Timeline native exports |
| Chat | Message feed formatting, connection and map transitions, and flood reports. |
| Hold | 3D and classic HUD hooks, flight controls, terrain look-ahead and pilot takeover. |
| DualSense | Rewired input modes, USB touch reports and adaptive trigger output. |
| MapFocus | Zoom and Free Look reads with map, menus and F1 open. |
| Minimap | Map scale, orientation, automatic zoom and manual overrides. |
| SatelliteMap | Map dimensions, tile layout and map image lifetime. |

## Isolated client run

Installing or launching a game requires an explicit request. Use a separate test profile/copy when available, with the game's normal content and known save/config backup. Do not overwrite the user's normal plugins or configs. No server deployment is needed.

1. Establish a vanilla/BepInEx-only baseline in a small repeatable single-player mission.
2. Add one active mod at a time. Confirm its loaded log line and absence of Harmony patch/reflection errors in `BepInEx/LogOutput.log`. Check that it remains active after the main menu loads: startup success alone does not prove plugin survival. Exercise its row below, then repeat with all eleven together.
3. Try default settings, feature off, feature back on, respawn, scene exit/re-entry and a second aircraft. Check frame hitches and log spam as well as the visible result.
4. For multiplayer labels/tracks, use a controlled second client in a private session. Check local and remote names, faction changes and stale/accurate tracks. A single-player pass cannot verify these.

| Mod | Exercise and expected result |
| --- | --- |
| ControllerGestures | Default unbound controls do nothing extra; bind one button action, verify two short releases add it once while original bindings still run; slow taps, long holds, triples, simultaneous/different controls and controller transfer cannot create unintended doubles; menu/text/focus/aircraft/config changes cancel; save/copy leaves no transient maps |
| Delivery | Launch missiles and bombs with no target selected; then target/landing camera toggles; compare flight/contact/lost counters, retention, compact zero states; cockpit lower-left rows remain separate from radar/weapon UI; F8/popup, settings, eject/respawn and scene cleanup leave no duplicate UI |
| Units | Mixed speed/altitude/range units across HUD, MFD and landing screen; secondary speed on/off/same-unit; no duplicate line or leftover shifted layout |
| TrackAge | Enemy track at 3/4/34/35/60 seconds, reacquire it, friendly track, each surface off/on; age/stale changes once and removed labels stay removed |
| MapPlayerNames | Two player aircraft and AI; local-name toggle, maximized-only toggle, hide/show map, despawn/respawn; no orphan labels, names with markup display literally |
| MapPan | Expanded map with a gamepad stick: full stick about 2.75 times the stock speed at every zoom, slower than stock below about half stick and faster above, diagonal not faster than straight; map edges still stop it; keys bound to Move Map keep the stock speed by default; mouse drag and minimap unchanged, expanded zoom ranges from 0.5 to 40 by default, and disabling restores the 1 minimum on the next zoom input; Enabled off and each setting apply live; one log line each for the first controller and key movement |
| MapMarkings | Runways at true scale under icons on full map and minimap, approach centerlines on the correct landing ends (both ends only for reversible runways), 2 km ticks, carrier runways follow the ship, friendly/neutral bases by default; gray dashed range rings at 10 and 20 km centred on your aircraft on both maps, with wider gaps on the outer ring and no seam where each ring closes; the same short path (no dots) on every moving aircraft/vehicle/ship including yours, selected units and HUD targets, none on missiles; a 0.1.5 config keeps its short path values under the new names and loses the long path keys; enemy paths only while observed; each per-view switch applies live; constant width while zooming; cockpit minimap copy; team and scene change leave no stale paths or orphan layer |
| Spectator | While you fly, nothing from the mod applies (F10 does nothing, no start message, rotors stock). As a spectator without an aircraft: cockpit view of a jet and a helicopter shows no HUD by default (with Show HUD on: compass, pitch ladder, helmet readouts, aircraft gauges, damage display), working cockpit screens and moving stick/throttle, no weapon/target HUD; map open/close and pause keep the HUD consistent; orbit/chase/flyby views, switching aircraft, the followed aircraft dying and spawning your own aircraft remove all copies with no errors later when that aircraft dies; a helicopter that was already flying when you joined shows spinning rotors immediately in every view; info panel content, units and hiding on the map; next/previous keys with player/AI order and cockpit view kept; in the spectator cockpit view the left stick/WASD moves the view relative to the look direction, stays attached to the aircraft, shows the exterior and pilot beyond the set distance and Center returns to the pilot eye point; gamepad triggers move up/down; the target camera feed appears on the cockpit screens when the pilot selects a target and goes away when cleared; no placeholder HUD after map open/close or in chase views while you have no aircraft, and your own HUD panels are intact after you spawn; F10 steps through hiding the game UI with the info panel kept, hiding everything and showing everything, keeps cockpit screens, and the pause menu and full map still show; following an aircraft from the free camera, map, scoreboard or native spectate controls starts in its cockpit view, from another aircraft's outside view stays outside; on aircraft loss or ejection, check that the mod never switches to another aircraft unless you select one; cockpit movement is slow near the stick centre, 10 m/s at full stick and eases to x4 while Left Shift or gamepad A is held; right after your own aircraft is shot down (within 30 s) picking another aircraft gives the spectator cockpit and no regular HUD or weapon panels; each setting applies live; your own aircraft HUD, Delivery and Minimap unchanged |
| NightVision | Night Vis binding, radial menu and automatic night vision on a camera change at night all fade; a second press mid-fade switches back immediately; 0 s keeps the instant switch; Enabled off mid-fade ends at the correct view; scene change and respawn start without a fade; cockpit screens dim after the fade-in |
| MapTrails | Own and friendly player trails on minimized and maximized maps, beneath icons and name labels, constant width while zooming, fade/altitude shading, no enemy trails by default, enemy trails break on lost tracks with AllVisible, team change clears, despawn fades out, scene change leaves no orphan layer, cockpit minimap mirror |
| Targeting | Existing tap/hold/cycle/cap behavior, Targeting alone and with the other plugins; no selector changes or duplicate patches |
| DeathBlackout | Main-pilot death/crash, successful ejection, leave/control-transfer then destroy former aircraft, respawn; one local effect, no effect after voluntary departure, screen/audio restore on disable/unload |
| Connectivity | Locally credited air kill, remote kill, optional ground/ship kill, pilot loss/ejection, former-aircraft loss after transfer; one appropriate marker, no startup/log exception if Timeline unavailable |

| Chat | Open history, expand a group, reconnect and change maps. Check that existing players do not generate false joins. |
| Hold | Bind Toggle Altitude Hold and Toggle Vector Hold to different HOTAS buttons. Check immediate engagement, direct switching, repeat to disengage and cancellation of a pending shared tap. Check both with Double Tap Window at zero. Restore the window and bind Toggle Hold. Try single and double taps, adjust targets and take over with a large input. Bind Toggle Terrain Follow. Check 20 m over water, a rising and falling slope, height steps and takeover. Check low level flight without a climb on a clear path, a bank near a ridge, and Hammerhead pitch after an altitude step. Verify throttle stays manual. |
| Hold RTB | Engage close to the runway. Check that the classic and 3D HUDs show `RTB ALIGN <Airbase> <Rwy>` clear of the bearing and the cockpit tab shows `ALIGN`. Expect one outbound message naming the runway and no extra tone. Cycle runways with Next Runway while outbound and check the new airbase/runway appears. Check that the destination with distance and `RTB` tab return on final. Miss the intercept and check for one new outbound message. Engage on an established final and check there is no alignment message. Turn off Show Messages and check the labels still work. |
| DualSense | Check touchpad click, pan and pinch on USB, and trigger release on pause. |
| MapFocus | Zoom and drag the map in flyby view. Check camera input returns when you close the map. |
| Minimap | Check taxi, takeoff and manual zoom as described below. |
| SatelliteMap | Switch between the three maps. Check bridge decks and transparent water at Full and Half detail. |

### Plugins disappear after startup

If plugins load successfully but features remain absent, inspect Unity's `Player.log` as well as `BepInEx/LogOutput.log`. BepInEx 5 attaches plugins to one manager GameObject; destroying it stops component updates/coroutines and runs our cleanup methods, which remove Harmony patches. In NOSMR 1.2.5, `[NOSMR] Unloaded` is emitted by `OnDestroy`; seeing it before the main menu is evidence of early component destruction, although it does not alone prove that every plugin was destroyed.

Check `[Chainloader]` → `HideManagerGameObject = true` in the active game's `BepInEx/config/BepInEx.cfg`, the [BepInEx documented remedy](https://docs.bepinex.dev/articles/user_guide/troubleshooting.html#plugins-are-loaded-without-errors-but-do-not-work-afterwards). NOMM 5.4 writes this setting when it installs BepInEx, but skips that installation/configuration step when BepInEx already exists. Importing a modpack does not repair an existing core config. Preserve other settings and restart the game after a correction. If the setting is already true, investigate further instead of assuming that it is the cause.

Current builds also log each plugin's owned patched-method count, effective bound settings, first `Start`, and `OnDestroy`. An installed patch count proves registration, not execution. Map/TrackAge log first surface-hook activity and each eligibility decision once per process, including first label activation/appending. Keep the complete log through the failing action; these events make silent missing-feature reports distinguishable from configuration and UI visibility issues. They omit player names and IDs.

### Make name and track labels observable

Close the game before changing generated configs, and restore normal values after these checks:

- In `dev.dikka.nuclearmapplayernames.cfg`, temporarily set `Hide Local Player Name = false`. Spawn in a player-controlled aircraft and inspect its map icon. Default settings hide the local name, and AI aircraft have no player name, so ordinary single-player play is not a positive test.
- In `dev.dikka.nucleartrackage.cfg`, temporarily set `Show Only Outdated Tracks = false` and `Minimum Age Seconds = 0`. Select a known enemy in the target list; even a freshly observed enemy should have an `AGE` label. Friendly tracks remain excluded.
- Restore TrackAge defaults, then observe a moving enemy that loses all friendly sensor observation. Age starts appearing after four seconds only when the game also considers its stored position inaccurate (20 m threshold on most surfaces, 100 m in the target list). A stationary or continuously observed target may never receive a label. Reacquiring it should remove the label.

## Acceptance

Keep a result per mod and game build: **passed**, **failed**, or **not tested**, with the failing log excerpt/steps. Fix reproducible failures, rerun the affected case and combined session, and leave untested boundaries explicit. Package/version/release only after the client build and required runtime checks pass. Avoid compatibility badges based only on logic tests.

## Focused configuration migration

Check that Targeting imports legacy settings once and preserves the original Tactical Tools file. Existing focused settings must take precedence.

### Delivery counters

Launch a long-range munition, then clear selected targets while it is still airborne. Expect the same tracked flight count in horizontal rows at the normal radar panel's bottom-left, with no extra full background. Check VT-7, nested Darkreach/Alkyon and Ibis panels. Reopen the target camera: its existing vertical counters should remain unchanged and normal rows should hide. Also check landing feed, disable/re-enable, aircraft transfer and ejection. Record the bounded `Delivery counters ready: normal cockpit radar` diagnostic (path, dimensions and layer) or `Delivery cockpit unavailable` warning if attachment fails. This checks actual rendering rather than only metadata.

NuclearDelivery 0.1.2 (`dev.dikka.nucleardelivery`) adds independent missile/bomb tracking and additive displays. Defaults enable both camera views (NOTT vertical M-left/B-right counters above bottom readouts) and cockpit radar rows (horizontal, bottom-left, sized to match the camera). Zero statuses and empty categories are hidden. Yellow means in flight, green means reported `hitArmor` contact, and red means no reported armor contact, removal or flight expiry; green does not verify damage or destruction. Completed results remain for three seconds and flight tracking expires after 120 seconds by default. Master, target-camera, landing-camera and cockpit toggles, sizes and offsets are configurable. Tracking does not depend on target selection or camera availability.

The target overlay owns children under the exact aircraft's lazily created TargetScreenUI; the cockpit overlay uses the source-only NuclearMfd radar surface without replacing stock children. Keep it separate from the weapons replacement and loadout popup, preserve radar behavior, and clean up on aircraft/scene changes.

Delivery0.1.2: compare radar boxes with target camera at default scales on VT7 and differently scaled panels. With an in-flight munition, extend gear to activate the landing camera; check both M/B columns above mode/magnification, then return to radar/target. Test each independent view toggle, old saved scale values, aircraft transfer and disable/re-enable. No owned overlay should remain on the previous aircraft.

Engagement markers: select two or more targets and fire one guided missile at one of them. Only that target's camera box should show the green missile icon below it, and the icon should follow the box. Fire a second munition at the same target to get the count "2". The marker must clear at detonation or loss of lock and move when a munition retargets. In multiplayer, check that an allied launch marks the target only while Mark Allied Munitions is on, and that enemy missiles never mark a target. Check the icon is visible in color and IR modes, then check the marker toggle and scale, target deselection, aircraft transfer and disable/re-enable. Record `Delivery counters ready: target engagement markers` or the targetBoxes unavailable warning.

### HUD minimap on 0.35

With Automatic Zoom on, taxi and check the minimap shows a 2.5 km radius around the aircraft. Accelerate through 108 km/h and check the full 10 km ring fits with MapMarkings on. Zoom manually, open and close the expanded map and check that the manual zoom stays. On landing, slow below 54 km/h and check the taxi view returns. Set Display / Zoom Out Speed (m/s) to 20 and repeat at 72 km/h. A vertical takeoff or airborne spawn should also give the wide view.

Turn Automatic Zoom off. Check the default 1.5 zoom, then change Starting Zoom to 2 for the stock view. Check the starting scale resets after a respawn. Turn in both NorthUp and HeadingUp modes. Verify that icons stay aligned, Delivery counters remain visible, and the cockpit radar and camera feeds stay under game control.

Map 0.1.3 tap/hold: with Consume Zoom Bindings on, tap D-pad down for less than 0.3 seconds and verify its native gear action fires once on release without zoom. Hold longer and verify zoom starts after the threshold, with no gear action on press or release. Repeat for D-pad up and native release/timed-up actions (e.g. Radar or weapon cycle). Alternate bindings for the same action must still work; opposing zoom holds cancel. Adjust the delay from 0.1 to 1 second. Cancel pending taps on menu/F1/chat/focus, aircraft switch, configuration changes and disconnect; no delayed action may affect another aircraft. For a keyboard chord, the bare main key remains native when the chord is inactive; configured chord taps replay and long holds zoom only; losing a modifier cancels. Save/reload native preferences and enumerate map-save collections during a short tap: original flags must persist, with no transient custom controllers, maps or source definitions. Verify press/release across normal and fixed input loops, plus cleanup on disable/unload. Physical input and native controller behavior remain unaccepted until checked in the client.

## Targeting 0.2.0 capped taps

With fresh config, confirm native laser capacity is used: Brawler 3, Chicane 4, Vagrant 1, Cricket/Ibis 2. Tap distinct targets beyond capacity and confirm the oldest drops, newest remains first and selected marker/map icons match the native list. Tap an already selected target and confirm it moves to newest without duplication, marker flicker or losing an unrelated selection. When no candidate is eligible, nothing changes. Test priority and Next Target Order separately.

Hold selection to add beyond tap capacity; the next eligible tap must reduce the list to the current cap while preserving the chosen target. Enable the fixed override, test one and several slots, and verify switching modes/changing the number leaves selections intact until that tap. Missing/detached laser designators fall back to one; an idle disabled designator still supplies its actual capacity. Disable the master switch and verify stock tap/hold behavior returns.

Bind Toggle Fixed Tap Target Cap (unbound initially), tap/hold/release and confirm one toggle per press, reflected in F1 settings and preserved after restart. Verify no toggles in chat/text, F1/menu/map, unfocused windows, ejection, disabled aircraft or between scenes, and no deferred toggle when returning while held. A shared stock game shortcut remains stock too. Check config upgrades: old active fixed values survive, old inactive factory 2 becomes default1/off, explicit new values win, old Tactical config remains unchanged. These checks require the client; offline passes are not gameplay acceptance.

## Controller double-press acceptance

NuclearControllerGestures 0.1.0 physical input and native action acceptance remain pending. Confirm every action binding starts Unbound, with configurable defaults Maximum Gap=0.30 s, Maximum Press Duration=0.25 s and Cooldown=0.30 s. Bind a harmless button action to one supported control; two short presses must trigger once on the second release, while that control's original action continues unchanged. Test the exact configured limits, slow taps, long first/second presses, repeated holds, a triple burst and holding through cooldown. A fresh neutral observation after cooldown must precede another pair.

Repeat after opening configuration/text entry, losing focus, maximizing the map, leaving flight, respawning, changing binding/timing, switching or disconnecting controllers and disable/re-enable. Pending taps cannot survive those changes. Separate directions/controllers cannot combine their first presses. Axis actions are unavailable. Save and reload native input settings while a pulse is active: no transient controller or owned map may appear in saved settings, and another plugin's replay/input maps must remain intact. Compare action-down/up behavior with the normal native binding; offline sequence/metadata checks do not establish these runtime behaviors.

## Minimap device zoom bindings

Open NuclearMinimap / Controls in ConfigurationManager. Verify the device list and Add zoom in/out buttons render at narrow and wide menu sizes. Select a stick, throttle, gamepad, keyboard or mouse, then learn a button/key/POV direction; learn both signs of a centered joystick axis and a trigger that rests at an endpoint. Mouse movement/wheel must not be captured. Held buttons, deflected axes and drift must not be captured merely by opening capture. Recenter an axis to capture its existing direction. Cancel, wait 15 seconds, collapse/filter the setting, close F1, lose focus and disconnect during capture; no row or deferred action may appear.

Save several rows per device and use stick/throttle together, including a joystick not assigned to player0. Usable rows replace the old defaults only on that device; other devices retain them. Remove all rows on a device to restore its defaults. Duplicate bindings and the same source assigned to opposite directions must be rejected by the editor; independently held opposing controls cancel zoom. Native short taps replay once, long holds zoom only, and alternate game bindings still work. Full-axis/analog actions stay active during axis zoom and the editor marks them; signed Button-action mappings consume only their own pole.

Restart and reconnect devices in a different order. Each row must follow its persistent GUID, never a recycled runtime ID. Test two identical controllers where hardware-only identity is unavailable: ambiguous rows stay inactive. A stale element ID/type must show control unavailable and retain defaults if no valid rows exist. Invalid config strings disable all custom rows without being overwritten until explicitly cleared. Save/reload/remap native input while zooming; no transient controllers/maps/reservations persist. Aircraft/player changes, UI/focus/fullscreen and config edits cancel pending native taps and require neutral before resuming. These physical, menu-layout and game-input checks remain pending after offline checks pass.
## Shared bindings (Shared/NuclearBindings)

In F1, for one setting per consumer (Targeting Toggle Fixed Tap Target Cap, Minimap Zoom In/Out, a ControllerGestures double press, Spectator Lock Horizon): select Add binding and capture a plain key, a Ctrl/Shift/Alt combination, a modifier alone, mouse button 4, a gamepad face button, trigger and D-pad direction, and a HOTAS button, hat direction and axis direction. Each row must show its name; Remove and reset must work; Escape, closing F1, focus loss and the 15-second timeout must cancel without a row. Held buttons and deflected axes at capture start must not be captured; a control used by another binding of the same mod must be rejected.

Each bound control must fire once per press in its normal context and log one `Binding '<name>' fired from ...` line on its first press. It must not fire while typing in chat, with F1 or the pause menu open, without focus, or on the full map (except Spectator Hide All UI / aircraft cycling and the Profiler, which allow it). A control held through any of those must be released before it fires. The game's own binding on the same control still runs (except Minimap zoom consumption). Disconnect and reconnect a joystick: its rows show "(not connected)", stay saved and work again after reconnecting. First load with an old configuration must convert `KeyboardShortcut` text (for example `F9 + LeftControl` to `Ctrl+F9`), Minimap's old zoom settings and ControllerGestures' `[Double Press Actions]` entries, and log each conversion. Spectator's acceptance case is Lock Horizon toggled from a gamepad button while spectating in the cockpit view.
