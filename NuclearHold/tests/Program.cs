using System;
using NuclearHold;

TapChecks.Run();
ApproachChecks.Run();
Check(FlightGuidance.CrestRate(20, 20) == 5 && FlightGuidance.CrestRate(20, 50) == 20
    && FlightGuidance.CrestRate(-12, -30) == -12, "ease climb for a crest, preserve continuous slopes");
Console.WriteLine("Tap and stick checks passed.");

static void Check(bool success, string name)
{
    if (!success) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

static bool Near(float actual, float expected) => MathF.Abs(actual - expected) < 0.001f;
Check(FlightGuidance.Angles(100, 0, 0, out float track, out float angle)
    && Near(track, 90) && Near(angle, 0), "eastbound level flight");
Check(FlightGuidance.Angles(-10, -5, 10, out track, out angle)
    && Near(track, 315) && Near(FlightGuidance.VerticalSpeed(MathF.Sqrt(200), angle), -5), "descending northwest");
Check(!FlightGuidance.Angles(0, 50, 0, out _, out _)
    && !FlightGuidance.Angles(0, 0, 9, out _, out _), "undefined track and hidden marker");
Check(Near(FlightGuidance.VerticalSpeed(100, 8) * 2, FlightGuidance.VerticalSpeed(200, 8)), "constant angle with changing speed");
Check(Near(FlightGuidance.BankForError(-64, -5), -25) && Near(FlightGuidance.BankForError(81, 90), 81)
    && Near(FlightGuidance.BankForError(12, 5), 12), "soften small turns without increasing an aircraft's demand");

Check(Near(FlightGuidance.PitchScale("UCAV1"), .25f) && Near(FlightGuidance.PitchScale("fighter1"), 1f),
    "only Hammerhead has reduced pitch feedback");
Check(Near(FlightGuidance.BoxDepth(6, 1.5f, 9, 1, 0, 1, 0), 1.75f)
    && Near(FlightGuidance.BoxDepth(6, 1.5f, 9, 1, -1, 0, 0), 4f)
    && Near(FlightGuidance.BoxDepth(6, 1.5f, 9, 1, 0, 0, 1), 5.5f), "box follows wing and nose rotation");
Check(Near(FlightGuidance.ContourRate(0, 0, .5f, 20), 0)
    && Near(FlightGuidance.ContourRate(0, 8, .5f, 20), 8)
    && Near(FlightGuidance.ContourRate(0, -8, .5f, 20), -8), "follow level, rising and falling terrain");
Check(FlightGuidance.ContourRate(-100, 0, .5f, 5) > FlightGuidance.ContourRate(-100, 0, .5f, 20),
    "less lift slows the descent earlier");
Check(FlightGuidance.RidgeRate(40, 2, 20, 1) > 0 && FlightGuidance.RidgeRate(40, 8, 20, 1) < 0,
    "a nearby ridge needs a climb while a distant one leaves room to descend");
// Exercise capture in the same first-order climb model used to choose the
// height gain. A high climb rate at engagement must not turn into a ground strike.
float height = 60f, climb = 16f;
for (int i = 0; i < 1000; i++)
{
    float rate = FlightGuidance.ContourRate(20f - height, 0f, .25f, 20f);
    climb += (rate - climb) * .02f;
    height += climb * .02f;
    if (height < 19.9f) throw new Exception("height capture overshoot");
}
Check(MathF.Abs(height - 20f) < .1f, "capture radar height after a climbing departure");
float reaction = TerrainRecovery.ReactionTime(0, 90, 0.02f);
float radius = TerrainRecovery.PullRadius(200, 5);
float loss = TerrainRecovery.DescentLoss(50, 194, reaction, radius);
Check(loss > 50 * reaction && Near(TerrainRecovery.DescentLoss(0, 200, reaction, radius), 0), "include pull-up arc when descending");
Check(TerrainRecovery.ReactionTime(-60, 90, 0.02f) > reaction + 1.9f
    && TerrainRecovery.PullRadius(200, 2) > radius, "bank and limited lift require earlier recovery");
Check(TerrainRecovery.ImpactRange(200, reaction, radius, 1) >
    TerrainRecovery.ImpactRange(200, reaction, radius, 0.2f), "steeper impact angle requires more room");
Check(TerrainRecovery.ImpactRange(400, reaction, TerrainRecovery.PullRadius(400, 1.5f), 1.57f) == 3200,
    "limit the collision forecast to eight seconds even with little lift");
Check(Near(TerrainRecovery.SweepSeconds(-10, 30, 12), 3), "do not project a safe descent through level-off");
Check(Near(TerrainRecovery.SweepSeconds(-10, 5, 12), 1.2f), "sweep through unavoidable descent overshoot");
Check(Near(TerrainRecovery.SweepSeconds(10, -5, 0), 8), "sweep the actual rising flight path");

TerrainRecovery recovery = default;
float selected = 100;
void Fly(float altitude, float floor, int frames = 1, bool restore = false, bool pull = false, bool climbing = false)
{
    for (int i = 0; i < frames; ++i)
    {
        recovery.Update(selected, altitude, floor, pull, climbing, restore, 0.02f);
        if (!recovery.Active) selected = recovery.Target;
    }
}
Fly(100, 30);
Check(!recovery.Active && recovery.Target == 100, "unobstructed flight keeps target");
Fly(100, 270);
Check(recovery.Active && recovery.Target == 270, "rise to clear distant ridge");
Fly(276, 270, 70, climbing: true);
Check(recovery.Active && recovery.Target == 276, "do not push back down during overshoot");
Fly(276, 270, 60);
Check(!recovery.Active && recovery.Target == 276, "keep reached altitude over plateau");
recovery = default;
selected = 100;
Fly(100, 220, restore: true);
Fly(220, 200, 90, true);
Check(recovery.Active && recovery.Target == 220, "no early return while above a plateau");
Fly(220, 50, 30, true);
Fly(220, 350, 1, true);
Check(recovery.Active && recovery.Target == 350, "intervening gap does not erase original altitude");
Fly(350, 30, 60, true);
Check(!recovery.Active && recovery.Target == 100, "restore after both ridges");
Fly(120, 30, pull: true);
Check(recovery.Active && recovery.Target == 120, "imminent impact overrides descent over water");
recovery = default;
Fly(90, 30);
Check(!recovery.Active && recovery.Target == 100, "no retained recovery on next engagement");
