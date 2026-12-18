using Rewired.ControllerExtensions;
using UnityEngine;

namespace NuclearDualSense
{
    // Drives L2 (left rudder) and R2 (right rudder) resistance through Rewired's DualSense
    // trigger effects. HID writes happen only when the quantized effect changes, at most
    // 30 times per second, and both triggers go free whenever the mod should not act.
    internal static class TriggerController
    {
        private const float MinSendInterval = 1f / 30f;
        // Smoothing time constant (seconds) of the force, so the output does not jitter.
        private const float SmoothingTime = 0.12f;

        private sealed class TriggerState
        {
            internal readonly DualSenseTriggerType Trigger;
            internal readonly byte[] Wanted = new byte[TriggerMath.Zones];
            internal readonly byte[] Sent = new byte[TriggerMath.Zones];
            internal bool HasSent;
            internal bool SentOff;
            internal float Smoothed;
            internal int Level = -1;
            internal float LastSend = -1f;

            internal TriggerState(DualSenseTriggerType trigger) => Trigger = trigger;

            internal void Clear()
            {
                HasSent = false;
                SentOff = false;
                Smoothed = 0f;
                Level = -1;
                LastSend = -1f;
            }
        }

        private static readonly TriggerState Left = new TriggerState(DualSenseTriggerType.Left);
        private static readonly TriggerState Right = new TriggerState(DualSenseTriggerType.Right);
        private static readonly RudderForceSampler Sampler = new RudderForceSampler();
        private static DualSenseExtension? device;
        private static int deviceEpoch = -1;
        // True while an effect other than Off may be active on the device.
        private static bool effectMayBeOn;
        private static float lastTick = -1f;
        private static bool loggedFirstEffect;
        private static int loggedTestLevel;

        internal static void Tick(Settings settings)
        {
            var pad = DualSenseDevice.Sample();
            var ext = pad.Extension;
            if (!ReferenceEquals(ext, device) || pad.ConnectionEpoch != deviceEpoch)
            {
                // A different, reconnected, or missing DualSense: free old triggers and
                // drop cached sent bytes so a reconnected controller gets fresh effects.
                Release();
                device = ext;
                deviceEpoch = pad.ConnectionEpoch;
                effectMayBeOn = ext != null;
            }
            if (ext == null) return;

            int test = settings.TestStrengthOverride.Value;
            if (test <= 0) loggedTestLevel = 0;
            bool adaptive = settings.TriggersEnabled.Value;
            bool linear = !adaptive && settings.LinearWhenDisabled.Value;
            Aircraft? aircraft = null;
            bool flying = settings.Enabled.Value && (adaptive || linear || test > 0) && TouchpadMapController.FocusedAndNotPaused()
                && GameManager.GetLocalAircraft(out aircraft) && aircraft != null && !aircraft.disabled;
            if (!flying)
            {
                Release();
                Sampler.Forget();
                return;
            }

            float now = Time.unscaledTime;
            float dt = lastTick >= 0f ? Mathf.Min(now - lastTick, 0.25f) : 0f;
            lastTick = now;

            if (test > 0)
            {
                // Feel test: the same raw level on every zone of both triggers.
                Sampler.Forget();
                TriggerMath.ConstantProfile(test, Left.Wanted);
                TriggerMath.ConstantProfile(test, Right.Wanted);
                Left.Level = Right.Level = -1;
                if (test != loggedTestLevel)
                {
                    loggedTestLevel = test;
                    Plugin.Log?.LogInfo($"Trigger feel test: raw level {test} of {TriggerMath.MaxStrength} on all zones.");
                }
            }
            else if (adaptive)
            {
                var feel = Sampler.Sample(aircraft!, settings);
                Shape(Left, feel.Left, settings, dt);
                Shape(Right, feel.Right, settings, dt);
                var diagnostic = Sampler.TakeDiagnostic();
                if (diagnostic != null)
                    Plugin.Log?.LogInfo($"{diagnostic}; smoothed force L2 {Left.Smoothed:F3} R2 {Right.Smoothed:F3}, zones L2 [{string.Join(",", Left.Wanted)}] R2 [{string.Join(",", Right.Wanted)}].");
            }
            else
            {
                Sampler.Forget();
                TriggerMath.LinearProfile(settings.LinearStrength.Value, Left.Wanted);
                TriggerMath.LinearProfile(settings.LinearStrength.Value, Right.Wanted);
                Left.Level = Right.Level = -1;
            }
            Send(ext, Left, now);
            Send(ext, Right, now);
        }

        private static void Shape(TriggerState state, PedalFeel feel, Settings settings, float dt)
        {
            float force = TriggerMath.Force(feel.Load, feel.Health, settings.OverallStrength.Value, settings.MinimumResistance.Value);
            state.Smoothed = state.Level < 0 ? force : TriggerMath.Smooth(state.Smoothed, force, dt, SmoothingTime);
            state.Level = TriggerMath.Quantize(state.Level, state.Smoothed);
            TriggerMath.Profile(state.Level / (float)TriggerMath.ForceSteps, settings.StiffnessCurve.Value, state.Wanted);
        }

        private static void Send(DualSenseExtension ext, TriggerState state, float now)
        {
            bool off = TriggerMath.AllZero(state.Wanted);
            if (off ? state.HasSent && state.SentOff : state.HasSent && !state.SentOff && TriggerMath.Same(state.Wanted, state.Sent)) return;
            if (state.LastSend >= 0f && now - state.LastSend < MinSendInterval) return;

            bool ok;
            if (off)
            {
                ok = ext.SetTriggerEffect(state.Trigger, new DualSenseTriggerEffectOff());
            }
            else
            {
                var effect = new DualSenseTriggerEffectMultiplePositionFeedback
                {
                    strength = new DualSenseTriggerEffectPositionValueSet(state.Wanted),
                };
                ok = ext.SetTriggerEffect(state.Trigger, effect);
            }
            state.LastSend = now;
            if (!ok) return;
            if (!off) effectMayBeOn = true;
            state.HasSent = true;
            state.SentOff = off;
            System.Array.Copy(state.Wanted, state.Sent, TriggerMath.Zones);
            if (!off && !loggedFirstEffect)
            {
                loggedFirstEffect = true;
                Plugin.Log?.LogInfo($"First trigger effect sent ({state.Trigger}: {string.Join(",", state.Wanted)}).");
            }
        }

        // Frees both triggers of the current DualSense. Safe to call at any time.
        internal static void Release()
        {
            var ext = device;
            if (ext != null && effectMayBeOn && Rewired.ReInput.isReady)
            {
                try
                {
                    ext.SetTriggerEffect(DualSenseTriggerType.Left, new DualSenseTriggerEffectOff());
                    ext.SetTriggerEffect(DualSenseTriggerType.Right, new DualSenseTriggerEffectOff());
                }
                catch (System.Exception error)
                {
                    Plugin.Report("trigger reset", error);
                }
            }
            effectMayBeOn = false;
            lastTick = -1f;
            Left.Clear();
            Right.Clear();
            Left.HasSent = Right.HasSent = true;
            Left.SentOff = Right.SentOff = true;
        }
    }
}
