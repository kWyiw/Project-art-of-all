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
        public const float BaseBandHeight = 272f;
        public const int BaseSlotWidth = 88;
        public const int BaseCardHeight = 118;
        public const int BaseSlotGap = 8;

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

        public bool IsCombatLocked => isCombatMode || combatRevealT > 0.001f;
        public bool IsCardAdjustmentLocked => IsCombatLocked || isPrepAdjustmentLocked;

        internal void RefreshFromPresentationChange()
        {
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
                if (dragging != null)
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

            bagLabel = CreateRowLabel(root, "背包");
            battleLabel = CreateRowLabel(root, "战斗");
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
            font = sceneView.Font;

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
            float rowWidth = root.rect.width > 1f ? root.rect.width : root.sizeDelta.x;
            float sellWidth = Mathf.Round(rowWidth * (88f / 1180f));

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
            slotWidth = CellWidthFor(bagRow.rect.width, 10);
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

            pendingRefreshDuringDrag = false;
            ClearWidgets(bagWidgets);
            ClearWidgets(battleWidgets);
            selfCombatCards.Clear();
            if (player == null)
            {
                battleCapacityLabel.text = "—";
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
        }

        private void RenderRow(
            RectTransform row,
            List<GameObject> cellBucket,
            List<GameObject> bucket,
            List<CardSlot> slots,
            bool inBattle,
            int cellCount)
        {
            float rowWidth = row.rect.width;
            if (rowWidth < 1f)
            {
                rowWidth = root.rect.width;
            }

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

            float rowHeight = row.rect.height > 1f ? row.rect.height : BaseCardHeight * scale;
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

        private void AddFramedBorder(Transform parent, Color color, float thickness, float tick)
        {
            AddEdge(parent, "EdgeT", color, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -thickness), Vector2.zero);
            AddEdge(parent, "EdgeB", color, new Vector2(0f, 0f), new Vector2(1f, 0f),
                Vector2.zero, new Vector2(0f, thickness));
            AddEdge(parent, "EdgeL", color, new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(thickness, 0f));
            AddEdge(parent, "EdgeR", color, new Vector2(1f, 0f), new Vector2(1f, 1f),
                new Vector2(-thickness, 0f), Vector2.zero);

            float leg = thickness * 1.7f;
            AddEdge(parent, "TickTLh", color, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -tick), new Vector2(tick, 0f));
            AddEdge(parent, "TickTLv", color, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -tick), new Vector2(leg, 0f));
            AddEdge(parent, "TickTRh", color, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-tick, -tick), Vector2.zero);
            AddEdge(parent, "TickTRv", color, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-leg, -tick), Vector2.zero);
            AddEdge(parent, "TickBLh", color, new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, new Vector2(tick, tick));
            AddEdge(parent, "TickBLv", color, new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, new Vector2(leg, tick));
            AddEdge(parent, "TickBRh", color, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-tick, 0f), new Vector2(0f, tick));
            AddEdge(parent, "TickBRv", color, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-leg, 0f), new Vector2(0f, tick));
        }

        private static void AddEdge(
            Transform parent,
            string name,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            GameObject edge = BoardHudOverlayFactory.CreateBar(
                parent, name, anchorMin, anchorMax, offsetMin, offsetMax, color);
            RectTransform rect = edge.GetComponent<RectTransform>();
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        /// <summary>当前这一行的单格宽度，由 <see cref="CellWidthFor"/> 按行宽算出来后写入。</summary>
        private float slotWidth = BaseSlotWidth;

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
            bagRow != null && bagRow.rect.height > 1f
                ? bagRow.rect.height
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
            GameObject widget = new GameObject(
                "Card_" + card.Definition.Id,
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            RectTransform rect = widget.GetComponent<RectTransform>();
            rect.SetParent(row, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, CardHeight);
            rect.anchoredPosition = new Vector2(x, 0f);
            Color plateColor = inBattle ? BattleColor : BagColor;
            widget.GetComponent<Image>().color = plateColor;
            CardArtLibrary.Attach(widget.transform, card.Definition, plateColor);

            RectTransform shadeRect = inBattle && isCombatMode
                ? CombatCardRuntime.AttachCooldownShade(widget.transform)
                : null;

            float thickness = Mathf.Max(2f, 2.2f * scale);
            AddFramedBorder(
                widget.transform,
                CardArtLibrary.ResolveFrameColor(card.Definition, FrameColor(card.Definition.SlotSize)),
                thickness,
                13f * scale);
            if (inBattle)
            {
                int ownerWins = isCombatMode
                    ? combatOverrideWins
                    : (lastPlayer != null ? lastPlayer.Wins : 0);
                int ownerRegen = isCombatMode ? combatOwnerRegeneration : 0;
                string bonus = CardRowRenderer.BonusBadge(slots, card.Uid, ownerWins, ownerRegen);
                if (bonus != null)
                {
                    AddBonusBadge(widget.transform, width, bonus);
                }
            }

            int fontSize = Mathf.RoundToInt(16f * Mathf.Min(scale, 1.6f));
            Text name = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Name",
                card.Definition.DisplayName,
                font,
                fontSize,
                FontStyle.Bold,
                new Vector2(10f, -8f),
                new Vector2(width - 20f, fontSize + 8f),
                TextAnchor.UpperLeft);
            name.color = TextColor;

            Text meta = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Meta",
                CardText.FaceMeta(card.Definition),
                font,
                Mathf.Max(11, fontSize - 4),
                FontStyle.Normal,
                new Vector2(10f, -8f - fontSize - 8f),
                new Vector2(width - 20f, (fontSize + 4f) * 2.2f),
                TextAnchor.UpperLeft);
            meta.color = inBattle ? Brass : MutedColor;
            meta.lineSpacing = 1.1f;
            meta.horizontalOverflow = HorizontalWrapMode.Wrap;
            meta.verticalOverflow = VerticalWrapMode.Overflow;

            // 卡面不写效果：完整效果只在悬停信息窗里显示（CardTooltip 用设计稿原文）。
            BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Body",
                string.Empty,
                font,
                Mathf.Max(10, fontSize - 5),
                FontStyle.Normal,
                new Vector2(10f, -(8f + fontSize * 2f + 22f)),
                new Vector2(width - 20f, CardHeight - fontSize * 2f - 46f),
                TextAnchor.UpperLeft);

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
                dragShadow = handler.gameObject.AddComponent<Shadow>();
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
            bool overRight = ContainsPadded(sellZone, eventData, 18f);
            bool overLeft = sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f);
            UpdateSellZoneVisual(sellImage, sellLabel, overRight, sellable);
            UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, overLeft, sellable);
            UpdateSlotDropHighlight(handler, eventData, overRight || overLeft);
        }

        private void UpdateSlotDropHighlight(
            CardBandDragHandler handler,
            PointerEventData eventData,
            bool overSell)
        {
            if (overSell || dragging == null)
            {
                HideSlotDropHighlight();
                return;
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
                HideSlotDropHighlight();
                return;
            }

            int column = ColumnAt(targetRow, (RectTransform)handler.transform, eventData, targetSlots, dragging, targetCapacity);
            if (column < 0)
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

            slotDropHighlight.SetParent(targetRow, false);
            slotDropHighlight.anchorMin = new Vector2(0f, 1f);
            slotDropHighlight.anchorMax = new Vector2(0f, 1f);
            slotDropHighlight.pivot = new Vector2(0f, 1f);
            slotDropHighlight.anchoredPosition = new Vector2(ColumnX(column, inBattle), 0f);
            slotDropHighlight.sizeDelta = new Vector2(WidthOf(dragging), targetRow.rect.height);

            // 放在槽道底板之上、卡牌控件之下
            Transform track = targetRow.Find("SlotTrack");
            if (track != null)
            {
                slotDropHighlight.SetSiblingIndex(track.GetSiblingIndex() + 1);
            }
            else
            {
                slotDropHighlight.SetAsFirstSibling();
            }

            slotDropHighlight.gameObject.SetActive(true);
        }

        private void HideSlotDropHighlight()
        {
            if (slotDropHighlight != null)
            {
                slotDropHighlight.gameObject.SetActive(false);
            }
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
                if (pendingRefreshDuringDrag)
                {
                    Refresh(lastPlayer);
                }

                return;
            }

            if (ContainsPadded(sellZone, eventData, 18f) ||
                (sellZoneLeft != null && ContainsPadded(sellZoneLeft, eventData, 18f)))
            {
                if (card.Definition.CannotSell)
                {
                    gameplay.RefreshCardBand();
                    return;
                }

                gameplay.SubmitSellCard(card.Uid);
                return;
            }

            if (Contains(battleRow, eventData))
            {
                int column = ColumnAt(battleRow, (RectTransform)handler.transform, eventData, battleSlots, card, battleCellCount);
                if (column < 0)
                {
                    gameplay.RefreshCardBand();
                    return;
                }

                gameplay.SubmitCardMove(card.Uid, true, column);
                return;
            }

            if (Contains(bagRow, eventData))
            {
                int column = ColumnAt(bagRow, (RectTransform)handler.transform, eventData, bagSlots, card, LoadoutRules.BagCapacity);
                if (column < 0)
                {
                    gameplay.RefreshCardBand();
                    return;
                }

                gameplay.SubmitCardMove(card.Uid, false, column);
                return;
            }

            gameplay.RefreshCardBand();
        }

        public void ToggleTooltip(CardBandDragHandler handler, Vector2 screenPosition)
        {
            if (handler == null || handler.Card == null)
            {
                return;
            }

            CardTooltipHost.Toggle(
                CardTooltipHost.CanvasRect(root),
                font,
                handler.Card.Definition,
                screenPosition,
                CameraFor(),
                currentValue: lastPlayer != null
                    ? lastPlayer.SaleValue(handler.Card)
                    : handler.Card.Value,
                anchor: handler.gameObject);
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
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min;
            Vector2 max;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    corners[0],
                    CameraFor(),
                    out min) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    corners[2],
                    CameraFor(),
                    out max))
            {
                return Contains(rect, eventData);
            }

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    eventData.position,
                    CameraFor(),
                    out local))
            {
                return false;
            }

            float pad = padding / Mathf.Max(0.0001f, scale);
            return local.x >= min.x - pad &&
                local.x <= max.x + pad &&
                local.y >= min.y - pad &&
                local.y <= max.y + pad;
        }

        /// <summary>
        /// 鼠标落点换算成目标列：先按格距四舍五入到最近的格子，
        /// 再在这一行里找最近的、放得下的空位（整块放不下就挪到旁边），
        /// 于是留空、插空、贴边都能拖出来（R-CARD-011）。
        /// </summary>
        private int ColumnAt(
            RectTransform row,
            RectTransform cardRect,
            PointerEventData eventData,
            System.Collections.Generic.IReadOnlyList<CardSlot> slots,
            CardInstance card,
            int capacity)
        {
            float localX;
            if (cardRect != null)
            {
                localX = row.InverseTransformPoint(cardRect.position).x;
            }
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    row,
                    eventData.position,
                    CameraFor(),
                    out Vector2 local))
            {
                localX = local.x;
            }
            else
            {
                return CardSlotRules.FindFreeColumn(slots, card.Definition.SlotSize, capacity);
            }

            float pitch = SlotWidth + SlotGap;
            float startX = row == battleRow ? BattleRowStartOffset() : 0f;
            int wanted = Mathf.RoundToInt((localX - startX) / Mathf.Max(1f, pitch));
            return CardSlotRules.NearestFreeColumn(
                slots,
                card.Definition.SlotSize,
                capacity,
                wanted,
                card.Uid);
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
            if (dragging != null)
            {
                if (draggingHandler != null)
                {
                    draggingHandler.ResetAfterCancelledDrag();
                }

                UpdateSellZoneVisual(sellImage, sellLabel, false, true);
                UpdateSellZoneVisual(sellImageLeft, sellLabelLeft, false, true);
                dragging = null;
                draggingHandler = null;
                HideSlotDropHighlight();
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
            if (owner != null && owner.IsCardAdjustmentLocked)
            {
                return;
            }

            draggedSinceDown = true;
            owner?.BeginDrag(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (owner != null && owner.IsCardAdjustmentLocked)
            {
                if (owner.IsDragging(this))
                {
                    owner.CancelActiveDrag();
                }

                return;
            }

            owner?.Drag(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (owner != null && owner.IsCardAdjustmentLocked)
            {
                if (owner.IsDragging(this))
                {
                    owner.CancelActiveDrag();
                }

                return;
            }

            owner?.EndDrag(this, eventData);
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
