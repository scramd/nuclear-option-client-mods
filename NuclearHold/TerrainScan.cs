using UnityEngine;

namespace NuclearHold
{
    // The game's static world layers match NOAutopilot's 8256. Sample the route as
    // well as the instantaneous collision course: a climb can clear the forward cast
    // long before the aircraft has passed the ridge.
    internal sealed class TerrainScan
    {
        private TerrainRecovery recovery;
        private float untilScan, floor;
        private bool imminent, crossesVector;

        internal void Reset()
        {
            recovery = default;
            untilScan = 0f;
            imminent = crossesVector = false;
        }

        internal bool Update(Aircraft aircraft, Settings settings, float altitude, float bank,
            float rollRate, float budget, float dt)
        {
            if (!settings.TerrainAvoidance.Value)
            {
                Reset();
                Hold.ApplyTerrain(false, Hold.SelectedAltitude);
                return false;
            }
            Vector3 velocity = aircraft.rb.velocity;
            float horizontal = FlightGuidance.Horizontal(velocity.x, velocity.z);
            float speed = velocity.magnitude;
            float reaction = TerrainRecovery.ReactionTime(bank, rollRate, dt);
            float radius = TerrainRecovery.PullRadius(speed, budget);
            float clearance = settings.TerrainClearance.Value;
            untilScan -= dt;
            if (untilScan <= 0f)
            {
                untilScan = 0.1f;
                Scan(aircraft, velocity, speed, altitude, clearance, reaction, radius);
            }
            float loss = TerrainRecovery.DescentLoss(-velocity.y, horizontal, reaction, radius);
            bool pull = imminent || (velocity.y < -0.5f && aircraft.radarAlt < clearance + loss);
            float selected = Hold.VectorMode ? altitude : Hold.SelectedAltitude;
            bool followVector = Hold.VectorMode && !recovery.Active;
            // A predicted conflict starts recovery even if the obstacle is below us.
            // Only an imminent impact calls for a maximum pull and wings level.
            float required = followVector && !crossesVector && !pull ? 0f : floor;
            recovery.Update(selected, altitude, required, pull || (followVector && crossesVector), velocity.y > 0.5f,
                !Hold.VectorMode && settings.ReturnAfterTerrain.Value, dt);
            Hold.ApplyTerrain(recovery.Active, recovery.Target);
            return pull;
        }

        private void Scan(Aircraft aircraft, Vector3 velocity, float speed, float altitude,
            float clearance, float reaction, float radius)
        {
            int mask = (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.ExclusionZonesMask
                | (int)PhysicsLayers.WaterMask | (int)PhysicsLayers.ShipsMask;
            Vector3 start = aircraft.rb.position;
            Vector3 direction = velocity.normalized;
            imminent = false;
            float range = TerrainRecovery.ImpactRange(speed, reaction, radius, Mathf.PI * 0.5f);
            if (Physics.SphereCast(start + direction * 5f, 2f, direction, out var hit, range,
                    mask, QueryTriggerInteraction.Ignore) && hit.transform.root != aircraft.transform.root)
            {
                float angle = Mathf.Abs(Vector3.Angle(velocity, hit.normal) - 90f) * Mathf.Deg2Rad;
                imminent = hit.distance < TerrainRecovery.ImpactRange(speed, reaction, radius, angle);
            }

            // Include the sea plane and the aircraft's own gear offset in the clearance.
            float offset = aircraft.definition.spawnOffset.y;
            float sea = clearance + offset;
            floor = Mathf.Max(sea, altitude - aircraft.radarAlt + clearance);
            crossesVector = floor > altitude + 0.5f;
            float selectedRate = FlightGuidance.VerticalSpeed(FlightGuidance.Horizontal(velocity.x, velocity.z), Hold.TargetElevation);
            Vector3 stride = new Vector3(velocity.x, 0f, velocity.z) * 0.5f;
            Vector3 origin = start + Vector3.up * 8000f;
            for (int i = 1; i <= 16; i++)
            {
                origin += stride;
                float sample = Physics.Raycast(origin, Vector3.down, out var terrain, 8000f + altitude, mask,
                        QueryTriggerInteraction.Ignore) ? Mathf.Max(sea, terrain.point.GlobalY() + clearance + offset) : sea;
                floor = Mathf.Max(floor, sample);
                crossesVector |= TerrainRecovery.CrossesFloor(altitude, velocity.y, selectedRate, i * 0.5f, sample);
            }
        }
    }
}
