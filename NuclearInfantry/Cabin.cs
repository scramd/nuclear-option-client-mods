using System;
using UnityEngine;

namespace NuclearInfantry
{
    // Visual door movement only. The game retains control of the physical cargo ramp.
    internal sealed class Cabin : IDisposable
    {
        internal readonly MountedTroops Troops;
        internal readonly MeshRenderer Renderer;
        private CargoRamp? ramp;
        private Transform? flap;
        private Renderer[] covered;
        private bool[] hidden;
        private readonly Transform[] panels = new Transform[4];
        private readonly Vector3[] positions = new Vector3[4];
        private readonly Quaternion[] rotations = new Quaternion[4];
        private readonly Transform[] pistons = new Transform[2];
        private readonly Transform[] ends = new Transform[2];

        internal bool Rear => ramp != null;
        internal bool Intact => CaptureWatch.Ready(Troops) && Renderer != null &&
            (flap != null ? ramp != null : panels[0] && panels[1] && panels[2] && panels[3]);

        internal Cabin(MountedTroops troops)
        {
            Troops = troops;
            Renderer = troops.GetComponent<MeshRenderer>();
            covered = Array.Empty<Renderer>();
            hidden = Array.Empty<bool>();
        }

        internal bool Open(Transform frame, Aircraft aircraft, bool rear)
        {
            if (rear)
            {
                if (!Troops.TryGetCargoRamp(out var door) || door == null) return false;
                ramp = door;
                // Both hardpoints reference this one physical joint. A native OpenDoor call
                // would unlock it, play sounds and change the aircraft simulation. Present
                // the existing surface at the walking angle without touching the joint.
                flap = Surface(door.transform, frame);
                covered = door.GetComponentsInChildren<MeshRenderer>(true);
                hidden = new bool[covered.Length];
                for (int i = 0; i < covered.Length; i++) hidden[i] = covered[i].forceRenderingOff;
                for (int i = 0; i < 2; i++)
                {
                    string side = i == 0 ? "_L" : "_R";
                    var piston = door.transform.Find("strut" + side);
                    var end = Find(aircraft, "strutTop" + side);
                    if (piston == null || end == null) continue;
                    pistons[i] = Surface(piston, flap);
                    ends[i] = end;
                }
                foreach (var renderer in covered) renderer.forceRenderingOff = true;
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    string name = (i < 2 ? "slidingDoor" : "stairs") + (i % 2 == 0 ? "_L" : "_R");
                    var panel = Find(aircraft, name);
                    if (panel == null) return false;
                    panels[i] = panel;
                    positions[i] = panel.localPosition;
                    rotations[i] = panel.localRotation;
                }
            }
            Present(0f);
            return true;
        }

        private static Transform? Find(Aircraft aircraft, string name)
        {
            foreach (var part in aircraft.partLookup)
            {
                if (part == null || part.IsDetached()) continue;
                var child = part.transform.Find(name);
                if (child != null) return child;
            }
            return null;
        }

        private static Transform Surface(Transform source, Transform parent)
        {
            var surface = new GameObject(source.name) { layer = source.gameObject.layer };
            surface.transform.SetParent(parent, false);
            surface.transform.localPosition = source.localPosition;
            surface.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            surface.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            return surface.transform;
        }

        internal Vector3 RampPoint(float side, float progress)
        {
            var local = new Vector3(side * .32f, Mathf.Lerp(.055f, 1.41f, progress), -3.53f * progress);
            return ramp!.transform.position + Troops.transform.rotation * (Quaternion.Euler(-30f, 0f, 0f) * local);
        }

        internal void Present(float opening)
        {
            if (flap != null && ramp != null)
            {
                var basis = Troops.transform.rotation;
                float angle = Mathf.DeltaAngle(0f, (Quaternion.Inverse(basis) * ramp.transform.rotation).eulerAngles.x);
                flap.SetPositionAndRotation(ramp.transform.position, basis * Quaternion.Euler(Mathf.Min(angle, -30f * opening), 0f, 0f));
                for (int i = 0; i < 2; i++)
                {
                    if (pistons[i] == null || ends[i] == null) continue;
                    pistons[i].LookAt(ends[i]);
                    pistons[i].localScale = new Vector3(1f, 1f, Vector3.Distance(pistons[i].position, ends[i].position));
                }
                return;
            }

            // These four children carry visuals only. Never move a fuselage or its collider.
            for (int i = 0; i < 2; i++)
            {
                int side = Drill.Side(i);
                panels[i].localPosition = positions[i] + new Vector3(.20f * side * Mathf.Min(1f, opening * 4f), 0f, -1.87f * opening);
                panels[i + 2].localRotation = rotations[i + 2] * Quaternion.AngleAxis(-side * 135f * opening, Vector3.forward);
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < covered.Length; i++)
                if (covered[i] != null) covered[i].forceRenderingOff = hidden[i];
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] == null) continue;
                panels[i].localPosition = positions[i];
                panels[i].localRotation = rotations[i];
            }
        }
    }
}
