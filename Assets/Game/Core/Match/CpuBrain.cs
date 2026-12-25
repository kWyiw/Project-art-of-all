using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Rng;

namespace ProjectArtOfAll.Core.Match
{
    public enum CpuAction
    {
        Roll = 0,
        Move = 1,
        SetNorma = 2,
        ChooseReward = 3,
        ShopBuy = 4,
        ShopReroll = 5,
        ShopLeave = 6,
        EquipCard = 7,
        ChooseEvent = 8,
        ResolveCombat = 9,
        HomeUpgrade = 10,
        EventTeleport = 11
    }

    /// <summary>One decision. The CPU never mutates state; it only produces this.</summary>
    public sealed class CpuDecision
    {
        private CpuDecision(
            CpuAction action,
            int nodeId,
            int[] forkDirections,
            NormaType norma,
            int index,
            int cardUid,
            string reason,
            HomeUpgradeChoice upgradeChoice = HomeUpgradeChoice.Auto)
        {
            Action = action;
            NodeId = nodeId;
            ForkDirections = forkDirections ?? Array.Empty<int>();
            Norma = norma;
            Index = index;
            CardUid = cardUid;
            Reason = reason ?? string.Empty;
            UpgradeChoice = upgradeChoice;
        }

        public CpuAction Action { get; }

        /// <summary>Move target, or -1 when the route walks the whole roll.</summary>
        public int NodeId { get; }

        public int[] ForkDirections { get; }

        public NormaType Norma { get; }

        public int Index { get; }

        public int CardUid { get; }

        public HomeUpgradeChoice UpgradeChoice { get; }

        public string Reason { get; }

        public static CpuDecision Roll(string reason)
        {
            return new CpuDecision(CpuAction.Roll, -1, null, NormaType.Shard, -1, -1, reason);
        }

        public static CpuDecision Move(int nodeId, IEnumerable<int> forkDirections, string reason)
        {
            return new CpuDecision(
                CpuAction.Move,
                nodeId,
                forkDirections?.ToArray(),
                NormaType.Shard,
                -1,
                -1,
                reason);
        }

        public static CpuDecision SetNorma(NormaType norma, string reason)
        {
            return new CpuDecision(CpuAction.SetNorma, -1, null, norma, -1, -1, reason);
        }

        public static CpuDecision Reward(int index, string reason)
        {
            return new CpuDecision(CpuAction.ChooseReward, -1, null, NormaType.Shard, index, -1, reason);
        }

        public static CpuDecision Buy(int offerIndex, string reason)
        {
            return new CpuDecision(CpuAction.ShopBuy, -1, null, NormaType.Shard, offerIndex, -1, reason);
        }

        public static CpuDecision Reroll(string reason)
        {
            return new CpuDecision(CpuAction.ShopReroll, -1, null, NormaType.Shard, -1, -1, reason);
        }

        public static CpuDecision Leave(string reason)
        {
            return new CpuDecision(CpuAction.ShopLeave, -1, null, NormaType.Shard, -1, -1, reason);
        }

        public static CpuDecision Equip(int cardUid, string reason)
        {
            return new CpuDecision(CpuAction.EquipCard, -1, null, NormaType.Shard, -1, cardUid, reason);
        }

        /// <summary>Picks an event option; -1 walks away from the event.</summary>
        public static CpuDecision ChooseEvent(int optionIndex, string reason)
        {
            return new CpuDecision(
                CpuAction.ChooseEvent,
                -1,
                null,
                NormaType.Shard,
                optionIndex,
                -1,
                reason);
        }

        public static CpuDecision ResolveCombat(string reason)
        {
            return new CpuDecision(
                CpuAction.ResolveCombat,
                -1,
                null,
                NormaType.Shard,
                -1,
                -1,
                reason);
        }

        public static CpuDecision HomeUpgrade(HomeUpgradeChoice choice, string reason)
        {
            return new CpuDecision(
                CpuAction.HomeUpgrade,
                -1,
                null,
                NormaType.Shard,
                -1,
                -1,
                reason,
                choice);
        }

        public static CpuDecision EventTeleport(int targetNodeId, string reason)
        {
            return new CpuDecision(
                CpuAction.EventTeleport,
                targetNodeId,
                null,
                NormaType.Shard,
                -1,
                -1,
                reason);
        }

        public override string ToString()
        {
            return Action + " " + Reason;
        }
    }

    /// <summary>
    /// A utility CPU. It reads a <see cref="CpuObservation"/> only — no controller, no state
    /// mutation — and returns a decision the caller submits as a normal command (R-CPU-001).
    /// The four archetypes differ purely in scoring weights (R-CPU-005).
    /// </summary>
    public sealed class CpuBrain
    {
        /// <summary>Combat samples used to price an ambush.</summary>
        public const int BattleSamples = 6;

        private readonly Pcg32 random;

        public CpuBrain(
            int playerId,
            CpuPersonality personality,
            ulong seed,
            bool enableNoise = true)
        {
            if (personality == null)
            {
                throw new ArgumentNullException(nameof(personality));
            }

            PlayerId = playerId;
            Personality = personality;
            EnableNoise = enableNoise;
            random = new Pcg32(seed ^ (ulong)(playerId + 1) * 0x9E3779B97F4A7C15UL);
        }

        public int PlayerId { get; }

        public CpuPersonality Personality { get; }

        public bool EnableNoise { get; }

        public ulong RandomState => random.State;

        public void RestoreRandomState(ulong savedState)
        {
            random.SetState(savedState);
        }

        public CpuDecision Decide(CpuObservation observation)
        {
            if (observation == null)
            {
                throw new ArgumentNullException(nameof(observation));
            }

            if (observation.PlayerId != PlayerId)
            {
                throw new InvalidOperationException(
                    $"Brain for player {PlayerId} received an observation for player {observation.PlayerId}.");
            }

            switch (observation.Phase)
            {
                case MatchPhase.AwaitRoll:
                {
                    CpuDecision equip = PlanEquip(observation);
                    return equip ?? CpuDecision.Roll("掷骰");
                }

                case MatchPhase.AwaitMove:
                    return ChooseRoute(observation);

                case MatchPhase.AwaitNorma:
                    return ChooseNorma(observation);

                case MatchPhase.AwaitReward:
                    return ChooseRewardCard(observation);

                case MatchPhase.AwaitShop:
                    return ChooseShopAction(observation);

                case MatchPhase.AwaitEvent:
                    return ChooseEventOption(observation);

                case MatchPhase.AwaitCombatPrep:
                    return CpuDecision.ResolveCombat("结算挂起战斗");

                case MatchPhase.AwaitHomeUpgrade:
                    return ChooseHomeUpgrade(observation);

                case MatchPhase.AwaitEventTarget:
                    return ChooseEventTeleport(observation);

                default:
                    return CpuDecision.Roll("对局已结束");
            }
        }

        private CpuDecision ChooseHomeUpgrade(CpuObservation observation)
        {
            if (observation.MeetsCurrentNorma)
            {
                return CpuDecision.HomeUpgrade(HomeUpgradeChoice.Auto, "达标升级");
            }

            return CpuDecision.HomeUpgrade(HomeUpgradeChoice.Decline, "未达升级条件");
        }

        private CpuDecision ChooseEventTeleport(CpuObservation observation)
        {
            int bestNode = -1;
            double bestScore = double.NegativeInfinity;
            foreach (CpuTile tile in observation.Tiles)
            {
                if (tile.NodeId == observation.CurrentNode)
                {
                    continue;
                }

                double score = 0.0;
                if (tile.Type == TileType.Home && tile.OwnerPlayerId == observation.PlayerId)
                {
                    score = observation.MeetsCurrentNorma ? 100.0 : 5.0;
                }
                else if (tile.Type == TileType.Shop)
                {
                    score = observation.Shards >= 4 ? 30.0 : 4.0;
                }
                else if (tile.Type == TileType.Reward)
                {
                    score = observation.BagWidth < observation.BagCapacity ? 25.0 : 2.0;
                }
                else if (tile.Type == TileType.Neutral)
                {
                    score = 10.0;
                }
                else if (tile.Type == TileType.Monster || tile.Type == TileType.Boss)
                {
                    score = -10.0;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestNode = tile.NodeId;
                }
            }

            return CpuDecision.EventTeleport(bestNode, "选择事件传送目标");
        }

        /// <summary>Equip the best bag card while the battle row still has room.</summary>
        private CpuDecision PlanEquip(CpuObservation observation)
        {
            int remaining = observation.BattleCapacity - observation.BattleWidth;
            if (observation.Level > 6 || remaining <= 0 || observation.Bag.Count == 0)
            {
                return null;
            }

            CpuOwnCard best = null;
            double bestValue = 0.0;
            foreach (CpuOwnCard card in observation.Bag)
            {
                if (card.Definition.Scope == CardScope.BagOnly)
                {
                    continue;
                }

                if (card.Definition.SlotSize > remaining)
                {
                    continue;
                }

                double value = EstimateCardValue(card.Definition);
                if (value > bestValue)
                {
                    bestValue = value;
                    best = card;
                }
            }

            if (best == null || bestValue < 0.5)
            {
                return null;
            }

            return CpuDecision.Equip(best.Uid, "装配 " + best.Definition.DisplayName);
        }

        private CpuDecision ChooseRoute(CpuObservation observation)
        {
            CpuRoute best = null;
            double bestScore = double.NegativeInfinity;

            foreach (CpuRoute route in observation.Routes)
            {
                double score = ScoreRoute(observation, route);
                score = ApplyNoise(score);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = route;
                }
            }

            if (best == null)
            {
                return CpuDecision.Move(-1, null, "没有可用路线，直走");
            }

            CpuTile tile = best.Landing;
            string reason = (best.Stops ? "停在 " : "走到 ") + tile.Type
                            + "#" + tile.NodeId
                            + " (" + bestScore.ToString("0.0") + ")";
            return CpuDecision.Move(best.TargetNodeId, best.ForkDirections, reason);
        }

        private CpuDecision ChooseNorma(CpuObservation observation)
        {
            double shardProgress = observation.ShardThreshold <= 0
                ? 1.0
                : observation.Shards / (double)observation.ShardThreshold;
            double winProgress = observation.WinThreshold <= 0
                ? 1.0
                : observation.Wins / (double)observation.WinThreshold;

            double shardScore =
                shardProgress +
                (Personality.ShardRouteBias * 0.12) +
                ApplyNoise(0.0) * 0.08;
            double winScore =
                winProgress +
                (Personality.Aggression * 0.08) +
                ApplyNoise(0.0) * 0.08;
            if (observation.MonsterPhase == MonsterPhase.Late)
            {
                // Phase-three Bosses award +3 wins and never consume their pool.
                // The old fixed shard-route personality bias must not deadlock a seat
                // on an unreachable shard threshold.
                winScore += 0.15;
            }

            if (shardScore >= winScore)
            {
                return CpuDecision.SetNorma(
                    NormaType.Shard,
                    "碎片路线 " + observation.Shards + "/" + observation.ShardThreshold);
            }

            return CpuDecision.SetNorma(
                NormaType.Wins,
                "胜场路线 " + observation.Wins + "/" + observation.WinThreshold);
        }

        private CpuDecision ChooseRewardCard(CpuObservation observation)
        {
            if (observation.RewardChoices == null || observation.RewardChoices.Count == 0)
            {
                return CpuDecision.Reward(-1, "没有奖励可选");
            }

            int bestIndex = -1;
            double bestScore = double.NegativeInfinity;
            for (int i = 0; i < observation.RewardChoices.Count; i++)
            {
                CardDefinition definition = observation.RewardChoices[i];
                if (!CanAcquire(observation, definition))
                {
                    continue;
                }

                double score = EstimateCardValue(definition);
                score = ApplyNoise(score);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0)
            {
                // BeginReward keeps the match out of AwaitReward when neither card fits,
                // so this only guards against an inconsistent caller.
                return CpuDecision.Reward(-1, "没有放得下的奖励");
            }

            return CpuDecision.Reward(
                bestIndex,
                "拿 " + observation.RewardChoices[bestIndex].DisplayName);
        }

        private CpuDecision ChooseShopAction(CpuObservation observation)
        {
            int reserve = observation.Norma == NormaType.Shard
                ? Math.Max(0, observation.ShardThreshold - observation.Shards)
                : 6;

            int bestIndex = -1;
            double bestScore = 0.0;
            for (int i = 0; i < observation.ShopOffers.Count; i++)
            {
                ShopOffer offer = observation.ShopOffers[i];
                if (!offer.IsAvailable)
                {
                    continue;
                }

                if (!CanAcquire(observation, offer.Definition))
                {
                    continue;
                }

                if (offer.Price > observation.Shards - reserve)
                {
                    continue;
                }

                double score = (EstimateCardValue(offer.Definition) * 4.0)
                               - (offer.Price * Personality.Economy * 1.2);
                score = ApplyNoise(score);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            if (bestIndex >= 0)
            {
                return CpuDecision.Buy(
                    bestIndex,
                    "买 " + observation.ShopOffers[bestIndex].Definition.DisplayName
                    + " -" + observation.ShopOffers[bestIndex].Price + " 碎片");
            }

            if (!observation.ShopRerollUsed
                && observation.Shards - reserve >= MatchController.ShopRerollCost + 4
                && Personality.Economy >= 0.9)
            {
                return CpuDecision.Reroll("重掷商店");
            }

            return CpuDecision.Leave("离开商店");
        }

        private static bool CanAcquire(CpuObservation observation, CardDefinition definition)
        {
            if (observation == null || definition == null)
            {
                return false;
            }

            if (!definition.IsUpgraded)
            {
                for (int i = 0; i < observation.BattleCards.Count; i++)
                {
                    CpuOwnCard owned = observation.BattleCards[i];
                    if (owned.Card.CanUpgrade &&
                        string.Equals(owned.Definition.BaseId, definition.BaseId, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                for (int i = 0; i < observation.Bag.Count; i++)
                {
                    CpuOwnCard owned = observation.Bag[i];
                    if (owned.Card.CanUpgrade &&
                        string.Equals(owned.Definition.BaseId, definition.BaseId, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            int size = definition.SlotSize;
            if (observation.BagWidth + size <= observation.BagCapacity)
            {
                return true;
            }

            return observation.Level <= 6 &&
                   observation.BattleWidth + size <= observation.BattleCapacity;
        }

        /// <summary>
        /// Scoring exposed for tests and balance tools: it shows how differently two archetypes
        /// price the same route without having to read the private weights.
        /// </summary>
        public double ScoreRouteForDiagnostics(CpuObservation observation, CpuRoute route)
        {
            return ScoreRoute(observation, route);
        }

        private double ScoreRoute(CpuObservation observation, CpuRoute route)
        {
            CpuTile tile = route.Landing;
            if (tile == null)
            {
                return 0.0;
            }

            double score = 0.0;
            switch (tile.Type)
            {
                case TileType.Home:
                    score += (tile.OwnerPlayerId == observation.PlayerId ? 9.0 : 7.0)
                             * Personality.Growth
                             * UpgradeWorth(observation);
                    if (observation.MeetsCurrentNorma)
                    {
                        score += (observation.Level >= 5 ? 50.0 : 30.0)
                                 * Personality.Growth;
                    }
                    break;

                case TileType.Reward:
                    score += (6.5 * Personality.Economy) + (3.0 * Personality.Growth);
                    if (observation.BagWidth >= observation.BagCapacity)
                    {
                        score -= 9.0;
                    }

                    break;

                case TileType.Shop:
                    score += (observation.Shards >= 8 ? 6.0 : observation.Shards >= 4 ? 3.0 : 0.5)
                             * Personality.Economy;
                    break;

                case TileType.Event:
                    score += (observation.Shards >= 6 ? 5.5 : observation.Shards >= 3 ? 3.0 : 0.5)
                             * (Personality.Economy + Personality.Growth) * 0.5;
                    int eventBonusShards = CountEventStopBonus(observation);
                    if (eventBonusShards > 0)
                    {
                        score += eventBonusShards * 0.8 * Personality.Economy;
                    }
                    break;

                case TileType.Monster:
                case TileType.Boss:
                    score += ScoreMonster(observation, tile, tile.IsBoss);
                    break;

                case TileType.Warp:
                    score -= (4.0 * Personality.Caution) + 1.5;
                    break;
            }

            if (route.OccupantPlayerId >= 0
                && tile.Type != TileType.Monster
                && tile.Type != TileType.Boss)
            {
                score += ScoreAmbush(observation, route.OccupantPlayerId);
            }

            return score;
        }

        /// <summary>
        /// Events sell cards or one-shot battle buffs for Shards. Skip anything unaffordable or
        /// that cannot fit the bag; walk away (option -1) when nothing beats the Shard cost.
        /// </summary>
        private CpuDecision ChooseEventOption(CpuObservation observation)
        {
            int bagRoom = observation.BagCapacity - observation.BagWidth;
            int bestIndex = -1;
            double bestScore = 0.0;

            for (int index = 0; index < observation.EventOptions.Count; index++)
            {
                MatchEventOption option = observation.EventOptions[index];
                int shardCost = option.GetShardCost(observation.Level);
                if (shardCost > observation.Shards ||
                    option.WinsCost > observation.Wins ||
                    option.CardWidth > bagRoom)
                {
                    continue;
                }

                double value;
                switch (option.Effect)
                {
                    case EventEffectType.RandomCards:
                        value = (6.0 + (option.SlotSize * 3.5)) * option.Count
                                * Personality.Growth;
                        break;
                    case EventEffectType.GainCard:
                        value = 10.0 * Personality.Growth;
                        break;
                    case EventEffectType.BattleShield:
                        value = option.Amount * 0.16 * option.Battles * Personality.Caution;
                        break;
                    case EventEffectType.BattlePower:
                        value = option.Amount * 4.0 * option.Battles * Personality.Aggression;
                        break;
                    case EventEffectType.RandomTeleport:
                        value = 2.0;
                        break;
                    case EventEffectType.TeleportTarget:
                        value = 3.0;
                        break;
                    case EventEffectType.KillTime:
                        value = 18.0 * Personality.Aggression;
                        break;
                    case EventEffectType.LoseWinGainShards:
                        value = option.Amount * 0.8;
                        break;
                    case EventEffectType.GainSpecificCards:
                        value = 20.0 * Personality.Growth;
                        break;
                    case EventEffectType.LoseShardsByLevel:
                        value = 0.0;
                        break;
                    case EventEffectType.HonorWallRoll:
                        value = 3.5 * Math.Max(1, observation.Level) * Math.Max(0, observation.Wins) * 0.45 * Personality.Economy;
                        break;
                    case EventEffectType.GainWins:
                        value = 7.5 * option.Amount * Personality.Aggression;
                        break;
                    case EventEffectType.ModifyAllCardsValue:
                    {
                        int cardCount = observation.BattleCards.Count + observation.Bag.Count;
                        value = cardCount > 0 ? cardCount * option.Amount * 2.2 * Personality.Economy : 0.0;
                        break;
                    }
                    case EventEffectType.ModifyLeftmostBagCardValue:
                        value = observation.Bag.Count > 0 ? option.Amount * 2.4 * Personality.Economy : 0.0;
                        break;
                    case EventEffectType.BiovirusDiceLoss:
                        value = Math.Min(-0.1, 2.5 * Math.Max(1, observation.Level) * -0.5);
                        break;
                    case EventEffectType.UpgradeRandomCards:
                    {
                        int upgradable = observation.BattleCards.Concat(observation.Bag)
                            .Count(c => c.Definition.CanUpgrade);
                        value = Math.Min(option.Count, upgradable) * 7.5 * Personality.Growth;
                        break;
                    }
                    case EventEffectType.UpgradeLeftmostBagCard:
                        value = observation.Bag.Any(c => c.Definition.CanUpgrade) ? 8.5 * Personality.Growth : 0.0;
                        break;
                    case EventEffectType.UpgradeAllCards:
                    {
                        int upgradable = observation.BattleCards.Concat(observation.Bag)
                            .Count(c => c.Definition.CanUpgrade);
                        value = upgradable > 0 ? upgradable * 8.0 * Personality.Growth : 0.0;
                        break;
                    }
                    case EventEffectType.HighStakesRoll:
                    {
                        int mult = Math.Max(1, option.Amount);
                        // Expected gain across 1..6: avg shards ~15*mult, avg wins ~1.67*mult, risk of skip turn.
                        value = (15.0 * mult * 0.65) + (1.67 * mult * 4.5 * Personality.Aggression) - (3.0 * mult * Personality.Caution);
                        break;
                    }
                    default:
                        value = 0.0;
                        break;
                }

                double score = value - (shardCost * 1.2);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = index;
                }
            }

            return bestIndex >= 0
                ? CpuDecision.ChooseEvent(bestIndex, "接过委托")
                : CpuDecision.ChooseEvent(-1, "走开");
        }

        private double UpgradeWorth(CpuObservation observation)
        {
            if (observation.Level >= 5)
            {
                return 1.9;
            }

            if (observation.MonsterPhase == MonsterPhase.Late)
            {
                return 1.3;
            }

            return 1.0 + (observation.Level * 0.08);
        }

        private double ScoreMonster(CpuObservation observation, CpuTile tile, bool boss)
        {
            double winChance = EstimateMonsterWinChance(observation, tile, boss);
            double gain = (tile.MonsterPool + (boss ? 4 : 1)) * Personality.Economy;
            double risk = 1.0;
            return (winChance * gain) - ((1.0 - winChance) * risk * Personality.Caution);
        }

        private double ScoreAmbush(CpuObservation observation, int opponentPlayerId)
        {
            CpuOpponent opponent = null;
            foreach (CpuOpponent candidate in observation.Opponents)
            {
                if (candidate.PlayerId == opponentPlayerId)
                {
                    opponent = candidate;
                    break;
                }
            }

            if (opponent == null)
            {
                return 0.0;
            }

            double winChance = SampleWinChance(observation, opponent);
            double gain = (2.0 * Personality.Growth) + 1.0;
            double risk = 2.0 * Personality.Caution;
            double score = (winChance * gain) - ((1.0 - winChance) * risk);
            return score * Personality.Aggression;
        }

        /// <summary>
        /// Prices an ambush by replaying the battle a few times. Only public information is used:
        /// the opponent's equipped cards and level.
        /// </summary>
        private double SampleWinChance(CpuObservation observation, CpuOpponent opponent)
        {
            if (observation.BattleCards.Count == 0)
            {
                return 0.05;
            }

            if (opponent.BattleCards.Count == 0)
            {
                return 0.92;
            }

            try
            {
                CombatantSnapshot mine = new CombatantSnapshot(
                    observation.PlayerId,
                    observation.Level,
                    observation.BattleCards.Select(card => card.Card.CloneForRuntime(0)).ToArray());

                List<CardInstance> theirs = new List<CardInstance>();
                int uid = 7000;
                foreach (CardDefinition definition in opponent.BattleCards)
                {
                    theirs.Add(new CardInstance(uid++, definition));
                }

                CombatantSnapshot enemy = new CombatantSnapshot(
                    opponent.PlayerId,
                    opponent.Level,
                    theirs);

                int wins = 0;
                for (int sample = 0; sample < BattleSamples; sample++)
                {
                    CombatSimulation simulation = new CombatSimulation(
                        new BattleSnapshot(mine, enemy),
                        NextSeed());
                    CombatResult result = simulation.RunToCompletion();
                    if (!result.IsDraw && result.WinnerPlayerId == observation.PlayerId)
                    {
                        wins++;
                    }
                }

                return wins / (double)BattleSamples;
            }
            catch (ArgumentException)
            {
                // A loadout the snapshot rejects (for example a stale width) cancels the estimate
                // rather than crashing the CPU turn.
                return 0.5;
            }
        }

        private double EstimateMonsterWinChance(CpuObservation observation, CpuTile tile, bool boss)
        {
            double mine = EstimateDeckStrength(observation.BattleCards);
            double baseline = BaselineStrength(observation.Level) * (boss ? 1.45 : 1.0);
            double ratio = mine / Math.Max(0.25, baseline);
            double chance = 0.5 + ((ratio - 1.0) * 0.45);
            return Math.Max(0.05, Math.Min(0.95, chance));
        }

        /// <summary>Rough per-second output of a full battle row, used for monster estimates.</summary>
        public static double EstimateDeckStrength(IEnumerable<CpuOwnCard> cards)
        {
            double total = 0.0;
            foreach (CpuOwnCard card in cards)
            {
                total += EstimateCardDps(card.Definition);
            }

            return total;
        }

        /// <summary>Expected strength of a monster of this level. 撬棍 alone is ~1.2.</summary>
        public static double BaselineStrength(int level)
        {
            return 1.9 + ((level - 1) * 0.75);
        }

        /// <summary>
        /// Card pricing in damage-per-second equivalent. This is a heuristic, it never rolls dice:
        /// the real numbers stay in the combat kernel.
        /// </summary>
        public static double EstimateCardValue(CardDefinition definition)
        {
            return EstimateCardDps(definition) * 4.0 + (definition.SlotSize * 0.4) + 1.0;
        }

        public static double EstimateCardDps(CardDefinition definition)
        {
            if (definition == null)
            {
                return 0.0;
            }

            if (!definition.IsActive)
            {
                double passive = (definition.Auras.Count * 0.55) + (definition.Passives.Count * 0.45);
                return passive;
            }

            double seconds = Math.Max(0.5, definition.CooldownTicks / 60.0);
            double total = 0.0;
            foreach (CardEffect effect in definition.ActiveEffects)
            {
                total += EffectValue(effect);
            }

            return total / seconds;
        }

        private static double EffectValue(CardEffect effect)
        {
            double average = AverageAmount(effect.Amount);
            switch (effect.Operation)
            {
                case EffectOp.DealDamage:
                    return average;
                case EffectOp.ApplyPoison:
                    return average * 1.9;
                case EffectOp.ApplyBurn:
                    return average * 1.1;
                case EffectOp.ApplyRegeneration:
                    return average * 0.8;
                case EffectOp.Heal:
                    return average * 0.85;
                case EffectOp.GainShield:
                    return average * 0.9;
                case EffectOp.Slow:
                    return 0.25 * Math.Max(1, effect.CardCount);
                case EffectOp.Haste:
                    return 0.3 * Math.Max(1, effect.CardCount);
                case EffectOp.Charge:
                    return 0.35 * Math.Max(1, effect.CardCount);
                case EffectOp.MultiCast:
                    return 1.2 * Math.Max(1, effect.CardCount);
                case EffectOp.GrantNextNonCombatRollBonus:
                    return 0.9 * Math.Max(1, effect.CardCount);
                case EffectOp.DestroySelf:
                    return -3.0;
                case EffectOp.ModifyValue:
                    return 0.4;
                case EffectOp.ModifyDiceCount:
                case EffectOp.DoubleDiceCount:
                    return 2.0;
                case EffectOp.ModifyDamageDiceModifier:
                    return average * 1.1;
                case EffectOp.ModifyShieldBonus:
                    return 1.0;
                case EffectOp.RepairCard:
                    return 1.5;
                case EffectOp.DestroySelfAndHealPercent:
                    return average * 0.15;
                case EffectOp.GainShards:
                    return average * 1.5;
                default:
                    return 0.0;
            }
        }

        private static double AverageAmount(EffectAmount amount)
        {
            switch (amount.Kind)
            {
                case AmountKind.Constant:
                    return amount.Constant;
                case AmountKind.Dice:
                    return amount.Count * ((amount.Faces + 1) * 0.5);
                case AmountKind.ValueScaledDice:
                    return 2.0 * ((amount.Faces + 1) * 0.5);
                default:
                    return 0.0;
            }
        }

        private static int CountEventStopBonus(CpuObservation observation)
        {
            if (observation == null)
            {
                return 0;
            }

            int total = 0;
            foreach (CpuOwnCard card in observation.BattleCards)
            {
                if (string.Equals(card.Definition.BaseId, BoardCardEconomy.EventStopperId, StringComparison.Ordinal))
                {
                    total += card.Definition.IsUpgraded ? 6 : 4;
                }
            }

            foreach (CpuOwnCard card in observation.Bag)
            {
                if (string.Equals(card.Definition.BaseId, BoardCardEconomy.EventStopperId, StringComparison.Ordinal))
                {
                    total += card.Definition.IsUpgraded ? 6 : 4;
                }
            }

            return total;
        }

        private double ApplyNoise(double score)
        {
            if (!EnableNoise || Personality.Noise <= 0.0)
            {
                return score;
            }

            double jitter = (random.NextUInt32() / (double)uint.MaxValue) - 0.5;
            return score + (Math.Abs(score) + 2.0) * jitter * Personality.Noise;
        }

        private ulong NextSeed()
        {
            return ((ulong)random.NextUInt32() << 32) ^ random.NextUInt32();
        }
    }
}
