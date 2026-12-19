using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Rebuilds a solid white annular ring around the Map2 centre disc.
    /// Inner diameter, outer diameter and height are editable in the Inspector.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BoardCenterRing : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterRing";
        public const string MaterialResourcePath = "BoardCenterRing";
        private const string MeshName = "BoardCenterRing_Generated";
        private const int MinimumSegments = 12;

        [Header("Dimensions")]
        [SerializeField, Min(0.01f)] private float innerDiameter = 6.5f;
        [SerializeField, Min(0.02f)] private float outerDiameter = 8.9f;
        [SerializeField, Min(0.01f)] private float ringHeight = 0.24f;
        [SerializeField, Min(0f)] private float topBevel = 0f;
        [SerializeField, Range(MinimumSegments, 512)]
        private int segments = 192;

        [Header("Material")]
        [SerializeField] private Material ringMaterial;

        private Mesh generatedMesh;

        public float InnerDiameter => innerDiameter;
        public float OuterDiameter => outerDiameter;
        public float Height => ringHeight;
        public float TopBevel => topBevel;

        private void OnEnable()
        {
            if (generatedMesh == null)
            {
                Rebuild();
            }
        }

        private void OnDestroy()
        {
            if (generatedMesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(generatedMesh);
                }
                else
                {
                    DestroyImmediate(generatedMesh);
                }

                generatedMesh = null;
            }
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                return;
            }

            ScheduleRebuild();
        }

        public void Configure(
            float newInnerDiameter,
            float newOuterDiameter,
            float newHeight,
            Material material = null)
        {
            innerDiameter = Mathf.Max(0.01f, newInnerDiameter);
            outerDiameter = Mathf.Max(
                innerDiameter + 0.02f,
                newOuterDiameter);
            ringHeight = Mathf.Max(0.01f, newHeight);
            if (material != null)
            {
                ringMaterial = material;
            }

            Rebuild();
        }

        [ContextMenu("Rebuild Ring")]
        public void Rebuild()
        {
            MeshFilter meshFilter = GetComponent<MeshFilter>();
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (meshFilter == null || meshRenderer == null)
            {
                return;
            }

            if (generatedMesh == null)
            {
                generatedMesh = new Mesh
                {
                    name = MeshName,
                    hideFlags = HideFlags.DontSave
                };
            }

            BuildMesh(generatedMesh);
            meshFilter.sharedMesh = generatedMesh;
            if (Application.isPlaying)
            {
                gameObject.SetActive(true);
                meshRenderer.enabled = true;
                meshRenderer.forceRenderingOff = false;
                meshRenderer.allowOcclusionWhenDynamic = true;
            }
            if (ringMaterial == null)
            {
                ringMaterial = Resources.Load<Material>(MaterialResourcePath);
            }

            if (ringMaterial != null)
            {
                meshRenderer.sharedMaterial = ringMaterial;
            }

            meshRenderer.receiveShadows = true;
            Collider collider = GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(collider);
                }
                else
                {
                    DestroyImmediate(collider);
                }
            }

        }

        [ContextMenu("Bake Current Transform Size")]
        public void BakeCurrentTransformSize()
        {
            Vector3 worldScale = transform.lossyScale;
            float horizontalScale = Mathf.Max(
                Mathf.Abs(worldScale.x),
                Mathf.Abs(worldScale.z));
            innerDiameter *= horizontalScale;
            outerDiameter *= horizontalScale;
            ringHeight *= Mathf.Abs(worldScale.y);
            transform.localScale = Vector3.one;
            Rebuild();
        }

        private void BuildMesh(Mesh mesh)
        {
            float innerRadius = Mathf.Max(0.005f, innerDiameter * 0.5f);
            float outerRadius = Mathf.Max(
                innerRadius + 0.01f,
                outerDiameter * 0.5f);
            int count = Mathf.Max(MinimumSegments, segments);
            float halfHeight = Mathf.Max(0.005f, ringHeight * 0.5f);
            float radialWidth = outerRadius - innerRadius;
            float b = Mathf.Clamp(
                topBevel,
                0f,
                Mathf.Min(radialWidth * 0.35f, ringHeight * 0.4f));

            var profile = new System.Collections.Generic.List<(float r0, float y0, float r1, float y1, Vector2 n)>(6);
            if (b > 0.001f)
            {
                Vector2 nInBevel = new Vector2(-1f, 1f).normalized;
                Vector2 nOutBevel = new Vector2(1f, 1f).normalized;
                profile.Add((innerRadius + b, halfHeight, outerRadius - b, halfHeight, new Vector2(0f, 1f)));
                profile.Add((outerRadius - b, halfHeight, outerRadius, halfHeight - b, nOutBevel));
                profile.Add((outerRadius, halfHeight - b, outerRadius, -halfHeight, new Vector2(1f, 0f)));
                profile.Add((outerRadius, -halfHeight, innerRadius, -halfHeight, new Vector2(0f, -1f)));
                profile.Add((innerRadius, -halfHeight, innerRadius, halfHeight - b, new Vector2(-1f, 0f)));
                profile.Add((innerRadius, halfHeight - b, innerRadius + b, halfHeight, nInBevel));
            }
            else
            {
                profile.Add((innerRadius, halfHeight, outerRadius, halfHeight, new Vector2(0f, 1f)));
                profile.Add((outerRadius, halfHeight, outerRadius, -halfHeight, new Vector2(1f, 0f)));
                profile.Add((outerRadius, -halfHeight, innerRadius, -halfHeight, new Vector2(0f, -1f)));
                profile.Add((innerRadius, -halfHeight, innerRadius, halfHeight, new Vector2(-1f, 0f)));
            }

            int stripCount = profile.Count;
            int vertsPerStrip = (count + 1) * 2;
            Vector3[] vertices = new Vector3[stripCount * vertsPerStrip];
            Vector3[] normals = new Vector3[stripCount * vertsPerStrip];
            Vector2[] uvs = new Vector2[stripCount * vertsPerStrip];
            int[] triangles = new int[stripCount * count * 6];

            int t = 0;
            for (int s = 0; s < stripCount; s++)
            {
                var seg = profile[s];
                int baseV = s * vertsPerStrip;
                for (int i = 0; i <= count; i++)
                {
                    float u = (float)i / count;
                    float ang = Mathf.PI * 2f * u;
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);

                    Vector3 normal = new Vector3(cos * seg.n.x, seg.n.y, sin * seg.n.x).normalized;
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;

                    vertices[v0] = new Vector3(cos * seg.r0, seg.y0, sin * seg.r0);
                    vertices[v1] = new Vector3(cos * seg.r1, seg.y1, sin * seg.r1);
                    normals[v0] = normal;
                    normals[v1] = normal;
                    uvs[v0] = new Vector2(u, 0f);
                    uvs[v1] = new Vector2(u, 1f);
                }

                for (int i = 0; i < count; i++)
                {
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;

                    triangles[t++] = v0;
                    triangles[t++] = v2;
                    triangles[t++] = v3;
                    triangles[t++] = v0;
                    triangles[t++] = v3;
                    triangles[t++] = v1;
                }
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        private void ScheduleRebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this != null)
                    {
                        Rebuild();
                    }
                };
                return;
            }
#endif
            Rebuild();
        }
    }
}
