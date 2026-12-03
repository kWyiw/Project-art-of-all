using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 新版战斗触发前导组件：
    /// 1. 触发战斗时直接从左右两侧滑入立绘（2/3/4P 直接调用对应立绘，野怪右侧留空）；
    ///    立绘位于下方卡槽两侧（允许卡槽遮挡部分立绘），脸部对齐卡槽与屏幕边缘的中线。
    /// 2. 屏幕中间弹出窗口：
    ///    - 与 2/3/4P 交战时先弹出「是否应战」选项框，选择「应战」后切入 5 秒倒计时（05:00）；
    ///    - 与野怪（或被动接战）交战时直接调出 5 秒倒计时（05:00）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatIntroOverlayView : MonoBehaviour
    {
        private enum IntroState
        {
            Hidden = 0,
            Prompt = 1,
            Countdown = 2
        }

        private const float CountdownDuration = 5.0f;
        private const float PortraitSlideDuration = 0.42f;
        private const float ScrimFadeDuration = 0.16f;
        private const float CountdownEndHoldSeconds = 0.08f;

        private const float PortraitHeight = 760f;
        private const float PortraitWidth = 507f; // 2:3 aspect matching both standee illustrations
        private const float PortraitBottomOffset = 0f;
        private const float PortraitOffscreenPadding = 80f;
        private const float RedHoodFaceNormX = 0.45f;
        private const float AstronautFaceNormX = 0.50f;

        private const string RedHoodIllustrationPath = "Standees/RedHood/red_hood_illustration";
        private const string AstronautIllustrationPath = "Standees/AstronautGirl/astronaut_girl_illustration";

        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        private static readonly Color MutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
        private static readonly Color SoftPanelGray = new Color(0.94f, 0.95f, 0.97f, 1f);
        private static readonly Color TrackGray = new Color(0.86f, 0.88f, 0.91f, 1f);

        private static readonly Dictionary<string, Sprite> CachedIllustrationSprites =
            new Dictionary<string, Sprite>();
        private static Font cachedNumericFont;

        private RectTransform rootRect;
        private CanvasGroup rootGroup;
        private RectTransform centerWindow;

        private RectTransform leftPortraitRoot;
        private Image leftPortraitImage;

        private RectTransform rightPortraitRoot;
        private Image rightPortraitImage;

        private Text headerTagText;
        private Text headerModeText;

        // Prompt mode UI
        private GameObject promptGroup;
        private Text promptTitleText;
        private Text promptSubtitleText;
        private Text promptStakesText;
        private Button acceptButton;
        private Text acceptButtonLabel;
        private Button ignoreButton;
        private Text ignoreButtonLabel;

        // Countdown mode UI
        private GameObject countdownGroup;
        private Text countdownVsLabel;
        private Text countdownSecondsText;
        private Text countdownColonText;
        private Text countdownMillisText;
        private RectTransform countdownProgressFill;
        private Text countdownHintText;

        private IntroState state = IntroState.Hidden;
        private float scrimElapsed;
        private float slideElapsed;
        private float countdownRemaining;
        private float endHoldElapsed;
        private bool countdownReachedZero;
        private bool hasRightPortrait;

        private int pendingLeftPlayerId;
        private int pendingRightPlayerId = -1;
        private string pendingRightLabel = string.Empty;
        private bool pendingRightIsBoss;

        private Action onPromptAccepted;
        private Action onPromptIgnored;
        private Action onCountdownCompleted;

        public bool IsOpen => state != IntroState.Hidden && gameObject.activeSelf;

        public static CombatIntroOverlayView Create(Transform parent, Font font)
        {
            GameObject rootObj = new GameObject(
                "CombatIntroOverlay",
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            rootObj.transform.SetParent(parent, false);

            RectTransform rect = (RectTransform)rootObj.transform;
            Stretch(rect);

            Image scrim = rootObj.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            CanvasGroup group = rootObj.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = true;
            group.interactable = true;

            CombatIntroOverlayView view = rootObj.AddComponent<CombatIntroOverlayView>();
            view.rootRect = rect;
            view.rootGroup = group;
            view.Build(rect, font != null ? font : BoardHudOverlayFactory.CreateFont());
            rootObj.SetActive(false);
            return view;
        }

        /// <summary>
        /// 和 2/3/4P 交战时：触发战斗即滑入左右立绘，并在屏幕中央弹出「是否应战」选项框；
        /// 点击「应战」后切入 5 秒倒计时（05:00），倒计时结束回调 <paramref name="onAccepted"/>。
        /// </summary>
        public void ShowPlayerEncounterPrompt(
            MatchPlayerState attacker,
            MatchPlayerState defender,
            Action onAccepted,
            Action onIgnored = null,
            string ignoreLabel = null,
            string subtitle = null)
        {
            if (attacker == null || defender == null)
            {
                onAccepted?.Invoke();
                return;
            }

            pendingLeftPlayerId = attacker.Id;
            pendingRightPlayerId = defender.Id;
            pendingRightLabel = $"玩家 {defender.Id + 1}";
            pendingRightIsBoss = false;

            onPromptAccepted = onAccepted;
            onPromptIgnored = onIgnored;
            onCountdownCompleted = null;

            state = IntroState.Prompt;
            scrimElapsed = 0f;
            slideElapsed = 0f;

            gameObject.SetActive(true);
            if (rootGroup != null)
            {
                rootGroup.alpha = 0f;
            }

            SetupPortraits();

            if (centerWindow != null)
            {
                centerWindow.sizeDelta = new Vector2(580f, 278f);
                centerWindow.localScale = Vector3.one * 0.94f;
            }

            if (headerTagText != null)
            {
                headerTagText.text = "ENCOUNTER // 遭遇战";
            }

            if (headerModeText != null)
            {
                headerModeText.text = "PVP";
                headerModeText.color = TacticalYellow;
            }

            if (promptGroup != null)
            {
                promptGroup.SetActive(true);
            }

            if (countdownGroup != null)
            {
                countdownGroup.SetActive(false);
            }

            if (promptTitleText != null)
            {
                promptTitleText.text = "是否应战？";
            }

            if (promptSubtitleText != null)
            {
                promptSubtitleText.text = !string.IsNullOrEmpty(subtitle)
                    ? subtitle
                    : onIgnored != null
                        ? $"玩家 {attacker.Id + 1} 经过玩家 {defender.Id + 1} 所在的地块，是否停下迎战？"
                        : $"玩家 {attacker.Id + 1} 与玩家 {defender.Id + 1} 相遇，确认应战后将开始战斗倒计时。";
            }

            if (promptStakesText != null)
            {
                promptStakesText.text = "玩家对战：胜者 +1 胜场 · 败者 -1 胜场（最低 0）";
            }

            if (acceptButtonLabel != null)
            {
                acceptButtonLabel.text = "应战";
            }

            if (acceptButton != null)
            {
                acceptButton.interactable = true;
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(acceptButton.gameObject);
                }
            }

            if (ignoreButton != null)
            {
                bool hasIgnore = onIgnored != null;
                ignoreButton.gameObject.SetActive(hasIgnore);
                ignoreButton.interactable = hasIgnore;
                if (ignoreButtonLabel != null && hasIgnore)
                {
                    ignoreButtonLabel.text = string.IsNullOrEmpty(ignoreLabel)
                        ? "无视，继续走"
                        : ignoreLabel;
                }
            }
        }

        /// <summary>
        /// 直接调出屏幕中央 5 秒倒计时（05:00）并从左右两侧滑入立绘。
        /// <paramref name="rightPlayerId"/> 为 0~3 时展示对应玩家立绘；小于 0（野怪）时右侧立绘留空。
        /// </summary>
        public void ShowCountdownDirect(
            int leftPlayerId,
            int rightPlayerId,
            string opponentDisplayName,
            bool isBoss,
            Action onCompleted)
        {
            pendingLeftPlayerId = leftPlayerId;
            pendingRightPlayerId = rightPlayerId;
            pendingRightLabel = string.IsNullOrEmpty(opponentDisplayName)
                ? (rightPlayerId >= 0 ? $"玩家 {rightPlayerId + 1}" : "野怪")
                : opponentDisplayName;
            pendingRightIsBoss = isBoss;

            onPromptAccepted = null;
            onPromptIgnored = null;
            onCountdownCompleted = onCompleted;

            scrimElapsed = 0f;
            slideElapsed = 0f;
            gameObject.SetActive(true);
            if (rootGroup != null)
            {
                rootGroup.alpha = 0f;
            }

            SetupPortraits();
            EnterCountdownState();
        }

        public void HideImmediate()
        {
            state = IntroState.Hidden;
            onPromptAccepted = null;
            onPromptIgnored = null;
            onCountdownCompleted = null;
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || state == IntroState.Hidden)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (rootGroup != null && scrimElapsed < ScrimFadeDuration)
            {
                scrimElapsed += dt;
                rootGroup.alpha = Mathf.Clamp01(scrimElapsed / ScrimFadeDuration);
            }
            else if (rootGroup != null)
            {
                rootGroup.alpha = 1f;
            }

            // 触发战斗时即刻滑入立绘（Prompt 阶段与 Countdown 阶段持续驱动到到位）
            TickPortraitsSlide(dt);

            if (state == IntroState.Prompt)
            {
                if (centerWindow != null)
                {
                    float t = Mathf.Clamp01(scrimElapsed / ScrimFadeDuration);
                    float s = Mathf.Lerp(0.94f, 1f, EaseOutCubic(t));
                    centerWindow.localScale = Vector3.one * s;
                }

                return;
            }

            TickCountdown(dt);
        }

        private void EnterCountdownState()
        {
            state = IntroState.Countdown;
            countdownRemaining = CountdownDuration;
            endHoldElapsed = 0f;
            countdownReachedZero = false;

            if (centerWindow != null)
            {
                centerWindow.sizeDelta = new Vector2(540f, 278f);
                centerWindow.localScale = Vector3.one;
            }

            if (promptGroup != null)
            {
                promptGroup.SetActive(false);
            }

            if (countdownGroup != null)
            {
                countdownGroup.SetActive(true);
            }

            if (headerTagText != null)
            {
                headerTagText.text = "COMBAT // 战斗倒计时";
            }

            if (headerModeText != null)
            {
                headerModeText.text = pendingRightPlayerId >= 0
                    ? "VS PLAYER"
                    : (pendingRightIsBoss ? "BOSS" : "ENEMY");
                headerModeText.color = CombatCrimson;
            }

            if (countdownVsLabel != null)
            {
                countdownVsLabel.text = $"玩家 {pendingLeftPlayerId + 1}  VS  {pendingRightLabel}";
            }

            if (countdownHintText != null)
            {
                countdownHintText.text = "战斗即将开始";
            }

            ApplyCountdownVisual(CountdownDuration);
        }

        private float ComputeLeftTargetX()
        {
            float hudWidth = rootRect != null && rootRect.rect.width > 1f ? rootRect.rect.width : 1920f;
            float sideSpace = Mathf.Max(220f, (hudWidth - CardBandController.BaseBandWidth) * 0.5f);
            float midline = sideSpace * 0.5f;
            float faceNormX = pendingLeftPlayerId == 0 ? RedHoodFaceNormX : AstronautFaceNormX;
            float faceOffset = (0.5f - faceNormX) * PortraitWidth;
            return midline + faceOffset;
        }

        private float ComputeRightTargetX()
        {
            float hudWidth = rootRect != null && rootRect.rect.width > 1f ? rootRect.rect.width : 1920f;
            float sideSpace = Mathf.Max(220f, (hudWidth - CardBandController.BaseBandWidth) * 0.5f);
            float midline = sideSpace * 0.5f;
            float faceNormX = pendingRightPlayerId == 0 ? RedHoodFaceNormX : AstronautFaceNormX;
            float faceOffset = (0.5f - faceNormX) * PortraitWidth;
            return -midline + faceOffset;
        }

        private void SetupPortraits()
        {
            // 左侧：主角立绘从屏幕左边缘滑入，脸部对齐左边缘与卡槽左沿中线
            if (leftPortraitRoot != null)
            {
                Sprite leftSprite = ResolvePlayerIllustration(pendingLeftPlayerId);
                leftPortraitRoot.gameObject.SetActive(leftSprite != null);
                if (leftPortraitImage != null)
                {
                    leftPortraitImage.sprite = leftSprite;
                    leftPortraitImage.enabled = leftSprite != null;
                }

                float startX = -(PortraitWidth * 0.5f + PortraitOffscreenPadding);
                leftPortraitRoot.anchoredPosition = new Vector2(startX, PortraitBottomOffset);
            }

            // 右侧：2/3/4P 直接调用 2/3/4P 立绘，脸部对齐卡槽右沿与右边缘中线；野怪先留空
            hasRightPortrait = pendingRightPlayerId >= 0;
            if (rightPortraitRoot != null)
            {
                if (hasRightPortrait)
                {
                    Sprite rightSprite = ResolvePlayerIllustration(pendingRightPlayerId);
                    hasRightPortrait = rightSprite != null;
                    rightPortraitRoot.gameObject.SetActive(hasRightPortrait);
                    if (rightPortraitImage != null)
                    {
                        rightPortraitImage.sprite = rightSprite;
                        rightPortraitImage.enabled = hasRightPortrait;
                    }

                    float startX = PortraitWidth * 0.5f + PortraitOffscreenPadding;
                    rightPortraitRoot.anchoredPosition = new Vector2(startX, PortraitBottomOffset);
                }
                else
                {
                    if (rightPortraitImage != null)
                    {
                        rightPortraitImage.sprite = null;
                        rightPortraitImage.enabled = false;
                    }

                    rightPortraitRoot.gameObject.SetActive(false);
                }
            }
        }

        private void TickPortraitsSlide(float dt)
        {
            if (slideElapsed < PortraitSlideDuration)
            {
                slideElapsed = Mathf.Min(PortraitSlideDuration, slideElapsed + dt);
            }

            float t = EaseOutCubic(Mathf.Clamp01(slideElapsed / PortraitSlideDuration));

            if (leftPortraitRoot != null && leftPortraitRoot.gameObject.activeSelf)
            {
                float startX = -(PortraitWidth * 0.5f + PortraitOffscreenPadding);
                float endX = ComputeLeftTargetX();
                leftPortraitRoot.anchoredPosition = new Vector2(Mathf.Lerp(startX, endX, t), PortraitBottomOffset);
            }

            if (hasRightPortrait && rightPortraitRoot != null && rightPortraitRoot.gameObject.activeSelf)
            {
                float startX = PortraitWidth * 0.5f + PortraitOffscreenPadding;
                float endX = ComputeRightTargetX();
                rightPortraitRoot.anchoredPosition = new Vector2(Mathf.Lerp(startX, endX, t), PortraitBottomOffset);
            }
        }

        private void TickCountdown(float dt)
        {
            if (!countdownReachedZero)
            {
                countdownRemaining = Mathf.Max(0f, countdownRemaining - dt);
                ApplyCountdownVisual(countdownRemaining);
                if (countdownRemaining <= 0f)
                {
                    countdownReachedZero = true;
                    endHoldElapsed = 0f;
                }

                return;
            }

            endHoldElapsed += dt;
            if (endHoldElapsed < CountdownEndHoldSeconds)
            {
                return;
            }

            Action completion = onCountdownCompleted ?? onPromptAccepted;
            HideImmediate();
            completion?.Invoke();
        }

        private void ApplyCountdownVisual(float remainingSeconds)
        {
            int totalCentis = Mathf.Clamp(Mathf.CeilToInt(remainingSeconds * 100f), 0, 500);
            int sec = totalCentis / 100;
            int centi = totalCentis % 100;

            Color digitColor = sec < 1 ? CombatCrimson : InkBlack;

            if (countdownSecondsText != null)
            {
                countdownSecondsText.text = sec.ToString("D2");
                countdownSecondsText.color = digitColor;
            }

            if (countdownColonText != null)
            {
                countdownColonText.color = digitColor;
            }

            if (countdownMillisText != null)
            {
                countdownMillisText.text = centi.ToString("D2");
                countdownMillisText.color = digitColor;
            }

            if (countdownProgressFill != null)
            {
                float ratio = Mathf.Clamp01(remainingSeconds / CountdownDuration);
                countdownProgressFill.anchorMax = new Vector2(ratio, 1f);
                Image fillImg = countdownProgressFill.GetComponent<Image>();
                if (fillImg != null)
                {
                    fillImg.color = sec < 1 ? CombatCrimson : TacticalYellow;
                }
            }
        }

        private void HandleAcceptClicked()
        {
            if (state != IntroState.Prompt)
            {
                return;
            }

            if (acceptButton != null)
            {
                acceptButton.interactable = false;
            }

            if (ignoreButton != null)
            {
                ignoreButton.interactable = false;
            }

            onCountdownCompleted = onPromptAccepted;
            onPromptAccepted = null;
            onPromptIgnored = null;
            EnterCountdownState();
        }

        private void HandleIgnoreClicked()
        {
            if (state != IntroState.Prompt)
            {
                return;
            }

            Action ignored = onPromptIgnored;
            HideImmediate();
            ignored?.Invoke();
        }

        private void Build(RectTransform root, Font font)
        {
            Font numFont = GetNumericFont(font);

            // 1. 左侧主角立绘容器（底部对齐，中心锚点便于按脸部中线定位）
            leftPortraitRoot = CreatePortraitContainer(
                root,
                "LeftPortrait",
                isLeft: true,
                out leftPortraitImage);

            // 2. 右侧敌人立绘容器
            rightPortraitRoot = CreatePortraitContainer(
                root,
                "RightPortrait",
                isLeft: false,
                out rightPortraitImage);

            // 3. 屏幕中间窗口（选项框 & 5秒倒计时共用）
            GameObject windowObj = new GameObject(
                "CenterWindow",
                typeof(RectTransform),
                typeof(Image),
                typeof(Outline),
                typeof(Shadow));
            windowObj.transform.SetParent(root, false);
            centerWindow = windowObj.GetComponent<RectTransform>();
            centerWindow.anchorMin = new Vector2(0.5f, 0.5f);
            centerWindow.anchorMax = new Vector2(0.5f, 0.5f);
            centerWindow.pivot = new Vector2(0.5f, 0.5f);
            centerWindow.anchoredPosition = Vector2.zero;
            centerWindow.sizeDelta = new Vector2(620f, 390f);

            Image windowBg = windowObj.GetComponent<Image>();
            windowBg.color = PureWhite;
            windowBg.raycastTarget = true;

            Outline windowOutline = windowObj.GetComponent<Outline>();
            windowOutline.effectColor = InkBlack;
            windowOutline.effectDistance = new Vector2(2f, -2f);

            Shadow windowShadow = windowObj.GetComponent<Shadow>();
            windowShadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
            windowShadow.effectDistance = new Vector2(8f, -10f);

            // 顶部战术黑条
            GameObject headerBar = BoardHudOverlayFactory.CreateBar(
                centerWindow,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -42f),
                Vector2.zero,
                InkBlack);

            headerTagText = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderTag",
                "COMBAT",
                numFont,
                16,
                FontStyle.Bold,
                new Vector2(18f, 0f),
                new Vector2(360f, 42f),
                TextAnchor.MiddleLeft);
            headerTagText.color = PureWhite;

            headerModeText = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderMode",
                "READY",
                numFont,
                15,
                FontStyle.Bold,
                new Vector2(-138f, 0f),
                new Vector2(120f, 42f),
                TextAnchor.MiddleRight);
            headerModeText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            headerModeText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            headerModeText.rectTransform.pivot = new Vector2(0f, 0.5f);
            headerModeText.rectTransform.anchoredPosition = new Vector2(-138f, 0f);
            headerModeText.color = TacticalYellow;

            // 左侧强调竖条
            BoardHudOverlayFactory.CreateBar(
                centerWindow,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(0f, 0f),
                new Vector2(6f, -42f),
                CombatCrimson);

            BuildPromptGroup(centerWindow, font);
            BuildCountdownGroup(centerWindow, font, numFont);
        }

        private void BuildPromptGroup(RectTransform parent, Font font)
        {
            promptGroup = new GameObject("PromptGroup", typeof(RectTransform));
            promptGroup.transform.SetParent(parent, false);
            RectTransform rect = promptGroup.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(26f, 22f);
            rect.offsetMax = new Vector2(-24f, -52f);

            promptTitleText = CreateTopText(
                rect, "Title", "是否应战？", font, 30, FontStyle.Bold,
                InkBlack, 0f, -4f, 540f, 40f, TextAnchor.MiddleLeft);

            promptSubtitleText = CreateTopText(
                rect, "Subtitle", string.Empty, font, 16, FontStyle.Normal,
                MutedSlate, 0f, -50f, 520f, 44f, TextAnchor.UpperLeft);
            promptSubtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            promptSubtitleText.verticalOverflow = VerticalWrapMode.Truncate;

            promptStakesText = CreateTopText(
                rect, "Stakes", string.Empty, font, 14, FontStyle.Normal,
                MutedSlate, 0f, -102f, 520f, 24f, TextAnchor.MiddleLeft);

            // 底部按钮行
            acceptButton = CreateActionButton(
                rect,
                "AcceptButton",
                "应战",
                font,
                anchorX: 1f,
                anchoredX: 0f,
                width: 176f,
                height: 52f,
                bgColor: InkBlack,
                labelColor: TacticalYellow,
                out acceptButtonLabel);
            acceptButton.onClick.AddListener(HandleAcceptClicked);

            ignoreButton = CreateActionButton(
                rect,
                "IgnoreButton",
                "无视，继续走",
                font,
                anchorX: 1f,
                anchoredX: -192f,
                width: 176f,
                height: 52f,
                bgColor: SoftPanelGray,
                labelColor: InkBlack,
                out ignoreButtonLabel);
            ignoreButton.onClick.AddListener(HandleIgnoreClicked);
        }

        private void BuildCountdownGroup(RectTransform parent, Font font, Font numFont)
        {
            countdownGroup = new GameObject("CountdownGroup", typeof(RectTransform));
            countdownGroup.transform.SetParent(parent, false);
            RectTransform rect = countdownGroup.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(24f, 20f);
            rect.offsetMax = new Vector2(-24f, -48f);

            countdownVsLabel = new GameObject("VsLabel", typeof(RectTransform), typeof(Text))
                .GetComponent<Text>();
            countdownVsLabel.transform.SetParent(rect, false);
            countdownVsLabel.font = font;
            countdownVsLabel.fontSize = 20;
            countdownVsLabel.fontStyle = FontStyle.Bold;
            countdownVsLabel.color = MutedSlate;
            countdownVsLabel.alignment = TextAnchor.MiddleCenter;
            countdownVsLabel.raycastTarget = false;
            RectTransform vsRect = countdownVsLabel.rectTransform;
            vsRect.anchorMin = new Vector2(0f, 1f);
            vsRect.anchorMax = new Vector2(1f, 1f);
            vsRect.pivot = new Vector2(0.5f, 1f);
            vsRect.anchoredPosition = new Vector2(0f, -14f);
            vsRect.sizeDelta = new Vector2(0f, 30f);

            // 中央倒计时 05:00（秒 : 毫秒拆分固定位置，冒号绝对居中不抖动）
            GameObject clockRow = new GameObject("ClockRow", typeof(RectTransform));
            clockRow.transform.SetParent(rect, false);
            RectTransform clockRect = clockRow.GetComponent<RectTransform>();
            clockRect.anchorMin = new Vector2(0.5f, 0.5f);
            clockRect.anchorMax = new Vector2(0.5f, 0.5f);
            clockRect.pivot = new Vector2(0.5f, 0.5f);
            clockRect.anchoredPosition = new Vector2(0f, 6f);
            clockRect.sizeDelta = new Vector2(360f, 104f);

            countdownSecondsText = CreateClockPart(
                clockRect, "Seconds", "05", numFont, 84,
                new Vector2(-92f, 0f), new Vector2(140f, 100f), TextAnchor.MiddleRight);

            countdownColonText = CreateClockPart(
                clockRect, "Colon", ":", numFont, 80,
                new Vector2(0f, 4f), new Vector2(36f, 100f), TextAnchor.MiddleCenter);

            countdownMillisText = CreateClockPart(
                clockRect, "Millis", "00", numFont, 84,
                new Vector2(92f, 0f), new Vector2(140f, 100f), TextAnchor.MiddleLeft);

            // 进度条
            GameObject trackObj = BoardHudOverlayFactory.CreateBar(
                rect,
                "CountdownTrack",
                new Vector2(0.1f, 0f),
                new Vector2(0.9f, 0f),
                new Vector2(0f, 38f),
                new Vector2(0f, 46f),
                TrackGray);

            GameObject fillObj = new GameObject("CountdownFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(trackObj.transform, false);
            Image fillImg = fillObj.GetComponent<Image>();
            fillImg.color = TacticalYellow;
            fillImg.raycastTarget = false;
            countdownProgressFill = fillImg.rectTransform;
            countdownProgressFill.anchorMin = Vector2.zero;
            countdownProgressFill.anchorMax = Vector2.one;
            countdownProgressFill.offsetMin = Vector2.zero;
            countdownProgressFill.offsetMax = Vector2.zero;

            countdownHintText = new GameObject("HintLabel", typeof(RectTransform), typeof(Text))
                .GetComponent<Text>();
            countdownHintText.transform.SetParent(rect, false);
            countdownHintText.font = font;
            countdownHintText.fontSize = 15;
            countdownHintText.fontStyle = FontStyle.Bold;
            countdownHintText.color = MutedSlate;
            countdownHintText.alignment = TextAnchor.MiddleCenter;
            countdownHintText.raycastTarget = false;
            RectTransform hintRect = countdownHintText.rectTransform;
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 6f);
            hintRect.sizeDelta = new Vector2(0f, 24f);

            countdownGroup.SetActive(false);
        }

        private static RectTransform CreatePortraitContainer(
            RectTransform parent,
            string name,
            bool isLeft,
            out Image portraitImage)
        {
            GameObject container = new GameObject(name, typeof(RectTransform));
            container.transform.SetParent(parent, false);
            RectTransform rect = container.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(isLeft ? 0f : 1f, 0f);
            rect.anchorMax = new Vector2(isLeft ? 0f : 1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(PortraitWidth, PortraitHeight);
            rect.anchoredPosition = new Vector2(
                isLeft ? -(PortraitWidth * 0.5f + PortraitOffscreenPadding) : (PortraitWidth * 0.5f + PortraitOffscreenPadding),
                PortraitBottomOffset);

            GameObject imgObj = new GameObject("Illustration", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(rect, false);
            RectTransform imgRect = imgObj.GetComponent<RectTransform>();
            Stretch(imgRect);

            portraitImage = imgObj.GetComponent<Image>();
            portraitImage.preserveAspect = true;
            portraitImage.color = PureWhite;
            portraitImage.raycastTarget = false;

            container.SetActive(false);
            return rect;
        }

        private static Text CreateClockPart(
            RectTransform parent,
            string name,
            string textValue,
            Font font,
            int fontSize,
            Vector2 anchoredPos,
            Vector2 size,
            TextAnchor alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Text txt = go.GetComponent<Text>();
            txt.text = textValue;
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.color = InkBlack;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private static Text CreateTopText(
            RectTransform parent,
            string name,
            string textValue,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            float x,
            float y,
            float width,
            float height,
            TextAnchor alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);

            Text txt = go.GetComponent<Text>();
            txt.text = textValue;
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.raycastTarget = false;
            return txt;
        }

        private static Button CreateActionButton(
            RectTransform parent,
            string name,
            string label,
            Font font,
            float anchorX,
            float anchoredX,
            float width,
            float height,
            Color bgColor,
            Color labelColor,
            out Text labelText)
        {
            GameObject btnObj = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(Outline),
                typeof(Button));
            btnObj.transform.SetParent(parent, false);

            RectTransform rect = btnObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(anchorX, 0f);
            rect.anchorMax = new Vector2(anchorX, 0f);
            rect.pivot = new Vector2(anchorX, 0f);
            rect.anchoredPosition = new Vector2(anchoredX, 0f);
            rect.sizeDelta = new Vector2(width, height);

            Image img = btnObj.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            Outline outline = btnObj.GetComponent<Outline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Button btn = btnObj.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;

            GameObject lblObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblObj.transform.SetParent(rect, false);
            RectTransform lblRect = lblObj.GetComponent<RectTransform>();
            Stretch(lblRect);

            labelText = lblObj.GetComponent<Text>();
            labelText.text = label;
            labelText.font = font;
            labelText.fontSize = 20;
            labelText.fontStyle = FontStyle.Bold;
            labelText.color = labelColor;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.raycastTarget = false;

            return btn;
        }

        private static Sprite ResolvePlayerIllustration(int playerId)
        {
            string resourcePath = playerId == 0
                ? RedHoodIllustrationPath
                : AstronautIllustrationPath;

            if (CachedIllustrationSprites.TryGetValue(resourcePath, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    sprite = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f);
                    sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                }
            }

            if (sprite != null)
            {
                CachedIllustrationSprites[resourcePath] = sprite;
            }

            return sprite;
        }

        private static Font GetNumericFont(Font fallback)
        {
            if (cachedNumericFont != null)
            {
                return cachedNumericFont;
            }

            cachedNumericFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Times New Roman", "Consolas", "Arial" },
                48);
            if (cachedNumericFont == null)
            {
                return fallback;
            }

            cachedNumericFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return cachedNumericFont;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
