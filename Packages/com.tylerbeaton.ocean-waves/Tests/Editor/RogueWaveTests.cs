using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class RogueWaveTests
    {
        [Test]
        public void RogueWaveLayer_FocusesToExactCrestHeightWithFlankingTroughs()
        {
            var rogue = ScriptableObject.CreateInstance<RogueWaveLayer>();
            var go = new GameObject("RogueOcean");
            try
            {
                var focusXZ = new Vector2(5f, -3f);
                const float focusTime = 4.0f;
                const float targetCrest = 3.5f;

                using (var so = new SerializedObject(rogue))
                {
                    so.FindProperty("crestHeight").floatValue = targetCrest;
                    so.FindProperty("focusPositionXZ").vector2Value = focusXZ;
                    so.FindProperty("focusTime").floatValue = focusTime;
                    so.FindProperty("repeatPeriod").floatValue = 0f; // one-shot
                    so.FindProperty("peakPeriod").floatValue = 5.0f;
                    so.FindProperty("travelHeading").floatValue = 0f; // +Z
                    so.FindProperty("directionalSpread").floatValue = 40f;
                    so.FindProperty("steepness").floatValue = 0.45f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // At focus point & time, horizontal displacement is zero and vertical elevation equals exact targetCrest.
                Assert.That(rogue.SampleHorizontalDisplacement(focusXZ, focusTime).magnitude, Is.LessThan(1e-5f));
                Assert.That(rogue.SampleDisplacement(focusXZ, focusTime), Is.EqualTo(targetCrest).Within(1e-4f));

                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = rogue;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                WaveSample peakSample = surface.Sample(new Vector3(focusXZ.x, 0f, focusXZ.y), focusTime);
                Assert.That(peakSample.Height, Is.EqualTo(targetCrest).Within(1e-3f));
                // Strong forward orbital velocity at the rogue crest (+Z).
                Assert.That(peakSample.Velocity.z, Is.GreaterThan(1.0f));
                Assert.That(peakSample.Velocity.y, Is.EqualTo(0f).Within(1e-3f));

                // Deep flanking troughs ("holes in the sea") roughly half a peak wavelength ahead and behind.
                float peakWavelength = WaveDispersion.Gravity * 5.0f * 5.0f / (2f * Mathf.PI);
                float aheadTrough = surface.SampleHeight(new Vector3(focusXZ.x, 0f, focusXZ.y + 0.5f * peakWavelength), focusTime);
                float behindTrough = surface.SampleHeight(new Vector3(focusXZ.x, 0f, focusXZ.y - 0.5f * peakWavelength), focusTime);
                Assert.That(aheadTrough, Is.LessThan(-0.35f * targetCrest));
                Assert.That(behindTrough, Is.LessThan(-0.35f * targetCrest));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(rogue);
            }
        }

        [Test]
        public void RogueWaveLayer_DispersesBeforeAndAfterFocusAndLoopsCleanly()
        {
            var rogue = ScriptableObject.CreateInstance<RogueWaveLayer>();
            try
            {
                using (var so = new SerializedObject(rogue))
                {
                    so.FindProperty("crestHeight").floatValue = 4.0f;
                    so.FindProperty("focusPositionXZ").vector2Value = Vector2.zero;
                    so.FindProperty("focusTime").floatValue = 5.0f;
                    so.FindProperty("repeatPeriod").floatValue = 14.0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float atFocus = rogue.SampleDisplacement(Vector2.zero, 5.0f);
                float wellBefore = Mathf.Abs(rogue.SampleDisplacement(Vector2.zero, 0.5f));
                float wellAfter = Mathf.Abs(rogue.SampleDisplacement(Vector2.zero, 9.5f));
                float atNextLoop = rogue.SampleDisplacement(Vector2.zero, 19.0f);

                Assert.That(atFocus, Is.EqualTo(4.0f).Within(1e-4f));
                Assert.That(wellBefore, Is.LessThan(0.5f * atFocus));
                Assert.That(wellAfter, Is.LessThan(0.5f * atFocus));
                Assert.That(atNextLoop, Is.EqualTo(4.0f).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(rogue);
            }
        }

        [Test]
        public void RogueWaveLayer_KinematicsMatchFiniteDifferences()
        {
            var rogue = ScriptableObject.CreateInstance<RogueWaveLayer>();
            var go = new GameObject("RogueKinematicsSurface");
            try
            {
                using (var so = new SerializedObject(rogue))
                {
                    so.FindProperty("crestHeight").floatValue = 2.4f;
                    so.FindProperty("focusPositionXZ").vector2Value = Vector2.zero;
                    so.FindProperty("focusTime").floatValue = 4.0f;
                    so.FindProperty("repeatPeriod").floatValue = 12.0f;
                    so.FindProperty("steepness").floatValue = 0.4f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = rogue;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var p = new Vector3(2.8f, 0f, -4.1f);
                float t = 3.2f;
                WaveSample s = surface.Sample(p, t);

                const float eps = 0.002f;
                float dydx = (surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t)
                            - surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t)) / (2f * eps);
                float dydz = (surface.SampleHeight(p + new Vector3(0f, 0f, eps), t)
                            - surface.SampleHeight(p - new Vector3(0f, 0f, eps), t)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.2f),
                    $"Rogue normal mismatch: analytic={s.Normal}, fd={fdNormal}");

                var stackField = typeof(OceanSurface).GetField(
                    "waveLayers",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var stack = (WaveLayerStack)stackField.GetValue(surface);
                float hScale = stack.GetHorizontalScale();

                var refXZ = new Vector2(1.9f, -2.6f);
                const float dt = 0.001f;
                Vector3 pNow = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t, hScale);
                Vector3 pPlus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t + dt, hScale);
                Vector3 pMinus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t - dt, hScale);
                Vector3 fdVelocity = (pPlus - pMinus) / (2f * dt);

                WaveSample sampleAtParticle = surface.Sample(pNow, t);
                Assert.That(Vector3.Distance(sampleAtParticle.Velocity, fdVelocity), Is.LessThan(3e-3f),
                    $"Rogue velocity mismatch: analytic={sampleAtParticle.Velocity}, fd={fdVelocity}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(rogue);
            }
        }
    }
}
