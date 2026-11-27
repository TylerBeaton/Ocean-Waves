using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Gerstner", fileName = "Gerstner Wave Layer")]
    public sealed class GerstnerWaveLayer : WaveLayer
    {
        private const float Gravity = 9.81f;
        private const float MinimumWavelength = 3f;

        [SerializeField, Min(0f)] private float amplitude = 0.8f;
        [SerializeField, Min(MinimumWavelength)] private float wavelength = 14f;
        [SerializeField, Range(0f, 1f)] private float steepness = 0.9f;
        [SerializeField, Tooltip("Travel direction in degrees clockwise from world +Z toward +X.")]
        private float travelHeading = 35f;
        [SerializeField] private float phaseOffsetRadians;

        private float WaveNumber => 2f * Mathf.PI / Mathf.Max(MinimumWavelength, wavelength);
        private float Amplitude => Mathf.Max(0f, amplitude);
        private float HorizontalAmplitude => Mathf.Clamp01(steepness) * Amplitude;

        private Vector2 Direction
        {
            get
            {
                float radians = travelHeading * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            }
        }

        public override float HorizontalSlopeBound => WaveNumber * HorizontalAmplitude;

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            return Amplitude * Mathf.Cos(Phase(worldXZ, simulationTime, Direction));
        }

        public override Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime)
        {
            Vector2 direction = Direction;
            float offset = -HorizontalAmplitude * Mathf.Sin(Phase(worldXZ, simulationTime, direction));
            return direction * offset;
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            Vector2 direction = Direction;
            float k = WaveNumber;
            float angularFrequency = Mathf.Sqrt(Gravity * k);
            float phase = k * Vector2.Dot(referenceXZ, direction) - angularFrequency * simulationTime + phaseOffsetRadians;

            float sinP = Mathf.Sin(phase);
            float cosP = Mathf.Cos(phase);
            float amp = Amplitude;
            float hAmp = HorizontalAmplitude;

            float horizontalDerivScale = -hAmp * k * cosP;
            float horizontalSpeed = hAmp * angularFrequency * cosP;

            return new WaveLayerSample
            {
                VerticalDisplacement = amp * cosP,
                HorizontalDisplacement = direction * (-hAmp * sinP),
                VerticalSlope = direction * (-amp * k * sinP),
                HorizontalDerivativeX = direction * (horizontalDerivScale * direction.x),
                HorizontalDerivativeZ = direction * (horizontalDerivScale * direction.y),
                Velocity = new Vector3(
                    direction.x * horizontalSpeed,
                    amp * angularFrequency * sinP,
                    direction.y * horizontalSpeed)
            };
        }

        private float Phase(Vector2 referenceXZ, float time, Vector2 direction)
        {
            float k = WaveNumber;
            float angularFrequency = Mathf.Sqrt(Gravity * k);
            return k * Vector2.Dot(referenceXZ, direction) - angularFrequency * time + phaseOffsetRadians;
        }
    }
}
