using System;

namespace NuclearDualSense
{
    // Engine-independent trigger profile math, linked into tests/LogicChecks.
    // The DualSense multiple-position feedback effect has ten zones along the trigger
    // travel, each with a resistance strength of 0 to 8.
    internal static class TriggerMath
    {
        internal const int Zones = 10;
        internal const int MaxStrength = 8;
        // Force levels used for change detection (before the ten-zone profile).
        internal const int ForceSteps = 32;
        // Extra distance (in steps) a value must move past a level boundary to change level.
        internal const float Hysteresis = 0.35f;

        internal static float Clamp01(float value)
            => float.IsNaN(value) ? 0f : Math.Min(Math.Max(value, 0f), 1f);

        // Combines independent yaw sources (rudders, tail rotor, engines, wheels): each
        // adds to the feel without the sum passing 1.
        internal static float Or(float a, float b) => 1f - (1f - Clamp01(a)) * (1f - Clamp01(b));

        // load: live aerodynamic or mechanical load (0..1). health: how much of the yaw
        // system still works (0..1); the minimum resistance scales with it, so a lost
        // rudder goes slack.
        internal static float Force(float load, float health, float overall, float minimum)
        {
            float m = Clamp01(minimum);
            return Clamp01(Clamp01(overall) * (m * Clamp01(health) + (1f - m) * Clamp01(load)));
        }

        // Resistance builds along the pull: engages right at zone 0 (25% of force) so there
        // is no empty dead zone at the start, then ramps up to full force at zone 9.
        internal static void Profile(float force, float curve, byte[] zones)
        {
            float f = Clamp01(force);
            if (f <= 0f)
            {
                Array.Clear(zones, 0, Zones);
                return;
            }
            float c = Math.Max(curve, 0.05f);
            float carry = 0f;
            for (int i = 0; i < Zones; i++)
            {
                float t = i / (float)(Zones - 1);
                zones[i] = ToStrength(f * (0.25f + 0.75f * (float)Math.Pow(t, c)), ref carry);
            }
        }

        // Fixed resistance for Linear Triggers When Disabled: gentle at the start of the
        // pull, the full strength at the end.
        internal static void LinearProfile(float strength, byte[] zones)
        {
            float s = Clamp01(strength);
            if (s <= 0f)
            {
                Array.Clear(zones, 0, Zones);
                return;
            }
            float carry = 0f;
            for (int i = 0; i < Zones; i++)
            {
                float t = (i + 1) / (float)Zones;
                zones[i] = ToStrength(s * (0.35f + 0.65f * t), ref carry);
            }
        }

        // Rounds per-zone strengths (0..1 of the maximum, all above zero) to hardware levels
        // with the same error diffusion and level-1 floor as Profile.
        internal static void Dither(float[] values, byte[] zones)
        {
            float carry = 0f;
            for (int i = 0; i < Zones; i++) zones[i] = ToStrength(values[i], ref carry);
        }

        // Test Strength Override: one raw level (1..8) along the whole travel; 0 is off.
        internal static void ConstantProfile(int level, byte[] zones)
        {
            byte value = (byte)Math.Min(Math.Max(level, 0), MaxStrength);
            for (int i = 0; i < Zones; i++) zones[i] = value;
        }

        internal static bool AllZero(byte[] zones)
        {
            for (int i = 0; i < zones.Length; i++)
                if (zones[i] != 0) return false;
            return true;
        }

        internal static bool Same(byte[] a, byte[] b)
        {
            for (int i = 0; i < Zones; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // Exponential smoothing that does not depend on the frame rate.
        internal static float Smooth(float current, float target, float dt, float timeConstant)
        {
            if (!(dt > 0f) || !(timeConstant > 0f)) return target;
            return current + (target - current) * (1f - (float)Math.Exp(-dt / timeConstant));
        }

        // Rounds value (0..1) to one of ForceSteps levels, keeping the previous level
        // until the value is clearly past a boundary, so the HID output does not flicker.
        internal static int Quantize(int previous, float value)
        {
            float scaled = Clamp01(value) * ForceSteps;
            if (previous >= 0 && Math.Abs(scaled - previous) < 0.5f + Hysteresis) return previous;
            return (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
        }

        // Error diffusion across the zones: the rounding error of one zone carries into the
        // next, so a fractional strength alternates between its two neighbouring levels
        // (1.5 gives 1, 2, 1, 2) instead of rounding every zone the same way. Exact halves
        // round down first. A zone with any force is at least level 1: level 0 turns the
        // motor off, which felt like a hole in the middle of the pull. Clamping to 1 or 8
        // drops the carried error, because that limit is not a rounding error.
        private static byte ToStrength(float value, ref float carry)
        {
            float exact = Clamp01(value) * MaxStrength + carry;
            int level = (int)Math.Ceiling(exact - 0.5f - 1e-5f);
            if (level < 1)
            {
                carry = 0f;
                return 1;
            }
            if (level > MaxStrength)
            {
                carry = 0f;
                return MaxStrength;
            }
            carry = exact - level;
            return (byte)level;
        }
    }
}
