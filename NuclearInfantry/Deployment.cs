using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NuclearInfantry
{
    internal sealed class Deployment : IDisposable
    {
        private sealed class Section
        {
            private readonly Cabin cabin;
            private readonly Transform frame;
            private Soldier[] men = Array.Empty<Soldier>();
            private float[] travel = Array.Empty<float>();
            private PoseStream? stream;
            private float[]? returnAt;
            private float seatedAt = float.PositiveInfinity;
            private float atPosts, nextScan;
            internal bool Intact => cabin.Intact && stream!.Attached;

            internal Section(MountedTroops troops, Transform frame)
            {
                cabin = new Cabin(troops);
                this.frame = frame;
            }

            internal bool Deploy(Aircraft aircraft, bool rear, bool both)
            {
                if (cabin.Renderer == null || cabin.Renderer.additionalVertexStreams != null) return false;
                var mesh = cabin.Troops.GetComponent<MeshFilter>().sharedMesh;
                var occupants = Passengers.Read(mesh, rear);
                if (occupants == null) return false;
                if (!cabin.Open(frame, aircraft, rear)) return false;
                men = new Soldier[occupants.Seats.Length];
                travel = new float[men.Length];
                stream = new PoseStream(cabin.Renderer, occupants);
                var cycle = RunCycle.For(aircraft);
                for (int i = 0; i < men.Length; i++)
                {
                    var route = new Route(frame, cabin, occupants.Seats, i, both, cycle);
                    if (!route.HasGround) return false;
                    travel[i] = route.Duration;
                    atPosts = Mathf.Max(atPosts, Drill.AtPost(i, rear, route.Duration));
                    men[i] = new Soldier(occupants.Seats[i], route, stream.Bones, i, rear);
                }
                Plugin.Log.LogDebug($"Found {men.Length} seated passengers on {mesh.name}.");
                return true;
            }

            internal void Recall(float age)
            {
                returnAt = Drill.Recall(age, travel, cabin.Rear);
                seatedAt = 0f;
                for (int i = 0; i < men.Length; i++)
                    seatedAt = Mathf.Max(seatedAt, Drill.Aboard(Drill.ReturnTime(returnAt, i), travel[i]));
            }

            internal bool Tick(float age)
            {
                // Slow head and weapon scans need fewer vertex uploads than a running stride.
                if (age >= atPosts && age < Drill.ReturnTime(returnAt, 0))
                {
                    if (age < nextScan) return true;
                    nextScan = age + .032f;
                }
                float opening = cabin.Rear ? Drill.RampOpen : Drill.DoorTime;
                float closing = cabin.Rear ? Drill.RampClose : Drill.DoorTime;
                cabin.Present(Drill.Smooth(age / opening) * (1f - Drill.Smooth((age - seatedAt) / closing)));
                var frameToBay = cabin.Troops.transform.worldToLocalMatrix * frame.localToWorldMatrix;
                for (int i = 0; i < men.Length; i++)
                {
                    var pose = new Movement(age, Drill.Leave(i, cabin.Rear), Drill.ReturnTime(returnAt, i), travel[i]);
                    men[i].Animate(frameToBay, age, pose);
                }
                stream!.Apply();
                return age < seatedAt + closing;
            }

            internal void Restore()
            {
                stream?.Dispose();
                cabin.Dispose();
            }
        }

        internal readonly Aircraft Aircraft;
        private readonly FactionHQ faction;
        private Airbase site;
        private readonly Transform frame;
        private readonly LandingGear[] gear;
        private Section? front, rear;
        private float age;
        private bool returning;

        internal Deployment(Aircraft aircraft, Airbase site, LandingGear[] gear)
        {
            Aircraft = aircraft;
            faction = aircraft.NetworkHQ;
            this.site = site;
            this.gear = gear;
            frame = new GameObject("NuclearInfantry").transform;
            frame.SetPositionAndRotation(aircraft.transform.position, Quaternion.Euler(0, aircraft.transform.eulerAngles.y, 0));
        }

        internal bool Deploy(MountedTroops? frontMount, MountedTroops? rearMount)
        {
            bool both = frontMount != null && rearMount != null;
            if (rearMount != null)
            {
                rear = new Section(rearMount, frame);
                if (!rear.Deploy(Aircraft, true, both)) return false;
            }
            if (frontMount != null)
            {
                front = new Section(frontMount, frame);
                if (!front.Deploy(Aircraft, false, both)) return false;
            }
            return Tick(0f);
        }

        internal bool Tick(float dt)
        {
            if (frame == null || Aircraft.NetworkHQ != faction || front?.Intact == false || rear?.Intact == false)
                return false;
            // Taking off, taxiing or pivoting away breaks contact with fixed ground paths.
            if (!CaptureWatch.Grounded(gear) || (Aircraft.transform.position - frame.position).sqrMagnitude > 1f ||
                Mathf.Abs(Mathf.DeltaAngle(frame.eulerAngles.y, Aircraft.transform.eulerAngles.y)) > 8f) return false;

            if (dt <= 0f) return true;
            age += dt;
            if (!returning && (!CaptureWatch.InRange(Aircraft, site) || site.CurrentHQ == faction))
            {
                // A hostile base first goes neutral. Remain deployed across that handover
                // and while another capturable base still overlaps the landing site.
                var next = CaptureWatch.Objective(Aircraft);
                if (next != null) site = next;
                else
                {
                    returning = true;
                    rear?.Recall(age);
                    front?.Recall(age);
                }
            }

            bool back = rear?.Tick(age) == true;
            bool forward = front?.Tick(age) == true;
            return back || forward;
        }

        public void Dispose()
        {
            if (frame != null) frame.gameObject.SetActive(false);
            rear?.Restore();
            front?.Restore();
            if (frame != null) Object.Destroy(frame.gameObject);
        }
    }
}
