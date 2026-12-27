using System.Collections.Generic;
using UnityEngine;

namespace NuclearInfantry
{
    // Local to a stationary scene root, so a floating-origin shift moves the whole route
    // but settling suspension and rotor vibration don't drag a kneeling soldier around.
    internal sealed partial class Route
    {
        private readonly struct Point
        {
            internal readonly Vector3 Position;
            internal readonly float Time;
            internal Point(Vector3 position, float time)
            { Position = position; Time = time; }
        }

        private readonly Transform frame;
        private readonly List<Point> points = new List<Point>(32);
        private Point Last => points[points.Count - 1];
        internal float Duration => Last.Time + Stride.ExtraTime;
        private readonly Vector3 seated;
        private readonly float seatYaw;
        private readonly float postYaw, watch;
        private readonly float outside, lip, pavement, returnYaw, pivot;
        private readonly bool stairs;
        internal readonly RunCycle Cycle;
        internal readonly int Lead;

        internal Route(Transform frame, Cabin bay, Passengers.Seat[] seats, int index, bool both, RunCycle cycle)
        {
            this.frame = frame;
            Cycle = cycle;
            int side = Drill.Side(index), pair = Drill.Pair(index);
            int pairs = seats.Length / 2;
            var (x, z, facing) = Drill.Post(index, pairs, bay.Rear, both);
            var goal = new Vector3(x, 0f, z);
            var cabin = bay.Troops.transform;
            Vector3 Local(Vector3 p) => frame.InverseTransformPoint(cabin.TransformPoint(p));

            var origin = seats[index].Origin;
            seatYaw = seats[index].Yaw;
            seated = Local(origin);
            if (bay.Rear)
            {
                // Inward-facing benches with a central aisle. The aft pair clears it first.
                // The boots in the seated mesh are tucked into the footwell.
                // The walkable deck between the benches is higher.
                points.Add(new Point(Local(new Vector3(side * .315f, origin.y + .094f, origin.z - .15f)), 0f));
                Add(frame.InverseTransformPoint(bay.RampPoint(side, 0f)), 1.76f);
                outside = Last.Time;
                Add(frame.InverseTransformPoint(bay.RampPoint(side, 1f)), 2.66f);
                lip = Last.Time;
                Ground(new Vector3(side * .48f, 0f, Last.Position.z - .33f), 2.45f);
                pavement = Last.Time;
                // Clear the ramp before bending out. Split the two curves on
                // the flank so the outer pair can turn without cutting the corner.
                float flank = pairs == 1 ? 0f : 1f - (float)pair / (pairs - 1);
                if (flank > .5f)
                {
                    var elbow = new Vector3(side * 2.25f, 0f, -9.47f + 1.18f * flank);
                    var bend = new Vector3(side * .91f, 0f, -8.71f);
                    Curve(bend, elbow, 2.26f);
                    Curve(elbow + (elbow - bend) * 1.08f, goal, 2.73f);
                }
                else Curve(new Vector3(side * (.82f + flank), 0f, -9.45f), goal, 2.41f);
            }
            else
            {
                // Back-to-back rows. Clear the outboard seats before bringing the inner pair through.
                stairs = true;
                int seatDirection = seatYaw == 0f ? 1 : -1;
                float aisle = origin.z + seatDirection * .32f;
                points.Add(new Point(Local(new Vector3(origin.x + side * .18f, origin.y, aisle)), 0f));
                Add(Local(new Vector3(side * 1.19f, origin.y, aisle)), 1.72f);
                outside = Last.Time;
                // The two treads fold down outside the cabin sill.
                Add(Local(new Vector3(side * 1.405f, -.16f, aisle)), .91f);
                Add(Local(new Vector3(side * 1.62f, -.38f, aisle)), .83f);
                Ground(new Vector3(side * 1.94f, 0f, Last.Position.z), 1.02f);
                pavement = Last.Time;
                float turn = pair == pairs - 1 ? 2.98f : 3.78f;
                Curve(new Vector3(side * turn, 0f, Last.Position.z), goal, 2.72f);
            }

            // Kneel slightly side-on. The rifle covers the assigned sector
            // while the trailing leg is already open towards the way back.
            returnYaw = Heading(Direction(Last.Time, true));
            float reverse = Mathf.DeltaAngle(facing, returnYaw);
            watch = -Mathf.Clamp(.17f * reverse, -27f, 27f);
            postYaw = facing - watch;
            pivot = reverse + watch;
            Lead = pivot < 0f ? 1 : -1;
            stride = new Stride(Duration, (stairs ? pavement : outside) + Stride.Start * .5f,
                cycle.Period, index, lip, pavement);
            outbound = Contacts(false);
            inbound = Contacts(true);
        }

        private bool blocked;
        internal bool HasGround { get; private set; }

        private void Add(Vector3 position, float speed)
        {
            float distance = Vector3.Distance(position, Last.Position);
            if (distance > .001f)
                points.Add(new Point(position, Last.Time + distance / speed));
        }

        // Test a short section at a time. Stop on the last walkable spot before a wall,
        // a drop, or the water's edge instead of following a vertical ray onto a roof.
        private void Ground(Vector3 next, float speed)
        {
            if (blocked) return;
            Vector3 old = frame.TransformPoint(Last.Position);
            next.y = Last.Position.y;
            var probe = frame.TransformPoint(next);
            if (!Physics.Raycast(probe + Vector3.up, Vector3.down, out var hit, 2.3f,
                    PhysicsLayers.RadarAltSources, QueryTriggerInteraction.Ignore) ||
                hit.collider.gameObject.layer == PhysicsLayers.Water || hit.normal.y < .69f ||
                Mathf.Abs(hit.point.y - old.y) > (HasGround ? .56f : 1.1f))
            {
                blocked = true;
                return;
            }
            Vector3 step = hit.point - old;
            if (HasGround && Physics.CapsuleCast(old + Vector3.up * .39f, old + Vector3.up * 1.43f,
                    .22f, step.normalized, step.magnitude, PhysicsLayers.StaticsMask | PhysicsLayers.DefaultMask,
                    QueryTriggerInteraction.Ignore))
            {
                blocked = true;
                return;
            }
            Add(frame.InverseTransformPoint(hit.point), speed);
            HasGround = true;
        }

        // Ground-test the curve itself. Interpolating between sparse accepted
        // waypoints could cut through an obstacle on the inside of a bend.
        private void Curve(Vector3 control, Vector3 goal, float speed)
        {
            Vector3 from = Last.Position;
            control.y = goal.y = from.y;
            float length = Vector3.Distance(from, control) + Vector3.Distance(control, goal);
            int steps = Mathf.CeilToInt(length / .41f);
            for (int i = 1; i <= steps && !blocked; i++)
            {
                float t = (float)i / steps;
                var next = Vector3.Lerp(Vector3.Lerp(from, control, t), Vector3.Lerp(control, goal, t), t);
                float pace = stairs ? Mathf.Lerp(1.25f, speed, Vector3.Distance(from, next) / 1.55f) : speed;
                Ground(next, pace);
            }
        }

        private Vector3 Sample(float t)
        {
            int lo = 0, hi = points.Count - 1;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (points[mid].Time < t) lo = mid;
                else hi = mid;
            }
            var a = points[lo];
            var b = points[hi];
            return Vector3.Lerp(a.Position, b.Position, Mathf.InverseLerp(a.Time, b.Time, t));
        }

        private Vector3 Direction(float time, bool inbound)
        {
            var tangent = Sample(time + .19f) - Sample(time - .19f);
            return inbound ? -tangent : tangent;
        }

        private static float Heading(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        internal readonly struct Body
        {
            internal readonly Vector3 Position;
            internal readonly Quaternion Facing;
            internal readonly float Duck, Slope, Bank, Shoulders, Look, ToAisle, Beat, Phase;

            internal Body(Vector3 position, float yaw, float duck, float slope, float bank,
                float shoulders, float look, float toAisle, float beat, float phase)
            {
                Position = position;
                Facing = Quaternion.Euler(0f, yaw, 0f);
                Duck = duck;
                Slope = slope;
                Bank = bank;
                Shoulders = shoulders;
                Look = look;
                ToAisle = toAisle;
                Beat = beat;
                Phase = phase;
            }
        }

        internal Body Place(Movement motion)
        {
            float t = Stride.RouteTime(motion.Along, Duration);
            var point = Sample(t);
            var tangent = Direction(t, motion.Inbound);
            float yaw = Heading(tangent);
            float ahead = Mathf.Clamp(t + (motion.Inbound ? -.28f : .28f), 0f, Last.Time);
            float turn = Mathf.DeltaAngle(yaw, Heading(Direction(ahead, motion.Inbound)));
            float bank = Mathf.Clamp(turn * .34f, -10f, 10f) * motion.Run;
            float aisle = yaw;
            yaw = Mathf.LerpAngle(yaw, seatYaw, Drill.Smooth(motion.Seated / .82f));
            float toAisle = Mathf.DeltaAngle(yaw, aisle);

            float look = watch * motion.Kneeling;
            float shoulders = look * .72f;
            if (motion.Recover < 1f)
            {
                // Check the route over the inside shoulder. Shift off the
                // kneeling leg in an arc around the planted front boot.
                float tTurn = motion.Recover;
                float hips = Drill.Smooth((tTurn - .11f) / .81f);
                float chest = Drill.Smooth((tTurn - .05f) / .775f);
                float eyes = Drill.Smooth(tTurn / .69f);
                look = watch * (1f - eyes) + pivot * (eyes - hips);
                shoulders = .72f * watch * (1f - chest) + pivot * (chest - hips);
                yaw = postYaw + hips * (pivot + Mathf.DeltaAngle(returnYaw, yaw));
                float load = Drill.Smooth(tTurn / .245f) * (1f - Drill.Smooth((tTurn - .245f) / .39f));
                float arc = Drill.Smooth((tTurn - .085f) / .55f) * (1f - Drill.Smooth((tTurn - .635f) / .365f));
                point += Quaternion.Euler(0, postYaw, 0) * new Vector3(Lead * .052f, 0f, .142f) * load;
                point += Quaternion.Euler(0, returnYaw, 0) * new Vector3(Lead * .103f, 0f, .129f) * arc;
            }
            else if (!motion.Inbound)
            {
                // Step into the firing direction while braking, before lowering the knee.
                yaw = Mathf.LerpAngle(yaw, postYaw, Drill.Smooth(1f - (Duration - motion.Along) / .61f));
            }
            // Let the legs handle the slope. Only the doorway limits headroom.
            float duck = 1f - Drill.Smooth((t - outside) / .52f);
            if (stairs) duck = Mathf.Max(duck, 1f - Drill.Smooth((t - pavement + .08f) / .4f));
            float slope = Mathf.Clamp01(6f * Mathf.Abs(tangent.normalized.y)) * (1f - duck);
            float beat = stride.Beat(motion.Along);
            if (motion.Inbound) beat = stride.Steps - beat;
            float phase = beat * .5f + (FirstFoot(motion.Inbound) < 0 ? .5f : 0f);
            return new Body(Vector3.Lerp(point, seated, motion.Seated), yaw, duck, slope, bank,
                shoulders, look, toAisle, beat, phase);
        }
    }
}
