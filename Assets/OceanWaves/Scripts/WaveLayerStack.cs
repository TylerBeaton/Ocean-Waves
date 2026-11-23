using System;
using UnityEngine;

namespace OceanWaves
{
    [Serializable]
    public sealed class WaveLayerStack
    {
        private const float HorizontalSlopeLimit = 0.75f;
        private const float ReferenceToleranceSquared = 0.00000001f;
        private const int ReferenceIterations = 64;

        [Serializable]
        private struct Entry
        {
            [SerializeField] private WaveLayer layer;
            [SerializeField] private bool enabled;
            [SerializeField, Min(0f)] private float weight;

            private bool IsActive => enabled && weight > 0f && layer != null;

            public float HorizontalSlopeBound => IsActive ? weight * layer.HorizontalSlopeBound : 0f;

            public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
            {
                return IsActive
                    ? weight * layer.SampleDisplacement(worldXZ, simulationTime)
                    : 0f;
            }

            public Vector2 SampleHorizontalDisplacement(Vector2 referenceXZ, float simulationTime)
            {
                return IsActive
                    ? weight * layer.SampleHorizontalDisplacement(referenceXZ, simulationTime)
                    : Vector2.zero;
            }
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            float horizontalScale = GetHorizontalScale();
            var referenceXZ = worldXZ;
            if (horizontalScale > 0f)
            {
                // Invert worldXZ = referenceXZ + offset(referenceXZ). The slope limit makes this a contraction.
                for (int i = 0; i < ReferenceIterations; i++)
                {
                    Vector2 next = worldXZ - horizontalScale * SampleHorizontalDisplacement(referenceXZ, simulationTime);
                    if ((next - referenceXZ).sqrMagnitude <= ReferenceToleranceSquared)
                    {
                        referenceXZ = next;
                        break;
                    }
                    referenceXZ = next;
                }
            }
            return SampleVerticalDisplacement(referenceXZ, simulationTime);
        }

        internal float GetHorizontalScale()
        {
            float totalSlope = 0f;
            foreach (var entry in entries)
            {
                totalSlope += entry.HorizontalSlopeBound;
            }
            return totalSlope > 0f ? Mathf.Min(1f, HorizontalSlopeLimit / totalSlope) : 0f;
        }

        internal Vector3 SampleOffsetAtReference(Vector2 referenceXZ, float simulationTime, float horizontalScale)
        {
            var horizontal = horizontalScale > 0f
                ? horizontalScale * SampleHorizontalDisplacement(referenceXZ, simulationTime)
                : Vector2.zero;
            return new Vector3(horizontal.x, SampleVerticalDisplacement(referenceXZ, simulationTime), horizontal.y);
        }

        private float SampleVerticalDisplacement(Vector2 referenceXZ, float simulationTime)
        {
            float displacement = 0f;
            foreach (var entry in entries)
            {
                displacement += entry.SampleDisplacement(referenceXZ, simulationTime);
            }
            return displacement;
        }

        private Vector2 SampleHorizontalDisplacement(Vector2 referenceXZ, float simulationTime)
        {
            var displacement = Vector2.zero;
            foreach (var entry in entries)
            {
                displacement += entry.SampleHorizontalDisplacement(referenceXZ, simulationTime);
            }
            return displacement;
        }
    }
}
