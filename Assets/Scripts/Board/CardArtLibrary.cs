using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 卡面图像加载与装配：优先读取 <see cref="CardPresentationCatalog"/> 中的单卡定制立绘与多词条叠加覆层，
    /// 未配置时回退到 Resources/CardPlaceholders 下的 1c / 2c / 3c 占位图。
    /// </summary>
    public static class CardArtLibrary
    {
        private const string Folder = "CardPlaceholders/";

        /// <summary>盖在占位图上的底板透明度：太低看不清字，太高又盖掉画。</summary>
        public const float PlateAlpha = 0.36f;

        private static readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();

        /// <summary>取某个槽位宽度的占位卡图（1/2/3c），没有资源时返回 null。</summary>
        public static Sprite For(int slotSize)
        {
            int slots = slotSize <= 1 ? 1 : (slotSize >= 3 ? 3 : 2);
            if (cache.TryGetValue(slots, out Sprite cached))
            {
                return cached;
            }

            Sprite sprite = Load(slots);
            cache[slots] = sprite;
            return sprite;
        }

        /// <summary>按尺寸铺默认占位图。</summary>
        public static bool Attach(Transform parent, int slotSize, Color plateColor, float inset = 2f)
        {
            return AttachInternal(parent, null, slotSize, plateColor, inset);
        }

        /// <summary>按卡牌定义铺定制卡图、多词条覆层与暗角遮罩。</summary>
        public static bool Attach(Transform parent, CardDefinition card, Color plateColor, float inset = 2f)
        {
            int slotSize = card != null ? card.SlotSize : 1;
            return AttachInternal(parent, card, slotSize, plateColor, inset);
        }

        public static Color ResolveFrameColor(CardDefinition card, Color defaultColor)
        {
            if (card == null)
            {
                return defaultColor;
            }

            CardPresentationCatalog catalog = CardPresentationRuntime.Catalog;
            if (catalog != null &&
                catalog.TryGetEntry(card.BaseId, out CardPresentationCatalog.CardPresentationEntry entry) &&
                entry != null &&
                entry.overrideFrameColor)
            {
                return entry.frameColor;
            }

            if (card.HasTag(CardTag.LegendaryWeapon))
            {
                return Color.white;
            }

            return defaultColor;
        }

        private static bool AttachInternal(
            Transform parent,
            CardDefinition card,
            int slotSize,
            Color plateColor,
            float inset)
        {
            CardPresentationCatalog catalog = CardPresentationRuntime.Catalog;
            CardPresentationCatalog.CardPresentationEntry entry = null;
            if (card != null && catalog != null)
            {
                catalog.TryGetEntry(card.BaseId, out entry);
            }

            Sprite sprite = ResolveSprite(card, entry, slotSize);
            bool hasTagOverlay = HasAnyTagOverlay(card, catalog);
            if (sprite == null && !hasTagOverlay)
            {
                return false;
            }

            GameObject art = new GameObject("Art", typeof(RectTransform), typeof(Image));
            RectTransform artRect = art.GetComponent<RectTransform>();
            artRect.SetParent(parent, false);
            artRect.SetAsFirstSibling();
            artRect.anchorMin = Vector2.zero;
            artRect.anchorMax = Vector2.one;
            artRect.offsetMin = new Vector2(inset, inset);
            artRect.offsetMax = new Vector2(-inset, -inset);

            Image artImage = art.GetComponent<Image>();
            artImage.sprite = sprite;
            artImage.type = Image.Type.Simple;
            artImage.preserveAspect = entry != null && entry.preserveAspect;
            artImage.raycastTarget = false;
            artImage.color = sprite == null
                ? new Color(0f, 0f, 0f, 0f)
                : (entry != null ? entry.artTint : Color.white);

            AttachTagOverlays(art.transform, card, catalog);

            GameObject scrim = new GameObject(
                "ArtScrim",
                typeof(RectTransform),
                typeof(Image));
            RectTransform scrimRect = scrim.GetComponent<RectTransform>();
            scrimRect.SetParent(parent, false);
            scrimRect.SetSiblingIndex(1);
            scrimRect.anchorMin = Vector2.zero;
            scrimRect.anchorMax = Vector2.one;
            scrimRect.offsetMin = new Vector2(inset, inset);
            scrimRect.offsetMax = new Vector2(-inset, -inset);

            float scrimAlpha = entry != null && entry.overrideScrimAlpha
                ? Mathf.Clamp01(entry.scrimAlpha)
                : PlateAlpha;
            Image scrimImage = scrim.GetComponent<Image>();
            scrimImage.color = new Color(plateColor.r, plateColor.g, plateColor.b, scrimAlpha);
            scrimImage.raycastTarget = false;
            return true;
        }

        private static Sprite ResolveSprite(
            CardDefinition card,
            CardPresentationCatalog.CardPresentationEntry entry,
            int slotSize)
        {
            if (entry != null)
            {
                if (card != null && card.IsUpgraded && entry.upgradedArtSprite != null)
                {
                    return entry.upgradedArtSprite;
                }

                if (entry.artSprite != null)
                {
                    return entry.artSprite;
                }
            }

            return For(slotSize);
        }

        private static bool HasAnyTagOverlay(CardDefinition card, CardPresentationCatalog catalog)
        {
            if (card == null || catalog == null)
            {
                return false;
            }

            CardTag[] ordered = CardPresentationCatalog.OrderedTags;
            for (int i = 0; i < ordered.Length; i++)
            {
                CardTag tag = ordered[i];
                if (card.HasTag(tag) &&
                    catalog.TryGetTagOverlay(tag, out CardPresentationCatalog.TagOverlayEntry overlay) &&
                    overlay != null &&
                    overlay.enabled &&
                    overlay.overlaySprite != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AttachTagOverlays(
            Transform artParent,
            CardDefinition card,
            CardPresentationCatalog catalog)
        {
            if (card == null || catalog == null)
            {
                return;
            }

            CardTag[] ordered = CardPresentationCatalog.OrderedTags;
            for (int i = 0; i < ordered.Length; i++)
            {
                CardTag tag = ordered[i];
                if (!card.HasTag(tag))
                {
                    continue;
                }

                if (!catalog.TryGetTagOverlay(tag, out CardPresentationCatalog.TagOverlayEntry overlay) ||
                    overlay == null ||
                    !overlay.enabled ||
                    overlay.overlaySprite == null)
                {
                    continue;
                }

                GameObject layer = new GameObject("TagOverlay_" + tag, typeof(RectTransform), typeof(Image));
                RectTransform rect = layer.GetComponent<RectTransform>();
                rect.SetParent(artParent, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;

                Image image = layer.GetComponent<Image>();
                image.sprite = overlay.overlaySprite;
                image.type = Image.Type.Simple;
                image.preserveAspect = false;
                image.color = overlay.tint;
                image.raycastTarget = false;
            }
        }

        private static Sprite Load(int slots)
        {
            string file = "placeholder_" + slots + "c";

            // 导入设置可能是 Sprite 也可能是 Default(Texture)，两种都接住。
            Sprite imported = Resources.Load<Sprite>(Folder + file);
            if (imported != null)
            {
                return imported;
            }

            Texture2D texture = Resources.Load<Texture2D>(Folder + file);
            if (texture == null)
            {
                Debug.LogWarning("[Cards] 缺少占位卡图：" + Folder + file);
                return null;
            }

            return Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f);
        }
    }
}
