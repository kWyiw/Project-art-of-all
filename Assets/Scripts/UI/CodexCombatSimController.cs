using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CombatCardRuntime = ProjectArtOfAll.Board.CombatCardRuntime;
using BoardCombatCardRuntime = ProjectArtOfAll.Board.CombatCardRuntime;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 整合进珍宝图鉴的编辑器专属战斗模拟控制器：
    /// 1. 布阵期：弹出与 Map2 一致的上下双卡槽（上方敌方 / 下方我方）及两侧紧凑控制条；
    /// 2. 开战期：切入与实际游戏一致的战斗样式（暗色幕布、左右红帽/宇航员立绘滑入、
    ///    中央 CombatHudStrip 计时/倍速/直接结束、上下血条展开、卡牌冷却遮罩与施放放大动画、跳字）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CodexCombatSimController : MonoBehaviour
    {
        private const int LabLevel = 5;
        private const int BattleCapacity = 10;
        private const int DefaultHealth = 200;
        private const int HealthStep = 25;
        private const int MinHealth = 25;
        private const int MaxHealth = 999;

        private const int TicksPerSecond = CombatSimulation.TicksPerSecond;
        private const float DisplayTotalSeconds =
            CombatSimulation.TimeoutStartTick / (float)TicksPerSecond;
        private const float RevealWaitSeconds = 0.34f;
        private const float EndHoldSeconds = 1.05f;
        private const float PortraitSlideDuration = 0.42f;
        private const float ScrimFadeDuration = 0.16f;
        private const float PortraitHeight = 760f;
        private const float PortraitWidth = 507f;
        private const float PortraitOffscreenPadding = 80f;
        private const float RedHoodFaceNormX = 0.45f;
        private const float AstronautFaceNormX = 0.50f;
        private const string RedHoodIllustrationPath = "Standees/RedHood/red_hood_illustration";
        private const string AstronautIllustrationPath = "Standees/AstronautGirl/astronaut_girl_illustration";

        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PureWhite = AvgUiTheme.PureWhite;
        private static readonly Color InkBlack = AvgUiTheme.InkBlack;
        private static readonly Color BodyInk = AvgUiTheme.BodyInk;
        private static readonly Color MutedSlate = AvgUiTheme.MutedGray;
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color TacticalYellow = AvgUiTheme.TacticalYellow;
        private static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        private static readonly Color DamageColor = new Color(1.0f, 0.44f, 0.40f, 1f);
        private static readonly Color HealColor = new Color(0.46f, 0.90f, 0.56f, 1f);
        private static readonly Color ShieldColor = new Color(0.42f, 0.80f, 0.98f, 1f);

        private sealed class SideState
        {
            public int PlayerId;
            public int MaxHealth;
            public int Health;
            public int Shield;
            public int Regeneration;
            public CombatHealthBarStrip Strip;
            public List<BoardCombatCardRuntime> Cards;
            public Action<int> OnRegenerationChanged;
            public bool FloatPopupUp;
        }

        private RectTransform hostRoot;
        private Font font;
        private Font numericFont;
        private Action<bool> onPlayingChanged;

        // 战斗舞台层（幕布 + 左右立绘 + 中央战况条）
        private RectTransform arenaLayer;
        private CanvasGroup arenaGroup;
        private RectTransform leftPortraitRoot;
        private Image leftPortraitImage;
        private RectTransform rightPortraitRoot;
        private Image rightPortraitImage;
        private GameObject combatStripObj;
        private Text combatClockText;
        private Text combatSpeedText;
        private Text resultBannerText;
        private GameObject resultBannerObj;

        // 上下双卡槽
        private CodexSimCardBandView topBand;
        private CodexSimCardBandView bottomBand;

        // 布阵控制条（贴合在左右余白区，不遮挡卡槽与选牌框）
        private GameObject controlsRoot;
        private Text topHpLabel;
        private Text topCapLabel;
        private Text bottomHpLabel;
        private Text bottomCapLabel;
        private Text statusLabel;
        private readonly Button[] speedButtons = new Button[3];
        private readonly Image[] speedImages = new Image[3];

        // 卡组数据（带列位，支持留空与相邻光环）
        private readonly List<CardSlot> topSlots = new List<CardSlot>();
        private readonly List<CardSlot> bottomSlots = new List<CardSlot>();
        private int topHealth = DefaultHealth;
        private int bottomHealth = DefaultHealth;
        private float speed = 2f;
        private int nextUid = 1;

        // 状态
        private bool simOpen;
        private bool playingBattle;
        private bool skipped;
        private float arenaElapsed;
        private Coroutine playbackRoutine;
        private readonly List<GameEvent> timeline = new List<GameEvent>();
        private SideState selfSide;
        private SideState foeSide;
        private CombatResult appliedResult;

        // 拖拽状态
        private bool dragging;
        private CardDefinition dragDef;
        private CardInstance dragInstance;
        private bool dragFromCodex;
        private bool dragFromTop;
        private GameObject dragGhost;

        public bool IsSimOpen => simOpen;
        public bool IsPlayingBattle => playingBattle;

        public static CodexCombatSimController Create(
            RectTransform hostRoot,
            Font font,
            Action<bool> onPlayingChanged)
        {
            GameObject go = new GameObject("CodexCombatSim", typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(hostRoot, false);
            Stretch(rect);

            CodexCombatSimController ctrl = go.AddComponent<CodexCombatSimController>();
            ctrl.hostRoot = hostRoot;
            ctrl.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            ctrl.numericFont = DynamicFontGuard.GetSerifFont() ?? ctrl.font;
            ctrl.onPlayingChanged = onPlayingChanged;
            ctrl.Build();
            go.SetActive(false);
            return ctrl;
        }

        public void EnterSimMode()
        {
            simOpen = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            if (arenaLayer != null)
            {
                arenaLayer.gameObject.SetActive(false);
            }

            if (resultBannerObj != null)
            {
                resultBannerObj.SetActive(false);
            }

            if (controlsRoot != null)
            {
                controlsRoot.SetActive(true);
            }

            topBand.PopIn(topSlots);
            bottomBand.PopIn(bottomSlots);
            RefreshControlLabels();
            SetStatus("拖入或点击「敌」「我」布阵（双方各 10c），点「开始模拟」开战。");
        }

        public void ExitSimMode(bool immediate = false)
        {
            StopPlaybackInternal(restoreSetup: false);
            EndDragCleanup();
            simOpen = false;

            if (controlsRoot != null)
            {
                controlsRoot.SetActive(false);
            }

            if (arenaLayer != null)
            {
                arenaLayer.gameObject.SetActive(false);
            }

            if (immediate)
            {
                topBand?.HideImmediate();
                bottomBand?.HideImmediate();
                gameObject.SetActive(false);
            }
            else
            {
                topBand?.SlideOut();
                bottomBand?.SlideOut();
            }
        }

        public void StartSimulation()
        {
            if (!simOpen || playingBattle)
            {
                return;
            }

            if (bottomSlots.Count == 0 || topSlots.Count == 0)
            {
                SetStatus("我方（下）与敌方（上）至少各放 1 张牌才能开始模拟。");
                return;
            }

            EndDragCleanup();
            CardTooltipHost.Hide();

            CombatantSnapshot selfSnap = BuildSnapshot(0, bottomSlots, bottomHealth);
            CombatantSnapshot foeSnap = BuildSnapshot(1, topSlots, topHealth);
            CombatSimulation simulation = new CombatSimulation(
                new BattleSnapshot(selfSnap, foeSnap),
                (ulong)DateTime.UtcNow.Ticks);
            CombatResult result = simulation.RunToCompletion();
            CombatResolvedEvent resolved = new CombatResolvedEvent(0, 1, result);

            playingBattle = true;
            skipped = false;
            arenaElapsed = 0f;
            onPlayingChanged?.Invoke(true);

            if (controlsRoot != null)
            {
                controlsRoot.SetActive(false);
            }

            // 开启实际游戏样式的战斗舞台（幕布 + 双立绘 + 中央战况条）
            ShowBattleArena(selfSnap, foeSnap);

            // 上下卡槽进入战斗态（展开血条、收拢撕毁区、挂冷却遮罩）
            bottomBand.EnterCombatMode(selfSnap.MaxHealth, selfSnap.BattleSlots);
            topBand.EnterCombatMode(foeSnap.MaxHealth, foeSnap.BattleSlots);
            ArrangeCombatLayering();

            appliedResult = result;
            selfSide = new SideState
            {
                PlayerId = selfSnap.PlayerId,
                MaxHealth = Mathf.Max(1, selfSnap.MaxHealth),
                Health = Mathf.Max(0, selfSnap.MaxHealth),
                Shield = 0,
                Regeneration = 0,
                Strip = bottomBand.HealthBar,
                Cards = bottomBand.CombatCards,
                OnRegenerationChanged = regen => bottomBand?.RefreshCombatBonusBadges(regen),
                FloatPopupUp = true
            };
            foeSide = new SideState
            {
                PlayerId = foeSnap.PlayerId,
                MaxHealth = Mathf.Max(1, foeSnap.MaxHealth),
                Health = Mathf.Max(0, foeSnap.MaxHealth),
                Shield = 0,
                Regeneration = 0,
                Strip = topBand.HealthBar,
                Cards = topBand.CombatCards,
                OnRegenerationChanged = regen => topBand?.RefreshCombatBonusBadges(regen),
                FloatPopupUp = false
            };

            timeline.Clear();
            if (result.Timeline != null)
            {
                timeline.AddRange(result.Timeline
                    .OrderBy(e => e.Tick)
                    .ThenBy(e => e.Sequence));
            }

            if (playbackRoutine != null)
            {
                StopCoroutine(playbackRoutine);
            }

            playbackRoutine = StartCoroutine(RunBattleRoutine(resolved));
        }

        public void AddCardQuick(CardDefinition card, bool toTop)
        {
            if (!simOpen || playingBattle || card == null)
            {
                return;
            }

            List<CardSlot> target = toTop ? topSlots : bottomSlots;
            int col = CardSlotRules.NearestFreeColumn(target, card.SlotSize, BattleCapacity, 0, -1);
            if (col < 0)
            {
                SetStatus((toTop ? "敌方" : "我方") + "卡槽放不下 " + card.DisplayName + "（需要 " + card.SlotSize + "c）。");
                return;
            }

            target.Add(new CardSlot(col, new CardInstance(nextUid++, card)));
            target.Sort((a, b) => a.Column.CompareTo(b.Column));
            RefreshBandsAndLabels();
            SetStatus("已将 " + card.DisplayName + " 加入" + (toTop ? "敌方（上）" : "我方（下）") + "。");
        }

        public void RemoveCardByUid(bool fromTop, int cardUid)
        {
            if (!simOpen || playingBattle)
            {
                return;
            }

            List<CardSlot> list = fromTop ? topSlots : bottomSlots;
            int idx = list.FindIndex(s => s.Card != null && s.Card.Uid == cardUid);
            if (idx < 0)
            {
                return;
            }

            string name = list[idx].Card.Definition.DisplayName;
            list.RemoveAt(idx);
            RefreshBandsAndLabels();
            SetStatus("已移除 " + name + "。");
        }

        // ------------------------------------------------------------------ 拖拽交互

        internal void BeginDrag(
            CardDefinition def,
            CardInstance instance,
            bool fromCodex,
            bool fromTop,
            int sourceColumn,
            PointerEventData eventData)
        {
            if (!simOpen || playingBattle || def == null)
            {
                return;
            }

            CardTooltipHost.Hide();
            dragging = true;
            dragDef = def;
            dragInstance = instance;
            dragFromCodex = fromCodex;
            dragFromTop = fromTop;
            ShowGhost(def);
            UpdateDrag(eventData);
        }

        internal void UpdateDrag(PointerEventData eventData)
        {
            if (!dragging || eventData == null)
            {
                return;
            }

            MoveGhost(eventData);

            Camera cam = eventData.pressEventCamera;
            bool overSell = bottomBand != null && bottomBand.ContainsSellPoint(eventData.position, cam);
            bottomBand?.SetSellZoneHighlight(overSell && !dragFromCodex);

            topBand?.HideDropHighlight();
            bottomBand?.HideDropHighlight();
            if (overSell)
            {
                return;
            }

            int ignoreUid = dragInstance != null ? dragInstance.Uid : -1;
            if (topBand != null && topBand.ContainsScreenPoint(eventData.position, cam))
            {
                int wanted = topBand.ColumnAtScreenPoint(eventData.position, cam, dragDef.SlotSize);
                int col = CardSlotRules.NearestFreeColumn(topSlots, dragDef.SlotSize, BattleCapacity, wanted, ignoreUid);
                if (col >= 0)
                {
                    topBand.ShowDropHighlight(col, dragDef.SlotSize);
                }
            }
            else if (bottomBand != null && bottomBand.ContainsScreenPoint(eventData.position, cam))
            {
                int wanted = bottomBand.ColumnAtScreenPoint(eventData.position, cam, dragDef.SlotSize);
                int col = CardSlotRules.NearestFreeColumn(bottomSlots, dragDef.SlotSize, BattleCapacity, wanted, ignoreUid);
                if (col >= 0)
                {
                    bottomBand.ShowDropHighlight(col, dragDef.SlotSize);
                }
            }
        }

        internal void EndDrag(PointerEventData eventData)
        {
            if (!dragging)
            {
                return;
            }

            CardDefinition def = dragDef;
            CardInstance inst = dragInstance;
            bool fromCodex = dragFromCodex;
            bool fromTop = dragFromTop;
            EndDragCleanup();

            if (playingBattle || eventData == null || def == null)
            {
                return;
            }

            Camera cam = eventData.pressEventCamera;
            bool overSell = bottomBand != null && bottomBand.ContainsSellPoint(eventData.position, cam);
            if (overSell)
            {
                if (!fromCodex && inst != null)
                {
                    RemoveCardByUid(fromTop, inst.Uid);
                }
                return;
            }

            bool dropTop = topBand != null && topBand.ContainsScreenPoint(eventData.position, cam);
            bool dropBottom = !dropTop && bottomBand != null && bottomBand.ContainsScreenPoint(eventData.position, cam);

            if (!dropTop && !dropBottom)
            {
                if (!fromCodex && inst != null)
                {
                    RemoveCardByUid(fromTop, inst.Uid);
                }
                else
                {
                    SetStatus("把珍宝拖入上方（敌方）或下方（我方）卡槽即可放入。");
                }
                return;
            }

            List<CardSlot> targetList = dropTop ? topSlots : bottomSlots;
            CodexSimCardBandView targetBand = dropTop ? topBand : bottomBand;
            int wanted = targetBand.ColumnAtScreenPoint(eventData.position, cam, def.SlotSize);
            int ignoreUid = (!fromCodex && fromTop == dropTop && inst != null) ? inst.Uid : -1;
            int col = CardSlotRules.NearestFreeColumn(targetList, def.SlotSize, BattleCapacity, wanted, ignoreUid);
            if (col < 0)
            {
                SetStatus((dropTop ? "敌方" : "我方") + "卡槽空间不足，放不下 " + def.DisplayName + "。");
                return;
            }

            if (!fromCodex && inst != null)
            {
                List<CardSlot> sourceList = fromTop ? topSlots : bottomSlots;
                sourceList.RemoveAll(s => s.Card != null && s.Card.Uid == inst.Uid);
                targetList.Add(new CardSlot(col, inst));
            }
            else
            {
                targetList.Add(new CardSlot(col, new CardInstance(nextUid++, def)));
            }

            targetList.Sort((a, b) => a.Column.CompareTo(b.Column));
            RefreshBandsAndLabels();
            SetStatus("已将 " + def.DisplayName + " 放入" + (dropTop ? "敌方" : "我方") + "第 " + (col + 1) + " 格。");
        }

        private void EndDragCleanup()
        {
            dragging = false;
            dragDef = null;
            dragInstance = null;
            topBand?.HideDropHighlight();
            bottomBand?.HideDropHighlight();
            bottomBand?.SetSellZoneHighlight(false);
            if (dragGhost != null)
            {
                Destroy(dragGhost);
                dragGhost = null;
            }
        }

        // ------------------------------------------------------------------ 战斗回放

        private IEnumerator RunBattleRoutine(CombatResolvedEvent combat)
        {
            float duration = Mathf.Max(0.5f, appliedResult.EndTick / (float)TicksPerSecond);
            UpdateCombatStrip(0f);

            float wait = 0f;
            while (wait < RevealWaitSeconds && !skipped)
            {
                wait += Time.unscaledDeltaTime;
                bottomBand?.TickCombatCards(0, Time.unscaledDeltaTime);
                topBand?.TickCombatCards(0, Time.unscaledDeltaTime);
                yield return null;
            }

            int cursor = 0;
            float clock = 0f;

            while (true)
            {
                if (!skipped)
                {
                    clock += Time.unscaledDeltaTime * speed;
                }

                if (clock >= duration || skipped)
                {
                    clock = duration;
                    while (cursor < timeline.Count)
                    {
                        ApplyEvent(timeline[cursor++]);
                    }
                    break;
                }

                int currentTick = Mathf.FloorToInt(Mathf.Min(clock, duration) * TicksPerSecond);
                while (cursor < timeline.Count && (timeline[cursor].Tick / (float)TicksPerSecond) <= clock)
                {
                    ApplyEvent(timeline[cursor++]);
                }

                RefreshStrip(selfSide);
                RefreshStrip(foeSide);
                UpdateCombatStrip(clock);
                bottomBand?.TickCombatCards(currentTick, Time.unscaledDeltaTime);
                topBand?.TickCombatCards(currentTick, Time.unscaledDeltaTime);
                yield return null;
            }

            // 权威终局收口
            selfSide.Health = Mathf.Clamp(appliedResult.LeftHealth, 0, selfSide.MaxHealth);
            selfSide.Shield = Mathf.Max(0, appliedResult.LeftShield);
            foeSide.Health = Mathf.Clamp(appliedResult.RightHealth, 0, foeSide.MaxHealth);
            foeSide.Shield = Mathf.Max(0, appliedResult.RightShield);
            RefreshStrip(selfSide);
            RefreshStrip(foeSide);
            UpdateCombatStrip(duration);

            string summary = BuildResultSummary(appliedResult, duration);
            if (resultBannerObj != null && resultBannerText != null)
            {
                resultBannerText.text = summary;
                resultBannerObj.SetActive(true);
                resultBannerObj.transform.SetAsLastSibling();
            }

            int endTick = Mathf.FloorToInt(duration * TicksPerSecond);
            float hold = 0f;
            while (hold < EndHoldSeconds)
            {
                hold += Time.unscaledDeltaTime;
                bottomBand?.TickCombatCards(endTick, Time.unscaledDeltaTime);
                topBand?.TickCombatCards(endTick, Time.unscaledDeltaTime);
                yield return null;
            }

            StopPlaybackInternal(restoreSetup: true);
            SetStatus(summary + " · 可调整卡槽后再次模拟。");
        }

        private void StopPlaybackInternal(bool restoreSetup)
        {
            if (playbackRoutine != null)
            {
                StopCoroutine(playbackRoutine);
                playbackRoutine = null;
            }

            bool wasPlaying = playingBattle;
            playingBattle = false;
            skipped = false;

            if (arenaLayer != null)
            {
                arenaLayer.gameObject.SetActive(false);
            }

            if (resultBannerObj != null)
            {
                resultBannerObj.SetActive(false);
            }

            if (restoreSetup && simOpen)
            {
                bottomBand?.ExitCombatMode(bottomSlots);
                topBand?.ExitCombatMode(topSlots);
                if (controlsRoot != null)
                {
                    controlsRoot.SetActive(true);
                }

                RefreshControlLabels();
            }

            if (wasPlaying)
            {
                onPlayingChanged?.Invoke(false);
            }
        }

        private void ApplyEvent(GameEvent gameEvent)
        {
            if (gameEvent is CardCastEvent cast)
            {
                FindCard(SideOf(cast.PlayerId), cast.CardUid)?.TriggerCast((int)cast.Tick);
                return;
            }

            if (gameEvent is CooldownChangedEvent cdChanged)
            {
                BoardCombatCardRuntime card = FindCard(SideOf(cdChanged.PlayerId), cdChanged.CardUid);
                if (card != null) card.CooldownTicks = cdChanged.CooldownTicks;
                return;
            }

            if (gameEvent is MaxHealthChangedEvent maxHealthChanged)
            {
                SideState side = SideOf(maxHealthChanged.PlayerId);
                if (side != null)
                {
                    side.MaxHealth = Mathf.Max(1, maxHealthChanged.MaximumHealth);
                    side.Health = Mathf.Clamp(maxHealthChanged.Health, 0, side.MaxHealth);
                    RefreshStrip(side);
                }

                return;
            }

            if (gameEvent is ChargeAppliedEvent charge)
            {
                BoardCombatCardRuntime card = FindCard(SideOf(charge.PlayerId), charge.CardUid);
                if (card != null && charge.Ticks > 0) card.AnchorTick -= charge.Ticks;
                return;
            }

            if (gameEvent is CardDestroyedEvent destroyed)
            {
                BoardCombatCardRuntime card = FindCard(SideOf(destroyed.PlayerId), destroyed.CardUid);
                if (card != null) card.Destroyed = true;
                return;
            }

            if (gameEvent is CardRepairedEvent repaired)
            {
                BoardCombatCardRuntime card = FindCard(SideOf(repaired.PlayerId), repaired.CardUid);
                if (card != null)
                {
                    card.Destroyed = false;
                    card.AnchorTick = (int)repaired.Tick;
                }
                return;
            }

            if (gameEvent is DamageDealtEvent damage)
            {
                SideState target = SideOf(damage.TargetPlayerId);
                if (target == null) return;
                target.Shield = Mathf.Max(0, target.Shield - damage.ShieldAbsorbed);
                int hpLoss = Mathf.Max(0, damage.Amount - damage.ShieldAbsorbed);
                target.Health = Mathf.Max(0, target.Health - hpLoss);
                RefreshStrip(target);
                target.Strip?.SpawnPopup("-" + damage.Amount, DamageColor, target.FloatPopupUp);
                return;
            }

            if (gameEvent is HealthRestoredEvent restored)
            {
                SideState side = SideOf(restored.PlayerId);
                if (side == null) return;
                int healed = Mathf.Max(0, restored.ActualAmount);
                side.Health = Mathf.Min(side.MaxHealth, side.Health + healed);
                RefreshStrip(side);
                if (healed > 0)
                {
                    side.Strip?.SpawnPopup("+" + healed, HealColor, side.FloatPopupUp);
                }
                return;
            }

            if (gameEvent is ShieldGainedEvent shieldGain)
            {
                SideState side = SideOf(shieldGain.PlayerId);
                if (side == null) return;
                side.Shield += shieldGain.Amount;
                RefreshStrip(side);
                if (shieldGain.Amount > 0)
                {
                    side.Strip?.SpawnPopup("+" + shieldGain.Amount + " 盾", ShieldColor, side.FloatPopupUp);
                }
                return;
            }

            if (gameEvent is StatusAppliedEvent status &&
                status.Status == StatusKind.Regeneration &&
                status.Layers != 0)
            {
                SideState side = SideOf(status.PlayerId);
                if (side == null) return;
                side.Regeneration = Mathf.Max(0, side.Regeneration + status.Layers);
                side.OnRegenerationChanged?.Invoke(side.Regeneration);
            }
        }

        private SideState SideOf(int playerId)
        {
            if (selfSide != null && selfSide.PlayerId == playerId) return selfSide;
            if (foeSide != null && foeSide.PlayerId == playerId) return foeSide;
            return null;
        }

        private static BoardCombatCardRuntime FindCard(SideState side, int cardUid)
        {
            if (side?.Cards == null) return null;
            for (int i = 0; i < side.Cards.Count; i++)
            {
                if (side.Cards[i] != null && side.Cards[i].CardUid == cardUid)
                {
                    return side.Cards[i];
                }
            }
            return null;
        }

        private static void RefreshStrip(SideState side)
        {
            side?.Strip?.SetValues(side.Health, side.MaxHealth, side.Shield);
        }

        private static string BuildResultSummary(CombatResult result, float duration)
        {
            string verdict;
            if (result.WinnerPlayerId == 0)
            {
                verdict = $"我方获胜（余血 {result.LeftHealth}）";
            }
            else if (result.WinnerPlayerId == 1)
            {
                verdict = $"敌方获胜（余血 {result.RightHealth}）";
            }
            else
            {
                verdict = $"平局（我 {result.LeftHealth} : 敌 {result.RightHealth}）";
            }

            return $"{verdict} · 用时 {duration:0.0}s";
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (!simOpen &&
                (topBand == null || !topBand.gameObject.activeSelf) &&
                (bottomBand == null || !bottomBand.gameObject.activeSelf))
            {
                gameObject.SetActive(false);
                return;
            }

            if (playingBattle && arenaLayer != null && arenaLayer.gameObject.activeSelf)
            {
                float dt = Time.unscaledDeltaTime;
                arenaElapsed += dt;

                if (arenaGroup != null)
                {
                    arenaGroup.alpha = Mathf.Clamp01(arenaElapsed / ScrimFadeDuration);
                }

                float slideT = EaseOutCubic(Mathf.Clamp01(arenaElapsed / PortraitSlideDuration));
                float hudWidth = hostRoot != null && hostRoot.rect.width > 1f ? hostRoot.rect.width : 1920f;
                float sideSpace = Mathf.Max(220f, (hudWidth - CardBandController.BaseBandWidth) * 0.5f);
                float midline = sideSpace * 0.5f;

                if (leftPortraitRoot != null && leftPortraitRoot.gameObject.activeSelf)
                {
                    float startX = -(PortraitWidth * 0.5f + PortraitOffscreenPadding);
                    float endX = midline + (0.5f - RedHoodFaceNormX) * PortraitWidth;
                    leftPortraitRoot.anchoredPosition = new Vector2(Mathf.Lerp(startX, endX, slideT), 0f);
                }

                if (rightPortraitRoot != null && rightPortraitRoot.gameObject.activeSelf)
                {
                    float startX = PortraitWidth * 0.5f + PortraitOffscreenPadding;
                    float endX = -midline + (0.5f - AstronautFaceNormX) * PortraitWidth;
                    rightPortraitRoot.anchoredPosition = new Vector2(Mathf.Lerp(startX, endX, slideT), 0f);
                }
            }
        }

        // ------------------------------------------------------------------ UI 构建

        private void Build()
        {
            BuildBattleArenaLayer();
            topBand = CodexSimCardBandView.Create((RectTransform)transform, font, isTop: true, owner: this);
            bottomBand = CodexSimCardBandView.Create((RectTransform)transform, font, isTop: false, owner: this);
            BuildControls();
        }

        private void BuildBattleArenaLayer()
        {
            GameObject layerObj = new GameObject(
                "BattleArenaLayer",
                typeof(RectTransform),
                typeof(Image),
                typeof(CanvasGroup));
            layerObj.transform.SetParent(transform, false);
            arenaLayer = layerObj.GetComponent<RectTransform>();
            Stretch(arenaLayer);

            Image scrim = layerObj.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            arenaGroup = layerObj.GetComponent<CanvasGroup>();
            arenaGroup.alpha = 0f;

            leftPortraitRoot = CreatePortrait(arenaLayer, "LeftPortrait", true, out leftPortraitImage);
            rightPortraitRoot = CreatePortrait(arenaLayer, "RightPortrait", false, out rightPortraitImage);

            // 中央战斗信息条（对齐 CombatIntroOverlayView.BuildCombatStrip）
            combatStripObj = new GameObject(
                "CombatHudStrip",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
            combatStripObj.transform.SetParent(arenaLayer, false);
            RectTransform stripRect = combatStripObj.GetComponent<RectTransform>();
            stripRect.anchorMin = new Vector2(0.5f, 0.5f);
            stripRect.anchorMax = new Vector2(0.5f, 0.5f);
            stripRect.pivot = new Vector2(0.5f, 0.5f);
            stripRect.anchoredPosition = Vector2.zero;
            stripRect.sizeDelta = new Vector2(540f, 84f);

            combatStripObj.GetComponent<Image>().color = PureWhite;
            Outline outline = combatStripObj.GetComponent<Outline>();
            outline.effectColor = new Color(0.54f, 0.57f, 0.62f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);
            Shadow shadow = combatStripObj.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.36f);
            shadow.effectDistance = new Vector2(7f, -9f);

            BoardHudOverlayFactory.CreateBar(
                stripRect,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, 0f),
                CombatCrimson);

            combatClockText = BoardHudOverlayFactory.CreateText(
                stripRect,
                "CombatClock",
                "0.0s / 30.0s",
                numericFont,
                28,
                FontStyle.Bold,
                new Vector2(24f, 0f),
                new Vector2(250f, 84f),
                TextAnchor.MiddleLeft);
            combatClockText.color = InkBlack;

            Button speedBtn = CreateStripButton(
                stripRect,
                "SpeedButton",
                "x2",
                new Vector2(-170f, 0f),
                new Vector2(78f, 42f),
                SoftPanelGray,
                InkBlack,
                out combatSpeedText);
            speedBtn.onClick.AddListener(ToggleSpeed);

            Button skipBtn = CreateStripButton(
                stripRect,
                "SkipButton",
                "直接结束",
                new Vector2(-20f, 0f),
                new Vector2(136f, 42f),
                InkBlack,
                TacticalYellow,
                out _);
            skipBtn.onClick.AddListener(() => skipped = true);

            // 战果横幅（显示在中央条下方）
            resultBannerObj = new GameObject(
                "ResultBanner",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline));
            resultBannerObj.transform.SetParent(arenaLayer, false);
            RectTransform bannerRect = resultBannerObj.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0.5f, 0.5f);
            bannerRect.anchorMax = new Vector2(0.5f, 0.5f);
            bannerRect.pivot = new Vector2(0.5f, 0.5f);
            bannerRect.anchoredPosition = new Vector2(0f, -76f);
            bannerRect.sizeDelta = new Vector2(540f, 46f);
            resultBannerObj.GetComponent<Image>().color = InkBlack;
            Outline bOutline = resultBannerObj.GetComponent<Outline>();
            bOutline.effectColor = TacticalYellow;
            bOutline.effectDistance = new Vector2(2f, -2f);

            resultBannerText = BoardHudOverlayFactory.CreateText(
                bannerRect,
                "Label",
                string.Empty,
                font,
                19,
                FontStyle.Bold,
                Vector2.zero,
                new Vector2(520f, 46f),
                TextAnchor.MiddleCenter);
            Stretch(resultBannerText.rectTransform);
            resultBannerText.color = TacticalYellow;
            resultBannerObj.SetActive(false);

            layerObj.SetActive(false);
        }

        private void BuildControls()
        {
            controlsRoot = new GameObject("SimControls", typeof(RectTransform));
            controlsRoot.transform.SetParent(transform, false);
            Stretch((RectTransform)controlsRoot.transform);

            // 1. 左上：敌方（上方卡槽）血量与清空条（位于标题下方、上方卡槽左侧空档 x=32..440）
            RectTransform topCtrl = CreateWhiteStrip(
                controlsRoot.transform,
                "TopEnemyControls",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(32f, -110f),
                new Vector2(408f, 54f),
                CombatCrimson);

            AddLabel(topCtrl, "Title", "敌方", 14f, 0f, 52f, 54f, 16, FontStyle.Bold, TextAnchor.MiddleLeft, CombatCrimson);
            CreateCompactButton(topCtrl, "TopHpMinus", "-", 68f, 11f, 34f, 32f, SoftPanelGray, InkBlack,
                () => AdjustHealth(true, -HealthStep));
            topHpLabel = AddLabel(topCtrl, "TopHp", topHealth.ToString(), 106f, 0f, 64f, 54f, 18, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);
            CreateCompactButton(topCtrl, "TopHpPlus", "+", 174f, 11f, 34f, 32f, SoftPanelGray, InkBlack,
                () => AdjustHealth(true, HealthStep));
            topCapLabel = AddLabel(topCtrl, "TopCap", "0/10c", 216f, 0f, 76f, 54f, 14, FontStyle.Bold, TextAnchor.MiddleCenter, MutedSlate);
            CreateCompactButton(topCtrl, "TopClear", "清空", 300f, 11f, 94f, 32f, SoftPanelGray, InkBlack,
                () => ClearDeck(true));

            // 2. 左下：我方（下方卡槽）血量、清空、复制给敌方（位于下方卡槽左侧 x=32..352）
            RectTransform bottomLeft = CreateWhiteStrip(
                controlsRoot.transform,
                "BottomSelfControls",
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(32f, 20f),
                new Vector2(320f, 112f),
                TacticalYellow);

            AddLabel(bottomLeft, "Title", "我方", 14f, 8f, 52f, 36f, 16, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            CreateCompactButton(bottomLeft, "SelfHpMinus", "-", 68f, 10f, 34f, 32f, SoftPanelGray, InkBlack,
                () => AdjustHealth(false, -HealthStep));
            bottomHpLabel = AddLabel(bottomLeft, "SelfHp", bottomHealth.ToString(), 106f, 8f, 64f, 36f, 18, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);
            CreateCompactButton(bottomLeft, "SelfHpPlus", "+", 174f, 10f, 34f, 32f, SoftPanelGray, InkBlack,
                () => AdjustHealth(false, HealthStep));
            bottomCapLabel = AddLabel(bottomLeft, "SelfCap", "0/10c", 220f, 8f, 86f, 36f, 14, FontStyle.Bold, TextAnchor.MiddleRight, MutedSlate);

            CreateCompactButton(bottomLeft, "SelfClear", "清空我方", 14f, 62f, 128f, 36f, SoftPanelGray, InkBlack,
                () => ClearDeck(false));
            CreateCompactButton(bottomLeft, "CopyToEnemy", "复制给敌方", 154f, 62f, 152f, 36f, TacticalYellow, InkBlack,
                CopyBottomToTop);

            // 3. 右下：倍速与提示（位于下方卡槽右侧 x=1568..1888）
            RectTransform bottomRight = CreateWhiteStrip(
                controlsRoot.transform,
                "BottomStatusControls",
                new Vector2(1f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 0f),
                new Vector2(-32f, 20f),
                new Vector2(320f, 112f),
                InkBlack);

            AddLabel(bottomRight, "SpeedTitle", "倍速", 14f, 8f, 54f, 36f, 15, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            float[] speeds = { 1f, 2f, 4f };
            for (int i = 0; i < speeds.Length; i++)
            {
                float s = speeds[i];
                Button btn = CreateCompactButton(
                    bottomRight,
                    "Speed_" + Mathf.RoundToInt(s),
                    Mathf.RoundToInt(s) + "x",
                    72f + i * 78f,
                    10f,
                    70f,
                    32f,
                    SoftPanelGray,
                    InkBlack,
                    () => SetSpeed(s));
                speedButtons[i] = btn;
                speedImages[i] = btn.GetComponent<Image>();
            }

            statusLabel = AddLabel(
                bottomRight,
                "Status",
                string.Empty,
                14f,
                52f,
                294f,
                52f,
                13,
                FontStyle.Normal,
                TextAnchor.UpperLeft,
                BodyInk);

            controlsRoot.SetActive(false);
        }

        private void ShowBattleArena(CombatantSnapshot selfSnap, CombatantSnapshot foeSnap)
        {
            if (arenaLayer == null)
            {
                return;
            }

            arenaLayer.gameObject.SetActive(true);
            if (arenaGroup != null)
            {
                arenaGroup.alpha = 0f;
            }

            SetupPortrait(leftPortraitRoot, leftPortraitImage, RedHoodIllustrationPath, true);
            SetupPortrait(rightPortraitRoot, rightPortraitImage, AstronautIllustrationPath, false);

            if (combatStripObj != null)
            {
                combatStripObj.SetActive(true);
            }

            if (resultBannerObj != null)
            {
                resultBannerObj.SetActive(false);
            }
        }

        private void ArrangeCombatLayering()
        {
            arenaLayer?.SetAsFirstSibling();
            bottomBand?.transform.SetAsLastSibling();
            topBand?.transform.SetAsLastSibling();
            combatStripObj?.transform.SetAsLastSibling();
        }

        private void UpdateCombatStrip(float elapsedSeconds)
        {
            if (combatClockText != null)
            {
                bool isOvertime = elapsedSeconds >= DisplayTotalSeconds;
                float shown = Mathf.Min(elapsedSeconds, DisplayTotalSeconds);
                combatClockText.text = string.Concat(
                    shown.ToString("0.0"),
                    "s / ",
                    DisplayTotalSeconds.ToString("0.0"),
                    "s");
                combatClockText.color = isOvertime ? CombatCrimson : InkBlack;
            }

            if (combatSpeedText != null)
            {
                combatSpeedText.text = "x" + Mathf.RoundToInt(speed);
            }
        }

        private void ToggleSpeed()
        {
            SetSpeed(speed < 1.5f ? 2f : speed < 3f ? 4f : 1f);
        }

        private void SetSpeed(float newSpeed)
        {
            speed = newSpeed;
            RefreshSpeedHighlights();
            if (combatSpeedText != null)
            {
                combatSpeedText.text = "x" + Mathf.RoundToInt(speed);
            }
        }

        private void AdjustHealth(bool isTop, int delta)
        {
            if (playingBattle)
            {
                return;
            }

            if (isTop)
            {
                topHealth = Mathf.Clamp(topHealth + delta, MinHealth, MaxHealth);
            }
            else
            {
                bottomHealth = Mathf.Clamp(bottomHealth + delta, MinHealth, MaxHealth);
            }

            RefreshControlLabels();
        }

        private void ClearDeck(bool isTop)
        {
            if (playingBattle)
            {
                return;
            }

            (isTop ? topSlots : bottomSlots).Clear();
            RefreshBandsAndLabels();
            SetStatus("已清空" + (isTop ? "敌方" : "我方") + "卡槽。");
        }

        private void CopyBottomToTop()
        {
            if (playingBattle)
            {
                return;
            }

            topSlots.Clear();
            for (int i = 0; i < bottomSlots.Count; i++)
            {
                CardSlot src = bottomSlots[i];
                if (src.Card != null)
                {
                    topSlots.Add(new CardSlot(src.Column, new CardInstance(nextUid++, src.Card.Definition)));
                }
            }

            topHealth = bottomHealth;
            RefreshBandsAndLabels();
            SetStatus("已将我方卡组与生命值复制到敌方。");
        }

        private void RefreshBandsAndLabels()
        {
            topBand?.RefreshSlots(topSlots, attachCooldownShades: false);
            bottomBand?.RefreshSlots(bottomSlots, attachCooldownShades: false);
            RefreshControlLabels();
        }

        private void RefreshControlLabels()
        {
            if (topHpLabel != null) topHpLabel.text = topHealth.ToString();
            if (bottomHpLabel != null) bottomHpLabel.text = bottomHealth.ToString();

            int topUsed = topSlots.Sum(s => s.Card != null ? s.Card.Definition.SlotSize : 0);
            int bottomUsed = bottomSlots.Sum(s => s.Card != null ? s.Card.Definition.SlotSize : 0);
            if (topCapLabel != null) topCapLabel.text = $"{topUsed}/{BattleCapacity}c";
            if (bottomCapLabel != null) bottomCapLabel.text = $"{bottomUsed}/{BattleCapacity}c";
            RefreshSpeedHighlights();
        }

        private void RefreshSpeedHighlights()
        {
            float[] speeds = { 1f, 2f, 4f };
            for (int i = 0; i < speeds.Length; i++)
            {
                if (speedImages[i] == null) continue;
                bool active = Mathf.Approximately(speed, speeds[i]);
                speedImages[i].color = active ? TacticalYellow : SoftPanelGray;
            }
        }

        private void SetStatus(string message)
        {
            if (statusLabel != null)
            {
                statusLabel.text = message;
            }
        }

        private CombatantSnapshot BuildSnapshot(int playerId, IReadOnlyList<CardSlot> slots, int health)
        {
            List<CardSlot> cloned = new List<CardSlot>(slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Card != null)
                {
                    cloned.Add(new CardSlot(slots[i].Column, new CardInstance(nextUid++, slots[i].Card.Definition)));
                }
            }

            return new CombatantSnapshot(playerId, LabLevel, cloned, health);
        }

        private void ShowGhost(CardDefinition card)
        {
            if (dragGhost != null)
            {
                Destroy(dragGhost);
            }

            float width = Mathf.Max(1, card.SlotSize) * (CodexSimCardBandView.CombatBandWidth / CodexSimCardBandView.TotalCapacity);
            GameObject go = new GameObject("SimDragGhost", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, CodexSimCardBandView.RowHeight);

            Image img = go.GetComponent<Image>();
            img.color = new Color(0.98f, 0.97f, 0.93f, 0.96f);
            img.raycastTarget = false;

            Outline outline = go.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = CardRowRenderer.FrameColor(card.SlotSize);
            outline.effectDistance = new Vector2(2.5f, -2.5f);

            CanvasGroup cg = go.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            cg.alpha = 0.92f;

            AddLabel(rect, "Name", card.DisplayName, 10f, 8f, width - 20f, 26f, 16, FontStyle.Bold, TextAnchor.UpperLeft, InkBlack);
            Text ghostMeta = AddLabel(rect, "Meta", CardText.FaceMeta(card), 10f, 34f, width - 20f, 44f, 12, FontStyle.Normal, TextAnchor.UpperLeft, BodyInk);
            ghostMeta.lineSpacing = 1.1f;

            rect.SetAsLastSibling();
            dragGhost = go;
        }

        private void MoveGhost(PointerEventData eventData)
        {
            if (dragGhost == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)transform, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                ((RectTransform)dragGhost.transform).anchoredPosition = local;
            }
        }

        // ------------------------------------------------------------------ UI 工具

        private static RectTransform CreatePortrait(RectTransform parent, string name, bool isLeft, out Image portraitImage)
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
                0f);

            GameObject imgObj = new GameObject("Illustration", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(rect, false);
            Stretch((RectTransform)imgObj.transform);
            portraitImage = imgObj.GetComponent<Image>();
            portraitImage.preserveAspect = true;
            portraitImage.color = PureWhite;
            portraitImage.raycastTarget = false;
            container.SetActive(false);
            return rect;
        }

        private static void SetupPortrait(RectTransform root, Image img, string path, bool isLeft)
        {
            if (root == null || img == null) return;
            Sprite sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }

            img.sprite = sprite;
            img.enabled = sprite != null;
            root.gameObject.SetActive(sprite != null);
            root.anchoredPosition = new Vector2(
                isLeft ? -(PortraitWidth * 0.5f + PortraitOffscreenPadding) : (PortraitWidth * 0.5f + PortraitOffscreenPadding),
                0f);
        }

        private RectTransform CreateWhiteStrip(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 size,
            Color accentColor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;
            AvgUiTheme.ApplyWhiteCardStyle(go, PureWhite, raycastTarget: true);

            BoardHudOverlayFactory.CreateBar(
                rect,
                "Accent",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(5f, 0f),
                accentColor);
            return rect;
        }

        private Button CreateCompactButton(
            Transform parent,
            string name,
            string label,
            float left,
            float top,
            float width,
            float height,
            Color bgColor,
            Color textColor,
            Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ProjectArtOfAll.UI.PixelOutline), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);

            go.GetComponent<Image>().color = bgColor;
            Outline outline = go.GetComponent<Outline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text txt = AddLabel(rect, "Label", label, 0f, 0f, width, height, 14, FontStyle.Bold, TextAnchor.MiddleCenter, textColor);
            Stretch(txt.rectTransform);
            return btn;
        }

        private Button CreateStripButton(
            RectTransform parent,
            string name,
            string text,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color textColor,
            out Text label)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ProjectArtOfAll.UI.PixelOutline), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            go.GetComponent<Image>().color = bgColor;
            Outline outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.54f, 0.57f, 0.62f, 1f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            Button btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;

            label = AddLabel(rect, "Label", text, 0f, 0f, size.x, size.y, 18, FontStyle.Bold, TextAnchor.MiddleCenter, textColor);
            Stretch(label.rectTransform);
            return btn;
        }

        private Text AddLabel(
            Transform parent,
            string name,
            string contentText,
            float left,
            float top,
            float width,
            float height,
            int size,
            FontStyle style,
            TextAnchor alignment,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);

            Text text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.text = contentText;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.color = color;
            return text;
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
