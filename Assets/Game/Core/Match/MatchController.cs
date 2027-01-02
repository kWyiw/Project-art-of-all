using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Rng;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Match
{
    public sealed class PendingCombatInfo
    {
        internal PendingCombatInfo(
            int attackerId,
            int defenderPlayerId,
            string opponentDisplayName,
            int opponentLevel,
            int opponentMaxHealth,
            bool isBoss,
            IReadOnlyList<CardSlot> opponentSlots,
            bool isUnknownHealth = false,
            bool isEndgameAnomaly = false,
            int opponentInitialShield = 0,
            int remainingPvpCount = 0,
            IReadOnlyCollection<int> readyPlayerIds = null)
        {
            AttackerId = attackerId;
            DefenderPlayerId = defenderPlayerId;
            OpponentDisplayName = opponentDisplayName;
            OpponentLevel = opponentLevel;
            OpponentMaxHealth = opponentMaxHealth;
            IsBoss = isBoss;
            OpponentSlots = opponentSlots;
            IsUnknownHealth = isUnknownHealth;
            IsEndgameAnomaly = isEndgameAnomaly;
            OpponentInitialShield = opponentInitialShield;
            RemainingPvpCount = remainingPvpCount;
            ReadyPlayerIds = readyPlayerIds ?? Array.Empty<int>();
        }

        public int AttackerId { get; }
        public int DefenderPlayerId { get; }
        public string OpponentDisplayName { get; }
        public int OpponentLevel { get; }
        public int OpponentMaxHealth { get; }
        public bool IsBoss { get; }
        public IReadOnlyList<CardSlot> OpponentSlots { get; }
        public bool IsUnknownHealth { get; }
        public bool IsEndgameAnomaly { get; }
        public int OpponentInitialShield { get; }
        public int RemainingPvpCount { get; }
        public IReadOnlyCollection<int> ReadyPlayerIds { get; }

        /// <summary>
        /// PvP 需要当前攻守双方都 Ready；PvE/终局只需要发起者 Ready。
        /// 未 Ready 时仍可由发起方在 7 秒倒计时结束后直接结算。
        /// </summary>
        public bool AllReady =>
            ReadyPlayerIds.Contains(AttackerId) &&
            (DefenderPlayerId < 0 || ReadyPlayerIds.Contains(DefenderPlayerId));
    }

    /// <summary>
    /// Authoritative board, economy and progression controller.
    /// </summary>
    public sealed class MatchController
    {
        private const int ShopOfferCount = 3;
        private const int RewardChoiceCount = 2;
        /// <summary>每次停留只能重掷一次，重掷花费 2 碎片（规则书 §2.5）。</summary>
        public const int ShopRerollCost = 2;
        /// <summary>每 <see cref="GlobalGrantInterval"/> 轮全场发一次碎片，每人 <see cref="GlobalShardGrant"/> 点。</summary>
        public const int GlobalShardGrant = 5;
        public const int GlobalGrantInterval = 3;
        /// <summary>开局每人的碎片。开局不发牌，只给这笔钱去买牌（R-SHOP-001）。</summary>
        public const int StartingShards = 10;

        private readonly MapGraph graph;
        private readonly ulong seed;

        /// <summary>本局的根种子（同一种子 + 同一串命令 = 完全一样的一局）。</summary>
        public ulong Seed => seed;

        /// <summary>掷骰与传送落点。</summary>
        private readonly Pcg32 random;

        /// <summary>商店货与重掷。</summary>
        private readonly Pcg32 shopRandom;

        /// <summary>奖励格的两个候选。</summary>
        private readonly Pcg32 rewardRandom;

        /// <summary>每场战斗的种子。</summary>
        private readonly Pcg32 combatRandom;

        /// <summary>事件选项里抽牌。</summary>
        private readonly Pcg32 eventRandom;

        /// <summary>怪物地块按当前阶段抽模板。</summary>
        private readonly Pcg32 monsterRandom;

        // 同一个 seed 配不同的 sequence 就是 PCG 的独立子流（sequence 决定 increment）。
        private const ulong DiceStream = 0x4D41544348UL;
        private const ulong ShopStream = DiceStream + 1UL;
        private const ulong RewardStream = DiceStream + 2UL;
        private const ulong CombatStream = DiceStream + 3UL;
        private const ulong EventStream = DiceStream + 4UL;
        private const ulong MonsterStream = DiceStream + 5UL;
        private readonly GameEventBus eventBus = new GameEventBus();
        private readonly ICardCatalog cardCatalog = CardDatabase.Instance;
        private readonly List<MovementCandidate> currentCandidates =
            new List<MovementCandidate>();
        private readonly List<CardDefinition> currentRewardChoices =
            new List<CardDefinition>();
        private int nextCardUid = 1;
        private int pendingEventOptionIndex = -1;
        private int pendingEventShardCost;
        private bool developerEventActive;
        private MatchPhase developerEventReturnPhase;
        private PendingCombatState pendingCombat;

        private sealed class PendingCombatState
        {
            public int AttackerId;
            public int ArrivalNodeId;
            public List<int> PvpDefenderIds = new List<int>();
            public bool HasPendingMonster;
            public bool HasPendingEndgame;
            public MonsterDefinition Monster;
            public List<CardInstance> MonsterCards;
            public bool MonsterBoss;
            public HomeUpgradeChoice UpgradeChoice;
            public bool DeferHomeUpgrade;
            public bool ArrivalTrapsResolved;
            public HashSet<int> ReadyPlayerIds = new HashSet<int>();

            public bool HasPendingPvp => PvpDefenderIds != null && PvpDefenderIds.Count > 0;
            public int PvpDefenderId => HasPendingPvp ? PvpDefenderIds[0] : -1;
        }

        public PendingCombatInfo CurrentPendingCombat { get; private set; }

        /// <summary>
        /// 每回合进入初始空闲状态（PublishTurnStarted + ApplyTurnStartEconomy 完成）时触发。
        /// </summary>
        public event Action TurnInitialStateReady;

        private MatchController(
            MapGraph graph,
            ulong seed,
            bool restored,
            bool immediateEndgameBossOnFirstLevelSix = false)
        {
            this.graph = graph ?? throw new ArgumentNullException(nameof(graph));
            if (graph.PlayerCount != 4)
            {
                throw new ArgumentException(
                    "M1 matches require exactly four seats.",
                    nameof(graph));
            }

            this.seed = seed;
            random = new Pcg32(seed, DiceStream);
            shopRandom = new Pcg32(seed, ShopStream);
            rewardRandom = new Pcg32(seed, RewardStream);
            combatRandom = new Pcg32(seed, CombatStream);
            eventRandom = new Pcg32(seed, EventStream);
            monsterRandom = new Pcg32(seed, MonsterStream);
            State = new MatchState(graph, seed, immediateEndgameBossOnFirstLevelSix);
        }

        public MatchController(
            MapGraph graph,
            ulong seed,
            int startingPlayerId = 0,
            bool immediateEndgameBossOnFirstLevelSix = false,
            IReadOnlyList<string> characterIds = null)
        {
            this.graph = graph ?? throw new ArgumentNullException(nameof(graph));
            if (graph.PlayerCount != 4)
            {
                throw new ArgumentException(
                    "M1 matches require exactly four seats.",
                    nameof(graph));
            }

            this.seed = seed;
            random = new Pcg32(seed, DiceStream);
            shopRandom = new Pcg32(seed, ShopStream);
            rewardRandom = new Pcg32(seed, RewardStream);
            combatRandom = new Pcg32(seed, CombatStream);
            eventRandom = new Pcg32(seed, EventStream);
            monsterRandom = new Pcg32(seed, MonsterStream);
            State = new MatchState(graph, seed, immediateEndgameBossOnFirstLevelSix);
            State.CurrentPlayerIndex = ((startingPlayerId % 4) + 4) % 4;
            CreatePlayers(characterIds);

            eventBus.Publish(
                State.TurnNumber,
                new MatchStartedEvent(seed));
            PublishTurnStarted();
        }

        public MatchState State { get; }
        public GameEventBus Events => eventBus;
        public IReadOnlyList<MovementCandidate> CurrentCandidates => currentCandidates;
        public IReadOnlyList<CardDefinition> CurrentRewardChoices =>
            currentRewardChoices;
        public ShopSession CurrentShop { get; private set; }

        /// <summary>当前打开的事件（R-EVT-001）；不在事件格上时为 null。</summary>
        public MatchEventSession CurrentEvent { get; private set; }
        public CombatResult LastCombatResult { get; private set; }
        public bool IsFinished => State.Phase == MatchPhase.Finished;

        public bool CanVoluntarilyStopAt(MatchPlayerState player, MapNode node, int movementRoll)
        {
            if (player == null || node == null)
            {
                return false;
            }

            if (BoardCardEconomy.CanStopAnywhere(player, movementRoll))
            {
                return true;
            }

            return node.TileType == TileType.Event &&
                   BoardCardEconomy.CanStopAtEvent(player);
        }

        /// <summary>当前战斗外掷骰将要生效的总修正（含好运骰与红色休止符剩余次数）。</summary>
        public int GetActiveNonCombatRollModifier(MatchPlayerState player)
        {
            if (player == null)
            {
                return 0;
            }

            int permanent = BoardCardEconomy.NonCombatRollModifier(player);
            int chargeBonus = player.PendingNonCombatRollBonusCharges > 0 ? 1 : 0;
            int flatBonus = Math.Max(0, player.PendingNextNonCombatRollFlatBonus);
            return Math.Max(0, permanent + chargeBonus + flatBonus);
        }

        public void Submit(IMatchCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (IsFinished)
            {
                throw new InvalidOperationException("The match is already finished.");
            }

            switch (command)
            {
                case RollCommand roll:
                    HandleRoll(roll);
                    break;
                case DebugRollCommand debugRoll:
                    HandleDebugRoll(debugRoll);
                    break;
                case MoveCommand move:
                    HandleMove(move);
                    break;
                case SetNormaCommand norma:
                    HandleNorma(norma);
                    break;
                case ChooseRewardCommand reward:
                    HandleReward(reward);
                    break;
                case ShopActionCommand shop:
                    HandleShopAction(shop);
                    break;
                case EventChoiceCommand eventChoice:
                    HandleEventChoice(eventChoice);
                    break;
                case EventTeleportCommand eventTeleport:
                    HandleEventTeleport(eventTeleport);
                    break;
                case SellCardCommand sell:
                    HandleSell(sell);
                    break;
                case MoveCardCommand move:
                    HandleMoveCard(move);
                    break;
                case SwapCardsCommand swap:
                    HandleSwapCards(swap);
                    break;
                case EquipCardCommand equip:
                    HandleEquip(equip);
                    break;
                case UnequipCardCommand unequip:
                    HandleUnequip(unequip);
                    break;
                case GrantCardCommand grant:
                    HandleDeveloperGrantCard(grant);
                    break;
                case SetPlayerStatsCommand setStats:
                    HandleDeveloperSetStats(setStats);
                    break;
                case TriggerDeveloperEventCommand triggerEvent:
                    HandleDeveloperTriggerEvent(triggerEvent);
                    break;
                case TriggerDeveloperEndgameCommand triggerEndgame:
                    HandleDeveloperTriggerEndgame(triggerEndgame);
                    break;
                case HomeUpgradeCommand homeUpgrade:
                    HandleHomeUpgrade(homeUpgrade);
                    break;
                case ResolvePendingCombatCommand resolveCombat:
                    HandleResolvePendingCombat(resolveCombat);
                    break;
                case CombatPrepReadyCommand combatPrepReady:
                    HandleCombatPrepReady(combatPrepReady);
                    break;
                default:
                    throw new NotSupportedException(
                        $"Command type {command.GetType().Name} is not supported.");
            }
        }

        public ulong ComputeStateHash()
        {
            // 各子系统随机流的状态都参与哈希：只哈希骰子流时，
            // 商店/奖励/战斗/怪物流被意外改成共享会查不出来。
            ulong randomState = StableHash.Begin();
            randomState = StableHash.Add(randomState, random.State);
            randomState = StableHash.Add(randomState, shopRandom.State);
            randomState = StableHash.Add(randomState, rewardRandom.State);
            randomState = StableHash.Add(randomState, combatRandom.State);
            randomState = StableHash.Add(randomState, eventRandom.State);
            randomState = StableHash.Add(randomState, monsterRandom.State);
            ulong hash = State.ComputeHash(randomState);
            hash = Util.StableHash.Add(hash, nextCardUid);

            foreach (CardDefinition definition in currentRewardChoices)
            {
                hash = Util.StableHash.Add(hash, definition.Id);
            }

            if (CurrentShop != null)
            {
                hash = Util.StableHash.Add(hash, CurrentShop.RerollUsed ? 1L : 0L);
                hash = Util.StableHash.Add(hash, CurrentShop.RemainingRerolls);
                foreach (ShopOffer offer in CurrentShop.Offers)
                {
                    hash = Util.StableHash.Add(hash, offer.Definition.Id);
                    hash = Util.StableHash.Add(hash, offer.Price);
                    hash = Util.StableHash.Add(hash, offer.IsAvailable ? 1L : 0L);
                }
            }

            if (CurrentEvent != null)
            {
                hash = Util.StableHash.Add(hash, CurrentEvent.Definition.Id);
                hash = Util.StableHash.Add(hash, CurrentEvent.NodeId);
            }

            hash = Util.StableHash.Add(hash, pendingEventOptionIndex);
            hash = Util.StableHash.Add(hash, pendingEventShardCost);

            if (pendingCombat != null)
            {
                hash = Util.StableHash.Add(hash, pendingCombat.AttackerId);
                hash = Util.StableHash.Add(hash, pendingCombat.ArrivalNodeId);
                hash = Util.StableHash.Add(hash, pendingCombat.PvpDefenderIds.Count);
                foreach (int defenderId in pendingCombat.PvpDefenderIds)
                {
                    hash = Util.StableHash.Add(hash, defenderId);
                }

                hash = Util.StableHash.Add(hash, pendingCombat.HasPendingMonster ? 1L : 0L);
                hash = Util.StableHash.Add(hash, pendingCombat.HasPendingEndgame ? 1L : 0L);
                hash = Util.StableHash.Add(hash, pendingCombat.MonsterBoss ? 1L : 0L);
                hash = Util.StableHash.Add(hash, (int)pendingCombat.UpgradeChoice);
                hash = Util.StableHash.Add(hash, pendingCombat.DeferHomeUpgrade ? 1L : 0L);
                hash = Util.StableHash.Add(hash, pendingCombat.ArrivalTrapsResolved ? 1L : 0L);
                if (pendingCombat.Monster != null)
                {
                    hash = Util.StableHash.Add(hash, pendingCombat.Monster.Id);
                    hash = Util.StableHash.Add(hash, pendingCombat.Monster.MaxHealth);
                    hash = Util.StableHash.Add(hash, pendingCombat.Monster.LoadoutLevel);
                    hash = Util.StableHash.Add(hash, pendingCombat.Monster.InitialShield);
                }

                hash = Util.StableHash.Add(hash, pendingCombat.ReadyPlayerIds.Count);
                foreach (int readyId in pendingCombat.ReadyPlayerIds.OrderBy(id => id))
                {
                    hash = Util.StableHash.Add(hash, readyId);
                }
            }

            hash = Util.StableHash.Add(hash, currentCandidates.Count);
            for (int index = 0; index < currentCandidates.Count; index++)
            {
                MovementCandidate candidate = currentCandidates[index];
                hash = Util.StableHash.Add(hash, candidate.TargetNodeId);
                hash = Util.StableHash.Add(hash, candidate.Path.Count);
                for (int pathIndex = 0; pathIndex < candidate.Path.Count; pathIndex++)
                {
                    hash = Util.StableHash.Add(hash, candidate.Path[pathIndex]);
                }
            }

            return hash;
        }

        private void HandleRoll(RollCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitRoll)
            {
                throw new InvalidOperationException(
                    $"RollCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState roller = State.CurrentPlayer;
            if (roller.ImmobileRounds > 0)
            {
                // 铁丝网：掷骰照常，但不进入移动阶段。
                int immobileValue = RollD6(roller, out int immobileModifier, out int immobileRaw);
                RecordRoll(roller.Id, immobileValue, immobileModifier, immobileRaw);
                roller.ImmobileRounds--;
                Publish(new PlayerImmobilizedEvent(roller.Id, roller.ImmobileRounds));
                EndCurrentTurn();
                return;
            }

            int rolledValue = RollD6(roller, out int appliedModifier, out int rawValue);
            ApplyRoll(command.PlayerId, rolledValue, appliedModifier, rawValue);
        }

        private int RollD6(
            MatchPlayerState roller,
            out int appliedModifier,
            out int rawValue)
        {
            return RollOutOfCombatD6(roller, out appliedModifier, out rawValue);
        }

        private int RollOutOfCombatD6(
            MatchPlayerState roller,
            out int appliedModifier,
            out int rawValue)
        {
            rawValue = random.NextD6();
            appliedModifier = BoardCardEconomy.NonCombatRollModifier(roller);
            if (roller.ConsumeNonCombatRollBonusCharge())
            {
                appliedModifier += 1;
            }

            appliedModifier += roller.ConsumePendingNextNonCombatRollFlatBonus();
            return Math.Max(1, Math.Min(6, rawValue + appliedModifier));
        }

        private void HandleDebugRoll(DebugRollCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitRoll)
            {
                throw new InvalidOperationException(
                    $"DebugRollCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState roller = State.CurrentPlayer;
            if (roller.ImmobileRounds > 0)
            {
                RecordRoll(roller.Id, command.Value);
                roller.ImmobileRounds--;
                Publish(new PlayerImmobilizedEvent(roller.Id, roller.ImmobileRounds));
                EndCurrentTurn();
                return;
            }

            ApplyRoll(command.PlayerId, command.Value);
        }

        private void ApplyRoll(
            int playerId,
            int value,
            int appliedModifier = 0,
            int rawValue = 0)
        {
            RecordRoll(playerId, value, appliedModifier, rawValue);

            MatchPlayerState currentPlayer = State.CurrentPlayer;
            RebuildCurrentStopCandidates(currentPlayer, value);

            State.Phase = MatchPhase.AwaitMove;
        }

        private void RebuildCurrentStopCandidates(MatchPlayerState currentPlayer, int rollValue)
        {
            currentCandidates.Clear();
            currentCandidates.AddRange(
                MovementSolver.FindStopCandidates(
                    graph,
                    currentPlayer.Id,
                    currentPlayer.CurrentNode,
                    currentPlayer.LastArrivalNode,
                    State.LastRoll,
                    State.GetPlayerNodeIds(),
                    ForcedFirstStepNodeId(),
                    canStopAtEvent: BoardCardEconomy.CanStopAtEvent(currentPlayer),
                    canStopAnywhere: BoardCardEconomy.CanStopAnywhere(currentPlayer, rollValue)));
        }

        private void RecordRoll(
            int playerId,
            int value,
            int appliedModifier = 0,
            int rawValue = 0)
        {
            State.LastRoll = value;
            Publish(new DiceRolledEvent(playerId, State.LastRoll, appliedModifier, rawValue));
            BoardCardEconomy.OnDiceRolled(State.CurrentPlayer, value);
        }

        private void HandleMove(MoveCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitMove)
            {
                throw new InvalidOperationException(
                    $"MoveCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState player = State.CurrentPlayer;
            IReadOnlyList<int> selectedPath = SelectPath(command);
            IReadOnlyList<int> path = TruncateAtForcedStopTrap(player, selectedPath);
            bool forcedStopByTrap = path.Count < selectedPath.Count;
            player.HasMoved = true;
            int fromNode = player.CurrentNode;

            for (int stepIndex = 0; stepIndex < path.Count; stepIndex++)
            {
                int nextNode = path[stepIndex];
                MovementVisitKind visitKind =
                    stepIndex == path.Count - 1
                        ? MovementVisitKind.Arrival
                        : MovementVisitKind.Pass;
                Publish(
                    new PlayerMovedEvent(
                        player.Id,
                        fromNode,
                        nextNode,
                        stepIndex,
                        visitKind));
                player.CurrentNode = nextNode;
                player.LastArrivalNode = fromNode;
                fromNode = nextNode;
            }

            bool isWarpDestination = false;
            int arrivalNode = player.CurrentNode;
            MapNode arrival = graph.GetNode(arrivalNode);

            // R-HOME-001/MovementSolver: 仅在自家 Home 任意步、或满步/被路障截停落点于他人 Home 时允许升级；
            // 中途为伏击对手主动停在他人 Home 时，禁止在权威内核触发升级。
            bool canUpgradeAtHomeArrival =
                arrival.TileType == TileType.Home &&
                (arrival.OwnerPlayerId == player.Id ||
                 forcedStopByTrap ||
                 path.Count >= State.LastRoll);
            HomeUpgradeChoice effectiveUpgradeChoice = canUpgradeAtHomeArrival
                ? command.UpgradeChoice
                : HomeUpgradeChoice.Decline;
            bool effectiveDeferHomeUpgrade = canUpgradeAtHomeArrival && command.DeferHomeUpgrade;

            // 传送格上若存在其他玩家且触发遭遇战，先结算 PvP 战斗再传送；否则立即传送。
            bool shouldTriggerPvp =
                !State.IsEndgameActive &&
                command.TargetNodeId.HasValue &&
                player.CurrentNode == command.TargetNodeId.Value &&
                !command.AvoidEncounter;
            List<MatchPlayerState> pvpDefenders = shouldTriggerPvp
                ? FindPlayerEncounterDefenders(player.Id, player.CurrentNode)
                : new List<MatchPlayerState>();

            if (pvpDefenders.Count == 0)
            {
                isWarpDestination = TryWarpPlayer(player, ref arrivalNode, ref arrival);
            }

            bool shouldTriggerEndgameCombat =
                State.IsEndgameActive && player.Level >= 6;
            bool shouldTriggerMonster = State.IsEndgameActive
                ? shouldTriggerEndgameCombat
                : (!isWarpDestination && MatchState.IsMonsterTile(arrival.TileType));

            // 只要落点会触发战斗（PvP / 怪物 / Boss / 终局），无论是否 DeferCombat，
            // 到达类陷阱统一先于战斗生效，保持实机联机/单机与无头模拟语义完全一致，
            // 同时避免备战期出售陷阱牌回溯触发到刚到达的玩家或传送格重复扣费。
            bool willHaveCombat = pvpDefenders.Count > 0 || shouldTriggerMonster;
            bool willDeferCombat = command.DeferCombat && willHaveCombat;
            bool arrivalTrapsTriggered = false;
            if (!State.IsEndgameActive &&
                !isWarpDestination &&
                willHaveCombat)
            {
                TriggerArrivalTraps(player, arrival.Id);
                arrivalTrapsTriggered = true;
            }

            if (willDeferCombat)
            {
                MonsterDefinition preparedMonster = null;
                List<CardInstance> preparedEnemyCards = null;
                bool isBoss = false;
                if (shouldTriggerEndgameCombat)
                {
                    preparedMonster = MonsterRoster.EndgameAnomaly;
                    preparedEnemyCards = CreateEnemyDeck(
                        preparedMonster,
                        5000 + arrival.Id * 10);
                    isBoss = true;
                }
                else if (shouldTriggerMonster)
                {
                    preparedMonster = MonsterRoster.Pick(
                        State.MonsterPhase,
                        monsterRandom);
                    preparedEnemyCards = CreateEnemyDeck(
                        preparedMonster,
                        5000 + arrival.Id * 10);
                    isBoss = State.MonsterPhase == MonsterPhase.Late;
                }

                pendingCombat = new PendingCombatState
                {
                    AttackerId = player.Id,
                    ArrivalNodeId = arrival.Id,
                    PvpDefenderIds = pvpDefenders.Select(defender => defender.Id).ToList(),
                    HasPendingMonster = shouldTriggerMonster,
                    HasPendingEndgame = shouldTriggerEndgameCombat,
                    Monster = preparedMonster,
                    MonsterCards = preparedEnemyCards,
                    MonsterBoss = isBoss,
                    UpgradeChoice = effectiveUpgradeChoice,
                    DeferHomeUpgrade = effectiveDeferHomeUpgrade,
                    ArrivalTrapsResolved = arrivalTrapsTriggered
                };
                RefreshPendingCombatInfo();
                State.Phase = MatchPhase.AwaitCombatPrep;
                return;
            }

            if (pvpDefenders.Count > 0)
            {
                foreach (MatchPlayerState pvpDefender in pvpDefenders)
                {
                    ResolvePlayerEncounterWithDefender(player, pvpDefender);
                }

                if (!isWarpDestination &&
                    !State.IsEndgameActive &&
                    State.Phase != MatchPhase.Finished &&
                    arrival.TileType == TileType.Warp)
                {
                    isWarpDestination = TryWarpPlayer(player, ref arrivalNode, ref arrival);
                    if (isWarpDestination)
                    {
                        arrivalTrapsTriggered = false;
                    }
                }
            }

            ResolveArrivalEffect(
                player,
                arrival,
                isWarpDestination,
                effectiveUpgradeChoice,
                effectiveDeferHomeUpgrade,
                skipArrivalTraps: arrivalTrapsTriggered);

            if (State.Phase != MatchPhase.AwaitNorma &&
                State.Phase != MatchPhase.AwaitReward &&
                State.Phase != MatchPhase.AwaitShop &&
                State.Phase != MatchPhase.AwaitEvent &&
                State.Phase != MatchPhase.AwaitHomeUpgrade &&
                State.Phase != MatchPhase.AwaitCombatPrep &&
                State.Phase != MatchPhase.Finished)
            {
                EndCurrentTurn();
            }
        }

        private void HandleNorma(SetNormaCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitNorma)
            {
                throw new InvalidOperationException(
                    $"SetNormaCommand is invalid during phase {State.Phase}.");
            }

            State.CurrentPlayer.Norma = command.Norma;
            EndCurrentTurn();
        }

        private void HandleReward(ChooseRewardCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitReward)
            {
                throw new InvalidOperationException(
                    $"ChooseRewardCommand is invalid during phase {State.Phase}.");
            }

            if (command.ChoiceIndex == -1)
            {
                bool anyFits = currentRewardChoices.Any(
                    definition => State.CurrentPlayer.CanAcquireCard(definition));
                if (anyFits)
                {
                    throw new InvalidOperationException(
                        "Cannot skip reward while at least one reward card fits.");
                }

                currentRewardChoices.Clear();
                Publish(new RewardFailedEvent(State.CurrentPlayer.Id, "Bag is full."));
                EndCurrentTurn();
                return;
            }

            if (command.ChoiceIndex < 0 ||
                command.ChoiceIndex >= currentRewardChoices.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(command.ChoiceIndex));
            }

            CardDefinition definition = currentRewardChoices[command.ChoiceIndex];
            AcquireOrUpgrade(
                State.CurrentPlayer,
                definition,
                "Reward",
                "The selected reward does not fit in the player's Bag.");
            currentRewardChoices.Clear();
            EndCurrentTurn();
        }

        private void HandleShopAction(ShopActionCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitShop)
            {
                throw new InvalidOperationException(
                    $"ShopActionCommand is invalid during phase {State.Phase}.");
            }

            if (CurrentShop == null)
            {
                if (command.Action == ShopActionType.Leave)
                {
                    EndCurrentTurn();
                    return;
                }

                throw new InvalidOperationException(
                    $"ShopActionCommand is invalid during phase {State.Phase} (no active shop).");
            }

            MatchPlayerState player = State.CurrentPlayer;
            switch (command.Action)
            {
                case ShopActionType.Buy:
                    BuyShopOffer(player, command.OfferIndex);
                    break;
                case ShopActionType.Reroll:
                    RerollShop(player);
                    break;
                case ShopActionType.Leave:
                    CurrentShop = null;
                    EndCurrentTurn();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(command.Action));
            }
        }

        private void HandleSell(SellCardCommand command)
        {
            MatchPlayerState actor = ResolveFreeActionPlayer(command.PlayerId);
            CardInstance card = actor.FindCard(command.CardUid);
            if (card == null)
            {
                throw new InvalidOperationException(
                    $"Player {command.PlayerId} does not own card {command.CardUid}.");
            }

            if (card.Definition.CannotSell)
            {
                throw new InvalidOperationException(
                    $"{card.Definition.DisplayName} cannot be sold.");
            }

            if (!actor.TrySellCard(command.CardUid, out CardInstance removed))
            {
                throw new InvalidOperationException(
                    $"Player {command.PlayerId} does not own card {command.CardUid}.");
            }

            // R-ECO-005：出售按这张牌的当前价值结算（铜锣烧 / 黄金战车会成长），
            // 回收站在场时废料还能多卖（CJ-10 / BoardCardEconomy）。
            int refund = BoardCardEconomy.SaleValue(actor, removed);
            AddShards(actor, refund);
            Publish(
                new CardSoldEvent(
                    actor.Id,
                    removed.Uid,
                    removed.Definition.Id,
                    refund));
            BoardCardEconomy.OnCardSold(actor, removed);
            PlaceTrap(actor, removed, refund);

            if (string.Equals(
                    removed.Definition.BaseId,
                    BoardCardEconomy.PiggyBankId,
                    StringComparison.Ordinal))
            {
                int looseChangeCount = Math.Max(0, removed.Value);
                if (looseChangeCount > 0)
                {
                    CardDefinition looseChange = cardCatalog.Get(BoardCardEconomy.LooseChangeId);
                    for (int index = 0; index < looseChangeCount; index++)
                    {
                        if (AcquireOrUpgrade(
                                actor,
                                looseChange,
                                "PiggyBank",
                                null,
                                required: false,
                                equipIfPossible: false,
                                sourceCardUid: removed.Uid) == null)
                        {
                            break;
                        }
                    }
                }
            }

            if (State.Phase == MatchPhase.AwaitMove && actor.Id == State.CurrentPlayer.Id)
            {
                RebuildCurrentStopCandidates(actor, State.LastRoll);
            }

            if (State.Phase == MatchPhase.AwaitCombatPrep && pendingCombat != null)
            {
                RefreshPendingCombatInfo();
            }
        }

        private void HandleDeveloperGrantCard(GrantCardCommand command)
        {
            MatchPlayerState player = State.Players.FirstOrDefault(
                seat => seat.Id == command.PlayerId);
            if (player == null)
            {
                throw new ArgumentOutOfRangeException(nameof(command.PlayerId));
            }

            if (!cardCatalog.TryGet(command.CardId, out CardDefinition definition))
            {
                throw new ArgumentException(
                    $"Unknown card id '{command.CardId}'.",
                    nameof(command.CardId));
            }

            AcquireOrUpgrade(
                player,
                definition,
                "Developer",
                "The developer grant does not fit in the player's Bag.");
        }

        private void HandleDeveloperSetStats(SetPlayerStatsCommand command)
        {
            MatchPlayerState player = State.Players.FirstOrDefault(
                seat => seat.Id == command.PlayerId);
            if (player == null)
            {
                throw new ArgumentOutOfRangeException(nameof(command.PlayerId));
            }

            if (command.Shards.HasValue)
            {
                int targetShards = Math.Max(0, command.Shards.Value);
                int delta = targetShards - player.Shards;
                if (delta != 0)
                {
                    AddShards(player, delta);
                }
            }

            if (command.Wins.HasValue)
            {
                int targetWins = Math.Max(0, command.Wins.Value);
                int delta = targetWins - player.Wins;
                if (delta != 0)
                {
                    AddWins(player, delta);
                }
            }
        }

        private void HandleDeveloperTriggerEvent(TriggerDeveloperEventCommand command)
        {
            if (IsFinished)
            {
                throw new InvalidOperationException("Cannot trigger an event after the match finishes.");
            }

            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitRoll)
            {
                throw new InvalidOperationException(
                    $"TriggerDeveloperEventCommand requires AwaitRoll phase (currently {State.Phase}).");
            }

            MatchPlayerState player = State.CurrentPlayer;
            developerEventReturnPhase = State.Phase;
            developerEventActive = true;
            currentRewardChoices.Clear();
            CurrentShop = null;
            MatchEventDefinition definition = MatchEventCatalog.Get(command.Kind);
            CurrentEvent = new MatchEventSession(player.CurrentNode, definition);
            State.Phase = MatchPhase.AwaitEvent;
            Publish(new EventOfferedEvent(player.Id, definition.Id, player.CurrentNode));
        }

        private void HandleDeveloperTriggerEndgame(TriggerDeveloperEndgameCommand command)
        {
            if (IsFinished)
            {
                throw new InvalidOperationException("Cannot trigger endgame after the match finishes.");
            }

            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitRoll)
            {
                throw new InvalidOperationException(
                    $"TriggerDeveloperEndgameCommand requires AwaitRoll phase (currently {State.Phase}).");
            }

            MatchPlayerState player = State.CurrentPlayer;
            if (player.Level < 6)
            {
                int previousLevel = player.Level;
                bool bossPhaseBefore = State.MonsterPhase == MonsterPhase.Late;
                player.Level = 6;
                player.ShiftBattleColumnsOnLevelUp(previousLevel);
                Publish(new PlayerLeveledUpEvent(player.Id, player.Level));
                if (!bossPhaseBefore && State.MonsterPhase == MonsterPhase.Late)
                {
                    Publish(new BossEvolutionEvent(player.Id));
                }
            }

            if (!State.IsEndgameActive)
            {
                State.IsEndgameActive = true;
                State.EndgameTriggerPlayerId = player.Id;
                Publish(new EndgameTriggeredEvent(player.Id));
            }

            if (!command.StartCombatImmediately)
            {
                return;
            }

            pendingCombat = new PendingCombatState
            {
                AttackerId = player.Id,
                ArrivalNodeId = player.CurrentNode,
                PvpDefenderIds = new List<int>(),
                HasPendingMonster = true,
                HasPendingEndgame = true,
                Monster = MonsterRoster.EndgameAnomaly,
                MonsterCards = CreateEnemyDeck(
                    MonsterRoster.EndgameAnomaly,
                    5000 + player.CurrentNode * 10),
                MonsterBoss = true,
                UpgradeChoice = HomeUpgradeChoice.Decline,
                DeferHomeUpgrade = false
            };
            RefreshPendingCombatInfo();
            State.Phase = MatchPhase.AwaitCombatPrep;
        }

        /// <summary>
        /// 路障：路径上第一次踩到的强制停车陷阱把这次移动截断在那里，并消耗一次触发。
        /// </summary>
        private IReadOnlyList<int> TruncateAtForcedStopTrap(
            MatchPlayerState player,
            IReadOnlyList<int> path)
        {
            for (int index = 0; index < path.Count; index++)
            {
                BoardTrap[] traps = State.TrapsAt(path[index])
                    .Where(trap => trap.Kind == BoardTrapKind.ForcedStop)
                    .ToArray();
                if (traps.Length == 0)
                {
                    continue;
                }

                foreach (BoardTrap trap in traps)
                {
                    trap.Charges--;
                    Publish(
                        new BoardTrapTriggeredEvent(
                            trap.OwnerPlayerId,
                            player.Id,
                            trap.NodeId,
                            trap.Kind,
                            trap.Charges));
                    if (trap.Charges <= 0)
                    {
                        State.RemoveTrap(trap);
                    }
                }

                if (index == path.Count - 1)
                {
                    return path;
                }

                int[] truncated = new int[index + 1];
                for (int step = 0; step <= index; step++)
                {
                    truncated[step] = path[step];
                }

                return truncated;
            }

            return path;
        }

        private void TriggerArrivalTraps(MatchPlayerState player, int nodeId)
        {
            TriggerImmobilizeTrap(player, nodeId);
            TriggerPrivateTerritoryTraps(player, nodeId);
        }

        private void TriggerPrivateTerritoryTraps(MatchPlayerState player, int nodeId)
        {
            BoardTrap[] traps = State.TrapsAt(nodeId)
                .Where(trap => trap.Kind == BoardTrapKind.PrivateTerritory &&
                               trap.OwnerPlayerId != player.Id)
                .ToArray();
            if (traps.Length == 0)
            {
                return;
            }

            foreach (BoardTrap trap in traps)
            {
                int due = Math.Max(0, trap.Amount);
                int paid = Math.Min(player.Shards, due);
                if (paid > 0)
                {
                    AddShards(player, -paid);
                    if (trap.OwnerPlayerId >= 0 && trap.OwnerPlayerId < State.Players.Count)
                    {
                        AddShards(State.Players[trap.OwnerPlayerId], paid);
                    }
                }

                Publish(
                    new BoardTrapTriggeredEvent(
                        trap.OwnerPlayerId,
                        player.Id,
                        trap.NodeId,
                        trap.Kind,
                        trap.Charges,
                        paid));
            }
        }

        /// <summary>铁丝网：停在被布下陷阱的地块上的单位禁行若干回合（一次性）。</summary>
        private void TriggerImmobilizeTrap(MatchPlayerState player, int nodeId)
        {
            BoardTrap[] traps = State.TrapsAt(nodeId)
                .Where(trap => trap.Kind == BoardTrapKind.Immobilize)
                .ToArray();
            if (traps.Length == 0)
            {
                return;
            }

            foreach (BoardTrap trap in traps)
            {
                player.ImmobileRounds = Math.Max(
                    player.ImmobileRounds,
                    trap.Charges);
                State.RemoveTrap(trap);
                Publish(
                    new BoardTrapTriggeredEvent(
                        trap.OwnerPlayerId,
                        player.Id,
                        trap.NodeId,
                        trap.Kind,
                        0));
            }
        }

        /// <summary>R-TRAP-001：铁丝网 / 路障 / 私人领土出售时在当前地块留下陷阱。</summary>
        private void PlaceTrap(MatchPlayerState seller, CardInstance sold, int saleValue)
        {
            if (!BoardTrapCatalog.TryDescribe(
                    sold.Definition.BaseId,
                    sold.Definition.IsUpgraded,
                    out BoardTrapKind kind,
                    out int charges))
            {
                return;
            }

            int nodeId = seller.CurrentNode;
            int amount = kind == BoardTrapKind.PrivateTerritory ? Math.Max(0, saleValue) : 0;
            int expiresAtRound = kind == BoardTrapKind.PrivateTerritory
                ? State.RoundNumber + charges
                : -1;
            State.AddTrap(nodeId, kind, seller.Id, charges, amount, expiresAtRound);
            Publish(
                new BoardTrapPlacedEvent(
                    seller.Id,
                    nodeId,
                    sold.Definition.Id,
                    kind,
                    charges,
                    amount));
        }

        private void HandleMoveCard(MoveCardCommand command)
        {
            MatchPlayerState actor = ResolveFreeActionPlayer(command.PlayerId);
            CardInstance card = actor.FindCard(command.CardUid);
            if (card == null)
            {
                throw new InvalidOperationException(
                    $"Player {command.PlayerId} does not own card {command.CardUid}.");
            }

            if (!command.ToBattle && WouldDeadlockReward(actor, card))
            {
                throw new InvalidOperationException(
                    "Moving this card to the bag would leave no room for any reward.");
            }

            if (!actor.TryMoveCard(command.CardUid, command.ToBattle, command.Column))
            {
                throw new InvalidOperationException(
                    "The card does not fit in that slot of the current row.");
            }

            Publish(
                new CardMovedEvent(
                    actor.Id,
                    card.Uid,
                    card.Definition.Id,
                    command.ToBattle,
                    actor.ColumnOf(card.Uid)));

            if (State.Phase == MatchPhase.AwaitCombatPrep && pendingCombat != null)
            {
                RefreshPendingCombatInfo();
            }
        }

        private void HandleSwapCards(SwapCardsCommand command)
        {
            MatchPlayerState actor = ResolveFreeActionPlayer(command.PlayerId);
            CardInstance dragged = actor.FindCard(command.CardUid);
            if (dragged == null)
            {
                throw new InvalidOperationException(
                    $"Player {command.PlayerId} does not own card {command.CardUid}.");
            }

            if (command.TargetCardUids == null || command.TargetCardUids.Count == 0)
            {
                throw new InvalidOperationException("Swap requires at least one target card.");
            }

            List<CardInstance> targets = new List<CardInstance>(command.TargetCardUids.Count);
            int targetWidth = 0;
            for (int index = 0; index < command.TargetCardUids.Count; index++)
            {
                int targetUid = command.TargetCardUids[index];
                if (targetUid == dragged.Uid)
                {
                    throw new InvalidOperationException("Cannot swap a card with itself.");
                }

                CardInstance target = actor.FindCard(targetUid);
                if (target == null)
                {
                    throw new InvalidOperationException(
                        $"Player {command.PlayerId} does not own target card {targetUid}.");
                }

                targetWidth += target.Definition.SlotSize;
                targets.Add(target);
            }

            if (targetWidth <= 0 || targetWidth > dragged.Definition.SlotSize)
            {
                throw new InvalidOperationException(
                    "Target cards exceed the dragged card's slot width and cannot swap.");
            }

            if (WouldDeadlockRewardOnSwap(actor, dragged, targets))
            {
                throw new InvalidOperationException(
                    "Swapping these cards would leave no room for any reward.");
            }

            if (!actor.TrySwapCards(
                    dragged.Uid,
                    command.TargetCardUids,
                    command.TargetColumn,
                    command.DisplacedTargetColumn))
            {
                throw new InvalidOperationException(
                    "The target span cannot cleanly swap without colliding or exceeding row capacity.");
            }

            Publish(
                new CardMovedEvent(
                    actor.Id,
                    dragged.Uid,
                    dragged.Definition.Id,
                    actor.IsEquipped(dragged),
                    actor.ColumnOf(dragged.Uid)));
            for (int index = 0; index < targets.Count; index++)
            {
                CardInstance target = targets[index];
                Publish(
                    new CardMovedEvent(
                        actor.Id,
                        target.Uid,
                        target.Definition.Id,
                        actor.IsEquipped(target),
                        actor.ColumnOf(target.Uid)));
            }

            if (State.Phase == MatchPhase.AwaitCombatPrep && pendingCombat != null)
            {
                RefreshPendingCombatInfo();
            }
        }

        private void HandleEquip(EquipCardCommand command)
        {
            MatchPlayerState actor = ResolveFreeActionPlayer(command.PlayerId);
            CardInstance card = actor.FindCard(command.CardUid);
            if (card == null)
            {
                throw new InvalidOperationException(
                    $"Player {command.PlayerId} does not own card {command.CardUid}.");
            }

            if (!actor.TryEquipCard(command.CardUid))
            {
                throw new InvalidOperationException(
                    "The card cannot be equipped at the current battle capacity.");
            }

            Publish(new CardEquippedEvent(actor.Id, card.Uid, true));
            if (State.Phase == MatchPhase.AwaitCombatPrep && pendingCombat != null)
            {
                RefreshPendingCombatInfo();
            }
        }

        private void HandleUnequip(UnequipCardCommand command)
        {
            MatchPlayerState actor = ResolveFreeActionPlayer(command.PlayerId);
            CardInstance card = actor.FindCard(command.CardUid);
            if (card != null && WouldDeadlockReward(actor, card))
            {
                throw new InvalidOperationException(
                    "Unequipping this card would leave no room for any reward.");
            }

            if (!actor.TryUnequipCard(command.CardUid))
            {
                throw new InvalidOperationException(
                    $"Card {command.CardUid} is not currently equipped.");
            }

            Publish(new CardEquippedEvent(actor.Id, command.CardUid, false));
            if (State.Phase == MatchPhase.AwaitCombatPrep && pendingCombat != null)
            {
                RefreshPendingCombatInfo();
            }
        }

        private bool AnyRewardFitsAtWidths(
            MatchPlayerState actor,
            int bagWidth,
            int battleWidth)
        {
            int bagFree = LoadoutRules.BagCapacity - bagWidth;
            int battleFree = actor.Level <= 6
                ? Math.Max(0, LoadoutRules.GetBattleCapacity(actor.Level) - battleWidth)
                : 0;
            return currentRewardChoices.Any(definition =>
                actor.CanFuseCard(definition) ||
                bagFree >= definition.SlotSize ||
                battleFree >= definition.SlotSize);
        }

        private bool WouldDeadlockReward(MatchPlayerState actor, CardInstance cardMovingToBag)
        {
            if (State.Phase != MatchPhase.AwaitReward ||
                actor.Id != State.CurrentPlayer.Id ||
                currentRewardChoices.Count == 0 ||
                !actor.BattleCards.Any(equipped => equipped.Uid == cardMovingToBag.Uid))
            {
                return false;
            }

            // 移动前本就没有可放下的奖励时，允许分步把装配栏小卡腾回预备栏以拼出大卡空位。
            if (!AnyRewardFitsAtWidths(actor, actor.BagCardWidth, actor.BattleCardWidth))
            {
                return false;
            }

            int projectedBagWidth = actor.BagCardWidth + cardMovingToBag.Definition.SlotSize;
            int projectedBattleWidth = Math.Max(0, actor.BattleCardWidth - cardMovingToBag.Definition.SlotSize);
            return !AnyRewardFitsAtWidths(actor, projectedBagWidth, projectedBattleWidth);
        }

        private bool WouldDeadlockRewardOnSwap(
            MatchPlayerState actor,
            CardInstance dragged,
            IReadOnlyList<CardInstance> targets)
        {
            if (State.Phase != MatchPhase.AwaitReward ||
                actor.Id != State.CurrentPlayer.Id ||
                currentRewardChoices.Count == 0 ||
                dragged == null ||
                targets == null ||
                targets.Count == 0)
            {
                return false;
            }

            bool draggedInBattle = actor.IsEquipped(dragged);
            bool targetsInBattle = actor.IsEquipped(targets[0]);
            if (draggedInBattle == targetsInBattle)
            {
                return false;
            }

            if (!AnyRewardFitsAtWidths(actor, actor.BagCardWidth, actor.BattleCardWidth))
            {
                return false;
            }

            int targetWidth = 0;
            for (int index = 0; index < targets.Count; index++)
            {
                targetWidth += targets[index].Definition.SlotSize;
            }

            int deltaBattle = draggedInBattle
                ? targetWidth - dragged.Definition.SlotSize
                : dragged.Definition.SlotSize - targetWidth;
            int projectedBattleWidth = Math.Max(0, actor.BattleCardWidth + deltaBattle);
            int projectedBagWidth = Math.Max(0, actor.BagCardWidth - deltaBattle);
            return !AnyRewardFitsAtWidths(actor, projectedBagWidth, projectedBattleWidth);
        }

        /// <summary>
        /// The node the current player must step to when leaving Home on the opening move,
        /// or -1 when the forced counter-clockwise rule does not apply (R-MAP-002).
        /// </summary>
        public int ForcedFirstStepNodeId()
        {
            MatchPlayerState player = State.CurrentPlayer;
            if (player == null || player.HasMoved || player.CurrentNode != player.HomeNode)
            {
                return -1;
            }

            return graph.CounterClockwiseNeighbour(player.CurrentNode);
        }

        /// <summary>
        /// Exits the current player may take from <paramref name="nodeId"/>, honouring the
        /// forced counter-clockwise first step away from Home.
        /// </summary>
        public IReadOnlyList<int> LegalNextNodes(int nodeId, int previousNodeId)
        {
            int forced = ForcedFirstStepNodeId();
            if (forced >= 0 && State.CurrentPlayer != null &&
                nodeId == State.CurrentPlayer.CurrentNode &&
                previousNodeId == State.CurrentPlayer.LastArrivalNode)
            {
                return new[] { forced };
            }

            return graph.LegalNextNodes(nodeId, previousNodeId);
        }

        private IReadOnlyList<int> SelectPath(MoveCommand command)
        {
            IReadOnlyList<IReadOnlyList<int>> paths;

            if (command.TargetNodeId.HasValue)
            {
                paths = currentCandidates
                    .Where(candidate => candidate.TargetNodeId == command.TargetNodeId.Value)
                    .Select(candidate => candidate.Path)
                    .ToArray();
                if (paths.Count == 0 &&
                    State.TrapsAt(command.TargetNodeId.Value)
                        .Any(trap => trap.Kind == BoardTrapKind.ForcedStop))
                {
                    paths = FindForcedStopPrefixes(command.TargetNodeId.Value);
                }
            }
            else
            {
                paths = MovementSolver.FindPaths(
                    graph,
                    State.CurrentPlayer.CurrentNode,
                    State.CurrentPlayer.LastArrivalNode,
                    State.LastRoll,
                    ForcedFirstStepNodeId());
            }

            if (command.ForkDirections.Count > 0)
            {
                paths = paths
                    .Where(path => MatchesForkChoices(path, command.ForkDirections))
                    .ToArray();
            }
            else if (command.FirstForkDirection.HasValue)
            {
                paths = paths
                    .Where(path => MatchesFirstForkChoice(
                        path,
                        command.FirstForkDirection.Value))
                    .ToArray();
            }

            IReadOnlyList<int> selected = paths.FirstOrDefault();
            if (selected == null)
            {
                throw new InvalidOperationException(
                    "The requested movement target or fork direction is not reachable.");
            }

            return selected;
        }

        private IReadOnlyList<IReadOnlyList<int>> FindForcedStopPrefixes(int trapNodeId)
        {
            IReadOnlyList<IReadOnlyList<int>> fullPaths = MovementSolver.FindPaths(
                graph,
                State.CurrentPlayer.CurrentNode,
                State.CurrentPlayer.LastArrivalNode,
                State.LastRoll,
                ForcedFirstStepNodeId());
            List<IReadOnlyList<int>> prefixes = new List<IReadOnlyList<int>>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (IReadOnlyList<int> path in fullPaths)
            {
                for (int index = 0; index < path.Count; index++)
                {
                    if (path[index] != trapNodeId)
                    {
                        continue;
                    }

                    int[] prefix = new int[index + 1];
                    for (int k = 0; k <= index; k++)
                    {
                        prefix[k] = path[k];
                    }

                    string key = string.Join(",", prefix);
                    if (seen.Add(key))
                    {
                        prefixes.Add(Array.AsReadOnly(prefix));
                    }

                    break;
                }
            }

            return prefixes;
        }

        private bool MatchesForkChoices(
            IReadOnlyList<int> path,
            IReadOnlyList<int> forkDirections)
        {
            int current = State.CurrentPlayer.CurrentNode;
            int previous = State.CurrentPlayer.LastArrivalNode;
            int choiceIndex = 0;

            foreach (int next in path)
            {
                IReadOnlyList<int> legal = LegalNextNodes(current, previous);
                if (legal.Count >= 2)
                {
                    if (choiceIndex >= forkDirections.Count)
                    {
                        return false;
                    }

                    int selectedEdge = -1;
                    for (int edgeIndex = 0; edgeIndex < legal.Count; edgeIndex++)
                    {
                        if (legal[edgeIndex] == next)
                        {
                            selectedEdge = edgeIndex;
                            break;
                        }
                    }

                    if (selectedEdge != forkDirections[choiceIndex])
                    {
                        return false;
                    }

                    choiceIndex++;
                }

                previous = current;
                current = next;
            }

            return choiceIndex == forkDirections.Count;
        }

        private bool MatchesFirstForkChoice(
            IReadOnlyList<int> path,
            int outgoingEdgeIndex)
        {
            int current = State.CurrentPlayer.CurrentNode;
            int previous = State.CurrentPlayer.LastArrivalNode;
            foreach (int next in path)
            {
                IReadOnlyList<int> legal = LegalNextNodes(current, previous);
                if (legal.Count >= 2)
                {
                    for (int edgeIndex = 0; edgeIndex < legal.Count; edgeIndex++)
                    {
                        if (legal[edgeIndex] == next)
                        {
                            return edgeIndex == outgoingEdgeIndex;
                        }
                    }
                }

                previous = current;
                current = next;
            }

            return true;
        }

        private void ResolveArrivalEffect(
            MatchPlayerState player,
            MapNode arrival,
            bool isWarpDestination,
            HomeUpgradeChoice upgradeChoice = HomeUpgradeChoice.Auto,
            bool deferHomeUpgrade = false,
            bool skipArrivalTraps = false)
        {
            if (State.IsEndgameActive)
            {
                if (player.Level >= 6)
                {
                    ResolveEndgameEncounter(
                        player,
                        arrival,
                        MonsterRoster.EndgameAnomaly,
                        CreateEnemyDeck(
                            MonsterRoster.EndgameAnomaly,
                            5000 + arrival.Id * 10));
                }

                return;
            }

            if (!skipArrivalTraps)
            {
                TriggerArrivalTraps(player, arrival.Id);
            }
            switch (arrival.TileType)
            {
                case TileType.Home:
                    // R-HOME-005: only a normal movement Arrival upgrades Home.
                    if (!isWarpDestination)
                    {
                        if (deferHomeUpgrade && player.Level < 6)
                        {
                            State.Phase = MatchPhase.AwaitHomeUpgrade;
                            break;
                        }

                        if (upgradeChoice != HomeUpgradeChoice.Decline)
                        {
                            TryUpgrade(player, upgradeChoice);
                        }
                    }

                    break;
                case TileType.Reward:
                    BoardCardEconomy.OnRewardStopped(player);
                    BeginReward(player);
                    break;
                case TileType.Monster:
                case TileType.Boss:
                    if (!isWarpDestination)
                    {
                        ResolveMonster(
                            player,
                            arrival,
                            boss: State.MonsterPhase == MonsterPhase.Late);
                    }
                    break;
                case TileType.Shop:
                    BeginShop(player);
                    break;
                case TileType.Event:
                    int eventBonusShards = BoardCardEconomy.EventStopShards(player);
                    if (eventBonusShards > 0)
                    {
                        AddShards(player, eventBonusShards);
                    }

                    BeginEvent(player, arrival);
                    break;
                case TileType.Neutral:
                case TileType.Warp:
                    break;
            }
        }

        private void BeginReward(MatchPlayerState player)
        {
            currentRewardChoices.Clear();
            currentRewardChoices.AddRange(
                CreateRandomDefinitions(RewardChoiceCount, rewardRandom));

            if (currentRewardChoices.Count == 0)
            {
                Publish(new RewardFailedEvent(player.Id, "Bag is full."));
                return;
            }

            State.Phase = MatchPhase.AwaitReward;
        }

        private void BeginShop(MatchPlayerState player)
        {
            currentRewardChoices.Clear();
            CurrentShop = new ShopSession(CreateShopOffers(player));
            State.Phase = MatchPhase.AwaitShop;
        }

        /// <summary>
        /// 停在事件格：按节点号挑一个事件打开（R-EVT-002），等玩家选项。
        /// </summary>
        private void BeginEvent(MatchPlayerState player, MapNode arrival)
        {
            currentRewardChoices.Clear();
            CurrentShop = null;
            MatchEventDefinition definition =
                MatchEventCatalog.PickForPhase(State.MonsterPhase, eventRandom);
            CurrentEvent = new MatchEventSession(arrival.Id, definition);
            State.Phase = MatchPhase.AwaitEvent;
            Publish(new EventOfferedEvent(player.Id, CurrentEvent.Definition.Id, arrival.Id));
        }

        private void HandleEventChoice(EventChoiceCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitEvent)
            {
                throw new InvalidOperationException(
                    $"EventChoiceCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState player = State.CurrentPlayer;
            int index = command.OptionIndex;
            if (index < 0)
            {
                // 走开：不花钱也不拿东西，永远可用，保证碎片不足时不会卡住。
                // 即使 CurrentEvent 为空（例如断线快照落在事件中途），也允许用它收尾。
                FinishEvent(player, -1, 0);
                return;
            }

            if (CurrentEvent == null)
            {
                throw new InvalidOperationException(
                    "EventChoiceCommand cannot select an option without an active event.");
            }

            if (index >= CurrentEvent.Options.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(command.OptionIndex));
            }

            MatchEventOption option = CurrentEvent.Options[index];
            int shardCost = option.GetShardCost(player.Level);
            if (shardCost > player.Shards)
            {
                throw new InvalidOperationException("Not enough Shards.");
            }

            if (option.WinsCost > player.Wins)
            {
                throw new InvalidOperationException("Not enough Wins.");
            }

            if (option.CardWidth > 0 &&
                !player.CanFitEventOption(option))
            {
                throw new InvalidOperationException(
                    "The event reward does not fit in the player's Bag.");
            }

            if (!player.HasValidTargetsForEventOption(option))
            {
                throw new InvalidOperationException(
                    "No valid target cards for this event option.");
            }

            if (shardCost > 0)
            {
                AddShards(player, -shardCost);
            }

            if (option.WinsCost > 0)
            {
                AddWins(player, -option.WinsCost);
            }

            if (option.Effect == EventEffectType.TeleportTarget)
            {
                pendingEventOptionIndex = index;
                pendingEventShardCost = shardCost;
                State.Phase = MatchPhase.AwaitEventTarget;
                Publish(new EventTargetRequestedEvent(
                    player.Id,
                    CurrentEvent.NodeId,
                    CurrentEvent.Definition.Id));
                return;
            }

            ApplyEventOption(player, option, index);
            FinishEvent(player, index, shardCost);
        }

        private void HandleEventTeleport(EventTeleportCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitEventTarget || CurrentEvent == null)
            {
                throw new InvalidOperationException(
                    $"EventTeleportCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState player = State.CurrentPlayer;
            if (!graph.Nodes.Any(node => node.Id == command.TargetNodeId) ||
                command.TargetNodeId == player.CurrentNode)
            {
                throw new ArgumentOutOfRangeException(nameof(command.TargetNodeId));
            }

            TeleportFromEvent(player, command.TargetNodeId);
            FinishEvent(player, pendingEventOptionIndex, pendingEventShardCost);
        }

        private void ApplyEventOption(MatchPlayerState player, MatchEventOption option, int optionIndex)
        {
            switch (option.Effect)
            {
                case EventEffectType.RandomCards:
                    GrantRandomEventCards(player, option);
                    break;
                case EventEffectType.GainCard:
                    GrantEventCard(player, option.CardId);
                    break;
                case EventEffectType.GainSpecificCards:
                    foreach (CardDefinition definition in option.CardIds
                        .Select(id => cardCatalog.Get(id))
                        .OrderByDescending(def => def.SlotSize))
                    {
                        GrantEventCard(player, definition.Id);
                    }

                    break;
                case EventEffectType.BattleShield:
                    player.AddBattleModifier(
                        new BattleModifier(
                            option.Amount,
                            0,
                            0,
                            option.Battles));
                    break;
                case EventEffectType.BattlePower:
                    player.AddBattleModifier(
                        new BattleModifier(
                            0,
                            option.Amount,
                            option.Amount,
                            option.Battles,
                            healBonus: option.Amount,
                            poisonBonus: option.StatusAmount,
                            burnBonus: option.StatusAmount,
                            regenerationBonus: option.StatusAmount));
                    break;
                case EventEffectType.RandomTeleport:
                    TeleportFromEvent(player, SelectRandomEventTeleport(player));
                    break;
                case EventEffectType.KillTime:
                    GrantEventCard(player, option.CardId);
                    State.StartKillTime(option.Rounds);
                    break;
                case EventEffectType.LoseWinGainShards:
                    AddShards(player, option.Amount);
                    break;
                case EventEffectType.LoseShardsByLevel:
                    // The dynamic shard cost was already paid in HandleEventChoice.
                    break;
                case EventEffectType.HonorWallRoll:
                {
                    int finalRoll = RollOutOfCombatD6(player, out int mod, out int raw);
                    int gained = finalRoll * Math.Max(1, player.Level) * Math.Max(0, player.Wins);
                    AddShards(player, gained);
                    PublishEventDiceOutcome(
                        player,
                        optionIndex,
                        raw,
                        mod,
                        finalRoll,
                        $"获得 {gained} 碎片");
                    break;
                }
                case EventEffectType.GainWins:
                    AddWins(player, option.Amount);
                    break;
                case EventEffectType.ModifyAllCardsValue:
                    foreach (CardInstance owned in player.OwnedCards)
                    {
                        owned.ModifyValue(option.Amount);
                    }

                    break;
                case EventEffectType.ModifyLeftmostBagCardValue:
                    BoardCardEconomy.LeftmostBagCard(player)?.ModifyValue(option.Amount);
                    break;
                case EventEffectType.BiovirusDiceLoss:
                {
                    int finalRoll = RollOutOfCombatD6(player, out int mod, out int raw);
                    int multiplier = option.Amount > 0 ? option.Amount : 4;
                    int loss = Math.Max(0, (6 - finalRoll) * Math.Max(1, player.Level) * multiplier);
                    int actualLoss = Math.Min(player.Shards, loss);
                    if (actualLoss > 0)
                    {
                        AddShards(player, -actualLoss);
                    }

                    PublishEventDiceOutcome(
                        player,
                        optionIndex,
                        raw,
                        mod,
                        finalRoll,
                        $"失去 {actualLoss} 碎片");
                    break;
                }
                case EventEffectType.UpgradeRandomCards:
                {
                    List<CardInstance> upgradable = player.OwnedCards
                        .Where(card => card.CanUpgrade)
                        .ToList();
                    Shuffle(upgradable, eventRandom);
                    int limit = Math.Min(option.Count, upgradable.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        TryUpgradeCardInPlace(player, upgradable[i], "Event");
                    }

                    break;
                }
                case EventEffectType.UpgradeLeftmostBagCard:
                {
                    CardInstance leftmostUpgradable = player.BagCards.FirstOrDefault(card => card.CanUpgrade);
                    TryUpgradeCardInPlace(player, leftmostUpgradable, "Event");
                    break;
                }
                case EventEffectType.UpgradeAllCards:
                {
                    foreach (CardInstance owned in player.OwnedCards)
                    {
                        if (owned.CanUpgrade)
                        {
                            TryUpgradeCardInPlace(player, owned, "Event");
                        }
                    }

                    break;
                }
                case EventEffectType.HighStakesRoll:
                {
                    int finalRoll = RollOutOfCombatD6(player, out int mod, out int raw);
                    int mult = Math.Max(1, option.Amount);
                    string summary;
                    int rewardShards = 0;
                    int rewardWins = 0;
                    int cardsGranted = 0;
                    int skipTurnsAdded = 0;
                    switch (finalRoll)
                    {
                        case 1:
                            player.SkipTurns += mult;
                            skipTurnsAdded = mult;
                            summary = mult == 1
                                ? "跳过你在下一轮中的回合"
                                : $"跳过你接下来 {mult} 个回合（分别落在接下来的 {mult} 轮）";
                            break;
                        case 2:
                        {
                            CardDefinition looseChange = cardCatalog.Get(BoardCardEconomy.LooseChangeId);
                            int granted = 0;
                            for (int i = 0; i < mult; i++)
                            {
                                CardInstance acquired = AcquireOrUpgrade(
                                    player,
                                    looseChange,
                                    "Event",
                                    null,
                                    required: false,
                                    equipIfPossible: false);
                                if (acquired == null)
                                {
                                    // 背包满时允许把 1c 铜钱放进战斗栏；两边都满时选项已被容量检查拦住。
                                    acquired = AcquireOrUpgrade(
                                        player,
                                        looseChange,
                                        "Event",
                                        null,
                                        required: false,
                                        equipIfPossible: true);
                                }

                                if (acquired != null)
                                {
                                    granted++;
                                }
                                else
                                {
                                    break;
                                }
                            }

                            summary = $"获得 {granted} 张「镀金铜钱」";
                            cardsGranted = granted;
                            break;
                        }
                        case 3:
                            AddShards(player, 15 * mult);
                            AddWins(player, 1 * mult);
                            rewardShards = 15 * mult;
                            rewardWins = 1 * mult;
                            summary = $"获得 {15 * mult} 碎片与 {1 * mult} 胜场";
                            break;
                        case 4:
                            AddShards(player, 20 * mult);
                            AddWins(player, 2 * mult);
                            rewardShards = 20 * mult;
                            rewardWins = 2 * mult;
                            summary = $"获得 {20 * mult} 碎片与 {2 * mult} 胜场";
                            break;
                        case 5:
                            AddShards(player, 25 * mult);
                            AddWins(player, 3 * mult);
                            rewardShards = 25 * mult;
                            rewardWins = 3 * mult;
                            summary = $"获得 {25 * mult} 碎片与 {3 * mult} 胜场";
                            break;
                        default:
                            AddShards(player, 30 * mult);
                            AddWins(player, 4 * mult);
                            rewardShards = 30 * mult;
                            rewardWins = 4 * mult;
                            summary = $"获得 {30 * mult} 碎片与 {4 * mult} 胜场";
                            break;
                    }

                    Publish(new HighStakesOutcomeEvent(
                        player.Id,
                        CurrentEvent != null ? CurrentEvent.Definition.Id : string.Empty,
                        CurrentEvent != null ? CurrentEvent.Definition.Title : string.Empty,
                        option.Label,
                        optionIndex,
                        raw,
                        mod,
                        finalRoll,
                        option.GetShardCost(player.Level),
                        option.WinsCost,
                        rewardShards,
                        rewardWins,
                        cardsGranted,
                        skipTurnsAdded));

                    PublishEventDiceOutcome(
                        player,
                        optionIndex,
                        raw,
                        mod,
                        finalRoll,
                        summary);
                    break;
                }
                default:
                    throw new InvalidOperationException(
                        $"Event effect {option.Effect} is not handled.");
            }
        }

        private void PublishEventDiceOutcome(
            MatchPlayerState player,
            int optionIndex,
            int rawRoll,
            int appliedModifier,
            int finalRoll,
            string summary)
        {
            string eventId = CurrentEvent != null ? CurrentEvent.Definition.Id : string.Empty;
            Publish(new EventDiceOutcomeEvent(
                player.Id,
                eventId,
                optionIndex,
                rawRoll,
                appliedModifier,
                finalRoll,
                summary));
        }

        private bool TryUpgradeCardInPlace(MatchPlayerState player, CardInstance card, string source)
        {
            if (player == null || card == null || !card.TryUpgrade())
            {
                return false;
            }

            Publish(new CardUpgradedEvent(
                player.Id,
                card.Uid,
                card.Definition.BaseId,
                card.Definition.Id,
                source));
            return true;
        }

        private void GrantRandomEventCards(MatchPlayerState player, MatchEventOption option)
        {
            List<CardDefinition> pool = cardCatalog.All
                .Where(
                    definition =>
                        definition.SlotSize == option.SlotSize &&
                        !IsPoolExcluded(definition))
                .ToList();
            if (pool.Count == 0)
            {
                return;
            }

            Shuffle(pool, eventRandom);
            for (int i = 0; i < option.Count; i++)
            {
                // 池子比要的少时允许重复，保证「3 张 1c」的承诺一定能兑现。
                GrantEventCard(player, pool[i % pool.Count].Id);
            }
        }

        private void GrantEventCard(MatchPlayerState player, string cardId)
        {
            AcquireOrUpgrade(
                player,
                cardCatalog.Get(cardId),
                "Event",
                "The event reward does not fit in the player's Bag.");
        }

        /// <summary>该玩家回合开始：生产线等棋盘层回合开始被动。</summary>
        private void ApplyTurnStartEconomy(MatchPlayerState player)
        {
            List<CardInstance> producers = player.OwnedCards
                .Where(card => string.Equals(
                    card.Definition.BaseId,
                    BoardCardEconomy.ProductionLineId,
                    StringComparison.Ordinal))
                .ToList();
            if (producers.Count == 0)
            {
                return;
            }

            List<CardDefinition> pool = cardCatalog.All
                .Where(definition => definition.SlotSize == 1 && !IsPoolExcluded(definition))
                .ToList();
            if (pool.Count == 0)
            {
                return;
            }

            foreach (CardInstance producer in producers)
            {
                int valueBonus = producer.IsUpgraded ? 2 : 1;
                CardDefinition picked = pool[rewardRandom.NextInt(pool.Count)];
                CardInstance acquired = AcquireOrUpgrade(
                    player,
                    picked,
                    "ProductionLine",
                    null,
                    required: false,
                    sourceCardUid: producer.Uid);
                if (acquired != null && valueBonus > 0)
                {
                    acquired.ModifyValue(valueBonus);
                }
            }
        }

        /// <summary>该玩家回合结束：结算只属于该玩家的棋盘成长、存钱罐、黑市与产牌。</summary>
        private void ApplyTurnEndEconomy(MatchPlayerState player)
        {
            List<CardDefinition> producedCards = BoardCardEconomy.OnTurnEnded(player);

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(
                        owned.Definition.BaseId,
                        BoardCardEconomy.PiggyBankId,
                        StringComparison.Ordinal) &&
                    owned.Value < CardInstance.MaxValue &&
                    player.Shards >= 1)
                {
                    AddShards(player, -1);
                    owned.ModifyValue(1);
                }
            }

            List<int> blackMarketUids = player.OwnedCards
                .Where(card => string.Equals(
                    card.Definition.BaseId,
                    BoardCardEconomy.BlackMarketId,
                    StringComparison.Ordinal))
                .Select(card => card.Uid)
                .ToList();
            for (int index = 0; index < blackMarketUids.Count; index++)
            {
                int sourceUid = blackMarketUids[index];
                if (player.FindCard(sourceUid) == null)
                {
                    continue;
                }

                // 排除触发者自身，避免「日内瓦自由港」放在预备栏最左侧时在回合末把自己删掉。
                CardInstance leftmost = BoardCardEconomy.LeftmostBagCard(player, excludeUid: sourceUid);
                if (leftmost == null || !player.TryConsumeCard(leftmost.Uid, out CardInstance removed))
                {
                    continue;
                }

                player.RecordDeletedCardThisRound(removed.Definition.Id);
                AddShards(player, removed.Definition.SlotSize * 2);
                Publish(new CardConsumedEvent(
                    player.Id,
                    removed.Uid,
                    removed.Definition.Id,
                    "BlackMarket"));
            }

            List<int> purifierUids = player.OwnedCards
                .Where(card => string.Equals(
                    card.Definition.BaseId,
                    BoardCardEconomy.SnowPurifierId,
                    StringComparison.Ordinal))
                .Select(card => card.Uid)
                .ToList();
            for (int index = 0; index < producedCards.Count; index++)
            {
                int purifierUid = index < purifierUids.Count ? purifierUids[index] : -1;
                AcquireOrUpgrade(
                    player,
                    producedCards[index],
                    "Purifier",
                    null,
                    required: false,
                    sourceCardUid: purifierUid);
            }
        }

        /// <summary>开战前结算粉碎机：吃掉背包最左侧的废料，永久 +1 颗骰子。</summary>
        private void PrepareShredders(MatchPlayerState player)
        {
            if (player == null)
            {
                return;
            }

            foreach (CardInstance consumed in BoardCardEconomy.PrepareBattleDice(player))
            {
                player.RecordDeletedCardThisRound(consumed.Definition.Id);
                Publish(
                    new CardConsumedEvent(
                        player.Id,
                        consumed.Uid,
                        consumed.Definition.Id,
                        "Shredder"));
            }
        }

        /// <summary>
        /// 统一的「获得一张牌」入口：手里已有同名牌就融合升级（CJ-5.11），否则加进背包。
        /// 升级时不会消耗 <see cref="nextCardUid"/>，也不产生第二张牌。
        /// </summary>
        internal CardInstance AcquireOrUpgrade(
            MatchPlayerState player,
            CardDefinition definition,
            string source,
            string failureMessage,
            bool required = true,
            bool equipIfPossible = true,
            int sourceCardUid = -1)
        {
            return AcquireOrUpgradeWithResult(
                    player,
                    definition,
                    source,
                    failureMessage,
                    required,
                    equipIfPossible,
                    sourceCardUid)
                .Card;
        }

        private CardAcquisition AcquireOrUpgradeWithResult(
            MatchPlayerState player,
            CardDefinition definition,
            string source,
            string failureMessage,
            bool required = true,
            bool equipIfPossible = true,
            int sourceCardUid = -1)
        {
            CardAcquisition acquisition = player.AcquireCard(
                definition,
                nextCardUid,
                equipIfPossible: equipIfPossible);
            if (!acquisition.Succeeded)
            {
                if (!required)
                {
                    return CardAcquisition.Failed();
                }

                throw new InvalidOperationException(failureMessage);
            }

            if (acquisition.Kind == CardAcquisitionKind.Upgraded)
            {
                Publish(
                    new CardUpgradedEvent(
                        player.Id,
                        acquisition.Card.Uid,
                        definition.BaseId,
                        acquisition.Card.Definition.Id,
                        source,
                        sourceCardUid));
                return acquisition;
            }

            nextCardUid = Math.Max(nextCardUid + 1, acquisition.Card.Uid + 1);
            Publish(
                new CardAddedEvent(
                    player.Id,
                    acquisition.Card.Uid,
                    acquisition.Card.Definition.Id,
                    source,
                    sourceCardUid));
            return acquisition;
        }

        private void FinishEvent(MatchPlayerState player, int optionIndex, int shardCost)
        {
            string eventId = CurrentEvent != null ? CurrentEvent.Definition.Id : string.Empty;
            CurrentEvent = null;
            pendingEventOptionIndex = -1;
            pendingEventShardCost = 0;
            Publish(new EventResolvedEvent(player.Id, eventId, optionIndex, shardCost));
            if (developerEventActive)
            {
                developerEventActive = false;
                State.Phase = developerEventReturnPhase;
                return;
            }

            EndCurrentTurn();
        }

        private void BuyShopOffer(MatchPlayerState player, int offerIndex)
        {
            if (offerIndex < 0 || offerIndex >= CurrentShop.Offers.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(offerIndex));
            }

            ShopOffer offer = CurrentShop.Offers[offerIndex];
            if (!offer.IsAvailable)
            {
                throw new InvalidOperationException("That shop offer was already purchased.");
            }

            if (player.Shards < offer.Price)
            {
                throw new InvalidOperationException("Not enough Shards.");
            }

            CardAcquisition acquisition = AcquireOrUpgradeWithResult(
                player,
                offer.Definition,
                "Shop",
                "The card does not fit in the player's Bag.",
                equipIfPossible: true);
            AddShards(player, -offer.Price);
            offer.IsAvailable = false;
            if (offer.Price > 0)
            {
                int excludeUid = acquisition.Kind == CardAcquisitionKind.Added
                    ? acquisition.Card.Uid
                    : -1;
                BoardCardEconomy.OnShopSpent(player, offer.Price, excludeUid);
            }
        }

        private void RerollShop(MatchPlayerState player)
        {
            if (CurrentShop.RemainingRerolls <= 0)
            {
                throw new InvalidOperationException(
                    "This shop visit has already been rerolled.");
            }

            if (player.Shards < ShopRerollCost)
            {
                throw new InvalidOperationException("Not enough Shards to reroll.");
            }

            AddShards(player, -ShopRerollCost);
            BoardCardEconomy.OnShopSpent(player, ShopRerollCost);
            CurrentShop.ReplaceOffers(CreateShopOffers(player));
            CurrentShop.RemainingRerolls = Math.Max(0, CurrentShop.RemainingRerolls - 1);
        }

        private IReadOnlyList<ShopOffer> CreateShopOffers(MatchPlayerState player)
        {
            List<ShopOffer> offers = CreateRandomDefinitions(ShopOfferCount, shopRandom)
                .Select(definition => new ShopOffer(
                    definition,
                    GetShopPrice(definition.SlotSize)))
                .ToList();
            if (player != null && offers.Count > 0)
            {
                foreach (int discount in BoardCardEconomy.ShopDiscounts(player))
                {
                    int targetIndex = shopRandom.NextInt(offers.Count);
                    offers[targetIndex].Price = Math.Max(0, offers[targetIndex].Price - discount);
                }
            }

            return offers.ToArray();
        }

        private IReadOnlyList<CardDefinition> CreateRandomDefinitions(
            int count,
            Pcg32 source)
        {
            List<CardDefinition> pool = cardCatalog.All.ToList();
            pool.RemoveAll(IsPoolExcluded);
            Shuffle(pool, source);
            return pool.Take(Math.Min(count, pool.Count)).ToArray();
        }

        private static bool IsPoolExcluded(CardDefinition definition)
        {
            return definition.HasTag(CardTag.Event) ||
                   MatchEventCatalog.IsEventOnlyCard(definition.Id) ||
                   definition.IsTokenOnly;
        }

        /// <summary>Fisher-Yates，随机源由调用方给，互不干扰。</summary>
        private static void Shuffle<T>(IList<T> items, Pcg32 source)
        {
            for (int index = items.Count - 1; index > 0; index--)
            {
                int swapIndex = source.NextInt(index + 1);
                T temporary = items[index];
                items[index] = items[swapIndex];
                items[swapIndex] = temporary;
            }
        }

        private static int GetShopPrice(int slotSize)
        {
            switch (slotSize)
            {
                case 1:
                    return 2;
                case 2:
                    return 4;
                case 3:
                    return 8;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slotSize));
            }
        }

        private List<MatchPlayerState> FindPlayerEncounterDefenders(int attackerId, int arrivalNode)
        {
            return State.Players
                .Where(player => player.Id != attackerId &&
                                 player.CurrentNode == arrivalNode)
                .OrderBy(player => player.Id)
                .ToList();
        }

        private void RefreshPendingCombatInfo()
        {
            if (pendingCombat == null)
            {
                CurrentPendingCombat = null;
                return;
            }

            if (pendingCombat.HasPendingPvp)
            {
                MatchPlayerState defender = State.Players[pendingCombat.PvpDefenderId];
                CurrentPendingCombat = new PendingCombatInfo(
                    pendingCombat.AttackerId,
                    defender.Id,
                    $"玩家 {defender.Id + 1}",
                    defender.Level,
                    BattleConfig.GetMaxHealth(defender.Level),
                    isBoss: false,
                    defender.BattleSlots.ToArray(),
                    remainingPvpCount: pendingCombat.PvpDefenderIds.Count,
                    readyPlayerIds: pendingCombat.ReadyPlayerIds);
                return;
            }

            if (pendingCombat.HasPendingMonster && pendingCombat.Monster != null)
            {
                bool isEndgameAnomaly =
                    pendingCombat.HasPendingEndgame || pendingCombat.Monster.IsEndgameAnomaly;
                string title = isEndgameAnomaly
                    ? pendingCombat.Monster.DisplayName
                    : (pendingCombat.MonsterBoss
                        ? $"首领 · {pendingCombat.Monster.DisplayName}"
                        : pendingCombat.Monster.DisplayName);
                CurrentPendingCombat = new PendingCombatInfo(
                    pendingCombat.AttackerId,
                    -1,
                    title,
                    pendingCombat.Monster.LoadoutLevel,
                    pendingCombat.Monster.MaxHealth,
                    pendingCombat.MonsterBoss,
                    CardSlotRules.Unpack(pendingCombat.MonsterCards).ToArray(),
                    isUnknownHealth: false,
                    isEndgameAnomaly: isEndgameAnomaly,
                    opponentInitialShield: pendingCombat.Monster.InitialShield,
                    readyPlayerIds: pendingCombat.ReadyPlayerIds);
                return;
            }

            CurrentPendingCombat = null;
        }

        private void HandleCombatPrepReady(CombatPrepReadyCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (State.Phase != MatchPhase.AwaitCombatPrep || pendingCombat == null)
            {
                throw new InvalidOperationException(
                    $"CombatPrepReadyCommand is invalid during phase {State.Phase}.");
            }

            int playerId = command.PlayerId;
            if (playerId < 0 || playerId >= State.Players.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(command.PlayerId));
            }

            bool isAttacker = playerId == pendingCombat.AttackerId;
            bool isCurrentDefender = pendingCombat.HasPendingPvp &&
                                     playerId == pendingCombat.PvpDefenderId;
            bool isPveAttacker = !pendingCombat.HasPendingPvp &&
                                 pendingCombat.HasPendingMonster &&
                                 isAttacker;
            if (!isAttacker && !isCurrentDefender && !isPveAttacker)
            {
                throw new InvalidOperationException(
                    "Only the current combat participants can mark themselves ready.");
            }

            if (pendingCombat.ReadyPlayerIds.Add(playerId))
            {
                RefreshPendingCombatInfo();
            }
        }

        private void HandleResolvePendingCombat(ResolvePendingCombatCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitCombatPrep || pendingCombat == null)
            {
                throw new InvalidOperationException(
                    $"ResolvePendingCombatCommand is invalid during phase {State.Phase}.");
            }

            PendingCombatState pending = pendingCombat;
            MatchPlayerState attacker = State.CurrentPlayer;
            MapNode arrival = graph.GetNode(pending.ArrivalNodeId);

            if (pending.HasPendingPvp)
            {
                MatchPlayerState defender = State.Players[pending.PvpDefenderId];
                pending.PvpDefenderIds.RemoveAt(0);
                ResolvePlayerEncounterWithDefender(attacker, defender);

                if (pending.HasPendingPvp || pending.HasPendingMonster)
                {
                    // 下一场战斗（下一个防守者或随后的 PvE）重新等待参战方 Ready。
                    pending.ReadyPlayerIds.Clear();
                    RefreshPendingCombatInfo();
                    State.Phase = MatchPhase.AwaitCombatPrep;
                    return;
                }
            }
            else if (pending.HasPendingMonster)
            {
                pending.HasPendingMonster = false;
                if (pending.HasPendingEndgame)
                {
                    pending.HasPendingEndgame = false;
                    ResolveEndgameEncounter(
                        attacker,
                        arrival,
                        pending.Monster,
                        pending.MonsterCards);
                }
                else
                {
                    ResolvePreparedMonster(
                        attacker,
                        arrival,
                        pending.Monster,
                        pending.MonsterCards,
                        pending.MonsterBoss);
                }
            }

            bool skipNormalArrival = State.IsEndgameActive || State.Phase == MatchPhase.Finished;
            pendingCombat = null;
            CurrentPendingCombat = null;

            // 战斗本身不拥有后续阶段。回到格子效果前先退出战斗预备态，
            // 否则没有后续战斗的普通地块会让回合永远停在 AwaitCombatPrep。
            if (State.Phase == MatchPhase.AwaitCombatPrep)
            {
                State.Phase = MatchPhase.AwaitMove;
            }

            if (!skipNormalArrival &&
                arrival.TileType != TileType.Monster &&
                arrival.TileType != TileType.Boss)
            {
                int resolvedArrivalNode = arrival.Id;
                bool warpedAfterCombat = TryWarpPlayer(
                    attacker,
                    ref resolvedArrivalNode,
                    ref arrival);
                ResolveArrivalEffect(
                    attacker,
                    arrival,
                    isWarpDestination: warpedAfterCombat,
                    pending.UpgradeChoice,
                    pending.DeferHomeUpgrade,
                    skipArrivalTraps: !warpedAfterCombat && pending.ArrivalTrapsResolved);
            }

            if (State.Phase != MatchPhase.AwaitNorma &&
                State.Phase != MatchPhase.AwaitReward &&
                State.Phase != MatchPhase.AwaitShop &&
                State.Phase != MatchPhase.AwaitEvent &&
                State.Phase != MatchPhase.AwaitHomeUpgrade &&
                State.Phase != MatchPhase.AwaitCombatPrep &&
                State.Phase != MatchPhase.Finished)
            {
                EndCurrentTurn();
            }
        }

        private void ResolvePlayerEncounterWithDefender(
            MatchPlayerState attacker,
            MatchPlayerState defender)
        {
            if (attacker == null || defender == null)
            {
                return;
            }

            CombatResult result = RunCombat(
                attacker,
                defender,
                attacker.Level,
                defender.Level);
            CombatSettlement settlement = BuildPvpSettlement(attacker, defender, result);
            Publish(new CombatResolvedEvent(attacker.Id, defender.Id, result, settlement));

            if (result.IsDraw)
            {
                ApplyBioVirusAfterBattle(attacker, defender);
                return;
            }

            MatchPlayerState winner = result.WinnerPlayerId == attacker.Id
                ? attacker
                : defender;
            MatchPlayerState loser = winner == attacker ? defender : attacker;
            bool killTime = State.IsKillTimeActive;
            int winDelta = killTime ? 2 : 1;
            AddWins(winner, winDelta);
            AddWins(loser, -winDelta);
            if (killTime)
            {
                int steal = Math.Min(loser.Shards, loser.Level * 5);
                AddShards(loser, -steal);
                AddShards(winner, steal);
            }

            ApplyBioVirusAfterBattle(attacker, defender);
        }

        private void ResolveMonster(
            MatchPlayerState player,
            MapNode arrival,
            bool boss)
        {
            MonsterDefinition monster = MonsterRoster.Pick(
                State.MonsterPhase,
                monsterRandom);
            List<CardInstance> enemyCards = CreateEnemyDeck(
                monster,
                5000 + arrival.Id * 10);
            ResolvePreparedMonster(player, arrival, monster, enemyCards, boss);
        }

        private void ResolvePreparedMonster(
            MatchPlayerState player,
            MapNode arrival,
            MonsterDefinition monster,
            List<CardInstance> enemyCards,
            bool boss)
        {
            int enemyId = 1000 + arrival.Id;

            CombatResult result = RunCombat(
                player,
                enemyId,
                player.Level,
                monster.LoadoutLevel,
                enemyCards,
                rightPlayer: null,
                rightMaxHealth: monster.MaxHealth,
                rightDisplayName: monster.DisplayName);
            CombatSettlement settlement = BuildPveSettlement(player, arrival, result, boss);
            Publish(new CombatResolvedEvent(player.Id, enemyId, result, settlement));

            if (result.WinnerPlayerId == player.Id)
            {
                if (!boss)
                {
                    State.TakeMonsterPool(arrival.Id);
                }

                AddShards(player, settlement.PoolReward);
                AddWins(player, boss ? 3 : 1);
            }

            ApplyBioVirusAfterBattle(player);
        }

        private void ResolveEndgameEncounter(
            MatchPlayerState player,
            MapNode arrival,
            MonsterDefinition monster,
            List<CardInstance> enemyCards)
        {
            MonsterDefinition anomaly = monster ?? MonsterRoster.EndgameAnomaly;
            IReadOnlyList<CardInstance> cards = enemyCards ?? (IReadOnlyList<CardInstance>)Array.Empty<CardInstance>();
            int enemyId = 1000 + arrival.Id;

            CombatResult result = RunCombat(
                player,
                enemyId,
                player.Level,
                anomaly.LoadoutLevel,
                cards,
                rightPlayer: null,
                rightMaxHealth: anomaly.MaxHealth,
                rightDisplayName: anomaly.DisplayName,
                rightIsUnknownHealth: false,
                rightInitialShield: anomaly.InitialShield,
                rightIsEndgameAnomaly: true);
            CombatSettlement settlement = BuildEndgameSettlement(player, enemyId, result);
            Publish(new CombatResolvedEvent(player.Id, enemyId, result, settlement));

            State.WinnerPlayerId = player.Id;
            State.Phase = MatchPhase.Finished;
            Publish(new MatchFinishedEvent(player.Id));
        }

        private CombatSettlement BuildPvpSettlement(
            MatchPlayerState attacker,
            MatchPlayerState defender,
            CombatResult result)
        {
            bool killTime = State.IsKillTimeActive;
            int winDelta = killTime ? 2 : 1;
            int attackerWins = 0;
            int defenderWins = 0;
            int steal = 0;
            int attackerShards = result.LeftShardsGained;
            int defenderShards = result.RightShardsGained;

            if (!result.IsDraw)
            {
                MatchPlayerState winner = result.WinnerPlayerId == attacker.Id
                    ? attacker
                    : defender;
                MatchPlayerState loser = winner == attacker ? defender : attacker;
                int loserWins = -Math.Min(winDelta, loser.Wins);
                if (winner == attacker)
                {
                    attackerWins = winDelta;
                    defenderWins = loserWins;
                }
                else
                {
                    defenderWins = winDelta;
                    attackerWins = loserWins;
                }

                if (killTime)
                {
                    steal = Math.Min(loser.Shards, loser.Level * 5);
                    if (winner == attacker)
                    {
                        attackerShards += steal;
                        defenderShards -= steal;
                    }
                    else
                    {
                        defenderShards += steal;
                        attackerShards -= steal;
                    }
                }
            }

            return new CombatSettlement(
                attacker.Id,
                defender.Id,
                result.WinnerPlayerId,
                result.IsDraw,
                isPvp: true,
                isBoss: false,
                isKillTime: killTime,
                isEndgame: false,
                poolReward: 0,
                killTimeSteal: steal,
                biovirusTransformCount: CountBiovirusTransforms(attacker, defender),
                opponentName: defender.Name,
                endSecond: result.EndSecond,
                endgameDamage: 0,
                attacker: new CombatSideSettlement(
                    attackerShards,
                    attackerWins,
                    result.LeftShardsGained,
                    SumCardValueGains(result.LeftCardValueGains),
                    result.LeftNonCombatRollBonusCharges),
                defender: new CombatSideSettlement(
                    defenderShards,
                    defenderWins,
                    result.RightShardsGained,
                    SumCardValueGains(result.RightCardValueGains),
                    result.RightNonCombatRollBonusCharges));
        }

        private CombatSettlement BuildPveSettlement(
            MatchPlayerState player,
            MapNode arrival,
            CombatResult result,
            bool boss)
        {
            bool won = result.WinnerPlayerId == player.Id;
            int poolReward = won ? State.GetMonsterPool(arrival.Id) : 0;
            int winsDelta = won ? (boss ? 3 : 1) : 0;

            return new CombatSettlement(
                player.Id,
                1000 + arrival.Id,
                result.WinnerPlayerId,
                result.IsDraw,
                isPvp: false,
                isBoss: boss,
                isKillTime: false,
                isEndgame: false,
                poolReward: poolReward,
                killTimeSteal: 0,
                biovirusTransformCount: CountBiovirusTransforms(player),
                opponentName: result.RightDisplayName,
                endSecond: result.EndSecond,
                endgameDamage: 0,
                attacker: new CombatSideSettlement(
                    result.LeftShardsGained + poolReward,
                    winsDelta,
                    result.LeftShardsGained,
                    SumCardValueGains(result.LeftCardValueGains),
                    result.LeftNonCombatRollBonusCharges),
                defender: new CombatSideSettlement(0, 0, 0, 0, 0));
        }

        private CombatSettlement BuildEndgameSettlement(
            MatchPlayerState player,
            int enemyId,
            CombatResult result)
        {
            return new CombatSettlement(
                player.Id,
                enemyId,
                player.Id,
                isDraw: false,
                isPvp: false,
                isBoss: false,
                isKillTime: false,
                isEndgame: true,
                poolReward: 0,
                killTimeSteal: 0,
                biovirusTransformCount: 0,
                opponentName: "???",
                endSecond: result.EndSecond,
                endgameDamage: result.RightDamageTaken,
                attacker: new CombatSideSettlement(
                    result.LeftShardsGained,
                    0,
                    result.LeftShardsGained,
                    SumCardValueGains(result.LeftCardValueGains),
                    result.LeftNonCombatRollBonusCharges),
                defender: new CombatSideSettlement(0, 0, 0, 0, 0));
        }

        private static int SumCardValueGains(
            IReadOnlyDictionary<int, int> gains)
        {
            if (gains == null || gains.Count == 0)
            {
                return 0;
            }

            int total = 0;
            foreach (KeyValuePair<int, int> pair in gains)
            {
                total += pair.Value;
            }

            return total;
        }

        /// <summary>
        /// 预测本场战斗后瘟疫表征会转化几张牌，用于结算摘要；实际转化仍由
        /// ApplyBioVirusAfterBattle 执行。逻辑与它保持一致：每个持有瘟疫表征的参战者，
        /// 对每个参战者各找一张非瘟疫表征的 1c 背包牌。
        /// </summary>
        private static int CountBiovirusTransforms(
            params MatchPlayerState[] participants)
        {
            if (participants == null || participants.Length == 0)
            {
                return 0;
            }

            int count = 0;
            HashSet<int> handledOwners = new HashSet<int>();
            HashSet<int> transformedUids = new HashSet<int>();
            foreach (MatchPlayerState owner in participants)
            {
                if (owner == null || !handledOwners.Add(owner.Id))
                {
                    continue;
                }

                bool ownsBiovirus = owner.OwnedCards.Any(card =>
                    string.Equals(
                        card.Definition.BaseId,
                        MatchEventCatalog.BiovirusCardId,
                        StringComparison.Ordinal));
                if (!ownsBiovirus)
                {
                    continue;
                }

                foreach (MatchPlayerState target in participants)
                {
                    if (target == null)
                    {
                        continue;
                    }

                    CardInstance candidate = target.BagCards.FirstOrDefault(card =>
                        card.Definition.SlotSize == 1 &&
                        !string.Equals(
                            card.Definition.BaseId,
                            MatchEventCatalog.BiovirusCardId,
                            StringComparison.Ordinal) &&
                        !transformedUids.Contains(card.Uid));
                    if (candidate == null)
                    {
                        continue;
                    }

                    transformedUids.Add(candidate.Uid);
                    count++;
                }
            }

            return count;
        }

        private void ApplyBioVirusAfterBattle(params MatchPlayerState[] participants)
        {
            if (participants == null || participants.Length == 0)
            {
                return;
            }

            // 先快照本场结算前就持有瘟疫表征的参与者，防止先被感染的防守方在同一循环里立即反向二次传染。
            List<MatchPlayerState> biovirusOwners = new List<MatchPlayerState>();
            HashSet<int> handledOwners = new HashSet<int>();
            foreach (MatchPlayerState owner in participants)
            {
                if (owner == null || !handledOwners.Add(owner.Id))
                {
                    continue;
                }

                bool ownsBiovirus = owner.OwnedCards.Any(card =>
                    string.Equals(
                        card.Definition.BaseId,
                        MatchEventCatalog.BiovirusCardId,
                        StringComparison.Ordinal));
                if (ownsBiovirus)
                {
                    biovirusOwners.Add(owner);
                }
            }

            foreach (MatchPlayerState _ in biovirusOwners)
            {
                foreach (MatchPlayerState target in participants)
                {
                    if (target == null)
                    {
                        continue;
                    }

                    CardInstance candidate = target.BagCards.FirstOrDefault(card =>
                        card.Definition.SlotSize == 1 &&
                        !string.Equals(
                            card.Definition.BaseId,
                            MatchEventCatalog.BiovirusCardId,
                            StringComparison.Ordinal));
                    if (candidate == null)
                    {
                        continue;
                    }

                    string fromId = candidate.Definition.Id;
                    if (!target.TryTransformBagCard(
                            candidate.Uid,
                            cardCatalog.Get(MatchEventCatalog.BiovirusCardId)))
                    {
                        continue;
                    }

                    Publish(new CardTransformedEvent(
                        target.Id,
                        candidate.Uid,
                        fromId,
                        MatchEventCatalog.BiovirusCardId,
                        "Biovirus"));
                }
            }
        }

        private CombatResult RunCombat(
            MatchPlayerState left,
            MatchPlayerState right,
            int leftLevel,
            int rightLevel)
        {
            return RunCombat(
                left,
                right.Id,
                leftLevel,
                rightLevel,
                right.BattleCards,
                right);
        }

        private CombatResult RunCombat(
            MatchPlayerState left,
            int rightPlayerId,
            int leftLevel,
            int rightLevel,
            IEnumerable<CardInstance> rightCards,
            MatchPlayerState rightPlayer = null,
            int? rightMaxHealth = null,
            string rightDisplayName = null,
            bool rightIsUnknownHealth = false,
            int rightInitialShield = 0,
            bool rightIsEndgameAnomaly = false)
        {
            PrepareShredders(left);
            PrepareShredders(rightPlayer);

            CombatantSnapshot leftSnapshot = new CombatantSnapshot(
                left.Id,
                leftLevel,
                EffectiveBattleSlots(left),
                null,
                ToCombatBonus(left.CombinedBattleModifier()),
                left.Name,
                left.Wins,
                left.Shards,
                BoardCardEconomy.BagTagCount(left, CardTag.Mascot),
                ownedTotalCardValue: BoardCardEconomy.OwnedTotalCardValue(left),
                deletedCardIdsThisRound: left.DeletedCardIdsThisRound);
            CombatantSnapshot rightSnapshot = rightPlayer != null
                ? new CombatantSnapshot(
                    rightPlayerId,
                    rightLevel,
                    EffectiveBattleSlots(rightPlayer),
                    null,
                    ToCombatBonus(rightPlayer.CombinedBattleModifier()),
                    rightPlayer.Name,
                    rightPlayer.Wins,
                    rightPlayer.Shards,
                    BoardCardEconomy.BagTagCount(rightPlayer, CardTag.Mascot),
                    ownedTotalCardValue: BoardCardEconomy.OwnedTotalCardValue(rightPlayer),
                    deletedCardIdsThisRound: rightPlayer.DeletedCardIdsThisRound)
                : new CombatantSnapshot(
                    rightPlayerId,
                    rightLevel,
                    rightCards,
                    rightMaxHealth,
                    null,
                    rightDisplayName,
                    isUnknownHealth: rightIsUnknownHealth,
                    initialShield: rightInitialShield,
                    isEndgameAnomaly: rightIsEndgameAnomaly);
            BattleSnapshot battle = new BattleSnapshot(
                leftSnapshot,
                rightSnapshot);
            CombatSimulation simulation = new CombatSimulation(
                battle,
                NextCombatSeed());
            CombatResult result = simulation.RunToCompletion();
            LastCombatResult = result;

            ApplyCombatCardValueGains(left, result.LeftCardValueGains);
            ApplyCombatCardValueGains(rightPlayer, result.RightCardValueGains);
            ApplyCombatDestroyedCards(left, result.LeftDestroyedCardUids);
            ApplyCombatDestroyedCards(rightPlayer, result.RightDestroyedCardUids);
            ApplyCombatRecalledCards(left, result.LeftRecalledCardIds);
            ApplyCombatRecalledCards(rightPlayer, result.RightRecalledCardIds);

            if (result.LeftShardsGained > 0)
            {
                AddShards(left, result.LeftShardsGained);
            }

            if (rightPlayer != null && result.RightShardsGained > 0)
            {
                AddShards(rightPlayer, result.RightShardsGained);
            }

            if (result.LeftNonCombatRollBonusCharges > 0)
            {
                left.AddNonCombatRollBonusCharges(result.LeftNonCombatRollBonusCharges);
            }

            if (rightPlayer != null && result.RightNonCombatRollBonusCharges > 0)
            {
                rightPlayer.AddNonCombatRollBonusCharges(result.RightNonCombatRollBonusCharges);
            }

            // 事件增益按「场」计数（R-EVT-003）：打完就从两边各消耗一场。
            left.ConsumeBattleModifiers();
            rightPlayer?.ConsumeBattleModifiers();
            return result;
        }

        private static void ApplyCombatCardValueGains(
            MatchPlayerState player,
            IReadOnlyDictionary<int, int> gains)
        {
            if (player == null || gains == null || gains.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<int, int> pair in gains)
            {
                if (pair.Value != 0)
                {
                    player.FindCard(pair.Key)?.ModifyValue(pair.Value);
                }
            }
        }

        private void ApplyCombatDestroyedCards(
            MatchPlayerState player,
            IReadOnlyList<int> destroyedUids)
        {
            if (player == null || destroyedUids == null || destroyedUids.Count == 0)
            {
                return;
            }

            for (int index = 0; index < destroyedUids.Count; index++)
            {
                if (player.TryConsumeCard(destroyedUids[index], out CardInstance removed))
                {
                    player.RecordDeletedCardThisRound(removed.Definition.Id);
                    Publish(new CardConsumedEvent(
                        player.Id,
                        removed.Uid,
                        removed.Definition.Id,
                        "CombatDelete"));
                }
            }
        }

        private void ApplyCombatRecalledCards(
            MatchPlayerState player,
            IReadOnlyList<string> recalledCardIds)
        {
            if (player == null || recalledCardIds == null || recalledCardIds.Count == 0)
            {
                return;
            }

            int recallSourceUid = -1;
            foreach (CardInstance owned in player.BattleCards)
            {
                if (owned.Definition != null &&
                    owned.Definition.ActiveEffects != null &&
                    owned.Definition.ActiveEffects.Any(e => e.Operation == EffectOp.RepairCard))
                {
                    recallSourceUid = owned.Uid;
                    break;
                }
            }

            for (int index = 0; index < recalledCardIds.Count; index++)
            {
                string cardId = recalledCardIds[index];
                if (string.IsNullOrEmpty(cardId) ||
                    !cardCatalog.TryGet(cardId, out CardDefinition definition) ||
                    !player.DeletedCardIdsThisRound.Contains(cardId))
                {
                    continue;
                }

                // 先确认空间或融合能够成功获取，再消费本轮删除记录，避免满栏时永久吞掉召回机会。
                CardInstance acquired = AcquireOrUpgrade(
                    player,
                    definition,
                    "SuperRepair",
                    failureMessage: null,
                    required: false,
                    sourceCardUid: recallSourceUid);
                if (acquired != null)
                {
                    player.TryConsumeDeletedCardThisRound(cardId);
                }
            }
        }

        private static IReadOnlyList<CardSlot> EffectiveBattleSlots(MatchPlayerState player)
        {
            return player.BattleSlots
                .Select(slot => new CardSlot(
                    slot.Column,
                    slot.Card.CloneForRuntime(
                        BoardCardEconomy.RecyclerBonus(player, slot.Card))))
                .ToArray();
        }

        private static CombatBonus ToCombatBonus(BattleModifier modifier)
        {
            return new CombatBonus(
                modifier.ShieldPercent,
                modifier.DamageBonus,
                modifier.BlockBonus,
                modifier.HealBonus,
                modifier.PoisonBonus,
                modifier.BurnBonus,
                modifier.RegenerationBonus);
        }

        private ulong NextCombatSeed()
        {
            ulong high = combatRandom.NextUInt32();
            ulong low = combatRandom.NextUInt32();
            return (high << 32) | low;
        }

        /// <summary>
        /// R-TILE-008：目标从全图其他所有传送格中随机取，排除当前格。
        /// 只有 1 个传送格时不传送（地图校验要求至少 2 个）。
        /// </summary>
        private bool TryWarpPlayer(
            MatchPlayerState player,
            ref int arrivalNode,
            ref MapNode arrival)
        {
            if (State.IsEndgameActive || arrival.TileType != TileType.Warp)
            {
                return false;
            }

            int warpTarget = SelectWarpTarget(arrivalNode);
            if (warpTarget == arrivalNode)
            {
                return false;
            }

            Publish(
                new PlayerTeleportedEvent(
                    player.Id,
                    arrivalNode,
                    warpTarget));
            player.CurrentNode = warpTarget;
            player.LastArrivalNode = graph.NormalArrivalNode(warpTarget);
            arrivalNode = warpTarget;
            arrival = graph.GetNode(arrivalNode);
            return true;
        }

        private int SelectWarpTarget(int sourceNodeId)
        {
            int[] candidates = graph.Nodes
                .Where(node => node.TileType == TileType.Warp)
                .Select(node => node.Id)
                .Where(nodeId => nodeId != sourceNodeId)
                .OrderBy(nodeId => nodeId)
                .ToArray();

            return candidates.Length == 0
                ? sourceNodeId
                : candidates[random.NextInt(candidates.Length)];
        }

        private int SelectRandomEventTeleport(MatchPlayerState player)
        {
            int[] candidates = graph.Nodes
                .Select(node => node.Id)
                .Where(nodeId => nodeId != player.CurrentNode)
                .OrderBy(nodeId => nodeId)
                .ToArray();
            return candidates.Length == 0
                ? player.CurrentNode
                : candidates[eventRandom.NextInt(candidates.Length)];
        }

        private void TeleportFromEvent(MatchPlayerState player, int targetNodeId)
        {
            int fromNodeId = player.CurrentNode;
            if (targetNodeId == fromNodeId)
            {
                return;
            }

            Publish(new PlayerTeleportedEvent(
                player.Id,
                fromNodeId,
                targetNodeId,
                isEventTeleport: true));
            player.CurrentNode = targetNodeId;
            player.LastArrivalNode = graph.NormalArrivalNode(targetNodeId);
        }

        private void HandleHomeUpgrade(HomeUpgradeCommand command)
        {
            ValidateCurrentPlayer(command.PlayerId);
            if (State.Phase != MatchPhase.AwaitHomeUpgrade)
            {
                throw new InvalidOperationException(
                    $"HomeUpgradeCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState player = State.CurrentPlayer;
            if (command.Choice != HomeUpgradeChoice.Decline)
            {
                TryUpgrade(player, command.Choice);
            }

            if (State.Phase == MatchPhase.AwaitHomeUpgrade)
            {
                EndCurrentTurn();
            }
        }

        private void TryUpgrade(
            MatchPlayerState player,
            HomeUpgradeChoice choice = HomeUpgradeChoice.Auto)
        {
            if (player.Level >= 6 || choice == HomeUpgradeChoice.Decline)
            {
                return;
            }

            int requiredShards = NormaRules.GetThreshold(player.Level, NormaType.Shard);
            int requiredWins = NormaRules.GetThreshold(player.Level, NormaType.Wins);
            HomeUpgradeChoice resolvedChoice = ResolveUpgradeChoice(
                player,
                choice,
                requiredShards,
                requiredWins);
            if (resolvedChoice == HomeUpgradeChoice.Decline)
            {
                return;
            }

            if (resolvedChoice == HomeUpgradeChoice.SpendShards)
            {
                if (player.Shards < requiredShards)
                {
                    return;
                }
            }
            else if (resolvedChoice == HomeUpgradeChoice.SpendWins)
            {
                if (player.Wins < requiredWins)
                {
                    return;
                }
            }

            int previousLevel = player.Level;
            bool bossPhaseBefore = State.MonsterPhase == MonsterPhase.Late;
            player.Level++;
            player.ShiftBattleColumnsOnLevelUp(previousLevel);
            Publish(new PlayerLeveledUpEvent(player.Id, player.Level));

            if (!bossPhaseBefore && State.MonsterPhase == MonsterPhase.Late)
            {
                Publish(new BossEvolutionEvent(player.Id));
            }

            if (player.Level >= 6)
            {
                if (!State.IsEndgameActive)
                {
                    State.IsEndgameActive = true;
                    State.EndgameTriggerPlayerId = player.Id;
                    Publish(new EndgameTriggeredEvent(player.Id));
                }

                if (State.ImmediateEndgameBossOnFirstLevelSix && pendingCombat == null)
                {
                    pendingCombat = new PendingCombatState
                    {
                        AttackerId = player.Id,
                        ArrivalNodeId = player.CurrentNode,
                        PvpDefenderIds = new List<int>(),
                        HasPendingMonster = true,
                        HasPendingEndgame = true,
                        Monster = MonsterRoster.EndgameAnomaly,
                        MonsterCards = CreateEnemyDeck(
                            MonsterRoster.EndgameAnomaly,
                            5000 + player.CurrentNode * 10),
                        MonsterBoss = true,
                        UpgradeChoice = HomeUpgradeChoice.Decline,
                        DeferHomeUpgrade = false
                    };
                    RefreshPendingCombatInfo();
                    State.Phase = MatchPhase.AwaitCombatPrep;
                }

                return;
            }

            State.Phase = MatchPhase.AwaitNorma;
        }

        private static HomeUpgradeChoice ResolveUpgradeChoice(
            MatchPlayerState player,
            HomeUpgradeChoice requested,
            int requiredShards,
            int requiredWins)
        {
            bool hasShards = player.Shards >= requiredShards;
            bool hasWins = player.Wins >= requiredWins;

            // 第一次升级（Lv.1 → Lv.2）尚未指定路线：碎片（G）和胜场（P）任意一项达标即可升级。
            if (player.Level <= 1)
            {
                if (requested == HomeUpgradeChoice.SpendShards)
                {
                    return hasShards ? HomeUpgradeChoice.SpendShards : HomeUpgradeChoice.Decline;
                }

                if (requested == HomeUpgradeChoice.SpendWins)
                {
                    return hasWins ? HomeUpgradeChoice.SpendWins : HomeUpgradeChoice.Decline;
                }

                if (hasShards)
                {
                    return HomeUpgradeChoice.SpendShards;
                }

                return hasWins ? HomeUpgradeChoice.SpendWins : HomeUpgradeChoice.Decline;
            }

            // Lv.2 及之后严格按当前指定的 Norma 路线判定升级资格。
            if (player.Norma == NormaType.Shard)
            {
                if (requested == HomeUpgradeChoice.SpendWins)
                {
                    return HomeUpgradeChoice.Decline;
                }

                return hasShards ? HomeUpgradeChoice.SpendShards : HomeUpgradeChoice.Decline;
            }

            if (requested == HomeUpgradeChoice.SpendShards)
            {
                return HomeUpgradeChoice.Decline;
            }

            return hasWins ? HomeUpgradeChoice.SpendWins : HomeUpgradeChoice.Decline;
        }

        private void EndCurrentTurn()
        {
            MatchPlayerState endingPlayer = State.CurrentPlayer;
            Publish(new TurnEndedEvent(endingPlayer.Id, State.TurnNumber));
            ApplyTurnEndEconomy(endingPlayer);

            for (int guard = 0; guard < State.Players.Count * 4; guard++)
            {
                AdvanceSeatAndRound();
                if (State.CurrentPlayer.SkipTurns <= 0)
                {
                    break;
                }

                MatchPlayerState skipped = State.CurrentPlayer;
                skipped.SkipTurns--;
                Publish(new PlayerTurnSkippedEvent(skipped.Id, skipped.SkipTurns));
            }

            State.TurnNumber++;
            State.Phase = MatchPhase.AwaitRoll;
            currentCandidates.Clear();
            currentRewardChoices.Clear();
            CurrentShop = null;
            CurrentEvent = null;
            PublishTurnStarted();
        }

        private void AdvanceSeatAndRound()
        {
            State.CurrentPlayerIndex =
                (State.CurrentPlayerIndex + 1) % State.Players.Count;
            if (State.CurrentPlayerIndex == 0)
            {
                State.RoundNumber++;
                State.SyncTimedTrapsForRound(State.RoundNumber);
                foreach (MatchPlayerState player in State.Players)
                {
                    player.ClearDeletedCardsThisRound();
                }
                if ((State.RoundNumber - 1) % GlobalGrantInterval == 0)
                {
                    Publish(new GlobalShardsGrantedEvent(GlobalShardGrant));
                    foreach (MatchPlayerState player in State.Players)
                    {
                        AddShards(player, GlobalShardGrant);
                    }

                    State.RefillMonsterPools();
                }
            }
        }

        private void PublishTurnStarted()
        {
            Publish(
                new TurnStartedEvent(
                    State.CurrentPlayer.Id,
                    State.RoundNumber,
                    State.TurnNumber));
            ApplyTurnStartEconomy(State.CurrentPlayer);
            TurnInitialStateReady?.Invoke();
        }

        private void Publish(GameEvent gameEvent)
        {
            eventBus.Publish(State.TurnNumber, gameEvent);
        }

        private void AddShards(MatchPlayerState player, int amount)
        {
            if (amount == 0)
            {
                return;
            }

            int oldValue = player.Shards;
            player.Shards = Math.Max(0, player.Shards + amount);
            int delta = player.Shards - oldValue;
            if (delta != 0)
            {
                Publish(new ShardsChangedEvent(player.Id, delta, player.Shards));
            }
        }

        private void SetShards(MatchPlayerState player, int amount)
        {
            AddShards(player, Math.Max(0, amount) - player.Shards);
        }

        private void AddWins(MatchPlayerState player, int amount)
        {
            if (amount == 0)
            {
                return;
            }

            int oldValue = player.Wins;
            player.Wins = Math.Max(0, player.Wins + amount);
            int delta = player.Wins - oldValue;
            if (delta != 0)
            {
                Publish(new WinsChangedEvent(player.Id, delta, player.Wins));
            }
        }

        /// <summary>
        /// R-TURN-002：整理卡牌、出售、装备这些免费动作不属于"回合行动"，任何座位在
        /// 对局进行中都可以随时提交——包括正在等别人掷骰的时候（本地玩家要能在对手
        /// 回合里调整自己的装配）。
        /// </summary>
        private MatchPlayerState ResolveFreeActionPlayer(int playerId)
        {
            if (playerId < 0 || playerId >= State.Players.Count)
            {
                throw new InvalidOperationException(
                    $"Player {playerId} is not seated.");
            }

            return State.Players[playerId];
        }

        private void ValidateCurrentPlayer(int playerId)
        {
            if (State.CurrentPlayer.Id != playerId)
            {
                throw new InvalidOperationException(
                    $"Player {playerId} is not the active seat.");
            }
        }

        private void CreatePlayers(IReadOnlyList<string> characterIds = null)
        {
            List<MapNode> homes = graph.Nodes
                .Where(node => node.TileType == TileType.Home)
                .OrderBy(node => node.OwnerPlayerId)
                .ToList();

            foreach (MapNode home in homes)
            {
                MatchPlayerState player = State.AddPlayer(
                    $"Player {home.OwnerPlayerId + 1}",
                    home.Id,
                    CreateStarterDeck());
                if (characterIds != null &&
                    home.OwnerPlayerId >= 0 &&
                    home.OwnerPlayerId < characterIds.Count &&
                    !string.IsNullOrEmpty(characterIds[home.OwnerPlayerId]))
                {
                    player.CharacterId = characterIds[home.OwnerPlayerId];
                }
                // 开局不发牌，只发碎片：先去商店买牌（R-SHOP-001）。
                player.Shards = StartingShards;
            }
        }

        /// <summary>
        /// 开局手牌：空。原来的那几套初始卡牌搬去当怪物配置了（<see cref="MonsterDecks"/>）。
        /// </summary>
        private static List<CardInstance> CreateStarterDeck()
        {
            return new List<CardInstance>();
        }

        internal List<CardInstance> CreateEnemyDeck(
            MonsterDefinition monster,
            int uidStart)
        {
            if (monster == null)
            {
                throw new ArgumentNullException(nameof(monster));
            }

            List<CardInstance> cards =
                new List<CardInstance>(monster.CardIds.Count);
            int battleCapacity = LoadoutRules.GetBattleCapacity(monster.LoadoutLevel);
            int usedWidth = 0;
            for (int index = 0; index < monster.CardIds.Count; index++)
            {
                string cardId = monster.CardIds[index];
                if (string.IsNullOrEmpty(cardId) ||
                    !cardCatalog.TryGet(cardId, out CardDefinition definition) ||
                    definition == null)
                {
                    continue;
                }

                if (usedWidth + definition.SlotSize > battleCapacity)
                {
                    continue;
                }

                usedWidth += definition.SlotSize;
                cards.Add(new CardInstance(
                    uidStart + index,
                    definition));
            }

            return cards;
        }

        /// <summary>导出当前对局完整状态快照，用于回合初存档与读档恢复。</summary>
        public MatchSnapshot ExportSnapshot()
        {
            MatchSnapshot snapshot = new MatchSnapshot
            {
                Seed = seed.ToString(CultureInfo.InvariantCulture),
                RandomState = random.State.ToString(CultureInfo.InvariantCulture),
                ShopRandomState = shopRandom.State.ToString(CultureInfo.InvariantCulture),
                RewardRandomState = rewardRandom.State.ToString(CultureInfo.InvariantCulture),
                CombatRandomState = combatRandom.State.ToString(CultureInfo.InvariantCulture),
                EventRandomState = eventRandom.State.ToString(CultureInfo.InvariantCulture),
                MonsterRandomState = monsterRandom.State.ToString(CultureInfo.InvariantCulture),
                NextCardUid = nextCardUid,
                CurrentPlayerIndex = State.CurrentPlayerIndex,
                RoundNumber = State.RoundNumber,
                TurnNumber = State.TurnNumber,
                Phase = (int)State.Phase,
                WinnerPlayerId = State.WinnerPlayerId,
                ImmediateEndgameBossOnFirstLevelSix = State.ImmediateEndgameBossOnFirstLevelSix,
                IsEndgameActive = State.IsEndgameActive,
                EndgameTriggerPlayerId = State.EndgameTriggerPlayerId,
                LastRoll = State.LastRoll,
                KillTimeStartRound = State.KillTimeStartRound,
                KillTimeEndRound = State.KillTimeEndRound
            };

            snapshot.PendingEventOptionIndex = pendingEventOptionIndex;
            snapshot.PendingEventShardCost = pendingEventShardCost;
            snapshot.HasShop = CurrentShop != null;
            snapshot.HasEvent = CurrentEvent != null;
            snapshot.HasPendingCombat = pendingCombat != null;
            foreach (CardDefinition choice in currentRewardChoices)
            {
                snapshot.RewardChoiceCardIds.Add(choice.Id);
            }

            foreach (MovementCandidate candidate in currentCandidates)
            {
                snapshot.MoveCandidates.Add(new MovementCandidateSnapshot
                {
                    TargetNodeId = candidate.TargetNodeId,
                    Path = candidate.Path.ToList()
                });
            }

            if (CurrentShop != null)
            {
                snapshot.Shop = new ShopSnapshot
                {
                    RemainingRerolls = CurrentShop.RemainingRerolls
                };
                foreach (ShopOffer offer in CurrentShop.Offers)
                {
                    snapshot.Shop.Offers.Add(new ShopOfferSnapshot
                    {
                        CardId = offer.Definition.Id,
                        Price = offer.Price,
                        IsAvailable = offer.IsAvailable
                    });
                }
            }

            if (CurrentEvent != null)
            {
                snapshot.Event = new EventSnapshot
                {
                    Kind = (int)CurrentEvent.Definition.Kind,
                    NodeId = CurrentEvent.NodeId
                };
            }

            if (pendingCombat != null)
            {
                snapshot.PendingCombat = new PendingCombatSnapshot
                {
                    AttackerId = pendingCombat.AttackerId,
                    ArrivalNodeId = pendingCombat.ArrivalNodeId,
                    PvpDefenderIds = new List<int>(pendingCombat.PvpDefenderIds),
                    HasPendingMonster = pendingCombat.HasPendingMonster,
                    HasPendingEndgame = pendingCombat.HasPendingEndgame,
                    MonsterBoss = pendingCombat.MonsterBoss,
                    UpgradeChoice = (int)pendingCombat.UpgradeChoice,
                    DeferHomeUpgrade = pendingCombat.DeferHomeUpgrade,
                    ArrivalTrapsResolved = pendingCombat.ArrivalTrapsResolved
                };
                snapshot.PendingCombat.ReadyPlayerIds.AddRange(
                    pendingCombat.ReadyPlayerIds.OrderBy(id => id));
                if (pendingCombat.Monster != null)
                {
                    MonsterDefinition monster = pendingCombat.Monster;
                    snapshot.PendingCombat.MonsterId = monster.Id;
                    snapshot.PendingCombat.MonsterDisplayName = monster.DisplayName;
                    snapshot.PendingCombat.MonsterMaxHealth = monster.MaxHealth;
                    snapshot.PendingCombat.MonsterLoadoutLevel = monster.LoadoutLevel;
                    snapshot.PendingCombat.MonsterIsEndgameAnomaly = monster.IsEndgameAnomaly;
                    snapshot.PendingCombat.MonsterInitialShield = monster.InitialShield;
                    snapshot.PendingCombat.MonsterCardIds.AddRange(monster.CardIds);
                }
            }

            foreach (KeyValuePair<int, int> pool in State.RawMonsterPools.OrderBy(pair => pair.Key))
            {
                snapshot.MonsterPools.Add(new MonsterPoolSnapshot
                {
                    NodeId = pool.Key,
                    Count = pool.Value
                });
            }

            foreach (BoardTrap trap in State.Traps)
            {
                snapshot.Traps.Add(new BoardTrapSnapshot
                {
                    NodeId = trap.NodeId,
                    Kind = (int)trap.Kind,
                    OwnerPlayerId = trap.OwnerPlayerId,
                    Charges = trap.Charges,
                    Amount = trap.Amount,
                    ExpiresAtRound = trap.ExpiresAtRound
                });
            }

            foreach (MatchPlayerState player in State.Players)
            {
                MatchPlayerSnapshot playerSnapshot = new MatchPlayerSnapshot
                {
                    Id = player.Id,
                    Name = player.Name,
                    CharacterId = player.CharacterId ?? string.Empty,
                    HomeNode = player.HomeNode,
                    CurrentNode = player.CurrentNode,
                    LastArrivalNode = player.LastArrivalNode,
                    HasMoved = player.HasMoved,
                    ImmobileRounds = player.ImmobileRounds,
                    PendingNonCombatRollBonusCharges = player.PendingNonCombatRollBonusCharges,
                    PendingNextNonCombatRollFlatBonus = player.PendingNextNonCombatRollFlatBonus,
                    SkipTurns = player.SkipTurns,
                    Level = player.Level,
                    Shards = player.Shards,
                    Wins = player.Wins,
                    Norma = (int)player.Norma
                };

                foreach (BattleModifier modifier in player.BattleModifiers)
                {
                    playerSnapshot.BattleModifiers.Add(new BattleModifierSnapshot
                    {
                        ShieldPercent = modifier.ShieldPercent,
                        DamageBonus = modifier.DamageBonus,
                        BlockBonus = modifier.BlockBonus,
                        BattlesRemaining = modifier.BattlesRemaining,
                        HealBonus = modifier.HealBonus,
                        PoisonBonus = modifier.PoisonBonus,
                        BurnBonus = modifier.BurnBonus,
                        RegenerationBonus = modifier.RegenerationBonus
                    });
                }

                foreach (CardSlot slot in player.BagSlots)
                {
                    playerSnapshot.BagSlots.Add(CreateCardSlotSnapshot(slot));
                }

                foreach (CardSlot slot in player.BattleSlots)
                {
                    playerSnapshot.BattleSlots.Add(CreateCardSlotSnapshot(slot));
                }

                playerSnapshot.DeletedCardIdsThisRound.AddRange(player.DeletedCardIdsThisRound);
                snapshot.Players.Add(playerSnapshot);
            }

            return snapshot;
        }

        /// <summary>从回合初状态快照重建对局控制器，完整恢复 RNG、玩家与棋盘状态。</summary>
        public static MatchController RestoreFromSnapshot(
            MapGraph graph,
            MatchSnapshot snapshot)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (snapshot.Players == null || snapshot.Players.Count != 4)
            {
                throw new InvalidOperationException("Save snapshot must contain exactly 4 players.");
            }

            ulong parsedSeed = ParseUInt64(snapshot.Seed, nameof(snapshot.Seed));
            MatchController controller = new MatchController(
                graph,
                parsedSeed,
                restored: true,
                immediateEndgameBossOnFirstLevelSix: snapshot.ImmediateEndgameBossOnFirstLevelSix);

            controller.random.SetState(ParseUInt64(snapshot.RandomState, nameof(snapshot.RandomState)));
            controller.shopRandom.SetState(ParseUInt64(snapshot.ShopRandomState, nameof(snapshot.ShopRandomState)));
            controller.rewardRandom.SetState(ParseUInt64(snapshot.RewardRandomState, nameof(snapshot.RewardRandomState)));
            controller.combatRandom.SetState(ParseUInt64(snapshot.CombatRandomState, nameof(snapshot.CombatRandomState)));
            controller.eventRandom.SetState(ParseUInt64(snapshot.EventRandomState, nameof(snapshot.EventRandomState)));
            controller.monsterRandom.SetState(ParseUInt64(snapshot.MonsterRandomState, nameof(snapshot.MonsterRandomState)));

            MatchState state = controller.State;
            state.CurrentPlayerIndex = Math.Max(0, Math.Min(3, snapshot.CurrentPlayerIndex));
            state.RoundNumber = Math.Max(1, snapshot.RoundNumber);
            state.TurnNumber = Math.Max(1, snapshot.TurnNumber);
            state.Phase = (MatchPhase)snapshot.Phase;
            state.WinnerPlayerId = snapshot.WinnerPlayerId;
            state.IsEndgameActive = snapshot.IsEndgameActive;
            state.EndgameTriggerPlayerId = snapshot.EndgameTriggerPlayerId;
            state.LastRoll = snapshot.LastRoll;
            state.KillTimeStartRound = snapshot.KillTimeStartRound;
            state.KillTimeEndRound = snapshot.KillTimeEndRound;

            Dictionary<int, int> pools = new Dictionary<int, int>();
            if (snapshot.MonsterPools != null)
            {
                foreach (MonsterPoolSnapshot pool in snapshot.MonsterPools)
                {
                    if (pool != null)
                    {
                        pools[pool.NodeId] = pool.Count;
                    }
                }
            }

            List<BoardTrap> traps = new List<BoardTrap>();
            if (snapshot.Traps != null)
            {
                foreach (BoardTrapSnapshot trap in snapshot.Traps)
                {
                    if (trap != null && trap.Charges > 0 && trap.NodeId >= 0)
                    {
                        traps.Add(new BoardTrap(
                            trap.NodeId,
                            (BoardTrapKind)trap.Kind,
                            trap.OwnerPlayerId,
                            trap.Charges,
                            trap.Amount,
                            trap.ExpiresAtRound));
                    }
                }
            }

            state.RestorePoolsAndTraps(pools, traps);

            int maxUid = 0;
            for (int index = 0; index < snapshot.Players.Count; index++)
            {
                MatchPlayerSnapshot ps = snapshot.Players[index];
                if (ps == null || ps.Id != index)
                {
                    throw new InvalidOperationException("Save snapshot player order is invalid.");
                }

                MapNode fallbackHome = graph.Nodes.FirstOrDefault(
                    n => n.TileType == TileType.Home && n.OwnerPlayerId == ps.Id) ?? graph.Nodes[0];
                int safeHomeNode = graph.ContainsNode(ps.HomeNode)
                    ? ps.HomeNode
                    : fallbackHome.Id;
                int safeCurrentNode = graph.ContainsNode(ps.CurrentNode)
                    ? ps.CurrentNode
                    : safeHomeNode;
                MatchPlayerState player = state.AddRestoredPlayer(
                    ps.Id,
                    string.IsNullOrEmpty(ps.Name) ? $"Player {ps.Id + 1}" : ps.Name,
                    safeHomeNode,
                    safeCurrentNode);
                player.CharacterId = ps.CharacterId ?? string.Empty;
                player.LastArrivalNode = graph.ContainsNode(ps.LastArrivalNode) ? ps.LastArrivalNode : -1;
                player.HasMoved = ps.HasMoved;
                player.ImmobileRounds = Math.Max(0, ps.ImmobileRounds);
                player.PendingNonCombatRollBonusCharges = Math.Max(0, ps.PendingNonCombatRollBonusCharges);
                player.PendingNextNonCombatRollFlatBonus = Math.Max(0, ps.PendingNextNonCombatRollFlatBonus);
                player.SkipTurns = Math.Max(0, ps.SkipTurns);
                player.Level = Math.Min(6, Math.Max(1, ps.Level));
                player.Shards = Math.Max(0, ps.Shards);
                player.Wins = Math.Max(0, ps.Wins);
                player.Norma = (NormaType)ps.Norma;

                if (ps.BattleModifiers != null)
                {
                    List<BattleModifier> modifiers = new List<BattleModifier>(ps.BattleModifiers.Count);
                    foreach (BattleModifierSnapshot mod in ps.BattleModifiers)
                    {
                        if (mod != null && mod.BattlesRemaining > 0)
                        {
                            modifiers.Add(new BattleModifier(
                                Math.Max(0, mod.ShieldPercent),
                                Math.Max(0, mod.DamageBonus),
                                Math.Max(0, mod.BlockBonus),
                                mod.BattlesRemaining,
                                Math.Max(0, mod.HealBonus),
                                Math.Max(0, mod.PoisonBonus),
                                Math.Max(0, mod.BurnBonus),
                                Math.Max(0, mod.RegenerationBonus)));
                        }
                    }

                    player.RestoreBattleModifiers(modifiers);
                }

                RestoreSlots(controller.cardCatalog, player.CardCollection, false, ps.BagSlots, ref maxUid);
                RestoreSlots(controller.cardCatalog, player.CardCollection, true, ps.BattleSlots, ref maxUid);
                player.RestoreDeletedCardsThisRound(ps.DeletedCardIdsThisRound);
            }

            controller.nextCardUid = Math.Max(snapshot.NextCardUid, maxUid + 1);
            controller.RestoreTransientState(snapshot);
            return controller;
        }

        /// <summary>
        /// 恢复联机中途快照里的当前面板/等待态。回合初存档中这些字段为空，恢复后仍是干净状态。
        /// </summary>
        private void RestoreTransientState(MatchSnapshot snapshot)
        {
            currentCandidates.Clear();
            if (snapshot.MoveCandidates != null)
            {
                foreach (MovementCandidateSnapshot candidate in snapshot.MoveCandidates)
                {
                    if (candidate != null && candidate.Path != null)
                    {
                        currentCandidates.Add(new MovementCandidate(
                            candidate.TargetNodeId,
                            candidate.Path));
                    }
                }
            }

            currentRewardChoices.Clear();
            if (snapshot.RewardChoiceCardIds != null)
            {
                foreach (string cardId in snapshot.RewardChoiceCardIds)
                {
                    if (!string.IsNullOrEmpty(cardId) &&
                        cardCatalog.TryGet(cardId, out CardDefinition definition) &&
                        definition != null)
                    {
                        currentRewardChoices.Add(definition);
                    }
                }
            }

            CurrentShop = null;
            if (snapshot.HasShop && snapshot.Shop != null && snapshot.Shop.Offers != null)
            {
                List<ShopOffer> offers = new List<ShopOffer>();
                foreach (ShopOfferSnapshot offer in snapshot.Shop.Offers)
                {
                    if (offer == null ||
                        string.IsNullOrEmpty(offer.CardId) ||
                        !cardCatalog.TryGet(offer.CardId, out CardDefinition definition) ||
                        definition == null)
                    {
                        continue;
                    }

                    offers.Add(new ShopOffer(definition, Math.Max(0, offer.Price))
                    {
                        IsAvailable = offer.IsAvailable
                    });
                }

                CurrentShop = new ShopSession(offers)
                {
                    RemainingRerolls = Math.Max(0, snapshot.Shop.RemainingRerolls)
                };
            }

            CurrentEvent = null;
            if (snapshot.HasEvent && snapshot.Event != null)
            {
                MatchEventDefinition definition = MatchEventCatalog.All.FirstOrDefault(
                    candidate => (int)candidate.Kind == snapshot.Event.Kind);
                if (definition != null)
                {
                    CurrentEvent = new MatchEventSession(snapshot.Event.NodeId, definition);
                }
            }

            pendingEventOptionIndex = snapshot.PendingEventOptionIndex;
            pendingEventShardCost = Math.Max(0, snapshot.PendingEventShardCost);

            pendingCombat = null;
            CurrentPendingCombat = null;
            if (!snapshot.HasPendingCombat || snapshot.PendingCombat == null)
            {
                RepairIncompleteWaitPhaseAfterRestore();
                return;
            }

            PendingCombatSnapshot data = snapshot.PendingCombat;
            MonsterDefinition monster = null;
            if (!string.IsNullOrEmpty(data.MonsterId))
            {
                int safeMonsterLevel = Math.Max(1, Math.Min(6, data.MonsterLoadoutLevel));
                int monsterCapacity = LoadoutRules.GetBattleCapacity(safeMonsterLevel);
                List<string> validCardIds = new List<string>();
                int monsterCardWidth = 0;
                if (data.MonsterCardIds != null)
                {
                    for (int index = 0; index < data.MonsterCardIds.Count; index++)
                    {
                        string cardId = data.MonsterCardIds[index];
                        if (string.IsNullOrEmpty(cardId) ||
                            !cardCatalog.TryGet(cardId, out CardDefinition def) ||
                            def == null)
                        {
                            continue;
                        }

                        if (monsterCardWidth + def.SlotSize > monsterCapacity)
                        {
                            continue;
                        }

                        monsterCardWidth += def.SlotSize;
                        validCardIds.Add(cardId);
                    }
                }

                if (data.MonsterIsEndgameAnomaly || validCardIds.Count > 0)
                {
                    monster = new MonsterDefinition(
                        data.MonsterId,
                        string.IsNullOrEmpty(data.MonsterDisplayName)
                            ? data.MonsterId
                            : data.MonsterDisplayName,
                        Math.Max(1, data.MonsterMaxHealth),
                        safeMonsterLevel,
                        data.MonsterIsEndgameAnomaly,
                        Math.Max(0, data.MonsterInitialShield),
                        validCardIds.ToArray());
                }
            }

            int safeAttackerId = data.AttackerId >= 0 && data.AttackerId < State.Players.Count
                ? data.AttackerId
                : State.CurrentPlayer.Id;
            int safeArrivalNodeId = graph.ContainsNode(data.ArrivalNodeId)
                ? data.ArrivalNodeId
                : State.Players[safeAttackerId].CurrentNode;
            List<int> safeDefenders = new List<int>();
            if (data.PvpDefenderIds != null)
            {
                for (int index = 0; index < data.PvpDefenderIds.Count; index++)
                {
                    int defenderId = data.PvpDefenderIds[index];
                    if (defenderId >= 0 &&
                        defenderId < State.Players.Count &&
                        defenderId != safeAttackerId &&
                        !safeDefenders.Contains(defenderId))
                    {
                        safeDefenders.Add(defenderId);
                    }
                }
            }

            pendingCombat = new PendingCombatState
            {
                AttackerId = safeAttackerId,
                ArrivalNodeId = safeArrivalNodeId,
                PvpDefenderIds = safeDefenders,
                HasPendingMonster = data.HasPendingMonster && monster != null,
                HasPendingEndgame = data.HasPendingEndgame && monster != null,
                Monster = monster,
                MonsterCards = monster != null
                    ? CreateEnemyDeck(monster, 5000 + safeArrivalNodeId * 10)
                    : null,
                MonsterBoss = data.MonsterBoss,
                UpgradeChoice = (HomeUpgradeChoice)data.UpgradeChoice,
                DeferHomeUpgrade = data.DeferHomeUpgrade,
                ArrivalTrapsResolved = data.ArrivalTrapsResolved
            };

            if (data.ReadyPlayerIds != null)
            {
                for (int index = 0; index < data.ReadyPlayerIds.Count; index++)
                {
                    pendingCombat.ReadyPlayerIds.Add(data.ReadyPlayerIds[index]);
                }
            }

            RefreshPendingCombatInfo();
            RepairIncompleteWaitPhaseAfterRestore();
        }

        private void RepairIncompleteWaitPhaseAfterRestore()
        {
            if (State.Phase == MatchPhase.AwaitMove && State.LastRoll <= 0)
            {
                State.LastRoll = 0;
                currentCandidates.Clear();
                State.Phase = MatchPhase.AwaitRoll;
            }
            else if (State.Phase == MatchPhase.AwaitNorma &&
                     State.CurrentPlayer != null &&
                     State.CurrentPlayer.Level >= 6)
            {
                EndCurrentTurn();
            }
            else if (State.Phase == MatchPhase.AwaitShop && CurrentShop == null)
            {
                EndCurrentTurn();
            }
            else if (State.Phase == MatchPhase.AwaitReward && currentRewardChoices.Count == 0)
            {
                EndCurrentTurn();
            }
            else if (State.Phase == MatchPhase.AwaitEventTarget && CurrentEvent == null)
            {
                FinishEvent(State.CurrentPlayer, pendingEventOptionIndex, pendingEventShardCost);
            }
            else if (State.Phase == MatchPhase.AwaitCombatPrep &&
                     (pendingCombat == null || CurrentPendingCombat == null))
            {
                pendingCombat = null;
                CurrentPendingCombat = null;
                EndCurrentTurn();
            }
        }

        private static CardSlotSnapshot CreateCardSlotSnapshot(CardSlot slot)
        {
            return new CardSlotSnapshot
            {
                Column = slot.Column,
                Uid = slot.Card.Uid,
                CardId = slot.Card.Definition.Id,
                ValueBonus = slot.Card.ValueBonus,
                PermanentDiceModifier = slot.Card.PermanentDiceModifier,
                PermanentDiceCountBonus = slot.Card.PermanentDiceCountBonus,
                PermanentHealingModifier = slot.Card.PermanentHealingModifier
            };
        }

        private static void RestoreSlots(
            ICardCatalog catalog,
            PlayerCardCollection collection,
            bool inBattle,
            List<CardSlotSnapshot> slots,
            ref int maxUid)
        {
            if (slots == null)
            {
                return;
            }

            foreach (CardSlotSnapshot slot in slots)
            {
                if (slot == null)
                {
                    continue;
                }

                CardDefinition definition = catalog.Get(slot.CardId);
                CardInstance instance = new CardInstance(slot.Uid, definition)
                {
                    ValueBonus = slot.ValueBonus,
                    PermanentDiceModifier = slot.PermanentDiceModifier,
                    PermanentDiceCountBonus = slot.PermanentDiceCountBonus,
                    PermanentHealingModifier = slot.PermanentHealingModifier
                };
                collection.RestoreSlot(inBattle, slot.Column, instance);
                if (slot.Uid > maxUid)
                {
                    maxUid = slot.Uid;
                }
            }
        }

        private static ulong ParseUInt64(string text, string fieldName)
        {
            if (!ulong.TryParse(
                    text,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out ulong value))
            {
                throw new InvalidOperationException(
                    $"Invalid unsigned integer for {fieldName}: '{text}'.");
            }

            return value;
        }
    }

    public sealed class MatchFinishedEvent : GameEvent
    {
        public MatchFinishedEvent(int winnerPlayerId)
        {
            WinnerPlayerId = winnerPlayerId;
        }

        public int WinnerPlayerId { get; }
    }
}
