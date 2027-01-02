using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 棋盘层常驻双排卡槽带（`棋盘层双栏卡槽UI与拖拽交互规格.md` §2–§5）。
    /// 上排背包 10c、下排战斗栏 4/6/8/10c，按格位宽度排版；
    /// 拖到另一排 = 跨区移动，拖到同排插入位 = 重排，拖进出售区 = 立即出售。
    /// 所有落点都只是"提议"，真正生效的是 <see cref="MoveCardCommand"/> / <see cref="SellCardCommand"/>。
    /// 带高占画布下半部分，卡牌尺寸随带高等比放大。
    /// </summary>
    public sealed class CardBandController
    {
        public const float BaseBandWidth = 1180f;
        public const float BaseBandHeight = 292f;
        public const int BaseSlotWidth = 100;
        public const int BaseCardHeight = 135;
        public const float BaseSlotGap = 0f;

        private const float MaxScale = 2.2f;
        private const int HandleHeight = 22;
        private const float CombatBandWidth = 1004f;
        private const float CombatSellWidth = 88f;
        private const float CombatRevealDuration = 0.30f;
        private const float IntroSlideDuration = 0.46f;
        private const float IntroSlideOffscreenPad = 48f;
        private const float SelectionDimAlpha = 0.46f;

        private enum IntroSlideState
        {
            None = 0,
            Pending = 1,
            Playing = 2,
            Completed = 3
        }

        private struct CardVisualSnapshot
        {
            public Vector3 CenterWorld;
            public float Scale;
            public Vector3 Angles;
            public bool InBattle;
        }

        private struct CardDisplacementPreview
        {
            public int CardUid;
            public bool TargetInBattle;
            public int TargetColumn;
        }

        private static readonly Color BagColor = new Color(0.92f, 0.94f, 0.96f, 1f);
        private static readonly Color BattleColor = new Color(0.98f, 0.97f, 0.93f, 1f);
        private static readonly Color Brass = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TextColor = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color MutedColor = new Color(0.38f, 0.42f, 0.48f, 1f);
        private static readonly Color SellColor = new Color(0.88f, 0.76f, 0.76f, 1f);
        private static readonly Color SellHotColor = new Color(0.80f, 0.24f, 0.22f, 0.96f);

        private readonly BoardGameplayController gameplay;
        private readonly CardBandSceneView sceneView;
        private readonly RectTransform root;
        private readonly RectTransform bagRow;
        private readonly RectTransform battleRow;
        private readonly RectTransform sellZone;
        private readonly Image sellImage;
        private readonly Text sellLabel;
        private readonly RectTransform sellZoneLeft;
        private readonly Image sellImageLeft;
        private readonly Text sellLabelLeft;
        private readonly Text bagLabel;
        private readonly Text battleLabel;
        private readonly Text battleCapacityLabel;
        private readonly Text handleLabel;
        private readonly Font font;

        private readonly List<GameObject> bagWidgets = new List<GameObject>();
        private readonly List<GameObject> battleWidgets = new List<GameObject>();
        private readonly List<GameObject> bagCells = new List<GameObject>();
        private readonly List<GameObject> battleCells = new List<GameObject>();

        private CardInstance dragging;
        private CardBandDragHandler draggingHandler;
        private bool pendingRefreshDuringDrag;
        private List<CardSlot> battleSlots = new List<CardSlot>();

        private List<CardSlot> bagSlots = new List<CardSlot>();

        private int battleCellCount = LoadoutRules.GetBattleCapacity(1);
        private bool collapsed;
        private float scale = 1f;
        private MatchPlayerState lastPlayer;
        private float expandedBandHeight = BaseBandHeight;
        private float animatedBandHeight = BaseBandHeight;
        private float targetBandHeight = BaseBandHeight;
        private bool isAnimatingDrawer;
        private Vector3 dragPointerOffset;
        private RectTransform slotDropHighlight;
        private RectTransform sourceSwapHighlight;
        private RectTransform floatingLayer;
        private RectTransform acquireFlightLayer;

        private readonly HashSet<int> inFlightAcquireUids = new HashSet<int>();
        private readonly Dictionary<int, string> prevAcquireSignatureLookup = new Dictionary<int, string>(20);
        private readonly Dictionary<int, Vector3> preRebuildCentersByUid = new Dictionary<int, Vector3>(20);
        private readonly Dictionary<int, CardTearSnapshot> preRebuildTearSnapshotsByUid = new Dictionary<int, CardTearSnapshot>(20);
        private readonly List<PendingAcquireFlightEntry> pendingAcquireEntries = new List<PendingAcquireFlightEntry>(4);
        private readonly List<PendingReplaceEntry> pendingReplaceEntries = new List<PendingReplaceEntry>(4);
        private readonly List<ActiveReplaceRecord> activeReplaceRecords = new List<ActiveReplaceRecord>(4);
        private readonly List<ActiveAcquireRecord> activeAcquireRecords = new List<ActiveAcquireRecord>(4);
        private readonly List<DeferredPostCombatReplace> deferredPostCombatReplaces = new List<DeferredPostCombatReplace>(4);
        private readonly List<DeferredPostCombatAcquire> deferredPostCombatAcquires = new List<DeferredPostCombatAcquire>(4);
        private readonly List<CardTearSnapshot> deferredPostCombatShreds = new List<CardTearSnapshot>(4);
        private readonly Dictionary<int, int> pendingAcquireSourceUidByNewUid = new Dictionary<int, int>(8);
        private readonly Dictionary<int, string> pendingConsumedReasonByUid = new Dictionary<int, string>(8);
        private readonly Dictionary<int, string> pendingTransformedFromIdByUid = new Dictionary<int, string>(8);
        private readonly HashSet<int> manuallySoldCardUids = new HashSet<int>();
        private int lastSyncedMatchEventIndex;
        private int lastManualSoldUid = -1;
        private Vector3 lastManualSoldWorldPos;
        private float lastManualSoldTime;
        private bool hasPendingAcquireOrigin;
        private Vector3 pendingAcquireOriginWorld;
        private float pendingAcquireOriginTime;
        private const float AcquireOriginMaxAgeSeconds = 2.5f;

        private struct PendingAcquireFlightEntry
        {
            public CardInstance Card;
            public bool InBattle;
            public int Column;
            public bool IsUpgrade;
        }

        private struct PendingReplaceEntry
        {
            public CardInstance Card;
            public CardDefinition OldDefinition;
            public bool InBattle;
            public int Column;
        }

        private struct ActiveReplaceRecord
        {
            public CardReplaceEffect Effect;
            public int Uid;
            public CardDefinition OldDefinition;
            public CardDefinition NewDefinition;
            public bool InBattle;
            public int Column;
        }

        private struct ActiveAcquireRecord
        {
            public CardAcquireFlight Flight;
            public int Uid;
            public Vector3 OriginWorld;
            public int SourceCardUid;
            public bool IsUpgrade;
            public int SpawnFrame;
        }

        private struct DeferredPostCombatReplace
        {
            public int Uid;
            public CardDefinition OldDefinition;
            public CardDefinition NewDefinition;
        }

        private struct DeferredPostCombatAcquire
        {
            public int Uid;
            public Vector3 OriginWorld;
            public int SourceCardUid;
            public bool IsUpgrade;
        }

        private IntroSlideState introSlideState = IntroSlideState.None;
        private float introSlideElapsed;
        private int introPendingFrames;
        private float introOffsetY;

        private sealed class BattleExpandAnimationState
        {
            public GameObject OverlayRoot;
            public GameObject StaticTrack;
            public GameObject StaticLeftWing;
            public GameObject StaticRightWing;
            public RectTransform ExpandingTrackRect;
            public RectTransform DividersContainerRect;
            public RectTransform LeftBeamRect;
            public RectTransform RightBeamRect;
            public Image LeftBeamCore;
            public Image LeftBeamGlow;
            public Image RightBeamCore;
            public Image RightBeamGlow;
            public Image LeftRevealGlow;
            public Image RightRevealGlow;
            public float OldLeftX;
            public float NewLeftX;
            public float OldRightX;
            public float NewRightX;
            public float RowHeight;
            public bool ExpandsLeft;
            public bool ExpandsRight;
            public float Elapsed;
        }

        private const float BattleExpandSparkDuration = 0.06f;
        private const float BattleExpandPushDuration = 0.52f;
        private const float BattleExpandTotalDuration = BattleExpandSparkDuration + BattleExpandPushDuration;
        private BattleExpandAnimationState battleExpandAnim;
        private int pendingExpandFromCapacity = -1;
        private GameObject liveBattleTrack;
        private GameObject liveBattleLeftWing;
        private GameObject liveBattleRightWing;

        private readonly Dictionary<int, CardBandCardMotion> motionsByUid = new Dictionary<int, CardBandCardMotion>(20);
        private readonly List<CardBandCardMotion> allMotions = new List<CardBandCardMotion>(20);
        private readonly Dictionary<int, CardVisualSnapshot> pendingFlipSnapshots = new Dictionary<int, CardVisualSnapshot>(20);
        private readonly List<CardDisplacementPreview> activeDisplacements = new List<CardDisplacementPreview>(6);
        private readonly HashSet<int> displacedCardUids = new HashSet<int>();
        private readonly HashSet<int> nextDisplacedCardUids = new HashSet<int>();

        private int selectedCardUid = -1;
        private bool suppressingTooltipHiddenEvent;
        private bool dragOriginInBattle;
        private int dragOriginColumn = -1;
        private Vector3 dragCenterOffsetWorld;
        private int activeFlyBackCount;
        private bool hadRenderSignatureBeforeDrag;

        private struct SlotSignature
        {
            public int Uid;
            public int Column;
            public string DefinitionId;
            public int Value;
            public int PermanentDiceModifier;
            public int PermanentDiceCountBonus;
            public int PermanentHealingModifier;
        }

        private bool isCombatMode;
        private bool isPrepAdjustmentLocked;
        private float combatRevealT;
        private CombatHealthBarStrip combatHealthBar;
        private readonly List<CombatCardRuntime> selfCombatCards = new List<CombatCardRuntime>();
        private IReadOnlyList<CardSlot> combatOverrideSlots;
        private int combatOverrideLevel = 1;
        private int combatOverrideWins;
        private int combatOwnerRegeneration;
        private bool sellZonesDetached;

        private bool hasRenderSignature;
        private bool dragDetachedWidget;
        private bool renderedPlayerNull;
        private int renderedPlayerId;
        private int renderedLevel;
        private int renderedWins;
        private int renderedBattleWidth;
        private int renderedBagWidth;
        private int renderedScaleMilli;
        private int renderedBagRowWidthMilli;
        private int renderedBattleRowWidthMilli;
        private int presentationRevision;
        private int renderedPresentationRevision;
        private readonly List<SlotSignature> renderedBagSlots = new List<SlotSignature>(10);
        private readonly List<SlotSignature> renderedBattleSlots = new List<SlotSignature>(10);

        public bool IsCombatLocked => isCombatMode || combatRevealT > 0.001f;
        public bool IsCardAdjustmentLocked => IsCombatLocked || isPrepAdjustmentLocked;
        public bool IsAnyCardDragging => dragging != null;
        public bool IsIntroBlockingInput =>
            introSlideState == IntroSlideState.Pending ||
            (introSlideState == IntroSlideState.Playing && introSlideElapsed < IntroSlideDuration * 0.65f);

        internal void RefreshFromPresentationChange()
        {
            presentationRevision++;
            hasRenderSignature = false;
            if (root != null && !isCombatMode && lastPlayer != null && dragging == null)
            {
                Refresh(lastPlayer);
            }
        }

        public void PrepareForAvgTransition()
        {
            ClearSelection(hideTooltip: true, immediate: true);
            CompleteIntroSlideImmediate();
        }

        internal void OnTooltipHostHidden()
        {
            if (suppressingTooltipHiddenEvent)
            {
                return;
            }

            ClearSelection(hideTooltip: false, immediate: false);
        }

        public void ClearSelection(bool hideTooltip = true, bool immediate = false)
        {
            if (selectedCardUid > 0)
            {
                if (motionsByUid.TryGetValue(selectedCardUid, out CardBandCardMotion selectedMotion) &&
                    selectedMotion != null)
                {
                    selectedMotion.ExitSelected(immediate);
                }

                selectedCardUid = -1;
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion == null)
                {
                    continue;
                }

                if (immediate)
                {
                    motion.ClearDimImmediate();
                }
                else
                {
                    motion.SetDimmed(false);
                }
            }

            if (hideTooltip)
            {
                suppressingTooltipHiddenEvent = true;
                if (immediate)
                {
                    CardTooltipHost.Hide();
                }
                else
                {
                    CardTooltipHost.HideAnimated();
                }

                suppressingTooltipHiddenEvent = false;
            }
        }

        public void SetPrepAdjustmentLocked(bool locked)
        {
            if (isPrepAdjustmentLocked == locked)
            {
                return;
            }

            isPrepAdjustmentLocked = locked;
            if (locked)
            {
                ClearSelection(hideTooltip: true, immediate: true);
                CardHoverLift.ReleaseAll();
                if (dragging != null || dragDetachedWidget || activeFlyBackCount > 0)
                {
                    CancelActiveDrag();
                }
            }
        }

        public bool IsDragging(CardBandDragHandler handler)
        {
            return handler != null && draggingHandler == handler;
        }

        public void CancelActiveDrag()
        {
            HideSlotDropHighlight();
            ClearPreviewDisplacements(immediate: true);
            if (draggingHandler != null)
            {
                draggingHandler.ResetAfterCancelledDrag();
                CardBandCardMotion dragMotion = draggingHandler.GetComponent<CardBandCardMotion>();
                dragMotion?.SnapToHomeImmediate();
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion != null && motion.IsFlyingBack)
                {
                    motion.SnapToHomeImmediate();
                }
            }

            activeFlyBackCount = 0;
            UpdateSellZoneVisual(sellImage, sellLabel, false, true);
            UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, false, true);
            dragging = null;
            draggingHandler = null;
            pendingRefreshDuringDrag = false;
            if (!isCombatMode && lastPlayer != null)
            {
                Refresh(lastPlayer);
            }
        }

        public CombatHealthBarStrip CombatHealthBar => combatHealthBar;
        public List<CombatCardRuntime> CombatCards => selfCombatCards;

        /// <summary>
        /// 指针已经抬起但 EndDrag 没送达（被弹窗/焦点切换吃掉）时兜底取消拖拽，
        /// 避免卡槽带永久停留在拖拽态、后续吸附全部失效。
        /// </summary>
        internal void TickDragSafety()
        {
            if (dragging == null)
            {
                return;
            }

            if (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0) || Input.touchCount > 0)
            {
                return;
            }

            CancelActiveDrag();
        }

        private CardBandController(BoardGameplayController gameplay, RectTransform root, Font font)
        {
            this.gameplay = gameplay;
            this.root = root;
            this.font = font;

            GameObject handleObject = BoardHudOverlayFactory.CreateBar(
                root,
                "Handle",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -HandleHeight),
                Vector2.zero,
                new Color(0.06f, 0.09f, 0.10f, 0.99f));
            handleLabel = BoardHudOverlayFactory.CreateText(
                handleObject.transform,
                "Label",
                "▾ 卡槽",
                font,
                16,
                FontStyle.Bold,
                new Vector2(18f, -2f),
                new Vector2(220f, 26f),
                TextAnchor.MiddleLeft);
            handleLabel.color = Brass;
            Image handleHit = handleObject.GetComponent<Image>();
            handleHit.raycastTarget = true;
            Button handleButton = handleObject.AddComponent<Button>();
            handleButton.transition = Selectable.Transition.None;
            handleButton.onClick.AddListener(ToggleCollapsed);

            bagLabel = CreateRowLabel(root, "预备栏");
            battleLabel = CreateRowLabel(root, "装配栏");
            battleCapacityLabel = CreateRowCaption(root, "能力");
            bagRow = CreateRow(root, "Bag");
            battleRow = CreateRow(root, "Battle");

            GameObject sellObject = BoardHudOverlayFactory.CreateBar(
                root,
                "SellZone",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-104f, -114f),
                new Vector2(-24f, -34f),
                SellColor);
            sellZone = sellObject.GetComponent<RectTransform>();
            sellImage = sellObject.GetComponent<Image>();
            sellLabel = BoardHudOverlayFactory.CreateText(
                sellObject.transform,
                "Label",
                "出售",
                font,
                15,
                FontStyle.Bold,
                new Vector2(0f, -26f),
                new Vector2(80f, 22f),
                TextAnchor.MiddleCenter);
            sellLabel.color = MutedColor;

            InitializeIntroSlide();
            root.gameObject.AddComponent<CardBandLayoutDriver>().Bind(this);
        }

        private CardBandController(
            BoardGameplayController gameplay,
            CardBandSceneView sceneView)
        {
            this.gameplay = gameplay;
            this.sceneView = sceneView;
            root = sceneView.BandRoot;
            bagRow = sceneView.BagRow;
            battleRow = sceneView.BattleRow;
            sellZone = sceneView.SellZone;
            sellImage = sceneView.SellImage;
            sellLabel = sceneView.SellLabel;
            sceneView.ApplyArknightsStyle();
            sellZoneLeft = sceneView.SellZoneLeft;
            sellImageLeft = sceneView.SellImageLeft;
            sellLabelLeft = sceneView.SellLabelLeft;
            bagLabel = sceneView.BagLabel;
            battleLabel = sceneView.BattleLabel;
            battleCapacityLabel = sceneView.BattleCapacityLabel;
            handleLabel = sceneView.HandleLabel;
            font = BoardHudOverlayFactory.CreateFont();
            if (sellLabel != null) sellLabel.font = font;
            if (sellLabelLeft != null) sellLabelLeft.font = font;

            Button handleButton = handleLabel.GetComponentInParent<Button>();
            if (handleButton != null)
            {
                handleButton.onClick.RemoveAllListeners();
                handleButton.onClick.AddListener(ToggleCollapsed);
            }

            Button topBarButton = root.Find("Handle")?.GetComponent<Button>();
            if (topBarButton != null && topBarButton != handleButton)
            {
                topBarButton.onClick.RemoveAllListeners();
                topBarButton.onClick.AddListener(ToggleCollapsed);
            }

            CardBandLayoutDriver driver = root.GetComponent<CardBandLayoutDriver>();
            if (driver == null)
            {
                driver = root.gameObject.AddComponent<CardBandLayoutDriver>();
            }

            InitializeIntroSlide();
            driver.Bind(this);
        }

        private void InitializeIntroSlide()
        {
            if (!Application.isPlaying)
            {
                introSlideState = IntroSlideState.Completed;
                introOffsetY = 0f;
                return;
            }

            introSlideState = IntroSlideState.Pending;
            introSlideElapsed = 0f;
            introPendingFrames = 0;
            introOffsetY = -(BaseBandHeight + IntroSlideOffscreenPad);
        }

        public void SyncFloatingLayerOrder()
        {
            EnsureFloatingLayer();
        }

        public void SyncAcquireFlightLayerOrder()
        {
            if (acquireFlightLayer != null)
            {
                EnsureAcquireFlightLayer();
            }
        }

        public void MarkAcquireOrigin(RectTransform sourceRect)
        {
            if (sourceRect != null)
            {
                pendingAcquireOriginWorld = sourceRect.TransformPoint(sourceRect.rect.center);
                hasPendingAcquireOrigin = true;
                pendingAcquireOriginTime = Time.unscaledTime;
                return;
            }

            MarkAcquireOriginScreen(Input.mousePosition);
        }

        public void MarkAcquireOriginScreen(Vector2 screenPosition)
        {
            RectTransform layer = EnsureAcquireFlightLayer();
            if (layer != null &&
                RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    layer,
                    screenPosition,
                    CameraFor(),
                    out Vector3 worldPos))
            {
                pendingAcquireOriginWorld = worldPos;
                hasPendingAcquireOrigin = true;
                pendingAcquireOriginTime = Time.unscaledTime;
            }
        }

        private RectTransform EnsureAcquireFlightLayer()
        {
            RectTransform canvasRoot = CardTooltipHost.CanvasRect(root);
            Transform parent = canvasRoot != null ? (Transform)canvasRoot : (root != null ? root.parent : null);
            if (parent == null)
            {
                return null;
            }

            if (acquireFlightLayer == null)
            {
                Transform existing = parent.Find("CardAcquireFlightLayer");
                if (existing is RectTransform existingRect)
                {
                    acquireFlightLayer = existingRect;
                }
                else
                {
                    GameObject layerObj = new GameObject("CardAcquireFlightLayer", typeof(RectTransform));
                    acquireFlightLayer = layerObj.GetComponent<RectTransform>();
                    acquireFlightLayer.SetParent(parent, false);
                    acquireFlightLayer.anchorMin = Vector2.zero;
                    acquireFlightLayer.anchorMax = Vector2.one;
                    acquireFlightLayer.pivot = new Vector2(0.5f, 0.5f);
                    acquireFlightLayer.offsetMin = Vector2.zero;
                    acquireFlightLayer.offsetMax = Vector2.zero;
                }
            }

            if (acquireFlightLayer.parent != parent)
            {
                acquireFlightLayer.SetParent(parent, false);
            }

            acquireFlightLayer.SetAsLastSibling();
            return acquireFlightLayer;
        }

        private RectTransform ResolveDrawerHandleTabRect()
        {
            if (root == null)
            {
                return null;
            }

            Transform tab = root.Find("Handle/DrawerHandleTab");
            if (tab is RectTransform tabRect)
            {
                return tabRect;
            }

            Transform handle = root.Find("Handle");
            return handle is RectTransform handleRect ? handleRect : root;
        }

        private Vector3 ResolveAcquireOriginWorld(RectTransform layer)
        {
            if (hasPendingAcquireOrigin &&
                Time.unscaledTime - pendingAcquireOriginTime <= AcquireOriginMaxAgeSeconds)
            {
                return pendingAcquireOriginWorld;
            }

            if (layer != null)
            {
                return layer.TransformPoint(new Vector3(0f, 80f, 0f));
            }

            return root != null ? root.position : Vector3.zero;
        }

        public void SyncBoardCardEvents(IReadOnlyList<GameEvent> history, int playerId)
        {
            if (history == null)
            {
                return;
            }

            if (history.Count < lastSyncedMatchEventIndex)
            {
                lastSyncedMatchEventIndex = 0;
                pendingAcquireSourceUidByNewUid.Clear();
                pendingConsumedReasonByUid.Clear();
                pendingTransformedFromIdByUid.Clear();
                manuallySoldCardUids.Clear();
                deferredPostCombatReplaces.Clear();
                deferredPostCombatAcquires.Clear();
                deferredPostCombatShreds.Clear();
            }

            // 首帧首次绑定时直接对齐游标，避免把开局初始手牌当成动态生成/删牌
            if (!hasRenderSignature)
            {
                lastSyncedMatchEventIndex = history.Count;
                return;
            }

            for (int i = lastSyncedMatchEventIndex; i < history.Count; i++)
            {
                GameEvent evt = history[i];
                if (evt is CardAddedEvent added && added.PlayerId == playerId)
                {
                    if (added.SourceCardUid > 0)
                    {
                        pendingAcquireSourceUidByNewUid[added.CardUid] = added.SourceCardUid;
                    }
                }
                else if (evt is CardUpgradedEvent upgraded && upgraded.PlayerId == playerId)
                {
                    if (upgraded.SourceCardUid > 0)
                    {
                        pendingAcquireSourceUidByNewUid[upgraded.CardUid] = upgraded.SourceCardUid;
                    }
                }
                else if (evt is CardConsumedEvent consumed && consumed.PlayerId == playerId)
                {
                    pendingConsumedReasonByUid[consumed.CardUid] = consumed.Reason ?? string.Empty;
                }
                else if (evt is CardTransformedEvent transformed && transformed.PlayerId == playerId)
                {
                    pendingTransformedFromIdByUid[transformed.CardUid] = transformed.FromCardId ?? string.Empty;
                }
            }

            lastSyncedMatchEventIndex = history.Count;
        }

        private void CleanupActiveAcquireFlights()
        {
            inFlightAcquireUids.Clear();
            activeReplaceRecords.Clear();
            activeAcquireRecords.Clear();
            if (acquireFlightLayer != null)
            {
                CardAcquireFlight[] flights = acquireFlightLayer.GetComponentsInChildren<CardAcquireFlight>(true);
                for (int index = 0; index < flights.Length; index++)
                {
                    if (flights[index] != null)
                    {
                        Object.Destroy(flights[index].gameObject);
                    }
                }

                CardReplaceEffect[] replaces = acquireFlightLayer.GetComponentsInChildren<CardReplaceEffect>(true);
                for (int index = 0; index < replaces.Length; index++)
                {
                    if (replaces[index] != null)
                    {
                        Object.Destroy(replaces[index].gameObject);
                    }
                }
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                allMotions[index]?.SetAcquireHidden(false);
            }
        }

        private void CleanupActiveTearPlaybacks()
        {
            if (floatingLayer == null)
            {
                return;
            }

            CardTearPlayback[] playbacks = floatingLayer.GetComponentsInChildren<CardTearPlayback>(true);
            for (int index = 0; index < playbacks.Length; index++)
            {
                if (playbacks[index] != null)
                {
                    Object.Destroy(playbacks[index].gameObject);
                }
            }
        }

        private RectTransform EnsureFloatingLayer()
        {
            if (root == null || root.parent == null)
            {
                return null;
            }

            if (floatingLayer == null)
            {
                Transform existing = root.parent.Find("CardBandFloatingLayer");
                if (existing is RectTransform existingRect)
                {
                    floatingLayer = existingRect;
                }
                else
                {
                    GameObject layerObj = new GameObject("CardBandFloatingLayer", typeof(RectTransform));
                    floatingLayer = layerObj.GetComponent<RectTransform>();
                    floatingLayer.SetParent(root.parent, false);
                    floatingLayer.anchorMin = Vector2.zero;
                    floatingLayer.anchorMax = Vector2.one;
                    floatingLayer.pivot = new Vector2(0.5f, 0.5f);
                    floatingLayer.offsetMin = Vector2.zero;
                    floatingLayer.offsetMax = Vector2.zero;
                }
            }

            if (floatingLayer.parent != root.parent)
            {
                floatingLayer.SetParent(root.parent, false);
            }

            // SetSiblingIndex 在 currentIdx < rootIdx 时会先移出自己导致 root 前移 1 位，
            // 因此目标索引需按前后位置精确计算，确保始终紧贴 CardBand 正上方、绝不被顶部黑条 Handle 覆盖。
            int rootIdx = root.GetSiblingIndex();
            int currentIdx = floatingLayer.GetSiblingIndex();
            int targetIdx = currentIdx < rootIdx ? rootIdx : rootIdx + 1;
            int clampedTarget = Mathf.Clamp(targetIdx, 0, root.parent.childCount - 1);
            if (currentIdx != clampedTarget)
            {
                floatingLayer.SetSiblingIndex(clampedTarget);
            }

            return floatingLayer;
        }

        internal void CompleteIntroSlideImmediate()
        {
            if (introSlideState == IntroSlideState.Completed || introSlideState == IntroSlideState.None)
            {
                return;
            }

            introSlideState = IntroSlideState.Completed;
            introOffsetY = 0f;
            if (!IsCombatLocked && root != null)
            {
                SetBandHeight(animatedBandHeight);
                PlaceDiceButton(animatedBandHeight);
            }
        }

        internal void TickIntroSlideAnimation()
        {
            if (!Application.isPlaying ||
                introSlideState == IntroSlideState.None ||
                introSlideState == IntroSlideState.Completed)
            {
                return;
            }

            if (IsCombatLocked)
            {
                CompleteIntroSlideImmediate();
                return;
            }

            if (introSlideState == IntroSlideState.Pending)
            {
                if (ProjectArtOfAll.UI.SceneTransitionOverlay.IsActive ||
                    ProjectArtOfAll.AVG.AvgStoryPlayer.IsAnyPlaying)
                {
                    return;
                }

                introPendingFrames++;
                if (introPendingFrames < 2)
                {
                    return;
                }

                introSlideState = IntroSlideState.Playing;
                introSlideElapsed = 0f;
            }

            if (introSlideState == IntroSlideState.Playing)
            {
                introSlideElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(introSlideElapsed / IntroSlideDuration);
                float inv = 1f - t;
                float eased = 1f - inv * inv * inv;
                float hiddenY = -(expandedBandHeight + IntroSlideOffscreenPad);
                introOffsetY = Mathf.Lerp(hiddenY, 0f, eased);
                SetBandHeight(animatedBandHeight);
                PlaceDiceButton(Mathf.Max(0f, animatedBandHeight + introOffsetY));

                if (t >= 1f)
                {
                    introOffsetY = 0f;
                    introSlideState = IntroSlideState.Completed;
                    SetBandHeight(animatedBandHeight);
                    PlaceDiceButton(animatedBandHeight);
                }
            }
        }

        internal void TickCardMotions()
        {
            if (!Application.isPlaying || isCombatMode || allMotions.Count == 0)
            {
                return;
            }

            bool anyFloating = false;
            float dt = Time.unscaledDeltaTime;
            Vector2 mousePos = Input.mousePosition;
            Camera cam = CameraFor();
            for (int index = allMotions.Count - 1; index >= 0; index--)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion == null)
                {
                    allMotions.RemoveAt(index);
                    continue;
                }

                if (motion.IsFloating)
                {
                    anyFloating = true;
                }

                motion.Tick(dt, mousePos, cam);
            }

            if (anyFloating)
            {
                EnsureFloatingLayer();
            }
        }

        public static CardBandController Create(BoardGameplayController gameplay, RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject("CardBand", typeof(RectTransform), typeof(Image));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(1180f, BaseBandHeight);
            rect.anchoredPosition = new Vector2(0f, 0f);
            Image background = rootObject.GetComponent<Image>();
            background.color = new Color(0.03f, 0.05f, 0.06f, 0.94f);
            background.raycastTarget = false;
            return new CardBandController(gameplay, rect, font);
        }

        public static CardBandController Bind(
            BoardGameplayController gameplay,
            CardBandSceneView sceneView)
        {
            if (sceneView == null)
            {
                throw new System.ArgumentNullException(nameof(sceneView));
            }

            return new CardBandController(gameplay, sceneView);
        }

        /// <summary>掷骰子按钮：由 HUD 注进来，跟着带高一起挪到带上方右侧的空地。</summary>
        public RectTransform DiceButtonTarget { get; set; }

        /// <summary>带子当前高度。</summary>
        public float CurrentBandHeight => root.rect.height;

        /// <summary>设置面板里的「卡槽大小」，乘在自动算出的缩放上。</summary>
        public float UserScale { get; set; } = 1f;

        /// <summary>「展开卡组」按钮：由 HUD 注进来，挂到带子左侧外沿。</summary>
        public RectTransform HandleButtonTarget { get; set; }

        /// <summary>卡槽带固定使用与编辑器预览一致的基准尺寸（1180 × 272）。</summary>
        public void ApplyScreenLayout()
        {
            if (IsCombatLocked)
            {
                return;
            }

            float width = BaseBandWidth;
            float height = BaseBandHeight;
            scale = Mathf.Clamp(UserScale, 0.75f, 1.25f)
                * Mathf.Clamp((height - HandleHeight) * 0.5f / BaseCardHeight, 0.85f, MaxScale);

            Vector2 size = root.sizeDelta;
            size.x = width;
            root.sizeDelta = size;
            expandedBandHeight = height;
            targetBandHeight = collapsed ? 0f : height;

            if (!isAnimatingDrawer)
            {
                animatedBandHeight = targetBandHeight;
                SetBandHeight(animatedBandHeight);
            }

            LayoutRows(height);
            PlaceDiceButton(animatedBandHeight);
            if (lastPlayer != null)
            {
                Refresh(lastPlayer);
            }
        }

        private void PlaceDiceButton(float bandHeight)
        {
            if (DiceButtonTarget != null)
            {
                DiceButtonTarget.anchorMin = new Vector2(1f, 0f);
                DiceButtonTarget.anchorMax = new Vector2(1f, 0f);
                DiceButtonTarget.pivot = new Vector2(1f, 0f);
                DiceButtonTarget.anchoredPosition = new Vector2(-24f, 24f);
            }

            if (HandleButtonTarget == null)
            {
                return;
            }

            float bandWidth = root.sizeDelta.x;
            HandleButtonTarget.anchorMin = new Vector2(0.5f, 0f);
            HandleButtonTarget.anchorMax = new Vector2(0.5f, 0f);
            HandleButtonTarget.pivot = new Vector2(1f, 0.5f);
            HandleButtonTarget.sizeDelta = new Vector2(150f, 34f);
            HandleButtonTarget.anchoredPosition =
                new Vector2(-(bandWidth * 0.5f) - 8f, bandHeight * 0.55f);
        }

        private void SetBandHeight(float height)
        {
            RectTransform rect = root;
            float y = (introSlideState == IntroSlideState.Pending || introSlideState == IntroSlideState.Playing)
                ? introOffsetY
                : 0f;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
            sceneView?.SyncContinuousShadow();
        }

        private void LayoutRows(float bandHeight)
        {
            float top = HandleHeight;
            float rowHeight = (bandHeight - top) * 0.5f;
            // 直接使用目标宽高而非延迟一帧的 rect，避免首帧或退出战斗瞬间算出错误的槽位宽高比。
            float rowWidth = root.sizeDelta.x > 1f ? root.sizeDelta.x : BaseBandWidth;
            float sellWidth = Mathf.Round(rowWidth * (88f / 1180f));
            float innerWidth = Mathf.Max(160f, rowWidth - sellWidth * 2f);

            // 上排为手牌区（战斗栏），下排为背包，上下紧贴且左右紧贴撕毁块，撑满高度。
            float battleTop = top;
            float bagTop = battleTop + rowHeight;

            if (battleLabel != null) battleLabel.gameObject.SetActive(false);
            if (battleCapacityLabel != null) battleCapacityLabel.gameObject.SetActive(false);
            if (bagLabel != null) bagLabel.gameObject.SetActive(false);

            battleRow.anchoredPosition = new Vector2(sellWidth, -battleTop);
            battleRow.sizeDelta = new Vector2(-sellWidth * 2f, rowHeight);

            bagRow.anchoredPosition = new Vector2(sellWidth, -bagTop);
            bagRow.sizeDelta = new Vector2(-sellWidth * 2f, rowHeight);

            if (sellZoneLeft != null)
            {
                sellZoneLeft.anchorMin = new Vector2(0f, 0f);
                sellZoneLeft.anchorMax = new Vector2(0f, 1f);
                sellZoneLeft.pivot = new Vector2(0f, 0f);
                sellZoneLeft.offsetMin = new Vector2(0f, 0f);
                sellZoneLeft.offsetMax = new Vector2(sellWidth, -HandleHeight);
            }

            RectTransform sell = sellZone;
            sell.anchorMin = new Vector2(1f, 0f);
            sell.anchorMax = new Vector2(1f, 1f);
            sell.pivot = new Vector2(1f, 0f);
            sell.offsetMin = new Vector2(-sellWidth, 0f);
            sell.offsetMax = new Vector2(0f, -HandleHeight);
            if (sellLabel != null)
            {
                sellLabel.rectTransform.anchorMin = Vector2.zero;
                sellLabel.rectTransform.anchorMax = Vector2.one;
                sellLabel.rectTransform.offsetMin = Vector2.zero;
                sellLabel.rectTransform.offsetMax = Vector2.zero;
            }

            root.Find("Handle")?.SetAsLastSibling();
            layoutRowHeight = Mathf.Max(40f, rowHeight);
            slotWidth = CellWidthFor(innerWidth, 10);
        }

        private RectTransform CreateRow(RectTransform parent, string name)
        {
            GameObject rowObject = new GameObject(name, typeof(RectTransform));
            RectTransform row = rowObject.GetComponent<RectTransform>();
            row.SetParent(parent, false);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0f, 1f);
            row.sizeDelta = new Vector2(0f, BaseCardHeight);
            row.anchoredPosition = Vector2.zero;
            return row;
        }

        private Text CreateRowLabel(RectTransform parent, string label)
        {
            Text text = BoardHudOverlayFactory.CreateText(
                parent,
                "Label" + label,
                label,
                font,
                15,
                FontStyle.Bold,
                new Vector2(14f, 0f),
                new Vector2(56f, 24f),
                TextAnchor.UpperLeft);
            text.color = label == "战斗" ? Brass : MutedColor;
            return text;
        }

        private Text CreateRowCaption(RectTransform parent, string label)
        {
            Text caption = BoardHudOverlayFactory.CreateText(
                parent,
                "Caption",
                string.Empty,
                font,
                12,
                FontStyle.Normal,
                new Vector2(14f, 0f),
                new Vector2(56f, 20f),
                TextAnchor.UpperLeft);
            caption.color = MutedColor;
            return caption;
        }

        public void ToggleCollapsed()
        {
            if (IsCombatLocked)
            {
                return;
            }

            CompleteIntroSlideImmediate();
            CancelBattleExpandAnimation();
            ClearSelection(hideTooltip: true, immediate: true);

            collapsed = !collapsed;
            handleLabel.text = collapsed ? "▴" : "▾";
            TriangleGraphic tri = root.Find("Handle/DrawerHandleTab/TriangleIcon")?.GetComponent<TriangleGraphic>();
            if (tri != null)
            {
                tri.SetPointUp(collapsed);
            }
            isAnimatingDrawer = true;
            if (!collapsed)
            {
                SetDrawerContentsActive(true);
                ApplyScreenLayout();
            }

            targetBandHeight = collapsed ? 0f : expandedBandHeight;
        }

        internal void TickDrawerAnimation()
        {
            if (IsCombatLocked)
            {
                return;
            }

            if (!isAnimatingDrawer)
            {
                return;
            }

            float factor = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            animatedBandHeight = Mathf.Lerp(animatedBandHeight, targetBandHeight, factor);
            if (Mathf.Abs(animatedBandHeight - targetBandHeight) <= 0.6f)
            {
                animatedBandHeight = targetBandHeight;
                isAnimatingDrawer = false;
                if (collapsed)
                {
                    SetDrawerContentsActive(false);
                }
                else if (pendingExpandFromCapacity > 0 && battleCellCount > pendingExpandFromCapacity)
                {
                    int fromCap = pendingExpandFromCapacity;
                    pendingExpandFromCapacity = -1;
                    StartBattleExpandAnimation(fromCap, battleCellCount);
                }
            }

            SetBandHeight(animatedBandHeight);
            PlaceDiceButton(animatedBandHeight);
        }

        private void SetDrawerContentsActive(bool active)
        {
            if (bagRow != null) bagRow.gameObject.SetActive(active);
            if (battleRow != null) battleRow.gameObject.SetActive(active);
            if (bagLabel != null) bagLabel.gameObject.SetActive(false);
            if (battleLabel != null) battleLabel.gameObject.SetActive(false);
            if (battleCapacityLabel != null) battleCapacityLabel.gameObject.SetActive(false);
            if (sellZone != null) sellZone.gameObject.SetActive(active);
            if (sellZoneLeft != null) sellZoneLeft.gameObject.SetActive(active);
        }

        public void Refresh(MatchPlayerState player)
        {
            lastPlayer = player;
            if (isCombatMode)
            {
                return;
            }

            if (dragging != null)
            {
                pendingRefreshDuringDrag = true;
                return;
            }

            if (IsSameRenderedState(player))
            {
                pendingRefreshDuringDrag = false;
                return;
            }

            bool shouldAnimateFlip = Application.isPlaying && hasRenderSignature && allMotions.Count > 0;
            bool canDetectAcquire =
                Application.isPlaying &&
                hasRenderSignature &&
                !renderedPlayerNull &&
                player != null &&
                player.Id == renderedPlayerId &&
                !IsCombatLocked;
            CaptureAcquireSignaturesBeforeRebuild(canDetectAcquire);
            CaptureVisualSnapshotsForFlip(shouldAnimateFlip);
            int previousSelectedUid = selectedCardUid;

            pendingRefreshDuringDrag = false;
            dragDetachedWidget = false;
            activeFlyBackCount = 0;
            displacedCardUids.Clear();
            activeDisplacements.Clear();
            motionsByUid.Clear();
            allMotions.Clear();

            ClearWidgets(bagWidgets);
            ClearWidgets(battleWidgets);
            selfCombatCards.Clear();
            if (player == null)
            {
                selectedCardUid = -1;
                pendingFlipSnapshots.Clear();
                deferredPostCombatReplaces.Clear();
                deferredPostCombatAcquires.Clear();
                deferredPostCombatShreds.Clear();
                pendingExpandFromCapacity = -1;
                CancelBattleExpandAnimation();
                battleCapacityLabel.text = "—";
                RecordRenderedState(null);
                return;
            }

            int prevBattleCapacity =
                Application.isPlaying &&
                hasRenderSignature &&
                !renderedPlayerNull &&
                player.Id == renderedPlayerId
                    ? battleCellCount
                    : -1;
            int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
            battleCapacityLabel.text = string.Concat(
                player.BattleCardWidth.ToString(), "/", capacity.ToString(), "c");

            battleCellCount = capacity;
            bagSlots = player.BagSlots.ToList();
            battleSlots = player.BattleSlots.ToList();
            EnsureFloatingLayer();
            RenderRow(bagRow, bagCells, bagWidgets, bagSlots, false, LoadoutRules.BagCapacity);
            RenderRow(battleRow, battleCells, battleWidgets, battleSlots, true, capacity);
            if (prevBattleCapacity > 0 && capacity > prevBattleCapacity)
            {
                if (!IsCombatLocked && !collapsed && animatedBandHeight > 10f)
                {
                    pendingExpandFromCapacity = -1;
                    StartBattleExpandAnimation(prevBattleCapacity, capacity);
                }
                else
                {
                    pendingExpandFromCapacity = pendingExpandFromCapacity > 0
                        ? Mathf.Min(pendingExpandFromCapacity, prevBattleCapacity)
                        : prevBattleCapacity;
                }
            }
            if (inFlightAcquireUids.Count > 0)
            {
                foreach (int hiddenUid in inFlightAcquireUids)
                {
                    if (motionsByUid.TryGetValue(hiddenUid, out CardBandCardMotion hiddenMotion) &&
                        hiddenMotion != null)
                    {
                        hiddenMotion.SetAcquireHidden(true);
                    }
                }
            }

            RecordRenderedState(player);

            if (canDetectAcquire)
            {
                LaunchDeletedCardShreds();
                LaunchReplaceEffectsForTransformedCards();
                LaunchAcquireFlightsForNewCards();
            }

            preRebuildCentersByUid.Clear();
            preRebuildTearSnapshotsByUid.Clear();
            pendingAcquireSourceUidByNewUid.Clear();
            pendingConsumedReasonByUid.Clear();
            pendingTransformedFromIdByUid.Clear();

            if (shouldAnimateFlip)
            {
                ApplyFlipTransitionsAfterRebuild();
            }

            pendingFlipSnapshots.Clear();

            // 若刷新前有选中卡且该卡仍然存在且 Tooltip 仍开着，保持选中视觉；否则退出选中
            if (previousSelectedUid > 0)
            {
                if (motionsByUid.TryGetValue(previousSelectedUid, out CardBandCardMotion restored) &&
                    restored != null &&
                    CardTooltipHost.IsShownAny)
                {
                    selectedCardUid = previousSelectedUid;
                    restored.EnterSelected();
                    ApplySelectionDimMasks(previousSelectedUid);
                }
                else
                {
                    selectedCardUid = -1;
                }
            }
        }

        private void CaptureAcquireSignaturesBeforeRebuild(bool enabled)
        {
            prevAcquireSignatureLookup.Clear();
            preRebuildCentersByUid.Clear();
            preRebuildTearSnapshotsByUid.Clear();
            if (!enabled)
            {
                return;
            }

            for (int i = 0; i < renderedBagSlots.Count; i++)
            {
                SlotSignature sig = renderedBagSlots[i];
                if (sig.Uid > 0)
                {
                    prevAcquireSignatureLookup[sig.Uid] = sig.DefinitionId;
                }
            }

            for (int i = 0; i < renderedBattleSlots.Count; i++)
            {
                SlotSignature sig = renderedBattleSlots[i];
                if (sig.Uid > 0)
                {
                    prevAcquireSignatureLookup[sig.Uid] = sig.DefinitionId;
                }
            }

            for (int i = 0; i < allMotions.Count; i++)
            {
                CardBandCardMotion motion = allMotions[i];
                if (motion == null || motion.CardUid <= 0)
                {
                    continue;
                }

                preRebuildCentersByUid[motion.CardUid] = motion.ComputeHomeCenterWorld();
                preRebuildTearSnapshotsByUid[motion.CardUid] = motion.CaptureTearSnapshot();
            }
        }

        private void LaunchDeletedCardShreds()
        {
            if (prevAcquireSignatureLookup.Count == 0)
            {
                return;
            }

            RectTransform layer = EnsureAcquireFlightLayer();
            bool isCollapsedNow = collapsed || animatedBandHeight <= 10f;

            foreach (KeyValuePair<int, string> pair in prevAcquireSignatureLookup)
            {
                int prevUid = pair.Key;
                if (motionsByUid.ContainsKey(prevUid))
                {
                    continue;
                }

                // 手动拖入撕毁区出售的卡已播过定向吸纳撕毁，跳过避免重复撕碎
                if (manuallySoldCardUids.Remove(prevUid))
                {
                    continue;
                }

                if (isCollapsedNow || layer == null)
                {
                    continue;
                }

                if (!preRebuildTearSnapshotsByUid.TryGetValue(prevUid, out CardTearSnapshot snap))
                {
                    continue;
                }

                int bonusShards = 0;
                pendingConsumedReasonByUid.TryGetValue(prevUid, out string reason);
                if (string.Equals(reason, "CombatDelete", System.StringComparison.Ordinal))
                {
                    // 战斗内自删的牌仍会出现在本场战斗回放的快照中，延后到退出战斗态时再播原地撕碎
                    deferredPostCombatShreds.Add(snap);
                    continue;
                }

                if (string.Equals(reason, "BlackMarket", System.StringComparison.Ordinal) &&
                    CardDatabase.Instance.TryGet(pair.Value, out CardDefinition prevDef) &&
                    prevDef != null)
                {
                    bonusShards = System.Math.Max(1, prevDef.SlotSize) * 2;
                }

                CardTearPlayback.SpawnInPlaceShred(layer, snap, font, bonusShards);
            }
        }

        private void LaunchReplaceEffectsForTransformedCards()
        {
            pendingReplaceEntries.Clear();
            CollectReplacedSlots(battleSlots, inBattle: true);
            CollectReplacedSlots(bagSlots, inBattle: false);
            if (pendingReplaceEntries.Count == 0)
            {
                return;
            }

            RectTransform layer = EnsureAcquireFlightLayer();
            bool isCollapsedNow = collapsed || animatedBandHeight <= 10f;
            for (int index = 0; index < pendingReplaceEntries.Count; index++)
            {
                PendingReplaceEntry entry = pendingReplaceEntries[index];
                int capturedUid = entry.Card.Uid;
                bool capturedInBattle = entry.InBattle;
                int capturedColumn = entry.Column;
                float cardW = WidthOf(entry.Card);
                float cardH = CardHeight;

                if (isCollapsedNow || layer == null)
                {
                    continue;
                }

                inFlightAcquireUids.Add(capturedUid);
                Vector3 initialCenter = root != null ? root.position : Vector3.zero;
                if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion newlyBuilt) &&
                    newlyBuilt != null)
                {
                    newlyBuilt.SetAcquireHidden(true);
                    initialCenter = newlyBuilt.ComputeHomeCenterWorld();
                }

                CardReplaceEffect spawned = null;
                spawned = CardReplaceEffect.Spawn(
                    layer,
                    entry.OldDefinition,
                    entry.Card.Definition,
                    font,
                    capturedInBattle ? BattleColor : BagColor,
                    initialCenter,
                    cardW,
                    cardH,
                    scale,
                    liveSlotCenterProvider: () =>
                    {
                        if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion live) &&
                            live != null)
                        {
                            return live.ComputeHomeCenterWorld();
                        }

                        RectTransform rowRect = capturedInBattle ? battleRow : bagRow;
                        if (rowRect != null)
                        {
                            return rowRect.TransformPoint(new Vector3(
                                ColumnX(capturedColumn, capturedInBattle) + cardW * 0.5f,
                                -cardH * 0.5f,
                                0f));
                        }

                        return initialCenter;
                    },
                    onCompleted: () =>
                    {
                        RemoveActiveReplaceRecord(spawned, capturedUid);
                        inFlightAcquireUids.Remove(capturedUid);
                        if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion landed) &&
                            landed != null)
                        {
                            landed.SetAcquireHidden(false);
                        }
                    });
                if (spawned != null)
                {
                    activeReplaceRecords.Add(new ActiveReplaceRecord
                    {
                        Effect = spawned,
                        Uid = capturedUid,
                        OldDefinition = entry.OldDefinition,
                        NewDefinition = entry.Card.Definition,
                        InBattle = capturedInBattle,
                        Column = capturedColumn
                    });
                }
            }

            pendingReplaceEntries.Clear();
        }

        private void RemoveActiveReplaceRecord(CardReplaceEffect effect, int uid)
        {
            for (int i = activeReplaceRecords.Count - 1; i >= 0; i--)
            {
                ActiveReplaceRecord rec = activeReplaceRecords[i];
                if (rec.Effect == null || rec.Effect == effect || rec.Uid == uid)
                {
                    activeReplaceRecords.RemoveAt(i);
                }
            }
        }

        private void RemoveActiveAcquireRecord(CardAcquireFlight flight, int uid)
        {
            for (int i = activeAcquireRecords.Count - 1; i >= 0; i--)
            {
                ActiveAcquireRecord rec = activeAcquireRecords[i];
                if (rec.Flight == null || rec.Flight == flight || rec.Uid == uid)
                {
                    activeAcquireRecords.RemoveAt(i);
                }
            }
        }

        private void CollectReplacedSlots(List<CardSlot> slots, bool inBattle)
        {
            if (slots == null)
            {
                return;
            }

            for (int index = 0; index < slots.Count; index++)
            {
                CardSlot slot = slots[index];
                if (slot.Card == null || slot.Card.Uid <= 0 || slot.Card.Definition == null)
                {
                    continue;
                }

                string prevDefId = null;
                if (!pendingTransformedFromIdByUid.TryGetValue(slot.Card.Uid, out prevDefId) ||
                    string.IsNullOrEmpty(prevDefId))
                {
                    prevAcquireSignatureLookup.TryGetValue(slot.Card.Uid, out prevDefId);
                }

                if (string.IsNullOrEmpty(prevDefId) ||
                    string.Equals(prevDefId, slot.Card.Definition.Id, System.StringComparison.Ordinal))
                {
                    continue;
                }

                CardDatabase.Instance.TryGet(prevDefId, out CardDefinition oldDef);
                bool sameBaseUpgrade =
                    oldDef != null &&
                    string.Equals(oldDef.BaseId, slot.Card.Definition.BaseId, System.StringComparison.Ordinal) &&
                    slot.Card.Definition.IsUpgraded;
                if (sameBaseUpgrade)
                {
                    continue;
                }

                pendingReplaceEntries.Add(new PendingReplaceEntry
                {
                    Card = slot.Card,
                    OldDefinition = oldDef,
                    InBattle = inBattle,
                    Column = slot.Column
                });
            }
        }

        private bool TryResolveGeneratorOriginWorld(int cardUid, out Vector3 originWorld, out int sourceCardUid)
        {
            originWorld = Vector3.zero;
            sourceCardUid = -1;
            if (!pendingAcquireSourceUidByNewUid.TryGetValue(cardUid, out sourceCardUid) || sourceCardUid <= 0)
            {
                return false;
            }

            bool isCollapsedNow = collapsed || animatedBandHeight <= 10f;
            if (isCollapsedNow)
            {
                RectTransform tab = ResolveDrawerHandleTabRect();
                if (tab != null)
                {
                    originWorld = tab.TransformPoint(tab.rect.center);
                    return true;
                }
            }

            if (motionsByUid.TryGetValue(sourceCardUid, out CardBandCardMotion liveSource) &&
                liveSource != null)
            {
                originWorld = liveSource.ComputeHomeCenterWorld();
                liveSource.PlayAcquireLandPop(isUpgrade: true);
                return true;
            }

            if (preRebuildCentersByUid.TryGetValue(sourceCardUid, out Vector3 preCenter))
            {
                originWorld = preCenter;
                return true;
            }

            if (sourceCardUid == lastManualSoldUid &&
                Time.unscaledTime - lastManualSoldTime <= AcquireOriginMaxAgeSeconds)
            {
                originWorld = lastManualSoldWorldPos;
                return true;
            }

            return false;
        }

        private void LaunchAcquireFlightsForNewCards()
        {
            pendingAcquireEntries.Clear();
            CollectNewOrUpgradedSlots(battleSlots, inBattle: true);
            CollectNewOrUpgradedSlots(bagSlots, inBattle: false);
            if (pendingAcquireEntries.Count == 0)
            {
                return;
            }

            RectTransform layer = EnsureAcquireFlightLayer();
            if (layer == null)
            {
                pendingAcquireEntries.Clear();
                return;
            }

            Vector3 baseOriginWorld = ResolveAcquireOriginWorld(layer);
            int count = pendingAcquireEntries.Count;
            for (int index = 0; index < count; index++)
            {
                PendingAcquireFlightEntry entry = pendingAcquireEntries[index];
                int capturedUid = entry.Card.Uid;
                bool capturedInBattle = entry.InBattle;
                int capturedColumn = entry.Column;
                bool capturedIsUpgrade = entry.IsUpgrade;
                float cardW = WidthOf(entry.Card);
                float cardH = CardHeight;

                if (!capturedIsUpgrade)
                {
                    inFlightAcquireUids.Add(capturedUid);
                    if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion newlyBuilt) &&
                        newlyBuilt != null)
                    {
                        newlyBuilt.SetAcquireHidden(true);
                    }
                }

                float spreadX = count > 1 ? (index - (count - 1) * 0.5f) * 32f : 0f;
                int resolvedSourceUid = -1;
                Vector3 cardOriginBase = TryResolveGeneratorOriginWorld(capturedUid, out Vector3 generatorOrigin, out resolvedSourceUid)
                    ? generatorOrigin
                    : baseOriginWorld;
                Vector3 originWorld = cardOriginBase + layer.TransformVector(new Vector3(spreadX, 0f, 0f));

                CardAcquireFlight spawnedFlight = null;
                spawnedFlight = CardAcquireFlight.Spawn(
                    layer,
                    entry.Card.Definition,
                    font,
                    capturedInBattle ? BattleColor : BagColor,
                    cardW,
                    cardH,
                    scale,
                    originWorld,
                    staggerDelay: index * 0.085f,
                    isCollapsed: () => collapsed || animatedBandHeight <= 10f,
                    slotCenter: () =>
                    {
                        if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion liveMotion) &&
                            liveMotion != null)
                        {
                            return liveMotion.ComputeHomeCenterWorld();
                        }

                        RectTransform rowRect = capturedInBattle ? battleRow : bagRow;
                        if (rowRect != null)
                        {
                            float cx = ColumnX(capturedColumn, capturedInBattle) + cardW * 0.5f;
                            float cy = -cardH * 0.5f;
                            return rowRect.TransformPoint(new Vector3(cx, cy, 0f));
                        }

                        return root != null ? root.position : originWorld;
                    },
                    handleTarget: ResolveDrawerHandleTabRect,
                    onArrived: landedIntoHandle =>
                    {
                        RemoveActiveAcquireRecord(spawnedFlight, capturedUid);
                        inFlightAcquireUids.Remove(capturedUid);
                        if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion landedMotion) &&
                            landedMotion != null)
                        {
                            if (landedIntoHandle)
                            {
                                landedMotion.SetAcquireHidden(false);
                            }
                            else
                            {
                                landedMotion.PlayAcquireLandPop(capturedIsUpgrade);
                            }
                        }
                    });
                if (spawnedFlight != null)
                {
                    activeAcquireRecords.Add(new ActiveAcquireRecord
                    {
                        Flight = spawnedFlight,
                        Uid = capturedUid,
                        OriginWorld = originWorld,
                        SourceCardUid = resolvedSourceUid,
                        IsUpgrade = capturedIsUpgrade,
                        SpawnFrame = Time.frameCount
                    });
                }
            }

            hasPendingAcquireOrigin = false;
            pendingAcquireEntries.Clear();
        }

        private void CollectNewOrUpgradedSlots(List<CardSlot> slots, bool inBattle)
        {
            if (slots == null)
            {
                return;
            }

            for (int index = 0; index < slots.Count; index++)
            {
                CardSlot slot = slots[index];
                if (slot.Card == null || slot.Card.Uid <= 0)
                {
                    continue;
                }

                if (!prevAcquireSignatureLookup.TryGetValue(slot.Card.Uid, out string prevDefId))
                {
                    pendingAcquireEntries.Add(new PendingAcquireFlightEntry
                    {
                        Card = slot.Card,
                        InBattle = inBattle,
                        Column = slot.Column,
                        IsUpgrade = false
                    });
                }
                else if (slot.Card.Definition != null &&
                         slot.Card.Definition.IsUpgraded &&
                         !string.Equals(prevDefId, slot.Card.Definition.Id, System.StringComparison.Ordinal))
                {
                    // 仅同 BaseId 升级走融合升级飞行；不同 BaseId 的变形替换由 LaunchReplaceEffectsForTransformedCards 处理
                    if (!CardDatabase.Instance.TryGet(prevDefId, out CardDefinition prevDef) ||
                        prevDef == null ||
                        string.Equals(prevDef.BaseId, slot.Card.Definition.BaseId, System.StringComparison.Ordinal))
                    {
                        pendingAcquireEntries.Add(new PendingAcquireFlightEntry
                        {
                            Card = slot.Card,
                            InBattle = inBattle,
                            Column = slot.Column,
                            IsUpgrade = true
                        });
                    }
                }
            }
        }

        private void CaptureVisualSnapshotsForFlip(bool enabled)
        {
            pendingFlipSnapshots.Clear();
            if (!enabled)
            {
                return;
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion == null)
                {
                    continue;
                }

                motion.CaptureVisualSnapshot(out Vector3 center, out float visualScale, out Vector3 angles);
                pendingFlipSnapshots[motion.CardUid] = new CardVisualSnapshot
                {
                    CenterWorld = center,
                    Scale = visualScale,
                    Angles = angles,
                    InBattle = motion.InBattle
                };
            }
        }

        private void ApplyFlipTransitionsAfterRebuild()
        {
            if (pendingFlipSnapshots.Count == 0)
            {
                return;
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion == null)
                {
                    continue;
                }

                if (!pendingFlipSnapshots.TryGetValue(motion.CardUid, out CardVisualSnapshot snap))
                {
                    continue;
                }

                bool crossRow = snap.InBattle != motion.InBattle;
                motion.StartFlipSettle(snap.CenterWorld, snap.Scale, snap.Angles, crossRow);
            }
        }

        private bool IsSameRenderedState(MatchPlayerState player)
        {
            if (dragDetachedWidget || !hasRenderSignature || renderedPresentationRevision != presentationRevision)
            {
                return false;
            }

            if (renderedScaleMilli != Mathf.RoundToInt(scale * 1000f) ||
                renderedBagRowWidthMilli != ResolveRowWidthMilli(bagRow) ||
                renderedBattleRowWidthMilli != ResolveRowWidthMilli(battleRow))
            {
                return false;
            }

            if (player == null)
            {
                return renderedPlayerNull;
            }

            if (renderedPlayerNull ||
                player.Id != renderedPlayerId ||
                player.Level != renderedLevel ||
                player.Wins != renderedWins ||
                player.BattleCardWidth != renderedBattleWidth ||
                player.BagCardWidth != renderedBagWidth)
            {
                return false;
            }

            return SlotsMatchSignature(player.BagSlots, renderedBagSlots) &&
                   SlotsMatchSignature(player.BattleSlots, renderedBattleSlots);
        }

        private void RecordRenderedState(MatchPlayerState player)
        {
            hasRenderSignature = true;
            renderedPresentationRevision = presentationRevision;
            renderedScaleMilli = Mathf.RoundToInt(scale * 1000f);
            renderedBagRowWidthMilli = ResolveRowWidthMilli(bagRow);
            renderedBattleRowWidthMilli = ResolveRowWidthMilli(battleRow);

            if (player == null)
            {
                renderedPlayerNull = true;
                renderedBagSlots.Clear();
                renderedBattleSlots.Clear();
                return;
            }

            renderedPlayerNull = false;
            renderedPlayerId = player.Id;
            renderedLevel = player.Level;
            renderedWins = player.Wins;
            renderedBattleWidth = player.BattleCardWidth;
            renderedBagWidth = player.BagCardWidth;
            CopySlotSignatures(player.BagSlots, renderedBagSlots);
            CopySlotSignatures(player.BattleSlots, renderedBattleSlots);
        }

        private int ResolveRowWidthMilli(RectTransform row)
        {
            float rowWidth = SlotWidth * 10f + SlotGap * 9f;
            if (rowWidth < 1f)
            {
                rowWidth = row != null && row.rect.width >= 1f
                    ? row.rect.width
                    : root != null ? root.rect.width : 0f;
            }
            return Mathf.RoundToInt(rowWidth * 1000f);
        }

        private static bool SlotsMatchSignature(
            IReadOnlyList<CardSlot> slots,
            List<SlotSignature> cached)
        {
            int count = slots != null ? slots.Count : 0;
            if (count != cached.Count)
            {
                return false;
            }

            for (int index = 0; index < count; index++)
            {
                CardSlot slot = slots[index];
                SlotSignature prev = cached[index];
                int uid = slot.Card != null ? slot.Card.Uid : -1;
                string defId = slot.Card != null ? slot.Card.Definition.Id : string.Empty;
                int value = slot.Card != null ? slot.Card.Value : 0;
                int diceMod = slot.Card != null ? slot.Card.PermanentDiceModifier : 0;
                int diceCountBonus = slot.Card != null ? slot.Card.PermanentDiceCountBonus : 0;
                int healMod = slot.Card != null ? slot.Card.PermanentHealingModifier : 0;
                if (prev.Uid != uid ||
                    prev.Column != slot.Column ||
                    prev.Value != value ||
                    prev.PermanentDiceModifier != diceMod ||
                    prev.PermanentDiceCountBonus != diceCountBonus ||
                    prev.PermanentHealingModifier != healMod ||
                    !string.Equals(prev.DefinitionId, defId, System.StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private static void CopySlotSignatures(
            IReadOnlyList<CardSlot> slots,
            List<SlotSignature> destination)
        {
            destination.Clear();
            if (slots == null)
            {
                return;
            }

            for (int index = 0; index < slots.Count; index++)
            {
                CardSlot slot = slots[index];
                destination.Add(new SlotSignature
                {
                    Uid = slot.Card != null ? slot.Card.Uid : -1,
                    Column = slot.Column,
                    DefinitionId = slot.Card != null ? slot.Card.Definition.Id : string.Empty,
                    Value = slot.Card != null ? slot.Card.Value : 0,
                    PermanentDiceModifier = slot.Card != null ? slot.Card.PermanentDiceModifier : 0,
                    PermanentDiceCountBonus = slot.Card != null ? slot.Card.PermanentDiceCountBonus : 0,
                    PermanentHealingModifier = slot.Card != null ? slot.Card.PermanentHealingModifier : 0
                });
            }
        }

        private void RenderRow(
            RectTransform row,
            List<GameObject> cellBucket,
            List<GameObject> bucket,
            List<CardSlot> slots,
            bool inBattle,
            int cellCount)
        {
            float rowWidth = SlotWidth * cellCount + SlotGap * Mathf.Max(0, cellCount - 1);

            BuildSlotCells(row, cellBucket, rowWidth, cellCount, inBattle);
            if (inBattle)
            {
                battleSlots = slots.ToList();
            }

            // 卡牌按"列号"落位：中间可以留空，拖动时想空几格都行（R-CARD-011）。
            foreach (CardSlot slot in slots)
            {
                if (slot.Card == null)
                {
                    continue;
                }

                float width = WidthOf(slot.Card);
                AddWidget(
                    row,
                    bucket,
                    slot.Card,
                    ColumnX(slot.Column, inBattle),
                    width,
                    inBattle,
                    slots,
                    slot.Column);
            }
        }

        private float BattleRowStartOffset()
        {
            int leftLocked = Mathf.Max(0, 10 - battleCellCount) / 2;
            return leftLocked * (SlotWidth + SlotGap);
        }

        /// <summary>第 column 格左边缘在行内的 x（行内坐标，行 pivot 在左上）。</summary>
        private float ColumnX(int column, bool inBattle = false)
        {
            return (inBattle ? BattleRowStartOffset() : 0f) + column * (SlotWidth + SlotGap);
        }

        /// <summary>大巴扎风格连贯卡槽：整条浅色槽道 + 弱化竖向分割线；手牌区居中并带未解锁斜条纹。</summary>
        private void BuildSlotCells(
            RectTransform row,
            List<GameObject> cellBucket,
            float rowWidth,
            int cellCount,
            bool inBattle)
        {
            if (inBattle)
            {
                CancelBattleExpandAnimation();
                liveBattleTrack = null;
                liveBattleLeftWing = null;
                liveBattleRightWing = null;
            }

            ClearWidgets(cellBucket);
            foreach (string childName in new[] { "SlotTrack", "LockedWingLeft", "LockedWingRight" })
            {
                Transform existing = row.Find(childName);
                while (existing != null)
                {
                    GameObject oldObj = existing.gameObject;
                    oldObj.SetActive(false);
                    oldObj.transform.SetParent(null, false);
                    Object.Destroy(oldObj);
                    existing = row.Find(childName);
                }
            }

            if (cellCount <= 0)
            {
                return;
            }

            float rowHeight = CardHeight;
            if (inBattle)
            {
                CardBandSceneView.BuildCenteredBattleTrackWithLockedWings(
                    row,
                    cellCount,
                    10,
                    SlotWidth,
                    SlotGap,
                    rowHeight,
                    0f,
                    out liveBattleTrack,
                    out liveBattleLeftWing,
                    out liveBattleRightWing);
                if (liveBattleTrack != null) cellBucket.Add(liveBattleTrack);
                if (liveBattleLeftWing != null) cellBucket.Add(liveBattleLeftWing);
                if (liveBattleRightWing != null) cellBucket.Add(liveBattleRightWing);
                return;
            }

            GameObject track = CardBandSceneView.BuildContinuousTrack(
                row,
                cellCount,
                SlotWidth,
                SlotGap,
                rowHeight,
                false,
                0f);
            cellBucket.Add(track);
        }

        /// <summary>尺寸决定边框颜色：1c 铜、2c 青钢、3c 金。边角再加四段短刻线。</summary>
        private static Color FrameColor(int slotSize)
        {
            switch (slotSize)
            {
                case 1:
                    return new Color(0.72f, 0.55f, 0.30f, 1f);
                case 2:
                    return new Color(0.48f, 0.66f, 0.70f, 1f);
                default:
                    return new Color(0.93f, 0.71f, 0.28f, 1f);
            }
        }

        private static void AddFramedBorder(Transform parent, Color color, float thickness, float tick)
        {
            CardRowRenderer.AddFramedBorder(parent, color, thickness, tick);
        }

        /// <summary>当前这一行的单格宽度与高度，由 <see cref="LayoutRows"/> 按目标行宽/高算出后写入。</summary>
        private float slotWidth = BaseSlotWidth;
        private float layoutRowHeight = BaseCardHeight;

        private float SlotWidth => slotWidth;

        /// <summary>
        /// 单格宽度：跟着带子缩放，但一定让 cellCount 格塞得进这一行——
        /// 行右侧已经给出售区留了位置，格子溢出就会压到出售区上。
        /// </summary>
        private float CellWidthFor(float rowWidth, int cellCount)
        {
            float available = Mathf.Max(160f, rowWidth);
            float gap = SlotGap;
            int cells = Mathf.Max(1, cellCount);
            float fit = (available - gap * (cells - 1)) / cells;
            return Mathf.Max(40f, fit);
        }

        private float WidthOf(CardInstance card)
        {
            int slots = card.Definition.SlotSize;
            return SlotWidth * slots + SlotGap * (slots - 1);
        }

        private float CardHeight =>
            layoutRowHeight > 1f
                ? layoutRowHeight
                : BaseCardHeight * scale;
        private float SlotGap => BaseSlotGap * scale;

        private void AddWidget(
            RectTransform row,
            List<GameObject> bucket,
            CardInstance card,
            float x,
            float width,
            bool inBattle,
            System.Collections.Generic.IReadOnlyList<CardSlot> slots,
            int column)
        {
            Color plateColor = inBattle ? BattleColor : BagColor;
            string bonus = null;
            if (inBattle)
            {
                int ownerWins = isCombatMode
                    ? combatOverrideWins
                    : (lastPlayer != null ? lastPlayer.Wins : 0);
                int ownerRegen = isCombatMode ? combatOwnerRegeneration : 0;
                bonus = CardRowRenderer.BonusBadge(slots, card.Uid, ownerWins, ownerRegen);
            }

            CardFaceOptions faceOptions = CardFaceOptions.DefaultSlotCard(
                "Card_" + card.Definition.Id,
                width,
                CardHeight,
                new Vector2(x, 0f),
                plateColor,
                TextColor,
                scale);
            faceOptions.BonusBadge = bonus;
            faceOptions.AttachCooldownShade = inBattle && isCombatMode;
            faceOptions.IncludeBodyPlaceholder = true;

            CardFaceParts face = CardFaceBuilder.Build(row, card.Definition, font, faceOptions);
            GameObject widget = face.Root;
            RectTransform rect = face.Rect;
            RectTransform shadeRect = face.ShadeRect;

            CardBandDragHandler drag = widget.AddComponent<CardBandDragHandler>();
            drag.Bind(this, card, inBattle);
            bucket.Add(widget);

            if (!isCombatMode)
            {
                CardBandCardMotion motion = widget.AddComponent<CardBandCardMotion>();
                motion.Initialize(
                    card.Uid,
                    inBattle,
                    row,
                    EnsureFloatingLayer(),
                    new Vector2(x, 0f),
                    width,
                    CardHeight);
                motionsByUid[card.Uid] = motion;
                allMotions.Add(motion);
                if (inFlightAcquireUids.Contains(card.Uid))
                {
                    motion.SetAcquireHidden(true);
                }
            }

            if (inBattle && isCombatMode)
            {
                selfCombatCards.Add(new CombatCardRuntime
                {
                    CardUid = card.Uid,
                    CardId = card.Definition.Id,
                    CardName = card.Definition.DisplayName,
                    Rect = rect,
                    BasePosition = new Vector2(x, 0f),
                    BaseSize = new Vector2(width, CardHeight),
                    BaseSiblingIndex = rect.GetSiblingIndex(),
                    PlateImage = widget.GetComponent<Image>(),
                    Group = widget.GetComponent<CanvasGroup>(),
                    ShadeRect = shadeRect,
                    CooldownTicks = card.Definition.IsActive ? card.Definition.CooldownTicks : 0,
                    AnchorTick = 0
                });
            }
        }

        private void AddBonusBadge(Transform parent, float cardWidth, string text)
        {
            float height = Mathf.Max(18f, 20f * scale);
            float width = Mathf.Max(46f, Mathf.Min(cardWidth - 12f, 64f * scale));
            GameObject plate = BoardHudOverlayFactory.CreateBar(
                parent,
                "BonusPlate",
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(4f, 4f),
                new Vector2(4f + width, 4f + height),
                new Color(0.22f, 0.15f, 0.03f, 0.92f));

            AddFramedBorder(
                plate.transform,
                new Color(0.98f, 0.80f, 0.36f, 0.95f),
                Mathf.Max(1f, 1.4f * scale),
                5f * scale);

            Text label = BoardHudOverlayFactory.CreateText(
                plate.transform,
                "Bonus",
                text,
                font,
                Mathf.RoundToInt(12f * Mathf.Min(scale, 1.5f)),
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(width, height),
                TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.color = new Color(1f, 0.90f, 0.58f, 1f);
        }

        private static void ClearWidgets(List<GameObject> bucket)
        {
            foreach (GameObject widget in bucket)
            {
                if (widget != null)
                {
                    widget.SetActive(false);
                    widget.transform.SetParent(null, false);
                    Object.Destroy(widget);
                }
            }

            bucket.Clear();
        }

        // ---- drag -------------------------------------------------------

        public void BeginDrag(CardBandDragHandler handler, PointerEventData eventData)
        {
            if (IsCardAdjustmentLocked || IsIntroBlockingInput || handler == null || handler.Card == null)
            {
                return;
            }

            CardBandCardMotion motion = handler.GetComponent<CardBandCardMotion>();
            bool wasSelected = selectedCardUid == handler.Card.Uid;

            // 退出选中态（若拖起的就是当前选中卡，不把它压回槽位，直接平滑承接其浮起位姿进入拖拽）
            if (selectedCardUid > 0)
            {
                if (!wasSelected &&
                    motionsByUid.TryGetValue(selectedCardUid, out CardBandCardMotion prevSelected) &&
                    prevSelected != null)
                {
                    prevSelected.ExitSelected(immediate: false);
                }

                selectedCardUid = -1;
            }

            for (int index = 0; index < allMotions.Count; index++)
            {
                allMotions[index]?.SetDimmed(false);
            }

            suppressingTooltipHiddenEvent = true;
            CardTooltipHost.HideAnimated();
            suppressingTooltipHiddenEvent = false;

            hadRenderSignatureBeforeDrag = hasRenderSignature;
            dragDetachedWidget = true;
            hasRenderSignature = false;
            dragging = handler.Card;
            draggingHandler = handler;
            dragOriginInBattle = handler.InBattle;
            dragOriginColumn = FindCardColumn(handler.Card.Uid, handler.InBattle);

            RectTransform layer = EnsureFloatingLayer();
            RectTransform spaceRect = layer != null ? layer : root;
            Vector3 initialCenterWorld = motion != null
                ? motion.GetCurrentCenterWorld()
                : ((RectTransform)handler.transform).position;

            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    spaceRect,
                    eventData.position,
                    CameraFor(),
                    out Vector3 pointerWorld))
            {
                dragCenterOffsetWorld = initialCenterWorld - pointerWorld;
                // 若从选中浮起态直接抓起，把垂直偏移轻柔收紧以免卡面偏离光标过远
                if (wasSelected && layer != null)
                {
                    Vector3 localOff = layer.InverseTransformVector(dragCenterOffsetWorld);
                    localOff.y = Mathf.Clamp(localOff.y, -CardHeight * 0.45f, CardHeight * 0.45f);
                    dragCenterOffsetWorld = layer.TransformVector(localOff);
                }

                dragPointerOffset = ((RectTransform)handler.transform).position - pointerWorld;
            }
            else
            {
                dragCenterOffsetWorld = Vector3.zero;
                dragPointerOffset = Vector3.zero;
                pointerWorld = initialCenterWorld;
            }

            if (motion != null)
            {
                motion.BeginDragMotion(pointerWorld + dragCenterOffsetWorld);
            }
            else
            {
                handler.transform.SetParent(layer != null ? layer : root.parent, true);
                handler.transform.SetAsLastSibling();
                handler.transform.localScale = Vector3.one * 1.12f;
            }

            CanvasGroup group = handler.GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = false;
            }
        }

        public void Drag(CardBandDragHandler handler, PointerEventData eventData)
        {
            RectTransform layer = EnsureFloatingLayer();
            RectTransform spaceRect = layer != null ? layer : root;
            CardBandCardMotion motion = handler != null ? handler.GetComponent<CardBandCardMotion>() : null;

            bool sellable = dragging == null || !dragging.Definition.CannotSell;
            bool overSlotRow = Contains(battleRow, eventData) || Contains(bagRow, eventData);
            bool overRight = !overSlotRow && ContainsPadded(sellZone, eventData, 18f);
            bool overLeft = !overSlotRow && sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f);

            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    spaceRect,
                    eventData.position,
                    CameraFor(),
                    out Vector3 world))
            {
                if (motion != null)
                {
                    motion.UpdateDragTarget(world + dragCenterOffsetWorld, overRight || overLeft, sellable);
                }
                else
                {
                    ((RectTransform)handler.transform).position = world + dragPointerOffset;
                }
            }

            UpdateSellZoneVisual(sellImage, sellLabel, overRight, sellable);
            UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, overLeft, sellable);
            UpdateSlotDropHighlight(handler, eventData, overRight || overLeft);
        }

        private struct DropResolution
        {
            public bool Valid;
            public RectTransform Row;
            public bool InBattle;
            public int Column;
            public bool IsSwap;
            public int SpanSlots;
            public RectTransform SourceRow;
            public bool SourceInBattle;
            public int SourceColumn;
            public int SourceSpanSlots;
        }

        private readonly List<CardSlot> scratchSwapSlots = new List<CardSlot>(4);
        private readonly List<CardSlot> resolvedSwapSlots = new List<CardSlot>(4);
        private readonly List<CardSlot> resolvedNudgeSlots = new List<CardSlot>(10);
        private bool hasResolvedNudge;
        private bool resolvedNudgeInBattle;
        private int swapPrimaryCardUid;
        private int swapTargetColumn = -1;
        private int swapDisplacedTargetColumn = -1;

        private void UpdateSlotDropHighlight(
            CardBandDragHandler handler,
            PointerEventData eventData,
            bool overSell)
        {
            DropResolution drop = overSell || handler == null || dragging == null
                ? default
                : ResolveDrop(dragging, handler.InBattle, (RectTransform)handler.transform, eventData);
            if (!drop.Valid || drop.Row == null)
            {
                HideSlotDropHighlight();
                ClearPreviewDisplacements(immediate: false);
                return;
            }

            UpdatePreviewDisplacements(drop, dragging.Uid);

            if (slotDropHighlight == null)
            {
                GameObject hlObj = new GameObject("SlotDropHighlight", typeof(RectTransform), typeof(Image));
                slotDropHighlight = hlObj.GetComponent<RectTransform>();
                Image hlImg = hlObj.GetComponent<Image>();
                hlImg.color = new Color(0.08f, 0.10f, 0.14f, 0.16f);
                hlImg.raycastTarget = false;
            }

            bool isSwap = drop.IsSwap;
            Image highlightImage = slotDropHighlight.GetComponent<Image>();
            if (highlightImage != null)
            {
                highlightImage.color = isSwap
                    ? new Color(0.97f, 0.78f, 0.06f, 0.24f)
                    : new Color(0.08f, 0.10f, 0.14f, 0.16f);
            }

            int spanSlots = System.Math.Max(1, drop.SpanSlots);
            float highlightWidth = SlotWidth * spanSlots + SlotGap * (spanSlots - 1);

            slotDropHighlight.SetParent(drop.Row, false);
            slotDropHighlight.anchorMin = new Vector2(0f, 1f);
            slotDropHighlight.anchorMax = new Vector2(0f, 1f);
            slotDropHighlight.pivot = new Vector2(0f, 1f);
            slotDropHighlight.anchoredPosition = new Vector2(ColumnX(drop.Column, drop.InBattle), 0f);
            slotDropHighlight.sizeDelta = new Vector2(highlightWidth, drop.Row.rect.height);

            // 始终放在槽道底板之上、卡牌控件之下，避免色块糊盖或错位叠放在卡牌表面
            Transform track = drop.Row.Find("SlotTrack");
            if (track != null)
            {
                slotDropHighlight.SetSiblingIndex(track.GetSiblingIndex() + 1);
            }
            else
            {
                slotDropHighlight.SetAsFirstSibling();
            }

            slotDropHighlight.gameObject.SetActive(true);
            HideSourceSwapHighlight();
        }

        private void UpdateSourceSwapHighlight(DropResolution drop, bool isSwap)
        {
            if (!isSwap || drop.SourceRow == null || drop.SourceSpanSlots <= 0)
            {
                HideSourceSwapHighlight();
                return;
            }

            if (sourceSwapHighlight == null)
            {
                GameObject srcHlObj = new GameObject("SourceSwapHighlight", typeof(RectTransform), typeof(Image));
                sourceSwapHighlight = srcHlObj.GetComponent<RectTransform>();
                Image srcImg = srcHlObj.GetComponent<Image>();
                srcImg.color = new Color(0.97f, 0.78f, 0.06f, 0.22f);
                srcImg.raycastTarget = false;
            }

            float srcWidth = SlotWidth * drop.SourceSpanSlots + SlotGap * (drop.SourceSpanSlots - 1);
            sourceSwapHighlight.SetParent(drop.SourceRow, false);
            sourceSwapHighlight.anchorMin = new Vector2(0f, 1f);
            sourceSwapHighlight.anchorMax = new Vector2(0f, 1f);
            sourceSwapHighlight.pivot = new Vector2(0f, 1f);
            sourceSwapHighlight.anchoredPosition = new Vector2(ColumnX(drop.SourceColumn, drop.SourceInBattle), 0f);
            sourceSwapHighlight.sizeDelta = new Vector2(srcWidth, drop.SourceRow.rect.height);
            sourceSwapHighlight.SetAsLastSibling();
            sourceSwapHighlight.gameObject.SetActive(true);
        }

        private void HideSourceSwapHighlight()
        {
            if (sourceSwapHighlight != null)
            {
                sourceSwapHighlight.gameObject.SetActive(false);
            }
        }

        private void HideSlotDropHighlight()
        {
            if (slotDropHighlight != null)
            {
                slotDropHighlight.gameObject.SetActive(false);
            }

            HideSourceSwapHighlight();
        }

        private void UpdateSellZoneVisual(Image img, Text label, bool over, bool sellable)
        {
            if (img != null)
            {
                img.color = (sellable && over) ? SellHotColor : SellColor;
            }
            if (label != null)
            {
                bool blocked = !sellable && over;
                label.text = blocked
                    ? "不可撕毁"
                    : (sellable && over && dragging != null)
                    ? string.Concat(
                        "+",
                        (lastPlayer != null
                            ? lastPlayer.SaleValue(dragging)
                            : dragging.Value).ToString(),
                        " 碎片")
                    : "撕毁";
                label.color = (sellable && over) ? Color.white : TextColor;
            }
        }

        public void EndDrag(CardBandDragHandler handler, PointerEventData eventData)
        {
            HideSlotDropHighlight();
            CanvasGroup group = handler.GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = true;
            }

            UpdateSellZoneVisual(sellImage, sellLabel, false, true);
            UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, false, true);

            CardInstance card = handler.Card;
            CardBandCardMotion motion = handler.GetComponent<CardBandCardMotion>();
            bool originInBattle = dragOriginInBattle;
            int originColumn = dragOriginColumn;
            dragging = null;
            draggingHandler = null;
            dragOriginColumn = -1;

            if (IsCardAdjustmentLocked)
            {
                ClearPreviewDisplacements(immediate: true);
                if (!isCombatMode && lastPlayer != null)
                {
                    Refresh(lastPlayer);
                }

                return;
            }

            if (card == null)
            {
                ClearPreviewDisplacements(immediate: false);
                if ((pendingRefreshDuringDrag || dragDetachedWidget) && lastPlayer != null)
                {
                    Refresh(lastPlayer);
                }

                return;
            }

            bool overAnySlotRow = Contains(battleRow, eventData) || Contains(bagRow, eventData);
            bool overBattle = IsOverUnlockedBattleRow(eventData);
            bool overBag = !overBattle && Contains(bagRow, eventData);
            bool overSellLeft = !overAnySlotRow &&
                sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f);
            bool overSellRight = !overAnySlotRow && !overSellLeft &&
                ContainsPadded(sellZone, eventData, 18f);
            if (overSellLeft || overSellRight)
            {
                ClearPreviewDisplacements(immediate: false);
                if (card.Definition.CannotSell)
                {
                    motion?.ClearTearCrackImmediate();
                    ReturnDraggedCard(motion, flashRedOnLand: true);
                    return;
                }

                RectTransform targetTearZone = overSellLeft ? sellZoneLeft : sellZone;
                CardTearSnapshot tearSnap = motion != null ? motion.CaptureTearSnapshot() : default;
                bool hasTearSnap = motion != null && Application.isPlaying;
                int preSellShards = lastPlayer != null ? lastPlayer.Shards : 0;
                int expectedRefund = lastPlayer != null ? lastPlayer.SaleValue(card) : card.Value;

                if (hasTearSnap)
                {
                    manuallySoldCardUids.Add(card.Uid);
                    lastManualSoldUid = card.Uid;
                    lastManualSoldWorldPos = tearSnap.CenterWorld;
                    lastManualSoldTime = Time.unscaledTime;
                    gameplay.BeginTearCurrencyHold(preSellShards);
                }

                if (!gameplay.SubmitSellCard(card.Uid))
                {
                    manuallySoldCardUids.Remove(card.Uid);
                    if (hasTearSnap)
                    {
                        gameplay.ReleaseTearCurrencyHold();
                    }

                    motion?.ClearTearCrackImmediate();
                    ReturnDraggedCard(motion, flashRedOnLand: true);
                    return;
                }

                if (hasTearSnap)
                {
                    CardTearPlayback.Spawn(
                        EnsureFloatingLayer(),
                        tearSnap,
                        targetTearZone,
                        font,
                        expectedRefund,
                        () => gameplay.ReleaseTearCurrencyHold());
                }

                SnapDetachedDragWidgetIfPending();
                return;
            }

            motion?.ClearTearCrackImmediate();

            if (overBattle || overBag)
            {
                DropResolution drop = ResolveDrop(card, handler.InBattle, (RectTransform)handler.transform, eventData);
                if (!drop.Valid)
                {
                    ClearPreviewDisplacements(immediate: false);
                    ReturnDraggedCard(motion, flashRedOnLand: true);
                    return;
                }

                // 拖回自身原来的精确槽位且未触发其他牌让位：视为取消拖动，平滑飞回原位但不闪红
                bool droppedOnOwnExactSlot =
                    !drop.IsSwap &&
                    !hasResolvedNudge &&
                    drop.InBattle == originInBattle &&
                    originColumn >= 0 &&
                    drop.Column == originColumn;
                if (droppedOnOwnExactSlot)
                {
                    ClearPreviewDisplacements(immediate: false);
                    ReturnDraggedCard(motion, flashRedOnLand: false);
                    return;
                }

                if (drop.IsSwap && resolvedSwapSlots.Count > 0 && swapPrimaryCardUid > 0)
                {
                    int[] targetUids = new int[resolvedSwapSlots.Count];
                    for (int index = 0; index < resolvedSwapSlots.Count; index++)
                    {
                        targetUids[index] = resolvedSwapSlots[index].Card.Uid;
                    }

                    if (!gameplay.SubmitCardSwap(
                            swapPrimaryCardUid,
                            targetUids,
                            swapTargetColumn,
                            swapDisplacedTargetColumn))
                    {
                        ClearPreviewDisplacements(immediate: false);
                        ReturnDraggedCard(motion, flashRedOnLand: true);
                        return;
                    }

                    SnapDetachedDragWidgetIfPending();
                    return;
                }

                if (!gameplay.SubmitCardMove(card.Uid, drop.InBattle, drop.Column))
                {
                    ClearPreviewDisplacements(immediate: false);
                    ReturnDraggedCard(motion, flashRedOnLand: true);
                    return;
                }

                SnapDetachedDragWidgetIfPending();
                return;
            }

            // 松手在有效槽区和撕毁区之外：无法实现，飞回原位后闪两次红
            ClearPreviewDisplacements(immediate: false);
            ReturnDraggedCard(motion, flashRedOnLand: true);
        }

        private void ReturnDraggedCard(CardBandCardMotion motion, bool flashRedOnLand)
        {
            if (motion == null || !Application.isPlaying)
            {
                dragDetachedWidget = false;
                gameplay.RefreshCardBand();
                return;
            }

            dragDetachedWidget = false;
            hasRenderSignature = hadRenderSignatureBeforeDrag;
            activeFlyBackCount++;
            motion.StartFlyBackToHome(
                flashRedOnLand,
                completedMotion =>
                {
                    activeFlyBackCount = Mathf.Max(0, activeFlyBackCount - 1);
                    if (pendingRefreshDuringDrag && dragging == null && !isCombatMode && lastPlayer != null)
                    {
                        Refresh(lastPlayer);
                    }
                });
        }

        private void UpdatePreviewDisplacements(DropResolution drop, int draggedUid)
        {
            activeDisplacements.Clear();
            nextDisplacedCardUids.Clear();

            if (drop.Valid && !drop.IsSwap && hasResolvedNudge && resolvedNudgeSlots.Count > 0)
            {
                List<CardSlot> currentRowSlots = resolvedNudgeInBattle ? battleSlots : bagSlots;
                for (int index = 0; index < resolvedNudgeSlots.Count; index++)
                {
                    CardSlot nudged = resolvedNudgeSlots[index];
                    if (nudged.Card == null || nudged.Card.Uid == draggedUid)
                    {
                        continue;
                    }

                    if (TryFindCardSlot(currentRowSlots, nudged.Card.Uid, out CardSlot current) &&
                        current.Column == nudged.Column)
                    {
                        continue;
                    }

                    activeDisplacements.Add(new CardDisplacementPreview
                    {
                        CardUid = nudged.Card.Uid,
                        TargetInBattle = resolvedNudgeInBattle,
                        TargetColumn = nudged.Column
                    });
                }
            }
            else if (drop.Valid && drop.IsSwap && resolvedSwapSlots.Count > 0 && swapPrimaryCardUid > 0)
            {
                BuildSwapDisplacementPreview(draggedUid, activeDisplacements);
            }

            for (int index = 0; index < activeDisplacements.Count; index++)
            {
                CardDisplacementPreview item = activeDisplacements[index];
                if (item.CardUid == draggedUid)
                {
                    continue;
                }

                if (!motionsByUid.TryGetValue(item.CardUid, out CardBandCardMotion targetMotion) ||
                    targetMotion == null)
                {
                    continue;
                }

                nextDisplacedCardUids.Add(item.CardUid);
                RectTransform destRow = item.TargetInBattle ? battleRow : bagRow;
                Vector2 destPos = new Vector2(ColumnX(item.TargetColumn, item.TargetInBattle), 0f);
                bool crossRow = targetMotion.InBattle != item.TargetInBattle;
                targetMotion.SetPreviewDisplacement(destRow, destPos, crossRow);
            }

            foreach (int prevUid in displacedCardUids)
            {
                if (!nextDisplacedCardUids.Contains(prevUid) &&
                    motionsByUid.TryGetValue(prevUid, out CardBandCardMotion prevMotion) &&
                    prevMotion != null)
                {
                    prevMotion.ClearPreviewDisplacement(immediate: false);
                }
            }

            displacedCardUids.Clear();
            foreach (int uid in nextDisplacedCardUids)
            {
                displacedCardUids.Add(uid);
            }
        }

        private void ClearPreviewDisplacements(bool immediate)
        {
            if (displacedCardUids.Count == 0)
            {
                return;
            }

            foreach (int uid in displacedCardUids)
            {
                if (motionsByUid.TryGetValue(uid, out CardBandCardMotion motion) && motion != null)
                {
                    motion.ClearPreviewDisplacement(immediate);
                }
            }

            displacedCardUids.Clear();
            activeDisplacements.Clear();
        }

        /// <summary>
        /// 按内核 PlayerCardCollection.TrySwapWithCards 的同款相对列位公式，
        /// 算出当前拖拽落点会影响到的每张其他卡牌的预期落位。
        /// </summary>
        private void BuildSwapDisplacementPreview(int draggedUid, List<CardDisplacementPreview> output)
        {
            bool primaryInBattle = TryFindCardSlot(battleSlots, swapPrimaryCardUid, out CardSlot primarySlot);
            if (!primaryInBattle && !TryFindCardSlot(bagSlots, swapPrimaryCardUid, out primarySlot))
            {
                return;
            }

            if (primarySlot.Card == null || resolvedSwapSlots.Count == 0)
            {
                return;
            }

            int firstTargetUid = resolvedSwapSlots[0].Card != null ? resolvedSwapSlots[0].Card.Uid : -1;
            bool targetInBattle = TryFindCardSlot(battleSlots, firstTargetUid, out _);
            if (!targetInBattle && !TryFindCardSlot(bagSlots, firstTargetUid, out _))
            {
                return;
            }

            int minTargetColumn = int.MaxValue;
            int maxTargetRight = int.MinValue;
            for (int index = 0; index < resolvedSwapSlots.Count; index++)
            {
                CardSlot s = resolvedSwapSlots[index];
                if (s.Column < minTargetColumn)
                {
                    minTargetColumn = s.Column;
                }

                if (s.RightColumn > maxTargetRight)
                {
                    maxTargetRight = s.RightColumn;
                }
            }

            int neededSize = System.Math.Max(1, primarySlot.Card.Definition.SlotSize);
            bool packDisplacedTargets =
                swapDisplacedTargetColumn >= 0 &&
                (maxTargetRight - minTargetColumn + 1 > neededSize);
            int resolvedTargetColumn = swapTargetColumn >= 0 ? swapTargetColumn : minTargetColumn;
            int targetRight = resolvedTargetColumn + neededSize - 1;
            int sourceCol = primarySlot.Column;
            int sourceRight = primarySlot.RightColumn;
            bool sameRow = primaryInBattle == targetInBattle;
            bool intervalsOverlap = swapDisplacedTargetColumn < 0 && sameRow && sourceCol <= targetRight && resolvedTargetColumn <= sourceRight;

            // 主卡本身若不是当前正拖着的卡（例如拖小卡换大卡），主卡会滑向 resolvedTargetColumn
            if (swapPrimaryCardUid != draggedUid)
            {
                output.Add(new CardDisplacementPreview
                {
                    CardUid = swapPrimaryCardUid,
                    TargetInBattle = targetInBattle,
                    TargetColumn = resolvedTargetColumn
                });
            }

            List<CardSlot> orderedTargets = new List<CardSlot>(resolvedSwapSlots);
            orderedTargets.Sort((a, b) => a.Column.CompareTo(b.Column));
            int nextPackedCol = swapDisplacedTargetColumn;
            for (int index = 0; index < orderedTargets.Count; index++)
            {
                CardSlot targetSlot = orderedTargets[index];
                if (targetSlot.Card == null)
                {
                    continue;
                }

                int destCol;
                if (swapDisplacedTargetColumn >= 0)
                {
                    if (packDisplacedTargets)
                    {
                        destCol = nextPackedCol;
                        nextPackedCol += System.Math.Max(1, targetSlot.Card.Definition.SlotSize);
                    }
                    else
                    {
                        destCol = swapDisplacedTargetColumn + (targetSlot.Column - minTargetColumn);
                    }
                }
                else if (!intervalsOverlap)
                {
                    destCol = sourceCol + (targetSlot.Column - resolvedTargetColumn);
                }
                else if (resolvedTargetColumn > sourceCol)
                {
                    int newlyCoveredStart = sourceRight + 1;
                    destCol = sourceCol + (targetSlot.Column - newlyCoveredStart);
                }
                else
                {
                    destCol = (resolvedTargetColumn + neededSize) + (targetSlot.Column - resolvedTargetColumn);
                }

                if (targetSlot.Card.Uid == draggedUid)
                {
                    continue;
                }

                output.Add(new CardDisplacementPreview
                {
                    CardUid = targetSlot.Card.Uid,
                    TargetInBattle = primaryInBattle,
                    TargetColumn = destCol
                });
            }
        }

        private int FindCardColumn(int cardUid, bool inBattle)
        {
            List<CardSlot> list = inBattle ? battleSlots : bagSlots;
            if (TryFindCardSlot(list, cardUid, out CardSlot slot))
            {
                return slot.Column;
            }

            return -1;
        }

        private void ApplySelectionDimMasks(int selectedUid)
        {
            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion == null)
                {
                    continue;
                }

                motion.SetDimmed(selectedUid > 0 && motion.CardUid != selectedUid, SelectionDimAlpha);
            }
        }

        private void SnapDetachedDragWidgetIfPending()
        {
            // 联机模式下 Submit* 仅发包等待房主确认而不会立即重绘；
            // 必须立刻把脱壳到 BoardHUD 的卡牌归位，防止 RTT 期间浮空挡交互或在进入战斗时滞留于战斗画面上。
            if (dragDetachedWidget && !isCombatMode && lastPlayer != null)
            {
                Refresh(lastPlayer);
            }
        }

        private DropResolution ResolveDrop(
            CardInstance card,
            bool sourceInBattle,
            RectTransform cardRect,
            PointerEventData eventData)
        {
            resolvedSwapSlots.Clear();
            resolvedNudgeSlots.Clear();
            hasResolvedNudge = false;
            resolvedNudgeInBattle = false;
            swapPrimaryCardUid = 0;
            swapTargetColumn = -1;
            swapDisplacedTargetColumn = -1;
            if (card == null || eventData == null)
            {
                return default;
            }

            RectTransform targetRow = null;
            List<CardSlot> targetSlots = null;
            int targetCapacity = 0;
            bool inBattle = false;

            if (IsOverUnlockedBattleRow(eventData))
            {
                targetRow = battleRow;
                targetSlots = battleSlots;
                targetCapacity = battleCellCount;
                inBattle = true;
            }
            else if (Contains(bagRow, eventData))
            {
                targetRow = bagRow;
                targetSlots = bagSlots;
                targetCapacity = LoadoutRules.BagCapacity;
            }

            if (targetRow == null || targetSlots == null)
            {
                return default;
            }

            int size = System.Math.Max(1, card.Definition.SlotSize);
            int maxStart = targetCapacity - size;
            if (maxStart < 0)
            {
                return default;
            }

            float cardStartFloat = VisualCardStartFloat(targetRow, cardRect, eventData, targetSlots, size, targetCapacity);
            float cardCenterColFloat = cardStartFloat + size * 0.5f;
            int wanted = Mathf.Clamp(Mathf.RoundToInt(cardStartFloat), 0, maxStart);
            int pointerColumn = PointerColumnAt(targetRow, eventData, targetCapacity);

            int usedWidth = SumSlotWidth(targetSlots, card.Uid);
            bool sameRow = sourceInBattle == inBattle;
            bool directEmptyAtWanted =
                usedWidth + size <= targetCapacity &&
                !CardSlotRules.Overlaps(targetSlots, wanted, size, card.Uid);

            // 1) 落点整格区间完全空闲：直接正常落位，保留所有现有空位
            if (directEmptyAtWanted)
            {
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = wanted,
                    IsSwap = false,
                    SpanSlots = size
                };
            }

            List<CardSlot> sourceSlots = sourceInBattle ? battleSlots : bagSlots;
            int sourceCapacity = sourceInBattle ? battleCellCount : LoadoutRules.BagCapacity;
            bool hasSelfSlot = TryFindCardSlot(sourceSlots, card.Uid, out CardSlot selfSlot);

            // 1.5) 目标行总容量足够（如 4c 栏 [空@0, 2c@1..2, 空@3] 拖入 2c 到 [0..1] 或 [2..3]，或同排插队）：
            //      执行最小位移让位（Nudge），平滑挤开邻卡而不把已有卡牌踢到另一排
            if (usedWidth + size <= targetCapacity &&
                !(sameRow && hasSelfSlot && wanted == selfSlot.Column) &&
                CardSlotRules.TrySolveNudge(
                    targetSlots,
                    card.Uid,
                    size,
                    wanted,
                    targetCapacity,
                    out List<CardSlot> nudged))
            {
                resolvedNudgeSlots.AddRange(nudged);
                hasResolvedNudge = true;
                resolvedNudgeInBattle = inBattle;
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = wanted,
                    IsSwap = false,
                    SpanSlots = size
                };
            }

            // 2) 直接在 wanted 位置完整覆盖叠换：支持等宽（2c↔2c / 2c↔1c+1c / 3c↔1c+2c / 3c↔3×1c）
            //    及含空位单/多卡替换（2c↔1c+空、3c↔1c/2c/1c+空+1c），保留原相对空位
            if (!(sameRow && hasSelfSlot && wanted == selfSlot.Column) &&
                TryCollectContainedSwapSpan(
                    targetSlots,
                    targetCapacity,
                    sameRow,
                    card,
                    wanted,
                    size,
                    resolvedSwapSlots))
            {
                swapPrimaryCardUid = card.Uid;
                swapTargetColumn = wanted;
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = wanted,
                    IsSwap = true,
                    SpanSlots = size
                };
            }

            // 2.5) 局部半切重叠替换（如 2c 偏半格替换 2c，或 3c 拖到 [1..3] 替换 [0..1] 的 2c，或 3c 替换 1c+空+2c）：
            //      只要被重叠牌总宽 <= 被拖卡宽且双方容量合法，允许被拖卡精准落在 wanted，被换牌装入空出区间
            if (hasSelfSlot &&
                !(sameRow && wanted == selfSlot.Column) &&
                TryCollectOverlappingSwapSpan(
                    sourceSlots,
                    sourceCapacity,
                    targetSlots,
                    targetCapacity,
                    sameRow,
                    selfSlot,
                    card,
                    wanted,
                    size,
                    resolvedSwapSlots,
                    out int overlapDisplacedCol))
            {
                swapPrimaryCardUid = card.Uid;
                swapTargetColumn = wanted;
                swapDisplacedTargetColumn = overlapDisplacedCol;
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = wanted,
                    IsSwap = true,
                    SpanSlots = size
                };
            }

            // 3) 反向叠换（拖小卡 1c/2c 到大卡 2c/3c 上或与大卡部分重叠）：
            //    优先精准落位在玩家拖到的 wanted 列，并把大卡安放到源行相邻空位或源行最近可用空位；
            //    若源行无法单卡承接大卡，再回退等宽组换（如 1c+1c ↔ 2c、1c+2c ↔ 3c）。
            if (FindReversePartialSwap(
                    sourceSlots,
                    sourceCapacity,
                    targetSlots,
                    targetCapacity,
                    sameRow,
                    card,
                    wanted,
                    cardCenterColFloat,
                    pointerColumn,
                    out int revPartialPrimaryUid,
                    out int revPartialLargeTargetCol,
                    out int revPartialDisplacedCol,
                    out int revPartialHighlightCol,
                    out int revPartialHighlightSpan))
            {
                swapPrimaryCardUid = revPartialPrimaryUid;
                swapTargetColumn = revPartialLargeTargetCol;
                swapDisplacedTargetColumn = revPartialDisplacedCol;
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = revPartialHighlightCol,
                    IsSwap = true,
                    SpanSlots = revPartialHighlightSpan
                };
            }

            if (FindReverseGroupSwapSpan(
                    sourceSlots,
                    sourceCapacity,
                    targetSlots,
                    targetCapacity,
                    card,
                    wanted,
                    cardCenterColFloat,
                    pointerColumn,
                    out int reversePrimaryUid,
                    out int reverseColumn,
                    out int reverseSpan,
                    out int sourceGroupStart))
            {
                swapPrimaryCardUid = reversePrimaryUid;
                swapTargetColumn = sourceGroupStart;
                return new DropResolution
                {
                    Valid = true,
                    Row = targetRow,
                    InBattle = inBattle,
                    Column = reverseColumn,
                    IsSwap = true,
                    SpanSlots = reverseSpan
                };
            }

            // 4) 兜底：仅在 1 格内轻微偏手且目标行存在合法空位时贴边吸附，禁止跨越大半行远距跳格
            resolvedSwapSlots.Clear();
            swapPrimaryCardUid = 0;
            swapTargetColumn = -1;
            swapDisplacedTargetColumn = -1;

            int freeColumn = CardSlotRules.NearestFreeColumn(
                targetSlots,
                size,
                targetCapacity,
                wanted,
                card.Uid);
            bool canFitNearby =
                usedWidth + size <= targetCapacity &&
                freeColumn >= 0 &&
                Mathf.Abs(freeColumn - wanted) <= 1;
            if (!canFitNearby)
            {
                return default;
            }

            return new DropResolution
            {
                Valid = true,
                Row = targetRow,
                InBattle = inBattle,
                Column = freeColumn,
                IsSwap = false,
                SpanSlots = size
            };
        }

        private bool IsOverUnlockedBattleRow(PointerEventData eventData)
        {
            if (battleRow == null || eventData == null)
            {
                return false;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    battleRow,
                    eventData.position,
                    CameraFor(),
                    out Vector2 local))
            {
                return false;
            }

            Rect rect = battleRow.rect;
            if (local.y < rect.yMin || local.y > rect.yMax)
            {
                return false;
            }

            float startX = BattleRowStartOffset();
            float unlockedWidth = battleCellCount * SlotWidth + Mathf.Max(0, battleCellCount - 1) * SlotGap;
            return local.x >= startX && local.x <= startX + unlockedWidth;
        }

        private float VisualCardStartFloat(
            RectTransform row,
            RectTransform cardRect,
            PointerEventData eventData,
            IReadOnlyList<CardSlot> slots,
            int size,
            int capacity)
        {
            float pitch = Mathf.Max(1f, SlotWidth + SlotGap);
            float startX = row == battleRow ? BattleRowStartOffset() : 0f;
            float unscaledWidth = SlotWidth * size + SlotGap * (size - 1);

            // 优先按当前光标即时坐标 + 起拖中心偏移计算目标卡面中心，
            // 保证快速甩手松开时零阻尼滞后、逻辑落点与高亮 100% 一致。
            RectTransform spaceRect = floatingLayer != null ? floatingLayer : root;
            if (row != null && eventData != null && spaceRect != null &&
                RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    spaceRect,
                    eventData.position,
                    CameraFor(),
                    out Vector3 pointerWorld))
            {
                Vector3 instantCenterWorld = pointerWorld + dragCenterOffsetWorld;
                float visualCenterX = row.InverseTransformPoint(instantCenterWorld).x;
                return (visualCenterX - startX - unscaledWidth * 0.5f) / pitch;
            }

            if (cardRect != null && row != null)
            {
                Vector3 localCenter = new Vector3(
                    cardRect.rect.width * 0.5f,
                    -cardRect.rect.height * 0.5f,
                    0f);
                Vector3 worldCenter = cardRect.TransformPoint(localCenter);
                float visualCenterX = row.InverseTransformPoint(worldCenter).x;
                return (visualCenterX - startX - unscaledWidth * 0.5f) / pitch;
            }

            if (row != null && eventData != null &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    row,
                    eventData.position,
                    CameraFor(),
                    out Vector2 local))
            {
                return (local.x - startX - unscaledWidth * 0.5f) / pitch;
            }

            int fallback = CardSlotRules.FindFreeColumn(slots, size, capacity);
            return fallback >= 0 ? fallback : 0f;
        }

        private int PointerColumnAt(
            RectTransform row,
            PointerEventData eventData,
            int capacity)
        {
            if (row == null || eventData == null ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    row,
                    eventData.position,
                    CameraFor(),
                    out Vector2 local))
            {
                return -1;
            }

            float pitch = SlotWidth + SlotGap;
            float startX = row == battleRow ? BattleRowStartOffset() : 0f;
            int col = Mathf.FloorToInt((local.x - startX) / Mathf.Max(1f, pitch));
            return col >= 0 && col < capacity ? col : -1;
        }

        private static int SumSlotWidth(IReadOnlyList<CardSlot> slots, int ignoreUid)
        {
            if (slots == null)
            {
                return 0;
            }

            int width = 0;
            for (int index = 0; index < slots.Count; index++)
            {
                CardSlot slot = slots[index];
                if (slot.Card == null || slot.Card.Uid == ignoreUid)
                {
                    continue;
                }

                width += System.Math.Max(1, slot.Card.Definition.SlotSize);
            }

            return width;
        }

        /// <summary>
        /// 收集目标区间 [startColumn, startColumn + size - 1] 内所有被完整覆盖的目标牌（允许含空位，总宽 1..size）。
        /// 任意一张目标牌被半截切开、或跨行容量超限，均返回 false。
        /// </summary>
        private static bool TryCollectContainedSwapSpan(
            IReadOnlyList<CardSlot> targetSlots,
            int targetCapacity,
            bool sameRow,
            CardInstance draggedCard,
            int startColumn,
            int size,
            List<CardSlot> output)
        {
            output.Clear();
            if (targetSlots == null || draggedCard == null || startColumn < 0 || startColumn + size > targetCapacity)
            {
                return false;
            }

            int right = startColumn + size - 1;
            int containedWidth = 0;
            int totalTargetUsed = 0;

            for (int index = 0; index < targetSlots.Count; index++)
            {
                CardSlot slot = targetSlots[index];
                if (slot.Card == null)
                {
                    continue;
                }

                int slotW = System.Math.Max(1, slot.Card.Definition.SlotSize);
                totalTargetUsed += slotW;

                if (slot.Card.Uid == draggedCard.Uid)
                {
                    continue;
                }

                if (slot.Column <= right && slot.RightColumn >= startColumn)
                {
                    // 必须整卡落在 [startColumn, right] 内，不能切开半张牌
                    if (slot.Column < startColumn || slot.RightColumn > right)
                    {
                        output.Clear();
                        return false;
                    }

                    containedWidth += slotW;
                    output.Add(slot);
                }
            }

            if (output.Count == 0 || containedWidth <= 0 || containedWidth > size)
            {
                output.Clear();
                return false;
            }

            if (!sameRow && totalTargetUsed - containedWidth + size > targetCapacity)
            {
                output.Clear();
                return false;
            }

            return true;
        }

        /// <summary>
        /// 收集与 [startColumn, startColumn + size - 1] 存在重叠（允许边缘半切）且总宽 <= size 的目标牌，
        /// 让被拖卡精准落在 startColumn，同时把被换牌放回源行空出位置（同排则寻找不重叠的最近空位）。
        /// </summary>
        private static bool TryCollectOverlappingSwapSpan(
            IReadOnlyList<CardSlot> sourceSlots,
            int sourceCapacity,
            IReadOnlyList<CardSlot> targetSlots,
            int targetCapacity,
            bool sameRow,
            CardSlot selfSlot,
            CardInstance draggedCard,
            int startColumn,
            int size,
            List<CardSlot> output,
            out int displacedTargetCol)
        {
            output.Clear();
            displacedTargetCol = -1;
            if (targetSlots == null || sourceSlots == null || draggedCard == null ||
                startColumn < 0 || startColumn + size > targetCapacity)
            {
                return false;
            }

            int right = startColumn + size - 1;
            int overlappedWidth = 0;
            int totalTargetUsed = 0;
            int minCol = int.MaxValue;
            int maxRight = int.MinValue;

            for (int index = 0; index < targetSlots.Count; index++)
            {
                CardSlot slot = targetSlots[index];
                if (slot.Card == null)
                {
                    continue;
                }

                int slotW = System.Math.Max(1, slot.Card.Definition.SlotSize);
                totalTargetUsed += slotW;

                if (slot.Card.Uid == draggedCard.Uid)
                {
                    continue;
                }

                if (slot.Column <= right && slot.RightColumn >= startColumn)
                {
                    overlappedWidth += slotW;
                    if (slot.Column < minCol) minCol = slot.Column;
                    if (slot.RightColumn > maxRight) maxRight = slot.RightColumn;
                    output.Add(slot);
                }
            }

            if (output.Count == 0 || overlappedWidth <= 0 || overlappedWidth > size)
            {
                output.Clear();
                return false;
            }

            if (!sameRow && totalTargetUsed - overlappedWidth + size > targetCapacity)
            {
                output.Clear();
                return false;
            }

            output.Sort((a, b) => a.Column.CompareTo(b.Column));
            int rawSpan = maxRight - minCol + 1;
            int neededDisplacedSpan = rawSpan <= size ? rawSpan : overlappedWidth;

            if (!sameRow)
            {
                // 跨行时直接放入被拖卡在源行空出的精确起始列
                if (selfSlot.Column < 0 || selfSlot.Column + neededDisplacedSpan > sourceCapacity)
                {
                    output.Clear();
                    return false;
                }

                displacedTargetCol = selfSlot.Column;
                return true;
            }

            // 同排时在 sourceSlots 中寻找不与 [startColumn, right] 及非参与卡牌重叠的最近空位
            HashSet<int> participantUids = new HashSet<int> { draggedCard.Uid };
            for (int i = 0; i < output.Count; i++)
            {
                participantUids.Add(output[i].Card.Uid);
            }

            int bestCol = -1;
            int bestDist = int.MaxValue;
            for (int col = 0; col <= sourceCapacity - neededDisplacedSpan; col++)
            {
                int colRight = col + neededDisplacedSpan - 1;
                if (col <= right && colRight >= startColumn)
                {
                    continue;
                }

                bool blocked = false;
                for (int i = 0; i < sourceSlots.Count; i++)
                {
                    CardSlot s = sourceSlots[i];
                    if (s.Card == null || participantUids.Contains(s.Card.Uid))
                    {
                        continue;
                    }

                    if (s.Column <= colRight && s.RightColumn >= col)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (blocked)
                {
                    continue;
                }

                int dist = Mathf.Abs(col - selfSlot.Column);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestCol = col;
                }
            }

            if (bestCol < 0)
            {
                output.Clear();
                return false;
            }

            displacedTargetCol = bestCol;
            return true;
        }

        /// <summary>
        /// 拖小卡（1c/2c）到大卡（2c/3c）上或与大卡部分重叠时的单卡替换：
        /// 支持小卡精准落在玩家期望的 wanted 列（例如 4c 栏 [0..2] 被 3c 占位时拖 2c 到 [2..3]），
        /// 大卡优先放入源行紧邻小卡原位的空位，若被邻居阻挡则回退源行最近合法连续空位。
        /// </summary>
        private bool FindReversePartialSwap(
            IReadOnlyList<CardSlot> sourceSlots,
            int sourceCapacity,
            IReadOnlyList<CardSlot> targetSlots,
            int targetCapacity,
            bool sameRow,
            CardInstance draggedCard,
            int wantedColumn,
            float cardCenterColFloat,
            int pointerColumn,
            out int primaryLargeCardUid,
            out int largeCardTargetColumn,
            out int displacedSmallTargetColumn,
            out int highlightColumn,
            out int highlightSpan)
        {
            resolvedSwapSlots.Clear();
            primaryLargeCardUid = 0;
            largeCardTargetColumn = -1;
            displacedSmallTargetColumn = -1;
            highlightColumn = -1;
            highlightSpan = 0;

            if (!TryFindCardSlot(sourceSlots, draggedCard.Uid, out CardSlot sourceSlot) ||
                targetSlots == null ||
                targetCapacity <= 0)
            {
                return false;
            }

            int draggedSize = System.Math.Max(1, draggedCard.Definition.SlotSize);
            int wantedRight = wantedColumn + draggedSize - 1;
            if (wantedColumn < 0 || wantedRight >= targetCapacity)
            {
                return false;
            }

            // 1) 优先按被拖卡牌实际覆盖的区间 [wantedColumn, wantedRight] 扫描重叠牌：
            //    只要恰好只与一张更大的卡牌重叠（例如 4c 下 3c 占 [0..2]，2c 拖到 [2..3]），
            //    就允许 2c 精准落在 [2..3]，不再漏检大卡也不再强塞到 [0..1]。
            CardSlot targetSlot = default;
            int overlapCount = 0;
            for (int index = 0; index < targetSlots.Count; index++)
            {
                CardSlot slot = targetSlots[index];
                if (slot.Card == null || slot.Card.Uid == draggedCard.Uid)
                {
                    continue;
                }

                if (slot.Column <= wantedRight && slot.RightColumn >= wantedColumn)
                {
                    overlapCount++;
                    targetSlot = slot;
                }
            }

            bool foundTarget =
                overlapCount == 1 &&
                targetSlot.Card != null &&
                targetSlot.Card.Definition.SlotSize > draggedSize;

            if (!foundTarget)
            {
                // 仅当区间内无其他杂牌冲突时，才按中心/光标做补充探测
                if (overlapCount > 1)
                {
                    return false;
                }

                int centerProbe = Mathf.FloorToInt(cardCenterColFloat);
                foundTarget =
                    centerProbe >= 0 &&
                    centerProbe < targetCapacity &&
                    TryFindSlotAtColumn(targetSlots, centerProbe, out targetSlot) &&
                    targetSlot.Card != null &&
                    targetSlot.Card.Uid != draggedCard.Uid &&
                    targetSlot.Card.Definition.SlotSize > draggedSize;

                if (!foundTarget &&
                    pointerColumn >= 0 &&
                    pointerColumn < targetCapacity &&
                    TryFindSlotAtColumn(targetSlots, pointerColumn, out targetSlot) &&
                    targetSlot.Card != null &&
                    targetSlot.Card.Uid != draggedCard.Uid &&
                    targetSlot.Card.Definition.SlotSize > draggedSize)
                {
                    foundTarget = true;
                }

                if (!foundTarget)
                {
                    return false;
                }

                // 校验 wantedColumn 区间是否除该大卡外无其他遮挡
                for (int index = 0; index < targetSlots.Count; index++)
                {
                    CardSlot s = targetSlots[index];
                    if (s.Card == null ||
                        s.Card.Uid == draggedCard.Uid ||
                        s.Card.Uid == targetSlot.Card.Uid)
                    {
                        continue;
                    }

                    if (s.Column <= wantedRight && s.RightColumn >= wantedColumn)
                    {
                        return false;
                    }
                }
            }

            int largeSize = System.Math.Max(1, targetSlot.Card.Definition.SlotSize);
            if (!sameRow)
            {
                int sourceUsed = SumSlotWidth(sourceSlots, -1);
                if (sourceUsed - draggedSize + largeSize > sourceCapacity)
                {
                    return false;
                }

                // 先在源行紧邻原小卡的位置寻找承接大卡的列（移动距离最小）
                int minAdj = Mathf.Max(0, sourceSlot.RightColumn - largeSize + 1);
                int maxAdj = Mathf.Min(sourceSlot.Column, sourceCapacity - largeSize);
                int bestStart = -1;
                int bestDist = int.MaxValue;

                for (int start = minAdj; start <= maxAdj; start++)
                {
                    int end = start + largeSize - 1;
                    bool blocked = false;
                    for (int i = 0; i < sourceSlots.Count; i++)
                    {
                        CardSlot s = sourceSlots[i];
                        if (s.Card == null || s.Card.Uid == draggedCard.Uid)
                        {
                            continue;
                        }

                        if (s.Column <= end && s.RightColumn >= start)
                        {
                            blocked = true;
                            break;
                        }
                    }

                    if (blocked)
                    {
                        continue;
                    }

                    int dist = Mathf.Abs(start - sourceSlot.Column);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestStart = start;
                    }
                }

                // 若原小卡两旁被邻居挡住，则回退搜索源行（移除小卡后）任意最近的合法连续空位
                if (bestStart < 0)
                {
                    bestStart = CardSlotRules.NearestFreeColumn(
                        sourceSlots,
                        largeSize,
                        sourceCapacity,
                        sourceSlot.Column,
                        draggedCard.Uid);
                }

                if (bestStart < 0)
                {
                    return false;
                }

                resolvedSwapSlots.Add(sourceSlot);
                primaryLargeCardUid = targetSlot.Card.Uid;
                largeCardTargetColumn = bestStart;
                displacedSmallTargetColumn = wantedColumn;
                highlightColumn = wantedColumn;
                highlightSpan = draggedSize;
                return true;
            }
            else
            {
                // 同排替换：小卡落到 wantedColumn，大卡挪到同排内不与 [wantedColumn, wantedRight] 及其他牌重叠的最近空位
                int bestStart = -1;
                int bestDist = int.MaxValue;
                for (int start = 0; start <= sourceCapacity - largeSize; start++)
                {
                    int end = start + largeSize - 1;
                    if (start == targetSlot.Column && wantedColumn == sourceSlot.Column)
                    {
                        continue;
                    }

                    if (start <= wantedRight && end >= wantedColumn)
                    {
                        continue;
                    }

                    bool blocked = false;
                    for (int i = 0; i < sourceSlots.Count; i++)
                    {
                        CardSlot s = sourceSlots[i];
                        if (s.Card == null ||
                            s.Card.Uid == draggedCard.Uid ||
                            s.Card.Uid == targetSlot.Card.Uid)
                        {
                            continue;
                        }

                        if (s.Column <= end && s.RightColumn >= start)
                        {
                            blocked = true;
                            break;
                        }
                    }

                    if (blocked)
                    {
                        continue;
                    }

                    int dist = Mathf.Abs(start - sourceSlot.Column) * 10 + Mathf.Abs(start - targetSlot.Column);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestStart = start;
                    }
                }

                if (bestStart < 0)
                {
                    return false;
                }

                resolvedSwapSlots.Add(sourceSlot);
                primaryLargeCardUid = targetSlot.Card.Uid;
                largeCardTargetColumn = bestStart;
                displacedSmallTargetColumn = wantedColumn;
                highlightColumn = wantedColumn;
                highlightSpan = draggedSize;
                return true;
            }
        }

        private static bool TryCollectExactSpan(
            IReadOnlyList<CardSlot> slots,
            int draggedUid,
            int startColumn,
            int size,
            List<CardSlot> output)
        {
            output.Clear();
            int right = startColumn + size - 1;
            int totalWidth = 0;

            for (int index = 0; index < slots.Count; index++)
            {
                CardSlot slot = slots[index];
                if (slot.Card == null)
                {
                    continue;
                }

                if (slot.Column <= right && slot.RightColumn >= startColumn)
                {
                    if (slot.Card.Uid == draggedUid ||
                        slot.Column < startColumn ||
                        slot.RightColumn > right)
                    {
                        output.Clear();
                        return false;
                    }

                    totalWidth += System.Math.Max(1, slot.Card.Definition.SlotSize);
                    output.Add(slot);
                }
            }

            if (output.Count == 0 || totalWidth != size)
            {
                output.Clear();
                return false;
            }

            return true;
        }

        private bool FindReverseGroupSwapSpan(
            IReadOnlyList<CardSlot> sourceSlots,
            int sourceCapacity,
            IReadOnlyList<CardSlot> targetSlots,
            int targetCapacity,
            CardInstance draggedCard,
            int wantedColumn,
            float cardCenterColFloat,
            int pointerColumn,
            out int primaryCardUid,
            out int targetColumn,
            out int targetSpan,
            out int sourceGroupStart)
        {
            resolvedSwapSlots.Clear();
            primaryCardUid = 0;
            targetColumn = -1;
            targetSpan = 0;
            sourceGroupStart = -1;

            if (!TryFindCardSlot(sourceSlots, draggedCard.Uid, out CardSlot sourceSlot) ||
                targetSlots == null ||
                targetCapacity <= 0)
            {
                return false;
            }

            int draggedSize = System.Math.Max(1, draggedCard.Definition.SlotSize);
            int wantedRight = wantedColumn + draggedSize - 1;

            // 先按 [wantedColumn, wantedRight] 扫描重叠大卡，防止 2c 落到 [2..3] 时因中心落空位漏检 [0..2] 的 3c 卡
            CardSlot targetSlot = default;
            int overlapCount = 0;
            for (int index = 0; index < targetSlots.Count; index++)
            {
                CardSlot slot = targetSlots[index];
                if (slot.Card == null || slot.Card.Uid == draggedCard.Uid)
                {
                    continue;
                }

                if (slot.Column <= wantedRight && slot.RightColumn >= wantedColumn)
                {
                    overlapCount++;
                    targetSlot = slot;
                }
            }

            bool foundTarget =
                overlapCount == 1 &&
                targetSlot.Card != null &&
                targetSlot.Card.Definition.SlotSize > draggedSize;

            if (!foundTarget)
            {
                int centerProbe = Mathf.FloorToInt(cardCenterColFloat);
                foundTarget =
                    centerProbe >= 0 &&
                    centerProbe < targetCapacity &&
                    TryFindSlotAtColumn(targetSlots, centerProbe, out targetSlot) &&
                    targetSlot.Card != null &&
                    targetSlot.Card.Uid != draggedCard.Uid &&
                    targetSlot.Card.Definition.SlotSize > draggedSize;

                if (!foundTarget &&
                    pointerColumn >= 0 &&
                    pointerColumn < targetCapacity &&
                    TryFindSlotAtColumn(targetSlots, pointerColumn, out targetSlot) &&
                    targetSlot.Card != null &&
                    targetSlot.Card.Uid != draggedCard.Uid &&
                    targetSlot.Card.Definition.SlotSize > draggedSize)
                {
                    foundTarget = true;
                }
            }

            if (!foundTarget)
            {
                return false;
            }

            int neededWidth = System.Math.Max(1, targetSlot.Card.Definition.SlotSize);
            int minStart = Mathf.Max(0, sourceSlot.RightColumn - neededWidth + 1);
            int maxStart = Mathf.Min(sourceSlot.Column, sourceCapacity - neededWidth);
            if (minStart > maxStart)
            {
                return false;
            }

            bool sameRow = ReferenceEquals(sourceSlots, targetSlots);
            int excludeUid = sameRow ? targetSlot.Card.Uid : -1;

            // 从被拖卡牌本身向右展开优先（其次向左补足），保证悬停目标牌时选中的源牌组稳定不闪烁。
            int bestStart = -1;
            int bestShift = int.MaxValue;
            for (int start = minStart; start <= maxStart; start++)
            {
                if (!TryCollectExactSpan(sourceSlots, excludeUid, start, neededWidth, scratchSwapSlots))
                {
                    continue;
                }

                int shift = Mathf.Abs(start - sourceSlot.Column);
                if (shift < bestShift ||
                    (shift == bestShift && start == sourceSlot.Column))
                {
                    bestShift = shift;
                    bestStart = start;
                    resolvedSwapSlots.Clear();
                    for (int idx = 0; idx < scratchSwapSlots.Count; idx++)
                    {
                        resolvedSwapSlots.Add(scratchSwapSlots[idx]);
                    }
                }
            }

            if (bestStart < 0 || resolvedSwapSlots.Count == 0)
            {
                return false;
            }

            primaryCardUid = targetSlot.Card.Uid;
            targetColumn = targetSlot.Column;
            targetSpan = neededWidth;
            sourceGroupStart = bestStart;
            return true;
        }

        private static bool TryFindCardSlot(
            IReadOnlyList<CardSlot> slots,
            int cardUid,
            out CardSlot foundSlot)
        {
            if (slots != null)
            {
                for (int index = 0; index < slots.Count; index++)
                {
                    CardSlot slot = slots[index];
                    if (slot.Card != null && slot.Card.Uid == cardUid)
                    {
                        foundSlot = slot;
                        return true;
                    }
                }
            }

            foundSlot = default;
            return false;
        }

        private static bool TryFindSlotAtColumn(
            IReadOnlyList<CardSlot> slots,
            int column,
            out CardSlot foundSlot)
        {
            if (slots != null && column >= 0)
            {
                for (int index = 0; index < slots.Count; index++)
                {
                    CardSlot slot = slots[index];
                    if (slot.Card != null && slot.Column <= column && slot.RightColumn >= column)
                    {
                        foundSlot = slot;
                        return true;
                    }
                }
            }

            foundSlot = default;
            return false;
        }

        public void ToggleTooltip(CardBandDragHandler handler, Vector2 screenPosition)
        {
            if (handler == null || handler.Card == null)
            {
                return;
            }

            if (IsIntroBlockingInput || dragging != null)
            {
                return;
            }

            IReadOnlyList<CardSlot> rowSlots = handler.InBattle
                ? (isCombatMode && combatOverrideSlots != null ? combatOverrideSlots : battleSlots)
                : bagSlots;
            int ownerWins = isCombatMode
                ? combatOverrideWins
                : (lastPlayer != null ? lastPlayer.Wins : 0);
            int ownerRegeneration = isCombatMode ? combatOwnerRegeneration : 0;
            CardText.CardModifierContext modifiers = handler.InBattle
                ? CardText.CardModifierContext.FromLoadout(
                    handler.Card, rowSlots, ownerWins, ownerRegeneration)
                : CardText.CardModifierContext.FromInstance(handler.Card);

            // 战斗回放期间保持原有纯详情查看（不上浮、不压暗）
            if (isCombatMode)
            {
                CardTooltipHost.Toggle(
                    CardTooltipHost.CanvasRect(root),
                    font,
                    handler.Card.Definition,
                    screenPosition,
                    CameraFor(),
                    currentValue: lastPlayer != null
                        ? lastPlayer.SaleValue(handler.Card)
                        : handler.Card.Value,
                    anchor: handler.gameObject,
                    ownedTotalValue: lastPlayer != null
                        ? lastPlayer.OwnedTotalCardValue()
                        : (int?)null,
                    modifiers: modifiers);
                return;
            }

            int clickedUid = handler.Card.Uid;
            if (selectedCardUid == clickedUid)
            {
                ClearSelection(hideTooltip: true, immediate: false);
                return;
            }

            // 切换选中卡：旧卡平滑落回，新卡浮起并展开 3D 悬浮 + 其余卡压暗 + 信息栏匹配淡入
            if (selectedCardUid > 0 &&
                motionsByUid.TryGetValue(selectedCardUid, out CardBandCardMotion prevMotion) &&
                prevMotion != null)
            {
                prevMotion.ExitSelected(immediate: false);
            }

            selectedCardUid = clickedUid;
            EnsureFloatingLayer();
            CardBandCardMotion nextMotion = handler.GetComponent<CardBandCardMotion>();
            RectTransform anchorRect = handler.transform as RectTransform;
            if (nextMotion != null)
            {
                nextMotion.EnterSelected();
            }

            ApplySelectionDimMasks(selectedCardUid);

            CardTooltipHost.Show(
                CardTooltipHost.CanvasRect(root),
                font,
                handler.Card.Definition,
                screenPosition,
                CameraFor(),
                currentValue: lastPlayer != null
                    ? lastPlayer.SaleValue(handler.Card)
                    : handler.Card.Value,
                anchor: handler.gameObject,
                ownedTotalValue: lastPlayer != null
                    ? lastPlayer.OwnedTotalCardValue()
                    : (int?)null,
                modifiers: modifiers,
                anchorRect: anchorRect);
        }

        public void HideTooltip()
        {
            ClearSelection(hideTooltip: true, immediate: true);
        }

        private bool Contains(RectTransform rect, PointerEventData eventData)
        {
            return RectTransformUtility.RectangleContainsScreenPoint(rect, eventData.position, CameraFor());
        }

        /// <summary>出售热区放一点余量，免得差几个像素就判成"没拖到"。</summary>
        private bool ContainsPadded(
            RectTransform rect,
            PointerEventData eventData,
            float padding)
        {
            if (rect == null || eventData == null)
            {
                return false;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    eventData.position,
                    CameraFor(),
                    out Vector2 local))
            {
                return false;
            }

            Rect bounds = rect.rect;
            float pad = padding / Mathf.Max(0.0001f, scale);
            return local.x >= bounds.xMin - pad &&
                local.x <= bounds.xMax + pad &&
                local.y >= bounds.yMin - pad &&
                local.y <= bounds.yMax + pad;
        }

        private Camera CameraFor()
        {
            Canvas canvas = root.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                return canvas.worldCamera;
            }

            return null;
        }

        // ---- combat mode -------------------------------------------------

        public void EnterCombatMode(
            int maxHealth,
            int level,
            IReadOnlyList<CardSlot> combatSlots,
            int ownerWins = 0)
        {
            CompleteIntroSlideImmediate();
            CancelBattleExpandAnimation();
            ClearSelection(hideTooltip: true, immediate: true);
            ClearPreviewDisplacements(immediate: true);
            CleanupActiveTearPlaybacks();

            // 若倒计时归零瞬间玩家仍在拖拽，先把待刷新落地（触发开战删牌撕碎与战后替换记录），再进入战斗态
            bool hasDetachedBagWidget = false;
            if (bagRow != null)
            {
                for (int index = 0; index < bagWidgets.Count; index++)
                {
                    GameObject widget = bagWidgets[index];
                    if (widget != null && widget.transform.parent != bagRow)
                    {
                        hasDetachedBagWidget = true;
                        break;
                    }
                }
            }

            bool draggedWasBagCard = false;
            if (dragging != null || dragDetachedWidget || hasDetachedBagWidget)
            {
                draggedWasBagCard =
                    hasDetachedBagWidget ||
                    (draggingHandler != null &&
                     bagWidgets.Contains(draggingHandler.gameObject));
                if (draggingHandler != null)
                {
                    draggingHandler.ResetAfterCancelledDrag();
                }

                UpdateSellZoneVisual(sellImage, sellLabel, false, true);
                UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, false, true);
                dragging = null;
                draggingHandler = null;
                dragDetachedWidget = false;
                HideSlotDropHighlight();

                if (pendingRefreshDuringDrag && lastPlayer != null)
                {
                    pendingRefreshDuringDrag = false;
                    Refresh(lastPlayer);
                    draggedWasBagCard = false;
                }
            }

            // 战斗开场同步结算的战后替换（如瘟疫表征）与战后召回（如超级修复）在此帧刚生成就被切入战斗，
            // 暂存下来待战斗回放结束退出战斗态时再播，避免第 0 帧被直接销毁导致动画完全消失。
            StashInterruptedEffectsForPostCombat();
            CleanupActiveAcquireFlights();
            SyncAcquireFlightLayerOrder();
            CardHoverLift.ReleaseAll();
            for (int index = 0; index < allMotions.Count; index++)
            {
                CardBandCardMotion motion = allMotions[index];
                if (motion != null)
                {
                    motion.StopRejectFlashImmediate();
                    motion.SnapToHomeImmediate();
                }
            }

            activeFlyBackCount = 0;
            motionsByUid.Clear();
            allMotions.Clear();

            // BeginDrag 会把卡牌提到顶层画布；若切进战斗时正拖着预备栏卡牌（或联机脱壳未归位），
            // 或存在暂存的战后替换/召回卡需要在战斗期间保留战前视觉，则重建预备栏。
            bool needPreCombatBagDisplay =
                deferredPostCombatReplaces.Count > 0 || deferredPostCombatAcquires.Count > 0;
            if ((draggedWasBagCard || needPreCombatBagDisplay) && lastPlayer != null && bagRow != null)
            {
                ClearWidgets(bagWidgets);
                List<CardSlot> bagDisplay = needPreCombatBagDisplay
                    ? BuildPreCombatBagDisplaySlots(lastPlayer.BagSlots)
                    : lastPlayer.BagSlots.ToList();
                RenderRow(
                    bagRow,
                    bagCells,
                    bagWidgets,
                    bagDisplay,
                    false,
                    LoadoutRules.BagCapacity);
            }

            if (collapsed)
            {
                collapsed = false;
                isAnimatingDrawer = false;
                animatedBandHeight = expandedBandHeight;
                targetBandHeight = expandedBandHeight;
                handleLabel.text = "▾";
                TriangleGraphic tri = root.Find("Handle/DrawerHandleTab/TriangleIcon")?.GetComponent<TriangleGraphic>();
                tri?.SetPointUp(false);
                SetDrawerContentsActive(true);
                SetBandHeight(expandedBandHeight);
                LayoutRows(expandedBandHeight);
            }

            isCombatMode = true;
            hasRenderSignature = false;
            combatOverrideSlots = combatSlots;
            combatOverrideLevel = Mathf.Max(1, level);
            combatOverrideWins = Mathf.Max(0, ownerWins);
            combatOwnerRegeneration = 0;

            RectMask2D mask = root.GetComponent<RectMask2D>();
            if (mask != null)
            {
                mask.enabled = false;
            }

            EnsureCombatHealthBar();
            EnsureHealthBarBehindBattleRow();
            combatHealthBar?.SetValues(maxHealth, maxHealth, 0);
            DetachSellZonesBehindBand();

            int capacity = combatOverrideLevel >= 6
                ? 10
                : LoadoutRules.GetBattleCapacity(combatOverrideLevel);
            battleCellCount = capacity;
            ClearWidgets(battleWidgets);
            selfCombatCards.Clear();
            List<CardSlot> renderSlots = combatOverrideSlots != null
                ? combatOverrideSlots.ToList()
                : new List<CardSlot>();
            RenderRow(battleRow, battleCells, battleWidgets, renderSlots, true, capacity);
            ApplyCombatGeometry(combatRevealT);
        }

        public void ExitCombatMode()
        {
            if (!isCombatMode)
            {
                return;
            }

            isCombatMode = false;
            combatOverrideSlots = null;
            combatOverrideWins = 0;
            combatOwnerRegeneration = 0;
            for (int i = 0; i < selfCombatCards.Count; i++)
            {
                selfCombatCards[i]?.ResetTransform();
            }

            selfCombatCards.Clear();
            if (lastPlayer != null)
            {
                Refresh(lastPlayer);
                LaunchDeferredPostCombatEffects(CombatRevealDuration);
            }
        }

        public void ForceExitCombatImmediate()
        {
            isCombatMode = false;
            combatRevealT = 0f;
            combatOverrideSlots = null;
            combatOverrideWins = 0;
            combatOwnerRegeneration = 0;
            selfCombatCards.Clear();
            if (combatHealthBar != null)
            {
                combatHealthBar.SetRevealedHeight(0f);
            }

            ReattachSellZones();
            RectMask2D mask = root.GetComponent<RectMask2D>();
            if (mask != null)
            {
                mask.enabled = true;
            }

            ApplyScreenLayout();
            if (lastPlayer != null)
            {
                Refresh(lastPlayer);
                LaunchDeferredPostCombatEffects(0f);
            }
        }

        private void StashInterruptedEffectsForPostCombat()
        {
            for (int i = 0; i < activeReplaceRecords.Count; i++)
            {
                ActiveReplaceRecord rec = activeReplaceRecords[i];
                if (rec.Effect == null || rec.Uid <= 0)
                {
                    continue;
                }

                rec.Effect.CancelWithoutCallback();
                bool merged = false;
                for (int j = 0; j < deferredPostCombatReplaces.Count; j++)
                {
                    if (deferredPostCombatReplaces[j].Uid == rec.Uid)
                    {
                        DeferredPostCombatReplace existing = deferredPostCombatReplaces[j];
                        existing.NewDefinition = rec.NewDefinition;
                        deferredPostCombatReplaces[j] = existing;
                        merged = true;
                        break;
                    }
                }

                if (!merged)
                {
                    deferredPostCombatReplaces.Add(new DeferredPostCombatReplace
                    {
                        Uid = rec.Uid,
                        OldDefinition = rec.OldDefinition,
                        NewDefinition = rec.NewDefinition
                    });
                }
            }

            activeReplaceRecords.Clear();

            int nowFrame = Time.frameCount;
            for (int i = 0; i < activeAcquireRecords.Count; i++)
            {
                ActiveAcquireRecord rec = activeAcquireRecords[i];
                if (rec.Flight == null || rec.Uid <= 0)
                {
                    continue;
                }

                // 仅暂存本帧同步战后结算生成的新卡飞行（如超级修复召回）
                if (nowFrame - rec.SpawnFrame <= 1)
                {
                    rec.Flight.CancelWithoutCallback();
                    bool exists = false;
                    for (int j = 0; j < deferredPostCombatAcquires.Count; j++)
                    {
                        if (deferredPostCombatAcquires[j].Uid == rec.Uid)
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        deferredPostCombatAcquires.Add(new DeferredPostCombatAcquire
                        {
                            Uid = rec.Uid,
                            OriginWorld = rec.OriginWorld,
                            SourceCardUid = rec.SourceCardUid,
                            IsUpgrade = rec.IsUpgrade
                        });
                    }
                }
            }

            activeAcquireRecords.Clear();
        }

        private List<CardSlot> BuildPreCombatBagDisplaySlots(IReadOnlyList<CardSlot> liveBagSlots)
        {
            List<CardSlot> result = new List<CardSlot>(liveBagSlots != null ? liveBagSlots.Count : 0);
            if (liveBagSlots == null)
            {
                return result;
            }

            for (int i = 0; i < liveBagSlots.Count; i++)
            {
                CardSlot slot = liveBagSlots[i];
                if (slot.Card == null)
                {
                    continue;
                }

                bool hideNewRecall = false;
                for (int j = 0; j < deferredPostCombatAcquires.Count; j++)
                {
                    if (deferredPostCombatAcquires[j].Uid == slot.Card.Uid && !deferredPostCombatAcquires[j].IsUpgrade)
                    {
                        hideNewRecall = true;
                        break;
                    }
                }

                if (hideNewRecall)
                {
                    continue;
                }

                CardDefinition preReplaceDef = null;
                for (int j = 0; j < deferredPostCombatReplaces.Count; j++)
                {
                    if (deferredPostCombatReplaces[j].Uid == slot.Card.Uid)
                    {
                        preReplaceDef = deferredPostCombatReplaces[j].OldDefinition;
                        break;
                    }
                }

                if (preReplaceDef != null)
                {
                    result.Add(new CardSlot(slot.Column, new CardInstance(slot.Card.Uid, preReplaceDef)));
                }
                else
                {
                    result.Add(slot);
                }
            }

            return result;
        }

        private void LaunchDeferredPostCombatEffects(float initialDelay)
        {
            if (deferredPostCombatReplaces.Count == 0 &&
                deferredPostCombatAcquires.Count == 0 &&
                deferredPostCombatShreds.Count == 0)
            {
                return;
            }

            RectTransform layer = EnsureAcquireFlightLayer();
            bool isCollapsedNow = collapsed || animatedBandHeight <= 10f;

            if (!isCollapsedNow && layer != null && deferredPostCombatShreds.Count > 0)
            {
                for (int i = 0; i < deferredPostCombatShreds.Count; i++)
                {
                    CardTearPlayback.SpawnInPlaceShred(layer, deferredPostCombatShreds[i], font, bonusShards: 0);
                }
            }

            if (!isCollapsedNow && layer != null && deferredPostCombatReplaces.Count > 0)
            {
                for (int i = 0; i < deferredPostCombatReplaces.Count; i++)
                {
                    DeferredPostCombatReplace entry = deferredPostCombatReplaces[i];
                    if (!TryFindLiveSlot(entry.Uid, out CardSlot liveSlot, out bool inBattle) ||
                        liveSlot.Card == null ||
                        liveSlot.Card.Definition == null)
                    {
                        continue;
                    }

                    int capturedUid = entry.Uid;
                    bool capturedInBattle = inBattle;
                    int capturedColumn = liveSlot.Column;
                    float cardW = WidthOf(liveSlot.Card);
                    float cardH = CardHeight;

                    inFlightAcquireUids.Add(capturedUid);
                    Vector3 initialCenter = root != null ? root.position : Vector3.zero;
                    if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion newlyBuilt) &&
                        newlyBuilt != null)
                    {
                        newlyBuilt.SetAcquireHidden(true);
                        initialCenter = newlyBuilt.ComputeHomeCenterWorld();
                    }

                    CardReplaceEffect spawned = null;
                    spawned = CardReplaceEffect.Spawn(
                        layer,
                        entry.OldDefinition,
                        liveSlot.Card.Definition,
                        font,
                        capturedInBattle ? BattleColor : BagColor,
                        initialCenter,
                        cardW,
                        cardH,
                        scale,
                        liveSlotCenterProvider: () =>
                        {
                            if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion live) &&
                                live != null)
                            {
                                return live.ComputeHomeCenterWorld();
                            }

                            RectTransform rowRect = capturedInBattle ? battleRow : bagRow;
                            if (rowRect != null)
                            {
                                return rowRect.TransformPoint(new Vector3(
                                    ColumnX(capturedColumn, capturedInBattle) + cardW * 0.5f,
                                    -cardH * 0.5f,
                                    0f));
                            }

                            return initialCenter;
                        },
                        onCompleted: () =>
                        {
                            RemoveActiveReplaceRecord(spawned, capturedUid);
                            inFlightAcquireUids.Remove(capturedUid);
                            if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion landed) &&
                                landed != null)
                            {
                                landed.SetAcquireHidden(false);
                            }
                        },
                        initialDelay: initialDelay);
                    if (spawned != null)
                    {
                        activeReplaceRecords.Add(new ActiveReplaceRecord
                        {
                            Effect = spawned,
                            Uid = capturedUid,
                            OldDefinition = entry.OldDefinition,
                            NewDefinition = liveSlot.Card.Definition,
                            InBattle = capturedInBattle,
                            Column = capturedColumn
                        });
                    }
                }
            }

            if (layer != null && deferredPostCombatAcquires.Count > 0)
            {
                for (int i = 0; i < deferredPostCombatAcquires.Count; i++)
                {
                    DeferredPostCombatAcquire entry = deferredPostCombatAcquires[i];
                    if (!TryFindLiveSlot(entry.Uid, out CardSlot liveSlot, out bool inBattle) ||
                        liveSlot.Card == null ||
                        liveSlot.Card.Definition == null)
                    {
                        continue;
                    }

                    int capturedUid = entry.Uid;
                    bool capturedInBattle = inBattle;
                    int capturedColumn = liveSlot.Column;
                    bool capturedIsUpgrade = entry.IsUpgrade;
                    float cardW = WidthOf(liveSlot.Card);
                    float cardH = CardHeight;

                    if (!capturedIsUpgrade)
                    {
                        inFlightAcquireUids.Add(capturedUid);
                        if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion newlyBuilt) &&
                            newlyBuilt != null)
                        {
                            newlyBuilt.SetAcquireHidden(true);
                        }
                    }

                    Vector3 originWorld = entry.OriginWorld;
                    if (entry.SourceCardUid > 0 &&
                        motionsByUid.TryGetValue(entry.SourceCardUid, out CardBandCardMotion sourceMotion) &&
                        sourceMotion != null)
                    {
                        originWorld = sourceMotion.ComputeHomeCenterWorld();
                        sourceMotion.PlayAcquireLandPop(isUpgrade: true);
                    }

                    CardAcquireFlight spawnedFlight = null;
                    spawnedFlight = CardAcquireFlight.Spawn(
                        layer,
                        liveSlot.Card.Definition,
                        font,
                        capturedInBattle ? BattleColor : BagColor,
                        cardW,
                        cardH,
                        scale,
                        originWorld,
                        staggerDelay: initialDelay + i * 0.085f,
                        isCollapsed: () => collapsed || animatedBandHeight <= 10f,
                        slotCenter: () =>
                        {
                            if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion liveMotion) &&
                                liveMotion != null)
                            {
                                return liveMotion.ComputeHomeCenterWorld();
                            }

                            RectTransform rowRect = capturedInBattle ? battleRow : bagRow;
                            if (rowRect != null)
                            {
                                return rowRect.TransformPoint(new Vector3(
                                    ColumnX(capturedColumn, capturedInBattle) + cardW * 0.5f,
                                    -cardH * 0.5f,
                                    0f));
                            }

                            return root != null ? root.position : originWorld;
                        },
                        handleTarget: ResolveDrawerHandleTabRect,
                        onArrived: landedIntoHandle =>
                        {
                            RemoveActiveAcquireRecord(spawnedFlight, capturedUid);
                            inFlightAcquireUids.Remove(capturedUid);
                            if (motionsByUid.TryGetValue(capturedUid, out CardBandCardMotion landedMotion) &&
                                landedMotion != null)
                            {
                                if (landedIntoHandle)
                                {
                                    landedMotion.SetAcquireHidden(false);
                                }
                                else
                                {
                                    landedMotion.PlayAcquireLandPop(capturedIsUpgrade);
                                }
                            }
                        });
                    if (spawnedFlight != null)
                    {
                        activeAcquireRecords.Add(new ActiveAcquireRecord
                        {
                            Flight = spawnedFlight,
                            Uid = capturedUid,
                            OriginWorld = originWorld,
                            SourceCardUid = entry.SourceCardUid,
                            IsUpgrade = capturedIsUpgrade,
                            SpawnFrame = Time.frameCount
                        });
                    }
                }
            }

            deferredPostCombatReplaces.Clear();
            deferredPostCombatAcquires.Clear();
            deferredPostCombatShreds.Clear();
        }

        private bool TryFindLiveSlot(int cardUid, out CardSlot found, out bool inBattle)
        {
            for (int i = 0; i < battleSlots.Count; i++)
            {
                if (battleSlots[i].Card != null && battleSlots[i].Card.Uid == cardUid)
                {
                    found = battleSlots[i];
                    inBattle = true;
                    return true;
                }
            }

            for (int i = 0; i < bagSlots.Count; i++)
            {
                if (bagSlots[i].Card != null && bagSlots[i].Card.Uid == cardUid)
                {
                    found = bagSlots[i];
                    inBattle = false;
                    return true;
                }
            }

            found = default;
            inBattle = false;
            return false;
        }

        public void RefreshCombatBonusBadges(int ownerRegeneration)
        {
            if (!isCombatMode || combatOverrideSlots == null)
            {
                return;
            }

            combatOwnerRegeneration = Mathf.Max(0, ownerRegeneration);
            for (int i = 0; i < selfCombatCards.Count; i++)
            {
                CombatCardRuntime runtime = selfCombatCards[i];
                if (runtime == null || runtime.Rect == null)
                {
                    continue;
                }

                string bonus = CardRowRenderer.BonusBadge(
                    combatOverrideSlots,
                    runtime.CardUid,
                    combatOverrideWins,
                    combatOwnerRegeneration);
                SyncCardBonusPlate(runtime.Rect, bonus);
            }
        }

        private void SyncCardBonusPlate(RectTransform cardRect, string bonus)
        {
            Transform existing = cardRect.Find("BonusPlate");
            if (string.IsNullOrEmpty(bonus))
            {
                if (existing != null)
                {
                    Object.Destroy(existing.gameObject);
                }

                return;
            }

            if (existing != null)
            {
                Text existingLabel = existing.Find("Bonus")?.GetComponent<Text>();
                if (existingLabel != null)
                {
                    existingLabel.text = bonus;
                }

                return;
            }

            float cardWidth = cardRect.sizeDelta.x > 1f ? cardRect.sizeDelta.x : SlotWidth;
            AddBonusBadge(cardRect, cardWidth, bonus);
        }

        public void TickCombatCards(int currentTick, float dt)
        {
            CombatCardRuntime.TickList(selfCombatCards, currentTick, dt, popDirectionY: 1f);
        }

        /// <summary>战斗内原地替换我方卡牌（如复活替换为「外置脑」），播从下而上替换动画并重置我方全部冷却。</summary>
        public void ReplaceCombatCardAndResetCooldowns(
            int oldCardUid,
            int newCardUid,
            string newCardId,
            int currentCombatTick)
        {
            CombatCardRuntime existing = null;
            int existingIndex = -1;
            for (int i = 0; i < selfCombatCards.Count; i++)
            {
                if (selfCombatCards[i] != null && selfCombatCards[i].CardUid == oldCardUid)
                {
                    existing = selfCombatCards[i];
                    existingIndex = i;
                    break;
                }
            }

            if (existing != null &&
                battleRow != null &&
                !string.IsNullOrEmpty(newCardId) &&
                CardDatabase.Instance.TryGet(newCardId, out CardDefinition newDef))
            {
                CardDefinition oldDef = null;
                if (!string.IsNullOrEmpty(existing.CardId))
                {
                    CardDatabase.Instance.TryGet(existing.CardId, out oldDef);
                }

                Vector2 oldPos = existing.BasePosition;
                Vector2 oldSize = existing.BaseSize;
                Vector3 slotCenterWorld = existing.Rect != null
                    ? existing.Rect.TransformPoint(new Vector3(existing.Rect.rect.center.x, existing.Rect.rect.center.y, 0f))
                    : battleRow.TransformPoint(new Vector3(oldPos.x + oldSize.x * 0.5f, oldPos.y - oldSize.y * 0.5f, 0f));
                GameObject oldObj = existing.Rect != null ? existing.Rect.gameObject : null;
                selfCombatCards.RemoveAt(existingIndex);

                CardInstance replacement = new CardInstance(newCardUid, newDef);
                int beforeCount = selfCombatCards.Count;
                AddWidget(
                    battleRow,
                    battleWidgets,
                    replacement,
                    oldPos.x,
                    oldSize.x,
                    inBattle: true,
                    combatOverrideSlots,
                    column: 0);

                if (oldObj != null)
                {
                    battleWidgets.Remove(oldObj);
                    Object.Destroy(oldObj);
                }

                CombatCardRuntime newRuntime = selfCombatCards.Count > beforeCount
                    ? selfCombatCards[selfCombatCards.Count - 1]
                    : null;
                RectTransform layer = EnsureAcquireFlightLayer();
                if (newRuntime != null && layer != null && Application.isPlaying)
                {
                    if (newRuntime.Group != null)
                    {
                        newRuntime.Group.alpha = 0f;
                    }

                    CardReplaceEffect.Spawn(
                        layer,
                        oldDef,
                        newDef,
                        font,
                        BattleColor,
                        slotCenterWorld,
                        oldSize.x,
                        oldSize.y,
                        scale,
                        liveSlotCenterProvider: () => newRuntime.Rect != null
                            ? newRuntime.Rect.TransformPoint(new Vector3(newRuntime.Rect.rect.center.x, newRuntime.Rect.rect.center.y, 0f))
                            : slotCenterWorld,
                        onCompleted: () =>
                        {
                            if (newRuntime.Group != null)
                            {
                                newRuntime.Group.alpha = 1f;
                            }
                        });
                }
            }

            for (int i = 0; i < selfCombatCards.Count; i++)
            {
                CombatCardRuntime runtime = selfCombatCards[i];
                if (runtime == null)
                {
                    continue;
                }

                runtime.AnchorTick = currentCombatTick;
                runtime.CastAnimElapsed = -1f;
                runtime.ResetTransform();
            }
        }

        internal void TickCombatTransition()
        {
            float target = isCombatMode ? 1f : 0f;
            if (!isCombatMode && combatRevealT <= 0f)
            {
                return;
            }

            if (!Mathf.Approximately(combatRevealT, target))
            {
                float step = Time.unscaledDeltaTime / CombatRevealDuration;
                combatRevealT = isCombatMode
                    ? Mathf.Min(1f, combatRevealT + step)
                    : Mathf.Max(0f, combatRevealT - step);
                ApplyCombatGeometry(combatRevealT);
            }

            if (!isCombatMode && combatRevealT <= 0f)
            {
                combatRevealT = 0f;
                if (combatHealthBar != null)
                {
                    combatHealthBar.SetRevealedHeight(0f);
                }

                ReattachSellZones();
                RectMask2D mask = root.GetComponent<RectMask2D>();
                if (mask != null)
                {
                    mask.enabled = true;
                }

                ApplyScreenLayout();
                if (lastPlayer != null)
                {
                    Refresh(lastPlayer);
                }

                if (pendingExpandFromCapacity > 0 &&
                    battleCellCount > pendingExpandFromCapacity &&
                    !collapsed &&
                    animatedBandHeight > 10f)
                {
                    int fromCap = pendingExpandFromCapacity;
                    pendingExpandFromCapacity = -1;
                    StartBattleExpandAnimation(fromCap, battleCellCount);
                }
            }
        }

        private void StartBattleExpandAnimation(int fromCapacity, int toCapacity)
        {
            CancelBattleExpandAnimation();
            if (battleRow == null || !Application.isPlaying)
            {
                return;
            }

            int oldCap = Mathf.Clamp(fromCapacity, 1, 10);
            int newCap = Mathf.Clamp(toCapacity, 1, 10);
            if (newCap <= oldCap)
            {
                return;
            }

            int oldLeftLocked = (10 - oldCap) / 2;
            int newLeftLocked = (10 - newCap) / 2;
            float step = SlotWidth + SlotGap;
            float totalWidth = 10f * SlotWidth + 9f * SlotGap;
            float rowHeight = CardHeight;

            float oldLeftX = oldLeftLocked * step;
            float newLeftX = newLeftLocked * step;
            float oldUnlockedWidth = oldCap * SlotWidth + Mathf.Max(0, oldCap - 1) * SlotGap;
            float newUnlockedWidth = newCap * SlotWidth + Mathf.Max(0, newCap - 1) * SlotGap;
            float oldRightX = oldLeftX + oldUnlockedWidth;
            float newRightX = newLeftX + newUnlockedWidth;

            bool expandsLeft = oldLeftX - newLeftX >= 1f;
            bool expandsRight = newRightX - oldRightX >= 1f;
            if (!expandsLeft && !expandsRight)
            {
                return;
            }

            GameObject overlayObj = new GameObject("BattleExpandAnimOverlay", typeof(RectTransform));
            RectTransform overlayRect = overlayObj.GetComponent<RectTransform>();
            overlayRect.SetParent(battleRow, false);
            overlayRect.anchorMin = new Vector2(0f, 1f);
            overlayRect.anchorMax = new Vector2(0f, 1f);
            overlayRect.pivot = new Vector2(0f, 1f);
            overlayRect.sizeDelta = new Vector2(totalWidth, rowHeight);
            overlayRect.anchoredPosition = Vector2.zero;

            // 动画期间静态 SlotTrack / LockedWing 均已隐藏，将外推覆盖层置为 battleRow 最底层（索引 0），
            // 确保绝对位于所有装配栏卡牌之下，即使卡牌执行 ReturnToHomeRow 也不会被压到下面。
            overlayRect.SetAsFirstSibling();

            BattleExpandAnimationState anim = new BattleExpandAnimationState
            {
                OverlayRoot = overlayObj,
                StaticTrack = liveBattleTrack,
                StaticLeftWing = liveBattleLeftWing,
                StaticRightWing = liveBattleRightWing,
                OldLeftX = oldLeftX,
                NewLeftX = newLeftX,
                OldRightX = oldRightX,
                NewRightX = newRightX,
                RowHeight = rowHeight,
                ExpandsLeft = expandsLeft,
                ExpandsRight = expandsRight,
                Elapsed = 0f
            };

            // 动画期间隐藏修剪后的静态槽道与斜纹封条；动画结束销毁临时层时恢复（即修剪掉已被覆盖的多余斜纹）
            if (anim.StaticTrack != null) anim.StaticTrack.SetActive(false);
            if (anim.StaticLeftWing != null) anim.StaticLeftWing.SetActive(false);
            if (anim.StaticRightWing != null) anim.StaticRightWing.SetActive(false);

            // 1. 底层：保持扩容前的完整不可用斜纹区域，原位静止绝不压缩、绝不位移
            if (oldLeftX >= 1f)
            {
                CardBandSceneView.BuildLockedWingExact(
                    overlayRect,
                    "StationaryOldLockedLeft",
                    0f,
                    oldLeftX,
                    rowHeight);
            }

            float oldRightWidth = Mathf.Max(0f, totalWidth - oldRightX);
            if (oldRightWidth >= 1f)
            {
                CardBandSceneView.BuildLockedWingExact(
                    overlayRect,
                    "StationaryOldLockedRight",
                    oldRightX,
                    oldRightWidth,
                    rowHeight);
            }

            // 2. 中层：可用槽道本身从旧边界 [oldLeftX .. oldRightX] 直接向左右外推，
            //    实底槽道 + 外边框直接盖过静止的斜纹区域
            GameObject trackObj = new GameObject(
                "ExpandingSlotTrack",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            RectTransform trackRect = trackObj.GetComponent<RectTransform>();
            trackRect.SetParent(overlayRect, false);
            trackRect.anchorMin = new Vector2(0f, 1f);
            trackRect.anchorMax = new Vector2(0f, 1f);
            trackRect.pivot = new Vector2(0f, 1f);
            trackRect.anchoredPosition = new Vector2(oldLeftX, 0f);
            trackRect.sizeDelta = new Vector2(oldUnlockedWidth, rowHeight);

            Image trackImg = trackObj.GetComponent<Image>();
            trackImg.color = new Color(0.98f, 0.97f, 0.93f, 1f);
            trackImg.raycastTarget = false;

            Outline trackBorder = trackObj.GetComponent<Outline>();
            trackBorder.effectColor = new Color(0.10f, 0.12f, 0.15f, 0.78f);
            trackBorder.effectDistance = new Vector2(1.5f, -1.5f);
            anim.ExpandingTrackRect = trackRect;

            // 槽道内部裁切窗口：顶部金条随左右边线伸展，分割线与新开槽位高光锚定在世界原位随外推被自然揭露
            GameObject innerClipObj = new GameObject("TrackInnerClip", typeof(RectTransform), typeof(RectMask2D));
            RectTransform innerClipRect = innerClipObj.GetComponent<RectTransform>();
            innerClipRect.SetParent(trackRect, false);
            innerClipRect.anchorMin = Vector2.zero;
            innerClipRect.anchorMax = Vector2.one;
            innerClipRect.offsetMin = Vector2.zero;
            innerClipRect.offsetMax = Vector2.zero;

            GameObject topBar = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            RectTransform topRect = topBar.GetComponent<RectTransform>();
            topRect.SetParent(innerClipRect, false);
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = Vector2.zero;
            topRect.sizeDelta = new Vector2(0f, 3f);
            Image topImg = topBar.GetComponent<Image>();
            topImg.color = new Color(0.97f, 0.78f, 0.06f, 0.92f);
            topImg.raycastTarget = false;

            GameObject divContainerObj = new GameObject("DividersContainer", typeof(RectTransform));
            RectTransform divContainer = divContainerObj.GetComponent<RectTransform>();
            divContainer.SetParent(innerClipRect, false);
            divContainer.anchorMin = new Vector2(0f, 1f);
            divContainer.anchorMax = new Vector2(0f, 1f);
            divContainer.pivot = new Vector2(0f, 1f);
            divContainer.sizeDelta = new Vector2(newUnlockedWidth, rowHeight);
            divContainer.anchoredPosition = new Vector2(newLeftX - oldLeftX, 0f);
            anim.DividersContainerRect = divContainer;

            Color dividerColor = new Color(0.10f, 0.12f, 0.15f, 0.18f);
            for (int index = 0; index < newCap - 1; index++)
            {
                float dividerX = (index + 1) * step - SlotGap * 0.5f;
                GameObject divider = new GameObject("SlotDivider_" + index, typeof(RectTransform), typeof(Image));
                RectTransform divRect = divider.GetComponent<RectTransform>();
                divRect.SetParent(divContainer, false);
                divRect.anchorMin = new Vector2(0f, 0.5f);
                divRect.anchorMax = new Vector2(0f, 0.5f);
                divRect.pivot = new Vector2(0.5f, 0.5f);
                divRect.anchoredPosition = new Vector2(dividerX, -1f);
                divRect.sizeDelta = new Vector2(1.2f, rowHeight * 0.74f);
                Image divImg = divider.GetComponent<Image>();
                divImg.color = dividerColor;
                divImg.raycastTarget = false;
            }

            Color revealGold = new Color(0.97f, 0.78f, 0.06f, 0f);
            Color beamCore = new Color(1.00f, 0.97f, 0.84f, 0f);
            Color beamGlow = new Color(0.97f, 0.78f, 0.06f, 0f);

            // 3. 外推边线高光 + 新开槽位暖金扫光（均置于槽道外推前沿）
            if (expandsLeft)
            {
                anim.LeftRevealGlow = CreateExpandOverlayRect(
                    divContainer,
                    "LeftRevealGlow",
                    0f,
                    oldLeftX - newLeftX,
                    rowHeight,
                    revealGold);
                anim.LeftBeamRect = CreateExpandPushBeam(
                    overlayRect,
                    "LeftPushBeam",
                    oldLeftX,
                    rowHeight,
                    trailRight: true,
                    beamCore,
                    beamGlow,
                    out anim.LeftBeamCore,
                    out anim.LeftBeamGlow);
            }

            if (expandsRight)
            {
                anim.RightRevealGlow = CreateExpandOverlayRect(
                    divContainer,
                    "RightRevealGlow",
                    oldRightX - newLeftX,
                    newRightX - oldRightX,
                    rowHeight,
                    revealGold);
                anim.RightBeamRect = CreateExpandPushBeam(
                    overlayRect,
                    "RightPushBeam",
                    oldRightX,
                    rowHeight,
                    trailRight: false,
                    beamCore,
                    beamGlow,
                    out anim.RightBeamCore,
                    out anim.RightBeamGlow);
            }

            battleExpandAnim = anim;
        }

        internal void TickBattleExpandAnimation()
        {
            if (battleExpandAnim == null)
            {
                return;
            }

            if (battleExpandAnim.OverlayRoot == null)
            {
                CancelBattleExpandAnimation();
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            battleExpandAnim.Elapsed += dt;

            float pushEased;
            float beamAlpha;
            float revealGlowAlpha;

            if (battleExpandAnim.Elapsed <= BattleExpandSparkDuration)
            {
                float sparkT = Mathf.Clamp01(battleExpandAnim.Elapsed / BattleExpandSparkDuration);
                pushEased = 0f;
                beamAlpha = sparkT;
                revealGlowAlpha = 0f;
            }
            else
            {
                float pT = Mathf.Clamp01(
                    (battleExpandAnim.Elapsed - BattleExpandSparkDuration) / BattleExpandPushDuration);
                // 机械外推曲线（EaseOutQuart）：左右边线起步果断外推、到新限位干脆刹停
                float inv = 1f - pT;
                pushEased = 1f - inv * inv * inv * inv;
                beamAlpha = pT < 0.72f ? 1f : Mathf.Clamp01((1f - pT) / 0.28f);
                revealGlowAlpha = Mathf.Sin(Mathf.Clamp01(pT * 1.15f) * Mathf.PI) * 0.34f * (1f - pT * 0.32f);
            }

            float curLeftX = Mathf.Lerp(battleExpandAnim.OldLeftX, battleExpandAnim.NewLeftX, pushEased);
            float curRightX = Mathf.Lerp(battleExpandAnim.OldRightX, battleExpandAnim.NewRightX, pushEased);
            float curWidth = Mathf.Max(1f, curRightX - curLeftX);

            if (battleExpandAnim.ExpandingTrackRect != null)
            {
                battleExpandAnim.ExpandingTrackRect.anchoredPosition = new Vector2(curLeftX, 0f);
                battleExpandAnim.ExpandingTrackRect.sizeDelta = new Vector2(curWidth, battleExpandAnim.RowHeight);
            }

            if (battleExpandAnim.DividersContainerRect != null)
            {
                battleExpandAnim.DividersContainerRect.anchoredPosition =
                    new Vector2(battleExpandAnim.NewLeftX - curLeftX, 0f);
            }

            if (battleExpandAnim.ExpandsLeft)
            {
                if (battleExpandAnim.LeftBeamRect != null)
                {
                    battleExpandAnim.LeftBeamRect.anchoredPosition = new Vector2(curLeftX, 0f);
                }

                SetImageAlpha(battleExpandAnim.LeftBeamCore, 0.96f * beamAlpha);
                SetImageAlpha(battleExpandAnim.LeftBeamGlow, 0.48f * beamAlpha);
                SetImageAlpha(battleExpandAnim.LeftRevealGlow, revealGlowAlpha);
            }

            if (battleExpandAnim.ExpandsRight)
            {
                if (battleExpandAnim.RightBeamRect != null)
                {
                    battleExpandAnim.RightBeamRect.anchoredPosition = new Vector2(curRightX, 0f);
                }

                SetImageAlpha(battleExpandAnim.RightBeamCore, 0.96f * beamAlpha);
                SetImageAlpha(battleExpandAnim.RightBeamGlow, 0.48f * beamAlpha);
                SetImageAlpha(battleExpandAnim.RightRevealGlow, revealGlowAlpha);
            }

            if (battleExpandAnim.Elapsed >= BattleExpandTotalDuration)
            {
                CancelBattleExpandAnimation();
            }
        }

        private void CancelBattleExpandAnimation()
        {
            if (battleExpandAnim == null)
            {
                return;
            }

            if (battleExpandAnim.StaticTrack != null)
            {
                battleExpandAnim.StaticTrack.SetActive(true);
            }

            if (battleExpandAnim.StaticLeftWing != null)
            {
                battleExpandAnim.StaticLeftWing.SetActive(true);
            }

            if (battleExpandAnim.StaticRightWing != null)
            {
                battleExpandAnim.StaticRightWing.SetActive(true);
            }

            if (battleExpandAnim.OverlayRoot != null)
            {
                battleExpandAnim.OverlayRoot.SetActive(false);
                battleExpandAnim.OverlayRoot.transform.SetParent(null, false);
                Object.Destroy(battleExpandAnim.OverlayRoot);
            }

            battleExpandAnim = null;
        }

        private static Image CreateExpandOverlayRect(
            RectTransform parent,
            string name,
            float x,
            float width,
            float height,
            Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, 0f);
            Image img = obj.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static RectTransform CreateExpandPushBeam(
            RectTransform parent,
            string name,
            float x,
            float height,
            bool trailRight,
            Color coreColor,
            Color glowColor,
            out Image coreImg,
            out Image glowImg)
        {
            GameObject beamObj = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform beamRect = beamObj.GetComponent<RectTransform>();
            beamRect.SetParent(parent, false);
            beamRect.anchorMin = new Vector2(0f, 1f);
            beamRect.anchorMax = new Vector2(0f, 1f);
            beamRect.pivot = new Vector2(0.5f, 1f);
            beamRect.sizeDelta = new Vector2(4.5f, height);
            beamRect.anchoredPosition = new Vector2(x, 0f);
            coreImg = beamObj.GetComponent<Image>();
            coreImg.color = coreColor;
            coreImg.raycastTarget = false;

            GameObject glowObj = new GameObject("Glow", typeof(RectTransform), typeof(Image));
            RectTransform glowRect = glowObj.GetComponent<RectTransform>();
            glowRect.SetParent(beamRect, false);
            glowRect.anchorMin = new Vector2(0.5f, 0f);
            glowRect.anchorMax = new Vector2(0.5f, 1f);
            glowRect.pivot = new Vector2(trailRight ? 0f : 1f, 0.5f);
            glowRect.sizeDelta = new Vector2(26f, 0f);
            glowRect.anchoredPosition = Vector2.zero;
            glowImg = glowObj.GetComponent<Image>();
            glowImg.color = glowColor;
            glowImg.raycastTarget = false;
            glowRect.SetAsFirstSibling();

            return beamRect;
        }

        private static void SetImageAlpha(Image img, float alpha)
        {
            if (img == null)
            {
                return;
            }

            Color c = img.color;
            c.a = Mathf.Clamp01(alpha);
            img.color = c;
        }

        private void EnsureCombatHealthBar()
        {
            if (combatHealthBar == null)
            {
                combatHealthBar = CombatHealthBarStrip.Create(root, font, "SelfHealthBar");
                combatHealthBar.Rect.anchorMin = new Vector2(0f, 1f);
                combatHealthBar.Rect.anchorMax = new Vector2(1f, 1f);
                combatHealthBar.Rect.pivot = new Vector2(0.5f, 1f);
                combatHealthBar.Rect.anchoredPosition = new Vector2(0f, -HandleHeight);
                combatHealthBar.Rect.sizeDelta = new Vector2(0f, 0f);
            }

            EnsureHealthBarBehindBattleRow();
        }

        private void EnsureHealthBarBehindBattleRow()
        {
            if (combatHealthBar == null || combatHealthBar.Rect == null || battleRow == null)
            {
                return;
            }

            // 血条必须排在 Battle 行之前（渲染在卡牌下方），
            // 否则战斗中我方卡牌施放腾起/放大时会被血条盖住。
            int battleIndex = battleRow.GetSiblingIndex();
            if (combatHealthBar.Rect.GetSiblingIndex() > battleIndex)
            {
                combatHealthBar.Rect.SetSiblingIndex(battleIndex);
            }
        }

        private void DetachSellZonesBehindBand()
        {
            if (sellZonesDetached || root.parent == null)
            {
                return;
            }

            sellZonesDetached = true;
            int rootIdx = root.GetSiblingIndex();
            float sellH = expandedBandHeight - HandleHeight;
            if (sellZoneLeft != null)
            {
                sellZoneLeft.SetParent(root.parent, false);
                sellZoneLeft.SetSiblingIndex(rootIdx);
                sellZoneLeft.anchorMin = new Vector2(0.5f, 0f);
                sellZoneLeft.anchorMax = new Vector2(0.5f, 0f);
                sellZoneLeft.pivot = new Vector2(0f, 0f);
                sellZoneLeft.sizeDelta = new Vector2(CombatSellWidth, sellH);
                sellZoneLeft.anchoredPosition = new Vector2(-BaseBandWidth * 0.5f, 0f);
                rootIdx = root.GetSiblingIndex();
            }

            if (sellZone != null)
            {
                sellZone.SetParent(root.parent, false);
                sellZone.SetSiblingIndex(rootIdx);
                sellZone.anchorMin = new Vector2(0.5f, 0f);
                sellZone.anchorMax = new Vector2(0.5f, 0f);
                sellZone.pivot = new Vector2(1f, 0f);
                sellZone.sizeDelta = new Vector2(CombatSellWidth, sellH);
                sellZone.anchoredPosition = new Vector2(BaseBandWidth * 0.5f, 0f);
            }
        }

        private void ReattachSellZones()
        {
            if (!sellZonesDetached)
            {
                return;
            }

            sellZonesDetached = false;
            if (sellZoneLeft != null)
            {
                sellZoneLeft.SetParent(root, false);
            }

            if (sellZone != null)
            {
                sellZone.SetParent(root, false);
            }
        }

        private void ApplyCombatGeometry(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            float eased = 1f - (inv * inv * inv);

            float revealedHealth = CombatHealthBarStrip.StripHeight * eased;
            float bandWidth = Mathf.Lerp(BaseBandWidth, CombatBandWidth, eased);
            float inset = Mathf.Lerp(CombatSellWidth, 0f, eased);
            float rowHeight = (expandedBandHeight - HandleHeight) * 0.5f;

            root.anchoredPosition = new Vector2(root.anchoredPosition.x, -4f);
            root.sizeDelta = new Vector2(bandWidth, expandedBandHeight + 4f + revealedHealth);

            if (combatHealthBar != null)
            {
                combatHealthBar.Rect.anchoredPosition = new Vector2(0f, -HandleHeight);
                combatHealthBar.SetRevealedHeight(revealedHealth);
            }

            if (battleRow != null)
            {
                battleRow.anchoredPosition = new Vector2(inset, -(HandleHeight + revealedHealth));
                battleRow.sizeDelta = new Vector2(-inset * 2f, rowHeight);
            }

            if (bagRow != null)
            {
                bagRow.anchoredPosition = new Vector2(inset, -(HandleHeight + revealedHealth + rowHeight));
                bagRow.sizeDelta = new Vector2(-inset * 2f, rowHeight);
            }

            if (sellZonesDetached && root.parent != null)
            {
                if (sellZoneLeft != null)
                {
                    sellZoneLeft.anchoredPosition = new Vector2(
                        Mathf.Lerp(-BaseBandWidth * 0.5f, -CombatBandWidth * 0.5f + 16f, eased),
                        0f);
                }

                if (sellZone != null)
                {
                    sellZone.anchoredPosition = new Vector2(
                        Mathf.Lerp(BaseBandWidth * 0.5f, CombatBandWidth * 0.5f - 16f, eased),
                        0f);
                }

                Transform shadowTf = root.parent.Find("CardBandShadow");
                if (shadowTf is RectTransform shadowRect)
                {
                    int firstSellIdx = sellZoneLeft != null && sellZoneLeft.parent == root.parent
                        ? sellZoneLeft.GetSiblingIndex()
                        : (sellZone != null && sellZone.parent == root.parent ? sellZone.GetSiblingIndex() : root.GetSiblingIndex());
                    if (shadowRect.GetSiblingIndex() >= firstSellIdx)
                    {
                        shadowRect.SetSiblingIndex(Mathf.Max(0, firstSellIdx));
                    }

                    shadowRect.anchorMin = root.anchorMin;
                    shadowRect.anchorMax = root.anchorMax;
                    shadowRect.pivot = root.pivot;
                    shadowRect.anchoredPosition = new Vector2(root.anchoredPosition.x + 2f, -40f);
                    shadowRect.sizeDelta = new Vector2(bandWidth + 24f, expandedBandHeight + revealedHealth + 44f);
                }
            }
        }
    }

    /// <summary>画布尺寸变了（改窗口大小 / 分辨率）就重排一次，避免卡槽带错位。</summary>
    public sealed class CardBandLayoutDriver : MonoBehaviour
    {
        private CardBandController owner;
        private int lastWidth;
        private int lastHeight;

        public void Bind(CardBandController controller)
        {
            owner = controller;
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            owner.ApplyScreenLayout();
        }

        private void OnEnable()
        {
            CardPresentationRuntime.Changed += OnPresentationChanged;
            CardTooltipHost.Hidden += OnTooltipHidden;
        }

        private void OnDisable()
        {
            CardPresentationRuntime.Changed -= OnPresentationChanged;
            CardTooltipHost.Hidden -= OnTooltipHidden;
        }

        private void OnPresentationChanged()
        {
            owner?.RefreshFromPresentationChange();
        }

        private void OnTooltipHidden()
        {
            owner?.OnTooltipHostHidden();
        }

        private void Update()
        {
            if (owner == null)
            {
                return;
            }

            owner.TickIntroSlideAnimation();
            owner.TickDrawerAnimation();
            owner.TickCombatTransition();
            owner.TickBattleExpandAnimation();
            owner.TickCardMotions();
            if (Screen.width == lastWidth && Screen.height == lastHeight)
            {
                return;
            }

            lastWidth = Screen.width;
            lastHeight = Screen.height;
            owner.ApplyScreenLayout();
        }

        private void LateUpdate()
        {
            // 放到 LateUpdate，确保 EventSystem.Update 已经完成本帧 OnEndDrag 派发，避免松手帧竞态误取消拖拽。
            owner?.TickDragSafety();
        }
    }

    /// <summary>一张卡的拖拽与点击把手：悬停仅微抬，点击弹出/切换详情，拖拽走调度命令。</summary>
    public sealed class CardBandDragHandler : MonoBehaviour,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IPointerDownHandler,
        IPointerClickHandler,
        IPointerEnterHandler,
        IPointerExitHandler
    {
        private CardBandController owner;
        private CardInstance card;
        private bool inBattle;
        private bool draggedSinceDown;

        public CardInstance Card => card;
        public bool InBattle => inBattle;

        public void Bind(CardBandController controller, CardInstance instance, bool battle)
        {
            owner = controller;
            card = instance;
            inBattle = battle;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            draggedSinceDown = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData == null ||
                eventData.button != PointerEventData.InputButton.Left ||
                (owner != null && (owner.IsCardAdjustmentLocked || owner.IsIntroBlockingInput)))
            {
                return;
            }

            draggedSinceDown = true;
            owner?.BeginDrag(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner == null || !owner.IsDragging(this))
            {
                return;
            }

            if (owner.IsCardAdjustmentLocked)
            {
                owner.CancelActiveDrag();
                return;
            }

            owner.Drag(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (owner == null || !owner.IsDragging(this))
            {
                return;
            }

            if (owner.IsCardAdjustmentLocked)
            {
                owner.CancelActiveDrag();
                return;
            }

            owner.EndDrag(this, eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null ||
                draggedSinceDown ||
                eventData.dragging ||
                eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            owner?.ToggleTooltip(this, eventData.position);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null && owner.IsCardAdjustmentLocked)
            {
                return;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
        }

        public void ResetAfterCancelledDrag()
        {
            draggedSinceDown = false;
            CardBandCardMotion motion = GetComponent<CardBandCardMotion>();
            if (motion != null)
            {
                motion.SnapToHomeImmediate();
            }
            else
            {
                transform.localScale = Vector3.one;
            }

            Shadow dragShadow = GetComponent<Shadow>();
            if (dragShadow != null)
            {
                dragShadow.enabled = false;
            }

            CanvasGroup group = GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = true;
            }
        }
    }
}
