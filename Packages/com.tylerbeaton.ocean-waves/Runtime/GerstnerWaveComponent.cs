using System;
using UnityEngine;

namespace OceanWaves
{
    [Serializable]
    public struct GerstnerWaveComponent
    {
        public const float MinimumWavelength = 3f;

        [Min(0f)] public float amplitude;
        [Min(MinimumWavelength)] public float wavelength;
        [Range(0f, 1f)] public float steepness;
        [Tooltip("Travel direction in degrees clockwise from world +Z toward +X.")]
        public float travelHeading;
        public float phaseOffsetRadians;

        public GerstnerWaveComponent(
            float amplitude,
            float wavelength,
            float steepness,
            float travelHeading,
            float phaseOffsetRadians = 0f)
        {
            this.amplitude = amplitude;
            this.wavelength = wavelength;
            this.steepness = steepness;
            this.travelHeading = travelHeading;
            this.phaseOffsetRadians = phaseOffsetRadians;
        }

        internal float WaveNumber => 2f * Mathf.PI / Mathf.Max(MinimumWavelength, wavelength);
        internal float SafeAmplitude => Mathf.Max(0f, amplitude);
        internal float HorizontalAmplitude => Mathf.Clamp01(steepness) * SafeAmplitude;
        internal float HorizontalSlopeBound => WaveNumber * HorizontalAmplitude;

        internal Vector2 Direction
        {
            get
            {
                float radians = travelHeading * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            }
        }
    }
}
