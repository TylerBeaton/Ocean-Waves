using UnityEngine;

namespace OceanWaves
{
    internal static class WaveSampler
    {
        public static float SampleDisplacement(Vector2 worldXZ, float time, WaveComponent[] waves)
        {
            float displacement = 0f;
            foreach (var wave in waves)
            {
                float wavelength = Mathf.Max(0.01f, wave.wavelength);
                Vector2 direction = wave.direction.sqrMagnitude > 0.000001f
                    ? wave.direction.normalized
                    : Vector2.right;
                float waveNumber = 2f * Mathf.PI / wavelength;
                float distanceAlongWave = Vector2.Dot(worldXZ, direction);
                float phase = waveNumber * (distanceAlongWave - wave.speed * time)
                    + wave.phaseOffsetRadians;

                displacement += wave.amplitude * Mathf.Sin(phase);
            }
            return displacement;
        }
    }
}
