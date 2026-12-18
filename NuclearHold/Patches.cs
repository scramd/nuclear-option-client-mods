using System;
using HarmonyLib;

namespace NuclearHold
{
    // First driver of the per-frame work (bindings, displays). The plugin's own
    // LateUpdate is the second one; Frame.Tick runs once per frame.
    [HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
    internal static class CameraLateUpdatePatch
    {
        private static void Postfix() => Frame.Tick();
    }

    // The game has just written the player's stick into controlInputs for this physics
    // step. The hold reads those values (stick pushes) and, while it is on, replaces
    // pitch and roll with its own before the game's fly-by-wire filters run.
    [HarmonyPatch(typeof(PilotPlayerState), "PlayerAxisControls")]
    internal static class PlayerAxisControlsPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PilotPlayerState __instance)
        {
            try { HoldController.FixedStep(__instance); }
            catch (Exception error)
            {
                Plugin.Report("hold control step", error);
                Hold.Disengage(OffReason.CannotHold);
            }
        }
    }
}
