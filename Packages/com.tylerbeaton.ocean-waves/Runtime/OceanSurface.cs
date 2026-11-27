using UnityEngine;

namespace OceanWaves
{
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class OceanSurface : MonoBehaviour
    {
        private const float PatchSize = 72f;
        private const int Resolution = 97;

        [SerializeField] private float baseHeightOffset;
        [SerializeField, Min(0.1f)] private float defaultWaterDepth = 1000f;
        [SerializeField] private BathymetryProvider bathymetry;
        [SerializeField] private WaveLayerStack waveLayers = new WaveLayerStack();

        private MeshFilter meshFilter;
        private Mesh mesh;
        private Vector3[] samplePositions;
        private Vector3[] vertices;

        public float NeutralWaterlineY => transform.position.y + baseHeightOffset;

        public float DefaultWaterDepth => Mathf.Max(0.1f, defaultWaterDepth);

        public BathymetryProvider Bathymetry => bathymetry;

        public void SetBathymetryProvider(BathymetryProvider provider) => bathymetry = provider;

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
            return transform.position.y + baseHeightOffset + waveLayers.SampleDisplacement(worldXZ, simulationTime);
        }

        /// <summary>
        /// Samples exact world-space surface height, unit upward normal, and orbital water velocity
        /// at a fixed world-space XZ coordinate and simulation time.
        /// </summary>
        public WaveSample Sample(Vector3 worldPosition, float simulationTime)
        {
            var worldXZ = new Vector2(worldPosition.x, worldPosition.z);
            float neutralHeight = transform.position.y + baseHeightOffset;
            return waveLayers.Sample(worldXZ, simulationTime, neutralHeight);
        }

        private void OnEnable()
        {
            meshFilter = GetComponent<MeshFilter>();
            BuildGrid();
            Update();
        }

        private void Update()
        {
            float simulationTime = Application.IsPlaying(gameObject) ? Time.time : 0f;
            Matrix4x4 localToWorld = transform.localToWorldMatrix;
            Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
            float neutralHeight = transform.position.y + baseHeightOffset;
            float horizontalScale = waveLayers.GetHorizontalScale();
            for (int index = 0; index < vertices.Length; index++)
            {
                Vector3 worldPoint = localToWorld.MultiplyPoint3x4(samplePositions[index]);
                var referenceXZ = new Vector2(worldPoint.x, worldPoint.z);
                worldPoint.y = neutralHeight;
                worldPoint += waveLayers.SampleOffsetAtReference(referenceXZ, simulationTime, horizontalScale);
                vertices[index] = worldToLocal.MultiplyPoint3x4(worldPoint);
            }

            mesh.SetVertices(vertices);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void OnDisable()
        {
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
    }
}
