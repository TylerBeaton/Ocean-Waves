using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/JONSWAP", fileName = "JONSWAP Wave Layer")]
    public sealed class JonswapWaveLayer : SpectralWaveLayer
    {
        [Header("JONSWAP Spectrum")]
        [SerializeField, Min(0f)] private float significantWaveHeight = 1.2f;
        [SerializeField, Min(JonswapSpectrum.MinimumPeakPeriod)] private float peakPeriod = 3.6f;
        [SerializeField, Range(1f, 7f), Tooltip("Peak enhancement factor (gamma). 3.3 = standard North Sea developing wind sea; 1.0 = Pierson-Moskowitz.")]
        private float peakEnhancement = 3.3f;

        protected override SpectralWaveComponent[] BuildComponents()
        {
            return SpectralWaveSynthesis.CreateDeepWaterSpectrum(
                Mathf.Max(0f, significantWaveHeight),
                Mathf.Max(JonswapSpectrum.MinimumPeakPeriod, peakPeriod),
                peakEnhancement,
                travelHeading,
                directionalSpread,
                steepness,
                componentCount,
                seed);
        }
    }
}
