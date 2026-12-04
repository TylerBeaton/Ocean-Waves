using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Hydrodynamic Kelvin ship wake disturbance confined inside the universal 19.47-degree
    /// half-angle (arcsin(1/3)) V-wedge trailing behind a moving vessel.
    /// Supports both straight-line analytical evaluation and curved vessel breadcrumb trails
    /// so turning boats leave smoothly curving wakes that decay naturally with distance and age.
    /// </summary>
    public sealed class KelvinWakeDisturbance : IWaveDisturbance
    {
        /// <summary>tan(arcsin(1/3)) = 1 / sqrt(8) ~ 0.353553 (19.4712 deg Kelvin half-angle).</summary>
        public const float KelvinWedgeTanHalfAngle = 0.35355339f;

        // Divergent cusp crest angle = arctan(1 / sqrt(2)) = 35.264 deg to vessel track.
        // Normal to cusp crest has components (cos(54.736 deg), -sin(54.736 deg)) = (1/sqrt(3), -sqrt(2/3)).
        private const float CuspLongitudinalCos = 0.57735027f;
        private const float CuspLateralSin = 0.81649658f;
        private const float MinimumActiveSpeed = 0.35f;
        private const float MinimumWavelength = 5.0f;
        private const float MaximumWavelength = 28.0f;
        private const float MaxWakeSteepnessAk = 0.32f;

        /// <summary>Breadcrumb sample along a vessel's recent world-space XZ path.</summary>
        public readonly struct TrailSample
        {
            public readonly Vector2 PositionXZ;
            public readonly float ArcDistanceBehindBow;
            public readonly float Speed;
            public readonly float Timestamp;

            public TrailSample(Vector2 positionXZ, float arcDistanceBehindBow, float speed, float timestamp)
            {
                PositionXZ = positionXZ;
                ArcDistanceBehindBow = arcDistanceBehindBow;
                Speed = speed;
                Timestamp = timestamp;
            }
        }

        private readonly struct VesselState
        {
            public readonly Vector2 BowXZ;
            public readonly Vector2 ForwardDir;
            public readonly Vector2 RightDir;
            public readonly float Speed;
            public readonly float Amplitude;
            public readonly float Beam;
            public readonly float WakeLength;
            public readonly float CuspScale;
            public readonly float TransverseWaveNumber;
            public readonly float DivergentWaveNumber;
            public readonly float TrailFadeLifetime;
            public readonly TrailSample[] Trail;
            public readonly Vector2 BoundsMinXZ;
            public readonly Vector2 BoundsMaxXZ;
            public readonly bool Active;

            public VesselState(
                Vector2 bowXZ,
                Vector2 forwardDir,
                float speed,
                float amplitude,
                float beam,
                float wakeLength,
                float cuspScale,
                TrailSample[] trail = null,
                float trailFadeLifetime = 6.0f)
            {
                BowXZ = bowXZ;
                ForwardDir = forwardDir.sqrMagnitude > 1e-6f ? forwardDir.normalized : Vector2.up;
                RightDir = new Vector2(ForwardDir.y, -ForwardDir.x);
                Speed = Mathf.Max(0f, speed);
                Amplitude = Mathf.Max(0f, amplitude);
                Beam = Mathf.Max(0.5f, beam);
                WakeLength = Mathf.Max(4f, wakeLength);
                CuspScale = Mathf.Max(0f, cuspScale);
                TrailFadeLifetime = Mathf.Max(0.5f, trailFadeLifetime);
                Trail = trail;

                float wavelength = Mathf.Clamp(
                    2f * Mathf.PI * Speed * Speed / WaveDispersion.Gravity,
                    MinimumWavelength,
                    MaximumWavelength);
                TransverseWaveNumber = 2f * Mathf.PI / wavelength;
                DivergentWaveNumber = 1.5f * TransverseWaveNumber;
                float maxPhysicalAmp = MaxWakeSteepnessAk / TransverseWaveNumber;
                Amplitude = Mathf.Min(Amplitude, maxPhysicalAmp);

                if (trail != null && trail.Length >= 2)
                {
                    float pad = WakeLength * KelvinWedgeTanHalfAngle * 1.65f + Beam + 4f;
                    Vector2 min = trail[0].PositionXZ;
                    Vector2 max = trail[0].PositionXZ;
                    for (int i = 1; i < trail.Length; i++)
                    {
                        Vector2 p = trail[i].PositionXZ;
                        if (p.x < min.x) min.x = p.x;
                        if (p.y < min.y) min.y = p.y;
                        if (p.x > max.x) max.x = p.x;
                        if (p.y > max.y) max.y = p.y;
                    }
                    BoundsMinXZ = min - new Vector2(pad, pad);
                    BoundsMaxXZ = max + new Vector2(pad, pad);
                    Active = Amplitude > 0f;
                }
                else
                {
                    BoundsMinXZ = Vector2.zero;
                    BoundsMaxXZ = Vector2.zero;
                    Active = Amplitude > 0f && Speed >= MinimumActiveSpeed;
                }
            }
        }

        private VesselState state;
        private bool expired;

        public Vector2 BowXZ => state.BowXZ;
        public Vector2 ForwardDirection => state.ForwardDir;
        public float Speed => state.Speed;

        public KelvinWakeDisturbance(
            Vector2 bowXZ,
            Vector2 forwardDirection,
            float speed,
            float amplitude = 0.40f,
            float beam = 2.2f,
            float wakeLength = 36f,
            float cuspScale = 1.2f)
        {
            UpdateVesselState(bowXZ, forwardDirection, speed, amplitude, beam, wakeLength, cuspScale);
        }

        /// <summary>Updates the vessel's live bow position, heading, and speed (straight-line mode).</summary>
        public void UpdateVesselState(
            Vector2 bowXZ,
            Vector2 forwardDirection,
            float speed,
            float amplitude = 0.40f,
            float beam = 2.2f,
            float wakeLength = 36f,
            float cuspScale = 1.2f)
        {
            state = new VesselState(bowXZ, forwardDirection, speed, amplitude, beam, wakeLength, cuspScale);
        }

        /// <summary>
        /// Updates the wake with a curved breadcrumb trail (index 0 = current bow, increasing indices = older stern points).
        /// Call on the main thread; the snapshot array is read concurrently by OceanSurface's parallel mesh update.
        /// </summary>
        public void UpdateTrailState(
            TrailSample[] trailSnapshot,
            Vector2 forwardDirection,
            float currentSpeed,
            float amplitude,
            float beam,
            float wakeLength,
            float cuspScale,
            float trailFadeLifetime = 6.0f)
        {
            Vector2 bow = trailSnapshot != null && trailSnapshot.Length > 0 ? trailSnapshot[0].PositionXZ : Vector2.zero;
            state = new VesselState(
                bow, forwardDirection, currentSpeed, amplitude, beam, wakeLength, cuspScale,
                trailSnapshot, trailFadeLifetime);
        }

        public void MarkExpired() => expired = true;

        public bool IsExpired(float simulationTime) => expired;

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            VesselState s = state;
            if (!s.Active)
            {
                return 0f;
            }

            return EvaluateDisplacement(worldXZ, simulationTime, in s);
        }

        public WaveLayerSample SampleKinematics(Vector2 worldXZ, float simulationTime)
        {
            VesselState s = state;
            if (!s.Active)
            {
                return default;
            }

            float y = EvaluateDisplacement(worldXZ, simulationTime, in s);
            const float eps = 0.01f;
            float dydx = (EvaluateDisplacement(worldXZ + new Vector2(eps, 0f), simulationTime, in s)
                        - EvaluateDisplacement(worldXZ - new Vector2(eps, 0f), simulationTime, in s)) / (2f * eps);
            float dydz = (EvaluateDisplacement(worldXZ + new Vector2(0f, eps), simulationTime, in s)
                        - EvaluateDisplacement(worldXZ - new Vector2(0f, eps), simulationTime, in s)) / (2f * eps);

            float vy = -s.Speed * (s.ForwardDir.x * dydx + s.ForwardDir.y * dydz);
            float omega = s.TransverseWaveNumber * s.Speed;
            Vector2 rel = worldXZ - s.BowXZ;
            float lateral = Vector2.Dot(rel, s.RightDir);
            Vector2 lateralSign = lateral >= 0f ? s.RightDir : -s.RightDir;
            Vector2 orbitalDir = (0.6f * s.ForwardDir + 0.4f * lateralSign).normalized;
            float horizontalSpeed = y * omega;

            return new WaveLayerSample
            {
                VerticalDisplacement = y,
                HorizontalDisplacement = Vector2.zero,
                VerticalSlope = new Vector2(dydx, dydz),
                HorizontalDerivativeX = Vector2.zero,
                HorizontalDerivativeZ = Vector2.zero,
                Velocity = new Vector3(orbitalDir.x * horizontalSpeed, vy, orbitalDir.y * horizontalSpeed)
            };
        }

        private static float EvaluateDisplacement(Vector2 worldXZ, float simulationTime, in VesselState s)
        {
            float behind;
            float absLateral;
            float localSpeed;
            float ageFade = 1f;

            if (s.Trail != null && s.Trail.Length >= 2)
            {
                if (worldXZ.x < s.BoundsMinXZ.x || worldXZ.x > s.BoundsMaxXZ.x ||
                    worldXZ.y < s.BoundsMinXZ.y || worldXZ.y > s.BoundsMaxXZ.y)
                {
                    return 0f;
                }

                // Reject points ahead of the bow nose.
                if (Vector2.Dot(worldXZ - s.BowXZ, s.ForwardDir) > 0f)
                {
                    return 0f;
                }

                if (!ProjectOntoTrail(worldXZ, s.Trail, out behind, out absLateral, out localSpeed, out float sampleTime))
                {
                    return 0f;
                }

                float age = Mathf.Max(0f, simulationTime - sampleTime);
                if (age >= s.TrailFadeLifetime)
                {
                    return 0f;
                }
                ageFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f * s.TrailFadeLifetime, s.TrailFadeLifetime, age));

                // When the boat slows or stops, let already-emitted wake waves continue propagating
                // and spreading outward as free gravity waves rather than freezing in place.
                float freePropagationSpeed = Mathf.Max(0f, localSpeed - s.Speed);
                behind += 0.5f * freePropagationSpeed * age;
                absLateral = Mathf.Max(0f, absLateral - 0.15f * freePropagationSpeed * age);
            }
            else
            {
                Vector2 rel = worldXZ - s.BowXZ;
                behind = -Vector2.Dot(rel, s.ForwardDir);
                absLateral = Mathf.Abs(Vector2.Dot(rel, s.RightDir));
                localSpeed = s.Speed;
            }

            if (behind <= 0f || behind >= s.WakeLength || localSpeed < MinimumActiveSpeed)
            {
                return 0f;
            }

            float halfWidth = behind * KelvinWedgeTanHalfAngle + 0.5f * s.Beam;
            float u = absLateral / halfWidth;
            if (u > 1.65f)
            {
                return 0f;
            }

            float wavelength = Mathf.Clamp(
                2f * Mathf.PI * localSpeed * localSpeed / WaveDispersion.Gravity,
                MinimumWavelength,
                MaximumWavelength);
            float kTrans = 2f * Mathf.PI / wavelength;
            float kDiv = 1.5f * kTrans;
            float effectiveAmp = Mathf.Min(s.Amplitude, MaxWakeSteepnessAk / kTrans);

            // Smooth bow entry ramp + longitudinal energy decay + tail fade.
            float bowTransition = Mathf.Max(2.5f * s.Beam, 6.0f);
            float bowRamp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(behind / bowTransition));
            float decayScale = 0.4f * s.WakeLength;
            float longDecay = Mathf.Exp(-behind / (3f * decayScale)) / Mathf.Sqrt(1f + behind / decayScale);
            float tailFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f * s.WakeLength, s.WakeLength, behind));
            float longEnv = bowRamp * longDecay * tailFade * ageFade;

            float speedScale = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MinimumActiveSpeed, 5.0f, localSpeed));

            // 1. Transverse stern waves inside the curved V-wedge.
            float transEnv = Mathf.Exp(-1.8f * u * u);
            float transverse = transEnv * Mathf.Sin(kTrans * behind);

            // 2. Divergent cusp waves along the curved 19.47-degree Kelvin arms.
            float cuspCenter = 0.92f * halfWidth;
            float cuspWidth = Mathf.Max(0.28f * halfWidth, 1.6f);
            float du = (absLateral - cuspCenter) / cuspWidth;
            float cuspEnv = Mathf.Exp(-0.5f * du * du);
            float cuspPhase = kDiv * (CuspLongitudinalCos * behind - CuspLateralSin * absLateral);
            float divergent = s.CuspScale * cuspEnv * Mathf.Sin(cuspPhase);

            float combined = 0.6f * transverse + (0.85f * s.CuspScale / Mathf.Max(1f, s.CuspScale)) * divergent;
            return effectiveAmp * speedScale * longEnv * Mathf.Clamp(combined, -1f, 1f);
        }

        private static bool ProjectOntoTrail(
            Vector2 worldXZ,
            TrailSample[] trail,
            out float behind,
            out float absLateral,
            out float speed,
            out float timestamp)
        {
            float bestDistSq = float.MaxValue;
            behind = 0f;
            speed = 0f;
            timestamp = 0f;

            for (int i = 0; i < trail.Length - 1; i++)
            {
                Vector2 a = trail[i].PositionXZ;
                Vector2 b = trail[i + 1].PositionXZ;
                Vector2 ab = b - a;
                float abLenSq = ab.sqrMagnitude;
                float t = abLenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(worldXZ - a, ab) / abLenSq) : 0f;
                Vector2 closest = a + ab * t;
                float distSq = (worldXZ - closest).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    behind = Mathf.Lerp(trail[i].ArcDistanceBehindBow, trail[i + 1].ArcDistanceBehindBow, t);
                    speed = Mathf.Lerp(trail[i].Speed, trail[i + 1].Speed, t);
                    timestamp = Mathf.Lerp(trail[i].Timestamp, trail[i + 1].Timestamp, t);
                }
            }

            absLateral = Mathf.Sqrt(bestDistSq);
            return bestDistSq < float.MaxValue;
        }
    }
}
