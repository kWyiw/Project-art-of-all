using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// White ground around the centre shadow cylinder.
    /// Size is controlled directly by the Transform Scale in the Inspector.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BoardCenterGround : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterGround";
        public const string MaterialResourcePath = "BoardCenterGround";

        [HideInInspector, SerializeField, FormerlySerializedAs("diameter")]
        private float legacyDiameter = 51f;
        [HideInInspector, SerializeField, FormerlySerializedAs("thickness")]
        private float legacyThickness = 0.1f;
        [HideInInspector, SerializeField]
        private bool legacySizeApplied;

        [Header("Material")]
        [SerializeField] private Material groundMaterial;

        public float WorldDiameter => Mathf.Max(
            Mathf.Abs(transform.lossyScale.x),
            Mathf.Abs(transform.lossyScale.z));
        public float WorldThickness =>
            Mathf.Abs(transform.lossyScale.y) * 2f;

        private void OnEnable()
        {
            PrepareTransformScaleEditing();
            ApplyMaterial();
        }

        private void OnValidate()
        {
            ApplyMaterial();
        }

        [ContextMenu("Use Transform Scale")]
        public void PrepareTransformScaleEditing()
        {
            if (!legacySizeApplied)
            {
                MeshFilter meshFilter = GetComponent<MeshFilter>();
                GameObject primitive =
                    GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Mesh primitiveMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying)
                {
                    Destroy(primitive);
                }
                else
                {
                    DestroyImmediate(primitive);
                }

                if (meshFilter != null)
                {
                    meshFilter.sharedMesh = primitiveMesh;
                }

                transform.localScale = new Vector3(
                    Mathf.Max(0.01f, legacyDiameter),
                    Mathf.Max(0.001f, legacyThickness) * 0.5f,
                    Mathf.Max(0.01f, legacyDiameter));
                legacySizeApplied = true;
            }

            ApplyMaterial();
        }

        public void SetInitialTransformSize(
            float worldDiameter,
            float worldThickness,
            Material material = null)
        {
            legacyDiameter = Mathf.Max(0.01f, worldDiameter);
            legacyThickness = Mathf.Max(0.001f, worldThickness);
            legacySizeApplied = false;
            if (material != null)
            {
                groundMaterial = material;
            }

            PrepareTransformScaleEditing();
        }

        [ContextMenu("Apply Ground Material")]
        public void ApplyMaterial()
        {
            MeshRenderer renderer = GetComponent<MeshRenderer>();
            if (groundMaterial == null)
            {
                groundMaterial = Resources.Load<Material>(MaterialResourcePath);
            }

            if (renderer != null && groundMaterial != null)
            {
                renderer.sharedMaterial = groundMaterial;
                renderer.receiveShadows = true;
            }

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
    }
}
