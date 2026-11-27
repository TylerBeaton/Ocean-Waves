using UnityEngine;

namespace OceanWaves
{
    public abstract class WaveLayer : ScriptableObject
    {
        /// <summary>Returns vertical displacement at undisplaced world XZ, using metres and seconds.</summary>
        public abstract float SampleDisplacement(Vector2 worldXZ, float simulationTime);

        /// <summary>Returns the optional horizontal offset in metres at undisplaced world XZ.</summary>
        public virtual Vector2 SampleHorizontalDisplacement(Vector2 worldXZ, float simulationTime) => Vector2.zero;

        /// <summary>Upper bound on the magnitude of the horizontal offset derivative in any direction.</summary>
        public virtual float HorizontalSlopeBound => 0f;
    }
}
