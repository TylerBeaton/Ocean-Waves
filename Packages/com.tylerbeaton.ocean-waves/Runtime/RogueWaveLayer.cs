using System;
using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Focused rogue wave group modeled on NewWave theory (Tromans et al., 1991).
    /// Sums a dispersive JONSWAP-weighted packet whose component phases constructively lock
    /// to reach exact Crest Height at Focus Position XZ and Focus Time, flanked by deep troughs,
    /// then naturally disperses before and after the focus event.
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Rogue Wave (NewWave)", fileName = "Rogue Wave Layer")]
    public sealed class RogueWaveLayer : WaveLayer
    {
        private const double MinimumFrequencyRatio = 0.55;
        private const double MaximumFrequencyRatio = 2.15;

        [Header("Focus Event")]
        [SerializeField, Min(0f), Tooltip("Target crest elevation in metres at the focus point and time.")]
        private float crestHeight = 3.5f;

        [SerializeField, Tooltip("World-space XZ coordinate where the rogue wave constructively focuses.")]
        private Vector2 focusPositionXZ;

        [SerializeField, Tooltip("Simulation time (seconds) when the rogue wave reaches peak crest height.")]
        private float focusTime = 6.0f;

        [SerializeField, Min(0f), Tooltip("Optional loop period (seconds) for continuous preview (use >= 20s so the packet fully exits the 72m patch before looping). Set to 0 for a single one-shot event.")]
        private float repeatPeriod = 24.0f;

        [Header("Packet Spectrum")]
        [SerializeField, Min(SpectralWaveSynthesis.MinimumPeakPeriod)]
        private float peakPeriod = 5.5f;

        [SerializeField, Range(1f, 7f), Tooltip("JONSWAP peak enhancement factor (gamma).")]
        private float peakEnhancement = 3.3f;

        [SerializeField, Tooltip("Primary travel direction in degrees clockwise from world +Z toward +X.")]
        private float travelHeading;

        [SerializeField, Range(SpectralWaveSynthesis.MinimumDirectionalSpread, SpectralWaveSynthesis.MaximumDirectionalSpread)]
        [Tooltip("Cos^(2s) directional spreading exponent. Higher = long-crested wall; lower = 3D pyramid rogue crest.")]
        private float directionalSpread = 20f;

        [SerializeField, Range(0f, 1f), Tooltip("Optional Gerstner horizontal steepness (0 = Airy vertical-only, >0 = sharp pinched crest).")]
        private float steepness = 0.45f;

        [SerializeField, Range(SpectralWaveSynthesis.MinimumComponentCount, SpectralWaveSynthesis.MaximumComponentCount)]
        private int componentCount = 24;

        [SerializeField] private int seed = 42;

        private SpectralWaveComponent[] cachedComponents;
        private float cachedHorizontalSlopeBound;

        public Vector2 FocusPositionXZ => focusPositionXZ;
        public float FocusTime => focusTime;
        public float CrestHeight => Mathf.Max(0f, crestHeight);

        public override float HorizontalSlopeBound
        {
            get
            {
                EnsureCache();
                return cachedHorizontalSlopeBound;
            }
        }

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            SpectralWaveComponent[] components = EnsureCache();
            Vector2 relXZ = worldXZ - focusPositionXZ;

            if (repeatPeriod <= 0.01f)
            {
                return SamplePacketDisplacement(relXZ, simulationTime - focusTime, components);
            }

            GetOverlappingCycles(simulationTime, out float dtA, out float wA, out _, out float dtB, out float wB, out _);
            float y = 0f;
            if (wA > 0f)
            {
                y += wA * SamplePacketDisplacement(relXZ, dtA, components);
            }
            if (wB > 0f)
            {
                y += wB * SamplePacketDisplacement(relXZ, dtB, components);
            }
            return y;
        }

        public override Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime)
        {
            SpectralWaveComponent[] components = EnsureCache();
            if (cachedHorizontalSlopeBound <= 0f)
            {
                return Vector2.zero;
            }

            Vector2 relXZ = worldXZ - focusPositionXZ;
            if (repeatPeriod <= 0.01f)
            {
                return SamplePacketHorizontalDisplacement(relXZ, simulationTime - focusTime, components);
            }

            GetOverlappingCycles(simulationTime, out float dtA, out float wA, out _, out float dtB, out float wB, out _);
            var offset = Vector2.zero;
            if (wA > 0f)
            {
                offset += wA * SamplePacketHorizontalDisplacement(relXZ, dtA, components);
            }
            if (wB > 0f)
            {
                offset += wB * SamplePacketHorizontalDisplacement(relXZ, dtB, components);
            }
            return offset;
        }

        public override void PrepareForSampling() => EnsureCache();

        public override Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            SpectralWaveComponent[] components = EnsureCache();
            bool hasHorizontal = cachedHorizontalSlopeBound > 0f;
            Vector2 relXZ = referenceXZ - focusPositionXZ;

            if (repeatPeriod <= 0.01f)
            {
                return SamplePacketMeshOffset(relXZ, simulationTime - focusTime, components, hasHorizontal);
            }

            GetOverlappingCycles(simulationTime, out float dtA, out float wA, out _, out float dtB, out float wB, out _);
            var offset = Vector3.zero;
            if (wA > 0f)
            {
                offset += wA * SamplePacketMeshOffset(relXZ, dtA, components, hasHorizontal);
            }
            if (wB > 0f)
            {
                offset += wB * SamplePacketMeshOffset(relXZ, dtB, components, hasHorizontal);
            }
            return offset;
        }

        private static Vector3 SamplePacketMeshOffset(Vector2 relXZ, float dt, SpectralWaveComponent[] components, bool hasHorizontal)
        {
            float y = 0f;
            float hx = 0f;
            float hz = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * (relXZ.x * c.Direction.x + relXZ.y * c.Direction.y) - c.AngularFrequency * dt;
                y += c.Amplitude * Mathf.Cos(phase);
                if (hasHorizontal)
                {
                    float h = -c.HorizontalAmplitude * Mathf.Sin(phase);
                    hx += c.Direction.x * h;
                    hz += c.Direction.y * h;
                }
            }
            return new Vector3(hx, y, hz);
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            SpectralWaveComponent[] components = EnsureCache();
            bool hasHorizontal = cachedHorizontalSlopeBound > 0f;
            Vector2 relXZ = referenceXZ - focusPositionXZ;

            if (repeatPeriod <= 0.01f)
            {
                return SamplePacketKinematics(relXZ, simulationTime - focusTime, 1f, 0f, components, hasHorizontal);
            }

            GetOverlappingCycles(simulationTime, out float dtA, out float wA, out float dwA, out float dtB, out float wB, out float dwB);
            var total = default(WaveLayerSample);
            if (wA > 0f || dwA != 0f)
            {
                Accumulate(ref total, SamplePacketKinematics(relXZ, dtA, wA, dwA, components, hasHorizontal));
            }
            if (wB > 0f || dwB != 0f)
            {
                Accumulate(ref total, SamplePacketKinematics(relXZ, dtB, wB, dwB, components, hasHorizontal));
            }
            return total;
        }

        private static float SamplePacketDisplacement(Vector2 relXZ, float dt, SpectralWaveComponent[] components)
        {
            float y = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * Vector2.Dot(relXZ, c.Direction) - c.AngularFrequency * dt;
                y += c.Amplitude * Mathf.Cos(phase);
            }
            return y;
        }

        private static Vector2 SamplePacketHorizontalDisplacement(Vector2 relXZ, float dt, SpectralWaveComponent[] components)
        {
            var offset = Vector2.zero;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * Vector2.Dot(relXZ, c.Direction) - c.AngularFrequency * dt;
                offset += c.Direction * (-c.HorizontalAmplitude * Mathf.Sin(phase));
            }
            return offset;
        }

        private static WaveLayerSample SamplePacketKinematics(
            Vector2 relXZ,
            float dt,
            float window,
            float dWindowDt,
            SpectralWaveComponent[] components,
            bool hasHorizontal)
        {
            float rawY = 0f;
            var rawH = Vector2.zero;
            var rawSlope = Vector2.zero;
            var rawDhDx = Vector2.zero;
            var rawDhDz = Vector2.zero;
            var rawVel = Vector3.zero;

            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * Vector2.Dot(relXZ, c.Direction) - c.AngularFrequency * dt;
                float sinP = Mathf.Sin(phase);
                float cosP = Mathf.Cos(phase);

                rawY += c.Amplitude * cosP;
                rawSlope += c.Direction * (-c.Amplitude * c.WaveNumber * sinP);

                float vy = c.Amplitude * c.AngularFrequency * sinP;
                if (hasHorizontal)
                {
                    rawH += c.Direction * (-c.HorizontalAmplitude * sinP);
                    float hDerivScale = -c.HorizontalAmplitude * c.WaveNumber * cosP;
                    rawDhDx += c.Direction * (hDerivScale * c.Direction.x);
                    rawDhDz += c.Direction * (hDerivScale * c.Direction.y);

                    float hSpeed = c.HorizontalAmplitude * c.AngularFrequency * cosP;
                    rawVel += new Vector3(c.Direction.x * hSpeed, vy, c.Direction.y * hSpeed);
                }
                else
                {
                    // Linear Airy deep-water orbital velocity for eta = A * cos(theta): v_xz = +A * omega * cos(theta) * dir.
                    float hSpeed = c.Amplitude * c.AngularFrequency * cosP;
                    rawVel += new Vector3(c.Direction.x * hSpeed, vy, c.Direction.y * hSpeed);
                }
            }

            Vector3 velocity = window * rawVel;
            if (dWindowDt != 0f)
            {
                velocity.y += dWindowDt * rawY;
                if (hasHorizontal)
                {
                    velocity.x += dWindowDt * rawH.x;
                    velocity.z += dWindowDt * rawH.y;
                }
            }

            return new WaveLayerSample
            {
                VerticalDisplacement = window * rawY,
                HorizontalDisplacement = window * rawH,
                VerticalSlope = window * rawSlope,
                HorizontalDerivativeX = window * rawDhDx,
                HorizontalDerivativeZ = window * rawDhDz,
                Velocity = velocity
            };
        }

        private static void Accumulate(ref WaveLayerSample total, in WaveLayerSample add)
        {
            total.VerticalDisplacement += add.VerticalDisplacement;
            total.HorizontalDisplacement += add.HorizontalDisplacement;
            total.VerticalSlope += add.VerticalSlope;
            total.HorizontalDerivativeX += add.HorizontalDerivativeX;
            total.HorizontalDerivativeZ += add.HorizontalDerivativeZ;
            total.Velocity += add.Velocity;
        }

        /// <summary>
        /// Evaluates the two overlapping consecutive rogue cycles (departing cycle A with dt in [0, P)
        /// and approaching cycle B with dt in [-P, 0)) using a C1-smooth raised-cosine partition of unity:
        /// W(dt) = 0.5 * (1 + cos(pi * dt / P)). At dt = 0, W(0) = 1 while the neighbor has W(-P) = 0,
        /// eliminating global fade-out / ping-pong seams while preserving exact peak crestHeight.
        /// </summary>
        private void GetOverlappingCycles(
            float simulationTime,
            out float dtA, out float wA, out float dwA,
            out float dtB, out float wB, out float dwB)
        {
            float p = repeatPeriod;
            float cycle = Mathf.Floor((simulationTime - focusTime) / p);
            dtA = simulationTime - (focusTime + cycle * p); // [0, p)
            dtB = dtA - p;                                    // [-p, 0)

            float k = Mathf.PI / p;
            float cosA = Mathf.Cos(k * dtA);
            float sinA = Mathf.Sin(k * dtA);
            wA = 0.5f * (1f + cosA);
            dwA = -0.5f * k * sinA;

            // Since dtB = dtA - p, cos(k * dtB) = -cosA and sin(k * dtB) = -sinA.
            wB = 0.5f * (1f - cosA);
            dwB = 0.5f * k * sinA;
        }

        private SpectralWaveComponent[] EnsureCache()
        {
            if (cachedComponents != null)
            {
                return cachedComponents;
            }

            int count = Mathf.Clamp(componentCount, SpectralWaveSynthesis.MinimumComponentCount, SpectralWaveSynthesis.MaximumComponentCount);
            float targetCrest = Mathf.Max(0f, crestHeight);
            float safeTp = Mathf.Max(SpectralWaveSynthesis.MinimumPeakPeriod, peakPeriod);
            double gamma = Math.Max(1.0, peakEnhancement);
            double spreadExponent = Mathf.Clamp(directionalSpread, SpectralWaveSynthesis.MinimumDirectionalSpread, SpectralWaveSynthesis.MaximumDirectionalSpread);
            float clampedSteepness = Mathf.Clamp01(steepness);

            var random = new System.Random(seed);
            var weights = new double[count];
            var waveNumbers = new float[count];
            var angularFrequencies = new float[count];
            var directions = new Vector2[count];

            double binWidth = (MaximumFrequencyRatio - MinimumFrequencyRatio) / count;
            double totalWeight = 0.0;

            for (int i = 0; i < count; i++)
            {
                // Stratified frequency sampling across the JONSWAP band.
                double frequencyRatio = MinimumFrequencyRatio + (i + 0.5) * binWidth;
                double w = SpectralWaveSynthesis.RelativeDensity(frequencyRatio, gamma) * binWidth;
                weights[i] = w;
                totalWeight += w;

                double omega = 2.0 * Math.PI * frequencyRatio / safeTp;
                double k = omega * omega / SpectralWaveSynthesis.Gravity;
                double offsetRad = SampleCosinePowerOffset(random, spreadExponent);
                double azimuth = headingRad(travelHeading) + offsetRad;

                waveNumbers[i] = (float)k;
                angularFrequencies[i] = (float)omega;
                directions[i] = new Vector2((float)Math.Sin(azimuth), (float)Math.Cos(azimuth));
            }

            // NewWave normalization: component amplitudes are proportional to S(omega)*dOmega and sum to exact targetCrest.
            var components = new SpectralWaveComponent[count];
            for (int i = 0; i < count; i++)
            {
                float amp = totalWeight > 0.0 ? (float)(targetCrest * weights[i] / totalWeight) : 0f;
                float hAmp = clampedSteepness * amp;
                components[i] = new SpectralWaveComponent(amp, hAmp, waveNumbers[i], angularFrequencies[i], directions[i], 0f);
            }

            cachedComponents = components;
            cachedHorizontalSlopeBound = SpectralWaveSynthesis.ComputeHorizontalSlopeBound(cachedComponents);
            return cachedComponents;
        }

        private static double headingRad(float degrees) => degrees * Math.PI / 180.0;

        private static double SampleCosinePowerOffset(System.Random random, double s)
        {
            double twoS = 2.0 * s;
            for (int attempt = 0; attempt < 256; attempt++)
            {
                double candidate = (2.0 * random.NextDouble() - 1.0) * Math.PI;
                if (random.NextDouble() <= Math.Pow(Math.Cos(0.5 * candidate), twoS))
                {
                    return candidate;
                }
            }
            return 0.0;
        }

        private void OnValidate()
        {
            cachedComponents = null;
            cachedHorizontalSlopeBound = 0f;
        }
    }
}
