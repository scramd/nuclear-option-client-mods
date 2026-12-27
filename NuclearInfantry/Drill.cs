using System;

namespace NuclearInfantry
{
    // Each bay keeps its last pair at the exit while the others board.
    internal static class Drill
    {
        internal const float Rise = .76f;
        internal const float Settle = 1.08f;
        internal const float PushOff = .36f, Turn = .9f;
        internal const float DoorTime = .92f;
        internal const float RampOpen = 1.96f, RampClose = 3.04f;
        internal const float ReturnOffset = .15f;

        internal static int Side(int index) => index % 2 == 0 ? -1 : 1;
        internal static int Pair(int index) => index / 2;

        // A short horseshoe behind the engines, centred on the ramp instead
        // of the aircraft. Keep the two sentries either side of the return lane.
        internal static (float x, float z, float facing) Post(int index, int pairs, bool rear, bool both)
        {
            int side = Side(index), pair = Pair(index);
            bool guard = pair == pairs - 1;
            float stagger = side * (pair % 2 == 0 ? 1f : -1f);
            if (rear)
            {
                float t = guard ? 1f : (float)pair / (pairs - 1);
                float width = 5.81f - 4.38f * t + stagger * .075f;
                float depth = 7.94f + 3.04f * t * (2f - t) - stagger * .11f;
                return (side * width, -depth, side * (85f + 81f * t) + 1.5f);
            }

            // Side doors also get close guards, with the other pairs watching
            // forward. Leave the ramp team's flank clear when both bays are full.
            if (guard) return (side * 3.65f, .51f + stagger * .125f, side * 88f);
            float fraction = (float)pair / Math.Max(1, pairs - 2);
            float angle = pair % 2 == 0 ? 28f + 26f * fraction : (both ? 108f : 118f) + 10f * fraction;
            float heading = angle * MathF.PI / 180f;
            float radius = 6.65f + stagger * .27f;
            return (side * radius * MathF.Sin(heading), radius * MathF.Cos(heading), side * angle + 2f);
        }

        internal static float Leave(int index, bool rear)
            => (rear ? .56f : .48f) + Pair(index) * .66f + ((index + Pair(index)) % 2 == 0 ? 0f : .19f);

        internal static float AtPost(int index, bool rear, float travel) => Leave(index, rear) + Rise + travel + Settle;

        internal static float ReturnTime(float[]? calls, int index) => calls == null ? float.PositiveInfinity :
            calls[Pair(index)] + (index % 2 == 0 ? ReturnOffset : 0f);

        internal static float Aboard(float recall, float travel) => recall + PushOff + travel + Rise;

        // Space pairs at the entrance, even if one of the routes around an obstacle is short.
        // On very fast captures let the section finish deploying before calling it back.
        internal static float[] Recall(float captured, float[] travel, bool rear)
        {
            float ready = captured;
            for (int i = 0; i < travel.Length; i++)
                ready = Math.Max(ready, AtPost(i, rear, travel[i]) + .85f);

            var start = new float[travel.Length / 2];
            float previousTrip = 0f;
            for (int pair = 0; pair < start.Length; pair++)
            {
                float first = Math.Min(travel[2 * pair], travel[2 * pair + 1]);
                float last = Math.Max(travel[2 * pair], travel[2 * pair + 1]);
                float time = ready;
                if (pair > 0)
                {
                    float previous = start[pair - 1];
                    float covered = previous + Math.Max(.88f, .34f * previousTrip);
                    time = Math.Max(covered, previous + previousTrip + .75f - first);
                    if (pair == start.Length - 1) time = Math.Max(time, Aboard(previous, previousTrip) + .14f);
                }
                start[pair] = time;
                previousTrip = last + ReturnOffset;
            }
            return start;
        }

        internal static float Smooth(float value)
        {
            float t = Math.Min(1f, Math.Max(0f, value));
            return t * t * (3f - 2f * t);
        }
    }

    internal readonly struct Movement
    {
        internal readonly float Along, Seated, Kneeling, Run, Recover, Lower;
        internal readonly bool Inbound;

        // Along is time on the same path in both directions. Transfer weight before setting out.
        internal Movement(float age, float leave, float recall, float travel)
        {
            Inbound = age >= recall;
            float t = Inbound ? age - recall : age - leave;
            // Once the kneeling leg takes the weight, the forward foot can
            // step home. The hips are still rising and turning on that step.
            float onPath = t - (Inbound ? Drill.PushOff : Drill.Rise);
            Seated = Inbound ? Drill.Smooth((onPath - travel) / Drill.Rise) : 1f - Drill.Smooth(t / Drill.Rise);
            Recover = Inbound ? Math.Min(t / Drill.Turn, 1f) : 1f;
            Lower = Inbound ? 1f : Math.Clamp((onPath - travel) / Drill.Settle, 0f, 1f);
            Kneeling = Inbound ? 1f - Drill.Smooth((Recover - .055f) / .70f)
                : Drill.Smooth((onPath - travel + .128f) / .96f);
            Run = Drill.Smooth(onPath / Stride.Start) * Drill.Smooth((travel - onPath) / Stride.Brake);
            float elapsed = Math.Min(travel, Math.Max(0f, onPath));
            Along = Inbound ? travel - elapsed : elapsed;
        }
    }
}
