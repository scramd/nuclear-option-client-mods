using System;

namespace NuclearHold
{
    // Runway coordinates: distance is positive before the threshold, cross is positive to the right.
    internal sealed class Approach
    {
        internal enum Leg { Return, Outbound, Final, Flyover }
        internal Leg Phase { get; private set; }
        internal bool Reverse { get; private set; }
        internal bool Takeover { get; private set; }
        internal float CourseOffset, Height, Sink;
        private float side, cruise, extension;
        private const float Slope = .052408f; // tan(3 degrees)

        internal Approach(float height, bool reverse)
        {
            cruise = MathF.Max(315, height);
            Reverse = reverse;
        }

        internal void Guide(float distance, float cross, float forward, float speed, float height,
            float length, bool reversible, float descentLimit)
        {
            Sink = 0;
            // Leave room for a turn at about 2 g and for a straight segment before final.
            float radius = MathF.Max(600, speed * speed / 17);
            float extra = MathF.Max(0, height - 315) * speed / MathF.Max(1, descentLimit * .8f);
            float join = 6000 + 2 * radius;
            if (Phase == Leg.Flyover && distance < -length)
            {
                if (reversible)
                {
                    Reverse = !Reverse;
                    distance = -distance - length;
                    cross = -cross;
                }
                cruise = 315;
                Phase = Leg.Return;
                Takeover = false;
            }
            if (Phase == Leg.Return)
            {
                float room = distance - 6000;
                bool inbound = forward > .95f * speed && MathF.Abs(cross) < 150;
                bool established = inbound && distance >= 3000 && height <= distance * Slope + 40;
                if (established || (room >= extra && (inbound || room > 2 * radius + MathF.Abs(cross))))
                    Phase = Leg.Final;
                else if (distance < join + extra && (distance < 6000 || room < extra || MathF.Abs(cross) < join))
                {
                    side = cross < 0 ? -1 : 1;
                    extension = join + MathF.Max(extra, radius);
                    Phase = Leg.Outbound;
                }
                else
                {
                    CourseOffset = Bearing(-cross, distance - join);
                    Height = MathF.Min(cruise, 315 + MathF.Max(0, MathF.Sqrt(cross * cross +
                        (distance - join) * (distance - join)) - extra) * .1f);
                    return;
                }
            }
            if (Phase == Leg.Outbound)
            {
                if (distance < extension)
                {
                    CourseOffset = Bearing(side * 2 * radius - cross, distance - extension - radius);
                    Height = MathF.Min(cruise, 315 + (extension - distance) *
                        MathF.Min(.1f, .8f * descentLimit / MathF.Max(speed, 1)));
                    return;
                }
                cruise = 315;
                Phase = Leg.Final;
            }

            // Steer back onto the line, including in crosswind. A missed intercept gets another circuit.
            float lead = MathF.Max(300, speed * 4);
            CourseOffset = Bearing(-cross, lead);
            if (Phase == Leg.Final)
            {
                float glide = MathF.Max(10, distance * Slope);
                if (distance < 6000 && (MathF.Abs(cross) > MathF.Max(35, distance * .06f)
                    || forward < .94f * speed || height > glide + 100))
                {
                    Phase = Leg.Outbound;
                    Takeover = false;
                    side = cross < 0 ? -1 : 1;
                    extension = join + MathF.Max(radius, extra);
                    cruise = 315;
                    Height = 315;
                    CourseOffset = 0;
                    return;
                }
                // Follow the moving altitude target. Ease out of the descent before the threshold.
                Height = distance > 6000 ? MathF.Min(cruise, 315 + (distance - 6000) *
                    MathF.Min(.1f, .8f * descentLimit / MathF.Max(speed, 1))) : glide;
                if (distance <= 3000) Takeover = true;
                if (distance <= 6000)
                    Sink = Slope * forward * Math.Clamp((glide - 10) / MathF.Max(5, speed * .09f), 0, 1);
                if (glide > 10) return;
                Phase = Leg.Flyover;
            }
            Height = 10;
        }

        private static float Bearing(float right, float forward) =>
            MathF.Atan2(right, forward) * (180 / MathF.PI);
    }
}
