using System;

namespace NuclearInfantry
{
    // One beat per footfall. Each trip fits a whole number of steps between the
    // aisle and the post. Slow the cadence in the cabin without changing a route.
    internal readonly struct Stride
    {
        internal const float Start = .46f, Brake = .55f;
        internal const float ExtraTime = (Start + Brake) * .5f;
        internal readonly int Steps;
        private readonly float cabin, rate, split, groundRate;
        private readonly int splitBeat;

        internal Stride(float duration, float cabin, float period, int index, float lip = 0f, float pavement = 0f)
        {
            this.cabin = Math.Min(duration, cabin);
            float length = duration - .14f * this.cabin;
            float cadence = 2f / period * (1f + .029f * MathF.Sin(index * 2.31f));
            Steps = Math.Max(3, (int)MathF.Round(length * cadence));
            split = length;
            splitBeat = Steps;
            rate = groundRate = Steps / length;

            // If a beat falls in the drop from the ramp to the ground,
            // spread the adjustment over the steps on either side. Keep
            // the same travel time and reverse the same rhythm on return.
            // Very short routes can end right at the foot of the ramp.
            // Those contacts belong to the braking stance at the post.
            if (lip <= 0f || pavement + Start * .5f + Brake >= duration) return;
            float offset = Start * .5f - .14f * this.cabin;
            float last = lip + offset - .056f;
            float first = pavement + offset + .023f;
            int k = (int)MathF.Round(.5f * (last + first) * rate);
            float at = k / rate;
            if (at <= last || at >= first) return;
            split = at - last < first - at ? last : first;
            splitBeat = k;
            rate = k / split;
            groundRate = (Steps - k) / (length - split);
        }

        internal float Beat(float time)
        {
            float u = time - .14f * Math.Min(time, cabin);
            return u < split ? u * rate : splitBeat + (u - split) * groundRate;
        }

        internal float Time(int beat)
        {
            float u = beat <= splitBeat ? beat / rate : split + (beat - splitBeat) / groundRate;
            return u + .14f * Math.Min(u / .86f, cabin);
        }

        // Inside the aisle there is always a supporting foot. Outside, give
        // the faster, longer stride a brief flight phase. Time each transition
        // from the footprint, so it remains fixed through changes of speed.
        internal float Walk(int step, bool back)
        {
            int fromSeat = back ? Steps - step : step;
            return Drill.Smooth(Beat(cabin) + .75f - fromSeat);
        }

        // Integral of smoothstep. Ease up to route speed, then brake into cover.
        private static float Ease(float time, float duration)
        {
            float t = Math.Max(0f, time) / duration;
            return duration * t * t * t * (1f - .5f * t);
        }

        internal static float RouteTime(float time, float duration)
        {
            if (time < Start) return Ease(time, Start);
            if (time > duration - Brake) return duration - ExtraTime - Ease(duration - time, Brake);
            return time - Start * .5f;
        }
    }

    // The leg stands on one fixed footprint while the other recovers. At the ends
    // double support lets the passenger transfer weight before turning or sitting.
    internal readonly struct Footstep
    {
        internal readonly int From;
        internal readonly float Swing, Push, Land;

        internal Footstep(Stride stride, float beat, bool even, bool back)
        {
            int k = (int)MathF.Floor(beat + .5f);
            if ((k % 2 == 0) != even) k--;
            // On recall the rear boot catches the weight until the first
            // returning foot lands. Walk straight through that contact.
            float Touchdown(int n) => back && n == 1 ? .045f : .286f + .17f * stride.Walk(n, back);
            if (k > 0 && beat < k - Touchdown(k)) k -= 2;
            From = k;
            float walk = stride.Walk(k, back);
            float leave = k < 0 ? .035f : k + .46f + .16f * walk;
            if (back && k == 0) leave = .98f;
            float arrive = k + 2 - Touchdown(k + 2);
            bool last = k + 2 > stride.Steps;
            Swing = last ? 0f : Math.Clamp((beat - leave) / (arrive - leave), 0f, 1f);
            Push = k < 0 || last ? 0f : Drill.Smooth((beat - k - .04f) / (.63f + .2f * walk));
            if (back && k == 0) Push = Drill.Smooth((beat - .54f) / .64f);
            Land = k <= 0 ? 0f : 1f - Drill.Smooth((beat - k + Touchdown(k)) / .24f);
        }

        // Envelope of the heel, tread, and raised toe on the stock boots.
        internal static float Sole(float pitch, out float roll)
        {
            float a = pitch * (MathF.PI / 180f);
            float c = MathF.Cos(a), s = MathF.Sin(a);
            float heel = Math.Max(.11f * c - .085f * s, .112f * c - .03f * s);
            float ball = Math.Max(.107f * c + .139f * s, .10f * c + .183f * s);
            float toe = .09f * c + .21f * s;
            roll = (pitch > 0f ? .141f : -.085f) * (1f - c) + .111f * s;
            return Math.Max(heel, Math.Max(ball, toe));
        }
    }
}
