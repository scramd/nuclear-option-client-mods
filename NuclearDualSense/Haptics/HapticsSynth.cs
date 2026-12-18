using System;

namespace NuclearDualSense.Haptics
{
    // The game thread submits controls and events. Only the render thread owns the
    // oscillators, filters and envelopes. It takes one short lock per audio buffer.
    internal sealed class HapticsSynth
    {
        internal const int SampleRate = 48000;
        internal const float PeakLimit = 0.95f;
        private const float Tau = 2f * MathF.PI;
        private const float Smooth = 0.002f; // About 10 ms at 48 kHz.
        private const int TestHalfSamples = SampleRate * 75 / 1000;

        private readonly object gate = new object();
        private readonly Hit[] pending = new Hit[32];
        private readonly Hit[] batch = new Hit[32];
        private readonly Voice[] voices = new Voice[24];
        private int pendingCount;
        private bool testPending;
        private bool testAllowed;
        private Controls next;
        private int nextVoice;
        private int testAge = 2 * TestHalfSamples;
        private float testPhase;
        private Controls target;
        private Controls current;
        private float buffetPhase, enginePhase, rollPhase;
        private float noiseLeft, noiseRight, baselineLeft, baselineRight;
        private uint random = 0xB6280813u;

        internal enum Effect { Gun, Impact, Touchdown }

        private struct Controls
        {
            internal bool FlightActive;
            internal float Overall, Weapons, Damage, Engine, Ground;
            internal float Buffet, Rpm, Roll;
        }

        private struct Hit
        {
            internal Effect Kind;
            internal float Strength, Pan;
        }

        private struct Voice
        {
            internal Effect Kind;
            internal int Age, Duration;
            internal float Strength, Phase, Step, Harmonic, Left, Right;
        }

        internal void SetControls(bool flightActive, bool allowTest, float overall, float weapons, float damage,
            float engine, float ground, float buffet, float rpm, float roll)
        {
            lock (gate)
            {
                next = new Controls
                {
                    FlightActive = flightActive,
                    Overall = Unit(overall), Weapons = Unit(weapons), Damage = Unit(damage),
                    Engine = Unit(engine), Ground = Unit(ground),
                    Buffet = flightActive ? Unit(buffet) : 0f,
                    Rpm = flightActive ? Unit(rpm) : 0f,
                    Roll = flightActive ? Unit(roll) : 0f
                };
                testAllowed = allowTest;
                if (!flightActive) pendingCount = 0;
                if (!allowTest) testPending = false;
            }
        }

        internal void Play(Effect kind, float strength, float pan = 0f)
        {
            strength = Unit(strength);
            if (strength == 0f) return;
            lock (gate)
            {
                if (!next.FlightActive || pendingCount == pending.Length) return;
                pending[pendingCount++] = new Hit
                {
                    Kind = kind,
                    Strength = strength,
                    Pan = float.IsNaN(pan) ? 0f : Math.Clamp(pan, -1f, 1f)
                };
            }
        }

        internal void PlayTest()
        {
            lock (gate)
            {
                if (testAllowed) testPending = true;
            }
        }

        // Called once per render buffer before NextFrame.
        internal void BeginBuffer()
        {
            int count;
            bool allowTest, playTest;
            lock (gate)
            {
                target = next;
                count = pendingCount;
                Array.Copy(pending, batch, count);
                pendingCount = 0;
                allowTest = testAllowed;
                playTest = testPending;
                testPending = false;
            }

            if (!allowTest) testAge = 2 * TestHalfSamples;
            if (playTest && testAge >= 2 * TestHalfSamples)
            {
                testAge = 0;
                testPhase = 0f;
            }

            for (int i = 0; i < count; i++) StartVoice(batch[i]);
        }

        // A new WASAPI stream starts without buffered events from the old connection.
        internal void ResetPlayback()
        {
            lock (gate)
            {
                pendingCount = 0;
                testPending = false;
            }
            Array.Clear(voices, 0, voices.Length);
            nextVoice = 0;
            current = default;
            testAge = 2 * TestHalfSamples;
            testPhase = buffetPhase = enginePhase = rollPhase = 0f;
            noiseLeft = noiseRight = baselineLeft = baselineRight = 0f;
        }

        internal void NextFrame(out float left, out float right)
        {
            Ramp(ref current.Overall, target.Overall);
            Ramp(ref current.Weapons, target.FlightActive ? target.Weapons : 0f);
            Ramp(ref current.Damage, target.FlightActive ? target.Damage : 0f);
            Ramp(ref current.Engine, target.Engine);
            Ramp(ref current.Ground, target.Ground);
            Ramp(ref current.Buffet, target.Buffet);
            Ramp(ref current.Rpm, target.Rpm);
            Ramp(ref current.Roll, target.Roll);

            // Two one-pole filters take out DC and high frequencies from each noise stream.
            noiseLeft += 0.025f * (RandomSigned() - noiseLeft);
            noiseRight += 0.025f * (RandomSigned() - noiseRight);
            baselineLeft += 0.004f * (noiseLeft - baselineLeft);
            baselineRight += 0.004f * (noiseRight - baselineRight);
            float textureLeft = noiseLeft - baselineLeft;
            float textureRight = noiseRight - baselineRight;
            float buffet = 0.26f * current.Buffet * current.Damage;
            float roll = 0.15f * current.Roll * current.Ground;
            float hum = 0.094f * current.Rpm * current.Engine;
            Advance(ref buffetPhase, 25f + 30f * current.Buffet);
            Advance(ref enginePhase, 28f + 65f * current.Rpm);
            Advance(ref rollPhase, 24f + 47f * current.Roll);
            float common = buffet * 0.45f * MathF.Sin(buffetPhase)
                + hum * (0.72f * MathF.Sin(enginePhase) + 0.28f * MathF.Sin(2f * enginePhase));
            left = common + (buffet * 3f + roll * 2f) * textureLeft + roll * 0.50f * MathF.Sin(rollPhase);
            right = common + (buffet * 3f + roll * 2f) * textureRight + roll * 0.50f * MathF.Sin(rollPhase + 0.8f);

            for (int i = 0; i < voices.Length; i++)
            {
                ref Voice voice = ref voices[i];
                if (voice.Age >= voice.Duration) continue;
                int age = voice.Age++;
                float decay = 1f - (float)age / voice.Duration;
                float envelope = MathF.Min(age / 96f, 1f) * decay * decay;
                float wave = MathF.Sin(voice.Phase) + voice.Harmonic * MathF.Sin(2f * voice.Phase);
                float gain = voice.Kind == Effect.Gun ? current.Weapons : current.Damage;
                float sample = gain * voice.Strength * envelope * wave;
                left += voice.Left * sample;
                right += voice.Right * sample;
                voice.Phase += voice.Step;
                if (voice.Phase >= Tau) voice.Phase -= Tau;
            }

            if (testAge < 2 * TestHalfSamples)
            {
                int age = testAge % TestHalfSamples;
                float progress = (float)age / (TestHalfSamples - 1);
                float window = MathF.Min(MathF.Min(age, TestHalfSamples - 1 - age) / 240f, 1f);
                float pulse = 0.6f * window * MathF.Sin(testPhase);
                Advance(ref testPhase, 45f + 65f * progress);
                if (testAge < TestHalfSamples) left += pulse;
                else right += pulse;
                testAge++;
            }

            left = Limit(left * current.Overall);
            right = Limit(right * current.Overall);
        }

        private void StartVoice(Hit hit)
        {
            float frequency, seconds, level, harmonic;
            switch (hit.Kind)
            {
                case Effect.Gun:
                    frequency = 85f + 17f * RandomSigned();
                    seconds = 0.072f;
                    level = 0.66f;
                    harmonic = 0.24f + 0.12f * RandomSigned();
                    hit.Pan = 0.24f * RandomSigned();
                    break;
                case Effect.Touchdown:
                    frequency = 52f;
                    seconds = 0.14f;
                    level = 0.92f;
                    harmonic = 0.18f;
                    break;
                default:
                    frequency = 48f + 9f * RandomSigned();
                    seconds = 0.19f;
                    level = 1.12f;
                    harmonic = 0.22f;
                    break;
            }

            int slot = nextVoice;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[slot].Age >= voices[slot].Duration) break;
                slot = (slot + 1) % voices.Length;
            }
            voices[slot] = new Voice
            {
                Kind = hit.Kind,
                Duration = (int)(SampleRate * seconds),
                Strength = level * hit.Strength,
                Step = Tau * frequency / SampleRate,
                Harmonic = harmonic,
                Left = 1f - MathF.Max(hit.Pan, 0f),
                Right = 1f + MathF.Min(hit.Pan, 0f)
            };
            nextVoice = (slot + 1) % voices.Length;
        }

        private static float Unit(float value) => value > 0f ? MathF.Min(value, 1f) : 0f;

        private static float Limit(float sample)
            => sample == 0f ? 0f : PeakLimit * MathF.Tanh(sample / PeakLimit);

        private static void Ramp(ref float current, float target)
        {
            current += Smooth * (target - current);
            if (target == 0f && current < 0.00001f) current = 0f;
        }

        private static void Advance(ref float phase, float frequency)
        {
            phase += Tau * frequency / SampleRate;
            if (phase >= Tau) phase -= Tau;
        }

        private float RandomSigned()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (random >> 8) * (2f / 16777216f) - 1f;
        }
    }
}
