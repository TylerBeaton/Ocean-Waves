using System;
using UnityEngine;

namespace OceanWaves
{
    internal static class SpectralWaveSynthesis
    {
        public const float Gravity = 9.81f;
        public const float MinimumPeakPeriod = 2.0f;
        public const int MinimumComponentCount = 8;
        public const int MaximumComponentCount = 128;
        public const float MinimumDirectionalSpread = 1f;
        public const float MaximumDirectionalSpread = 100f;

        private const double MinimumFrequencyRatio = 0.55;
        private const double MaximumFrequencyRatio = 2.15;

        /// <summary>
        /// Synthesizes deep-water spectral wave components using a Pierson-Moskowitz (gamma = 1)
        /// or JONSWAP (gamma > 1) frequency spectrum and cos^(2s)(dTheta/2) directional spreading.
        /// </summary>
        public static SpectralWaveComponent[] CreateDeepWaterSpectrum(
            float significantWaveHeight,
            float peakPeriod,
            float peakEnhancement,
            float headingDegrees,
            float directionalSpread,
            float steepness,
            int componentCount,
            int seed)
        {
            int count = Mathf.Clamp(componentCount, MinimumComponentCount, MaximumComponentCount);
            float safeHm0 = Mathf.Max(0f, significantWaveHeight);
            float safeTp = Mathf.Max(MinimumPeakPeriod, peakPeriod);
            double gamma = Math.Max(1.0, peakEnhancement);
            double spreadExponent = Mathf.Clamp(directionalSpread, MinimumDirectionalSpread, MaximumDirectionalSpread);
            float clampedSteepness = Mathf.Clamp01(steepness);

            var random = new System.Random(seed);
            var rawAmplitudes = new double[count];
            var waveNumbers = new float[count];
            var angularFrequencies = new float[count];
            var directions = new Vector2[count];
            var phases = new float[count];

            double binWidth = (MaximumFrequencyRatio - MinimumFrequencyRatio) / count;
            double totalWeight = 0.0;

            for (int i = 0; i < count; i++)
            {
                // Jitter within each frequency bin to avoid evenly spaced, recurring beat patterns.
                double frequencyRatio = MinimumFrequencyRatio + (i + random.NextDouble()) * binWidth;
                double weight = RelativeDensity(frequencyRatio, gamma) * binWidth;
                totalWeight += weight;

                double angularFrequency = 2.0 * Math.PI * frequencyRatio / safeTp;
                double waveNumber = angularFrequency * angularFrequency / Gravity;
                double offsetRadians = SampleCosinePowerOffset(random, spreadExponent);
                double azimuth = headingDegrees * Math.PI / 180.0 + offsetRadians;

                rawAmplitudes[i] = Math.Sqrt(2.0 * weight);
                waveNumbers[i] = (float)waveNumber;
                angularFrequencies[i] = (float)angularFrequency;
                directions[i] = new Vector2((float)Math.Sin(azimuth), (float)Math.Cos(azimuth));
                phases[i] = (float)(2.0 * Math.PI * random.NextDouble());
            }

            // Hm0 = 4 * sqrt(variance), and a sinusoid contributes amplitude^2 / 2.
            double scale = totalWeight > 0.0 ? safeHm0 / (4.0 * Math.Sqrt(totalWeight)) : 0.0;
            var components = new SpectralWaveComponent[count];
            for (int i = 0; i < count; i++)
            {
                float amplitude = (float)(rawAmplitudes[i] * scale);
                float horizontalAmplitude = clampedSteepness * amplitude;
                components[i] = new SpectralWaveComponent(
                    amplitude,
                    horizontalAmplitude,
                    waveNumbers[i],
                    angularFrequencies[i],
                    directions[i],
                    phases[i]);
            }

            return components;
        }

        /// <summary>
        /// Synthesizes finite-depth TMA (Texel-Marsen-Arsloe) spectral wave components by applying the
        /// Kitaigorodskii / Bouws et al. (1985) depth attenuation factor Phi(omega_h) to a JONSWAP spectrum,
        /// solving exact finite-depth dispersion omega^2 = g * k * tanh(k * h), and computing shallow-water
        /// horizontal orbital velocity scaling coth(k * h).
        /// </summary>
        public static SpectralWaveComponent[] CreateFiniteDepthSpectrum(
            float deepWaterSignificantWaveHeight,
            float peakPeriod,
            float peakEnhancement,
            float waterDepth,
            float headingDegrees,
            float directionalSpread,
            float steepness,
            int componentCount,
            int seed)
        {
            int count = Mathf.Clamp(componentCount, MinimumComponentCount, MaximumComponentCount);
            float safeHm0 = Mathf.Max(0f, deepWaterSignificantWaveHeight);
            float safeTp = Mathf.Max(MinimumPeakPeriod, peakPeriod);
            double gamma = Math.Max(1.0, peakEnhancement);
            float safeDepth = Mathf.Max(0.1f, waterDepth);
            double spreadExponent = Mathf.Clamp(directionalSpread, MinimumDirectionalSpread, MaximumDirectionalSpread);
            float clampedSteepness = Mathf.Clamp01(steepness);

            var random = new System.Random(seed);
            var rawBaseWeights = new double[count];
            var depthFactors = new double[count];
            var waveNumbers = new float[count];
            var angularFrequencies = new float[count];
            var orbitalScales = new float[count];
            var directions = new Vector2[count];
            var phases = new float[count];

            double binWidth = (MaximumFrequencyRatio - MinimumFrequencyRatio) / count;
            double totalBaseWeight = 0.0;

            for (int i = 0; i < count; i++)
            {
                double frequencyRatio = MinimumFrequencyRatio + (i + random.NextDouble()) * binWidth;
                double baseWeight = RelativeDensity(frequencyRatio, gamma) * binWidth;
                totalBaseWeight += baseWeight;
                rawBaseWeights[i] = baseWeight;

                double angularFrequency = 2.0 * Math.PI * frequencyRatio / safeTp;
                double phi = WaveDispersion.TmaDepthFactor(angularFrequency, safeDepth);
                depthFactors[i] = phi;

                float k = WaveDispersion.SolveWaveNumber((float)angularFrequency, safeDepth);
                double offsetRadians = SampleCosinePowerOffset(random, spreadExponent);
                double azimuth = headingDegrees * Math.PI / 180.0 + offsetRadians;

                waveNumbers[i] = k;
                angularFrequencies[i] = (float)angularFrequency;
                orbitalScales[i] = WaveDispersion.HorizontalOrbitalScale(k, safeDepth);
                directions[i] = new Vector2((float)Math.Sin(azimuth), (float)Math.Cos(azimuth));
                phases[i] = (float)(2.0 * Math.PI * random.NextDouble());
            }

            // Normalize the unattenuated deep-water JONSWAP energy to deepWaterSignificantWaveHeight,
            // then attenuate each bin by Phi(omega_h) so shallow water naturally limits wave energy.
            double baseScale = totalBaseWeight > 0.0 ? safeHm0 / (4.0 * Math.Sqrt(totalBaseWeight)) : 0.0;
            var components = new SpectralWaveComponent[count];
            for (int i = 0; i < count; i++)
            {
                float amplitude = (float)(Math.Sqrt(2.0 * rawBaseWeights[i] * depthFactors[i]) * baseScale);
                float horizontalAmplitude = clampedSteepness * amplitude;
                components[i] = new SpectralWaveComponent(
                    amplitude,
                    horizontalAmplitude,
                    waveNumbers[i],
                    angularFrequencies[i],
                    directions[i],
                    phases[i],
                    orbitalScales[i]);
            }

            return components;
        }

        public static float ComputeHorizontalSlopeBound(SpectralWaveComponent[] components)
        {
            if (components == null)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                total += components[i].HorizontalSlopeBound;
            }
            return total;
        }

        public static float SampleDisplacement(Vector2 referenceXZ, float time, SpectralWaveComponent[] components)
        {
            float displacement = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * Vector2.Dot(referenceXZ, c.Direction)
                    - c.AngularFrequency * time
                    + c.PhaseOffsetRadians;
                displacement += c.Amplitude * Mathf.Sin(phase);
            }
            return displacement;
        }

        public static Vector2 SampleHorizontalDisplacement(Vector2 referenceXZ, float time, SpectralWaveComponent[] components)
        {
            var offset = Vector2.zero;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                if (c.HorizontalAmplitude <= 0f)
                {
                    continue;
                }

                float phase = c.WaveNumber * Vector2.Dot(referenceXZ, c.Direction)
                    - c.AngularFrequency * time
                    + c.PhaseOffsetRadians;
                // For vertical y = A * sin(theta), horizontal offset +Ah * cos(theta) * dir
                // pinches crests (theta = pi/2) and broadens troughs (theta = -pi/2).
                offset += c.Direction * (c.HorizontalAmplitude * Mathf.Cos(phase));
            }
            return offset;
        }

        public static Vector3 SampleMeshOffset(
            Vector2 referenceXZ,
            float time,
            SpectralWaveComponent[] components,
            bool hasHorizontalDisplacement)
        {
            float y = 0f;
            float hx = 0f;
            float hz = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * (referenceXZ.x * c.Direction.x + referenceXZ.y * c.Direction.y)
                    - c.AngularFrequency * time
                    + c.PhaseOffsetRadians;
                y += c.Amplitude * Mathf.Sin(phase);
                if (hasHorizontalDisplacement && c.HorizontalAmplitude > 0f)
                {
                    float h = c.HorizontalAmplitude * Mathf.Cos(phase);
                    hx += c.Direction.x * h;
                    hz += c.Direction.y * h;
                }
            }
            return new Vector3(hx, y, hz);
        }

        public static WaveLayerSample SampleKinematics(
            Vector2 referenceXZ,
            float time,
            SpectralWaveComponent[] components,
            bool hasHorizontalDisplacement)
        {
            var sample = default(WaveLayerSample);
            for (int i = 0; i < components.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref components[i];
                float phase = c.WaveNumber * Vector2.Dot(referenceXZ, c.Direction)
                    - c.AngularFrequency * time
                    + c.PhaseOffsetRadians;
                float sinP = Mathf.Sin(phase);
                float cosP = Mathf.Cos(phase);

                sample.VerticalDisplacement += c.Amplitude * sinP;
                sample.VerticalSlope += c.Direction * (c.Amplitude * c.WaveNumber * cosP);

                float vy = -c.Amplitude * c.AngularFrequency * cosP;
                if (hasHorizontalDisplacement)
                {
                    sample.HorizontalDisplacement += c.Direction * (c.HorizontalAmplitude * cosP);
                    float hDerivScale = -c.HorizontalAmplitude * c.WaveNumber * sinP;
                    sample.HorizontalDerivativeX += c.Direction * (hDerivScale * c.Direction.x);
                    sample.HorizontalDerivativeZ += c.Direction * (hDerivScale * c.Direction.y);

                    float hSpeed = c.HorizontalAmplitude * c.AngularFrequency * sinP;
                    sample.Velocity += new Vector3(c.Direction.x * hSpeed, vy, c.Direction.y * hSpeed);
                }
                else
                {
                    // Linear Airy orbital velocity (scales by coth(k * h) in finite water depth).
                    float hSpeed = c.Amplitude * c.AngularFrequency * c.HorizontalOrbitalScale * sinP;
                    sample.Velocity += new Vector3(c.Direction.x * hSpeed, vy, c.Direction.y * hSpeed);
                }
            }
            return sample;
        }

        /// <summary>
        /// Pierson-Moskowitz (1964) fully developed sea relations from 10m wind speed U10 (m/s).
        /// Uses U19.5 = 1.026 * U10, alpha = 0.0081, beta = 0.74.
        /// </summary>
        public static void PiersonMoskowitzFromWindSpeed(float windSpeed10m, out float significantWaveHeight, out float peakPeriod)
        {
            float u10 = Mathf.Max(0f, windSpeed10m);
            if (u10 <= 0.01f)
            {
                significantWaveHeight = 0f;
                peakPeriod = MinimumPeakPeriod;
                return;
            }

            float u195 = 1.026f * u10;
            // Hm0 = 4 * sqrt(m0), m0 = (alpha / (4 * beta)) * (U19.5^4 / g^2) => Hm0 = 2 * sqrt(alpha / beta) * U19.5^2 / g.
            const float hm0Factor = 0.209248f; // 2 * sqrt(0.0081 / 0.74)
            significantWaveHeight = hm0Factor * (u195 * u195) / Gravity;

            // omega_p = 0.877 * g / U19.5 => Tp = 2 * pi / omega_p.
            float omegaP = 0.877f * Gravity / u195;
            peakPeriod = Mathf.Max(MinimumPeakPeriod, 2f * Mathf.PI / omegaP);
        }

        internal static double RelativeDensity(double frequencyRatio, double peakEnhancement)
        {
            double basePm = Math.Pow(frequencyRatio, -5.0) * Math.Exp(-1.25 * Math.Pow(frequencyRatio, -4.0));
            if (peakEnhancement <= 1.0)
            {
                return basePm;
            }

            double width = frequencyRatio <= 1.0 ? 0.07 : 0.09;
            double offset = (frequencyRatio - 1.0) / width;
            double peak = Math.Pow(peakEnhancement, Math.Exp(-0.5 * offset * offset));
            return basePm * peak;
        }

        /// <summary>
        /// Samples an azimuth offset in (-pi, pi) from D(dTheta) proportional to cos^(2s)(dTheta / 2).
        /// </summary>
        private static double SampleCosinePowerOffset(System.Random random, double s)
        {
            double twoS = 2.0 * s;
            for (int attempt = 0; attempt < 256; attempt++)
            {
                double candidate = (2.0 * random.NextDouble() - 1.0) * Math.PI;
                double acceptance = Math.Pow(Math.Cos(0.5 * candidate), twoS);
                if (random.NextDouble() <= acceptance)
                {
                    return candidate;
                }
            }
            return 0.0;
        }
    }
}
