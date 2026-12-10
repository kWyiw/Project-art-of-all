using System;
using System.Collections.Generic;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 可筛选的珍宝图鉴界面（对齐 Map2 白底、2px 墨黑描边、浅阴影与白底高对比度关键字规范）。
    /// 供主菜单「珍宝图鉴」与棋盘内开发者图鉴共用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CardCodexView : MonoBehaviour
    {
        private const float TopHeaderHeight = 40f;
        private const float FilterPanelWidth = 280f;
        private const float GalleryLeft = 332f;
        private const float GalleryTop = 132f;
        private const float GalleryHeight = 884f;
        private const float SimGalleryTop = 186f;
        private const float SimGalleryHeight = 708f;
        private const int GridColumns = 3;

        private static readonly Color ScreenBackdrop = AvgUiTheme.BackdropGray;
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
        private static readonly Color NormalAcqInk = new Color(0.00f, 0.45f, 0.72f, 1f);
        private static readonly Color EventAcqInk = new Color(0.70f, 0.44f, 0.02f, 1f);
        private static readonly Color UpgradeAcqInk = new Color(0.08f, 0.50f, 0.34f, 1f);
        private static readonly Color EventBadgeBg = new Color(1f, 0.95f, 0.80f, 1f);
        private static readonly Color UpgradeBadgeBg = new Color(0.88f, 0.96f, 0.91f, 1f);
        private static readonly Color NormalBadgeBg = new Color(0.89f, 0.95f, 0.99f, 1f);

        private readonly List<GameObject> tileObjects = new List<GameObject>();
        private readonly List<FilterBinding> filterBindings = new List<FilterBinding>();

        private enum CodexPage
        {
            Hub = 0,
            Treasure = 1,
            Event = 2
        }

        [SerializeField] private Font font;
        [SerializeField] private RectTransform root;
        [SerializeField] private RectTransform content;
        [SerializeField] private Text galleryTitle;
        [SerializeField] private Text galleryCount;
        private Text headerTagText;
        private Text titleText;
        private Text subtitleText;
        private GameObject codexHub;
        private EventCodexSection eventSection;
        private RectTransform filterPanel;
        private RectTransform galleryPanel;
        private RectTransform galleryViewport;
        private Text emptyGalleryLabel;
        private GameObject filterLegend;
        private GameObject filterLegendDivider;
        private GameObject subtitleObject;
        private GameObject topRuleObject;
        private Button backToHubButton;
        private Button combatSimButton;
        private Button closeButton;
        private CodexCombatSimController combatSim;
        private CodexPage currentPage = CodexPage.Hub;
        private bool combatSimMode;
        private float currentPanelTop = GalleryTop;
        private float currentPanelHeight = GalleryHeight;
        private int sizeFilter;
        private CardTag tagFilter = CardTag.None;
        private CardUnlockKind? acquisitionFilter;
        private bool upgradedOnly;
        private Func<CardDefinition, string> acquireHandler;
        private string closeLabel = "返回主页面";
        private bool closeOnEscape = true;

        private bool CanUseCombatSim =>
#if UNITY_EDITOR
            Application.isEditor && acquireHandler == null && currentPage == CodexPage.Treasure;
#else
            false;
#endif

        private sealed class FilterBinding
        {
            public Button Button;
            public Image Background;
            public Func<bool> Selected;
        }

        public bool IsOpen => gameObject.activeSelf;

        private void Awake()
        {
            Bind();
        }

        public static CardCodexView Create(RectTransform canvas, Font font)
        {
            GameObject rootObject = new GameObject(
                "CardCodex",
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(canvas, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image background = rootObject.GetComponent<Image>();
            background.color = ScreenBackdrop;
            background.raycastTarget = true;

            rootObject.SetActive(false);
            CardCodexView view = rootObject.AddComponent<CardCodexView>();
            view.font = font;
            view.root = rect;
            view.Build();
            return view;
        }

        private void Update()
        {
            if (closeOnEscape && Input.GetKeyDown(KeyCode.Escape))
            {
                if (combatSimMode)
                {
                    ExitCombatSimMode(immediate: false);
                }
                else if (currentPage != CodexPage.Hub && acquireHandler == null)
                {
                    SwitchPage(CodexPage.Hub);
                }
                else
                {
                    Hide();
                }
            }

            TickPickerGeometry();
        }

        private void TickPickerGeometry()
        {
            if (filterPanel == null || galleryPanel == null)
            {
                return;
            }

            float targetTop = combatSimMode ? SimGalleryTop : GalleryTop;
            float targetHeight = combatSimMode ? SimGalleryHeight : GalleryHeight;
            if (Mathf.Abs(currentPanelTop - targetTop) < 0.4f &&
                Mathf.Abs(currentPanelHeight - targetHeight) < 0.4f)
            {
                if (!Mathf.Approximately(currentPanelTop, targetTop) ||
                    !Mathf.Approximately(currentPanelHeight, targetHeight))
                {
                    currentPanelTop = targetTop;
                    currentPanelHeight = targetHeight;
                    ApplyPickerGeometry(currentPanelTop, currentPanelHeight);
                }

                return;
            }

            float factor = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            currentPanelTop = Mathf.Lerp(currentPanelTop, targetTop, factor);
            currentPanelHeight = Mathf.Lerp(currentPanelHeight, targetHeight, factor);
            ApplyPickerGeometry(currentPanelTop, currentPanelHeight);
        }

        private void ApplyPickerGeometry(float top, float height)
        {
            if (filterPanel != null)
            {
                filterPanel.anchoredPosition = new Vector2(32f, -top);
                filterPanel.sizeDelta = new Vector2(FilterPanelWidth, height);
            }

            if (galleryPanel != null)
            {
                galleryPanel.anchoredPosition = new Vector2(GalleryLeft, -top);
                galleryPanel.sizeDelta = new Vector2(1556f, height);
            }
        }

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            combatSimMode = false;
            currentPanelTop = GalleryTop;
            currentPanelHeight = GalleryHeight;
            Bind();
            ApplyPickerGeometry(currentPanelTop, currentPanelHeight);
            SwitchPage(acquireHandler != null ? CodexPage.Treasure : CodexPage.Hub);
        }

        /// <summary>
        /// 棋盘内开发者图鉴：每张牌出现「获得」按钮，并回调内核发牌。
        /// </summary>
        public void ConfigureDeveloper(
            bool enabled,
            Func<CardDefinition, string> onAcquire)
        {
            acquireHandler = enabled ? onAcquire : null;
            closeLabel = enabled ? "返回游戏" : "返回主页面";
            closeOnEscape = !enabled;
            if (enabled && combatSimMode)
            {
                ExitCombatSimMode(immediate: true);
            }
            if (IsOpen)
            {
                Bind();
                RefreshGallery();
            }
        }

        public void Hide()
        {
            if (combatSimMode || (combatSim != null && combatSim.IsSimOpen))
            {
                ExitCombatSimMode(immediate: true);
            }

            CardTooltipHost.Hide();
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Baked UnityEvent lambdas are not serialized. Rebuild every button callback when the
        /// scene loads and again when the view opens, matching GameSettingsPanel / CombatLabView.
        /// </summary>
        public void Bind()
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

            if (root.Find("HeaderBar") == null ||
                root.Find("CodexHub") == null ||
                root.Find("BackToHub") == null ||
                FindButton("TypeUpgraded") == null ||
                FindButton("Type_" + CardTag.Vehicle) == null ||
                FindButton("Type_" + CardTag.Apparel) == null ||
                (Application.isEditor && root.Find("CombatSim") == null))
            {
                RebuildHierarchyForMap2Style();
            }

            CacheSceneReferences();

            filterBindings.Clear();
            BindButton("Close", HandleCloseButtonClicked);
            BindButton("CombatSim", HandleCombatSimButtonClicked);
            BindButton("BackToHub", () => SwitchPage(CodexPage.Hub));
            BindButton("HubTreasure", () => SwitchPage(CodexPage.Treasure));
            BindButton("HubEvent", () => SwitchPage(CodexPage.Event));
            SyncHeaderButtons();

            BindFilterButton("SizeAll", "全部", () => sizeFilter == 0, () =>
            {
                sizeFilter = 0;
                RefreshGallery();
            });
            BindFilterButton(
                "Size1",
                "1c",
                () => sizeFilter == 1,
                () => { sizeFilter = 1; RefreshGallery(); });
            BindFilterButton(
                "Size2",
                "2c",
                () => sizeFilter == 2,
                () => { sizeFilter = 2; RefreshGallery(); });
            BindFilterButton(
                "Size3",
                "3c",
                () => sizeFilter == 3,
                () => { sizeFilter = 3; RefreshGallery(); });

            BindFilterButton(
                "TypeAll",
                "全部",
                () => tagFilter == CardTag.None,
                () => { tagFilter = CardTag.None; RefreshGallery(); });
            BindFilterButton(
                "TypeUpgraded",
                "✦ 强化",
                () => upgradedOnly,
                () =>
                {
                    upgradedOnly = !upgradedOnly;
                    if (upgradedOnly &&
                        (acquisitionFilter == CardUnlockKind.Normal ||
                         acquisitionFilter == CardUnlockKind.EventLimited))
                    {
                        acquisitionFilter = null;
                    }
                    else if (!upgradedOnly && acquisitionFilter == CardUnlockKind.FusionUpgrade)
                    {
                        acquisitionFilter = null;
                    }
                    RefreshGallery();
                });
            foreach (CardTag tag in CardCatalogMetadata.TypeFilters)
            {
                CardTag captured = tag;
                BindFilterButton(
                    "Type_" + captured,
                    CardText.TagName(captured),
                    () => tagFilter == captured,
                    () => { tagFilter = captured; RefreshGallery(); });
            }

            BindFilterButton(
                "AcqAll",
                "全部",
                () => !acquisitionFilter.HasValue,
                () => { acquisitionFilter = null; RefreshGallery(); });
            BindFilterButton(
                "AcqNormal",
                "正常获得",
                () => acquisitionFilter == CardUnlockKind.Normal,
                () => { acquisitionFilter = CardUnlockKind.Normal; upgradedOnly = false; RefreshGallery(); });
            BindFilterButton(
                "AcqEvent",
                "事件限定",
                () => acquisitionFilter == CardUnlockKind.EventLimited,
                () => { acquisitionFilter = CardUnlockKind.EventLimited; upgradedOnly = false; RefreshGallery(); });
            BindFilterButton(
                "AcqUpgrade",
                "融合升级",
                () => acquisitionFilter == CardUnlockKind.FusionUpgrade,
                () => { acquisitionFilter = CardUnlockKind.FusionUpgrade; upgradedOnly = true; RefreshGallery(); });

            ApplyFilterSidebarLayout();
        }

        private void BindButton(string name, Action action)
        {
            Button button = FindButton(name);
            if (button == null)
            {
                return;
            }

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action?.Invoke());
        }

        private void BindFilterButton(
            string name,
            string label,
            Func<bool> selected,
            Action action)
        {
            Button button = FindButton(name);
            if (button == null)
            {
                return;
            }

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action?.Invoke());

            Text labelText = button.GetComponentInChildren<Text>(true);
            if (labelText != null)
            {
                labelText.text = label;
                labelText.font = font;
                labelText.color = InkBlack;
            }

            filterBindings.Add(new FilterBinding
            {
                Button = button,
                Background = button.GetComponent<Image>(),
                Selected = selected
            });
        }

        private Button FindButton(string name)
        {
            Button[] buttons = GetComponentsInChildren<Button>(true);
            for (int index = 0; index < buttons.Length; index++)
            {
                if (buttons[index].gameObject.name == name)
                {
                    return buttons[index];
                }
            }

            return null;
        }

        private void SetButtonLabel(string name, string label)
        {
            Button button = FindButton(name);
            Text text = button == null ? null : button.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = label;
                text.font = font;
                text.color = InkBlack;
            }
        }

        private void RebuildHierarchyForMap2Style()
        {
            for (int index = root.childCount - 1; index >= 0; index--)
            {
                GameObject child = root.GetChild(index).gameObject;
                child.SetActive(false);
                if (Application.isPlaying)
                {
                    // 立即脱离父节点，避免同帧后续 Bind() 的 GetComponentsInChildren 抓到待销毁旧按钮
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }

            filterBindings.Clear();
            tileObjects.Clear();
            Image bg = root.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = ScreenBackdrop;
                bg.raycastTarget = true;
            }

            Build();
        }

        private void Build()
        {
            // 顶部工业风黑色标头条，对齐 Map2 弹窗顶栏规范
            AddBar(
                root,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -TopHeaderHeight),
                Vector2.zero,
                InkBlack);

            Font timesFont = DynamicFontGuard.GetSerifFont();
            Text headerTag = AddText(
                root,
                "HeaderTag",
                "CATALOG // CARD CODEX",
                36f,
                0f,
                380f,
                TopHeaderHeight,
                15,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                PanelWhite);
            if (timesFont != null)
            {
                headerTag.font = timesFont;
            }
            headerTagText = headerTag;

            AddText(
                root,
                "ArchiveTag",
                "ARCHIVE",
                1720f,
                0f,
                160f,
                TopHeaderHeight,
                12,
                FontStyle.Bold,
                TextAnchor.MiddleRight,
                TacticalYellow);

            AddBar(
                root,
                "TitleAccentStrip",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(36f, -92f),
                new Vector2(42f, -54f),
                TacticalYellow);

            titleText = AddText(root, "Title", "图鉴", 54f, 48f, 620f, 44f,
                32, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            subtitleText = AddText(root, "Subtitle",
                "选择要查阅的图鉴分类：珍宝图鉴或事件图鉴。",
                56f, 90f, 1280f, 24f,
                15, FontStyle.Normal, TextAnchor.MiddleLeft, BodyInk);
            subtitleObject = subtitleText.gameObject;

            backToHubButton = CreateMap2Button(
                root,
                "BackToHub",
                "← 切换图鉴",
                220f,
                52f,
                132f,
                36f,
                SecondaryButtonBg,
                () => SwitchPage(CodexPage.Hub));
            backToHubButton.gameObject.SetActive(false);

            AddBar(
                root,
                "TopRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -122f),
                new Vector2(-32f, -120f),
                DividerGray);
            topRuleObject = root.Find("TopRule")?.gameObject;

            combatSimButton = CreateMap2Button(
                root,
                "CombatSim",
                "战斗模拟",
                -244f,
                54f,
                196f,
                48f,
                TacticalYellow,
                HandleCombatSimButtonClicked);
            AddSoftShadow(combatSimButton.gameObject, new Vector2(4f, -5f));
            combatSimButton.gameObject.SetActive(CanUseCombatSim);

            closeButton = CreateMap2Button(
                root,
                "Close",
                closeLabel,
                -32f,
                54f,
                196f,
                48f,
                PanelWhite,
                HandleCloseButtonClicked);
            AddSoftShadow(closeButton.gameObject, new Vector2(4f, -5f));

            BuildCodexHub();
            BuildFilterPanel();
            BuildGalleryPanel();
            eventSection = EventCodexSection.Create(root, font);
        }

        private void BuildCodexHub()
        {
            RectTransform hub = CreateRect("CodexHub", root);
            hub.anchorMin = Vector2.zero;
            hub.anchorMax = Vector2.one;
            hub.offsetMin = Vector2.zero;
            hub.offsetMax = Vector2.zero;
            codexHub = hub.gameObject;

            // 左侧大按钮：珍宝图鉴
            BuildHubBigButton(
                hub,
                "HubTreasure",
                left: 48f,
                top: 148f,
                width: 896f,
                height: 848f,
                accentColor: TacticalYellow,
                codeTag: "01 // TREASURE ARCHIVE",
                bigLabel: "珍宝",
                subLabel: "珍宝图鉴",
                statText: $"共 {CardCatalogMetadata.All.Count} 张珍宝 · 覆盖 1c / 2c / 3c 与融合升级",
                description: "按尺寸、类型与获取方式筛选，悬停查看全部珍宝的完整设计稿效果与属性词条。",
                ctaLabel: "进入珍宝图鉴  →",
                onClick: () => SwitchPage(CodexPage.Treasure));

            // 右侧大按钮：事件图鉴
            BuildHubBigButton(
                hub,
                "HubEvent",
                left: 976f,
                top: 148f,
                width: 896f,
                height: 848f,
                accentColor: new Color(0.80f, 0.20f, 0.20f, 1f),
                codeTag: "02 // EVENT ARCHIVE",
                bigLabel: "事件",
                subLabel: "事件图鉴",
                statText: $"共 {EventCatalogMetadata.All.Count} 个事件 · 覆盖阶段 ① / ② / ③",
                description: "按出现阶段、效果类型与限定珍宝筛选，查看所有事件选项、费用与关联限定珍宝。",
                ctaLabel: "进入事件图鉴  →",
                onClick: () => SwitchPage(CodexPage.Event));
        }

        private void BuildHubBigButton(
            RectTransform parent,
            string name,
            float left,
            float top,
            float width,
            float height,
            Color accentColor,
            string codeTag,
            string bigLabel,
            string subLabel,
            string statText,
            string description,
            string ctaLabel,
            Action onClick)
        {
            RectTransform card = CreateRect(name, parent);
            card.anchorMin = new Vector2(0f, 1f);
            card.anchorMax = new Vector2(0f, 1f);
            card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = new Vector2(left, -top);
            card.sizeDelta = new Vector2(width, height);

            AvgUiTheme.ApplyWhiteCardStyle(card.gameObject, PanelWhite, raycastTarget: true);
            Shadow shadow = card.GetComponent<Shadow>();
            if (shadow != null)
            {
                shadow.effectDistance = new Vector2(8f, -10f);
            }

            Image bg = card.GetComponent<Image>();
            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            ColorBlock colors = button.colors;
            colors.normalColor = PanelWhite;
            colors.highlightedColor = new Color(0.965f, 0.972f, 0.985f, 1f);
            colors.pressedColor = new Color(0.92f, 0.94f, 0.96f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick?.Invoke());

            // 顶部 10px 工业风强调条 + 左侧 8px 竖条
            AddBar(card, "TopAccent", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -10f), Vector2.zero, accentColor);
            AddBar(card, "LeftAccent", new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(8f, 0f), accentColor);

            // 英文编号标签
            Font timesFont = DynamicFontGuard.GetSerifFont();
            Text code = AddText(card, "CodeTag", codeTag, 48f, 44f, 640f, 28f,
                16, FontStyle.Bold, TextAnchor.MiddleLeft, MutedText);
            if (timesFont != null)
            {
                code.font = timesFont;
            }

            // 超大主标题（珍宝 / 事件）
            AddText(card, "BigLabel", bigLabel, 48f, 118f, 780f, 110f,
                76, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            // 副标题与装饰色块
            AddBar(card, "SubSwatch", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(48f, -262f), new Vector2(64f, -246f), accentColor);
            AddText(card, "SubLabel", subLabel, 76f, 236f, 600f, 36f,
                24, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            // 分隔线
            AddBar(card, "Divider", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(48f, -298f), new Vector2(-48f, -296f), DividerGray);

            // 统计徽章条
            AddBar(card, "StatBg", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(48f, -384f), new Vector2(-48f, -326f), ViewportSurface);
            AddText(card, "StatText", statText, 68f, 332f, width - 136f, 46f,
                18, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            // 描述文案
            AddText(card, "Desc", description, 48f, 418f, width - 96f, 120f,
                18, FontStyle.Normal, TextAnchor.UpperLeft, BodyInk);

            // 右下角进入指示条
            RectTransform cta = CreateRect("CtaPill", card);
            cta.anchorMin = new Vector2(1f, 0f);
            cta.anchorMax = new Vector2(1f, 0f);
            cta.pivot = new Vector2(1f, 0f);
            cta.anchoredPosition = new Vector2(-48f, 44f);
            cta.sizeDelta = new Vector2(248f, 56f);
            cta.gameObject.AddComponent<Image>().color = InkBlack;
            Text ctaText = AddText(cta, "Label", ctaLabel, 0f, 0f, 248f, 56f,
                18, FontStyle.Bold, TextAnchor.MiddleCenter,
                accentColor == TacticalYellow ? TacticalYellow : PanelWhite);
            ctaText.rectTransform.anchorMin = Vector2.zero;
            ctaText.rectTransform.anchorMax = Vector2.one;
            ctaText.rectTransform.offsetMin = Vector2.zero;
            ctaText.rectTransform.offsetMax = Vector2.zero;
        }

        private void SwitchPage(CodexPage page)
        {
            if (combatSimMode)
            {
                ExitCombatSimMode(immediate: true);
            }

            CardTooltipHost.Hide();
            currentPage = page;

            bool isHub = page == CodexPage.Hub;
            bool isTreasure = page == CodexPage.Treasure;
            bool isEvent = page == CodexPage.Event;

            if (codexHub != null) codexHub.SetActive(isHub);
            SetPickerPanelsVisible(isTreasure);
            if (eventSection == null && isEvent)
            {
                eventSection = EventCodexSection.Create(root, font);
            }

            if (eventSection != null)
            {
                if (isEvent) eventSection.Show();
                else eventSection.Hide();
            }

            if (headerTagText != null)
            {
                headerTagText.text = isHub
                    ? "CATALOG // CODEX HUB"
                    : (isEvent ? "CATALOG // EVENT CODEX" : "CATALOG // CARD CODEX");
            }

            if (titleText != null)
            {
                titleText.text = isHub ? "图鉴" : (isEvent ? "事件图鉴" : "珍宝图鉴");
            }

            if (subtitleText != null)
            {
                subtitleText.text = isHub
                    ? "选择要查阅的图鉴分类：珍宝图鉴或事件图鉴。"
                    : (isEvent
                        ? "按出现阶段、效果类型与限定珍宝筛选；悬停关联珍宝查看完整设计稿效果。"
                        : "按尺寸、类型与获取方式筛选；点击任意珍宝查看完整设计稿效果。");
            }

            if (subtitleObject != null) subtitleObject.SetActive(true);
            if (topRuleObject != null) topRuleObject.SetActive(true);

            SyncHeaderButtons();

            if (isTreasure)
            {
                RefreshGallery();
                FocusFirstFilter();
            }
        }

        private void CacheSceneReferences()
        {
            headerTagText = root.Find("HeaderTag")?.GetComponent<Text>();
            titleText = root.Find("Title")?.GetComponent<Text>();
            subtitleText = root.Find("Subtitle")?.GetComponent<Text>();
            codexHub = root.Find("CodexHub")?.gameObject;
            eventSection = root.Find("EventCodexSection")?.GetComponent<EventCodexSection>();
            filterPanel = root.Find("CodexFilters") as RectTransform;
            galleryPanel = root.Find("CodexGallery") as RectTransform;
            subtitleObject = root.Find("Subtitle")?.gameObject;
            topRuleObject = root.Find("TopRule")?.gameObject;
            backToHubButton = FindButton("BackToHub");
            combatSimButton = FindButton("CombatSim");
            closeButton = FindButton("Close");
            if (filterPanel != null)
            {
                filterLegend = filterPanel.Find("Legend")?.gameObject;
                filterLegendDivider = filterPanel.Find("LegendDivider")?.gameObject;
            }
        }

        private void HandleCombatSimButtonClicked()
        {
            if (!CanUseCombatSim)
            {
                return;
            }

            if (!combatSimMode)
            {
                EnterCombatSimMode();
                return;
            }

            combatSim?.StartSimulation();
        }

        private void HandleCloseButtonClicked()
        {
            if (combatSimMode)
            {
                ExitCombatSimMode(immediate: false);
                return;
            }

            Hide();
        }

        private void EnterCombatSimMode()
        {
            if (!CanUseCombatSim || combatSimMode)
            {
                return;
            }

            combatSimMode = true;
            if (combatSim == null)
            {
                combatSim = CodexCombatSimController.Create(root, font, OnCombatSimPlayingChanged);
            }

            combatSim.EnterSimMode();
            SyncHeaderButtons();
            SetPickerChromeForSim(true);
            RefreshGallery();
            KeepHeaderButtonsOnTop();
        }

        private void ExitCombatSimMode(bool immediate)
        {
            combatSimMode = false;
            combatSim?.ExitSimMode(immediate);
            SetPickerPanelsVisible(true);
            SetPickerChromeForSim(false);
            if (immediate)
            {
                currentPanelTop = GalleryTop;
                currentPanelHeight = GalleryHeight;
                ApplyPickerGeometry(currentPanelTop, currentPanelHeight);
            }

            SyncHeaderButtons();
            RefreshGallery();
        }

        private void OnCombatSimPlayingChanged(bool playing)
        {
            SetPickerPanelsVisible(!playing);
            SyncHeaderButtons();
            KeepHeaderButtonsOnTop();
        }

        private void SetPickerPanelsVisible(bool visible)
        {
            if (filterPanel != null) filterPanel.gameObject.SetActive(visible);
            if (galleryPanel != null) galleryPanel.gameObject.SetActive(visible);
        }

        private void SetPickerChromeForSim(bool inSim)
        {
            if (subtitleObject != null) subtitleObject.SetActive(!inSim);
            if (topRuleObject != null) topRuleObject.SetActive(!inSim);
            if (filterLegend != null) filterLegend.SetActive(!inSim);
            if (filterLegendDivider != null) filterLegendDivider.SetActive(!inSim);
        }

        private void SyncHeaderButtons()
        {
            if (backToHubButton != null)
            {
                bool showBack = acquireHandler == null && currentPage != CodexPage.Hub && !combatSimMode;
                backToHubButton.gameObject.SetActive(showBack);
            }

            if (combatSimButton != null)
            {
                combatSimButton.gameObject.SetActive(CanUseCombatSim);
                bool playing = combatSim != null && combatSim.IsPlayingBattle;
                combatSimButton.interactable = !playing;
                SetButtonLabel("CombatSim", !combatSimMode ? "战斗模拟" : (playing ? "模拟中..." : "开始模拟"));
            }

            if (closeButton != null)
            {
                SetButtonLabel("Close", combatSimMode ? "停止模拟" : closeLabel);
            }
        }

        private void KeepHeaderButtonsOnTop()
        {
            if (combatSimButton != null) combatSimButton.transform.SetAsLastSibling();
            if (closeButton != null) closeButton.transform.SetAsLastSibling();
        }

        private void BuildFilterPanel()
        {
            RectTransform panel = CreateWhiteCardPanel(
                "CodexFilters",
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

            AddText(panel, "Header", "筛选", 30f, 16f, 220f, 32f,
                22, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            AddSectionLabel(panel, "尺寸", 58f);
            AddFilterButton(panel, "SizeAll", "全部", 18f, 88f, 114f, 34f,
                () => sizeFilter == 0,
                () => { sizeFilter = 0; RefreshGallery(); });
            AddFilterButton(panel, "Size1", "1c", 146f, 88f, 114f, 34f,
                () => sizeFilter == 1,
                () => { sizeFilter = 1; RefreshGallery(); });
            AddFilterButton(panel, "Size2", "2c", 18f, 130f, 114f, 34f,
                () => sizeFilter == 2,
                () => { sizeFilter = 2; RefreshGallery(); });
            AddFilterButton(panel, "Size3", "3c", 146f, 130f, 114f, 34f,
                () => sizeFilter == 3,
                () => { sizeFilter = 3; RefreshGallery(); });

            AddDivider(panel, 182f);
            AddSectionLabel(panel, "类型", 200f);
            const float typeButtonHeight = 28f;
            const float typeRowStep = 36f;
            AddFilterButton(panel, "TypeAll", "全部", 18f, 230f, 114f, typeButtonHeight,
                () => tagFilter == CardTag.None,
                () => { tagFilter = CardTag.None; RefreshGallery(); });
            AddFilterButton(panel, "TypeUpgraded", "✦ 强化", 146f, 230f, 114f, typeButtonHeight,
                () => upgradedOnly,
                () =>
                {
                    upgradedOnly = !upgradedOnly;
                    if (upgradedOnly &&
                        (acquisitionFilter == CardUnlockKind.Normal ||
                         acquisitionFilter == CardUnlockKind.EventLimited))
                    {
                        acquisitionFilter = null;
                    }
                    else if (!upgradedOnly && acquisitionFilter == CardUnlockKind.FusionUpgrade)
                    {
                        acquisitionFilter = null;
                    }
                    RefreshGallery();
                });

            IReadOnlyList<CardTag> tags = CardCatalogMetadata.TypeFilters;
            for (int index = 0; index < tags.Count; index++)
            {
                CardTag captured = tags[index];
                int column = index % 2;
                int row = index / 2;
                AddFilterButton(
                    panel,
                    "Type_" + captured,
                    CardText.TagName(captured),
                    18f + column * 128f,
                    230f + (row + 1) * typeRowStep,
                    114f,
                    typeButtonHeight,
                    () => tagFilter == captured,
                    () => { tagFilter = captured; RefreshGallery(); });
            }

            int typeRowCount = (tags.Count + 1) / 2;
            float acquisitionTop = 230f + (typeRowCount + 1) * typeRowStep + 10f;
            AddDivider(panel, acquisitionTop);
            AddSectionLabel(panel, "获取方式", acquisitionTop + 14f);
            const float acqButtonHeight = 30f;
            const float acqRowStep = 38f;
            AddFilterButton(panel, "AcqAll", "全部", 18f, acquisitionTop + 42f, 242f, acqButtonHeight,
                () => !acquisitionFilter.HasValue,
                () => { acquisitionFilter = null; RefreshGallery(); });
            AddFilterButton(panel, "AcqNormal", "正常获得", 18f, acquisitionTop + 42f + acqRowStep, 242f, acqButtonHeight,
                () => acquisitionFilter == CardUnlockKind.Normal,
                () => { acquisitionFilter = CardUnlockKind.Normal; RefreshGallery(); });
            AddFilterButton(panel, "AcqEvent", "事件限定", 18f, acquisitionTop + 42f + acqRowStep * 2f, 242f, acqButtonHeight,
                () => acquisitionFilter == CardUnlockKind.EventLimited,
                () => { acquisitionFilter = CardUnlockKind.EventLimited; RefreshGallery(); });
            AddFilterButton(panel, "AcqUpgrade", "融合升级", 18f, acquisitionTop + 42f + acqRowStep * 3f, 242f, acqButtonHeight,
                () => acquisitionFilter == CardUnlockKind.FusionUpgrade,
                () => { acquisitionFilter = CardUnlockKind.FusionUpgrade; RefreshGallery(); });

            AddBar(
                panel,
                "LegendDivider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(16f, -(GalleryHeight - 86f)),
                new Vector2(-16f, -(GalleryHeight - 86f) + 1f),
                DividerGray);
            filterLegendDivider = panel.Find("LegendDivider")?.gameObject;
            Text legendText = AddText(panel, "Legend",
                "事件限定：只在事件中获得\n融合升级：获得同名牌后自动升级",
                18f,
                GalleryHeight - 72f,
                244f,
                52f,
                13,
                FontStyle.Normal,
                TextAnchor.UpperLeft,
                MutedText);
            filterLegend = legendText.gameObject;
            filterPanel = panel;
        }

        private void ApplyFilterSidebarLayout()
        {
            if (filterPanel == null)
            {
                return;
            }

            const float typeButtonHeight = 28f;
            const float typeRowStep = 36f;
            SetFilterRect(filterPanel, "TypeAll", 18f, 230f, 114f, typeButtonHeight);
            SetFilterRect(filterPanel, "TypeUpgraded", 146f, 230f, 114f, typeButtonHeight);

            IReadOnlyList<CardTag> tags = CardCatalogMetadata.TypeFilters;
            for (int index = 0; index < tags.Count; index++)
            {
                int column = index % 2;
                int row = index / 2;
                SetFilterRect(
                    filterPanel,
                    "Type_" + tags[index],
                    18f + column * 128f,
                    230f + (row + 1) * typeRowStep,
                    114f,
                    typeButtonHeight);
            }

            int typeRowCount = (tags.Count + 1) / 2;
            float acquisitionTop = 230f + (typeRowCount + 1) * typeRowStep + 10f;

            int dividerIndex = 0;
            for (int i = 0; i < filterPanel.childCount; i++)
            {
                Transform child = filterPanel.GetChild(i);
                if (child.name == "Divider")
                {
                    if (dividerIndex == 1 && child is RectTransform divRect)
                    {
                        divRect.offsetMin = new Vector2(16f, -acquisitionTop);
                        divRect.offsetMax = new Vector2(-16f, -acquisitionTop + 1f);
                        break;
                    }

                    dividerIndex++;
                }
            }

            SetFilterRect(filterPanel, "Section_获取方式", 18f, acquisitionTop + 14f, 220f, 24f);
            const float acqButtonHeight = 30f;
            const float acqRowStep = 38f;
            SetFilterRect(filterPanel, "AcqAll", 18f, acquisitionTop + 42f, 242f, acqButtonHeight);
            SetFilterRect(filterPanel, "AcqNormal", 18f, acquisitionTop + 42f + acqRowStep, 242f, acqButtonHeight);
            SetFilterRect(filterPanel, "AcqEvent", 18f, acquisitionTop + 42f + acqRowStep * 2f, 242f, acqButtonHeight);
            SetFilterRect(filterPanel, "AcqUpgrade", 18f, acquisitionTop + 42f + acqRowStep * 3f, 242f, acqButtonHeight);
        }

        private static void SetFilterRect(
            Transform panel,
            string childName,
            float left,
            float top,
            float width,
            float height)
        {
            Transform child = panel.Find(childName);
            if (child is RectTransform rect)
            {
                rect.anchoredPosition = new Vector2(left, -top);
                rect.sizeDelta = new Vector2(width, height);
            }
        }

        private void BuildGalleryPanel()
        {
            RectTransform panel = CreateWhiteCardPanel(
                "CodexGallery",
                GalleryLeft,
                GalleryTop,
                1556f,
                GalleryHeight);
            galleryPanel = panel;

            AddBar(
                panel,
                "HeaderStrip",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -44f),
                new Vector2(23f, -20f),
                TacticalYellow);

            galleryTitle = AddText(panel, "Header", "全部珍宝", 32f, 16f, 720f, 32f,
                22, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            galleryCount = AddText(panel, "Count", string.Empty, 32f, 48f, 920f, 22f,
                14, FontStyle.Normal, TextAnchor.MiddleLeft, BodyInk);

            AddDivider(panel, 78f);

            RectTransform viewport = CreateRect("Viewport", panel);
            galleryViewport = viewport;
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
            grid.padding = new RectOffset(12, 12, 12, 12);
            grid.spacing = new Vector2(14f, 14f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = GridColumns;
            grid.cellSize = new Vector2(482f, 164f);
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

        private static Scrollbar BuildVerticalScrollbar(RectTransform panel)
        {
            RectTransform trackRect = CreateRect("Scrollbar", panel);
            trackRect.anchorMin = new Vector2(1f, 0f);
            trackRect.anchorMax = new Vector2(1f, 1f);
            trackRect.offsetMin = new Vector2(-22f, 16f);
            trackRect.offsetMax = new Vector2(-12f, -88f);

            Image trackBg = trackRect.gameObject.AddComponent<Image>();
            trackBg.color = AvgUiTheme.TrackGray;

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

        private void RefreshGallery()
        {
            if (content == null)
            {
                return;
            }

            for (int index = 0; index < tileObjects.Count; index++)
            {
                if (tileObjects[index] != null)
                {
                    tileObjects[index].SetActive(false);
                    if (Application.isPlaying)
                    {
                        tileObjects[index].transform.SetParent(null, false);
                        Destroy(tileObjects[index]);
                    }
                    else
                    {
                        DestroyImmediate(tileObjects[index]);
                    }
                }
            }

            tileObjects.Clear();

            // Defensive cleanup for editor previews and interrupted refreshes.
            for (int index = content.childCount - 1; index >= 0; index--)
            {
                Transform child = content.GetChild(index);
                if (!child.name.StartsWith("Codex_", StringComparison.Ordinal))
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

            IReadOnlyList<CardDefinition> baseFiltered = CardCatalogMetadata.Filter(
                sizeFilter,
                tagFilter,
                acquisitionFilter);
            List<CardDefinition> cards = new List<CardDefinition>(baseFiltered.Count);
            for (int index = 0; index < baseFiltered.Count; index++)
            {
                if (baseFiltered[index].IsUpgraded == upgradedOnly)
                {
                    cards.Add(baseFiltered[index]);
                }
            }

            galleryTitle.text = BuildFilterTitle();
            galleryCount.text = string.Concat(
                cards.Count,
                " / ",
                CardCatalogMetadata.All.Count,
                upgradedOnly ? " 张 · 当前仅显示强化牌" : " 张 · 当前仅显示未强化牌",
                combatSimMode
                    ? " · 战斗模拟模式：拖入上下卡槽或点击「敌」「我」"
                    : (acquireHandler == null ? string.Empty : " · 开发者模式：可点击获得"));

            for (int index = 0; index < cards.Count; index++)
            {
                BuildCardTile(cards[index]);
            }

            EnsureEmptyGalleryLabel();
            if (emptyGalleryLabel != null)
            {
                emptyGalleryLabel.gameObject.SetActive(cards.Count == 0);
            }

            RefreshFilterColors();
        }

        private void EnsureEmptyGalleryLabel()
        {
            if (emptyGalleryLabel != null)
            {
                return;
            }

            Transform viewport = galleryViewport != null
                ? galleryViewport
                : (content != null ? content.parent : null);
            if (viewport == null)
            {
                return;
            }

            Transform existing = viewport.Find("EmptyLabel");
            if (existing != null)
            {
                emptyGalleryLabel = existing.GetComponent<Text>();
                return;
            }

            GameObject go = new GameObject("EmptyLabel", typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(viewport, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(360f, 64f);

            Text label = go.GetComponent<Text>();
            label.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            label.text = "-无-";
            label.fontSize = 28;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = MutedText;
            label.raycastTarget = false;
            emptyGalleryLabel = label;
            go.SetActive(false);
        }

        private void BuildCardTile(CardDefinition card)
        {
            CardUnlockKind acquisition = CardCatalogMetadata.AcquisitionOf(card);
            Color tierColor = CardRowRenderer.FrameColor(card.SlotSize);
            Color tierAccent = Color.Lerp(tierColor, InkBlack, 0.28f);

            RectTransform tile = CreateRect("Codex_" + card.Id, content);
            AvgUiTheme.ApplyWhiteCardStyle(tile.gameObject, PanelWhite, raycastTarget: true);
            Shadow shadow = tile.GetComponent<Shadow>();
            if (shadow != null)
            {
                shadow.effectDistance = new Vector2(4f, -5f);
            }

            // 左侧 6px 尺寸色带（1c 铜 / 2c 青钢 / 3c 金），与 Map2 卡框规范一致
            AddBar(
                tile,
                "Edge",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, 0f),
                tierColor);

            // 标题前 10x10 色块 + 牌名 + 左栏内紧凑 xc 角标（不侵入右侧 ArtPeek）
            AddBar(
                tile,
                "Swatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -30f),
                new Vector2(28f, -20f),
                tierColor);

            Text nameText = AddText(tile, "Name", card.DisplayName, 36f, 11f, 168f, 28f,
                19, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            float badgeStartX = 36f + Mathf.Min(nameText.preferredWidth, 148f) + 10f;
            float sizeWidth = 36f;
            float acqWidth = 64f;

            RectTransform sizeBg = AddBar(
                tile,
                "SizeBadge",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(badgeStartX, -35f),
                new Vector2(badgeStartX + sizeWidth, -15f),
                tierAccent);
            Text sizeText = AddText(tile, "Size", card.SlotSize + "c", 0f, 0f, sizeWidth, 20f,
                13, FontStyle.Bold, TextAnchor.MiddleCenter, PanelWhite);
            RectTransform sizeTextRect = sizeText.rectTransform;
            sizeTextRect.SetParent(sizeBg, false);
            sizeTextRect.anchorMin = Vector2.zero;
            sizeTextRect.anchorMax = Vector2.one;
            sizeTextRect.offsetMin = Vector2.zero;
            sizeTextRect.offsetMax = Vector2.zero;

            string metaText = string.Concat(CardText.Meta(card), " · 价值 ", card.Value.ToString());
            AddText(tile, "Meta", metaText, 18f, 41f, 224f, 20f,
                12, FontStyle.Normal, TextAnchor.MiddleLeft, MutedText);

            Color acqInk;
            Color acqBg;
            switch (acquisition)
            {
                case CardUnlockKind.EventLimited:
                    acqInk = EventAcqInk;
                    acqBg = EventBadgeBg;
                    break;
                case CardUnlockKind.FusionUpgrade:
                    acqInk = UpgradeAcqInk;
                    acqBg = UpgradeBadgeBg;
                    break;
                default:
                    acqInk = NormalAcqInk;
                    acqBg = NormalBadgeBg;
                    break;
            }

            float acqX = badgeStartX + sizeWidth + 6f;
            RectTransform acqRect = AddBar(
                tile,
                "AcqBadge",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(acqX, -35f),
                new Vector2(acqX + acqWidth, -15f),
                acqBg);
            Text acqText = AddText(
                tile,
                "Acquisition",
                CardCatalogMetadata.AcquisitionLabel(acquisition),
                0f,
                0f,
                acqWidth,
                20f,
                11,
                FontStyle.Bold,
                TextAnchor.MiddleCenter,
                acqInk);
            RectTransform acqTextRect = acqText.rectTransform;
            acqTextRect.SetParent(acqRect, false);
            acqTextRect.anchorMin = Vector2.zero;
            acqTextRect.anchorMax = Vector2.one;
            acqTextRect.offsetMin = Vector2.zero;
            acqTextRect.offsetMax = Vector2.zero;

            // 分割线仅留在左栏内部（左侧 24px 墨黑短锚点 + 右侧细灰线），不横穿右侧卡图
            AddBar(
                tile,
                "DividerAccent",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -69f),
                new Vector2(42f, -66f),
                InkBlack);
            AddBar(
                tile,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(42f, -68f),
                new Vector2(238f, -67f),
                DividerGray);

            AddText(tile, "Type", CardText.TagList(card.Tags), 18f, 72f, 448f, 20f,
                13, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            string summary = CardText.Description(card);
            if (summary.Length > 92)
            {
                summary = summary.Substring(0, 90) + "…";
            }

            float bodyWidth = (acquireHandler != null || combatSimMode) ? 344f : 368f;
            Text bodyText = AddText(
                tile,
                "Body",
                CardTooltipText.Colorize(summary),
                18f,
                96f,
                bodyWidth,
                56f,
                13,
                FontStyle.Normal,
                TextAnchor.UpperLeft,
                BodyInk);
            bodyText.supportRichText = true;

            // 右侧大幅面局部裁切预览（上下右三边顶格不留白，置于文字与角标底层）
            Sprite peekSprite = null;
            Color peekTint = Color.white;
            CardPresentationCatalog catalog = CardPresentationRuntime.Catalog;
            if (catalog != null && catalog.TryGetEntry(card.BaseId, out CardPresentationCatalog.CardPresentationEntry entry))
            {
                peekSprite = card.IsUpgraded && entry.upgradedArtSprite != null
                    ? entry.upgradedArtSprite
                    : entry.artSprite;
                peekTint = entry.artTint;
            }

            bool hasCustomArt = peekSprite != null;
            if (!hasCustomArt)
            {
                peekSprite = CardArtLibrary.For(card.SlotSize);
            }

            if (peekSprite != null)
            {
                RectTransform peekBox = CreateRect("ArtPeek", tile);
                // 放在 Edge 色带之后、文字与角标之下
                peekBox.SetSiblingIndex(1);
                peekBox.anchorMin = new Vector2(0.52f, 0f);
                peekBox.anchorMax = new Vector2(1f, 1f);
                peekBox.offsetMin = Vector2.zero;
                peekBox.offsetMax = Vector2.zero;
                peekBox.gameObject.AddComponent<RectMask2D>();

                RectTransform artRect = CreateRect("Art", peekBox);
                artRect.anchorMin = new Vector2(0.5f, 0.5f);
                artRect.anchorMax = new Vector2(0.5f, 0.5f);
                artRect.pivot = new Vector2(0.5f, 0.5f);
                // 大幅放大并向右下顶格裁切，形成利落的局部切片感
                artRect.sizeDelta = new Vector2(280f, 240f);
                artRect.anchoredPosition = new Vector2(14f, -6f);

                Image peekImage = artRect.gameObject.AddComponent<Image>();
                peekImage.sprite = peekSprite;
                peekImage.preserveAspect = true;
                peekImage.raycastTarget = false;
                peekImage.color = hasCustomArt
                    ? peekTint
                    : new Color(1f, 1f, 1f, 0.45f);

                RectTransform scrimRect = CreateRect("ArtScrim", peekBox);
                scrimRect.anchorMin = Vector2.zero;
                scrimRect.anchorMax = Vector2.one;
                scrimRect.offsetMin = Vector2.zero;
                scrimRect.offsetMax = Vector2.zero;

                Image scrimImage = scrimRect.gameObject.AddComponent<Image>();
                scrimImage.raycastTarget = false;
                scrimImage.color = new Color(
                    PanelWhite.r,
                    PanelWhite.g,
                    PanelWhite.b,
                    hasCustomArt ? 0.42f : 0.70f);
            }

            if (combatSimMode && combatSim != null)
            {
                CardDefinition captured = card;
                Button addTop = CreateMap2Button(
                    tile,
                    "AddEnemy",
                    "敌",
                    376f,
                    108f,
                    44f,
                    38f,
                    new Color(0.98f, 0.88f, 0.88f, 1f),
                    () => combatSim.AddCardQuick(captured, toTop: true));
                addTop.transform.SetAsLastSibling();

                Button addBottom = CreateMap2Button(
                    tile,
                    "AddSelf",
                    "我",
                    426f,
                    108f,
                    44f,
                    38f,
                    TacticalYellow,
                    () => combatSim.AddCardQuick(captured, toTop: false));
                addBottom.transform.SetAsLastSibling();

                CodexSimDragHandler drag = tile.gameObject.AddComponent<CodexSimDragHandler>();
                drag.BindCodexCard(combatSim, captured);
            }
            else if (acquireHandler != null)
            {
                CardDefinition captured = card;
                Button acquire = CreateMap2Button(
                    tile,
                    "Acquire",
                    "获得",
                    378f,
                    108f,
                    90f,
                    38f,
                    TacticalYellow,
                    () =>
                    {
                        string result = acquireHandler?.Invoke(captured);
                        if (!string.IsNullOrEmpty(result) && galleryCount != null)
                        {
                            galleryCount.text = result;
                        }
                    });
                acquire.transform.SetAsLastSibling();
            }

            CardHoverTarget hover = tile.gameObject.AddComponent<CardHoverTargetSceneView>();
            hover.Bind(card, CardTooltipHost.CanvasRect(root), font, false);
            tileObjects.Add(tile.gameObject);
        }

        private string BuildFilterTitle()
        {
            List<string> parts = new List<string>();
            parts.Add(sizeFilter <= 0 ? "全部尺寸" : sizeFilter + "c");
            parts.Add(tagFilter == CardTag.None ? "全部类型" : CardText.TagName(tagFilter));
            parts.Add(upgradedOnly ? "强化版" : "未强化");
            parts.Add(acquisitionFilter.HasValue
                ? CardCatalogMetadata.AcquisitionLabel(acquisitionFilter.Value)
                : "全部获取方式");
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
            Button button = CreateMap2Button(
                parent,
                name,
                label,
                left,
                top,
                width,
                height,
                SecondaryButtonBg,
                onClick);
            Image background = button.GetComponent<Image>();
            filterBindings.Add(new FilterBinding
            {
                Button = button,
                Background = background,
                Selected = selected
            });
        }

        private void RefreshFilterColors()
        {
            for (int index = 0; index < filterBindings.Count; index++)
            {
                FilterBinding binding = filterBindings[index];
                if (binding == null || binding.Button == null)
                {
                    continue;
                }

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

        private void FocusFirstFilter()
        {
            if (filterBindings.Count == 0 ||
                filterBindings[0]?.Button == null ||
                EventSystem.current == null)
            {
                return;
            }

            EventSystem.current.SetSelectedGameObject(filterBindings[0].Button.gameObject);
        }

        private RectTransform CreateWhiteCardPanel(
            string name,
            float left,
            float top,
            float width,
            float height)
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

        private Button CreateMap2Button(
            Transform parent,
            string name,
            string label,
            float left,
            float top,
            float width,
            float height,
            Color color,
            Action onClick)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);

            if (left < 0f)
            {
                rect.anchorMin = new Vector2(1f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(1f, 1f);
            }

            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);

            Image background = rect.gameObject.AddComponent<Image>();
            background.color = color;

            Outline outline = rect.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = color == TacticalYellow ? TacticalYellowHover : SecondaryButtonHover;
            colors.pressedColor = TacticalYellow;
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.07f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick?.Invoke());

            AddText(rect, "Label", label, 0f, 0f, width, height,
                15, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);
            return button;
        }

        private static void AddSoftShadow(GameObject target, Vector2 distance)
        {
            Shadow shadow = target.GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = target.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }

            shadow.effectColor = AvgUiTheme.DropShadowColor;
            shadow.effectDistance = distance;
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

        private RectTransform AddBar(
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
            return rect;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform));
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
