using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace NuclearInfantry
{
    // One static mesh contains benches, seated bodies and loose equipment. Identify the
    // occupants from connected surfaces in the passenger submesh, once per shared mesh.
    internal sealed class Passengers
    {
        private static readonly Dictionary<Mesh, Passengers?> layouts = new Dictionary<Mesh, Passengers?>();

        internal static void Clear() => layouts.Clear();

        [StructLayout(LayoutKind.Sequential)]
        internal struct Vertex
        {
            internal Vector3 Position, Normal;
            internal Vector4 Tangent;
            private uint color;
            private Vector2 uv;
        }

        internal sealed class Seat
        {
            internal static readonly Vector3 Neck = new Vector3(.006f, 1.105f, .013f);
            internal readonly Vector3 Origin;
            internal readonly float Yaw;
            internal readonly Matrix4x4 ToLocal;
            internal readonly Bounds Body;
            internal int Heads, Rifles;
            internal float HeadYaw;

            internal Seat(Bounds body, bool rear)
            {
                Body = body;
                Yaw = rear ? -90f * Mathf.Sign(body.center.x) : (body.center.z > 0f ? 0f : 180f);
                var rotation = Quaternion.Euler(0f, Yaw, 0f);
                // The hip is 13 cm behind the centre of the seated silhouette.
                Origin = new Vector3(body.center.x, body.min.y + .01f, body.center.z) - rotation * Vector3.forward * .13f;
                ToLocal = Matrix4x4.TRS(Origin, rotation, Vector3.one).inverse;
            }

            internal float Order(bool rear) => rear ? Origin.z :
                -Mathf.Abs(Origin.x) - (Yaw == 0f ? .11f : 0f);
        }

        internal readonly Seat[] Seats;
        internal readonly Vertex[] Original;
        internal readonly Binding[] Weights;
        internal readonly int First;

        private Passengers(Seat[] seats, Vertex[] original, Binding[] weights, int first)
        {
            Seats = seats;
            Original = original;
            Weights = weights;
            First = first;
        }

        internal static Passengers? Read(Mesh mesh, bool rear)
        {
            // Landing on an obstruction can require another route check. Avoid a
            // synchronous GPU readback every time. Only bind data is shared.
            if (layouts.TryGetValue(mesh, out var saved)) return saved;
            var occupants = Bind(mesh, rear);
            layouts.Add(mesh, occupants);
            if (occupants == null)
                Plugin.Log.LogWarning($"Unrecognized passenger layout on {mesh.name}. Keeping the seated pose.");
            return occupants;
        }

        private static Passengers? Bind(Mesh mesh, bool rear)
        {
            // The shipping mesh is non-readable. Use the live graphics buffers without
            // changing the import flags, the shared mesh, or another Ibis's renderer.
            if (mesh.subMeshCount != 3 || mesh.indexFormat != IndexFormat.UInt16 ||
                mesh.GetVertexBufferStride(0) != Marshal.SizeOf<Vertex>() ||
                mesh.GetVertexAttributeOffset(VertexAttribute.Position) != 0 ||
                mesh.GetVertexAttributeOffset(VertexAttribute.Normal) != 12 ||
                mesh.GetVertexAttributeOffset(VertexAttribute.Tangent) != 24) return null;
            var part = mesh.GetSubMesh(2);
            int first = part.firstVertex, end = first + part.vertexCount;
            if (part.topology != MeshTopology.Triangles || part.baseVertex != 0 || end != mesh.vertexCount) return null;

            var vertices = new Vertex[end];
            using (var buffer = mesh.GetVertexBuffer(0)) buffer.GetData(vertices);
            var triangles = new ushort[part.indexCount];
            using (var buffer = mesh.GetIndexBuffer()) buffer.GetData(triangles, 0, part.indexStart, triangles.Length);
            foreach (int i in triangles) if (i < first || i >= end) return null;

            var surfaces = new Surfaces(vertices, first, triangles);
            // Below the armpits hands and knees touch in projection. Only the sleeves
            // connect to the hands. Separate them before joining the shoulders.
            var arms = surfaces.Forearms(part.bounds.min.y + .865f);
            var pieces = surfaces.All();
            var left = new List<Seat>();
            var right = new List<Seat>();
            foreach (var piece in pieces.Values)
            {
                if (piece.size.y < 1f) continue;
                if (Mathf.Abs(piece.size.y - 1.18f) > .06f ||
                    Mathf.Abs(piece.size.x - (rear ? .71f : .58f)) > .06f ||
                    Mathf.Abs(piece.size.z - (rear ? .58f : .71f)) > .06f) return null;
                (piece.center.x < 0f ? left : right).Add(new Seat(piece, rear));
            }
            if (left.Count == 0 || left.Count != right.Count) return null;
            int Compare(Seat a, Seat b) => a.Order(rear).CompareTo(b.Order(rear));
            left.Sort(Compare);
            right.Sort(Compare);
            var seats = new Seat[left.Count + right.Count];
            for (int i = 0; i < left.Count; i++)
            {
                seats[2 * i] = left[i];
                seats[2 * i + 1] = right[i];
            }

            // Match whole islands to their nearest body. This keeps rotated helmets,
            // magazines, webbing and radios on their actual owners across UV seams.
            var owners = new int[end];
            var gear = new Bone[end];
            foreach (var piece in pieces)
            {
                int owner = 0;
                float best = float.MaxValue;
                for (int s = 0; s < seats.Length; s++)
                {
                    Vector3 delta = piece.Value.center - seats[s].Body.center;
                    float distance = delta.x * delta.x + delta.z * delta.z;
                    if (distance < best) { best = distance; owner = s; }
                }
                owners[piece.Key] = owner;
                var seat = seats[owner];
                float height = piece.Value.size.y;
                var local = seat.ToLocal.MultiplyPoint3x4(piece.Value.center);
                if (height > 1f) continue;
                if (height > .7f) seat.Rifles++;
                if (height > .27f && local.y > 1.15f) seat.Heads++;
                gear[piece.Key] = height > .7f || (local.y < .35f && Mathf.Abs(local.x) < .06f)
                    ? Bone.Rifle : local.y > 1.15f && local.z > -.10f ? Bone.Head :
                      local.y < .1f ? Bone.LeftFoot : Bone.Chest;
            }
            foreach (var seat in seats) if (seat.Heads != 1 || seat.Rifles != 1) return null;

            var weights = new Binding[end - first];
            var gaze = new Vector3[seats.Length];
            for (int i = first; i < end; i++)
            {
                int piece = surfaces.Root(i), s = owners[piece];
                var p = seats[s].ToLocal.MultiplyPoint3x4(vertices[i].Position);
                weights[i - first] = gear[piece] == Bone.None
                    ? Binding.Body(s, p, arms[i]) : new Binding(s, gear[piece]);
                // Several helmets are turned to look across the aisle. Their
                // visor vertices bias the helmet centre toward the line of sight.
                if (gear[piece] == Bone.Head) gaze[s] += p - Seat.Neck;
            }
            for (int i = 0; i < seats.Length; i++)
                seats[i].HeadYaw = Mathf.Clamp(Mathf.Atan2(gaze[i].x, gaze[i].z) * Mathf.Rad2Deg, -38f, 38f);
            return new Passengers(seats, vertices, weights, first);
        }

        private sealed class Surfaces
        {
            private readonly Vertex[] vertices;
            private readonly int first;
            private readonly ushort[] triangles;
            private readonly int[] parent;

            internal Surfaces(Vertex[] vertices, int first, ushort[] triangles)
            {
                this.vertices = vertices;
                this.first = first;
                this.triangles = triangles;
                parent = new int[vertices.Length];
                var weld = new Dictionary<Vector3Int, int>(vertices.Length - first);
                for (int i = first; i < vertices.Length; i++)
                {
                    // Material/UV splits store several copies of a point with different normals.
                    var point = Vector3Int.RoundToInt(vertices[i].Position * 50000f);
                    if (!weld.TryGetValue(point, out int shared)) weld.Add(point, shared = i);
                    parent[i] = shared;
                }
            }

            internal int Root(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }

            private void Join(int a, int b, float cutoff)
            {
                if (vertices[a].Position.y < cutoff && vertices[b].Position.y < cutoff)
                    parent[Root(b)] = Root(a);
            }

            private Dictionary<int, Bounds> Connect(float cutoff)
            {
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    Join(a, b, cutoff);
                    Join(b, c, cutoff);
                    Join(c, a, cutoff);
                }
                var groups = new Dictionary<int, Bounds>();
                for (int i = first; i < vertices.Length; i++)
                {
                    Vector3 p = vertices[i].Position;
                    if (p.y >= cutoff) continue;
                    int id = Root(i);
                    if (!groups.TryGetValue(id, out var bounds)) bounds = new Bounds(p, Vector3.zero);
                    else bounds.Encapsulate(p);
                    groups[id] = bounds;
                }
                return groups;
            }

            internal bool[] Forearms(float cutoff)
            {
                var groups = Connect(cutoff);
                var arm = new bool[vertices.Length];
                for (int i = first; i < vertices.Length; i++)
                    if (vertices[i].Position.y < cutoff) arm[i] = groups[Root(i)].min.y > cutoff - .4f;
                return arm;
            }

            internal Dictionary<int, Bounds> All() => Connect(float.PositiveInfinity);
        }
    }
}
