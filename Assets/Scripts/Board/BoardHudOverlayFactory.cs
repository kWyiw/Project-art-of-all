using System;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    public sealed class BoardHudEncounterViews
    {
        public BoardHudEncounterViews(
            GameObject overlay,
            RectTransform panel,
            Text title,
            Text subtitle,
            Text attackerName,
            Text attackerStats,
            Text attackerLoadout,
            Text defenderName,
            Text defenderStats,
            Text defenderLoadout,
            Text stakes,
            Button acceptButton,
            Text acceptLabel,
            Button ignoreButton,
            Text ignoreLabel)
        {
            Overlay = overlay;
            Panel = panel;
            Title = title;
            Subtitle = subtitle;
            AttackerName = attackerName;
            AttackerStats = attackerStats;
            AttackerLoadout = attackerLoadout;
            DefenderName = defenderName;
            DefenderStats = defenderStats;
            DefenderLoadout = defenderLoadout;
            Stakes = stakes;
            AcceptButton = acceptButton;
            AcceptLabel = acceptLabel;
            IgnoreButton = ignoreButton;
            IgnoreLabel = ignoreLabel;
        }

        public GameObject Overlay { get; }
        public RectTransform Panel { get; }
        public Text Title { get; }
        public Text Subtitle { get; }
        public Text AttackerName { get; }
        public Text AttackerStats { get; }
        public Text AttackerLoadout { get; }
        public Text DefenderName { get; }
        public Text DefenderStats { get; }
        public Text DefenderLoadout { get; }
        public Text Stakes { get; }
        public Button AcceptButton { get; }
        public Text AcceptLabel { get; }
        public Button IgnoreButton { get; }
        public Text IgnoreLabel { get; }
    }

    [Serializable]
    public sealed class BoardHudCardDrawerView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text title;
        [SerializeField] private RectTransform content;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private Text empty;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text closeLabel;

        public BoardHudCardDrawerView(
            GameObject overlay,
            RectTransform panel,
            Text title,
            RectTransform content,
            ScrollRect scroll,
            Text empty,
            Button closeButton,
            Text closeLabel)
        {
            this.overlay = overlay;
            this.panel = panel;
            this.title = title;
            this.content = content;
            this.scroll = scroll;
            this.empty = empty;
            this.closeButton = closeButton;
            this.closeLabel = closeLabel;
        }

        public GameObject Overlay => overlay;
        public RectTransform Panel => panel;
        public Text Title => title;
        public RectTransform Content => content;
        public ScrollRect Scroll => scroll;
        public Text Empty => empty;
        public Button CloseButton => closeButton;
        public Text CloseLabel => closeLabel;
    }

    [Serializable]
    public sealed class BoardHudRewardChoiceView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private Text title;
        [SerializeField] private Text subtitle;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Text[] names;
        [SerializeField] private Text[] metas;
        [SerializeField] private Text[] details;

        public BoardHudRewardChoiceView(
            GameObject overlay,
            Text title,
            Text subtitle,
            Button[] buttons,
            Text[] names,
            Text[] metas,
            Text[] details)
        {
            this.overlay = overlay;
            this.title = title;
            this.subtitle = subtitle;
            this.buttons = buttons;
            this.names = names;
            this.metas = metas;
            this.details = details;
        }

        public GameObject Overlay => overlay;
        public Text Title => title;
        public Text Subtitle => subtitle;
        public Button[] Buttons => buttons;
        public Text[] Names => names;
        public Text[] Metas => metas;
        public Text[] Details => details;
    }

    /// <summary>事件面板：标题 + 三个可选项 + 「走开」（R-EVT-002、R-EVT-003）。</summary>
    [Serializable]
    public sealed class BoardHudEventView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private Text title;
        [SerializeField] private Text subtitle;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Text[] names;
        [SerializeField] private Text[] metas;
        [SerializeField] private Text[] details;
        [SerializeField] private Text[] costs;
        [SerializeField] private Button leaveButton;
        [SerializeField] private Text leaveLabel;

        public BoardHudEventView(
            GameObject overlay,
            Text title,
            Text subtitle,
            Button[] buttons,
            Text[] names,
            Text[] metas,
            Text[] details,
            Text[] costs,
            Button leaveButton,
            Text leaveLabel)
        {
            this.overlay = overlay;
            this.title = title;
            this.subtitle = subtitle;
            this.buttons = buttons;
            this.names = names;
            this.metas = metas;
            this.details = details;
            this.costs = costs;
            this.leaveButton = leaveButton;
            this.leaveLabel = leaveLabel;
        }

        public GameObject Overlay => overlay;
        public Text Title => title;
        public Text Subtitle => subtitle;
        public Button[] Buttons => buttons;
        public Text[] Names => names;
        public Text[] Metas => metas;
        public Text[] Details => details;
        public Text[] Costs => costs;
        public Button LeaveButton => leaveButton;
        public Text LeaveLabel => leaveLabel;
    }

    /// <summary>商店面板：3 张货、重掷一次、离开（R-ECO-004 / 规则书 §2.5）。</summary>
    [Serializable]
    public sealed class BoardHudShopView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private Text title;
        [SerializeField] private Text subtitle;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Text[] names;
        [SerializeField] private Text[] metas;
        [SerializeField] private Text[] details;
        [SerializeField] private Text[] prices;
        [SerializeField] private Button rerollButton;
        [SerializeField] private Text rerollLabel;
        [SerializeField] private Button leaveButton;
        [SerializeField] private Text leaveLabel;

        public BoardHudShopView(
            GameObject overlay,
            Text title,
            Text subtitle,
            Button[] buttons,
            Text[] names,
            Text[] metas,
            Text[] details,
            Text[] prices,
            Button rerollButton,
            Text rerollLabel,
            Button leaveButton,
            Text leaveLabel)
        {
            this.overlay = overlay;
            this.title = title;
            this.subtitle = subtitle;
            this.buttons = buttons;
            this.names = names;
            this.metas = metas;
            this.details = details;
            this.prices = prices;
            this.rerollButton = rerollButton;
            this.rerollLabel = rerollLabel;
            this.leaveButton = leaveButton;
            this.leaveLabel = leaveLabel;
        }

        public GameObject Overlay => overlay;
        public Text Title => title;
        public Text Subtitle => subtitle;
        public Button[] Buttons => buttons;
        public Text[] Names => names;
        public Text[] Metas => metas;
        public Text[] Details => details;
        public Text[] Prices => prices;
        public Button RerollButton => rerollButton;
        public Text RerollLabel => rerollLabel;
        public Button LeaveButton => leaveButton;
        public Text LeaveLabel => leaveLabel;
    }

    [Serializable]
    public sealed class BoardHudCombatResultView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text title;
        [SerializeField] private Text subtitle;
        [SerializeField] private Text body;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text closeLabel;

        public BoardHudCombatResultView(
            GameObject overlay,
            RectTransform panel,
            Text title,
            Text subtitle,
            Text body,
            Button closeButton,
            Text closeLabel)
        {
            this.overlay = overlay;
            this.panel = panel;
            this.title = title;
            this.subtitle = subtitle;
            this.body = body;
            this.closeButton = closeButton;
            this.closeLabel = closeLabel;
        }

        public GameObject Overlay => overlay;
        public RectTransform Panel => panel;
        public Text Title => title;
        public Text Subtitle => subtitle;
        public Text Body => body;
        public Button CloseButton => closeButton;
        public Text CloseLabel => closeLabel;
    }

    public static class BoardHudOverlayFactory
    {
        public static GameObject CreateCardDrawerScrim(Transform parent)
        {
            GameObject scrim = new GameObject(
                "CardDrawerScrim",
                typeof(RectTransform),
                typeof(Image));
            scrim.transform.SetParent(parent, false);

            RectTransform rect = scrim.GetComponent<RectTransform>();
            Stretch(rect);

            Image image = scrim.GetComponent<Image>();
            image.color = new Color(0.012f, 0.02f, 0.024f, 0.72f);
            image.raycastTarget = true;

            scrim.SetActive(false);
            return scrim;
        }

        public static BoardHudEncounterViews CreateEncounterOverlay(
            Transform parent,
            Font font)
        {
            GameObject overlay = new GameObject(
                "PlayerEncounterOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.86f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "EncounterPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(940f, 510f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.048f, 0.078f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));
            CreateBar(
                panel,
                "ThreatRule",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(0f, 0f),
                new Vector2(7f, 0f),
                new Color(0.76f, 0.24f, 0.20f, 1f));
            CreateBar(
                panel,
                "CenterRule",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 1f),
                new Vector2(0f, 72f),
                new Vector2(1f, -86f),
                new Color(0.49f, 0.58f, 0.57f, 0.34f));
            CreateBar(
                panel,
                "FooterRule",
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(28f, 124f),
                new Vector2(-28f, 125f),
                new Color(0.49f, 0.58f, 0.57f, 0.28f));

            Text title = CreateText(
                panel,
                "Title",
                "遭遇战",
                font,
                32,
                FontStyle.Bold,
                new Vector2(42f, -24f),
                new Vector2(420f, 44f),
                TextAnchor.MiddleLeft);
            title.color = new Color(0.97f, 0.94f, 0.86f, 1f);

            Text subtitle = CreateText(
                panel,
                "Subtitle",
                "双方进入同一地块。确认迎战后，战斗立即结算。",
                font,
                18,
                FontStyle.Normal,
                new Vector2(42f, -67f),
                new Vector2(680f, 28f),
                TextAnchor.MiddleLeft);
            subtitle.color = new Color(0.60f, 0.68f, 0.67f, 1f);

            Text attackerHeader = CreateText(
                panel,
                "AttackerHeader",
                "你的队伍",
                font,
                17,
                FontStyle.Bold,
                new Vector2(42f, -116f),
                new Vector2(350f, 26f),
                TextAnchor.MiddleLeft);
            attackerHeader.color = new Color(0.92f, 0.69f, 0.27f, 1f);

            Text defenderHeader = CreateText(
                panel,
                "DefenderHeader",
                "对手",
                font,
                17,
                FontStyle.Bold,
                new Vector2(505f, -116f),
                new Vector2(350f, 26f),
                TextAnchor.MiddleLeft);
            defenderHeader.color = new Color(0.88f, 0.40f, 0.34f, 1f);

            Text attackerName = CreateText(
                panel,
                "AttackerName",
                string.Empty,
                font,
                28,
                FontStyle.Bold,
                new Vector2(42f, -145f),
                new Vector2(360f, 42f),
                TextAnchor.MiddleLeft);
            Text attackerStats = CreateText(
                panel,
                "AttackerStats",
                string.Empty,
                font,
                18,
                FontStyle.Normal,
                new Vector2(42f, -190f),
                new Vector2(390f, 30f),
                TextAnchor.MiddleLeft);
            attackerStats.color = new Color(0.73f, 0.78f, 0.76f, 1f);
            Text attackerLoadout = CreateLoadoutText(
                panel,
                "AttackerLoadout",
                font,
                new Vector2(42f, -236f));

            Text defenderName = CreateText(
                panel,
                "DefenderName",
                string.Empty,
                font,
                28,
                FontStyle.Bold,
                new Vector2(505f, -145f),
                new Vector2(360f, 42f),
                TextAnchor.MiddleLeft);
            defenderName.color = new Color(0.96f, 0.78f, 0.71f, 1f);
            Text defenderStats = CreateText(
                panel,
                "DefenderStats",
                string.Empty,
                font,
                18,
                FontStyle.Normal,
                new Vector2(505f, -190f),
                new Vector2(390f, 30f),
                TextAnchor.MiddleLeft);
            defenderStats.color = new Color(0.73f, 0.78f, 0.76f, 1f);
            Text defenderLoadout = CreateLoadoutText(
                panel,
                "DefenderLoadout",
                font,
                new Vector2(505f, -236f));

            Text stakes = CreateText(
                panel,
                "Stakes",
                "玩家战斗不改变碎片 · 胜者 +1 胜场 · 败者 -1 胜场（最低 0）",
                font,
                17,
                FontStyle.Normal,
                new Vector2(42f, -405f),
                new Vector2(620f, 34f),
                TextAnchor.MiddleLeft);
            stakes.color = new Color(0.68f, 0.73f, 0.71f, 1f);

            Button acceptButton = CreateButton(
                panel,
                "AcceptButton",
                "应战",
                font,
                new Vector2(736f, -398f),
                new Vector2(164f, 54f),
                out Text acceptLabel);

            Button ignoreButton = CreateButton(
                panel,
                "IgnoreButton",
                "无视，继续走",
                font,
                new Vector2(556f, -398f),
                new Vector2(164f, 54f),
                out Text ignoreLabel);
            Image ignoreImage = ignoreButton.GetComponent<Image>();
            ignoreImage.color = new Color(0.22f, 0.24f, 0.25f, 1f);
            Outline ignoreOutline = ignoreButton.GetComponent<Outline>();
            ignoreOutline.effectColor = new Color(0.60f, 0.64f, 0.60f, 0.55f);
            ignoreLabel.color = new Color(0.90f, 0.90f, 0.86f, 1f);
            ignoreButton.gameObject.SetActive(false);

            overlay.SetActive(false);
            return new BoardHudEncounterViews(
                overlay,
                panel,
                title,
                subtitle,
                attackerName,
                attackerStats,
                attackerLoadout,
                defenderName,
                defenderStats,
                defenderLoadout,
                stakes,
                acceptButton,
                acceptLabel,
                ignoreButton,
                ignoreLabel);
        }

        public static BoardHudCardDrawerView CreateCardDrawerView(
            Transform parent,
            Font font)
        {
            GameObject overlay = new GameObject(
                "CardViewOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.88f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "CardViewPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(860f, 620f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.048f, 0.078f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "卡槽",
                font,
                28,
                FontStyle.Bold,
                new Vector2(34f, -24f),
                new Vector2(480f, 40f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text hint = CreateText(
                panel,
                "Hint",
                "只读预览 · 再按一次「展开卡槽」关闭",
                font,
                16,
                FontStyle.Normal,
                new Vector2(540f, -34f),
                new Vector2(280f, 24f),
                TextAnchor.UpperRight);
            hint.color = new Color(0.72f, 0.7f, 0.64f, 1f);

            GameObject viewportObject = new GameObject(
                "CardViewViewport",
                typeof(RectTransform),
                typeof(Image),
                typeof(RectMask2D),
                typeof(ScrollRect));
            viewportObject.transform.SetParent(panel, false);
            RectTransform viewport = viewportObject.GetComponent<RectTransform>();
            viewport.anchorMin = new Vector2(0f, 1f);
            viewport.anchorMax = new Vector2(0f, 1f);
            viewport.pivot = new Vector2(0f, 1f);
            viewport.anchoredPosition = new Vector2(34f, -84f);
            viewport.sizeDelta = new Vector2(792f, 470f);

            Image viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
            viewportImage.raycastTarget = true;

            GameObject contentObject = new GameObject(
                "CardViewContent",
                typeof(RectTransform));
            contentObject.transform.SetParent(viewport, false);
            RectTransform content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 470f);

            ScrollRect scroll = viewportObject.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;

            Text empty = CreateText(
                content,
                "Empty",
                "当前玩家还没有任何卡牌。",
                font,
                18,
                FontStyle.Normal,
                new Vector2(4f, -8f),
                new Vector2(780f, 28f),
                TextAnchor.UpperLeft);
            empty.color = new Color(0.72f, 0.7f, 0.64f, 1f);

            Button closeButton = CreateButton(
                panel,
                "CloseButton",
                "关闭",
                font,
                new Vector2(340f, -542f),
                new Vector2(180f, 52f),
                out Text closeLabel);

            overlay.SetActive(false);
            return new BoardHudCardDrawerView(
                overlay,
                panel,
                title,
                content,
                scroll,
                empty,
                closeButton,
                closeLabel);
        }

        /// <summary>
        /// 把一整块全屏弹窗压到 <paramref name="bandHeight"/> 以上的区域：遮罩不再盖住底部常驻的
        /// 卡槽带，面板在剩下的区域里居中；面板比区域还高时按比例缩一点，免得顶出画布。
        /// 卡槽带高度随展开/收起与 UI 缩放变化，所以每次弹窗打开都要重算。
        /// </summary>
        public static void FitAboveCardBand(GameObject overlay, float bandHeight)
        {
            RectTransform overlayRect = overlay != null ? overlay.transform as RectTransform : null;
            if (overlayRect == null)
            {
                return;
            }

            overlayRect.offsetMin = new Vector2(
                overlayRect.offsetMin.x,
                Mathf.Max(0f, bandHeight));

            if (overlayRect.childCount == 0)
            {
                return;
            }

            RectTransform panel = overlayRect.GetChild(0) as RectTransform;
            if (panel == null)
            {
                return;
            }

            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;

            float available = Mathf.Max(120f, overlayRect.rect.height - 16f);
            float wanted = panel.sizeDelta.y;
            float fit = wanted > available ? Mathf.Clamp(available / wanted, 0.55f, 1f) : 1f;
            panel.localScale = Vector3.one * fit;
        }

        public static BoardHudRewardChoiceView CreateRewardChoiceView(
            Transform parent,
            Font font)
        {
            const int optionCount = 2;

            GameObject overlay = new GameObject(
                "RewardChoiceOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.82f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "RewardChoicePanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(860f, 560f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.048f, 0.078f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "奖励 · 选一张",
                font,
                28,
                FontStyle.Bold,
                new Vector2(34f, -24f),
                new Vector2(520f, 40f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text subtitle = CreateText(
                panel,
                "Subtitle",
                "免费获得 · 装不下的牌会置灰（R-TILE-006、R-ECO-006）",
                font,
                16,
                FontStyle.Normal,
                new Vector2(34f, -62f),
                new Vector2(792f, 24f),
                TextAnchor.UpperLeft);
            subtitle.color = new Color(0.72f, 0.7f, 0.64f, 1f);

            Button[] buttons = new Button[optionCount];
            Text[] names = new Text[optionCount];
            Text[] metas = new Text[optionCount];
            Text[] details = new Text[optionCount];

            for (int index = 0; index < optionCount; index++)
            {
                GameObject optionObject = new GameObject(
                    "RewardOption" + index.ToString(),
                    typeof(RectTransform),
                    typeof(Image),
                    typeof(Button),
                    typeof(ProjectArtOfAll.UI.PixelOutline));
                optionObject.transform.SetParent(panel, false);

                RectTransform option = optionObject.GetComponent<RectTransform>();
                option.anchorMin = new Vector2(0f, 1f);
                option.anchorMax = new Vector2(0f, 1f);
                option.pivot = new Vector2(0f, 1f);
                option.anchoredPosition = new Vector2(34f, -100f - (index * 210f));
                option.sizeDelta = new Vector2(792f, 186f);

                Image optionImage = optionObject.GetComponent<Image>();
                optionImage.color = new Color(0.07f, 0.11f, 0.125f, 1f);

                Outline optionOutline = optionObject.GetComponent<Outline>();
                optionOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.42f);
                optionOutline.effectDistance = new Vector2(1f, -1f);

                Button button = optionObject.GetComponent<Button>();
                ColorBlock colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.16f, 1.12f, 1.02f, 1f);
                colors.pressedColor = new Color(0.86f, 0.8f, 0.68f, 1f);
                colors.disabledColor = new Color(0.42f, 0.42f, 0.42f, 0.6f);
                button.colors = colors;

                CreateBar(
                    option,
                    "Accent",
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 0f),
                    new Vector2(6f, 0f),
                    new Color(0.92f, 0.69f, 0.27f, 0.9f));

                names[index] = CreateText(
                    option,
                    "Name",
                    "-",
                    font,
                    26,
                    FontStyle.Bold,
                    new Vector2(26f, -16f),
                    new Vector2(430f, 36f),
                    TextAnchor.UpperLeft);
                names[index].color = new Color(0.96f, 0.92f, 0.82f, 1f);

                metas[index] = CreateText(
                    option,
                    "Meta",
                    "-",
                    font,
                    16,
                    FontStyle.Normal,
                    new Vector2(26f, -54f),
                    new Vector2(520f, 24f),
                    TextAnchor.UpperLeft);
                metas[index].color = new Color(0.72f, 0.7f, 0.64f, 1f);

                details[index] = CreateText(
                    option,
                    "Detail",
                    "-",
                    font,
                    16,
                    FontStyle.Normal,
                    new Vector2(26f, -82f),
                    new Vector2(736f, 86f),
                    TextAnchor.UpperLeft);
                details[index].color = new Color(0.88f, 0.86f, 0.8f, 1f);
                details[index].horizontalOverflow = HorizontalWrapMode.Wrap;
                details[index].verticalOverflow = VerticalWrapMode.Truncate;
                details[index].lineSpacing = 1.15f;

                CreateText(
                    option,
                    "Take",
                    "选这张",
                    font,
                    18,
                    FontStyle.Bold,
                    new Vector2(620f, -16f),
                    new Vector2(150f, 30f),
                    TextAnchor.UpperRight).color =
                    new Color(0.92f, 0.69f, 0.27f, 1f);

                buttons[index] = button;
            }

            BoardHudRewardChoiceView view = new BoardHudRewardChoiceView(
                overlay,
                title,
                subtitle,
                buttons,
                names,
                metas,
                details);
            ApplyRewardChoiceStyle(view);
            overlay.SetActive(false);
            return view;
        }

        public static void ApplyRewardChoiceStyle(BoardHudRewardChoiceView view)
        {
            if (view == null || view.Overlay == null)
            {
                return;
            }

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
            Color bodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
            Color cardBg = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color cardOutline = new Color(0.07f, 0.08f, 0.10f, 0.85f);

            Transform panelTf = view.Overlay.transform.Find("RewardChoicePanel");
            if (panelTf is RectTransform panel)
            {
                panel.sizeDelta = new Vector2(860f, 520f);

                Image panelImage = panel.GetComponent<Image>();
                if (panelImage != null)
                {
                    panelImage.color = Color.white;
                    panelImage.raycastTarget = true;
                }

                Outline panelOutline = panel.GetComponent<Outline>();
                if (panelOutline == null)
                {
                    panelOutline = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                panelOutline.effectColor = inkBlack;
                panelOutline.effectDistance = new Vector2(2f, -2f);

                Shadow panelShadow = panel.GetComponent<Shadow>();
                if (panelShadow == null)
                {
                    panelShadow = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
                }
                panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
                panelShadow.effectDistance = new Vector2(8f, -10f);

                Transform rule = panel.Find("BrassRule");
                if (rule is RectTransform ruleRect)
                {
                    ruleRect.anchorMin = new Vector2(0f, 1f);
                    ruleRect.anchorMax = new Vector2(1f, 1f);
                    ruleRect.offsetMin = new Vector2(0f, -6f);
                    ruleRect.offsetMax = Vector2.zero;
                    Image ruleImage = rule.GetComponent<Image>();
                    if (ruleImage != null)
                    {
                        ruleImage.color = tacticalYellow;
                    }
                }
            }

            if (view.Title != null)
            {
                view.Title.rectTransform.anchoredPosition = new Vector2(34f, -24f);
                view.Title.rectTransform.sizeDelta = new Vector2(792f, 40f);
                view.Title.color = inkBlack;
            }

            if (view.Subtitle != null)
            {
                view.Subtitle.rectTransform.anchoredPosition = new Vector2(34f, -68f);
                view.Subtitle.rectTransform.sizeDelta = new Vector2(792f, 24f);
                view.Subtitle.fontSize = 16;
                view.Subtitle.color = mutedSlate;
            }

            if (view.Buttons != null)
            {
                for (int i = 0; i < view.Buttons.Length; i++)
                {
                    Button btn = view.Buttons[i];
                    if (btn == null)
                    {
                        continue;
                    }

                    RectTransform optRect = btn.GetComponent<RectTransform>();
                    if (optRect != null)
                    {
                        optRect.anchoredPosition = new Vector2(34f, -106f - (i * 194f));
                        optRect.sizeDelta = new Vector2(792f, 176f);
                    }

                    Image optImage = btn.GetComponent<Image>();
                    if (optImage != null)
                    {
                        optImage.color = cardBg;
                    }

                    Outline optOutline = btn.GetComponent<Outline>();
                    if (optOutline == null)
                    {
                        optOutline = btn.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                    }
                    optOutline.effectColor = cardOutline;
                    optOutline.effectDistance = new Vector2(1.5f, -1.5f);

                    ColorBlock colors = btn.colors;
                    colors.normalColor = Color.white;
                    colors.highlightedColor = new Color(1f, 0.98f, 0.90f, 1f);
                    colors.pressedColor = new Color(0.90f, 0.89f, 0.86f, 1f);
                    colors.disabledColor = new Color(0.78f, 0.78f, 0.80f, 0.72f);
                    btn.colors = colors;

                    Transform accent = btn.transform.Find("Accent");
                    if (accent != null)
                    {
                        Image accentImg = accent.GetComponent<Image>();
                        if (accentImg != null)
                        {
                            accentImg.color = tacticalYellow;
                        }
                    }

                    if (view.Names != null && i < view.Names.Length && view.Names[i] != null)
                    {
                        view.Names[i].rectTransform.anchoredPosition = new Vector2(24f, -14f);
                        view.Names[i].fontSize = 24;
                        view.Names[i].color = inkBlack;
                    }

                    if (view.Metas != null && i < view.Metas.Length && view.Metas[i] != null)
                    {
                        view.Metas[i].rectTransform.anchoredPosition = new Vector2(24f, -50f);
                        view.Metas[i].color = mutedSlate;
                    }

                    if (view.Details != null && i < view.Details.Length && view.Details[i] != null)
                    {
                        view.Details[i].rectTransform.anchoredPosition = new Vector2(24f, -78f);
                        view.Details[i].rectTransform.sizeDelta = new Vector2(736f, 86f);
                        view.Details[i].color = bodyInk;
                        view.Details[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                        view.Details[i].verticalOverflow = VerticalWrapMode.Truncate;
                        view.Details[i].lineSpacing = 1.15f;
                    }

                    Text take = btn.transform.Find("Take")?.GetComponent<Text>();
                    if (take != null)
                    {
                        take.rectTransform.anchoredPosition = new Vector2(620f, -16f);
                        take.color = btn.interactable
                            ? new Color(0.76f, 0.49f, 0.02f, 1f)
                            : new Color(0.55f, 0.58f, 0.62f, 1f);
                    }
                }
            }
        }

        /// <summary>事件面板：标题 + 三个可选项 + 「走开」（R-EVT-002、R-EVT-003）。</summary>
        public static BoardHudEventView CreateEventView(Transform parent, Font font)
        {
            const int optionCount = 3;

            GameObject overlay = new GameObject(
                "EventOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.82f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "EventPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(840f, 580f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.048f, 0.078f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "事件",
                font,
                30,
                FontStyle.Bold,
                new Vector2(34f, -24f),
                new Vector2(772f, 40f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text subtitle = CreateText(
                panel,
                "Subtitle",
                "",
                font,
                17,
                FontStyle.Normal,
                new Vector2(34f, -66f),
                new Vector2(772f, 26f),
                TextAnchor.UpperLeft);
            subtitle.color = new Color(0.72f, 0.7f, 0.64f, 1f);
            subtitle.horizontalOverflow = HorizontalWrapMode.Wrap;
            subtitle.verticalOverflow = VerticalWrapMode.Overflow;

            Button[] buttons = new Button[optionCount];
            Text[] names = new Text[optionCount];
            Text[] metas = new Text[optionCount];
            Text[] details = new Text[optionCount];
            Text[] costs = new Text[optionCount];

            for (int index = 0; index < optionCount; index++)
            {
                GameObject optionObject = new GameObject(
                    "EventOption" + index.ToString(),
                    typeof(RectTransform),
                    typeof(Image),
                    typeof(Button),
                    typeof(ProjectArtOfAll.UI.PixelOutline));
                optionObject.transform.SetParent(panel, false);

                RectTransform option = optionObject.GetComponent<RectTransform>();
                option.anchorMin = new Vector2(0f, 1f);
                option.anchorMax = new Vector2(0f, 1f);
                option.pivot = new Vector2(0f, 1f);
                option.anchoredPosition = new Vector2(34f, -104f - (index * 128f));
                option.sizeDelta = new Vector2(772f, 120f);

                Image optionImage = optionObject.GetComponent<Image>();
                optionImage.color = new Color(0.07f, 0.11f, 0.125f, 1f);

                Outline optionOutline = optionObject.GetComponent<Outline>();
                optionOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.42f);
                optionOutline.effectDistance = new Vector2(1f, -1f);

                Button button = optionObject.GetComponent<Button>();
                ColorBlock colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.16f, 1.12f, 1.02f, 1f);
                colors.pressedColor = new Color(0.86f, 0.8f, 0.68f, 1f);
                colors.disabledColor = new Color(0.42f, 0.42f, 0.42f, 0.6f);
                button.colors = colors;

                CreateBar(
                    option,
                    "Accent",
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 0f),
                    new Vector2(6f, 0f),
                    new Color(0.92f, 0.69f, 0.27f, 0.9f));

                names[index] = CreateText(
                    option,
                    "Name",
                    "-",
                    font,
                    24,
                    FontStyle.Bold,
                    new Vector2(26f, -14f),
                    new Vector2(430f, 32f),
                    TextAnchor.UpperLeft);
                names[index].color = new Color(0.96f, 0.92f, 0.82f, 1f);

                metas[index] = CreateText(
                    option,
                    "Meta",
                    "-",
                    font,
                    15,
                    FontStyle.Normal,
                    new Vector2(26f, -50f),
                    new Vector2(440f, 22f),
                    TextAnchor.UpperLeft);
                metas[index].color = new Color(0.72f, 0.7f, 0.64f, 1f);

                details[index] = CreateText(
                    option,
                    "Detail",
                    "-",
                    font,
                    15,
                    FontStyle.Normal,
                    new Vector2(26f, -76f),
                    new Vector2(560f, 40f),
                    TextAnchor.UpperLeft);
                details[index].color = new Color(0.88f, 0.86f, 0.8f, 1f);
                details[index].horizontalOverflow = HorizontalWrapMode.Wrap;
                details[index].verticalOverflow = VerticalWrapMode.Overflow;

                costs[index] = CreateText(
                    option,
                    "Cost",
                    "-",
                    font,
                    17,
                    FontStyle.Bold,
                    new Vector2(604f, -14f),
                    new Vector2(144f, 28f),
                    TextAnchor.UpperRight);
                costs[index].color = new Color(0.92f, 0.69f, 0.27f, 1f);

                buttons[index] = button;
            }

            Button leaveButton = CreateButton(
                panel,
                "LeaveButton",
                "走开",
                font,
                new Vector2(646f, -504f),
                new Vector2(160f, 46f),
                out Text leaveLabel);

            BoardHudEventView view = new BoardHudEventView(
                overlay,
                title,
                subtitle,
                buttons,
                names,
                metas,
                details,
                costs,
                leaveButton,
                leaveLabel);
            ApplyEventStyle(view);
            overlay.SetActive(false);
            return view;
        }

        public static void ApplyEventStyle(BoardHudEventView view)
        {
            if (view == null || view.Overlay == null)
            {
                return;
            }

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
            Color bodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
            Color cardBg = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color cardOutline = new Color(0.07f, 0.08f, 0.10f, 0.85f);
            Color secondaryBtnBg = new Color(0.94f, 0.95f, 0.97f, 1f);

            Transform panelTf = view.Overlay.transform.Find("EventPanel");
            if (panelTf is RectTransform panel)
            {
                panel.sizeDelta = new Vector2(840f, 564f);

                Image panelImage = panel.GetComponent<Image>();
                if (panelImage != null)
                {
                    panelImage.color = Color.white;
                    panelImage.raycastTarget = true;
                }

                Outline panelOutline = panel.GetComponent<Outline>();
                if (panelOutline == null)
                {
                    panelOutline = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                panelOutline.effectColor = inkBlack;
                panelOutline.effectDistance = new Vector2(2f, -2f);

                Shadow panelShadow = panel.GetComponent<Shadow>();
                if (panelShadow == null)
                {
                    panelShadow = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
                }
                panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
                panelShadow.effectDistance = new Vector2(8f, -10f);

                Transform rule = panel.Find("BrassRule");
                if (rule is RectTransform ruleRect)
                {
                    ruleRect.anchorMin = new Vector2(0f, 1f);
                    ruleRect.anchorMax = new Vector2(1f, 1f);
                    ruleRect.offsetMin = new Vector2(0f, -6f);
                    ruleRect.offsetMax = Vector2.zero;
                    Image ruleImage = rule.GetComponent<Image>();
                    if (ruleImage != null)
                    {
                        ruleImage.color = tacticalYellow;
                    }
                }
            }

            if (view.Title != null)
            {
                view.Title.rectTransform.anchoredPosition = new Vector2(34f, -24f);
                view.Title.rectTransform.sizeDelta = new Vector2(772f, 40f);
                view.Title.color = inkBlack;
            }

            if (view.Subtitle != null)
            {
                view.Subtitle.rectTransform.anchoredPosition = new Vector2(34f, -68f);
                view.Subtitle.rectTransform.sizeDelta = new Vector2(772f, 24f);
                view.Subtitle.fontSize = 16;
                view.Subtitle.color = mutedSlate;
            }

            if (view.Buttons != null)
            {
                for (int i = 0; i < view.Buttons.Length; i++)
                {
                    Button btn = view.Buttons[i];
                    if (btn == null)
                    {
                        continue;
                    }

                    RectTransform optRect = btn.GetComponent<RectTransform>();
                    if (optRect != null)
                    {
                        optRect.anchoredPosition = new Vector2(34f, -104f - (i * 124f));
                        optRect.sizeDelta = new Vector2(772f, 114f);
                    }

                    Image optImage = btn.GetComponent<Image>();
                    if (optImage != null)
                    {
                        optImage.color = cardBg;
                    }

                    Outline optOutline = btn.GetComponent<Outline>();
                    if (optOutline == null)
                    {
                        optOutline = btn.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                    }
                    optOutline.effectColor = cardOutline;
                    optOutline.effectDistance = new Vector2(1.5f, -1.5f);

                    ColorBlock colors = btn.colors;
                    colors.normalColor = Color.white;
                    colors.highlightedColor = new Color(1f, 0.98f, 0.90f, 1f);
                    colors.pressedColor = new Color(0.90f, 0.89f, 0.86f, 1f);
                    colors.disabledColor = new Color(0.78f, 0.78f, 0.80f, 0.72f);
                    btn.colors = colors;

                    Transform accent = btn.transform.Find("Accent");
                    if (accent != null)
                    {
                        Image accentImg = accent.GetComponent<Image>();
                        if (accentImg != null)
                        {
                            accentImg.color = tacticalYellow;
                        }
                    }

                    if (view.Names != null && i < view.Names.Length && view.Names[i] != null)
                    {
                        view.Names[i].rectTransform.anchoredPosition = new Vector2(24f, -12f);
                        view.Names[i].fontSize = 22;
                        view.Names[i].color = inkBlack;
                    }

                    if (view.Metas != null && i < view.Metas.Length && view.Metas[i] != null)
                    {
                        view.Metas[i].rectTransform.anchoredPosition = new Vector2(24f, -44f);
                        view.Metas[i].color = mutedSlate;
                    }

                    if (view.Details != null && i < view.Details.Length && view.Details[i] != null)
                    {
                        view.Details[i].rectTransform.anchoredPosition = new Vector2(24f, -70f);
                        view.Details[i].color = bodyInk;
                    }
                }
            }

            if (view.LeaveButton != null)
            {
                RectTransform leaveRect = view.LeaveButton.GetComponent<RectTransform>();
                if (leaveRect != null)
                {
                    leaveRect.anchorMin = new Vector2(1f, 0f);
                    leaveRect.anchorMax = new Vector2(1f, 0f);
                    leaveRect.pivot = new Vector2(1f, 0f);
                    leaveRect.anchoredPosition = new Vector2(-34f, 26f);
                    leaveRect.sizeDelta = new Vector2(160f, 46f);
                }

                Image leaveImg = view.LeaveButton.GetComponent<Image>();
                if (leaveImg != null)
                {
                    leaveImg.color = secondaryBtnBg;
                }

                Outline leaveOutline = view.LeaveButton.GetComponent<Outline>();
                if (leaveOutline == null)
                {
                    leaveOutline = view.LeaveButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                leaveOutline.effectColor = inkBlack;
                leaveOutline.effectDistance = new Vector2(2f, -2f);

                ColorBlock leaveColors = view.LeaveButton.colors;
                leaveColors.normalColor = Color.white;
                leaveColors.highlightedColor = new Color(1f, 0.98f, 0.90f, 1f);
                leaveColors.pressedColor = new Color(0.86f, 0.87f, 0.89f, 1f);
                leaveColors.disabledColor = new Color(0.75f, 0.75f, 0.76f, 0.7f);
                view.LeaveButton.colors = leaveColors;
            }

            if (view.LeaveLabel != null)
            {
                view.LeaveLabel.text = "走开";
                view.LeaveLabel.fontSize = 20;
                view.LeaveLabel.fontStyle = FontStyle.Bold;
                view.LeaveLabel.alignment = TextAnchor.MiddleCenter;
                view.LeaveLabel.color = inkBlack;
                view.LeaveLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                view.LeaveLabel.verticalOverflow = VerticalWrapMode.Overflow;
                RectTransform labelRect = view.LeaveLabel.rectTransform;
                labelRect.pivot = new Vector2(0.5f, 0.5f);
                Stretch(labelRect);
            }
        }

        /// <summary>商店面板。3 张货 + 重掷 + 离开，价格与刷新规则取自规则书 §2.5。</summary>
        public static BoardHudShopView CreateShopView(Transform parent, Font font)
        {
            const int offerCount = 3;

            GameObject overlay = new GameObject(
                "ShopOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.82f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "ShopPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(900f, 620f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.048f, 0.078f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "商店",
                font,
                28,
                FontStyle.Bold,
                new Vector2(34f, -22f),
                new Vector2(760f, 40f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text subtitle = CreateText(
                panel,
                "Subtitle",
                "珍宝售价 1c=2碎片 2c=4碎片 3c=8碎片",
                font,
                16,
                FontStyle.Normal,
                new Vector2(34f, -62f),
                new Vector2(832f, 24f),
                TextAnchor.UpperLeft);
            subtitle.color = new Color(0.72f, 0.7f, 0.64f, 1f);
            subtitle.horizontalOverflow = HorizontalWrapMode.Wrap;

            Button[] buttons = new Button[offerCount];
            Text[] names = new Text[offerCount];
            Text[] metas = new Text[offerCount];
            Text[] details = new Text[offerCount];
            Text[] prices = new Text[offerCount];

            for (int index = 0; index < offerCount; index++)
            {
                GameObject optionObject = new GameObject(
                    "ShopOffer" + index.ToString(),
                    typeof(RectTransform),
                    typeof(Image),
                    typeof(Button),
                    typeof(ProjectArtOfAll.UI.PixelOutline));
                optionObject.transform.SetParent(panel, false);

                RectTransform option = optionObject.GetComponent<RectTransform>();
                option.anchorMin = new Vector2(0f, 1f);
                option.anchorMax = new Vector2(0f, 1f);
                option.pivot = new Vector2(0f, 1f);
                option.anchoredPosition = new Vector2(34f, -96f - (index * 146f));
                option.sizeDelta = new Vector2(832f, 132f);

                Image optionImage = optionObject.GetComponent<Image>();
                optionImage.color = new Color(0.07f, 0.11f, 0.125f, 1f);

                Outline optionOutline = optionObject.GetComponent<Outline>();
                optionOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.42f);
                optionOutline.effectDistance = new Vector2(1f, -1f);

                Button button = optionObject.GetComponent<Button>();
                ColorBlock colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.16f, 1.12f, 1.02f, 1f);
                colors.pressedColor = new Color(0.86f, 0.8f, 0.68f, 1f);
                colors.disabledColor = new Color(0.42f, 0.42f, 0.42f, 0.6f);
                button.colors = colors;

                CreateBar(
                    option,
                    "Accent",
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 0f),
                    new Vector2(6f, 0f),
                    new Color(0.92f, 0.69f, 0.27f, 0.9f));

                names[index] = CreateText(
                    option,
                    "Name",
                    "-",
                    font,
                    26,
                    FontStyle.Bold,
                    new Vector2(26f, -12f),
                    new Vector2(430f, 34f),
                    TextAnchor.UpperLeft);
                names[index].color = new Color(0.96f, 0.92f, 0.82f, 1f);

                metas[index] = CreateText(
                    option,
                    "Meta",
                    "-",
                    font,
                    16,
                    FontStyle.Normal,
                    new Vector2(26f, -50f),
                    new Vector2(600f, 22f),
                    TextAnchor.UpperLeft);
                metas[index].color = new Color(0.72f, 0.7f, 0.64f, 1f);

                details[index] = CreateText(
                    option,
                    "Detail",
                    "-",
                    font,
                    15,
                    FontStyle.Normal,
                    new Vector2(26f, -78f),
                    new Vector2(650f, 46f),
                    TextAnchor.UpperLeft);
                details[index].color = new Color(0.88f, 0.86f, 0.8f, 1f);
                details[index].horizontalOverflow = HorizontalWrapMode.Wrap;

                prices[index] = CreateText(
                    option,
                    "Price",
                    "-",
                    font,
                    22,
                    FontStyle.Bold,
                    new Vector2(690f, -14f),
                    new Vector2(120f, 34f),
                    TextAnchor.UpperRight);
                prices[index].color = new Color(0.92f, 0.69f, 0.27f, 1f);

                buttons[index] = button;
            }

            GameObject rerollObject = new GameObject(
                "RerollButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            rerollObject.transform.SetParent(panel, false);
            RectTransform rerollRect = rerollObject.GetComponent<RectTransform>();
            rerollRect.anchorMin = new Vector2(0f, 0f);
            rerollRect.anchorMax = new Vector2(0f, 0f);
            rerollRect.pivot = new Vector2(0f, 0f);
            rerollRect.anchoredPosition = new Vector2(34f, 30f);
            rerollRect.sizeDelta = new Vector2(250f, 48f);
            rerollObject.GetComponent<Image>().color = new Color(0.16f, 0.2f, 0.18f, 1f);
            rerollObject.GetComponent<Outline>().effectColor =
                new Color(0.86f, 0.68f, 0.35f, 0.42f);
            Button rerollButton = rerollObject.GetComponent<Button>();
            ColorBlock rerollColors = rerollButton.colors;
            rerollColors.normalColor = Color.white;
            rerollColors.highlightedColor = new Color(1.12f, 1.12f, 1.04f, 1f);
            rerollColors.pressedColor = new Color(0.84f, 0.80f, 0.70f, 1f);
            rerollColors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.90f);
            rerollButton.colors = rerollColors;
            Text rerollLabel = CreateText(
                rerollObject.transform,
                "Label",
                "重掷*1 · 2 碎片",
                font,
                18,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(250f, 48f),
                TextAnchor.MiddleCenter);
            rerollLabel.rectTransform.anchorMin = Vector2.zero;
            rerollLabel.rectTransform.anchorMax = Vector2.one;
            rerollLabel.rectTransform.offsetMin = Vector2.zero;
            rerollLabel.rectTransform.offsetMax = Vector2.zero;
            rerollLabel.color = new Color(0.92f, 0.84f, 0.66f, 1f);

            GameObject leaveObject = new GameObject(
                "LeaveButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            leaveObject.transform.SetParent(panel, false);
            RectTransform leaveRect = leaveObject.GetComponent<RectTransform>();
            leaveRect.anchorMin = new Vector2(1f, 0f);
            leaveRect.anchorMax = new Vector2(1f, 0f);
            leaveRect.pivot = new Vector2(1f, 0f);
            leaveRect.anchoredPosition = new Vector2(-34f, 30f);
            leaveRect.sizeDelta = new Vector2(226f, 48f);
            leaveObject.GetComponent<Image>().color = new Color(0.2f, 0.16f, 0.1f, 1f);
            leaveObject.GetComponent<Outline>().effectColor =
                new Color(0.92f, 0.69f, 0.27f, 0.6f);
            Button leaveButton = leaveObject.GetComponent<Button>();
            Text leaveLabel = CreateText(
                leaveObject.transform,
                "Label",
                "不买了",
                font,
                18,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(226f, 48f),
                TextAnchor.MiddleCenter);
            leaveLabel.rectTransform.anchorMin = Vector2.zero;
            leaveLabel.rectTransform.anchorMax = Vector2.one;
            leaveLabel.rectTransform.offsetMin = Vector2.zero;
            leaveLabel.rectTransform.offsetMax = Vector2.zero;
            leaveLabel.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            BoardHudShopView view = new BoardHudShopView(
                overlay,
                title,
                subtitle,
                buttons,
                names,
                metas,
                details,
                prices,
                rerollButton,
                rerollLabel,
                leaveButton,
                leaveLabel);
            ApplyShopStyle(view);
            overlay.SetActive(false);
            return view;
        }

        public static void ApplyShopStyle(BoardHudShopView view)
        {
            if (view == null || view.Overlay == null)
            {
                return;
            }

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
            Color bodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
            Color cardBg = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color cardOutline = new Color(0.07f, 0.08f, 0.10f, 0.85f);
            Color secondaryBtnBg = new Color(0.94f, 0.95f, 0.97f, 1f);

            Transform panelTf = view.Overlay.transform.Find("ShopPanel");
            if (panelTf is RectTransform panel)
            {
                panel.sizeDelta = new Vector2(900f, 620f);

                Image panelImage = panel.GetComponent<Image>();
                if (panelImage != null)
                {
                    panelImage.color = Color.white;
                    panelImage.raycastTarget = true;
                }

                Outline panelOutline = panel.GetComponent<Outline>();
                if (panelOutline == null)
                {
                    panelOutline = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                panelOutline.effectColor = inkBlack;
                panelOutline.effectDistance = new Vector2(2f, -2f);

                Shadow panelShadow = panel.GetComponent<Shadow>();
                if (panelShadow == null)
                {
                    panelShadow = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
                }
                panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
                panelShadow.effectDistance = new Vector2(8f, -10f);

                Transform rule = panel.Find("BrassRule");
                if (rule is RectTransform ruleRect)
                {
                    ruleRect.anchorMin = new Vector2(0f, 1f);
                    ruleRect.anchorMax = new Vector2(1f, 1f);
                    ruleRect.offsetMin = new Vector2(0f, -6f);
                    ruleRect.offsetMax = Vector2.zero;
                    Image ruleImage = rule.GetComponent<Image>();
                    if (ruleImage != null)
                    {
                        ruleImage.color = tacticalYellow;
                    }
                }
            }

            if (view.Title != null)
            {
                view.Title.color = inkBlack;
            }

            if (view.Subtitle != null)
            {
                view.Subtitle.color = mutedSlate;
            }

            if (view.Buttons != null)
            {
                for (int i = 0; i < view.Buttons.Length; i++)
                {
                    Button btn = view.Buttons[i];
                    if (btn == null)
                    {
                        continue;
                    }

                    Image optImage = btn.GetComponent<Image>();
                    if (optImage != null)
                    {
                        optImage.color = cardBg;
                    }

                    Outline optOutline = btn.GetComponent<Outline>();
                    if (optOutline == null)
                    {
                        optOutline = btn.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                    }
                    optOutline.effectColor = cardOutline;
                    optOutline.effectDistance = new Vector2(1.5f, -1.5f);

                    ColorBlock colors = btn.colors;
                    colors.normalColor = Color.white;
                    colors.highlightedColor = new Color(1f, 0.98f, 0.90f, 1f);
                    colors.pressedColor = new Color(0.90f, 0.89f, 0.86f, 1f);
                    colors.disabledColor = new Color(0.78f, 0.78f, 0.80f, 0.72f);
                    btn.colors = colors;

                    Transform accent = btn.transform.Find("Accent");
                    if (accent != null)
                    {
                        Image accentImg = accent.GetComponent<Image>();
                        if (accentImg != null)
                        {
                            accentImg.color = tacticalYellow;
                        }
                    }

                    if (view.Names != null && i < view.Names.Length && view.Names[i] != null)
                    {
                        view.Names[i].color = inkBlack;
                    }

                    if (view.Metas != null && i < view.Metas.Length && view.Metas[i] != null)
                    {
                        view.Metas[i].color = mutedSlate;
                    }

                    if (view.Details != null && i < view.Details.Length && view.Details[i] != null)
                    {
                        view.Details[i].color = bodyInk;
                        view.Details[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                        view.Details[i].verticalOverflow = VerticalWrapMode.Truncate;
                        view.Details[i].lineSpacing = 1.15f;
                    }
                }
            }

            if (view.RerollButton != null)
            {
                Outline rerollOutline = view.RerollButton.GetComponent<Outline>();
                if (rerollOutline == null)
                {
                    rerollOutline = view.RerollButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                rerollOutline.effectColor = inkBlack;
                rerollOutline.effectDistance = new Vector2(2f, -2f);

                ColorBlock rerollColors = view.RerollButton.colors;
                rerollColors.normalColor = Color.white;
                rerollColors.highlightedColor = new Color(1f, 0.94f, 0.72f, 1f);
                rerollColors.pressedColor = new Color(0.84f, 0.67f, 0.05f, 1f);
                rerollColors.disabledColor = Color.white;
                view.RerollButton.colors = rerollColors;
            }

            if (view.RerollLabel != null)
            {
                view.RerollLabel.alignment = TextAnchor.MiddleCenter;
                view.RerollLabel.verticalOverflow = VerticalWrapMode.Overflow;
                view.RerollLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                Stretch(view.RerollLabel.rectTransform);
            }

            if (view.LeaveButton != null)
            {
                Image leaveImg = view.LeaveButton.GetComponent<Image>();
                if (leaveImg != null)
                {
                    leaveImg.color = secondaryBtnBg;
                }

                Outline leaveOutline = view.LeaveButton.GetComponent<Outline>();
                if (leaveOutline == null)
                {
                    leaveOutline = view.LeaveButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                leaveOutline.effectColor = inkBlack;
                leaveOutline.effectDistance = new Vector2(2f, -2f);

                ColorBlock leaveColors = view.LeaveButton.colors;
                leaveColors.normalColor = Color.white;
                leaveColors.highlightedColor = new Color(1f, 0.98f, 0.90f, 1f);
                leaveColors.pressedColor = new Color(0.86f, 0.87f, 0.89f, 1f);
                leaveColors.disabledColor = new Color(0.75f, 0.75f, 0.76f, 0.7f);
                view.LeaveButton.colors = leaveColors;
            }

            if (view.LeaveLabel != null)
            {
                view.LeaveLabel.color = inkBlack;
                view.LeaveLabel.alignment = TextAnchor.MiddleCenter;
                view.LeaveLabel.verticalOverflow = VerticalWrapMode.Overflow;
                view.LeaveLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                Stretch(view.LeaveLabel.rectTransform);
            }
        }

        public static BoardHudCombatResultView CreateCombatResultView(
            Transform parent,
            Font font)
        {
            GameObject overlay = new GameObject(
                "CombatResultOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.86f);

            // 结算面板不挡操作：遮罩不吃射线，玩家看完可以继续掷骰。
            overlayImage.raycastTarget = false;

            GameObject panelObject = new GameObject(
                "CombatResultPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(560f, 300f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = Color.white;
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.07f, 0.08f, 0.10f, 1f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panelObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -6f),
                new Vector2(0f, 0f),
                new Color(0.97f, 0.78f, 0.06f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "战斗结算",
                font,
                34,
                FontStyle.Bold,
                new Vector2(40f, -34f),
                new Vector2(480f, 46f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.12f, 0.56f, 0.28f, 1f);

            Text subtitle = CreateText(
                panel,
                "Subtitle",
                string.Empty,
                font,
                20,
                FontStyle.Normal,
                new Vector2(40f, -92f),
                new Vector2(480f, 30f),
                TextAnchor.UpperLeft);
            subtitle.color = new Color(0.42f, 0.46f, 0.52f, 1f);

            Text body = CreateText(
                panel,
                "Body",
                string.Empty,
                font,
                22,
                FontStyle.Bold,
                new Vector2(40f, -138f),
                new Vector2(480f, 36f),
                TextAnchor.UpperLeft);
            body.color = new Color(0.07f, 0.08f, 0.10f, 1f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Truncate;
            body.lineSpacing = 1.2f;

            Button closeButton = CreateButton(
                panel,
                "CloseButton",
                "继续",
                font,
                new Vector2(190f, -214f),
                new Vector2(180f, 50f),
                out Text closeLabel);

            BoardHudCombatResultView view = new BoardHudCombatResultView(
                overlay,
                panel,
                title,
                subtitle,
                body,
                closeButton,
                closeLabel);
            ApplyCombatResultStyle(view);
            overlay.SetActive(false);
            return view;
        }

        public static void ApplyCombatResultStyle(BoardHudCombatResultView view)
        {
            if (view == null || view.Panel == null)
            {
                return;
            }

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);

            RectTransform panel = view.Panel;
            panel.sizeDelta = new Vector2(560f, 300f);

            Image panelImage = panel.GetComponent<Image>();
            if (panelImage != null)
            {
                panelImage.color = Color.white;
                panelImage.raycastTarget = true;
            }

            Outline panelOutline = panel.GetComponent<Outline>();
            if (panelOutline == null)
            {
                panelOutline = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }
            panelOutline.effectColor = inkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panel.GetComponent<Shadow>();
            if (panelShadow == null)
            {
                panelShadow = panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            Transform rule = panel.Find("BrassRule");
            if (rule is RectTransform ruleRect)
            {
                ruleRect.anchorMin = new Vector2(0f, 1f);
                ruleRect.anchorMax = new Vector2(1f, 1f);
                ruleRect.offsetMin = new Vector2(0f, -6f);
                ruleRect.offsetMax = Vector2.zero;
                Image ruleImage = rule.GetComponent<Image>();
                if (ruleImage != null)
                {
                    ruleImage.color = tacticalYellow;
                }
            }

            if (view.Title != null)
            {
                view.Title.rectTransform.anchoredPosition = new Vector2(40f, -34f);
                view.Title.rectTransform.sizeDelta = new Vector2(480f, 46f);
                view.Title.fontSize = 34;
                view.Title.fontStyle = FontStyle.Bold;
                view.Title.alignment = TextAnchor.UpperLeft;
            }

            if (view.Subtitle != null)
            {
                view.Subtitle.rectTransform.anchoredPosition = new Vector2(40f, -92f);
                view.Subtitle.rectTransform.sizeDelta = new Vector2(480f, 30f);
                view.Subtitle.fontSize = 20;
                view.Subtitle.fontStyle = FontStyle.Normal;
                view.Subtitle.alignment = TextAnchor.UpperLeft;
                view.Subtitle.color = mutedSlate;
            }

            if (view.Body != null)
            {
                view.Body.rectTransform.anchoredPosition = new Vector2(40f, -138f);
                view.Body.rectTransform.sizeDelta = new Vector2(480f, 36f);
                view.Body.fontSize = 22;
                view.Body.fontStyle = FontStyle.Bold;
                view.Body.alignment = TextAnchor.UpperLeft;
                view.Body.color = inkBlack;
            }

            if (view.CloseButton != null)
            {
                RectTransform closeRect = view.CloseButton.GetComponent<RectTransform>();
                if (closeRect != null)
                {
                    closeRect.anchoredPosition = new Vector2(190f, -214f);
                    closeRect.sizeDelta = new Vector2(180f, 50f);
                }

                Image closeImage = view.CloseButton.GetComponent<Image>();
                if (closeImage != null)
                {
                    closeImage.color = tacticalYellow;
                }

                Outline closeOutline = view.CloseButton.GetComponent<Outline>();
                if (closeOutline == null)
                {
                    closeOutline = view.CloseButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                closeOutline.effectColor = inkBlack;
                closeOutline.effectDistance = new Vector2(2f, -2f);

                ColorBlock colors = view.CloseButton.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1f, 0.94f, 0.72f, 1f);
                colors.pressedColor = new Color(0.84f, 0.67f, 0.05f, 1f);
                colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
                view.CloseButton.colors = colors;
            }

            if (view.CloseLabel != null)
            {
                view.CloseLabel.text = "继续";
                view.CloseLabel.color = inkBlack;
            }
        }

        public static GameObject CreateCardSectionHeader(
            Transform content,
            Font font,
            float top,
            float width,
            string label)
        {
            GameObject header = new GameObject(
                "CardSectionHeader",
                typeof(RectTransform));
            header.transform.SetParent(content, false);

            RectTransform rect = header.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(width, 26f);

            Text text = CreateText(
                header.transform,
                "Label",
                label,
                font,
                17,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(width, 26f),
                TextAnchor.UpperLeft);
            text.color = new Color(0.92f, 0.69f, 0.27f, 1f);
            return header;
        }

        public static GameObject CreateCardRow(
            Transform content,
            Font font,
            float top,
            float width,
            float height,
            out Text name,
            out Text meta,
            out Text detail)
        {
            GameObject row = new GameObject(
                "CardRow",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            row.transform.SetParent(content, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(width, height);

            Image image = row.GetComponent<Image>();
            image.color = new Color(0.094f, 0.133f, 0.145f, 0.96f);
            image.raycastTarget = false;

            Outline outline = row.GetComponent<Outline>();
            outline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.3f);
            outline.effectDistance = new Vector2(1f, -1f);

            name = CreateText(
                row.transform,
                "Name",
                string.Empty,
                font,
                21,
                FontStyle.Bold,
                new Vector2(14f, -6f),
                new Vector2(310f, 26f),
                TextAnchor.UpperLeft);
            name.color = new Color(0.96f, 0.93f, 0.84f, 1f);

            meta = CreateText(
                row.transform,
                "Meta",
                string.Empty,
                font,
                15,
                FontStyle.Normal,
                new Vector2(14f, -32f),
                new Vector2(310f, 22f),
                TextAnchor.UpperLeft);
            meta.color = new Color(0.77f, 0.74f, 0.66f, 1f);

            detail = CreateText(
                row.transform,
                "Detail",
                string.Empty,
                font,
                15,
                FontStyle.Normal,
                new Vector2(332f, -8f),
                new Vector2(width - 348f, height - 12f),
                TextAnchor.UpperLeft);
            detail.color = new Color(0.86f, 0.86f, 0.8f, 1f);
            detail.horizontalOverflow = HorizontalWrapMode.Wrap;
            detail.verticalOverflow = VerticalWrapMode.Truncate;
            return row;
        }

        /// <summary>整个进程共用一份经过预热与重排保护的动态字体。</summary>
        public static Font CreateFont()
        {
            return DynamicFontGuard.GetUiFont();
        }

        private static Text CreateLoadoutText(
            Transform parent,
            string name,
            Font font,
            Vector2 anchoredPosition)
        {
            Text loadout = CreateText(
                parent,
                name,
                string.Empty,
                font,
                19,
                FontStyle.Normal,
                anchoredPosition,
                new Vector2(390f, 150f),
                TextAnchor.UpperLeft);
            loadout.color = new Color(0.88f, 0.88f, 0.83f, 1f);
            loadout.horizontalOverflow = HorizontalWrapMode.Wrap;
            loadout.verticalOverflow = VerticalWrapMode.Truncate;
            loadout.lineSpacing = 1.2f;
            return loadout;
        }

        private static Button CreateButton(
            Transform parent,
            string name,
            string labelValue,
            Font font,
            Vector2 anchoredPosition,
            Vector2 size,
            out Text label)
        {
            GameObject buttonObject = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            buttonObject.transform.SetParent(parent, false);

            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.89f, 0.64f, 0.20f, 1f);

            Outline outline = buttonObject.GetComponent<Outline>();
            outline.effectColor = new Color(1f, 0.91f, 0.65f, 0.72f);
            outline.effectDistance = new Vector2(1f, -1f);

            Button button = buttonObject.GetComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.95f, 0.78f, 1f);
            colors.pressedColor = new Color(0.76f, 0.49f, 0.11f, 1f);
            colors.disabledColor = new Color(0.42f, 0.43f, 0.40f, 1f);
            colors.colorMultiplier = 1f;
            button.colors = colors;

            label = CreateText(
                buttonObject.transform,
                "Label",
                labelValue,
                font,
                23,
                FontStyle.Bold,
                Vector2.zero,
                size,
                TextAnchor.MiddleCenter);
            label.color = new Color(0.055f, 0.074f, 0.075f, 1f);
            label.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform labelRect = label.rectTransform;
            labelRect.pivot = new Vector2(0.5f, 0.5f);
            Stretch(labelRect);
            return button;
        }

        /// <summary>左侧居中的测试 UI 开关；面板默认收起，由这个按钮统一切换。</summary>
        public static Button CreateDebugToggleButton(
            RectTransform parent,
            Font font,
            string objectName = "TestUiToggle",
            string labelText = "调试",
            float left = 16f)
        {
            GameObject buttonObject = CreateBar(
                parent,
                objectName,
                new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f),
                new Vector2(left, -32f),
                new Vector2(left + 64f, 32f),
                new Color(0.89f, 0.64f, 0.20f, 1f));
            buttonObject.transform.SetAsLastSibling();

            Image image = buttonObject.GetComponent<Image>();
            image.raycastTarget = true;

            Outline outline = buttonObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = new Color(1f, 0.91f, 0.65f, 0.82f);
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = buttonObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.95f, 0.78f, 1f);
            colors.pressedColor = new Color(0.76f, 0.49f, 0.11f, 1f);
            colors.disabledColor = new Color(0.42f, 0.43f, 0.40f, 1f);
            button.colors = colors;
            button.targetGraphic = image;

            Text label = CreateText(
                buttonObject.transform,
                "Label",
                labelText,
                font,
                15,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(64f, 64f),
                TextAnchor.MiddleCenter);
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            label.color = new Color(0.055f, 0.074f, 0.075f, 1f);
            return button;
        }

        internal static Text CreateText(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Vector2 anchoredPosition,
            Vector2 size,
            TextAnchor alignment)
        {
            GameObject textObject = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Text));
            textObject.transform.SetParent(parent, false);

            RectTransform rect = textObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            Text text = textObject.GetComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = new Color(0.94f, 0.93f, 0.88f, 1f);
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        internal static GameObject CreateBar(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            Color color)
        {
            GameObject bar = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image));
            bar.transform.SetParent(parent, false);

            RectTransform rect = bar.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Image image = bar.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return bar;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// R-NORMA-003：升级后必须从两条路线中选下一条，选定前不能继续下一位玩家。
        /// 浮层没有关闭按钮，遮罩吃射线，避免误触到棋盘。
        /// </summary>
        public static BoardNormaChoiceView CreateNormaChoiceView(
            Transform parent,
            Font font)
        {
            GameObject overlay = new GameObject(
                "NormaChoiceOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.68f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "NormaChoicePanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(760f, 370f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.055f, 0.082f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.76f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "升级成功 · 选择下一级条件",
                font,
                34,
                FontStyle.Bold,
                new Vector2(36f, -26f),
                new Vector2(688f, 46f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text body = CreateText(
                panel,
                "Body",
                "下一级只能选择一条 Norma 路线，选定后到下次升级前不能更改。",
                font,
                20,
                FontStyle.Normal,
                new Vector2(36f, -82f),
                new Vector2(688f, 118f),
                TextAnchor.UpperLeft);
            body.color = new Color(0.90f, 0.88f, 0.82f, 1f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.22f;

            Button shardButton = CreateButton(
                panel,
                "ShardNormaButton",
                "碎片 Norma\n目标：持有 14 碎片",
                font,
                new Vector2(36f, -232f),
                new Vector2(326f, 92f),
                out Text shardLabel);
            Image shardImage = shardButton.GetComponent<Image>();
            shardImage.color = new Color(0.16f, 0.29f, 0.34f, 1f);
            Outline shardOutline = shardButton.GetComponent<Outline>();
            shardOutline.effectColor = new Color(0.50f, 0.82f, 0.91f, 0.74f);
            shardLabel.color = new Color(0.95f, 0.94f, 0.88f, 1f);
            shardLabel.lineSpacing = 1.16f;

            Button winsButton = CreateButton(
                panel,
                "WinsNormaButton",
                "胜场 Norma\n目标：累计 4 胜场",
                font,
                new Vector2(398f, -232f),
                new Vector2(326f, 92f),
                out Text winsLabel);
            Image winsImage = winsButton.GetComponent<Image>();
            winsImage.color = new Color(0.34f, 0.25f, 0.10f, 1f);
            Outline winsOutline = winsButton.GetComponent<Outline>();
            winsOutline.effectColor = new Color(0.94f, 0.72f, 0.30f, 0.78f);
            winsLabel.color = new Color(0.98f, 0.92f, 0.76f, 1f);
            winsLabel.lineSpacing = 1.16f;

            overlay.SetActive(false);
            return new BoardNormaChoiceView(
                overlay,
                panel,
                title,
                body,
                shardButton,
                shardLabel,
                winsButton,
                winsLabel);
        }

        /// <summary>
        /// 「经过自己的家」二选一浮层：停在家做升级结算，或者放弃剩余点数继续走。
        /// 遮罩吃射线，所以弹出时下面的骰子/卡槽都点不到。
        /// </summary>
        public static BoardHomeStopView CreateHomeStopView(
            Transform parent,
            Font font)
        {
            GameObject overlay = new GameObject(
                "HomeStopOverlay",
                typeof(RectTransform),
                typeof(Image));
            overlay.transform.SetParent(parent, false);
            Stretch(overlay.GetComponent<RectTransform>());

            Image overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(0.01f, 0.018f, 0.022f, 0.62f);
            overlayImage.raycastTarget = true;

            GameObject panelObject = new GameObject(
                "HomeStopPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            panelObject.transform.SetParent(overlay.transform, false);

            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(680f, 300f);

            Image panelImage = panelObject.GetComponent<Image>();
            panelImage.color = new Color(0.055f, 0.082f, 0.09f, 0.99f);
            panelImage.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = new Color(0.86f, 0.68f, 0.35f, 0.72f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            CreateBar(
                panel,
                "BrassRule",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, 5f),
                new Vector2(0f, 0f),
                new Color(0.92f, 0.69f, 0.27f, 1f));

            Text title = CreateText(
                panel,
                "Title",
                "经过自己的家",
                font,
                34,
                FontStyle.Bold,
                new Vector2(36f, -26f),
                new Vector2(608f, 46f),
                TextAnchor.UpperLeft);
            title.color = new Color(0.96f, 0.88f, 0.69f, 1f);

            Text body = CreateText(
                panel,
                "Body",
                "要停在这里做升级结算吗？停下会放弃这一轮剩余的点数。",
                font,
                22,
                FontStyle.Normal,
                new Vector2(36f, -84f),
                new Vector2(608f, 96f),
                TextAnchor.UpperLeft);
            body.color = new Color(0.90f, 0.88f, 0.82f, 1f);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.25f;

            Button stopButton = CreateButton(
                panel,
                "StopButton",
                "停在家",
                font,
                new Vector2(36f, -202f),
                new Vector2(280f, 60f),
                out Text stopLabel);
            Button continueButton = CreateButton(
                panel,
                "ContinueButton",
                "继续前进",
                font,
                new Vector2(364f, -202f),
                new Vector2(280f, 60f),
                out Text continueLabel);

            ColorBlock continueColors = continueButton.colors;
            continueColors.normalColor = Color.white;
            continueButton.colors = continueColors;

            // 「继续前进」是次要动作：底色换成中性灰，免得和「停在家」的金色抢注意力。
            Image continueImage = continueButton.GetComponent<Image>();
            continueImage.color = new Color(0.22f, 0.24f, 0.25f, 1f);

            Outline continueOutline = continueButton.GetComponent<Outline>();
            continueOutline.effectColor = new Color(0.60f, 0.64f, 0.60f, 0.55f);

            continueLabel.color = new Color(0.90f, 0.90f, 0.86f, 1f);

            overlay.SetActive(false);
            return new BoardHomeStopView(
                overlay,
                panel,
                title,
                body,
                stopButton,
                stopLabel,
                continueButton,
                continueLabel);
        }
    }

    /// <summary>升级后选择下一级 Norma 的浮层句柄。</summary>
    [Serializable]
    public sealed class BoardNormaChoiceView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text title;
        [SerializeField] private Text body;
        [SerializeField] private Button shardButton;
        [SerializeField] private Text shardLabel;
        [SerializeField] private Button winsButton;
        [SerializeField] private Text winsLabel;

        public BoardNormaChoiceView(
            GameObject overlay,
            RectTransform panel,
            Text title,
            Text body,
            Button shardButton,
            Text shardLabel,
            Button winsButton,
            Text winsLabel)
        {
            this.overlay = overlay;
            this.panel = panel;
            this.title = title;
            this.body = body;
            this.shardButton = shardButton;
            this.shardLabel = shardLabel;
            this.winsButton = winsButton;
            this.winsLabel = winsLabel;
        }

        public GameObject Overlay => overlay;
        public RectTransform Panel => panel;
        public Text Title => title;
        public Text Body => body;
        public Button ShardButton => shardButton;
        public Text ShardLabel => shardLabel;
        public Button WinsButton => winsButton;
        public Text WinsLabel => winsLabel;
    }

    /// <summary>「经过自己的家」浮层持有的控件句柄。</summary>
    [Serializable]
    public sealed class BoardHomeStopView
    {
        [SerializeField] private GameObject overlay;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text title;
        [SerializeField] private Text body;
        [SerializeField] private Button stopButton;
        [SerializeField] private Text stopLabel;
        [SerializeField] private Button continueButton;
        [SerializeField] private Text continueLabel;

        public BoardHomeStopView(
            GameObject overlay,
            RectTransform panel,
            Text title,
            Text body,
            Button stopButton,
            Text stopLabel,
            Button continueButton,
            Text continueLabel)
        {
            this.overlay = overlay;
            this.panel = panel;
            this.title = title;
            this.body = body;
            this.stopButton = stopButton;
            this.stopLabel = stopLabel;
            this.continueButton = continueButton;
            this.continueLabel = continueLabel;
        }

        public GameObject Overlay => overlay;
        public RectTransform Panel => panel;
        public Text Title => title;
        public Text Body => body;
        public Button StopButton => stopButton;
        public Text StopLabel => stopLabel;
        public Button ContinueButton => continueButton;
        public Text ContinueLabel => continueLabel;
    }
}
