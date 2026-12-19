using System.Collections.Generic;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 岔路选择提示：在玩家能选的每个目标地块顶面盖一块同色发光薄片。
    /// 薄片颜色与屏幕上的方向箭头一一对应，让"哪个按钮会走到哪块地"一眼可见。
    /// 纯表现层：薄片没有碰撞体，也不参与任何规则判定。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardForkHighlight : MonoBehaviour
    {
        private const int MaxPlates = 4;
        private const float PlateThickness = 0.06f;
        private const float PlateOverhang = 1.16f;
        private const float PlateLift = 0.03f;
        private const float PulseSpeed = 3.4f;
        private const float MinAlpha = 0.40f;
        private const float MaxAlpha = 0.88f;

        private readonly List<Transform> plateTransforms = new List<Transform>();
        private readonly List<MeshRenderer> plateRenderers = new List<MeshRenderer>();
        private readonly List<Color> plateColors = new List<Color>();

        private bool useGalleryReticle;
        private Mesh reticleQuadMesh;
        private int visibleCount;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        public int VisibleCount => visibleCount;

        public static BoardForkHighlight Create(Transform parent)
        {
            GameObject rootObject = new GameObject("BoardForkHighlight");
            if (parent != null)
            {
                rootObject.transform.SetParent(parent, false);
            }

            BoardForkHighlight highlight =
                rootObject.AddComponent<BoardForkHighlight>();
            highlight.BuildPlates();
            return highlight;
        }

        /// <summary>
        /// 为每个可选目标地块点亮一块薄片，颜色与 <paramref name="colors"/> 一一对应。
        /// 传空则等同于 <see cref="Clear"/>。
        /// </summary>
        public void Show(
            IReadOnlyList<BoardTileView> targets,
            IReadOnlyList<Color> colors)
        {
            if (targets == null || targets.Count == 0)
            {
                Clear();
                return;
            }

            Vector3 parentScale = transform.lossyScale;
            int used = 0;
            int count = Mathf.Min(targets.Count, plateTransforms.Count);
            for (int index = 0; index < count; index++)
            {
                BoardTileView tile = targets[index];
                if (tile == null)
                {
                    continue;
                }

                Transform plate = plateTransforms[used];
                Vector3 tileScale = tile.transform.lossyScale;
                Vector3 tilePosition = tile.transform.position;
                plate.position = new Vector3(
                    tilePosition.x,
                    tilePosition.y + Mathf.Abs(tileScale.y) * 0.5f + PlateLift,
                    tilePosition.z);
                plate.rotation = Quaternion.identity;
                // 父节点可能整体旋转/缩放（生成地图的 FitScale），所以按父级 lossyScale
                // 反算 localScale，薄片在世界里始终等于地块尺寸的固定倍数。
                float scaleFactor = useGalleryReticle ? 1.08f : PlateOverhang;
                plate.localScale = new Vector3(
                    Mathf.Abs(tileScale.x) * scaleFactor /
                    Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                    useGalleryReticle
                        ? 1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y))
                        : PlateThickness / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                    Mathf.Abs(tileScale.z) * scaleFactor /
                    Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));

                Color color = colors != null && index < colors.Count
                    ? colors[index]
                    : Color.white;
                plateColors[used] = color;
                plate.gameObject.SetActive(true);
                used++;
            }

            for (int index = used; index < plateTransforms.Count; index++)
            {
                if (plateTransforms[index] != null)
                {
                    plateTransforms[index].gameObject.SetActive(false);
                }
            }

            visibleCount = used;
            Pulse(Time.unscaledTime);
        }

        public void Clear()
        {
            visibleCount = 0;
            for (int index = 0; index < plateTransforms.Count; index++)
            {
                Transform plate = plateTransforms[index];
                if (plate != null)
                {
                    plate.gameObject.SetActive(false);
                }
            }
        }

        private void BuildPlates()
        {
            Shader galleryShader = Shader.Find("ProjectArtOfAll/GalleryTileOverlay");
            bool hasGalleryStage = transform.parent != null &&
                transform.parent.GetComponentInChildren<BoardGalleryOuterStage>(true) != null;
            useGalleryReticle = hasGalleryStage && galleryShader != null;

            Shader shader = useGalleryReticle
                ? galleryShader
                : (Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"));

            if (useGalleryReticle)
            {
                reticleQuadMesh = BuildFlatQuadMesh();
            }

            for (int index = 0; index < MaxPlates; index++)
            {
                GameObject plate;
                if (useGalleryReticle)
                {
                    plate = new GameObject("ForkHighlight" + index);
                    MeshFilter mf = plate.AddComponent<MeshFilter>();
                    mf.sharedMesh = reticleQuadMesh;
                    plate.AddComponent<MeshRenderer>();
                }
                else
                {
                    plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    plate.name = "ForkHighlight" + index;
                    Collider collider = plate.GetComponent<Collider>();
                    if (collider != null)
                    {
                        Object.Destroy(collider);
                    }
                }

                plate.transform.SetParent(transform, false);
                MeshRenderer renderer = plate.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = new Material(shader)
                    {
                        name = "BoardForkHighlight" + index,
                    };
                    renderer.shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                plate.SetActive(false);
                plateTransforms.Add(plate.transform);
                plateRenderers.Add(renderer);
                plateColors.Add(Color.white);
            }
        }

        private static Mesh BuildFlatQuadMesh()
        {
            Mesh m = new Mesh { name = "ForkReticleQuad", hideFlags = HideFlags.DontSave };
            m.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
            };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }

        private void Update()
        {
            if (visibleCount <= 0)
            {
                return;
            }

            Pulse(Time.unscaledTime);
        }

        private void Pulse(float time)
        {
            float wave = 0.5f + 0.5f * Mathf.Sin(time * PulseSpeed);
            float alpha = Mathf.Lerp(MinAlpha, MaxAlpha, wave);
            for (int index = 0; index < visibleCount; index++)
            {
                MeshRenderer renderer = plateRenderers[index];
                if (renderer == null || renderer.sharedMaterial == null)
                {
                    continue;
                }

                Color color = plateColors[index];
                if (useGalleryReticle)
                {
                    // HDR boost on optical reticle frame so corners gently catch Bloom
                    Color hdr = new Color(color.r * 1.45f, color.g * 1.45f, color.b * 1.45f, 1f);
                    renderer.sharedMaterial.SetColor(ColorId, hdr);
                    renderer.sharedMaterial.SetFloat(OpacityId, Mathf.Lerp(0.80f, 1.05f, wave));
                }
                else
                {
                    color.a = alpha;
                    renderer.sharedMaterial.color = color;
                }
            }
        }

        private void OnDestroy()
        {
            for (int index = 0; index < plateRenderers.Count; index++)
            {
                MeshRenderer renderer = plateRenderers[index];
                if (renderer != null && renderer.sharedMaterial != null)
                {
                    if (Application.isPlaying) Destroy(renderer.sharedMaterial);
                    else DestroyImmediate(renderer.sharedMaterial);
                }
            }

            if (reticleQuadMesh != null)
            {
                if (Application.isPlaying) Destroy(reticleQuadMesh);
                else DestroyImmediate(reticleQuadMesh);
                reticleQuadMesh = null;
            }

            plateRenderers.Clear();
            plateTransforms.Clear();
            plateColors.Clear();
        }
    }
}
