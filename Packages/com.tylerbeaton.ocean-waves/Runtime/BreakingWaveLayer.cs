using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Asymmetric plunging / breaking wave layer whose mesh can arch over itself in XZ
    /// while physics queries return the upper-envelope height, upward normal, and forward breaking-lip velocity.
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Breaking (Plunging)", fileName = "Breaking Wave Layer")]
    public sealed class BreakingWaveLayer : WaveLayer
    {
        public const float MinimumWavelength = 4f;
        private const float TwoPi = 2f * Mathf.PI;
        private const float LipCenterPhase = 0.28f;
        private const float LipWidthPhase = 0.55f;
        private const float TipCenterPhase = 0.62f;
        private const float TipWidthPhase = 0.28f;
        private const int EnvelopeScanSteps = 24;
        private const int BisectionIterations = 6;

        [Header("Wave Geometry")]
        [SerializeField, Min(0f)] private float amplitude = 1.6f;
        [SerializeField, Min(MinimumWavelength)] private float wavelength = 20f;
        [SerializeField, Tooltip("Travel direction in degrees clockwise from world +Z toward +X.")]
        private float travelHeading;
        [SerializeField] private float phaseOffsetRadians;
        [SerializeField, Range(0f, 1f), Tooltip("Base trochoidal pinch before the plunging lip curls over.")]
        private float steepness = 0.7f;

        [Header("Plunging Arch & Breaking")]
        [SerializeField, Tooltip("When enabled, breaking progress is driven automatically by local water depth using McCowan's H/h ratio.")]
        private bool useBathymetryBreaking;
        [SerializeField, Range(0f, 1f), Tooltip("Manual breaking / curl progress (0 = rolling wave, 1 = full plunging arch). Used when Use Bathymetry Breaking is off.")]
        private float breakingProgress = 0.85f;
        [SerializeField, Range(0.2f, 1.0f), Tooltip("Wave height to water depth ratio (H/h) where full plunging occurs (McCowan criterion ~ 0.78).")]
        private float breakingDepthRatio = 0.78f;
        [SerializeField, Range(0f, 3f), Tooltip("Forward horizontal throw of the arching crest lip (in multiples of amplitude).")]
        private float curlThrow = 2.2f;
        [SerializeField, Range(0f, 1.5f), Tooltip("Downward curl at the leading edge of the plunging lip (in multiples of amplitude).")]
        private float lipDrop = 0.45f;

        [Header("Breaking Lip Physics")]
        [SerializeField, Range(0f, 2f), Tooltip("Forward breaking-jet speed at the plunging lip, as a multiple of wave phase speed.")]
        private float lipVelocityMultiplier = 1.2f;

        public override bool AllowsOverhang => true;

        private float SafeAmplitude => Mathf.Max(0f, amplitude);
        private float WaveNumber => TwoPi / Mathf.Max(MinimumWavelength, wavelength);
        // Angular frequency omega is conserved during shoaling (constant wave period across spatially varying depth).
        private float AngularFrequency => Mathf.Sqrt(WaveDispersion.Gravity * WaveNumber);

        private Vector2 Direction
        {
            get
            {
                float rad = travelHeading * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            }
        }

        public float EvaluateBreakingProgress(float waterDepth)
        {
            if (!useBathymetryBreaking)
            {
                return Mathf.Clamp01(breakingProgress);
            }

            float amp = SafeAmplitude;
            if (amp <= 0f)
            {
                return 0f;
            }

            float h = Mathf.Max(0.25f, waterDepth);
            float heightToDepth = 2f * amp / h;
            float breakRatio = Mathf.Max(0.3f, breakingDepthRatio);
            float shoalStart = 0.55f * breakRatio;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(shoalStart, breakRatio, heightToDepth));
        }

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime) =>
            SampleDisplacement(worldXZ, simulationTime, 1000f);

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            float amp = SafeAmplitude;
            if (amp <= 0f)
            {
                return 0f;
            }

            float b = EvaluateBreakingProgress(waterDepth);
            EvaluateUpperEnvelope(worldXZ, simulationTime, waterDepth, b, out float height, out _, out _);
            return height;
        }

        public override Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            float amp = SafeAmplitude;
            if (amp <= 0f)
            {
                return Vector3.zero;
            }

            Vector2 dir = Direction;
            float k = WaveNumber;
            float omega = AngularFrequency;
            float b = EvaluateBreakingProgress(waterDepth);
            float rawPhase = k * Vector2.Dot(referenceXZ, dir) - omega * simulationTime + phaseOffsetRadians;
            float theta = WrapPhase(rawPhase);

            EvaluateProfile(theta, amp, b, out float ds, out float dy);
            return new Vector3(dir.x * ds, dy, dir.y * ds);
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime) =>
            SampleKinematics(referenceXZ, simulationTime, 1000f);

        public override WaveLayerSample SampleKinematics(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            float amp = SafeAmplitude;
            if (amp <= 0f)
            {
                return default;
            }

            Vector2 dir = Direction;
            float b = EvaluateBreakingProgress(waterDepth);
            EvaluateUpperEnvelope(worldXZ, simulationTime, waterDepth, b, out float height, out float slopeAlongDir, out Vector3 velocity);

            return new WaveLayerSample
            {
                VerticalDisplacement = height,
                HorizontalDisplacement = Vector2.zero,
                VerticalSlope = dir * slopeAlongDir,
                HorizontalDerivativeX = Vector2.zero,
                HorizontalDerivativeZ = Vector2.zero,
                Velocity = velocity
            };
        }

        private void EvaluateUpperEnvelope(
            Vector2 worldXZ,
            float simulationTime,
            float waterDepth,
            float b,
            out float bestHeight,
            out float slopeAlongDir,
            out Vector3 velocity)
        {
            Vector2 dir = Direction;
            float k = WaveNumber;
            float safeDepth = Mathf.Max(0.25f, waterDepth);
            float omega = AngularFrequency;
            float localK = WaveDispersion.SolveWaveNumber(omega, safeDepth);
            float phaseSpeed = localK > 0f ? omega / localK : omega / k;
            float amp = SafeAmplitude;

            float worldS = Vector2.Dot(worldXZ, dir);
            float basePhase = k * worldS - omega * simulationTime + phaseOffsetRadians;

            // Scan one full wave period around basePhase to locate every preimage theta where
            // s_mapped(theta) = (theta + omega*t - phi)/k + ds(theta) == worldS.
            // This captures all 1 or 3 branches of an overhanging wave and selects the highest Y (upper envelope).
            float scanStart = basePhase - Mathf.PI;
            float step = TwoPi / EnvelopeScanSteps;

            bestHeight = float.NegativeInfinity;
            float bestTheta = WrapPhase(basePhase);

            float prevTheta = scanStart;
            float prevErr = MappedDistanceError(prevTheta, basePhase, k, amp, b);

            for (int i = 1; i <= EnvelopeScanSteps; i++)
            {
                float curTheta = scanStart + i * step;
                float curErr = MappedDistanceError(curTheta, basePhase, k, amp, b);

                if (prevErr == 0f || (prevErr < 0f && curErr >= 0f) || (prevErr > 0f && curErr <= 0f))
                {
                    float rootTheta = BisectRoot(prevTheta, curTheta, prevErr, basePhase, k, amp, b);
                    float wrapped = WrapPhase(rootTheta);
                    EvaluateProfile(wrapped, amp, b, out _, out float y);
                    if (y > bestHeight)
                    {
                        bestHeight = y;
                        bestTheta = wrapped;
                    }
                }

                prevTheta = curTheta;
                prevErr = curErr;
            }

            if (float.IsNegativeInfinity(bestHeight))
            {
                EvaluateProfile(bestTheta, amp, b, out _, out bestHeight);
            }

            // Compute smooth upper-envelope slope along dir via small step around worldS, clamped for buoyancy stability.
            const float eps = 0.02f;
            float yPlus = SampleUpperHeightOnly(worldS + eps, simulationTime, k, omega, amp, b);
            float yMinus = SampleUpperHeightOnly(worldS - eps, simulationTime, k, omega, amp, b);
            slopeAlongDir = Mathf.Clamp((yPlus - yMinus) / (2f * eps), -4f, 4f);

            // Base orbital velocity + forward breaking-lip jet concentrated in the plunging crest bell.
            float sinT = Mathf.Sin(bestTheta);
            float cosT = Mathf.Cos(bestTheta);
            float lipBell = Gaussian(bestTheta, LipCenterPhase, LipWidthPhase);

            float vy = amp * omega * sinT;
            float baseHorizontalSpeed = Mathf.Clamp01(steepness) * amp * omega * cosT;
            float jetSpeed = b * Mathf.Max(0f, lipVelocityMultiplier) * phaseSpeed * lipBell;
            float totalHorizontalSpeed = baseHorizontalSpeed + jetSpeed;

            velocity = new Vector3(dir.x * totalHorizontalSpeed, vy, dir.y * totalHorizontalSpeed);
        }

        private float SampleUpperHeightOnly(float worldS, float simulationTime, float k, float omega, float amp, float b)
        {
            float basePhase = k * worldS - omega * simulationTime + phaseOffsetRadians;
            float scanStart = basePhase - Mathf.PI;
            float step = TwoPi / EnvelopeScanSteps;
            float bestY = float.NegativeInfinity;

            float prevTheta = scanStart;
            float prevErr = MappedDistanceError(prevTheta, basePhase, k, amp, b);
            for (int i = 1; i <= EnvelopeScanSteps; i++)
            {
                float curTheta = scanStart + i * step;
                float curErr = MappedDistanceError(curTheta, basePhase, k, amp, b);
                if (prevErr == 0f || (prevErr < 0f && curErr >= 0f) || (prevErr > 0f && curErr <= 0f))
                {
                    float rootTheta = BisectRoot(prevTheta, curTheta, prevErr, basePhase, k, amp, b);
                    EvaluateProfile(WrapPhase(rootTheta), amp, b, out _, out float y);
                    if (y > bestY)
                    {
                        bestY = y;
                    }
                }
                prevTheta = curTheta;
                prevErr = curErr;
            }

            if (float.IsNegativeInfinity(bestY))
            {
                EvaluateProfile(WrapPhase(basePhase), amp, b, out _, out bestY);
            }
            return bestY;
        }

        private float BisectRoot(float a, float bTheta, float errA, float basePhase, float k, float amp, float breaking)
        {
            float lo = a;
            float hi = bTheta;
            float fLo = errA;
            for (int i = 0; i < BisectionIterations; i++)
            {
                float mid = 0.5f * (lo + hi);
                float fMid = MappedDistanceError(mid, basePhase, k, amp, breaking);
                if ((fLo <= 0f && fMid <= 0f) || (fLo >= 0f && fMid >= 0f))
                {
                    lo = mid;
                    fLo = fMid;
                }
                else
                {
                    hi = mid;
                }
            }
            return 0.5f * (lo + hi);
        }

        private float MappedDistanceError(float thetaUnwrapped, float basePhase, float k, float amp, float breaking)
        {
            EvaluateProfile(WrapPhase(thetaUnwrapped), amp, breaking, out float ds, out _);
            // Mapped world position minus target world position: (thetaUnwrapped - basePhase)/k + ds.
            return (thetaUnwrapped - basePhase) / k + ds;
        }

        private void EvaluateProfile(float theta, float amp, float b, out float ds, out float dy)
        {
            float hAmp = Mathf.Clamp01(steepness) * amp;
            float lipBell = Gaussian(theta, LipCenterPhase, LipWidthPhase);
            float tipBell = Gaussian(theta, TipCenterPhase, TipWidthPhase);

            // Asymmetric trochoidal base + forward-throwing plunging lip.
            ds = -hAmp * Mathf.Sin(theta) + b * Mathf.Max(0f, curlThrow) * amp * lipBell;
            dy = amp * Mathf.Cos(theta)
                + 0.18f * amp * b * Mathf.Cos(2f * theta - 0.35f)
                + 0.25f * amp * b * lipBell
                - b * Mathf.Max(0f, lipDrop) * amp * tipBell;
        }

        private static float Gaussian(float theta, float center, float width)
        {
            float d = WrapPhase(theta - center) / width;
            return Mathf.Exp(-0.5f * d * d);
        }

        private static float WrapPhase(float phase)
        {
            float wrapped = (phase + Mathf.PI) % TwoPi;
            if (wrapped < 0f)
            {
                wrapped += TwoPi;
            }
            return wrapped - Mathf.PI;
        }
    }
}
