using System;
using NuclearHold;

internal static class ApproachChecks
{
    internal static void Run()
    {
        CheckStatus();
        foreach (float speed in new[] { 90f, 160f, 240f })
        {
            Fly(speed, 5000, 0, 0, 262, true);
            Fly(speed, 30000, 0, 0, 1200, true);
            Fly(speed, -4000, 12000, 2, 600, false);
            Fly(speed, 25000, -8000, -1, 5000, false);
            Fly(speed, 3500, -1500, 1, 1500, true);
        }
        Console.WriteLine("Repeated RTB circuits passed.");
    }

    private static void CheckStatus()
    {
        const string message = "RTB Home 09 - FLYING OUTBOUND TO ALIGN FOR FINAL";
        var path = new Approach(315, false);
        var status = new RtbStatus("Home");
        void Guide(float distance, float cross, float forward, float height)
        {
            path.Guide(distance, cross, forward, 150, height, 2000, true, 50);
            status.Update(path.Phase, 9, (int)MathF.Round(distance / 100));
        }

        // The engagement frame precedes the first physics step.
        if (status.Label != "RTB Home" || status.Tab != "RTB" || status.TakeAlignmentMessage() != null)
            throw new Exception("alignment before guidance");
        Guide(2000, 0, 150, 315);
        Guide(2005, 0, -150, 315);
        if (path.Phase != Approach.Leg.Outbound || status.Label != "RTB ALIGN Home 09" || status.Tab != "ALIGN"
            || status.TakeAlignmentMessage() != message || status.TakeAlignmentMessage() != null)
            throw new Exception("initial outbound must report once across physics and display frames");
        string outboundLabel = status.Label;
        Guide(9960, 0, -150, 315);
        if (status.TakeAlignmentMessage() != null || !ReferenceEquals(outboundLabel, status.Label))
            throw new Exception("range change repeated the outbound cue or reallocated label");
        Guide(10000, 0, -150, 315);
        if (path.Phase != Approach.Leg.Final || status.Label != $"RTB Home 09 {10f:0.0} km"
            || status.Tab != "RTB" || status.TakeAlignmentMessage() != null)
            throw new Exception("final must restore the destination at the same rounded range");
        string destination = status.Label;
        Guide(10000, 0, 150, 315);
        if (!ReferenceEquals(destination, status.Label)) throw new Exception("unchanged RTB label reallocated");

        Guide(4500, 600, 150, 260);
        if (path.Phase != Approach.Leg.Outbound || path.Takeover || status.Tab != "ALIGN"
            || status.Label != "RTB ALIGN Home 09" || status.TakeAlignmentMessage() != message
            || status.TakeAlignmentMessage() != null)
            throw new Exception("missed intercept must extend the approach and report once again");

        // Cycling to another runway while outbound creates a fresh status and identifies the new runway.
        var nextPath = new Approach(315, false);
        var nextStatus = new RtbStatus("Home");
        nextPath.Guide(2000, 0, 150, 150, 315, 2000, true, 50);
        nextStatus.Update(nextPath.Phase, 27, 20);
        if (nextPath.Phase != Approach.Leg.Outbound || nextStatus.Label != "RTB ALIGN Home 27"
            || nextStatus.Tab != "ALIGN"
            || nextStatus.TakeAlignmentMessage() != "RTB Home 27 - FLYING OUTBOUND TO ALIGN FOR FINAL")
            throw new Exception("cycling runways while outbound must display and report the new runway");

        path = new Approach(315, false);
        status = new RtbStatus("Home");
        Guide(7000, 0, 150, 315);
        if (path.Phase != Approach.Leg.Final || status.Tab != "RTB" || status.TakeAlignmentMessage() != null)
            throw new Exception("direct final must not report alignment");
        Console.WriteLine("RTB alignment labels and one-shot messages passed.");
    }

    // Simple rate-limited kinematics. Exercise the planner independently of Unity's flight model.
    private static void Fly(float speed, float d, float x, float angle, float height, bool reversible)
    {
        const float dt = .1f, length = 2000;
        var path = new Approach(height, false);
        int cues = 0, passes = 0;
        float climb = 0;
        for (int step = 0; step < 18000; ++step)
        {
            bool before = path.Reverse, cue = path.Takeover;
            path.Guide(d, x, speed * MathF.Cos(angle), speed, height, length, reversible, 50);
            if (!cue && path.Takeover)
            {
                if (d > 3000 || d < 2950) throw new Exception("late takeover cue");
                cues++;
            }
            if (path.Reverse != before)
            {
                if (!reversible || d > -length) throw new Exception("invalid reversal");
                d = -d - length;
                x = -x;
                angle += MathF.PI;
            }
            float error = MathF.IEEERemainder(path.CourseOffset * MathF.PI / 180 - angle, 2 * MathF.PI);
            angle += dt * Math.Clamp(error * .7f, -17 / speed, 17 / speed);
            float next = d - dt * speed * MathF.Cos(angle);
            x += dt * speed * MathF.Sin(angle);
            climb += dt * (Math.Clamp((path.Height - height) * .5f - path.Sink, -50, 50) - climb);
            height += climb * dt;
            if (path.Phase == Approach.Leg.Flyover && d >= 0 && next < 0)
            {
                if (MathF.Abs(x) > 10 || MathF.Abs(height - 10) > 5 || ++passes != cues ||
                    path.Reverse != (reversible && passes % 2 == 0))
                    throw new Exception($"pass {speed} m/s, cross {x}, height {height}, cues {cues}");
                if (passes == 3) return;
            }
            d = next;
        }
        throw new Exception($"no repeat at {speed}, d={d} x={x} phase={path.Phase} cues={cues}");
    }
}
