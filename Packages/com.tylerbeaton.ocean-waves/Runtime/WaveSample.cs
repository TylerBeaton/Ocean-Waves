using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Physical ocean surface sample at a fixed world-space XZ coordinate and simulation time.
    /// All quantities use world-space metres and seconds (+Y up).
    /// </summary>
    public readonly struct WaveSample
    {
        public float Height { get; }
        public Vector3 Normal { get; }
        public Vector3 Velocity { get; }

        public WaveSample(float height, Vector3 normal, Vector3 velocity)
        {
            Height = height;
            Normal = normal;
            Velocity = velocity;
        }

        public static WaveSample Flat(float height) =>
            new WaveSample(height, Vector3.up, Vector3.zero);
    }
}
