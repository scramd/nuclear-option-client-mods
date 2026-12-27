using System.Collections.Generic;
using UnityEngine;

namespace NuclearHold
{
    internal sealed class Rtb
    {
        private readonly Airbase field;
        private readonly Airbase.Runway strip;
        private readonly Approach path;
        private readonly RtbStatus status;
        private float nextCheck;
        internal string Label => status.Label;
        internal string Tab => status.Tab;
        internal string? TakeAlignmentMessage() => status.TakeAlignmentMessage();
        internal float Sink => path.Sink;

        private static bool Friendly(Airbase b) => b != null && !b.disabled &&
            DynamicMap.GetFactionMode(b.CurrentHQ, checkNoFactionBeforeSpectator: true) == FactionMode.Friendly;

        private Rtb(Airbase b, Airbase.Runway runway, Aircraft aircraft)
        {
            field = b;
            strip = runway;
            var saved = b.SavedAirbase;
            status = new RtbStatus(saved != null && !string.IsNullOrEmpty(saved.DisplayName) ? saved.DisplayName : b.name);
            var a = runway.Start.GlobalPosition().AsVector3();
            var z = runway.End.GlobalPosition().AsVector3();
            var p = aircraft.GlobalPosition().AsVector3();
            bool reverse = runway.Reversable && (z - p).sqrMagnitude < (a - p).sqrMagnitude;
            path = new Approach(p.y - (reverse ? z : a).y, reverse);
        }

        internal static Rtb? Select(Aircraft aircraft, Rtb? current)
        {
            var parameters = aircraft.GetAircraftParameters();
            var query = new RunwayQuery {
                RunwayType = RunwayQueryType.Landing,
                MinSize = parameters.verticalLanding ? aircraft.definition.length : parameters.takeoffDistance,
                LandingSpeed = parameters.verticalLanding ? 0 : parameters.landingSpeed,
                TailHook = aircraft.weaponManager.HasTailHook()
            };
            var choices = new List<(Airbase field, Airbase.Runway runway, float distance)>();
            var p = aircraft.GlobalPosition().AsVector3();
            foreach (var b in FactionRegistry.airbaseLookup.Values)
            {
                if (!Friendly(b) || b.runways == null) continue;
                foreach (var r in b.runways)
                {
                    if (r == null || !r.Landing || r.Start == null || r.End == null || !r.IsSuitable(query)) continue;
                    var a = r.Start.GlobalPosition().AsVector3();
                    var z = r.End.GlobalPosition().AsVector3();
                    if ((z - a).sqrMagnitude < 1) continue;
                    choices.Add((b, r, ((a + z) * .5f - p).sqrMagnitude));
                }
            }
            if (choices.Count == 0) return null;
            choices.Sort((x, y) => x.distance.CompareTo(y.distance));
            int index = choices.FindIndex(c => c.runway == current?.strip);
            var choice = choices[(index + 1) % choices.Count];
            return new Rtb(choice.field, choice.runway, aircraft);
        }

        internal bool Update(Aircraft aircraft, Settings settings)
        {
            if (field == null || strip.Start == null || strip.End == null || !strip.Landing) return false;
            if (Time.time >= nextCheck)
            {
                if (!Friendly(field)) return false;
                nextCheck = Time.time + 1;
            }
            var start = strip.Start.GlobalPosition().AsVector3();
            var end = strip.End.GlobalPosition().AsVector3();
            bool reversed = path.Reverse;
            if (reversed) (start, end) = (end, start);
            var axis = Vector3.ProjectOnPlane(end - start, Vector3.up);
            var along = axis.normalized;
            var position = aircraft.GlobalPosition().AsVector3();
            var delta = position - start;
            float distance = -Vector3.Dot(delta, along);
            var v = Vector3.ProjectOnPlane(aircraft.rb.linearVelocity, Vector3.up);
            bool announced = path.Takeover;
            path.Guide(distance, Vector3.Dot(delta, Vector3.Cross(Vector3.up, along)),
                Vector3.Dot(v, along), v.magnitude, delta.y - aircraft.definition.spawnOffset.y,
                axis.magnitude, strip.Reversable, settings.ClimbRateLimit.Value);
            if (path.Reverse != reversed)
            {
                along = -along;
                distance = -distance - axis.magnitude;
                (start, end) = (end, start);
            }
            float elevation = Mathf.Lerp(start.y, end.y, -distance / axis.magnitude);
            float heading = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
            Hold.Navigate(heading + path.CourseOffset,
                elevation + aircraft.definition.spawnOffset.y + path.Height);
            int range = Mathf.RoundToInt(Vector3.ProjectOnPlane(position - start, Vector3.up).magnitude / 100);
            int number = Mathf.RoundToInt(Mathf.Repeat(heading, 360) / 10);
            status.Update(path.Phase, number == 0 ? 36 : number, range);
            if (!announced && path.Takeover) Cue.Final();
            return true;
        }
    }
}
