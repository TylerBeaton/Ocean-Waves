using UnityEngine;

namespace OceanWaves
{
    internal static class JonswapSpectrum
    {
        public const float MinimumPeakPeriod = 3.2f;
        private const int DefaultComponentCount = 32;
        private const float DefaultPeakEnhancement = 3.3f;
        private const float DefaultDirectionalSpread = 10f;

        public static WaveComponent[] CreateWaves(
            float significantWaveHeight, float peakPeriod, float headingDegrees, int seed)
        {
            SpectralWaveComponent[] spectral = SpectralWaveSynthesis.CreateDeepWaterSpectrum(
                significantWaveHeight,
                Mathf.Max(MinimumPeakPeriod, peakPeriod),
                DefaultPeakEnhancement,
                headingDegrees,
                DefaultDirectionalSpread,
                steepness: 0f,
                DefaultComponentCount,
                seed);

            var waves = new WaveComponent[spectral.Length];
            for (int i = 0; i < spectral.Length; i++)
            {
                ref readonly SpectralWaveComponent c = ref spectral[i];
                waves[i] = new WaveComponent(
                    amplitude: c.Amplitude,
                    wavelength: 2f * Mathf.PI / c.WaveNumber,
                    direction: c.Direction,
                    speed: c.AngularFrequency / c.WaveNumber,
                    phaseOffsetRadians: c.PhaseOffsetRadians);
            }
            return waves;
        }
    }
}
