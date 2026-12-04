using UnityEngine;

namespace OceanWaves
{
    /// <summary>Per-vertex diagnostics for the displaced ocean grid that drive the water shader's foam and debug views.</summary>
    public static class WaveGridDiagnostics
    {
        /// <summary>
        /// Jacobian determinant of the horizontal mapping (reference XZ to displaced XZ) at a grid vertex.
        /// 1 = undisturbed, below 1 = horizontally compressed (crest pinching / foam),
        /// 0 = singular, and negative = the surface has folded over itself (overhang).
        /// Uses central differences over grid neighbours (one-sided at the border) in row-major order.
        /// </summary>
        public static float ComputeJacobian(Vector3[] referencePositions, Vector3[] displacedPositions, int resolution, int index)
        {
            int row = index / resolution;
            int column = index - row * resolution;

            int c0 = Mathf.Max(column - 1, 0);
            int c1 = Mathf.Min(column + 1, resolution - 1);
            int r0 = Mathf.Max(row - 1, 0);
            int r1 = Mathf.Min(row + 1, resolution - 1);

            int left = row * resolution + c0;
            int right = row * resolution + c1;
            int down = r0 * resolution + column;
            int up = r1 * resolution + column;

            Vector2 refU = XZ(referencePositions[right]) - XZ(referencePositions[left]);
            Vector2 refV = XZ(referencePositions[up]) - XZ(referencePositions[down]);
            Vector2 dispU = XZ(displacedPositions[right]) - XZ(displacedPositions[left]);
            Vector2 dispV = XZ(displacedPositions[up]) - XZ(displacedPositions[down]);

            float refDet = refU.x * refV.y - refU.y * refV.x;
            if (Mathf.Abs(refDet) < 1e-8f)
            {
                return 1f;
            }

            float dispDet = dispU.x * dispV.y - dispU.y * dispV.x;
            return dispDet / refDet;
        }

        private static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
    }
}
