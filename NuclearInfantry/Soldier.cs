using UnityEngine;
using static UnityEngine.Mathf;

namespace NuclearInfantry
{
    // Pose one occupied seat. Every transform maps the game's seated bind pose back
    // into the same bay. No separate character, mesh, material or gameplay unit.
    internal sealed class Soldier
    {
        private readonly Route route;
        private readonly Passengers.Seat seat;
        private readonly Matrix4x4[] bones;
        private readonly int first, lead;
        private readonly float offset;
        private Matrix4x4 root;
        private float standing;

        internal Soldier(Passengers.Seat seat, Route route, Matrix4x4[] bones, int index, bool rear)
        {
            this.seat = seat;
            this.route = route;
            this.bones = bones;
            first = index * (int)Bone.Count;
            offset = index * 2.37f + (rear ? 1.44f : 0f);
            lead = route.Lead;
        }

        private void Pose(Bone bone, Vector3 bind, Vector3 target, Quaternion rotation)
        {
            bones[first + (int)bone] = root * Matrix4x4.TRS(target - rotation * bind, rotation, Vector3.one) * seat.ToLocal;
        }

        // Two-link inverse kinematics. The pole keeps the knee/elbow bending on the
        // right side of the line to a planted boot or the grip on the actual rifle.
        private static Vector3 Joint(Vector3 a, Vector3 b, Vector3 pole, float length)
        {
            var half = (b - a) * .5f;
            float bend = Sqrt(Max(.0001f, length * length - half.sqrMagnitude));
            return a + half + Vector3.ProjectOnPlane(pole, half).normalized * bend;
        }

        private void Limb(Bone bone, Vector3 start, Vector3 end, Vector3 a, Vector3 b)
        {
            var rotation = Quaternion.FromToRotation(end - start, b - a);
            // Centre the rigid segment so that differences in reach are shared by both joints.
            Pose(bone, (start + end) * .5f, (a + b) * .5f, rotation);
        }

        // Change sectors in short glances with a pause to observe. The head
        // checks the next sector a little before the arms take up the aim.
        private float Scan(float time)
        {
            float t = time * (.49f + .06f * Sin(offset)) + offset;
            float sector = Floor(t);
            return 15f * Lerp(Sin(sector * 2.48f + offset), Sin((sector + 1f) * 2.48f + offset),
                Drill.Smooth((t - sector) / .34f));
        }

        internal void Animate(Matrix4x4 frameToBay, float age, Movement motion)
        {
            if (motion.Seated >= 1f)
            {
                for (int i = first; i < first + (int)Bone.Count; i++) bones[i] = Matrix4x4.identity;
                return;
            }
            standing = 1f - motion.Seated;
            var body = route.Place(motion);
            root = frameToBay * Matrix4x4.TRS(body.Position, body.Facing, Vector3.one);
            float run = motion.Run, low = motion.Kneeling, duck = body.Duck;
            route.Cycle.Body(body.Phase, out var rise, out var swing);
            float roll = Cos((body.Phase - .012f) * PI * 2f) * run;
            float twist = Cos((body.Phase + .115f) * PI * 2f) * run;
            float breath = Sin(age * 2.35f + offset);
            float scan = Scan(age) * low;

            // Accept the weight over the supporting boot. The cabin ceiling limits
            // vertical travel. Lead with the eyes and settle the rifle last.
            float height = .834f - .119f * duck + run * (rise * (1.04f - .90f * duck) - .012f);
            height -= body.Slope * (motion.Inbound ? .033f : .042f);
            float transfer = Sin(PI * (motion.Inbound ? motion.Recover : motion.Lower));
            var hips = new Vector3(.018f * roll + .041f * lead * low - .0025f * body.Bank,
                Lerp(height, .455f, low) - .026f * transfer, -.016f * low + .026f * transfer);
            var hipRotation = Quaternion.Euler(0, -6.5f * twist - 4f * lead * low, 2.2f * roll);
            var seatedHip = new Vector3(0f, .512f, -.031f);
            hips = Vector3.Lerp(seatedHip, hips, standing);
            hipRotation = Quaternion.Slerp(Quaternion.identity, hipRotation, standing);
            var leftFoot = route.Boot(body, motion, -1, out var leftBoot);
            var rightFoot = route.Boot(body, motion, 1, out var rightBoot);
            var hipOffset = hipRotation * new Vector3(.107f, 0f, 0f);

            // Soften the last few centimetres of extension. A straight knee
            // would pop backwards as a planted foot passes the limit of reach.
            float ceiling = Min(Reach(leftFoot + hipOffset), Reach(rightFoot - hipOffset));
            float blend = Max(0f, .038f - Abs(hips.y - ceiling));
            hips.y = Min(hips.y, ceiling) - blend * blend / (.038f * 4f);
            Pose(Bone.Hips, seatedHip, hips, hipRotation);

            // Keep the torso tall through the jog. The legs absorb the
            // grade and shorten under the roof, with room for a small nod.
            float lean = 1.6f + 4f * duck + 4f * run + 10f * low + breath * .44f
                + 14f * Sin(standing * PI) + 6f * transfer;
            float counter = 6.7f * swing * run + .54f * body.Bank;
            var torso = Quaternion.Euler(lean - 20f * rise * run, scan * .66f + counter + body.Shoulders, -2f * roll - body.Bank);
            var chest = hips + Vector3.up * (.006f * breath * low);
            var jacket = Quaternion.SlerpUnclamped(Quaternion.identity, torso, standing);
            Pose(Bone.Chest, seatedHip, chest, jacket);
            var neck = Passengers.Seat.Neck;
            var look = Quaternion.Euler(3.2f + lean * .22f + 1.7f * Sin(age * 1.21f + offset),
                (Scan(age + .21f) * 1.25f - 5f) * low + 3f * Sin(age * 2f + offset) + body.Bank * 1.18f + body.Look,
                -3f * low - body.Bank * .36f) * Quaternion.Euler(0f, -seat.HeadYaw, 0f);
            Pose(Bone.Head, neck, chest + jacket * (neck - seatedHip) - Vector3.up * (.15f * rise * run),
                Quaternion.Slerp(Quaternion.identity, look, standing));

            // The stock rides in the shoulder pocket. The muzzle trails the
            // shoulders through each stride and drops as the soldier stands.
            float follow = Sin((body.Phase - .09f) * PI * 2f) * run;
            var stock = chest + torso * new Vector3(.132f - .021f * twist,
                .46f + .065f * low - .023f * run + .016f * follow, .085f + .019f * run - .037f * twist);
            float pitch = Lerp(25f - 6f * run + 8f * duck + 3.1f * follow - 70f * rise * run, 1.3f + breath, low) + 4f * transfer;
            float carry = Lerp(-38f + Sin(offset) * 4f - 5f * duck, -8f, low);
            var aim = Quaternion.Euler(pitch, scan * .91f + carry + counter * .63f + body.Shoulders + 2.5f * follow,
                -10f * (1f - low) - .6f * body.Bank + 3.5f * twist);
            Carry(body.ToAisle, ref stock, ref aim);
            float reach = Drill.Smooth(standing / .55f);

            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0;
                Bone arm = left ? Bone.LeftUpper : Bone.RightUpper;
                var socket = new Vector3(side * .193f, .987f, left ? .037f : -.035f);
                var sleeve = left ? new Vector3(-.233f, .741f, .064f) : new Vector3(.224f, .742f, -.008f);
                var glove = left ? new Vector3(-.154f, .601f, .361f) : new Vector3(.12f, .616f, .319f);
                var shoulder = chest + jacket * (socket - seatedHip);
                var grip = stock + aim * (left ? new Vector3(-.019f, -.056f, .524f)
                                              : new Vector3(.015f, -.101f, .236f));
                grip = Vector3.LerpUnclamped(glove, grip, reach);
                var elbow = Vector3.LerpUnclamped(sleeve, Joint(shoulder, grip, new Vector3(side * .65f, -1f, -.26f), .312f), reach);
                Limb(arm, socket, sleeve, shoulder, elbow);
                Limb(arm + 1, sleeve, glove, elbow, grip);
                // The wrist and hand share the same interpolated grip as the arm.
                var hand = aim * Quaternion.Euler(left ? -17f : 15f, 0f, side * 67f);
                Pose(arm + 2, glove, grip, Quaternion.SlerpUnclamped(Quaternion.identity, hand, reach));
                Leg(side, hips + side * hipOffset, low, left ? leftFoot : rightFoot, left ? leftBoot : rightBoot);
            }
        }

        private void Carry(float toAisle, ref Vector3 stock, ref Quaternion aim)
        {
            var bind = new Vector3(.024f, .014f, .28f);
            var upright = Quaternion.Euler(86f, 0f, 0f);
            var rifle = aim * upright;
            if (standing < 1f)
            {
                // Lift about the handguard and turn into the aisle before lowering
                // the barrel. Pivoting at the butt sweeps through the opposite bench.
                var hold = Vector3.up * .39f;
                var center = Vector3.LerpUnclamped(bind + hold, stock + rifle * hold, standing);
                center += new Vector3(0f, .115f, -.07f) * Sin(standing * PI);
                float tilt = standing * (.36f + .64f * standing);
                rifle = Quaternion.Euler(0f, toAisle * Drill.Smooth(standing / .32f), 0f)
                    * Quaternion.SlerpUnclamped(Quaternion.identity, rifle, tilt);
                stock = center - rifle * hold;
                aim = rifle * Quaternion.Inverse(upright);
            }
            Pose(Bone.Rifle, bind, stock, rifle);
        }

        // The two segments measured on the seated mesh total 0.768 m.
        private static float Reach(Vector3 ankle)
            => ankle.y + Sqrt(Max(0f, .762f * .762f - ankle.x * ankle.x - ankle.z * ankle.z));

        private void Leg(int side, Vector3 hip, float low, Vector3 foot, Quaternion bootAngle)
        {
            bool back = side != lead;
            var pole = new Vector3(side * Lerp(.09f, back ? -.10f : .14f, low), 0f, 1f);
            var thigh = side < 0 ? Bone.LeftThigh : Bone.RightThigh;
            var seatedHip = new Vector3(side * .107f, .512f, -.031f);
            var seatedKnee = new Vector3(side * .163f, .508f, .324f);
            var boot = new Vector3(side * .166f, .102f, .274f);
            // The shin is longer than the thigh in the seated game mesh. Use the
            // two measured lengths to keep the knee together through the stride.
            float upper = (seatedKnee - seatedHip).sqrMagnitude;
            float lower = (boot - seatedKnee).sqrMagnitude;
            Vector3 axis = foot - hip;
            float along = .5f + .5f * (upper - lower) / axis.sqrMagnitude;
            float bend = Sqrt(Max(.0001f, upper - along * along * axis.sqrMagnitude));
            var knee = hip + along * axis + Vector3.ProjectOnPlane(pole, axis).normalized * bend;
            Limb(thigh, seatedHip, seatedKnee, hip, knee);
            Limb(thigh + 1, seatedKnee, boot, knee, foot);
            Pose(thigh + 2, boot, foot, bootAngle);
        }
    }
}
