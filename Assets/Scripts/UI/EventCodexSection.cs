using System;
using System.Collections.Generic;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 事件图鉴内容区（对齐珍宝图鉴的 Map2 白底、2px 墨黑描边、浅阴影与战术黄选中态规范）。
    /// 左侧筛选栏（出现阶段 / 效果类型 / 限定珍宝）+ 右侧 2 列事件卡片网格，
    /// 每张事件卡展示全部选项、费用与机制效果，并支持悬停关联限定珍宝查看完整卡牌浮窗。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EventCodexSection : MonoBehaviour
    {
        private const float FilterPanelWidth = 280f;
        private const float GalleryLeft = 332f;
        private const float GalleryTop = 132f;
        private const float GalleryHeight = 884f;
        private const int GridColumns = 2;

        private static readonly Color PanelWhite = AvgUiTheme.PureWhite;
        private static readonly Color ViewportSurface = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color SecondaryButtonBg = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color SecondaryButtonHover = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color InkBlack = AvgUiTheme.InkBlack;
        private static readonly Color BodyInk = AvgUiTheme.BodyInk;
        private static readonly Color MutedText = AvgUiTheme.MutedGray;
        private static readonly Color DividerGray = AvgUiTheme.DividerGray;
        private static readonly Color TacticalYellow = AvgUiTheme.TacticalYellow;
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);

        private static readonly Color Stage1Accent = new Color(0.06f, 0.50f, 0.78f, 1f);
        private static readonly Color Stage2Accent = new Color(0.82f, 0.52f, 0.08f, 1f);
        private static readonly Color Stage3Accent = new Color(0.80f, 0.20f, 0.20f, 1f);
        private static readonly Color LimitedBadgeBg = new Color(1f, 0.95f, 0.80f, 1f);
        private static readonly Color LimitedBadgeInk = new Color(0.70f, 0.44f, 0.02f, 1f);
        private static readonly Color FreeCostBg = new Color(0.88f, 0.96f, 0.91f, 1f);
        private static readonly Color FreeCostInk = new Color(0.08f, 0.50f, 0.34f, 1f);
        private static readonly Color PaidCostBg = new Color(0.99f, 0.92f, 0.86f, 1f);
        private static readonly Color PaidCostInk = new Color(0.74f, 0.30f, 0.08f, 1f);

        private sealed class FilterBinding
        {
            public Button Button;
            public Image Background;
            public Func<bool> Selected;
        }

        private readonly List<GameObject> tileObjects = new List<GameObject>();
        private readonly List<FilterBinding> filterBindings = new List<FilterBinding>();

        [SerializeField] private RectTransform root;
        [SerializeField] private RectTransform content;
        [SerializeField] private Text galleryTitle;
        [SerializeField] private Text galleryCount;
        [SerializeField] private Font font;

        private int stageFilter;
        private EventCategoryFilter categoryFilter = EventCategoryFilter.All;
        private bool? limitedCardFilter;

        public static EventCodexSection Create(RectTransform parent, Font font)
        {
            GameObject go = new GameObject("EventCodexSection", typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            go.SetActive(false);
            EventCodexSection section = go.AddComponent<EventCodexSection>();
            section.root = rect;
            section.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            section.Build();
            return section;
        }

        private void Awake()
        {
            EnsureBound();
        }

        public void Show()
        {
            gameObject.SetActive(true);
            EnsureBound();
            RefreshGallery();
        }

        public void Hide()
        {
            CardTooltipHost.Hide();
            gameObject.SetActive(false);
        }

        public void EnsureBound()
        {
            if (root == null)
            {
                root = transform as RectTransform;
            }

            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            if (root == null)
            {
                return;
            }

            if (content == null)
            {
                content = root.Find("EventGallery/Viewport/Content") as RectTransform;
            }

            if (galleryTitle == null)
            {
                galleryTitle = root.Find("EventGallery/Header")?.GetComponent<Text>();
            }

            if (galleryCount == null)
            {
                galleryCount = root.Find("EventGallery/Count")?.GetComponent<Text>();
            }

            if (content == null || root.Find("EventFilters") == null)
            {
                RebuildAll();
            }

            RebindFilters();
        }

        private void RebuildAll()
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                GameObject child = root.GetChild(i).gameObject;
                child.SetActive(false);
                if (Application.isPlaying)
                {
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }

            tileObjects.Clear();
            filterBindings.Clear();
            Build();
        }

        private void RebindFilters()
        {
            filterBindings.Clear();
            BindExistingFilter("StageAll", () => stageFilter == 0, () => { stageFilter = 0; RefreshGallery(); });
            BindExistingFilter("Stage1", () => stageFilter == 1, () => { stageFilter = 1; RefreshGallery(); });
            BindExistingFilter("Stage2", () => stageFilter == 2, () => { stageFilter = 2; RefreshGallery(); });
            BindExistingFilter("Stage3", () => stageFilter == 3, () => { stageFilter = 3; RefreshGallery(); });

            BindExistingFilter("CatAll", () => categoryFilter == EventCategoryFilter.All, () => { categoryFilter = EventCategoryFilter.All; RefreshGallery(); });
            BindExistingFilter("CatCards", () => categoryFilter == EventCategoryFilter.Cards, () => { categoryFilter = EventCategoryFilter.Cards; RefreshGallery(); });
            BindExistingFilter("CatBuff", () => categoryFilter == EventCategoryFilter.CombatBuff, () => { categoryFilter = EventCategoryFilter.CombatBuff; RefreshGallery(); });
            BindExistingFilter("CatMove", () => categoryFilter == EventCategoryFilter.Movement, () => { categoryFilter = EventCategoryFilter.Movement; RefreshGallery(); });
            BindExistingFilter("CatTrade", () => categoryFilter == EventCategoryFilter.ResourceTrade, () => { categoryFilter = EventCategoryFilter.ResourceTrade; RefreshGallery(); });

            BindExistingFilter("LimAll", () => !limitedCardFilter.HasValue, () => { limitedCardFilter = null; RefreshGallery(); });
            BindExistingFilter("LimYes", () => limitedCardFilter == true, () => { limitedCardFilter = true; RefreshGallery(); });
            BindExistingFilter("LimNo", () => limitedCardFilter == false, () => { limitedCardFilter = false; RefreshGallery(); });
        }

        private void BindExistingFilter(string buttonName, Func<bool> selected, Action onClick)
        {
            Button[] buttons = GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i].gameObject.name != buttonName)
                {
                    continue;
                }

                buttons[i].onClick.RemoveAllListeners();
                buttons[i].onClick.AddListener(() => onClick?.Invoke());
                filterBindings.Add(new FilterBinding
                {
                    Button = buttons[i],
                    Background = buttons[i].GetComponent<Image>(),
                    Selected = selected
                });
                return;
            }
        }

        private void Build()
        {
            BuildFilterPanel();
            BuildGalleryPanel();
        }

        private void BuildFilterPanel()
        {
            RectTransform panel = CreateWhiteCardPanel(
                "EventFilters",
                32f,
                GalleryTop,
                FilterPanelWidth,
                GalleryHeight);

            AddBar(
                panel,
                "HeaderStrip",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(16f, -44f),
                new Vector2(21f, -20f),
                InkBlack);

            AddText(panel, "Header", "事件筛选", 30f, 16f, 220f, 32f,
                22, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            // 1. 出现阶段
            AddSectionLabel(panel, "出现阶段", 58f);
            AddFilterButton(panel, "StageAll", "全部", 18f, 88f, 114f, 34f,
                () => stageFilter == 0,
                () => { stageFilter = 0; RefreshGallery(); });
            AddFilterButton(panel, "Stage1", "阶段 ①", 146f, 88f, 114f, 34f,
                () => stageFilter == 1,
                () => { stageFilter = 1; RefreshGallery(); });
            AddFilterButton(panel, "Stage2", "阶段 ②", 18f, 130f, 114f, 34f,
                () => stageFilter == 2,
                () => { stageFilter = 2; RefreshGallery(); });
            AddFilterButton(panel, "Stage3", "阶段 ③", 146f, 130f, 114f, 34f,
                () => stageFilter == 3,
                () => { stageFilter = 3; RefreshGallery(); });

            // 2. 效果类型
            AddDivider(panel, 182f);
            AddSectionLabel(panel, "效果类型", 200f);
            AddFilterButton(panel, "CatAll", "全部", 18f, 230f, 242f, 34f,
                () => categoryFilter == EventCategoryFilter.All,
                () => { categoryFilter = EventCategoryFilter.All; RefreshGallery(); });
            AddFilterButton(panel, "CatCards", "获得珍宝", 18f, 272f, 242f, 34f,
                () => categoryFilter == EventCategoryFilter.Cards,
                () => { categoryFilter = EventCategoryFilter.Cards; RefreshGallery(); });
            AddFilterButton(panel, "CatBuff", "战斗增益", 18f, 314f, 242f, 34f,
                () => categoryFilter == EventCategoryFilter.CombatBuff,
                () => { categoryFilter = EventCategoryFilter.CombatBuff; RefreshGallery(); });
            AddFilterButton(panel, "CatMove", "地图传送", 18f, 356f, 242f, 34f,
                () => categoryFilter == EventCategoryFilter.Movement,
                () => { categoryFilter = EventCategoryFilter.Movement; RefreshGallery(); });
            AddFilterButton(panel, "CatTrade", "资源交换", 18f, 398f, 242f, 34f,
                () => categoryFilter == EventCategoryFilter.ResourceTrade,
                () => { categoryFilter = EventCategoryFilter.ResourceTrade; RefreshGallery(); });

            // 3. 限定珍宝
            AddDivider(panel, 452f);
            AddSectionLabel(panel, "限定珍宝", 470f);
            AddFilterButton(panel, "LimAll", "全部", 18f, 500f, 242f, 34f,
                () => !limitedCardFilter.HasValue,
                () => { limitedCardFilter = null; RefreshGallery(); });
            AddFilterButton(panel, "LimYes", "含事件限定牌", 18f, 542f, 242f, 34f,
                () => limitedCardFilter == true,
                () => { limitedCardFilter = true; RefreshGallery(); });
            AddFilterButton(panel, "LimNo", "无限定牌", 18f, 584f, 242f, 34f,
                () => limitedCardFilter == false,
                () => { limitedCardFilter = false; RefreshGallery(); });

            AddDivider(panel, GalleryHeight - 102f);
            AddText(panel, "Legend",
                "事件按当前对局阶段从对应事件池抽取。\n悬停卡片底部的限定珍宝标签可查看完整珍宝设计效果。",
                18f,
                GalleryHeight - 88f,
                244f,
                72f,
                13,
                FontStyle.Normal,
                TextAnchor.UpperLeft,
                MutedText);
        }

        private void BuildGalleryPanel()
        {
            RectTransform panel = CreateWhiteCardPanel(
                "EventGallery",
                GalleryLeft,
                GalleryTop,
                1556f,
                GalleryHeight);

            AddBar(
                panel,
                "HeaderStrip",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -44f),
                new Vector2(23f, -20f),
                Stage3Accent);

            galleryTitle = AddText(panel, "Header", "全部事件", 32f, 16f, 760f, 32f,
                22, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            galleryCount = AddText(panel, "Count", string.Empty, 32f, 48f, 1020f, 22f,
                14, FontStyle.Normal, TextAnchor.MiddleLeft, BodyInk);

            AddDivider(panel, 78f);

            RectTransform viewport = CreateRect("Viewport", panel);
            viewport.anchorMin = new Vector2(0f, 0f);
            viewport.anchorMax = new Vector2(1f, 1f);
            viewport.offsetMin = new Vector2(16f, 16f);
            viewport.offsetMax = new Vector2(-32f, -88f);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image viewportImage = viewport.gameObject.AddComponent<Image>();
            viewportImage.color = ViewportSurface;
            Outline vpOutline = viewport.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            vpOutline.effectColor = DividerGray;
            vpOutline.effectDistance = new Vector2(1f, -1f);

            content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            GridLayoutGroup grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(14, 14, 14, 14);
            grid.spacing = new Vector2(16f, 16f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = GridColumns;
            grid.cellSize = new Vector2(732f, 376f);
            grid.childAlignment = TextAnchor.UpperLeft;

            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Scrollbar scrollbar = BuildVerticalScrollbar(panel);

            ScrollRect scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        public void RefreshGallery()
        {
            if (content == null)
            {
                return;
            }

            for (int i = 0; i < tileObjects.Count; i++)
            {
                if (tileObjects[i] != null)
                {
                    tileObjects[i].SetActive(false);
                    if (Application.isPlaying)
                    {
                        tileObjects[i].transform.SetParent(null, false);
                        Destroy(tileObjects[i]);
                    }
                    else
                    {
                        DestroyImmediate(tileObjects[i]);
                    }
                }
            }

            tileObjects.Clear();

            // 防御性清理可能残留的旧事件卡片节点
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                Transform child = content.GetChild(i);
                if (!child.name.StartsWith("Event_", StringComparison.Ordinal))
                {
                    continue;
                }

                child.gameObject.SetActive(false);
                if (Application.isPlaying)
                {
                    child.SetParent(null, false);
                    Destroy(child.gameObject);
                }
                else
                {
                    DestroyImmediate(child.gameObject);
                }
            }

            IReadOnlyList<MatchEventDefinition> events = EventCatalogMetadata.Filter(
                stageFilter,
                categoryFilter,
                limitedCardFilter);

            galleryTitle.text = BuildFilterTitle();
            galleryCount.text = string.Concat(
                events.Count,
                " / ",
                EventCatalogMetadata.All.Count,
                " 个事件 · 悬停底部关联珍宝可查看完整珍宝效果");

            for (int i = 0; i < events.Count; i++)
            {
                BuildEventTile(events[i]);
            }

            RefreshFilterColors();
        }

        private void BuildEventTile(MatchEventDefinition ev)
        {
            int primaryStage = EventCatalogMetadata.PrimaryStageNumber(ev);
            Color stageColor = StageColorOf(primaryStage);
            IReadOnlyList<CardDefinition> linkedCards = EventCatalogMetadata.LinkedCardsOf(ev);

            RectTransform tile = CreateRect("Event_" + ev.Id, content);
            AvgUiTheme.ApplyWhiteCardStyle(tile.gameObject, PanelWhite, raycastTarget: true);
            Shadow shadow = tile.GetComponent<Shadow>();
            if (shadow != null)
            {
                shadow.effectDistance = new Vector2(4f, -5f);
            }

            // 左侧 6px 阶段色带
            AddBar(
                tile,
                "Edge",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, 0f),
                stageColor);

            // 标题行：10x10 色块 + 事件名 + 阶段角标 + 限定牌角标
            AddBar(
                tile,
                "Swatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -32f),
                new Vector2(28f, -22f),
                stageColor);

            AddText(tile, "Title", ev.Title, 36f, 12f, 380f, 30f,
                22, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            string stageText = EventCatalogMetadata.StageLabel(ev);
            AddBar(
                tile,
                "StageBadge",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-128f, -38f),
                new Vector2(-16f, -14f),
                stageColor);
            AddText(tile, "StageLabel", stageText, 604f, 14f, 112f, 24f,
                13, FontStyle.Bold, TextAnchor.MiddleCenter, PanelWhite);

            if (linkedCards.Count > 0)
            {
                AddBar(
                    tile,
                    "LimitedBadge",
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-232f, -38f),
                    new Vector2(-136f, -14f),
                    LimitedBadgeBg);
                AddText(tile, "LimitedLabel", "含限定珍宝", 500f, 14f, 96f, 24f,
                    12, FontStyle.Bold, TextAnchor.MiddleCenter, LimitedBadgeInk);
            }

            AddText(tile, "Description", ev.Description, 18f, 46f, 696f, 38f,
                14, FontStyle.Normal, TextAnchor.UpperLeft, BodyInk);

            AddBar(
                tile,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(18f, -88f),
                new Vector2(-16f, -87f),
                DividerGray);

            // 选项列表（每个选项独立白灰底子卡片）
            float optionTop = 96f;
            float optionHeight = ev.Options.Count >= 3 ? 66f : 86f;
            float optionGap = 8f;
            for (int i = 0; i < ev.Options.Count; i++)
            {
                MatchEventOption opt = ev.Options[i];
                BuildOptionRow(tile, i, opt, optionTop + i * (optionHeight + optionGap), optionHeight, stageColor);
            }

            // 底部关联事件限定珍宝条（支持悬停弹出 CardTooltip）
            if (linkedCards.Count > 0)
            {
                float footerTop = 324f;
                AddBar(
                    tile,
                    "FooterDivider",
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(18f, -footerTop + 6f),
                    new Vector2(-16f, -footerTop + 7f),
                    DividerGray);

                AddText(tile, "LinkedHeader", "关联限定珍宝（悬停查看）：", 18f, footerTop, 196f, 36f,
                    13, FontStyle.Bold, TextAnchor.MiddleLeft, MutedText);

                RectTransform canvasRect = CardTooltipHost.CanvasRect(root);
                float chipX = 216f;
                for (int i = 0; i < linkedCards.Count; i++)
                {
                    CardDefinition card = linkedCards[i];
                    float chipWidth = Mathf.Clamp(card.DisplayName.Length * 18f + 56f, 128f, 210f);
                    BuildLinkedCardChip(tile, card, chipX, footerTop + 2f, chipWidth, 32f, canvasRect);
                    chipX += chipWidth + 10f;
                }
            }

            tileObjects.Add(tile.gameObject);
        }

        private void BuildOptionRow(
            RectTransform parent,
            int index,
            MatchEventOption option,
            float top,
            float height,
            Color accentColor)
        {
            RectTransform row = CreateRect("Option_" + index, parent);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.offsetMin = new Vector2(18f, -(top + height));
            row.offsetMax = new Vector2(-16f, -top);

            Image bg = row.gameObject.AddComponent<Image>();
            bg.color = ViewportSurface;
            bg.raycastTarget = false;

            Outline outline = row.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = DividerGray;
            outline.effectDistance = new Vector2(1f, -1f);

            AddBar(
                row,
                "OptStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(4f, 0f),
                accentColor);

            AddText(
                row,
                "OptLabel",
                $"选项 {index + 1} · {option.Label}",
                12f,
                4f,
                460f,
                22f,
                14,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                InkBlack);

            string costText = EventCatalogMetadata.FormatOptionCost(option);
            bool isFree = costText == "免费";
            AddBar(
                row,
                "CostBg",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-118f, -26f),
                new Vector2(-8f, -4f),
                isFree ? FreeCostBg : PaidCostBg);
            Text costLabel = AddText(
                row,
                "Cost",
                costText,
                0f,
                4f,
                110f,
                22f,
                12,
                FontStyle.Bold,
                TextAnchor.MiddleCenter,
                isFree ? FreeCostInk : PaidCostInk);
            costLabel.rectTransform.anchorMin = new Vector2(1f, 1f);
            costLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            costLabel.rectTransform.pivot = new Vector2(1f, 1f);
            costLabel.rectTransform.anchoredPosition = new Vector2(-8f, -4f);

            string effectSummary = EventCatalogMetadata.FormatOptionEffect(option);
            Text effText = AddText(
                row,
                "Effect",
                CardTooltipText.Colorize(effectSummary),
                12f,
                26f,
                674f,
                height - 30f,
                13,
                FontStyle.Normal,
                TextAnchor.UpperLeft,
                BodyInk);
            effText.supportRichText = true;
        }

        private void BuildLinkedCardChip(
            RectTransform parent,
            CardDefinition card,
            float left,
            float top,
            float width,
            float height,
            RectTransform canvasRect)
        {
            RectTransform chip = CreateRect("LinkedCard_" + card.Id, parent);
            chip.anchorMin = new Vector2(0f, 1f);
            chip.anchorMax = new Vector2(0f, 1f);
            chip.pivot = new Vector2(0f, 1f);
            chip.anchoredPosition = new Vector2(left, -top);
            chip.sizeDelta = new Vector2(width, height);

            Image bg = chip.gameObject.AddComponent<Image>();
            bg.color = LimitedBadgeBg;
            bg.raycastTarget = true;

            Outline outline = chip.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            AddBar(
                chip,
                "TierEdge",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(4f, 0f),
                CardRowRenderer.FrameColor(card.SlotSize));

            AddText(
                chip,
                "Name",
                $"{card.DisplayName} ({card.SlotSize}c)",
                10f,
                0f,
                width - 14f,
                height,
                13,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                InkBlack);

            if (canvasRect != null)
            {
                CardHoverTargetSceneView hover = chip.gameObject.AddComponent<CardHoverTargetSceneView>();
                hover.Bind(card, canvasRect, font, false);
            }
        }

        private string BuildFilterTitle()
        {
            List<string> parts = new List<string>(3)
            {
                stageFilter <= 0 ? "全部阶段" : "阶段 " + (stageFilter == 1 ? "①" : stageFilter == 2 ? "②" : "③"),
                categoryFilter == EventCategoryFilter.All ? "全部类型" : EventCatalogMetadata.CategoryLabel(categoryFilter),
                !limitedCardFilter.HasValue ? "全部事件" : (limitedCardFilter.Value ? "含事件限定牌" : "无限定牌")
            };
            return string.Join(" · ", parts);
        }

        private void AddFilterButton(
            Transform parent,
            string name,
            string label,
            float left,
            float top,
            float width,
            float height,
            Func<bool> selected,
            Action onClick)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);

            Image background = rect.gameObject.AddComponent<Image>();
            background.color = SecondaryButtonBg;

            Outline outline = rect.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(() => onClick?.Invoke());

            AddText(rect, "Label", label, 0f, 0f, width, height,
                15, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);

            filterBindings.Add(new FilterBinding
            {
                Button = button,
                Background = background,
                Selected = selected
            });
        }

        private void RefreshFilterColors()
        {
            for (int i = 0; i < filterBindings.Count; i++)
            {
                FilterBinding binding = filterBindings[i];
                if (binding == null || binding.Button == null) continue;

                bool selected = binding.Selected();
                Color baseColor = selected ? TacticalYellow : SecondaryButtonBg;
                Color hoverColor = selected ? TacticalYellowHover : SecondaryButtonHover;

                if (binding.Background != null)
                {
                    binding.Background.color = baseColor;
                }

                ColorBlock colors = binding.Button.colors;
                colors.normalColor = baseColor;
                colors.highlightedColor = hoverColor;
                colors.selectedColor = hoverColor;
                colors.pressedColor = TacticalYellow;
                binding.Button.colors = colors;
            }
        }

        private static Color StageColorOf(int stageNumber)
        {
            switch (stageNumber)
            {
                case 2:
                    return Stage2Accent;
                case 3:
                    return Stage3Accent;
                default:
                    return Stage1Accent;
            }
        }

        private RectTransform CreateWhiteCardPanel(string name, float left, float top, float width, float height)
        {
            RectTransform panel = CreateRect(name, root);
            panel.anchorMin = new Vector2(0f, 1f);
            panel.anchorMax = new Vector2(0f, 1f);
            panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(left, -top);
            panel.sizeDelta = new Vector2(width, height);

            AvgUiTheme.ApplyWhiteCardStyle(panel.gameObject, PanelWhite, raycastTarget: true);
            Shadow shadow = panel.GetComponent<Shadow>();
            if (shadow != null)
            {
                shadow.effectDistance = new Vector2(6f, -8f);
            }

            return panel;
        }

        private static Scrollbar BuildVerticalScrollbar(RectTransform panel)
        {
            RectTransform trackRect = CreateRect("Scrollbar", panel);
            trackRect.anchorMin = new Vector2(1f, 0f);
            trackRect.anchorMax = new Vector2(1f, 1f);
            trackRect.offsetMin = new Vector2(-22f, 16f);
            trackRect.offsetMax = new Vector2(-12f, -88f);
            trackRect.gameObject.AddComponent<Image>().color = AvgUiTheme.TrackGray;

            RectTransform slidingArea = CreateRect("SlidingArea", trackRect);
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.offsetMin = Vector2.zero;
            slidingArea.offsetMax = Vector2.zero;

            RectTransform handleRect = CreateRect("Handle", slidingArea);
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.offsetMin = Vector2.zero;
            handleRect.offsetMax = Vector2.zero;
            Image handleImage = handleRect.gameObject.AddComponent<Image>();
            handleImage.color = InkBlack;

            Scrollbar scrollbar = trackRect.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRect;
            scrollbar.targetGraphic = handleImage;
            return scrollbar;
        }

        private void AddSectionLabel(Transform parent, string label, float top)
        {
            AddText(parent, "Section_" + label, label, 18f, top, 220f, 24f,
                15, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
        }

        private void AddDivider(Transform parent, float top)
        {
            AddBar(
                parent,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(16f, -top),
                new Vector2(-16f, -top + 1f),
                DividerGray);
        }

        private Text AddText(
            Transform parent,
            string name,
            string contentText,
            float left,
            float top,
            float width,
            float height,
            int size,
            FontStyle style,
            TextAnchor alignment,
            Color color)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);

            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.text = contentText;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.color = color;
            return text;
        }

        private void AddBar(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            Color color)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
