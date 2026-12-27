using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NuclearInfantry
{
    [HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
    internal static class CaptureWatch
    {
        private static Deployment? active;
        private static Aircraft? failed;
        private static Aircraft? settling;
        private static float nextCheck;

        internal static void Reset()
        {
            End();
            Passengers.Clear();
            RunCycle.Clear();
            nextCheck = 0f;
            failed = null;
        }

        private static void End()
        {
            var previous = active;
            active = null;
            settling = null;
            previous?.Dispose();
        }

        private static void Postfix(CameraStateManager __instance)
        {
            if (!Plugin.Enabled.Value) return;
            Aircraft? aircraft = null;
            try
            {
                if (GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer)
                    aircraft = GameManager.GetLocalAircraft(out var own) && !own.disabled
                        ? own : __instance.followingUnit as Aircraft;

                if (aircraft == null || aircraft.disabled || !aircraft.networked || aircraft.NetworkHQ == null ||
                    aircraft == failed || aircraft.speed >= .65f || aircraft.radarAlt >= 1f)
                {
                    if (active != null || settling != null) End();
                    return;
                }

                if (active != null)
                {
                    if (active.Aircraft == aircraft && active.Tick(Time.deltaTime)) return;
                    End();
                }

                // Credit can start during the landing roll. Suspension rebound can
                // briefly report zero speed, so wait for a sustained stop.
                if (aircraft.CaptureStrength <= 0f || aircraft.speed > .18f)
                {
                    settling = null;
                    return;
                }
                if (settling != aircraft)
                {
                    settling = aircraft;
                    nextCheck = Time.time + .45f;
                }
                if (Time.time < nextCheck || Time.deltaTime <= 0f) return;
                nextCheck = Time.time + .2f;
                MountedTroops? front = null, rear = null;
                foreach (var station in aircraft.weaponStations)
                foreach (var weapon in station.Weapons)
                {
                    if (!(weapon is MountedTroops troops) || !Ready(troops)) continue;
                    var filter = troops.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    switch (filter.sharedMesh.name)
                    {
                        case "utilityHelo1_troops_F": front = troops; break;
                        case "utilityHelo1_troops_R": rear = troops; break;
                    }
                }
                if (front == null && rear == null) return;
                var site = Objective(aircraft);
                if (site == null) return;

                // Local physics moves the fuselage and wheel parts out of the aircraft hierarchy.
                var wheels = new List<LandingGear>();
                foreach (var part in aircraft.partLookup)
                    if (part != null && !part.IsDetached()) wheels.AddRange(part.GetComponentsInChildren<LandingGear>());
                var gear = wheels.ToArray();
                if (!Grounded(gear)) return;
                active = new Deployment(aircraft, site, gear);
                if (!active.Deploy(front, rear))
                {
                    End();
                    settling = aircraft;
                    nextCheck = Time.time + 2f;
                }
            }
            catch (Exception error)
            {
                failed = aircraft;
                End();
                Plugin.Log.LogError($"Infantry animation stopped for this aircraft. {error}");
            }
        }

        internal static bool Grounded(LandingGear[] gear)
        {
            foreach (var wheel in gear)
                if (wheel != null && wheel.isActiveAndEnabled && wheel.WeightOnWheel(.025f)) return true;
            return false;
        }

        // MountedTroops checks the same aircraft on staggered timers. Once the aircraft
        // contributes, include all attached bays. Capture strength is not a head count.
        internal static bool Ready(MountedTroops troops)
            => troops != null && troops.IsAttached() && troops.GetAmmoLoaded() > 0;

        internal static bool InRange(Aircraft aircraft, Airbase site)
            => site != null && !site.disabled && site.SavedAirbase != null && site.SavedAirbase.Capturable &&
               site.capture != null && site.center != null &&
               FastMath.InRange(aircraft.transform.position, site.center.position, site.SavedAirbase.CaptureRange);

        internal static Airbase? Objective(Aircraft aircraft)
        {
            Airbase? nearest = null;
            float best = float.MaxValue;
            foreach (var site in FactionRegistry.airbaseLookup.Values)
            {
                if (!InRange(aircraft, site) || site.CurrentHQ == aircraft.NetworkHQ) continue;
                float distance = (site.center.position - aircraft.transform.position).sqrMagnitude;
                if (distance < best) { nearest = site; best = distance; }
            }
            return nearest;
        }
    }
}
