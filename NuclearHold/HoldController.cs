using System;
using HarmonyLib;
using NuclearBindings;
using UnityEngine;
using static NuclearHold.HoldInput;

namespace NuclearHold
{
    // The controller owns: the bindings, switching on and off, stick pushes, and the
    // control law that writes pitch and roll while the hold is on.
    internal static class HoldController
    {
        private const float MetresPerFoot = 0.3048f;

        private static Pilot? pilot;
        private static float engagedAt = -1f;
        private static StickAxis pitchAxis, rollAxis;
        private static bool disengageArmed;
        private static Repeater headingLeft, headingRight, altitudeUp, altitudeDown;
        private static HoldTap tap;
        private static Capture pending;
        private static int sampledFrame;

        // Keep the targets at the instant of the press, before waiting for a second tap.
        private struct Capture
        {
            internal Pilot Pilot;
            internal Aircraft Aircraft;
            internal bool WasActive, HasVector;
            internal float Heading, Altitude, Elevation;
            internal string Binding, Topology;
        }

        // Private game member: PilotPlayerState.pilotStrength (below 0.2 the game zeroes the stick).
        private static AccessTools.FieldRef<PilotPlayerState, float>? pilotStrength;
        private static bool pilotStrengthResolved;

        // The unit of the HUD altitude readout, so steps match what the pilot reads (NuclearUnits included).
        private static bool Imperial => HoldUnits.Feet();

        // Once per frame: the toggle, the target bindings, and the checks that do not need a physics step.
        internal static void FrameTick()
        {
            var settings = Plugin.Instance;
            if (settings == null) return;

            if (Hold.Active)
            {
                var reason = FrameOffReason(settings);
                if (reason != OffReason.None) Hold.Disengage(reason);
            }

            ReadToggle(settings);

            if (!Hold.Active || Hold.Route != null) return;
            float now = Time.unscaledTime;
            int fast = settings.FastStepFactor.Value;
            int factor;
            if (headingLeft.Fire(settings.HeadingLeft.IsDown(), settings.HeadingLeft.IsHeld(), now, 1) != 0) StepHeading(-1);
            if (headingRight.Fire(settings.HeadingRight.IsDown(), settings.HeadingRight.IsHeld(), now, 1) != 0) StepHeading(1);
            if ((factor = altitudeUp.Fire(settings.AltitudeUp.IsDown(), settings.AltitudeUp.IsHeld(), now, fast)) != 0) StepAltitude(1, factor);
            if ((factor = altitudeDown.Fire(settings.AltitudeDown.IsDown(), settings.AltitudeDown.IsHeld(), now, fast)) != 0) StepAltitude(-1, factor);
        }

        internal static void Toggle()
        {
            CancelTap();
            if (Hold.Active) Hold.Disengage(OffReason.Toggle);
            else if (CapturePress(false)) ApplyPress(false);
        }

        private static void CancelTap()
        {
            tap = default;
            pending = default;
        }

        private static void ReadToggle(Settings settings)
        {
            var binding = settings.Toggle;
            bool gap = Time.frameCount != sampledFrame + 1;
            sampledFrame = Time.frameCount;
            if (!settings.Enabled.Value)
            {
                CancelTap();
                return;
            }
            // Sample all edges, even when a button is also on the combined binding.
            bool down = binding.IsDown();
            bool follow = settings.Follow.IsDown();
            bool altitude = settings.ToggleAltitude.IsDown();
            bool vector = settings.ToggleVector.IsDown();
            bool rtb = settings.Return.IsDown();
            bool next = settings.NextRunway.IsDown();
            if (rtb || (next && Hold.Route != null))
            {
                CancelTap();
                if (rtb && Hold.Route != null) Hold.Disengage(OffReason.Toggle);
                else if (CapturePress(false)) EngageCaptured(false, 0, true);
                return;
            }
            if (follow || altitude || vector)
            {
                CancelTap();
                if (follow)
                {
                    if (Hold.Active && Hold.Following) Hold.Disengage(OffReason.Toggle);
                    else if (CapturePress(false)) EngageCaptured(false, settings.FollowHeight.Value);
                }
                else if (CapturePress(vector)) ApplyPress(vector);
                return;
            }
            if (!down && !tap.Pending) return;
            // IsHeld is also false when input is blocked. Never interpret that as a release.
            if (tap.Pending && (gap || binding.Capturing || InputContext.Blocked(allowFullMap: true)
                || pending.Binding != binding.Entry.Value || pending.Topology != BindingInput.Topology
                || pending.WasActive != Hold.Active || pending.Pilot == null
                || pending.Pilot.currentState != pending.Pilot.playerState || pending.Aircraft == null
                || pending.Aircraft.disabled || !GameManager.GetLocalAircraft(out var local) || local != pending.Aircraft))
                CancelTap();

            double now = Time.unscaledTime;
            float window = settings.DoubleTapWindow.Value;
            if (down)
            {
                // A new press can be the first frame after the previous single expired.
                if (tap.Ready(true, now, window)) ApplyPress(tap.Vector);
                tap.Press(PressedControl(binding), now);
                if (!CapturePress(tap.Vector)) { CancelTap(); return; }
            }
            if (tap.Ready(binding.IsHeld(), now, window)) ApplyPress(tap.Vector);
        }

        // Bindings 0.1.0 merges the rows. Identify the source only on a press,
        // with the same device-row precedence as BindingInput.AnyHeld.
        private static (int row, int device) PressedControl(InputBinding binding)
        {
            var rows = binding.Rows;
            var devices = BindingInput.Devices();
            for (int i = 0; i < rows.Count; ++i)
                if (rows[i].Kind == RowKind.Key && BindingInput.KeyRowHeld(rows[i])) return (i, -1);
            for (int i = 0; i < rows.Count; ++i)
            {
                var device = BindingInput.Resolve(rows[i], devices);
                if (device != null && BindingInput.DeviceDown(device, rows[i])) return (i, device.id);
            }
            for (int i = 0; i < rows.Count; ++i)
            {
                if (rows[i].Kind != RowKind.Gamepad) continue;
                foreach (var pad in BindingInput.PlayerJoysticks())
                {
                    if (!BindingInput.PadHeld(pad, rows[i].Pad)) continue;
                    bool custom = false;
                    foreach (var row in rows)
                        if (BindingInput.Resolve(row, devices) == pad && BindingInput.Valid(pad, row)) { custom = true; break; }
                    if (!custom) return (i, pad.id);
                }
            }
            return (-1, Time.frameCount);
        }

        private static bool CapturePress(bool vector)
        {
            var settings = Plugin.Instance;
            if (settings == null || !settings.Enabled.Value ||
                !GameManager.GetLocalAircraft(out var aircraft) || aircraft == null || aircraft.disabled) return false;
            var p = PlayerPilot(aircraft);
            if (p == null) return false;
            float altitude = aircraft.transform.position.GlobalY();
            pending = new Capture
            {
                Pilot = p, Aircraft = aircraft, WasActive = Hold.Active,
                Heading = aircraft.transform.eulerAngles.y,
                Altitude = Imperial ? Mathf.Round(altitude / MetresPerFoot) * MetresPerFoot : Mathf.Round(altitude),
                Binding = settings.Toggle.Entry.Value, Topology = BindingInput.Topology
            };
            if (vector)
                pending.HasVector = ControlLaw.VectorAngles(aircraft, out pending.Heading, out pending.Elevation);
            return true;
        }

        // With Snap To Step a step goes to the next multiple of its size: at 5 degrees, 233 goes to
        // 235 and then 240. The heading has no fast step: a held control already turns it 5 degrees
        // every RepeatInterval.
        internal static void StepHeading(int direction)
        {
            if (!Hold.Active) return;
            var settings = Plugin.Instance!;
            var step = Hold.VectorMode ? settings.VectorHeadingStep.Value : settings.HeadingStep.Value;
            Hold.SetTargetHeading(Next(Hold.TargetHeading, step, direction), direction);
        }

        // Vertical steps only accelerate in altitude mode.
        internal static void StepAltitude(int direction, int factor = 1)
        {
            if (!Hold.Active || Hold.AvoidingTerrain) return;
            var settings = Plugin.Instance!;
            if (Hold.VectorMode)
            {
                Hold.SetTargetElevation(Next(Hold.TargetElevation, settings.VectorElevationStep.Value, direction), direction);
                return;
            }
            float unit = Imperial ? MetresPerFoot : 1f;
            float size = (Imperial ? settings.AltitudeStepFeet.Value : settings.AltitudeStepMetres.Value) * factor;
            Hold.SetTargetAltitude(Mathf.Max(Next(Hold.DisplayAltitude / unit, size, direction) * unit, 0f), direction);
        }

        private static float Next(float value, float size, int direction)
        {
            if (!Plugin.Instance!.SnapToStep.Value) return value + direction * size;
            float steps = value / size;
            return (direction > 0 ? Mathf.Floor(steps + 0.001f) + 1f : Mathf.Ceil(steps - 0.001f) - 1f) * size;
        }

        private static void ApplyPress(bool vector) => EngageCaptured(vector, 0f);

        private static void EngageCaptured(bool vector, float height, bool rtb = false)
        {
            var capture = pending;
            CancelTap();
            if (!rtb && Hold.Route == null && Hold.Active && !Hold.Following && height == 0f && Hold.VectorMode == vector) { Hold.Disengage(OffReason.Toggle); return; }
            var aircraft = capture.Aircraft;
            var p = capture.Pilot;
            // A toggle press that cannot switch the hold on says why.
            string? refusal = !Supported(p.pilotType, aircraft) ? "not in a tiltwing"
                : OnGround(aircraft) ? "on ground"
                : BlackedOut(p.playerState) ? "pilot blackout"
                : AutoHoverOn(aircraft) ? "auto hover"
                : ControlLaw.TooSlow(aircraft) ? "too slow"
                : ControlLaw.TooSteep(aircraft) ? "too steep"
                : vector && !capture.HasVector ? "no flight path"
                : null;
            if (refusal != null)
            {
                Cue.Refused(refusal);
                return;
            }

            var route = rtb ? Rtb.Select(aircraft, Hold.Route) : null;
            if (rtb && route == null) { Cue.Refused("no suitable friendly runway"); return; }
            pilot = p;
            Hold.Engage(aircraft, capture.Heading, capture.Altitude, vector, capture.Elevation, height);
            Hold.Route = route;
            engagedAt = -1f;
            headingLeft = headingRight = altitudeUp = altitudeDown = default;
        }

        // Once per physics step, right after the game wrote the player's stick values.
        internal static void FixedStep(PilotPlayerState state)
        {
            // A new manual input also cancels a tap that has not activated Hold yet.
            if (tap.Pending && pending.Pilot != null && pending.Pilot.playerState == state
                && pending.Aircraft != null && !pending.Aircraft.disabled && !StickInputCached()
                && Plugin.Instance!.StickDisengage.Value)
            {
                var manual = pending.Aircraft.GetInputs();
                if (Mathf.Max(Mathf.Abs(manual.pitch), Mathf.Abs(manual.roll)) >= Plugin.Instance.DisengageAt.Value)
                    CancelTap();
            }
            if (!Hold.Active || pilot == null || state != pilot.playerState) return;
            var aircraft = Hold.Aircraft;
            var settings = Plugin.Instance!;
            if (aircraft == null || aircraft.disabled || pilot.currentState != state || aircraft.cockpit.IsDetached())
            {
                Hold.Disengage(OffReason.AircraftLost);
                return;
            }
            if (!settings.Enabled.Value) { Hold.Disengage(OffReason.Disabled); return; }
            if (BlackedOut(state)) { Hold.Disengage(OffReason.Blackout); return; }
            if (OnGround(aircraft)) { Hold.Disengage(OffReason.OnGround); return; }
            if (AutoHoverOn(aircraft)) { Hold.Disengage(OffReason.AutoHover); return; }

            var inputs = aircraft.GetInputs();
            float stickNoseUp = -inputs.pitch;
            float stickRight = inputs.roll;
            float now = Time.fixedTime;
            float disengageAt = settings.DisengageAt.Value;
            float largest = Mathf.Max(Mathf.Abs(stickNoseUp), Mathf.Abs(stickRight));
            bool first = engagedAt != Hold.OnTime;
            if (first)
            {
                engagedAt = Hold.OnTime;
                // A stick that is already pushed when the hold switches on counts only after it has come back.
                pitchAxis = StickAxis.Blocked();
                rollAxis = StickAxis.Blocked();
                disengageArmed = largest < disengageAt;
                ControlLaw.Begin(aircraft);
            }

            // With the mouse stick enabled, the game does not read the stick while the expanded map or the
            // radial menu is open: it repeats the last values. Those are not pushes.
            bool mouseStick = PlayerSettings.virtualJoystickEnabled;
            if (StickInputCached())
            {
                pitchAxis = StickAxis.Blocked();
                rollAxis = StickAxis.Blocked();
            }
            else
            {
                // A large push, from the stick or the mouse stick, gives the aircraft back.
                if (!disengageArmed) disengageArmed = largest < disengageAt;
                else if (settings.StickDisengage.Value && largest >= disengageAt)
                {
                    Hold.Disengage(OffReason.Stick);
                    return;
                }
                // A small push steps a target. Only the real stick counts: the mouse stick keeps its
                // offset when the mouse stops, which would step without end.
                float realNoseUp = -state.pitchInput, realRight = state.rollInput;
                if (mouseStick && !NuclearOption.UI.LeaderboardMenu.IsOpen())
                {
                    var hud = SceneSingleton<FlightHud>.i;
                    if (hud != null && hud.virtualJoystickPos != null)
                    {
                        var mouse = hud.virtualJoystickPos.transform.localPosition;
                        realNoseUp -= mouse.y / 150f;
                        realRight -= mouse.x / 150f;
                    }
                }
                float zoneStart = settings.TapZoneStart.Value;
                int altitudeStep = pitchAxis.Step(realNoseUp, now, Time.fixedDeltaTime, zoneStart);
                int headingStep = rollAxis.Step(realRight, now, Time.fixedDeltaTime, zoneStart);
                if (Hold.Route == null && settings.StickAdjust.Value)
                {
                    int fast = settings.FastStepFactor.Value;
                    if (altitudeStep != 0) StepAltitude(altitudeStep > 0 ? 1 : -1, Mathf.Abs(altitudeStep) > 1 ? fast : 1);
                    if (headingStep != 0) StepHeading(headingStep > 0 ? 1 : -1);
                }
            }

            ControlLaw.Measure(aircraft);
            Hold.Altitude = ControlLaw.Altitude;
            if (Hold.Route != null && !Hold.Route.Update(aircraft, settings))
            {
                Hold.Disengage(OffReason.CannotHold);
                return;
            }
            if (!ControlLaw.Step(aircraft, inputs, Hold.TargetHeading,
                    first ? stickNoseUp : 0f, first ? stickRight : 0f, Time.fixedDeltaTime))
            {
                // Give the pilot the stick of this step back as well.
                inputs.pitch = -stickNoseUp;
                inputs.roll = stickRight;
                Hold.Disengage(OffReason.CannotHold);
            }
        }

        private static bool StickInputCached()
            => PlayerSettings.virtualJoystickEnabled && (DynamicMap.mapMaximized || RadialMenuMain.IsInUse());

        private static OffReason FrameOffReason(Settings settings)
        {
            if (!settings.Enabled.Value) return OffReason.Disabled;
            var aircraft = Hold.Aircraft;
            if (aircraft == null || aircraft.disabled || pilot == null || pilot.currentState != pilot.playerState
                || !GameManager.GetLocalAircraft(out var local) || local != aircraft)
                return OffReason.AircraftLost;
            return OffReason.None;
        }

        private static Pilot? PlayerPilot(Aircraft aircraft)
        {
            var pilots = aircraft.pilots;
            if (pilots == null) return null;
            foreach (var p in pilots)
                if (p != null && p.currentState != null && p.currentState == p.playerState) return p;
            return null;
        }

        // Not for tiltwings: the hold flies altitude with pitch while the pilot keeps the collective,
        // and at a low collective that became a slow, nose-high sink into the ground (VL-49 test).
        // Helicopters are held in forward flight only (ControlLaw.TooSlow).
        private static bool Supported(Pilot.PilotType type, Aircraft aircraft)
            => type != Pilot.PilotType.Tiltwing && (type != Pilot.PilotType.Helo || aircraft.GetControlsFilter() is HeloControlsFilter);

        private static bool OnGround(Aircraft aircraft)
            => aircraft.radarAlt < 1f;

        private static bool BlackedOut(PilotPlayerState state)
        {
            if (!pilotStrengthResolved)
            {
                pilotStrengthResolved = true;
                try { pilotStrength = AccessTools.FieldRefAccess<PilotPlayerState, float>("pilotStrength"); }
                catch (Exception error) { Plugin.Report("blackout check (PilotPlayerState.pilotStrength)", error); }
            }
            return pilotStrength != null && pilotStrength(state) < 0.2f;
        }

        // The game's own auto hover steers the same controls.
        private static bool AutoHoverOn(Aircraft aircraft)
        {
            var filter = aircraft.GetControlsFilter();
            return filter != null && filter.IsAutoHoverEnabled();
        }

        // A held binding: one step on press, then repeats after RepeatDelay every RepeatInterval,
        // and after FastAfter of repeating each repeat is a fast step. Returns 0, 1 or the fast factor.
        private struct Repeater
        {
            private bool active;
            private float next, pressed;

            internal int Fire(bool down, bool held, float now, int fastFactor)
            {
                if (down) { active = true; pressed = now; next = now + RepeatDelay; return 1; }
                if (!held) { active = false; return 0; }
                if (!active || now < next) return 0;
                next = now + RepeatInterval;
                return now - pressed >= RepeatDelay + FastAfter ? fastFactor : 1;
            }
        }
    }
}
