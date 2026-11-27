using System;
using UnityEngine;

namespace OceanWaves
{
    /// <summary>
    /// Exact linear gravity-wave dispersion relations across deep, intermediate, and shallow water:
    /// omega^2 = g * k * tanh(k * h).
    /// </summary>
    public static class WaveDispersion
    {
        public const float Gravity = 9.81f;
        private const double DeepWaterKhThreshold = 10.0;
        private const double MinimumKhForOrbitalScale = 0.05;

        /// <summary>Computes angular frequency omega (rad/s) for wave number k (rad/m) and depth h (m).</summary>
        public static float AngularFrequency(float waveNumber, float waterDepth)
        {
            if (waveNumber <= 0f || waterDepth <= 0f)
            {
                return 0f;
            }

            double k = waveNumber;
            double kh = k * waterDepth;
            if (kh >= DeepWaterKhThreshold)
            {
                return (float)Math.Sqrt(Gravity * k);
            }

            return (float)Math.Sqrt(Gravity * k * Math.Tanh(kh));
        }

        /// <summary>
        /// Solves omega^2 = g * k * tanh(k * h) for wave number k (rad/m) using Fenton-McKee initialization
        /// followed by Newton-Raphson refinement.
        /// </summary>
        public static float SolveWaveNumber(float angularFrequency, float waterDepth)
        {
            if (angularFrequency <= 0f || waterDepth <= 0f)
            {
                return 0f;
            }

            double omega = angularFrequency;
            double h = waterDepth;
            double omegaSq = omega * omega;
            double kDeep = omegaSq / Gravity;

            if (kDeep * h >= DeepWaterKhThreshold)
            {
                return (float)kDeep;
            }

            // Fenton & McKee (1990) explicit approximation (within ~1.5% across all depths).
            double omegaH = omega * Math.Sqrt(h / Gravity);
            double tanhInit = Math.Tanh(Math.Pow(omegaH, 1.5));
            double k = kDeep / Math.Pow(Math.Max(tanhInit, 1e-6), 2.0 / 3.0);

            for (int i = 0; i < 6; i++)
            {
                double kh = k * h;
                double t = Math.Tanh(kh);
                double sechSq = 1.0 - t * t;
                double f = Gravity * k * t - omegaSq;
                double df = Gravity * (t + kh * sechSq);
                if (df <= 1e-12)
                {
                    break;
                }

                double next = k - f / df;
                if (Math.Abs(next - k) <= 1e-7 * Math.Max(1.0, k))
                {
                    k = next;
                    break;
                }
                k = next;
            }

            return (float)Math.Max(k, 1e-6);
        }

        /// <summary>Phase speed c = omega / k (m/s).</summary>
        public static float PhaseSpeed(float waveNumber, float waterDepth)
        {
            if (waveNumber <= 0f || waterDepth <= 0f)
            {
                return 0f;
            }
            return AngularFrequency(waveNumber, waterDepth) / waveNumber;
        }

        /// <summary>Group velocity cg = n * c (m/s), transitioning from c/2 in deep water to c in shallow water.</summary>
        public static float GroupVelocity(float waveNumber, float waterDepth)
        {
            if (waveNumber <= 0f || waterDepth <= 0f)
            {
                return 0f;
            }

            double c = PhaseSpeed(waveNumber, waterDepth);
            double kh = waveNumber * waterDepth;
            if (kh >= DeepWaterKhThreshold)
            {
                return (float)(0.5 * c);
            }

            double twoKh = 2.0 * kh;
            double n = 0.5 * (1.0 + twoKh / Math.Sinh(twoKh));
            return (float)(n * c);
        }

        /// <summary>
        /// Ratio of surface horizontal orbital velocity amplitude to vertical orbital velocity amplitude: coth(k * h).
        /// Approaches 1 in deep water (circular orbits) and grows in shallow water (flattened horizontal ellipses).
        /// </summary>
        public static float HorizontalOrbitalScale(float waveNumber, float waterDepth)
        {
            if (waveNumber <= 0f || waterDepth <= 0f)
            {
                return 1f;
            }

            double kh = waveNumber * waterDepth;
            if (kh >= DeepWaterKhThreshold)
            {
                return 1f;
            }

            double safeKh = Math.Max(kh, MinimumKhForOrbitalScale);
            return (float)(1.0 / Math.Tanh(safeKh));
        }

        /// <summary>
        /// Bouws et al. (1985) / Kitaigorodskii TMA finite-depth spectral attenuation factor Phi(omega_h).
        /// Returns 1.0 in deep water (omega_h >= 2) and decays as 0.5 * omega_h^2 in shallow water (omega_h <= 1).
        /// </summary>
        public static double TmaDepthFactor(double angularFrequency, double waterDepth)
        {
            if (angularFrequency <= 0.0 || waterDepth <= 0.0)
            {
                return 0.0;
            }

            double omegaH = angularFrequency * Math.Sqrt(waterDepth / Gravity);
            if (omegaH >= 2.0)
            {
                return 1.0;
            }

            if (omegaH <= 1.0)
            {
                return 0.5 * omegaH * omegaH;
            }

            double diff = 2.0 - omegaH;
            return 1.0 - 0.5 * diff * diff;
        }
    }
}
