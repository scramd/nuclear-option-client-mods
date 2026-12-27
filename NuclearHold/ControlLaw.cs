// The hold's control law.
// Turn: heading error -> turn rate -> the bank a level turn needs at this speed -> roll rate -> stick.
// The bank has no fixed limit. It is bounded by the g the turn may use: the G Limit setting and what
// the wing can lift at this speed. Altitude: altitude error -> climb rate -> vertical acceleration ->
// load factor -> stick, so the pull grows with the bank by itself and has priority over the turn.
// The PID controller, the roll cascade, the altitude gains and the dynamic-pressure schedule follow
// NO Autopilot (Core/Flight/ControlOverridePatch.cs, Profiles/*.json; MIT, see THIRD-PARTY-NOTICES.txt).
using System;
using HarmonyLib;
using UnityEngine;

namespace NuclearHold
{
    internal static class ControlLaw
    {
        // NO Autopilot's dynamic-pressure schedule for the roll-rate loop.
        private const float RefQ = 18750f, SchedExp = 0.3f, SchedMin = 0.1f, SchedMax = 10f;
        private const float Gravity = 9.81f;

        // Turn. A level turn at bank b needs 1 / cos(b) g, so the g budget gives the bank ceiling.
        internal static float HeadingGain = 1f;    // turn rate (deg/s) per degree of heading error, close to the target
        internal static float SlowHeadingGain = 0.35f; // the same for an aircraft that rolls at SlowRollRate
        internal static float SlipFilter = 3f;     // seconds: how slowly the nose-to-path difference is added back
        internal static float RollOutShare = 0.5f; // share of the roll rate the turn plans with for rolling out on the heading
        internal static float MaxRollRate = 90f;   // most degrees per second that the bank loop commands
        internal static float SlowRollRate = 45f;  // roll rate of a slow roller, and of an aircraft the hold knows nothing about
        internal static float RollShare = 0.5f;    // share of the aircraft's full-stick roll rate the bank loop commands
        internal static float RollBrakeShare = 1f; // roll deceleration (deg/s2) the bank loop plans with, per deg/s of roll rate limit
        internal static float RollLearnSeconds = 0.6f; // full roll stick for this long: the rate reached is what the aircraft can do
        internal static float MinRollRate = 15f;   // the roll rate limit never goes below this
        // Full-stick pitch rate (rad/s) of the fly-by-wire: the heavy aircraft have 0.3 to 0.5, the others 0.7 to 1.
        internal static float SlowPitchRate = 0.5f, AgilePitchRate = 0.7f;
        internal static float MaxBank = 84f;       // past this the wing cannot hold the aircraft up at any g the game allows
        internal static float TurnShare = 0.95f;   // share of the g budget the turn may plan with; the rest is for altitude corrections
        internal static float StructureShare = 0.9f; // share of the aircraft's g limit the hold plans with
        internal static float LiftShare = 0.6f;    // share of the lift the wing has before it stalls, below the corner speed
        internal static float AoaLimit = 12f;      // degrees of angle of attack the hold plans with (the Medusa stalled past 20)
        internal static float AoaGiveUp = 14f;     // degrees: past this for SlowSeconds the hold is too slow to go on

        // Altitude.
        internal static float AltitudeGain = 0.5f; // climb rate (m/s) per metre of altitude error, close to the target
        internal static float BrakeShare = 0.6f;   // share of the push-over or pull-up g the hold plans with for levelling off
        internal static float ClimbGain = 1f;      // vertical acceleration (m/s2) per m/s of climb-rate error
        // Lowest load factor the hold pushes to (user decision). The game's pilot model takes the
        // absolute value of g, so negative g costs nothing more than positive g.
        internal static float MinG => Hold.Following ? -.85f : -.7f;
        internal static float FeedForwardShare = 0.85f; // share of the modelled stick given at once (the model is up to 20% off)
        internal static float IntegralBand = 0.5f; // g of error the integral counts at most
        // Steepest climb or descent path in degrees that the hold flies itself. (Switching on has
        // its own, lower limit: the Switch-On Path Limit setting.)
        internal static float MaxPathAngle = 30f;
        internal static float PitchKp = 0.3f;      // share of a load-factor error answered at once
        internal static float PitchKi = 2f;        // per second: how fast the rest is integrated away
        internal static float PositiveG = 0.5f;    // below this commanded load factor the turn fades out (none at 0 g and below)
        internal static float LimitGain = 0.7f;    // extra share of the error answered at once while the load factor is outside its range
        internal static float SlowPitchKp = 0.2f, SlowPitchKi = 1f; // the same for a slow roller
        internal static float SlowAltitudeGain = 0.3f, SlowClimbGain = 0.6f;
        internal static float AccelFilter = 0.08f; // seconds, low-pass on the measured acceleration
        private const float MinUp = 0.05f;         // the aircraft's up axis must point at least this far up (87 degrees of bank) for a pull to lift

        private const float StickRate = 2f;        // stick travel per second after switch-on (full travel in half a second)
        private const float SmoothStart = 2f;      // seconds after switch-on with that limit

        // CannotHold: below the target and not climbing for this long, or too slow for this long.
        // Too slow: below MinSpeedFactor times the aircraft's take-off speed.
        private const float SinkMargin = 30f, SinkClimbRate = 0.5f, SinkSeconds = 10f, SlowSeconds = 1f, MinSpeedFactor = 0.8f;
        // CannotHold: bank or pitch this far past what the hold commands, and not returning, for this long.
        private const float UpsetBank = 10f, UpsetPitch = 25f, UpsetSeconds = 2f, UpsetReturnRate = 3f, UpsetLimit = 8f;

        private static readonly Pid RollPid = new Pid(), RollRatePid = new Pid();
        private static readonly TerrainScan Terrain = new TerrainScan();
        internal static float ElevationLimit => pathAngle;
        private static Profile profile;
        private static bool initialize;
        private static float minSpeed, takeoffSpeed, cornerSpeed, aircraftG, rollRateLimit, headingGain, pitchKp, pitchKi;
        // Private game members: the fly-by-wire's g limit, corner speed and roll rate.
        private static AccessTools.FieldRef<ControlsFilter.FlyByWire, float>? fbwG, fbwRoll;
        private static bool fbwResolved;
        private static float pitchAgility, rollFullTime, outTime;
        // Helicopters (HeloControlsFilter), in forward flight only. The same law flies them: at speed
        // a rotor answers the pitch stick like a wing. Measured on the UH-90 Ibis: the g it gives
        // grows with the square of the speed, 2.1 g at 85 m/s, and stops growing at 12 degrees of
        // angle of attack. Asked for more, the Ibis pitched up to 80 degrees and rolled over.
        // Below 40 m/s the game's yaw weathervane is off and the nose no longer follows a turn; at
        // 60 m/s it works fully (both helicopters).
        internal static float HeloOnSpeed = 60f, HeloOffSpeed = 40f;
        // The Ibis climbs about 10 degrees at full collective; steeper only trades the speed away.
        internal static float HeloPathAngle = 10f;
        // The rotor answers the stick in about 2 s (a jet's fly-by-wire in well under 1), so the
        // direct answer to a load-factor error is stronger: with the jet value the altitude swung
        // 12 m for half a minute after a turn.
        internal static float HeloPitchKp = 2f;
        // AoaLimit and AoaGiveUp for a rotor: its lift stops growing at 12 degrees.
        internal static float HeloAoaLimit = 8f, HeloAoaGiveUp = 12f;
        private static bool helo;
        private static float heloPitchRate;
        private static System.Reflection.FieldInfo? heloFbw, heloRates, heloGLimit;
        private static float aoaLimit, aoaGiveUp, pathAngle;
        private static float sinkTime, slowTime, upsetTime, lastAbsBank, lastAbsPitch, noseUpOut, rightOut, sinceStart, pitchIntegral, slipSlow;
        private static float altitudeGain, climbGain;
        private static Vector3 lastVelocity, acceleration;

        // Measured each physics step while the hold is on.
        internal static float Altitude, Heading, ClimbRate, Bank, Pitch, Airspeed, Course, HorizontalSpeed;
        // The law's own values of the last step (test telemetry).
        internal static float LoadFactor, GBudget, TargetBank, NeedG, ClimbTarget, AngleOfAttack;

        internal static void Begin(Aircraft aircraft)
        {
            Terrain.Reset();
            profile = Profile.For(aircraft.definition.jsonKey);
            ReadAircraft(aircraft);
            minSpeed = helo ? HeloOffSpeed : Mathf.Max(takeoffSpeed * MinSpeedFactor, 20f);
            RollPid.Reset(); RollRatePid.Reset();
            sinkTime = 0f;
            slowTime = 0f;
            upsetTime = 0f;
            outTime = 0f;
            rollFullTime = 0f;
            lastAbsBank = 180f;
            lastAbsPitch = 90f;
            initialize = true;
        }

        // What this aircraft can do. The game's fly-by-wire holds the real numbers (the Darkreach
        // pulls 4 g and rolls a third as fast as a fighter); the public aircraft parameters are the
        // fallback. A slow roller gets a slower roll, a softer heading loop and a softer pitch loop:
        // with the fighter values its heading hunted and its pitch swung.
        private static void ReadAircraft(Aircraft aircraft)
        {
            var parameters = aircraft.GetAircraftParameters();
            takeoffSpeed = parameters.takeoffSpeed;
            cornerSpeed = parameters.cornerSpeed;
            aircraftG = Mathf.Max(parameters.aircraftGLimit, 2f);
            float fullRoll = 0f;
            pitchAgility = 0f; // an aircraft the hold knows nothing about is flown as a slow one
            if (!fbwResolved)
            {
                fbwResolved = true;
                try
                {
                    fbwG = AccessTools.FieldRefAccess<ControlsFilter.FlyByWire, float>("gLimitPositive");
                    fbwRoll = AccessTools.FieldRefAccess<ControlsFilter.FlyByWire, float>("maxRollAngularVel");
                }
                catch (Exception error)
                {
                    fbwG = null;
                    Plugin.Report("fly-by-wire values (ControlsFilter.FlyByWire)", error);
                }
            }
            var filter = aircraft.GetControlsFilter();
            var fbw = filter != null ? filter.GetFlyByWire() : null;
            if (fbw != null && fbw.Enabled)
            {
                var values = fbw.GetParameters().Item2; // [1] full-stick pitch rate in rad/s, [2] corner speed
                if (values[2] > 1f) cornerSpeed = values[2];
                pitchAgility = Mathf.Clamp01((values[1] - SlowPitchRate) / (AgilePitchRate - SlowPitchRate));
                if (fbwG != null && fbwRoll != null)
                {
                    if (fbwG(fbw) >= 2f) aircraftG = fbwG(fbw);
                    fullRoll = 0.5f * fbwRoll(fbw) * Mathf.Rad2Deg; // the fly-by-wire's roll rate at full stick
                }
            }
            helo = filter is HeloControlsFilter;
            aoaLimit = helo ? HeloAoaLimit : AoaLimit;
            aoaGiveUp = helo ? HeloAoaGiveUp : AoaGiveUp;
            heloPitchRate = 0f;
            pathAngle = helo ? HeloPathAngle : MaxPathAngle;
            if (helo)
            {
                // The helicopter's own fly-by-wire (a private nested class): its g limit, and the
                // full-stick pitch, yaw and roll rates in rad/s.
                try
                {
                    heloFbw ??= AccessTools.Field(typeof(HeloControlsFilter), "heloFlyByWire");
                    object values = heloFbw.GetValue(filter);
                    heloGLimit ??= AccessTools.Field(values.GetType(), "gLimit");
                    heloRates ??= AccessTools.Field(values.GetType(), "maxAngularVel");
                    aircraftG = Mathf.Max((float)heloGLimit.GetValue(values), 2f);
                    var rates = (Vector3)heloRates.GetValue(values);
                    heloPitchRate = rates.x;
                    fullRoll = rates.z * Mathf.Rad2Deg;
                }
                catch (Exception error)
                {
                    Plugin.Report("helicopter fly-by-wire values (HeloControlsFilter.heloFlyByWire)", error);
                }
            }
            // The fly-by-wire's roll number alone is no guide: the fast bomber's promises 170 degrees
            // per second and the aircraft reaches 50. Its slow pitch rate marks it as a heavy aircraft.
            rollRateLimit = fullRoll > 0f ? Mathf.Clamp(RollShare * fullRoll, 20f, MaxRollRate) : SlowRollRate;
            rollRateLimit = Mathf.Min(rollRateLimit, Mathf.Lerp(SlowRollRate, MaxRollRate, pitchAgility));
            ApplyAgility();
        }

        private static void ApplyAgility()
        {
            float agility = Mathf.Min(pitchAgility, Mathf.Clamp01((rollRateLimit - SlowRollRate) / (MaxRollRate - SlowRollRate)));
            // Below SlowRollRate the heading gain goes down with the roll rate: reversing a bank takes
            // that much longer. (The Ibis rolls 34 degrees per second; with the gain of a 45 degree
            // roller it rocked to 55 degrees of bank each way for 20 s after switch-on in a turn.)
            headingGain = Mathf.Lerp(SlowHeadingGain, HeadingGain, agility) * Mathf.Min(1f, rollRateLimit / SlowRollRate);
            pitchKp = helo ? HeloPitchKp : Mathf.Lerp(SlowPitchKp, PitchKp, agility);
            // The Hammerhead oscillates under the upstream pitch loop. Reduce only
            // immediate feedback, retaining feed-forward and the aircraft's own g limit.
            pitchKp *= profile.PitchScale;
            pitchKi = Mathf.Lerp(SlowPitchKi, PitchKi, agility);
            altitudeGain = Mathf.Lerp(SlowAltitudeGain, AltitudeGain, agility);
            climbGain = Mathf.Lerp(SlowClimbGain, ClimbGain, agility);
        }

        internal static void Measure(Aircraft aircraft)
        {
            var t = aircraft.transform;
            var rb = aircraft.rb;
            Altitude = t.position.GlobalY();
            Heading = t.eulerAngles.y;
            ClimbRate = rb.velocity.y;
            Bank = -Mathf.DeltaAngle(0f, t.eulerAngles.z);             // positive: right wing down
            Pitch = Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg; // positive: nose up
            Vector3 air = rb.velocity - aircraft.GetWindVelocity();
            Airspeed = air.magnitude;
            HorizontalSpeed = Mathf.Sqrt(air.x * air.x + air.z * air.z);
            Course = Mathf.Atan2(air.x, air.z) * Mathf.Rad2Deg;       // direction of flight through the air
        }

        internal static bool VectorAngles(Aircraft aircraft, out float course, out float elevation)
        {
            var velocity = aircraft.cockpit.rb.velocity;
            if (!FlightGuidance.Angles(velocity.x, velocity.y, velocity.z, out course, out elevation)) return false;
            float limit = aircraft.GetControlsFilter() is HeloControlsFilter ? HeloPathAngle : MaxPathAngle;
            elevation = Mathf.Clamp(elevation, -limit, limit);
            return true;
        }

        // The flight path climbs or descends too steeply to switch the hold on. Levelling off costs
        // altitude with the square of the climb rate: the Compass at 250 to 260 m/s went 245 m over from a
        // 17 degree climb and 456 m over from 23 degrees (the push is limited to MinG).
        internal static bool TooSteep(Aircraft aircraft)
        {
            Measure(aircraft);
            return Mathf.Abs(ClimbRate) > Mathf.Max(Airspeed, 1f) * Mathf.Sin(Plugin.Instance!.SwitchOnPathLimit.Value * Mathf.Deg2Rad);
        }

        // A helicopter below its forward-flight speed.
        internal static bool TooSlow(Aircraft aircraft)
        {
            Measure(aircraft);
            return aircraft.GetControlsFilter() is HeloControlsFilter && Airspeed < HeloOnSpeed;
        }

        // Writes pitch and roll. pilotNoseUp and pilotRight are the pilot's stick in the hold's
        // sign convention; on the first step after Begin the controllers start from them.
        // Returns false when the aircraft cannot keep the target.
        internal static bool Step(Aircraft aircraft, ControlInputs inputs, float targetHeading,
            float pilotNoseUp, float pilotRight, float dt)
        {
            if (dt <= 0f) return true;
            var settings = Plugin.Instance!;
            var rb = aircraft.rb;
            var t = aircraft.transform;
            float speed = Mathf.Max(Airspeed, 1f);
            float q = 0.5f * aircraft.airDensity * Airspeed * Airspeed;

            // Acceleration from the velocity change. The load factor is its part along the aircraft's
            // up axis, with gravity added: 1 in level flight, 1 / cos(bank) in a level turn.
            Vector3 velocity = rb.velocity;
            if (initialize)
            {
                lastVelocity = velocity;
                acceleration = aircraft.accel * Gravity; // the game's own value of the last step, in g
            }
            else
            {
                acceleration = Vector3.Lerp(acceleration, (velocity - lastVelocity) / dt, dt / (AccelFilter + dt));
                lastVelocity = velocity;
            }
            float upY = t.up.y;
            LoadFactor = Vector3.Dot(acceleration / Gravity + Vector3.up, t.up);

            // The g budget. The wing lifts the aircraft's g limit at its corner speed and less below
            // it, with dynamic pressure (the game's fly-by-wire scales the stick the same way).
            float pressure = cornerSpeed > 1f ? aircraft.airDensity * speed * speed / (1.225f * cornerSpeed * cornerSpeed) : 1f;
            // Below the corner speed the wing stalls at about aircraftG * pressure; the hold stays well
            // under that. The angle of attack measures the same margin directly: lift grows with it,
            // so the wing has about loadFactor * AoaLimit / angle to give. (The take-off speed is no
            // guide: the Medusa's is 40 m/s and it stalled at 50 with the throttle closed.)
            Vector3 airLocal = t.InverseTransformDirection(velocity - aircraft.GetWindVelocity());
            AngleOfAttack = airLocal.z > 1f ? Mathf.Atan2(-airLocal.y, airLocal.z) * Mathf.Rad2Deg : 90f; // moving backwards: no lift
            float aoaG = AngleOfAttack > 2f ? Mathf.Max(LoadFactor, 0.5f) * aoaLimit / AngleOfAttack : 100f;
            float liftG = Mathf.Min(LiftShare * aircraftG * pressure, aoaG);
            // A helicopter carries its weight with the collective; what the wing formula describes
            // is the lift it has on top of that.
            if (helo) liftG = Mathf.Min(1f + LiftShare * (aircraftG - 1f) * pressure, aoaG);
            GBudget = Mathf.Max(Mathf.Min(settings.GLimit.Value, StructureShare * aircraftG, liftG), 1f);

            // Altitude -> climb rate -> vertical acceleration. With little speed margin the hold
            // does not climb: it trades height for speed instead of stalling (and then gives up, see below).
            // For a first-order climb response, height gain = climb gain / 4
            // gives a critically damped capture. Slope feed-forward remains independent.
            bool pullUp = Terrain.Update(aircraft, settings, Altitude, Bank, rollRateLimit, GBudget, climbGain * .25f, dt);
            float targetAltitude = Hold.TargetAltitude;
            float climbLimit = speed * Mathf.Sin(pathAngle * Mathf.Deg2Rad);
            if (!Hold.AvoidingTerrain && !Hold.VectorMode && !Hold.Following)
                climbLimit = Mathf.Min(settings.ClimbRateLimit.Value, climbLimit);
            float climbAuthority = Mathf.Clamp01((liftG - 1.2f) / 0.8f);
            // Far from the target the climb rate follows the braking curve: no faster than the hold
            // can level off from with BrakeShare of the g it may use for that.
            // The altitude loop uses the same g as the turn: it pulls up to the budget and pushes
            // down to MinG. Levelling off from a climb is a push, from a descent a pull.
            float altitudeError = targetAltitude - Altitude;
            float pull = Mathf.Max(GBudget - 1f, 0.2f), push = 1f - MinG;
            float brake = BrakeShare * Gravity * (altitudeError > 0f ? push : pull);
            float approach = Mathf.Min(altitudeGain * Mathf.Abs(altitudeError), Mathf.Sqrt(2f * brake * Mathf.Abs(altitudeError)));
            ClimbTarget = Mathf.Clamp(Mathf.Sign(altitudeError) * approach, -climbLimit, climbLimit * climbAuthority);
            if (Hold.Route != null && !Hold.AvoidingTerrain)
                ClimbTarget = Mathf.Max(-climbLimit, ClimbTarget - Hold.Route.Sink);
            var ground = Hold.VectorMode || Hold.Route != null ? aircraft.cockpit.rb.velocity : velocity;
            Hold.Heading = (Hold.VectorMode || Hold.Route != null) && FlightGuidance.Angles(ground.x, ground.y, ground.z, out float track, out _)
                ? track : Heading;
            bool vector = Hold.VectorMode && !Hold.AvoidingTerrain;
            if (vector)
            {
                float vertical = FlightGuidance.VerticalSpeed(FlightGuidance.Horizontal(ground.x, ground.z), Hold.TargetElevation);
                ClimbTarget = Mathf.Min(vertical, climbLimit * climbAuthority);
            }
            if (Hold.Following)
                ClimbTarget = Mathf.Clamp(Terrain.FollowRate, -climbLimit, climbLimit * climbAuthority);
            if (pullUp) ClimbTarget = Mathf.Max(ClimbTarget, climbLimit * climbAuthority);
            float wantAccel = Mathf.Clamp(climbGain * (ClimbTarget - ClimbRate), -push * Gravity, pull * Gravity);

            // Vertical acceleration -> load factor -> stick. Full stick asks the game's fly-by-wire
            // for about gPerStick; the feed-forward uses that, and the integral finds the rest (and
            // all of it on an aircraft without fly-by-wire).
            // The fly-by-wire works with the aircraft's speed over the ground, so its part does too.
            float nativeSpeed = Mathf.Max(aircraft.speed, 1f);
            float nativePressure = cornerSpeed > 1f ? aircraft.airDensity * nativeSpeed * nativeSpeed / (1.225f * cornerSpeed * cornerSpeed) : 1f;
            float gPerStick = aircraftG * Mathf.Clamp(nativePressure, 0.3f, 1f) * speed / Mathf.Max(nativeSpeed, 0.75f * cornerSpeed);
            // A helicopter's stick asks for a pitch rate, whatever the speed.
            if (heloPitchRate > 0f) gPerStick = heloPitchRate * nativeSpeed / Gravity;
            gPerStick = Mathf.Max(gPerStick, 1f);
            float errorG;
            if (upY > MinUp)
            {
                NeedG = Mathf.Clamp((1f + wantAccel / Gravity) / upY, MinG, GBudget);
                errorG = (wantAccel - acceleration.y) / (Gravity * upY);
            }
            else
            {
                // On its side, inverted or pointing straight up or down: a pull cannot lift, and from
                // straight up it would take the aircraft over the top. Unload to zero g: the bank
                // loop rolls back, and a nose that points up falls to the horizon by itself.
                NeedG = 0f;
                errorG = -LoadFactor;
            }
            errorG = Mathf.Clamp(errorG, MinG - LoadFactor, GBudget - LoadFactor);
            // The integral takes at most IntegralBand of error per step: while the aircraft is still
            // answering a large change (rolling into a turn), it must not wind up and overshoot the g budget.
            float feedForward = FeedForwardShare * (NeedG - upY) / gPerStick;
            float proportional = pitchKp * errorG / gPerStick;
            // Outside the g range the stick answers the excess more strongly (switch-on in a climb
            // went to -2.1 g against a floor of -0.7 without this).
            float excess = LoadFactor > GBudget ? GBudget - LoadFactor : LoadFactor < MinG ? MinG - LoadFactor : 0f;
            proportional += LimitGain * excess / gPerStick;
            // Switch-on: the integral starts empty, so the pull or push the hold wants comes at once;
            // the stick limit further down makes the hand-over from the pilot's stick smooth.
            // (Starting the integral from the pilot's stick cancelled the pull: 430 m lost out of a
            // 16 degree dive. Starting it from the load factor of the moment was wrong after a
            // released pull, where the load factor lags the stick: -2.1 g against the floor of -0.7.)
            if (initialize) pitchIntegral = 0f;
            else pitchIntegral += pitchKi * Mathf.Clamp(errorG, -IntegralBand, IntegralBand) / gPerStick * dt;
            pitchIntegral = Mathf.Clamp(pitchIntegral, -1f - feedForward - proportional, 1f - feedForward - proportional);
            float noseUp = Mathf.Clamp(feedForward + proportional + pitchIntegral, -1f, 1f);

            // Heading -> turn rate -> bank of a level turn at this speed -> roll rate -> stick.
            // What the altitude needs comes off the budget first.
            // The turn is flown on the direction of flight, not on the nose. A bank turns the flight
            // path at once, but the nose follows late and swings the other way first on a slow
            // aircraft (the Darkreach hunted +-3 degrees on its nose heading). The slow part of the
            // difference between nose and path is added back, so the nose still ends on the target.
            // Flying almost straight up or down there is no direction of flight; the nose heading serves.
            bool hasCourse = HorizontalSpeed > 20f;
            float slip = hasCourse ? Mathf.DeltaAngle(Course, Heading) : 0f;
            slipSlow = initialize ? slip : slipSlow + Mathf.DeltaAngle(slipSlow, slip) * dt / (SlipFilter + dt);
            float steeringHeading = Hold.VectorMode || Hold.Route != null ? Hold.Heading : hasCourse ? Course + slipSlow : Heading;
            float headingError = Mathf.DeltaAngle(steeringHeading, targetHeading);
            float levelG = 1f + Mathf.Max(wantAccel, 0f) / Gravity;
            float bankCeiling = Mathf.Min(MaxBank, Mathf.Acos(Mathf.Clamp01(levelG / (TurnShare * GBudget))) * Mathf.Rad2Deg);
            float maxTurnRate = Gravity * Mathf.Tan(bankCeiling * Mathf.Deg2Rad) / speed * Mathf.Rad2Deg;
            // The same braking curve for the turn: rolling out of the bank takes time, so the turn
            // rate comes down early enough to stop on the heading.
            float ceilingRad = Mathf.Max(bankCeiling, 1f) * Mathf.Deg2Rad;
            float rollOut = RollOutShare * rollRateLimit * Gravity / speed * Mathf.Tan(ceilingRad) / ceilingRad; // deg/s2
            float turnApproach = Mathf.Min(headingGain * Mathf.Abs(headingError), Mathf.Sqrt(2f * rollOut * Mathf.Abs(headingError)));
            float turnRate = Mathf.Sign(headingError) * Mathf.Min(turnApproach, maxTurnRate);
            TargetBank = Mathf.Clamp(Mathf.Atan(speed * turnRate * Mathf.Deg2Rad / Gravity) * Mathf.Rad2Deg, -bankCeiling, bankCeiling);
            TargetBank = pullUp ? 0f : FlightGuidance.BankForError(TargetBank, headingError);
            // A bank turns the aircraft only while the wing lifts upward. In a push to negative g it
            // turns it the other way (the heading error grew and the bank went to 81 degrees during
            // a push-over), so the wings stay level until the pitch loop asks for positive g again.
            TargetBank *= Mathf.Clamp01(NeedG / PositiveG);
            float rollRate = -t.InverseTransformDirection(rb.angularVelocity).z * Mathf.Rad2Deg; // positive: rolling right
            if (initialize) RollPid.Init(profile.Roll, TargetBank, Bank, 0f, 0f, rollRate);
            // The roll rate also follows a braking curve: an aircraft takes about a second to build
            // or stop its roll rate, and without this the Vortex rolled 5 degrees past the bank.
            float rollBrake = Mathf.Min(rollRateLimit, Mathf.Sqrt(2f * RollBrakeShare * rollRateLimit * Mathf.Abs(TargetBank - Bank)) + 2f);
            float targetRollRate = RollPid.Update(profile.Roll, TargetBank, Bank, 0f, dt, -rollBrake, rollBrake);
            var rollRateGains = profile.RollRate.Scheduled(q, RefQ, SchedExp, SchedExp, SchedMin, SchedMax);
            if (initialize) RollRatePid.Init(rollRateGains, targetRollRate, rollRate, pilotRight);
            float right = RollRatePid.Update(rollRateGains, targetRollRate, rollRate, 0f, dt, -1f, 1f);
            // An aircraft can roll slower than its numbers say (a heavy loadout, damage). When the
            // stick has been at full roll for RollLearnSeconds, the rate it reached is what it can do.
            rollFullTime = Mathf.Abs(right) > 0.95f && right * targetRollRate > 0f ? rollFullTime + dt : 0f;
            if (rollFullTime > RollLearnSeconds && Mathf.Abs(rollRate) < rollRateLimit)
            {
                rollRateLimit = Mathf.Max(Mathf.Abs(rollRate), MinRollRate);
                ApplyAgility();
            }
            // Invalid numbers (a destroyed aircraft's physics) must never reach the stick.
            if (float.IsNaN(noseUp) || float.IsInfinity(noseUp) || float.IsNaN(right) || float.IsInfinity(right)
                || float.IsNaN(pilotNoseUp) || float.IsNaN(pilotRight)) return false;

            // The game's controlInputs.pitch is positive nose down. Right after switch-on the stick
            // moves from the pilot's position at most StickRate; later it is not limited (a rate
            // limit inside the loop made the CI-22 oscillate).
            if (initialize)
            {
                noseUpOut = pilotNoseUp;
                rightOut = pilotRight;
                sinceStart = 0f;
                initialize = false;
            }
            float maxStep = sinceStart < SmoothStart ? StickRate * dt : 2f;
            sinceStart += dt;
            noseUpOut = Mathf.MoveTowards(noseUpOut, noseUp, maxStep);
            rightOut = Mathf.MoveTowards(rightOut, right, maxStep);
            inputs.pitch = -noseUpOut;
            inputs.roll = rightOut;

            sinkTime = !vector && targetAltitude - Altitude > SinkMargin && ClimbRate < SinkClimbRate ? sinkTime + dt : 0f;
            slowTime = Airspeed < minSpeed || AngleOfAttack > aoaGiveUp ? slowTime + dt : 0f;
            // The hold never commands these attitudes: past them and not returning, it has lost
            // control (damage, a spin). Switching on in a steep turn or inverted is a normal return.
            float absBank = Mathf.Abs(Bank), absPitch = Mathf.Abs(Pitch);
            bool bankOut = absBank > MaxBank + UpsetBank, pitchOut = absPitch > MaxPathAngle + UpsetPitch;
            bool returning = (!bankOut || absBank < lastAbsBank - UpsetReturnRate * dt)
                && (!pitchOut || absPitch < lastAbsPitch - UpsetReturnRate * dt);
            upsetTime = (bankOut || pitchOut) && !returning ? upsetTime + dt : 0f;
            // And however it moves, it must be back inside within UpsetLimit (a slow roller needs
            // about 5 s from inverted): a stuck aircraft that twitches would never count as not returning.
            outTime = bankOut || pitchOut ? outTime + dt : 0f;
            lastAbsBank = absBank;
            lastAbsPitch = absPitch;
            return sinkTime < SinkSeconds && slowTime < SlowSeconds && upsetTime < UpsetSeconds && outTime < UpsetLimit;
        }

        // NO Autopilot's default gains and its per-aircraft differences (Profiles/*.json).
        private readonly struct Profile
        {
            internal readonly PidGains Roll, RollRate;

            internal readonly float PitchScale;

            private Profile(PidGains roll, PidGains rollRate, float pitchScale)
            {
                Roll = roll; RollRate = rollRate; PitchScale = pitchScale;
            }

            private static readonly PidGains DefaultRoll = new PidGains(5f, 0f, 0.2f);
            private static readonly PidGains DefaultRollRate = new PidGains(0.004f, 0.3852f, 0f);

            internal static Profile For(string? jsonKey)
            {
                var rollRate = DefaultRollRate;
                switch ((jsonKey ?? "").ToLowerInvariant())
                {
                    case "coin": rollRate = rollRate.WithSmoothing(0.1f, 0.1f); break;
                    case "fighter1":
                    case "smallfighter1":
                    case "quadvtol1": rollRate = rollRate.WithKp(0.002f); break;
                }
                return new Profile(DefaultRoll, rollRate, FlightGuidance.PitchScale(jsonKey));
            }
        }
    }
}
