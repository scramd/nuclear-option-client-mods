using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;

namespace NuclearSpectator
{
    // Moving out of the seat keeps the cockpit camera state. Let the 0.35 HUD take
    // its own outside-view path, including marker and reticle cleanup. Only this
    // one read changes. The actual camera and cockpit displays stay untouched.
    internal static class PhysicalHud
    {
        internal static void Install(Harmony harmony)
        {
            var root = typeof(Aircraft).Assembly.GetType("NuclearOption.PhysicalHUD.PhysicalHUDRoot");
            if (root == null) return;
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(root, "LateUpdate", Type.EmptyTypes),
                    transpiler: new HarmonyMethod(typeof(PhysicalHud), nameof(Transpiler)));
            }
            catch (Exception error) { Plugin.Report("3D spectator HUD patch", error); }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var mode = AccessTools.Field(typeof(CameraStateManager), nameof(CameraStateManager.cameraMode));
            var read = code.Single(i => i.opcode == OpCodes.Ldsfld && Equals(i.operand, mode));
            code.Insert(code.IndexOf(read) + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(PhysicalHud), nameof(Filter))));
            return code;
        }

        private static CameraMode Filter(CameraMode mode)
        {
            var plugin = Plugin.Instance;
            if (mode != CameraMode.cockpit || plugin == null || !plugin.Enabled.Value || !FollowView.Spectating())
                return mode;
            var cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || !(cam.followingUnit is Aircraft aircraft)) return mode;
            return plugin.ShowHud.Value && !SpectatorRuntime.HidesHud && !CockpitMove.Outside(aircraft)
                ? mode : CameraMode.orbit;
        }
    }
}
