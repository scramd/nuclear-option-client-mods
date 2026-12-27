using System;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnityEngine.Mathf;

namespace NuclearInfantry
{
    // Use the pilot's running rhythm, without changing the pilot, instantiating
    // a character or putting a copy of the game's animation in the plugin.
    internal sealed class RunCycle
    {
        private const int Samples = 64;
        private readonly Vector4[] swing = new Vector4[Samples + 1];
        internal readonly float Period;
        private static RunCycle? current;

        internal static void Clear() => current = null;

        internal static RunCycle For(Aircraft aircraft)
        {
            if (current != null) return current;
            foreach (var pilot in aircraft.pilots)
            {
                if (pilot == null) continue;
                var animator = pilot.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.runtimeAnimatorController == null) continue;
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (clip == null || clip.name != "run" || clip.length < .5f || clip.length > .95f) continue;
                    var rig = animator.transform.Find("pilot_armature");
                    if (rig == null) continue;
                    try { return current = new RunCycle(rig, animator.avatar, clip); }
                    catch (Exception error)
                    {
                        Plugin.Log.LogWarning($"Pilot stride unavailable, using foot placements alone. {error.Message}");
                        return current = new RunCycle();
                    }
                }
            }
            return current = new RunCycle();
        }

        // Sample only empty transforms, once. Keep the vertical motion, shoulder
        // counter-swing and foot recovery. The planted leg always belongs to the route.
        private RunCycle(Transform source, Avatar avatar, AnimationClip clip)
        {
            Period = clip.length;
            var root = new GameObject("NuclearInfantry timing");
            try
            {
                var joints = Joints(source, root.transform).GetComponentsInChildren<Transform>();
                Transform FindJoint(string name) => Array.Find(joints, t => t.name == name);
                var hip = FindJoint("pelvis");
                var foot = FindJoint("foot_R");
                var toe = FindJoint("foot_R_end");
                var left = FindJoint("upperarm_L");
                var right = FindJoint("upperarm_R");
                root.AddComponent<Animator>().avatar = avatar;
                for (int i = 0; i < Samples; i++)
                {
                    // In PilotController.run the right ankle passes under the hip
                    // nine frames into the 21-frame loop.
                    clip.SampleAnimation(root, Repeat(9f / 21f + (float)i / Samples, 1f) * Period);
                    var ankle = foot.position - hip.position;
                    var boot = toe.position - foot.position;
                    swing[i] = new Vector4(hip.position.y, right.position.z - left.position.z,
                        ankle.y, Atan2(-boot.y, boot.z) * Rad2Deg);
                }
                swing[Samples] = swing[0];
            }
            finally { Object.Destroy(root); }
        }

        private static Transform Joints(Transform source, Transform parent)
        {
            var joint = new GameObject(source.name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = source.localPosition;
            joint.localRotation = source.localRotation;
            joint.localScale = source.localScale;
            foreach (Transform child in source) Joints(child, joint);
            return joint;
        }

        private RunCycle()
        {
            Period = .70f;
            for (int i = 0; i <= Samples; i++)
            {
                float phase = (float)i / Samples;
                float lift = Drill.Smooth((phase - .16f) / .24f) * (1f - Drill.Smooth((phase - .46f) / .35f));
                swing[i] = new Vector4(.024f - .021f * Cos(phase * 4f * PI), .05f * Cos((phase + .18f) * 2f * PI),
                    -.79f + .38f * lift, 95f * lift);
            }
        }

        private Vector4 Sample(float phase)
        {
            float t = Repeat(phase, 1f) * Samples;
            int n = Min(Samples - 1, (int)t);
            return Vector4.LerpUnclamped(swing[n], swing[n + 1], t - n);
        }

        internal void Body(float phase, out float rise, out float shoulder)
        {
            var pose = Sample(phase);
            // Even out the two contacts and soften the sampled clip's
            // keyframe corners without changing the timing of the footfalls.
            rise = .5f * (pose.x + Sample(phase + .5f).x) - .024f;
            shoulder = Clamp(pose.y * 19f, -1f, 1f);
        }

        internal void Boot(Footstep step, float pace, out float pitch, out float height, out float roll)
        {
            float swingTime = step.Swing;
            float push = step.Push * (1f - Drill.Smooth(swingTime / .5f));
            float land = step.Land + Drill.Smooth((swingTime - .74f) / .18f);
            float contact = 44f * push - 5f * land;
            float recovery = Drill.Smooth(swingTime / .19f) * Drill.Smooth((1f - swingTime) / .16f);
            var airborne = Sample(.19f + .664f * swingTime);
            // The first short step and the walk between benches clear the floor
            // with a small toe roll. Only use the full heel recovery at a jog.
            float jog = step.From < 0 ? 0f : Drill.Smooth((pace - .15f) / .85f);
            // Recover the heel behind the body. Level the toe and let the
            // knee drop as the boot passes under the hip.
            float pass = Drill.Smooth((swingTime - .23f) / .47f);
            float runPitch = Lerp(contact, Clamp(airborne.w * (.60f - .23f * pass), -5f, 60f), recovery);
            pitch = Lerp(27f * push - 4f * land, runPitch, jog);
            height = Footstep.Sole(pitch, out roll);
            roll *= 1f - Drill.Smooth(swingTime / .5f);
            float arc = 4f * swingTime * (1f - swingTime);
            float lift = Clamp01((airborne.z + .79f) * 2.45f);
            height += Lerp(.054f * arc * arc, (.029f + (.098f - .060f * pass) * lift) * recovery, jog);
        }
    }
}
