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
        [SerializeField, Range(MinimumSegments, 512)]
        private int segments = 384;

        [Header("Material")]
        [SerializeField] private Material ringMaterial;

        private Mesh generatedMesh;

        public float InnerDiameter => innerDiameter;
        public float OuterDiameter => outerDiameter;
        public float Height => ringHeight;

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
            Vector3[] vertices = new Vector3[count * 24];
            Vector3[] normals = new Vector3[count * 24];
            int[] triangles = new int[count * 24];
            int vertex = 0;
            int triangle = 0;

            for (int index = 0; index < count; index++)
            {
                float angle = Mathf.PI * 2f * index / count;
                float nextAngle = Mathf.PI * 2f * (index + 1) / count;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 radialNext = new Vector3(Mathf.Cos(nextAngle), 0f, Mathf.Sin(nextAngle));
                Vector3 inner = radial * innerRadius;
                Vector3 innerNext = radialNext * innerRadius;
                Vector3 outer = radial * outerRadius;
                Vector3 outerNext = radialNext * outerRadius;

                Vector3 innerTop = inner + Vector3.up * halfHeight;
                Vector3 innerNextTop = innerNext + Vector3.up * halfHeight;
                Vector3 outerTop = outer + Vector3.up * halfHeight;
                Vector3 outerNextTop = outerNext + Vector3.up * halfHeight;
                Vector3 innerBottom = inner - Vector3.up * halfHeight;
                Vector3 innerNextBottom = innerNext - Vector3.up * halfHeight;
                Vector3 outerBottom = outer - Vector3.up * halfHeight;
                Vector3 outerNextBottom = outerNext - Vector3.up * halfHeight;

                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerTop,
                    innerTop,
                    innerNextTop,
                    Vector3.up,
                    Vector3.up,
                    Vector3.up);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerTop,
                    innerNextTop,
                    outerNextTop,
                    Vector3.up,
                    Vector3.up,
                    Vector3.up);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerBottom,
                    outerNextBottom,
                    innerNextBottom,
                    Vector3.down,
                    Vector3.down,
                    Vector3.down);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerBottom,
                    innerNextBottom,
                    innerBottom,
                    Vector3.down,
                    Vector3.down,
                    Vector3.down);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerBottom,
                    outerTop,
                    outerNextTop,
                    radial,
                    radial,
                    radialNext);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    outerBottom,
                    outerNextTop,
                    outerNextBottom,
                    radial,
                    radialNext,
                    radialNext);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    innerBottom,
                    innerNextTop,
                    innerTop,
                    -radial,
                    -radialNext,
                    -radial);
                AddTriangle(
                    vertices,
                    normals,
                    triangles,
                    ref vertex,
                    ref triangle,
                    innerBottom,
                    innerNextBottom,
                    innerNextTop,
                    -radial,
                    -radialNext,
                    -radialNext);
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        private static void AddTriangle(
            Vector3[] vertices,
            Vector3[] normals,
            int[] triangles,
            ref int vertex,
            ref int triangle,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 na,
            Vector3 nb,
            Vector3 nc)
        {
            vertices[vertex] = a;
            vertices[vertex + 1] = b;
            vertices[vertex + 2] = c;
            normals[vertex] = na;
            normals[vertex + 1] = nb;
            normals[vertex + 2] = nc;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = vertex + 2;
            vertex += 3;
            triangle += 3;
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
