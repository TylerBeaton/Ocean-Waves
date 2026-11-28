using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Runtime dynamic wave disturbance (such as a circular splash ripple or moving boat Kelvin wake)
    /// evaluated additively on top of OceanSurface's WaveLayerStack.
    /// Implementations must be safe to read concurrently from OceanSurface's parallel mesh update.
    /// </summary>
    public interface IWaveDisturbance
    {
        bool IsExpired(float simulationTime);
        float SampleDisplacement(Vector2 worldXZ, float simulationTime);
        WaveLayerSample SampleKinematics(Vector2 worldXZ, float simulationTime);
    }
}
