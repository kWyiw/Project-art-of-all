using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 在现有双卡槽 + 两侧立绘战斗 UI 上直接重播 <see cref="CombatResult.Timeline"/>：
    /// 1. 倒计时结束时，展开我方上方血条（同时收拢撕毁块）与敌方下方血条；
    /// 2. 战斗期间保留每张牌的灰色上下冷却遮罩，并在每次 CD 结束施放时向场地方向移动并放大；
    /// 3. 实时同步双方血条、护盾条、血量/血上限数值与增减跳字，结束时按权威结果收口并恢复棋盘 HUD。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatArenaPlaybackController : MonoBehaviour
    {
        private const int TicksPerSecond = CombatSimulation.TicksPerSecond;
        private const float DisplayTotalSeconds =
            CombatSimulation.TimeoutStartTick / (float)TicksPerSecond;
        private const float RevealWaitSeconds = 0.34f;
        private const float EndHoldSeconds = 0.70f;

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
            public List<CombatCardRuntime> Cards;
            public Action<int> OnRegenerationChanged;
            public bool FloatPopupUp;
            public bool IsUnknownHealth;
        }

        private readonly List<GameEvent> timeline = new List<GameEvent>();
        private SideState selfSide;
        private SideState foeSide;
        private CombatResult appliedResult;
        private CardBandController cardBand;
        private TopEnemyCardBandView enemyBand;
        private CombatIntroOverlayView introOverlay;
        private Action onFinished;

        private float speed = 2f;
        private bool skipped;
        private int revivePauseStartTick = -1;
        private int totalPausedTicks;
        private Coroutine runningRoutine;

        public void Play(
            CombatResolvedEvent combat,
            bool selfIsLeftInBattle,
            CardBandController selfBand,
            TopEnemyCardBandView topEnemyBand,
            CombatIntroOverlayView combatIntro,
            Action onComplete)
        {
            if (runningRoutine != null)
            {
                StopCoroutine(runningRoutine);
                runningRoutine = null;
            }

            if (combat == null || combat.Result == null || selfBand == null || topEnemyBand == null)
            {
                onComplete?.Invoke();
                return;
            }

            appliedResult = combat.Result;
            BattleSnapshot battle = appliedResult.Battle;
            if (battle == null || battle.Left == null || battle.Right == null)
            {
                onComplete?.Invoke();
                return;
            }

            cardBand = selfBand;
            enemyBand = topEnemyBand;
            introOverlay = combatIntro;
            onFinished = onComplete;
            skipped = false;
            revivePauseStartTick = -1;
            totalPausedTicks = 0;

            CombatantSnapshot selfSnap = selfIsLeftInBattle ? battle.Left : battle.Right;
            CombatantSnapshot foeSnap = selfIsLeftInBattle ? battle.Right : battle.Left;
            bool isPvp = foeSnap.PlayerId < 1000;

            // 1. 倒计时结束：展开我方把手（露出血条、收拢撕毁块）与敌方把手（下方露出血条）
            cardBand.EnterCombatMode(selfSnap.MaxHealth, selfSnap.Level, selfSnap.BattleSlots, selfSnap.Wins);
            enemyBand.EnterCombatPhase(foeSnap.MaxHealth, foeSnap.Level, foeSnap.BattleSlots, isPvp, null, foeSnap.Wins);
            cardBand.CombatHealthBar?.ClearPopups();
            cardBand.CombatHealthBar?.SetUnknownHealthMode(selfSnap.IsUnknownHealth);
            enemyBand.HealthBar?.ClearPopups();
            enemyBand.HealthBar?.SetUnknownHealthMode(foeSnap.IsUnknownHealth);

            selfSide = new SideState
            {
                PlayerId = selfSnap.PlayerId,
                MaxHealth = Mathf.Max(1, selfSnap.MaxHealth),
                Health = Mathf.Max(0, selfSnap.MaxHealth),
                Shield = 0,
                Regeneration = 0,
                Strip = cardBand.CombatHealthBar,
                Cards = cardBand.CombatCards,
                OnRegenerationChanged = regen => cardBand?.RefreshCombatBonusBadges(regen),
                FloatPopupUp = true,
                IsUnknownHealth = selfSnap.IsUnknownHealth
            };

            foeSide = new SideState
            {
                PlayerId = foeSnap.PlayerId,
                MaxHealth = Mathf.Max(1, foeSnap.MaxHealth),
                Health = Mathf.Max(0, foeSnap.MaxHealth),
                Shield = 0,
                Regeneration = 0,
                Strip = enemyBand.HealthBar,
                Cards = enemyBand.CombatCards,
                OnRegenerationChanged = regen => enemyBand?.RefreshCombatBonusBadges(regen),
                FloatPopupUp = false,
                IsUnknownHealth = foeSnap.IsUnknownHealth
            };

            timeline.Clear();
            if (appliedResult.Timeline != null)
            {
                timeline.AddRange(appliedResult.Timeline
                    .OrderBy(e => e.Tick)
                    .ThenBy(e => e.Sequence));
            }

            runningRoutine = StartCoroutine(RunRoutine(selfIsLeftInBattle));
        }

        public void CancelImmediate()
        {
            if (runningRoutine != null)
            {
                StopCoroutine(runningRoutine);
                runningRoutine = null;
            }

            selfSide?.Strip?.ClearPopups();
            foeSide?.Strip?.ClearPopups();
            cardBand?.ForceExitCombatImmediate();
            enemyBand?.HideImmediate();
            introOverlay?.HideImmediate();
            timeline.Clear();
            appliedResult = null;
        }

        private void OnDisable()
        {
            selfSide?.Strip?.ClearPopups();
            foeSide?.Strip?.ClearPopups();
            cardBand?.ForceExitCombatImmediate();
            enemyBand?.HideImmediate();
            introOverlay?.HideImmediate();
            timeline.Clear();
            appliedResult = null;
            runningRoutine = null;
            onFinished = null;
        }

        private IEnumerator RunRoutine(bool selfIsLeftInBattle)
        {
            float duration = Mathf.Max(0.5f, appliedResult.EndTick / (float)TicksPerSecond);
            bool countdownMode = appliedResult.IsEndgameAnomaly ||
                                 (foeSide != null && foeSide.IsUnknownHealth);
            float totalDisplaySeconds = appliedResult.IsEndgameAnomaly
                ? CombatSimulation.EndgameMaxCombatTicks / (float)TicksPerSecond
                : DisplayTotalSeconds;

            if (introOverlay != null)
            {
                introOverlay.ShowCombatStrip(ToggleSpeed, () => skipped = true, countdownMode);
                introOverlay.UpdateCombatStrip(0f, totalDisplaySeconds, speed, countdownMode);
            }

            // 等待双方把手滑动露出血条与撕毁块收拢
            float wait = 0f;
            while (wait < RevealWaitSeconds && !skipped)
            {
                if (!GameSession.IsOnlineMatch && Time.timeScale <= 0f)
                {
                    yield return null;
                    continue;
                }

                wait += Time.unscaledDeltaTime;
                cardBand?.TickCombatCards(0, Time.unscaledDeltaTime);
                enemyBand?.TickCombatCards(0, Time.unscaledDeltaTime);
                yield return null;
            }

            int cursor = 0;
            float clock = 0f;
            int endEffectiveTick = 0;

            while (true)
            {
                if (!GameSession.IsOnlineMatch && Time.timeScale <= 0f)
                {
                    yield return null;
                    continue;
                }

                if (!skipped)
                {
                    clock += Time.unscaledDeltaTime * speed;
                }

                if (clock >= duration || skipped)
                {
                    bool allowPopups = !skipped;
                    clock = duration;
                    int finalTimelineTick = Mathf.FloorToInt(duration * TicksPerSecond);
                    while (cursor < timeline.Count)
                    {
                        ApplyEvent(
                            timeline[cursor++],
                            finalTimelineTick,
                            allowPopups);
                    }

                    endEffectiveTick = revivePauseStartTick >= 0
                        ? revivePauseStartTick - totalPausedTicks
                        : Math.Max(0, finalTimelineTick - totalPausedTicks);
                    break;
                }

                int currentTick = Mathf.FloorToInt(Mathf.Min(clock, duration) * TicksPerSecond);
                while (cursor < timeline.Count && (timeline[cursor].Tick / (float)TicksPerSecond) <= clock)
                {
                    ApplyEvent(timeline[cursor++], currentTick);
                }

                int effectiveCombatTick = revivePauseStartTick >= 0
                    ? revivePauseStartTick - totalPausedTicks
                    : Math.Max(0, currentTick - totalPausedTicks);

                introOverlay?.UpdateCombatStrip(
                    effectiveCombatTick / (float)TicksPerSecond,
                    totalDisplaySeconds,
                    speed,
                    countdownMode);
                cardBand?.TickCombatCards(effectiveCombatTick, Time.unscaledDeltaTime);
                enemyBand?.TickCombatCards(effectiveCombatTick, Time.unscaledDeltaTime);
                yield return null;
            }

            ApplyFinalSnapshot(selfIsLeftInBattle);
            RefreshStrip(selfSide);
            RefreshStrip(foeSide);
            introOverlay?.UpdateCombatStrip(
                endEffectiveTick / (float)TicksPerSecond,
                totalDisplaySeconds,
                speed,
                countdownMode);

            int endTick = endEffectiveTick;
            float hold = 0f;
            while (hold < EndHoldSeconds)
            {
                if (!GameSession.IsOnlineMatch && Time.timeScale <= 0f)
                {
                    yield return null;
                    continue;
                }

                hold += Time.unscaledDeltaTime;
                cardBand?.TickCombatCards(endTick, Time.unscaledDeltaTime);
                enemyBand?.TickCombatCards(endTick, Time.unscaledDeltaTime);
                yield return null;
            }

            cardBand?.ExitCombatMode();
            enemyBand?.SlideOut();
            introOverlay?.HideImmediate();

            runningRoutine = null;
            timeline.Clear();
            appliedResult = null;
            Action callback = onFinished;
            onFinished = null;
            callback?.Invoke();
        }

        private void ToggleSpeed()
        {
            speed = speed < 1.5f ? 2f : speed < 3f ? 4f : 1f;
        }

        private void ApplyFinalSnapshot(bool selfIsLeftInBattle)
        {
            if (appliedResult == null)
            {
                return;
            }

            if (selfSide != null)
            {
                selfSide.Health = Mathf.Clamp(
                    selfIsLeftInBattle ? appliedResult.LeftHealth : appliedResult.RightHealth,
                    0,
                    selfSide.MaxHealth);
                selfSide.Shield = Mathf.Max(
                    0,
                    selfIsLeftInBattle ? appliedResult.LeftShield : appliedResult.RightShield);
            }

            if (foeSide != null)
            {
                foeSide.Health = foeSide.IsUnknownHealth
                    ? foeSide.MaxHealth
                    : Mathf.Clamp(
                        selfIsLeftInBattle ? appliedResult.RightHealth : appliedResult.LeftHealth,
                        0,
                        foeSide.MaxHealth);
                foeSide.Shield = foeSide.IsUnknownHealth
                    ? 0
                    : Mathf.Max(
                        0,
                        selfIsLeftInBattle ? appliedResult.RightShield : appliedResult.LeftShield);
            }
        }

        private void ApplyEvent(GameEvent gameEvent, int currentTick, bool spawnPopups = true)
        {
            if (gameEvent is CardCastEvent cast)
            {
                SideState side = SideOf(cast.PlayerId);
                CombatCardRuntime card = FindCard(side, cast.CardUid);
                card?.TriggerCast(Math.Max(0, (int)cast.Tick - totalPausedTicks));
                return;
            }

            if (gameEvent is CombatReviveStartedEvent reviveStarted)
            {
                revivePauseStartTick = (int)reviveStarted.Tick;
                SideState side = SideOf(reviveStarted.PlayerId);
                if (side != null && spawnPopups)
                {
                    side.Strip?.SpawnPopup(
                        "复活中...",
                        new Color(1f, 0.86f, 0.28f, 1f),
                        side.FloatPopupUp,
                        rowOffset: 1);
                }

                return;
            }

            if (gameEvent is CombatReviveCompletedEvent reviveCompleted)
            {
                if (revivePauseStartTick >= 0)
                {
                    totalPausedTicks += Math.Max(0, (int)reviveCompleted.Tick - revivePauseStartTick);
                    revivePauseStartTick = -1;
                }

                int effectiveTick = Math.Max(0, (int)reviveCompleted.Tick - totalPausedTicks);
                SideState side = SideOf(reviveCompleted.PlayerId);
                if (side != null)
                {
                    side.Health = Mathf.Clamp(reviveCompleted.RestoredHealth, 0, side.MaxHealth);
                    RefreshStrip(side);
                    if (spawnPopups)
                    {
                        side.Strip?.SpawnPopup(
                            "复活",
                            new Color(1f, 0.86f, 0.28f, 1f),
                            side.FloatPopupUp,
                            rowOffset: 0);
                    }
                }

                if (selfSide != null && reviveCompleted.PlayerId == selfSide.PlayerId)
                {
                    cardBand?.ReplaceCombatCardAndResetCooldowns(
                        reviveCompleted.OldCardUid,
                        reviveCompleted.NewCardUid,
                        reviveCompleted.NewCardId,
                        effectiveTick);
                }

                if (foeSide != null && reviveCompleted.PlayerId == foeSide.PlayerId)
                {
                    enemyBand?.ReplaceCardAndResetCooldowns(
                        reviveCompleted.OldCardUid,
                        reviveCompleted.NewCardUid,
                        reviveCompleted.NewCardId,
                        effectiveTick);
                }

                return;
            }

            if (gameEvent is CombatDebuffsClearedEvent)
            {
                return;
            }

            if (gameEvent is CooldownChangedEvent cdChanged)
            {
                SideState side = SideOf(cdChanged.PlayerId);
                CombatCardRuntime card = FindCard(side, cdChanged.CardUid);
                if (card != null)
                {
                    card.CooldownTicks = cdChanged.CooldownTicks;
                }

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
                SideState side = SideOf(charge.PlayerId);
                CombatCardRuntime card = FindCard(side, charge.CardUid);
                if (card != null && charge.Ticks > 0)
                {
                    card.AnchorTick -= charge.Ticks;
                }

                return;
            }

            if (gameEvent is CardDestroyedEvent destroyed)
            {
                SideState side = SideOf(destroyed.PlayerId);
                CombatCardRuntime card = FindCard(side, destroyed.CardUid);
                if (card != null)
                {
                    bool wasDestroyed = card.Destroyed;
                    card.Destroyed = true;
                    if (!wasDestroyed && spawnPopups && card.Rect != null)
                    {
                        RectTransform canvasRoot = CardTooltipHost.CanvasRect(card.Rect);
                        if (canvasRoot != null)
                        {
                            CardTearSnapshot snap = CardTearPlayback.CaptureFromRect(card.Rect);
                            CardTearPlayback.SpawnInPlaceShred(canvasRoot, snap);
                        }
                    }
                }

                return;
            }

            if (gameEvent is CardRepairedEvent repaired)
            {
                SideState side = SideOf(repaired.PlayerId);
                CombatCardRuntime card = FindCard(side, repaired.CardUid);
                if (card != null)
                {
                    card.Destroyed = false;
                    card.AnchorTick = Math.Max(0, (int)repaired.Tick - totalPausedTicks);
                }

                return;
            }

            if (gameEvent is DamageDealtEvent damage)
            {
                SideState target = SideOf(damage.TargetPlayerId);
                if (target == null)
                {
                    return;
                }

                if (!target.IsUnknownHealth)
                {
                    target.Shield = Mathf.Max(0, target.Shield - damage.ShieldAbsorbed);
                    int hpLoss = Mathf.Max(0, damage.Amount - damage.ShieldAbsorbed);
                    target.Health = Mathf.Max(0, target.Health - hpLoss);
                }

                RefreshStrip(target);
                if (spawnPopups && damage.Amount > 0)
                {
                    target.Strip?.SpawnPopup(string.Concat("-", damage.Amount.ToString()), DamageColor, target.FloatPopupUp);
                }

                return;
            }

            if (gameEvent is HealthRestoredEvent restored)
            {
                SideState side = SideOf(restored.PlayerId);
                if (side == null)
                {
                    return;
                }

                int healed = Mathf.Max(0, restored.ActualAmount);
                side.Health = Mathf.Min(side.MaxHealth, side.Health + healed);
                RefreshStrip(side);
                if (spawnPopups && healed > 0)
                {
                    side.Strip?.SpawnPopup(string.Concat("+", healed.ToString()), HealColor, side.FloatPopupUp, rowOffset: 1);
                }

                return;
            }

            if (gameEvent is ShieldGainedEvent shieldGain)
            {
                SideState side = SideOf(shieldGain.PlayerId);
                if (side == null)
                {
                    return;
                }

                side.Shield += shieldGain.Amount;
                RefreshStrip(side);
                if (spawnPopups && shieldGain.Amount > 0)
                {
                    side.Strip?.SpawnPopup(string.Concat("+", shieldGain.Amount.ToString(), " 盾"), ShieldColor, side.FloatPopupUp);
                }

                return;
            }

            if (gameEvent is StatusAppliedEvent status && status.Status == StatusKind.Regeneration && status.Layers != 0)
            {
                SideState side = SideOf(status.PlayerId);
                if (side == null)
                {
                    return;
                }

                side.Regeneration = Mathf.Max(0, side.Regeneration + status.Layers);
                side.OnRegenerationChanged?.Invoke(side.Regeneration);
                return;
            }

            if (gameEvent is CombatNonCombatRollBonusEvent rollBonus)
            {
                SideState side = SideOf(rollBonus.PlayerId);
                if (side != null && spawnPopups && rollBonus.Modifier > 0)
                {
                    side.Strip?.SpawnPopup(
                        string.Concat("掷骰+", rollBonus.Modifier.ToString()),
                        HealColor,
                        side.FloatPopupUp,
                        rowOffset: 1);
                }
            }
        }

        private SideState SideOf(int playerId)
        {
            if (selfSide != null && selfSide.PlayerId == playerId)
            {
                return selfSide;
            }

            if (foeSide != null && foeSide.PlayerId == playerId)
            {
                return foeSide;
            }

            return null;
        }

        private static CombatCardRuntime FindCard(SideState side, int cardUid)
        {
            if (side == null || side.Cards == null)
            {
                return null;
            }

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
            if (side == null || side.Strip == null)
            {
                return;
            }

            side.Strip.SetValues(side.Health, side.MaxHealth, side.Shield);
        }
    }
}
