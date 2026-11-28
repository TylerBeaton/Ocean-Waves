using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class BreakingWaveTests
    {
        [Test]
        public void BreakingWaveLayer_MeshOverhangsItselfInXZWhileCrestStaysHigherInY()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                // Default BreakingWaveLayer: A=1.6m, wavelength=20m, heading=0 (+Z), breakingProgress=0.85, curlThrow=2.2.
                Assert.That(breaker.AllowsOverhang, Is.True);

                bool foundOverhang = false;
                float overhangLipZ = 0f;
                float overhangLipY = 0f;
                float overhangFaceZ = 0f;
                float overhangFaceY = 0f;

                // Sample a dense 1D slice along +Z (reference z from -5 to +10) and verify that
                // an earlier reference vertex (the crest lip) lands FURTHER forward in Z than a later
                // reference vertex (the hollow front face) while having strictly higher Y!
                const int samples = 120;
                var mappedZ = new float[samples];
                var mappedY = new float[samples];
                for (int i = 0; i < samples; i++)
                {
                    float refZ = -5f + 15f * i / (samples - 1);
                    Vector3 offset = breaker.SampleMeshOffset(new Vector2(0f, refZ), 0f, 10f);
                    mappedZ[i] = refZ + offset.z;
                    mappedY[i] = offset.y;
                }

                for (int i = 0; i < samples; i++)
                {
                    for (int j = i + 1; j < samples; j++)
                    {
                        if (mappedZ[i] > mappedZ[j] + 0.25f && mappedY[i] > mappedY[j] + 0.25f)
                        {
                            foundOverhang = true;
                            overhangLipZ = mappedZ[i];
                            overhangLipY = mappedY[i];
                            overhangFaceZ = mappedZ[j];
                            overhangFaceY = mappedY[j];
                            break;
                        }
                    }
                    if (foundOverhang)
                    {
                        break;
                    }
                }

                Assert.That(foundOverhang, Is.True, "Expected breaking wave mesh to arch forward over itself in XZ.");
                Assert.That(overhangLipY, Is.GreaterThan(overhangFaceY));
                Assert.That(overhangLipZ, Is.GreaterThan(overhangFaceZ));
            }
            finally
            {
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_UpperEnvelopeHeightMatchesHighestMeshBranchAtOverhang()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            var go = new GameObject("BreakingSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = breaker;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Find the lip peak's mapped world Z and verify SampleHeight returns that upper height (not the hollow face underneath).
                float lipRefZ = 0.28f / (2f * Mathf.PI / 20f);
                Vector3 lipOffset = breaker.SampleMeshOffset(new Vector2(0f, lipRefZ), 0f, 1000f);
                float lipWorldZ = lipRefZ + lipOffset.z;
                float lipWorldY = lipOffset.y;

                WaveSample sampleAtLip = surface.Sample(new Vector3(0f, 0f, lipWorldZ), 0f);
                Assert.That(sampleAtLip.Height, Is.GreaterThanOrEqualTo(lipWorldY - 0.05f),
                    $"Expected upper-envelope height >= lip Y ({lipWorldY}), got {sampleAtLip.Height}");
                Assert.That(sampleAtLip.Normal.magnitude, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(sampleAtLip.Normal.y, Is.GreaterThan(0f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_BreakingLipProducesStrongForwardVelocity()
        {
            var breaking = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            var rolling = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                using (var so = new SerializedObject(rolling))
                {
                    so.FindProperty("breakingProgress").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float lipRefZ = 0.28f / (2f * Mathf.PI / 20f);
                Vector3 lipOffset = breaking.SampleMeshOffset(new Vector2(0f, lipRefZ), 0f, 1000f);
                var probeXZ = new Vector2(0f, lipRefZ + lipOffset.z);

                WaveLayerSample sBreak = breaking.SampleKinematics(probeXZ, 0f, 1000f);
                WaveLayerSample sRoll = rolling.SampleKinematics(new Vector2(0f, 0f), 0f, 1000f);

                // Travel heading is 0 (+Z), so breaking lip jet must produce strong positive +Z velocity.
                Assert.That(sBreak.Velocity.z, Is.GreaterThan(sRoll.Velocity.z + 2.0f),
                    $"Expected strong forward breaking-lip jet (+Z): break={sBreak.Velocity.z}, roll={sRoll.Velocity.z}");
            }
            finally
            {
                Object.DestroyImmediate(breaking);
                Object.DestroyImmediate(rolling);
            }
        }

        [Test]
        public void BreakingWaveLayer_BathymetryMode_ShoalsAndBreaksInShallowWaterOnly()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            var go = new GameObject("CoastalBreakingSurface");
            try
            {
                using (var so = new SerializedObject(breaker))
                {
                    so.FindProperty("triggerMode").enumValueIndex = (int)BreakingWaveLayer.BreakingTriggerMode.Bathymetry;
                    so.FindProperty("amplitude").floatValue = 1.2f; // H = 2.4m => full break at h <= 2.4 / 0.78 ~ 3.08m
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float offshoreProgress = breaker.EvaluateBreakingProgress(waterDepth: 25f);
                float surfZoneProgress = breaker.EvaluateBreakingProgress(waterDepth: 2.5f);

                Assert.That(offshoreProgress, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(surfZoneProgress, Is.EqualTo(1f).Within(1e-5f));

                // Wire sloped beach bathymetry onto OceanSurface and verify it drives depth automatically.
                var beach = go.AddComponent<SlopedBeachBathymetry>();
                using (var so = new SerializedObject(beach))
                {
                    so.FindProperty("offshoreHeading").floatValue = 180f; // -Z is deep offshore, +Z is shallow shore
                    so.FindProperty("shorelineOffset").floatValue = -36f;
                    so.FindProperty("beachSlope").floatValue = 0.25f;
                    so.FindProperty("minimumDepth").floatValue = 1.0f;
                    so.FindProperty("maximumDepth").floatValue = 30f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var surface = go.AddComponent<OceanSurface>();
                surface.SetBathymetryProvider(beach);
                Assert.That(surface.SampleWaterDepth(new Vector3(0f, 0f, -30f)), Is.GreaterThan(15f));
                Assert.That(surface.SampleWaterDepth(new Vector3(0f, 0f, 34f)), Is.LessThan(2f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_SpatiallyVaryingDepth_PreservesWavelengthOverTime()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                using (var so = new SerializedObject(breaker))
                {
                    so.FindProperty("amplitude").floatValue = 1.0f;
                    so.FindProperty("wavelength").floatValue = 22f;
                    so.FindProperty("triggerMode").enumValueIndex = (int)BreakingWaveLayer.BreakingTriggerMode.Bathymetry;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Period T = 2*pi / sqrt(g * k) is conserved across all depths; advancing time by an exact
                // integer multiple of periods (e.g., 100 periods ~ 375s) must reproduce the exact same surface.
                float k = 2f * Mathf.PI / 22f;
                float omega = Mathf.Sqrt(WaveDispersion.Gravity * k);
                float period = 2f * Mathf.PI / omega;
                float tLater = 100f * period;

                float[] depths = { 1.5f, 3.0f, 6.0f, 15.0f };
                foreach (float depth in depths)
                {
                    var xz = new Vector2(0f, 12.5f);
                    Vector3 offset0 = breaker.SampleMeshOffset(xz, 0f, depth);
                    Vector3 offsetLater = breaker.SampleMeshOffset(xz, tLater, depth);
                    Assert.That(Vector3.Distance(offset0, offsetLater), Is.LessThan(1e-3f),
                        $"Wavelength/phase drifted over time at depth={depth}m: t0={offset0}, tLater={offsetLater}");
                }
            }
            finally
            {
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_SteepnessGroup_BreaksAtGroupPeakAndStaysCalmInGroupTrough()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                using (var so = new SerializedObject(breaker))
                {
                    so.FindProperty("amplitude").floatValue = 1.1f;
                    so.FindProperty("wavelength").floatValue = 20f;
                    so.FindProperty("travelHeading").floatValue = 0f;
                    so.FindProperty("triggerMode").enumValueIndex = (int)BreakingWaveLayer.BreakingTriggerMode.SteepnessGroup;
                    so.FindProperty("breakingSteepnessThreshold").floatValue = 0.38f;
                    so.FindProperty("groupWavesPerPacket").floatValue = 4f; // Group wavelength = 80m
                    so.FindProperty("groupModulation").floatValue = 0.45f;
                    so.FindProperty("groupPhaseOffsetRadians").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // In deep water (1000m): group peak at z = 0 (E = 1 => a_local = 1.595m, ak = 0.501 > 0.38 => b = 1).
                float peakProgress = breaker.EvaluateBreakingProgress(new Vector2(0f, 0f), 0f, waterDepth: 1000f);
                // Half a group wavelength away (z = 40m): group trough (E = 0 => a_local = 0.605m, ak = 0.190 < 0.6*0.38 => b = 0).
                float troughProgress = breaker.EvaluateBreakingProgress(new Vector2(0f, 40f), 0f, waterDepth: 1000f);

                Assert.That(peakProgress, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(troughProgress, Is.EqualTo(0f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_SteepnessGroup_EnvelopeTravelsAtHalfPhaseSpeed()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                const float wavelength = 20f;
                using (var so = new SerializedObject(breaker))
                {
                    so.FindProperty("wavelength").floatValue = wavelength;
                    so.FindProperty("travelHeading").floatValue = 0f;
                    so.FindProperty("triggerMode").enumValueIndex = (int)BreakingWaveLayer.BreakingTriggerMode.SteepnessGroup;
                    so.FindProperty("groupWavesPerPacket").floatValue = 4f;
                    so.FindProperty("groupPhaseOffsetRadians").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float k = 2f * Mathf.PI / wavelength;
                float phaseSpeed = Mathf.Sqrt(WaveDispersion.Gravity / k);
                float groupSpeed = 0.5f * phaseSpeed;
                float t = 3.0f;
                float expectedPeakZ = groupSpeed * t;

                float envAtExpectedPeak = breaker.EvaluateGroupEnvelope(new Vector2(0f, expectedPeakZ), t);
                Assert.That(envAtExpectedPeak, Is.EqualTo(1f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(breaker);
            }
        }

        [Test]
        public void BreakingWaveLayer_BathymetryOrSteepness_TriggersFromEitherCondition()
        {
            var breaker = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                using (var so = new SerializedObject(breaker))
                {
                    so.FindProperty("amplitude").floatValue = 1.1f;
                    so.FindProperty("wavelength").floatValue = 20f;
                    so.FindProperty("triggerMode").enumValueIndex = (int)BreakingWaveLayer.BreakingTriggerMode.BathymetryOrSteepness;
                    so.FindProperty("breakingDepthRatio").floatValue = 0.78f;
                    so.FindProperty("breakingSteepnessThreshold").floatValue = 0.38f;
                    so.FindProperty("groupWavesPerPacket").floatValue = 4f;
                    so.FindProperty("groupModulation").floatValue = 0.45f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // 1. Deep water at storm-group peak (z = 0, h = 1000m) => breaks via steepness.
                Assert.That(breaker.EvaluateBreakingProgress(new Vector2(0f, 0f), 0f, 1000f), Is.EqualTo(1f).Within(1e-5f));

                // 2. Shallow water at storm-group trough (z = 40m, h = 1.4m, a_local = 0.605m => H/h = 0.86 > 0.78) => breaks via bathymetry.
                Assert.That(breaker.EvaluateBreakingProgress(new Vector2(0f, 40f), 0f, 1.4f), Is.EqualTo(1f).Within(1e-5f));

                // 3. Deep water at storm-group trough (z = 40m, h = 1000m) => neither triggers.
                Assert.That(breaker.EvaluateBreakingProgress(new Vector2(0f, 40f), 0f, 1000f), Is.EqualTo(0f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(breaker);
            }
        }
    }
}
