using UnityEngine;

namespace OceanWaves
{
    public abstract class WaveLayer : ScriptableObject
    {
        private const float FiniteDifferenceStep = 0.001f;

        /// <summary>Returns vertical displacement at undisplaced world XZ, using metres and seconds.</summary>
        public abstract float SampleDisplacement(Vector2 worldXZ, float simulationTime);

        /// <summary>Returns the optional horizontal offset in metres at undisplaced world XZ.</summary>
        public virtual Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime) => Vector2.zero;

        /// <summary>Upper bound on the magnitude of the horizontal offset derivative in any direction.</summary>
        public virtual float HorizontalSlopeBound => 0f;

        /// <summary>
        /// When true, this layer is allowed to overhang itself in XZ on the visual mesh (bypassing the 0.75 slope clamp),
        /// while its physics queries (SampleDisplacement / SampleKinematics) evaluate at fixed world XZ using an upper-envelope surface.
        /// </summary>
        public virtual bool AllowsOverhang => false;

        /// <summary>Depth-aware vertical displacement (or upper-envelope height for overhanging layers).</summary>
        public virtual float SampleDisplacement(Vector2 worldXZ, float simulationTime, float waterDepth) =>
            SampleDisplacement(worldXZ, simulationTime);

        /// <summary>
        /// Ensures any lazily generated internal caches (e.g. spectral component tables) are initialized
        /// on the main thread before parallel mesh evaluation.
        /// </summary>
        public virtual void PrepareForSampling() { }

        /// <summary>
        /// Forward 3D mesh displacement at undisplaced reference XZ.
        /// Layers with horizontal motion can override this to compute horizontal and vertical offsets in a single pass.
        /// </summary>
        public virtual Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            Vector2 h = SampleHorizontalDisplacement(referenceXZ, simulationTime);
            float y = SampleDisplacement(referenceXZ, simulationTime, waterDepth);
            return new Vector3(h.x, y, h.y);
        }

        /// <summary>Depth-aware kinematics evaluation.</summary>
        public virtual WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime, float waterDepth) =>
            SampleKinematics(referenceXZ, simulationTime);

        /// <summary>
        /// Evaluates displacement, spatial derivatives, and orbital water velocity at undisplaced reference XZ.
        /// Built-in layers override this with exact analytical formulas; custom layers inherit a central-difference fallback.
        /// </summary>
        public virtual WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime)
        {
            const float h = FiniteDifferenceStep;
            const float inv2h = 0.5f / h;

            var dx = new Vector2(h, 0f);
            var dz = new Vector2(0f, h);

            float y = SampleDisplacement(referenceXZ, simulationTime);
            float dydx = (SampleDisplacement(referenceXZ + dx, simulationTime)
                        - SampleDisplacement(referenceXZ - dx, simulationTime)) * inv2h;
            float dydz = (SampleDisplacement(referenceXZ + dz, simulationTime)
                        - SampleDisplacement(referenceXZ - dz, simulationTime)) * inv2h;
            float dydt = (SampleDisplacement(referenceXZ, simulationTime + h)
                        - SampleDisplacement(referenceXZ, simulationTime - h)) * inv2h;

            Vector2 horiz = Vector2.zero;
            Vector2 dhdx = Vector2.zero;
            Vector2 dhdz = Vector2.zero;
            Vector2 dhdt = Vector2.zero;
            if (HorizontalSlopeBound > 0f)
            {
                horiz = SampleHorizontalDisplacement(referenceXZ, simulationTime);
                dhdx = (SampleHorizontalDisplacement(referenceXZ + dx, simulationTime)
                      - SampleHorizontalDisplacement(referenceXZ - dx, simulationTime)) * inv2h;
                dhdz = (SampleHorizontalDisplacement(referenceXZ + dz, simulationTime)
                      - SampleHorizontalDisplacement(referenceXZ - dz, simulationTime)) * inv2h;
                dhdt = (SampleHorizontalDisplacement(referenceXZ, simulationTime + h)
                      - SampleHorizontalDisplacement(referenceXZ, simulationTime - h)) * inv2h;
            }

            return new WaveLayerSample
            {
                VerticalDisplacement = y,
                HorizontalDisplacement = horiz,
                VerticalSlope = new Vector2(dydx, dydz),
                HorizontalDerivativeX = dhdx,
                HorizontalDerivativeZ = dhdz,
                Velocity = new Vector3(dhdt.x, dydt, dhdt.y)
            };
        }
    }
}
