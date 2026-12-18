using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 事件流：把内核抛出的 GameEvent 串行成一行行看得懂的播报，替代散落在各处的临时状态文案。
    /// 逻辑永远是内核算完的，这里只负责"什么时候给玩家看什么"，因此完全不影响规则。
    /// </summary>
    public sealed class BoardEventFeed : MonoBehaviour
    {
        private const int RowCount = 6;
        private const float ItemInterval = 0.42f;
        private const float RowHeight = 24f;

        private static readonly Color PlainColor = new Color(0.96f, 0.97f, 0.98f, 1f);
        private static readonly Color GainColor = new Color(0.46f, 0.96f, 0.62f, 1f);
        private static readonly Color LossColor = new Color(1.00f, 0.54f, 0.50f, 1f);
        private static readonly Color BrassColor = new Color(1.00f, 0.84f, 0.34f, 1f);
        private static readonly Color PanelColor = new Color(0.14f, 0.16f, 0.19f, 0.86f);
        private static readonly Color BorderColor = new Color(0.85f, 0.88f, 0.92f, 0.28f);

        private struct Entry
        {
            public string Text;
            public Color Color;
        }

        private readonly Queue<Entry> pending = new Queue<Entry>();
        private readonly List<Entry> shown = new List<Entry>();
        [SerializeField] private List<Text> rows = new List<Text>();
        private float nextAt;

        public static BoardEventFeed Create(RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject("BoardEventFeed", typeof(RectTransform));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            BoardEventFeed feed = rootObject.AddComponent<BoardEventFeed>();
            feed.Build(font);
            feed.ApplyBottomRightStyle();
            return feed;
        }

        private void Awake()
        {
            ApplyBottomRightStyle();
        }

        private void OnEnable()
        {
            ApplyBottomRightStyle();
        }

        /// <summary>统一将调试信息框定位至左下角，并应用深灰色半透明底板与高对比文字样式。</summary>
        public void ApplyBottomRightStyle()
        {
            RectTransform rect = transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0f, 0f);
                rect.anchoredPosition = new Vector2(16f, 20f);
                rect.sizeDelta = new Vector2(360f, RowCount * RowHeight + 16f);
            }

            Transform backdropTf = transform.Find("Backdrop");
            if (backdropTf != null)
            {
                Image backdrop = backdropTf.GetComponent<Image>();
                if (backdrop != null)
                {
                    backdrop.color = PanelColor;
                    backdrop.raycastTarget = false;
                }

                Outline outline = backdropTf.GetComponent<Outline>();
                if (outline == null)
                {
                    outline = backdropTf.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                outline.effectColor = BorderColor;
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }

        private void Build(Font font)
        {
            BoardHudOverlayFactory.CreateBar(
                transform, "Backdrop",
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero,
                PanelColor);

            Image backdrop = transform.Find("Backdrop").GetComponent<Image>();
            backdrop.raycastTarget = false;

            for (int i = 0; i < RowCount; i++)
            {
                Text row = BoardHudOverlayFactory.CreateText(
                    transform, "Row" + i, string.Empty, font, 13, FontStyle.Normal,
                    new Vector2(10f, -(8f + i * RowHeight)), new Vector2(340f, RowHeight),
                    TextAnchor.MiddleLeft);
                row.color = PlainColor;
                rows.Add(row);
            }
        }

        /// <summary>把一条播报塞进队列，按 ItemInterval 串行显示（避免一次结算刷掉前一条）。</summary>
        public void Enqueue(string text, Color color)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            pending.Enqueue(new Entry { Text = text, Color = color });
        }

        public void Enqueue(string text)
        {
            Enqueue(text, PlainColor);
        }

        public void Clear()
        {
            pending.Clear();
            shown.Clear();
            RefreshRows();
        }

        private void Update()
        {
            if (pending.Count == 0)
            {
                return;
            }

            if (Time.unscaledTime < nextAt)
            {
                return;
            }

            Bring(pending.Dequeue());
            nextAt = Time.unscaledTime + ItemInterval;
        }

        private void Bring(Entry entry)
        {
            shown.Insert(0, entry);
            while (shown.Count > RowCount)
            {
                shown.RemoveAt(shown.Count - 1);
            }

            RefreshRows();
        }

        private void RefreshRows()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (i < shown.Count)
                {
                    Entry entry = shown[i];
                    rows[i].text = entry.Text;
                    Color color = entry.Color;
                    // 越旧略淡，保持深灰底上的高对比可读性。
                    color.a = i == 0 ? 1f : Mathf.Lerp(0.68f, 0.95f, 1f - (i / (float)RowCount));
                    rows[i].color = color;
                }
                else
                {
                    rows[i].text = string.Empty;
                }
            }
        }

        internal static Color ColorOf(GameEvent gameEvent)
        {
            if (gameEvent is ShardsChangedEvent shards)
            {
                return shards.Delta >= 0 ? GainColor : LossColor;
            }

            if (gameEvent is WinsChangedEvent wins)
            {
                return wins.Delta >= 0 ? GainColor : LossColor;
            }

            if (gameEvent is PlayerLeveledUpEvent)
            {
                return BrassColor;
            }

            if (gameEvent is RewardFailedEvent || gameEvent is CardSoldEvent)
            {
                return LossColor;
            }

            if (gameEvent is CombatResolvedEvent)
            {
                return BrassColor;
            }

            return PlainColor;
        }
    }

    /// <summary>GameEvent → 中文播报。纯展示，不参与任何判定。</summary>
    public static class BoardEventText
    {
        public static string Describe(GameEvent gameEvent, MatchController match)
        {
            switch (gameEvent)
            {
                case TurnStartedEvent turn:
                    return "第 " + turn.RoundNumber + " 轮 · 玩家 " + (turn.PlayerId + 1) + " 行动";
                case DiceRolledEvent dice:
                    return dice.AppliedModifier > 0
                        ? "玩家 " + (dice.PlayerId + 1) + " 掷出 " + dice.RawValue + "+" + dice.AppliedModifier + "（前进 " + dice.Value + " 步）"
                        : "玩家 " + (dice.PlayerId + 1) + " 掷出 " + dice.Value;
                case PlayerTeleportedEvent teleport:
                    return "传送：R" + (teleport.FromNodeId + 1).ToString("D2") + " → R"
                        + (teleport.ToNodeId + 1).ToString("D2");
                case EventTargetRequestedEvent target:
                    return "未知小径：请选择传送目标";
                case ShardsChangedEvent shards:
                    return "玩家 " + (shards.PlayerId + 1) + " 碎片 " + Signed(shards.Delta)
                        + "（" + shards.NewValue + "）";
                case WinsChangedEvent wins:
                    return "玩家 " + (wins.PlayerId + 1) + " 胜场 " + Signed(wins.Delta)
                        + "（" + wins.NewValue + "）";
                case PlayerLeveledUpEvent level:
                    return "玩家 " + (level.PlayerId + 1) + " 升到 Lv." + level.NewLevel;
                case CardAddedEvent added:
                    return "玩家 " + (added.PlayerId + 1) + " 获得【" + CardName(added.CardId) + "】"
                        + SourceSuffix(added.Source);
                case CardUpgradedEvent upgraded:
                    return "玩家 " + (upgraded.PlayerId + 1) + " 的【"
                        + CardName(upgraded.UpgradedId) + "】升级完成"
                        + SourceSuffix(upgraded.Source);
                case CardTransformedEvent transformed:
                    return "玩家 " + (transformed.PlayerId + 1) + " 的【"
                        + CardName(transformed.FromCardId) + "】被转化为【"
                        + CardName(transformed.ToCardId) + "】";
                case CardConsumedEvent consumed:
                    if (string.Equals(consumed.Reason, "CombatDelete", System.StringComparison.Ordinal))
                    {
                        return "玩家 " + (consumed.PlayerId + 1) + " 的【"
                            + CardName(consumed.CardId) + "】在战斗中被删除";
                    }

                    return string.Equals(consumed.Reason, "BlackMarket", System.StringComparison.Ordinal)
                        ? "玩家 " + (consumed.PlayerId + 1) + " 的日内瓦自由港删除了【"
                            + CardName(consumed.CardId) + "】"
                        : "玩家 " + (consumed.PlayerId + 1) + " 的碎画展柜删除了【"
                            + CardName(consumed.CardId) + "】";
                case CardSoldEvent sold:
                    return "玩家 " + (sold.PlayerId + 1) + " 卖掉【" + CardName(sold.CardId)
                        + "】+" + sold.Shards + " 碎片";
                case RewardFailedEvent failed:
                    return "玩家 " + (failed.PlayerId + 1) + " 拿不到奖励：" + ReasonText(failed.Reason);
                case GlobalShardsGrantedEvent granted:
                    return "全员 +" + granted.Amount + " 碎片";
                case BoardTrapPlacedEvent trap:
                    if (trap.Kind == BoardTrapKind.PrivateTerritory)
                    {
                        return "玩家 " + (trap.PlayerId + 1) + " 在 R"
                            + (trap.NodeId + 1).ToString("D2") + " 布下私人领土"
                            + "（" + trap.Charges + " 轮 · 过路费 " + trap.Amount + " 碎片）";
                    }

                    return "玩家 " + (trap.PlayerId + 1) + " 在 R"
                        + (trap.NodeId + 1).ToString("D2") + " 布下"
                        + (trap.Kind == BoardTrapKind.ForcedStop ? "路障" : "铁丝网")
                        + "（" + trap.Charges
                        + (trap.Kind == BoardTrapKind.ForcedStop ? " 次" : " 回合") + "）";
                case BoardTrapTriggeredEvent triggered:
                    if (triggered.Kind == BoardTrapKind.PrivateTerritory)
                    {
                        return "玩家 " + (triggered.PlayerId + 1) + " 停在玩家 "
                            + (triggered.OwnerPlayerId + 1) + " 的私人领土（R"
                            + (triggered.NodeId + 1).ToString("D2") + "），支付 "
                            + triggered.Amount + " 碎片";
                    }

                    return triggered.Kind == BoardTrapKind.ForcedStop
                        ? "玩家 " + (triggered.PlayerId + 1) + " 被路障拦在 R"
                            + (triggered.NodeId + 1).ToString("D2")
                        : "玩家 " + (triggered.PlayerId + 1) + " 踩中铁丝网（R"
                            + (triggered.NodeId + 1).ToString("D2") + "）";
                case PlayerImmobilizedEvent immobilized:
                    return "玩家 " + (immobilized.PlayerId + 1)
                        + " 被铁丝网困住，这回合不能移动";
                case PlayerTurnSkippedEvent skipped:
                    return "玩家 " + (skipped.PlayerId + 1) + " 本回合被跳过";
                case EventDiceOutcomeEvent diceOutcome:
                    return diceOutcome.AppliedModifier > 0
                        ? "玩家 " + (diceOutcome.PlayerId + 1) + " 事件掷骰 "
                            + diceOutcome.RawRoll + "+" + diceOutcome.AppliedModifier
                            + " → " + diceOutcome.FinalRoll + "：" + diceOutcome.Summary
                        : "玩家 " + (diceOutcome.PlayerId + 1) + " 事件掷骰 "
                            + diceOutcome.FinalRoll + "：" + diceOutcome.Summary;
                case BossEvolutionEvent boss:
                    return "玩家 " + (boss.TriggeredByPlayerId + 1)
                        + " 令游戏进入阶段③：所有怪物恒为首领";
                case EndgameTriggeredEvent endgame:
                    return "玩家 " + (endgame.TriggeredByPlayerId + 1)
                        + " 升到 Lv.6：全棋盘异变为「?」地块";
                case CombatResolvedEvent combat:
                    return CombatText(combat, match);
                default:
                    return null;
            }
        }

        private static string CombatText(
            CombatResolvedEvent combat,
            MatchController match)
        {
            CombatResult result = combat.Result;
            string defender = combat.DefenderId >= 1000
                ? (result.IsEndgameAnomaly
                    ? "???"
                    : string.Concat(
                        match != null &&
                        match.State.MonsterPhase == MonsterPhase.Late
                            ? "首领 "
                            : string.Empty,
                        string.IsNullOrEmpty(result.RightDisplayName) ? "怪物" : result.RightDisplayName))
                : "玩家 " + (combat.DefenderId + 1);
            string who = "玩家 " + (combat.AttackerId + 1) + " 对 " + defender;
            if (result.IsEndgameAnomaly)
            {
                return who + " 结算（造成 " + result.RightDamageTaken + " 点伤害 · " + result.EndSecond + " 秒）";
            }

            if (result.IsDraw)
            {
                return who + " 平局（" + result.EndSecond + " 秒）";
            }

            string winnerName = result.WinnerPlayerId >= 1000
                ? defender
                : "玩家 " + (result.WinnerPlayerId + 1);
            return winnerName + " 获胜（"
                + (result.WinnerPlayerId == combat.AttackerId ? "主动方赢" : "防守方赢")
                + " · " + result.EndSecond + " 秒）";
        }

        private static string SourceSuffix(string source)
        {
            switch (source)
            {
                case "Reward":
                    return "（奖励格）";
                case "Shop":
                    return "（商店）";
                case "Start":
                    return "（起始牌组）";
                case "Generate":
                    return "（生成）";
                case "ProductionLine":
                    return "（生产线）";
                case "PiggyBank":
                    return "（存钱罐）";
                case "Purifier":
                    return "（净化器）";
                default:
                    return string.Empty;
            }
        }

        private static string ReasonText(string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                return "预备栏已满";
            }

            return reason.Contains("Bag") || reason.Contains("Full") || reason.Contains("Capacity")
                ? "预备栏已满（R-ECO-006）"
                : reason;
        }

        private static string CardName(string cardId)
        {
            CardDefinition definition = CardDatabase.Instance.Get(cardId);
            return definition == null ? cardId : definition.DisplayName;
        }

        private static string Signed(int value)
        {
            return value >= 0 ? "+" + value : value.ToString();
        }
    }
}
