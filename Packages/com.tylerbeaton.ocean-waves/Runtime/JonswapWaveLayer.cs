using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/JONSWAP", fileName = "JONSWAP Wave Layer")]
    public sealed class JonswapWaveLayer : WaveLayer
    {
        [SerializeField, Min(0f)] private float significantWaveHeight = 1.2f;
        [SerializeField, Min(JonswapSpectrum.MinimumPeakPeriod)] private float peakPeriod = 3.6f;
        [SerializeField, Tooltip("Travel direction in degrees clockwise from world +Z toward +X.")]
        private float travelHeading = 25f;
        [SerializeField] private int seed = 10;

        private WaveComponent[] waves;

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            return WaveSampler.SampleDisplacement(worldXZ, simulationTime, GetWaves());
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            return WaveSampler.SampleKinematics(referenceXZ, simulationTime, GetWaves());
        }

        private WaveComponent[] GetWaves()
        {
            return waves ??= JonswapSpectrum.CreateWaves(
                Mathf.Max(0f, significantWaveHeight),
                Mathf.Max(JonswapSpectrum.MinimumPeakPeriod, peakPeriod),
                travelHeading,
                seed);
        }

        private void OnValidate() => waves = null;
    }
}
