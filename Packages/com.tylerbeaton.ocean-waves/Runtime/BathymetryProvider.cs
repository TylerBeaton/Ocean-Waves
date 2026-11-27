using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Scene-assignable base component implementing IBathymetryProvider for OceanSurface.
    /// </summary>
    public abstract class BathymetryProvider : MonoBehaviour, IBathymetryProvider
    {
        public abstract float SampleWaterDepth(Vector2 worldXZ);
    }
}
