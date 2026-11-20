using UnityEngine;

namespace OceanWaves
{
    public abstract class WaveLayer : ScriptableObject
    {
        /// <summary>Returns vertical displacement in metres at world XZ and simulation time in seconds.</summary>
        public abstract float SampleDisplacement(Vector2 worldXZ, float simulationTime);
    }
}
