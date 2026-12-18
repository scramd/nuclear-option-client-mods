using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NuclearDualSense
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static Settings? Instance { get; private set; }
        internal static ManualLogSource? Log { get; private set; }

        private static readonly HashSet<string> Reported = new HashSet<string>();

        private void Awake()
        {
            Log = Logger;
            Instance = new Settings(Config, Logger);

            // Static events outlive this component; free the triggers when a scene ends
            // (for example leaving a mission for the main menu, where nothing ticks) and on quit.
            SceneManager.activeSceneChanged += (_, __) => Runner.ReleaseTriggers("scene change");
            SceneManager.sceneUnloaded += _ => Runner.ReleaseTriggers("scene unload");
            Application.quitting += () =>
            {
                Runner.ReleaseTriggers("quit");
                Haptics.HapticsController.Shutdown();
            };

            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            harmony.PatchAll(typeof(Plugin).Assembly);
            Haptics.HapticsController.InstallRewiredHidPatch(harmony);
            Logger.LogInfo($"Harmony installation owns {harmony.GetPatchedMethods().Count()} patched methods; effective settings: {string.Join("; ", Config.Select(entry => $"[{entry.Key.Section}] {entry.Key.Key}={Convert.ToString(entry.Value.BoxedValue, System.Globalization.CultureInfo.InvariantCulture)}"))}");

            var build = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Plugin).Assembly)?.InformationalVersion;
            Logger.LogInfo($"Loaded {MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} (build {build})");
        }

        // Second driver of the per-frame work; the first is the game's camera LateUpdate.
        private void LateUpdate() => Runner.Tick();

        // The patches keep working without this component, so nothing is torn down here.
        private void OnDestroy()
            => Logger.LogInfo($"Plugin component destroyed at frame {Time.frameCount}, realtime {Time.realtimeSinceStartup:F2}s; the touchpad map and triggers keep working.");

        // Plugin components do not get OnApplicationQuit after an early destroy; the
        // Application.quitting handler above covers that case too.
        private void OnApplicationQuit()
        {
            Runner.ReleaseTriggers("quit");
            Haptics.HapticsController.Shutdown();
        }

        // One log line per failing feature, so a broken hook cannot flood the log.
        internal static void Report(string feature, Exception error)
        {
            if (Reported.Add(feature)) Log?.LogError($"{feature} failed: {error}");
        }
    }

    internal static class Runner
    {
        private static int lastFrame = -1;

        internal static void Tick()
        {
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            var settings = Plugin.Instance;
            if (settings == null) return;

            try { TouchpadMapController.Tick(settings); }
            catch (Exception error) { Plugin.Report("touchpad map tick", error); }

            try { TriggerController.Tick(settings); }
            catch (Exception error)
            {
                Plugin.Report("adaptive triggers", error);
                ReleaseTriggers("trigger failure");
            }

            try { Haptics.HapticsController.Tick(settings.GetHapticsConfig()); }
            catch (Exception error)
            {
                Plugin.Report("usb hd haptics", error);
                Haptics.HapticsController.Shutdown();
            }
        }

        internal static void ReleaseTriggers(string reason)
        {
            try { TriggerController.Release(); }
            catch (Exception error) { Plugin.Report($"trigger reset ({reason})", error); }
        }
    }
}
