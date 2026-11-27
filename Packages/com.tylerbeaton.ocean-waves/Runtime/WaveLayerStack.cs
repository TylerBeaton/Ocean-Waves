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

            public bool IsActive => enabled && weight > 0f && layer != null;

            public float Weight => weight;

            public bool HasHorizontalDisplacement => IsActive && layer.HorizontalSlopeBound > 0f;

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

            public WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
            {
                return layer.SampleKinematics(referenceXZ, simulationTime);
            }
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public int EntryCount => entries != null ? entries.Length : 0;

        public void CopyFrom(WaveLayerStack source)
        {
            if (source == null || source.entries == null || source.entries.Length == 0)
            {
                entries = Array.Empty<Entry>();
                return;
            }

            entries = new Entry[source.entries.Length];
            Array.Copy(source.entries, entries, source.entries.Length);
        }

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            float horizontalScale = GetHorizontalScale();
            Vector2 referenceXZ = InvertToReferenceXZ(worldXZ, simulationTime, horizontalScale);
            return SampleVerticalDisplacement(referenceXZ, simulationTime);
        }

        public WaveSample Sample(Vector2 worldXZ, float simulationTime, float neutralHeight)
        {
            float horizontalScale = GetHorizontalScale();
            Vector2 referenceXZ = InvertToReferenceXZ(worldXZ, simulationTime, horizontalScale);

            float verticalDisplacement = 0f;
            var verticalSlope = Vector2.zero;
            var horizDerivX = Vector2.zero;
            var horizDerivZ = Vector2.zero;
            var velocity = Vector3.zero;

            foreach (var entry in entries)
            {
                if (!entry.IsActive)
                {
                    continue;
                }

                float w = entry.Weight;
                WaveLayerSample s = entry.SampleKinematics(referenceXZ, simulationTime);

                verticalDisplacement += w * s.VerticalDisplacement;
                verticalSlope += w * s.VerticalSlope;

                if (entry.HasHorizontalDisplacement)
                {
                    float hs = w * horizontalScale;
                    horizDerivX += hs * s.HorizontalDerivativeX;
                    horizDerivZ += hs * s.HorizontalDerivativeZ;
                    velocity.x += hs * s.Velocity.x;
                    velocity.y += w * s.Velocity.y;
                    velocity.z += hs * s.Velocity.z;
                }
                else
                {
                    velocity += w * s.Velocity;
                }
            }

            var tangentX = new Vector3(1f + horizDerivX.x, verticalSlope.x, horizDerivX.y);
            var tangentZ = new Vector3(horizDerivZ.x, verticalSlope.y, 1f + horizDerivZ.y);
            Vector3 normal = Vector3.Cross(tangentZ, tangentX).normalized;
            if (normal.sqrMagnitude < 0.0001f)
            {
                normal = Vector3.up;
            }

            return new WaveSample(neutralHeight + verticalDisplacement, normal, velocity);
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

        private Vector2 InvertToReferenceXZ(Vector2 worldXZ, float simulationTime, float horizontalScale)
        {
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
            return referenceXZ;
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
