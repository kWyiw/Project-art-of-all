using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Semi-transparent three-dimensional shadow pillar beneath the centre ring.
    /// Inner diameter, outer diameter and height are editable in the Inspector.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BoardCenterShadowMask : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterShadowMask";
        public const string MaterialResourcePath = "BoardCenterShadowMask";
        private const string MeshName = "BoardCenterShadowPillar_Generated";
        private const int MinimumSegments = 12;

        [Header("Pillar Size")]
        [SerializeField, Min(0.001f)] private float innerDiameter = 6.1f;
        [SerializeField, Min(0.002f)] private float outerDiameter = 6.6f;
        [SerializeField, Min(0.01f)] private float shadowHeight = 8f;
        [SerializeField, Range(MinimumSegments, 512)]
        private int segments = 256;

        [Header("Shadow Gradient")]
        [SerializeField, Range(0f, 1f)] private float topAlpha = 0.04f;
        [SerializeField, Range(0f, 1f)] private float bottomAlpha = 0.72f;

        [Header("References")]
        [SerializeField] private Material shadowMaterial;

        private Mesh generatedMesh;

        public float InnerDiameter => innerDiameter;
        public float OuterDiameter => outerDiameter;
        public float ShadowHeight => shadowHeight;
        public float TopAlpha => topAlpha;
        public float BottomAlpha => bottomAlpha;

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
            float newTopAlpha,
            float newBottomAlpha,
            Material material = null)
        {
            outerDiameter = Mathf.Max(0.002f, newOuterDiameter);
            innerDiameter = Mathf.Clamp(
                newInnerDiameter,
                0.001f,
                Mathf.Max(0.001f, outerDiameter - 0.001f));
            shadowHeight = Mathf.Max(0.01f, newHeight);
            topAlpha = Mathf.Clamp01(newTopAlpha);
            bottomAlpha = Mathf.Clamp01(newBottomAlpha);
            if (material != null)
            {
                shadowMaterial = material;
            }

            Rebuild();
        }

        [ContextMenu("Rebuild Shadow Cylinder")]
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
            if (shadowMaterial == null)
            {
                shadowMaterial = Resources.Load<Material>(MaterialResourcePath);
            }

            if (shadowMaterial != null)
            {
                meshRenderer.sharedMaterial = shadowMaterial;
            }

            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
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

        private void BuildMesh(Mesh mesh)
        {
            int count = Mathf.Max(MinimumSegments, segments);
            float outerRadius = Mathf.Max(0.001f, outerDiameter * 0.5f);
            float innerRadius = Mathf.Clamp(
                innerDiameter * 0.5f,
                0.0005f,
                Mathf.Max(0.0005f, outerRadius - 0.0005f));
            Vector3[] vertices = new Vector3[count * 4];
            Color[] colors = new Color[count * 4];
            int[] triangles = new int[count * 24];
            Color topColor = new Color(0f, 0f, 0f, topAlpha);
            Color bottomColor = new Color(0f, 0f, 0f, bottomAlpha);

            for (int index = 0; index < count; index++)
            {
                float angle = Mathf.PI * 2f * index / count;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int vertex = index * 4;
                int nextVertex = (index + 1) % count * 4;
                int triangle = index * 24;
                vertices[vertex] =
                    new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                vertices[vertex + 1] = new Vector3(
                    cos * outerRadius,
                    -shadowHeight,
                    sin * outerRadius);
                vertices[vertex + 2] =
                    new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                vertices[vertex + 3] = new Vector3(
                    cos * innerRadius,
                    -shadowHeight,
                    sin * innerRadius);
                colors[vertex] = topColor;
                colors[vertex + 1] = bottomColor;
                colors[vertex + 2] = topColor;
                colors[vertex + 3] = bottomColor;
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex,
                    nextVertex + 1,
                    vertex + 1);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex,
                    nextVertex,
                    nextVertex + 1);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex + 2,
                    vertex + 3,
                    nextVertex + 3);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex + 2,
                    nextVertex + 3,
                    nextVertex + 2);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex,
                    vertex + 2,
                    nextVertex + 2);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex,
                    nextVertex + 2,
                    nextVertex);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex + 1,
                    nextVertex + 1,
                    nextVertex + 3);
                AddTriangle(
                    triangles,
                    ref triangle,
                    vertex + 1,
                    nextVertex + 3,
                    vertex + 3);
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        private static void AddTriangle(
            int[] triangles,
            ref int triangle,
            int a,
            int b,
            int c)
        {
            triangles[triangle] = a;
            triangles[triangle + 1] = b;
            triangles[triangle + 2] = c;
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
