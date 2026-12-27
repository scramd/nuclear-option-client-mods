using System;
using System.Linq;
using NuclearInfantry;

static void Require(bool ok, string why)
{
    if (!ok) throw new InvalidOperationException(why);
}

static bool Near(float a, float b) => MathF.Abs(a - b) < .001f;

static void Exercise(float[] routes, float flip, bool rear, bool both)
{
    var calls = Drill.Recall(flip, routes, rear);
    Require(calls.Length == routes.Length / 2, "Schedule exactly the pairs present");
    float lastAboard = 0f;
    for (int pair = 0; pair < calls.Length; pair++)
    {
        float call = calls[pair];
        Require(call >= flip, "Stay deployed through the capture");
        if (pair > 0) Require(call > calls[pair - 1], "Previous pair moves under cover");
        if (pair == calls.Length - 1) Require(call >= lastAboard, "The exit guards must cover the last boarder");
        for (int i = pair * 2; i < pair * 2 + 2; i++)
        {
            float leave = Drill.Leave(i, rear), travel = routes[i];
            float recall = Drill.ReturnTime(calls, i);
            float aboard = Drill.Aboard(recall, travel);
            lastAboard = Math.Max(lastAboard, aboard);
            Movement At(float age) => new Movement(age, leave, recall, travel);
            var (x, z, facing) = Drill.Post(i, calls.Length, rear, both);
            Require(Math.Sign(x) == Drill.Side(i) && Math.Sign(facing) == Drill.Side(i), "Watch the assigned side");
            if (rear)
            {
                Require(z < -7.6f && z > -11.2f && Math.Abs(x) < 6f, "Stay behind the engines");
                Require(Math.Abs(x) > 1.34f, "Keep the boarding lane clear");
                if (pair > 0)
                {
                    var outer = Drill.Post(i - 2, calls.Length, rear, both);
                    Require(Math.Abs(x) < Math.Abs(outer.x) && z < outer.z + .16f, "Follow the tail arc inwards");
                    Require(Math.Abs(facing) > Math.Abs(outer.facing), "Cover the next sector");
                }
                if (pair == calls.Length - 1)
                    Require(Math.Abs(x) < 2f && Math.Abs(facing) > 150f, "Guard the ramp");
            }
            else if (pair == calls.Length - 1) Require(Math.Abs(x) < 4f, "Guard the side doors");

            Require(At(0).Seated == 1f && At(leave).Seated == 1f, "Stay in the assigned seat until called");
            float halfOut = leave + Drill.Rise + travel * .5f;
            float halfBack = recall + Drill.PushOff + travel * .5f;
            Require(Near(At(halfOut).Along, travel * .5f) && At(halfOut).Run > 0f, "Run out");
            Require(At(calls[0] - .8f).Kneeling == 1f, "Even on a quick flip, let everyone reach cover");
            Require(At(recall).Kneeling == 1f && Near(At(recall).Along, travel), "No teleport on recall");
            var firstStep = At(recall + Drill.PushOff + .13f);
            Require(firstStep.Kneeling > 0f && firstStep.Kneeling < 1f && firstStep.Recover < 1f &&
                firstStep.Along < travel && firstStep.Run > 0f, "Start moving home while rising and turning");
            Require(At(halfBack).Inbound && Near(At(halfBack).Along, At(halfOut).Along), "Retrace route");
            Require(Near(At(aboard).Seated, 1f) && Near(At(aboard).Along, 0f), "Return to the same seat");
            Require(At(aboard + 1f).Run == 0f && At(aboard + 1f).Kneeling == 0f, "Stop moving aboard");
        }
    }
}

var random = new Random(90);
int exercises = 0;
foreach (bool rear in new[] { false, true })
foreach (bool both in new[] { false, true })
foreach (float flip in new[] { .05f, 4f, 35f })
for (int pairs = 1; pairs <= 6; pairs++)
{
    // Vary the count and shorten routes asymmetrically as happens near obstacles.
    float[] travel = Enumerable.Range(0, pairs * 2).Select(_ => .9f + 6f * random.NextSingle()).ToArray();
    Exercise(travel, flip, rear, both);
    exercises++;
}
Console.WriteLine($"Passed {exercises} paired departure, cover and return scenarios.");

// Exercise a downhill ramp, the reverse trip, and both lead legs. Check the
// footprint sequence independently of the Unity rig and the pilot animation.
int trips = 0;
foreach (bool ramp in new[] { false, true })
foreach (float period in new[] { .50f, .64f, .7f, .76f, .95f })
foreach (float duration in new[] { 1.2f, 3.8f, 5.45f, 7.12f })
for (int index = 0; index < 8; index++)
{
    float cabin = .58f + .27f * index;
    float lip = cabin + 1.42f, pavement = lip + .154f;
    var stride = ramp ? new Stride(duration, cabin, period, index, lip, pavement)
                      : new Stride(duration, cabin, period, index);
    int end = stride.Steps;
    for (int k = 0; k <= end; k++)
    {
        float t = stride.Time(k);
        Require(Near(stride.Beat(t), k), "Match footprints to route time");
        if (ramp && pavement < Stride.RouteTime(duration - Stride.Brake, duration))
        {
            float where = Stride.RouteTime(t, duration);
            Require(where <= lip || where >= pavement, "Step across the gap at the ramp edge");
        }
    }
    Require(Near(stride.Time(end), duration), "Cadence adjustments must preserve the boarding time");
    foreach (bool back in new[] { false, true })
    {
        float a = -1f, b = 0f;
        int contacts = 0;
        float lastBeat = 0f;
        int oddPlant = -1, evenPlant = 0;
        for (int i = 0; i <= 2000; i++)
        {
            float time = duration * i / 2000f;
            float beat = back ? end - stride.Beat(duration - time) : stride.Beat(time);
            float Step(bool even, float previous)
            {
                var step = new Footstep(stride, beat, even, back);
                Require(step.From >= -1 && step.From <= end, "Use only planned footprints");
                float foot = step.From + 2f * Drill.Smooth(step.Swing);
                // The shortest swing is the half step out of a standing stance.
                Require(foot >= previous - .0001f && foot <= previous + 6f * (beat - lastBeat) + .0001f,
                    "No backward slide or step jump");
                if (beat >= step.From && beat - step.From < .46f)
                    Require(Near(foot, step.From), "Plant through weight transfer");
                ref int plant = ref (even ? ref evenPlant : ref oddPlant);
                if (step.From != plant)
                {
                    Require(step.From == plant + 2 && step.Swing == 0f, "Land on the next print");
                    plant = step.From;
                    contacts++;
                }
                return foot;
            }
            if (back && beat < 1f)
            {
                var swing = new Footstep(stride, beat, false, true);
                var support = new Footstep(stride, beat, true, true);
                Require(swing.From == 1 || support.Swing == 0f, "Keep support until the first returning step lands");
            }
            int nearest = (int)MathF.Round(beat);
            if (stride.Walk(nearest - 1, back) == 1f && stride.Walk(nearest + 1, back) == 1f)
            {
                var first = new Footstep(stride, beat, false, back);
                var second = new Footstep(stride, beat, true, back);
                Require(first.Swing == 0f || second.Swing == 0f, "Keep support in the aisle");
            }
            a = Step(false, a);
            b = Step(true, b);
            lastBeat = beat;
            if (i == 0) Require(a == -1f && b == 0f, "Push off from a standing pair of prints");
        }
        Require(Math.Min(a, b) == end - 1 && Math.Max(a, b) == end && contacts == end, "Complete each step once");
        trips++;
    }
}
Console.WriteLine($"Passed {trips} footprint sequences.");

// Measured distance from the ankle to the stock tread at five degree intervals.
float[] left = { .1171f, .1112f, .1194f, .1321f, .1459f, .1587f, .1728f, .1856f, .1970f, .2068f, .2151f, .2218f };
float[] right = { .1175f, .1120f, .1178f, .1282f, .1417f, .1542f, .1669f, .1793f, .1903f, .1999f, .2080f, .2145f };
for (int i = 0; i < left.Length; i++)
{
    float height = Footstep.Sole(-5f + i * 5f, out float roll);
    Require(height >= Math.Max(left[i], right[i]) - .004f && height <= Math.Min(left[i], right[i]) + .009f,
        "Support the boot from heel strike to toe off");
    Require(roll >= -.012f && roll <= .14f, "Roll over the length of the boot");
}
foreach (float duration in new[] { 1.15f, 4.2f, 8.92f })
{
    float end = duration - Stride.ExtraTime;
    Require(Near(Stride.RouteTime(0f, duration), 0f) && Near(Stride.RouteTime(duration, duration), end),
        "Reach both ends of the route");
    float last = 0f;
    for (int i = 1; i <= 1000; i++)
    {
        float now = Stride.RouteTime(duration * i / 1000f, duration);
        Require(now >= last - .00001f && now - last <= duration / 1000f + .00001f, "No sudden change in speed");
        last = now;
    }
    Require(Stride.RouteTime(.02f, duration) < .001f && end - Stride.RouteTime(duration - .02f, duration) < .001f,
        "Accelerate from rest and brake before kneeling");
}
Console.WriteLine("Passed stride, foot contact and acceleration checks.");
