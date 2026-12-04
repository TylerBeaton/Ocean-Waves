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
        private const float DefaultDeepWaterDepth = 1000f;

        [Serializable]
        private struct Entry
        {
            [SerializeField] private WaveLayer layer;
            [SerializeField] private bool enabled;
            [SerializeField, Min(0f)] private float weight;

            public bool IsActive => enabled && weight > 0f && layer != null;

            public float Weight => weight;

            public bool AllowsOverhang => IsActive && layer.AllowsOverhang;

            public bool HasHorizontalDisplacement => IsActive && !layer.AllowsOverhang && layer.HorizontalSlopeBound > 0f;

            public float HorizontalSlopeBound => IsActive && !layer.AllowsOverhang ? weight * layer.HorizontalSlopeBound : 0f;

            public float SampleDisplacement(Vector2 worldXZ, float simulationTime, float waterDepth)
            {
                return IsActive
                    ? weight * layer.SampleDisplacement(worldXZ, simulationTime, waterDepth)
                    : 0f;
            }

            public Vector2 SampleHorizontalDisplacement(Vector2 referenceXZ, float simulationTime)
            {
                return IsActive && !layer.AllowsOverhang
                    ? weight * layer.SampleHorizontalDisplacement(referenceXZ, simulationTime)
                    : Vector2.zero;
            }

            public Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
            {
                return IsActive
                    ? weight * layer.SampleMeshOffset(referenceXZ, simulationTime, waterDepth)
                    : Vector3.zero;
            }

            public float SampleBreakingProgress(Vector2 referenceXZ, float simulationTime, float waterDepth)
            {
                return IsActive && layer is BreakingWaveLayer breaking
                    ? breaking.EvaluateBreakingProgress(referenceXZ, simulationTime, waterDepth)
                    : 0f;
            }

            public void PrepareForSampling()
            {
                if (IsActive)
                {
                    layer.PrepareForSampling();
                }
            }

            public WaveLayerSample SampleKinematics(Vector2 coordXZ, float simulationTime, float waterDepth)
            {
                return layer.SampleKinematics(coordXZ, simulationTime, waterDepth);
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

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime) =>
            SampleDisplacement(worldXZ, simulationTime, DefaultDeepWaterDepth);

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            float horizontalScale = GetHorizontalScale();
            Vector2 referenceXZ = InvertToReferenceXZ(worldXZ, simulationTime, horizontalScale);
            float displacement = 0f;
            foreach (var entry in entries)
            {
                if (!entry.IsActive)
                {
                    continue;
                }

                // Non-overhanging layers evaluate at inverted referenceXZ; overhanging layers evaluate their upper envelope directly at worldXZ.
                Vector2 coord = entry.AllowsOverhang ? worldXZ : referenceXZ;
                displacement += entry.SampleDisplacement(coord, simulationTime, waterDepth);
            }
            return displacement;
        }

        public WaveSample Sample(Vector2 worldXZ, float simulationTime, float neutralHeight) =>
            Sample(worldXZ, simulationTime, neutralHeight, DefaultDeepWaterDepth);

        public WaveSample Sample(Vector2 worldXZ, float simulationTime, float neutralHeight, float waterDepth)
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
                if (entry.AllowsOverhang)
                {
                    // Overhanging layers return their upper-envelope height, slope, and breaking-lip velocity at fixed world XZ.
                    WaveLayerSample s = entry.SampleKinematics(worldXZ, simulationTime, waterDepth);
                    verticalDisplacement += w * s.VerticalDisplacement;
                    verticalSlope += w * s.VerticalSlope;
                    velocity += w * s.Velocity;
                }
                else
                {
                    WaveLayerSample s = entry.SampleKinematics(referenceXZ, simulationTime, waterDepth);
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
            }

            var tangentX = new Vector3(1f + horizDerivX.x, verticalSlope.x, horizDerivX.y);
            var tangentZ = new Vector3(horizDerivZ.x, verticalSlope.y, 1f + horizDerivZ.y);
            Vector3 normal = Vector3.Cross(tangentZ, tangentX).normalized;
            if (normal.sqrMagnitude < 0.0001f || normal.y <= 0f)
            {
                normal = Vector3.up;
            }

            return new WaveSample(neutralHeight + verticalDisplacement, normal, velocity);
        }

        /// <summary>
        /// Strongest breaking progress (0 = rolling, 1 = full plunge) among active BreakingWaveLayer entries
        /// at an undisplaced reference XZ. Returns 0 when no breaking layer is active.
        /// </summary>
        public float SampleBreakingProgress(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            float progress = 0f;
            if (entries == null)
            {
                return progress;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                progress = Mathf.Max(progress, entries[i].SampleBreakingProgress(referenceXZ, simulationTime, waterDepth));
            }
            return progress;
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

        internal Vector3 SampleOffsetAtReference(Vector2 referenceXZ, float simulationTime, float horizontalScale) =>
            SampleOffsetAtReference(referenceXZ, simulationTime, horizontalScale, DefaultDeepWaterDepth);

        internal void PrepareForSampling()
        {
            foreach (var entry in entries)
            {
                entry.PrepareForSampling();
            }
        }

        internal Vector3 SampleOffsetAtReference(Vector2 referenceXZ, float simulationTime, float horizontalScale, float waterDepth)
        {
            float hx = 0f;
            float y = 0f;
            float hz = 0f;
            float overhangHx = 0f;
            float overhangHz = 0f;

            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly Entry entry = ref entries[i];
                if (!entry.IsActive)
                {
                    continue;
                }

                Vector3 offset = entry.SampleMeshOffset(referenceXZ, simulationTime, waterDepth);
                y += offset.y;
                if (entry.AllowsOverhang)
                {
                    overhangHx += offset.x;
                    overhangHz += offset.z;
                }
                else
                {
                    hx += offset.x;
                    hz += offset.z;
                }
            }

            return new Vector3(
                horizontalScale * hx + overhangHx,
                y,
                horizontalScale * hz + overhangHz);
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
