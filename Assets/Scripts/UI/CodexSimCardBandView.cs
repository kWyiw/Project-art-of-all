using System;
using System.Collections.Generic;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 珍宝图鉴内战斗模拟专用的单排卡槽带（上排敌方 / 下排我方共用）。
    /// 样式、弹出/收起动画、战斗血条展开、撕毁区收拢、冷却遮罩与施放放大动画
    /// 均与 Map2 的 <see cref="CardBandController"/> / <see cref="TopEnemyCardBandView"/> 对齐。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CodexSimCardBandView : MonoBehaviour
    {
        public const float CombatBandWidth = 1004f;
        public const float SellZoneWidth = 88f;
        public const float BottomBandWidth = CombatBandWidth + SellZoneWidth * 2f; // 1180f
        public const float RowHeight = 125f;
        public const float HandleHeight = 22f;
        public const float EdgeBleed = 4f;
        public const float BaseBandHeight = EdgeBleed + RowHeight + HandleHeight; // 151f
        public const int TotalCapacity = 10;

        private const float TopOffscreenPadding = 56f;
        private const float TopSlideDuration = 0.34f;
        private const float CombatRevealDuration = 0.30f;

        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        private static readonly Color BattlePlateColor = new Color(0.98f, 0.97f, 0.93f, 1f);
        private static readonly Color SellColor = new Color(0.88f, 0.76f, 0.76f, 1f);
        private static readonly Color SellHotColor = new Color(0.80f, 0.24f, 0.22f, 0.96f);

        private bool isTop;
        private Font font;
        private RectTransform rootRect;
        private RectTransform panelRect;
        private RectTransform battleRow;
        private RectTransform shadowRect;
        private RectTransform sellZoneLeft;
        private Image sellImageLeft;
        private Text sellLabelLeft;
        private RectTransform sellZoneRight;
        private Image sellImageRight;
        private Text sellLabelRight;
        private CombatHealthBarStrip healthBarStrip;
        private RectTransform slotDropHighlight;

        private readonly List<GameObject> spawnedObjects = new List<GameObject>();
        private readonly List<CombatCardRuntime> combatCards = new List<CombatCardRuntime>();
        private IReadOnlyList<CardSlot> currentSlots;
        private int currentOwnerRegeneration;
        private bool isShowing;
        private bool isCombatMode;
        private float topSlideT;
        private float bottomAnimatedHeight;
        private float combatRevealT;

        private CodexCombatSimController controller;

        public bool IsTop => isTop;
        public RectTransform RootRect => rootRect;
        public RectTransform BattleRow => battleRow;
        public CombatHealthBarStrip HealthBar => healthBarStrip;
        public List<CombatCardRuntime> CombatCards => combatCards;
        public float CellWidth => CombatBandWidth / TotalCapacity;

        public static CodexSimCardBandView Create(
            RectTransform parent,
            Font font,
            bool isTop,
            CodexCombatSimController owner)
        {
            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();
            float initialWidth = isTop ? CombatBandWidth : BottomBandWidth;

            GameObject rootObj = new GameObject(
                isTop ? "SimTopEnemyCardBand" : "SimBottomSelfCardBand",
                typeof(RectTransform));
            RectTransform root = rootObj.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            if (isTop)
            {
                root.anchorMin = new Vector2(0.5f, 1f);
                root.anchorMax = new Vector2(0.5f, 1f);
                root.pivot = new Vector2(0.5f, 1f);
                root.sizeDelta = new Vector2(initialWidth, BaseBandHeight);
                root.anchoredPosition = new Vector2(0f, BaseBandHeight + TopOffscreenPadding);
            }
            else
            {
                root.anchorMin = new Vector2(0.5f, 0f);
                root.anchorMax = new Vector2(0.5f, 0f);
                root.pivot = new Vector2(0.5f, 0f);
                root.sizeDelta = new Vector2(initialWidth, 0f);
                root.anchoredPosition = new Vector2(0f, 0f);
            }

            // 柔和连续投影（对齐 Map2 CardBandShadow / TopEnemyCardBand Shadow）
            GameObject shadowObj = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
            shadowObj.transform.SetParent(root, false);
            RectTransform shadowRect = shadowObj.GetComponent<RectTransform>();
            shadowRect.anchorMin = Vector2.zero;
            shadowRect.anchorMax = Vector2.one;
            shadowRect.offsetMin = isTop ? new Vector2(-10f, -18f) : new Vector2(-12f, 0f);
            shadowRect.offsetMax = isTop ? new Vector2(12f, 0f) : new Vector2(12f, 14f);
            Image shadowImg = shadowObj.GetComponent<Image>();
            shadowImg.color = new Color(0f, 0f, 0f, 0.22f);
            shadowImg.raycastTarget = false;

            GameObject innerShadow = new GameObject("InnerShadow", typeof(RectTransform), typeof(Image));
            innerShadow.transform.SetParent(shadowRect, false);
            RectTransform innerRect = innerShadow.GetComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = isTop ? new Vector2(5f, 4f) : new Vector2(5f, 0f);
            innerRect.offsetMax = isTop ? new Vector2(-5f, 0f) : new Vector2(-5f, -4f);
            Image innerImg = innerShadow.GetComponent<Image>();
            innerImg.color = new Color(0f, 0f, 0f, 0.24f);
            innerImg.raycastTarget = false;

            // 主体白底面板 + 2px 墨黑描边
            GameObject panelObj = new GameObject(
                "Panel",
                typeof(RectTransform),
                typeof(Image),
                typeof(Outline));
            panelObj.transform.SetParent(root, false);
            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            Image panelImg = panelObj.GetComponent<Image>();
            panelImg.color = PureWhite;
            panelImg.raycastTarget = true;

            Outline panelOutline = panelObj.GetComponent<Outline>();
            panelOutline.effectColor = InkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            // 血条带（战斗开始后展开）
            CombatHealthBarStrip healthStrip = CombatHealthBarStrip.Create(
                panelRect,
                useFont,
                isTop ? "EnemyHealthBar" : "SelfHealthBar");
            healthStrip.Rect.anchorMin = new Vector2(0f, 1f);
            healthStrip.Rect.anchorMax = new Vector2(1f, 1f);
            healthStrip.Rect.pivot = new Vector2(0.5f, 1f);
            healthStrip.Rect.anchoredPosition = isTop
                ? new Vector2(0f, -(EdgeBleed + RowHeight))
                : new Vector2(0f, -HandleHeight);
            healthStrip.Rect.sizeDelta = new Vector2(0f, 0f);

            // 10 格战斗卡槽行
            GameObject rowObj = new GameObject("BattleRow", typeof(RectTransform));
            rowObj.transform.SetParent(panelRect, false);
            RectTransform rowRect = rowObj.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            if (isTop)
            {
                rowRect.anchoredPosition = new Vector2(0f, -EdgeBleed);
                rowRect.sizeDelta = new Vector2(0f, RowHeight);
            }
            else
            {
                rowRect.anchoredPosition = new Vector2(SellZoneWidth, -HandleHeight);
                rowRect.sizeDelta = new Vector2(-SellZoneWidth * 2f, RowHeight);
            }

            // 下方卡槽带的左右两侧「撕毁」拖出移除区（与 Map2 CardBand 一致）
            RectTransform sellLeft = null;
            Image sellImgLeft = null;
            Text sellLblLeft = null;
            RectTransform sellRight = null;
            Image sellImgRight = null;
            Text sellLblRight = null;
            if (!isTop)
            {
                sellLeft = CreateSellZone(panelRect, "SellZoneLeft", true, useFont, out sellImgLeft, out sellLblLeft);
                sellRight = CreateSellZone(panelRect, "SellZoneRight", false, useFont, out sellImgRight, out sellLblRight);
            }

            // 22px 黑色战术把手条
            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "Handle",
                isTop ? new Vector2(0f, 0f) : new Vector2(0f, 1f),
                isTop ? new Vector2(1f, 0f) : new Vector2(1f, 1f),
                isTop ? new Vector2(0f, 0f) : new Vector2(0f, -HandleHeight),
                isTop ? new Vector2(0f, HandleHeight) : Vector2.zero,
                InkBlack);

            // 居中突出把手黑块（52x22 + 3px 战术色条 + 矢量三角）
            GameObject tabObj = new GameObject("DrawerHandleTab", typeof(RectTransform), typeof(Image));
            tabObj.transform.SetParent(root, false);
            RectTransform tabRect = tabObj.GetComponent<RectTransform>();
            tabRect.anchorMin = new Vector2(0.5f, isTop ? 0f : 1f);
            tabRect.anchorMax = new Vector2(0.5f, isTop ? 0f : 1f);
            tabRect.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
            tabRect.anchoredPosition = Vector2.zero;
            tabRect.sizeDelta = new Vector2(52f, 22f);
            Image tabImg = tabObj.GetComponent<Image>();
            tabImg.color = InkBlack;
            tabImg.raycastTarget = false;

            GameObject gripObj = new GameObject("GripAccent", typeof(RectTransform), typeof(Image));
            gripObj.transform.SetParent(tabRect, false);
            RectTransform gripRect = gripObj.GetComponent<RectTransform>();
            gripRect.anchorMin = new Vector2(0f, isTop ? 0f : 1f);
            gripRect.anchorMax = new Vector2(1f, isTop ? 0f : 1f);
            gripRect.pivot = new Vector2(0.5f, isTop ? 0f : 1f);
            gripRect.anchoredPosition = Vector2.zero;
            gripRect.sizeDelta = new Vector2(0f, 3f);
            Image gripImg = gripObj.GetComponent<Image>();
            gripImg.color = isTop ? CombatCrimson : TacticalYellow;
            gripImg.raycastTarget = false;

            GameObject triObj = new GameObject("TriangleIcon", typeof(RectTransform), typeof(TriangleGraphic));
            triObj.transform.SetParent(tabRect, false);
            RectTransform triRect = triObj.GetComponent<RectTransform>();
            triRect.anchorMin = new Vector2(0.5f, 0.5f);
            triRect.anchorMax = new Vector2(0.5f, 0.5f);
            triRect.pivot = new Vector2(0.5f, 0.5f);
            triRect.anchoredPosition = new Vector2(0f, isTop ? 1f : -1f);
            triRect.sizeDelta = new Vector2(18f, 10f);
            TriangleGraphic tri = triObj.GetComponent<TriangleGraphic>();
            tri.color = PureWhite;
            tri.raycastTarget = false;
            tri.SetPointUp(false);

            CodexSimCardBandView view = rootObj.AddComponent<CodexSimCardBandView>();
            view.isTop = isTop;
            view.font = useFont;
            view.rootRect = root;
            view.panelRect = panelRect;
            view.battleRow = rowRect;
            view.shadowRect = shadowRect;
            view.sellZoneLeft = sellLeft;
            view.sellImageLeft = sellImgLeft;
            view.sellLabelLeft = sellLblLeft;
            view.sellZoneRight = sellRight;
            view.sellImageRight = sellImgRight;
            view.sellLabelRight = sellLblRight;
            view.healthBarStrip = healthStrip;
            view.controller = owner;

            rootObj.SetActive(false);
            return view;
        }

        public void PopIn(IReadOnlyList<CardSlot> slots)
        {
            isCombatMode = false;
            combatRevealT = 0f;
            if (healthBarStrip != null)
            {
                healthBarStrip.SetRevealedHeight(0f);
            }

            if (!gameObject.activeSelf)
            {
                if (isTop)
                {
                    topSlideT = 0f;
                    rootRect.sizeDelta = new Vector2(CombatBandWidth, BaseBandHeight);
                    rootRect.anchoredPosition = new Vector2(0f, BaseBandHeight + TopOffscreenPadding);
                }
                else
                {
                    bottomAnimatedHeight = 0f;
                    rootRect.sizeDelta = new Vector2(BottomBandWidth, 0f);
                    rootRect.anchoredPosition = Vector2.zero;
                    ApplyBottomSetupGeometry();
                }

                gameObject.SetActive(true);
            }

            isShowing = true;
            RefreshSlots(slots, attachCooldownShades: false);
        }

        public void SlideOut()
        {
            isShowing = false;
            isCombatMode = false;
            HideDropHighlight();
        }

        public void HideImmediate()
        {
            isShowing = false;
            isCombatMode = false;
            topSlideT = 0f;
            bottomAnimatedHeight = 0f;
            combatRevealT = 0f;
            HideDropHighlight();
            if (healthBarStrip != null)
            {
                healthBarStrip.SetRevealedHeight(0f);
            }

            if (rootRect != null)
            {
                if (isTop)
                {
                    rootRect.sizeDelta = new Vector2(CombatBandWidth, BaseBandHeight);
                    rootRect.anchoredPosition = new Vector2(0f, BaseBandHeight + TopOffscreenPadding);
                }
                else
                {
                    rootRect.sizeDelta = new Vector2(BottomBandWidth, 0f);
                    rootRect.anchoredPosition = Vector2.zero;
                    ApplyBottomSetupGeometry();
                }
            }

            ClearSpawned();
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        public void EnterCombatMode(int maxHealth, IReadOnlyList<CardSlot> slots)
        {
            HideDropHighlight();
            SetSellZoneHighlight(false);
            isCombatMode = true;
            currentOwnerRegeneration = 0;
            if (!gameObject.activeSelf)
            {
                PopIn(slots);
            }

            if (healthBarStrip != null)
            {
                healthBarStrip.SetValues(maxHealth, maxHealth, 0);
            }

            RefreshSlots(slots, attachCooldownShades: true);
        }

        public void ExitCombatMode(IReadOnlyList<CardSlot> setupSlots)
        {
            if (!isCombatMode)
            {
                return;
            }

            isCombatMode = false;
            currentOwnerRegeneration = 0;
            for (int i = 0; i < combatCards.Count; i++)
            {
                combatCards[i]?.ResetTransform();
            }

            combatCards.Clear();
            RefreshSlots(setupSlots, attachCooldownShades: false);
        }

        public void RefreshSlots(IReadOnlyList<CardSlot> slots, bool attachCooldownShades)
        {
            currentSlots = slots;
            ClearSpawned();
            if (battleRow == null)
            {
                return;
            }

            float cellW = CellWidth;
            GameObject track = CardBandSceneView.BuildContinuousTrack(
                battleRow,
                TotalCapacity,
                cellW,
                0f,
                RowHeight,
                true,
                0f);
            spawnedObjects.Add(track);

            Transform accentTf = track.transform.Find("TopAccent");
            if (accentTf is RectTransform accentRect)
            {
                if (isTop)
                {
                    accentRect.anchorMin = new Vector2(0f, 0f);
                    accentRect.anchorMax = new Vector2(1f, 0f);
                    accentRect.pivot = new Vector2(0.5f, 0f);
                    accentRect.anchoredPosition = Vector2.zero;
                    accentRect.sizeDelta = new Vector2(0f, 3f);
                }

                Image accentImg = accentTf.GetComponent<Image>();
                if (accentImg != null)
                {
                    accentImg.color = isTop
                        ? new Color(0.84f, 0.22f, 0.20f, 0.92f)
                        : new Color(0.97f, 0.78f, 0.06f, 0.92f);
                }
            }

            if (slots == null)
            {
                return;
            }

            for (int i = 0; i < slots.Count; i++)
            {
                CardSlot slot = slots[i];
                if (slot.Card == null)
                {
                    continue;
                }

                float x = slot.Column * cellW;
                float width = Mathf.Max(1, slot.Card.Definition.SlotSize) * cellW;
                string bonus = CardRowRenderer.BonusBadge(slots, slot.Card.Uid, 0, currentOwnerRegeneration);
                AddCardWidget(slot.Card, slot.Column, x, width, bonus, attachCooldownShades);
            }
        }

        public void RefreshCombatBonusBadges(int ownerRegeneration)
        {
            if (currentSlots == null)
            {
                return;
            }

            currentOwnerRegeneration = Mathf.Max(0, ownerRegeneration);
            for (int i = 0; i < combatCards.Count; i++)
            {
                CombatCardRuntime runtime = combatCards[i];
                if (runtime == null || runtime.Rect == null)
                {
                    continue;
                }

                string bonus = CardRowRenderer.BonusBadge(
                    currentSlots,
                    runtime.CardUid,
                    0,
                    currentOwnerRegeneration);
                SyncCardBonusPlate(runtime.Rect, bonus);
            }
        }

        public void TickCombatCards(int currentTick, float dt)
        {
            CombatCardRuntime.TickList(combatCards, currentTick, dt, popDirectionY: isTop ? -1f : 1f);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint, Camera cam)
        {
            if (battleRow == null || !gameObject.activeInHierarchy)
            {
                return false;
            }

            return RectTransformUtility.RectangleContainsScreenPoint(battleRow, screenPoint, cam);
        }

        public bool ContainsSellPoint(Vector2 screenPoint, Camera cam)
        {
            if (isTop || !gameObject.activeInHierarchy)
            {
                return false;
            }

            bool leftHit = sellZoneLeft != null &&
                sellZoneLeft.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(sellZoneLeft, screenPoint, cam);
            bool rightHit = sellZoneRight != null &&
                sellZoneRight.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(sellZoneRight, screenPoint, cam);
            return leftHit || rightHit;
        }

        public void SetSellZoneHighlight(bool hot)
        {
            if (isTop)
            {
                return;
            }

            if (sellImageLeft != null) sellImageLeft.color = hot ? SellHotColor : SellColor;
            if (sellLabelLeft != null) sellLabelLeft.color = hot ? PureWhite : InkBlack;
            if (sellImageRight != null) sellImageRight.color = hot ? SellHotColor : SellColor;
            if (sellLabelRight != null) sellLabelRight.color = hot ? PureWhite : InkBlack;
        }

        public int ColumnAtScreenPoint(Vector2 screenPoint, Camera cam, int slotSize)
        {
            if (battleRow == null ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(battleRow, screenPoint, cam, out Vector2 local))
            {
                return 0;
            }

            float cellW = CellWidth;
            int maxCol = Mathf.Max(0, TotalCapacity - Mathf.Max(1, slotSize));
            int col = Mathf.FloorToInt(local.x / cellW);
            return Mathf.Clamp(col, 0, maxCol);
        }

        public void ShowDropHighlight(int column, int slotSize)
        {
            if (battleRow == null)
            {
                return;
            }

            if (slotDropHighlight == null)
            {
                GameObject go = new GameObject("SlotDropHighlight", typeof(RectTransform), typeof(Image), typeof(Outline));
                go.transform.SetParent(battleRow, false);
                slotDropHighlight = go.GetComponent<RectTransform>();
                slotDropHighlight.anchorMin = new Vector2(0f, 1f);
                slotDropHighlight.anchorMax = new Vector2(0f, 1f);
                slotDropHighlight.pivot = new Vector2(0f, 1f);

                Image img = go.GetComponent<Image>();
                img.color = new Color(0.97f, 0.78f, 0.06f, 0.24f);
                img.raycastTarget = false;

                Outline outline = go.GetComponent<Outline>();
                outline.effectColor = TacticalYellow;
                outline.effectDistance = new Vector2(2f, -2f);
            }

            float cellW = CellWidth;
            slotDropHighlight.anchoredPosition = new Vector2(column * cellW, 0f);
            slotDropHighlight.sizeDelta = new Vector2(Mathf.Max(1, slotSize) * cellW, RowHeight);
            slotDropHighlight.gameObject.SetActive(true);
            slotDropHighlight.SetAsLastSibling();
        }

        public void HideDropHighlight()
        {
            if (slotDropHighlight != null)
            {
                slotDropHighlight.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || rootRect == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;

            // 1. 弹出/收起动画：上方采用 TopEnemyCardBandView 的 EaseOutCubic 滑入；
            //    下方采用 CardBandController 的指数阻尼抽屉展开 (1 - Exp(-14 * dt))。
            if (isTop)
            {
                float target = isShowing ? 1f : 0f;
                if (!Mathf.Approximately(topSlideT, target))
                {
                    float step = dt / TopSlideDuration;
                    topSlideT = isShowing
                        ? Mathf.Min(1f, topSlideT + step)
                        : Mathf.Max(0f, topSlideT - step);
                    float eased = EaseOutCubic(topSlideT);
                    float startY = BaseBandHeight + TopOffscreenPadding;
                    rootRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, EdgeBleed, eased));
                }

                if (!isShowing && topSlideT <= 0f && gameObject.activeSelf)
                {
                    ClearSpawned();
                    gameObject.SetActive(false);
                    return;
                }
            }
            else if (!isCombatMode && combatRevealT <= 0.001f)
            {
                float targetH = isShowing ? BaseBandHeight : 0f;
                if (Mathf.Abs(bottomAnimatedHeight - targetH) > 0.5f)
                {
                    float factor = 1f - Mathf.Exp(-14f * dt);
                    bottomAnimatedHeight = Mathf.Lerp(bottomAnimatedHeight, targetH, factor);
                }
                else
                {
                    bottomAnimatedHeight = targetH;
                }

                rootRect.anchoredPosition = Vector2.zero;
                rootRect.sizeDelta = new Vector2(BottomBandWidth, bottomAnimatedHeight);

                if (!isShowing && bottomAnimatedHeight <= 0.5f && gameObject.activeSelf)
                {
                    ClearSpawned();
                    gameObject.SetActive(false);
                    return;
                }
            }

            // 2. 战斗血条展开/收拢动画（与 Map2 CardBandController / TopEnemyCardBandView 一致）
            float combatTarget = isCombatMode ? 1f : 0f;
            if (!Mathf.Approximately(combatRevealT, combatTarget))
            {
                float step = dt / CombatRevealDuration;
                combatRevealT = isCombatMode
                    ? Mathf.Min(1f, combatRevealT + step)
                    : Mathf.Max(0f, combatRevealT - step);

                ApplyCombatGeometry(combatRevealT);
            }
        }

        private void ApplyCombatGeometry(float t)
        {
            float eased = EaseOutCubic(t);
            float revealed = CombatHealthBarStrip.StripHeight * eased;

            if (isTop)
            {
                rootRect.sizeDelta = new Vector2(CombatBandWidth, BaseBandHeight + revealed);
                if (healthBarStrip != null)
                {
                    healthBarStrip.SetRevealedHeight(revealed);
                }
                return;
            }

            float bandWidth = Mathf.Lerp(BottomBandWidth, CombatBandWidth, eased);
            float inset = Mathf.Lerp(SellZoneWidth, 0f, eased);
            rootRect.anchoredPosition = new Vector2(0f, -EdgeBleed * eased);
            rootRect.sizeDelta = new Vector2(bandWidth, BaseBandHeight + EdgeBleed * eased + revealed);

            if (healthBarStrip != null)
            {
                healthBarStrip.Rect.anchoredPosition = new Vector2(0f, -HandleHeight);
                healthBarStrip.SetRevealedHeight(revealed);
            }

            if (battleRow != null)
            {
                battleRow.anchoredPosition = new Vector2(inset, -(HandleHeight + revealed));
                battleRow.sizeDelta = new Vector2(-inset * 2f, RowHeight);
            }

            bool showSell = inset > 4f;
            if (sellZoneLeft != null)
            {
                sellZoneLeft.gameObject.SetActive(showSell);
                sellZoneLeft.offsetMax = new Vector2(inset, -HandleHeight);
            }

            if (sellZoneRight != null)
            {
                sellZoneRight.gameObject.SetActive(showSell);
                sellZoneRight.offsetMin = new Vector2(-inset, 0f);
            }
        }

        private void ApplyBottomSetupGeometry()
        {
            if (isTop)
            {
                return;
            }

            if (battleRow != null)
            {
                battleRow.anchoredPosition = new Vector2(SellZoneWidth, -HandleHeight);
                battleRow.sizeDelta = new Vector2(-SellZoneWidth * 2f, RowHeight);
            }

            if (sellZoneLeft != null)
            {
                sellZoneLeft.gameObject.SetActive(true);
                sellZoneLeft.offsetMin = Vector2.zero;
                sellZoneLeft.offsetMax = new Vector2(SellZoneWidth, -HandleHeight);
            }

            if (sellZoneRight != null)
            {
                sellZoneRight.gameObject.SetActive(true);
                sellZoneRight.offsetMin = new Vector2(-SellZoneWidth, 0f);
                sellZoneRight.offsetMax = new Vector2(0f, -HandleHeight);
            }
        }

        private void AddCardWidget(
            CardInstance card,
            int column,
            float x,
            float width,
            string bonus,
            bool attachCooldownShade)
        {
            GameObject widget = new GameObject(
                (isTop ? "EnemyCard_" : "SelfCard_") + card.Definition.Id,
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            RectTransform rect = widget.GetComponent<RectTransform>();
            rect.SetParent(battleRow, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, RowHeight);
            rect.anchoredPosition = new Vector2(x, 0f);

            Image plate = widget.GetComponent<Image>();
            plate.color = BattlePlateColor;
            plate.raycastTarget = true;
            CardArtLibrary.Attach(widget.transform, card.Definition, BattlePlateColor);

            RectTransform shadeRect = attachCooldownShade
                ? CombatCardRuntime.AttachCooldownShade(widget.transform)
                : null;

            AddFramedBorder(
                widget.transform,
                CardArtLibrary.ResolveFrameColor(card.Definition, CardRowRenderer.FrameColor(card.Definition.SlotSize)),
                2.2f,
                13f);
            if (!string.IsNullOrEmpty(bonus))
            {
                AddBonusBadge(widget.transform, width, bonus);
            }

            const int fontSize = 16;
            Text nameText = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Name",
                card.Definition.DisplayName,
                font,
                fontSize,
                FontStyle.Bold,
                new Vector2(10f, -8f),
                new Vector2(width - 20f, fontSize + 8f),
                TextAnchor.UpperLeft);
            nameText.color = InkBlack;

            Text metaText = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Meta",
                CardText.FaceMeta(card.Definition),
                font,
                fontSize - 4,
                FontStyle.Normal,
                new Vector2(10f, -8f - fontSize - 8f),
                new Vector2(width - 20f, (fontSize + 4f) * 2.2f),
                TextAnchor.UpperLeft);
            metaText.color = InkBlack;
            metaText.lineSpacing = 1.1f;
            metaText.horizontalOverflow = HorizontalWrapMode.Wrap;
            metaText.verticalOverflow = VerticalWrapMode.Overflow;

            RectTransform canvasRect = CardTooltipHost.CanvasRect(transform);
            if (canvasRect != null)
            {
                CardHoverTargetSceneView hover = widget.AddComponent<CardHoverTargetSceneView>();
                hover.Bind(card.Definition, canvasRect, font, false);
            }

            if (!attachCooldownShade && controller != null)
            {
                CodexSimDragHandler drag = widget.AddComponent<CodexSimDragHandler>();
                drag.BindBandCard(controller, card, isTop, column);
            }

            spawnedObjects.Add(widget);
            if (attachCooldownShade)
            {
                combatCards.Add(new CombatCardRuntime
                {
                    CardUid = card.Uid,
                    CardName = card.Definition.DisplayName,
                    Rect = rect,
                    BasePosition = new Vector2(x, 0f),
                    BaseSize = new Vector2(width, RowHeight),
                    BaseSiblingIndex = rect.GetSiblingIndex(),
                    PlateImage = plate,
                    Group = widget.GetComponent<CanvasGroup>(),
                    ShadeRect = shadeRect,
                    CooldownTicks = card.Definition.IsActive ? card.Definition.CooldownTicks : 0,
                    AnchorTick = 0
                });
            }
        }

        private void SyncCardBonusPlate(RectTransform cardRect, string bonus)
        {
            Transform existing = cardRect.Find("BonusPlate");
            if (string.IsNullOrEmpty(bonus))
            {
                if (existing != null)
                {
                    Destroy(existing.gameObject);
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

            float cardWidth = cardRect.sizeDelta.x > 1f ? cardRect.sizeDelta.x : CellWidth;
            AddBonusBadge(cardRect, cardWidth, bonus);
        }

        private void AddBonusBadge(Transform parent, float cardWidth, string text)
        {
            const float height = 20f;
            float width = Mathf.Max(46f, Mathf.Min(cardWidth - 12f, 64f));
            GameObject plate = BoardHudOverlayFactory.CreateBar(
                parent,
                "BonusPlate",
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(4f, 4f),
                new Vector2(4f + width, 4f + height),
                new Color(0.22f, 0.15f, 0.03f, 0.92f));

            AddFramedBorder(plate.transform, new Color(0.98f, 0.80f, 0.36f, 0.95f), 1.4f, 5f);

            Text label = BoardHudOverlayFactory.CreateText(
                plate.transform,
                "Bonus",
                text,
                font,
                12,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(width, height),
                TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.color = new Color(1f, 0.90f, 0.58f, 1f);
        }

        private void ClearSpawned()
        {
            combatCards.Clear();
            for (int i = 0; i < spawnedObjects.Count; i++)
            {
                if (spawnedObjects[i] != null)
                {
                    Destroy(spawnedObjects[i]);
                }
            }

            spawnedObjects.Clear();
        }

        private static RectTransform CreateSellZone(
            RectTransform parent,
            string name,
            bool isLeft,
            Font font,
            out Image image,
            out Text label)
        {
            GameObject obj = BoardHudOverlayFactory.CreateBar(
                parent,
                name,
                new Vector2(isLeft ? 0f : 1f, 0f),
                new Vector2(isLeft ? 0f : 1f, 1f),
                isLeft ? Vector2.zero : new Vector2(-SellZoneWidth, 0f),
                isLeft ? new Vector2(SellZoneWidth, -HandleHeight) : new Vector2(0f, -HandleHeight),
                SellColor);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.pivot = new Vector2(isLeft ? 0f : 1f, 0f);
            image = obj.GetComponent<Image>();
            image.raycastTarget = true;

            Outline border = obj.AddComponent<Outline>();
            border.effectColor = InkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            label = BoardHudOverlayFactory.CreateText(
                obj.transform,
                "Label",
                "撕毁",
                font,
                15,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(SellZoneWidth, 24f),
                TextAnchor.MiddleCenter);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.color = InkBlack;
            return rect;
        }

        private static void AddFramedBorder(Transform parent, Color color, float thickness, float tick)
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
            edge.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }
    }

    /// <summary>
    /// 图鉴战斗模拟里的卡牌拖拽把手：图鉴卡砖与上下卡槽内的卡牌共用。
    /// 支持拖拽落位、跨区移动、拖出/拖到撕毁区移除，以及右键快速移除槽内卡牌。
    /// </summary>
    public sealed class CodexSimDragHandler : MonoBehaviour,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IPointerClickHandler
    {
        private CodexCombatSimController controller;
        private CardDefinition definition;
        private CardInstance instance;
        private bool fromCodex;
        private bool fromTopBand;
        private int sourceColumn;

        public void BindCodexCard(CodexCombatSimController owner, CardDefinition card)
        {
            controller = owner;
            definition = card;
            instance = null;
            fromCodex = true;
            fromTopBand = false;
            sourceColumn = -1;
        }

        public void BindBandCard(
            CodexCombatSimController owner,
            CardInstance card,
            bool isTop,
            int column)
        {
            controller = owner;
            definition = card != null ? card.Definition : null;
            instance = card;
            fromCodex = false;
            fromTopBand = isTop;
            sourceColumn = column;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (controller == null || definition == null)
            {
                return;
            }

            controller.BeginDrag(definition, instance, fromCodex, fromTopBand, sourceColumn, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            controller?.UpdateDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            controller?.EndDrag(eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (fromCodex || controller == null || instance == null || eventData == null)
            {
                return;
            }

            if (eventData.button == PointerEventData.InputButton.Right)
            {
                controller.RemoveCardByUid(fromTopBand, instance.Uid);
            }
        }
    }
}
