using UnityEngine;

namespace NuclearHold
{
    // A short tone and a line in the game's message area (AircraftActionsReport, top centre of the
    // HUD) when the hold switches on and off. Switch events are seen through Hold.OnTime/OffTime, so
    // an on and an off in the same frame still give one cue for the state that remains.
    internal static class Cue
    {
        private const int SampleRate = 44100;
        private const float MessageSeconds = 4f;
        private static bool started, seenAvoidance;
        private static float seenOn, seenOff;
        private static AudioClip? onClip, offClip;
        private static float clipVolume = -1f;

        internal static void Tick()
        {
            // Engagement precedes the first guidance step. Report the active route's
            // outbound leg independently of the switch tone and terrain messages.
            if (Hold.Route?.TakeAlignmentMessage() is string alignment)
                Message(alignment);
            if (!started)
            {
                started = true;
                seenOn = Hold.OnTime;
                seenOff = Hold.OffTime;
                seenAvoidance = Hold.AvoidingTerrain;
                return;
            }
            bool switched = Hold.OnTime != seenOn || Hold.OffTime != seenOff;
            if (!switched && seenAvoidance == Hold.AvoidingTerrain) return;
            seenOn = Hold.OnTime;
            seenOff = Hold.OffTime;
            seenAvoidance = Hold.AvoidingTerrain;
            var settings = Plugin.Instance;
            if (settings == null || !settings.Enabled.Value) return;

            if (Hold.Active)
            {
                if (switched) Tone(true);
                HudReadouts.Refresh(); // the HUD altitude readout gives the unit
                string state = seenAvoidance ? "HOLD - TERRAIN CLIMB" : Hold.Following ? "TERRAIN FOLLOW" : switched ? "HOLD ON" : "HOLD RESUMED";
                Message(state + "  " + HoldText.HudHeading() + "  " + HoldText.HudVertical());
                return;
            }
            var reason = Hold.LastOffReason;
            if (reason == OffReason.Disabled) return;
            if (reason == OffReason.AircraftLost && !HasLiveAircraft()) return;
            Tone(false);
            Message(OffText(reason));
        }

        private static string OffText(OffReason reason) => reason switch
        {
            OffReason.Stick => "HOLD OFF - stick input",
            OffReason.CannotHold => "HOLD OFF - cannot hold target",
            OffReason.Blackout => "HOLD OFF - pilot blackout",
            OffReason.OnGround => "HOLD OFF - on ground",
            OffReason.AutoHover => "HOLD OFF - auto hover",
            _ => "HOLD OFF",
        };

        // The toggle was pressed but the hold cannot switch on.
        internal static void Refused(string reason)
        {
            try { Message("HOLD NOT AVAILABLE - " + reason); }
            catch (System.Exception error) { Plugin.Report("hold refusal message", error); }
        }

        private static bool HasLiveAircraft() => GameManager.GetLocalAircraft(out var aircraft) && aircraft != null && !aircraft.disabled;

        internal static void Final()
        {
            try { Tone(true); Message("RTB FINAL - TAKE OVER TO LAND"); }
            catch (System.Exception error) { Plugin.Report("RTB final cue", error); }
        }

        private static void Message(string text)
        {
            if (!Plugin.Instance!.ShowMessages.Value) return;
            var report = SceneSingleton<AircraftActionsReport>.i;
            if (report != null) report.ReportText(text, MessageSeconds);
        }

        private static void Tone(bool on)
        {
            var settings = Plugin.Instance!;
            float volume = settings.SoundVolume.Value;
            if (!settings.Sound.Value || volume <= 0f || Time.timeScale <= 0f) return;
            if (clipVolume != volume || onClip == null || offClip == null)
            {
                if (onClip != null) Object.Destroy(onClip);
                if (offClip != null) Object.Destroy(offClip);
                // The game's interface one-shot has no volume argument, so the volume is in the samples.
                onClip = Pair("NuclearHold.On", 660f, 880f, volume);
                offClip = Pair("NuclearHold.Off", 880f, 587.33f, volume);
                clipVolume = volume;
            }
            // The game's interface channel: its mixer group and the player's interface volume apply.
            SoundManager.PlayInterfaceOneShot(on ? onClip : offClip);
        }

        // Two short beeps; a soft second harmonic and 6 ms edges keep them from clicking.
        private static AudioClip Pair(string name, float first, float second, float volume)
        {
            const float beep = .075f, pause = .035f, edge = .006f;
            int beepSamples = (int)(beep * SampleRate), pauseSamples = (int)(pause * SampleRate), edgeSamples = (int)(edge * SampleRate);
            var samples = new float[beepSamples * 2 + pauseSamples];
            float amplitude = .32f * Mathf.Clamp01(volume);
            for (int part = 0; part < 2; part++)
            {
                float frequency = part == 0 ? first : second;
                int start = part * (beepSamples + pauseSamples);
                for (int i = 0; i < beepSamples; i++)
                {
                    float envelope = Mathf.Min(1f, Mathf.Min(i, beepSamples - 1 - i) / (float)edgeSamples);
                    float phase = 2f * Mathf.PI * frequency * i / SampleRate;
                    samples[start + i] = amplitude * envelope * (Mathf.Sin(phase) * .85f + Mathf.Sin(2f * phase) * .15f);
                }
            }
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
