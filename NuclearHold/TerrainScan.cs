using UnityEngine;

namespace NuclearHold
{
    internal sealed class TerrainScan
    {
        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private TerrainRecovery recovery;
        private float untilScan, floor, followTarget;
        private bool imminent, conflict;
        internal float FollowRate { get; private set; }

        internal void Reset()
        {
            recovery = default;
            untilScan = 0f;
            imminent = conflict = false;
        }

        internal bool Update(Aircraft aircraft, Settings settings, float altitude, float bank,
            float rollRate, float budget, float gain, float dt)
        {
            if (!settings.TerrainAvoidance.Value && !Hold.Following && Hold.Route == null)
            {
                Reset();
                Hold.ApplyTerrain(false, Hold.SelectedAltitude);
                return false;
            }
            Vector3 velocity = aircraft.rb.linearVelocity;
            float speed = velocity.magnitude;
            float reaction = TerrainRecovery.ReactionTime(bank, rollRate, dt);
            float radius = TerrainRecovery.PullRadius(speed, budget);
            untilScan -= dt;
            if (untilScan <= 0f)
            {
                untilScan = 0.1f;
                Scan(aircraft, velocity, speed, altitude, settings.CollisionMargin.Value, reaction, radius, gain);
            }
            if (Hold.Following)
            {
                // Resume contour guidance immediately after the pull. A latched
                // sea-level recovery altitude can lie below the next hill.
                Hold.ApplyTerrain(imminent, imminent ? Mathf.Max(followTarget, Mathf.Max(floor, altitude)) : followTarget);
                return imminent;
            }
            float selected = Hold.VectorMode ? altitude : Hold.SelectedAltitude;
            // In Follow the contour controller handles distant hills. In the other
            // modes intervene only when the swept aircraft actually intersects.
            bool recover = imminent || (conflict && !recovery.Active);
            recovery.Update(selected, altitude, conflict || imminent ? floor : 0f, recover,
                velocity.y > 0.5f, Hold.Route != null || (!Hold.VectorMode && settings.ReturnAfterTerrain.Value), dt);
            Hold.ApplyTerrain(recovery.Active, recovery.Target);
            return imminent;
        }

        private bool Sweep(Vector3 origin, Vector3 half, Vector3 direction, Quaternion rotation,
            float range, int mask, Transform own, out RaycastHit nearest)
        {
            int count = Physics.BoxCastNonAlloc(origin, half, direction, hits, rotation, range, mask,
                QueryTriggerInteraction.Ignore);
            nearest = default;
            bool found = false;
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                if ((found && hit.distance >= nearest.distance) || hit.transform.root == own) continue;
                nearest = hit;
                found = true;
            }
            return found;
        }

        private void Scan(Aircraft aircraft, Vector3 velocity, float speed, float altitude,
            float margin, float reaction, float radius, float gain)
        {
            // The game's exclusion volumes are not solid. Use the same physical
            // surfaces as the radar altimeter: statics, ships and water.
            int mask = PhysicsLayers.RadarAltSources;
            Transform own = aircraft.transform.root;
            var model = aircraft.definition;
            Vector3 start = aircraft.rb.position;
            Quaternion rotation = aircraft.rb.rotation;
            Vector3 half = new Vector3(model.width, model.height, model.length) * .5f + Vector3.one * margin;
            // Project the rotated half axes onto world up, including the low wing in a bank.
            Vector3 up = Quaternion.Inverse(rotation) * Vector3.up;
            float bottom = FlightGuidance.BoxDepth(model.width, model.height, model.length, margin, up.x, up.y, up.z);
            float ground = Mathf.Max(0f, altitude - aircraft.radarAlt - model.spawnOffset.y);
            floor = ground + bottom;
            conflict = altitude < floor;
            int count = Physics.OverlapBoxNonAlloc(start, half, overlaps, rotation, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; ++i)
                if (overlaps[i].transform.root != own) { conflict = true; break; }
            imminent = conflict;
            Vector3 direction = velocity.normalized;
            float horizontal = FlightGuidance.Horizontal(velocity.x, velocity.z);
            float loss = TerrainRecovery.DescentLoss(-velocity.y, horizontal, reaction, radius);
            if (velocity.y < 0f && altitude - loss < bottom) imminent = true;

            // Limit the sweep of a descent to the commanded level-off. A dive
            // that cannot level off in time still needs the entire pull-out arc.
            float range = speed * 8f;
            if (!Hold.VectorMode && !Hold.Following)
                range = speed * TerrainRecovery.SweepSeconds(velocity.y, altitude - Hold.SelectedAltitude, loss);
            if (Sweep(start, half, direction, rotation, range, mask, own, out var hit))
            {
                float angle = Mathf.Abs(Vector3.Angle(velocity, hit.normal) - 90f) * Mathf.Deg2Rad;
                imminent |= hit.distance < TerrainRecovery.ImpactRange(speed, reaction, radius, angle);
                conflict = true;
                floor = Mathf.Max(floor, hit.point.GlobalY() + bottom);
                // A sweep hits the face of a ridge at wing height. Look down just
                // beyond contact to start climbing before an emergency pull is needed.
                if (!Hold.Following && !imminent)
                {
                    Vector3 over = hit.point + Vector3.ProjectOnPlane(velocity, Vector3.up) * .5f;
                    if (Physics.Raycast(over + Vector3.up * 8000f, Vector3.down, out var ridge, 8000f,
                        mask, QueryTriggerInteraction.Ignore))
                        floor = Mathf.Max(floor, ridge.point.GlobalY() + bottom);
                }
            }
            // Hold the original level clear through a recovery, even when the
            // current climb already clears the ridge.
            if (recovery.Active && !Hold.VectorMode && !Hold.Following)
            {
                Vector3 level = new Vector3(velocity.x, 0f, velocity.z);
                Vector3 origin = start + Vector3.up * (Hold.SelectedAltitude - altitude);
                conflict |= Hold.SelectedAltitude < floor || Sweep(origin, half, level.normalized,
                    rotation, horizontal * 8f, mask, own, out _);
            }
            if (!Hold.Following) return;

            float offset = model.spawnOffset.y + Hold.Height;
            followTarget = ground + offset;
            float rise = 0f, minimumRate = float.NegativeInfinity;
            Vector3 stride = new Vector3(velocity.x, 0f, velocity.z) * .5f;
            Vector3 sample = start + stride + Vector3.up * 8000f;
            for (int i = 2; i <= 16; i++)
            {
                sample += stride;
                float surface = Physics.Raycast(sample, Vector3.down, out var terrain, 8000f + altitude, mask,
                    QueryTriggerInteraction.Ignore) ? Mathf.Max(0f, terrain.point.GlobalY()) : 0f;
                if (i == 3) rise = (surface - ground) / 1.5f;
                if (i == 5) rise = FlightGuidance.CrestRate(rise, surface - ground);
                // Allow for pitch response before counting on acceleration.
                float delta = surface - ground + Mathf.Min(0f, followTarget - altitude);
                minimumRate = Mathf.Max(minimumRate, FlightGuidance.RidgeRate(delta,
                    i * .5f, ControlLaw.BrakeShare * speed * speed / radius, reaction + .5f));
            }
            FollowRate = Mathf.Max(FlightGuidance.ContourRate(followTarget - altitude, rise, gain,
                ControlLaw.BrakeShare * speed * speed / radius), minimumRate);
        }
    }
}
