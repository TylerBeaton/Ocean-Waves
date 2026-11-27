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

        public static WaveLayerSample SampleKinematics(Vector2 referenceXZ, float time, WaveComponent[] waves)
        {
            float displacement = 0f;
            var slope = Vector2.zero;
            var velocity = Vector3.zero;

            foreach (var wave in waves)
            {
                float wavelength = Mathf.Max(0.01f, wave.wavelength);
                Vector2 direction = wave.direction.sqrMagnitude > 0.000001f
                    ? wave.direction.normalized
                    : Vector2.right;
                float waveNumber = 2f * Mathf.PI / wavelength;
                float angularFrequency = waveNumber * wave.speed;
                float distanceAlongWave = Vector2.Dot(referenceXZ, direction);
                float phase = waveNumber * (distanceAlongWave - wave.speed * time)
                    + wave.phaseOffsetRadians;

                float sinP = Mathf.Sin(phase);
                float cosP = Mathf.Cos(phase);

                displacement += wave.amplitude * sinP;

                float dYdTheta = wave.amplitude * cosP;
                slope += direction * (dYdTheta * waveNumber);

                // Linear Airy deep-water orbital velocity for eta = A * sin(k*x - w*t + phi):
                // v_y = d(eta)/dt = -A * w * cos(theta), v_xz = +A * w * sin(theta) * dir.
                float orbitalScale = wave.amplitude * angularFrequency;
                float horizontalSpeed = orbitalScale * sinP;
                velocity.x += direction.x * horizontalSpeed;
                velocity.y += -orbitalScale * cosP;
                velocity.z += direction.y * horizontalSpeed;
            }

            return new WaveLayerSample
            {
                VerticalDisplacement = displacement,
                HorizontalDisplacement = Vector2.zero,
                VerticalSlope = slope,
                HorizontalDerivativeX = Vector2.zero,
                HorizontalDerivativeZ = Vector2.zero,
                Velocity = velocity
            };
        }
    }
}
