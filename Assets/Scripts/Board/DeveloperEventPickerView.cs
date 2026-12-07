using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 开发者模式「事件」快捷选择弹窗：可一键触发任意标准事件或 6 级终局异变 / 「???」遭遇战。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeveloperEventPickerView : MonoBehaviour
    {
        private static readonly Color BackdropColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PanelWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color MutedSlate = new Color(0.45f, 0.49f, 0.54f, 1f);
        private static readonly Color BodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
        private static readonly Color CardBg = new Color(0.96f, 0.97f, 0.985f, 1f);
        private static readonly Color AnomalyCardBg = new Color(1.0f, 0.965f, 0.95f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color CrimsonAccent = new Color(0.84f, 0.22f, 0.20f, 1f);

        private RectTransform contentRect;
        private ScrollRect scrollRect;
        private Font uiFont;
        private Action<MatchEventKind> onPickStandardEvent;
        private Action<bool> onTriggerEndgame;
        private readonly List<GameObject> spawnedRows = new List<GameObject>();

        public bool IsOpen => gameObject.activeSelf;

        public static DeveloperEventPickerView Create(RectTransform parent, Font font)
        {
            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();

            GameObject overlayObj = new GameObject(
                "DeveloperEventPickerOverlay",
                typeof(RectTransform),
                typeof(Image));
            RectTransform overlayRect = overlayObj.GetComponent<RectTransform>();
            overlayRect.SetParent(parent, false);
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            Image backdrop = overlayObj.GetComponent<Image>();
            backdrop.color = BackdropColor;
            backdrop.raycastTarget = true;

            GameObject panelObj = new GameObject(
                "Panel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.SetParent(overlayRect, false);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(740f, 620f);

            Image panelImg = panelObj.GetComponent<Image>();
            panelImg.color = PanelWhite;
            panelImg.raycastTarget = true;

            Outline panelOutline = panelObj.GetComponent<Outline>();
            panelOutline.effectColor = InkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panelObj.GetComponent<Shadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "TopRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -6f),
                Vector2.zero,
                TacticalYellow);

            Text tagText = BoardHudOverlayFactory.CreateText(
                panelRect,
                "Tag",
                "DEVELOPER // EVENTS",
                useFont,
                11,
                FontStyle.Bold,
                new Vector2(24f, -16f),
                new Vector2(280f, 18f),
                TextAnchor.MiddleLeft);
            tagText.color = MutedSlate;

            Text titleText = BoardHudOverlayFactory.CreateText(
                panelRect,
                "Title",
                "呼出任意事件",
                useFont,
                28,
                FontStyle.Bold,
                new Vector2(24f, -38f),
                new Vector2(520f, 36f),
                TextAnchor.MiddleLeft);
            titleText.color = InkBlack;

            Text subText = BoardHudOverlayFactory.CreateText(
                panelRect,
                "Subtitle",
                "点击任意条目即可立即触发对应事件或终局异变（仅在未掷骰空闲时生效）",
                useFont,
                14,
                FontStyle.Normal,
                new Vector2(24f, -76f),
                new Vector2(692f, 22f),
                TextAnchor.MiddleLeft);
            subText.color = BodyInk;

            Button closeBtn = CreateCompactButton(
                panelRect,
                "CloseButton",
                "关闭",
                useFont,
                new Vector2(-24f, -22f),
                new Vector2(88f, 34f),
                InkBlack,
                Color.white);

            // 滚动列表区
            GameObject viewportObj = new GameObject(
                "Viewport",
                typeof(RectTransform),
                typeof(Image),
                typeof(Mask));
            RectTransform viewportRect = viewportObj.GetComponent<RectTransform>();
            viewportRect.SetParent(panelRect, false);
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(24f, 22f);
            viewportRect.offsetMax = new Vector2(-24f, -110f);
            Image vpImg = viewportObj.GetComponent<Image>();
            vpImg.color = new Color(0.94f, 0.95f, 0.97f, 1f);
            vpImg.raycastTarget = true;
            viewportObj.GetComponent<Mask>().showMaskGraphic = true;

            GameObject contentObj = new GameObject("Content", typeof(RectTransform));
            RectTransform content = contentObj.GetComponent<RectTransform>();
            content.SetParent(viewportRect, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 500f);

            ScrollRect scroll = panelObj.AddComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            DeveloperEventPickerView view = overlayObj.AddComponent<DeveloperEventPickerView>();
            view.contentRect = content;
            view.scrollRect = scroll;
            view.uiFont = useFont;

            closeBtn.onClick.AddListener(view.Hide);
            overlayObj.SetActive(false);
            return view;
        }

        public void Show(
            Action<MatchEventKind> onStandardEvent,
            Action<bool> onEndgameEvent)
        {
            onPickStandardEvent = onStandardEvent;
            onTriggerEndgame = onEndgameEvent;
            RebuildList();

            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private void RebuildList()
        {
            for (int i = 0; i < spawnedRows.Count; i++)
            {
                if (spawnedRows[i] != null)
                {
                    Destroy(spawnedRows[i]);
                }
            }

            spawnedRows.Clear();
            if (contentRect == null)
            {
                return;
            }

            float y = -12f;

            // 1. 终局事件（Lv.6 异变 / 直接迎战 ???）
            y = AddEventEntry(
                y,
                "终局异变 · 全图「?」化（Lv.6）",
                "立即升至 Lv.6，将中心阶段/回合切换为 ? / ??，全场地块染白并上浮黑色 ?",
                "终局触发",
                isEndgame: true,
                () =>
                {
                    Hide();
                    onTriggerEndgame?.Invoke(false);
                });

            y = AddEventEntry(
                y,
                "终局遭遇战 · 直面「???」",
                "激活终局异变并立即进入空牌组「???」战斗（准备时长 ∞，20 秒后按总伤害强制结算）",
                "立即开战",
                isEndgame: true,
                () =>
                {
                    Hide();
                    onTriggerEndgame?.Invoke(true);
                });

            // 2. 全部常规事件
            IReadOnlyList<MatchEventDefinition> events = MatchEventCatalog.All;
            for (int i = 0; i < events.Count; i++)
            {
                MatchEventDefinition def = events[i];
                if (def == null)
                {
                    continue;
                }

                string[] optionNames = new string[def.Options.Count];
                for (int j = 0; j < def.Options.Count; j++)
                {
                    optionNames[j] = def.Options[j].Label;
                }

                string subtitle = string.Concat(
                    def.Description,
                    "（选项：",
                    string.Join(" / ", optionNames),
                    "）");
                MatchEventKind capturedKind = def.Kind;
                y = AddEventEntry(
                    y,
                    def.Title,
                    subtitle,
                    "触发事件",
                    isEndgame: false,
                    () =>
                    {
                        Hide();
                        onPickStandardEvent?.Invoke(capturedKind);
                    });
            }

            contentRect.sizeDelta = new Vector2(0f, Mathf.Max(200f, -y + 12f));
        }

        private float AddEventEntry(
            float topY,
            string title,
            string description,
            string badgeText,
            bool isEndgame,
            Action onClick)
        {
            const float rowHeight = 76f;
            const float rowGap = 10f;

            GameObject rowObj = new GameObject(
                "EventRow_" + title,
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(Button));
            RectTransform rowRect = rowObj.GetComponent<RectTransform>();
            rowRect.SetParent(contentRect, false);
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0.5f, 1f);
            rowRect.anchoredPosition = new Vector2(0f, topY);
            rowRect.sizeDelta = new Vector2(-24f, rowHeight);

            Image bg = rowObj.GetComponent<Image>();
            bg.color = isEndgame ? AnomalyCardBg : CardBg;
            bg.raycastTarget = true;

            Outline outline = rowObj.GetComponent<Outline>();
            outline.effectColor = isEndgame ? CrimsonAccent : DividerGray;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            BoardHudOverlayFactory.CreateBar(
                rowRect,
                "AccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(5f, 0f),
                isEndgame ? CrimsonAccent : TacticalYellow);

            Text titleLabel = BoardHudOverlayFactory.CreateText(
                rowRect,
                "Title",
                title,
                uiFont,
                18,
                FontStyle.Bold,
                new Vector2(18f, -10f),
                new Vector2(520f, 24f),
                TextAnchor.MiddleLeft);
            titleLabel.color = InkBlack;

            Text descLabel = BoardHudOverlayFactory.CreateText(
                rowRect,
                "Desc",
                description,
                uiFont,
                13,
                FontStyle.Normal,
                new Vector2(18f, -36f),
                new Vector2(540f, 34f),
                TextAnchor.UpperLeft);
            descLabel.color = BodyInk;
            descLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            descLabel.verticalOverflow = VerticalWrapMode.Truncate;

            Text badgeLabel = BoardHudOverlayFactory.CreateText(
                rowRect,
                "ActionBadge",
                badgeText,
                uiFont,
                14,
                FontStyle.Bold,
                new Vector2(0f, 0f),
                new Vector2(104f, 32f),
                TextAnchor.MiddleCenter);
            RectTransform badgeRect = badgeLabel.rectTransform;
            badgeRect.anchorMin = new Vector2(1f, 0.5f);
            badgeRect.anchorMax = new Vector2(1f, 0.5f);
            badgeRect.pivot = new Vector2(1f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(-14f, 0f);
            badgeLabel.color = isEndgame ? CrimsonAccent : InkBlack;

            Button btn = rowObj.GetComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.96f, 0.84f, 1f);
            colors.pressedColor = new Color(0.90f, 0.90f, 0.92f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => onClick?.Invoke());

            spawnedRows.Add(rowObj);
            return topY - (rowHeight + rowGap);
        }

        private static Button CreateCompactButton(
            RectTransform parent,
            string name,
            string labelText,
            Font font,
            Vector2 topRightOffset,
            Vector2 size,
            Color bgColor,
            Color inkColor)
        {
            GameObject btnObj = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(Button));
            RectTransform rect = btnObj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = topRightOffset;
            rect.sizeDelta = size;

            Image img = btnObj.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            Outline outline = btnObj.GetComponent<Outline>();
            outline.effectColor = TacticalYellow;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            Text label = BoardHudOverlayFactory.CreateText(
                rect,
                "Label",
                labelText,
                font,
                14,
                FontStyle.Bold,
                Vector2.zero,
                size,
                TextAnchor.MiddleCenter);
            RectTransform lblRect = label.rectTransform;
            lblRect.anchorMin = Vector2.zero;
            lblRect.anchorMax = Vector2.one;
            lblRect.offsetMin = Vector2.zero;
            lblRect.offsetMax = Vector2.zero;
            label.color = inkColor;

            return btnObj.GetComponent<Button>();
        }
    }
}
