using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace OceanWaves
{
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class OceanSurface : MonoBehaviour
    {
        /// <summary>Visualisations rendered by the Water Surface shader in place of normal shading. Values match the shader's _DebugView enum.</summary>
        public enum DebugView
        {
            Off = 0,
            Jacobian = 1,
            BreakingProgress = 2,
            FoamMask = 3,
            Height = 4,
            Normal = 5,
            Slope = 6,
            WaterDepth = 7,
            FoamTrail = 8
        }

        private static readonly int DebugViewId = Shader.PropertyToID("_DebugView");
        private static readonly int FoamTrailTexId = Shader.PropertyToID("_FoamTrailTex");
        private static readonly int FoamJacobianId = Shader.PropertyToID("_FoamJacobian");
        private static readonly int FoamSoftnessId = Shader.PropertyToID("_FoamSoftness");
        private static readonly int BreakingFoamId = Shader.PropertyToID("_BreakingFoam");

        private const float PatchSize = 72f;
        private const int Resolution = 97;

        [SerializeField] private float baseHeightOffset;
        [SerializeField, Min(0.1f)] private float defaultWaterDepth = 1000f;
        [SerializeField] private BathymetryProvider bathymetry;
        [SerializeField, Tooltip("Draw the seabed bathymetry grid and depth volume in the Scene view when a BathymetryProvider is assigned.")]
        private bool showBathymetryGizmo = true;
        [SerializeField] private WaveLayerStack waveLayers = new WaveLayerStack();
        [SerializeField, Tooltip("Replace shading with a diagnostic view. Requires the Ocean Waves/Water Surface shader. Jacobian: 1 = flat, below 1 = crest compression, negative = folded surface.")]
        private DebugView debugView = DebugView.Off;
        [SerializeField, Tooltip("Persist and decay foam trails behind passing crests and breakers via a GPU texture (_FoamTrailTex).")]
        private bool enableFoamTrail = true;
        [SerializeField, Min(0.1f), Tooltip("Exponential decay time constant (in seconds) for lingering foam trails.")]
        private float foamTrailDecayTime = 4.5f;
        [SerializeField, Range(0f, 4f), Tooltip("Lateral spread / diffusion speed of lingering foam trails across the surface.")]
        private float foamTrailDiffusion = 0.8f;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private MaterialPropertyBlock propertyBlock;
        private Vector3[] displacedWorld;
        private Vector3[] referenceWorld;
        private Vector2[] diagnosticsA;
        private Vector2[] diagnosticsB;
        private float[] foamTrailCurrent;
        private float[] foamTrailNext;
        private byte[] foamTrailPixels;
        private Texture2D foamTrailTexture;
        private Mesh mesh;
        private Vector3[] samplePositions;
        private Vector3[] vertices;
        private float[] vertexWaterDepths;
        private readonly List<IWaveDisturbance> disturbances = new List<IWaveDisturbance>();
        private IWaveDisturbance[] activeDisturbancesSnapshot = System.Array.Empty<IWaveDisturbance>();

        public float NeutralWaterlineY => transform.position.y + baseHeightOffset;

        public float DefaultWaterDepth => Mathf.Max(0.1f, defaultWaterDepth);

        public BathymetryProvider Bathymetry => bathymetry;

        public int ActiveDisturbanceCount => disturbances.Count;

        public DebugView ActiveDebugView
        {
            get => debugView;
            set
            {
                debugView = value;
                ApplyDebugView();
            }
        }

        private void OnValidate() => ApplyDebugView();

        private void ApplyDebugView()
        {
            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
            }
            if (meshRenderer == null)
            {
                return;
            }
            if (propertyBlock == null)
            {
                propertyBlock = new MaterialPropertyBlock();
            }

            meshRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(DebugViewId, (float)debugView);
            if (foamTrailTexture != null)
            {
                propertyBlock.SetTexture(FoamTrailTexId, foamTrailTexture);
            }
            meshRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>Clears any accumulated persistent foam trail back to zero.</summary>
        public void ClearFoamTrail()
        {
            if (foamTrailCurrent != null)
            {
                System.Array.Clear(foamTrailCurrent, 0, foamTrailCurrent.Length);
            }
            if (foamTrailNext != null)
            {
                System.Array.Clear(foamTrailNext, 0, foamTrailNext.Length);
            }
            UploadFoamTrailTexture();
        }

        public void SetBathymetryProvider(BathymetryProvider provider) => bathymetry = provider;

        public void RegisterDisturbance(IWaveDisturbance disturbance)
        {
            if (disturbance != null && !disturbances.Contains(disturbance))
            {
                disturbances.Add(disturbance);
            }
        }

        public void UnregisterDisturbance(IWaveDisturbance disturbance)
        {
            if (disturbance != null)
            {
                disturbances.Remove(disturbance);
            }
        }

        public void ClearDisturbances() => disturbances.Clear();

        /// <summary>
        /// Spawns and registers a CircularRippleDisturbance at worldPosition.
        /// </summary>
        public CircularRippleDisturbance EmitRipple(
            Vector3 worldPosition,
            float amplitude = 0.5f,
            float wavelength = 4.0f,
            float packetWidth = 3.5f,
            float lifetime = 10.0f,
            float? simulationTime = null)
        {
            float startTime = simulationTime ?? (Application.IsPlaying(gameObject) ? Time.time : 0f);
            var ripple = new CircularRippleDisturbance(
                new Vector2(worldPosition.x, worldPosition.z),
                startTime,
                amplitude,
                wavelength,
                packetWidth,
                lifetime);
            RegisterDisturbance(ripple);
            return ripple;
        }

        /// <summary>
        /// Samples local still-water depth (in metres) at a world-space XZ coordinate using the assigned
        /// BathymetryProvider, or DefaultWaterDepth when none is assigned.
        /// </summary>
        public float SampleWaterDepth(Vector3 worldPosition)
        {
            if (bathymetry != null)
            {
                return Mathf.Max(0f, bathymetry.SampleWaterDepth(new Vector2(worldPosition.x, worldPosition.z)));
            }
            return DefaultWaterDepth;
        }

        /// <summary>
        /// Applies a SeaStatePreset to this surface by copying its layer entries so surface-level
        /// weight and enable edits do not mutate the preset asset.
        /// </summary>
        public void ApplyPreset(SeaStatePreset preset)
        {
            if (preset == null || preset.WaveLayers == null)
            {
                return;
            }

            waveLayers.CopyFrom(preset.WaveLayers);
            if (mesh != null && vertices != null)
            {
                Update();
            }
        }

        public float SampleHeight(Vector3 worldPosition, float simulationTime)
        {
            var worldXZ = new Vector2(worldPosition.x, worldPosition.z);
            float waterDepth = SampleWaterDepth(worldPosition);
            float height = transform.position.y + baseHeightOffset + waveLayers.SampleDisplacement(worldXZ, simulationTime, waterDepth);
            for (int i = 0; i < disturbances.Count; i++)
            {
                IWaveDisturbance d = disturbances[i];
                if (!d.IsExpired(simulationTime))
                {
                    height += d.SampleDisplacement(worldXZ, simulationTime);
                }
            }
            return height;
        }

        /// <summary>
        /// Samples exact world-space surface height, unit upward normal, and orbital water velocity
        /// at a fixed world-space XZ coordinate and simulation time, including active runtime disturbances.
        /// </summary>
        public WaveSample Sample(Vector3 worldPosition, float simulationTime)
        {
            var worldXZ = new Vector2(worldPosition.x, worldPosition.z);
            float neutralHeight = transform.position.y + baseHeightOffset;
            float waterDepth = SampleWaterDepth(worldPosition);
            WaveSample baseSample = waveLayers.Sample(worldXZ, simulationTime, neutralHeight, waterDepth);

            if (disturbances.Count == 0)
            {
                return baseSample;
            }

            float distY = 0f;
            var distSlope = Vector2.zero;
            var distVelocity = Vector3.zero;
            bool anyActive = false;

            for (int i = 0; i < disturbances.Count; i++)
            {
                IWaveDisturbance d = disturbances[i];
                if (d.IsExpired(simulationTime))
                {
                    continue;
                }

                anyActive = true;
                WaveLayerSample s = d.SampleKinematics(worldXZ, simulationTime);
                distY += s.VerticalDisplacement;
                distSlope += s.VerticalSlope;
                distVelocity += s.Velocity;
            }

            if (!anyActive)
            {
                return baseSample;
            }

            float invNy = baseSample.Normal.y > 1e-4f ? 1f / baseSample.Normal.y : 1f;
            var totalSlope = new Vector2(-baseSample.Normal.x * invNy, -baseSample.Normal.z * invNy) + distSlope;
            Vector3 combinedNormal = new Vector3(-totalSlope.x, 1f, -totalSlope.y).normalized;
            return new WaveSample(baseSample.Height + distY, combinedNormal, baseSample.Velocity + distVelocity);
        }

        private void OnEnable()
        {
            meshFilter = GetComponent<MeshFilter>();
            BuildGrid();
            ApplyDebugView();
            Update();
        }

        private void Update()
        {
            float simulationTime = Application.IsPlaying(gameObject) ? Time.time : 0f;
            Matrix4x4 localToWorld = transform.localToWorldMatrix;
            Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
            float neutralHeight = transform.position.y + baseHeightOffset;
            float horizontalScale = waveLayers.GetHorizontalScale();
            float fallbackDepth = DefaultWaterDepth;
            bool hasBathymetry = bathymetry != null;

            waveLayers.PrepareForSampling();
            int disturbanceCount = PruneAndSnapshotDisturbances(simulationTime);

            if (hasBathymetry)
            {
                if (vertexWaterDepths == null || vertexWaterDepths.Length != vertices.Length)
                {
                    vertexWaterDepths = new float[vertices.Length];
                }
                for (int index = 0; index < vertices.Length; index++)
                {
                    Vector3 worldPoint = localToWorld.MultiplyPoint3x4(samplePositions[index]);
                    vertexWaterDepths[index] = Mathf.Max(0f, bathymetry.SampleWaterDepth(new Vector2(worldPoint.x, worldPoint.z)));
                }
            }

            Vector3[] srcPositions = samplePositions;
            Vector3[] dstVertices = vertices;
            float[] depths = vertexWaterDepths;
            WaveLayerStack stack = waveLayers;
            IWaveDisturbance[] activeDisturbances = activeDisturbancesSnapshot;
            Vector3[] refWorld = referenceWorld;
            Vector3[] dispWorld = displacedWorld;
            Vector2[] diagA = diagnosticsA;
            Vector2[] diagB = diagnosticsB;

            Parallel.For(0, dstVertices.Length, index =>
            {
                Vector3 worldPoint = localToWorld.MultiplyPoint3x4(srcPositions[index]);
                var referenceXZ = new Vector2(worldPoint.x, worldPoint.z);
                float waterDepth = hasBathymetry ? depths[index] : fallbackDepth;
                worldPoint.y = neutralHeight;
                Vector3 offset = stack.SampleOffsetAtReference(referenceXZ, simulationTime, horizontalScale, waterDepth);
                if (disturbanceCount > 0)
                {
                    var displacedXZ = new Vector2(worldPoint.x + offset.x, worldPoint.z + offset.z);
                    for (int d = 0; d < disturbanceCount; d++)
                    {
                        offset.y += activeDisturbances[d].SampleDisplacement(displacedXZ, simulationTime);
                    }
                }
                refWorld[index] = worldPoint;
                worldPoint += offset;
                dispWorld[index] = worldPoint;
                dstVertices[index] = worldToLocal.MultiplyPoint3x4(worldPoint);
                diagA[index].y = stack.SampleBreakingProgress(referenceXZ, simulationTime, waterDepth);
                diagB[index].x = waterDepth;
            });

            // Jacobian needs neighbouring vertices, so it runs after every displaced position is known.
            Parallel.For(0, dstVertices.Length, index =>
            {
                diagA[index].x = WaveGridDiagnostics.ComputeJacobian(refWorld, dispWorld, Resolution, index);
            });

            UpdateFoamTrail(Application.IsPlaying(gameObject) ? Time.deltaTime : 0f);

            mesh.SetVertices(vertices);
            mesh.SetUVs(1, diagnosticsA);
            mesh.SetUVs(2, diagnosticsB);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void UpdateFoamTrail(float deltaTime)
        {
            if (foamTrailCurrent == null || foamTrailNext == null || foamTrailTexture == null)
            {
                return;
            }

            if (!enableFoamTrail)
            {
                System.Array.Clear(foamTrailCurrent, 0, foamTrailCurrent.Length);
                UploadFoamTrailTexture();
                return;
            }

            float jacobianThreshold = 0.48f;
            float jacobianSoftness = 0.24f;
            float breakingWeight = 0.6f;

            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
            }
            Material mat = meshRenderer != null ? meshRenderer.sharedMaterial : null;
            if (mat != null)
            {
                if (mat.HasProperty(FoamJacobianId)) jacobianThreshold = mat.GetFloat(FoamJacobianId);
                if (mat.HasProperty(FoamSoftnessId)) jacobianSoftness = mat.GetFloat(FoamSoftnessId);
                if (mat.HasProperty(BreakingFoamId)) breakingWeight = mat.GetFloat(BreakingFoamId);
            }

            WaveGridDiagnostics.StepFoamTrail(
                foamTrailCurrent,
                foamTrailNext,
                diagnosticsA,
                Resolution,
                deltaTime,
                jacobianThreshold,
                jacobianSoftness,
                breakingWeight,
                foamTrailDecayTime,
                foamTrailDiffusion);

            (foamTrailCurrent, foamTrailNext) = (foamTrailNext, foamTrailCurrent);
            UploadFoamTrailTexture();
        }

        private void UploadFoamTrailTexture()
        {
            if (foamTrailTexture == null || foamTrailCurrent == null || foamTrailPixels == null)
            {
                return;
            }

            WaveGridDiagnostics.PackFoamTrailBytes(foamTrailCurrent, foamTrailPixels);
            foamTrailTexture.LoadRawTextureData(foamTrailPixels);
            foamTrailTexture.Apply(false, false);

            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
            }
            if (meshRenderer != null)
            {
                if (propertyBlock == null)
                {
                    propertyBlock = new MaterialPropertyBlock();
                }
                meshRenderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetTexture(FoamTrailTexId, foamTrailTexture);
                meshRenderer.SetPropertyBlock(propertyBlock);
            }
        }

        private int PruneAndSnapshotDisturbances(float simulationTime)
        {
            for (int i = disturbances.Count - 1; i >= 0; i--)
            {
                if (disturbances[i] == null || disturbances[i].IsExpired(simulationTime))
                {
                    disturbances.RemoveAt(i);
                }
            }

            int count = disturbances.Count;
            if (count == 0)
            {
                return 0;
            }

            if (activeDisturbancesSnapshot.Length < count)
            {
                activeDisturbancesSnapshot = new IWaveDisturbance[count];
            }
            for (int i = 0; i < count; i++)
            {
                activeDisturbancesSnapshot[i] = disturbances[i];
            }
            return count;
        }

        private void OnDisable()
        {
            if (foamTrailTexture != null)
            {
                if (Application.IsPlaying(gameObject))
                {
                    Destroy(foamTrailTexture);
                }
                else
                {
                    DestroyImmediate(foamTrailTexture);
                }
                foamTrailTexture = null;
            }

            if (mesh == null)
            {
                return;
            }

            if (meshFilter != null && meshFilter.sharedMesh == mesh)
            {
                meshFilter.sharedMesh = null;
            }

            if (Application.IsPlaying(gameObject))
            {
                Destroy(mesh);
            }
            else
            {
                DestroyImmediate(mesh);
            }

            mesh = null;
        }

        private void BuildGrid()
        {
            vertices = new Vector3[Resolution * Resolution];
            samplePositions = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            displacedWorld = new Vector3[vertices.Length];
            referenceWorld = new Vector3[vertices.Length];
            diagnosticsA = new Vector2[vertices.Length];
            diagnosticsB = new Vector2[vertices.Length];
            foamTrailCurrent = new float[vertices.Length];
            foamTrailNext = new float[vertices.Length];
            foamTrailPixels = new byte[vertices.Length];
            foamTrailTexture = new Texture2D(Resolution, Resolution, TextureFormat.R8, false, true)
            {
                name = "Ocean Foam Trail",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var triangles = new int[(Resolution - 1) * (Resolution - 1) * 6];
            int triangle = 0;

            for (int row = 0; row < Resolution; row++)
            {
                for (int column = 0; column < Resolution; column++)
                {
                    int index = row * Resolution + column;
                    float u = column / (float)(Resolution - 1);
                    float v = row / (float)(Resolution - 1);
                    vertices[index] = new Vector3((u - 0.5f) * PatchSize, 0f, (v - 0.5f) * PatchSize);
                    samplePositions[index] = vertices[index];
                    uvs[index] = new Vector2(u, v);

                    if (row == Resolution - 1 || column == Resolution - 1)
                    {
                        continue;
                    }

                    triangles[triangle++] = index;
                    triangles[triangle++] = index + Resolution;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + Resolution;
                    triangles[triangle++] = index + Resolution + 1;
                }
            }

            mesh = new Mesh { name = "Ocean Wave Grid", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            meshFilter.sharedMesh = mesh;
        }

        private void OnDrawGizmos()
        {
            if (!showBathymetryGizmo || bathymetry == null)
            {
                return;
            }

            const int gridSteps = 16;
            float waterlineY = NeutralWaterlineY;
            Matrix4x4 localToWorld = transform.localToWorldMatrix;

            var seabed = new Vector3[gridSteps + 1, gridSteps + 1];
            var surface = new Vector3[gridSteps + 1, gridSteps + 1];
            for (int r = 0; r <= gridSteps; r++)
            {
                float v = r / (float)gridSteps;
                for (int c = 0; c <= gridSteps; c++)
                {
                    float u = c / (float)gridSteps;
                    Vector3 worldPt = localToWorld.MultiplyPoint3x4(
                        new Vector3((u - 0.5f) * PatchSize, 0f, (v - 0.5f) * PatchSize));
                    float depth = Mathf.Max(0f, bathymetry.SampleWaterDepth(new Vector2(worldPt.x, worldPt.z)));
                    surface[r, c] = new Vector3(worldPt.x, waterlineY, worldPt.z);
                    seabed[r, c] = new Vector3(worldPt.x, waterlineY - depth, worldPt.z);
                }
            }

            // Draw seabed wireframe (warmer tan in shallow surf zone, deeper teal offshore).
            for (int r = 0; r <= gridSteps; r++)
            {
                for (int c = 0; c <= gridSteps; c++)
                {
                    float depth = waterlineY - seabed[r, c].y;
                    float shallowT = Mathf.Clamp01(depth / 12f);
                    Gizmos.color = Color.Lerp(new Color(0.95f, 0.72f, 0.35f, 0.9f), new Color(0.15f, 0.55f, 0.75f, 0.75f), shallowT);

                    if (c < gridSteps)
                    {
                        Gizmos.DrawLine(seabed[r, c], seabed[r, c + 1]);
                    }
                    if (r < gridSteps)
                    {
                        Gizmos.DrawLine(seabed[r, c], seabed[r + 1, c]);
                    }
                }
            }

            // Draw translucent depth-column pillars along the perimeter to visualize the water volume.
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.35f);
            for (int i = 0; i <= gridSteps; i += 4)
            {
                Gizmos.DrawLine(surface[0, i], seabed[0, i]);
                Gizmos.DrawLine(surface[gridSteps, i], seabed[gridSteps, i]);
                Gizmos.DrawLine(surface[i, 0], seabed[i, 0]);
                Gizmos.DrawLine(surface[i, gridSteps], seabed[i, gridSteps]);
            }
        }
    }
}
