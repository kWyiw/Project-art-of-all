using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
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
    ///    - 与 2/3/4P 交战时先弹出「是否应战」选项框，选择「应战」后切入 7 秒倒计时（07:00）；
    ///    - 与野怪（或被动接战）交战时直接调出 7 秒倒计时（07:00）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatIntroOverlayView : MonoBehaviour
    {
        private enum IntroState
        {
            Hidden = 0,
            Prompt = 1,
            Countdown = 2,
            CombatActive = 3
        }

        private const float CountdownDuration = 7.0f;
        private const float CardAdjustmentLockSeconds = 2.0f;
        private const float CombatDisplayMaxSeconds =
            CombatSimulation.TimeoutStartTick / (float)CombatSimulation.TicksPerSecond;
        private const float PortraitSlideDuration = 0.42f;
        private const float ScrimFadeDuration = 0.16f;
        private const float CountdownEndHoldSeconds = 0.08f;

        private const float PortraitHeight = 760f;
        private const float PortraitWidth = 507f; // 2:3 aspect matching both standee illustrations
        private const float PortraitBottomOffset = 0f;
        private const float PortraitOffscreenPadding = 80f;
        private const float RedHoodFaceNormX = 0.45f;
        private const float AstronautFaceNormX = 0.50f;
        private const float BossFaceNormX = 0.48f;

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
        private static readonly Color ReadyBadgeBg = new Color(0.99f, 0.93f, 0.93f, 1f);

        private static readonly Dictionary<string, Sprite> CachedIllustrationSprites =
            new Dictionary<string, Sprite>();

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
        private Text countdownInfinityText;
        private RectTransform countdownProgressFill;
        private Text countdownHintText;
        private Button countdownSkipButton;
        private Text countdownSkipLabel;

        // Combat active compact strip
        private GameObject combatStripObj;
        private Text combatClockText;
        private Text combatSpeedText;
        private Button combatSpeedButton;
        private Button combatSkipButton;
        private Action onCombatSpeedToggle;
        private Action onCombatSkip;

        private IntroState state = IntroState.Hidden;
        private bool startCountdownOnPromptAccept = true;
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
        private bool pendingRightIsUnknown;
        private bool pendingAllowSkip = true;
        private bool waitForOpponentOnSkip;
        private bool holdOpenAtZero;
        private bool localReadyWaiting;
        private bool countdownCompletedInvoked;
        private Action onCountdownSkipped;

        private Action onPromptAccepted;
        private Action onPromptIgnored;
        private Action onCountdownStarted;
        private Action onCountdownCompleted;

        public bool IsOpen => state != IntroState.Hidden && gameObject.activeSelf;
        public bool IsCardAdjustmentLocked =>
            state == IntroState.CombatActive ||
            (state == IntroState.Countdown && localReadyWaiting) ||
            (!pendingRightIsUnknown &&
             state == IntroState.Countdown &&
             countdownRemaining <= CardAdjustmentLockSeconds);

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
        /// 点击「应战」后切入 7 秒倒计时（07:00），倒计时结束回调 <paramref name="onAccepted"/>。
        /// </summary>
        public void ShowPlayerEncounterPrompt(
            MatchPlayerState attacker,
            MatchPlayerState defender,
            Action onAccepted,
            Action onIgnored = null,
            string ignoreLabel = null,
            string subtitle = null,
            Action onCountdownStart = null,
            bool startCountdownOnAccept = true)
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
            pendingRightIsUnknown = false;
            pendingAllowSkip = true;
            startCountdownOnPromptAccept = startCountdownOnAccept;

            onPromptAccepted = onAccepted;
            onPromptIgnored = onIgnored;
            onCountdownStarted = onCountdownStart;
            onCountdownCompleted = null;
            onCountdownSkipped = null;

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
                centerWindow.gameObject.SetActive(true);
                centerWindow.sizeDelta = new Vector2(580f, 278f);
                centerWindow.localScale = Vector3.one * 0.94f;
            }

            if (combatStripObj != null)
            {
                combatStripObj.SetActive(false);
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
        /// 直接调出屏幕中央 7 秒倒计时（07:00）并从左右两侧滑入立绘。
        /// <paramref name="rightPlayerId"/> 为 0~3 时展示对应玩家立绘；小于 0（野怪）时右侧立绘留空。
        /// </summary>
        public void ShowCountdownDirect(
            int leftPlayerId,
            int rightPlayerId,
            string opponentDisplayName,
            bool isBoss,
            Action onCompleted,
            bool isUnknownEnemy = false,
            bool allowSkip = true,
            Action onSkipped = null,
            bool waitForOpponentOnSkip = false,
            bool holdOpenAtZero = false)
        {
            pendingLeftPlayerId = leftPlayerId;
            pendingRightPlayerId = rightPlayerId;
            pendingRightLabel = string.IsNullOrEmpty(opponentDisplayName)
                ? (rightPlayerId >= 0 ? $"玩家 {rightPlayerId + 1}" : "野怪")
                : opponentDisplayName;
            pendingRightIsBoss = isBoss;
            pendingRightIsUnknown = isUnknownEnemy;
            pendingAllowSkip = allowSkip;
            this.waitForOpponentOnSkip = waitForOpponentOnSkip;
            this.holdOpenAtZero = holdOpenAtZero;
            localReadyWaiting = false;
            countdownCompletedInvoked = false;
            onCountdownSkipped = onSkipped;

            onPromptAccepted = null;
            onPromptIgnored = null;
            onCountdownStarted = null;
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
            onCountdownStarted = null;
            onCountdownCompleted = null;
            onCountdownSkipped = null;
            onCombatSpeedToggle = null;
            onCombatSkip = null;
            waitForOpponentOnSkip = false;
            holdOpenAtZero = false;
            localReadyWaiting = false;
            countdownCompletedInvoked = false;
            ApplyCountdownSkipButtonVisual(readyWaiting: false);
            if (combatStripObj != null)
            {
                combatStripObj.SetActive(false);
            }

            if (centerWindow != null)
            {
                centerWindow.gameObject.SetActive(true);
            }

            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        public void ShowCombatStrip(Action onSpeedToggle, Action onSkip, bool countdownMode = false)
        {
            state = IntroState.CombatActive;
            onCombatSpeedToggle = onSpeedToggle;
            onCombatSkip = onSkip;
            if (centerWindow != null)
            {
                centerWindow.gameObject.SetActive(false);
            }

            if (combatStripObj != null)
            {
                combatStripObj.SetActive(true);
                combatStripObj.transform.SetAsLastSibling();
            }

            if (combatClockText != null)
            {
                combatClockText.color = InkBlack;
            }
        }

        public void UpdateCombatStrip(
            float elapsedSeconds,
            float totalSeconds,
            float speed,
            bool countdownMode = false)
        {
            float maxSeconds = totalSeconds > 0f ? totalSeconds : CombatDisplayMaxSeconds;
            if (combatClockText != null)
            {
                if (countdownMode)
                {
                    float remaining = Mathf.Max(0f, maxSeconds - elapsedSeconds);
                    combatClockText.text = string.Concat("剩余 ", remaining.ToString("0.0"), "s");
                    combatClockText.color = remaining <= 3f ? CombatCrimson : InkBlack;
                }
                else
                {
                    bool isOvertime = elapsedSeconds >= maxSeconds;
                    float shownElapsed = Mathf.Min(elapsedSeconds, maxSeconds);
                    combatClockText.text = string.Concat(
                        shownElapsed.ToString("0.0"),
                        "s / ",
                        maxSeconds.ToString("0.0"),
                        "s");
                    combatClockText.color = isOvertime ? CombatCrimson : InkBlack;
                }
            }

            if (combatSpeedText != null)
            {
                combatSpeedText.text = string.Concat("x", Mathf.RoundToInt(speed).ToString());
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

            if (state == IntroState.CombatActive)
            {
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
            localReadyWaiting = false;
            countdownCompletedInvoked = false;
            countdownVisualInitialized = false;
            ApplyCountdownSkipButtonVisual(readyWaiting: false);

            if (centerWindow != null)
            {
                centerWindow.gameObject.SetActive(true);
                centerWindow.sizeDelta = new Vector2(540f, 278f);
                centerWindow.localScale = Vector3.one;
            }

            if (combatStripObj != null)
            {
                combatStripObj.SetActive(false);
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
                    : (pendingRightIsUnknown ? "???" : (pendingRightIsBoss ? "BOSS" : "ENEMY"));
                headerModeText.color = CombatCrimson;
            }

            if (countdownVsLabel != null)
            {
                countdownVsLabel.text = $"玩家 {pendingLeftPlayerId + 1}  VS  {pendingRightLabel}";
            }

            if (countdownHintText != null)
            {
                countdownHintText.text = pendingRightIsUnknown
                    ? (pendingAllowSkip ? "无限准备时间 · 点击 Skip 开始战斗" : "正在观战 · 等待挑战者开启最终 Boss 战")
                    : "可调整珍宝 · 最后 2 秒锁定";
                countdownHintText.color = MutedSlate;
            }

            if (countdownSkipButton != null)
            {
                countdownSkipButton.gameObject.SetActive(pendingAllowSkip);
                ApplyCountdownSkipButtonVisual(readyWaiting: false);
            }

            ApplyCountdownVisual(CountdownDuration);
        }

        private float ComputeLeftTargetX()
        {
            float hudWidth = rootRect != null && rootRect.rect.width > 1f ? rootRect.rect.width : 1920f;
            float sideSpace = Mathf.Max(220f, (hudWidth - CardBandController.BaseBandWidth) * 0.5f);
            float midline = sideSpace * 0.5f;
            float faceNormX = CharacterCatalog.Get(LobbyState.GetCharacterId(pendingLeftPlayerId)).FaceNormX;
            float faceOffset = (0.5f - faceNormX) * PortraitWidth;
            return midline + faceOffset;
        }

        private float ComputeRightTargetX()
        {
            float hudWidth = rootRect != null && rootRect.rect.width > 1f ? rootRect.rect.width : 1920f;
            float sideSpace = Mathf.Max(220f, (hudWidth - CardBandController.BaseBandWidth) * 0.5f);
            float midline = sideSpace * 0.5f;
            float faceNormX = pendingRightPlayerId >= 0
                ? CharacterCatalog.Get(LobbyState.GetCharacterId(pendingRightPlayerId)).FaceNormX
                : BossFaceNormX;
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

            // 右侧：2/3/4P 直接调用 2/3/4P 立绘，Boss / ??? 调用 Boss 立绘，普通野怪留空
            Sprite rightSprite = ResolveRightIllustration();
            hasRightPortrait = rightSprite != null;
            if (rightPortraitRoot != null)
            {
                if (hasRightPortrait)
                {
                    rightPortraitRoot.gameObject.SetActive(true);
                    if (rightPortraitImage != null)
                    {
                        rightPortraitImage.sprite = rightSprite;
                        rightPortraitImage.enabled = true;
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

        private bool portraitsSlideSettled;
        private Image cachedCountdownProgressFillImage;
        private int lastCountdownSec = -1;
        private int lastCountdownCenti = -1;
        private bool lastCountdownLocked;
        private bool countdownVisualInitialized;

        private void TickPortraitsSlide(float dt)
        {
            if (slideElapsed <= 0f)
            {
                portraitsSlideSettled = false;
            }
            else if (portraitsSlideSettled)
            {
                return;
            }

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

            if (slideElapsed >= PortraitSlideDuration)
            {
                portraitsSlideSettled = true;
            }
        }

        private void TickCountdown(float dt)
        {
            if (pendingRightIsUnknown)
            {
                return;
            }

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

            if (holdOpenAtZero)
            {
                if (!countdownCompletedInvoked)
                {
                    countdownCompletedInvoked = true;
                    localReadyWaiting = true;
                    ApplyCountdownSkipButtonVisual(readyWaiting: true);

                    if (countdownHintText != null)
                    {
                        countdownHintText.text = "已就绪 · 等待对手…";
                        countdownHintText.color = CombatCrimson;
                    }

                    Action completion = onCountdownCompleted ?? onPromptAccepted;
                    onCountdownCompleted = null;
                    onPromptAccepted = null;
                    completion?.Invoke();
                }

                return;
            }

            CompleteCountdown();
        }

        private void CompleteCountdown()
        {
            if (state != IntroState.Countdown)
            {
                return;
            }

            if (countdownSkipButton != null)
            {
                countdownSkipButton.interactable = false;
            }

            Action completion = onCountdownCompleted ?? onPromptAccepted;
            onCountdownCompleted = null;
            onPromptAccepted = null;
            onCountdownSkipped = null;
            countdownCompletedInvoked = true;
            state = IntroState.CombatActive;
            if (centerWindow != null)
            {
                centerWindow.gameObject.SetActive(false);
            }

            completion?.Invoke();
        }

        private void HandleCountdownSkipClicked()
        {
            if (state != IntroState.Countdown || localReadyWaiting)
            {
                return;
            }

            Action skipped = onCountdownSkipped;
            onCountdownSkipped = null;
            skipped?.Invoke();

            if (waitForOpponentOnSkip)
            {
                localReadyWaiting = true;
                ApplyCountdownSkipButtonVisual(readyWaiting: true);

                if (countdownHintText != null)
                {
                    countdownHintText.text = "已就绪 · 等待对手…";
                    countdownHintText.color = CombatCrimson;
                }

                return;
            }

            countdownRemaining = 0f;
            countdownReachedZero = true;
            CompleteCountdown();
        }

        private void ApplyCountdownVisual(float remainingSeconds)
        {
            if (pendingRightIsUnknown)
            {
                if (countdownSecondsText != null)
                {
                    countdownSecondsText.gameObject.SetActive(false);
                }

                if (countdownColonText != null)
                {
                    countdownColonText.gameObject.SetActive(false);
                }

                if (countdownMillisText != null)
                {
                    countdownMillisText.gameObject.SetActive(false);
                }

                if (countdownInfinityText != null)
                {
                    countdownInfinityText.gameObject.SetActive(true);
                    countdownInfinityText.text = "∞";
                    countdownInfinityText.color = InkBlack;
                }

                if (countdownProgressFill != null)
                {
                    countdownProgressFill.anchorMax = Vector2.one;
                    Image fillImg = countdownProgressFill.GetComponent<Image>();
                    if (fillImg != null)
                    {
                        fillImg.color = TacticalYellow;
                    }
                }

                if (countdownHintText != null)
                {
                    countdownHintText.text = localReadyWaiting
                        ? "已就绪 · 等待对手…"
                        : (pendingAllowSkip
                            ? "无限准备时间 · 点击 Skip 开始战斗"
                            : "正在观战 · 等待挑战者开启最终 Boss 战");
                    countdownHintText.color = localReadyWaiting ? CombatCrimson : MutedSlate;
                }

                return;
            }

            if (countdownSecondsText != null)
            {
                countdownSecondsText.gameObject.SetActive(true);
            }

            if (countdownColonText != null)
            {
                countdownColonText.gameObject.SetActive(true);
            }

            if (countdownMillisText != null)
            {
                countdownMillisText.gameObject.SetActive(true);
            }

            if (countdownInfinityText != null)
            {
                countdownInfinityText.gameObject.SetActive(false);
            }

            int maxCentis = Mathf.RoundToInt(CountdownDuration * 100f);
            int totalCentis = Mathf.Clamp(Mathf.CeilToInt(remainingSeconds * 100f), 0, maxCentis);
            int sec = totalCentis / 100;
            int centi = totalCentis % 100;
            bool locked = remainingSeconds <= CardAdjustmentLockSeconds;
            bool lockedChanged = !countdownVisualInitialized || locked != lastCountdownLocked;

            Color digitColor = locked ? CombatCrimson : InkBlack;

            if (countdownSecondsText != null && (!countdownVisualInitialized || sec != lastCountdownSec || lockedChanged))
            {
                countdownSecondsText.text = sec.ToString("D2");
                countdownSecondsText.color = digitColor;
            }

            if (countdownColonText != null && lockedChanged)
            {
                countdownColonText.color = digitColor;
            }

            if (countdownMillisText != null && (!countdownVisualInitialized || centi != lastCountdownCenti || lockedChanged))
            {
                countdownMillisText.text = centi.ToString("D2");
                countdownMillisText.color = digitColor;
            }

            if (countdownProgressFill != null)
            {
                float ratio = Mathf.Clamp01(remainingSeconds / CountdownDuration);
                countdownProgressFill.anchorMax = new Vector2(ratio, 1f);
                if (cachedCountdownProgressFillImage == null)
                {
                    cachedCountdownProgressFillImage = countdownProgressFill.GetComponent<Image>();
                }

                if (cachedCountdownProgressFillImage != null && lockedChanged)
                {
                    cachedCountdownProgressFillImage.color = locked ? CombatCrimson : TacticalYellow;
                }
            }

            if (countdownHintText != null && lockedChanged && !localReadyWaiting)
            {
                countdownHintText.text = locked
                    ? "最后 2 秒无法调整珍宝 · 战斗即将开始"
                    : "可调整珍宝 · 最后 2 秒锁定";
                countdownHintText.color = locked ? CombatCrimson : MutedSlate;
            }

            lastCountdownSec = sec;
            lastCountdownCenti = centi;
            lastCountdownLocked = locked;
            countdownVisualInitialized = true;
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

            if (!startCountdownOnPromptAccept)
            {
                Action accepted = onPromptAccepted;
                HideImmediate();
                accepted?.Invoke();
                return;
            }

            onCountdownCompleted = onPromptAccepted;
            Action countdownStart = onCountdownStarted;
            onPromptAccepted = null;
            onPromptIgnored = null;
            onCountdownStarted = null;
            EnterCountdownState();
            countdownStart?.Invoke();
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

            // 3. 屏幕中间窗口（选项框 & 7秒倒计时共用）
            GameObject windowObj = new GameObject(
                "CenterWindow",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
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
            BuildCombatStrip(root, font, numFont);
        }

        private void BuildCombatStrip(RectTransform parent, Font font, Font numFont)
        {
            combatStripObj = new GameObject(
                "CombatHudStrip",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
            combatStripObj.transform.SetParent(parent, false);
            RectTransform rect = combatStripObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(540f, 84f);

            Image bg = combatStripObj.GetComponent<Image>();
            bg.color = PureWhite;
            bg.raycastTarget = true;

            Outline outline = combatStripObj.GetComponent<Outline>();
            outline.effectColor = new Color(0.54f, 0.57f, 0.62f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = combatStripObj.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.36f);
            shadow.effectDistance = new Vector2(7f, -9f);

            // 左侧强调竖条，呼应中间弹窗设计
            BoardHudOverlayFactory.CreateBar(
                rect,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, 0f),
                CombatCrimson);

            combatClockText = BoardHudOverlayFactory.CreateText(
                rect,
                "CombatClock",
                "0.0s / 0.0s",
                numFont != null ? numFont : font,
                28,
                FontStyle.Bold,
                new Vector2(24f, 0f),
                new Vector2(250f, 84f),
                TextAnchor.MiddleLeft);
            combatClockText.color = InkBlack;

            combatSpeedButton = CreateStripButton(
                rect,
                "SpeedButton",
                "x2",
                font,
                new Vector2(-170f, 0f),
                new Vector2(78f, 42f),
                SoftPanelGray,
                InkBlack,
                out combatSpeedText);
            combatSpeedButton.onClick.AddListener(() => onCombatSpeedToggle?.Invoke());

            combatSkipButton = CreateStripButton(
                rect,
                "SkipButton",
                "直接结束",
                font,
                new Vector2(-20f, 0f),
                new Vector2(136f, 42f),
                InkBlack,
                TacticalYellow,
                out _);
            combatSkipButton.onClick.AddListener(() => onCombatSkip?.Invoke());

            combatStripObj.SetActive(false);
        }

        private static Button CreateStripButton(
            RectTransform parent,
            string name,
            string text,
            Font font,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color textColor,
            out Text label)
        {
            GameObject go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            go.GetComponent<Image>().color = bgColor;
            Outline btnOutline = go.GetComponent<Outline>();
            btnOutline.effectColor = new Color(0.54f, 0.57f, 0.62f, 1f);
            btnOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;

            GameObject lblObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblObj.transform.SetParent(rect, false);
            RectTransform lblRect = lblObj.GetComponent<RectTransform>();
            Stretch(lblRect);
            label = lblObj.GetComponent<Text>();
            label.text = text;
            label.font = font;
            label.fontSize = 18;
            label.fontStyle = FontStyle.Bold;
            label.color = textColor;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            return btn;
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
            vsRect.sizeDelta = new Vector2(-196f, 30f);

            countdownSkipButton = CreateStripButton(
                rect,
                "CountdownSkipButton",
                "Skip",
                font,
                new Vector2(10f, -2f),
                new Vector2(88f, 30f),
                SoftPanelGray,
                InkBlack,
                out countdownSkipLabel);
            RectTransform skipRect = countdownSkipButton.GetComponent<RectTransform>();
            skipRect.anchorMin = new Vector2(1f, 1f);
            skipRect.anchorMax = new Vector2(1f, 1f);
            skipRect.pivot = new Vector2(1f, 1f);
            skipRect.anchoredPosition = new Vector2(10f, -2f);
            ColorBlock skipColors = countdownSkipButton.colors;
            skipColors.normalColor = Color.white;
            skipColors.highlightedColor = new Color(0.92f, 0.94f, 0.97f, 1f);
            skipColors.pressedColor = new Color(0.86f, 0.89f, 0.94f, 1f);
            skipColors.selectedColor = Color.white;
            skipColors.disabledColor = Color.white;
            countdownSkipButton.colors = skipColors;
            Outline skipOutline = countdownSkipButton.GetComponent<Outline>();
            if (skipOutline != null)
            {
                skipOutline.effectColor = InkBlack;
            }
            if (countdownSkipLabel != null)
            {
                countdownSkipLabel.fontSize = 14;
                countdownSkipLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            countdownSkipButton.onClick.AddListener(HandleCountdownSkipClicked);

            // 中央倒计时 07:00（秒 : 毫秒拆分固定位置，冒号绝对居中不抖动）
            GameObject clockRow = new GameObject("ClockRow", typeof(RectTransform));
            clockRow.transform.SetParent(rect, false);
            RectTransform clockRect = clockRow.GetComponent<RectTransform>();
            clockRect.anchorMin = new Vector2(0.5f, 0.5f);
            clockRect.anchorMax = new Vector2(0.5f, 0.5f);
            clockRect.pivot = new Vector2(0.5f, 0.5f);
            clockRect.anchoredPosition = new Vector2(0f, 6f);
            clockRect.sizeDelta = new Vector2(360f, 104f);

            countdownSecondsText = CreateClockPart(
                clockRect, "Seconds", "07", numFont, 84,
                new Vector2(-92f, 0f), new Vector2(140f, 100f), TextAnchor.MiddleRight);

            countdownColonText = CreateClockPart(
                clockRect, "Colon", ":", numFont, 80,
                new Vector2(0f, 4f), new Vector2(36f, 100f), TextAnchor.MiddleCenter);

            countdownMillisText = CreateClockPart(
                clockRect, "Millis", "00", numFont, 84,
                new Vector2(92f, 0f), new Vector2(140f, 100f), TextAnchor.MiddleLeft);

            countdownInfinityText = CreateClockPart(
                clockRect, "Infinity", "∞", font != null ? font : numFont, 102,
                Vector2.zero, new Vector2(220f, 104f), TextAnchor.MiddleCenter);
            countdownInfinityText.gameObject.SetActive(false);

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

        private void ApplyCountdownSkipButtonVisual(bool readyWaiting)
        {
            if (countdownSkipButton != null)
            {
                countdownSkipButton.interactable = pendingAllowSkip && !readyWaiting;
                Image bg = countdownSkipButton.GetComponent<Image>();
                if (bg != null)
                {
                    bg.color = readyWaiting ? ReadyBadgeBg : SoftPanelGray;
                }

                Outline skipOutline = countdownSkipButton.GetComponent<Outline>();
                if (skipOutline != null)
                {
                    skipOutline.effectColor = readyWaiting ? CombatCrimson : InkBlack;
                }
            }

            if (countdownSkipLabel != null)
            {
                countdownSkipLabel.text = readyWaiting ? "已就绪" : "Skip";
                countdownSkipLabel.color = readyWaiting ? CombatCrimson : InkBlack;
            }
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
                typeof(ProjectArtOfAll.UI.PixelOutline),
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

        private Sprite ResolveRightIllustration()
        {
            if (pendingRightPlayerId >= 0)
            {
                return ResolvePlayerIllustration(pendingRightPlayerId);
            }

            if (pendingRightIsBoss || pendingRightIsUnknown)
            {
                return CharacterCatalog.LoadSprite(CharacterCatalog.Boss1IllustrationPath);
            }

            return null;
        }

        private static Sprite ResolvePlayerIllustration(int playerId)
        {
            return CharacterCatalog.LoadIllustration(LobbyState.GetCharacterId(playerId));
        }

        private static Font GetNumericFont(Font fallback)
        {
            return ProjectArtOfAll.UI.DynamicFontGuard.GetSerifFont() ?? fallback;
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
