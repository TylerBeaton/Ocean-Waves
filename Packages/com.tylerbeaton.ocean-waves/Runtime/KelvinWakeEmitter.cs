using System.Collections.Generic;
using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Attaches to a moving boat (or standalone GameObject) and emits a dynamic curved Kelvin V-wake
    /// along the vessel's breadcrumb path onto an OceanSurface. Includes an optional Demo Cruise mode.
    /// </summary>
    public sealed class KelvinWakeEmitter : MonoBehaviour
    {
        private const float TrailSampleSpacing = 1.25f;
        private const int MaxTrailSamples = 64;

        private struct RecordedNode
        {
            public Vector2 PositionXZ;
            public float Speed;
            public float Timestamp;
        }

        [SerializeField] private OceanSurface oceanSurface;

        [Header("Wake Parameters")]
        [SerializeField, Min(0f), Tooltip("Peak wake elevation in metres.")]
        private float amplitude = 0.40f;
        [SerializeField, Min(0.5f), Tooltip("Vessel hull beam width in metres.")]
        private float hullBeam = 2.2f;
        [SerializeField, Min(4f), Tooltip("Trailing wake length behind the bow in metres.")]
        private float wakeLength = 36f;
        [SerializeField, Range(0f, 2.5f), Tooltip("Relative strength of the 19.47-degree divergent cusp arms.")]
        private float cuspScale = 1.2f;
        [SerializeField, Min(0f), Tooltip("Velocity smoothing time (seconds) when tracking Transform motion.")]
        private float velocitySmoothingTime = 0.18f;
        [SerializeField, Min(0.5f), Tooltip("Seconds before a curved wake trail fades away after the boat passes or stops.")]
        private float trailFadeLifetime = 8.0f;

        public enum DemoPathMode
        {
            FigureEight,
            StraightPass
        }

        [Header("Demo Cruise Preview")]
        [SerializeField, Tooltip("When enabled, automatically cruises a virtual vessel across the 72m patch in Play Mode.")]
        private bool enableDemoCruise = true;
        [SerializeField, Tooltip("Path shape used when Demo Cruise is enabled.")]
        private DemoPathMode demoPathMode = DemoPathMode.FigureEight;
        [SerializeField, Min(0.5f), Tooltip("Cruise speed in m/s when Demo Cruise is enabled.")]
        private float demoSpeed = 4.8f;
        [SerializeField, Tooltip("Travel heading in degrees clockwise from +Z toward +X (used in StraightPass mode).")]
        private float demoHeading = 20f;
        [SerializeField, Min(6f), Tooltip("Radius of each circular loop of the figure-8 path in metres.")]
        private float figureEightLoopRadius = 13f;
        [SerializeField, Min(10f), Tooltip("Half-span of the straight demo pass before looping back.")]
        private float demoPassHalfLength = 42f;

        private KelvinWakeDisturbance wake;
        private readonly List<RecordedNode> recordedTrail = new List<RecordedNode>(MaxTrailSamples);
        private Vector2 previousPositionXZ;
        private Vector2 lastForwardXZ = Vector2.up;
        private float smoothedSpeed;
        private bool hasPreviousPosition;
        private float demoDistance;
        private float figureEightPhase;

        public KelvinWakeDisturbance Wake => wake;

        /// <summary>
        /// Applies a KelvinWakePreset's vessel parameters (amplitude, beam, wake length, cusp scale, and demo speed).
        /// </summary>
        public void ApplyPreset(KelvinWakePreset preset)
        {
            if (preset == null)
            {
                return;
            }

            amplitude = preset.Amplitude;
            hullBeam = preset.HullBeam;
            wakeLength = preset.WakeLength;
            cuspScale = preset.CuspScale;
            demoSpeed = preset.SuggestedSpeed;
        }

        private void OnEnable()
        {
            if (oceanSurface == null)
            {
                oceanSurface = GetComponent<OceanSurface>();
            }

            Vector2 startXZ = new Vector2(transform.position.x, transform.position.z);
            Vector2 startFwd = new Vector2(transform.forward.x, transform.forward.z);
            if (startFwd.sqrMagnitude > 1e-4f)
            {
                lastForwardXZ = startFwd.normalized;
            }

            wake = new KelvinWakeDisturbance(startXZ, lastForwardXZ, 0f, amplitude, hullBeam, wakeLength, cuspScale);
            if (oceanSurface != null)
            {
                oceanSurface.RegisterDisturbance(wake);
            }

            recordedTrail.Clear();
            previousPositionXZ = startXZ;
            smoothedSpeed = 0f;
            hasPreviousPosition = true;
            demoDistance = -demoPassHalfLength;
            figureEightPhase = 0f;
        }

        private void OnDisable()
        {
            if (wake != null)
            {
                wake.MarkExpired();
                if (oceanSurface != null)
                {
                    oceanSurface.UnregisterDisturbance(wake);
                }
                wake = null;
            }
            recordedTrail.Clear();
            hasPreviousPosition = false;
        }

        private void Update()
        {
            if (wake == null || !Application.IsPlaying(gameObject))
            {
                return;
            }

            if (enableDemoCruise)
            {
                if (demoPathMode == DemoPathMode.FigureEight)
                {
                    UpdateFigureEightDemo(Time.deltaTime, Time.time);
                    return;
                }

                recordedTrail.Clear();
                float rad = demoHeading * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
                float totalSpan = 2f * Mathf.Max(10f, demoPassHalfLength) + wakeLength;
                demoDistance += demoSpeed * Time.deltaTime;
                if (demoDistance > demoPassHalfLength + wakeLength)
                {
                    demoDistance -= totalSpan;
                }

                Vector2 origin = new Vector2(transform.position.x, transform.position.z);
                Vector2 bowXZ = origin + dir * demoDistance;
                wake.UpdateVesselState(bowXZ, dir, demoSpeed, amplitude, hullBeam, wakeLength, cuspScale);
                return;
            }

            var currentXZ = new Vector2(transform.position.x, transform.position.z);
            float dt = Time.deltaTime;
            float now = Time.time;
            float instantSpeed = 0f;
            if (hasPreviousPosition && dt > 1e-5f)
            {
                Vector2 delta = currentXZ - previousPositionXZ;
                float dist = delta.magnitude;
                instantSpeed = dist / dt;
                if (dist > 1e-4f)
                {
                    Vector2 targetDir = delta / dist;
                    float dirAlpha = velocitySmoothingTime > 1e-4f
                        ? 1f - Mathf.Exp(-dt / velocitySmoothingTime)
                        : 1f;
                    Vector2 blended = Vector2.Lerp(lastForwardXZ, targetDir, dirAlpha);
                    if (blended.sqrMagnitude > 1e-6f)
                    {
                        lastForwardXZ = blended.normalized;
                    }
                }
            }

            float speedAlpha = velocitySmoothingTime > 1e-4f && dt > 1e-5f
                ? 1f - Mathf.Exp(-dt / velocitySmoothingTime)
                : 1f;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, instantSpeed, speedAlpha);

            UpdateRecordedTrail(currentXZ, smoothedSpeed, now);
            previousPositionXZ = currentXZ;
            hasPreviousPosition = true;

            if (recordedTrail.Count >= 2)
            {
                KelvinWakeDisturbance.TrailSample[] snapshot = BuildTrailSnapshot(currentXZ, smoothedSpeed, now);
                wake.UpdateTrailState(
                    snapshot, lastForwardXZ, smoothedSpeed, amplitude, hullBeam, wakeLength, cuspScale, trailFadeLifetime);
            }
            else
            {
                wake.UpdateVesselState(currentXZ, lastForwardXZ, smoothedSpeed, amplitude, hullBeam, wakeLength, cuspScale);
            }
        }

        private void UpdateFigureEightDemo(float dt, float now)
        {
            float r = Mathf.Max(6f, figureEightLoopRadius);
            float twoPi = 2f * Mathf.PI;
            float fourPi = 4f * Mathf.PI;

            // True Number-8 made of two tangent circles of constant radius r (constant, gentle turn rate):
            // Loop 1 [0, 2pi): centered at (0, +r), starting at (0, 0) heading +X, curving counter-clockwise.
            // Loop 2 [2pi, 4pi): centered at (0, -r), starting at (0, 0) heading +X, curving clockwise.
            figureEightPhase = (figureEightPhase + (demoSpeed * dt) / r) % fourPi;

            var centerXZ = oceanSurface != null
                ? new Vector2(oceanSurface.transform.position.x, oceanSurface.transform.position.z)
                : new Vector2(transform.position.x, transform.position.z);

            Vector2 localPos;
            Vector2 fwd;
            if (figureEightPhase < twoPi)
            {
                float a = figureEightPhase;
                localPos = new Vector2(r * Mathf.Sin(a), r - r * Mathf.Cos(a));
                fwd = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            else
            {
                float a = figureEightPhase - twoPi;
                localPos = new Vector2(r * Mathf.Sin(a), -r + r * Mathf.Cos(a));
                fwd = new Vector2(Mathf.Cos(a), -Mathf.Sin(a));
            }

            Vector2 bowXZ = centerXZ + localPos;
            lastForwardXZ = fwd;

            // If this emitter is on its own vessel GameObject (not directly on OceanSurface), move it along the figure-8 too.
            if (GetComponent<OceanSurface>() == null)
            {
                float surfaceY = oceanSurface != null ? oceanSurface.SampleHeight(new Vector3(bowXZ.x, 0f, bowXZ.y), now) : transform.position.y;
                transform.position = new Vector3(bowXZ.x, surfaceY, bowXZ.y);
                transform.rotation = Quaternion.LookRotation(new Vector3(fwd.x, 0f, fwd.y), Vector3.up);
            }

            UpdateRecordedTrail(bowXZ, demoSpeed, now);
            if (recordedTrail.Count >= 2)
            {
                KelvinWakeDisturbance.TrailSample[] snapshot = BuildTrailSnapshot(bowXZ, demoSpeed, now);
                wake.UpdateTrailState(
                    snapshot, fwd, demoSpeed, amplitude, hullBeam, wakeLength, cuspScale, trailFadeLifetime);
            }
            else
            {
                wake.UpdateVesselState(bowXZ, fwd, demoSpeed, amplitude, hullBeam, wakeLength, cuspScale);
            }
        }

        private void UpdateRecordedTrail(Vector2 currentXZ, float speed, float now)
        {
            // Prune expired older nodes from the tail.
            for (int i = recordedTrail.Count - 1; i >= 0; i--)
            {
                if (now - recordedTrail[i].Timestamp > trailFadeLifetime)
                {
                    recordedTrail.RemoveAt(i);
                }
            }

            if (recordedTrail.Count == 0)
            {
                if (speed > 0.2f)
                {
                    recordedTrail.Add(new RecordedNode { PositionXZ = currentXZ, Speed = speed, Timestamp = now });
                }
                return;
            }

            float distFromNewest = Vector2.Distance(currentXZ, recordedTrail[0].PositionXZ);
            if (distFromNewest >= TrailSampleSpacing)
            {
                recordedTrail.Insert(0, new RecordedNode { PositionXZ = currentXZ, Speed = speed, Timestamp = now });
                if (recordedTrail.Count > MaxTrailSamples)
                {
                    recordedTrail.RemoveAt(recordedTrail.Count - 1);
                }
            }
        }

        private KelvinWakeDisturbance.TrailSample[] BuildTrailSnapshot(Vector2 currentXZ, float currentSpeed, float now)
        {
            // While moving, prepend the live bow; once stopped, let the existing recorded trail
            // keep its recorded speeds so it propagates and dissipates naturally instead of snapping off.
            var samples = new List<KelvinWakeDisturbance.TrailSample>(recordedTrail.Count + 1);
            float cumulativeArc = 0f;
            Vector2 prevPos;
            int startIndex = 0;

            if (currentSpeed > 0.35f)
            {
                samples.Add(new KelvinWakeDisturbance.TrailSample(currentXZ, 0f, currentSpeed, now));
                prevPos = currentXZ;
            }
            else
            {
                RecordedNode head = recordedTrail[0];
                samples.Add(new KelvinWakeDisturbance.TrailSample(head.PositionXZ, 0f, head.Speed, head.Timestamp));
                prevPos = head.PositionXZ;
                startIndex = 1;
            }

            for (int i = startIndex; i < recordedTrail.Count; i++)
            {
                RecordedNode node = recordedTrail[i];
                float seg = Vector2.Distance(prevPos, node.PositionXZ);
                if (seg < 0.05f)
                {
                    continue;
                }

                cumulativeArc += seg;
                samples.Add(new KelvinWakeDisturbance.TrailSample(node.PositionXZ, cumulativeArc, node.Speed, node.Timestamp));
                prevPos = node.PositionXZ;
                if (cumulativeArc >= wakeLength)
                {
                    break;
                }
            }

            return samples.ToArray();
        }
    }
}
