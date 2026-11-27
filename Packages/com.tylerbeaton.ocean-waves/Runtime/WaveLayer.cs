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
