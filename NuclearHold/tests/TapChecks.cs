using System;

namespace NuclearHold
{
    internal static class TapChecks
    {
        internal static void Run()
        {
            static void Check(bool ok, string description)
            {
                if (!ok) throw new Exception("Hold input: " + description);
            }

            const double window = 0.30;
            var ps = (1, 0);
            HoldTap tap = default;
            tap.Press(ps, 0);
            Check(!tap.Ready(true, 0.40, window), "no single before release");
            Check(!tap.Ready(false, 0.50, window), "wait from release");
            Check(!tap.Ready(false, 0.79, window), "no early single");
            Check(tap.Ready(false, 0.81, window) && !tap.Vector, "single selects altitude");
            Check(!tap.Pending && !tap.Ready(false, 1, window), "one single only");

            tap.Press(ps, 1);
            Check(!tap.Ready(false, 1.1, window), "no altitude during double");
            tap.Press(ps, 1.39);
            Check(!tap.Ready(true, 1.51, window), "second down reserves vector");
            Check(tap.Ready(false, 1.52, window) && tap.Vector, "double selects vector on release");
            Check(!tap.Pending && !tap.Ready(false, 2, window), "no trailing single");

            foreach (var other in new[] { (1, 1), (2, 0) })
            {
                tap.Press(ps, 2);
                tap.Ready(false, 2.1, window);
                tap.Press(other, 2.2);
                Check(!tap.Vector && !tap.Ready(false, 2.3, window), "a different device or key starts fresh");
                Check(tap.Ready(false, 2.7, window) && !tap.Vector, "only the fresh single fires");
            }

            tap.Press(ps, 3);
            tap.Ready(false, 3.1, window);
            Check(tap.Ready(true, 3.41, window) && !tap.Vector, "honour the expired single on a new press");
            tap.Press(ps, 3.41);
            Check(!tap.Vector, "late second press cannot become vector");
            tap.Ready(false, 3.45, window);
            tap = default; // cancellation, including a manual override
            Check(!tap.Pending && !tap.Ready(false, 4, window), "no activation after cancellation");
            tap.Press(ps, 4);
            Check(tap.Ready(true, 4, 0) && !tap.Vector, "disabled double tap fires immediately");
            Check(!tap.Ready(false, 4.1, 0), "release does not retrigger");

            var stick = HoldInput.StickAxis.Blocked();
            int Step(float value, float t) => stick.Step(value, t, 1f / 60f, .12f);
            Check(Step(.2f, 0) == 0 && Step(.2f, .2f) == 0, "ignore held stick on engagement");
            Check(Step(0, .3f) == 0 && Step(.2f, .4f) == 0 && Step(-.02f, .45f) == 1, "flick with centre noise");
            Check(Step(.2f, .5f) == 0 && Step(.2f, .6f) == 1, "positive dwell");
            Check(Step(-.2f, 1.1f) == 0 && Step(-.2f, 1.2f) == -1, "reversal cancels positive repeat");
            Check(Step(-.2f, 1.65f) == -1 && Step(-.2f, 2.7f) == -2, "repeat and accelerate after reversal");
            Check(Step(.2f, 2.9f) == 0 && Step(0, 2.93f) == 1, "opposite flick with no centre sample");
        }
    }
}
