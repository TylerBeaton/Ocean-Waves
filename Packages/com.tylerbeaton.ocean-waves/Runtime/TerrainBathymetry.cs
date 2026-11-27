using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Samples local water depth from a Unity Terrain relative to an OceanSurface neutral waterline
    /// (or an explicit waterlineY fallback).
    /// </summary>
    public sealed class TerrainBathymetry : BathymetryProvider
    {
        [SerializeField] private Terrain terrain;
        [SerializeField] private OceanSurface oceanSurface;
        [SerializeField] private float waterlineY;

        public override float SampleWaterDepth(Vector2 worldXZ)
        {
            if (terrain == null)
            {
                return 0f;
            }

            float surfaceY = oceanSurface != null ? oceanSurface.NeutralWaterlineY : waterlineY;
            float seabedY = terrain.SampleHeight(new Vector3(worldXZ.x, 0f, worldXZ.y)) + terrain.transform.position.y;
            return Mathf.Max(0f, surfaceY - seabedY);
        }
    }
}
