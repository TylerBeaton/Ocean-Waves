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
        public readonly float HorizontalOrbitalScale;

        public SpectralWaveComponent(
            float amplitude,
            float horizontalAmplitude,
            float waveNumber,
            float angularFrequency,
            Vector2 direction,
            float phaseOffsetRadians,
            float horizontalOrbitalScale = 1f)
        {
            Amplitude = amplitude;
            HorizontalAmplitude = horizontalAmplitude;
            WaveNumber = waveNumber;
            AngularFrequency = angularFrequency;
            Direction = direction;
            PhaseOffsetRadians = phaseOffsetRadians;
            HorizontalOrbitalScale = horizontalOrbitalScale;
        }

        public float HorizontalSlopeBound => WaveNumber * HorizontalAmplitude;
    }
}
