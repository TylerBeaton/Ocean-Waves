using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Reusable vessel wake profile preset that can be applied to any KelvinWakeEmitter.
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Kelvin Wake Preset", fileName = "Kelvin Wake Preset")]
    public sealed class KelvinWakePreset : ScriptableObject
    {
        [SerializeField, TextArea(2, 3)] private string description;
        [SerializeField, Min(0f)] private float amplitude = 0.14f;
        [SerializeField, Min(0.5f)] private float hullBeam = 2.0f;
        [SerializeField, Min(4f)] private float wakeLength = 32f;
        [SerializeField, Range(0f, 2.5f)] private float cuspScale = 1.1f;
        [SerializeField, Min(0.5f), Tooltip("Suggested cruise speed in m/s (applied to Demo Speed when using Demo Cruise).")]
        private float suggestedSpeed = 4.2f;

        public string Description => description;
        public float Amplitude => Mathf.Max(0f, amplitude);
        public float HullBeam => Mathf.Max(0.5f, hullBeam);
        public float WakeLength => Mathf.Max(4f, wakeLength);
        public float CuspScale => Mathf.Max(0f, cuspScale);
        public float SuggestedSpeed => Mathf.Max(0.5f, suggestedSpeed);
    }
}
