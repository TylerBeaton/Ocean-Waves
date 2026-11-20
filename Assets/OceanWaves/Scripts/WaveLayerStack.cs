using System;
using UnityEngine;

namespace OceanWaves
{
    [Serializable]
    public sealed class WaveLayerStack
    {
        [Serializable]
        private struct Entry
        {
            [SerializeField] private WaveLayer layer;
            [SerializeField] private bool enabled;
            [SerializeField, Min(0f)] private float weight;

            public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
            {
                return enabled && weight > 0f && layer != null
                    ? weight * layer.SampleDisplacement(worldXZ, simulationTime)
                    : 0f;
            }
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            float displacement = 0f;
            foreach (var entry in entries)
            {
                displacement += entry.SampleDisplacement(worldXZ, simulationTime);
            }
            return displacement;
        }
    }
}
