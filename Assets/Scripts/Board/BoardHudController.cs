using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectArtOfAll.Core.Cards;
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
        private GameObject forkChoicePanel;
        private Text forkChoicePanelTitle;
        private Button[] forkChoicePanelButtons;
        private Text[] forkChoicePanelLabels;

        /// <summary>岔路箭头的字形色：底色换成方向色后，深色箭头在所有配色上都清楚。</summary>
        private static readonly Color ForkArrowInkColor =
            new Color(0.10f, 0.10f, 0.11f);
        private Action encounterAcceptedHandler;
        private Action encounterIgnoredHandler;
        private bool encounterVisible;
        private float encounterShownAt;
        private bool encounterButtonBound;
        private bool testUiVisible;
        private Button[] diceRangeButtons;
        private Button developerCodexButton;
        private CardCodexView developerCodex;
        private CardBandController cardBand;
        private Action<bool> homeStopHandler;
        private Action<NormaType> normaChoiceHandler;
        private Action<int> shopBuyHandler;
        private Action shopRerollHandler;
        private Action shopLeaveHandler;
        private Action<int> rewardChoiceHandler;
        private Action<int> eventChoiceHandler;
        private MatchEventSession shownEvent;
        private MatchPlayerState cachedPlayer;
        private StandeeClickPopupController standeeClickPopup;
        private GameObject quickPauseDimOverlay;
        private CanvasGroup warpFadeGroup;
        private Button globalPauseButton;
        private bool isQuickPaused;
#if UNITY_EDITOR
        private bool debugStepArmed;
        private string debugStepBuffer = string.Empty;
#endif
        private MatchState cachedState;

        public MatchState CurrentCachedState => cachedState;
        private int humanPlayerId = -1;
        private int bannerRound = -1;
        private int eventCursor = -1;
        private int qualityFrames;
        private float qualityElapsed;
        private bool autoDegraded;

        private void Awake()
        {
            ApplyDicePanelArknightsStyle();

            if (Application.isPlaying)
            {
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
                diceResult.text = "—";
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

        private void EnsureTestUiButton()
        {
            if (testUiButton != null)
            {
                return;
            }

            testUiButton = BoardHudOverlayFactory.CreateDebugToggleButton(
                (RectTransform)transform,
                BoardHudOverlayFactory.CreateFont());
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
            diceRect.sizeDelta = new Vector2(164f, 136f);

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
                border = diceButton.gameObject.AddComponent<Outline>();
            }
            border.effectColor = inkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = diceButton.GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = diceButton.gameObject.AddComponent<Shadow>();
            }
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(5f, -6f);

            Font baseFont = diceResult != null && diceResult.font != null
                ? diceResult.font
                : BoardHudOverlayFactory.CreateFont();
            Font timesFont = Font.CreateDynamicFontFromOSFont("Times New Roman", 42);

            Transform oldTitle = diceRect.Find("Title");
            if (oldTitle != null)
            {
                oldTitle.gameObject.SetActive(false);
            }

            if (diceRect.Find("HeaderBar") == null)
            {
                GameObject header = BoardHudOverlayFactory.CreateBar(
                    diceRect, "HeaderBar",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -28f), Vector2.zero,
                    inkBlack);
                Text headerLeft = BoardHudOverlayFactory.CreateText(
                    header.transform, "HeaderTag", "DICE",
                    timesFont != null ? timesFont : baseFont, 14, FontStyle.Bold,
                    new Vector2(12f, 0f), new Vector2(80f, 28f), TextAnchor.MiddleLeft);
                headerLeft.color = Color.white;

                Text headerRight = BoardHudOverlayFactory.CreateText(
                    header.transform, "RollTag", "ROLL",
                    baseFont, 11, FontStyle.Bold,
                    new Vector2(84f, 0f), new Vector2(68f, 28f), TextAnchor.MiddleRight);
                headerRight.color = tacticalYellow;
            }

            if (diceResult != null)
            {
                diceResult.font = timesFont != null ? timesFont : baseFont;
                diceResult.fontSize = 44;
                diceResult.fontStyle = FontStyle.Bold;
                diceResult.color = inkBlack;
                diceResult.alignment = TextAnchor.MiddleCenter;
                RectTransform resRect = diceResult.rectTransform;
                resRect.anchorMin = new Vector2(0f, 0f);
                resRect.anchorMax = new Vector2(1f, 1f);
                resRect.offsetMin = new Vector2(0f, 28f);
                resRect.offsetMax = new Vector2(0f, -28f);
            }

            Transform hintTf = diceRect.Find("Hint");
            if (hintTf != null)
            {
                Text hintText = hintTf.GetComponent<Text>();
                if (hintText != null)
                {
                    hintText.color = mutedSlate;
                    hintText.text = "点击投骰";
                    hintText.alignment = TextAnchor.MiddleCenter;
                    RectTransform hRect = hintText.rectTransform;
                    hRect.anchorMin = new Vector2(0f, 0f);
                    hRect.anchorMax = new Vector2(1f, 0f);
                    hRect.pivot = new Vector2(0.5f, 0f);
                    hRect.anchoredPosition = new Vector2(0f, 6f);
                    hRect.sizeDelta = new Vector2(0f, 22f);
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
                card => boardGameplay == null
                    ? "当前没有进行中的对局"
                    : boardGameplay.GrantDeveloperCard(card.Id));
            developerCodex.Show();
        }

        private void ApplyDeveloperMode()
        {
#if UNITY_EDITOR
            bool enabled = GameSettings.DeveloperMode;
            EnsureDeveloperCodexButton();
#else
            bool enabled = false;
#endif
            if (testUiButton != null)
            {
                testUiButton.gameObject.SetActive(enabled);
            }

            if (developerCodexButton != null)
            {
                developerCodexButton.gameObject.SetActive(enabled);
            }

            if (!enabled)
            {
                SetTestUiVisible(false);
                developerCodex?.Hide();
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
            if (Application.isPlaying && Input.GetKeyDown(KeyCode.Escape))
            {
                if (pauseOverlay != null &&
                    pauseOverlay.SettingsPanel != null &&
                    pauseOverlay.SettingsPanel.gameObject.activeSelf)
                {
                    pauseOverlay.SettingsPanel.Hide();
                }
                else
                {
                    TogglePause();
                }
            }

#if UNITY_EDITOR
            TickDebugStepKeyboardInput();
#endif

            RefreshModalFit();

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

#if UNITY_EDITOR
        internal void ArmDebugStepInput()
        {
            if (!Application.isPlaying ||
                boardGameplay == null ||
                diceButton == null ||
                !diceButton.interactable)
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
        }

        private void CancelDebugStepInput()
        {
            if (!debugStepArmed)
            {
                return;
            }

            debugStepArmed = false;
            debugStepBuffer = string.Empty;
            if (diceResult != null)
            {
                diceResult.text = "—";
            }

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
                    boardGameplay?.DebugRollDice(steps);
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
                eventFeed.gameObject.SetActive(visible);
            }

            if (fieldInfo != null)
            {
                fieldInfo.gameObject.SetActive(visible);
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

            if (diceResult == null)
            {
                return;
            }

            diceResult.text = UnityEngine.Random.Range(1, 7).ToString();
        }

        public void SetDiceResult(int value)
        {
            if (diceResult != null)
            {
                diceResult.text = value.ToString();
            }
        }

        public void SetDiceInteractable(bool interactable)
        {
            if (diceButton != null)
            {
                diceButton.interactable = interactable;
            }
        }

        public void BindGameplayController(BoardGameplayController controller)
        {
            boardGameplay = controller;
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
                if (diceButton != null)
                {
                    cardBand.DiceButtonTarget = (RectTransform)diceButton.transform;
                }

                cardBand.UserScale = Mathf.Clamp(GameSettings.CardScale, 0.75f, 1.25f);
                cardBand.ApplyScreenLayout();
            }

            cardBand.Refresh(player ?? boardGameplay?.HumanPlayer);
            if (cornerPanels != null)
            {
                cornerPanels.ApplyBandTop(cardBand.CurrentBandHeight);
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
            eventFeed.Enqueue("把下排卡牌拖进右侧出售区就立刻卖出——出售没有撤销", hint);
            eventFeed.Enqueue("把牌拖进下排战斗栏即装配，相邻加成会实时亮起", hint);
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

        /// <summary>PlayCombat：把这一场战斗按事件时间轴重播一遍，播完回调 onComplete。</summary>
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

            if (combatPlayback == null)
            {
                Debug.LogError("[BoardHUD] Combat playback UI is not baked.");
                onComplete?.Invoke();
                return;
            }

            combatPlayback.Play(combat, leftTitle, rightTitle, leftIsHuman, onComplete);
        }

        public void ShowCombatResult(string title, string subtitle, string body)
        {
            if (combatResultView == null)
            {
                return;
            }

            combatResultView.Title.text = title;
            combatResultView.Subtitle.text = subtitle;
            combatResultView.Body.text = body;
            combatResultView.Overlay.SetActive(true);
            FitModalAboveCardBand(combatResultView.Overlay);
            // 卡槽带是懒建的，创建顺序在结算面板之后，不主动提上来就会被它盖住。
            combatResultView.Overlay.transform.SetAsLastSibling();
        }

        public void HideCombatResult()
        {
            if (combatResultView != null)
            {
                combatResultView.Overlay.SetActive(false);
            }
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

            top = AddCardSection(
                content,
                font,
                width,
                top,
                string.Concat(
                    "装配（战斗栏） ",
                    cachedPlayer.BattleCardWidth.ToString(),
                    "/",
                    battleCapacity.ToString(),
                    "c"),
                battle,
                "装配区还是空的。");

            top = AddCardSection(
                content,
                font,
                width,
                top,
                string.Concat(
                    "背包 ",
                    cachedPlayer.BagCardWidth.ToString(),
                    "/",
                    LoadoutRules.BagCapacity.ToString(),
                    "c"),
                bag,
                "背包是空的。");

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
            string emptyLabel)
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
                    62f,
                    out Text name,
                    out Text meta,
                    out Text detail);
                name.text = card.Definition.DisplayName;
                meta.text = CardText.Meta(card.Definition);
                detail.text = CardText.Description(card.Definition);
                top += 68f;
            }

            return top + 6f;
        }

        public void ShowForkChoices(
            IReadOnlyList<BoardForkChoice> choices,
            Action<int> onSelected)
        {
            EnsureForkArrowReferences();
            EnsureForkChoicePanel();
            bool arrowsReady =
                forkArrowLayer != null &&
                forkArrowButtons != null &&
                forkArrowLabels != null &&
                forkArrowButtons.Length > 0 &&
                forkArrowLabels.Length >= forkArrowButtons.Length;
            if (!arrowsReady)
            {
                Debug.LogWarning(
                    "[BoardHUD] Fork arrows are unavailable; using the fork choice panel.");
            }

            forkArrowsVisible = true;
            forkSelectionHandler = onSelected;

            RectTransform arrowParent = arrowsReady ? forkArrowLayer : null;
            Canvas canvas = arrowParent != null
                ? arrowParent.GetComponentInParent<Canvas>()
                : null;
            Camera uiCamera = canvas != null &&
                canvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? canvas.worldCamera
                    : null;

            if (arrowsReady)
            {
                forkArrowLayer.gameObject.SetActive(true);
                // 方向箭头是玩家正在做的操作：压过卡槽带等常驻面板（UI-2.5.4 的卡槽带永远在，
                // 但可点的箭头必须浮在它上面，否则被抽屉盖住就选不了方向）。
                forkArrowLayer.SetAsLastSibling();
                for (int index = 0; index < forkArrowButtons.Length; index++)
                {
                    Button button = forkArrowButtons[index];
                    if (button == null)
                    {
                        continue;
                    }

                    bool visible =
                        index < choices.Count &&
                        choices[index].ScreenPosition.z > 0f;
                    if (visible)
                    {
                        RectTransform rect = button.GetComponent<RectTransform>();
                        Vector2 localPoint;
                        visible = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            forkArrowLayer,
                            choices[index].ScreenPosition,
                            uiCamera,
                            out localPoint);
                        if (visible)
                        {
                            rect.localPosition = new Vector3(localPoint.x, localPoint.y, 0f);
                            rect.localScale = Vector3.one;
                        }
                    }

                    button.gameObject.SetActive(visible);
                    if (!visible)
                    {
                        continue;
                    }

                    forkArrowLabels[index].text = choices[index].Arrow;
                    // 箭头与它指向的地块用同一种颜色：淡色底 + 深色字形仍然清晰可读。
                    Image arrowBack = button.targetGraphic as Image;
                    if (arrowBack == null)
                    {
                        arrowBack = button.GetComponent<Image>();
                    }

                    if (arrowBack != null)
                    {
                        Color tint = choices[index].Color;
                        tint.a = 1f;
                        arrowBack.color = tint;
                    }

                    forkArrowLabels[index].color = ForkArrowInkColor;
                    BindForkButton(button, index);
                }
            }

            ShowForkChoicePanel(choices);
        }

        private void ShowForkChoicePanel(IReadOnlyList<BoardForkChoice> choices)
        {
            if (forkChoicePanel == null ||
                forkChoicePanelButtons == null ||
                forkChoicePanelLabels == null)
            {
                Debug.LogError("[BoardHUD] Fork choice panel is missing.");
                return;
            }

            forkChoicePanel.SetActive(true);
            forkChoicePanel.transform.SetAsLastSibling();
            if (forkChoicePanelTitle != null)
            {
                forkChoicePanelTitle.text = "选择前进方向";
            }

            int count = Mathf.Min(2, choices.Count);
            for (int index = 0; index < forkChoicePanelButtons.Length; index++)
            {
                Button button = forkChoicePanelButtons[index];
                bool visible = index < count;
                button.gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                RectTransform rect = button.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(
                    index == 0 ? -132f : 132f,
                    18f);
                Image image = button.targetGraphic as Image;
                if (image != null)
                {
                    Color tint = choices[index].Color;
                    tint.a = 1f;
                    image.color = tint;
                }

                forkChoicePanelLabels[index].text =
                    "方向 " + (index + 1).ToString() + "  " +
                    choices[index].Arrow;
                forkChoicePanelLabels[index].color = ForkArrowInkColor;
                BindForkButton(button, index);
            }
        }

        private void BindForkButton(Button button, int index)
        {
            button.onClick.RemoveAllListeners();
            int capturedIndex = index;
            button.onClick.AddListener(
                () => forkSelectionHandler?.Invoke(capturedIndex));
        }

        private void EnsureForkChoicePanel()
        {
            if (forkChoicePanel != null)
            {
                return;
            }

            forkChoicePanel = BoardHudOverlayFactory.CreateBar(
                transform,
                "ForkChoicePanel",
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(-320f, -172f),
                new Vector2(320f, -20f),
                new Color(0.055f, 0.075f, 0.085f, 0.97f));
            Image panelImage = forkChoicePanel.GetComponent<Image>();
            panelImage.raycastTarget = true;
            Outline panelOutline = forkChoicePanel.AddComponent<Outline>();
            panelOutline.effectColor = new Color(0.96f, 0.74f, 0.28f, 0.9f);
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Font font = diceResult != null
                ? diceResult.font
                : BoardHudOverlayFactory.CreateFont();
            forkChoicePanelTitle = BoardHudOverlayFactory.CreateText(
                forkChoicePanel.transform,
                "Title",
                "选择前进方向",
                font,
                24,
                FontStyle.Bold,
                new Vector2(16f, -12f),
                new Vector2(608f, 36f),
                TextAnchor.MiddleCenter);
            forkChoicePanelTitle.color = new Color(0.96f, 0.84f, 0.50f, 1f);

            forkChoicePanelButtons = new Button[2];
            forkChoicePanelLabels = new Text[2];
            for (int index = 0; index < forkChoicePanelButtons.Length; index++)
            {
                GameObject buttonObject = BoardHudOverlayFactory.CreateBar(
                    forkChoicePanel.transform,
                    "ForkChoice_" + (index + 1).ToString(),
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(-125f, 18f),
                    new Vector2(125f, 82f),
                    Color.white);
                RectTransform rect = buttonObject.GetComponent<RectTransform>();
                rect.pivot = new Vector2(0.5f, 0f);
                rect.sizeDelta = new Vector2(250f, 64f);

                Image image = buttonObject.GetComponent<Image>();
                image.raycastTarget = true;
                Outline outline = buttonObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.95f, 0.74f, 0.86f);
                outline.effectDistance = new Vector2(2f, -2f);

                Button button = buttonObject.AddComponent<Button>();
                button.targetGraphic = image;
                ColorBlock colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1f, 0.96f, 0.78f, 1f);
                colors.pressedColor = new Color(0.78f, 0.60f, 0.24f, 1f);
                button.colors = colors;

                Text label = BoardHudOverlayFactory.CreateText(
                    buttonObject.transform,
                    "Label",
                    "方向",
                    font,
                    20,
                    FontStyle.Bold,
                    Vector2.zero,
                    new Vector2(250f, 64f),
                    TextAnchor.MiddleCenter);
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
                label.color = ForkArrowInkColor;

                forkChoicePanelButtons[index] = button;
                forkChoicePanelLabels[index] = label;
                buttonObject.SetActive(false);
            }

            forkChoicePanel.SetActive(false);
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
        /// 经过自家 Home 时询问是否停步（R-HOME-002）。
        /// 返回 false 表示浮层不可用，调用方应当按"不停"处理。
        /// </summary>
        public bool ShowHomeStopPrompt(Action<bool> onChosen)
        {
            BindOverlayViews();
            if (homeStopView == null ||
                homeStopView.Overlay == null ||
                homeStopView.StopButton == null ||
                homeStopView.ContinueButton == null)
            {
                return false;
            }

            homeStopHandler = onChosen;
            homeStopView.Overlay.SetActive(true);
            FitModalAboveCardBand(homeStopView.Overlay);
            homeStopView.Overlay.transform.SetAsLastSibling();

            homeStopView.StopButton.onClick.RemoveAllListeners();
            homeStopView.StopButton.onClick.AddListener(() => ResolveHomeStop(true));
            homeStopView.ContinueButton.onClick.RemoveAllListeners();
            homeStopView.ContinueButton.onClick.AddListener(() => ResolveHomeStop(false));
            return true;
        }

        public void HideHomeStopPrompt()
        {
            homeStopHandler = null;
            if (homeStopView != null && homeStopView.Overlay != null)
            {
                homeStopView.Overlay.SetActive(false);
            }
        }

        private void ResolveHomeStop(bool stop)
        {
            Action<bool> handler = homeStopHandler;
            HideHomeStopPrompt();
            handler?.Invoke(stop);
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

            normaChoiceHandler = onChosen;
            normaChoiceView.Title.text = string.Concat(
                "升级成功 · P",
                (player.Id + 1).ToString(),
                " 升到 Lv.",
                player.Level.ToString());
            normaChoiceView.Body.text = string.Concat(
                "下一级从 Lv.",
                player.Level.ToString(),
                " 升到 Lv.",
                (player.Level + 1).ToString(),
                "。\n只能选择一条路线，选定后到下次升级前不能更改。\n",
                "碎片 Norma：持有 ",
                shardTarget.ToString(),
                " 碎片（当前 ",
                player.Shards.ToString(),
                "）\n胜场 Norma：累计 ",
                winsTarget.ToString(),
                " 胜场（当前 ",
                player.Wins.ToString(),
                "）");
            normaChoiceView.ShardLabel.text = string.Concat(
                "碎片 Norma\n目标：持有 ",
                shardTarget.ToString(),
                " 碎片");
            normaChoiceView.WinsLabel.text = string.Concat(
                "胜场 Norma\n目标：累计 ",
                winsTarget.ToString(),
                " 胜场");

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

            if (forkChoicePanel != null)
            {
                forkChoicePanel.SetActive(false);
            }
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
            string subtitle = null)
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
                        ? $"玩家 {attacker.Id + 1} 经过玩家 {defender.Id + 1} 所在的地块。开战会停在这里结算；无视他就继续走完这一轮。"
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

        public void HideEncounter()
        {
            encounterVisible = false;
            encounterAcceptedHandler = null;
            encounterIgnoredHandler = null;
            if (encounterOverlay != null)
            {
                encounterOverlay.SetActive(false);
            }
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

            ignored?.Invoke();
        }

        private void BindOverlayViews()
        {
            EnsureNormaChoiceView();
            if (encounterOverlay == null ||
                cardView == null ||
                homeStopView == null ||
                normaChoiceView == null ||
                rewardView == null ||
                shopView == null ||
                eventView == null ||
                combatResultView == null ||
                cornerPanels == null ||
                dossier == null ||
                eventFeed == null ||
                fieldInfo == null ||
                tileTooltip == null ||
                roundBanner == null ||
                pauseOverlay == null ||
                combatPlayback == null ||
                cardTooltip == null ||
                cardBandView == null)
            {
                Debug.LogError(
                    "[BoardHUD] Baked overlay references are incomplete. " +
                    "Run Tools/Project Art of All/Rebake Gameplay UI.");
                return;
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

            if (cardView.CloseButton != null)
            {
                cardView.CloseButton.onClick.RemoveAllListeners();
                cardView.CloseButton.onClick.AddListener(ToggleCardView);
            }

            for (int index = 0; index < rewardView.Buttons.Length; index++)
            {
                int captured = index;
                rewardView.Buttons[index].onClick.RemoveAllListeners();
                rewardView.Buttons[index].onClick.AddListener(
                    () => OnRewardChosen(captured));
            }

            for (int index = 0; index < shopView.Buttons.Length; index++)
            {
                int captured = index;
                shopView.Buttons[index].onClick.RemoveAllListeners();
                shopView.Buttons[index].onClick.AddListener(
                    () => OnShopBuy(captured));
            }

            shopView.RerollButton.onClick.RemoveAllListeners();
            shopView.RerollButton.onClick.AddListener(OnShopReroll);
            shopView.LeaveButton.onClick.RemoveAllListeners();
            shopView.LeaveButton.onClick.AddListener(OnShopLeave);

            for (int index = 0; index < eventView.Buttons.Length; index++)
            {
                int captured = index;
                eventView.Buttons[index].onClick.RemoveAllListeners();
                eventView.Buttons[index].onClick.AddListener(
                    () => OnEventOptionChosen(captured));
            }

            eventView.LeaveButton.onClick.RemoveAllListeners();
            eventView.LeaveButton.onClick.AddListener(
                () => OnEventOptionChosen(-1));

            if (combatResultView.CloseButton != null)
            {
                combatResultView.CloseButton.onClick.RemoveAllListeners();
                combatResultView.CloseButton.onClick.AddListener(HideCombatResult);
            }

            if (cornerPanels != null)
            {
                cornerPanels.Bind(ShowDossier);
            }
            dossier.BindClose(HideDossier);
            pauseOverlay.Bind(TogglePause);
            EnsureGlobalPauseButton();
            if (testUiButton != null)
            {
                testUiButton.onClick.RemoveAllListeners();
                testUiButton.onClick.AddListener(ToggleTestUi);
            }
            CardTooltipHost.Register(cardTooltip);
        }

        private void EnsureGlobalPauseButton()
        {
            Transform existing = transform.Find("GlobalPauseButton");
            if (existing != null)
            {
                globalPauseButton = existing.GetComponent<Button>();
            }
            else
            {
                globalPauseButton = CreateGlobalPauseButton((RectTransform)transform);
            }

            if (globalPauseButton != null)
            {
                globalPauseButton.onClick.RemoveAllListeners();
                globalPauseButton.onClick.AddListener(ToggleQuickPause);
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
            if (!Application.isPlaying)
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

        public static Button CreateGlobalPauseButton(RectTransform parent)
        {
            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            GameObject btnObj = new GameObject(
                "GlobalPauseButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Outline),
                typeof(Shadow),
                typeof(Button));
            RectTransform rect = btnObj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-20f, -20f);
            rect.sizeDelta = new Vector2(60f, 60f);

            Image bg = btnObj.GetComponent<Image>();
            bg.color = Color.white;
            bg.raycastTarget = true;

            Outline border = btnObj.GetComponent<Outline>();
            border.effectColor = inkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = btnObj.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(5f, -6f);

            for (int i = 0; i < 2; i++)
            {
                GameObject bar = new GameObject("Bar_" + i, typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(rect, false);
                RectTransform barRect = bar.GetComponent<RectTransform>();
                barRect.anchorMin = new Vector2(0.5f, 0.5f);
                barRect.anchorMax = new Vector2(0.5f, 0.5f);
                barRect.pivot = new Vector2(0.5f, 0.5f);
                barRect.anchoredPosition = new Vector2(i == 0 ? -7.5f : 7.5f, 0f);
                barRect.sizeDelta = new Vector2(7.5f, 27.5f);
                Image barImg = bar.GetComponent<Image>();
                barImg.color = inkBlack;
                barImg.raycastTarget = false;
            }

            Button btn = btnObj.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            return btn;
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

            Transform parent = transform.Find("BakedOverlays");
            if (parent == null)
            {
                parent = transform;
            }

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

            if (cardBand != null && !autoDegraded)
            {
                cardBand.UserScale = GameSettings.CardScale;
                cardBand.ApplyScreenLayout();
            }

            if (boardGameplay == null)
            {
                return;
            }

            boardGameplay.SetCameraFollow(GameSettings.CameraFollow);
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
        /// S2 自动降档：连续 3 秒平均帧率低于 35 就把卡槽收到 80%，
        /// 每个进程只降一次（降了之后不再尝试恢复，避免在临界帧率上来回抖）。
        /// </summary>
        private void TickAutoQuality()
        {
            if (!Application.isPlaying || autoDegraded)
            {
                return;
            }

            GameSettings.EnsureLoaded();
            if (!GameSettings.AutoQuality)
            {
                qualityFrames = 0;
                qualityElapsed = 0f;
                return;
            }

            qualityFrames++;
            qualityElapsed += Time.unscaledDeltaTime;
            if (qualityElapsed < 3f)
            {
                return;
            }

            float fps = qualityFrames / qualityElapsed;
            qualityFrames = 0;
            qualityElapsed = 0f;
            if (fps >= 35f)
            {
                return;
            }

            autoDegraded = true;
            Debug.Log("[Board] 自动降档：平均 " + Mathf.RoundToInt(fps) + " FPS → 卡槽 80%。");

            if (cardBand != null)
            {
                cardBand.UserScale = 0.8f;
                cardBand.ApplyScreenLayout();
            }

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

            if (pauseOverlay.transform.parent != transform)
            {
                pauseOverlay.transform.SetParent(transform, true);
            }
            pauseOverlay.transform.SetAsLastSibling();
            if (boardGameplay != null)
            {
                pauseOverlay.SetSeed(boardGameplay.ActiveSeed, boardGameplay.UsesFixedSeed);
            }

            Time.timeScale = 0f;
            pauseOverlay.Show();
        }

        /// <summary>
        /// 把内核新产生的事件逐条翻译成播报。第一次调用只记游标不回溯历史，
        /// 之后每次把游标之后的 GameEvent 全部入队（由 BoardEventFeed 串行播放）。
        /// </summary>
        public void PumpEvents(MatchController match)
        {
            if (match == null || eventFeed == null)
            {
                return;
            }

            System.Collections.Generic.IReadOnlyList<GameEvent> history = match.Events.History;
            if (eventCursor < 0 || eventCursor > history.Count)
            {
                eventCursor = history.Count;
                return;
            }

            for (int i = eventCursor; i < history.Count; i++)
            {
                GameEvent gameEvent = history[i];
                string text = BoardEventText.Describe(gameEvent, match);
                if (text == null)
                {
                    continue;
                }

                eventFeed.Enqueue(text, BoardEventFeed.ColorOf(gameEvent));
            }

            eventCursor = history.Count;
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
                fieldInfo.Refresh(state, mapName, humanPlayerId);
            }

            if (tileTooltip != null)
            {
                if (boardGameplay == null)
                {
                    boardGameplay = FindObjectOfType<BoardGameplayController>();
                }

                tileTooltip.Bind(boardGameplay);
            }

            if (roundBanner != null && state.RoundNumber != bannerRound)
            {
                bannerRound = state.RoundNumber;
                roundBanner.Show(
                    state.RoundNumber,
                    "每 " + MatchController.GlobalGrantInterval + " 轮：全员 +" +
                    MatchController.GlobalShardGrant + " 碎片");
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
            if (cornerPanels == null)
            {
                return;
            }

            if (humanPlayerId < 0 && boardGameplay != null && boardGameplay.HumanPlayer != null)
            {
                humanPlayerId = boardGameplay.HumanPlayer.Id;
            }

            if (cornerPanels != null && cornerPanels.gameObject.activeSelf)
            {
                cornerPanels.Refresh(state, humanPlayerId);
                if (cardBand != null)
                {
                    cornerPanels.ApplyBandTop(cardBand.CurrentBandHeight);
                }
            }
            TopLeftPlayerCardView topLeftCard = GetComponentInChildren<TopLeftPlayerCardView>(true);
            if (topLeftCard != null)
            {
                topLeftCard.Refresh(state.CurrentPlayer);
            }
            standeeClickPopup?.RefreshIfOpen(state);

            if (dossier != null && dossier.IsOpen)
            {
                MatchPlayerState shown = state.Players.FirstOrDefault(
                    player => player.Id == dossierPlayerId);
                if (shown != null)
                {
                    dossier.Show(shown);
                }
            }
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
            dossier.Show(player);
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

            rewardChoiceHandler = onChosen;
            rewardView.Title.text = string.Concat(
                "奖励 · 玩家 ",
                (player.Id + 1).ToString(),
                " · 选一张");
            rewardView.Subtitle.text = string.Concat(
                "免费获得 · 背包 ",
                player.BagCardWidth.ToString(),
                "/",
                LoadoutRules.BagCapacity.ToString(),
                "c · 装不下的牌会置灰（R-TILE-006、R-ECO-006）");

            for (int index = 0; index < rewardView.Buttons.Length; index++)
            {
                bool visible = index < choices.Count;
                rewardView.Buttons[index].gameObject.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                CardDefinition definition = choices[index];
                bool fits = LoadoutRules.FitsInBag(player.BagCardWidth, definition.SlotSize);
                rewardView.Names[index].text = definition.DisplayName;
                rewardView.Metas[index].text = fits
                    ? CardText.Meta(definition)
                    : string.Concat(
                        CardText.Meta(definition),
                        "  ·  装不下（需要 ",
                        definition.SlotSize.ToString(),
                        "c）");
                rewardView.Details[index].text = CardText.Description(definition);
                rewardView.Buttons[index].interactable = fits;
                BindHover(rewardView.Buttons[index].gameObject, definition);
            }

            rewardView.Overlay.SetActive(true);
            FitModalAboveCardBand(rewardView.Overlay);
            rewardView.Overlay.transform.SetAsLastSibling();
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

            shownEvent = session;
            eventChoiceHandler = onChosen;

            MatchEventDefinition definition = session.Definition;
            eventView.Title.text = definition.Title;
            eventView.Subtitle.text = string.Concat(
                definition.Description,
                "  ·  碎片 ",
                player.Shards.ToString(),
                "  ·  背包 ",
                player.BagCardWidth.ToString(),
                "/",
                LoadoutRules.BagCapacity.ToString(),
                "c");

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
                bool fits = LoadoutRules.FitsInBag(player.BagCardWidth, option.CardWidth);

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
                eventView.Costs[index].color = affordable
                    ? new Color(0.92f, 0.69f, 0.27f, 1f)
                    : new Color(0.86f, 0.44f, 0.40f, 1f);

                if (option.CardWidth > 0 && !fits)
                {
                    eventView.Metas[index].text = string.Concat(
                        option.Description,
                        "  ·  背包装不下（需要 ",
                        option.CardWidth.ToString(),
                        "c）");
                }

                eventView.Buttons[index].interactable = affordable && fits;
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
        }

        /// <summary>选项 -1 表示「走开」。</summary>
        private void OnEventOptionChosen(int index)
        {
            Action<int> handler = eventChoiceHandler;
            if (handler == null)
            {
                return;
            }

            eventChoiceHandler = null;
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
                        "c 牌（不重复）");
                case EventEffectType.GainCard:
                    return "获得一张事件限定牌";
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
                        "获得「凶器」，开启 ",
                        option.Rounds.ToString(),
                        " 回合杀戮时间");
                case EventEffectType.LoseWinGainShards:
                    return string.Concat(
                        "失去 ",
                        option.WinsCost.ToString(),
                        " 胜场，获得 ",
                        option.Amount.ToString(),
                        " 碎片");
                case EventEffectType.GainSpecificCards:
                    return "获得生化病毒与母体";
                case EventEffectType.LoseShardsByLevel:
                    return "失去当前等级 ×10 碎片";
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

            CardTooltipHost.Hide();
        }

        private Font HudFont =>
            diceResult != null ? diceResult.font : null;

        /// <summary>给商店/奖励的整行挂上悬停详情（复用同一块画布上的工具提示）。</summary>
        private void BindHover(GameObject row, CardDefinition definition)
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
            hover.Bind(definition, CardTooltipHost.CanvasRect(transform), HudFont, false);
        }

        private void RenderShop(MatchPlayerState player, ShopSession shop)
        {
            shopView.Title.text = string.Concat(
                "商店 · 玩家 ",
                (player.Id + 1).ToString(),
                " · 停留结算");
            shopView.Subtitle.text = string.Concat(
                "持有 ",
                player.Shards.ToString(),
                " 碎片 · 背包 ",
                player.BagCardWidth.ToString(),
                "/",
                LoadoutRules.BagCapacity.ToString(),
                "c · 价格 1c=2 / 2c=4 / 3c=8 碎片 · 每次停留刷新一次（§2.5）");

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
                bool fits = LoadoutRules.FitsInBag(player.BagCardWidth, definition.SlotSize);
                bool canPay = player.Shards >= offer.Price;
                bool purchasable = offer.IsAvailable && fits && canPay;

                shopView.Names[index].text = definition.DisplayName;
                shopView.Details[index].text = CardText.Description(definition);

                string meta = CardText.Meta(definition);
                if (offer.IsAvailable && !fits)
                {
                    meta = string.Concat(
                        meta,
                        "  ·  背包装不下（需要 ",
                        definition.SlotSize.ToString(),
                        "c）");
                }
                else if (offer.IsAvailable && !canPay)
                {
                    meta = string.Concat(meta, "  ·  碎片不足");
                }

                shopView.Metas[index].text = meta;
                shopView.Prices[index].text = offer.IsAvailable
                    ? string.Concat(offer.Price.ToString(), " 碎片")
                    : "已买下";
                shopView.Prices[index].color = purchasable
                    ? new Color(0.92f, 0.69f, 0.27f, 1f)
                    : new Color(0.6f, 0.58f, 0.54f, 1f);
                shopView.Buttons[index].interactable = purchasable;
                BindHover(shopView.Buttons[index].gameObject, definition);
            }

            bool canReroll = !shop.RerollUsed &&
                player.Shards >= MatchController.ShopRerollCost;
            shopView.RerollButton.interactable = canReroll;
            shopView.RerollLabel.text = string.Concat(
                "重掷 · ",
                MatchController.ShopRerollCost.ToString(),
                " 碎片");
            shopView.RerollHint.text = shop.RerollUsed
                ? "本次停留已经重掷过（R-ECO-004）"
                : "每次停留只能重掷 1 次";
        }

        private void OnShopBuy(int offerIndex)
        {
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
            rewardChoiceHandler = null;
            handler?.Invoke(index);
        }

        private static string FormatStats(MatchPlayerState player)
        {
            return
                $"Lv.{player.Level}  ·  装配 {player.BattleCardWidth}c  ·  " +
                $"碎片 {player.Shards}  ·  胜场 {player.Wins}";
        }

        private static string FormatLoadout(MatchPlayerState player)
        {
            if (player.BattleCards.Count == 0)
            {
                return "当前没有装配战斗卡牌";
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
