using UnityEngine;

namespace OceanWaves
{
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Sine", fileName = "Sine Wave Layer")]
    public sealed class SineWaveLayer : WaveLayer
    {
        [SerializeField] private WaveComponent[] waves =
        {
            new WaveComponent(0.5f, 20f, Vector2.up, 2f, 0f)
        };

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            return WaveSampler.SampleDisplacement(worldXZ, simulationTime, waves);
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            return WaveSampler.SampleKinematics(referenceXZ, simulationTime, waves);
        }
    }
}
