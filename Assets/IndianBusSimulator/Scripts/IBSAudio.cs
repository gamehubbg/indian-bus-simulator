using System;
using UnityEngine;

namespace IndianBusSimulator
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class IBSAudio : MonoBehaviour
    {
        IBSBus bus;
        IBSGame game;
        AudioSource source;
        AudioClip silentClip;

        volatile float frequency = 32f;
        volatile float load;
        volatile float horn;
        volatile float rain;
        volatile float running;

        int sampleRate;
        double enginePhase;
        double hornPhaseA;
        double hornPhaseB;

        uint randomState = 123456789;
        float filteredNoise;

        public void Initialize(IBSBus owner, IBSGame session)
        {
            bus = owner;
            game = session;
            sampleRate = AudioSettings.outputSampleRate;

            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0.42f;

            // An audio source with a looping clip ensures Unity processes
            // OnAudioFilterRead consistently.
            silentClip = AudioClip.Create(
                "Runtime Engine Carrier",
                sampleRate,
                1,
                sampleRate,
                false);

            source.clip = silentClip;
            source.Play();
        }

        void Update()
        {
            if (bus == null || game == null)
                return;

            running = game.Simulating ? 1f : 0f;
            frequency = bus.EngineRPM / 60f * 3f;
            load = bus.Throttle;
            horn = bus.Horn ? 1f : 0f;
            rain = game.CurrentWeather == Weather.Rain ? 1f : 0f;
        }

        float Noise()
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;

            return (randomState & 0x00FFFFFF) / 8388607.5f - 1f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (sampleRate <= 0)
                return;

            // Only primitive fields and System.Math are accessed here.
            // Unity object APIs must not be used on the audio thread.
            float localFrequency = frequency;
            float localLoad = load;
            float localHorn = horn;
            float localRain = rain;
            float localRunning = running;

            double twoPi = Math.PI * 2.0;
            double engineStep = twoPi * localFrequency / sampleRate;
            double hornStepA = twoPi * 330.0 / sampleRate;
            double hornStepB = twoPi * 415.0 / sampleRate;

            for (int i = 0; i < data.Length; i += channels)
            {
                enginePhase += engineStep;
                hornPhaseA += hornStepA;
                hornPhaseB += hornStepB;

                if (enginePhase > twoPi) enginePhase -= twoPi;
                if (hornPhaseA > twoPi) hornPhaseA -= twoPi;
                if (hornPhaseB > twoPi) hornPhaseB -= twoPi;

                float noise = Noise();
                filteredNoise += 0.07f * (noise - filteredNoise);

                double engine =
                    Math.Sin(enginePhase) * 0.42
                    + Math.Sin(enginePhase * 2.0) * 0.20
                    + Math.Sin(enginePhase * 3.0) * 0.10
                    + filteredNoise * 0.23;

                double hornSound =
                    (Math.Sin(hornPhaseA)
                    + Math.Sin(hornPhaseB)) * 0.22 * localHorn;

                float sample = (float)(
                    engine * (0.18f + localLoad * 0.13f)
                    + hornSound
                    + noise * localRain * 0.065f);

                sample *= localRunning;

                // Soft limiting avoids harsh clipping.
                sample = sample / (1f + Math.Abs(sample));

                for (int channel = 0; channel < channels; channel++)
                    data[i + channel] = sample;
            }
        }

        void OnDestroy()
        {
            if (source != null)
                source.Stop();

            if (silentClip != null)
                Destroy(silentClip);
        }
    }
}
