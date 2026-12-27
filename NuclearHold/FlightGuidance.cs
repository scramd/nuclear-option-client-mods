using System;

namespace NuclearHold
{
    // World angles of the same velocity vector that the game projects onto the HUD.
    internal static class FlightGuidance
    {
        // NO Autopilot's UCAV1 proportional pitch gain is 1/4 of its default.
        // Our controller works in g, so use the ratio, not the absolute PID values.
        internal static float PitchScale(string? key) =>
            string.Equals(key, "ucav1", StringComparison.OrdinalIgnoreCase) ? 0.25f : 1f;

        // Ease the climb before a crest. The ridge constraint still protects the near slope.
        internal static float CrestRate(float rise, float ahead)
        {
            float beyond = ahead - rise * 1.5f; // slope from 1.5 to 2.5 seconds
            return rise > 0 && beyond < 0 ? MathF.Max(0, rise + .5f * (beyond - rise)) : rise;
        }

        // Follow the average slope ahead while correcting the present height error.
        internal static float ContourRate(float error, float rise, float gain, float acceleration)
        {
            // Reserve room to arrest a descent, including one controller response time.
            float correction = error * gain;
            if (error < 0f)
            {
                float lag = acceleration / gain;
                correction = MathF.Max(correction, lag - MathF.Sqrt(lag * lag - 2f * acceleration * error));
            }
            return correction + rise;
        }

        internal static float BoxDepth(float width, float height, float length, float margin,
            float upX, float upY, float upZ) =>
            MathF.Abs(upX) * (width * .5f + margin) + MathF.Abs(upY) * (height * .5f + margin)
            + MathF.Abs(upZ) * (length * .5f + margin);

        internal static float RidgeRate(float delta, float seconds, float acceleration, float reaction)
        {
            float available = MathF.Max(0f, seconds - reaction);
            return (delta - 0.5f * acceleration * available * available) / seconds;
        }

        internal static float Horizontal(float x, float z) => MathF.Sqrt(x * x + z * z);

        internal static bool Angles(float x, float y, float z, out float track, out float elevation)
        {
            float horizontal = Horizontal(x, z);
            track = MathF.Atan2(x, z) * (180f / MathF.PI);
            if (track < 0f) track += 360f;
            elevation = MathF.Atan2(y, horizontal) * (180f / MathF.PI);
            return horizontal > 1f && horizontal * horizontal + y * y > 100f;
        }

        internal static float VerticalSpeed(float horizontal, float elevation) =>
            horizontal * MathF.Tan(elevation * (MathF.PI / 180f));

        // A 5 degree correction at 230 m/s used to request 64 degrees of bank. Ease
        // into the target while leaving the aircraft's full turn budget for larger turns.
        internal static float BankForError(float bank, float error)
        {
            float bound = 5f * MathF.Abs(error);
            return Math.Clamp(bank, -bound, bound);
        }
    }

    // Adapted from NOAutopilot's GCAS pull-up arc and roll recovery time.
    // See THIRD-PARTY-NOTICES.txt. Keep the requested altitude separate from the
    // temporary clearance target so a second ridge cannot erase the original target.
    internal struct TerrainRecovery
    {
        internal bool Active { get; private set; }
        internal float Target { get; private set; }
        private float clearTime;

        internal static float ReactionTime(float bank, float rollRate, float dt) =>
            1f + 2f * dt + MathF.Abs(bank) / Math.Clamp(rollRate, 1f, 30f);

        internal static float PullRadius(float speed, float gBudget) =>
            speed * speed / (9.81f * MathF.Max(0.2f, gBudget - 1f));

        internal static float DescentLoss(float descent, float horizontal, float reaction, float radius)
        {
            if (descent <= 0f) return 0f;
            float angle = MathF.Atan2(descent, horizontal);
            return descent * reaction + radius * (1f - MathF.Cos(angle));
        }

        internal static float ImpactRange(float speed, float reaction, float radius, float incidenceRadians) =>
            MathF.Min(speed * 8f, speed * reaction + radius * incidenceRadians + 20f);

        // Do not project a descent through the altitude where it will level off.
        // Keep enough of the sweep for an unavoidable overshoot.
        internal static float SweepSeconds(float vertical, float aboveTarget, float loss) =>
            vertical < 0f ? MathF.Min(8f, MathF.Max(loss, aboveTarget) / -vertical) : 8f;

        internal void Update(float selected, float altitude, float floor, bool pullUp,
            bool climbing, bool returnAfter, float dt)
        {
            // Once at the new height the pilot can make further adjustments even on
            // a long plateau. Only the return option waits for the old height to clear.
            float planned = Active ? Target : selected;
            if (pullUp || floor > MathF.Min(planned, altitude) + 0.5f)
            {
                Target = MathF.Max(Active ? Target : selected, MathF.Max(altitude, floor));
                Active = true;
                clearTime = 0f;
                return;
            }
            if (!Active) { Target = selected; return; }

            // Wait through short gaps at the crest and between nearby ridges.
            if (!returnAfter) Target = MathF.Max(Target, altitude);
            clearTime = climbing || (returnAfter && floor > selected) ? 0f : clearTime + dt;
            if (clearTime < 1f) return;
            Active = false;
            if (returnAfter) Target = selected;
        }
    }
}
