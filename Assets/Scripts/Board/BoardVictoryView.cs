using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 升到六级触发的胜利结算弹窗：屏幕居中弹出动画 + 对局耗时/回合数 + 探索提示 + 「返回开始页面」按钮。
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
        private Action backHandler;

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
                new Vector2(32f, -44f),
                new Vector2(536f, 54f),
                TextAnchor.MiddleCenter);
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

            // 2. 游戏耗时 & 回合数统计框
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
                "游戏耗时 00:00    回合数 1",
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
                FontStyle.Normal,
                new Vector2(36f, -200f),
                new Vector2(528f, 44f),
                TextAnchor.MiddleCenter);
            messageText.color = BodyInk;
            messageText.horizontalOverflow = HorizontalWrapMode.Wrap;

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
            btnRect.anchoredPosition = new Vector2(0f, 30f);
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
            view.backdropGroup = bgGroup;
            view.panelRect = panel;
            view.panelGroup = pGroup;
            view.goldRuleRect = ruleRect;
            view.contentGroupRect = contentRect;
            view.contentGroup = cGroup;
            view.statsText = statsLabel;
            view.messageText = messageText;
            view.backButton = btn;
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
            if (statsText != null)
            {
                statsText.text = $"游戏耗时 {FormatDuration(elapsedSeconds)}    回合数 {Mathf.Max(1, roundNumber)}";
            }

            if (messageText != null)
            {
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
