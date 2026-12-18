using System;

namespace NuclearDualSense
{
    // Which pedal a yaw part works for. Both: a centre rudder, tail rotor or nozzle that
    // yaws either way. Left/Right: a part on that side of the aircraft.
    internal enum PedalSide
    {
        Both,
        Left,
        Right,
    }

    // Engine-independent rudder-force math, linked into tests/LogicChecks. All forces are
    // the game's own live forces in newtons; this file only turns them into 0..1 loads.
    internal static class RudderMath
    {
        internal const float SeaLevelDensity = 1.225f;
        internal const float Gravity = 9.81f;
        // Parts nearer the centreline than this (metres, aircraft local X) count as centre parts.
        internal const float CentreBand = 0.5f;
        // A side rudder (twin tails) still counts this much for the other pedal: both
        // rudders deflect together, but losing one is felt most on its own side.
        internal const float OppositeSideWeight = 0.5f;
        // Lift coefficient that counts as a fully loaded rudder (the game's default airfoil
        // peaks at 1.8). With it, full load is a rudder lifting with CL 1 at the aircraft's
        // corner speed in sea-level air.
        internal const float ReferenceLiftCoefficient = 1f;
        // Reference airspeeds (m/s) when an aircraft has no corner speed.
        internal const float MaxSpeedShare = 0.6f;
        internal const float FallbackReferenceSpeed = 150f;
        // A wheel at this share of its full suspension travel carries its normal static load.
        internal const float StaticCompressionShare = 0.5f;

        // Airspeed (m/s) where each aircraft's own surfaces count as fully loaded: its
        // AircraftParameters.cornerSpeed, so a Cricket and a Darkreach both self-scale.
        internal static float ReferenceSpeed(float cornerSpeed, float maxSpeed)
        {
            if (cornerSpeed > 10f) return cornerSpeed;
            if (maxSpeed > 10f) return maxSpeed * MaxSpeedShare;
            return FallbackReferenceSpeed;
        }

        // Force (N) of a fully loaded rudder: 0.5 * rho0 * v^2 * S * CL_ref.
        internal static float SurfaceReferenceForce(float wingArea, float referenceSpeed)
            => 0.5f * SeaLevelDensity * referenceSpeed * referenceSpeed * Math.Max(wingArea, 0.1f) * ReferenceLiftCoefficient;

        // The game's split rudder drag (ControlSurface.Aero): splitAmount * splitDrag * rho * v^2.
        internal static float SplitDragForce(float splitAmount, float splitDrag, float density, float airspeedSquared)
            => Math.Max(splitAmount, 0f) * Math.Max(splitDrag, 0f) * Math.Max(density, 0f) * Math.Max(airspeedSquared, 0f);

        // Split drag of a fully open split rudder at the reference speed in sea-level air.
        internal static float SplitReferenceForce(float maxSplit, float splitDrag, float referenceSpeed)
            => Math.Max(SplitDragForce(maxSplit, splitDrag, SeaLevelDensity, referenceSpeed * referenceSpeed), 1f);

        // Signed yaw force (N) of a part's force in aircraft-local axes (x right, z forward),
        // at local position (x, z) from the centre of mass: the yaw moment divided by the arm.
        // Positive yaws the nose right, which is what right rudder does, so it is the force
        // the right pedal holds (R2); negative is the force the left pedal holds (L2).
        // A tail fin pushed left (-x) behind the centre of mass gives a positive value.
        internal static float YawForce(float localX, float localZ, float forceX, float forceZ)
        {
            float arm = (float)Math.Sqrt(localX * localX + localZ * localZ);
            if (!(arm > 0.01f)) return 0f;
            // Unity is left-handed: (r x F).y = z * Fx - x * Fz, positive turns +z towards +x.
            float moment = localZ * forceX - localX * forceZ;
            float result = moment / arm;
            return float.IsNaN(result) || float.IsInfinity(result) ? 0f : result;
        }

        // Splits a signed yaw force into the left and right pedal loads (0..1).
        internal static void PedalLoads(float yawForce, float referenceForce, out float left, out float right)
        {
            float reference = Math.Max(referenceForce, 1f);
            left = TriggerMath.Clamp01(-yawForce / reference);
            right = TriggerMath.Clamp01(yawForce / reference);
        }

        // Live thrust (N) over a maximum thrust (N); reverse thrust counts as thrust.
        internal static float ThrustRatio(float thrust, float maxThrust)
            => maxThrust > 0f ? TriggerMath.Clamp01(Math.Abs(thrust) / maxThrust) : 0f;

        // Ideal hover thrust (N) of a rotor disc at its nominal power, from momentum theory:
        // T = (2 * rho0 * A * P^2)^(1/3), the formula the game's DuctedFan uses for its thrust.
        internal static float RotorReferenceThrust(float bladeLength, float nominalPower)
        {
            float area = (float)Math.PI * bladeLength * bladeLength;
            if (!(area > 0f) || !(nominalPower > 0f)) return 0f;
            return (float)Math.Pow(2.0 * SeaLevelDensity * area * nominalPower * (double)nominalPower, 1.0 / 3.0);
        }

        // Side force (N) of a yaw nozzle: thrust times the sine of its live yaw angle.
        // The game sets the angle to -yaw * thrustVectoring.y, so the right pedal's side is
        // the sign opposite to thrustVectoring.y. Positive result: right pedal.
        internal static float NozzleYawForce(float thrust, float nozzleYawDegrees, float vectoringYawDegrees)
        {
            if (vectoringYawDegrees == 0f) return 0f;
            float side = Math.Abs(thrust) * (float)Math.Sin(nozzleYawDegrees * Math.PI / 180.0);
            return vectoringYawDegrees > 0f ? -side : side;
        }

        // Side force (N) of a yaw nozzle at full thrust and full deflection.
        internal static float NozzleReferenceForce(float maxThrust, float vectoringYawDegrees)
            => Math.Max(Math.Abs(maxThrust) * (float)Math.Abs(Math.Sin(vectoringYawDegrees * Math.PI / 180.0)), 1f);

        // Wheel load (spring plus damping force, N) over the load at its static compression.
        internal static float WheelLoad(float wheelForce, float springRate, float suspensionTravel)
        {
            float reference = springRate * suspensionTravel * StaticCompressionShare;
            return reference > 0f ? TriggerMath.Clamp01(wheelForce / reference) : 0f;
        }

        internal static PedalSide SideFromLateral(float localX)
        {
            if (Math.Abs(localX) < CentreBand) return PedalSide.Both;
            return localX < 0f ? PedalSide.Left : PedalSide.Right;
        }

        // Split rudders and split engine thrust work for one yaw direction only, given by
        // the sign of their yaw factor (positive yaw is right rudder).
        internal static PedalSide SideFromYawFactor(float factor)
            => factor > 0f ? PedalSide.Right : factor < 0f ? PedalSide.Left : PedalSide.Both;
    }

    // Weighted health and load of one group of yaw parts, per pedal.
    internal sealed class SideAccumulator
    {
        private float weightLeft, healthLeft, loadLeft;
        private float weightRight, healthRight, loadRight;

        internal void Clear()
        {
            weightLeft = healthLeft = loadLeft = 0f;
            weightRight = healthRight = loadRight = 0f;
        }

        // exclusive: the part works for its own pedal only (split rudder, split thrust).
        internal void Add(float weight, float health, float load, PedalSide side, bool exclusive)
            => Add(weight, health, load, load, side, exclusive);

        // Separate loads for each pedal, for directional forces.
        internal void Add(float weight, float health, float leftLoad, float rightLoad, PedalSide side, bool exclusive)
        {
            if (!(weight > 0f)) return;
            float h = TriggerMath.Clamp01(health);
            float left = PedalWeight(side, true, exclusive) * weight;
            float right = PedalWeight(side, false, exclusive) * weight;
            weightLeft += left; healthLeft += left * h; loadLeft += left * TriggerMath.Clamp01(leftLoad);
            weightRight += right; healthRight += right * h; loadRight += right * TriggerMath.Clamp01(rightLoad);
        }

        internal bool HasLeft => weightLeft > 0f;
        internal bool HasRight => weightRight > 0f;
        internal float HealthLeft => weightLeft > 0f ? healthLeft / weightLeft : 0f;
        internal float HealthRight => weightRight > 0f ? healthRight / weightRight : 0f;
        internal float LoadLeft => weightLeft > 0f ? loadLeft / weightLeft : 0f;
        internal float LoadRight => weightRight > 0f ? loadRight / weightRight : 0f;

        internal static float PedalWeight(PedalSide side, bool leftPedal, bool exclusive)
        {
            if (side == PedalSide.Both) return 1f;
            bool own = (side == PedalSide.Left) == leftPedal;
            if (own) return 1f;
            return exclusive ? 0f : RudderMath.OppositeSideWeight;
        }
    }

    internal struct PedalFeel
    {
        internal float Load;
        internal float Health;

        internal void Merge(float load, float health)
        {
            Load = TriggerMath.Or(Load, load);
            Health = TriggerMath.Or(Health, health);
        }
    }
}
