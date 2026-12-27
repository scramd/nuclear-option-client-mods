using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace NuclearInfantry
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ManualLogSource Log = null!;

        private void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true,
                "Show Ibis infantry leaving the cabin, guarding a capture and boarding again in pairs.");
            Enabled.SettingChanged += (_, __) => CaptureWatch.Reset();
            SceneManager.activeSceneChanged += (_, __) => CaptureWatch.Reset();
            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            harmony.PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo($"Loaded {MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION}. " +
                $"Enabled={Enabled.Value}, {harmony.GetPatchedMethods().Count()} Harmony hook.");
        }

        // BepInEx's manager can be destroyed on the first frame. The camera drives the mod.
        private void OnDestroy() => Log.LogInfo("Plugin component destroyed. Capture watch remains active.");
    }
}
