using System;
using System.Collections.Generic;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    public sealed class OnlinePlayerVictoryRow
    {
        public int PlayerId;
        public string DisplayName = string.Empty;
        public string CharacterId = string.Empty;
        public bool IsCpu;
        public bool IsTriggerPlayer;
        public int Level;
        public int FinalWins;
        public int CurrentShards;
        public int ShardsGained;
        public int BattlesWon;
        public int BattlesFought;
        public int CardsBought;
        public int CardsSold;
    }

    public sealed class OnlineVictorySummary
    {
        public float ElapsedSeconds;
        public int RoundNumber;
        public int TriggerPlayerId;
        public string TriggerDisplayName = string.Empty;
        public string TriggerCharacterName = string.Empty;
        public int EndgameDamageDealt;
        public readonly List<OnlinePlayerVictoryRow> Rows = new List<OnlinePlayerVictoryRow>();
    }

    /// <summary>
    /// 升到六级触发的胜利结算弹窗：
    /// 单机模式保持原有居中弹窗；联机模式扩展展示首位 6 级玩家对 ??? 的总伤害及 4 人完整统计列表。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardVictoryView : MonoBehaviour
    {
        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color MutedSlate = new Color(0.45f, 0.49f, 0.54f, 1f);
        private static readonly Color BodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
        private static readonly Color StatsBg = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color BackdropColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color TriggerRowBg = new Color(1f, 0.965f, 0.82f, 1f);
        private static readonly Color PortraitBg = new Color(0.92f, 0.935f, 0.955f, 1f);

        private const float BackdropFadeDuration = 0.24f;
        private const float PanelPopDuration = 0.34f;
        private const float GoldRuleDuration = 0.32f;
        private const float ContentFadeDuration = 0.28f;

        private CanvasGroup backdropGroup;
        private RectTransform panelRect;
        private CanvasGroup panelGroup;
        private RectTransform goldRuleRect;
        private RectTransform contentGroupRect;
        private CanvasGroup contentGroup;
        private Text statsText;
        private Text messageText;
        private Button backButton;
        private Text backButtonLabel;
        private Action backHandler;
        private Font uiFont;

        private RectTransform onlineTableRoot;
        private readonly List<GameObject> onlineRowObjects = new List<GameObject>();

        private bool isShowing;
        private float animElapsed;
        private float contentBaseY;

        public static BoardVictoryView Create(RectTransform parent, Font font)
        {
            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();

            GameObject overlayObj = new GameObject(
                "VictoryOverlay",
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            RectTransform overlayRect = overlayObj.GetComponent<RectTransform>();
            overlayRect.SetParent(parent, false);
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            Image backdropImg = overlayObj.GetComponent<Image>();
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = true;

            CanvasGroup bgGroup = overlayObj.GetComponent<CanvasGroup>();
            bgGroup.alpha = 0f;
            bgGroup.blocksRaycasts = true;
            bgGroup.interactable = true;

            // 中央胜利结算卡片
            GameObject panelObj = new GameObject(
                "VictoryPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow),
                typeof(CanvasGroup));
            RectTransform panel = panelObj.GetComponent<RectTransform>();
            panel.SetParent(overlayRect, false);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(600f, 360f);

            Image panelImg = panelObj.GetComponent<Image>();
            panelImg.color = PureWhite;
            panelImg.raycastTarget = true;

            Outline panelOutline = panelObj.GetComponent<Outline>();
            panelOutline.effectColor = InkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panelObj.GetComponent<Shadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            CanvasGroup pGroup = panelObj.GetComponent<CanvasGroup>();
            pGroup.alpha = 0f;

            // 顶部战术黄横条（结算动画从左向右展开）
            GameObject ruleObj = new GameObject("GoldRule", typeof(RectTransform), typeof(Image));
            RectTransform ruleRect = ruleObj.GetComponent<RectTransform>();
            ruleRect.SetParent(panel, false);
            ruleRect.anchorMin = new Vector2(0f, 1f);
            ruleRect.anchorMax = new Vector2(1f, 1f);
            ruleRect.pivot = new Vector2(0f, 1f);
            ruleRect.offsetMin = new Vector2(0f, -6f);
            ruleRect.offsetMax = Vector2.zero;
            Image ruleImg = ruleObj.GetComponent<Image>();
            ruleImg.color = TacticalYellow;
            ruleImg.raycastTarget = false;

            // 顶部小标签与 LV.06 徽章
            Text tagText = BoardHudOverlayFactory.CreateText(
                panel,
                "Tag",
                "VICTORY // SETTLEMENT",
                useFont,
                11,
                FontStyle.Bold,
                new Vector2(24f, -16f),
                new Vector2(260f, 18f),
                TextAnchor.MiddleLeft);
            tagText.color = MutedSlate;

            GameObject lvPill = BoardHudOverlayFactory.CreateBar(
                panel,
                "LvBadge",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-92f, -38f),
                new Vector2(-24f, -16f),
                InkBlack);
            Text lvText = BoardHudOverlayFactory.CreateText(
                lvPill.transform,
                "Text",
                "LV.06",
                useFont,
                12,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(68f, 22f),
                TextAnchor.MiddleCenter);
            lvText.rectTransform.anchorMin = Vector2.zero;
            lvText.rectTransform.anchorMax = Vector2.one;
            lvText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            lvText.rectTransform.offsetMin = Vector2.zero;
            lvText.rectTransform.offsetMax = Vector2.zero;
            lvText.color = TacticalYellow;

            // 渐显与上滑的内容容器
            GameObject contentObj = new GameObject(
                "Content",
                typeof(RectTransform),
                typeof(CanvasGroup));
            RectTransform contentRect = contentObj.GetComponent<RectTransform>();
            contentRect.SetParent(panel, false);
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;
            CanvasGroup cGroup = contentObj.GetComponent<CanvasGroup>();
            cGroup.alpha = 0f;

            // 1. 标题「游戏胜利！」
            Text titleText = BoardHudOverlayFactory.CreateText(
                contentRect,
                "Title",
                "游戏胜利！",
                useFont,
                38,
                FontStyle.Bold,
                new Vector2(0f, -44f),
                new Vector2(600f, 54f),
                TextAnchor.MiddleCenter);
            titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            titleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            titleText.rectTransform.offsetMin = new Vector2(32f, -98f);
            titleText.rectTransform.offsetMax = new Vector2(-32f, -44f);
            titleText.color = InkBlack;

            // 装饰短黄条
            GameObject accentLine = BoardHudOverlayFactory.CreateBar(
                contentRect,
                "AccentLine",
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(-48f, -108f),
                new Vector2(48f, -104f),
                TacticalYellow);
            accentLine.GetComponent<Image>().raycastTarget = false;

            // 2. 游戏耗时 & 轮数统计框
            GameObject statsBox = BoardHudOverlayFactory.CreateBar(
                contentRect,
                "StatsBox",
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(-240f, -182f),
                new Vector2(240f, -124f),
                StatsBg);
            Outline statsOutline = statsBox.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            statsOutline.effectColor = DividerGray;
            statsOutline.effectDistance = new Vector2(1f, -1f);

            Text statsLabel = BoardHudOverlayFactory.CreateText(
                statsBox.transform,
                "StatsText",
                "游戏耗时 00:00    轮数 1",
                useFont,
                20,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(460f, 54f),
                TextAnchor.MiddleCenter);
            statsLabel.rectTransform.anchorMin = Vector2.zero;
            statsLabel.rectTransform.anchorMax = Vector2.one;
            statsLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            statsLabel.rectTransform.offsetMin = new Vector2(12f, 0f);
            statsLabel.rectTransform.offsetMax = new Vector2(-12f, 0f);
            statsLabel.color = InkBlack;

            // 3. 提示文案
            Text messageText = BoardHudOverlayFactory.CreateText(
                contentRect,
                "Message",
                "您完成了对局，请自由探索更多游戏内容吧！",
                useFont,
                18,
                FontStyle.Bold,
                new Vector2(36f, -200f),
                new Vector2(528f, 44f),
                TextAnchor.MiddleCenter);
            messageText.rectTransform.anchorMin = new Vector2(0f, 1f);
            messageText.rectTransform.anchorMax = new Vector2(1f, 1f);
            messageText.rectTransform.pivot = new Vector2(0.5f, 1f);
            messageText.rectTransform.offsetMin = new Vector2(36f, -244f);
            messageText.rectTransform.offsetMax = new Vector2(-36f, -200f);
            messageText.color = BodyInk;
            messageText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 联机 4 人统计容器（默认隐藏，白底规范）
            GameObject tableObj = BoardHudOverlayFactory.CreateBar(
                contentRect,
                "OnlineStatsTable",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(36f, -552f),
                new Vector2(-36f, -252f),
                StatsBg);
            Outline tableOutline = tableObj.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            tableOutline.effectColor = DividerGray;
            tableOutline.effectDistance = new Vector2(1.5f, -1.5f);
            tableObj.SetActive(false);

            // 4. 底部中间按钮「返回开始页面」
            GameObject btnObj = new GameObject(
                "ReturnToMenuButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(Button));
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.SetParent(contentRect, false);
            btnRect.anchorMin = new Vector2(0.5f, 0f);
            btnRect.anchorMax = new Vector2(0.5f, 0f);
            btnRect.pivot = new Vector2(0.5f, 0f);
            btnRect.anchoredPosition = new Vector2(0f, 28f);
            btnRect.sizeDelta = new Vector2(240f, 52f);

            Image btnImg = btnObj.GetComponent<Image>();
            btnImg.color = InkBlack;
            btnImg.raycastTarget = true;

            Outline btnOutline = btnObj.GetComponent<Outline>();
            btnOutline.effectColor = TacticalYellow;
            btnOutline.effectDistance = new Vector2(2f, -2f);

            Button btn = btnObj.GetComponent<Button>();
            btn.targetGraphic = btnImg;
            ColorBlock colors = btn.colors;
            colors.normalColor = InkBlack;
            colors.highlightedColor = new Color(0.16f, 0.19f, 0.24f, 1f);
            colors.pressedColor = new Color(0.03f, 0.04f, 0.06f, 1f);
            colors.selectedColor = InkBlack;
            btn.colors = colors;

            Text btnLabel = BoardHudOverlayFactory.CreateText(
                btnRect,
                "Label",
                "返回开始页面",
                useFont,
                18,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(240f, 52f),
                TextAnchor.MiddleCenter);
            btnLabel.rectTransform.anchorMin = Vector2.zero;
            btnLabel.rectTransform.anchorMax = Vector2.one;
            btnLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            btnLabel.rectTransform.offsetMin = Vector2.zero;
            btnLabel.rectTransform.offsetMax = Vector2.zero;
            btnLabel.color = PureWhite;

            BoardVictoryView view = overlayObj.AddComponent<BoardVictoryView>();
            view.uiFont = useFont;
            view.backdropGroup = bgGroup;
            view.panelRect = panel;
            view.panelGroup = pGroup;
            view.goldRuleRect = ruleRect;
            view.contentGroupRect = contentRect;
            view.contentGroup = cGroup;
            view.statsText = statsLabel;
            view.messageText = messageText;
            view.onlineTableRoot = tableObj.GetComponent<RectTransform>();
            view.backButton = btn;
            view.backButtonLabel = btnLabel;
            view.contentBaseY = contentRect.anchoredPosition.y;

            btn.onClick.AddListener(view.OnBackClicked);
            overlayObj.SetActive(false);
            return view;
        }

        public void Show(
            float elapsedSeconds,
            int roundNumber,
            Action onReturnToMenu,
            int? endgameDamageDealt = null)
        {
            backHandler = onReturnToMenu;
            ClearOnlineRows();
            if (onlineTableRoot != null)
            {
                onlineTableRoot.gameObject.SetActive(false);
            }

            if (panelRect != null)
            {
                panelRect.sizeDelta = new Vector2(600f, 360f);
            }

            if (backButtonLabel != null)
            {
                backButtonLabel.text = "返回开始页面";
            }

            if (statsText != null)
            {
                statsText.text = $"游戏耗时 {FormatDuration(elapsedSeconds)}    轮数 {Mathf.Max(1, roundNumber)}";
            }

            if (messageText != null)
            {
                messageText.fontStyle = FontStyle.Normal;
                messageText.color = BodyInk;
                messageText.text = endgameDamageDealt.HasValue
                    ? string.Concat("对???造成", Mathf.Max(0, endgameDamageDealt.Value).ToString(), "点伤害")
                    : "您完成了对局，请自由探索更多游戏内容吧！";
            }

            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            isShowing = true;
            animElapsed = 0f;
            ApplyAnimation(0f);
        }

        public void ShowOnline(
            OnlineVictorySummary summary,
            Action onReturnToMenu)
        {
            if (summary == null)
            {
                Show(0f, 1, onReturnToMenu);
                return;
            }

            backHandler = onReturnToMenu;
            if (panelRect != null)
            {
                panelRect.sizeDelta = new Vector2(900f, 650f);
            }

            if (backButtonLabel != null)
            {
                backButtonLabel.text = "返回主菜单";
            }

            if (statsText != null)
            {
                statsText.text = $"游戏耗时 {FormatDuration(summary.ElapsedSeconds)}    轮数 {Mathf.Max(1, summary.RoundNumber)}";
            }

            if (messageText != null)
            {
                messageText.fontStyle = FontStyle.Bold;
                messageText.color = InkBlack;
                string charPart = string.IsNullOrEmpty(summary.TriggerCharacterName)
                    ? string.Empty
                    : (" · " + summary.TriggerCharacterName);
                messageText.text =
                    $"P{summary.TriggerPlayerId + 1}（{summary.TriggerDisplayName}{charPart}）对 ??? 造成 {Mathf.Max(0, summary.EndgameDamageDealt)} 点伤害";
            }

            RebuildOnlineTable(summary.Rows);

            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            isShowing = true;
            animElapsed = 0f;
            ApplyAnimation(0f);
        }

        private void ClearOnlineRows()
        {
            for (int index = 0; index < onlineRowObjects.Count; index++)
            {
                if (onlineRowObjects[index] != null)
                {
                    Destroy(onlineRowObjects[index]);
                }
            }

            onlineRowObjects.Clear();
        }

        private void RebuildOnlineTable(IReadOnlyList<OnlinePlayerVictoryRow> rows)
        {
            ClearOnlineRows();
            if (onlineTableRoot == null)
            {
                return;
            }

            onlineTableRoot.gameObject.SetActive(true);
            Font font = uiFont != null ? uiFont : BoardHudOverlayFactory.CreateFont();

            GameObject headerObj = BoardHudOverlayFactory.CreateBar(
                onlineTableRoot,
                "Header",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(8f, -34f),
                new Vector2(-8f, -6f),
                InkBlack);
            onlineRowObjects.Add(headerObj);

            CreateCellText(headerObj.transform, "H_Player", "玩家 / 角色", font, 13, FontStyle.Bold, TacticalYellow, 14f, 282f, TextAnchor.MiddleLeft);
            CreateCellText(headerObj.transform, "H_Lv", "等级", font, 13, FontStyle.Bold, TacticalYellow, 302f, 58f, TextAnchor.MiddleCenter);
            CreateCellText(headerObj.transform, "H_Wins", "胜场", font, 13, FontStyle.Bold, TacticalYellow, 366f, 58f, TextAnchor.MiddleCenter);
            CreateCellText(headerObj.transform, "H_Shards", "碎片 (现/累计)", font, 13, FontStyle.Bold, TacticalYellow, 430f, 142f, TextAnchor.MiddleCenter);
            CreateCellText(headerObj.transform, "H_Battles", "战斗 (胜/场)", font, 13, FontStyle.Bold, TacticalYellow, 578f, 120f, TextAnchor.MiddleCenter);
            CreateCellText(headerObj.transform, "H_Cards", "购/售牌", font, 13, FontStyle.Bold, TacticalYellow, 704f, 96f, TextAnchor.MiddleCenter);

            if (rows == null)
            {
                return;
            }

            const float rowTopStart = 42f;
            const float rowHeight = 58f;
            const float rowGap = 6f;

            for (int index = 0; index < rows.Count; index++)
            {
                OnlinePlayerVictoryRow row = rows[index];
                float top = rowTopStart + index * (rowHeight + rowGap);

                GameObject rowObj = BoardHudOverlayFactory.CreateBar(
                    onlineTableRoot,
                    "Row_" + index,
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(8f, -(top + rowHeight)),
                    new Vector2(-8f, -top),
                    row.IsTriggerPlayer ? TriggerRowBg : PureWhite);
                onlineRowObjects.Add(rowObj);

                Outline rowOutline = rowObj.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                rowOutline.effectColor = row.IsTriggerPlayer ? TacticalYellow : DividerGray;
                rowOutline.effectDistance = row.IsTriggerPlayer ? new Vector2(1.5f, -1.5f) : new Vector2(1f, -1f);

                // 角色小头像
                CharacterSpec spec = CharacterCatalog.Get(row.CharacterId);
                GameObject iconBg = BoardHudOverlayFactory.CreateBar(
                    rowObj.transform,
                    "PortraitBg",
                    new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f),
                    new Vector2(12f, -22f),
                    new Vector2(56f, 22f),
                    PortraitBg);
                Outline iconOutline = iconBg.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                iconOutline.effectColor = InkBlack;
                iconOutline.effectDistance = new Vector2(1f, -1f);
                Sprite portrait = CharacterCatalog.LoadPortrait(spec.Id);
                if (portrait != null)
                {
                    GameObject iconObj = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
                    iconObj.transform.SetParent(iconBg.transform, false);
                    Image iconImg = iconObj.GetComponent<Image>();
                    iconImg.sprite = portrait;
                    iconImg.preserveAspect = true;
                    iconImg.raycastTarget = false;
                    iconImg.rectTransform.anchorMin = Vector2.zero;
                    iconImg.rectTransform.anchorMax = Vector2.one;
                    iconImg.rectTransform.offsetMin = Vector2.zero;
                    iconImg.rectTransform.offsetMax = Vector2.zero;
                }

                string rawName = row.DisplayName ?? string.Empty;
                bool alreadyManagedTag = rawName.IndexOf("(托管)", StringComparison.Ordinal) >= 0;
                string coreName = alreadyManagedTag
                    ? rawName.Replace(" (托管)", string.Empty).Replace("(托管)", string.Empty).TrimEnd()
                    : rawName;
                string tag = row.IsTriggerPlayer
                    ? (alreadyManagedTag ? " (托管) ★Lv6" : " ★Lv6")
                    : (alreadyManagedTag ? " (托管)" : (row.IsCpu ? " [人机]" : string.Empty));
                string seatPrefix = $"P{row.PlayerId + 1} ";
                int maxNameUnits = Mathf.Max(
                    8,
                    26 - MeasureDisplayUnits(seatPrefix) - MeasureDisplayUnits(tag));
                string safeName = TruncateByDisplayWidth(coreName, maxNameUnits);
                string playerLabel = $"{seatPrefix}{safeName}{tag}\n{spec.DisplayName}";
                CreateCellText(
                    rowObj.transform,
                    "Player",
                    playerLabel,
                    font,
                    14,
                    FontStyle.Bold,
                    InkBlack,
                    66f,
                    230f,
                    TextAnchor.MiddleLeft);

                CreateCellText(rowObj.transform, "Lv", $"Lv.{row.Level}", font, 16, FontStyle.Bold, InkBlack, 302f, 58f, TextAnchor.MiddleCenter);
                CreateCellText(rowObj.transform, "Wins", row.FinalWins.ToString(), font, 16, FontStyle.Bold, InkBlack, 366f, 58f, TextAnchor.MiddleCenter);
                CreateCellText(rowObj.transform, "Shards", $"{row.CurrentShards} / {row.ShardsGained}", font, 15, FontStyle.Normal, BodyInk, 430f, 142f, TextAnchor.MiddleCenter);
                CreateCellText(rowObj.transform, "Battles", $"{row.BattlesWon} / {row.BattlesFought}", font, 15, FontStyle.Normal, BodyInk, 578f, 120f, TextAnchor.MiddleCenter);
                CreateCellText(rowObj.transform, "Cards", $"{row.CardsBought} / {row.CardsSold}", font, 15, FontStyle.Normal, MutedSlate, 704f, 96f, TextAnchor.MiddleCenter);
            }
        }

        private static int MeasureDisplayUnits(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int units = 0;
            for (int i = 0; i < text.Length; i++)
            {
                units += text[i] > 127 ? 2 : 1;
            }

            return units;
        }

        private static string TruncateByDisplayWidth(string text, int maxUnits)
        {
            if (string.IsNullOrEmpty(text) || maxUnits <= 0 || MeasureDisplayUnits(text) <= maxUnits)
            {
                return text ?? string.Empty;
            }

            int limit = Mathf.Max(2, maxUnits - 2);
            int units = 0;
            int length = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int w = text[i] > 127 ? 2 : 1;
                if (units + w > limit)
                {
                    break;
                }

                units += w;
                length++;
            }

            return text.Substring(0, length) + "…";
        }

        private static void CreateCellText(
            Transform parent,
            string name,
            string content,
            Font font,
            int size,
            FontStyle style,
            Color color,
            float x,
            float width,
            TextAnchor alignment)
        {
            Text txt = BoardHudOverlayFactory.CreateText(
                parent,
                name,
                content,
                font,
                size,
                style,
                Vector2.zero,
                new Vector2(width, 52f),
                alignment);
            txt.rectTransform.anchorMin = new Vector2(0f, 0f);
            txt.rectTransform.anchorMax = new Vector2(0f, 1f);
            txt.rectTransform.pivot = new Vector2(0f, 0.5f);
            txt.rectTransform.offsetMin = new Vector2(x, 2f);
            txt.rectTransform.offsetMax = new Vector2(x + width, -2f);
            txt.color = color;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        public void Hide()
        {
            isShowing = false;
            backHandler = null;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!isShowing)
            {
                return;
            }

            animElapsed += Time.unscaledDeltaTime;
            float totalDuration = Mathf.Max(
                BackdropFadeDuration,
                Mathf.Max(
                    0.04f + PanelPopDuration,
                    Mathf.Max(0.12f + GoldRuleDuration, 0.18f + ContentFadeDuration)));
            if (animElapsed >= totalDuration)
            {
                ApplyAnimation(totalDuration);
                isShowing = false;
                return;
            }

            ApplyAnimation(animElapsed);
        }

        private void ApplyAnimation(float t)
        {
            if (backdropGroup != null)
            {
                backdropGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / BackdropFadeDuration));
            }

            if (panelRect != null && panelGroup != null)
            {
                float pT = Mathf.Clamp01((t - 0.04f) / PanelPopDuration);
                panelGroup.alpha = Mathf.SmoothStep(0f, 1f, pT);
                float scale = EvaluateOvershootScale(pT, 0.78f, 1.045f, 1f);
                panelRect.localScale = new Vector3(scale, scale, 1f);
            }

            if (goldRuleRect != null)
            {
                float rT = Mathf.Clamp01((t - 0.12f) / GoldRuleDuration);
                float easedR = 1f - Mathf.Pow(1f - rT, 3f);
                goldRuleRect.localScale = new Vector3(easedR, 1f, 1f);
            }

            if (contentGroup != null && contentGroupRect != null)
            {
                float cT = Mathf.Clamp01((t - 0.18f) / ContentFadeDuration);
                float easedC = Mathf.SmoothStep(0f, 1f, cT);
                contentGroup.alpha = easedC;
                contentGroupRect.anchoredPosition = new Vector2(0f, contentBaseY - (1f - easedC) * 14f);
            }
        }

        private void OnBackClicked()
        {
            Action handler = backHandler;
            backHandler = null;
            handler?.Invoke();
        }

        private static float EvaluateOvershootScale(float t, float start, float peak, float end)
        {
            if (t <= 0f)
            {
                return start;
            }

            if (t >= 1f)
            {
                return end;
            }

            if (t < 0.72f)
            {
                float u = t / 0.72f;
                return Mathf.Lerp(start, peak, 1f - Mathf.Pow(1f - u, 3f));
            }

            float v = (t - 0.72f) / 0.28f;
            return Mathf.Lerp(peak, end, Mathf.SmoothStep(0f, 1f, v));
        }

        private static string FormatDuration(float totalSeconds)
        {
            int seconds = Mathf.Max(0, Mathf.FloorToInt(totalSeconds));
            int hours = seconds / 3600;
            int minutes = (seconds % 3600) / 60;
            int secs = seconds % 60;
            return hours > 0
                ? string.Format("{0:D2}:{1:D2}:{2:D2}", hours, minutes, secs)
                : string.Format("{0:D2}:{1:D2}", minutes, secs);
        }
    }
}
