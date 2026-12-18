using System;

namespace NuclearDualSense
{
    internal enum GyroActivation
    {
        Hold,
        Toggle,
        AlwaysOn,
    }

    internal enum GyroPreset
    {
        Normal,
        TrackIRFine,
        Custom,
    }

    // The effective gyro feel after the preset is applied. Angles in degrees, times in seconds.
    internal struct GyroTuning
    {
        internal float YawSensitivity;
        internal float PitchSensitivity;
        internal float MaxYaw;
        internal float MaxPitch;
        internal float Smoothing;
        internal float Deadzone;
        internal float RecenterTime;
        internal bool InvertYaw;
        internal bool InvertPitch;
    }

    // Engine-independent gyro head-look math, linked into tests/LogicChecks.
    internal static class GyroMath
    {
        // Normal: the game's own cockpit look limits (CameraCockpitState clamps pan to
        // +-165 degrees and tilt to +-65 degrees).
        internal const float NormalMaxYaw = 165f;
        internal const float NormalMaxPitch = 65f;
        // TrackIRFine: a small correction layer on top of a head tracker.
        internal const float FineSensitivityScale = 0.35f;
        internal const float FineMaxYaw = 25f;
        internal const float FineMaxPitch = 15f;
        internal const float FineSmoothingScale = 2f;
        internal const float FineSmoothingExtra = 0.03f;
        // The combined view (game look plus gyro) never pitches past this, so the view
        // cannot flip over the top.
        internal const float PitchLimit = 89f;
        // Below this (degrees) a recenter glide ends at zero.
        internal const float RecenterEpsilon = 0.05f;

        internal static GyroTuning Resolve(GyroPreset preset, float yawSensitivity, float pitchSensitivity, float maxYaw, float maxPitch,
            float smoothing, float deadzone, float recenterTime, bool invertYaw, bool invertPitch)
        {
            var tuning = new GyroTuning
            {
                YawSensitivity = Math.Max(yawSensitivity, 0f),
                PitchSensitivity = Math.Max(pitchSensitivity, 0f),
                MaxYaw = Math.Max(maxYaw, 0f),
                MaxPitch = Math.Max(maxPitch, 0f),
                Smoothing = Math.Max(smoothing, 0f),
                Deadzone = Math.Max(deadzone, 0f),
                RecenterTime = Math.Max(recenterTime, 0f),
                InvertYaw = invertYaw,
                InvertPitch = invertPitch,
            };
            switch (preset)
            {
                case GyroPreset.Normal:
                    tuning.MaxYaw = NormalMaxYaw;
                    tuning.MaxPitch = NormalMaxPitch;
                    break;
                case GyroPreset.TrackIRFine:
                    tuning.YawSensitivity *= FineSensitivityScale;
                    tuning.PitchSensitivity *= FineSensitivityScale;
                    tuning.MaxYaw = FineMaxYaw;
                    tuning.MaxPitch = FineMaxPitch;
                    tuning.Smoothing = tuning.Smoothing * FineSmoothingScale + FineSmoothingExtra;
                    break;
            }
            return tuning;
        }

        // Soft angular-rate deadzone on the combined yaw/pitch rate (degrees per second):
        // rates below the deadzone become zero, faster ones lose the deadzone amount, so
        // there is no jump at the edge and the direction is kept.
        internal static void ApplyDeadzone(float yawRate, float pitchRate, float deadzone, out float yaw, out float pitch)
        {
            if (float.IsNaN(yawRate) || float.IsNaN(pitchRate) || float.IsInfinity(yawRate) || float.IsInfinity(pitchRate))
            {
                yaw = pitch = 0f;
                return;
            }
            float magnitude = (float)Math.Sqrt(yawRate * yawRate + pitchRate * pitchRate);
            if (magnitude <= deadzone || magnitude <= 0f)
            {
                yaw = pitch = 0f;
                return;
            }
            float scale = (magnitude - Math.Max(deadzone, 0f)) / magnitude;
            yaw = yawRate * scale;
            pitch = pitchRate * scale;
        }

        internal static float Clamp(float value, float limit)
            => Math.Min(Math.Max(value, -limit), limit);

        // Limits the gyro pitch (positive up) so the base view pitch plus the gyro pitch stays
        // within +-PitchLimit.
        internal static float LimitPitch(float offsetUp, float basePitchUp)
            => Math.Min(Math.Max(offsetUp, -PitchLimit - basePitchUp), PitchLimit - basePitchUp);

        // Exponential smoothing that does not depend on the frame rate.
        internal static float Smooth(float current, float target, float dt, float timeConstant)
        {
            if (!(dt > 0f) || !(timeConstant > 0f)) return target;
            return current + (target - current) * (1f - (float)Math.Exp(-dt / timeConstant));
        }
    }

    // Integrated gyro look offset. Yaw is positive to the right, pitch positive up, in degrees.
    internal sealed class GyroLook
    {
        internal float TargetYaw { get; private set; }
        internal float TargetPitch { get; private set; }
        internal float Yaw { get; private set; }
        internal float Pitch { get; private set; }
        internal bool Recentering { get; private set; }

        internal bool IsZero => Yaw == 0f && Pitch == 0f && TargetYaw == 0f && TargetPitch == 0f;

        internal void Reset()
        {
            TargetYaw = TargetPitch = Yaw = Pitch = 0f;
            Recentering = false;
        }

        // Starts a smooth glide back to the centre. Gyro input is ignored until it ends.
        internal void Recenter()
        {
            if (!IsZero) Recentering = true;
        }

        internal void CancelRecenter() => Recentering = false;

        // yawDelta/pitchDelta: how far the controller turned during dt (degrees, yaw right and
        // pitch up positive, before sensitivity). active: gyro input counts this frame.
        internal void Step(bool active, float yawDelta, float pitchDelta, float dt, in GyroTuning tuning)
        {
            if (!(dt > 0f)) return;

            if (Recentering)
            {
                if (tuning.RecenterTime <= 0f)
                {
                    TargetYaw = TargetPitch = 0f;
                }
                else
                {
                    // About 95% of the way back after RecenterTime.
                    float keep = (float)Math.Exp(-3f * dt / tuning.RecenterTime);
                    TargetYaw *= keep;
                    TargetPitch *= keep;
                }
                if (Math.Abs(TargetYaw) < GyroMath.RecenterEpsilon && Math.Abs(TargetPitch) < GyroMath.RecenterEpsilon)
                {
                    TargetYaw = TargetPitch = 0f;
                    Recentering = false;
                }
            }
            else if (active)
            {
                GyroMath.ApplyDeadzone(yawDelta / dt, pitchDelta / dt, tuning.Deadzone, out float yawRate, out float pitchRate);
                TargetYaw += yawRate * dt * tuning.YawSensitivity * (tuning.InvertYaw ? -1f : 1f);
                TargetPitch += pitchRate * dt * tuning.PitchSensitivity * (tuning.InvertPitch ? -1f : 1f);
            }

            // Also shrinks the offset at once when the preset limits get smaller.
            TargetYaw = GyroMath.Clamp(TargetYaw, tuning.MaxYaw);
            TargetPitch = GyroMath.Clamp(TargetPitch, tuning.MaxPitch);

            Yaw = GyroMath.Clamp(GyroMath.Smooth(Yaw, TargetYaw, dt, tuning.Smoothing), tuning.MaxYaw);
            Pitch = GyroMath.Clamp(GyroMath.Smooth(Pitch, TargetPitch, dt, tuning.Smoothing), tuning.MaxPitch);
            if (TargetYaw == 0f && Math.Abs(Yaw) < 0.01f) Yaw = 0f;
            if (TargetPitch == 0f && Math.Abs(Pitch) < 0.01f) Pitch = 0f;
        }
    }
}
