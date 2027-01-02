using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Events;

namespace ProjectArtOfAll.Board
{
    [AddComponentMenu("Project Art of All/UI/Board HUD")]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardHudController : MonoBehaviour
    {
        [Header("Dice")]
        [SerializeField] private Text diceResult;
        [SerializeField] private Button diceButton;
        [SerializeField] private BoardGameplayController boardGameplay;
        [SerializeField] private Text matchStatus;

        [Header("Fork Arrows")]
        [SerializeField] private RectTransform forkArrowLayer;
        [SerializeField] private Button[] forkArrowButtons;
        [SerializeField] private Text[] forkArrowLabels;

        [Header("Player Encounter")]
        [SerializeField] private GameObject encounterOverlay;
        [SerializeField] private RectTransform encounterPanel;
        [SerializeField] private Text encounterTitle;
        [SerializeField] private Text encounterSubtitle;
        [SerializeField] private Text encounterAttackerName;
        [SerializeField] private Text encounterAttackerStats;
        [SerializeField] private Text encounterAttackerLoadout;
        [SerializeField] private Text encounterDefenderName;
        [SerializeField] private Text encounterDefenderStats;
        [SerializeField] private Text encounterDefenderLoadout;
        [SerializeField] private Text encounterStakes;
        [SerializeField] private Button encounterAcceptButton;
        [SerializeField] private Text encounterAcceptLabel;
        [SerializeField] private Button encounterIgnoreButton;
        [SerializeField] private Text encounterIgnoreLabel;

        [Header("Baked Overlays")]
        [SerializeField] private BoardHudCardDrawerView cardView;
        [SerializeField] private BoardHomeStopView homeStopView;
        [SerializeField] private BoardNormaChoiceView normaChoiceView;
        [SerializeField] private BoardHudRewardChoiceView rewardView;
        [SerializeField] private BoardHudShopView shopView;
        [SerializeField] private BoardHudEventView eventView;
        [SerializeField] private BoardHudCombatResultView combatResultView;

        private float lastFittedBandHeight = -1f;
        [SerializeField] private PlayerCornerPanels cornerPanels;
        [SerializeField] private OpponentDossierView dossier;
        [SerializeField] private PauseOverlayView pauseOverlay;
        [SerializeField] private BoardEventFeed eventFeed;
        [SerializeField] private BoardFieldInfoPanel fieldInfo;
        [SerializeField] private Button testUiButton;
        [SerializeField] private BoardTileTooltip tileTooltip;
        [SerializeField] private BoardRoundBanner roundBanner;
        [SerializeField] private CombatPlaybackView combatPlayback;
        [SerializeField] private CardTooltipView cardTooltip;
        [SerializeField] private CardBandSceneView cardBandView;

        private bool isCardViewOpen;
        private Action<int> forkSelectionHandler;
        private bool forkArrowsVisible;
        private IReadOnlyList<BoardForkChoice> activeForkChoices;
        private CanvasGroup forkArrowCanvasGroup;
        private Coroutine forkFadeCoroutine;
        private Image[] forkArrowDirectionIcons;

        private const string DirectionArrowResourcePath = "UI/icon_direction_arrow";
        private const float ForkFadeInSeconds = 0.22f;
        private const float ForkFadeOutSeconds = 0.20f;
        private const float ForkArrowButtonSize = 56f;
        private const float ForkArrowIconSize = 32f;
        private static readonly Color ForkArrowInkColor =
            new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color ForkHoverYellow =
            new Color(0.97f, 0.78f, 0.06f, 1f);
        private static Sprite cachedDirectionArrowSprite;
        private Action encounterAcceptedHandler;
        private Action encounterIgnoredHandler;
        private bool encounterVisible;
        private float encounterShownAt;
        private bool encounterButtonBound;
        private bool testUiVisible;
        private Button[] diceRangeButtons;
        private Button developerCodexButton;
        private CardCodexView developerCodex;
        private Button developerEventButton;
        private DeveloperEventPickerView developerEventPicker;
        private CardBandController cardBand;
        private Action<HomeUpgradeChoice> homeStopHandler;
        private Button homeUpgradeWinsButton;
        private Text homeUpgradeWinsLabel;
        private Button rewardSkipButton;
        private Text rewardSkipLabel;
        private Action<NormaType> normaChoiceHandler;
        private Action<int> shopBuyHandler;
        private Action shopRerollHandler;
        private Action shopLeaveHandler;
        private Action<int> rewardChoiceHandler;
        private Action<int> eventChoiceHandler;
        private MatchEventSession shownEvent;
        private MatchPlayerState cachedPlayer;
        private StandeeClickPopupController standeeClickPopup;
        private CombatIntroOverlayView combatIntroOverlay;
        private TopRightEnemyCardView topRightEnemyCard;
        private TopEnemyCardBandView topEnemyCardBand;
        private CombatArenaPlaybackController combatArenaPlayback;
        private TopLeftPlayerCardView topLeftPlayerCardView;
        private MatchPlayerState combatLeftPlayer;
        private bool combatCornerActive;
        public bool IsCombatCornerActive => combatCornerActive;
        private float combatCornerSlideT;
        private const float CombatCornerSlideDuration = 0.28f;
        private const float TopRightHiddenY = 100f;
        private const float DiceHiddenY = -265f;
        private GameObject modalDimOverlay;
        private GameObject quickPauseDimOverlay;
        private GameObject hostDisconnectedOverlay;
        private Button hostDisconnectedExitButton;
        private Action hostDisconnectedExitHandler;
        private BoardVictoryView victoryView;
        public bool IsHostDisconnectedVisible =>
            hostDisconnectedOverlay != null && hostDisconnectedOverlay.activeSelf;
        private CanvasGroup warpFadeGroup;
        private Button globalSettingsButton;
        private Button globalPauseButton;
        private Button tileIconToggleButton;
        private Image tileIconToggleBackground;
        private Image tileIconToggleGlyph;
        private bool isQuickPaused;
        public bool IsPaused =>
            !GameSession.IsOnlineMatch &&
            (isQuickPaused || (pauseOverlay != null && pauseOverlay.IsOpen));
        private DicePanelSchemeBView diceSchemeBView;
        private bool diceInteractableState;
        private int activeDiceModifier;
        private bool hasRolledDiceResult;
        private int lastDiceResultValue;
        private int lastDiceAppliedModifier;
        private bool tileIconsHidden;

        private const float AvgHudTransitionDuration = 0.28f;
        private const float AvgCardBandSlideOffsetY = -360f;
        private const float AvgLeftInfoSlideOffsetX = -420f;
        private const float AvgDiceSlideOffsetX = 340f;
        private float avgHudTransitionT;
        private bool avgHudSnapshotTaken;
        private readonly List<AvgHudEntry> avgHudEntries = new List<AvgHudEntry>();

        private sealed class AvgHudEntry
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2 BasePosition;
            public Vector2 HiddenOffset;
            public bool AnimatePosition;
            public float BaseAlpha;
            public bool BaseBlocksRaycasts;
            public bool BaseInteractable;
        }
#if UNITY_EDITOR
        private bool debugStepArmed;
        private string debugStepBuffer = string.Empty;
#endif
        private MatchState cachedState;

        public MatchState CurrentCachedState => cachedState;
        private int humanPlayerId = -1;
        private int bannerRound = -1;
        private int eventCursor = -1;
        private readonly Dictionary<int, int> deferredWinDeltas = new Dictionary<int, int>();

        public void AddDeferredWinDelta(int playerId, int delta)
        {
            if (delta == 0)
            {
                return;
            }

            deferredWinDeltas.TryGetValue(playerId, out int current);
            int next = current + delta;
            if (next == 0)
            {
                deferredWinDeltas.Remove(playerId);
            }
            else
            {
                deferredWinDeltas[playerId] = next;
            }
        }

        public void ClearDeferredWinDeltas()
        {
            deferredWinDeltas.Clear();
        }

        public int GetDisplayedWins(MatchPlayerState player)
        {
            if (player == null)
            {
                return 0;
            }

            return deferredWinDeltas.TryGetValue(player.Id, out int deferred)
                ? Mathf.Max(0, player.Wins - deferred)
                : player.Wins;
        }

        private void Awake()
        {
            diceInteractableState = diceButton != null && diceButton.interactable;
            ApplyDicePanelArknightsStyle();

            if (Application.isPlaying)
            {
                EnsureModernDiceViews();
                ApplyActiveDiceStyleMode();
                BindOverlayViews();
                ApplyGameSettings();
                standeeClickPopup = gameObject.GetComponent<StandeeClickPopupController>();
                if (standeeClickPopup == null)
                {
                    standeeClickPopup = gameObject.AddComponent<StandeeClickPopupController>();
                }
                standeeClickPopup.Initialize(this, (RectTransform)transform);
            }

            isCardViewOpen = false;

            if (diceResult != null)
            {
                diceResult.text = FormatDiceDisplay("—", activeDiceModifier);
            }

            HideForkChoices();
            HideEncounter();
            HideHomeStopPrompt();
            HideNormaChoice();
            GameSettings.Changed -= OnGameSettingsChanged;
            GameSettings.Changed += OnGameSettingsChanged;
            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            SetTestUiVisible(false);
        }

        private RectTransform ResolveOverlayParent()
        {
            Transform baked = transform.Find("BakedOverlays");
            return baked is RectTransform bakedRect ? bakedRect : (RectTransform)transform;
        }

        private T FindOverlayComponent<T>(RectTransform parent, string childName) where T : Component
        {
            Transform existing = parent != null ? parent.Find(childName) : null;
            if (existing == null && parent != transform)
            {
                existing = transform.Find(childName);
            }

            return existing != null ? existing.GetComponent<T>() : null;
        }

        private void EnsureTestUiButton()
        {
            if (testUiButton != null)
            {
                return;
            }

            RectTransform parent = ResolveOverlayParent();
            testUiButton = FindOverlayComponent<Button>(parent, "TestUiToggle");
            if (testUiButton == null)
            {
                testUiButton = BoardHudOverlayFactory.CreateDebugToggleButton(
                    parent,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }

            if (testUiButton != null)
            {
                testUiButton.gameObject.SetActive(false);
            }
        }

        private void EnsureTileTooltip()
        {
            if (tileTooltip != null)
            {
                return;
            }

            RectTransform parent = ResolveOverlayParent();
            tileTooltip = FindOverlayComponent<BoardTileTooltip>(parent, "BoardTileTooltip");
            if (tileTooltip == null)
            {
                tileTooltip = BoardTileTooltip.Create(
                    parent,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }
        }

        private void EnsureRoundBanner()
        {
            if (roundBanner == null)
            {
                RectTransform parent = ResolveOverlayParent();
                roundBanner = FindOverlayComponent<BoardRoundBanner>(parent, "BoardRoundBanner");
                if (roundBanner == null)
                {
                    roundBanner = BoardRoundBanner.Create(
                        parent,
                        HudFont ?? BoardHudOverlayFactory.CreateFont());
                }
            }

            // 回合/阶段提示已迁移到棋盘中央黑色圆柱上表面，运行时隐藏旧顶部横幅并保留序列化引用以兼容烘焙校验。
            if (Application.isPlaying && roundBanner != null && roundBanner.gameObject.activeSelf)
            {
                roundBanner.gameObject.SetActive(false);
            }
        }

        private void EnsureShopView()
        {
            if (shopView != null &&
                shopView.Overlay != null &&
                shopView.Title != null &&
                shopView.Subtitle != null &&
                HasValidButtons(shopView.Buttons) &&
                shopView.RerollButton != null &&
                shopView.RerollLabel != null &&
                shopView.LeaveButton != null &&
                shopView.LeaveLabel != null)
            {
                return;
            }

            if (shopView != null && shopView.Overlay != null)
            {
                shopView.Overlay.SetActive(false);
                if (Application.isPlaying)
                {
                    Destroy(shopView.Overlay);
                }
                else
                {
                    DestroyImmediate(shopView.Overlay);
                }
            }

            shopView = BoardHudOverlayFactory.CreateShopView(
                ResolveOverlayParent(),
                HudFont ?? BoardHudOverlayFactory.CreateFont());
        }

        private static bool HasValidButtons(Button[] buttons)
        {
            if (buttons == null || buttons.Length == 0)
            {
                return false;
            }

            for (int index = 0; index < buttons.Length; index++)
            {
                if (buttons[index] == null)
                {
                    return false;
                }
            }

            return true;
        }

        public void ApplyDicePanelArknightsStyle()
        {
            if (diceButton == null)
            {
                return;
            }

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.38f, 0.42f, 0.48f, 1f);

            RectTransform diceRect = (RectTransform)diceButton.transform;
            diceRect.anchorMin = new Vector2(1f, 0f);
            diceRect.anchorMax = new Vector2(1f, 0f);
            diceRect.pivot = new Vector2(1f, 0f);
            diceRect.anchoredPosition = new Vector2(-24f, 24f);
            diceRect.sizeDelta = new Vector2(205f, 170f);

            for (int i = diceRect.childCount - 1; i >= 0; i--)
            {
                Transform child = diceRect.GetChild(i);
                if (child.name == "DeveloperRollControls" || child.name.StartsWith("DebugRange_"))
                {
                    if (Application.isPlaying)
                    {
                        Destroy(child.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(child.gameObject);
                    }
                }
            }

            Image bg = diceButton.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = Color.white;
                bg.raycastTarget = true;
            }

            Outline border = diceButton.GetComponent<Outline>();
            if (border == null)
            {
                border = diceButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }
            border.effectColor = inkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = diceButton.GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = diceButton.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(5f, -6f);

            Font baseFont = diceResult != null && diceResult.font != null
                ? diceResult.font
                : BoardHudOverlayFactory.CreateFont();
            Font timesFont = DynamicFontGuard.GetSerifFont();

            Transform oldTitle = diceRect.Find("Title");
            if (oldTitle != null)
            {
                oldTitle.gameObject.SetActive(false);
            }

            Transform headerTransform = diceRect.Find("HeaderBar");
            if (headerTransform == null)
            {
                GameObject header = BoardHudOverlayFactory.CreateBar(
                    diceRect, "HeaderBar",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -35f), Vector2.zero,
                    inkBlack);
                headerTransform = header.transform;
                Text headerLeft = BoardHudOverlayFactory.CreateText(
                    headerTransform, "HeaderTag", "DICE",
                    timesFont != null ? timesFont : baseFont, 18, FontStyle.Bold,
                    new Vector2(15f, 0f), new Vector2(100f, 35f), TextAnchor.MiddleLeft);
                headerLeft.color = Color.white;

                Text headerRight = BoardHudOverlayFactory.CreateText(
                    headerTransform, "RollTag", "ROLL",
                    baseFont, 14, FontStyle.Bold,
                    new Vector2(105f, 0f), new Vector2(85f, 35f), TextAnchor.MiddleRight);
                headerRight.color = tacticalYellow;
            }
            else
            {
                if (headerTransform is RectTransform headerRect)
                {
                    headerRect.offsetMin = new Vector2(0f, -35f);
                    headerRect.offsetMax = Vector2.zero;
                }

                Text headerLeft = headerTransform.Find("HeaderTag")?.GetComponent<Text>();
                if (headerLeft != null)
                {
                    headerLeft.fontSize = 18;
                    headerLeft.rectTransform.anchoredPosition = new Vector2(15f, 0f);
                    headerLeft.rectTransform.sizeDelta = new Vector2(100f, 35f);
                }

                Text headerRight = headerTransform.Find("RollTag")?.GetComponent<Text>();
                if (headerRight != null)
                {
                    headerRight.fontSize = 14;
                    headerRight.rectTransform.anchoredPosition = new Vector2(105f, 0f);
                    headerRight.rectTransform.sizeDelta = new Vector2(85f, 35f);
                }
            }

            if (diceResult != null)
            {
                diceResult.font = timesFont != null ? timesFont : baseFont;
                diceResult.fontSize = 55;
                diceResult.fontStyle = FontStyle.Bold;
                diceResult.color = inkBlack;
                diceResult.alignment = TextAnchor.MiddleCenter;
                diceResult.supportRichText = true;
                RectTransform resRect = diceResult.rectTransform;
                resRect.anchorMin = new Vector2(0f, 0f);
                resRect.anchorMax = new Vector2(1f, 1f);
                resRect.offsetMin = new Vector2(0f, 35f);
                resRect.offsetMax = new Vector2(0f, -35f);
            }

            Transform hintTf = diceRect.Find("Hint");
            if (hintTf != null)
            {
                Text hintText = hintTf.GetComponent<Text>();
                if (hintText != null)
                {
                    hintText.color = mutedSlate;
                    hintText.fontSize = 18;
                    hintText.text = "点击投骰";
                    hintText.alignment = TextAnchor.MiddleCenter;
                    RectTransform hRect = hintText.rectTransform;
                    hRect.anchorMin = new Vector2(0f, 0f);
                    hRect.anchorMax = new Vector2(1f, 0f);
                    hRect.pivot = new Vector2(0.5f, 0f);
                    hRect.anchoredPosition = new Vector2(0f, 8f);
                    hRect.sizeDelta = new Vector2(0f, 28f);
                }
            }

#if UNITY_EDITOR
            if (Application.isPlaying)
            {
                DiceRightClickDebugHandler rc = diceButton.GetComponent<DiceRightClickDebugHandler>();
                if (rc == null)
                {
                    rc = diceButton.gameObject.AddComponent<DiceRightClickDebugHandler>();
                }
                rc.Bind(this);
            }
#endif

            if (Application.isPlaying)
            {
                EnsureModernDiceViews();
                ApplyActiveDiceStyleMode();
            }
        }

        private void EnsureModernDiceViews()
        {
            if (!Application.isPlaying || diceButton == null)
            {
                return;
            }

            if (diceSchemeBView != null)
            {
                return;
            }

            RectTransform diceParent = diceButton.transform.parent as RectTransform;
            if (diceParent == null)
            {
                diceParent = (RectTransform)transform;
            }

            Font uiFont = DynamicFontGuard.GetUiFont();
            if (uiFont == null)
            {
                uiFont = BoardHudOverlayFactory.CreateFont();
            }

            int baseSiblingIndex = diceButton.transform.parent == diceParent
                ? diceButton.transform.GetSiblingIndex()
                : -1;

            diceSchemeBView = DicePanelSchemeBView.Create(diceParent, uiFont);
            if (baseSiblingIndex >= 0)
            {
                diceSchemeBView.RootRect.SetSiblingIndex(baseSiblingIndex);
            }

            BindModernDiceView(diceSchemeBView);
        }

        private void BindModernDiceView(IDicePanelView view)
        {
            if (view == null || view.InteractableButton == null)
            {
                return;
            }

            Button button = view.InteractableButton;
            button.onClick.RemoveListener(RollDice);
            button.onClick.AddListener(RollDice);

#if UNITY_EDITOR
            DiceRightClickDebugHandler rc = button.GetComponent<DiceRightClickDebugHandler>();
            if (rc == null)
            {
                rc = button.gameObject.AddComponent<DiceRightClickDebugHandler>();
            }

            rc.Bind(this);
#endif
        }

        private IDicePanelView GetActiveModernDiceView()
        {
            return Application.isPlaying ? diceSchemeBView : null;
        }

        private RectTransform GetActiveDiceRect()
        {
            IDicePanelView modern = GetActiveModernDiceView();
            if (modern != null && modern.RootRect != null)
            {
                return modern.RootRect;
            }

            return diceButton != null ? (RectTransform)diceButton.transform : null;
        }

        private Button GetActiveDiceButton()
        {
            IDicePanelView modern = GetActiveModernDiceView();
            if (modern != null && modern.InteractableButton != null)
            {
                return modern.InteractableButton;
            }

            return diceButton;
        }

        private void ApplyActiveDiceStyleMode()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            bool showModern = diceSchemeBView != null;
            if (diceButton != null)
            {
                diceButton.gameObject.SetActive(!showModern);
            }

            if (diceSchemeBView != null)
            {
                diceSchemeBView.RootObject.SetActive(true);
            }

            RectTransform activeRect = GetActiveDiceRect();
            cachedDiceButtonRect = activeRect;
            if (activeRect != null)
            {
                float targetY = 24f;
                if (combatCornerSlideT > 0f)
                {
                    float inv = 1f - Mathf.Clamp01(combatCornerSlideT);
                    float eased = 1f - (inv * inv * inv);
                    targetY = Mathf.Lerp(24f, DiceHiddenY, eased);
                }

                activeRect.anchoredPosition = new Vector2(-24f, targetY);
            }

            if (cardBand != null)
            {
                cardBand.DiceButtonTarget = activeRect;
            }

            SyncActiveDiceVisualState();
        }

        private void SyncActiveDiceVisualState()
        {
            if (diceButton != null)
            {
                diceButton.interactable = diceInteractableState;
            }

            if (diceSchemeBView != null)
            {
                diceSchemeBView.SetInteractable(diceInteractableState);
            }

            bool isDebugArmed = false;
            string currentDebugBuffer = string.Empty;
#if UNITY_EDITOR
            isDebugArmed = debugStepArmed;
            currentDebugBuffer = debugStepBuffer;
#endif

            if (diceResult != null)
            {
                if (isDebugArmed)
                {
                    diceResult.text = string.IsNullOrEmpty(currentDebugBuffer)
                        ? "_"
                        : currentDebugBuffer + "_";
                }
                else if (hasRolledDiceResult)
                {
                    diceResult.text = FormatDiceDisplay(
                        lastDiceResultValue.ToString(),
                        lastDiceAppliedModifier);
                }
                else
                {
                    diceResult.text = FormatDiceDisplay("—", activeDiceModifier);
                }
            }

#if UNITY_EDITOR
            SetDiceHintText(isDebugArmed ? "输入1-99 回车" : "点击投骰");
#endif

            IDicePanelView activeModern = GetActiveModernDiceView();
            if (activeModern == null)
            {
                return;
            }

            if (isDebugArmed)
            {
                activeModern.SetModifier(activeDiceModifier);
                activeModern.SetInteractable(diceInteractableState);
                activeModern.SetDebugInput(currentDebugBuffer, "输入1-99 回车");
            }
            else if (hasRolledDiceResult)
            {
                activeModern.SetResult(
                    lastDiceResultValue,
                    lastDiceAppliedModifier,
                    animateRoll: false);
                activeModern.SetInteractable(diceInteractableState);
            }
            else if (diceInteractableState)
            {
                activeModern.ResetToReady(activeDiceModifier);
                activeModern.SetInteractable(true);
            }
            else
            {
                activeModern.ResetToReady(activeDiceModifier);
                activeModern.SetStandby();
                activeModern.SetInteractable(false);
            }
        }

        private void SelectDebugRange(int steps)
        {
            if (!GameSettings.DeveloperMode)
            {
                return;
            }

            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            boardGameplay?.DebugRollDice(steps);
        }

        private void EnsureDeveloperCodexButton()
        {
            if (developerCodexButton != null)
            {
                return;
            }

            developerCodexButton = BoardHudOverlayFactory.CreateDebugToggleButton(
                (RectTransform)transform,
                BoardHudOverlayFactory.CreateFont(),
                "DeveloperCodexToggle",
                "图鉴",
                88f);
            developerCodexButton.onClick.RemoveAllListeners();
            developerCodexButton.onClick.AddListener(OpenDeveloperCodex);
        }

        public void OpenDeveloperCodex()
        {
            if (!GameSettings.DeveloperMode)
            {
                return;
            }

            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            RectTransform canvas = CardTooltipHost.CanvasRect(transform);
            if (canvas == null)
            {
                return;
            }

            if (developerCodex == null)
            {
                developerCodex = CardCodexView.Create(
                    canvas,
                    BoardHudOverlayFactory.CreateFont());
            }

            developerCodex.ConfigureDeveloper(
                true,
                card =>
                {
                    cardBand?.MarkAcquireOriginScreen(Input.mousePosition);
                    return boardGameplay == null
                        ? "当前没有进行中的对局"
                        : boardGameplay.GrantDeveloperCard(card.Id);
                });
            developerCodex.Show();
        }

        private void EnsureDeveloperEventButton()
        {
            if (developerEventButton != null)
            {
                return;
            }

            developerEventButton = BoardHudOverlayFactory.CreateDebugToggleButton(
                (RectTransform)transform,
                BoardHudOverlayFactory.CreateFont(),
                "DeveloperEventToggle",
                "事件",
                160f);
            developerEventButton.onClick.RemoveAllListeners();
            developerEventButton.onClick.AddListener(OpenDeveloperEventPicker);
        }

        public void OpenDeveloperEventPicker()
        {
            if (!GameSettings.DeveloperMode)
            {
                return;
            }

            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            RectTransform canvas = CardTooltipHost.CanvasRect(transform);
            if (canvas == null)
            {
                return;
            }

            if (developerEventPicker == null)
            {
                developerEventPicker = DeveloperEventPickerView.Create(
                    canvas,
                    BoardHudOverlayFactory.CreateFont());
            }

            developerEventPicker.Show(
                kind =>
                {
                    if (boardGameplay == null)
                    {
                        SetMatchStatus("当前没有进行中的对局");
                        return;
                    }

                    string result = boardGameplay.TriggerDeveloperEvent(kind);
                    if (!string.IsNullOrEmpty(result))
                    {
                        SetMatchStatus(result);
                    }
                },
                startCombat =>
                {
                    if (boardGameplay == null)
                    {
                        SetMatchStatus("当前没有进行中的对局");
                        return;
                    }

                    string result = boardGameplay.TriggerDeveloperEndgame(startCombat);
                    if (!string.IsNullOrEmpty(result))
                    {
                        SetMatchStatus(result);
                    }
                });
        }

        private void ApplyDeveloperMode()
        {
            bool devToolsEnabled = !GameSession.IsOnlineMatch && GameSettings.DeveloperMode;
#if UNITY_EDITOR
            bool testUiEnabled = devToolsEnabled;
#else
            bool testUiEnabled = false;
#endif
            // 编辑器与 build 包体共享同一位置的「图鉴」（拿牌）和「事件」（唤起事件）按钮。
            if (devToolsEnabled || developerCodexButton != null)
            {
                EnsureDeveloperCodexButton();
            }

            if (devToolsEnabled || developerEventButton != null)
            {
                EnsureDeveloperEventButton();
            }

            if (testUiButton != null)
            {
                testUiButton.gameObject.SetActive(testUiEnabled);
            }

            if (developerCodexButton != null)
            {
                developerCodexButton.gameObject.SetActive(devToolsEnabled);
            }

            if (developerEventButton != null)
            {
                developerEventButton.gameObject.SetActive(devToolsEnabled);
            }

            if (!testUiEnabled)
            {
                SetTestUiVisible(false);
            }

            if (!devToolsEnabled)
            {
                developerCodex?.Hide();
                developerEventPicker?.Hide();
            }
        }

        /// <summary>
        /// <see cref="GameSettings.Changed"/> 是静态事件。<c>GameSession</c> 用 LoadScene 切场景、
        /// 暂停菜单的「重开本局」也是 LoadScene，所以旧的 HUD 会被销毁；不在这里退订的话，
        /// 新场景里再点设置项仍会回调到已销毁的实例，进而去摸已经销毁的棋子，抛出
        /// MissingReferenceException（BoardPlayerToken has been destroyed）。
        /// </summary>
        private void OnDestroy()
        {
            Time.timeScale = 1f;
            GameSettings.Changed -= OnGameSettingsChanged;
        }

        private void Update()
        {
            if (Application.isPlaying && IsHostDisconnectedVisible)
            {
                hostDisconnectedOverlay.transform.SetAsLastSibling();
                return;
            }

            if (Application.isPlaying && AvgStoryPlayer.IsAnyPlaying)
            {
                if (Input.GetKeyDown(KeyCode.Escape) &&
                    AvgStoryPlayer.ActiveInstance != null &&
                    AvgStoryPlayer.ActiveInstance.IsLogOpen)
                {
                    AvgStoryPlayer.ActiveInstance.CloseLog();
                }

                return;
            }

            if (Application.isPlaying && Input.GetKeyDown(KeyCode.Escape))
            {
                if (pauseOverlay != null &&
                    pauseOverlay.SettingsPanel != null &&
                    pauseOverlay.SettingsPanel.gameObject.activeSelf)
                {
                    if (!pauseOverlay.SettingsPanel.TryCloseSubModal())
                    {
                        pauseOverlay.SettingsPanel.Hide();
                    }
                }
                else if (developerEventPicker != null && developerEventPicker.gameObject.activeSelf)
                {
                    developerEventPicker.Hide();
                }
                else if (developerCodex != null && developerCodex.gameObject.activeSelf)
                {
                    developerCodex.Hide();
                }
                else if (dossier != null && dossier.IsOpen)
                {
                    HideDossier();
                }
                else if (cardView != null && cardView.Overlay != null && cardView.Overlay.activeSelf)
                {
                    cardView.Overlay.SetActive(false);
                }
                else if (isQuickPaused)
                {
                    ToggleQuickPause();
                }
                else if (pauseOverlay != null && pauseOverlay.IsOpen)
                {
                    if (!pauseOverlay.TryCloseSubModal())
                    {
                        TogglePause();
                    }
                }
                else if (!combatCornerActive &&
                         (victoryView == null || !victoryView.gameObject.activeSelf))
                {
                    TogglePause();
                }
            }

#if UNITY_EDITOR
            TickDebugStepKeyboardInput();
#endif

            if (Application.isPlaying)
            {
                TickDiceKeyboardShortcuts();
            }

            RefreshModalFit();
            SyncActiveModalLayering();
            SyncPrepCardAdjustmentLock();

            TickAutoQuality();

            if (forkArrowsVisible && forkArrowButtons != null)
            {
                float scale = 1f + Mathf.Sin(Time.unscaledTime * 7f) * 0.08f;
                foreach (Button button in forkArrowButtons)
                {
                    if (button != null && button.gameObject.activeSelf)
                    {
                        button.transform.localScale = Vector3.one * scale;
                    }
                }
            }

            if (encounterVisible && encounterPanel != null)
            {
                float progress = Mathf.Clamp01(
                    (Time.unscaledTime - encounterShownAt) / 0.16f);
                float scale = Mathf.Lerp(
                    0.97f,
                    1f,
                    Mathf.SmoothStep(0f, 1f, progress));
                encounterPanel.localScale = Vector3.one * scale;
            }
        }

        private void LateUpdate()
        {
            if (forkArrowLayer != null &&
                forkArrowLayer.gameObject.activeSelf &&
                activeForkChoices != null)
            {
                UpdateForkArrowPositions();
            }

            TickCombatCornerSlide();
            TickAvgHudVisibility();
            SyncPrepCardAdjustmentLock();
        }

        public bool IsCardAdjustmentLocked =>
            (cardBand != null && cardBand.IsCardAdjustmentLocked) ||
            (combatIntroOverlay != null && combatIntroOverlay.IsCardAdjustmentLocked);

        public bool IsCardBandDragging => cardBand != null && cardBand.IsAnyCardDragging;

        private void SyncPrepCardAdjustmentLock()
        {
            if (cardBand == null)
            {
                return;
            }

            bool prepLocked = combatIntroOverlay != null && combatIntroOverlay.IsCardAdjustmentLocked;
            cardBand.SetPrepAdjustmentLocked(prepLocked);
        }

        private bool IsPauseMenuOpen =>
            isQuickPaused ||
            (pauseOverlay != null &&
             (pauseOverlay.IsOpen ||
              (pauseOverlay.SettingsPanel != null &&
               pauseOverlay.SettingsPanel.gameObject.activeSelf)));

        private static bool IsTextInputFocused()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return false;
            }

            GameObject selected = eventSystem.currentSelectedGameObject;
            if (selected == null)
            {
                return false;
            }

            InputField inputField = selected.GetComponentInParent<InputField>();
            return inputField != null && inputField.isFocused;
        }

        private bool CanTriggerSpacebarRoll()
        {
            if (!Application.isPlaying || AvgStoryPlayer.IsAnyPlaying)
            {
                return false;
            }

#if UNITY_EDITOR
            if (debugStepArmed)
            {
                return false;
            }
#endif

            if (IsPauseMenuOpen ||
                combatCornerActive ||
                forkArrowsVisible ||
                HasAnyActiveModalOverlay() ||
                (modalDimOverlay != null && modalDimOverlay.activeSelf) ||
                (victoryView != null && victoryView.gameObject.activeSelf) ||
                (dossier != null && dossier.IsOpen) ||
                (cardView != null && cardView.Overlay != null && cardView.Overlay.activeSelf) ||
                (developerCodex != null && developerCodex.gameObject.activeSelf) ||
                (developerEventPicker != null && developerEventPicker.gameObject.activeSelf) ||
                IsTextInputFocused())
            {
                return false;
            }

            Button activeButton = GetActiveDiceButton();
            return activeButton != null &&
                   activeButton.interactable &&
                   activeButton.gameObject.activeInHierarchy;
        }

        private void TickDiceKeyboardShortcuts()
        {
            if (AvgStoryPlayer.IsAnyPlaying || IsTextInputFocused())
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Space) && CanTriggerSpacebarRoll())
            {
                RollDice();
            }
        }

#if UNITY_EDITOR
        internal void ArmDebugStepInput()
        {
            Button activeDiceButton = GetActiveDiceButton();
            if (!Application.isPlaying ||
                boardGameplay == null ||
                activeDiceButton == null ||
                !activeDiceButton.interactable)
            {
                return;
            }

            debugStepArmed = true;
            debugStepBuffer = string.Empty;
            if (diceResult != null)
            {
                diceResult.text = "_";
            }

            SetDiceHintText("输入1-99 回车");
            GetActiveModernDiceView()?.SetDebugInput(string.Empty, "输入1-99 回车");
        }

        private void CancelDebugStepInput()
        {
            if (!debugStepArmed)
            {
                return;
            }

            debugStepArmed = false;
            debugStepBuffer = string.Empty;
            GetActiveModernDiceView()?.CancelDebugInput();
            ResetDiceResult();

            SetDiceHintText("点击投骰");
        }

        private void SetDiceHintText(string text)
        {
            if (diceButton == null)
            {
                return;
            }

            Text hintText = diceButton.transform.Find("Hint")?.GetComponent<Text>();
            if (hintText != null)
            {
                hintText.text = text;
            }
        }

        private void TickDebugStepKeyboardInput()
        {
            if (!debugStepArmed)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape) ||
                isQuickPaused ||
                (pauseOverlay != null && pauseOverlay.IsOpen))
            {
                CancelDebugStepInput();
                return;
            }

            for (int d = 0; d <= 9; d++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d))
                {
                    if (debugStepBuffer.Length < 2)
                    {
                        debugStepBuffer += d.ToString();
                        if (diceResult != null)
                        {
                            diceResult.text = debugStepBuffer + "_";
                        }

                        GetActiveModernDiceView()?.SetDebugInput(debugStepBuffer, "输入1-99 回车");
                    }
                }
            }

            if (Input.GetKeyDown(KeyCode.Backspace) && debugStepBuffer.Length > 0)
            {
                debugStepBuffer = debugStepBuffer.Substring(0, debugStepBuffer.Length - 1);
                if (diceResult != null)
                {
                    diceResult.text = string.IsNullOrEmpty(debugStepBuffer) ? "_" : debugStepBuffer + "_";
                }

                GetActiveModernDiceView()?.SetDebugInput(debugStepBuffer, "输入1-99 回车");
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (int.TryParse(debugStepBuffer, out int steps) && steps >= 1 && steps <= 99)
                {
                    debugStepArmed = false;
                    debugStepBuffer = string.Empty;
                    SetDiceHintText("点击投骰");
                    if (boardGameplay == null)
                    {
                        boardGameplay = FindObjectOfType<BoardGameplayController>();
                    }

                    if (boardGameplay != null)
                    {
                        boardGameplay.DebugRollDice(steps);
                    }
                    else
                    {
                        GetActiveModernDiceView()?.CancelDebugInput();
                    }
                }
                else
                {
                    CancelDebugStepInput();
                }
            }
        }
#endif

        public void ToggleDrawer()
        {
            cardBand?.ToggleCollapsed();
        }

        /// <summary>测试信息默认收起，通过左侧居中的“调试”按钮切换。</summary>
        public void ToggleTestUi()
        {
            if (!GameSettings.DeveloperMode)
            {
                return;
            }

            SetTestUiVisible(!testUiVisible);
        }

        private void SetTestUiVisible(bool visible)
        {
            testUiVisible = visible;

            if (eventFeed != null)
            {
                eventFeed.ApplyBottomRightStyle();
                eventFeed.gameObject.SetActive(visible);
                if (visible)
                {
                    eventFeed.transform.SetAsLastSibling();
                }
            }

            if (fieldInfo != null)
            {
                fieldInfo.gameObject.SetActive(false);
            }
        }

        public void SetCardViewOpen(bool open)
        {
            isCardViewOpen = open;

            if (!Application.isPlaying || cardView == null)
            {
                return;
            }

            cardView.Overlay.SetActive(open);
            if (open)
            {
                RenderCards();
            }
        }

        public void RollDice()
        {
#if UNITY_EDITOR
            if (debugStepArmed)
            {
                CancelDebugStepInput();
                return;
            }
#endif
            SetCardViewOpen(false);
            if (boardGameplay != null)
            {
                boardGameplay.RollDice();
                return;
            }

            int rolled = UnityEngine.Random.Range(1, 7);
            SetDiceResult(rolled, activeDiceModifier);
        }

        public void SetDiceModifier(int modifier)
        {
            activeDiceModifier = Mathf.Max(0, modifier);
#if UNITY_EDITOR
            if (debugStepArmed)
            {
                return;
            }
#endif
            if (!hasRolledDiceResult)
            {
                if (diceResult != null)
                {
                    diceResult.text = FormatDiceDisplay("—", activeDiceModifier);
                }

                GetActiveModernDiceView()?.SetModifier(activeDiceModifier);
            }
        }

        public bool IsDiceRolling
        {
            get
            {
                IDicePanelView activeModern = GetActiveModernDiceView();
                return activeModern != null && activeModern.IsRollingAnimationActive;
            }
        }

        public void SetDiceResult(int displayValue, int appliedModifier = 0)
        {
            hasRolledDiceResult = true;
            lastDiceResultValue = displayValue;
            lastDiceAppliedModifier = Mathf.Max(0, appliedModifier);
            if (diceResult != null)
            {
                diceResult.text = FormatDiceDisplay(displayValue.ToString(), lastDiceAppliedModifier);
            }

            GetActiveModernDiceView()?.SetResult(
                displayValue,
                lastDiceAppliedModifier,
                animateRoll: true);
        }

        public void ResetDiceResult()
        {
            hasRolledDiceResult = false;
            lastDiceAppliedModifier = 0;
#if UNITY_EDITOR
            if (debugStepArmed)
            {
                return;
            }
#endif
            if (diceResult != null)
            {
                diceResult.text = FormatDiceDisplay("—", activeDiceModifier);
            }

            IDicePanelView activeModern = GetActiveModernDiceView();
            if (activeModern != null)
            {
                if (diceInteractableState)
                {
                    activeModern.ResetToReady(activeDiceModifier);
                }
                else
                {
                    activeModern.ResetToReady(activeDiceModifier);
                    activeModern.SetStandby();
                }
            }
        }

        private static string FormatDiceDisplay(string mainText, int modifier)
        {
            if (modifier <= 0)
            {
                return mainText;
            }

            return string.Concat(
                mainText,
                "<size=28><color=#0E7A4D>+",
                modifier.ToString(),
                "</color></size>");
        }

        public void SetDiceInteractable(bool interactable)
        {
            bool becameInteractable = !diceInteractableState && interactable;
            diceInteractableState = interactable;

            if (diceButton != null)
            {
                diceButton.interactable = interactable;
            }

            if (diceSchemeBView != null)
            {
                diceSchemeBView.SetInteractable(interactable);
            }

            if (becameInteractable)
            {
                ResetDiceResult();
            }
            else if (!interactable && !hasRolledDiceResult)
            {
                GetActiveModernDiceView()?.SetStandby();
            }
        }

        public void BindGameplayController(BoardGameplayController controller)
        {
            boardGameplay = controller;
            ApplyOnlinePauseButtonVisibility();
            ApplyDeveloperMode();
        }

        private void ApplyOnlinePauseButtonVisibility()
        {
            bool online = GameSession.IsOnlineMatch;
            if (globalPauseButton != null)
            {
                globalPauseButton.gameObject.SetActive(!online);
                globalPauseButton.interactable = !online;
            }

            if (tileIconToggleButton != null)
            {
                ApplyCornerButtonLayout(
                    tileIconToggleButton.GetComponent<RectTransform>(),
                    GetTileIconToggleOffsetX());
            }
        }

        public void SetMatchStatus(string status)
        {
            if (matchStatus != null)
            {
                matchStatus.text = status;
            }
        }

        /// <summary>卡槽预览用的当前玩家；棋盘层每次刷新状态时都会推进来。</summary>
        public void ShowCards(MatchPlayerState player)
        {
            cachedPlayer = player;
            RefreshCardBand(player);
            if (cardView != null && cardView.Overlay.activeSelf)
            {
                RenderCards();
            }
        }

        public void HoldTopLeftCurrencyForTear(int preSellShards)
        {
            ResolveTopLeftPlayerCard()?.BeginCurrencyHold(preSellShards);
        }

        public void ReleaseTopLeftCurrencyAfterTear()
        {
            MatchPlayerState localPlayer = boardGameplay != null ? boardGameplay.HumanPlayer : null;
            TopLeftPlayerCardView topLeft = ResolveTopLeftPlayerCard();
            if (topLeft == null)
            {
                return;
            }

            if (localPlayer != null)
            {
                topLeft.ReleaseCurrencyHoldWithPulse(localPlayer.Shards);
            }
            else
            {
                topLeft.ReleaseCurrencyHoldWithPulse();
            }
        }

        /// <summary>常驻卡槽带：没有就建，有就按当前玩家重画。</summary>
        public void RefreshCardBand(MatchPlayerState player)
        {
            if (cardBand == null)
            {
                if (boardGameplay == null || cardBandView == null)
                {
                    Debug.LogError("[BoardHUD] Card band scene view is missing.");
                    return;
                }

                cardBand = cardBandView.CreateController(boardGameplay);
                RectTransform activeDiceRect = GetActiveDiceRect();
                if (activeDiceRect != null)
                {
                    cardBand.DiceButtonTarget = activeDiceRect;
                }

                cardBand.UserScale = Mathf.Clamp(GameSettings.CardScale, 0.75f, 1.25f);
                cardBand.ApplyScreenLayout();
            }

            MatchPlayerState resolved = player ?? boardGameplay?.HumanPlayer;
            if (boardGameplay != null && resolved != null)
            {
                cardBand.SyncBoardCardEvents(boardGameplay.MatchEventHistory, resolved.Id);
            }

            cardBand.Refresh(resolved);
            if (boardGameplay != null && resolved != null)
            {
                SetDiceModifier(boardGameplay.GetActiveRollModifier(resolved));
            }
        }

        /// <summary>开局三句提示：让没看过规则书的人也知道该按什么、能拖什么。</summary>
        public void ShowOpeningHints()
        {
            if (eventFeed == null || !Application.isPlaying)
            {
                return;
            }

            Color hint = new Color(0.92f, 0.84f, 0.60f, 1f);
            eventFeed.Enqueue("掷骰子沿逆时针走廊前进；三岔口可以选择直行或逆时针拐弯", hint);
            eventFeed.Enqueue("把下排珍宝拖进右侧出售区就立刻卖出——出售没有撤销", hint);
            eventFeed.Enqueue("把牌拖进下排装配栏即完成装配，相邻加成会实时亮起", hint);
        }

        public void ToggleCardView()
        {
            if (cardView == null)
            {
                return;
            }

            bool open = !cardView.Overlay.activeSelf;
            cardView.Overlay.SetActive(open);
            if (open)
            {
                RenderCards();
            }
        }

        /// <summary>PlayCombat：直接在当前双卡槽+立绘战斗界面上按事件时间轴重播战斗，播完回调 onComplete。</summary>
        public void PlayCombat(
            CombatResolvedEvent combat,
            string leftTitle,
            string rightTitle,
            bool leftIsHuman,
            System.Action onComplete)
        {
            if (combat == null)
            {
                onComplete?.Invoke();
                return;
            }

            if (Application.isPlaying && cardBand != null)
            {
                EnsureCombatIntroOverlay();
                EnsureTopEnemyCardBand();
                EnsureCombatArenaPlayback();
                if (combatArenaPlayback != null && topEnemyCardBand != null)
                {
                    ArrangeCombatIntroLayering();
                    combatArenaPlayback.Play(
                        combat,
                        leftIsHuman,
                        cardBand,
                        topEnemyCardBand,
                        combatIntroOverlay,
                        onComplete);
                    return;
                }
            }

            if (combatPlayback == null)
            {
                Debug.LogError("[BoardHUD] Combat playback UI is not baked.");
                onComplete?.Invoke();
                return;
            }

            combatPlayback.Play(combat, leftTitle, rightTitle, leftIsHuman, onComplete);
        }

        public bool IsCombatResultVisible =>
            combatResultView != null &&
            combatResultView.Overlay != null &&
            combatResultView.Overlay.activeSelf;

        public void ShowCombatResult(string title, string subtitle, string body)
        {
            if (combatResultView == null)
            {
                return;
            }

            BoardHudOverlayFactory.ApplyCombatResultStyle(combatResultView);
            Image overlayImage = combatResultView.Overlay.GetComponent<Image>();
            if (overlayImage != null)
            {
                overlayImage.raycastTarget = false;
            }

            combatResultView.Title.text = title;
            combatResultView.Subtitle.text = subtitle;
            combatResultView.Body.text = body;
            combatResultView.Overlay.SetActive(true);
            FitModalAboveCardBand(combatResultView.Overlay);
            // 卡槽带是懒建的，创建顺序在结算面板之后，不主动提上来就会被它盖住。
            combatResultView.Overlay.transform.SetAsLastSibling();
        }

        /// <summary>
        /// 事件掷骰（当前用于空赌桌）的结构化结果弹窗；复用结算面板，但使用更大的正文区。
        /// </summary>
        public void ShowEventOutcome(string title, string subtitle, string body)
        {
            if (combatResultView == null)
            {
                return;
            }

            BoardHudOverlayFactory.ApplyCombatResultStyle(combatResultView);
            combatResultView.Panel.sizeDelta = new Vector2(640f, 380f);
            combatResultView.Title.text = title;
            combatResultView.Title.color = new Color(0.97f, 0.78f, 0.06f, 1f);
            combatResultView.Subtitle.text = subtitle;
            combatResultView.Subtitle.rectTransform.sizeDelta = new Vector2(560f, 30f);
            combatResultView.Body.text = body;
            combatResultView.Body.fontSize = 20;
            combatResultView.Body.lineSpacing = 1.25f;
            combatResultView.Body.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform bodyRect = combatResultView.Body.rectTransform;
            bodyRect.sizeDelta = new Vector2(560f, 160f);

            RectTransform closeRect = combatResultView.CloseButton != null
                ? combatResultView.CloseButton.GetComponent<RectTransform>()
                : null;
            if (closeRect != null)
            {
                closeRect.anchoredPosition = new Vector2(220f, -318f);
            }

            Image overlayImage = combatResultView.Overlay.GetComponent<Image>();
            if (overlayImage != null)
            {
                overlayImage.raycastTarget = true;
            }

            combatResultView.Overlay.SetActive(true);
            FitModalAboveCardBand(combatResultView.Overlay);
            combatResultView.Overlay.transform.SetAsLastSibling();
        }

        public void HideCombatResult()
        {
            if (combatResultView != null)
            {
                Image overlayImage = combatResultView.Overlay.GetComponent<Image>();
                if (overlayImage != null)
                {
                    overlayImage.raycastTarget = false;
                }

                combatResultView.Overlay.SetActive(false);
            }

            RefreshModalLayering();
        }

        public void SetCombatResultTint(Color color)
        {
            if (combatResultView != null && combatResultView.Title != null)
            {
                combatResultView.Title.color = color;
            }
        }

        private void RenderCards()
        {
            if (cardView == null || cardView.Content == null)
            {
                return;
            }

            Transform content = cardView.Content;
            for (int index = content.childCount - 1; index >= 0; index--)
            {
                Transform child = content.GetChild(index);
                if (cardView.Empty != null &&
                    child == cardView.Empty.transform)
                {
                    continue;
                }

                Destroy(child.gameObject);
            }

            if (cachedPlayer == null)
            {
                cardView.Empty.gameObject.SetActive(true);
                cardView.Title.text = "卡槽";
                FitCardContent(0f);
                return;
            }

            cardView.Empty.gameObject.SetActive(false);

            int battleCapacity = cachedPlayer.Level <= 5
                ? LoadoutRules.GetBattleCapacity(cachedPlayer.Level)
                : 10;
            List<CardInstance> battle = cachedPlayer.BattleCards.ToList();
            HashSet<int> equipped = new HashSet<int>(
                battle.Select(card => card.Uid));
            List<CardInstance> bag = cachedPlayer.OwnedCards
                .Where(card => !equipped.Contains(card.Uid))
                .ToList();

            cardView.Title.text = string.Concat(
                "卡槽 · 玩家 ",
                (cachedPlayer.Id + 1).ToString(),
                " · Lv.",
                cachedPlayer.Level.ToString());

            Font font = HudFont ?? BoardHudOverlayFactory.CreateFont();
            const float width = 780f;
            float top = 0f;

            int ownedTotalValue = cachedPlayer.OwnedTotalCardValue();
            top = AddCardSection(
                content,
                font,
                width,
                top,
                string.Concat(
                    "装配栏 ",
                    cachedPlayer.BattleCardWidth.ToString(),
                    "/",
                    battleCapacity.ToString(),
                    "c"),
                battle,
                "装配栏是空的。",
                ownedTotalValue);

            top = AddCardSection(
                content,
                font,
                width,
                top,
                string.Concat(
                    "预备栏 ",
                    cachedPlayer.BagCardWidth.ToString(),
                    "/",
                    LoadoutRules.BagCapacity.ToString(),
                    "c"),
                bag,
                "预备栏是空的。",
                ownedTotalValue);

            FitCardContent(top);
        }

        private void FitCardContent(float contentHeight)
        {
            if (cardView == null)
            {
                return;
            }

            cardView.Content.sizeDelta = new Vector2(
                0f,
                Mathf.Max(470f, contentHeight + 8f));

            if (cardView.Scroll != null)
            {
                cardView.Scroll.verticalNormalizedPosition = 1f;
            }
        }

        private static float AddCardSection(
            Transform content,
            Font font,
            float width,
            float top,
            string label,
            IReadOnlyList<CardInstance> cards,
            string emptyLabel,
            int? ownedTotalValue = null)
        {
            BoardHudOverlayFactory.CreateCardSectionHeader(
                content,
                font,
                top,
                width,
                label);
            top += 32f;

            if (cards.Count == 0)
            {
                BoardHudOverlayFactory.CreateCardSectionHeader(
                    content,
                    font,
                    top,
                    width,
                    emptyLabel);
                return top + 34f;
            }

            foreach (CardInstance card in cards)
            {
                BoardHudOverlayFactory.CreateCardRow(
                    content,
                    font,
                    top,
                    width,
                    68f,
                    out Text name,
                    out Text meta,
                    out Text detail);
                name.text = card.Definition.DisplayName;
                meta.text = CardText.Meta(card.Definition);
                detail.text = CardText.DescriptionWithActivation(
                    card.Definition,
                    ownedTotalValue: ownedTotalValue,
                    modifiers: CardText.CardModifierContext.FromInstance(card));
                top += 74f;
            }

            return top + 6f;
        }

        public void ShowForkChoices(
            IReadOnlyList<BoardForkChoice> choices,
            Action<int> onSelected)
        {
            EnsureForkArrowReferences();
            bool arrowsReady =
                forkArrowLayer != null &&
                forkArrowButtons != null &&
                forkArrowLabels != null &&
                forkArrowButtons.Length > 0 &&
                forkArrowLabels.Length >= forkArrowButtons.Length;
            if (!arrowsReady)
            {
                Debug.LogWarning("[BoardHUD] Fork arrows are unavailable.");
                return;
            }

            if (forkFadeCoroutine != null)
            {
                StopCoroutine(forkFadeCoroutine);
                forkFadeCoroutine = null;
            }

            forkArrowsVisible = true;
            activeForkChoices = choices;
            hasForkCameraSnapshot = false;
            forkSelectionHandler = onSelected;

            forkArrowLayer.gameObject.SetActive(true);
            // 方向箭头是玩家正在做的操作：压过卡槽带等常驻面板（UI-2.5.4 的卡槽带永远在，
            // 但可点的箭头必须浮在它上面，否则被抽屉盖住就选不了方向）。
            forkArrowLayer.SetAsLastSibling();
            EnsureForkArrowCanvasGroup(forkArrowLayer.gameObject);

            for (int index = 0; index < forkArrowButtons.Length; index++)
            {
                Button button = forkArrowButtons[index];
                if (button == null)
                {
                    continue;
                }

                bool visible =
                    choices != null &&
                    index < choices.Count;
                button.gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                ApplyForkArrowButtonStyle(button, index, choices[index]);
                BindForkButton(button, index);
            }

            UpdateForkArrowPositions();

            if (Application.isPlaying)
            {
                SetForkGroupsInteractable(true);
                SetForkGroupsAlpha(0f);
                forkFadeCoroutine = StartCoroutine(
                    FadeForkUi(0f, 1f, ForkFadeInSeconds, deactivateOnComplete: false));
            }
            else
            {
                SetForkGroupsInteractable(true);
                SetForkGroupsAlpha(1f);
            }
        }

        private void BindForkButton(Button button, int index)
        {
            button.onClick.RemoveAllListeners();
            int capturedIndex = index;
            button.onClick.AddListener(
                () => forkSelectionHandler?.Invoke(capturedIndex));
        }

        private void ApplyForkArrowButtonStyle(
            Button button,
            int index,
            BoardForkChoice choice)
        {
            if (button == null)
            {
                return;
            }

            RectTransform rect = button.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.sizeDelta = new Vector2(ForkArrowButtonSize, ForkArrowButtonSize);
                rect.localScale = Vector3.one;
            }

            Image bg = button.targetGraphic as Image ?? button.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = Color.white;
                bg.raycastTarget = true;
            }

            ApplyArknightsBoxChrome(button.gameObject, new Vector2(4f, -5f));

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = ForkHoverYellow;
            colors.pressedColor = new Color(0.84f, 0.66f, 0.05f, 1f);
            colors.selectedColor = Color.white;
            button.colors = colors;

            Sprite arrowSprite = LoadDirectionArrowSprite();
            if (forkArrowDirectionIcons == null ||
                forkArrowDirectionIcons.Length != forkArrowButtons.Length)
            {
                forkArrowDirectionIcons = new Image[forkArrowButtons.Length];
            }

            Image dirIcon = forkArrowDirectionIcons[index];
            if (dirIcon == null)
            {
                Transform existingIcon = button.transform.Find("DirectionIcon");
                if (existingIcon == null)
                {
                    GameObject iconObj = new GameObject(
                        "DirectionIcon",
                        typeof(RectTransform),
                        typeof(Image));
                    iconObj.transform.SetParent(button.transform, false);
                    existingIcon = iconObj.transform;
                }

                RectTransform iconRect = existingIcon as RectTransform;
                if (iconRect != null)
                {
                    iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                    iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                    iconRect.pivot = new Vector2(0.5f, 0.5f);
                    iconRect.anchoredPosition = Vector2.zero;
                    iconRect.sizeDelta = new Vector2(ForkArrowIconSize, ForkArrowIconSize);
                }

                dirIcon = existingIcon.GetComponent<Image>();
                forkArrowDirectionIcons[index] = dirIcon;
            }

            if (arrowSprite != null && dirIcon != null)
            {
                dirIcon.gameObject.SetActive(true);
                dirIcon.sprite = arrowSprite;
                dirIcon.preserveAspect = true;
                dirIcon.color = ForkArrowInkColor;
                dirIcon.raycastTarget = false;
                dirIcon.rectTransform.localRotation =
                    Quaternion.Euler(0f, 0f, choice.ScreenAngleDegrees);

                if (forkArrowLabels != null &&
                    index < forkArrowLabels.Length &&
                    forkArrowLabels[index] != null)
                {
                    forkArrowLabels[index].gameObject.SetActive(false);
                }
            }
            else
            {
                if (dirIcon != null)
                {
                    dirIcon.gameObject.SetActive(false);
                }

                if (forkArrowLabels != null &&
                    index < forkArrowLabels.Length &&
                    forkArrowLabels[index] != null)
                {
                    forkArrowLabels[index].gameObject.SetActive(true);
                    forkArrowLabels[index].text = choice.Arrow;
                    forkArrowLabels[index].color = ForkArrowInkColor;
                }
            }
        }

        private Canvas cachedForkArrowCanvas;
        private RectTransform[] cachedForkArrowRects;
        private Camera cachedMainCamera;
        private Matrix4x4 lastForkCameraVp;
        private int lastForkChoicesVersion;
        private bool hasForkCameraSnapshot;
        private RectTransform cachedTooltipCanvasRect;

        private void UpdateForkArrowPositions()
        {
            if (forkArrowLayer == null ||
                forkArrowButtons == null ||
                activeForkChoices == null)
            {
                hasForkCameraSnapshot = false;
                return;
            }

            if (cachedForkArrowCanvas == null)
            {
                cachedForkArrowCanvas = forkArrowLayer.GetComponentInParent<Canvas>();
            }

            Camera uiCamera = cachedForkArrowCanvas != null &&
                cachedForkArrowCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? cachedForkArrowCanvas.worldCamera
                    : null;

            if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
            {
                cachedMainCamera = Camera.main;
            }

            Camera worldCamera = cachedMainCamera;
            if (worldCamera != null)
            {
                Matrix4x4 vp = worldCamera.projectionMatrix * worldCamera.worldToCameraMatrix;
                if (hasForkCameraSnapshot &&
                    lastForkChoicesVersion == activeForkChoices.Count &&
                    vp == lastForkCameraVp)
                {
                    return;
                }

                lastForkCameraVp = vp;
                lastForkChoicesVersion = activeForkChoices.Count;
                hasForkCameraSnapshot = true;
            }

            if (cachedForkArrowRects == null || cachedForkArrowRects.Length != forkArrowButtons.Length)
            {
                cachedForkArrowRects = new RectTransform[forkArrowButtons.Length];
            }

            for (int index = 0; index < forkArrowButtons.Length; index++)
            {
                Button button = forkArrowButtons[index];
                if (button == null || index >= activeForkChoices.Count)
                {
                    continue;
                }

                BoardForkChoice choice = activeForkChoices[index];
                Vector3 screenPos = choice.ScreenPosition;
                float angleDeg = choice.ScreenAngleDegrees;
                if (choice.HasWorldAnchor && worldCamera != null)
                {
                    screenPos = worldCamera.WorldToScreenPoint(choice.WorldAnchor);
                    if (choice.HasOriginAnchor)
                    {
                        Vector3 originScreen =
                            worldCamera.WorldToScreenPoint(choice.OriginAnchor);
                        Vector2 dir2D = new Vector2(
                            screenPos.x - originScreen.x,
                            screenPos.y - originScreen.y);
                        if (dir2D.sqrMagnitude > 0.001f)
                        {
                            angleDeg = Mathf.Atan2(dir2D.y, dir2D.x) * Mathf.Rad2Deg;
                        }
                    }
                }

                if (screenPos.z <= 0f ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        forkArrowLayer,
                        screenPos,
                        uiCamera,
                        out Vector2 localPoint))
                {
                    continue;
                }

                RectTransform rect = cachedForkArrowRects[index];
                if (rect == null)
                {
                    rect = button.GetComponent<RectTransform>();
                    cachedForkArrowRects[index] = rect;
                }

                if (rect != null)
                {
                    rect.localPosition = new Vector3(localPoint.x, localPoint.y, 0f);
                }

                if (forkArrowDirectionIcons != null &&
                    index < forkArrowDirectionIcons.Length &&
                    forkArrowDirectionIcons[index] != null)
                {
                    forkArrowDirectionIcons[index].rectTransform.localRotation =
                        Quaternion.Euler(0f, 0f, angleDeg);
                }
            }
        }

        private void EnsureForkArrowCanvasGroup(GameObject target)
        {
            if (target == null)
            {
                return;
            }

            forkArrowCanvasGroup = target.GetComponent<CanvasGroup>();
            if (forkArrowCanvasGroup == null)
            {
                forkArrowCanvasGroup = target.AddComponent<CanvasGroup>();
            }
        }

        private void SetForkGroupsAlpha(float alpha)
        {
            if (forkArrowCanvasGroup != null)
            {
                forkArrowCanvasGroup.alpha = alpha;
            }
        }

        private void SetForkGroupsInteractable(bool interactable)
        {
            if (forkArrowCanvasGroup != null)
            {
                forkArrowCanvasGroup.interactable = interactable;
                forkArrowCanvasGroup.blocksRaycasts = interactable;
            }
        }

        private System.Collections.IEnumerator FadeForkUi(
            float fromAlpha,
            float toAlpha,
            float duration,
            bool deactivateOnComplete)
        {
            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.01f, duration);
            while (elapsed < safeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / safeDuration);
                SetForkGroupsAlpha(Mathf.Lerp(fromAlpha, toAlpha, t));
                yield return null;
            }

            SetForkGroupsAlpha(toAlpha);
            forkFadeCoroutine = null;
            if (deactivateOnComplete)
            {
                DeactivateForkUiImmediate();
            }
        }

        private void DeactivateForkUiImmediate()
        {
            activeForkChoices = null;
            hasForkCameraSnapshot = false;
            if (forkArrowButtons != null)
            {
                foreach (Button button in forkArrowButtons)
                {
                    if (button != null)
                    {
                        button.gameObject.SetActive(false);
                    }
                }
            }

            if (forkArrowLayer != null)
            {
                forkArrowLayer.gameObject.SetActive(false);
            }
        }

        private static void ApplyArknightsBoxChrome(
            GameObject target,
            Vector2 shadowDistance)
        {
            if (target == null)
            {
                return;
            }

            Outline border = target.GetComponent<Outline>();
            if (border == null)
            {
                border = target.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }

            border.effectColor = ForkArrowInkColor;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = target.GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = target.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }

            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = shadowDistance;
        }

        private static Sprite LoadDirectionArrowSprite()
        {
            if (cachedDirectionArrowSprite != null)
            {
                return cachedDirectionArrowSprite;
            }

            cachedDirectionArrowSprite =
                Resources.Load<Sprite>(DirectionArrowResourcePath);
            if (cachedDirectionArrowSprite != null)
            {
                return cachedDirectionArrowSprite;
            }

            Texture2D texture =
                Resources.Load<Texture2D>(DirectionArrowResourcePath);
            if (texture != null)
            {
                cachedDirectionArrowSprite = Sprite.Create(
                    texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
            }

            return cachedDirectionArrowSprite;
        }

        private void EnsureForkArrowReferences()
        {
            if (forkArrowLayer == null)
            {
                forkArrowLayer = GetComponentsInChildren<RectTransform>(true)
                    .FirstOrDefault(rect => rect.name == "ForkArrowLayer");
            }

            if (forkArrowLayer == null)
            {
                return;
            }

            if (forkArrowButtons == null ||
                forkArrowButtons.Length == 0 ||
                forkArrowButtons.Any(button => button == null))
            {
                forkArrowButtons = forkArrowLayer
                    .GetComponentsInChildren<Button>(true)
                    .OrderBy(button => button.name, StringComparer.Ordinal)
                    .Take(4)
                    .ToArray();
            }

            if (forkArrowLabels == null ||
                forkArrowLabels.Length < forkArrowButtons.Length ||
                forkArrowLabels.Any(label => label == null))
            {
                forkArrowLabels = forkArrowButtons
                    .Select(button => button.GetComponentInChildren<Text>(true))
                    .ToArray();
            }
        }

        /// <summary>
        /// 经过或停在 Home 格时弹出升级询问浮层（支持按碎片或胜场达标任选其一升级）。
        /// 返回 false 表示浮层不可用。
        /// </summary>
        public bool ShowHomeStopPrompt(
            Action<HomeUpgradeChoice> onChosen,
            string title,
            string body,
            string shardsLabel,
            bool allowShardsUpgrade,
            string winsLabel,
            bool allowWinsUpgrade,
            string continueLabel)
        {
            BindOverlayViews();
            if (homeStopView == null ||
                homeStopView.Overlay == null ||
                homeStopView.StopButton == null ||
                homeStopView.ContinueButton == null)
            {
                return false;
            }

            EnsureHomeUpgradeWinsButton();
            homeStopHandler = onChosen;

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color softGray = new Color(0.945f, 0.955f, 0.97f, 1f);
            ApplyMap2UpgradeModalChrome(
                homeStopView.Overlay,
                homeStopView.Panel,
                homeStopView.Title,
                homeStopView.Body,
                "HOME // UPGRADE",
                "LV UP",
                660f,
                326f,
                224f);

            if (homeStopView.Title != null)
            {
                homeStopView.Title.text = string.IsNullOrEmpty(title)
                    ? "经过自己的家"
                    : title;
            }

            if (homeStopView.Body != null)
            {
                homeStopView.Body.text = string.IsNullOrEmpty(body)
                    ? "达到当前指定路线目标即可升级。"
                    : body;
            }

            bool showShardsButton = !string.IsNullOrEmpty(shardsLabel);
            bool showWinsButton = !string.IsNullOrEmpty(winsLabel);
            if (!showShardsButton && !showWinsButton)
            {
                showShardsButton = true;
            }

            bool twoUpgradeButtons = showShardsButton && showWinsButton;
            float btnW = twoUpgradeButtons ? 186f : 282f;
            float shardsX = 36f;
            float winsX = twoUpgradeButtons ? 237f : 36f;
            float continueX = twoUpgradeButtons ? 438f : 342f;

            if (homeStopView.StopButton != null)
            {
                homeStopView.StopButton.gameObject.SetActive(showShardsButton);
                if (showShardsButton)
                {
                    StyleHomeUpgradeButton(
                        homeStopView.StopButton,
                        homeStopView.StopLabel,
                        shardsLabel,
                        allowShardsUpgrade,
                        tacticalYellow,
                        inkBlack,
                        inkBlack,
                        new Vector2(shardsX, -242f),
                        btnW);
                }
            }

            if (homeUpgradeWinsButton != null)
            {
                homeUpgradeWinsButton.gameObject.SetActive(showWinsButton);
                if (showWinsButton)
                {
                    StyleHomeUpgradeButton(
                        homeUpgradeWinsButton,
                        homeUpgradeWinsLabel,
                        winsLabel,
                        allowWinsUpgrade,
                        twoUpgradeButtons ? inkBlack : tacticalYellow,
                        inkBlack,
                        twoUpgradeButtons ? tacticalYellow : inkBlack,
                        new Vector2(winsX, -242f),
                        btnW);
                }
            }

            if (homeStopView.ContinueButton != null)
            {
                homeStopView.ContinueButton.gameObject.SetActive(true);
                StyleHomeUpgradeButton(
                    homeStopView.ContinueButton,
                    homeStopView.ContinueLabel,
                    string.IsNullOrEmpty(continueLabel) ? "继续前进" : continueLabel,
                    true,
                    softGray,
                    inkBlack,
                    inkBlack,
                    new Vector2(continueX, -242f),
                    btnW);
            }

            homeStopView.Overlay.SetActive(true);
            FitModalAboveCardBand(homeStopView.Overlay);
            homeStopView.Overlay.transform.SetAsLastSibling();

            homeStopView.StopButton.onClick.RemoveAllListeners();
            homeStopView.StopButton.onClick.AddListener(
                () => ResolveHomeStop(HomeUpgradeChoice.SpendShards));

            if (homeUpgradeWinsButton != null)
            {
                homeUpgradeWinsButton.onClick.RemoveAllListeners();
                homeUpgradeWinsButton.onClick.AddListener(
                    () => ResolveHomeStop(HomeUpgradeChoice.SpendWins));
            }

            homeStopView.ContinueButton.onClick.RemoveAllListeners();
            homeStopView.ContinueButton.onClick.AddListener(
                () => ResolveHomeStop(HomeUpgradeChoice.Decline));
            return true;
        }

        /// <summary>
        /// 藏品触发的自选停靠浮层（占位符A1 经过事件地块 / 占位符A3 大于 3/2 经过任意地块）。
        /// 复用 homeStopView 面板，提供「停在这里」与「继续前进」两个选项。
        /// </summary>
        public bool ShowTileStopPrompt(
            Action<bool> onChosen,
            string title,
            string body,
            string stopLabel = "停在这里",
            string continueLabel = "继续前进")
        {
            BindOverlayViews();
            if (homeStopView == null ||
                homeStopView.Overlay == null ||
                homeStopView.StopButton == null ||
                homeStopView.ContinueButton == null)
            {
                return false;
            }

            homeStopHandler = choice => onChosen?.Invoke(choice != HomeUpgradeChoice.Decline);

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color softGray = new Color(0.945f, 0.955f, 0.97f, 1f);
            ApplyMap2UpgradeModalChrome(
                homeStopView.Overlay,
                homeStopView.Panel,
                homeStopView.Title,
                homeStopView.Body,
                "MOVE // VOLUNTARY STOP",
                "STOP",
                620f,
                312f,
                210f);

            if (homeStopView.Title != null)
            {
                homeStopView.Title.text = string.IsNullOrEmpty(title) ? "是否在此停下？" : title;
            }

            if (homeStopView.Body != null)
            {
                homeStopView.Body.text = string.IsNullOrEmpty(body) ? "你可以选择停在这个地块。" : body;
            }

            if (homeUpgradeWinsButton != null)
            {
                homeUpgradeWinsButton.gameObject.SetActive(false);
            }

            const float btnW = 262f;
            if (homeStopView.StopButton != null)
            {
                homeStopView.StopButton.gameObject.SetActive(true);
                StyleHomeUpgradeButton(
                    homeStopView.StopButton,
                    homeStopView.StopLabel,
                    string.IsNullOrEmpty(stopLabel) ? "停在这里" : stopLabel,
                    true,
                    tacticalYellow,
                    inkBlack,
                    inkBlack,
                    new Vector2(36f, -228f),
                    btnW);
            }

            if (homeStopView.ContinueButton != null)
            {
                homeStopView.ContinueButton.gameObject.SetActive(true);
                StyleHomeUpgradeButton(
                    homeStopView.ContinueButton,
                    homeStopView.ContinueLabel,
                    string.IsNullOrEmpty(continueLabel) ? "继续前进" : continueLabel,
                    true,
                    softGray,
                    inkBlack,
                    inkBlack,
                    new Vector2(322f, -228f),
                    btnW);
            }

            homeStopView.Overlay.SetActive(true);
            FitModalAboveCardBand(homeStopView.Overlay);
            homeStopView.Overlay.transform.SetAsLastSibling();

            homeStopView.StopButton.onClick.RemoveAllListeners();
            homeStopView.StopButton.onClick.AddListener(
                () => ResolveHomeStop(HomeUpgradeChoice.SpendShards));

            homeStopView.ContinueButton.onClick.RemoveAllListeners();
            homeStopView.ContinueButton.onClick.AddListener(
                () => ResolveHomeStop(HomeUpgradeChoice.Decline));
            return true;
        }

        /// <summary>
        /// 路障拦截等单按钮确认浮层（复用 homeStopView 面板，仅保留居中的「确定」按钮）。
        /// </summary>
        public bool ShowRoadblockPrompt(
            Action onConfirmed,
            string title = "被拦住去路",
            string body = "前方路障阻挡了去路，只能停在此处。",
            string confirmLabel = "确定")
        {
            BindOverlayViews();
            if (homeStopView == null ||
                homeStopView.Overlay == null ||
                homeStopView.StopButton == null)
            {
                return false;
            }

            homeStopHandler = _ => onConfirmed?.Invoke();

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            ApplyMap2UpgradeModalChrome(
                homeStopView.Overlay,
                homeStopView.Panel,
                homeStopView.Title,
                homeStopView.Body,
                "TRAP // ROADBLOCK",
                "BLOCKED",
                620f,
                312f,
                210f);

            if (homeStopView.Title != null)
            {
                homeStopView.Title.text = string.IsNullOrEmpty(title) ? "被拦住去路" : title;
            }

            if (homeStopView.Body != null)
            {
                homeStopView.Body.text = string.IsNullOrEmpty(body) ? "前方路障阻挡了去路，只能停在此处。" : body;
            }

            if (homeUpgradeWinsButton != null)
            {
                homeUpgradeWinsButton.gameObject.SetActive(false);
            }

            if (homeStopView.ContinueButton != null)
            {
                homeStopView.ContinueButton.gameObject.SetActive(false);
            }

            const float btnW = 262f;
            homeStopView.StopButton.gameObject.SetActive(true);
            StyleHomeUpgradeButton(
                homeStopView.StopButton,
                homeStopView.StopLabel,
                string.IsNullOrEmpty(confirmLabel) ? "确定" : confirmLabel,
                true,
                tacticalYellow,
                inkBlack,
                inkBlack,
                new Vector2((620f - btnW) * 0.5f, -228f),
                btnW);

            homeStopView.Overlay.SetActive(true);
            FitModalAboveCardBand(homeStopView.Overlay);
            homeStopView.Overlay.transform.SetAsLastSibling();

            homeStopView.StopButton.onClick.RemoveAllListeners();
            homeStopView.StopButton.onClick.AddListener(
                () => ResolveHomeStop(HomeUpgradeChoice.SpendShards));
            return true;
        }

        private void ApplyMap2UpgradeModalChrome(
            GameObject overlay,
            RectTransform panel,
            Text title,
            Text body,
            string headerTagText,
            string headerBadgeText,
            float panelWidth,
            float panelHeight,
            float dividerTop)
        {
            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color bodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color dividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
            const float headerH = 40f;

            if (overlay != null)
            {
                Image scrim = overlay.GetComponent<Image>();
                if (scrim != null)
                {
                    scrim.color = new Color(0.03f, 0.04f, 0.06f, 0.72f);
                }
            }

            if (panel == null)
            {
                return;
            }

            panel.sizeDelta = new Vector2(panelWidth, panelHeight);
            Image panelImg = panel.GetComponent<Image>();
            if (panelImg != null)
            {
                panelImg.color = Color.white;
            }

            Outline panelOutline = panel.GetComponent<Outline>() ?? panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            panelOutline.effectColor = inkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panel.GetComponent<Shadow>() ?? panel.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.36f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            Transform legacyRule = panel.Find("BrassRule");
            if (legacyRule != null)
            {
                legacyRule.gameObject.SetActive(false);
            }

            Font useFont = HudFont ?? BoardHudOverlayFactory.CreateFont();
            Font timesFont = DynamicFontGuard.GetSerifFont() ?? useFont;

            Transform headerTf = panel.Find("Map2HeaderBar");
            if (headerTf == null)
            {
                GameObject headerObj = BoardHudOverlayFactory.CreateBar(
                    panel,
                    "Map2HeaderBar",
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, -headerH),
                    Vector2.zero,
                    inkBlack);
                Text tag = BoardHudOverlayFactory.CreateText(
                    headerObj.transform,
                    "HeaderTag",
                    headerTagText,
                    timesFont,
                    14,
                    FontStyle.Bold,
                    new Vector2(20f, 0f),
                    new Vector2(360f, headerH),
                    TextAnchor.MiddleLeft);
                tag.color = Color.white;

                Text badge = BoardHudOverlayFactory.CreateText(
                    headerObj.transform,
                    "HeaderBadge",
                    headerBadgeText,
                    timesFont,
                    12,
                    FontStyle.Bold,
                    new Vector2(panelWidth - 156f, 0f),
                    new Vector2(136f, headerH),
                    TextAnchor.MiddleRight);
                badge.color = tacticalYellow;
            }
            else
            {
                Text tag = headerTf.Find("HeaderTag")?.GetComponent<Text>();
                if (tag != null) tag.text = headerTagText;
                Text badge = headerTf.Find("HeaderBadge")?.GetComponent<Text>();
                if (badge != null) badge.text = headerBadgeText;
            }

            if (panel.Find("Map2LeftStrip") == null)
            {
                BoardHudOverlayFactory.CreateBar(
                    panel,
                    "Map2LeftStrip",
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    Vector2.zero,
                    new Vector2(6f, -headerH),
                    tacticalYellow);
            }

            if (panel.Find("Map2TitleSwatch") == null)
            {
                BoardHudOverlayFactory.CreateBar(
                    panel,
                    "Map2TitleSwatch",
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(28f, -88f),
                    new Vector2(34f, -60f),
                    tacticalYellow);
            }

            Transform dividerTf = panel.Find("Map2FooterDivider");
            if (dividerTf == null)
            {
                GameObject divObj = BoardHudOverlayFactory.CreateBar(
                    panel,
                    "Map2FooterDivider",
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(28f, -(dividerTop + 1f)),
                    new Vector2(-28f, -dividerTop),
                    dividerGray);
                dividerTf = divObj.transform;
            }
            else if (dividerTf is RectTransform divRect)
            {
                divRect.offsetMin = new Vector2(28f, -(dividerTop + 1f));
                divRect.offsetMax = new Vector2(-28f, -dividerTop);
            }
            dividerTf.SetAsFirstSibling();

            if (title != null)
            {
                title.fontSize = 28;
                title.fontStyle = FontStyle.Bold;
                title.color = inkBlack;
                title.rectTransform.anchoredPosition = new Vector2(44f, -56f);
                title.rectTransform.sizeDelta = new Vector2(panelWidth - 80f, 38f);
            }

            if (body != null)
            {
                body.fontSize = 17;
                body.color = bodyInk;
                body.lineSpacing = 1.28f;
                body.rectTransform.anchoredPosition = new Vector2(36f, -106f);
                body.rectTransform.sizeDelta = new Vector2(panelWidth - 72f, Mathf.Max(60f, dividerTop - 118f));
            }
        }

        private void EnsureHomeUpgradeWinsButton()
        {
            if (homeUpgradeWinsButton != null ||
                homeStopView == null ||
                homeStopView.Panel == null ||
                homeStopView.StopButton == null)
            {
                return;
            }

            Transform existing = homeStopView.Panel.Find("SecondaryUpgradeButton");
            GameObject buttonObj;
            if (existing != null)
            {
                buttonObj = existing.gameObject;
            }
            else
            {
                buttonObj = Instantiate(homeStopView.StopButton.gameObject, homeStopView.Panel, false);
                buttonObj.name = "SecondaryUpgradeButton";
            }

            homeUpgradeWinsButton = buttonObj.GetComponent<Button>();
            homeUpgradeWinsLabel = buttonObj.GetComponentInChildren<Text>(true);
        }

        private static void StyleHomeUpgradeButton(
            Button button,
            Text label,
            string text,
            bool enabled,
            Color activeBg,
            Color activeOutline,
            Color activeText,
            Vector2 position,
            float width = 194f,
            float height = 56f)
        {
            if (button == null)
            {
                return;
            }

            RectTransform rect = button.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = position;
                rect.sizeDelta = new Vector2(width, height);
            }

            Color disabledBg = new Color(0.90f, 0.91f, 0.93f, 1f);
            Color disabledOutline = new Color(0.70f, 0.72f, 0.76f, 1f);
            Color disabledText = new Color(0.55f, 0.58f, 0.62f, 1f);

            Image bg = button.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = enabled ? activeBg : disabledBg;
            }

            Outline outline = button.GetComponent<Outline>() ?? button.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = enabled ? activeOutline : disabledOutline;
            outline.effectDistance = new Vector2(2f, -2f);

            button.interactable = enabled;
            if (label != null)
            {
                label.text = text;
                label.fontSize = 18;
                label.fontStyle = FontStyle.Bold;
                label.lineSpacing = 1.15f;
                label.color = enabled ? activeText : disabledText;
            }
        }

        public void HideHomeStopPrompt()
        {
            homeStopHandler = null;
            if (homeStopView != null && homeStopView.Overlay != null)
            {
                homeStopView.Overlay.SetActive(false);
            }

            RefreshModalLayering();
        }

        private void ResolveHomeStop(HomeUpgradeChoice choice)
        {
            Action<HomeUpgradeChoice> handler = homeStopHandler;
            HideHomeStopPrompt();
            handler?.Invoke(choice);
        }

        /// <summary>
        /// R-HOME-003 / R-NORMA-003：升级完成后先选下一级 Norma，选定前不能推进回合。
        /// 返回 false 时调用方退回内核默认路线，避免 HUD 缺件导致对局卡死。
        /// </summary>
        public bool ShowNormaChoice(
            MatchPlayerState player,
            Action<NormaType> onChosen)
        {
            if (player == null || player.Level >= 6)
            {
                return false;
            }

            EnsureNormaChoiceView();
            BindOverlayViews();
            if (normaChoiceView == null ||
                normaChoiceView.Overlay == null ||
                normaChoiceView.ShardButton == null ||
                normaChoiceView.WinsButton == null)
            {
                return false;
            }

            int shardTarget = NormaRules.GetThreshold(player.Level, NormaType.Shard);
            int winsTarget = NormaRules.GetThreshold(player.Level, NormaType.Wins);

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            ApplyMap2UpgradeModalChrome(
                normaChoiceView.Overlay,
                normaChoiceView.Panel,
                normaChoiceView.Title,
                normaChoiceView.Body,
                "NORMA // ROUTE SELECT",
                "NEXT GOAL",
                740f,
                386f,
                256f);

            normaChoiceHandler = onChosen;
            normaChoiceView.Title.text = string.Concat(
                "升级成功 · P",
                (player.Id + 1).ToString(),
                " 升到 Lv.",
                player.Level.ToString());
            normaChoiceView.Body.text = string.Concat(
                "请指定 Lv.",
                player.Level.ToString(),
                " → Lv.",
                (player.Level + 1).ToString(),
                " 的升级路线（选定后到下次升级前不可更改，达标后在 Home 直接升级且不消耗碎片/胜场）：\n",
                "• 碎片路线 (G)：持有 ",
                shardTarget.ToString(),
                " 碎片（当前 ",
                player.Shards.ToString(),
                "）\n• 胜场路线 (P)：累计 ",
                winsTarget.ToString(),
                " 胜场（当前 ",
                player.Wins.ToString(),
                "）");

            StyleHomeUpgradeButton(
                normaChoiceView.ShardButton,
                normaChoiceView.ShardLabel,
                string.Concat("碎片路线 (G)\n目标：持有 ", shardTarget.ToString(), " 碎片"),
                true,
                tacticalYellow,
                inkBlack,
                inkBlack,
                new Vector2(36f, -274f),
                322f,
                78f);

            StyleHomeUpgradeButton(
                normaChoiceView.WinsButton,
                normaChoiceView.WinsLabel,
                string.Concat("胜场路线 (P)\n目标：累计 ", winsTarget.ToString(), " 胜场"),
                true,
                inkBlack,
                inkBlack,
                tacticalYellow,
                new Vector2(382f, -274f),
                322f,
                78f);

            normaChoiceView.ShardButton.onClick.RemoveAllListeners();
            normaChoiceView.ShardButton.onClick.AddListener(
                () => ResolveNormaChoice(NormaType.Shard));
            normaChoiceView.WinsButton.onClick.RemoveAllListeners();
            normaChoiceView.WinsButton.onClick.AddListener(
                () => ResolveNormaChoice(NormaType.Wins));

            normaChoiceView.Overlay.SetActive(true);
            FitModalAboveCardBand(normaChoiceView.Overlay);
            normaChoiceView.Overlay.transform.SetAsLastSibling();
            return true;
        }

        public void HideNormaChoice()
        {
            normaChoiceHandler = null;
            if (normaChoiceView != null && normaChoiceView.Overlay != null)
            {
                normaChoiceView.Overlay.SetActive(false);
            }

            RefreshModalLayering();
        }

        private void ResolveNormaChoice(NormaType norma)
        {
            Action<NormaType> handler = normaChoiceHandler;
            HideNormaChoice();
            handler?.Invoke(norma);
        }

        public void HideForkChoices()
        {
            forkArrowsVisible = false;
            forkSelectionHandler = null;

            if (forkFadeCoroutine != null)
            {
                StopCoroutine(forkFadeCoroutine);
                forkFadeCoroutine = null;
            }

            if (!Application.isPlaying)
            {
                SetForkGroupsAlpha(0f);
                DeactivateForkUiImmediate();
                return;
            }

            bool hasActiveUi =
                forkArrowLayer != null &&
                forkArrowLayer.gameObject.activeSelf;
            if (!hasActiveUi)
            {
                DeactivateForkUiImmediate();
                return;
            }

            SetForkGroupsInteractable(false);
            float startAlpha = forkArrowCanvasGroup != null
                ? forkArrowCanvasGroup.alpha
                : 1f;
            forkFadeCoroutine = StartCoroutine(
                FadeForkUi(startAlpha, 0f, ForkFadeOutSeconds, deactivateOnComplete: true));
        }

        /// <summary>
        /// 弹出遭遇战面板。传 <paramref name="onIgnored"/> 时多出第二个出口：
        /// 「无视，继续走」用于路过别人所在的格子；「避开」用于正好停在该格（不结算战斗、两人同格）。
        /// </summary>
        public bool ShowPlayerEncounter(
            MatchPlayerState attacker,
            MatchPlayerState defender,
            Action onAccepted,
            Action onIgnored = null,
            string ignoreLabel = null,
            string subtitle = null,
            bool startCountdownOnAccept = true)
        {
            if (attacker == null)
            {
                throw new ArgumentNullException(nameof(attacker));
            }

            if (defender == null)
            {
                throw new ArgumentNullException(nameof(defender));
            }

            BindOverlayViews();
            if (Application.isPlaying)
            {
                EnsureCombatIntroOverlay();
                if (combatIntroOverlay != null)
                {
                    encounterVisible = false;
                    encounterAcceptedHandler = null;
                    encounterIgnoredHandler = null;
                    if (encounterOverlay != null)
                    {
                        encounterOverlay.SetActive(false);
                    }

                    RefreshModalLayering();
                    HideForkChoices();
                    EnterCombatCornerMode(
                        attacker,
                        defender,
                        monsterName: null,
                        monsterLevel: 1,
                        monsterMaxHealth: 0,
                        isBoss: false);
                    combatIntroOverlay.ShowPlayerEncounterPrompt(
                        attacker,
                        defender,
                        () =>
                        {
                            if (!startCountdownOnAccept)
                            {
                                ExitCombatCornerMode();
                            }

                            onAccepted?.Invoke();
                        },
                        onIgnored != null
                            ? (Action)(() =>
                            {
                                ExitCombatCornerMode();
                                onIgnored();
                            })
                            : null,
                        ignoreLabel,
                        subtitle,
                        onCountdownStart: () =>
                        {
                            EnsureTopEnemyCardBand();
                            topEnemyCardBand?.ShowForPlayer(defender);
                            ArrangeCombatIntroLayering();
                        },
                        startCountdownOnAccept: startCountdownOnAccept);
                    ArrangeCombatIntroLayering();
                    return true;
                }
            }

            if (encounterOverlay == null || encounterAcceptButton == null)
            {
                return false;
            }

            encounterVisible = true;
            encounterAcceptedHandler = onAccepted;
            encounterIgnoredHandler = onIgnored;
            encounterShownAt = Time.unscaledTime;
            encounterOverlay.SetActive(true);
            FitModalAboveCardBand(encounterOverlay);
            encounterOverlay.transform.SetAsLastSibling();
            if (encounterPanel != null)
            {
                encounterPanel.localScale = Vector3.one * 0.97f;
            }

            if (encounterTitle != null)
            {
                encounterTitle.text = "遭遇战";
            }

            if (encounterIgnoreButton != null)
            {
                encounterIgnoreButton.gameObject.SetActive(onIgnored != null);
                encounterIgnoreButton.interactable = onIgnored != null;
            }

            if (encounterIgnoreLabel != null && onIgnored != null)
            {
                encounterIgnoreLabel.text = string.IsNullOrEmpty(ignoreLabel)
                    ? "无视，继续走"
                    : ignoreLabel;
            }

            if (encounterSubtitle != null)
            {
                encounterSubtitle.text = !string.IsNullOrEmpty(subtitle)
                    ? subtitle
                    : onIgnored != null
                        ? $"玩家 {attacker.Id + 1} 经过玩家 {defender.Id + 1} 所在的地块。开战会停在这里结算；无视他就继续走完剩余步数。"
                        : $"玩家 {attacker.Id + 1} 与玩家 {defender.Id + 1} 进入同一地块。确认迎战后，战斗立即结算。";
            }

            if (encounterAttackerName != null)
            {
                encounterAttackerName.text = $"玩家 {attacker.Id + 1}";
            }

            if (encounterAttackerStats != null)
            {
                encounterAttackerStats.text = FormatStats(attacker);
            }

            if (encounterAttackerLoadout != null)
            {
                encounterAttackerLoadout.text = FormatLoadout(attacker);
            }

            if (encounterDefenderName != null)
            {
                encounterDefenderName.text = $"玩家 {defender.Id + 1}";
            }

            if (encounterDefenderStats != null)
            {
                encounterDefenderStats.text = FormatStats(defender);
            }

            if (encounterDefenderLoadout != null)
            {
                encounterDefenderLoadout.text = FormatLoadout(defender);
            }

            if (encounterStakes != null)
            {
                encounterStakes.text =
                    "玩家战斗不改变碎片 · 胜者 +1 胜场 · 败者 -1 胜场（最低 0）";
            }

            if (encounterAcceptLabel != null)
            {
                encounterAcceptLabel.text = "应战";
            }

            if (encounterAcceptButton != null)
            {
                encounterAcceptButton.interactable = true;
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(
                        encounterAcceptButton.gameObject);
                }
            }

            HideForkChoices();
            return true;
        }

        /// <summary>
        /// 局内弹窗只占卡槽带上方：遮罩不再铺到屏幕最底，卡槽带既看得见也拖得动（UI-2.5.4），
        /// 面板自己居中到剩下那块区域里。卡槽带展开时让出整条带高，收起时只让出小把手的高度。
        /// 带高随时会变（玩家展开/收起、界面缩放），所以 <see cref="RefreshModalFit"/> 每帧复查。
        /// </summary>
        private void FitModalAboveCardBand(GameObject overlay)
        {
            RectTransform overlayRect = overlay != null ? overlay.transform as RectTransform : null;
            if (overlayRect == null)
            {
                return;
            }

            float bandHeight = CurrentCardBandHeight();
            BoardHudOverlayFactory.FitAboveCardBand(overlay, bandHeight);
            lastFittedBandHeight = bandHeight;
            RefreshModalLayering();
        }

        private float CurrentCardBandHeight()
        {
            return cardBand != null ? Mathf.Max(0f, cardBand.CurrentBandHeight) : 0f;
        }

        /// <summary>弹窗开着时卡槽带被展开或收起，已经打开的弹窗要跟着挪位置。</summary>
        private void RefreshModalFit()
        {
            float bandHeight = CurrentCardBandHeight();
            if (Mathf.Abs(bandHeight - lastFittedBandHeight) < 0.5f)
            {
                return;
            }

            lastFittedBandHeight = bandHeight;
            foreach (GameObject overlay in ActiveModalOverlays())
            {
                BoardHudOverlayFactory.FitAboveCardBand(overlay, bandHeight);
            }
        }

        private void EnsureModalDimOverlay()
        {
            if (modalDimOverlay != null || !Application.isPlaying)
            {
                return;
            }

            GameObject dimObj = new GameObject("ModalDimOverlay", typeof(RectTransform), typeof(Image));
            RectTransform dimRect = dimObj.GetComponent<RectTransform>();
            dimRect.SetParent(transform, false);
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;

            Image dimImg = dimObj.GetComponent<Image>();
            dimImg.color = new Color(0.01f, 0.018f, 0.022f, 0.68f);
            dimImg.raycastTarget = true;

            modalDimOverlay = dimObj;
            modalDimOverlay.SetActive(false);
        }

        private bool HasAnyActiveModalOverlay()
        {
            return IsOverlayActive(encounterOverlay) ||
                   (homeStopView != null && IsOverlayActive(homeStopView.Overlay)) ||
                   (normaChoiceView != null && IsOverlayActive(normaChoiceView.Overlay)) ||
                   (rewardView != null && IsOverlayActive(rewardView.Overlay)) ||
                   (shopView != null && IsOverlayActive(shopView.Overlay)) ||
                   (eventView != null && IsOverlayActive(eventView.Overlay)) ||
                   (combatResultView != null && IsOverlayActive(combatResultView.Overlay));
        }

        private void SyncActiveModalLayering()
        {
            if (!Application.isPlaying || modalDimOverlay == null || !modalDimOverlay.activeSelf)
            {
                return;
            }

            if (!HasAnyActiveModalOverlay())
            {
                RefreshModalLayering();
                return;
            }

            if (cardTooltip != null && cardTooltip.gameObject.activeSelf)
            {
                if (cachedTooltipCanvasRect == null)
                {
                    cachedTooltipCanvasRect = CardTooltipHost.CanvasRect(transform);
                }

                Transform targetParent = cachedTooltipCanvasRect != null ? (Transform)cachedTooltipCanvasRect : transform;
                if (cardTooltip.transform.parent != targetParent)
                {
                    cardTooltip.transform.SetParent(targetParent, false);
                }

                if (cardTooltip.transform.GetSiblingIndex() < targetParent.childCount - 1)
                {
                    cardTooltip.transform.SetAsLastSibling();
                }
            }

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                if (pauseOverlay.transform.parent != transform)
                {
                    pauseOverlay.transform.SetParent(transform, true);
                }

                if (pauseOverlay.transform.GetSiblingIndex() < transform.childCount - 1)
                {
                    pauseOverlay.transform.SetAsLastSibling();
                }
            }
        }

        /// <summary>
        /// 选择弹窗弹出时，使用全屏遮罩覆盖除「选择UI本身、左上角信息栏、下方卡槽」之外的所有元素。
        /// </summary>
        private void RefreshModalLayering()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            List<GameObject> activeModals = ActiveModalOverlays().ToList();
            Transform bakedOverlaysParent = transform.Find("BakedOverlays");

            if (activeModals.Count > 0)
            {
                EnsureModalDimOverlay();
                if (modalDimOverlay != null)
                {
                    modalDimOverlay.SetActive(true);
                    modalDimOverlay.transform.SetAsLastSibling();
                }

                Transform topLeftCard = transform.Find("TopLeftPlayerCard");
                if (topLeftCard != null)
                {
                    topLeftCard.SetAsLastSibling();
                }

                Transform cardBandShadow = transform.Find("CardBandShadow");
                if (cardBandShadow != null)
                {
                    cardBandShadow.SetAsLastSibling();
                }

                if (cardBandView != null)
                {
                    cardBandView.transform.SetAsLastSibling();
                    cardBand?.SyncFloatingLayerOrder();
                }

                for (int i = 0; i < activeModals.Count; i++)
                {
                    GameObject modal = activeModals[i];
                    if (modal == null)
                    {
                        continue;
                    }

                    Image backdrop = modal.GetComponent<Image>();
                    if (backdrop != null)
                    {
                        backdrop.color = Color.clear;
                        backdrop.raycastTarget = false;
                    }

                    if (modal.transform.parent != transform)
                    {
                        modal.transform.SetParent(transform, true);
                    }

                    modal.transform.SetAsLastSibling();
                }

                cardBand?.SyncAcquireFlightLayerOrder();

                if (cardTooltip != null && cardTooltip.gameObject.activeSelf)
                {
                    RectTransform tooltipCanvas = CardTooltipHost.CanvasRect(transform);
                    Transform targetParent = tooltipCanvas != null ? (Transform)tooltipCanvas : transform;
                    if (cardTooltip.transform.parent != targetParent)
                    {
                        cardTooltip.transform.SetParent(targetParent, false);
                    }

                    cardTooltip.transform.SetAsLastSibling();
                }

                if (pauseOverlay != null && pauseOverlay.IsOpen)
                {
                    if (pauseOverlay.transform.parent != transform)
                    {
                        pauseOverlay.transform.SetParent(transform, true);
                    }

                    pauseOverlay.transform.SetAsLastSibling();
                }

                return;
            }

            if (modalDimOverlay != null && modalDimOverlay.activeSelf)
            {
                modalDimOverlay.SetActive(false);
            }

            if (bakedOverlaysParent != null)
            {
                foreach (GameObject modal in AllModalOverlays())
                {
                    if (modal != null && modal.transform.parent != bakedOverlaysParent)
                    {
                        modal.transform.SetParent(bakedOverlaysParent, true);
                    }
                }

                if (cardTooltip != null &&
                    !cardTooltip.gameObject.activeSelf &&
                    cardTooltip.transform.parent != bakedOverlaysParent)
                {
                    cardTooltip.transform.SetParent(bakedOverlaysParent, true);
                }
            }

            if (cardBandView != null)
            {
                cardBandView.transform.SetAsFirstSibling();
                cardBand?.SyncFloatingLayerOrder();
            }

            Transform shadow = transform.Find("CardBandShadow");
            if (shadow != null)
            {
                shadow.SetAsFirstSibling();
            }

            Transform topLeft = transform.Find("TopLeftPlayerCard");
            if (topLeft != null)
            {
                topLeft.SetAsLastSibling();
            }

            if (globalSettingsButton != null)
            {
                globalSettingsButton.transform.SetAsLastSibling();
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.transform.SetAsLastSibling();
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleButton.transform.SetAsLastSibling();
            }

            cardBand?.SyncAcquireFlightLayerOrder();

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                pauseOverlay.transform.SetAsLastSibling();
            }
        }

        private IEnumerable<GameObject> AllModalOverlays()
        {
            if (encounterOverlay != null)
            {
                yield return encounterOverlay;
            }

            if (homeStopView != null && homeStopView.Overlay != null)
            {
                yield return homeStopView.Overlay;
            }

            if (normaChoiceView != null && normaChoiceView.Overlay != null)
            {
                yield return normaChoiceView.Overlay;
            }

            if (rewardView != null && rewardView.Overlay != null)
            {
                yield return rewardView.Overlay;
            }

            if (shopView != null && shopView.Overlay != null)
            {
                yield return shopView.Overlay;
            }

            if (eventView != null && eventView.Overlay != null)
            {
                yield return eventView.Overlay;
            }

            if (combatResultView != null && combatResultView.Overlay != null)
            {
                yield return combatResultView.Overlay;
            }
        }

        private IEnumerable<GameObject> ActiveModalOverlays()
        {
            if (IsOverlayActive(encounterOverlay))
            {
                yield return encounterOverlay;
            }

            if (homeStopView != null && IsOverlayActive(homeStopView.Overlay))
            {
                yield return homeStopView.Overlay;
            }

            if (normaChoiceView != null && IsOverlayActive(normaChoiceView.Overlay))
            {
                yield return normaChoiceView.Overlay;
            }

            if (rewardView != null && IsOverlayActive(rewardView.Overlay))
            {
                yield return rewardView.Overlay;
            }

            if (shopView != null && IsOverlayActive(shopView.Overlay))
            {
                yield return shopView.Overlay;
            }

            if (eventView != null && IsOverlayActive(eventView.Overlay))
            {
                yield return eventView.Overlay;
            }

            if (combatResultView != null && IsOverlayActive(combatResultView.Overlay))
            {
                yield return combatResultView.Overlay;
            }
        }

        private static bool IsOverlayActive(GameObject overlay)
        {
            return overlay != null && overlay.activeSelf;
        }

        /// <summary>
        /// 直接调出屏幕中央 7 秒倒计时（07:00）与两侧滑入立绘。
        /// </summary>
        public void ShowCombatCountdown(
            MatchPlayerState leftPlayer,
            MatchPlayerState rightPlayer,
            string opponentDisplayName,
            int enemyLevel,
            int monsterMaxHealth,
            bool isBoss,
            IReadOnlyList<CardSlot> enemySlots,
            Action onCompleted,
            bool isUnknownEnemy = false,
            bool allowSkip = true,
            bool infinitePrep = false,
            Action onSkipped = null,
            bool waitForOpponentOnSkip = false,
            bool holdOpenAtZero = false)
        {
            if (!Application.isPlaying)
            {
                onCompleted?.Invoke();
                return;
            }

            EnsureCombatIntroOverlay();
            if (combatIntroOverlay == null)
            {
                onCompleted?.Invoke();
                return;
            }

            HideForkChoices();
            EnterCombatCornerMode(
                leftPlayer,
                rightPlayer,
                opponentDisplayName,
                enemyLevel,
                monsterMaxHealth,
                isBoss,
                isUnknownEnemy);
            EnsureTopEnemyCardBand();
            if (topEnemyCardBand != null)
            {
                if (rightPlayer != null)
                {
                    topEnemyCardBand.ShowForPlayer(rightPlayer);
                }
                else
                {
                    int cap = enemyLevel >= 6 ? 10 : LoadoutRules.GetBattleCapacity(Mathf.Max(1, enemyLevel));
                    topEnemyCardBand.ShowSlots(cap, enemySlots, isPvp: false);
                }
            }
            combatIntroOverlay.ShowCountdownDirect(
                leftPlayer != null ? leftPlayer.Id : 0,
                rightPlayer != null ? rightPlayer.Id : -1,
                opponentDisplayName,
                isBoss,
                () =>
                {
                    onCompleted?.Invoke();
                },
                isUnknownEnemy || infinitePrep,
                allowSkip,
                onSkipped,
                waitForOpponentOnSkip,
                holdOpenAtZero);
            ArrangeCombatIntroLayering();
        }

        private void EnsureCombatIntroOverlay()
        {
            if (combatIntroOverlay != null || !Application.isPlaying)
            {
                return;
            }

            Transform existing = transform.Find("CombatIntroOverlay");
            if (existing != null)
            {
                combatIntroOverlay = existing.GetComponent<CombatIntroOverlayView>();
            }

            if (combatIntroOverlay == null)
            {
                combatIntroOverlay = CombatIntroOverlayView.Create(
                    transform,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }
        }

        private void EnsureTopRightEnemyCard()
        {
            if (topRightEnemyCard != null || !Application.isPlaying)
            {
                return;
            }

            Transform existing = transform.Find("TopRightEnemyCard");
            if (existing != null)
            {
                topRightEnemyCard = existing.GetComponent<TopRightEnemyCardView>();
            }

            if (topRightEnemyCard == null)
            {
                topRightEnemyCard = TopRightEnemyCardView.Create(
                    (RectTransform)transform,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }
        }

        private void EnsureTopEnemyCardBand()
        {
            if (topEnemyCardBand != null || !Application.isPlaying)
            {
                return;
            }

            Transform existing = transform.Find("TopEnemyCardBand");
            if (existing != null)
            {
                topEnemyCardBand = existing.GetComponent<TopEnemyCardBandView>();
            }

            if (topEnemyCardBand == null)
            {
                topEnemyCardBand = TopEnemyCardBandView.Create(
                    (RectTransform)transform,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }
        }

        private void EnsureCombatArenaPlayback()
        {
            if (combatArenaPlayback != null || !Application.isPlaying)
            {
                return;
            }

            combatArenaPlayback = gameObject.GetComponent<CombatArenaPlaybackController>();
            if (combatArenaPlayback == null)
            {
                combatArenaPlayback = gameObject.AddComponent<CombatArenaPlaybackController>();
            }
        }

        private void EnterCombatCornerMode(
            MatchPlayerState leftPlayer,
            MatchPlayerState rightPlayer,
            string monsterName,
            int monsterLevel,
            int monsterMaxHealth,
            bool isBoss,
            bool isUnknownEnemy = false)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            EnsureTopRightEnemyCard();
            standeeClickPopup?.ClosePopup();
            combatCornerActive = true;
            combatLeftPlayer = leftPlayer;

            if (leftPlayer != null)
            {
                TopLeftPlayerCardView topLeft = ResolveTopLeftPlayerCard();
                topLeft?.FlushCurrencyDisplayImmediate();
                topLeft?.Refresh(leftPlayer, GetDisplayedWins(leftPlayer));
            }

            if (topRightEnemyCard != null)
            {
                if (rightPlayer != null)
                {
                    topRightEnemyCard.ShowPlayer(rightPlayer, GetDisplayedWins(rightPlayer));
                }
                else
                {
                    topRightEnemyCard.ShowMonster(monsterName, monsterLevel, monsterMaxHealth, isBoss, isUnknownEnemy);
                }
            }

            if (globalSettingsButton != null)
            {
                globalSettingsButton.interactable = false;
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.interactable = false;
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleButton.interactable = false;
            }
        }

        public void ExitCombatCornerMode()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            combatCornerActive = false;
            combatLeftPlayer = null;
            topRightEnemyCard?.SlideOut();
            topEnemyCardBand?.SlideOut();

            if (globalSettingsButton != null)
            {
                globalSettingsButton.interactable = true;
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.interactable = true;
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleButton.interactable = true;
            }

            if (cachedState != null)
            {
                MatchPlayerState localPlayer =
                    boardGameplay != null ? boardGameplay.HumanPlayer : null;
                MatchPlayerState shownPlayer = localPlayer ?? cachedState.CurrentPlayer;
                ResolveTopLeftPlayerCard()?.Refresh(
                    shownPlayer,
                    GetDisplayedWins(shownPlayer));
            }

            RestoreNormalHudLayering();
        }

        private void ArrangeCombatIntroLayering()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            // 1. 先放 CombatIntroOverlay（底幕 + 两侧立绘 + 中央窗口）
            if (combatIntroOverlay != null)
            {
                combatIntroOverlay.transform.SetAsLastSibling();
            }

            // 2. 下方卡槽保持在立绘之上（不收起、不被遮挡，允许遮挡部分立绘）
            Transform cardBandShadow = transform.Find("CardBandShadow");
            if (cardBandShadow != null)
            {
                cardBandShadow.SetAsLastSibling();
            }

            if (cardBandView != null)
            {
                cardBandView.transform.SetAsLastSibling();
                cardBand?.SyncFloatingLayerOrder();
            }

            if (topEnemyCardBand != null)
            {
                topEnemyCardBand.transform.SetAsLastSibling();
            }

            // 3. 左上角玩家卡、右上角敌人镜像卡及正在收起的角落按钮置顶于底幕之上
            Transform topLeftCard = transform.Find("TopLeftPlayerCard");
            if (topLeftCard != null)
            {
                topLeftCard.SetAsLastSibling();
            }

            if (topRightEnemyCard != null)
            {
                topRightEnemyCard.transform.SetAsLastSibling();
            }

            if (globalSettingsButton != null)
            {
                globalSettingsButton.transform.SetAsLastSibling();
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.transform.SetAsLastSibling();
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleButton.transform.SetAsLastSibling();
            }

            RectTransform activeDiceRect = GetActiveDiceRect();
            if (activeDiceRect != null)
            {
                activeDiceRect.SetAsLastSibling();
            }

            cardBand?.SyncAcquireFlightLayerOrder();

            if (cardTooltip != null && cardTooltip.gameObject.activeSelf)
            {
                RectTransform tooltipCanvas = CardTooltipHost.CanvasRect(transform);
                Transform targetParent = tooltipCanvas != null ? (Transform)tooltipCanvas : transform;
                if (cardTooltip.transform.parent != targetParent)
                {
                    cardTooltip.transform.SetParent(targetParent, false);
                }

                cardTooltip.transform.SetAsLastSibling();
            }

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                pauseOverlay.transform.SetAsLastSibling();
            }
        }

        private void RestoreNormalHudLayering()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (cardBandView != null)
            {
                cardBandView.transform.SetAsFirstSibling();
                cardBand?.SyncFloatingLayerOrder();
            }

            if (topEnemyCardBand != null)
            {
                topEnemyCardBand.transform.SetAsFirstSibling();
            }

            Transform shadow = transform.Find("CardBandShadow");
            if (shadow != null)
            {
                shadow.SetAsFirstSibling();
            }

            Transform topLeft = transform.Find("TopLeftPlayerCard");
            if (topLeft != null)
            {
                topLeft.SetAsLastSibling();
            }

            if (topRightEnemyCard != null && topRightEnemyCard.gameObject.activeSelf)
            {
                topRightEnemyCard.transform.SetAsLastSibling();
            }

            if (globalSettingsButton != null)
            {
                globalSettingsButton.transform.SetAsLastSibling();
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.transform.SetAsLastSibling();
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleButton.transform.SetAsLastSibling();
            }

            cardBand?.SyncAcquireFlightLayerOrder();

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                pauseOverlay.transform.SetAsLastSibling();
            }
        }

        private RectTransform cachedSettingsButtonRect;
        private RectTransform cachedPauseButtonRect;
        private RectTransform cachedTileToggleButtonRect;
        private RectTransform cachedDiceButtonRect;

        private void TickCombatCornerSlide()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            float target = combatCornerActive ? 1f : 0f;
            if ((!combatCornerActive && combatCornerSlideT <= 0f) ||
                (combatCornerActive && combatCornerSlideT >= 1f))
            {
                return;
            }

            if (!Mathf.Approximately(combatCornerSlideT, target))
            {
                float step = Time.deltaTime / CombatCornerSlideDuration;
                combatCornerSlideT = combatCornerActive
                    ? Mathf.Min(1f, combatCornerSlideT + step)
                    : Mathf.Max(0f, combatCornerSlideT - step);
            }

            float inv = 1f - Mathf.Clamp01(combatCornerSlideT);
            float eased = 1f - (inv * inv * inv);

            float cornerY = Mathf.Lerp(-TopRightMargin, TopRightHiddenY, eased);
            if (globalSettingsButton != null)
            {
                if (cachedSettingsButtonRect == null)
                {
                    cachedSettingsButtonRect = globalSettingsButton.GetComponent<RectTransform>();
                }

                if (cachedSettingsButtonRect != null)
                {
                    cachedSettingsButtonRect.anchoredPosition = new Vector2(
                        -TopRightMargin,
                        cornerY);
                }
            }

            if (globalPauseButton != null)
            {
                if (cachedPauseButtonRect == null)
                {
                    cachedPauseButtonRect = globalPauseButton.GetComponent<RectTransform>();
                }

                if (cachedPauseButtonRect != null)
                {
                    cachedPauseButtonRect.anchoredPosition = new Vector2(
                        -(TopRightMargin + TopRightButtonSize + TopRightButtonGap),
                        cornerY);
                }
            }

            if (tileIconToggleButton != null)
            {
                if (cachedTileToggleButtonRect == null)
                {
                    cachedTileToggleButtonRect = tileIconToggleButton.GetComponent<RectTransform>();
                }

                if (cachedTileToggleButtonRect != null)
                {
                    cachedTileToggleButtonRect.anchoredPosition = new Vector2(
                        GetTileIconToggleOffsetX(),
                        cornerY);
                }
            }

            RectTransform activeDiceRect = GetActiveDiceRect();
            if (activeDiceRect != null)
            {
                cachedDiceButtonRect = activeDiceRect;
                cachedDiceButtonRect.anchoredPosition = new Vector2(
                    -24f,
                    Mathf.Lerp(24f, DiceHiddenY, eased));
            }
        }

        private void TickAvgHudVisibility()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            bool avgActive = AvgStoryPlayer.IsAnyPlaying;
            float target = avgActive ? 1f : 0f;

            if (!avgActive && avgHudTransitionT <= 0f && !avgHudSnapshotTaken)
            {
                return;
            }

            if (avgActive && avgHudSnapshotTaken && avgHudTransitionT >= 1f)
            {
                return;
            }

            if (avgActive && !avgHudSnapshotTaken)
            {
                CaptureAvgHudEntries();
            }

            if (!Mathf.Approximately(avgHudTransitionT, target))
            {
                float step = Time.unscaledDeltaTime / AvgHudTransitionDuration;
                avgHudTransitionT = avgActive
                    ? Mathf.Min(1f, avgHudTransitionT + step)
                    : Mathf.Max(0f, avgHudTransitionT - step);
            }

            float inv = 1f - Mathf.Clamp01(avgHudTransitionT);
            float eased = 1f - (inv * inv * inv);
            bool interactive = !avgActive && avgHudTransitionT <= 0.001f;

            for (int index = 0; index < avgHudEntries.Count; index++)
            {
                AvgHudEntry entry = avgHudEntries[index];
                if (entry.Rect == null || entry.Group == null)
                {
                    continue;
                }

                entry.Group.alpha = entry.BaseAlpha * (1f - eased);
                entry.Group.blocksRaycasts = interactive && entry.BaseBlocksRaycasts;
                entry.Group.interactable = interactive && entry.BaseInteractable;

                if (entry.AnimatePosition)
                {
                    entry.Rect.anchoredPosition =
                        entry.BasePosition + entry.HiddenOffset * eased;
                }
            }

            if (!avgActive && avgHudTransitionT <= 0.0001f)
            {
                avgHudTransitionT = 0f;
                avgHudEntries.Clear();
                avgHudSnapshotTaken = false;
            }
        }

        private void CaptureAvgHudEntries()
        {
            avgHudEntries.Clear();
            avgHudSnapshotTaken = true;
            cardBand?.PrepareForAvgTransition();

            // 1. 卡槽 UI：向下收起 + 淡出
            AddAvgHudEntry(
                cardBandView != null ? cardBandView.transform : transform.Find("CardBand"),
                new Vector2(0f, AvgCardBandSlideOffsetY),
                animatePosition: true);
            AddAvgHudEntry(
                transform.Find("CardBandShadow"),
                new Vector2(0f, AvgCardBandSlideOffsetY),
                animatePosition: true);

            // 2. 信息栏 UI：向左收起 + 淡出
            AddAvgHudEntry(
                transform.Find("TopLeftPlayerCard"),
                new Vector2(AvgLeftInfoSlideOffsetX, 0f),
                animatePosition: true);
            AddAvgHudEntry(
                fieldInfo != null ? fieldInfo.transform : FindHudChildRecursive(transform, "BoardFieldInfoPanel"),
                new Vector2(AvgLeftInfoSlideOffsetX, 0f),
                animatePosition: true);
            AddAvgHudEntry(
                eventFeed != null ? eventFeed.transform : FindHudChildRecursive(transform, "BoardEventFeed"),
                new Vector2(AvgLeftInfoSlideOffsetX, 0f),
                animatePosition: true);

            // 3. 右上角 UI：原地淡出替换
            AddAvgHudEntry(
                globalSettingsButton != null ? globalSettingsButton.transform : transform.Find("GlobalSettingsButton"),
                Vector2.zero,
                animatePosition: false);
            AddAvgHudEntry(
                globalPauseButton != null ? globalPauseButton.transform : transform.Find("GlobalPauseButton"),
                Vector2.zero,
                animatePosition: false);
            AddAvgHudEntry(
                tileIconToggleButton != null ? tileIconToggleButton.transform : transform.Find("TileIconToggleButton"),
                Vector2.zero,
                animatePosition: false);

            // 4. 右下角骰子 UI：向右收起 + 淡出
            RectTransform activeDiceRect = GetActiveDiceRect();
            AddAvgHudEntry(
                activeDiceRect != null ? (Transform)activeDiceRect : transform.Find("DicePanel"),
                new Vector2(AvgDiceSlideOffsetX, 0f),
                animatePosition: true);

            // 5. 其余辅助 HUD 面板：统一淡出
            AddAvgHudEntry(cornerPanels != null ? cornerPanels.transform : null, Vector2.zero, false);
            AddAvgHudEntry(testUiButton != null ? testUiButton.transform : null, Vector2.zero, false);
            AddAvgHudEntry(forkArrowLayer, Vector2.zero, false);
            AddAvgHudEntry(roundBanner != null ? roundBanner.transform : null, Vector2.zero, false);
            AddAvgHudEntry(tileTooltip != null ? tileTooltip.transform : null, Vector2.zero, false);
            AddAvgHudEntry(cardTooltip != null ? cardTooltip.transform : null, Vector2.zero, false);
            AddAvgHudEntry(dossier != null ? dossier.transform : null, Vector2.zero, false);
            AddAvgHudEntry(matchStatus != null ? matchStatus.transform : null, Vector2.zero, false);
        }

        private void AddAvgHudEntry(
            Transform target,
            Vector2 hiddenOffset,
            bool animatePosition)
        {
            if (target == null)
            {
                return;
            }

            RectTransform rect = target as RectTransform;
            if (rect == null)
            {
                return;
            }

            for (int index = 0; index < avgHudEntries.Count; index++)
            {
                if (avgHudEntries[index].Rect == rect)
                {
                    return;
                }
            }

            CanvasGroup group = rect.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = rect.gameObject.AddComponent<CanvasGroup>();
            }

            avgHudEntries.Add(new AvgHudEntry
            {
                Rect = rect,
                Group = group,
                BasePosition = rect.anchoredPosition,
                HiddenOffset = hiddenOffset,
                AnimatePosition = animatePosition,
                BaseAlpha = group.alpha,
                BaseBlocksRaycasts = group.blocksRaycasts,
                BaseInteractable = group.interactable
            });
        }

        private static Transform FindHudChildRecursive(Transform parent, string name)
        {
            if (parent == null)
            {
                return null;
            }

            for (int index = 0; index < parent.childCount; index++)
            {
                Transform child = parent.GetChild(index);
                if (child.name == name)
                {
                    return child;
                }

                Transform found = FindHudChildRecursive(child, name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        public void HideEncounter()
        {
            encounterVisible = false;
            encounterAcceptedHandler = null;
            encounterIgnoredHandler = null;
            combatArenaPlayback?.CancelImmediate();
            combatIntroOverlay?.HideImmediate();
            ExitCombatCornerMode();
            topRightEnemyCard?.HideImmediate();
            topEnemyCardBand?.HideImmediate();
            if (encounterOverlay != null)
            {
                encounterOverlay.SetActive(false);
            }

            RefreshModalLayering();
        }

        private void AcceptEncounter()
        {
            if (!encounterVisible)
            {
                return;
            }

            Action accepted = encounterAcceptedHandler;
            encounterAcceptedHandler = null;
            encounterVisible = false;

            if (encounterAcceptButton != null)
            {
                encounterAcceptButton.interactable = false;
            }

            if (encounterOverlay != null)
            {
                encounterOverlay.SetActive(false);
            }

            RefreshModalLayering();
            accepted?.Invoke();
        }

        private void IgnoreEncounter()
        {
            if (!encounterVisible)
            {
                return;
            }

            Action ignored = encounterIgnoredHandler;
            encounterVisible = false;
            encounterAcceptedHandler = null;
            encounterIgnoredHandler = null;

            if (encounterAcceptButton != null)
            {
                encounterAcceptButton.interactable = false;
            }

            if (encounterIgnoreButton != null)
            {
                encounterIgnoreButton.interactable = false;
            }

            if (encounterOverlay != null)
            {
                encounterOverlay.SetActive(false);
            }

            RefreshModalLayering();
            ignored?.Invoke();
        }

        private void BindOverlayViews()
        {
            EnsureNormaChoiceView();
            EnsureTileTooltip();
            EnsureRoundBanner();
            EnsureTestUiButton();
            EnsureShopView();

            string missingOverlays = DescribeMissingOverlays();
            if (!string.IsNullOrEmpty(missingOverlays))
            {
                Debug.LogError(
                    string.Concat(
                        "[BoardHUD] Baked overlay references are incomplete (",
                        missingOverlays,
                        "). Run Tools/Project Art of All/Rebake Gameplay UI."));
            }

            if (encounterAcceptButton != null)
            {
                encounterAcceptButton.onClick.RemoveAllListeners();
                encounterAcceptButton.onClick.AddListener(AcceptEncounter);
            }

            if (encounterIgnoreButton != null)
            {
                encounterIgnoreButton.onClick.RemoveAllListeners();
                encounterIgnoreButton.onClick.AddListener(IgnoreEncounter);
            }

            if (cardView != null && cardView.CloseButton != null)
            {
                cardView.CloseButton.onClick.RemoveAllListeners();
                cardView.CloseButton.onClick.AddListener(ToggleCardView);
            }

            if (rewardView != null && rewardView.Buttons != null)
            {
                for (int index = 0; index < rewardView.Buttons.Length; index++)
                {
                    if (rewardView.Buttons[index] == null)
                    {
                        continue;
                    }

                    int captured = index;
                    rewardView.Buttons[index].onClick.RemoveAllListeners();
                    rewardView.Buttons[index].onClick.AddListener(
                        () => OnRewardChosen(captured));
                }
            }

            if (shopView != null)
            {
                if (shopView.Buttons != null)
                {
                    for (int index = 0; index < shopView.Buttons.Length; index++)
                    {
                        if (shopView.Buttons[index] == null)
                        {
                            continue;
                        }

                        int captured = index;
                        shopView.Buttons[index].onClick.RemoveAllListeners();
                        shopView.Buttons[index].onClick.AddListener(
                            () => OnShopBuy(captured));
                    }
                }

                if (shopView.RerollButton != null)
                {
                    shopView.RerollButton.onClick.RemoveAllListeners();
                    shopView.RerollButton.onClick.AddListener(OnShopReroll);
                }

                if (shopView.LeaveButton != null)
                {
                    shopView.LeaveButton.onClick.RemoveAllListeners();
                    shopView.LeaveButton.onClick.AddListener(OnShopLeave);
                }
            }

            if (eventView != null)
            {
                if (eventView.Buttons != null)
                {
                    for (int index = 0; index < eventView.Buttons.Length; index++)
                    {
                        if (eventView.Buttons[index] == null)
                        {
                            continue;
                        }

                        int captured = index;
                        eventView.Buttons[index].onClick.RemoveAllListeners();
                        eventView.Buttons[index].onClick.AddListener(
                            () => OnEventOptionChosen(captured));
                    }
                }

                if (eventView.LeaveButton != null)
                {
                    eventView.LeaveButton.onClick.RemoveAllListeners();
                    eventView.LeaveButton.onClick.AddListener(
                        () => OnEventOptionChosen(-1));
                }
            }

            if (combatResultView != null && combatResultView.CloseButton != null)
            {
                combatResultView.CloseButton.onClick.RemoveAllListeners();
                combatResultView.CloseButton.onClick.AddListener(HideCombatResult);
            }

            if (cornerPanels != null)
            {
                Destroy(cornerPanels.gameObject);
                cornerPanels = null;
            }

            if (dossier != null)
            {
                dossier.BindClose(HideDossier);
            }

            if (pauseOverlay != null)
            {
                pauseOverlay.Bind(TogglePause, OnPauseSaveAndBackToMenu);
            }

            EnsureGlobalSettingsButton();
            EnsureGlobalPauseButton();
            EnsureTileIconToggleButton();
            if (testUiButton != null)
            {
                testUiButton.onClick.RemoveAllListeners();
                testUiButton.onClick.AddListener(ToggleTestUi);
            }

            if (cardTooltip != null)
            {
                CardTooltipHost.Register(cardTooltip);
            }
        }

        private string DescribeMissingOverlays()
        {
            List<string> missing = null;
            void Check(bool isMissing, string name)
            {
                if (!isMissing)
                {
                    return;
                }

                missing ??= new List<string>();
                missing.Add(name);
            }

            Check(encounterOverlay == null, nameof(encounterOverlay));
            Check(cardView == null || cardView.Overlay == null, nameof(cardView));
            Check(homeStopView == null || homeStopView.Overlay == null, nameof(homeStopView));
            Check(normaChoiceView == null || normaChoiceView.Overlay == null, nameof(normaChoiceView));
            Check(rewardView == null || rewardView.Overlay == null, nameof(rewardView));
            Check(shopView == null || shopView.Overlay == null, nameof(shopView));
            Check(eventView == null || eventView.Overlay == null, nameof(eventView));
            Check(combatResultView == null || combatResultView.Overlay == null, nameof(combatResultView));
            Check(dossier == null, nameof(dossier));
            Check(eventFeed == null, nameof(eventFeed));
            Check(fieldInfo == null, nameof(fieldInfo));
            Check(tileTooltip == null, nameof(tileTooltip));
            Check(roundBanner == null, nameof(roundBanner));
            Check(pauseOverlay == null, nameof(pauseOverlay));
            Check(combatPlayback == null, nameof(combatPlayback));
            Check(cardTooltip == null, nameof(cardTooltip));
            Check(cardBandView == null, nameof(cardBandView));

            return missing == null ? string.Empty : string.Join(", ", missing);
        }

        private void EnsureGlobalSettingsButton()
        {
            Transform existing = transform.Find("GlobalSettingsButton");
            if (existing != null)
            {
                globalSettingsButton = existing.GetComponent<Button>();
                ApplyCornerButtonLayout(
                    globalSettingsButton != null ? globalSettingsButton.GetComponent<RectTransform>() : null,
                    -TopRightMargin);
                Transform gearTf = existing.Find("GearIcon");
                Image gearImg = gearTf != null ? gearTf.GetComponent<Image>() : null;
                if (gearImg != null && gearImg.sprite == null)
                {
                    gearImg.sprite = LoadGearIconSprite();
                }
            }
            else
            {
                globalSettingsButton = CreateGlobalSettingsButton((RectTransform)transform);
            }

            if (globalSettingsButton != null)
            {
                globalSettingsButton.onClick.RemoveAllListeners();
                if (!HasPersistentListener(globalSettingsButton.onClick, this, nameof(TogglePause)))
                {
                    globalSettingsButton.onClick.AddListener(TogglePause);
                }
            }
        }

        private static bool HasPersistentListener(
            UnityEngine.Events.UnityEventBase unityEvent,
            UnityEngine.Object expectedTarget,
            string expectedMethodName)
        {
            if (unityEvent == null)
            {
                return false;
            }

            int count = unityEvent.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                if (unityEvent.GetPersistentTarget(i) == expectedTarget &&
                    unityEvent.GetPersistentMethodName(i) == expectedMethodName)
                {
                    return true;
                }
            }

            return false;
        }

        private void EnsureGlobalPauseButton()
        {
            Transform existing = transform.Find("GlobalPauseButton");
            if (existing != null)
            {
                globalPauseButton = existing.GetComponent<Button>();
                ApplyPauseButtonLayout(globalPauseButton);
            }
            else
            {
                globalPauseButton = CreateGlobalPauseButton((RectTransform)transform);
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.onClick.RemoveAllListeners();
                globalPauseButton.onClick.AddListener(ToggleQuickPause);
                ApplyOnlinePauseButtonVisibility();
            }
        }

        private void EnsureTileIconToggleButton()
        {
            Transform existing = transform.Find("TileIconToggleButton");
            if (existing != null)
            {
                tileIconToggleButton = existing.GetComponent<Button>();
                ApplyCornerButtonLayout(
                    tileIconToggleButton != null ? tileIconToggleButton.GetComponent<RectTransform>() : null,
                    GetTileIconToggleOffsetX());
            }
            else
            {
                tileIconToggleButton = CreateTileIconToggleButton((RectTransform)transform);
            }

            if (tileIconToggleButton != null)
            {
                tileIconToggleBackground = tileIconToggleButton.GetComponent<Image>();
                Transform glyphTransform = tileIconToggleButton.transform.Find("EyeIcon");
                tileIconToggleGlyph = glyphTransform != null ? glyphTransform.GetComponent<Image>() : null;
                tileIconToggleButton.onClick.RemoveAllListeners();
                tileIconToggleButton.onClick.AddListener(ToggleTileIcons);
                UpdateTileIconToggleVisual();
            }
        }

        public void ToggleTileIcons()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            tileIconsHidden = !tileIconsHidden;
            BoardTileIconVisual.SetTileIconsVisible(ResolveBoardTiles(), !tileIconsHidden);
            UpdateTileIconToggleVisual();
        }

        private IReadOnlyCollection<BoardTileView> ResolveBoardTiles()
        {
            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            if (boardGameplay != null && boardGameplay.Tiles.Count > 0)
            {
                return boardGameplay.Tiles;
            }

            return FindObjectsOfType<BoardTileView>(true);
        }

        private void UpdateTileIconToggleVisual()
        {
            if (tileIconToggleBackground != null)
            {
                tileIconToggleBackground.color = tileIconsHidden ? InkBlack : Color.white;
            }

            if (tileIconToggleGlyph != null)
            {
                tileIconToggleGlyph.color = tileIconsHidden ? Color.white : InkBlack;
            }
        }

        private void EnsureWarpFadeOverlay()
        {
            if (warpFadeGroup != null)
            {
                return;
            }

            GameObject warpObj = new GameObject("WarpFadeOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            RectTransform warpRect = warpObj.GetComponent<RectTransform>();
            warpRect.SetParent(transform, false);
            warpRect.SetAsFirstSibling();
            warpRect.anchorMin = Vector2.zero;
            warpRect.anchorMax = Vector2.one;
            warpRect.offsetMin = Vector2.zero;
            warpRect.offsetMax = Vector2.zero;

            Image bg = warpObj.GetComponent<Image>();
            bg.color = Color.black;
            bg.raycastTarget = false;

            Font font = BoardHudOverlayFactory.CreateFont();
            Text label = BoardHudOverlayFactory.CreateText(
                warpRect,
                "WarpLabel",
                "- 触发传送 -",
                font,
                32,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(420f, 60f),
                TextAnchor.MiddleCenter);
            RectTransform lblRect = label.rectTransform;
            lblRect.anchorMin = new Vector2(0.5f, 0.5f);
            lblRect.anchorMax = new Vector2(0.5f, 0.5f);
            lblRect.pivot = new Vector2(0.5f, 0.5f);
            lblRect.anchoredPosition = Vector2.zero;
            label.color = Color.white;
            label.raycastTarget = false;

            warpFadeGroup = warpObj.GetComponent<CanvasGroup>();
            warpFadeGroup.alpha = 0f;
            warpFadeGroup.blocksRaycasts = false;
            warpFadeGroup.interactable = false;
            warpObj.SetActive(false);
        }

        public System.Collections.IEnumerator FadeOutForWarp(float duration = 1f)
        {
            EnsureWarpFadeOverlay();
            warpFadeGroup.transform.SetAsFirstSibling();
            warpFadeGroup.gameObject.SetActive(true);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                warpFadeGroup.alpha = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                yield return null;
            }

            warpFadeGroup.alpha = 1f;
        }

        public System.Collections.IEnumerator FadeInFromWarp(float duration = 1f)
        {
            if (warpFadeGroup == null)
            {
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                warpFadeGroup.alpha = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                yield return null;
            }

            warpFadeGroup.alpha = 0f;
            warpFadeGroup.gameObject.SetActive(false);
        }

        public void HideWarpFadeImmediate()
        {
            if (warpFadeGroup == null)
            {
                return;
            }

            warpFadeGroup.alpha = 0f;
            warpFadeGroup.gameObject.SetActive(false);
        }

        public void HideCombatCountdown()
        {
            combatIntroOverlay?.HideImmediate();
        }

        private void EnsureQuickPauseOverlay()
        {
            if (quickPauseDimOverlay != null)
            {
                return;
            }

            GameObject dimObj = new GameObject("QuickPauseDimOverlay", typeof(RectTransform), typeof(Image));
            RectTransform dimRect = dimObj.GetComponent<RectTransform>();
            dimRect.SetParent(transform, false);
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;

            Image dimImg = dimObj.GetComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.58f);
            dimImg.raycastTarget = true;

            Font font = BoardHudOverlayFactory.CreateFont();
            Text pauseLabel = BoardHudOverlayFactory.CreateText(
                dimRect,
                "QuickPauseText",
                "- 暂停中 -",
                font,
                28,
                FontStyle.Bold,
                new Vector2(0f, -52f),
                new Vector2(360f, 48f),
                TextAnchor.MiddleCenter);
            RectTransform lblRect = pauseLabel.rectTransform;
            lblRect.anchorMin = new Vector2(0.5f, 1f);
            lblRect.anchorMax = new Vector2(0.5f, 1f);
            lblRect.pivot = new Vector2(0.5f, 1f);
            lblRect.anchoredPosition = new Vector2(0f, -52f);
            pauseLabel.color = new Color(1f, 1f, 1f, 0.72f);
            pauseLabel.raycastTarget = false;

            quickPauseDimOverlay = dimObj;
            quickPauseDimOverlay.SetActive(false);
        }

        public void ToggleQuickPause()
        {
            if (!Application.isPlaying || GameSession.IsOnlineMatch)
            {
                return;
            }

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                return;
            }

            EnsureQuickPauseOverlay();
            isQuickPaused = !isQuickPaused;
            if (isQuickPaused)
            {
                cardBand?.CancelActiveDrag();
                CardTooltipHost.Hide();
                Time.timeScale = 0f;
                quickPauseDimOverlay.SetActive(true);
                quickPauseDimOverlay.transform.SetAsLastSibling();
                if (globalPauseButton != null)
                {
                    globalPauseButton.transform.SetAsLastSibling();
                }
            }
            else
            {
                Time.timeScale = 1f;
                if (quickPauseDimOverlay != null)
                {
                    quickPauseDimOverlay.SetActive(false);
                }
            }
        }

        private const float TopRightButtonSize = 72f;
        private const float TopRightMargin = 20f;
        private const float TopRightButtonGap = 20f;
        private const float PauseBarOffsetX = 9f;
        private const float PauseBarWidth = 9f;
        private const float PauseBarHeight = 33f;
        private const float EyeIconSize = 44f;
        private const string EyeSlashResourcePath = "UI/icon_eye_slash";
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static Sprite cachedEyeSlashSprite;
        private static Sprite cachedGearSprite;

        public static Button CreateGlobalSettingsButton(RectTransform parent)
        {
            Button btn = CreateTopRightCornerButton(
                parent,
                "GlobalSettingsButton",
                -TopRightMargin);

            GameObject iconObj = new GameObject("GearIcon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(btn.transform, false);
            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(EyeIconSize, EyeIconSize);

            Image iconImg = iconObj.GetComponent<Image>();
            iconImg.sprite = LoadGearIconSprite();
            iconImg.preserveAspect = true;
            iconImg.color = InkBlack;
            iconImg.raycastTarget = false;

            return btn;
        }

        public static Button CreateGlobalPauseButton(RectTransform parent)
        {
            Button btn = CreateTopRightCornerButton(
                parent,
                "GlobalPauseButton",
                -(TopRightMargin + TopRightButtonSize + TopRightButtonGap));

            for (int i = 0; i < 2; i++)
            {
                GameObject bar = new GameObject("Bar_" + i, typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(btn.transform, false);
                RectTransform barRect = bar.GetComponent<RectTransform>();
                barRect.anchorMin = new Vector2(0.5f, 0.5f);
                barRect.anchorMax = new Vector2(0.5f, 0.5f);
                barRect.pivot = new Vector2(0.5f, 0.5f);
                barRect.anchoredPosition = new Vector2(i == 0 ? -PauseBarOffsetX : PauseBarOffsetX, 0f);
                barRect.sizeDelta = new Vector2(PauseBarWidth, PauseBarHeight);
                Image barImg = bar.GetComponent<Image>();
                barImg.color = InkBlack;
                barImg.raycastTarget = false;
            }

            return btn;
        }

        public static Button CreateTileIconToggleButton(RectTransform parent)
        {
            Button btn = CreateTopRightCornerButton(
                parent,
                "TileIconToggleButton",
                GetTileIconToggleOffsetX());

            GameObject iconObj = new GameObject("EyeIcon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(btn.transform, false);
            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(EyeIconSize, EyeIconSize);

            Image iconImg = iconObj.GetComponent<Image>();
            iconImg.sprite = LoadEyeSlashSprite();
            iconImg.preserveAspect = true;
            iconImg.color = InkBlack;
            iconImg.raycastTarget = false;

            return btn;
        }

        private static Button CreateTopRightCornerButton(
            RectTransform parent,
            string objectName,
            float offsetX)
        {
            GameObject btnObj = new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow),
                typeof(Button));
            RectTransform rect = btnObj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            ApplyCornerButtonLayout(rect, offsetX);

            Image bg = btnObj.GetComponent<Image>();
            bg.color = Color.white;
            bg.raycastTarget = true;

            Outline border = btnObj.GetComponent<Outline>();
            border.effectColor = InkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = btnObj.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(5f, -6f);

            Button btn = btnObj.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            return btn;
        }

        public static void RelayoutTopRightButtons(RectTransform hudRoot)
        {
            if (hudRoot == null)
            {
                return;
            }

            Transform settingsTf = hudRoot.Find("GlobalSettingsButton");
            if (settingsTf != null)
            {
                ApplyCornerButtonLayout(settingsTf as RectTransform, -TopRightMargin);
            }

            Transform pauseTf = hudRoot.Find("GlobalPauseButton");
            if (pauseTf != null)
            {
                ApplyPauseButtonLayout(pauseTf.GetComponent<Button>());
                pauseTf.gameObject.SetActive(!GameSession.IsOnlineMatch);
            }

            Transform toggleTf = hudRoot.Find("TileIconToggleButton");
            if (toggleTf != null)
            {
                ApplyCornerButtonLayout(
                    toggleTf as RectTransform,
                    GetTileIconToggleOffsetX());
            }
        }

        private static float GetTileIconToggleOffsetX()
        {
            int slot = GameSession.IsOnlineMatch ? 1 : 2;
            return -(TopRightMargin + (TopRightButtonSize + TopRightButtonGap) * slot);
        }

        private static void ApplyCornerButtonLayout(RectTransform rect, float offsetX)
        {
            if (rect == null)
            {
                return;
            }

            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(offsetX, -TopRightMargin);
            rect.sizeDelta = new Vector2(TopRightButtonSize, TopRightButtonSize);
        }

        private static void ApplyPauseButtonLayout(Button button)
        {
            if (button == null)
            {
                return;
            }

            ApplyCornerButtonLayout(
                button.GetComponent<RectTransform>(),
                -(TopRightMargin + TopRightButtonSize + TopRightButtonGap));
            for (int i = 0; i < 2; i++)
            {
                Transform bar = button.transform.Find("Bar_" + i);
                if (bar is RectTransform barRect)
                {
                    barRect.anchoredPosition = new Vector2(
                        i == 0 ? -PauseBarOffsetX : PauseBarOffsetX,
                        0f);
                    barRect.sizeDelta = new Vector2(PauseBarWidth, PauseBarHeight);
                }
            }
        }

        private static Sprite LoadEyeSlashSprite()
        {
            if (cachedEyeSlashSprite != null)
            {
                return cachedEyeSlashSprite;
            }

            cachedEyeSlashSprite = Resources.Load<Sprite>(EyeSlashResourcePath);
            if (cachedEyeSlashSprite != null)
            {
                return cachedEyeSlashSprite;
            }

            Texture2D texture = Resources.Load<Texture2D>(EyeSlashResourcePath);
            if (texture != null)
            {
                cachedEyeSlashSprite = Sprite.Create(
                    texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
            }

            return cachedEyeSlashSprite;
        }

        private static Sprite LoadGearIconSprite()
        {
            if (cachedGearSprite != null)
            {
                return cachedGearSprite;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            float center = (size - 1) * 0.5f;
            const float innerHole = 17f;
            const float bodyRadius = 38f;
            const float toothOuter = 54f;
            const int teeth = 8;
            const float sector = Mathf.PI * 2f / teeth;

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    if (angle < 0f) angle += Mathf.PI * 2f;

                    float localAngle = Mathf.Abs(((angle + sector * 0.5f) % sector) - sector * 0.5f);
                    float toothHalfAngle = Mathf.Lerp(0.24f, 0.16f, Mathf.Clamp01((r - bodyRadius) / (toothOuter - bodyRadius)));
                    float toothEdge = (localAngle - toothHalfAngle) * Mathf.Max(r, 1f);

                    // 齿轮主体圆环 + 8 个对称齿
                    float distBody = r - bodyRadius;
                    float distTooth = Mathf.Max(r - toothOuter, toothEdge);
                    float distOuter = Mathf.Min(distBody, distTooth);
                    float distHole = innerHole - r;
                    float signedDist = Mathf.Max(distOuter, distHole);

                    float alpha = Mathf.Clamp01(0.5f - signedDist / 1.6f);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            cachedGearSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            cachedGearSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return cachedGearSprite;
        }

        private void EnsureNormaChoiceView()
        {
            if (normaChoiceView != null &&
                normaChoiceView.Overlay != null &&
                normaChoiceView.Title != null &&
                normaChoiceView.Body != null &&
                normaChoiceView.ShardButton != null &&
                normaChoiceView.ShardLabel != null &&
                normaChoiceView.WinsButton != null &&
                normaChoiceView.WinsLabel != null)
            {
                return;
            }

            Transform parent = ResolveOverlayParent();

            if (normaChoiceView != null && normaChoiceView.Overlay != null)
            {
                normaChoiceView.Overlay.SetActive(false);
                if (Application.isPlaying)
                {
                    Destroy(normaChoiceView.Overlay);
                }
                else
                {
                    DestroyImmediate(normaChoiceView.Overlay);
                }
            }

            normaChoiceView = BoardHudOverlayFactory.CreateNormaChoiceView(
                parent,
                HudFont ?? BoardHudOverlayFactory.CreateFont());
        }

        /// <summary>把 <see cref="GameSettings"/> 里的表现项落到实际对象上（启动、改动、自动降档后都走这里）。</summary>
        public void ApplyGameSettings()
        {
            // 已销毁（场景已卸载）时静态事件可能还压着一次回调，这里直接吞掉，
            // 否则下面的 boardGameplay?. 会因为 Unity 的"假 null"绕过去而踩到已销毁对象。
            if (this == null || !Application.isPlaying)
            {
                return;
            }

            GameSettings.EnsureLoaded();
            ApplyDeveloperMode();

            if (boardGameplay == null)
            {
                boardGameplay = FindObjectOfType<BoardGameplayController>();
            }

            if (cardBand != null)
            {
                cardBand.UserScale = GameSettings.CardScale;
                cardBand.ApplyScreenLayout();
            }

            if (boardGameplay == null)
            {
                return;
            }

            boardGameplay.SetCameraFollow(GameSettings.CameraFollow);
            boardGameplay.ApplyCpuDifficulty((CpuDifficulty)GameSettings.CpuDifficultyLevel);
        }

        private void OnGameSettingsChanged(string _)
        {
            if (this == null)
            {
                return;
            }

            ApplyGameSettings();
        }

        /// <summary>
        /// 性能优化(实验性)占位入口：当前仅保留开关配置，不施加实际降档效果。
        /// </summary>
        private void TickAutoQuality()
        {
        }

        /// <summary>
        /// 旧的暂停面板入口，仍可由其他页面操作调用；Esc 现已统一交给
        /// <see cref="GlobalSettingsOverlay"/> 打开设置。
        /// </summary>
        public void TogglePause()
        {
            if (pauseOverlay == null || !Application.isPlaying)
            {
                return;
            }

            if (isQuickPaused)
            {
                isQuickPaused = false;
                if (quickPauseDimOverlay != null)
                {
                    quickPauseDimOverlay.SetActive(false);
                }
            }

            if (pauseOverlay.IsOpen)
            {
                pauseOverlay.Hide();
                Time.timeScale = 1f;
                return;
            }

            cardBand?.CancelActiveDrag();
            CardTooltipHost.Hide();
            if (pauseOverlay.transform.parent != transform)
            {
                pauseOverlay.transform.SetParent(transform, true);
            }
            pauseOverlay.transform.SetAsLastSibling();
            if (boardGameplay != null)
            {
                pauseOverlay.SetSeed(boardGameplay.ActiveSeed, boardGameplay.UsesFixedSeed);
            }

            Time.timeScale = GameSession.IsOnlineMatch ? 1f : 0f;
            pauseOverlay.Show();
        }

        private void OnPauseSaveAndBackToMenu()
        {
            if (boardGameplay != null)
            {
                boardGameplay.SaveAndReturnToMenu();
                return;
            }

            Time.timeScale = 1f;
            GameSession.BackToMenu();
        }

        /// <summary>
        /// 把内核新产生的事件逐条翻译成播报。第一次调用只记游标不回溯历史，
        /// 之后每次把游标之后的 GameEvent 全部入队（由 BoardEventFeed 串行播放）。
        /// </summary>
        public void PumpEvents(MatchController match, int maxEventCount = -1)
        {
            if (match == null || eventFeed == null)
            {
                return;
            }

            System.Collections.Generic.IReadOnlyList<GameEvent> history = match.Events.History;
            int limit = maxEventCount >= 0 && maxEventCount < history.Count
                ? maxEventCount
                : history.Count;
            if (eventCursor < 0 || eventCursor > history.Count)
            {
                eventCursor = limit;
                return;
            }

            for (int i = eventCursor; i < limit; i++)
            {
                GameEvent gameEvent = history[i];
                string text = BoardEventText.Describe(gameEvent, match);
                if (text == null)
                {
                    continue;
                }

                eventFeed.Enqueue(text, BoardEventFeed.ColorOf(gameEvent));
            }

            if (eventCursor < limit)
            {
                eventCursor = limit;
            }
        }

        /// <summary>
        /// 场地信息卡 + 轮次横幅（§2.1）：每帧刷新状态时推进来，
        /// 轮次变化时弹一次横幅，其余时间只更新文本。
        /// </summary>
        public void RefreshFieldInfo(MatchState state, string mapName)
        {
            if (state == null)
            {
                return;
            }

            if (fieldInfo != null)
            {
                MatchPlayerState human = state.Players.FirstOrDefault(
                    player => player.Id == humanPlayerId);
                int? displayedWins = human != null ? GetDisplayedWins(human) : (int?)null;
                fieldInfo.Refresh(state, mapName, humanPlayerId, displayedWins);
            }

            if (tileTooltip != null)
            {
                if (boardGameplay == null)
                {
                    boardGameplay = FindObjectOfType<BoardGameplayController>();
                }

                tileTooltip.Bind(boardGameplay);
            }

            if (roundBanner != null && Application.isPlaying && roundBanner.gameObject.activeSelf)
            {
                roundBanner.gameObject.SetActive(false);
            }

            if (state.RoundNumber != bannerRound)
            {
                bannerRound = state.RoundNumber;
            }
        }

        /// <summary>四角玩家栏：显示所有座位的等级、碎片、胜场与占用。</summary>
        public void RefreshPlayerPanels(MatchState state)
        {
            if (state == null)
            {
                return;
            }

            cachedState = state;
            if (cornerPanels != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(cornerPanels.gameObject);
                }
                else
                {
                    DestroyImmediate(cornerPanels.gameObject);
                }
                cornerPanels = null;
            }

            if (humanPlayerId < 0 && boardGameplay != null && boardGameplay.HumanPlayer != null)
            {
                humanPlayerId = boardGameplay.HumanPlayer.Id;
            }

            TopLeftPlayerCardView topLeftCard = ResolveTopLeftPlayerCard();
            if (topLeftCard != null)
            {
                MatchPlayerState localPlayer =
                    boardGameplay != null ? boardGameplay.HumanPlayer : null;
                if (localPlayer != null)
                {
                    humanPlayerId = localPlayer.Id;
                }

                MatchPlayerState shownPlayer = combatCornerActive && combatLeftPlayer != null
                    ? combatLeftPlayer
                    : localPlayer ?? state.CurrentPlayer;
                topLeftCard.Refresh(shownPlayer, GetDisplayedWins(shownPlayer));
            }
            standeeClickPopup?.RefreshIfOpen(state);

            if (dossier != null && dossier.IsOpen)
            {
                MatchPlayerState shown = state.Players.FirstOrDefault(
                    player => player.Id == dossierPlayerId);
                if (shown != null)
                {
                    dossier.Show(shown, GetDisplayedWins(shown));
                }
            }
        }

        private TopLeftPlayerCardView ResolveTopLeftPlayerCard()
        {
            if (topLeftPlayerCardView != null &&
                !string.Equals(
                    topLeftPlayerCardView.gameObject.name,
                    "StandeeClickPopup",
                    StringComparison.Ordinal))
            {
                return topLeftPlayerCardView;
            }

            Transform named = transform.Find("TopLeftPlayerCard");
            if (named != null)
            {
                topLeftPlayerCardView = named.GetComponent<TopLeftPlayerCardView>();
                if (topLeftPlayerCardView != null)
                {
                    return topLeftPlayerCardView;
                }
            }

            TopLeftPlayerCardView[] views = GetComponentsInChildren<TopLeftPlayerCardView>(true);
            for (int index = 0; index < views.Length; index++)
            {
                TopLeftPlayerCardView view = views[index];
                if (view != null &&
                    !string.Equals(
                        view.gameObject.name,
                        "StandeeClickPopup",
                        StringComparison.Ordinal))
                {
                    topLeftPlayerCardView = view;
                    return view;
                }
            }

            return null;
        }

        private int dossierPlayerId = -1;

        /// <summary>对手档案（§2.7）：战斗栏按真实顺序，背包只给占用量与总价值。</summary>
        public void ShowDossier(int playerId)
        {
            if (cachedState == null || dossier == null)
            {
                return;
            }

            MatchPlayerState player = cachedState.Players.FirstOrDefault(
                candidate => candidate.Id == playerId);
            if (player == null)
            {
                return;
            }

            dossierPlayerId = playerId;
            dossier.Show(player, GetDisplayedWins(player));
        }

        public void HideDossier()
        {
            dossierPlayerId = -1;
            dossier?.Hide();
        }

        /// <summary>奖励格二选一：装不下的选项会置灰，不可放弃（R-TILE-006）。</summary>
        public void ShowRewardChoices(
            MatchPlayerState player,
            IReadOnlyList<CardDefinition> choices,
            Action<int> onChosen)
        {
            if (rewardView == null || choices == null || choices.Count == 0)
            {
                return;
            }

            BoardHudOverlayFactory.ApplyRewardChoiceStyle(rewardView);
            rewardChoiceHandler = onChosen;
            bool anyFits = false;
            for (int i = 0; i < choices.Count; i++)
            {
                if (player.CanAcquireCard(choices[i]))
                {
                    anyFits = true;
                    break;
                }
            }

            rewardView.Title.text = anyFits ? "奖励 · 选一张" : "奖励 · 空位不足";
            int battleCap = player.Level <= 5
                ? LoadoutRules.GetBattleCapacity(player.Level)
                : LoadoutRules.BagCapacity;
            rewardView.Subtitle.text = anyFits
                ? string.Concat(
                    "免费获得 · 装配栏 ",
                    player.BattleCardWidth.ToString(),
                    "/",
                    battleCap.ToString(),
                    "c · 预备栏 ",
                    player.BagCardWidth.ToString(),
                    "/",
                    LoadoutRules.BagCapacity.ToString(),
                    "c · 装不下的牌会置灰")
                : string.Concat(
                    "两张牌都无法装入（装配栏 ",
                    player.BattleCardWidth.ToString(),
                    "/",
                    battleCap.ToString(),
                    "c · 预备栏 ",
                    player.BagCardWidth.ToString(),
                    "/",
                    LoadoutRules.BagCapacity.ToString(),
                    "c）· 可先出售下方珍宝，或点击放弃");

            for (int index = 0; index < rewardView.Buttons.Length; index++)
            {
                bool visible = index < choices.Count;
                rewardView.Buttons[index].gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                CardDefinition definition = choices[index];
                bool canFuse = player.CanFuseCard(definition);
                bool fits = player.CanAcquireCard(definition);
                rewardView.Names[index].text = definition.DisplayName;
                rewardView.Metas[index].text = !fits
                    ? string.Concat(
                        CardText.Meta(definition),
                        "  ·  空位不足（需要 ",
                        definition.SlotSize.ToString(),
                        "c）")
                    : canFuse
                        ? string.Concat(CardText.Meta(definition), "  ·  可融合升级")
                        : CardText.Meta(definition);
                rewardView.Metas[index].color = !fits
                    ? new Color(0.84f, 0.22f, 0.20f, 1f)
                    : canFuse
                        ? new Color(0.12f, 0.56f, 0.28f, 1f)
                        : new Color(0.42f, 0.46f, 0.52f, 1f);
                rewardView.Details[index].text = CardText.DescriptionWithActivation(
                    definition,
                    ownedTotalValue: player.OwnedTotalCardValue());
                rewardView.Buttons[index].interactable = fits;
                UnityEngine.UI.Text take = rewardView.Buttons[index].transform.Find("Take")?.GetComponent<UnityEngine.UI.Text>();
                if (take != null)
                {
                    take.color = fits
                        ? new Color(0.76f, 0.49f, 0.02f, 1f)
                        : new Color(0.55f, 0.58f, 0.62f, 1f);
                }
                BindHover(rewardView.Buttons[index].gameObject, definition, player.OwnedTotalCardValue());
            }

            EnsureRewardSkipButton(anyFits);
            rewardView.Overlay.SetActive(true);
            FitModalAboveCardBand(rewardView.Overlay);
            rewardView.Overlay.transform.SetAsLastSibling();
        }

        private void EnsureRewardSkipButton(bool anyFits)
        {
            if (rewardView == null || rewardView.Overlay == null)
            {
                return;
            }

            RectTransform panel = rewardView.Overlay.transform.Find("RewardChoicePanel") as RectTransform;
            if (panel == null)
            {
                return;
            }

            if (rewardSkipButton == null)
            {
                Transform existing = panel.Find("SkipRewardButton");
                if (existing != null)
                {
                    rewardSkipButton = existing.GetComponent<Button>();
                    rewardSkipLabel = existing.Find("Label")?.GetComponent<Text>();
                }
            }

            if (rewardSkipButton == null)
            {
                Font useFont = HudFont ?? BoardHudOverlayFactory.CreateFont();
                GameObject btnObj = BoardHudOverlayFactory.CreateBar(
                    panel,
                    "SkipRewardButton",
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(-140f, 18f),
                    new Vector2(140f, 62f),
                    new Color(0.07f, 0.08f, 0.10f, 1f));
                Image bg = btnObj.GetComponent<Image>();
                bg.raycastTarget = true;

                Outline outline = btnObj.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                outline.effectColor = new Color(0.97f, 0.78f, 0.06f, 1f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                rewardSkipButton = btnObj.AddComponent<Button>();
                rewardSkipButton.targetGraphic = bg;
                ColorBlock colors = rewardSkipButton.colors;
                colors.normalColor = new Color(0.07f, 0.08f, 0.10f, 1f);
                colors.highlightedColor = new Color(0.18f, 0.21f, 0.26f, 1f);
                colors.pressedColor = new Color(0.04f, 0.05f, 0.07f, 1f);
                rewardSkipButton.colors = colors;

                rewardSkipLabel = BoardHudOverlayFactory.CreateText(
                    btnObj.transform,
                    "Label",
                    "放弃本次奖励",
                    useFont,
                    16,
                    FontStyle.Bold,
                    Vector2.zero,
                    new Vector2(280f, 44f),
                    TextAnchor.MiddleCenter);
                rewardSkipLabel.rectTransform.anchorMin = Vector2.zero;
                rewardSkipLabel.rectTransform.anchorMax = Vector2.one;
                rewardSkipLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                rewardSkipLabel.rectTransform.offsetMin = Vector2.zero;
                rewardSkipLabel.rectTransform.offsetMax = Vector2.zero;
                rewardSkipLabel.color = new Color(0.97f, 0.78f, 0.06f, 1f);
            }

            panel.sizeDelta = new Vector2(860f, anyFits ? 520f : 576f);
            rewardSkipButton.gameObject.SetActive(!anyFits);
            if (!anyFits)
            {
                if (rewardSkipLabel != null)
                {
                    rewardSkipLabel.text = "放弃本次奖励";
                }

                rewardSkipButton.onClick.RemoveAllListeners();
                rewardSkipButton.onClick.AddListener(() => OnRewardChosen(-1));
            }
        }

        /// <summary>
        /// 事件面板（R-EVT-002）：列出三个选项与「走开」。付不起或背包装不下的选项置灰。
        /// </summary>
        public void ShowEvent(
            MatchPlayerState player,
            MatchEventSession session,
            Action<int> onChosen)
        {
            if (!Application.isPlaying || player == null || session == null)
            {
                return;
            }

            BindOverlayViews();
            if (eventView == null)
            {
                return;
            }

            BoardHudOverlayFactory.ApplyEventStyle(eventView);
            shownEvent = session;
            eventChoiceHandler = onChosen;

            MatchEventDefinition definition = session.Definition;
            eventView.Title.text = definition.Title;
            eventView.Subtitle.text = definition.Description;

            for (int index = 0; index < eventView.Buttons.Length; index++)
            {
                bool visible = index < definition.Options.Count;
                eventView.Buttons[index].gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                MatchEventOption option = definition.Options[index];
                int shardCost = option.GetShardCost(player.Level);
                bool affordable = player.Shards >= shardCost &&
                                  player.Wins >= option.WinsCost;
                bool fits = player.CanFitEventOption(option);
                bool hasTargets = player.HasValidTargetsForEventOption(option);

                eventView.Names[index].text = option.Label;
                eventView.Metas[index].text = option.Description;
                eventView.Details[index].text = DescribeEventOption(option);
                eventView.Costs[index].text = affordable
                    ? (option.WinsCost > 0
                        ? string.Concat("失去 ", option.WinsCost.ToString(), " 胜场")
                        : shardCost == 0
                        ? "免费"
                        : string.Concat("-", shardCost.ToString(), " 碎片"))
                    : player.Shards < shardCost
                        ? string.Concat("差 ", (shardCost - player.Shards).ToString(), " 碎片")
                        : string.Concat("需要 ", option.WinsCost.ToString(), " 胜场");
                eventView.Costs[index].color = !affordable
                    ? new Color(0.84f, 0.22f, 0.20f, 1f)
                    : (shardCost == 0 && option.WinsCost == 0)
                        ? new Color(0.12f, 0.56f, 0.28f, 1f)
                        : new Color(0.76f, 0.49f, 0.02f, 1f);

                if (option.CardWidth > 0 && !fits)
                {
                    eventView.Metas[index].text = string.Concat(
                        option.Description,
                        "  ·  空位不足（需要 ",
                        option.CardWidth.ToString(),
                        "c）");
                }
                else if (!hasTargets)
                {
                    eventView.Metas[index].text = string.Concat(
                        option.Description,
                        "  ·  没有可用目标珍宝");
                }

                eventView.Buttons[index].interactable = affordable && fits && hasTargets;
            }

            eventView.Overlay.SetActive(true);
            FitModalAboveCardBand(eventView.Overlay);
            eventView.Overlay.transform.SetAsLastSibling();
        }

        public void HideEvent()
        {
            if (eventView != null)
            {
                eventView.Overlay.SetActive(false);
            }

            CardTooltipHost.Hide();
            shownEvent = null;
            eventChoiceHandler = null;
            RefreshModalLayering();
        }

        public void CancelCardBandDrag()
        {
            cardBand?.CancelActiveDrag();
        }

        public void StopFallbackCombatPlayback()
        {
            if (combatPlayback != null)
            {
                combatPlayback.StopAllCoroutines();
                combatPlayback.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 联机房主断开连接时的强制退出弹窗：仅展示「房主已断开连接」及窗口右下角唯一「退出」按钮。
        /// </summary>
        public void ShowHostDisconnectedModal(Action onExit)
        {
            if (!Application.isPlaying)
            {
                onExit?.Invoke();
                return;
            }

            SetDiceInteractable(false);
            cardBand?.CancelActiveDrag();
            CardTooltipHost.Hide();
            HideForkChoices();
            HideNormaChoice();
            HideRewardChoices();
            HideShop();
            HideEvent();
            HideEncounter();
            HideHomeStopPrompt();
            HideCombatCountdown();
            HideWarpFadeImmediate();
            HideVictory();
            HideDossier();
            ExitCombatCornerMode();
            if (ProjectArtOfAll.AVG.AvgStoryPlayer.IsAnyPlaying)
            {
                ProjectArtOfAll.AVG.AvgStoryPlayer.ActiveInstance?.ForceCloseImmediate();
            }

            if (combatPlayback != null)
            {
                combatPlayback.StopAllCoroutines();
                combatPlayback.gameObject.SetActive(false);
            }

            if (combatResultView != null && combatResultView.Overlay != null)
            {
                combatResultView.Overlay.SetActive(false);
            }

            if (pauseOverlay != null && pauseOverlay.IsOpen)
            {
                pauseOverlay.Hide();
            }

            if (isQuickPaused)
            {
                isQuickPaused = false;
                if (quickPauseDimOverlay != null)
                {
                    quickPauseDimOverlay.SetActive(false);
                }
            }

            Time.timeScale = 1f;
            EnsureHostDisconnectedOverlay();
            hostDisconnectedExitHandler = onExit;
            if (hostDisconnectedOverlay != null)
            {
                hostDisconnectedOverlay.SetActive(true);
                hostDisconnectedOverlay.transform.SetAsLastSibling();
            }

            if (hostDisconnectedExitButton != null)
            {
                hostDisconnectedExitButton.interactable = true;
                hostDisconnectedExitButton.Select();
            }
        }

        private void EnsureHostDisconnectedOverlay()
        {
            if (hostDisconnectedOverlay != null)
            {
                return;
            }

            Font uiFont = HudFont != null ? HudFont : BoardHudOverlayFactory.CreateFont();
            Font serifFont = ProjectArtOfAll.UI.DynamicFontGuard.GetSerifFont() ?? uiFont;

            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color tacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
            Color scrimColor = new Color(0.03f, 0.04f, 0.06f, 0.78f);

            GameObject rootObj = new GameObject(
                "HostDisconnectedOverlay",
                typeof(RectTransform),
                typeof(Image));
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.SetParent(transform, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            Image scrim = rootObj.GetComponent<Image>();
            scrim.color = scrimColor;
            scrim.raycastTarget = true;

            GameObject panelObj = new GameObject(
                "Panel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
            RectTransform panel = panelObj.GetComponent<RectTransform>();
            panel.SetParent(rootRect, false);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(460f, 210f);

            Image panelImg = panelObj.GetComponent<Image>();
            panelImg.color = Color.white;
            panelImg.raycastTarget = true;

            Outline panelOutline = panelObj.GetComponent<Outline>();
            panelOutline.effectColor = inkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panelObj.GetComponent<Shadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            GameObject headerBar = BoardHudOverlayFactory.CreateBar(
                panel,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -36f),
                Vector2.zero,
                inkBlack);
            Text headerTag = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderTag",
                "ONLINE // DISCONNECTED",
                serifFont,
                13,
                FontStyle.Bold,
                new Vector2(18f, 0f),
                new Vector2(360f, 36f),
                TextAnchor.MiddleLeft);
            headerTag.color = Color.white;

            GameObject msgObj = new GameObject("Message", typeof(RectTransform), typeof(Text));
            RectTransform msgRect = msgObj.GetComponent<RectTransform>();
            msgRect.SetParent(panel, false);
            msgRect.anchorMin = new Vector2(0f, 0.5f);
            msgRect.anchorMax = new Vector2(1f, 0.5f);
            msgRect.pivot = new Vector2(0.5f, 0.5f);
            msgRect.anchoredPosition = new Vector2(0f, 8f);
            msgRect.sizeDelta = new Vector2(-48f, 64f);
            Text msgText = msgObj.GetComponent<Text>();
            msgText.font = uiFont;
            msgText.fontSize = 24;
            msgText.fontStyle = FontStyle.Bold;
            msgText.alignment = TextAnchor.MiddleCenter;
            msgText.color = inkBlack;
            msgText.raycastTarget = false;
            msgText.text = "房主已断开连接";

            // 窗口右下角唯一按钮：「退出」
            GameObject btnObj = new GameObject(
                "ExitButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.SetParent(panel, false);
            btnRect.anchorMin = new Vector2(1f, 0f);
            btnRect.anchorMax = new Vector2(1f, 0f);
            btnRect.pivot = new Vector2(1f, 0f);
            btnRect.anchoredPosition = new Vector2(-24f, 20f);
            btnRect.sizeDelta = new Vector2(124f, 44f);

            Image btnImg = btnObj.GetComponent<Image>();
            btnImg.color = tacticalYellow;
            btnImg.raycastTarget = true;

            Outline btnOutline = btnObj.GetComponent<Outline>();
            btnOutline.effectColor = inkBlack;
            btnOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = btnObj.GetComponent<Button>();
            btn.targetGraphic = btnImg;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = tacticalYellowHover;
            colors.pressedColor = new Color(0.88f, 0.70f, 0.04f, 1f);
            colors.selectedColor = tacticalYellowHover;
            btn.colors = colors;
            btn.onClick.AddListener(() =>
            {
                if (hostDisconnectedExitButton != null)
                {
                    hostDisconnectedExitButton.interactable = false;
                }

                Action handler = hostDisconnectedExitHandler;
                hostDisconnectedExitHandler = null;
                handler?.Invoke();
            });

            GameObject btnLabelObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            RectTransform btnLabelRect = btnLabelObj.GetComponent<RectTransform>();
            btnLabelRect.SetParent(btnRect, false);
            btnLabelRect.anchorMin = Vector2.zero;
            btnLabelRect.anchorMax = Vector2.one;
            btnLabelRect.offsetMin = Vector2.zero;
            btnLabelRect.offsetMax = Vector2.zero;
            Text btnLabel = btnLabelObj.GetComponent<Text>();
            btnLabel.font = uiFont;
            btnLabel.fontSize = 16;
            btnLabel.fontStyle = FontStyle.Bold;
            btnLabel.alignment = TextAnchor.MiddleCenter;
            btnLabel.color = inkBlack;
            btnLabel.raycastTarget = false;
            btnLabel.text = "退出";

            hostDisconnectedExitButton = btn;
            hostDisconnectedOverlay = rootObj;
            hostDisconnectedOverlay.SetActive(false);
        }

        public void HideVictory()
        {
            if (victoryView != null)
            {
                victoryView.gameObject.SetActive(false);
            }
        }

        /// <summary>升到 6 级并完成终局结算后触发的胜利结算弹窗。</summary>
        public void ShowVictory(
            float elapsedSeconds,
            int roundNumber,
            Action onReturnToStartMenu,
            int? endgameDamageDealt = null)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (victoryView == null)
            {
                victoryView = BoardVictoryView.Create(
                    (RectTransform)transform,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }

            SetDiceInteractable(false);
            CardTooltipHost.Hide();
            standeeClickPopup?.ClosePopup();
            victoryView.Show(elapsedSeconds, roundNumber, onReturnToStartMenu, endgameDamageDealt);
        }

        /// <summary>联机模式终局 Boss 战播完后展示的全员统计结算弹窗。</summary>
        public void ShowOnlineVictory(
            OnlineVictorySummary summary,
            Action onReturnToStartMenu)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (victoryView == null)
            {
                victoryView = BoardVictoryView.Create(
                    (RectTransform)transform,
                    HudFont ?? BoardHudOverlayFactory.CreateFont());
            }

            SetDiceInteractable(false);
            CardTooltipHost.Hide();
            standeeClickPopup?.ClosePopup();
            victoryView.ShowOnline(summary, onReturnToStartMenu);
        }

        /// <summary>选项 -1 表示「走开」。</summary>
        private void OnEventOptionChosen(int index)
        {
            Action<int> handler = eventChoiceHandler;
            if (handler == null)
            {
                return;
            }

            if (index >= 0)
            {
                RectTransform btnRect =
                    eventView != null && eventView.Buttons != null && index < eventView.Buttons.Length && eventView.Buttons[index] != null
                        ? eventView.Buttons[index].transform as RectTransform
                        : null;
                cardBand?.MarkAcquireOrigin(btnRect);
            }

            // 校验未通过时面板保持打开，回调由 HideEvent 统一清空，防止误点后全部按钮永久失灵。
            handler(index);
        }

        /// <summary>选项效果的短说明；事件面板与离线预览共用同一份文案。</summary>
        public static string DescribeEventOption(MatchEventOption option)
        {
            switch (option.Effect)
            {
                case EventEffectType.RandomCards:
                    return string.Concat(
                        "随机 ",
                        option.Count.ToString(),
                        " 张 ",
                        option.SlotSize.ToString(),
                        "c 珍宝（不重复）");
                case EventEffectType.GainCard:
                    return "获得一张事件限定珍宝";
                case EventEffectType.BattleShield:
                    return string.Concat(
                        "下一场战斗开局获得",
                        option.Amount.ToString(),
                        "% 最大生命的护盾（",
                        option.Battles.ToString(),
                        " 场）");
                case EventEffectType.BattlePower:
                    return string.Concat(
                        "接下来的 ",
                        option.Battles.ToString(),
                        " 场战斗：伤害 +",
                        option.Amount.ToString(),
                        "、格挡 +",
                        option.Amount.ToString(),
                        "、恢复 +",
                        option.Amount.ToString(),
                        "，状态数值 +",
                        option.StatusAmount.ToString());
                case EventEffectType.RandomTeleport:
                    return "随机传送到另一个地块";
                case EventEffectType.TeleportTarget:
                    return "传送到指定地块";
                case EventEffectType.KillTime:
                    return string.Concat(
                        "获得「原点凶器」，开启 ",
                        option.Rounds.ToString(),
                        " 轮杀戮时间");
                case EventEffectType.LoseWinGainShards:
                    return string.Concat(
                        "失去 ",
                        option.WinsCost.ToString(),
                        " 胜场，获得 ",
                        option.Amount.ToString(),
                        " 碎片");
                case EventEffectType.GainSpecificCards:
                    return "获得瘟疫表征与瘟疫之源";
                case EventEffectType.LoseShardsByLevel:
                    return "失去当前等级 ×10 碎片";
                case EventEffectType.HonorWallRoll:
                    return "掷骰获得 骰点 × 等级 × 胜场 碎片";
                case EventEffectType.GainWins:
                    return string.Concat("获得 ", option.Amount.ToString(), " 胜场");
                case EventEffectType.ModifyAllCardsValue:
                    return string.Concat("所有珍宝价值 +", option.Amount.ToString());
                case EventEffectType.ModifyLeftmostBagCardValue:
                    return string.Concat("预备栏最左侧珍宝价值 +", option.Amount.ToString());
                case EventEffectType.BiovirusDiceLoss:
                    return string.Concat(
                        "掷骰失去 (6 - 1D6) × 等级 × ",
                        Math.Max(1, option.Amount).ToString(),
                        " 碎片");
                case EventEffectType.UpgradeRandomCards:
                    return string.Concat("随机升级 ", option.Count.ToString(), " 张可升级的珍宝");
                case EventEffectType.UpgradeLeftmostBagCard:
                    return "升级预备栏最左侧可升级的珍宝";
                case EventEffectType.UpgradeAllCards:
                    return "升级所有可升级的珍宝";
                case EventEffectType.HighStakesRoll:
                    return option.Amount > 1
                        ? "1D6 豪赌（奖励翻倍，1 跳过你接下来 2 个自己的回合）"
                        : "1D6 豪赌（1 跳过你在下一轮中的回合 / 2 镀金铜钱 / 3~6 碎片胜场）";
                default:
                    return string.Empty;
            }
        }

        public void HideRewardChoices()
        {
            if (rewardView != null)
            {
                rewardView.Overlay.SetActive(false);
            }

            CardTooltipHost.Hide();

            rewardChoiceHandler = null;
            RefreshModalLayering();
        }

        /// <summary>商店面板：3 张货 + 重掷一次 + 离开（规则书 §2.5、R-ECO-004）。</summary>
        public void ShowShop(
            MatchPlayerState player,
            ShopSession shop,
            Action<int> onBuy,
            Action onReroll,
            Action onLeave)
        {
            if (!Application.isPlaying || player == null || shop == null)
            {
                return;
            }

            BindOverlayViews();
            if (shopView == null)
            {
                return;
            }

            BoardHudOverlayFactory.ApplyShopStyle(shopView);
            shopBuyHandler = onBuy;
            shopRerollHandler = onReroll;
            shopLeaveHandler = onLeave;
            RenderShop(player, shop);
            shopView.Overlay.SetActive(true);
            FitModalAboveCardBand(shopView.Overlay);
            shopView.Overlay.transform.SetAsLastSibling();
        }

        public void HideShop()
        {
            if (shopView != null)
            {
                shopView.Overlay.SetActive(false);
            }

            shopBuyHandler = null;
            shopRerollHandler = null;
            shopLeaveHandler = null;
            CardTooltipHost.Hide();
            RefreshModalLayering();
        }

        private Font HudFont =>
            diceResult != null ? diceResult.font : null;

        /// <summary>给商店/奖励的整行挂上悬停详情（复用同一块画布上的工具提示）。</summary>
        private void BindHover(GameObject row, CardDefinition definition, int? ownedTotalValue = null)
        {
            if (row == null || definition == null)
            {
                return;
            }

            CardHoverTarget hover = row.GetComponent<CardHoverTarget>();
            if (hover == null)
            {
                hover = row.AddComponent<CardHoverTarget>();
            }

            // 商店/奖励行是整块列表行，不放大（放大只会糊住相邻行），只出详情。
            hover.Bind(definition, CardTooltipHost.CanvasRect(transform), HudFont, false, ownedTotalValue);
        }

        private void RenderShop(MatchPlayerState player, ShopSession shop)
        {
            shopView.Title.text = "商店";
            shopView.Subtitle.text = "珍宝售价 1c=2碎片 2c=4碎片 3c=8碎片";

            for (int index = 0; index < shopView.Buttons.Length; index++)
            {
                bool visible = index < shop.Offers.Count;
                shopView.Buttons[index].gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                ShopOffer offer = shop.Offers[index];
                CardDefinition definition = offer.Definition;
                bool canFuse = player.CanFuseCard(definition);
                bool fits = player.CanAcquireCard(definition);
                bool canPay = player.Shards >= offer.Price;
                bool purchasable = offer.IsAvailable && fits && canPay;

                shopView.Names[index].text = definition.DisplayName;
                shopView.Details[index].text = CardText.DescriptionWithActivation(
                    definition,
                    ownedTotalValue: player.OwnedTotalCardValue());

                string meta = CardText.Meta(definition);
                if (offer.IsAvailable && !fits)
                {
                    meta = string.Concat(
                        meta,
                        "  ·  空位不足（需要 ",
                        definition.SlotSize.ToString(),
                        "c）");
                }
                else if (offer.IsAvailable)
                {
                    if (canFuse)
                    {
                        meta = string.Concat(meta, "  ·  可融合升级");
                    }

                    if (!canPay)
                    {
                        meta = string.Concat(meta, "  ·  碎片不足");
                    }
                }

                shopView.Metas[index].text = meta;
                shopView.Prices[index].text = offer.IsAvailable
                    ? string.Concat(offer.Price.ToString(), " 碎片")
                    : "已买下";
                shopView.Prices[index].color = purchasable
                    ? new Color(0.76f, 0.49f, 0.02f, 1f)
                    : new Color(0.55f, 0.58f, 0.62f, 1f);
                shopView.Buttons[index].interactable = purchasable;
                BindHover(shopView.Buttons[index].gameObject, definition, player.OwnedTotalCardValue());
            }

            int remainingRerolls = Mathf.Max(0, shop.RemainingRerolls);
            bool canReroll = remainingRerolls > 0 &&
                player.Shards >= MatchController.ShopRerollCost;
            shopView.RerollButton.interactable = canReroll;
            shopView.RerollLabel.text = string.Concat(
                "重掷*",
                remainingRerolls.ToString(),
                " · ",
                MatchController.ShopRerollCost.ToString(),
                " 碎片");

            UnityEngine.UI.Image rerollImage = shopView.RerollButton.GetComponent<UnityEngine.UI.Image>();
            if (rerollImage != null)
            {
                rerollImage.color = canReroll
                    ? new Color(0.97f, 0.78f, 0.06f, 1f)
                    : new Color(0.84f, 0.86f, 0.89f, 1f);
            }

            UnityEngine.UI.Outline rerollOutline = shopView.RerollButton.GetComponent<UnityEngine.UI.Outline>();
            if (rerollOutline != null)
            {
                rerollOutline.effectColor = canReroll
                    ? new Color(0.07f, 0.08f, 0.10f, 1f)
                    : new Color(0.55f, 0.58f, 0.62f, 0.8f);
            }

            shopView.RerollLabel.color = canReroll
                ? new Color(0.07f, 0.08f, 0.10f, 1f)
                : new Color(0.45f, 0.48f, 0.52f, 1f);

            if (shopView.LeaveLabel != null)
            {
                shopView.LeaveLabel.text = "不买了";
            }
        }

        private void OnShopBuy(int offerIndex)
        {
            RectTransform btnRect =
                shopView != null && shopView.Buttons != null && offerIndex >= 0 && offerIndex < shopView.Buttons.Length && shopView.Buttons[offerIndex] != null
                    ? shopView.Buttons[offerIndex].transform as RectTransform
                    : null;
            cardBand?.MarkAcquireOrigin(btnRect);
            shopBuyHandler?.Invoke(offerIndex);
        }

        private void OnShopReroll()
        {
            shopRerollHandler?.Invoke();
        }

        private void OnShopLeave()
        {
            shopLeaveHandler?.Invoke();
        }

        private void OnRewardChosen(int index)
        {
            Action<int> handler = rewardChoiceHandler;
            if (index >= 0)
            {
                RectTransform btnRect =
                    rewardView != null && rewardView.Buttons != null && index < rewardView.Buttons.Length && rewardView.Buttons[index] != null
                        ? rewardView.Buttons[index].transform as RectTransform
                        : null;
                cardBand?.MarkAcquireOrigin(btnRect);
            }

            // 校验未通过时面板保持打开，回调由 HideRewardChoices 统一清空，防止误点后全部按钮永久失灵。
            handler?.Invoke(index);
        }

        private string FormatStats(MatchPlayerState player)
        {
            return
                $"Lv.{player.Level}  ·  装配 {player.BattleCardWidth}c  ·  " +
                $"碎片 {player.Shards}  ·  胜场 {GetDisplayedWins(player)}";
        }

        private static string FormatLoadout(MatchPlayerState player)
        {
            if (player.BattleCards.Count == 0)
            {
                return "当前没有装配战斗珍宝";
            }

            return string.Join(
                "  ·  ",
                player.BattleCards.Select(
                    card =>
                        $"{card.Definition.DisplayName} {card.Definition.SlotSize}c"));
        }
    }

#if UNITY_EDITOR
    internal sealed class DiceRightClickDebugHandler : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        private BoardHudController hud;

        public void Bind(BoardHudController controller)
        {
            hud = controller;
        }

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (eventData != null &&
                eventData.button == UnityEngine.EventSystems.PointerEventData.InputButton.Right)
            {
                hud?.ArmDebugStepInput();
            }
        }
    }
#endif
}
