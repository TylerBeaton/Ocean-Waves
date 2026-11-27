using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Supplies local still-water depth (in metres, >= 0) at any world-space XZ coordinate.
    /// Zero indicates dry land / shoreline at or above the neutral waterline.
    /// </summary>
    public interface IBathymetryProvider
    {
        float SampleWaterDepth(Vector2 worldXZ);
    }
}
