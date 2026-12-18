using ProjectArtOfAll.Core.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 统一卡面视觉构建参数：只负责外观（底板、卡图、边框、标题/摘要、加成角标、可选冷却遮罩），
    /// 不绑定拖拽、悬停或战斗交互，由各调用方自行挂载交互组件。
    /// </summary>
    public struct CardFaceOptions
    {
        public string ObjectName;
        public float Width;
        public float Height;
        public float Scale;
        public Vector2 AnchoredPosition;
        public bool CenterAnchored;
        public Color PlateColor;
        public Color TextColor;
        public string BonusBadge;
        public bool AttachCooldownShade;
        public bool IncludeBodyPlaceholder;
        public bool RaycastTarget;
        public bool IsDragGhost;
        public float GhostAlpha;

        public static CardFaceOptions DefaultSlotCard(
            string objectName,
            float width,
            float height,
            Vector2 anchoredPosition,
            Color plateColor,
            Color textColor,
            float scale = 1f)
        {
            return new CardFaceOptions
            {
                ObjectName = objectName,
                Width = width,
                Height = height,
                Scale = scale > 0f ? scale : 1f,
                AnchoredPosition = anchoredPosition,
                CenterAnchored = false,
                PlateColor = plateColor,
                TextColor = textColor,
                BonusBadge = null,
                AttachCooldownShade = false,
                IncludeBodyPlaceholder = false,
                RaycastTarget = true,
                IsDragGhost = false,
                GhostAlpha = 1f
            };
        }

        public static CardFaceOptions DefaultDragGhost(
            string objectName,
            float width,
            float height,
            Color plateColor,
            Color textColor,
            float alpha = 0.92f)
        {
            return new CardFaceOptions
            {
                ObjectName = objectName,
                Width = width,
                Height = height,
                Scale = 1f,
                AnchoredPosition = Vector2.zero,
                CenterAnchored = true,
                PlateColor = plateColor,
                TextColor = textColor,
                BonusBadge = null,
                AttachCooldownShade = false,
                IncludeBodyPlaceholder = false,
                RaycastTarget = false,
                IsDragGhost = true,
                GhostAlpha = alpha
            };
        }
    }

    /// <summary>构建完成的卡面关键句柄，供调用方挂交互与驱动战斗表现。</summary>
    public struct CardFaceParts
    {
        public GameObject Root;
        public RectTransform Rect;
        public Image PlateImage;
        public CanvasGroup Group;
        public RectTransform ShadeRect;
        public Text NameText;
        public Text MetaText;
    }

    /// <summary>
    /// 全项目共用的纯视觉卡面构建器。
    /// 局内卡槽带、敌方卡槽带、战斗回放、图鉴模拟器及拖拽虚影统一通过这里生成卡面层级。
    /// </summary>
    public static class CardFaceBuilder
    {
        public static CardFaceParts Build(
            Transform parent,
            CardDefinition card,
            Font font,
            in CardFaceOptions options)
        {
            float scale = options.Scale > 0f ? options.Scale : 1f;
            float width = options.Width;
            float height = options.Height;
            string objName = !string.IsNullOrEmpty(options.ObjectName)
                ? options.ObjectName
                : ("Card_" + (card != null ? card.Id : "Unknown"));

            GameObject widget = new GameObject(
                objName,
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            RectTransform rect = widget.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            if (options.CenterAnchored)
            {
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
            }
            else
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
            }

            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = options.AnchoredPosition;

            Image plate = widget.GetComponent<Image>();
            plate.color = options.PlateColor;
            plate.raycastTarget = options.RaycastTarget;

            CanvasGroup group = widget.GetComponent<CanvasGroup>();
            if (options.IsDragGhost)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
                group.alpha = options.GhostAlpha > 0f ? options.GhostAlpha : 0.92f;
            }

            CardArtLibrary.Attach(widget.transform, card, options.PlateColor);

            RectTransform shadeRect = options.AttachCooldownShade
                ? CombatCardRuntime.AttachCooldownShade(widget.transform)
                : null;

            int slotSize = card != null ? card.SlotSize : 1;
            float thickness = Mathf.Max(2f, 2.2f * scale);
            CardRowRenderer.AddFramedBorder(
                widget.transform,
                CardArtLibrary.ResolveFrameColor(card, CardRowRenderer.FrameColor(slotSize)),
                thickness,
                13f * scale);

            if (!string.IsNullOrEmpty(options.BonusBadge))
            {
                AddBonusBadge(widget.transform, width, scale, font, options.BonusBadge);
            }

            int fontSize = Mathf.RoundToInt(12f * Mathf.Min(scale, 1.25f));
            string displayName = card != null ? card.DisplayName : string.Empty;
            bool multilineName = !string.IsNullOrEmpty(displayName) &&
                                 displayName.IndexOf('\n') >= 0;
            float nameHeight = multilineName ? (fontSize + 4f) * 2f + 2f : fontSize + 8f;
            float metaOffsetY = multilineName
                ? (-11f - fontSize * 2f - 10f)
                : (-11f - fontSize - 12f);

            Text nameText = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Name",
                displayName,
                font,
                fontSize,
                FontStyle.Bold,
                new Vector2(9f, -11f),
                new Vector2(width - 18f, nameHeight),
                TextAnchor.UpperLeft);
            nameText.color = options.TextColor;
            nameText.lineSpacing = 1.05f;
            nameText.resizeTextForBestFit = true;
            nameText.resizeTextMinSize = 8;
            nameText.resizeTextMaxSize = fontSize;

            Text metaText = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Meta",
                CardText.FaceMeta(card),
                font,
                Mathf.Max(9, fontSize - 2),
                FontStyle.Normal,
                new Vector2(9f, metaOffsetY),
                new Vector2(width - 18f, (fontSize + 4f) * 2.4f),
                TextAnchor.UpperLeft);
            metaText.color = options.TextColor;
            metaText.lineSpacing = 1.2f;
            metaText.horizontalOverflow = HorizontalWrapMode.Wrap;
            metaText.verticalOverflow = VerticalWrapMode.Overflow;

            if (options.IncludeBodyPlaceholder)
            {
                // 卡面不写效果：完整效果只在悬停信息窗里显示（CardTooltip 用设计稿原文）。
                BoardHudOverlayFactory.CreateText(
                    widget.transform,
                    "Body",
                    string.Empty,
                    font,
                    Mathf.Max(10, fontSize - 5),
                    FontStyle.Normal,
                    new Vector2(10f, -(8f + fontSize * 2f + 22f)),
                    new Vector2(width - 20f, height - fontSize * 2f - 46f),
                    TextAnchor.UpperLeft);
            }

            return new CardFaceParts
            {
                Root = widget,
                Rect = rect,
                PlateImage = plate,
                Group = group,
                ShadeRect = shadeRect,
                NameText = nameText,
                MetaText = metaText
            };
        }

        public static void AddBonusBadge(
            Transform parent,
            float cardWidth,
            float scale,
            Font font,
            string text)
        {
            float s = scale > 0f ? scale : 1f;
            float height = Mathf.Max(18f, 20f * s);
            float width = Mathf.Max(46f, Mathf.Min(cardWidth - 12f, 64f * s));
            GameObject plate = BoardHudOverlayFactory.CreateBar(
                parent,
                "BonusPlate",
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(4f, 4f),
                new Vector2(4f + width, 4f + height),
                new Color(0.22f, 0.15f, 0.03f, 0.92f));

            CardRowRenderer.AddFramedBorder(
                plate.transform,
                new Color(0.98f, 0.80f, 0.36f, 0.95f),
                Mathf.Max(1f, 1.4f * s),
                5f * s);

            Text label = BoardHudOverlayFactory.CreateText(
                plate.transform,
                "Bonus",
                text,
                font,
                Mathf.Max(10, Mathf.RoundToInt(11f * s)),
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(width, height),
                TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.color = new Color(1f, 0.92f, 0.62f, 1f);
        }
    }
}
