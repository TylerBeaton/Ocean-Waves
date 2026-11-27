using UnityEngine;

namespace OceanWaves
{
    public readonly struct SpectralWaveComponent
    {
        public readonly float Amplitude;
        public readonly float HorizontalAmplitude;
        public readonly float WaveNumber;
        public readonly float AngularFrequency;
        public readonly Vector2 Direction;
        public readonly float PhaseOffsetRadians;

        public SpectralWaveComponent(
            float amplitude,
            float horizontalAmplitude,
            float waveNumber,
            float angularFrequency,
            Vector2 direction,
            float phaseOffsetRadians)
        {
            Amplitude = amplitude;
            HorizontalAmplitude = horizontalAmplitude;
            WaveNumber = waveNumber;
            AngularFrequency = angularFrequency;
            Direction = direction;
            PhaseOffsetRadians = phaseOffsetRadians;
        }

        public float HorizontalSlopeBound => WaveNumber * HorizontalAmplitude;
    }
}
