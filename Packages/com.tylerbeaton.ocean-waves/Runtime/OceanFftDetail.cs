using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace OceanWaves
{
    /// <summary>
    /// Optional GPU Compute Shader Tessendorf/Phillips FFT detail generator producing tileable
    /// high-frequency displacement and normal+Jacobian-folding RenderTextures purely for visual detail.
    /// Does not alter OceanSurface's deterministic CPU physics sampling.
    /// </summary>
    [ExecuteAlways]
    public sealed class OceanFftDetail : MonoBehaviour
    {
        public enum FftResolution
        {
            Res64 = 64,
            Res128 = 128,
            Res256 = 256
        }

        private const string DefaultComputePath = "Packages/com.tylerbeaton.ocean-waves/Shaders/OceanFftDetail.compute";

        [Header("Compute Solver")]
        [SerializeField] private ComputeShader fftComputeShader;
        [SerializeField] private FftResolution resolution = FftResolution.Res128;
        [SerializeField, Min(1f), Tooltip("World-space length (metres) of one repeating FFT detail tile.")]
        private float tileSize = 18f;

        [Header("High-Frequency Spectrum")]
        [SerializeField, Min(0.5f), Tooltip("Wind speed driving the Phillips detail spectrum (m/s).")]
        private float windSpeed = 9f;
        [SerializeField, Tooltip("Wind travel direction in degrees clockwise from world +Z toward +X.")]
        private float windHeading = 25f;
        [SerializeField, Min(0f), Tooltip("Phillips spectrum energy scale (controls micro-chop amplitude).")]
        private float amplitudeScale = 0.0008f;
        [SerializeField, Range(0f, 2f), Tooltip("Horizontal choppinness factor for sharp micro-crests.")]
        private float choppiness = 0.85f;
        [SerializeField, Min(0.001f), Tooltip("Small-wave damping length (metres) to suppress sub-texel noise.")]
        private float smallWaveCutoff = 0.08f;
        [SerializeField] private int seed = 1337;

        private RenderTexture h0Tex;
        private RenderTexture spectrumY;
        private RenderTexture spectrumXZ;
        private RenderTexture pingPongA;
        private RenderTexture pingPongB;
        private RenderTexture displacementMap;
        private RenderTexture normalFoldingMap;

        private int kernelInit;
        private int kernelUpdate;
        private int kernelFftH;
        private int kernelFftV;
        private int kernelAssemble;
        private int kernelNormals;

        private int allocatedResolution;
        private bool spectrumDirty = true;

        public RenderTexture DisplacementMap => displacementMap;
        public RenderTexture NormalFoldingMap => normalFoldingMap;
        public float TileSize => Mathf.Max(1f, tileSize);
        public int Resolution => (int)resolution;
        public bool IsReady => displacementMap != null && normalFoldingMap != null && fftComputeShader != null;

        private void Reset()
        {
            TryAssignDefaultShader();
        }

        private void OnEnable()
        {
            TryAssignDefaultShader();
            spectrumDirty = true;
            if (CanRunGpuFft())
            {
                EnsureResources();
                StepSimulation(Application.IsPlaying(gameObject) ? Time.time : 0f);
            }
        }

        private void OnValidate()
        {
            TryAssignDefaultShader();
            spectrumDirty = true;
        }

        private void Update()
        {
            if (!CanRunGpuFft())
            {
                return;
            }

            float simTime = Application.IsPlaying(gameObject) ? Time.time : 0f;
            StepSimulation(simTime);
        }

        private void OnDisable()
        {
            ReleaseResources();
        }

        /// <summary>
        /// Runs one GPU FFT spectrum & IFFT evaluation at simulationTime. Safe to call from EditMode tests.
        /// </summary>
        public void StepSimulation(float simulationTime)
        {
            if (!CanRunGpuFft())
            {
                return;
            }

            EnsureResources();
            int n = allocatedResolution;
            int groups = Mathf.CeilToInt(n / 8f);
            int stages = Mathf.RoundToInt(Mathf.Log(n, 2f));

            float rad = windHeading * Mathf.Deg2Rad;
            var windDir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));

            fftComputeShader.SetInt("_Resolution", n);
            fftComputeShader.SetFloat("_TileSize", TileSize);
            fftComputeShader.SetFloat("_WindSpeed", Mathf.Max(0.5f, windSpeed));
            fftComputeShader.SetFloats("_WindDirection", windDir.x, windDir.y);
            fftComputeShader.SetFloat("_AmplitudeScale", Mathf.Max(0f, amplitudeScale));
            fftComputeShader.SetFloat("_Choppiness", Mathf.Clamp(choppiness, 0f, 2f));
            fftComputeShader.SetFloat("_SmallWaveCutoff", Mathf.Max(0.001f, smallWaveCutoff));
            fftComputeShader.SetFloat("_SimulationTime", simulationTime);
            fftComputeShader.SetInt("_Seed", seed);

            if (spectrumDirty)
            {
                fftComputeShader.SetTexture(kernelInit, "_H0Tex", h0Tex);
                fftComputeShader.Dispatch(kernelInit, groups, groups, 1);
                spectrumDirty = false;
            }

            // 1. Evolve H(k, t) and horizontal chop spectra.
            fftComputeShader.SetTexture(kernelUpdate, "_H0Tex", h0Tex);
            fftComputeShader.SetTexture(kernelUpdate, "_SpectrumY", spectrumY);
            fftComputeShader.SetTexture(kernelUpdate, "_SpectrumXZ", spectrumXZ);
            fftComputeShader.Dispatch(kernelUpdate, groups, groups, 1);

            // 2. 2D Inverse FFT for vertical displacement Y and packed horizontal displacement XZ.
            RenderTexture fftY = Run2DIfft(spectrumY, stages, groups);
            RenderTexture fftXZ = Run2DIfft(spectrumXZ, stages, groups);

            // 3. Assemble final tileable displacement map.
            fftComputeShader.SetTexture(kernelAssemble, "_FftYTex", fftY);
            fftComputeShader.SetTexture(kernelAssemble, "_FftXZTex", fftXZ);
            fftComputeShader.SetTexture(kernelAssemble, "_DisplacementMap", displacementMap);
            fftComputeShader.Dispatch(kernelAssemble, groups, groups, 1);

            // 4. Compute tileable surface normal and Jacobian folding mask.
            fftComputeShader.SetTexture(kernelNormals, "_DisplacementInput", displacementMap);
            fftComputeShader.SetTexture(kernelNormals, "_NormalFoldingMap", normalFoldingMap);
            fftComputeShader.Dispatch(kernelNormals, groups, groups, 1);
        }

        private RenderTexture Run2DIfft(RenderTexture source, int stages, int groups)
        {
            RenderTexture src = source;
            RenderTexture dst = pingPongA;

            for (int s = 0; s < stages; s++)
            {
                fftComputeShader.SetInt("_Stage", s);
                fftComputeShader.SetTexture(kernelFftH, "_FftInput", src);
                fftComputeShader.SetTexture(kernelFftH, "_FftOutput", dst);
                fftComputeShader.Dispatch(kernelFftH, groups, groups, 1);

                src = dst;
                dst = (dst == pingPongA) ? pingPongB : pingPongA;
            }

            for (int s = 0; s < stages; s++)
            {
                fftComputeShader.SetInt("_Stage", s);
                fftComputeShader.SetTexture(kernelFftV, "_FftInput", src);
                fftComputeShader.SetTexture(kernelFftV, "_FftOutput", dst);
                fftComputeShader.Dispatch(kernelFftV, groups, groups, 1);

                src = dst;
                dst = (dst == pingPongA) ? pingPongB : pingPongA;
            }

            // Copy final result back into source so the second IFFT call can reuse pingPongA/B cleanly.
            Graphics.CopyTexture(src, source);
            return source;
        }

        private bool CanRunGpuFft() => SystemInfo.supportsComputeShaders && fftComputeShader != null;

        private void EnsureResources()
        {
            int targetRes = (int)resolution;
            if (allocatedResolution == targetRes && displacementMap != null && normalFoldingMap != null)
            {
                return;
            }

            ReleaseResources();
            allocatedResolution = targetRes;

            kernelInit = fftComputeShader.FindKernel("InitSpectrum");
            kernelUpdate = fftComputeShader.FindKernel("UpdateSpectrum");
            kernelFftH = fftComputeShader.FindKernel("FftHorizontal");
            kernelFftV = fftComputeShader.FindKernel("FftVertical");
            kernelAssemble = fftComputeShader.FindKernel("AssembleMaps");
            kernelNormals = fftComputeShader.FindKernel("ComputeNormalsAndFolding");

            h0Tex = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Point);
            spectrumY = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Point);
            spectrumXZ = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Point);
            pingPongA = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Point);
            pingPongB = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Point);
            displacementMap = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear);
            normalFoldingMap = CreateComputeTexture(targetRes, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear);
            spectrumDirty = true;
        }

        private static RenderTexture CreateComputeTexture(int size, RenderTextureFormat format, FilterMode filter)
        {
            var rt = new RenderTexture(size, size, 0, format, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = filter,
                useMipMap = false,
                autoGenerateMips = false,
                hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            return rt;
        }

        private void ReleaseResources()
        {
            ReleaseTexture(ref h0Tex);
            ReleaseTexture(ref spectrumY);
            ReleaseTexture(ref spectrumXZ);
            ReleaseTexture(ref pingPongA);
            ReleaseTexture(ref pingPongB);
            ReleaseTexture(ref displacementMap);
            ReleaseTexture(ref normalFoldingMap);
            allocatedResolution = 0;
        }

        private static void ReleaseTexture(ref RenderTexture rt)
        {
            if (rt == null)
            {
                return;
            }

            rt.Release();
            if (Application.isPlaying)
            {
                Destroy(rt);
            }
            else
            {
                DestroyImmediate(rt);
            }
            rt = null;
        }

        private void TryAssignDefaultShader()
        {
#if UNITY_EDITOR
            if (fftComputeShader == null)
            {
                fftComputeShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(DefaultComputePath);
            }
#endif
        }
    }
}
