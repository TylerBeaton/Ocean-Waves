using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Pierson-Moskowitz", fileName = "Pierson-Moskowitz Wave Layer")]
    public sealed class PiersonMoskowitzWaveLayer : SpectralWaveLayer
    {
        public enum ParameterMode
        {
            WindSpeed,
            SeaState
        }

        [Header("Pierson-Moskowitz Spectrum")]
        [SerializeField] private ParameterMode parameterMode = ParameterMode.WindSpeed;

        [SerializeField, Min(0f), Tooltip("10 m wind speed U10 in m/s (used when Parameter Mode is WindSpeed).")]
        private float windSpeed = 8.5f;

        [SerializeField, Min(0f), Tooltip("Significant wave height Hm0 in metres (used when Parameter Mode is SeaState).")]
        private float significantWaveHeight = 1.5f;

        [SerializeField, Min(SpectralWaveSynthesis.MinimumPeakPeriod), Tooltip("Peak wave period Tp in seconds (used when Parameter Mode is SeaState).")]
        private float peakPeriod = 5.5f;

        public float EffectiveSignificantWaveHeight
        {
            get
            {
                ResolveSeaState(out float hm0, out _);
                return hm0;
            }
        }

        public float EffectivePeakPeriod
        {
            get
            {
                ResolveSeaState(out _, out float tp);
                return tp;
            }
        }

        protected override SpectralWaveComponent[] BuildComponents()
        {
            ResolveSeaState(out float hm0, out float tp);
            return SpectralWaveSynthesis.CreateDeepWaterSpectrum(
                hm0,
                tp,
                peakEnhancement: 1f,
                travelHeading,
                directionalSpread,
                steepness,
                componentCount,
                seed);
        }

        private void ResolveSeaState(out float hm0, out float tp)
        {
            if (parameterMode == ParameterMode.WindSpeed)
            {
                SpectralWaveSynthesis.PiersonMoskowitzFromWindSpeed(windSpeed, out hm0, out tp);
            }
            else
            {
                hm0 = Mathf.Max(0f, significantWaveHeight);
                tp = Mathf.Max(SpectralWaveSynthesis.MinimumPeakPeriod, peakPeriod);
            }
        }
    }
}
