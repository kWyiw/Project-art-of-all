using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;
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

        private struct SlotSignature
        {
            public int Uid;
            public int Column;
            public string DefinitionId;
            public int Value;
            public int PermanentDiceModifier;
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

        internal void RefreshFromPresentationChange()
        {
            presentationRevision++;
            hasRenderSignature = false;
            if (root != null && !isCombatMode && lastPlayer != null && dragging == null)
            {
                Refresh(lastPlayer);
            }
        }
        public CombatHealthBarStrip CombatHealthBar => combatHealthBar;
        public List<CombatCardRuntime> CombatCards => selfCombatCards;

        public void SetPrepAdjustmentLocked(bool locked)
        {
            if (isPrepAdjustmentLocked == locked)
            {
                return;
            }

            isPrepAdjustmentLocked = locked;
            if (locked)
            {
                CardHoverLift.ReleaseAll();
                if (dragging != null || dragDetachedWidget)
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
            if (draggingHandler != null)
            {
                draggingHandler.ResetAfterCancelledDrag();
            }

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

            driver.Bind(this);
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
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 0f);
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

            pendingRefreshDuringDrag = false;
            dragDetachedWidget = false;
            ClearWidgets(bagWidgets);
            ClearWidgets(battleWidgets);
            selfCombatCards.Clear();
            if (player == null)
            {
                battleCapacityLabel.text = "—";
                RecordRenderedState(null);
                return;
            }

            int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
            battleCapacityLabel.text = string.Concat(
                player.BattleCardWidth.ToString(), "/", capacity.ToString(), "c");

            battleCellCount = capacity;
            bagSlots = player.BagSlots.ToList();
            battleSlots = player.BattleSlots.ToList();
            RenderRow(bagRow, bagCells, bagWidgets, bagSlots, false, LoadoutRules.BagCapacity);
            RenderRow(battleRow, battleCells, battleWidgets, battleSlots, true, capacity);
            RecordRenderedState(player);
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
                int healMod = slot.Card != null ? slot.Card.PermanentHealingModifier : 0;
                if (prev.Uid != uid ||
                    prev.Column != slot.Column ||
                    prev.Value != value ||
                    prev.PermanentDiceModifier != diceMod ||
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
            ClearWidgets(cellBucket);
            foreach (string childName in new[] { "SlotTrack", "LockedWingLeft", "LockedWingRight" })
            {
                Transform existing = row.Find(childName);
                if (existing != null)
                {
                    Object.Destroy(existing.gameObject);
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
                    0f);
                Transform trackTf = row.Find("SlotTrack");
                if (trackTf != null) cellBucket.Add(trackTf.gameObject);
                Transform leftTf = row.Find("LockedWingLeft");
                if (leftTf != null) cellBucket.Add(leftTf.gameObject);
                Transform rightTf = row.Find("LockedWingRight");
                if (rightTf != null) cellBucket.Add(rightTf.gameObject);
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

            if (inBattle && isCombatMode)
            {
                selfCombatCards.Add(new CombatCardRuntime
                {
                    CardUid = card.Uid,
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
                    Object.Destroy(widget);
                }
            }

            bucket.Clear();
        }

        // ---- drag -------------------------------------------------------

        public void BeginDrag(CardBandDragHandler handler, PointerEventData eventData)
        {
            if (IsCardAdjustmentLocked)
            {
                return;
            }

            HideTooltip();
            dragDetachedWidget = true;
            hasRenderSignature = false;
            dragging = handler.Card;
            draggingHandler = handler;
            RectTransform rect = (RectTransform)handler.transform;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    root,
                    eventData.position,
                    CameraFor(),
                    out Vector3 world))
            {
                dragPointerOffset = rect.position - world;
            }
            else
            {
                dragPointerOffset = Vector3.zero;
            }

            handler.transform.SetParent(root.parent, true);
            handler.transform.SetAsLastSibling();
            handler.transform.localScale = Vector3.one * 1.08f;
            Shadow dragShadow = handler.GetComponent<Shadow>();
            if (dragShadow == null)
            {
                dragShadow = handler.gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }
            dragShadow.effectColor = new Color(0f, 0f, 0f, 0.48f);
            dragShadow.effectDistance = new Vector2(8f, -12f);
            dragShadow.enabled = true;

            CanvasGroup group = handler.GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = false;
            }
        }

        public void Drag(CardBandDragHandler handler, PointerEventData eventData)
        {
            RectTransform rect = (RectTransform)handler.transform;
            Vector3 world;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    root,
                    eventData.position,
                    CameraFor(),
                    out world))
            {
                rect.position = world + dragPointerOffset;
            }

            bool sellable = dragging == null || !dragging.Definition.CannotSell;
            bool overSlotRow = Contains(battleRow, eventData) || Contains(bagRow, eventData);
            bool overRight = !overSlotRow && ContainsPadded(sellZone, eventData, 18f);
            bool overLeft = !overSlotRow && sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f);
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
        private int swapPrimaryCardUid;
        private int swapTargetColumn = -1;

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
                return;
            }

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
            handler.transform.localScale = Vector3.one;
            Shadow dragShadow = handler.GetComponent<Shadow>();
            if (dragShadow != null)
            {
                dragShadow.enabled = false;
            }

            CanvasGroup group = handler.GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.blocksRaycasts = true;
            }

            UpdateSellZoneVisual(sellImage, sellLabel, false, true);
            UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, false, true);

            CardInstance card = handler.Card;
            dragging = null;
            draggingHandler = null;
            if (IsCardAdjustmentLocked)
            {
                if (!isCombatMode && lastPlayer != null)
                {
                    Refresh(lastPlayer);
                }

                return;
            }

            if (card == null)
            {
                if ((pendingRefreshDuringDrag || dragDetachedWidget) && lastPlayer != null)
                {
                    Refresh(lastPlayer);
                }

                return;
            }

            bool overBattle = Contains(battleRow, eventData);
            bool overBag = !overBattle && Contains(bagRow, eventData);
            if (!overBattle && !overBag &&
                (ContainsPadded(sellZone, eventData, 18f) ||
                 (sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f))))
            {
                if (card.Definition.CannotSell)
                {
                    gameplay.RefreshCardBand();
                    return;
                }

                gameplay.SubmitSellCard(card.Uid);
                SnapDetachedDragWidgetIfPending();
                return;
            }

            if (overBattle || overBag)
            {
                DropResolution drop = ResolveDrop(card, handler.InBattle, (RectTransform)handler.transform, eventData);
                if (!drop.Valid)
                {
                    gameplay.RefreshCardBand();
                    return;
                }

                if (drop.IsSwap && resolvedSwapSlots.Count > 0 && swapPrimaryCardUid > 0)
                {
                    int[] targetUids = new int[resolvedSwapSlots.Count];
                    for (int index = 0; index < resolvedSwapSlots.Count; index++)
                    {
                        targetUids[index] = resolvedSwapSlots[index].Card.Uid;
                    }

                    gameplay.SubmitCardSwap(swapPrimaryCardUid, targetUids, swapTargetColumn);
                    SnapDetachedDragWidgetIfPending();
                    return;
                }

                gameplay.SubmitCardMove(card.Uid, drop.InBattle, drop.Column);
                SnapDetachedDragWidgetIfPending();
                return;
            }

            gameplay.RefreshCardBand();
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
            swapPrimaryCardUid = 0;
            swapTargetColumn = -1;
            if (card == null || eventData == null)
            {
                return default;
            }

            RectTransform targetRow = null;
            List<CardSlot> targetSlots = null;
            int targetCapacity = 0;
            bool inBattle = false;

            if (Contains(battleRow, eventData))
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

            // 2) 直接在 wanted 位置叠换：支持等宽（2c↔2c / 2c↔1c+1c / 3c↔1c+2c / 3c↔3×1c）
            //    及含空位单/多卡替换（2c↔1c+空、3c↔1c/2c/1c+空+1c），严格按被拖卡位置对齐，绝不半格错位吸附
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

            // 3) 反向叠换（拖小卡 1c/2c 到大卡 2c/3c 上）：
            //    优先用源行相邻空位做单卡替换（按相对格位落入大卡空出的区间，不捆绑邻居卡）；
            //    若源行无相邻空位且满容，则回退原有等宽组换（如 1c+1c ↔ 2c、1c+2c ↔ 3c）。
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
                    out int revPartialHighlightCol,
                    out int revPartialHighlightSpan))
            {
                swapPrimaryCardUid = revPartialPrimaryUid;
                swapTargetColumn = revPartialLargeTargetCol;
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

            int freeColumn = CardSlotRules.NearestFreeColumn(
                targetSlots,
                size,
                targetCapacity,
                wanted,
                card.Uid);
            bool canFitNormally = usedWidth + size <= targetCapacity && freeColumn >= 0;
            bool targetRowFullForSize =
                CardSlotRules.FindFreeColumn(targetSlots, size, targetCapacity) < 0;

            if (!canFitNormally || (sameRow && targetRowFullForSize))
            {
                if (FindReverseGroupSwapSpan(
                        sourceSlots,
                        sourceCapacity,
                        targetSlots,
                        targetCapacity,
                        card,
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
            }

            // 4) 兜底：若目标行仍有合法空位则吸附最近空位，否则弹回原位
            resolvedSwapSlots.Clear();
            swapPrimaryCardUid = 0;
            swapTargetColumn = -1;
            if (!canFitNormally)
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
        /// 拖小卡（1c/2c）到大卡（2c/3c）上时的单卡叠换：
        /// 利用小卡原位置及其相邻空位承接大卡，小卡按相对格位落入大卡空出的区域，不捆绑任何无关邻居卡。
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
            out int highlightColumn,
            out int highlightSpan)
        {
            resolvedSwapSlots.Clear();
            primaryLargeCardUid = 0;
            largeCardTargetColumn = -1;
            highlightColumn = -1;
            highlightSpan = 0;

            if (!TryFindCardSlot(sourceSlots, draggedCard.Uid, out CardSlot sourceSlot) ||
                targetSlots == null ||
                targetCapacity <= 0)
            {
                return false;
            }

            int draggedSize = System.Math.Max(1, draggedCard.Definition.SlotSize);
            int centerProbe = Mathf.FloorToInt(cardCenterColFloat);
            CardSlot targetSlot = default;
            bool foundTarget =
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

            int largeSize = System.Math.Max(1, targetSlot.Card.Definition.SlotSize);
            if (!sameRow)
            {
                int sourceUsed = SumSlotWidth(sourceSlots, -1);
                if (sourceUsed - draggedSize + largeSize > sourceCapacity)
                {
                    return false;
                }
            }

            int minStart = Mathf.Max(0, sourceSlot.RightColumn - largeSize + 1);
            int maxStart = Mathf.Min(sourceSlot.Column, sourceCapacity - largeSize);
            if (minStart > maxStart)
            {
                return false;
            }

            // 优先匹配玩家拖入大卡内的相对子格位（如 1c 拖到 2c 左格或右格）
            int desiredSubOffset = Mathf.Clamp(wantedColumn - targetSlot.Column, 0, largeSize - draggedSize);
            int preferredStart = sourceSlot.Column - desiredSubOffset;

            int bestStart = -1;
            int bestDist = int.MaxValue;
            for (int start = minStart; start <= maxStart; start++)
            {
                int end = start + largeSize - 1;
                if (sameRow && start == targetSlot.Column)
                {
                    continue;
                }

                // 区间内除被拖小卡（及同排下的大卡本身）外必须全部为空位
                bool blocked = false;
                for (int i = 0; i < sourceSlots.Count; i++)
                {
                    CardSlot s = sourceSlots[i];
                    if (s.Card == null ||
                        s.Card.Uid == draggedCard.Uid ||
                        (sameRow && s.Card.Uid == targetSlot.Card.Uid))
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

                // 若同排滑动重叠，需确保被拖小卡位于大卡移动方向的新增覆盖侧
                if (sameRow && targetSlot.Column <= end && start <= targetSlot.RightColumn)
                {
                    bool validSlide = start > targetSlot.Column
                        ? (sourceSlot.Column >= targetSlot.RightColumn + 1 && sourceSlot.RightColumn <= end)
                        : (sourceSlot.Column >= start && sourceSlot.RightColumn <= targetSlot.Column - 1);
                    if (!validSlide)
                    {
                        continue;
                    }
                }

                int dist = Mathf.Abs(start - preferredStart);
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

            // 精确计算小卡落入大卡空出区间后的实际列，用于高亮对齐不产生错位
            bool overlapSameRow = sameRow && targetSlot.Column <= bestStart + largeSize - 1 && bestStart <= targetSlot.RightColumn;
            if (!overlapSameRow)
            {
                highlightColumn = targetSlot.Column + (sourceSlot.Column - bestStart);
            }
            else if (bestStart > targetSlot.Column)
            {
                highlightColumn = targetSlot.Column + (sourceSlot.Column - (targetSlot.RightColumn + 1));
            }
            else
            {
                highlightColumn = (bestStart + largeSize) + (sourceSlot.Column - bestStart);
            }

            highlightSpan = draggedSize;
            return true;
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
            int centerProbe = Mathf.FloorToInt(cardCenterColFloat);
            CardSlot targetSlot = default;
            bool foundTarget =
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
        }

        public void HideTooltip()
        {
            CardTooltipHost.Hide();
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
            HideTooltip();
            CardHoverLift.ReleaseAll();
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

            if (dragging != null || dragDetachedWidget || hasDetachedBagWidget)
            {
                bool draggedWasBagCard =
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

                // BeginDrag 会把卡牌提到顶层画布；若切进战斗时正拖着预备栏卡牌（或联机脱壳未归位），
                // 必须重建预备栏防止脱壳卡牌悬浮遮挡战斗画面。
                if (draggedWasBagCard)
                {
                    ClearWidgets(bagWidgets);
                    if (lastPlayer != null && bagRow != null)
                    {
                        RenderRow(
                            bagRow,
                            bagCells,
                            bagWidgets,
                            lastPlayer.BagSlots.ToList(),
                            false,
                            LoadoutRules.BagCapacity);
                    }
                }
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
            }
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
            }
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
        }

        private void OnDisable()
        {
            CardPresentationRuntime.Changed -= OnPresentationChanged;
        }

        private void OnPresentationChanged()
        {
            owner?.RefreshFromPresentationChange();
        }

        private void Update()
        {
            if (owner == null)
            {
                return;
            }

            owner.TickDrawerAnimation();
            owner.TickCombatTransition();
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
                (owner != null && owner.IsCardAdjustmentLocked))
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

            CardHoverLift.Apply(transform as RectTransform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            CardHoverLift.Release(transform as RectTransform);
        }

        public void ResetAfterCancelledDrag()
        {
            draggedSinceDown = false;
            transform.localScale = Vector3.one;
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
