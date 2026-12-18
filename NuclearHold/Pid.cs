// Derived from NO Autopilot's Core/PID/PIDController.cs (MIT, see THIRD-PARTY-NOTICES.txt),
// itself derived from MechJeb's PIDLoop2. Reduced to what the hold uses: standard-form 2DOF PID
// with a filtered derivative, feed-forward, back-calculation anti-windup and input/output smoothing.
using UnityEngine;

namespace NuclearHold
{
    // Gains in NO Autopilot's standard form: Kp, integral time Ti (0 = no integral, positional form),
    // derivative time Td, derivative filter divisor N, setpoint weights B (proportional) and C (derivative),
    // smoothing factors (1 = none).
    internal readonly struct PidGains
    {
        internal readonly float Kp, Ti, Td, N, B, C, SmoothIn, SmoothOut;

        internal PidGains(float kp, float ti, float td, float n = 50f, float b = 1f, float c = 0f, float smoothIn = 1f, float smoothOut = 1f)
        {
            Kp = kp; Ti = ti; Td = td; N = n; B = b; C = c; SmoothIn = smoothIn; SmoothOut = smoothOut;
        }

        internal PidGains WithKp(float kp) => new PidGains(kp, Ti, Td, N, B, C, SmoothIn, SmoothOut);
        internal PidGains WithC(float c) => new PidGains(Kp, Ti, Td, N, B, c, SmoothIn, SmoothOut);
        internal PidGains WithSmoothing(float smoothIn, float smoothOut) => new PidGains(Kp, Ti, Td, N, B, C, smoothIn, smoothOut);

        // NO Autopilot's dynamic-pressure schedule: Kp and Ti times (refQ / q)^exponent, clamped.
        internal PidGains Scheduled(float q, float refQ, float kpExp, float tiExp, float min, float max)
        {
            if (q < 1f) return this;
            float ratio = refQ / q;
            float kp = kpExp == 0f ? 1f : Mathf.Clamp(Mathf.Pow(ratio, kpExp), min, max);
            float ti = tiExp == 0f ? 1f : Mathf.Clamp(Mathf.Pow(ratio, tiExp), min, max);
            return new PidGains(Kp * kp, Ti * ti, Td, N, B, C, SmoothIn, SmoothOut);
        }
    }

    internal sealed class Pid
    {
        private float r1, y1, uff1, xu, dTerm, dTerm1, ei1, ed1, yIn, uOut;
        private bool initialized;

        // Bumpless start: the first Update returns u0 when the inputs have not changed. dydt0 is the
        // measurement's current rate, so a derivative term starts at its settled value.
        internal void Init(in PidGains g, float r, float y, float u0, float uff0 = 0f, float dydt0 = 0f)
        {
            r1 = r; y1 = y; uff1 = uff0;
            xu = u0; uOut = u0; yIn = y;
            dTerm = -g.Kp * g.Td * dydt0; dTerm1 = dTerm;
            ei1 = r - y; ed1 = g.C * r - y;
            initialized = true;
        }

        internal void Reset() => initialized = false;

        internal float Update(in PidGains g, float r, float y, float uff, float dt, float min, float max)
        {
            if (!initialized) Init(g, r, y, 0f, uff);

            y = yIn + g.SmoothIn * (y - yIn);
            yIn = y;

            float ei = r - y;
            float ed = g.C * r - y;
            float den = 2f * g.Td + g.N * dt;
            dTerm = den == 0f ? 0f : (2f * g.Td - g.N * dt) / den * dTerm + 2f * g.N * g.Kp * g.Td / den * (ed - ed1);
            if (float.IsNaN(dTerm) || float.IsInfinity(dTerm)) dTerm = 0f;

            float u;
            if (g.Ti == 0f)
            {
                // Positional form.
                u = g.Kp * (g.B * r - y) + dTerm + uff;
                xu = u;
            }
            else
            {
                // Incremental form.
                float duP = g.Kp * ((g.B * r - y) - (g.B * r1 - y1));
                float duI = 0.5f * g.Kp / g.Ti * dt * (ei + ei1);
                u = xu + duP + duI + (uff - uff1) + (dTerm - dTerm1);
                float us = Mathf.Clamp(u, min, max);
                float tracking = g.Td > 0f ? Mathf.Sqrt(g.Ti * g.Td) : g.Ti;
                xu = u + Mathf.Min(1f, dt / tracking) * (us - u);
            }

            u = Mathf.Clamp(u, min, max);
            uOut += g.SmoothOut * (u - uOut);

            r1 = r; y1 = y; uff1 = uff; ei1 = ei; ed1 = ed; dTerm1 = dTerm;
            return uOut;
        }
    }
}
