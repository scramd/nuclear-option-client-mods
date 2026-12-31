using NuclearDualSense;

// Engine-independent checks of the production touchpad, trigger and rudder math.
// They do not exercise Rewired, the DualSense HID output or the game.
int failures = 0;
int checks = 0;

void Check(bool condition, string name)
{
    checks++;
    if (condition) return;
    failures++;
    Console.WriteLine($"FAIL: {name}");
}

void Near(float actual, float expected, string name, float tolerance = 1e-4f)
    => Check(Math.Abs(actual - expected) <= tolerance, $"{name}: expected {expected}, got {actual}");

// One-finger swipes add angles, not rates, to the native orbit view.
{
    var swipe = new OrbitGesture();
    float distance = 0f;
    float pan = 12f, tilt = 5f;
    void Move(int frame, int id, float x, float y, bool invert = false)
        => OrbitGesture.Apply(swipe.Update(frame, 1, id, x, y, 0, 0f, 0f), 0.5f, invert, 1f,
            ref pan, ref tilt, ref distance);
    Move(1, 7, 0.2f, 0.1f);
    Move(2, 7, 0.7f, 0.6f);
    Move(3, 7, 0.7f, 0.6f);
    Near(pan, 57f, "swipe right then hold");
    Near(tilt, 5f - 45f * TouchGesture.PadAspect, "swipe up looks up");
    Move(4, 7, 0.7f, 1f, true);
    Near(tilt, 5f - 9f * TouchGesture.PadAspect, "inverted pitch");
    Move(5, 8, 0f, 0f);
    Move(7, 8, 1f, 1f);
    Near(pan, 57f, "new finger or skipped frame starts without a jump");
    Near(tilt, 5f - 9f * TouchGesture.PadAspect, "pitch stays after lift");
}

// Use finger separation, not parallel motion, and re-anchor when a finger lifts.
{
    var orbit = new OrbitGesture();
    float pan = 12f, tilt = 5f, distance = 0f;
    void Touch(int frame, int count, float left, float right, float y, float sensitivity = 1f)
        => OrbitGesture.Apply(orbit.Update(frame, count, 1, left, y, 2, right, y), 1f, false, sensitivity,
            ref pan, ref tilt, ref distance);
    Touch(1, 1, 0f, 0f, 0f);
    Touch(2, 2, 0.1f, 0.9f, 0.2f);
    Touch(3, 2, 0.1f, 0.9f, 0.8f);
    Near(distance, 0f, "parallel motion does not zoom");
    Touch(4, 2, 0.3f, 0.7f, 0.8f);
    Near(distance, 1f, "pinch pulls back from closest orbit");
    Touch(5, 2, 0.1f, 0.9f, 0.8f);
    Near(distance, 0f, "spread restores distance");
    Touch(6, 2, 0.3f, 0.7f, 0.8f, 2f);
    Near(distance, 3f, "orbit zoom sensitivity");
    Touch(8, 2, 0.1f, 0.9f, 0.2f);
    Touch(9, 1, 0.5f, 0f, 0.5f);
    Near(distance, 3f, "interrupted pinch resets");
    Near(pan, 12f, "no pan on finger transitions");
    Near(tilt, 5f, "two fingers do not tilt");
    Touch(10, 1, 0.6f, 0f, 0.5f);
    Near(pan, 30f, "one finger resumes swipe");
}

// USB report positions enter the same gesture math as native Rewired touches.
{
    var data = new byte[64];
    data[0] = 1;
    data[33] = data[37] = 0x80;
    var usb = new TouchGesture();
    void Contact(int offset, byte id, int x, int y)
    {
        data[offset] = id;
        data[offset + 1] = (byte)x;
        data[offset + 2] = (byte)((x >> 8) | (y << 4));
        data[offset + 3] = (byte)(y >> 4);
    }
    GestureFrame Sample(int count)
    {
        Check(UsbTouchReport.TryParse(data, out var r) && r.Count == count, "USB active contacts");
        return usb.Update(r.Count, r.Id0, r.X0, r.Y0, r.Id1, r.X1, r.Y1);
    }
    Sample(0);
    Contact(37, 127, 478, 941);
    Near(Sample(1).PanX, 0, "USB second slot alone starts a drag");
    Contact(37, 127, 956, 0);
    var drag = Sample(1);
    Near(drag.PanX, 0.25f, "USB drag right");
    Near(drag.PanY, TouchGesture.PadAspect, "USB drag up");
    Contact(33, 1, 478, 0);
    Near(Sample(2).ZoomRatio, 1f, "USB adding a second finger keeps zoom");
    Contact(33, 1, 0, 0);
    Near(Sample(2).ZoomRatio, 2f, "USB spread");
    Contact(37, 127, 478, 0);
    Near(Sample(2).ZoomRatio, 0.5f, "USB pinch");
    Contact(37, 2, 956, 0);
    Near(Sample(2).ZoomRatio, 1f, "USB replaced contact resets pinch");
    data[0] = 0x31;
    Check(!UsbTouchReport.TryParse(data, out _), "ignore Bluetooth report");
    Check(!UsbTouchReport.TryParse(new byte[] { 1 }, out _), "ignore short USB report");
}

// Pinch zoom
Near(MapMath.PinchZoom(2f, 2f, 1.5f), 2f * MathF.Pow(2f, 1.5f), "spread doubles distance at sensitivity 1.5");
Near(MapMath.PinchZoom(4f, 0.5f, 1f), 2f, "pinch halves zoom at sensitivity 1");
Near(MapMath.PinchZoom(30f, 3f, 1f), MapMath.MaxZoom, "zoom clamps at the game's maximum");
Near(MapMath.PinchZoom(1.2f, 0.5f, 1f), MapMath.MinZoom, "zoom clamps at the game's minimum");
Near(MapMath.PinchZoom(0.6f, 0.5f, 1f, 0.5f), 0.5f, "pinch obeys MapPan's wider range");
Near(MapMath.PinchZoom(0.5f, 1.2f, 1f, 0.25f), 0.6f, "spread starts from the actual zoom below 1");
Near(MapMath.PinchZoom(5f, float.NaN, 1f), 5f, "invalid ratio keeps zoom");
Near(MapMath.PinchZoom(5f, 0f, 1f), 5f, "zero ratio keeps zoom");

// Pan scaling
MapMath.PanOffset(0.5f, 0f, 1f, 1000f, 2f, true, out float dx, out float dy);
Near(dx, -250f, "drag moves offset opposite to the finger, scaled by view width");
Near(dy, 0f, "no vertical movement");
MapMath.PanOffset(0.1f, 0.2f, 1f, 1000f, 1f, false, out float zoom1X, out float zoom1Y);
MapMath.PanOffset(0.1f, 0.2f, 1f, 1000f, 4f, false, out float zoom4X, out float zoom4Y);
Near(zoom4X, zoom1X / 4f, "pan shrinks with zoom (x)");
Near(zoom4Y, zoom1Y / 4f, "pan shrinks with zoom (y)");
Check(zoom1X > 0f && zoom1Y > 0f, "move-view mode follows the finger direction");
MapMath.PointerPixels(0.25f, 0.1f, 1f, 1920f, out float px, out float py);
Near(px, 480f, "pointer moves a quarter screen for a quarter pad");
Near(py, -192f, "pointer y is flipped for Win32");

// Touch gesture tracking
var gesture = new TouchGesture();
var frame = gesture.Update(1, 7, 0.2f, 0.5f, 0, 0f, 0f);
Check(frame.PanX == 0f && frame.PanY == 0f, "first touch does not move");
frame = gesture.Update(1, 7, 0.3f, 0.6f, 0, 0f, 0f);
Near(frame.PanX, 0.1f, "one finger pan x");
Near(frame.PanY, 0.1f * TouchGesture.PadAspect, "one finger pan y uses the pad shape");
frame = gesture.Update(1, 8, 0.9f, 0.9f, 0, 0f, 0f);
Check(frame.PanX == 0f && frame.PanY == 0f, "a new finger ID does not jump");
frame = gesture.Update(2, 8, 0.4f, 0.5f, 9, 0.6f, 0.5f);
Check(frame.PanX == 0f && frame.ZoomRatio == 1f, "a second finger arriving does not jump");
frame = gesture.Update(2, 8, 0.3f, 0.5f, 9, 0.7f, 0.5f);
Near(frame.ZoomRatio, 2f, "spread doubles the distance");
Near(frame.PanX, 0f, "symmetric spread keeps the centroid");
frame = gesture.Update(2, 9, 0.8f, 0.5f, 8, 0.4f, 0.5f);
Near(frame.ZoomRatio, 1f, "swapped touch order is matched by ID");
Near(frame.PanX, 0.1f, "two finger centroid pan");
frame = gesture.Update(2, 8, 0.5f, 0.5f, 9, 0.51f, 0.5f);
frame = gesture.Update(2, 8, 0.5f, 0.5f, 9, 0.53f, 0.5f);
Near(frame.ZoomRatio, 1f, "fingers too close give no pinch");
gesture.Update(0, 0, 0f, 0f, 0, 0f, 0f);
frame = gesture.Update(1, 8, 0.6f, 0.5f, 0, 0f, 0f);
Check(frame.PanX == 0f, "lifting all fingers starts again");

// Trigger profile
var zones = new byte[TriggerMath.Zones];
TriggerMath.Profile(1f, 1f, zones);
Check(zones.SequenceEqual(new byte[] { 2, 3, 3, 4, 5, 5, 6, 7, 7, 8 }), $"linear full-force profile: {string.Join(",", zones)}");
TriggerMath.Profile(1f, 1.5f, zones);
bool gentle = true;
for (int i = 1; i < zones.Length; i++) gentle &= zones[i] + 1 >= zones[i - 1];
Check(gentle, $"profile never falls by more than one dither step along the pull: {string.Join(",", zones)}");
Check(zones[9] == TriggerMath.MaxStrength && zones[0] == 2, $"curved profile engages at zone 0 and ends at full strength: {string.Join(",", zones)}");
TriggerMath.Profile(0.5f, 1f, zones);
Check(zones[9] == 4, "half force ends at half strength");
TriggerMath.Profile(0f, 1f, zones);
Check(TriggerMath.AllZero(zones), "zero force is off");
TriggerMath.Profile(-0.1f, 1.5f, zones);
Check(TriggerMath.AllZero(zones), "negative force is off");

// No mid-travel 0 cliff: any force keeps every zone at level 1 or more.
bool noCliff = true;
for (int level = 1; level <= TriggerMath.ForceSteps; level++)
    foreach (float curve in new[] { 0.5f, 1f, 1.5f, 3f })
    {
        TriggerMath.Profile(level / (float)TriggerMath.ForceSteps, curve, zones);
        foreach (var zone in zones) noCliff &= zone >= 1 && zone <= TriggerMath.MaxStrength;
    }
Check(noCliff, "every force level from 1/32 to 1 keeps all zones between 1 and 8");
TriggerMath.Profile(1f / TriggerMath.ForceSteps, 1.5f, zones);
Check(zones.All(z => z == 1), $"lowest force is level 1 everywhere, not 0: {string.Join(",", zones)}");
TriggerMath.Profile(0.12f, 1.5f, zones);
Check(zones[0] >= 1 && zones[9] >= 1, $"minimum resistance keeps the motor on: {string.Join(",", zones)}");

// Error diffusion: rounding error carries into the next zone.
var flat = Enumerable.Repeat(1.5f / TriggerMath.MaxStrength, TriggerMath.Zones).ToArray();
TriggerMath.Dither(flat, zones);
Check(zones.SequenceEqual(new byte[] { 1, 2, 1, 2, 1, 2, 1, 2, 1, 2 }), $"1.5 dithers to 1,2,1,2: {string.Join(",", zones)}");
var quarter = Enumerable.Repeat(2.25f / TriggerMath.MaxStrength, TriggerMath.Zones).ToArray();
TriggerMath.Dither(quarter, zones);
Check(zones.Count(z => z == 3) is >= 2 and <= 3 && zones.All(z => z == 2 || z == 3), $"2.25 gives mostly 2 with a 3 every fourth zone: {string.Join(",", zones)}");
var ramp = new float[TriggerMath.Zones];
for (int i = 0; i < ramp.Length; i++) ramp[i] = 0.6f * (0.25f + 0.75f * MathF.Pow(i / 9f, 1.5f));
TriggerMath.Dither(ramp, zones);
float exactSum = ramp.Sum() * TriggerMath.MaxStrength;
bool close = true;
for (int i = 0; i < ramp.Length; i++) close &= Math.Abs(zones[i] - ramp[i] * TriggerMath.MaxStrength) <= 1f;
Check(Math.Abs(zones.Sum(z => (float)z) - exactSum) <= 0.5f, $"diffused zones keep the total strength: {zones.Sum(z => z)} vs {exactSum:F2}");
Check(close, "each diffused zone is within one level of its exact strength");

TriggerMath.LinearProfile(0.45f, zones);
Check(zones[0] == 1 && zones[9] >= 3 && zones[9] <= 4 && zones.All(z => z >= 1), $"linear triggers: {string.Join(",", zones)}");
TriggerMath.LinearProfile(0f, zones);
Check(TriggerMath.AllZero(zones), "linear strength 0 is off");
TriggerMath.LinearProfile(0.05f, zones);
Check(zones.All(z => z == 1), $"weak linear strength stays at level 1: {string.Join(",", zones)}");

// Overall Strength 1 reaches the top hardware level at full load; 0.8 did not.
TriggerMath.Profile(TriggerMath.Force(1f, 1f, 1f, 0.12f), 1.5f, zones);
Check(zones[9] == TriggerMath.MaxStrength, "full load at Overall Strength 1 reaches level 8");
TriggerMath.Profile(TriggerMath.Force(1f, 1f, 0.8f, 0.12f), 1.5f, zones);
Check(zones[9] < TriggerMath.MaxStrength, "Overall Strength 0.8 stays below level 8");

// Test Strength Override
for (int level = 1; level <= TriggerMath.MaxStrength; level++)
{
    TriggerMath.ConstantProfile(level, zones);
    Check(zones.All(z => z == level), $"feel test level {level} on every zone");
}
TriggerMath.ConstantProfile(0, zones);
Check(TriggerMath.AllZero(zones), "feel test 0 is off");

Near(TriggerMath.Force(1f, 1f, 0.8f, 0.12f), 0.8f, "full load at overall strength");
Near(TriggerMath.Force(0f, 1f, 1f, 0.2f), 0.2f, "minimum resistance while the rudder works");
Near(TriggerMath.Force(0f, 0f, 1f, 0.2f), 0f, "lost rudder goes slack");
Check(TriggerMath.Or(0.7f, 0.8f) <= 1f && TriggerMath.Or(0.7f, 0.8f) > 0.8f, "combined sources add but stay below 1");
Check(TriggerMath.Quantize(16, 16.6f / 32f) == 16, "hysteresis keeps the level near a boundary");
Check(TriggerMath.Quantize(16, 16.9f / 32f) == 17, "clear change moves the level");
Check(TriggerMath.Quantize(-1, 0.5f) == 16, "first value rounds");
Near(TriggerMath.Smooth(0f, 1f, 0.12f, 0.12f), 1f - MathF.Exp(-1f), "smoothing time constant");

// Rudder force and damage
// Per-aircraft reference speed and rudder full-load force
Near(RudderMath.ReferenceSpeed(200f, 300f), 200f, "corner speed is the reference speed");
Near(RudderMath.ReferenceSpeed(0f, 100f), 60f, "no corner speed: share of the maximum speed");
Near(RudderMath.ReferenceSpeed(0f, 0f), RudderMath.FallbackReferenceSpeed, "no speeds: fallback");
Near(RudderMath.SurfaceReferenceForce(4f, 200f), 0.5f * 1.225f * 200f * 200f * 4f, "full load is CL 1 at corner speed over the rudder area", 1f);
Check(RudderMath.SurfaceReferenceForce(8f, 200f) > RudderMath.SurfaceReferenceForce(4f, 200f)
    && RudderMath.SurfaceReferenceForce(4f, 250f) > RudderMath.SurfaceReferenceForce(4f, 200f), "bigger rudders and faster aircraft need more force for full load");

// Signed yaw force: right rudder pushes a tail fin left (-x) behind the centre of mass.
Near(RudderMath.YawForce(0f, -10f, -1000f, 0f), 1000f, "tail pushed left is right-yaw force");
Near(RudderMath.YawForce(0f, -10f, 1000f, 0f), -1000f, "tail pushed right is left-yaw force");
Near(RudderMath.YawForce(0f, 5f, -1000f, 0f), -1000f, "a fin ahead of the centre of mass yaws the other way");
Near(RudderMath.YawForce(10f, 0f, 0f, -500f), 500f, "drag on the right wingtip yaws right");
Near(RudderMath.YawForce(-10f, 0f, 0f, -500f), -500f, "drag on the left wingtip yaws left");
Near(RudderMath.YawForce(0f, 0f, 1000f, 0f), 0f, "force at the centre of mass gives no yaw");
RudderMath.PedalLoads(5000f, 10000f, out float pedalLeft, out float pedalRight);
Near(pedalRight, 0.5f, "right-yaw force loads R2");
Near(pedalLeft, 0f, "right-yaw force leaves L2 at no load");
RudderMath.PedalLoads(-30000f, 10000f, out pedalLeft, out pedalRight);
Check(pedalLeft == 1f && pedalRight == 0f, "left-yaw force loads L2 and clamps at 1");
RudderMath.PedalLoads(float.NaN, 10000f, out pedalLeft, out pedalRight);
Check(pedalLeft == 0f && pedalRight == 0f, "invalid force gives no load");

// Split rudder drag, the game's formula
Near(RudderMath.SplitDragForce(30f, 2f, 1.225f, 100f * 100f), 30f * 2f * 1.225f * 10000f, "split drag is amount * drag * density * v^2", 1f);
Near(RudderMath.SplitDragForce(30f, 2f, 1.225f, 100f * 100f) / RudderMath.SplitReferenceForce(30f, 2f, 200f), 0.25f, "half reference speed is a quarter of full split drag");
Near(RudderMath.SplitDragForce(-5f, 2f, 1.225f, 10000f), 0f, "closed split has no drag");

// Thrust
Near(RudderMath.ThrustRatio(-4000f, 8000f), 0.5f, "reverse thrust counts as thrust");
Near(RudderMath.ThrustRatio(1000f, 0f), 0f, "no maximum thrust gives no load");
float rotorReference = RudderMath.RotorReferenceThrust(1.5f, 300000f);
Near(rotorReference, MathF.Pow(2f * 1.225f * MathF.PI * 1.5f * 1.5f * 300000f * 300000f, 1f / 3f), "rotor reference is momentum-theory hover thrust", 1f);
Check(RudderMath.RotorReferenceThrust(0f, 300000f) == 0f, "no disc gives no rotor reference");
Near(RudderMath.NozzleYawForce(10000f, -10f, 15f), 10000f * MathF.Sin(10f * MathF.PI / 180f), "nozzle angle against thrustVectoring.y is right-yaw force", 0.5f);
Near(RudderMath.NozzleYawForce(10000f, 10f, 15f), -10000f * MathF.Sin(10f * MathF.PI / 180f), "nozzle angle with thrustVectoring.y is left-yaw force", 0.5f);
Near(RudderMath.NozzleYawForce(10000f, 10f, -15f), 10000f * MathF.Sin(10f * MathF.PI / 180f), "negative thrustVectoring.y flips the side", 0.5f);
Near(RudderMath.NozzleYawForce(10000f, -15f, 15f) / RudderMath.NozzleReferenceForce(10000f, 15f), 1f, "full deflection at full thrust is full load");

// Wheels
Near(RudderMath.WheelLoad(25000f, 100000f, 0.5f), 1f, "static compression is full wheel load");
Near(RudderMath.WheelLoad(12500f, 100000f, 0.5f), 0.5f, "half static load");
Near(RudderMath.WheelLoad(1000f, 0f, 0.5f), 0f, "no spring gives no load");

Check(RudderMath.SideFromLateral(-2f) == PedalSide.Left && RudderMath.SideFromLateral(2f) == PedalSide.Right
    && RudderMath.SideFromLateral(0.1f) == PedalSide.Both, "tail side from local X");
Check(RudderMath.SideFromYawFactor(1f) == PedalSide.Right && RudderMath.SideFromYawFactor(-1f) == PedalSide.Left, "split side from yaw factor");

var tails = new SideAccumulator();
tails.Add(2f, 1f, 1f, PedalSide.Left, false);
tails.Add(2f, 1f, 1f, PedalSide.Right, false);
Near(tails.HealthLeft, 1f, "twin tails intact, left");
Near(tails.HealthRight, 1f, "twin tails intact, right");
tails.Clear();
tails.Add(2f, 0f, 0f, PedalSide.Left, false);
tails.Add(2f, 1f, 1f, PedalSide.Right, false);
Near(tails.HealthLeft, 1f / 3f, "left tail lost: left pedal mostly slack");
Near(tails.HealthRight, 2f / 3f, "left tail lost: right pedal keeps more");
Check(tails.LoadLeft < tails.LoadRight, "lost tail makes its pedal lighter");
tails.Clear();
tails.Add(3f, 0.5f, 0.5f, PedalSide.Both, false);
Near(tails.HealthLeft, 0.5f, "damaged centre rudder halves both pedals");
tails.Clear();
tails.Add(3f, 0f, 0f, PedalSide.Both, false);
var lost = new PedalFeel();
lost.Merge(tails.LoadLeft, tails.HealthLeft);
Near(TriggerMath.Force(lost.Load, lost.Health, 1f, 0.12f), 0f, "detached single rudder drops all resistance");
var splits = new SideAccumulator();
splits.Add(1f, 1f, 1f, PedalSide.Right, true);
Check(!splits.HasLeft && splits.HasRight, "split rudder works for its own pedal only");

// Directional twin tails: both rudders loaded for right yaw, then the left tail lost.
var twin = new SideAccumulator();
twin.Add(2f, 1f, 0f, 0.6f, PedalSide.Left, false);
twin.Add(2f, 1f, 0f, 0.6f, PedalSide.Right, false);
Near(twin.LoadRight, 0.6f, "twin tails under right rudder load R2");
Near(twin.LoadLeft, 0f, "twin tails under right rudder leave L2 unloaded");
twin.Clear();
twin.Add(2f, 0f, 0f, 0f, PedalSide.Left, false);
twin.Add(2f, 1f, 0f, 0.6f, PedalSide.Right, false);
Near(twin.LoadRight, 0.4f, "left tail lost: R2 keeps the right tail's share");
twin.Clear();
twin.Add(2f, 0f, 0f, 0f, PedalSide.Left, false);
twin.Add(2f, 1f, 0.6f, 0f, PedalSide.Right, false);
Near(twin.LoadLeft, 0.2f, "left tail lost: L2 gets less of the right tail");
Check(twin.HealthLeft < twin.HealthRight, "left tail lost: L2 health lower");

// Gyro head look
GyroTuning Tune(GyroPreset preset, float sensitivity = 1f, float smoothing = 0f, float deadzone = 0f, float recenter = 0.3f,
    bool invertYaw = false, bool invertPitch = false, float maxYaw = 165f, float maxPitch = 65f)
    => GyroMath.Resolve(preset, sensitivity, sensitivity, maxYaw, maxPitch, smoothing, deadzone, recenter, invertYaw, invertPitch);

var normal = Tune(GyroPreset.Normal, 2f, 0.04f, 1f, maxYaw: 40f, maxPitch: 20f);
Near(normal.MaxYaw, 165f, "Normal uses the game's 165 degree look limit, not the Custom slider");
Near(normal.MaxPitch, 65f, "Normal uses the game's 65 degree tilt limit");
Near(normal.YawSensitivity, 2f, "Normal keeps the yaw sensitivity slider");
Near(normal.Smoothing, 0.04f, "Normal keeps the smoothing slider");
var fine = Tune(GyroPreset.TrackIRFine, 2f, 0.04f, 1f, maxYaw: 165f, maxPitch: 65f);
Near(fine.YawSensitivity, 0.7f, "TrackIRFine scales yaw sensitivity by 0.35");
Near(fine.PitchSensitivity, 0.7f, "TrackIRFine scales pitch sensitivity by 0.35");
Near(fine.MaxYaw, 25f, "TrackIRFine limits yaw to 25 degrees");
Near(fine.MaxPitch, 15f, "TrackIRFine limits pitch to 15 degrees");
Near(fine.Smoothing, 0.11f, "TrackIRFine smoothing is twice the slider plus 0.03 s");
var custom = Tune(GyroPreset.Custom, 3f, 0.02f, 1f, maxYaw: 40f, maxPitch: 20f);
Check(custom.YawSensitivity == 3f && custom.MaxYaw == 40f && custom.MaxPitch == 20f && custom.Smoothing == 0.02f, "Custom uses every slider as set");

GyroMath.ApplyDeadzone(0.5f, 0.5f, 1f, out float dzYaw, out float dzPitch);
Check(dzYaw == 0f && dzPitch == 0f, "rates inside the deadzone are ignored");
GyroMath.ApplyDeadzone(3f, 4f, 1f, out dzYaw, out dzPitch);
Near(dzYaw, 2.4f, "soft deadzone keeps the direction (yaw)");
Near(dzPitch, 3.2f, "soft deadzone keeps the direction (pitch)");
GyroMath.ApplyDeadzone(float.NaN, 1f, 1f, out dzYaw, out dzPitch);
Check(dzYaw == 0f && dzPitch == 0f, "invalid rate gives no movement");

var look = new GyroLook();
var direct = Tune(GyroPreset.Custom, 2f);
look.Step(true, 1f, 0.5f, 0.01f, direct);
Near(look.TargetYaw, 2f, "one degree of controller yaw at sensitivity 2 is two view degrees");
Near(look.TargetPitch, 1f, "pitch integrates with its own sensitivity");
Near(look.Yaw, 2f, "no smoothing follows at once");
look.Step(false, 5f, 5f, 0.01f, direct);
Near(look.TargetYaw, 2f, "inactive gyro ignores input and holds the offset");

look.Reset();
var withDeadzone = Tune(GyroPreset.Custom, 1f, deadzone: 1f);
for (int i = 0; i < 100; i++) look.Step(true, 0.1f, 0f, 0.01f, withDeadzone);
Near(look.TargetYaw, 9f, "10 deg/s for 1 s with a 1 deg/s deadzone integrates to 9 degrees", 1e-3f);
look.Reset();
for (int i = 0; i < 200; i++) look.Step(true, (i % 2 == 0 ? 1f : -1f) * 0.005f, 0.004f, 0.01f, withDeadzone);
Check(look.IsZero, "hand tremor and slow drift below the deadzone do not move the view");

look.Reset();
look.Step(true, 0f, 2f, 0.01f, Tune(GyroPreset.Custom, 1f, invertPitch: true));
Near(look.TargetPitch, -2f, "Invert Pitch flips the pitch");
look.Reset();
look.Step(true, 2f, 0f, 0.01f, Tune(GyroPreset.Custom, 1f, invertYaw: true));
Near(look.TargetYaw, -2f, "Invert Yaw flips the yaw");

look.Reset();
var normalDirect = Tune(GyroPreset.Normal, 4f);
for (int i = 0; i < 100; i++) look.Step(true, 5f, -5f, 0.01f, normalDirect);
Near(look.TargetYaw, 165f, "Normal clamps yaw at 165 degrees");
Near(look.TargetPitch, -65f, "Normal clamps pitch at 65 degrees");
look.Step(true, 0f, 0f, 0.01f, Tune(GyroPreset.TrackIRFine, 4f));
Near(look.TargetYaw, 25f, "switching to TrackIRFine shrinks the offset to 25 degrees");
Near(look.Yaw, 25f, "the shown offset never passes the limit either");
look.Reset();
var fineDirect = Tune(GyroPreset.TrackIRFine, 2f);
look.Step(true, 10f, 10f, 0.01f, fineDirect);
Near(look.TargetYaw, 7f, "TrackIRFine turns 10 controller degrees into 7 view degrees at sensitivity 2");
Near(look.TargetPitch, 7f, "TrackIRFine pitch stays under its 15 degree limit");
for (int i = 0; i < 10; i++) look.Step(true, 10f, 10f, 0.01f, fineDirect);
Check(look.TargetYaw == 25f && look.TargetPitch == 15f, "TrackIRFine clamps at 25 and 15 degrees");

look.Reset();
var smooth = Tune(GyroPreset.Custom, 1f, smoothing: 0.1f);
look.Step(true, 10f, 0f, 0.1f, smooth);
Near(look.Yaw, 10f * (1f - MathF.Exp(-1f)), "smoothing follows with its time constant");
Near(look.TargetYaw, 10f, "smoothing does not change the integrated target");

look.Reset();
var glide = Tune(GyroPreset.Custom, 1f, recenter: 0.3f);
look.Step(true, 20f, -10f, 0.01f, glide);
look.Recenter();
Check(look.Recentering, "recenter starts a glide");
for (int i = 0; i < 30; i++) look.Step(true, 5f, 5f, 0.01f, glide);
Check(Math.Abs(look.TargetYaw) <= 20f * 0.06f && Math.Abs(look.TargetPitch) <= 10f * 0.06f, $"after Recenter Time the offset is about 95% back: {look.TargetYaw:F2}, {look.TargetPitch:F2}");
Check(look.TargetYaw >= 0f && look.TargetPitch <= 0f, "gyro input is ignored during the glide");
for (int i = 0; i < 200 && look.Recentering; i++) look.Step(true, 0f, 0f, 0.01f, glide);
Check(!look.Recentering && look.IsZero, "the glide ends exactly at the centre");
look.Step(true, 1f, 0f, 0.01f, glide);
Near(look.TargetYaw, 1f, "gyro input resumes after the glide");

look.Reset();
look.Step(true, 20f, 0f, 0.01f, Tune(GyroPreset.Custom, 1f, recenter: 0f));
look.Recenter();
look.Step(true, 0f, 0f, 0.01f, Tune(GyroPreset.Custom, 1f, recenter: 0f));
Check(look.IsZero && !look.Recentering, "Recenter Time 0 snaps back at once");

look.Reset();
look.Step(true, 20f, 0f, 0.01f, glide);
look.Recenter();
look.Step(false, 0f, 0f, 0.01f, glide);
look.CancelRecenter();
float held = look.TargetYaw;
look.Step(true, 1f, 0f, 0.01f, glide);
Near(look.TargetYaw, held + 1f, "pressing Hold again during the glide continues from the current offset");

look.Reset();
look.Recenter();
Check(!look.Recentering, "recenter at the centre does nothing");
look.Step(true, 1f, 1f, 0f, direct);
Check(look.IsZero, "zero frame time changes nothing");

Near(GyroMath.LimitPitch(60f, 50f), 39f, "view cannot pitch past straight up");
Near(GyroMath.LimitPitch(-60f, -50f), -39f, "view cannot pitch past straight down");
Near(GyroMath.LimitPitch(10f, 0f), 10f, "small pitch is unchanged");

Console.WriteLine(failures == 0 ? $"All {checks} NuclearDualSense logic checks passed." : $"{failures} of {checks} checks failed.");
return failures == 0 ? 0 : 1;
