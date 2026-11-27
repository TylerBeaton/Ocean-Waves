using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Gerstner", fileName = "Gerstner Wave Layer")]
    public sealed class GerstnerWaveLayer : WaveLayer
    {
        private const float Gravity = 9.81f;

        [SerializeField] private GerstnerWaveComponent[] waves =
        {
            new GerstnerWaveComponent(0.8f, 14f, 0.9f, 35f, 0f)
        };

        public override float HorizontalSlopeBound
        {
            get
            {
                if (waves == null)
                {
                    return 0f;
                }

                float total = 0f;
                for (int i = 0; i < waves.Length; i++)
                {
                    total += waves[i].HorizontalSlopeBound;
                }
                return total;
            }
        }

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            if (waves == null || waves.Length == 0)
            {
                return 0f;
            }

            float displacement = 0f;
            for (int i = 0; i < waves.Length; i++)
            {
                ref readonly GerstnerWaveComponent wave = ref waves[i];
                float amp = wave.SafeAmplitude;
                if (amp <= 0f)
                {
                    continue;
                }

                Vector2 direction = wave.Direction;
                float k = wave.WaveNumber;
                float phase = Phase(worldXZ, simulationTime, direction, k, wave.phaseOffsetRadians);
                displacement += amp * Mathf.Cos(phase);
            }
            return displacement;
        }

        public override Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime)
        {
            if (waves == null || waves.Length == 0)
            {
                return Vector2.zero;
            }

            var offset = Vector2.zero;
            for (int i = 0; i < waves.Length; i++)
            {
                ref readonly GerstnerWaveComponent wave = ref waves[i];
                float hAmp = wave.HorizontalAmplitude;
                if (hAmp <= 0f)
                {
                    continue;
                }

                Vector2 direction = wave.Direction;
                float k = wave.WaveNumber;
                float phase = Phase(worldXZ, simulationTime, direction, k, wave.phaseOffsetRadians);
                offset += direction * (-hAmp * Mathf.Sin(phase));
            }
            return offset;
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            var sample = default(WaveLayerSample);
            if (waves == null || waves.Length == 0)
            {
                return sample;
            }

            for (int i = 0; i < waves.Length; i++)
            {
                ref readonly GerstnerWaveComponent wave = ref waves[i];
                float amp = wave.SafeAmplitude;
                if (amp <= 0f)
                {
                    continue;
                }

                Vector2 direction = wave.Direction;
                float k = wave.WaveNumber;
                float angularFrequency = Mathf.Sqrt(Gravity * k);
                float phase = k * Vector2.Dot(referenceXZ, direction)
                    - angularFrequency * simulationTime
                    + wave.phaseOffsetRadians;

                float sinP = Mathf.Sin(phase);
                float cosP = Mathf.Cos(phase);
                float hAmp = wave.HorizontalAmplitude;

                float horizontalDerivScale = -hAmp * k * cosP;
                float horizontalSpeed = hAmp * angularFrequency * cosP;

                sample.VerticalDisplacement += amp * cosP;
                sample.HorizontalDisplacement += direction * (-hAmp * sinP);
                sample.VerticalSlope += direction * (-amp * k * sinP);
                sample.HorizontalDerivativeX += direction * (horizontalDerivScale * direction.x);
                sample.HorizontalDerivativeZ += direction * (horizontalDerivScale * direction.y);
                sample.Velocity += new Vector3(
                    direction.x * horizontalSpeed,
                    amp * angularFrequency * sinP,
                    direction.y * horizontalSpeed);
            }

            return sample;
        }

        private static float Phase(Vector2 referenceXZ, float time, Vector2 direction, float waveNumber, float phaseOffsetRadians)
        {
            float angularFrequency = Mathf.Sqrt(Gravity * waveNumber);
            return waveNumber * Vector2.Dot(referenceXZ, direction) - angularFrequency * time + phaseOffsetRadians;
        }
    }
}
