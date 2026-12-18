using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using NuclearOption.Jobs;
using UnityEngine;

namespace NuclearDualSense
{
    internal struct RudderFeel
    {
        internal PedalFeel Left;
        internal PedalFeel Right;
        internal bool Grounded;
    }

    // Reads the live forces of the local aircraft's yaw parts: the aerodynamic force the
    // game's aero job computed for each rudder (AeroPart job fields), split rudder drag
    // (ControlSurface), tail rotor and yaw fan thrust (RotorShaft, DuctedFan), split engine
    // thrust and yaw nozzle side force (Turbofan, Turbojet) and steering wheel load
    // (LandingGear). Each force is in newtons and is turned into a 0..1 load against the
    // part's own scale, so every aircraft scales itself without a user setting.
    internal sealed class RudderForceSampler
    {
        private sealed class Surface
        {
            internal ControlSurface Component = null!;
            internal UnitPart? Part;
            internal AeroPart? Aero;
            internal float Weight;
            internal PedalSide Side;
            // The surface deflects as a rudder: its aerodynamic force is the rudder load.
            internal bool Lift;
            internal float LiftReference;
            // The surface yaws through split drag (on one pedal only, from yawSplitFactor).
            internal bool Split;
            internal PedalSide SplitSide;
            internal float SplitDrag;
            internal float SplitReference;
        }

        private sealed class Rotor
        {
            internal RotorShaft Component = null!;
            internal UnitPart? Part;
            internal float Reference;
        }

        private sealed class Fan
        {
            internal DuctedFan Component = null!;
            internal UnitPart? Part;
        }

        private sealed class Engine
        {
            internal MonoBehaviour Component = null!;
            internal IEngine Engine_ = null!;
            internal UnitPart? Part;
            internal PedalSide Side;
            internal bool SplitThrust;
            internal bool Vectoring;
            internal float VectoringYaw;
            internal float VectoringMaxSpeed;
        }

        private sealed class Wheel
        {
            internal LandingGear Component = null!;
            internal UnitPart? Part;
        }

        // A second scan shortly after the aircraft appears catches parts set up late.
        private const float RescanDelay = 3f;
        // Diagnostic samples: the first non-zero load, then the first clear rudder load.
        private const float FirstSampleLoad = 0.02f;
        private const float StrongSampleLoad = 0.3f;

        private Aircraft? aircraft;
        private Aircraft? loggedAircraft;
        private float rescanAt = -1f;
        private bool loggedSummary;
        private float referenceSpeed = RudderMath.FallbackReferenceSpeed;
        private float totalMass;
        // 0: before the summary; 1: waiting for a first non-zero sample; 2: waiting for a
        // strong sample; 3: done. logNext builds the readout on the following frame.
        private int diagnosticStage;
        private bool logNext;
        private StringBuilder? readout;
        private string? pendingDiagnostic;
        private readonly List<Surface> surfaces = new List<Surface>();
        private readonly List<Rotor> rotors = new List<Rotor>();
        private readonly List<Fan> fans = new List<Fan>();
        private readonly List<Engine> engines = new List<Engine>();
        private readonly List<Wheel> wheels = new List<Wheel>();
        private readonly SideAccumulator group = new SideAccumulator();

        internal void Forget()
        {
            aircraft = null;
            surfaces.Clear();
            rotors.Clear();
            fans.Clear();
            engines.Clear();
            wheels.Clear();
            pendingDiagnostic = null;
            logNext = false;
        }

        // A readout of real forces to log once, with the zone bytes made from it.
        internal string? TakeDiagnostic()
        {
            var text = pendingDiagnostic;
            pendingDiagnostic = null;
            return text;
        }

        internal RudderFeel Sample(Aircraft target, Settings settings)
        {
            if (!ReferenceEquals(target, aircraft))
            {
                Forget();
                aircraft = target;
                rescanAt = Time.unscaledTime + RescanDelay;
                // The sampler forgets the aircraft in menus and pauses; log each aircraft once.
                bool fresh = !ReferenceEquals(target, loggedAircraft);
                loggedSummary = !fresh;
                if (fresh) diagnosticStage = 0;
                Scan(target);
            }
            else if (rescanAt >= 0f && Time.unscaledTime >= rescanAt)
            {
                rescanAt = -1f;
                Scan(target);
                if (!loggedSummary)
                {
                    LogSummary(target);
                    diagnosticStage = 1;
                }
            }

            readout = logNext ? new StringBuilder() : null;
            var root = target.transform;
            Vector3 centre = CentreOfMass(target);
            var feel = new RudderFeel();
            bool any = false;
            any |= SampleSurfaces(target, root, centre, ref feel);
            any |= SampleRotors(ref feel);
            any |= SampleFans(ref feel);
            any |= SampleEngines(target, ref feel);
            SampleWheels(settings, ref feel);
            if (!any && !feel.Grounded)
            {
                // No yaw part found: only the minimum resistance, no invented load.
                feel.Left.Merge(0f, 1f);
                feel.Right.Merge(0f, 1f);
            }
            FinishDiagnostic(target, feel);
            return feel;
        }

        private void FinishDiagnostic(Aircraft target, RudderFeel feel)
        {
            if (readout != null)
            {
                logNext = false;
                string name = target.definition != null ? target.definition.unitName : target.name;
                float yaw = 0f;
                try { yaw = target.GetInputs()?.yaw ?? 0f; } catch (Exception) { }
                pendingDiagnostic = string.Format(CultureInfo.InvariantCulture,
                    "Trigger force sample on {0} ({1}): speed {2:F0} m/s, air density {3:F3}, yaw input {4:F2}, reference speed {5:F0} m/s, mass {6:F0} kg;{7} -> L2 load {8:F3} health {9:F2}, R2 load {10:F3} health {11:F2}{12}",
                    name, diagnosticStage == 1 ? "first non-zero" : "strong", target.speed, target.airDensity, yaw, referenceSpeed, totalMass,
                    readout.ToString(), feel.Left.Load, feel.Left.Health, feel.Right.Load, feel.Right.Health, feel.Grounded ? ", grounded" : "");
                readout = null;
                diagnosticStage++;
                return;
            }
            float peak = Mathf.Max(feel.Left.Load, feel.Right.Load);
            if ((diagnosticStage == 1 && peak >= FirstSampleLoad) || (diagnosticStage == 2 && peak >= StrongSampleLoad))
                logNext = true;
        }

        private Vector3 CentreOfMass(Aircraft target)
        {
            // Aircraft.CalcCenterOfMass, kept here to also get the mass, for the log.
            Vector3 sum = Vector3.zero;
            float mass = 0f;
            if (target.partLookup != null)
            {
                foreach (var part in target.partLookup)
                {
                    if (part == null || part.IsDetached() || !(part.mass > 0f)) continue;
                    mass += part.mass;
                    sum += part.transform.position * part.mass;
                }
            }
            totalMass = mass;
            return mass > 0f ? sum / mass : target.transform.position;
        }

        private bool SampleSurfaces(Aircraft target, Transform root, Vector3 centre, ref RudderFeel feel)
        {
            if (surfaces.Count == 0) return false;
            group.Clear();
            Vector3 wind = target.GetWindVelocity();
            for (int i = 0; i < surfaces.Count; i++)
            {
                var s = surfaces[i];
                float health = 0f, left = 0f, right = 0f;
                bool working = s.Component != null && s.Part != null && !s.Part.IsDetached() && !Fields.Locked(s.Component);
                if (working)
                {
                    health = s.Aero != null ? Fields.WingEffectiveness(s.Aero) : TriggerMath.Clamp01(s.Part!.hitPoints / 100f);
                    if (s.Lift && s.Aero != null && Fields.TryAeroForce(s.Aero, out Vector3 force))
                    {
                        // The aero job's force on the rudder, in aircraft axes, at the
                        // rudder's lift point relative to the centre of mass.
                        Vector3 localForce = root.InverseTransformDirection(force);
                        Vector3 arm = root.InverseTransformDirection(s.Aero.LiftNormal.position - centre);
                        float yawForce = RudderMath.YawForce(arm.x, arm.z, localForce.x, localForce.z);
                        RudderMath.PedalLoads(yawForce, s.LiftReference, out left, out right);
                        readout?.AppendFormat(CultureInfo.InvariantCulture,
                            " rudder {0}: force {1:F0} N ({2:F0},{3:F0},{4:F0} local), yaw force {5:F0} N of {6:F0} N -> L {7:F3} R {8:F3}, health {9:F2};",
                            s.Aero.name, force.magnitude, localForce.x, localForce.y, localForce.z, yawForce, s.LiftReference, left, right, health);
                    }
                    if (s.Split)
                    {
                        var rb = s.Part!.rb != null ? s.Part.rb : target.rb;
                        Vector3 air = (rb != null ? rb.linearVelocity : Vector3.zero) - wind;
                        float splitAmount = Fields.SplitAmount(s.Component!);
                        float drag = RudderMath.SplitDragForce(splitAmount, s.SplitDrag, target.airDensity, air.sqrMagnitude);
                        float load = TriggerMath.Clamp01(drag / s.SplitReference);
                        // Split drag yaws one way only; it adds to that pedal's rudder load.
                        if (s.SplitSide != PedalSide.Right) left = TriggerMath.Or(left, load);
                        if (s.SplitSide != PedalSide.Left) right = TriggerMath.Or(right, load);
                        readout?.AppendFormat(CultureInfo.InvariantCulture,
                            " split rudder {0} ({1}): split {2:F1}, drag {3:F0} N of {4:F0} N -> {5:F3}, health {6:F2};",
                            s.Part.name, s.SplitSide, splitAmount, drag, s.SplitReference, load, health);
                    }
                }
                else
                {
                    readout?.AppendFormat(" yaw surface {0}: detached, destroyed or locked;", s.Part != null ? s.Part.name : "?");
                }
                group.Add(s.Weight, health, left, right, s.Lift ? s.Side : s.SplitSide, !s.Lift);
            }
            Merge(ref feel);
            return true;
        }

        private bool SampleRotors(ref RudderFeel feel)
        {
            if (rotors.Count == 0) return false;
            group.Clear();
            for (int i = 0; i < rotors.Count; i++)
            {
                var r = rotors[i];
                float health = 0f, load = 0f;
                if (r.Component != null && (r.Part == null || !r.Part.IsDetached()))
                {
                    health = Fields.RotorCondition(r.Component);
                    float thrust = r.Component.GetThrust();
                    float reference = r.Reference > 0f ? r.Reference : totalMass * RudderMath.Gravity;
                    load = RudderMath.ThrustRatio(thrust, reference);
                    readout?.AppendFormat(CultureInfo.InvariantCulture,
                        " rotor {0}: thrust {1:F0} N of {2:F0} N -> {3:F3}, condition {4:F2};", r.Component.name, thrust, reference, load, health);
                }
                group.Add(1f, health, load, PedalSide.Both, false);
            }
            Merge(ref feel);
            return true;
        }

        private bool SampleFans(ref RudderFeel feel)
        {
            if (fans.Count == 0) return false;
            group.Clear();
            for (int i = 0; i < fans.Count; i++)
            {
                var f = fans[i];
                float health = 0f, load = 0f;
                if (f.Component != null && (f.Part == null || !f.Part.IsDetached()) && !Fields.FanInoperable(f.Component))
                {
                    health = f.Part != null ? TriggerMath.Clamp01(f.Part.hitPoints / 100f) : 1f;
                    float thrust = f.Component.GetThrust(), max = f.Component.GetMaxThrust();
                    load = RudderMath.ThrustRatio(thrust, max);
                    readout?.AppendFormat(CultureInfo.InvariantCulture,
                        " fan {0}: thrust {1:F0} N of {2:F0} N -> {3:F3}, health {4:F2};", f.Component.name, thrust, max, load, health);
                }
                group.Add(1f, health, load, PedalSide.Both, false);
            }
            Merge(ref feel);
            return true;
        }

        private bool SampleEngines(Aircraft target, ref RudderFeel feel)
        {
            if (engines.Count == 0) return false;
            group.Clear();
            for (int i = 0; i < engines.Count; i++)
            {
                var e = engines[i];
                bool working = e.Component != null && (e.Part == null || !e.Part.IsDetached()) && Fields.EngineOperable(e.Component);
                float thrust = working ? e.Engine_.GetThrust() : 0f;
                float max = working ? e.Engine_.GetMaxThrust() : 0f;
                if (e.SplitThrust)
                {
                    // More thrust on one side yaws the aircraft; a dead engine gives nothing.
                    float load = working ? RudderMath.ThrustRatio(thrust, max) : 0f;
                    group.Add(1f, working ? 1f : 0f, load, e.Side, true);
                    readout?.AppendFormat(CultureInfo.InvariantCulture,
                        " split-thrust engine {0} ({1}): thrust {2:F0} N of {3:F0} N -> {4:F3};", e.Component != null ? e.Component.name : "?", e.Side, thrust, max, load);
                }
                if (e.Vectoring)
                {
                    // The live yaw nozzle angle; the game centres it above its maximum
                    // airspeed and below 3 m radar altitude.
                    float health = working && target.speed <= e.VectoringMaxSpeed ? 1f : 0f;
                    float left = 0f, right = 0f, side = 0f, reference = 0f, angle = 0f;
                    if (working)
                    {
                        angle = Fields.NozzleYaw(e.Component!);
                        side = RudderMath.NozzleYawForce(thrust, angle, e.VectoringYaw);
                        reference = RudderMath.NozzleReferenceForce(max, e.VectoringYaw);
                        RudderMath.PedalLoads(side, reference, out left, out right);
                    }
                    group.Add(1f, health, left, right, PedalSide.Both, false);
                    readout?.AppendFormat(CultureInfo.InvariantCulture,
                        " yaw nozzle {0}: angle {1:F1} deg, side force {2:F0} N of {3:F0} N -> L {4:F3} R {5:F3};", e.Component != null ? e.Component.name : "?", angle, side, reference, left, right);
                }
            }
            Merge(ref feel);
            return true;
        }

        private void SampleWheels(Settings settings, ref RudderFeel feel)
        {
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < wheels.Count; i++)
            {
                var w = wheels[i];
                if (w.Component == null || (w.Part != null && w.Part.IsDetached())) continue;
                if (!w.Component.WeightOnWheel(0.05f)) continue;
                float force = Fields.WheelForce(w.Component);
                float load = RudderMath.WheelLoad(force, Fields.SpringRate(w.Component), Fields.SuspensionTravel(w.Component));
                readout?.AppendFormat(CultureInfo.InvariantCulture, " wheel {0}: load {1:F0} N -> {2:F3};", w.Component.name, force, load);
                sum += load;
                count++;
            }
            if (count == 0) return;
            feel.Grounded = true;
            float groundFeel = settings.GroundSteeringFeel.Value;
            if (groundFeel <= 0f) return;
            float ground = TriggerMath.Clamp01(groundFeel) * sum / count;
            feel.Left.Merge(ground, 1f);
            feel.Right.Merge(ground, 1f);
        }

        private void Merge(ref RudderFeel feel)
        {
            if (group.HasLeft) feel.Left.Merge(group.LoadLeft, group.HealthLeft);
            if (group.HasRight) feel.Right.Merge(group.LoadRight, group.HealthRight);
        }

        private void Scan(Aircraft target)
        {
            var parameters = target.definition != null ? target.definition.aircraftParameters : null;
            referenceSpeed = parameters != null
                ? RudderMath.ReferenceSpeed(parameters.cornerSpeed, parameters.maxSpeed)
                : RudderMath.FallbackReferenceSpeed;

            // The local aircraft simulates with separate rigidbodies per part, which moves
            // parts to the scene root, so search each registered part as well as the root.
            var seen = new HashSet<Component>();
            var found = new List<Component>();
            Collect(target.transform, seen, found);
            if (target.partLookup != null)
                foreach (var part in target.partLookup)
                    if (part != null) Collect(part.transform, seen, found);
            if (target.engines != null)
                foreach (var engine in target.engines)
                    if (engine is Component c && c != null && seen.Add(c)) found.Add(c);

            surfaces.Clear();
            rotors.Clear();
            fans.Clear();
            engines.Clear();
            wheels.Clear();
            var root = target.transform;
            foreach (var component in found)
            {
                try
                {
                    Classify(component, root);
                }
                catch (Exception error)
                {
                    Plugin.Report($"yaw part {component.GetType().Name}", error);
                }
            }
        }

        private static void Collect(Transform transform, HashSet<Component> seen, List<Component> found)
        {
            Add(transform.GetComponentsInChildren<ControlSurface>(true), seen, found);
            Add(transform.GetComponentsInChildren<RotorShaft>(true), seen, found);
            Add(transform.GetComponentsInChildren<DuctedFan>(true), seen, found);
            Add(transform.GetComponentsInChildren<Turbofan>(true), seen, found);
            Add(transform.GetComponentsInChildren<Turbojet>(true), seen, found);
            Add(transform.GetComponentsInChildren<LandingGear>(true), seen, found);
        }

        private static void Add<T>(T[] components, HashSet<Component> seen, List<Component> found) where T : Component
        {
            foreach (var c in components)
                if (c != null && seen.Add(c)) found.Add(c);
        }

        private void Classify(Component component, Transform root)
        {
            float localX = root.InverseTransformPoint(component.transform.position).x;
            switch (component)
            {
                case ControlSurface surface:
                {
                    float yaw = Fields.SurfaceYawRange(surface);
                    float split = Fields.SurfaceYawSplit(surface);
                    float maxSplit = Fields.SurfaceMaxSplit(surface);
                    bool splitYaw = split != 0f && maxSplit > 0f;
                    if (yaw == 0f && !splitYaw) return;
                    var part = Fields.SurfacePart(surface);
                    var aero = part as AeroPart;
                    if (part != null) localX = root.InverseTransformPoint(part.transform.position).x;
                    float area = aero != null ? aero.WingArea : 1f;
                    float splitDrag = Fields.SurfaceSplitDrag(surface);
                    surfaces.Add(new Surface
                    {
                        Component = surface,
                        Part = part,
                        Aero = aero,
                        Weight = Mathf.Max(area, 0.1f),
                        Side = RudderMath.SideFromLateral(localX),
                        Lift = yaw != 0f,
                        LiftReference = RudderMath.SurfaceReferenceForce(area, referenceSpeed),
                        Split = splitYaw,
                        SplitSide = RudderMath.SideFromYawFactor(split),
                        SplitDrag = splitDrag,
                        SplitReference = RudderMath.SplitReferenceForce(maxSplit, splitDrag, referenceSpeed),
                    });
                    return;
                }
                case RotorShaft rotor:
                    if (Fields.RotorYawCollective(rotor) == 0f) return;
                    rotors.Add(new Rotor
                    {
                        Component = rotor,
                        Part = rotor.GetUnitPart(),
                        Reference = RudderMath.RotorReferenceThrust(Fields.RotorBladeLength(rotor), Fields.RotorNominalPower(rotor)),
                    });
                    return;
                case DuctedFan fan:
                    if (Fields.FanYawCoef(fan) == 0f) return;
                    fans.Add(new Fan { Component = fan, Part = Fields.FanPart(fan) });
                    return;
                case Turbofan turbofan:
                    AddEngine(turbofan, turbofan, Fields.TurbofanPart(turbofan) ?? turbofan.GetComponentInParent<UnitPart>(),
                        Fields.TurbofanSplit(turbofan), Fields.TurbofanVectoring(turbofan).y, Fields.TurbofanVectoringMaxSpeed(turbofan));
                    return;
                case Turbojet turbojet:
                    AddEngine(turbojet, turbojet, turbojet.GetComponentInParent<UnitPart>(),
                        Fields.TurbojetSplit(turbojet), Fields.TurbojetVectoring(turbojet).y, Fields.TurbojetVectoringMaxSpeed(turbojet));
                    return;
                case LandingGear gear:
                    if (Fields.GearSteeringLock(gear) == 0f && Fields.GearDifferentialBrake(gear) == 0f) return;
                    wheels.Add(new Wheel { Component = gear, Part = Fields.GearPart(gear) });
                    return;
            }
        }

        private void AddEngine(MonoBehaviour component, IEngine engine, UnitPart? part, float split, float vectoringYaw, float vectoringMaxSpeed)
        {
            if (split == 0f && vectoringYaw == 0f) return;
            engines.Add(new Engine
            {
                Component = component,
                Engine_ = engine,
                Part = part,
                SplitThrust = split != 0f,
                Side = RudderMath.SideFromYawFactor(split),
                Vectoring = vectoringYaw != 0f,
                VectoringYaw = vectoringYaw,
                VectoringMaxSpeed = vectoringMaxSpeed,
            });
        }

        private void LogSummary(Aircraft target)
        {
            if (loggedSummary) return;
            loggedSummary = true;
            loggedAircraft = target;
            int left = 0, right = 0, centre = 0, split = 0;
            var detail = new StringBuilder();
            foreach (var s in surfaces)
            {
                if (s.Split) split++;
                if (!s.Lift) continue;
                if (s.Side == PedalSide.Left) left++;
                else if (s.Side == PedalSide.Right) right++;
                else centre++;
            }
            foreach (var s in surfaces)
                detail.AppendFormat(CultureInfo.InvariantCulture, " {0} ({1}{2}, area {3:F2} m2, full load {4:F0} N{5});",
                    s.Part != null ? s.Part.name : "?", s.Lift ? "rudder " + s.Side : "split", s.Split && s.Lift ? " + split" : "",
                    s.Weight, s.LiftReference, s.Split ? string.Format(CultureInfo.InvariantCulture, ", split full drag {0:F0} N", s.SplitReference) : "");
            foreach (var r in rotors)
                detail.AppendFormat(CultureInfo.InvariantCulture, " rotor {0} (full thrust {1:F0} N);", r.Component.name, r.Reference);
            string name = target.definition != null ? target.definition.unitName : target.name;
            Plugin.Log?.LogInfo($"Trigger yaw parts on {name}: rudders {centre} centre, {left} left, {right} right; split rudders {split}; "
                + $"tail rotors {rotors.Count}; yaw fans {fans.Count}; split-thrust/vectoring engines {engines.Count}; steering wheels {wheels.Count}; "
                + string.Format(CultureInfo.InvariantCulture, "reference speed {0:F0} m/s.", referenceSpeed) + detail);
        }

        // Private game fields, read through typed Harmony field references. A missing field
        // disables only its own part type, logged once.
        private static class Fields
        {
            private static AccessTools.FieldRef<ControlSurface, float>? yawRange;
            private static AccessTools.FieldRef<ControlSurface, float>? yawSplitFactor;
            private static AccessTools.FieldRef<ControlSurface, float>? maxSplit;
            private static AccessTools.FieldRef<ControlSurface, float>? splitDrag;
            private static AccessTools.FieldRef<ControlSurface, float>? splitAmount;
            private static AccessTools.FieldRef<ControlSurface, UnitPart>? attachedSurface;
            private static AccessTools.FieldRef<ControlSurface, bool>? locked;
            private static AccessTools.FieldRef<AeroPart, float>? wingEffectiveness;
            private static AccessTools.FieldRef<AeroPart, PtrAllocation<AeroPartFields>>? aeroJobFields;
            private static AccessTools.FieldRef<RotorShaft, float>? yawCollective;
            private static AccessTools.FieldRef<RotorShaft, float>? rotorCondition;
            private static AccessTools.FieldRef<RotorShaft, float>? bladeLength;
            private static AccessTools.FieldRef<RotorShaft, float>? nominalPower;
            private static AccessTools.FieldRef<DuctedFan, float>? yawCoef;
            private static AccessTools.FieldRef<DuctedFan, bool>? fanInoperable;
            private static AccessTools.FieldRef<DuctedFan, UnitPart>? fanPart;
            private static AccessTools.FieldRef<Turbofan, float>? turbofanSplit;
            private static AccessTools.FieldRef<Turbofan, Vector3>? turbofanVectoring;
            private static AccessTools.FieldRef<Turbofan, Vector3>? turbofanNozzle;
            private static AccessTools.FieldRef<Turbofan, float>? turbofanVectoringMax;
            private static AccessTools.FieldRef<Turbofan, bool>? turbofanOperable;
            private static AccessTools.FieldRef<Turbofan, UnitPart>? turbofanPart;
            private static AccessTools.FieldRef<Turbojet, float>? turbojetSplit;
            private static AccessTools.FieldRef<Turbojet, Vector3>? turbojetVectoring;
            private static AccessTools.FieldRef<Turbojet, Vector3>? turbojetNozzle;
            private static AccessTools.FieldRef<Turbojet, float>? turbojetVectoringMax;
            private static AccessTools.FieldRef<Turbojet, bool>? turbojetOperable;
            private static AccessTools.FieldRef<LandingGear, float>? steeringLock;
            private static AccessTools.FieldRef<LandingGear, float>? differentialBrakeFactor;
            private static AccessTools.FieldRef<LandingGear, AeroPart>? gearPart;
            private static AccessTools.FieldRef<LandingGear, float>? compressionForce;
            private static AccessTools.FieldRef<LandingGear, float>? dampingForce;
            private static AccessTools.FieldRef<LandingGear, float>? springRate;
            private static AccessTools.FieldRef<LandingGear, float>? suspensionTravel;
            private static readonly HashSet<string> Failed = new HashSet<string>();

            internal static float SurfaceYawRange(ControlSurface c) => Get(ref yawRange, "ControlSurface.yawRange", () => AccessTools.FieldRefAccess<ControlSurface, float>("yawRange"), c, 0f);
            internal static float SurfaceYawSplit(ControlSurface c) => Get(ref yawSplitFactor, "ControlSurface.yawSplitFactor", () => AccessTools.FieldRefAccess<ControlSurface, float>("yawSplitFactor"), c, 0f);
            internal static float SurfaceMaxSplit(ControlSurface c) => Get(ref maxSplit, "ControlSurface.maxSplit", () => AccessTools.FieldRefAccess<ControlSurface, float>("maxSplit"), c, 0f);
            internal static float SurfaceSplitDrag(ControlSurface c) => Get(ref splitDrag, "ControlSurface.splitDrag", () => AccessTools.FieldRefAccess<ControlSurface, float>("splitDrag"), c, 0f);
            // Live split opening in degrees, copied from the control surface job each physics step.
            internal static float SplitAmount(ControlSurface c) => Get(ref splitAmount, "ControlSurface.splitAmount", () => AccessTools.FieldRefAccess<ControlSurface, float>("splitAmount"), c, 0f);
            internal static UnitPart? SurfacePart(ControlSurface c) => Get(ref attachedSurface, "ControlSurface.attachedSurface", () => AccessTools.FieldRefAccess<ControlSurface, UnitPart>("attachedSurface"), c, null!);
            internal static bool Locked(ControlSurface c) => Get(ref locked, "ControlSurface.locked", () => AccessTools.FieldRefAccess<ControlSurface, bool>("locked"), c, false);
            // The game scales a damaged part's lift by this (0.5 to 1) and sets 0 on detach.
            internal static float WingEffectiveness(AeroPart p) => TriggerMath.Clamp01(Get(ref wingEffectiveness, "AeroPart.wingEffectiveness", () => AccessTools.FieldRefAccess<AeroPart, float>("wingEffectiveness"), p, 1f));
            internal static float RotorYawCollective(RotorShaft r) => Get(ref yawCollective, "RotorShaft.yawCollective", () => AccessTools.FieldRefAccess<RotorShaft, float>("yawCollective"), r, 0f);
            internal static float RotorCondition(RotorShaft r) => TriggerMath.Clamp01(Get(ref rotorCondition, "RotorShaft.condition", () => AccessTools.FieldRefAccess<RotorShaft, float>("condition"), r, 1f));
            internal static float RotorBladeLength(RotorShaft r) => Get(ref bladeLength, "RotorShaft.bladeLength", () => AccessTools.FieldRefAccess<RotorShaft, float>("bladeLength"), r, 0f);
            internal static float RotorNominalPower(RotorShaft r) => Get(ref nominalPower, "RotorShaft.nominalPower", () => AccessTools.FieldRefAccess<RotorShaft, float>("nominalPower"), r, 0f);
            internal static float FanYawCoef(DuctedFan f) => Get(ref yawCoef, "DuctedFan.yawCoef", () => AccessTools.FieldRefAccess<DuctedFan, float>("yawCoef"), f, 0f);
            internal static bool FanInoperable(DuctedFan f) => Get(ref fanInoperable, "DuctedFan.inoperable", () => AccessTools.FieldRefAccess<DuctedFan, bool>("inoperable"), f, false);
            internal static UnitPart? FanPart(DuctedFan f) => Get(ref fanPart, "DuctedFan.unitPart", () => AccessTools.FieldRefAccess<DuctedFan, UnitPart>("unitPart"), f, null!);
            internal static float TurbofanSplit(Turbofan t) => Get(ref turbofanSplit, "Turbofan.splitThrustFactor", () => AccessTools.FieldRefAccess<Turbofan, float>("splitThrustFactor"), t, 0f);
            internal static Vector3 TurbofanVectoring(Turbofan t) => Get(ref turbofanVectoring, "Turbofan.thrustVectoring", () => AccessTools.FieldRefAccess<Turbofan, Vector3>("thrustVectoring"), t, Vector3.zero);
            internal static float TurbofanVectoringMaxSpeed(Turbofan t) => Get(ref turbofanVectoringMax, "Turbofan.thrustVectoringMaxAirspeed", () => AccessTools.FieldRefAccess<Turbofan, float>("thrustVectoringMaxAirspeed"), t, 0f);
            internal static UnitPart? TurbofanPart(Turbofan t) => Get(ref turbofanPart, "Turbofan.part", () => AccessTools.FieldRefAccess<Turbofan, UnitPart>("part"), t, null!);
            internal static float TurbojetSplit(Turbojet t) => Get(ref turbojetSplit, "Turbojet.splitThrustFactor", () => AccessTools.FieldRefAccess<Turbojet, float>("splitThrustFactor"), t, 0f);
            internal static Vector3 TurbojetVectoring(Turbojet t) => Get(ref turbojetVectoring, "Turbojet.thrustVectoring", () => AccessTools.FieldRefAccess<Turbojet, Vector3>("thrustVectoring"), t, Vector3.zero);
            internal static float TurbojetVectoringMaxSpeed(Turbojet t) => Get(ref turbojetVectoringMax, "Turbojet.thrustVectoringMaxAirspeed", () => AccessTools.FieldRefAccess<Turbojet, float>("thrustVectoringMaxAirspeed"), t, 0f);
            internal static float GearSteeringLock(LandingGear g) => Get(ref steeringLock, "LandingGear.steeringLock", () => AccessTools.FieldRefAccess<LandingGear, float>("steeringLock"), g, 0f);
            internal static float GearDifferentialBrake(LandingGear g) => Get(ref differentialBrakeFactor, "LandingGear.differentialBrakeFactor", () => AccessTools.FieldRefAccess<LandingGear, float>("differentialBrakeFactor"), g, 0f);
            internal static UnitPart? GearPart(LandingGear g) => Get(ref gearPart, "LandingGear.attachedPart", () => AccessTools.FieldRefAccess<LandingGear, AeroPart>("attachedPart"), g, null!);
            // Spring plus damping force (N) of the wheel's suspension, set each physics step
            // and reset to 0 when the wheel leaves the ground.
            internal static float WheelForce(LandingGear g)
                => Get(ref compressionForce, "LandingGear.compressionForce", () => AccessTools.FieldRefAccess<LandingGear, float>("compressionForce"), g, 0f)
                + Get(ref dampingForce, "LandingGear.dampingForce", () => AccessTools.FieldRefAccess<LandingGear, float>("dampingForce"), g, 0f);
            internal static float SpringRate(LandingGear g) => Get(ref springRate, "LandingGear.springRate", () => AccessTools.FieldRefAccess<LandingGear, float>("springRate"), g, 0f);
            internal static float SuspensionTravel(LandingGear g) => Get(ref suspensionTravel, "LandingGear.suspensionTravel", () => AccessTools.FieldRefAccess<LandingGear, float>("suspensionTravel"), g, 0f);

            // Live yaw nozzle angle in degrees (Turbofan/Turbojet.nozzleAngles.y).
            internal static float NozzleYaw(MonoBehaviour engine)
            {
                switch (engine)
                {
                    case Turbofan t: return Get(ref turbofanNozzle, "Turbofan.nozzleAngles", () => AccessTools.FieldRefAccess<Turbofan, Vector3>("nozzleAngles"), t, Vector3.zero).y;
                    case Turbojet t: return Get(ref turbojetNozzle, "Turbojet.nozzleAngles", () => AccessTools.FieldRefAccess<Turbojet, Vector3>("nozzleAngles"), t, Vector3.zero).y;
                    default: return 0f;
                }
            }

            // The world-space force (N) the game's aero job computed for this part in the
            // last physics step: lift, drag and buoyancy, the value AeroPart.ApplyJobFields
            // adds to the rigidbody. The jobs are scheduled and completed inside the
            // FixedUpdate loop, so none runs while this reads in LateUpdate. The pointer is
            // read from the part each time, never cached: the game frees it (and sets it to
            // null) on unregister and destroy. Without a force (hasForce NoForce) the stored
            // vector is stale, so it counts as zero.
            internal static bool TryAeroForce(AeroPart part, out Vector3 force)
            {
                force = Vector3.zero;
                var fields = Get(ref aeroJobFields, "AeroPart.JobFields",
                    () => AccessTools.FieldRefAccess<AeroPart, PtrAllocation<AeroPartFields>>("JobFields"), part, default);
                if (!fields.IsCreated || Ptr<AeroPartFields>.JobRunningSafety) return false;
                ref AeroPartFields data = ref fields.Ref();
                if (data.hasForce == JobForceType.NoForce) return true;
                var value = data.force;
                if (!float.IsFinite(value.x) || !float.IsFinite(value.y) || !float.IsFinite(value.z)) return true;
                force = value;
                return true;
            }

            internal static bool EngineOperable(MonoBehaviour engine)
            {
                switch (engine)
                {
                    case Turbofan t: return Get(ref turbofanOperable, "Turbofan.operable", () => AccessTools.FieldRefAccess<Turbofan, bool>("operable"), t, true);
                    case Turbojet t: return Get(ref turbojetOperable, "Turbojet.operable", () => AccessTools.FieldRefAccess<Turbojet, bool>("operable"), t, true);
                    default: return true;
                }
            }

            private static TField Get<TOwner, TField>(ref AccessTools.FieldRef<TOwner, TField>? field, string name,
                Func<AccessTools.FieldRef<TOwner, TField>> create, TOwner owner, TField fallback) where TOwner : class
            {
                if (field == null)
                {
                    if (Failed.Contains(name)) return fallback;
                    try
                    {
                        field = create();
                    }
                    catch (Exception error)
                    {
                        Failed.Add(name);
                        Plugin.Report($"game field {name}", error);
                        return fallback;
                    }
                }
                return field(owner);
            }
        }
    }
}
