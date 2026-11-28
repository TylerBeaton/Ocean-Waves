using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Shared base for oceanographic spectral wave layers (JONSWAP, Pierson-Moskowitz, and future TMA).
    /// Handles component caching, cos^(2s) directional spreading, optional Gerstner steepness, and exact kinematics.
    /// </summary>
    public abstract class SpectralWaveLayer : WaveLayer
    {
        [Header("Directional Spread & Choppiness")]
        [SerializeField, Tooltip("Primary travel direction in degrees clockwise from world +Z toward +X.")]
        protected float travelHeading = 25f;

        [SerializeField, Range(SpectralWaveSynthesis.MinimumDirectionalSpread, SpectralWaveSynthesis.MaximumDirectionalSpread)]
        [Tooltip("Cos^(2s) directional spreading exponent. Lower values = broader confused sea; higher values = narrower swell.")]
        protected float directionalSpread = 10f;

        [SerializeField, Range(0f, 1f)]
        [Tooltip("Optional Gerstner horizontal steepness (0 = vertical-only Airy surface, >0 = pinched trochoidal crests).")]
        protected float steepness;

        [Header("Synthesis")]
        [SerializeField, Range(SpectralWaveSynthesis.MinimumComponentCount, SpectralWaveSynthesis.MaximumComponentCount)]
        protected int componentCount = 32;

        [SerializeField]
        protected int seed = 10;

        private SpectralWaveComponent[] cachedComponents;
        private float cachedHorizontalSlopeBound;

        public override float HorizontalSlopeBound
        {
            get
            {
                EnsureCache();
                return cachedHorizontalSlopeBound;
            }
        }

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            return SpectralWaveSynthesis.SampleDisplacement(worldXZ, simulationTime, EnsureCache());
        }

        public override Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime)
        {
            SpectralWaveComponent[] components = EnsureCache();
            return cachedHorizontalSlopeBound > 0f
                ? SpectralWaveSynthesis.SampleHorizontalDisplacement(worldXZ, simulationTime, components)
                : Vector2.zero;
        }

        public override void PrepareForSampling() => EnsureCache();

        public override Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            SpectralWaveComponent[] components = EnsureCache();
            return SpectralWaveSynthesis.SampleMeshOffset(referenceXZ, simulationTime, components, cachedHorizontalSlopeBound > 0f);
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            SpectralWaveComponent[] components = EnsureCache();
            return SpectralWaveSynthesis.SampleKinematics(
                referenceXZ,
                simulationTime,
                components,
                cachedHorizontalSlopeBound > 0f);
        }

        internal SpectralWaveComponent[] GetComponents() => EnsureCache();

        protected abstract SpectralWaveComponent[] BuildComponents();

        protected void InvalidateCache()
        {
            cachedComponents = null;
            cachedHorizontalSlopeBound = 0f;
        }

        private SpectralWaveComponent[] EnsureCache()
        {
            if (cachedComponents == null)
            {
                cachedComponents = BuildComponents();
                cachedHorizontalSlopeBound = SpectralWaveSynthesis.ComputeHorizontalSlopeBound(cachedComponents);
            }
            return cachedComponents;
        }

        protected virtual void OnValidate() => InvalidateCache();
    }
}
