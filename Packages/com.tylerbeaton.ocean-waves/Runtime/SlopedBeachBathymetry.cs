using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Planar sloped seabed bathymetry for testing coastal shoaling and breaking zones.
    /// Water depth increases linearly from minimumDepth along offshoreHeading.
    /// </summary>
    public sealed class SlopedBeachBathymetry : BathymetryProvider
    {
        [SerializeField, Tooltip("Direction in degrees clockwise from world +Z toward +X in which water gets deeper.")]
        private float offshoreHeading = 180f;

        [SerializeField, Tooltip("Signed distance (metres) along offshoreHeading from this transform where depth starts increasing.")]
        private float shorelineOffset = -36f;

        [SerializeField, Min(0f), Tooltip("Seabed slope (rise/run, e.g. 0.08 = 8% beach slope).")]
        private float beachSlope = 0.08f;

        [SerializeField, Min(0f)]
        private float minimumDepth = 0.5f;

        [SerializeField, Min(0.1f)]
        private float maximumDepth = 50f;

        public Vector2 OffshoreDirection
        {
            get
            {
                float rad = offshoreHeading * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            }
        }

        public override float SampleWaterDepth(Vector2 worldXZ)
        {
            var originXZ = new Vector2(transform.position.x, transform.position.z);
            float distanceOffshore = Vector2.Dot(worldXZ - originXZ, OffshoreDirection) - shorelineOffset;
            float minD = Mathf.Max(0f, minimumDepth);
            float maxD = Mathf.Max(minD, maximumDepth);
            float depth = minD + Mathf.Max(0f, distanceOffshore) * Mathf.Max(0f, beachSlope);
            return Mathf.Clamp(depth, minD, maxD);
        }
    }
}
