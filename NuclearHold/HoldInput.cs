using System;

namespace NuclearHold
{
    // One active gesture, even if Toggle Hold has several bindings. A press on a
    // different control starts a fresh single rather than completing a double.
    internal struct HoldTap
    {
        private (int row, int device) source;
        private bool pressed, waiting;
        private double deadline;
        internal bool Vector { get; private set; }
        internal bool Pending => pressed || waiting;

        internal void Press((int row, int device) control, double now)
        {
            Vector = waiting && control == source && now <= deadline;
            source = control;
            pressed = true;
            waiting = false;
        }

        // A single waits from the release. A second press inside that interval
        // reserves vector mode even if its release comes after the deadline.
        internal bool Ready(bool held, double now, double window)
        {
            if (pressed)
            {
                if (held && window > 0) return false;
                pressed = false;
                if (Vector || window <= 0) return true;
                waiting = true;
                deadline = now + window;
            }
            if (!waiting || now <= deadline) return false;
            waiting = false;
            return true;
        }
    }

    internal static class HoldInput
    {
        // A held control: first repeat after RepeatDelay, then every RepeatInterval; for the altitude,
        // fast steps after FastAfter more.
        internal const float RepeatDelay = 0.4f, RepeatInterval = 0.12f, FastAfter = 1f;

        // One stick axis while the hold is on. A step fires after the stick has stayed in the
        // small-push zone for DwellTime, or when it returns to centre before that (a flick); staying
        // repeats like a held binding. Leaving the zone needs the stick below the re-arm level.
        internal struct StickAxis
        {
            // A stick that still moves outward faster than this (travel per second) is on its way to a
            // large push: the dwell starts again, so passing through the zone never steps a target.
            private const float DwellTime = 0.08f, Rearm = 0.7f, OutwardSpeed = 0.5f;
            private bool blocked, inZone, fired;
            private int direction;
            private float entered, next, last, firedAt;

            // Counts only after the stick has been at the centre once.
            internal static StickAxis Blocked() => new StickAxis { blocked = true };

            internal int Step(float value, float now, float dt, float zoneStart)
            {
                float a = Math.Abs(value);
                bool outward = dt > 0f && (a - last) / dt > OutwardSpeed;
                last = a;
                if (blocked)
                {
                    if (a < zoneStart * Rearm) blocked = false;
                    return 0;
                }
                // A fast reversal can skip the centre sample. Discard the old repeat
                // and require a fresh push in the opposite direction.
                if (inZone && direction * value <= -zoneStart * Rearm) inZone = false;
                if (a >= zoneStart || (inZone && a >= zoneStart * Rearm))
                {
                    if (!inZone)
                    {
                        inZone = true;
                        fired = false;
                        entered = now;
                        direction = value > 0f ? 1 : -1;
                        return 0;
                    }
                    if (!fired)
                    {
                        if (outward) entered = now;
                        if (now - entered < DwellTime) return 0;
                        fired = true;
                        firedAt = now;
                        next = now + RepeatDelay;
                        return direction;
                    }
                    if (now < next) return 0;
                    next = now + RepeatInterval;
                    // 2 marks a fast step: the stick has been held long enough.
                    return now - firedAt >= RepeatDelay + FastAfter ? direction * 2 : direction;
                }
                bool flick = inZone && !fired;
                inZone = false;
                return flick ? direction : 0;
            }
        }
    }
}
