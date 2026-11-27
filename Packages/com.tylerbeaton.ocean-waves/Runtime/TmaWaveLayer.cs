using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Finite-depth coastal wave spectrum (Texel-Marsen-Arsloe, Bouws et al. 1985).
    /// Applies the Kitaigorodskii depth attenuation factor Phi(omega_h) to a JONSWAP spectrum
    /// and solves exact finite-depth dispersion omega^2 = g * k * tanh(k * h).
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/TMA (Shallow Water)", fileName = "TMA Wave Layer")]
    public sealed class TmaWaveLayer : SpectralWaveLayer
    {
        public const float MinimumWaterDepth = 0.25f;

        [Header("TMA Finite-Depth Spectrum")]
        [SerializeField, Min(0f), Tooltip("Deep-water reference significant wave height Hm0 (m). Shallow water depth attenuates effective Hm0 via Phi(omega_h).")]
        private float significantWaveHeight = 1.5f;

        [SerializeField, Min(SpectralWaveSynthesis.MinimumPeakPeriod)]
        private float peakPeriod = 5.0f;

        [SerializeField, Range(1f, 7f), Tooltip("JONSWAP peak enhancement factor (gamma).")]
        private float peakEnhancement = 3.3f;

        [SerializeField, Min(MinimumWaterDepth), Tooltip("Still-water depth h in metres. Smaller depths shorten wavelengths, slow phase speed, and attenuate low-frequency energy.")]
        private float waterDepth = 6.0f;

        /// <summary>
        /// Effective depth-attenuated significant wave height Hm0 = 4 * sqrt(variance) in metres.
        /// </summary>
        public float EffectiveSignificantWaveHeight
        {
            get
            {
                SpectralWaveComponent[] components = GetComponents();
                double variance = 0.0;
                for (int i = 0; i < components.Length; i++)
                {
                    variance += 0.5 * components[i].Amplitude * components[i].Amplitude;
                }
                return (float)(4.0 * System.Math.Sqrt(variance));
            }
        }

        protected override SpectralWaveComponent[] BuildComponents()
        {
            return SpectralWaveSynthesis.CreateFiniteDepthSpectrum(
                Mathf.Max(0f, significantWaveHeight),
                Mathf.Max(SpectralWaveSynthesis.MinimumPeakPeriod, peakPeriod),
                peakEnhancement,
                Mathf.Max(MinimumWaterDepth, waterDepth),
                travelHeading,
                directionalSpread,
                steepness,
                componentCount,
                seed);
        }
    }
}
