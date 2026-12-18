using System;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Rewired.ControllerExtensions;
using UnityEngine;

namespace NuclearDualSense.Haptics
{
    internal readonly struct HapticsConfig
    {
        internal readonly bool Enabled;
        internal readonly float OverallStrength, WeaponsStrength, BuffetAndDamageStrength, EngineStrength, GroundRollStrength;

        internal HapticsConfig(bool enabled, float overallStrength, float weaponsStrength,
            float buffetAndDamageStrength, float engineStrength, float groundRollStrength)
        {
            Enabled = enabled;
            OverallStrength = overallStrength;
            WeaponsStrength = weaponsStrength;
            BuffetAndDamageStrength = buffetAndDamageStrength;
            EngineStrength = engineStrength;
            GroundRollStrength = groundRollStrength;
        }
    }

    // Tick and all game event entry points run on Unity's main thread.
    internal static class HapticsController
    {
        private static readonly HapticsSynth Synth = new HapticsSynth();
        private static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        private static WasapiDualSenseOutput? output;
        private static Aircraft? aircraft;
        private static LandingGear[] wheels = Array.Empty<LandingGear>();
        private static bool wasGrounded, sampledWheels;
        private static float recentSinkRate, buffetPeak, buffetEnvelope, lastFrameTime;
        private static float testDeadline = -1f;
        private static bool canPlayFlight;
        private static bool warnedPlatform;
        private static DualSenseExtension? advancedModeDevice;
        private static PropertyInfo? nativeBufferPointer;
        private static PropertyInfo? nativeBufferLength;
        private static bool loggedHidMask;

        internal static bool IsStreamingUsbAudio => output?.IsStreaming == true;

        // Rewired's DualSenseDriver unconditionally sets valid_flag0 |= 0x02 (HapticsSelect) on
        // every HID output report, even in Advanced mode. That flag switches the DualSense
        // firmware away from USB audio channels 3 & 4 onto the silent HID motor bytes as soon
        // as the first trigger effect is sent. Clearing bits 0x01|0x02 on valid_flag0 (and
        // 0x04 on valid_flag2) while USB HD haptics is streaming keeps both adaptive triggers
        // and USB HD haptics working together.
        internal static void InstallRewiredHidPatch(Harmony harmony)
        {
            try
            {
                Type? driverType = AccessTools.TypeByName("Rewired.HID.Drivers.DualSenseDriver");
                if (driverType == null)
                {
                    Plugin.Log?.LogWarning("DualSenseDriver type not found; adaptive triggers may mute USB HD haptics.");
                    return;
                }

                MethodInfo? target = null;
                int matches = 0;
                foreach (var method in driverType.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.ReturnType != typeof(void)) continue;
                    var p = method.GetParameters();
                    if (p.Length == 2 && p[0].ParameterType.Name == "NativeBuffer" && p[1].ParameterType == typeof(int))
                    {
                        target = method;
                        matches++;
                    }
                }
                if (matches != 1 || target == null)
                {
                    Plugin.Log?.LogWarning($"Expected 1 DualSenseDriver HID packet builder, found {matches}; skipping HapticsSelect mask.");
                    return;
                }

                var bufferType = target.GetParameters()[0].ParameterType;
                nativeBufferPointer = bufferType.GetProperty("Pointer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                nativeBufferLength = bufferType.GetProperty("Length", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (nativeBufferPointer == null || nativeBufferLength == null)
                {
                    Plugin.Log?.LogWarning("Rewired NativeBuffer.Pointer/Length not found; skipping HapticsSelect mask.");
                    return;
                }

                var postfix = new HarmonyMethod(typeof(HapticsController), nameof(PostBuildDualSenseHidReport));
                harmony.Patch(target, postfix: postfix);
                Plugin.Log?.LogInfo("Patched Rewired DualSense HID output builder to keep USB HD haptics active alongside adaptive triggers.");
            }
            catch (Exception error)
            {
                Plugin.Report("haptics Rewired HID patch", error);
            }
        }

        private static void PostBuildDualSenseHidReport(object __0, int __1)
        {
            if (!IsStreamingUsbAudio || __0 == null || nativeBufferPointer == null || nativeBufferLength == null) return;
            try
            {
                var ptr = (IntPtr)nativeBufferPointer.GetValue(__0);
                int len = (int)nativeBufferLength.GetValue(__0);
                if (ptr == IntPtr.Zero || __1 < 0 || __1 + 38 >= len) return;

                byte flag0 = Marshal.ReadByte(ptr, __1);
                byte masked0 = (byte)(flag0 & ~0x03); // clear CompatibleVibrationMode1 (0x01) & HapticsSelect (0x02)
                if (masked0 != flag0) Marshal.WriteByte(ptr, __1, masked0);

                byte flag2 = Marshal.ReadByte(ptr, __1 + 38);
                byte masked2 = (byte)(flag2 & ~0x04); // clear CompatibleVibrationMode2 (0x04)
                if (masked2 != flag2) Marshal.WriteByte(ptr, __1 + 38, masked2);

                if (!loggedHidMask)
                {
                    loggedHidMask = true;
                    Plugin.Log?.LogInfo($"Preserved USB HD haptics in DualSense HID report (flag0 0x{flag0:X2}->0x{masked0:X2}, flag2 0x{flag2:X2}->0x{masked2:X2}).");
                }
            }
            catch (Exception error)
            {
                Plugin.Report("haptics HID flag mask", error);
            }
        }

        internal static void Tick(HapticsConfig settings)
        {
            if (!settings.Enabled)
            {
                Shutdown();
                return;
            }

            if (!IsWindows)
            {
                if (!warnedPlatform) Plugin.Log?.LogWarning("USB HD haptics requires Windows WASAPI.");
                warnedPlatform = true;
                testDeadline = -1f;
                return;
            }

            float now = Time.unscaledTime;
            float dt = Mathf.Clamp(now - lastFrameTime, 0f, 0.1f);
            lastFrameTime = now;
            bool allowTest = Application.isFocused;
            if (!allowTest) testDeadline = -1f;
            output ??= new WasapiDualSenseOutput(Synth);
            while (output.TryReadMessage(out var message))
            {
                if (message.Warning) Plugin.Log?.LogWarning(message.Message);
                else Plugin.Log?.LogInfo(message.Message);
            }

            // Rewired defaults to Compatible2 vibration mode, whose HID output flag switches the
            // DualSense firmware out of USB audio haptics. Switch to Advanced while streaming so
            // channels 3 and 4 actually reach the voice-coil actuators.
            SyncVibrationMode(output.IsStreaming);

            float rpm = 0f, roll = 0f, touchdown = 0f;
            Aircraft? local = null;
            canPlayFlight = TouchpadMapController.FocusedAndNotPaused() && Time.timeScale > 0f
                && GameManager.GetLocalAircraft(out local) && local != null && !local.disabled;
            if (canPlayFlight && local != null)
            {
                if (aircraft != local)
                {
                    ClearAircraft();
                    aircraft = local;
                    wheels = local.GetComponentsInChildren<LandingGear>(true);
                }

                bool grounded = false;
                foreach (LandingGear gear in wheels)
                {
                    if (gear != null && gear.isActiveAndEnabled && gear.WeightOnWheel(0.025f))
                    {
                        grounded = true;
                        break;
                    }
                }

                Rigidbody body = local.CockpitRB();
                float sinkRate = body != null ? Mathf.Max(0f, -body.linearVelocity.y) : 0f;
                if (grounded)
                {
                    if (sampledWheels && !wasGrounded)
                        touchdown = Mathf.Clamp01((Mathf.Max(recentSinkRate, sinkRate) - 0.4f) / 5.6f);
                    recentSinkRate = 0f;
                    // Aircraft.speed already uses velocity relative to a moving surface.
                    roll = Mathf.Clamp01((local.speed - 1.5f) / 52f);
                }
                else
                {
                    // The physics step can absorb the impact before this frame is sampled.
                    recentSinkRate = Mathf.Max(sinkRate, recentSinkRate - 18f * dt);
                }
                wasGrounded = grounded;
                sampledWheels = true;

                // Propellers and rotor shafts register in engines. Jet spools register
                // in engineStates. Take the faster one as the dominant texture.
                foreach (IEngine engine in local.engines)
                    rpm = Mathf.Max(rpm, engine.GetRPMRatio());
                foreach (IEngine engine in local.engineStates)
                    rpm = Mathf.Max(rpm, engine.GetRPMRatio());

                buffetEnvelope = Mathf.Max(buffetPeak, Mathf.MoveTowards(buffetEnvelope, 0f, dt * 2.8f));
                buffetPeak = 0f;
            }
            else if (aircraft != null || sampledWheels)
            {
                ClearAircraft();
            }

            Synth.SetControls(canPlayFlight, allowTest, settings.OverallStrength, settings.WeaponsStrength,
                settings.BuffetAndDamageStrength, settings.EngineStrength, settings.GroundRollStrength,
                buffetEnvelope, rpm, roll);
            if (touchdown > 0f) OnTouchdown(touchdown);

            if (testDeadline >= 0f && now > testDeadline) testDeadline = -1f;
            if (testDeadline >= 0f && output.IsStreaming)
            {
                Synth.PlayTest();
                testDeadline = -1f;
            }
        }

        internal static void OnGunFired(float intensity = 1f)
        {
            if (AcceptsFlightEffect()) Synth.Play(HapticsSynth.Effect.Gun, intensity);
        }

        internal static void OnAircraftShake(float low, float high)
        {
            if (AcceptsFlightEffect()) AddBuffet(Mathf.Max(low * 2.5f, high * 2.5f));
        }

        internal static void OnCameraShake(float low, float high)
        {
            if (!AcceptsFlightEffect()) return;
            // AoA feedback uses the high component. Explosions and sonic booms use
            // the low component as an impulse.
            AddBuffet(high * 2.5f);
            Synth.Play(HapticsSynth.Effect.Impact, low);
        }

        internal static void OnImpact(float intensity, float pan = 0f)
        {
            if (AcceptsFlightEffect()) Synth.Play(HapticsSynth.Effect.Impact, intensity, pan);
        }

        internal static void OnTouchdown(float intensity = 1f)
        {
            if (AcceptsFlightEffect()) Synth.Play(HapticsSynth.Effect.Touchdown, intensity);
        }

        internal static void TriggerTestPulse()
        {
            // F1 can test with no live aircraft or while the game is paused.
            if (Application.isFocused) testDeadline = Time.unscaledTime + 5f;
        }

        internal static void Shutdown()
        {
            canPlayFlight = false;
            testDeadline = -1f;
            SyncVibrationMode(false);
            if (output != null)
            {
                Synth.SetControls(false, false, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
                output.Dispose();
                output = null;
            }
            ClearAircraft();
        }

        private static void SyncVibrationMode(bool wantAdvanced)
        {
            var ext = DualSenseDevice.Extension;
            if (!wantAdvanced || ext == null)
            {
                if (advancedModeDevice != null && Rewired.ReInput.isReady)
                {
                    try { advancedModeDevice.SetVibrationMode(DualSenseVibrationMode.Compatible2); }
                    catch (Exception error) { Plugin.Report("haptics vibration mode restore", error); }
                }
                advancedModeDevice = null;
                return;
            }
            if (!ReferenceEquals(ext, advancedModeDevice) || ext.GetVibrationMode() != DualSenseVibrationMode.Advanced)
            {
                try
                {
                    ext.SetVibrationMode(DualSenseVibrationMode.Advanced);
                    if (!ReferenceEquals(ext, advancedModeDevice))
                        Plugin.Log?.LogInfo("Switched DualSense vibration mode to Advanced for USB HD haptics.");
                    advancedModeDevice = ext;
                }
                catch (Exception error) { Plugin.Report("haptics vibration mode", error); }
            }
        }

        private static bool AcceptsFlightEffect()
            => canPlayFlight && aircraft != null && !aircraft.disabled && output?.IsStreaming == true
                && TouchpadMapController.FocusedAndNotPaused() && Time.timeScale > 0f;

        private static void AddBuffet(float amount)
        {
            if (amount > 0f) buffetPeak = Mathf.Max(buffetPeak, Mathf.Min(amount, 1f));
        }

        private static void ClearAircraft()
        {
            aircraft = null;
            wheels = Array.Empty<LandingGear>();
            sampledWheels = wasGrounded = false;
            recentSinkRate = buffetEnvelope = buffetPeak = 0f;
        }
    }
}
