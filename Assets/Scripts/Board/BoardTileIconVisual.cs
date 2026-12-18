using System.Collections.Generic;
using ProjectArtOfAll.Core.Board;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Attaches flat white surface icons onto special board tiles (Home, Shop, Warp, Reward, Event, and Monster tiles).
    /// </summary>
    public static class BoardTileIconVisual
    {
        public const string TileIconObjectName = "TileIcon";
        public const string EndgameQuestionIconObjectName = "EndgameQuestionIcon";
        private const string HomeIconResourcePrefix = "TileIcons/home_floor_";
        private const string ShopIconResourcePath = "TileIcons/tile_shop";
        private const string WarpIconResourcePath = "TileIcons/tile_warp";
        private const string RewardIconResourcePath = "TileIcons/tile_reward";
        private const string EventIconResourcePath = "TileIcons/tile_event";
        private const string MonsterIconResourcePath = "TileIcons/tile_monster";
        private const int PlayerCount = 4;
        private const float IconScaleRatio = 0.82f;
        private const float EndgameQuestionScaleRatio = 0.78f;
        private const float FullTileScaleRatio = 1f;
        private const float SurfaceLift = 0.006f;
        private const float AlphaCutoff = 0.5f;
        private const float IconSmoothness = 0.12f;

        private static readonly Dictionary<string, Material> CachedMaterials =
            new Dictionary<string, Material>();

        public static void SetTileIconsVisible(
            IEnumerable<BoardTileView> tiles,
            bool visible)
        {
            if (tiles == null)
            {
                return;
            }

            foreach (BoardTileView tile in tiles)
            {
                if (tile == null)
                {
                    continue;
                }

                Transform iconTransform = tile.transform.Find(TileIconObjectName);
                if (iconTransform != null)
                {
                    iconTransform.gameObject.SetActive(visible);
                }
            }
        }

        public static void ApplyTileIcons(IEnumerable<BoardTileView> tiles)
        {
            if (tiles == null)
            {
                return;
            }

            foreach (BoardTileView tile in tiles)
            {
                if (!TryGetIconSpec(
                        tile,
                        out string materialName,
                        out string resourcePath,
                        out float scaleRatio))
                {
                    continue;
                }

                Material material = ResolveMaterialForRuntime(tile, materialName, resourcePath);
                if (material == null)
                {
                    continue;
                }

                ApplyTileIcon(tile, material, scaleRatio);
            }
        }

        public static bool TryGetIconSpec(
            BoardTileView tile,
            out string materialName,
            out string resourcePath,
            out float scaleRatio)
        {
            if (tile == null)
            {
                materialName = null;
                resourcePath = null;
                scaleRatio = IconScaleRatio;
                return false;
            }

            if (tile.TileType == TileType.Home &&
                tile.OwnerPlayerId >= 0 &&
                tile.OwnerPlayerId < PlayerCount)
            {
                int slot = tile.OwnerPlayerId + 1;
                materialName = "TileIcon_Home_" + slot;
                resourcePath = HomeIconResourcePrefix + slot;
                scaleRatio = IconScaleRatio;
                return true;
            }

            if (tile.TileType == TileType.Shop)
            {
                materialName = "TileIcon_Shop";
                resourcePath = ShopIconResourcePath;
                scaleRatio = IconScaleRatio;
                return true;
            }

            if (tile.TileType == TileType.Warp)
            {
                materialName = "TileIcon_Warp";
                resourcePath = WarpIconResourcePath;
                scaleRatio = FullTileScaleRatio;
                return true;
            }

            if (tile.TileType == TileType.Reward)
            {
                materialName = "TileIcon_Reward";
                resourcePath = RewardIconResourcePath;
                scaleRatio = IconScaleRatio;
                return true;
            }

            if (tile.TileType == TileType.Event)
            {
                materialName = "TileIcon_Event";
                resourcePath = EventIconResourcePath;
                scaleRatio = IconScaleRatio;
                return true;
            }

            if (tile.TileType == TileType.Monster || tile.TileType == TileType.Boss)
            {
                materialName = "TileIcon_Monster";
                resourcePath = MonsterIconResourcePath;
                scaleRatio = IconScaleRatio;
                return true;
            }

            materialName = null;
            resourcePath = null;
            scaleRatio = IconScaleRatio;
            return false;
        }

        public static void ApplyTileIcon(
            BoardTileView tile,
            Material material,
            float scaleRatio = IconScaleRatio)
        {
            if (tile == null || material == null)
            {
                return;
            }

            Transform iconTransform = tile.transform.Find(TileIconObjectName);
            GameObject iconObject;
            if (iconTransform == null)
            {
                iconObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                iconObject.name = TileIconObjectName;
                Collider collider = iconObject.GetComponent<Collider>();
                if (collider != null)
                {
                    if (Application.isPlaying)
                    {
                        Object.Destroy(collider);
                    }
                    else
                    {
                        Object.DestroyImmediate(collider);
                    }
                }

                iconTransform = iconObject.transform;
                iconTransform.SetParent(tile.transform, false);
            }
            else
            {
                iconObject = iconTransform.gameObject;
            }

            Vector3 tileScale = tile.transform.lossyScale;
            float absX = Mathf.Max(0.0001f, Mathf.Abs(tileScale.x));
            float absY = Mathf.Max(0.0001f, Mathf.Abs(tileScale.y));
            float absZ = Mathf.Max(0.0001f, Mathf.Abs(tileScale.z));
            float iconWorldSize = Mathf.Min(absX, absZ) * scaleRatio;

            iconTransform.localPosition = new Vector3(0f, 0.5f + SurfaceLift / absY, 0f);
            // Align with the tile grid so the icon top points along -X (tilted left from the camera).
            iconTransform.localRotation = Quaternion.Euler(90f, -90f, 0f);
            iconTransform.localScale = new Vector3(
                iconWorldSize / absZ,
                iconWorldSize / absX,
                1f);

            MeshRenderer renderer = iconObject.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                renderer.enabled = true;
            }
        }

        public static void ConfigureCutoutMaterial(
            Material material,
            Texture2D texture)
        {
            if (material == null)
            {
                return;
            }

            bool isUrp = material.shader != null &&
                material.shader.name.Contains("Universal Render Pipeline");
            if (isUrp)
            {
                material.SetColor("_BaseColor", Color.white);
                material.SetTexture("_BaseMap", texture);
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", AlphaCutoff);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Smoothness", IconSmoothness);
                material.SetInt("_SrcBlend", (int)BlendMode.One);
                material.SetInt("_DstBlend", (int)BlendMode.Zero);
                material.SetInt("_ZWrite", 1);
                material.EnableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", "TransparentCutout");
                material.renderQueue = (int)RenderQueue.AlphaTest;
                return;
            }

            material.color = Color.white;
            material.mainTexture = texture;
            // Cutout mode stays in the AlphaTest queue so Built-in RP samples directional shadows.
            material.SetFloat("_Mode", 1f);
            material.SetFloat("_Cutoff", AlphaCutoff);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", IconSmoothness);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZWrite", 1);
            material.EnableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }

        private static Material ResolveMaterialForRuntime(
            BoardTileView tile,
            string materialName,
            string resourcePath)
        {
            Transform existing = tile.transform.Find(TileIconObjectName);
            if (existing != null)
            {
                MeshRenderer existingRenderer = existing.GetComponent<MeshRenderer>();
                if (existingRenderer != null &&
                    existingRenderer.sharedMaterial != null &&
                    existingRenderer.sharedMaterial.mainTexture != null)
                {
                    return existingRenderer.sharedMaterial;
                }
            }

            return GetOrCreateMaterial(materialName, resourcePath);
        }

        private static Material GetOrCreateMaterial(
            string materialName,
            string resourcePath)
        {
            if (CachedMaterials.TryGetValue(materialName, out Material cached) &&
                cached != null)
            {
                return cached;
            }

            Texture2D texture = Resources.Load<Texture2D>(resourcePath);
            if (texture == null)
            {
                return null;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            if (shader == null)
            {
                return null;
            }

            Material material = new Material(shader)
            {
                name = materialName,
                hideFlags = HideFlags.DontSave
            };
            ConfigureCutoutMaterial(material, texture);

            CachedMaterials[materialName] = material;
            return material;
        }

        public static Transform EnsureEndgameQuestionIcon(
            BoardTileView tile,
            out TextMesh questionMesh)
        {
            questionMesh = null;
            if (tile == null)
            {
                return null;
            }

            const float referenceHeight = 1.28f;
            const int questionFontSize = 104;

            Transform existing = tile.transform.Find(EndgameQuestionIconObjectName);
            GameObject iconObject;
            if (existing == null)
            {
                iconObject = new GameObject(EndgameQuestionIconObjectName);
                existing = iconObject.transform;
                existing.SetParent(tile.transform, false);
                questionMesh = iconObject.AddComponent<TextMesh>();
            }
            else
            {
                iconObject = existing.gameObject;
                questionMesh = iconObject.GetComponent<TextMesh>();
                if (questionMesh == null)
                {
                    // 清理旧版 WorldSpace Canvas 子节点（若存在）
                    for (int i = existing.childCount - 1; i >= 0; i--)
                    {
                        if (Application.isPlaying)
                        {
                            Object.Destroy(existing.GetChild(i).gameObject);
                        }
                        else
                        {
                            Object.DestroyImmediate(existing.GetChild(i).gameObject);
                        }
                    }

                    questionMesh = iconObject.AddComponent<TextMesh>();
                }
            }

            if (questionMesh != null)
            {
                Font serifFont = ProjectArtOfAll.UI.DynamicFontGuard.GetSerifFont();
                Font targetFont = serifFont != null
                    ? serifFont
                    : ProjectArtOfAll.UI.DynamicFontGuard.GetUiFont();
                if (targetFont != null)
                {
                    targetFont.RequestCharactersInTexture("?", questionFontSize, FontStyle.Normal);
                    questionMesh.font = targetFont;
                }

                questionMesh.fontSize = questionFontSize;
                questionMesh.characterSize = 0.1f;
                questionMesh.fontStyle = FontStyle.Normal;
                questionMesh.anchor = TextAnchor.MiddleCenter;
                questionMesh.alignment = TextAlignment.Center;
                questionMesh.text = "?";
                questionMesh.color = new Color(0.06f, 0.07f, 0.09f, 1f);

                MeshRenderer mr = iconObject.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    if (targetFont != null && targetFont.material != null)
                    {
                        mr.sharedMaterial = targetFont.material;
                    }

                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }

            Vector3 tileScale = tile.transform.lossyScale;
            float absX = Mathf.Max(0.0001f, Mathf.Abs(tileScale.x));
            float absY = Mathf.Max(0.0001f, Mathf.Abs(tileScale.y));
            float absZ = Mathf.Max(0.0001f, Mathf.Abs(tileScale.z));
            float iconWorldSize = Mathf.Min(absX, absZ) * EndgameQuestionScaleRatio;

            existing.localPosition = new Vector3(0f, 0.5f + SurfaceLift / absY, 0f);
            existing.localRotation = Quaternion.Euler(90f, -90f, 0f);
            existing.localScale = new Vector3(
                iconWorldSize / (referenceHeight * absZ),
                iconWorldSize / (referenceHeight * absX),
                1f);

            return existing;
        }
    }
}
