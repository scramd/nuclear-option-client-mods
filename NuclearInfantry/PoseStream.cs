using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NuclearInfantry
{
    internal enum Bone
    {
        None, Hips, Chest, Head, Rifle, LeftUpper, LeftForearm, LeftHand, RightUpper, RightForearm,
        RightHand, LeftThigh, LeftShin, LeftFoot, RightThigh, RightShin, RightFoot, Count
    }

    // Bind in the local coordinates of a seated passenger. Blend only at joints.
    internal readonly struct Binding
    {
        internal readonly int A, B;
        internal readonly float Mix;

        internal Binding(int seat, Bone bone, Bone other = Bone.None, float weight = 0f)
        {
            int offset = seat * (int)Bone.Count;
            A = offset + (int)(weight >= 1f ? other : bone);
            B = offset + (int)other;
            Mix = weight >= 1f ? 0f : weight;
        }

        internal static Binding Body(int seat, Vector3 p, bool arm)
        {
            bool left = p.x < 0f;
            float x = Mathf.Abs(p.x);
            if (p.y > 1.075f && x < .095f)
                return new Binding(seat, Bone.Chest, Bone.Head, Drill.Smooth((p.y - 1.075f) / .064f));
            var upper = left ? Bone.LeftUpper : Bone.RightUpper;
            if (arm && p.y < .824f)
            {
                float along = p.z + (.74f - p.y) * .88f - (left ? .063f : -.005f);
                float wrist = left ? .31f : .258f;
                if (p.z > wrist - .06f)
                    return new Binding(seat, upper + 1, upper + 2, Drill.Smooth((p.z - wrist + .06f) / .12f));
                return new Binding(seat, upper, upper + 1, Drill.Smooth((along + .118f) / .256f));
            }
            if (p.y >= .815f)
            {
                float outside = Drill.Smooth((x - .115f) / .077f);
                float sleeve = Mathf.Lerp(arm ? 1f : 0f, outside, Drill.Smooth((p.y - .814f) / .055f));
                return new Binding(seat, Bone.Chest, upper, sleeve * Drill.Smooth((1.065f - p.y) / .14f));
            }

            var thigh = left ? Bone.LeftThigh : Bone.RightThigh;
            if (p.y < .2f)
                return new Binding(seat, thigh + 2, thigh + 1, Drill.Smooth((p.y - .097f) / .075f));
            // Follow the bent leg around the knee. Keep the shin brace together and
            // allow the long edges on the thigh to move with the belt at the hip.
            if (p.z > .23f || (p.y < .405f && p.z > .14f))
                return new Binding(seat, thigh, thigh + 1, Drill.Smooth((p.z - p.y + .269f) / .176f));
            if (p.y < .635f)
            {
                float forward = Drill.Smooth((p.z + .105f) / .264f);
                float seam = Drill.Smooth((x - .02f) / .108f);
                float belt = Drill.Smooth((.671f - p.y + .44f * (p.z - .035f)) / .118f);
                return new Binding(seat, Bone.Hips, thigh, forward * Mathf.Lerp(seam, 1f, forward) * belt);
            }
            return new Binding(seat, Bone.Hips, Bone.Chest, Drill.Smooth((p.y - .635f) / .086f));
        }
    }

    // A renderer-local override of positions and lighting vectors. All topology, seat
    // hardware, UVs, colours, uniforms and draw calls still belong to MountedTroops.
    internal sealed class PoseStream : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PoseVertex
        {
            internal Vector3 Position, Normal;
            internal Vector4 Tangent;
        }

        private readonly MeshRenderer renderer;
        private readonly Mesh stream;
        private readonly Bounds bounds;
        private readonly Passengers passengers;
        private readonly PoseVertex[] output;
        internal readonly Matrix4x4[] Bones;
        internal bool Attached => renderer != null && renderer.additionalVertexStreams == stream;

        internal PoseStream(MeshRenderer renderer, Passengers passengers)
        {
            this.renderer = renderer;
            this.passengers = passengers;
            bounds = renderer.localBounds;
            Bones = new Matrix4x4[passengers.Seats.Length * (int)Bone.Count];
            output = new PoseVertex[passengers.Original.Length];
            for (int i = 0; i < output.Length; i++)
            {
                ref var v = ref passengers.Original[i];
                output[i] = new PoseVertex { Position = v.Position, Normal = v.Normal, Tangent = v.Tangent };
            }
            stream = new Mesh { name = "NuclearInfantry pose" };
            stream.MarkDynamic();
            stream.SetVertexBufferParams(output.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4));
            Upload();
            renderer.additionalVertexStreams = stream;
            renderer.localBounds = new Bounds(Vector3.zero, new Vector3(30f, 10f, 36f));
        }

        private void Upload() => stream.SetVertexBufferData(output, 0, 0, output.Length, 0,
            MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);

        internal void Apply()
        {
            var weights = passengers.Weights;
            var original = passengers.Original;
            for (int i = 0, j = passengers.First; i < weights.Length; i++, j++)
            {
                ref readonly var w = ref weights[i];
                ref readonly var v = ref original[j];
                ref var result = ref output[j];
                ref readonly var a = ref Bones[w.A];
                Vector3 p = a.MultiplyPoint3x4(v.Position);
                Vector3 n = a.MultiplyVector(v.Normal);
                Vector3 t = a.MultiplyVector(v.Tangent);
                if (w.Mix > 0f)
                {
                    ref readonly var b = ref Bones[w.B];
                    p = Vector3.LerpUnclamped(p, b.MultiplyPoint3x4(v.Position), w.Mix);
                    n = Vector3.LerpUnclamped(n, b.MultiplyVector(v.Normal), w.Mix);
                    t = Vector3.LerpUnclamped(t, b.MultiplyVector(v.Tangent), w.Mix);
                }
                result.Position = p;
                result.Normal = n;
                result.Tangent = new Vector4(t.x, t.y, t.z, v.Tangent.w);
            }
            Upload();
        }

        public void Dispose()
        {
            if (renderer != null)
            {
                if (Attached) renderer.additionalVertexStreams = null;
                renderer.localBounds = bounds;
            }
            Object.Destroy(stream);
        }
    }
}
