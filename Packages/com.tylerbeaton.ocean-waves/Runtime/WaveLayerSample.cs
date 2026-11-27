using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Local displacement, spatial derivatives, and orbital water velocity of a WaveLayer
    /// evaluated at an undisplaced reference XZ coordinate.
    /// </summary>
    public struct WaveLayerSample
    {
        public float VerticalDisplacement;
        public Vector2 HorizontalDisplacement;

        /// <summary>Partial derivatives of vertical displacement with respect to reference XZ: (dY/dx0, dY/dz0).</summary>
        public Vector2 VerticalSlope;

        /// <summary>Partial derivative of horizontal displacement with respect to x0: (dHx/dx0, dHz/dx0).</summary>
        public Vector2 HorizontalDerivativeX;

        /// <summary>Partial derivative of horizontal displacement with respect to z0: (dHx/dz0, dHz/dz0).</summary>
        public Vector2 HorizontalDerivativeZ;

        /// <summary>Orbital water particle velocity in world-space m/s.</summary>
        public Vector3 Velocity;
    }
}
