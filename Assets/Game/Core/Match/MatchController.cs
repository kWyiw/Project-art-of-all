using System;
using System.Collections.Generic;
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

        public MatchController(MapGraph graph, ulong seed, int startingPlayerId = 0)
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
            State = new MatchState(graph, seed);
            State.CurrentPlayerIndex = ((startingPlayerId % 4) + 4) % 4;
            CreatePlayers();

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
                case HomeUpgradeCommand homeUpgrade:
                    HandleHomeUpgrade(homeUpgrade);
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

            foreach (CardDefinition definition in currentRewardChoices)
            {
                hash = Util.StableHash.Add(hash, definition.Id);
            }

            if (CurrentShop != null)
            {
                hash = Util.StableHash.Add(hash, CurrentShop.RerollUsed ? 1L : 0L);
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
                RecordRoll(roller.Id, RollD6(roller));
                roller.ImmobileRounds--;
                Publish(new PlayerImmobilizedEvent(roller.Id, roller.ImmobileRounds));
                EndCurrentTurn();
                return;
            }

            ApplyRoll(command.PlayerId, RollD6(roller));
        }

        private int RollD6(MatchPlayerState roller)
        {
            int raw = random.NextD6();
            int modifier = BoardCardEconomy.NonCombatRollModifier(roller);
            return Math.Max(1, Math.Min(6, raw + modifier));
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

        private void ApplyRoll(int playerId, int value)
        {
            RecordRoll(playerId, value);

            currentCandidates.Clear();
            currentCandidates.AddRange(
                MovementSolver.FindStopCandidates(
                    graph,
                    playerId,
                    State.CurrentPlayer.CurrentNode,
                    State.CurrentPlayer.LastArrivalNode,
                    State.LastRoll,
                    State.GetPlayerNodeIds(),
                    ForcedFirstStepNodeId()));

            State.Phase = MatchPhase.AwaitMove;
        }

        private void RecordRoll(int playerId, int value)
        {
            State.LastRoll = value;
            Publish(new DiceRolledEvent(playerId, State.LastRoll));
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
            IReadOnlyList<int> path = TruncateAtForcedStopTrap(player, SelectPath(command));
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
            if (arrival.TileType == TileType.Warp)
            {
                int warpTarget = SelectWarpTarget(arrivalNode);
                if (warpTarget != arrivalNode)
                {
                    Publish(
                        new PlayerTeleportedEvent(
                            player.Id,
                            arrivalNode,
                            warpTarget));
                    player.CurrentNode = warpTarget;
                    player.LastArrivalNode = graph.NormalArrivalNode(warpTarget);
                    arrivalNode = warpTarget;
                    isWarpDestination = true;
                    arrival = graph.GetNode(arrivalNode);
                }
            }

            if (!isWarpDestination &&
                command.TargetNodeId.HasValue &&
                player.CurrentNode == command.TargetNodeId.Value &&
                !command.AvoidEncounter)
            {
                ResolvePlayerEncounter(player, player.CurrentNode);
            }

            ResolveArrivalEffect(
                player,
                arrival,
                isWarpDestination,
                command.UpgradeChoice,
                command.DeferHomeUpgrade);

            if (State.Phase != MatchPhase.AwaitNorma &&
                State.Phase != MatchPhase.AwaitReward &&
                State.Phase != MatchPhase.AwaitShop &&
                State.Phase != MatchPhase.AwaitEvent &&
                State.Phase != MatchPhase.AwaitHomeUpgrade &&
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
            if (State.Phase != MatchPhase.AwaitShop || CurrentShop == null)
            {
                throw new InvalidOperationException(
                    $"ShopActionCommand is invalid during phase {State.Phase}.");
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
            PlaceTrap(actor, removed);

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
                                equipIfPossible: false) == null)
                        {
                            break;
                        }
                    }
                }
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

        /// <summary>R-TRAP-001：铁丝网 / 路障出售时在当前地块留下陷阱。</summary>
        private void PlaceTrap(MatchPlayerState seller, CardInstance sold)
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
            State.AddTrap(nodeId, kind, seller.Id, charges);
            Publish(
                new BoardTrapPlacedEvent(
                    seller.Id,
                    nodeId,
                    sold.Definition.Id,
                    kind,
                    charges));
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

            if (dragged.Definition.SlotSize != targetWidth)
            {
                throw new InvalidOperationException(
                    "Only adjacent cards whose combined width matches the dragged card can swap slots.");
            }

            if (!actor.TrySwapCards(dragged.Uid, command.TargetCardUids))
            {
                throw new InvalidOperationException(
                    "The cards do not form a contiguous equal-width swap target.");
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

            int projectedBagWidth = actor.BagCardWidth + cardMovingToBag.Definition.SlotSize;
            return !currentRewardChoices.Any(definition =>
                LoadoutRules.FitsInBag(projectedBagWidth, definition.SlotSize));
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
            bool deferHomeUpgrade = false)
        {
            TriggerImmobilizeTrap(player, arrival.Id);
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

            bool canTakeAtLeastOne = currentRewardChoices.Any(
                definition => LoadoutRules.FitsInBag(player.BagCardWidth, definition.SlotSize));
            if (!canTakeAtLeastOne)
            {
                currentRewardChoices.Clear();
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
            if (State.Phase != MatchPhase.AwaitEvent || CurrentEvent == null)
            {
                throw new InvalidOperationException(
                    $"EventChoiceCommand is invalid during phase {State.Phase}.");
            }

            MatchPlayerState player = State.CurrentPlayer;
            int index = command.OptionIndex;
            if (index < 0)
            {
                // 走开：不花钱也不拿东西，永远可用，保证碎片不足时不会卡住。
                FinishEvent(player, -1, 0);
                return;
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
                !LoadoutRules.FitsInBag(player.BagCardWidth, option.CardWidth))
            {
                throw new InvalidOperationException(
                    "The event reward does not fit in the player's Bag.");
            }

            if (shardCost > 0)
            {
                AddShards(player, -shardCost);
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

            ApplyEventOption(player, option);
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

        private void ApplyEventOption(MatchPlayerState player, MatchEventOption option)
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
                    foreach (string cardId in option.CardIds)
                    {
                        GrantEventCard(player, cardId);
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
                    AddWins(player, -option.WinsCost);
                    AddShards(player, option.Amount);
                    break;
                case EventEffectType.LoseShardsByLevel:
                    // The dynamic shard cost was already paid in HandleEventChoice.
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Event effect {option.Effect} is not handled.");
            }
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
            List<int> valueBonuses = BoardCardEconomy.ProductionLineGrants(player);
            if (valueBonuses.Count == 0)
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

            foreach (int valueBonus in valueBonuses)
            {
                CardDefinition picked = pool[rewardRandom.NextInt(pool.Count)];
                CardInstance acquired = AcquireOrUpgrade(
                    player,
                    picked,
                    "ProductionLine",
                    null,
                    required: false);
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
                    player.Shards >= 1)
                {
                    AddShards(player, -1);
                    owned.ModifyValue(1);
                }
            }

            int blackMarketCount = BoardCardEconomy.CountCards(player, BoardCardEconomy.BlackMarketId);
            for (int index = 0; index < blackMarketCount; index++)
            {
                CardInstance leftmost = BoardCardEconomy.LeftmostBagCard(player);
                if (leftmost == null || !player.TryConsumeCard(leftmost.Uid, out CardInstance removed))
                {
                    break;
                }

                AddShards(player, removed.Definition.SlotSize * 2);
                Publish(new CardConsumedEvent(
                    player.Id,
                    removed.Uid,
                    removed.Definition.Id,
                    "BlackMarket"));
            }

            foreach (CardDefinition produced in producedCards)
            {
                AcquireOrUpgrade(player, produced, "Purifier", null, required: false);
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
            bool equipIfPossible = true)
        {
            return AcquireOrUpgradeWithResult(
                    player,
                    definition,
                    source,
                    failureMessage,
                    required,
                    equipIfPossible)
                .Card;
        }

        private CardAcquisition AcquireOrUpgradeWithResult(
            MatchPlayerState player,
            CardDefinition definition,
            string source,
            string failureMessage,
            bool required = true,
            bool equipIfPossible = true)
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
                        source));
                return acquisition;
            }

            nextCardUid = Math.Max(nextCardUid + 1, acquisition.Card.Uid + 1);
            Publish(
                new CardAddedEvent(
                    player.Id,
                    acquisition.Card.Uid,
                    acquisition.Card.Definition.Id,
                    source));
            return acquisition;
        }

        private void FinishEvent(MatchPlayerState player, int optionIndex, int shardCost)
        {
            string eventId = CurrentEvent != null ? CurrentEvent.Definition.Id : string.Empty;
            CurrentEvent = null;
            pendingEventOptionIndex = -1;
            pendingEventShardCost = 0;
            Publish(new EventResolvedEvent(player.Id, eventId, optionIndex, shardCost));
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

        private void ResolvePlayerEncounter(
            MatchPlayerState attacker,
            int arrivalNode)
        {
            MatchPlayerState defender = State.Players
                .Where(player => player.Id != attacker.Id &&
                                 player.CurrentNode == arrivalNode)
                .OrderBy(player => player.Id)
                .FirstOrDefault();
            if (defender == null)
            {
                return;
            }

            CombatResult result = RunCombat(
                attacker,
                defender,
                attacker.Level,
                defender.Level);
            Publish(new CombatResolvedEvent(attacker.Id, defender.Id, result));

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
            Publish(new CombatResolvedEvent(player.Id, enemyId, result));

            if (result.WinnerPlayerId == player.Id)
            {
                int poolReward = boss
                    ? State.GetMonsterPool(arrival.Id)
                    : State.TakeMonsterPool(arrival.Id);
                AddShards(player, poolReward);
                AddWins(player, boss ? 3 : 1);
            }

            ApplyBioVirusAfterBattle(player);
        }

        private void ApplyBioVirusAfterBattle(params MatchPlayerState[] participants)
        {
            if (participants == null || participants.Length == 0)
            {
                return;
            }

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
            string rightDisplayName = null)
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
                BoardCardEconomy.BagTagCount(left, CardTag.Mascot));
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
                    BoardCardEconomy.BagTagCount(rightPlayer, CardTag.Mascot))
                : new CombatantSnapshot(
                    rightPlayerId,
                    rightLevel,
                    rightCards,
                    rightMaxHealth,
                    null,
                    rightDisplayName);
            BattleSnapshot battle = new BattleSnapshot(
                leftSnapshot,
                rightSnapshot);
            CombatSimulation simulation = new CombatSimulation(
                battle,
                NextCombatSeed());
            CombatResult result = simulation.RunToCompletion();
            LastCombatResult = result;

            if (result.LeftShardsGained > 0)
            {
                AddShards(left, result.LeftShardsGained);
            }

            if (rightPlayer != null && result.RightShardsGained > 0)
            {
                AddShards(rightPlayer, result.RightShardsGained);
            }

            // 事件增益按「场」计数（R-EVT-003）：打完就从两边各消耗一场。
            left.ConsumeBattleModifiers();
            rightPlayer?.ConsumeBattleModifiers();
            return result;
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
                State.WinnerPlayerId = player.Id;
                State.Phase = MatchPhase.Finished;
                Publish(new MatchFinishedEvent(player.Id));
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

            // 第一次升级（Lv.1 → Lv.2）尚未指定路线：G 和 P 任意一项达标即可升级。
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

            State.CurrentPlayerIndex =
                (State.CurrentPlayerIndex + 1) % State.Players.Count;
            if (State.CurrentPlayerIndex == 0)
            {
                State.RoundNumber++;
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

            State.TurnNumber++;
            State.Phase = MatchPhase.AwaitRoll;
            currentCandidates.Clear();
            currentRewardChoices.Clear();
            CurrentShop = null;
            CurrentEvent = null;
            PublishTurnStarted();
        }

        private void PublishTurnStarted()
        {
            Publish(
                new TurnStartedEvent(
                    State.CurrentPlayer.Id,
                    State.RoundNumber,
                    State.TurnNumber));
            ApplyTurnStartEconomy(State.CurrentPlayer);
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

        private void CreatePlayers()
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
            for (int index = 0; index < monster.CardIds.Count; index++)
            {
                cards.Add(new CardInstance(
                    uidStart + index,
                    cardCatalog.Get(monster.CardIds[index])));
            }

            return cards;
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
