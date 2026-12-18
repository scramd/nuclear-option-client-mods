using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace NuclearTargeting
{
    [HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
    internal static class AlternativeTargetingPatch
    {
        private delegate float AssessPriority(CombatHUD hud, Unit unit, Vector3 designator, Vector2 screen);
        private static AssessPriority? assessPriority;

        private static bool Prepare()
        {
            var method = AccessTools.Method(typeof(CombatHUD), "AssessUnitPriority",
                new[] { typeof(Unit), typeof(Vector3), typeof(Vector2) });
            if (method == null || method.ReturnType != typeof(float))
            {
                Plugin.Instance.WarnStockSelection();
                return false;
            }
            assessPriority = (AssessPriority)method.CreateDelegate(typeof(AssessPriority));
            return true;
        }

        private static bool Prefix(CombatHUD __instance, bool paint)
        {
            if (!Plugin.Instance.EnableAlternativeTargeting.Value || __instance.aircraft == null ||
                __instance.targetDesignator == null || BootHandler.IsBooting || TargetListSelector.i == null)
            {
                return true;
            }

            // CombatHUD also calls TargetSelect(false) on the release after a paint.
            // Use the same threshold as its timed press so only a real tap applies the cap.
            if (!paint && GameManager.playerInput != null &&
                GameManager.playerInput.GetButtonTimedPressUp("Select", PlayerSettings.pressDelay))
                return false;

            var eligibleTargets = FindTargets(__instance);
            if (eligibleTargets == null) return true;
            if (eligibleTargets.Count == 0)
            {
                return false;
            }

            eligibleTargets.Sort((a, b) => b.priority.CompareTo(a.priority));

            var targetList = __instance.GetTargetList();
            CleanupTargetList(targetList);
            var currentTargetIndex = -1;
            Unit? originalTarget = null;

            if (targetList.Count > 0)
            {
                // WeaponManager.AddTargetList inserts the most recent selection at zero.
                originalTarget = targetList[0];
                currentTargetIndex = eligibleTargets.FindIndex(marker => marker.unit == originalTarget);
            }

            var nextTargetIndex = GetNextTargetIndex(eligibleTargets, targetList, currentTargetIndex, paint);
            if (nextTargetIndex == -1)
            {
                return false;
            }

            if (paint) AddTarget(__instance, eligibleTargets[nextTargetIndex].unit);
            else ApplyTap(__instance, eligibleTargets[nextTargetIndex].unit);
            return false;
        }

        // Follow CombatHUD.TargetSelect's marker sources and ranking. Keep already selected
        // units eligible here so the tap buffer can refresh one or cycle past it.
        private static List<(Unit unit, float priority)>? FindTargets(CombatHUD hud)
        {
            var candidates = new List<(Unit, float)>();
            var aim = hud.targetDesignator.transform.position;
            var radius = Plugin.Instance.TargetSelectionThreshold.Value;

            void Consider(Unit unit, Vector3 point)
            {
                if (!FastMath.InRange(aim, point, radius) || TargetListSelector.i.CheckExclusions(unit)) return;
                candidates.Add((unit, assessPriority!(hud, unit, aim, point)));
            }

            if (hud.drawUnitMarkers)
            {
                var markers = Traverse.Create(hud).Field("markers").GetValue<List<HUDUnitMarker>>();
                if (markers == null) return null;
                foreach (var marker in markers)
                    if (marker != null && marker.unit != null && marker.image != null && marker.image.enabled)
                        Consider(marker.unit, marker.image.transform.position);
                return candidates;
            }

            var manager = PhysicalHUDMarkerManager.i;
            if (manager != null && manager.ActiveMarkerCount > 0)
            {
                var markers = manager.ActiveMarkers;
                for (int i = 0; i < markers.Length; ++i)
                {
                    var marker = markers[i];
                    if (UnitRegistry.TryGetUnit(new PersistentID { Id = marker.persistentId }, out Unit unit)
                        && unit != null && !unit.disabled && unit != hud.aircraft)
                        Consider(unit, marker.screenPos);
                }
            }
            if (candidates.Count != 0) return candidates;

            // Stock fallback when the physical HUD has no candidate. Use last known
            // positions for stale tracks, never the hidden unit's live position.
            var hq = hud.aircraft.NetworkHQ;
            var camera = CameraStateManager.i != null ? CameraStateManager.i.mainCamera : Camera.main;
            if (hq == null || camera == null) return null;
            foreach (var track in hq.trackingDatabase.Values)
            {
                if (!track.TryGetUnit(out var unit) || unit == null || unit.disabled || unit == hud.aircraft) continue;
                var position = track.Observed() ? unit.GlobalPosition() : track.lastKnownPosition;
                var screen = camera.WorldToScreenPoint(position.ToLocalPosition());
                if (screen.z > 0f) Consider(unit, screen);
            }
            return candidates;
        }

        private static void AddTarget(CombatHUD hud, Unit target)
        {
            var targetList = hud.GetTargetList();
            CleanupTargetList(targetList);
            var previousCount = targetList.Count;
            if (targetList.Contains(target))
            {
                return;
            }

            hud.SelectUnit(target);

            var currentCount = hud.GetTargetList().Count;
            if (currentCount != previousCount)
            {
                Plugin.NotifyTargetSelectionAdded(previousCount, currentCount);
            }
        }

        private static void ApplyTap(CombatHUD hud, Unit target)
        {
            var targetList = hud.GetTargetList();
            var plan = TapTargetBuffer.Plan(targetList, target, Plugin.Instance.GetTapTargetCap(hud.aircraft));
            // Use native deselection so markers, map icons and weapon targets stay in sync.
            foreach (var removed in targetList.Where(unit => !plan.Contains(unit)).Reverse().ToArray())
                hud.DeSelectUnit(removed);
            if (targetList.Contains(target))
            {
                // SelectUnit unconditionally adds an entry. Refresh order without duplicating
                // it or destroying/recreating its selected marker and map icon.
                if (targetList[0] != target)
                {
                    targetList.Remove(target);
                    targetList.Insert(0, target);
                    hud.aircraft.weaponManager.TargetListChanged();
                }
            }
            else AddTarget(hud, target);
        }
        private static void CleanupTargetList(List<Unit> targetList)
        {
            for (var i = targetList.Count - 1; i >= 0; i--)
            {
                if (targetList[i] == null)
                {
                    targetList.RemoveAt(i);
                }
            }

            for (var i = targetList.Count - 1; i > 0; i--)
            {
                var candidate = targetList[i];
                for (var j = 0; j < i; j++)
                {
                    if (targetList[j] == candidate)
                    {
                        targetList.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        private static int GetNextTargetIndex(List<(Unit unit, float priority)> eligibleTargets, List<Unit> targetList, int currentTargetIndex, bool paint)
        {
            if (Plugin.Instance.NextTargetOrder.Value)
            {
                if (!paint || targetList.Count == 0)
                {
                    return (currentTargetIndex + 1) % eligibleTargets.Count;
                }

                for (var i = 1; i <= eligibleTargets.Count; i++)
                {
                    var candidateIndex = (currentTargetIndex + i) % eligibleTargets.Count;
                    if (!targetList.Contains(eligibleTargets[candidateIndex].unit))
                    {
                        return candidateIndex;
                    }
                }

                return -1;
            }

            if (!paint)
            {
                return 0;
            }

            for (var i = 0; i < eligibleTargets.Count; i++)
            {
                if (!targetList.Contains(eligibleTargets[i].unit))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
