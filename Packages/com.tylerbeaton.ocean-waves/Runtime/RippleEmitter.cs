using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Emits CircularRippleDisturbance splashes onto an OceanSurface:
    /// - Click anywhere on the water in Game View (when Click To Emit is enabled)
    /// - Emit periodically at this transform (or Custom Origin XZ) with optional scatter
    /// - Trigger on demand via EmitNow() / EmitAt(worldPosition)
    /// </summary>
    public sealed class RippleEmitter : MonoBehaviour
    {
        [SerializeField] private OceanSurface oceanSurface;
        [SerializeField, Min(0f), Tooltip("Initial ripple peak amplitude in metres.")]
        private float amplitude = 0.45f;
        [SerializeField, Min(0.5f), Tooltip("Carrier wavelength of the ripple ring in metres.")]
        private float wavelength = 4.5f;
        [SerializeField, Min(0.5f), Tooltip("Radial width of the expanding ring packet in metres.")]
        private float packetWidth = 3.5f;
        [SerializeField, Min(0.25f), Tooltip("Lifetime of each ripple in seconds before auto-pruning.")]
        private float lifetime = 10.0f;

        [Header("Placement")]
        [SerializeField, Tooltip("When enabled, left-clicking the water in Game View spawns a ripple at the clicked point.")]
        private bool clickToEmit = true;
        [SerializeField, Tooltip("When enabled, periodic/manual EmitNow() uses Custom Origin XZ instead of this Transform's position.")]
        private bool useCustomOrigin;
        [SerializeField, Tooltip("World-space XZ coordinate used when Use Custom Origin is checked.")]
        private Vector2 customOriginXZ;
        [SerializeField, Min(0f), Tooltip("Optional random horizontal scatter radius around the origin (0 = exact spot).")]
        private float scatterRadius;

        [Header("Periodic Preview")]
        [SerializeField] private bool emitPeriodically = true;
        [SerializeField, Min(0.1f)] private float emitInterval = 2.0f;

        private float nextEmitTime;

        private void OnEnable()
        {
            if (oceanSurface == null)
            {
                oceanSurface = GetComponent<OceanSurface>();
            }
            nextEmitTime = Time.time;
        }

        private void Update()
        {
            if (!Application.IsPlaying(gameObject) || oceanSurface == null)
            {
                return;
            }

            if (clickToEmit && Input.GetMouseButtonDown(0))
            {
                TryEmitFromScreenPoint(Input.mousePosition);
            }

            if (emitPeriodically && Time.time >= nextEmitTime)
            {
                EmitNow();
                nextEmitTime = Time.time + Mathf.Max(0.1f, emitInterval);
            }
        }

        [ContextMenu("Emit Ripple Now")]
        public CircularRippleDisturbance EmitNow()
        {
            Vector3 origin = useCustomOrigin
                ? new Vector3(customOriginXZ.x, oceanSurface != null ? oceanSurface.NeutralWaterlineY : 0f, customOriginXZ.y)
                : transform.position;

            if (scatterRadius > 0f)
            {
                Vector2 offset = Random.insideUnitCircle * scatterRadius;
                origin += new Vector3(offset.x, 0f, offset.y);
            }
            return EmitAt(origin);
        }

        public CircularRippleDisturbance EmitAt(Vector3 worldPosition)
        {
            if (oceanSurface == null)
            {
                return null;
            }
            return oceanSurface.EmitRipple(worldPosition, amplitude, wavelength, packetWidth, lifetime);
        }

        private void TryEmitFromScreenPoint(Vector3 screenPosition)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Ray ray = cam.ScreenPointToRay(screenPosition);
            var waterPlane = new Plane(Vector3.up, new Vector3(0f, oceanSurface.NeutralWaterlineY, 0f));
            if (waterPlane.Raycast(ray, out float enter) && enter > 0f)
            {
                EmitAt(ray.GetPoint(enter));
            }
        }
    }
}
