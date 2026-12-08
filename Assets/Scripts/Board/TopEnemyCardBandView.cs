using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 战斗期间从屏幕上方滑入的敌方手牌区（战斗栏）：
    /// 样式参考我方底部卡槽带做上下翻转（战斗栏在上、把手黑条在下），
    /// 敌方卡牌保持正向排版不反转，且不显示撕毁区与背包区。
    /// 倒计时结束进入战斗时，把手黑条与黑块向下滑动露出血条，并驱动卡牌冷却遮罩与施放放大动画。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TopEnemyCardBandView : MonoBehaviour
    {
        private const float BandWidth = 1004f; // 与我方卡槽带去除左右 88px 撕毁区后的 10 格轨道一致
        private const float RowHeight = 135f;  // (292 - 22) * 0.5，对齐 88:118 预览比例
        private const float HandleHeight = 22f;
        private const float TopBleed = 4f;
        private const float BandHeight = TopBleed + RowHeight + HandleHeight;
        private const float OffscreenPaddingY = 56f;
        private const float SlideDuration = 0.34f;
        private const float HealthRevealDuration = 0.30f;
        private const int TotalCapacity = 10;

        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        private static readonly Color BattlePlateColor = new Color(0.98f, 0.97f, 0.93f, 1f);
        private static readonly Color TextColor = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color BrassColor = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color ValueGoldColor = new Color(0.92f, 0.69f, 0.27f, 1f);

        private RectTransform rootRect;
        private RectTransform battleRow;
        private Image gripAccentImage;
        private CombatHealthBarStrip healthBarStrip;
        private Font font;

        private readonly List<GameObject> spawnedObjects = new List<GameObject>();
        private readonly List<CombatCardRuntime> combatCards = new List<CombatCardRuntime>();
        private bool isShowing;
        private float slideT;
        private bool healthBarExpanded;
        private float healthRevealT;
        private IReadOnlyList<CardSlot> activeCombatSlots;
        private int activeOwnerWins;
        private int activeOwnerRegeneration;

        public CombatHealthBarStrip HealthBar => healthBarStrip;
        public List<CombatCardRuntime> CombatCards => combatCards;

        public static TopEnemyCardBandView Create(RectTransform parent, Font font)
        {
            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();

            GameObject rootObj = new GameObject("TopEnemyCardBand", typeof(RectTransform));
            RectTransform root = rootObj.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(0.5f, 1f);
            root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.sizeDelta = new Vector2(BandWidth, BandHeight);
            root.anchoredPosition = new Vector2(0f, BandHeight + OffscreenPaddingY);

            // 柔和底部投影
            GameObject shadowObj = new GameObject("Shadow", typeof(RectTransform), typeof(Image));
            shadowObj.transform.SetParent(root, false);
            RectTransform shadowRect = shadowObj.GetComponent<RectTransform>();
            shadowRect.anchorMin = Vector2.zero;
            shadowRect.anchorMax = Vector2.one;
            shadowRect.offsetMin = new Vector2(-10f, -18f);
            shadowRect.offsetMax = new Vector2(12f, 0f);
            Image shadowImg = shadowObj.GetComponent<Image>();
            shadowImg.color = new Color(0f, 0f, 0f, 0.22f);
            shadowImg.raycastTarget = false;

            GameObject innerShadow = new GameObject("InnerShadow", typeof(RectTransform), typeof(Image));
            innerShadow.transform.SetParent(shadowRect, false);
            RectTransform innerRect = innerShadow.GetComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(5f, 4f);
            innerRect.offsetMax = new Vector2(-5f, 0f);
            Image innerImg = innerShadow.GetComponent<Image>();
            innerImg.color = new Color(0f, 0f, 0f, 0.24f);
            innerImg.raycastTarget = false;

            // 主体白底面板 + 2px 锐黑描边
            GameObject panelObj = new GameObject(
                "Panel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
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

            // 敌方血条带（初始高度为 0，在手牌区下方、把手黑条上方展开）
            CombatHealthBarStrip healthStrip = CombatHealthBarStrip.Create(panelRect, useFont, "EnemyHealthBar");
            healthStrip.Rect.anchorMin = new Vector2(0f, 1f);
            healthStrip.Rect.anchorMax = new Vector2(1f, 1f);
            healthStrip.Rect.pivot = new Vector2(0.5f, 1f);
            healthStrip.Rect.anchoredPosition = new Vector2(0f, -(TopBleed + RowHeight));
            healthStrip.Rect.sizeDelta = new Vector2(0f, 0f);

            // 上半部分：敌方战斗手牌行（1004 x 125）
            GameObject rowObj = new GameObject("BattleRow", typeof(RectTransform));
            rowObj.transform.SetParent(panelRect, false);
            RectTransform rowRect = rowObj.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(0f, -TopBleed);
            rowRect.sizeDelta = new Vector2(0f, RowHeight);

            // 底部：翻转至下沿的 22px 黑色战术把手条（随血条展开向下滑动）
            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "Handle",
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 0f),
                new Vector2(0f, HandleHeight),
                InkBlack);

            // 向下突出的居中把手黑块
            GameObject tabObj = new GameObject("DrawerHandleTab", typeof(RectTransform), typeof(Image));
            tabObj.transform.SetParent(root, false);
            RectTransform tabRect = tabObj.GetComponent<RectTransform>();
            tabRect.anchorMin = new Vector2(0.5f, 0f);
            tabRect.anchorMax = new Vector2(0.5f, 0f);
            tabRect.pivot = new Vector2(0.5f, 1f);
            tabRect.anchoredPosition = Vector2.zero;
            tabRect.sizeDelta = new Vector2(52f, 22f);
            Image tabImg = tabObj.GetComponent<Image>();
            tabImg.color = InkBlack;
            tabImg.raycastTarget = false;

            GameObject gripObj = new GameObject("GripAccent", typeof(RectTransform), typeof(Image));
            gripObj.transform.SetParent(tabRect, false);
            RectTransform gripRect = gripObj.GetComponent<RectTransform>();
            gripRect.anchorMin = new Vector2(0f, 0f);
            gripRect.anchorMax = new Vector2(1f, 0f);
            gripRect.pivot = new Vector2(0.5f, 0f);
            gripRect.anchoredPosition = Vector2.zero;
            gripRect.sizeDelta = new Vector2(0f, 3f);
            Image gripImg = gripObj.GetComponent<Image>();
            gripImg.color = CombatCrimson;
            gripImg.raycastTarget = false;

            GameObject triObj = new GameObject("TriangleIcon", typeof(RectTransform), typeof(TriangleGraphic));
            triObj.transform.SetParent(tabRect, false);
            RectTransform triRect = triObj.GetComponent<RectTransform>();
            triRect.anchorMin = new Vector2(0.5f, 0.5f);
            triRect.anchorMax = new Vector2(0.5f, 0.5f);
            triRect.pivot = new Vector2(0.5f, 0.5f);
            triRect.anchoredPosition = new Vector2(0f, 1f);
            triRect.sizeDelta = new Vector2(18f, 10f);
            TriangleGraphic tri = triObj.GetComponent<TriangleGraphic>();
            tri.color = PureWhite;
            tri.raycastTarget = false;
            tri.SetPointUp(false);

            TopEnemyCardBandView view = rootObj.AddComponent<TopEnemyCardBandView>();
            view.rootRect = root;
            view.battleRow = rowRect;
            view.gripAccentImage = gripImg;
            view.healthBarStrip = healthStrip;
            view.font = useFont;

            rootObj.SetActive(false);
            return view;
        }

        public void ShowForPlayer(MatchPlayerState enemyPlayer)
        {
            if (enemyPlayer == null)
            {
                return;
            }

            int capacity = enemyPlayer.Level >= 6
                ? TotalCapacity
                : LoadoutRules.GetBattleCapacity(enemyPlayer.Level);
            ShowSlots(
                capacity,
                enemyPlayer.BattleSlots,
                isPvp: true,
                card => enemyPlayer.EffectiveCardValue(card),
                enemyPlayer.Wins);
        }

        public void ShowSlots(
            int unlockedCapacity,
            IReadOnlyList<CardSlot> slots,
            bool isPvp,
            Func<CardInstance, int> valueResolver = null,
            int ownerWins = 0)
        {
            healthBarExpanded = false;
            healthRevealT = 0f;
            if (healthBarStrip != null)
            {
                healthBarStrip.SetRevealedHeight(0f);
            }

            if (rootRect != null)
            {
                rootRect.sizeDelta = new Vector2(BandWidth, BandHeight);
            }

            if (gripAccentImage != null)
            {
                gripAccentImage.color = isPvp ? TacticalYellow : CombatCrimson;
            }

            activeCombatSlots = null;
            activeOwnerWins = Mathf.Max(0, ownerWins);
            activeOwnerRegeneration = 0;
            RebuildRow(unlockedCapacity, slots, isPvp, valueResolver, attachCooldownShades: false, activeOwnerWins, 0);
            SlideIn();
        }

        /// <summary>
        /// 倒计时结束进入战斗：把手黑条与黑块向下滑出露出血条，并为手牌挂上冷却遮罩。
        /// </summary>
        public void EnterCombatPhase(
            int maxHealth,
            int level,
            IReadOnlyList<CardSlot> combatSlots,
            bool isPvp,
            Func<CardInstance, int> valueResolver = null,
            int ownerWins = 0)
        {
            int capacity = level >= 6
                ? TotalCapacity
                : LoadoutRules.GetBattleCapacity(Mathf.Max(1, level));
            activeCombatSlots = combatSlots;
            activeOwnerWins = Mathf.Max(0, ownerWins);
            activeOwnerRegeneration = 0;
            RebuildRow(capacity, combatSlots, isPvp, valueResolver, attachCooldownShades: true, activeOwnerWins, 0);

            if (healthBarStrip != null)
            {
                healthBarStrip.SetValues(maxHealth, maxHealth, 0);
            }

            healthBarExpanded = true;
            if (!gameObject.activeSelf)
            {
                SlideIn();
            }
        }

        public void RefreshCombatBonusBadges(int ownerRegeneration)
        {
            if (activeCombatSlots == null)
            {
                return;
            }

            activeOwnerRegeneration = Mathf.Max(0, ownerRegeneration);
            for (int i = 0; i < combatCards.Count; i++)
            {
                CombatCardRuntime runtime = combatCards[i];
                if (runtime == null || runtime.Rect == null)
                {
                    continue;
                }

                string bonus = CardRowRenderer.BonusBadge(
                    activeCombatSlots,
                    runtime.CardUid,
                    activeOwnerWins,
                    activeOwnerRegeneration);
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

            float cardWidth = cardRect.sizeDelta.x > 1f ? cardRect.sizeDelta.x : (BandWidth / TotalCapacity);
            AddBonusBadge(cardRect, cardWidth, bonus);
        }

        public void TickCombatCards(int currentTick, float dt)
        {
            // 敌方卡槽位于屏幕上沿，触发施放时向场地（向下）探出并放大，避免裁出屏幕顶边
            CombatCardRuntime.TickList(combatCards, currentTick, dt, popDirectionY: -1f);
        }

        public void ReplaceCardAndResetCooldowns(
            int oldCardUid,
            int newCardUid,
            string newCardId,
            int currentCombatTick)
        {
            CombatCardRuntime existing = null;
            int existingIndex = -1;
            for (int i = 0; i < combatCards.Count; i++)
            {
                if (combatCards[i] != null && combatCards[i].CardUid == oldCardUid)
                {
                    existing = combatCards[i];
                    existingIndex = i;
                    break;
                }
            }

            if (existing != null &&
                battleRow != null &&
                !string.IsNullOrEmpty(newCardId) &&
                ProjectArtOfAll.Core.Cards.CardDatabase.Instance.TryGet(
                    newCardId,
                    out ProjectArtOfAll.Core.Cards.CardDefinition newDef))
            {
                Vector2 oldPos = existing.BasePosition;
                Vector2 oldSize = existing.BaseSize;
                GameObject oldObj = existing.Rect != null ? existing.Rect.gameObject : null;
                combatCards.RemoveAt(existingIndex);

                var newCard = new CardInstance(newCardUid, newDef);
                AddCardWidget(
                    newCard,
                    oldPos.x,
                    oldSize.x,
                    string.Empty,
                    attachCooldownShade: true,
                    CardText.CardModifierContext.FromLoadout(
                        newCard, activeCombatSlots, activeOwnerWins, activeOwnerRegeneration));

                if (oldObj != null)
                {
                    spawnedObjects.Remove(oldObj);
                    Destroy(oldObj);
                }
            }

            for (int i = 0; i < combatCards.Count; i++)
            {
                CombatCardRuntime runtime = combatCards[i];
                if (runtime == null)
                {
                    continue;
                }

                runtime.AnchorTick = currentCombatTick;
                runtime.CastAnimElapsed = -1f;
                runtime.ResetTransform();
            }
        }

        public void SlideOut()
        {
            isShowing = false;
            healthBarExpanded = false;
        }

        public void HideImmediate()
        {
            isShowing = false;
            healthBarExpanded = false;
            slideT = 0f;
            healthRevealT = 0f;
            if (healthBarStrip != null)
            {
                healthBarStrip.SetRevealedHeight(0f);
            }

            if (rootRect != null)
            {
                rootRect.sizeDelta = new Vector2(BandWidth, BandHeight);
                rootRect.anchoredPosition = new Vector2(0f, BandHeight + OffscreenPaddingY);
            }

            ClearSpawned();
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void SlideIn()
        {
            if (!gameObject.activeSelf)
            {
                slideT = 0f;
                if (rootRect != null)
                {
                    rootRect.anchoredPosition = new Vector2(0f, BandHeight + OffscreenPaddingY);
                }

                gameObject.SetActive(true);
            }

            isShowing = true;
        }

        private void Update()
        {
            if (!Application.isPlaying || rootRect == null)
            {
                return;
            }

            float target = isShowing ? 1f : 0f;
            if (!Mathf.Approximately(slideT, target))
            {
                float step = Time.deltaTime / SlideDuration;
                slideT = isShowing
                    ? Mathf.Min(1f, slideT + step)
                    : Mathf.Max(0f, slideT - step);

                float eased = EaseOutCubic(slideT);
                float startY = BandHeight + OffscreenPaddingY;
                float endY = TopBleed;
                rootRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, endY, eased));
            }

            float healthTarget = healthBarExpanded ? 1f : 0f;
            if (!Mathf.Approximately(healthRevealT, healthTarget))
            {
                float hStep = Time.unscaledDeltaTime / HealthRevealDuration;
                healthRevealT = healthBarExpanded
                    ? Mathf.Min(1f, healthRevealT + hStep)
                    : Mathf.Max(0f, healthRevealT - hStep);

                float easedH = EaseOutCubic(healthRevealT);
                float revealed = CombatHealthBarStrip.StripHeight * easedH;
                rootRect.sizeDelta = new Vector2(BandWidth, BandHeight + revealed);
                if (healthBarStrip != null)
                {
                    healthBarStrip.SetRevealedHeight(revealed);
                }
            }

            if (!isShowing && slideT <= 0f && gameObject.activeSelf)
            {
                ClearSpawned();
                gameObject.SetActive(false);
            }
        }

        private void RebuildRow(
            int unlockedCapacity,
            IReadOnlyList<CardSlot> slots,
            bool isPvp,
            Func<CardInstance, int> valueResolver,
            bool attachCooldownShades,
            int ownerWins,
            int ownerRegeneration)
        {
            ClearSpawned();
            if (battleRow == null)
            {
                return;
            }

            int unlocked = Mathf.Clamp(unlockedCapacity, 1, TotalCapacity);
            const float cellGap = 0f;
            float cellWidth = (BandWidth - cellGap * (TotalCapacity - 1)) / TotalCapacity;
            int leftLocked = Mathf.Max(0, TotalCapacity - unlocked) / 2;

            CardBandSceneView.BuildCenteredBattleTrackWithLockedWings(
                battleRow,
                unlocked,
                TotalCapacity,
                cellWidth,
                cellGap,
                RowHeight,
                0f);

            Transform trackTf = battleRow.Find("SlotTrack");
            if (trackTf != null)
            {
                spawnedObjects.Add(trackTf.gameObject);
                Transform accentTf = trackTf.Find("TopAccent");
                if (accentTf is RectTransform accentRect)
                {
                    accentRect.anchorMin = new Vector2(0f, 0f);
                    accentRect.anchorMax = new Vector2(1f, 0f);
                    accentRect.pivot = new Vector2(0.5f, 0f);
                    accentRect.anchoredPosition = Vector2.zero;
                    accentRect.sizeDelta = new Vector2(0f, 3f);
                    Image accentImg = accentTf.GetComponent<Image>();
                    if (accentImg != null)
                    {
                        accentImg.color = isPvp
                            ? new Color(0.97f, 0.78f, 0.06f, 0.92f)
                            : new Color(0.84f, 0.22f, 0.20f, 0.92f);
                    }
                }
            }

            Transform leftWing = battleRow.Find("LockedWingLeft");
            if (leftWing != null)
            {
                spawnedObjects.Add(leftWing.gameObject);
            }

            Transform rightWing = battleRow.Find("LockedWingRight");
            if (rightWing != null)
            {
                spawnedObjects.Add(rightWing.gameObject);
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

                int slotSize = Mathf.Max(1, slot.Card.Definition.SlotSize);
                float x = (leftLocked + slot.Column) * (cellWidth + cellGap);
                float width = slotSize * cellWidth + (slotSize - 1) * cellGap;
                string bonus = CardRowRenderer.BonusBadge(slots, slot.Card.Uid, ownerWins, ownerRegeneration);
                AddCardWidget(
                    slot.Card,
                    x,
                    width,
                    bonus,
                    attachCooldownShades,
                    CardText.CardModifierContext.FromLoadout(
                        slot.Card, slots, ownerWins, ownerRegeneration));
            }
        }

        private void AddCardWidget(
            CardInstance card,
            float x,
            float width,
            string bonus,
            bool attachCooldownShade,
            CardText.CardModifierContext modifiers)
        {
            GameObject widget = new GameObject(
                "EnemyCard_" + card.Definition.Id,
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

            CardRowRenderer.AddFramedBorder(
                widget.transform,
                CardArtLibrary.ResolveFrameColor(card.Definition, FrameColor(card.Definition.SlotSize)),
                2.2f,
                13f);
            if (!string.IsNullOrEmpty(bonus))
            {
                AddBonusBadge(widget.transform, width, bonus);
            }

            const int fontSize = 12;
            bool multilineName = !string.IsNullOrEmpty(card.Definition.DisplayName) &&
                                 card.Definition.DisplayName.IndexOf('\n') >= 0;
            float nameHeight = multilineName ? (fontSize + 4f) * 2f + 2f : fontSize + 8f;
            float metaOffsetY = multilineName ? (-11f - fontSize * 2f - 10f) : (-11f - fontSize - 12f);
            Text name = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Name",
                card.Definition.DisplayName,
                font,
                fontSize,
                FontStyle.Bold,
                new Vector2(9f, -11f),
                new Vector2(width - 18f, nameHeight),
                TextAnchor.UpperLeft);
            name.color = TextColor;
            name.lineSpacing = 1.05f;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 8;
            name.resizeTextMaxSize = fontSize;

            Text meta = BoardHudOverlayFactory.CreateText(
                widget.transform,
                "Meta",
                CardText.FaceMeta(card.Definition),
                font,
                fontSize - 2,
                FontStyle.Normal,
                new Vector2(9f, metaOffsetY),
                new Vector2(width - 18f, (fontSize + 4f) * 2.4f),
                TextAnchor.UpperLeft);
            meta.color = TextColor;
            meta.lineSpacing = 1.2f;
            meta.horizontalOverflow = HorizontalWrapMode.Wrap;
            meta.verticalOverflow = VerticalWrapMode.Overflow;

            RectTransform canvasRect = CardTooltipHost.CanvasRect(transform);
            if (canvasRect != null)
            {
                CardHoverTargetSceneView hover = widget.AddComponent<CardHoverTargetSceneView>();
                hover.Bind(
                    card.Definition,
                    canvasRect,
                    font,
                    false,
                    modifierContext: modifiers);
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

            CardRowRenderer.AddFramedBorder(
                plate.transform,
                new Color(0.98f, 0.80f, 0.36f, 0.95f),
                1.4f,
                5f);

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
            Stretch(label.rectTransform);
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

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
