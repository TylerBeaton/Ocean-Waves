using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Reusable multi-layer sea state preset that can be applied to any OceanSurface.
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Sea State Preset", fileName = "Sea State Preset")]
    public sealed class SeaStatePreset : ScriptableObject
    {
        [SerializeField, TextArea(2, 4)] private string description;
        [SerializeField] private WaveLayerStack waveLayers = new WaveLayerStack();

        public string Description => description;
        public WaveLayerStack WaveLayers => waveLayers;
    }
}
