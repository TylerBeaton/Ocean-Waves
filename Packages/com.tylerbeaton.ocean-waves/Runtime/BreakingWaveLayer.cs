using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Asymmetric plunging / breaking wave layer whose mesh can arch over itself in XZ
    /// while physics queries return the upper-envelope height, upward normal, and forward breaking-lip velocity.
    /// Supports Manual, Bathymetry (McCowan H/h), SteepnessGroup (Miche/Stokes deep-water storm groups),
    /// or BathymetryOrSteepness triggers.
    /// </summary>
    [CreateAssetMenu(menuName = "Ocean Waves/Wave Layers/Breaking (Plunging)", fileName = "Breaking Wave Layer")]
    public sealed class BreakingWaveLayer : WaveLayer
    {
        public enum BreakingTriggerMode
        {
            Manual,
            Bathymetry,
            SteepnessGroup,
            BathymetryOrSteepness
        }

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

        [Header("Plunging Arch & Breaking Trigger")]
        [SerializeField, Tooltip("Manual = slider; Bathymetry = shallow-water McCowan H/h; SteepnessGroup = deep-water storm packet ak; BathymetryOrSteepness = whichever is stronger.")]
        private BreakingTriggerMode triggerMode = BreakingTriggerMode.Manual;

        [SerializeField, Range(0f, 1f), Tooltip("Manual breaking / curl progress (0 = rolling wave, 1 = full plunging arch). Used in Manual mode.")]
        private float breakingProgress = 0.85f;

        [SerializeField, Range(0.2f, 1.0f), Tooltip("Wave height to water depth ratio (H/h) where full plunging occurs (McCowan criterion ~ 0.78).")]
        private float breakingDepthRatio = 0.78f;

        [SerializeField, Range(0f, 3f), Tooltip("Forward horizontal throw of the arching crest lip (in multiples of amplitude).")]
        private float curlThrow = 2.2f;

        [SerializeField, Range(0f, 1.5f), Tooltip("Downward curl at the leading edge of the plunging lip (in multiples of amplitude).")]
        private float lipDrop = 0.45f;

        [Header("Storm Group / Steepness Breaking")]
        [SerializeField, Range(0.15f, 0.75f), Tooltip("Dimensionless steepness (a*k) where full deep-water breaking occurs (Stokes limit ~ 0.443).")]
        private float breakingSteepnessThreshold = 0.38f;

        [SerializeField, Range(2f, 10f), Tooltip("Number of wave lengths per storm wave-group packet (travels at group velocity c/2).")]
        private float groupWavesPerPacket = 4f;

        [SerializeField, Range(0f, 0.85f), Tooltip("Amplitude modulation depth across the storm group (0 = uniform, 0.45 = +/-45% group peaking).")]
        private float groupModulation = 0.45f;

        [SerializeField, Range(0.5f, 4f), Tooltip("Sharpness exponent of the storm group envelope.")]
        private float groupSharpness = 1.5f;

        [SerializeField] private float groupPhaseOffsetRadians;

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

        /// <summary>Evaluates breaking progress (0..1) from water depth alone (used by Manual/Bathymetry checks).</summary>
        public float EvaluateBreakingProgress(float waterDepth) =>
            EvaluateBreakingProgress(Vector2.zero, 0f, waterDepth);

        /// <summary>Evaluates breaking progress (0..1) at worldXZ, simulationTime, and local waterDepth.</summary>
        public float EvaluateBreakingProgress(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            EvaluateLocalState(worldXZ, simulationTime, waterDepth, out _, out float progress);
            return progress;
        }

        /// <summary>Evaluates the normalized storm-group envelope (0..1) traveling at deep-water group velocity c/2.</summary>
        public float EvaluateGroupEnvelope(Vector2 worldXZ, float simulationTime)
        {
            float wavesPerPacket = Mathf.Max(1f, groupWavesPerPacket);
            float kGroup = WaveNumber / wavesPerPacket;
            // Deep-water group velocity cg = c / 2 => omega_g = k_g * (omega / (2 * k)) = omega / (2 * wavesPerPacket).
            float omegaGroup = AngularFrequency / (2f * wavesPerPacket);
            float groupPhase = kGroup * Vector2.Dot(worldXZ, Direction) - omegaGroup * simulationTime + groupPhaseOffsetRadians;
            float unit = 0.5f * (1f + Mathf.Cos(groupPhase));
            return Mathf.Pow(Mathf.Clamp01(unit), Mathf.Max(0.1f, groupSharpness));
        }

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime) =>
            SampleDisplacement(worldXZ, simulationTime, 1000f);

        public override float SampleDisplacement(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            EvaluateLocalState(worldXZ, simulationTime, waterDepth, out float localAmp, out float b);
            if (localAmp <= 0f)
            {
                return 0f;
            }

            EvaluateUpperEnvelope(worldXZ, simulationTime, waterDepth, localAmp, b, out float height, out _, out _);
            return height;
        }

        public override Vector3 SampleMeshOffset(Vector2 referenceXZ, float simulationTime, float waterDepth)
        {
            EvaluateLocalState(referenceXZ, simulationTime, waterDepth, out float localAmp, out float b);
            if (localAmp <= 0f)
            {
                return Vector3.zero;
            }

            Vector2 dir = Direction;
            float k = WaveNumber;
            float omega = AngularFrequency;
            float rawPhase = k * Vector2.Dot(referenceXZ, dir) - omega * simulationTime + phaseOffsetRadians;
            float theta = WrapPhase(rawPhase);

            EvaluateProfile(theta, localAmp, b, out float ds, out float dy);
            return new Vector3(dir.x * ds, dy, dir.y * ds);
        }

        public override WaveLayerSample SampleKinematics(Vector2 referenceXZ, float simulationTime) =>
            SampleKinematics(referenceXZ, simulationTime, 1000f);

        public override WaveLayerSample SampleKinematics(Vector2 worldXZ, float simulationTime, float waterDepth)
        {
            EvaluateLocalState(worldXZ, simulationTime, waterDepth, out float localAmp, out float b);
            if (localAmp <= 0f)
            {
                return default;
            }

            Vector2 dir = Direction;
            EvaluateUpperEnvelope(worldXZ, simulationTime, waterDepth, localAmp, b, out float height, out float slopeAlongDir, out Vector3 velocity);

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

        private void EvaluateLocalState(Vector2 coordXZ, float simulationTime, float waterDepth, out float localAmp, out float breaking)
        {
            float baseAmp = SafeAmplitude;
            if (baseAmp <= 0f)
            {
                localAmp = 0f;
                breaking = 0f;
                return;
            }

            bool usesGroup = triggerMode == BreakingTriggerMode.SteepnessGroup
                || triggerMode == BreakingTriggerMode.BathymetryOrSteepness;
            if (usesGroup)
            {
                float env = EvaluateGroupEnvelope(coordXZ, simulationTime);
                float mod = Mathf.Clamp(groupModulation, 0f, 0.85f);
                localAmp = baseAmp * Mathf.Lerp(1f - mod, 1f + mod, env);
            }
            else
            {
                localAmp = baseAmp;
            }

            switch (triggerMode)
            {
                case BreakingTriggerMode.Manual:
                    breaking = Mathf.Clamp01(breakingProgress);
                    break;

                case BreakingTriggerMode.Bathymetry:
                    breaking = EvaluateBathymetryBreaking(localAmp, waterDepth);
                    break;

                case BreakingTriggerMode.SteepnessGroup:
                    breaking = EvaluateSteepnessBreaking(localAmp);
                    break;

                case BreakingTriggerMode.BathymetryOrSteepness:
                    breaking = Mathf.Max(
                        EvaluateBathymetryBreaking(localAmp, waterDepth),
                        EvaluateSteepnessBreaking(localAmp));
                    break;

                default:
                    breaking = 0f;
                    break;
            }
        }

        private float EvaluateBathymetryBreaking(float localAmp, float waterDepth)
        {
            float h = Mathf.Max(0.25f, waterDepth);
            float heightToDepth = 2f * localAmp / h;
            float breakRatio = Mathf.Max(0.3f, breakingDepthRatio);
            float shoalStart = 0.55f * breakRatio;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(shoalStart, breakRatio, heightToDepth));
        }

        private float EvaluateSteepnessBreaking(float localAmp)
        {
            float localSteepness = WaveNumber * localAmp;
            float threshold = Mathf.Max(0.15f, breakingSteepnessThreshold);
            float onset = 0.6f * threshold;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(onset, threshold, localSteepness));
        }

        private void EvaluateUpperEnvelope(
            Vector2 worldXZ,
            float simulationTime,
            float waterDepth,
            float localAmp,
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
            float prevErr = MappedDistanceError(prevTheta, basePhase, k, localAmp, b);

            for (int i = 1; i <= EnvelopeScanSteps; i++)
            {
                float curTheta = scanStart + i * step;
                float curErr = MappedDistanceError(curTheta, basePhase, k, localAmp, b);

                if (prevErr == 0f || (prevErr < 0f && curErr >= 0f) || (prevErr > 0f && curErr <= 0f))
                {
                    float rootTheta = BisectRoot(prevTheta, curTheta, prevErr, basePhase, k, localAmp, b);
                    float wrapped = WrapPhase(rootTheta);
                    EvaluateProfile(wrapped, localAmp, b, out _, out float y);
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
                EvaluateProfile(bestTheta, localAmp, b, out _, out bestHeight);
            }

            // Compute smooth upper-envelope slope along dir via small step around worldS, clamped for buoyancy stability.
            const float eps = 0.02f;
            float yPlus = SampleUpperHeightOnly(worldS + eps, simulationTime, k, omega, localAmp, b);
            float yMinus = SampleUpperHeightOnly(worldS - eps, simulationTime, k, omega, localAmp, b);
            slopeAlongDir = Mathf.Clamp((yPlus - yMinus) / (2f * eps), -4f, 4f);

            // Base orbital velocity + forward breaking-lip jet concentrated in the plunging crest bell.
            float sinT = Mathf.Sin(bestTheta);
            float cosT = Mathf.Cos(bestTheta);
            float lipBell = Gaussian(bestTheta, LipCenterPhase, LipWidthPhase);

            float vy = localAmp * omega * sinT;
            float baseHorizontalSpeed = Mathf.Clamp01(steepness) * localAmp * omega * cosT;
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
