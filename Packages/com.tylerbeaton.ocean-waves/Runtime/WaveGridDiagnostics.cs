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

        /// <summary>
        /// Advances the persistent foam trail buffer by one time step: diffuses slightly into 4-neighbours,
        /// decays exponentially over <paramref name="decayTime"/> seconds, and injects new foam from
        /// Jacobian compression and breaking progress.
        /// </summary>
        public static void StepFoamTrail(
            float[] currentTrail,
            float[] nextTrail,
            Vector2[] diagnosticsA,
            int resolution,
            float deltaTime,
            float jacobianThreshold,
            float jacobianSoftness,
            float breakingWeight,
            float decayTime,
            float diffusion)
        {
            float safeSoftness = Mathf.Max(jacobianSoftness, 0.001f);
            bool advance = deltaTime > 0f;
            float decay = advance && decayTime > 1e-4f ? Mathf.Exp(-deltaTime / decayTime) : 0f;
            float diffuseT = advance ? Mathf.Clamp01(diffusion * deltaTime) : 0f;

            for (int row = 0; row < resolution; row++)
            {
                int rowOffset = row * resolution;
                int r0 = row > 0 ? row - 1 : 0;
                int r1 = row < resolution - 1 ? row + 1 : resolution - 1;
                int downOffset = r0 * resolution;
                int upOffset = r1 * resolution;

                for (int col = 0; col < resolution; col++)
                {
                    int idx = rowOffset + col;
                    Vector2 diag = diagnosticsA[idx];
                    float compression = Mathf.Clamp01((jacobianThreshold - diag.x) / safeSoftness);
                    float breakingFoam = diag.y * breakingWeight * Mathf.Clamp01(0.25f + compression);
                    float instant = Mathf.Clamp01(compression + breakingFoam);

                    if (!advance)
                    {
                        nextTrail[idx] = instant;
                        continue;
                    }

                    int c0 = col > 0 ? col - 1 : 0;
                    int c1 = col < resolution - 1 ? col + 1 : resolution - 1;
                    float avgNeighbors = 0.25f * (
                        currentTrail[rowOffset + c0]
                        + currentTrail[rowOffset + c1]
                        + currentTrail[downOffset + col]
                        + currentTrail[upOffset + col]);

                    float persisted = Mathf.Lerp(currentTrail[idx], avgNeighbors, diffuseT) * decay;
                    nextTrail[idx] = Mathf.Clamp01(Mathf.Max(persisted, instant));
                }
            }
        }

        /// <summary>Packs a 0..1 float foam trail buffer into 8-bit R8 bytes for GPU upload.</summary>
        public static void PackFoamTrailBytes(float[] trail, byte[] dstBytes)
        {
            int count = trail.Length;
            for (int i = 0; i < count; i++)
            {
                float v = trail[i];
                dstBytes[i] = v <= 0f ? (byte)0 : (v >= 1f ? (byte)255 : (byte)(v * 255f + 0.5f));
            }
        }

        private static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
    }
}
