using UnityEngine;
using static UnityEngine.Mathf;

namespace NuclearInfantry
{
    internal sealed partial class Route
    {
        private readonly Stride stride;
        private readonly Contact[] outbound, inbound;

        // A contact marks the ground below the ankle. Keep it in the stationary
        // frame, including through turns and the first and last double support.
        private readonly struct Contact
        {
            internal readonly Vector3 Point;
            internal readonly Quaternion Facing;

            internal Contact(Vector3 point, Quaternion facing) { Point = point; Facing = facing; }

            internal Contact Offset(float x, float z, float yaw)
                => new Contact(Point + Facing * new Vector3(x, 0f, z), Facing * Quaternion.Euler(0f, yaw, 0f));

            internal static Contact Step(Contact a, Contact b, float t)
            {
                float w = Drill.Smooth(t);
                return new Contact(Vector3.Lerp(a.Point, b.Point, w), Quaternion.Slerp(a.Facing, b.Facing, w));
            }
        }

        private int FirstFoot(bool back) => !back && stride.Steps % 2 == 0 ? Lead : -Lead;

        private Contact Post(float yaw) => new Contact(Last.Position, Quaternion.Euler(0f, yaw, 0f));

        private Contact[] Contacts(bool back)
        {
            var result = new Contact[stride.Steps + 2];
            int first = FirstFoot(back);
            for (int k = -1; k <= stride.Steps; k++)
            {
                int side = k % 2 == 0 ? first : -first;
                int fromSeat = back ? stride.Steps - k : k;
                int fromPost = back ? k : stride.Steps - k;
                result[k + 1] = fromPost <= (back ? 0 : 1)
                    ? Stance(side, fromPost, back)
                    : Footprint(side, fromSeat, back);
            }
            return result;
        }

        private Contact Stance(int side, int step, bool back)
        {
            if (back)
            {
                // Step open with the kneeling leg. The forward boot pivots
                // where it was and becomes the first swing.
                return step == 0
                    ? Post(returnYaw).Offset(side * .117f, .212f, -.28f * pivot)
                    : outbound[stride.Steps + 1].Offset(0f, 0f, .24f * pivot);
            }
            if (step == 0) return Post(postYaw).Offset(side * .161f, .273f, side * 8f);

            // Set the braking foot down along the approach so the legs
            // don't cross when turning to cover the assigned sector.
            float angle = LerpAngle(returnYaw + 180f, postYaw, .30f);
            return Post(angle).Offset(side * .145f, -.228f, side * 6f);
        }

        private Contact Footprint(int side, int fromSeat, bool back)
        {
            float t = Stride.RouteTime(stride.Time(Max(0, fromSeat)), Duration);
            // On a shortened route, place a step at the closest solid edge.
            if (!stairs && t > lip && t < pavement)
                t = t - lip < pavement - t ? lip : pavement;
            var point = Sample(t);
            var direction = Direction(t, back);
            if (!stairs && t >= outside && t <= lip)
            {
                direction = Sample(lip) - Sample(outside);
                if (back) direction = -direction;
                point.y += .009f; // tread ribs
            }
            else if (stairs || t <= outside || Abs(point.y - Sample(t + .042f).y) < .001f)
                direction.y = 0f;
            var center = new Contact(point, Quaternion.LookRotation(direction));
            if (back && fromSeat == stride.Steps - 1)
                return center.Offset(side * .157f, .218f, side * 8f);
            if (fromSeat <= 0)
                return center.Offset(side * .119f, fromSeat == 0 ? .026f : -.092f, side * 5f);

            // Place the foot slightly uphill, starting one step before
            // climbing the ramp, to balance the reach of the two legs.
            float fore = -.033f + Clamp(direction.normalized.y * .323f, -.056f, .086f);
            if (!stairs && back) fore = Max(fore, .047f - .08f * Drill.Smooth((t - pavement) / .24f));
            return center.Offset(side * .083f, fore, side * 3f);
        }

        // The last outbound print stays under the raised knee. On recall
        // the trailing boot comes under the hip and takes the first step's load.
        private Contact Guard(Movement m, int side, out float pitch, out float lift)
        {
            bool lead = side == Lead;
            var stand = outbound[stride.Steps + (lead ? 1 : 0)];
            var knee = Post(postYaw).Offset(side * .146f, -.473f, side * 9f);
            float retract = Clamp01((m.Lower - .035f) / .64f);
            pitch = lead ? 0f : 67f * Drill.Smooth(retract);
            lift = 0f;
            if (!m.Inbound)
            {
                if (lead) return stand;
                lift = .061f * Sin(PI * retract);
                return Contact.Step(stand, knee, retract);
            }

            float push = m.Recover * (Drill.Turn / Drill.PushOff);
            if (lead) return Contact.Step(stand, inbound[0], Clamp01((push - .41f) / .59f));
            float open = Clamp01((push - .27f) / .73f);
            pitch *= 1f - Drill.Smooth(open);
            lift = .052f * Sin(PI * open);
            return Contact.Step(knee, inbound[1], open);
        }

        internal Vector3 Boot(Body body, Movement m, int side, out Quaternion rotation)
        {
            float pitch, height, roll;
            Contact print;
            if (m.Lower > 0f && (!m.Inbound || m.Recover < Drill.PushOff / Drill.Turn))
            {
                print = Guard(m, side, out pitch, out var lift);
                height = Footstep.Sole(pitch, out _) + lift;
                roll = 0f;
            }
            else
            {
                var contacts = m.Inbound ? inbound : outbound;
                var step = new Footstep(stride, body.Beat, side == FirstFoot(m.Inbound), m.Inbound);
                print = contacts[step.From + 1];
                if (step.Swing > 0f) print = Contact.Step(print, contacts[step.From + 3], step.Swing);
                Cycle.Boot(step, m.Run * (1f - .8f * body.Duck), out pitch, out height, out roll);
                if (m.Inbound && step.From < 0)
                {
                    float pass = Sin(PI * step.Swing);
                    print = print.Offset(Lead * .062f * pass * pass, 0f, 0f);
                    height += .038f * pass * pass;
                }
            }

            var ankle = print.Point + print.Facing * new Vector3(0f, height, roll);
            var boot = print.Facing * Quaternion.Euler(pitch, 0f, 0f);
            if (m.Seated > 0f)
            {
                // Step out from the original footwell in two beats.
                bool first = side == FirstFoot(m.Inbound);
                float t = Clamp01((1f - m.Seated - (first ? .06f : .45f)) / .49f);
                var resting = Quaternion.Euler(0f, seatYaw, 0f);
                var start = seated + resting * new Vector3(side * .166f, .102f, .274f);
                ankle = Vector3.Lerp(start, ankle, Drill.Smooth(t)) + Vector3.up * (.048f * Sin(PI * t));
                boot = Quaternion.Slerp(resting, boot, Drill.Smooth(t));
            }
            var local = Quaternion.Inverse(body.Facing);
            rotation = local * boot;
            return local * (ankle - body.Position);
        }
    }
}
