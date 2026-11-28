using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Expanding circular gravity-wave ripple packet from a point impact/splash.
    /// The energy ring expands at deep-water group velocity cg = c/2 while individual crests
    /// travel outward at phase speed c, decaying radially as ~1/sqrt(r) and expiring after lifetime.
    /// </summary>
    public sealed class CircularRippleDisturbance : IWaveDisturbance
    {
        private const float OnsetDuration = 0.15f;
        private const float FadeFraction = 0.25f;

        public Vector2 OriginXZ { get; }
        public float StartTime { get; }
        public float Amplitude { get; }
        public float Wavelength { get; }
        public float PacketWidth { get; }
        public float Lifetime { get; }
        public float RadialDamping { get; }

        private readonly float waveNumber;
        private readonly float angularFrequency;
        private readonly float groupSpeed;
        private readonly float invTwoSigmaSq;
        private readonly float maxRadiusSq;

        public CircularRippleDisturbance(
            Vector2 originXZ,
            float startTime,
            float amplitude = 0.5f,
            float wavelength = 4.0f,
            float packetWidth = 3.5f,
            float lifetime = 10.0f,
            float radialDamping = 12.0f)
        {
            OriginXZ = originXZ;
            StartTime = startTime;
            Amplitude = Mathf.Max(0f, amplitude);
            Wavelength = Mathf.Max(0.5f, wavelength);
            PacketWidth = Mathf.Max(0.5f, packetWidth);
            Lifetime = Mathf.Max(0.25f, lifetime);
            RadialDamping = Mathf.Max(1f, radialDamping);

            waveNumber = 2f * Mathf.PI / Wavelength;
            angularFrequency = Mathf.Sqrt(WaveDispersion.Gravity * waveNumber);
            groupSpeed = 0.5f * (angularFrequency / waveNumber);
            invTwoSigmaSq = 0.5f / (PacketWidth * PacketWidth);

            float maxR = groupSpeed * Lifetime + 4f * PacketWidth;
            maxRadiusSq = maxR * maxR;
        }

        public float GroupSpeed => groupSpeed;

        public bool IsExpired(float simulationTime) => simulationTime >= StartTime + Lifetime;

        public float SampleDisplacement(Vector2 worldXZ, float simulationTime)
        {
            float tau = simulationTime - StartTime;
            if (tau <= 0f || tau >= Lifetime || Amplitude <= 0f)
            {
                return 0f;
            }

            Vector2 delta = worldXZ - OriginXZ;
            float rSq = delta.sqrMagnitude;
            if (rSq > maxRadiusSq)
            {
                return 0f;
            }

            float r = Mathf.Sqrt(rSq);
            EvaluateTimeEnvelope(tau, out float timeEnv, out _);
            if (timeEnv <= 0f)
            {
                return 0f;
            }

            float ringRadius = groupSpeed * tau;
            float dr = r - ringRadius;
            float packetEnv = Mathf.Exp(-dr * dr * invTwoSigmaSq);
            if (packetEnv < 1e-4f)
            {
                return 0f;
            }

            float radialAtten = RadialAttenuation(r);
            float phase = waveNumber * r - angularFrequency * tau;
            return Amplitude * timeEnv * radialAtten * packetEnv * Mathf.Cos(phase);
        }

        public WaveLayerSample SampleKinematics(Vector2 worldXZ, float simulationTime)
        {
            float tau = simulationTime - StartTime;
            if (tau <= 0f || tau >= Lifetime || Amplitude <= 0f)
            {
                return default;
            }

            Vector2 delta = worldXZ - OriginXZ;
            float rSq = delta.sqrMagnitude;
            if (rSq > maxRadiusSq)
            {
                return default;
            }

            EvaluateTimeEnvelope(tau, out float timeEnv, out float dTimeEnvDt);
            if (timeEnv <= 0f && dTimeEnvDt == 0f)
            {
                return default;
            }

            float r = Mathf.Sqrt(rSq);
            float ringRadius = groupSpeed * tau;
            float dr = r - ringRadius;
            float packetEnv = Mathf.Exp(-dr * dr * invTwoSigmaSq);
            if (packetEnv < 1e-4f)
            {
                return default;
            }

            float radialAtten = RadialAttenuation(r);
            float dRadialAttenDr = RadialAttenuationDerivative(r, radialAtten);

            float phase = waveNumber * r - angularFrequency * tau;
            float cosP = Mathf.Cos(phase);
            float sinP = Mathf.Sin(phase);

            float spatialEnv = radialAtten * packetEnv;
            float totalEnv = Amplitude * timeEnv * spatialEnv;
            float y = totalEnv * cosP;

            // Spatial derivative d(eta)/dr via product rule on radialAtten(r) * packetEnv(r, tau) * cos(phase).
            float dPacketDr = packetEnv * (-2f * dr * invTwoSigmaSq);
            float dSpatialDr = dRadialAttenDr * packetEnv + radialAtten * dPacketDr;
            float dEtaDr = Amplitude * timeEnv * (dSpatialDr * cosP - spatialEnv * waveNumber * sinP);

            // Temporal derivative d(eta)/dt via product rule on timeEnv(tau) * packetEnv(r, tau) * cos(phase).
            float dPacketDt = packetEnv * (2f * dr * groupSpeed * invTwoSigmaSq);
            float dTimePacketDt = dTimeEnvDt * packetEnv + timeEnv * dPacketDt;
            float vy = Amplitude * radialAtten * (dTimePacketDt * cosP + timeEnv * packetEnv * angularFrequency * sinP);

            Vector2 rHat = r > 1e-4f ? delta / r : Vector2.zero;
            // Linear Airy radial orbital velocity for eta = A_eff * cos(k*r - w*tau): v_r = +A_eff * w * cos(phase).
            float radialOrbitalSpeed = totalEnv * angularFrequency * cosP;

            return new WaveLayerSample
            {
                VerticalDisplacement = y,
                HorizontalDisplacement = Vector2.zero,
                VerticalSlope = rHat * dEtaDr,
                HorizontalDerivativeX = Vector2.zero,
                HorizontalDerivativeZ = Vector2.zero,
                Velocity = new Vector3(rHat.x * radialOrbitalSpeed, vy, rHat.y * radialOrbitalSpeed)
            };
        }

        private float RadialAttenuation(float r)
        {
            float invR0 = 1f / RadialDamping;
            return Mathf.Exp(-0.25f * r * invR0) / Mathf.Sqrt(1f + r * invR0);
        }

        private float RadialAttenuationDerivative(float r, float atten)
        {
            float invR0 = 1f / RadialDamping;
            // d/dr [exp(-0.25*r/r0) * (1 + r/r0)^(-0.5)] = atten * (-0.25/r0 - 0.5 / (r0 + r)).
            return atten * (-0.25f * invR0 - 0.5f / (RadialDamping + r));
        }

        private void EvaluateTimeEnvelope(float tau, out float env, out float dEnvDt)
        {
            float onset = Mathf.Min(OnsetDuration, 0.25f * Lifetime);
            float fadeDuration = Mathf.Max(0.1f, FadeFraction * Lifetime);
            float fadeStart = Lifetime - fadeDuration;

            if (tau < onset)
            {
                float u = tau / onset;
                env = 0.5f * (1f - Mathf.Cos(Mathf.PI * u));
                dEnvDt = 0.5f * (Mathf.PI / onset) * Mathf.Sin(Mathf.PI * u);
                return;
            }

            if (tau > fadeStart)
            {
                float u = Mathf.Clamp01((tau - fadeStart) / fadeDuration);
                env = 0.5f * (1f + Mathf.Cos(Mathf.PI * u));
                dEnvDt = -0.5f * (Mathf.PI / fadeDuration) * Mathf.Sin(Mathf.PI * u);
                return;
            }

            env = 1f;
            dEnvDt = 0f;
        }
    }
}
