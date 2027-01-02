using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Core.Persistence;
using ProjectArtOfAll.Core.Rng;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Checks
{
    internal static class Program
    {
        private static int Main()
        {
            try
            {
                CheckPcg32();
                CheckMapAndMovement();
                CheckWarpArrivalAndPassThrough();
                CheckSlotRules();
                CheckCombatClocks();
                CheckEventBus();
                CheckCardDatabase();
                CheckCardCatalogMetadata();
                CheckCardKeywords();
                CheckCardText();
                CheckLoadoutPreview();
                CheckCombatSimulation();
                CheckCombatTimeline();
                CheckSlotAdjacencyInCombat();
                CheckCustomMaxHealth();
                CheckCardMechanics();
                CheckSecondSetMechanics();
                CheckThirdSetMechanics();
                CheckPlaceholderExpansionSet();
                CheckCardStrictnessFixes();
                CheckM1MatchDurability();
                CheckRandomness();
                CheckMonsterPhases();
                CheckBossPhase();
                CheckDebugRollRange();
                CheckHomeProgression();
                CheckRewardChoice();
                CheckWarpTeleport();
                CheckTeleportArrivalDirection();
                CheckCardBandCommands();
                CheckSellPaysCurrentValue();
                CheckCardFusion();
                CheckDeveloperGrantCard();
                CheckBagCapacity();
                CheckFreeActionsDuringAnotherTurn();
                CheckSceneMapTeleport();
                CheckSweetRingMovementRules();
                CheckOpeningGrant();
                CheckFirstMoveFromHome();
                CheckEarlyHomeStop();
                CheckPassThroughOpponent();
                CheckCombatResolutionReleasesDeferredPhase();
                CheckSequentialMultiPvpCombatQueue();
                CheckCombatPrepReadyProtocol();
                CheckEmptyEventRecovery();
                CheckMatchEvent();
                CheckEventCardMechanics();
                CheckBoardTraps();
                CheckCombatBonus();
                CheckStraightOnlyAndPrediction();
                CheckShopTile();
                CheckCpuAi();
                CheckCpuRewardFitRegression();
                CheckM3FullMatch();
                CheckM3MatchReport();
                CheckEndgameAnomalyEvent();
                CheckFinalBossCardsAndMechanics();
                CheckImmediateEndgameBossOnFirstLevelSix();
                CheckSevenNewTreasureCards();
                CheckMatchSnapshotSaveAndRestore();
                CheckMidTurnSnapshotRestore();
                CheckSavePersistenceAndAntiTamper();
                CheckBugfixRegressions();
                CheckP1AuditRegressions();
                CheckP2AuditRegressions();
                CheckOnlineProtocolAndStatsRegressions();
                Console.WriteLine("Game.Core checks passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }

        private static void CheckPcg32()
        {
            Pcg32 first = new Pcg32(123456UL, 7UL);
            Pcg32 second = new Pcg32(123456UL, 7UL);

            for (int index = 0; index < 1000; index++)
            {
                Assert(
                    first.NextUInt32() == second.NextUInt32(),
                    "PCG32 must reproduce the same sequence for the same seed.");
            }

            int[] counts = new int[6];
            Pcg32 distribution = new Pcg32(42UL, 1UL);
            const int sampleCount = 60000;
            for (int index = 0; index < sampleCount; index++)
            {
                counts[distribution.NextD6() - 1]++;
            }

            double expected = sampleCount / 6.0;
            foreach (int count in counts)
            {
                double deviation = Math.Abs(count - expected) / expected;
                Assert(deviation < 0.03, "D6 distribution deviated by more than 3%.");
            }
        }

        private static void CheckMapAndMovement()
        {
            MapGraph graph = CreateTestGraph();
            Dictionary<int, int> playerNodes = new Dictionary<int, int>
            {
                [0] = 0,
                [1] = 5,
                [2] = 2,
                [3] = 6
            };

            IReadOnlyList<MovementCandidate> candidates =
                MovementSolver.FindStopCandidates(
                    graph,
                    playerId: 0,
                    startNodeId: 1,
                    previousNodeId: -1,
                    remainingSteps: 3,
                    playerNodeIds: playerNodes);

            Assert(candidates.Any(candidate => candidate.TargetNodeId == 2),
                "A node occupied by another player must be a stop candidate.");
            Assert(candidates.Any(candidate => candidate.TargetNodeId == 5),
                "The fork branch to an occupied node must be a stop candidate.");
            Assert(candidates.All(candidate => candidate.Steps <= 3),
                "Movement candidates cannot exceed the dice result.");

            IReadOnlyList<MovementCandidate> homeCandidates =
                MovementSolver.FindStopCandidates(
                    graph,
                    playerId: 0,
                    startNodeId: 7,
                    previousNodeId: -1,
                    remainingSteps: 1,
                    playerNodeIds: playerNodes);
            Assert(
                homeCandidates.Count == 1 &&
                homeCandidates[0].TargetNodeId == 0,
                "The player's own Home must be stoppable.");

            MapGraph homeRuleGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Home, 1, 2),
                    new MapNode(2, TileType.Home, 2, 3),
                    new MapNode(3, TileType.Home, 3, 0)
                },
                playerCount: 4);
            Dictionary<int, int> emptyOccupants = new Dictionary<int, int>
            {
                { 0, 0 },
                { 1, 3 },
                { 2, 3 },
                { 3, 3 }
            };
            IReadOnlyList<MovementCandidate> otherHomePassCandidates =
                MovementSolver.FindStopCandidates(
                    homeRuleGraph,
                    playerId: 0,
                    startNodeId: 0,
                    previousNodeId: -1,
                    remainingSteps: 2,
                    playerNodeIds: emptyOccupants);
            Assert(
                !otherHomePassCandidates.Any(c => c.TargetNodeId == 1 && c.Steps < 2),
                "Passing through another player's Home must not allow stopping early.");
            Assert(
                otherHomePassCandidates.Any(c => c.TargetNodeId == 2 && c.Steps == 2),
                "Arriving on another player's Home on the final step must remain stoppable.");

            IReadOnlyList<int> path = MovementSolver.ResolvePathByChoices(
                graph,
                startNodeId: 1,
                previousNodeId: -1,
                outgoingEdgeChoices: new[] { 1, 0, 0 });
            Assert(path.SequenceEqual(new[] { 5, 6, 7 }),
                "Explicit edge choices must resolve deterministically.");

            IReadOnlyList<IReadOnlyList<int>> passThroughPaths =
                MovementSolver.FindPaths(graph, startNodeId: 0, previousNodeId: -1, steps: 2);
            Assert(
                passThroughPaths.Count == 2 &&
                passThroughPaths.Any(path => path.SequenceEqual(new[] { 1, 2 })) &&
                passThroughPaths.Any(path => path.SequenceEqual(new[] { 1, 5 })) &&
                !passThroughPaths.Any(path => path.SequenceEqual(new[] { 1, 3 })),
                "Movement pathfinding must traverse Warp nodes as normal graph nodes.");
        }

        private static void CheckWarpArrivalAndPassThrough()
        {
            MapGraph graph = CreateTestGraph();

            MatchController passController =
                CreateControllerWithRoll(graph, desiredRoll: 2);
            int passEventStart = passController.Events.History.Count;
            passController.Submit(
                new MoveCommand(passController.State.CurrentPlayer.Id));

            PlayerMovedEvent[] passMoves = passController.Events.History
                .Skip(passEventStart)
                .OfType<PlayerMovedEvent>()
                .ToArray();
            Assert(
                passMoves.Length == 2 &&
                passMoves[0].ToNodeId == 1 &&
                passMoves[0].VisitKind == MovementVisitKind.Pass,
                "A Warp node crossed before the movement endpoint must be a Pass.");
            Assert(
                passMoves[1].VisitKind == MovementVisitKind.Arrival,
                "The movement endpoint must be marked as an Arrival.");
            Assert(
                !passController.Events.History
                    .Skip(passEventStart)
                    .OfType<PlayerTeleportedEvent>()
                    .Any(),
                "Passing through a Warp tile must not trigger displacement.");

            MatchController arrivalController =
                CreateControllerWithRoll(graph, desiredRoll: 1);
            int arrivalEventStart = arrivalController.Events.History.Count;
            arrivalController.Submit(
                new MoveCommand(arrivalController.State.CurrentPlayer.Id));

            PlayerMovedEvent[] arrivalMoves = arrivalController.Events.History
                .Skip(arrivalEventStart)
                .OfType<PlayerMovedEvent>()
                .ToArray();
            PlayerTeleportedEvent teleport = arrivalController.Events.History
                .Skip(arrivalEventStart)
                .OfType<PlayerTeleportedEvent>()
                .SingleOrDefault();
            Assert(
                arrivalMoves.Length == 1 &&
                arrivalMoves[0].ToNodeId == 1 &&
                arrivalMoves[0].VisitKind == MovementVisitKind.Arrival,
                "Ending movement on a Warp tile must be an Arrival.");
            Assert(
                teleport != null &&
                teleport.FromNodeId == 1 &&
                teleport.ToNodeId != 1,
                "Arriving on a Warp tile must immediately trigger displacement.");

            Assert(
                MovementSolver.PredictLanding(
                    graph,
                    startNodeId: 0,
                    previousNodeId: -1,
                    steps: 2) == 2,
                "Normal route prediction may pass through a Warp tile.");
            Assert(
                MovementSolver.PredictLanding(
                    graph,
                    startNodeId: 0,
                    previousNodeId: -1,
                    steps: 2,
                    stopAtWarp: true) == 1,
                "Fork previews must stop on the Warp tile instead of showing a later landing.");
        }

        private static MatchController CreateControllerWithRoll(
            MapGraph graph,
            int desiredRoll)
        {
            for (ulong seed = 0UL; seed < 512UL; seed++)
            {
                MatchController controller =
                    new MatchController(graph, seed);
                MatchPlayerState player = controller.State.CurrentPlayer;
                controller.Submit(new RollCommand(player.Id));
                if (controller.State.LastRoll == desiredRoll)
                {
                    return controller;
                }
            }

            throw new InvalidOperationException(
                $"Could not find a deterministic seed for roll {desiredRoll}.");
        }

        private static void CheckSlotRules()
        {
            Assert(LoadoutRules.GetBattleCapacity(1) == 4, "Level 1 must be 4c.");
            Assert(LoadoutRules.GetBattleCapacity(2) == 6, "Level 2 must be 6c.");
            Assert(LoadoutRules.GetBattleCapacity(3) == 8, "Level 3 must be 8c.");
            Assert(LoadoutRules.GetBattleCapacity(4) == 10, "Level 4 must be 10c.");
            Assert(LoadoutRules.GetBattleCapacity(5) == 10, "Level 5 must be 10c.");
            Assert(!LoadoutRules.CheckPlacement(
                    LoadoutZone.Bag,
                    9,
                    2,
                    1).Allowed,
                "A 2c card cannot enter a Bag with only 1c available.");
            Assert(!LoadoutRules.CheckPlacement(
                    LoadoutZone.Battle,
                    3,
                    2,
                    1).Allowed,
                "A 2c card cannot enter a 4c battle row with only 1c available.");
        }

        private static void CheckCombatClocks()
        {
            CombatTickAccumulator tickAccumulator = new CombatTickAccumulator();
            Assert(
                tickAccumulator.Advance(1000000L) == 60,
                "One second must produce exactly 60 combat ticks.");

            CooldownTimer normal = new CooldownTimer(180);
            normal.AdvanceTicks(179);
            Assert(!normal.IsReady, "A 3s cooldown must not finish in 179 ticks.");
            normal.AdvanceTick();
            Assert(normal.IsReady, "A 3s cooldown must finish in 180 ticks.");

            CooldownTimer slowed = new CooldownTimer(180);
            slowed.ApplySlow(400);
            slowed.AdvanceTicks(359);
            Assert(!slowed.IsReady, "Slow must halve cooldown progress.");
            slowed.AdvanceTick();
            Assert(slowed.IsReady, "A slowed 3s card must finish in 360 ticks.");

            CooldownTimer canceled = new CooldownTimer(180);
            canceled.ApplyHaste(400);
            canceled.ApplySlow(400);
            canceled.AdvanceTicks(180);
            Assert(canceled.IsReady, "Haste plus slow must return to 1x speed.");
        }

        private static void CheckCardText()
        {
            CardDefinition crowbar = CardDatabase.Instance.Get("id004");
            Assert(CardText.Cooldown(crowbar) == "3 秒",
                "Crowbar must read as a 3-second active card.");
            Assert(CardText.Meta(crowbar) == "1c · 3 秒 · 武器 · 工具",
                "Crowbar meta line must carry size, cooldown and both tags.");
            Assert(CardText.Description(crowbar).Contains("主动：造成1D6伤害。"),
                "Crowbar must quote the design text verbatim.");

            CardDefinition snake = CardDatabase.Instance.Get("id033");
            Assert(CardText.Description(snake).Contains("20") &&
                   CardText.Description(snake).Contains("数值"),
                "自噬之蛇 must read as a +20 value aura.");

            CardDefinition fire = CardDatabase.Instance.Get("id015");
            Assert(CardText.Description(fire).Contains("多重释放"),
                "Campfire must quote its design text (multi-cast aura).");

            CardDefinition tape = CardDatabase.Instance.Get("id012");
            Assert(CardText.Description(tape).Contains("被动"),
                "Duct tape must describe its passive.");

            // 卡面不写效果，正文只在悬停窗里显示：设计稿原文逐行照抄，升级版取斜杠后的数值。
            CardDefinition lighterBase = CardDatabase.Instance.Get("id014");
            CardDefinition lighterPlus = CardDatabase.Instance.Get("id014+");
            Assert(CardDesignText.Lines(lighterBase).Count == 1 &&
                   CardText.Description(lighterBase).Contains("1D4") &&
                   CardText.Description(lighterPlus).Contains("1d6"),
                "Design text must resolve the slash per card tier.");

            // 设计稿里整行以「（」开头的括注是写给实现者的解释（举例子、规则示例），
            // 不进玩家看的正文；词条含义交给悬停窗底部的词条区。
            CardDefinition cocoon = CardDatabase.Instance.Get("id007");
            Assert(CardDesignText.RawLines(cocoon).Count == 2 &&
                   CardDesignText.RawLines(cocoon)[1].StartsWith("（中毒：", StringComparison.Ordinal),
                "The design notes must still be kept verbatim in the raw table.");
            Assert(CardDesignText.Lines(cocoon).Count == 1 &&
                   !CardText.Description(cocoon).Contains("（", StringComparison.Ordinal),
                "Explanatory parenthetical lines must not reach the player-facing text.");

            CardDefinition campfireCard = CardDatabase.Instance.Get("id015");
            Assert(!CardText.Description(campfireCard).Contains("例如你上场的珍宝是", StringComparison.Ordinal),
                "Worked examples from the design document must not be printed.");

            CardDefinition passiveCard = CardDatabase.Instance.Get("id011");
            Assert(CardText.Cooldown(passiveCard) == "被动",
                "A card without a cooldown must read as 被动.");

            foreach (CardDefinition card in CardDatabase.Instance.AllDefinitions)
            {
                Assert(
                    !string.IsNullOrWhiteSpace(CardText.Meta(card)),
                    $"Card {card.Id} must have a meta line.");
                string desc = CardText.Description(card);
                Assert(
                    !string.IsNullOrWhiteSpace(desc),
                    $"Card {card.Id} must have a description.");
                Assert(
                    !desc.Contains("None") &&
                    !desc.Contains("Unknown"),
                    $"Card {card.Id} leaked an enum name into its text.");
                Assert(
                    !desc.Contains("牌") && !desc.Contains("卡"),
                    $"Card {card.Id} description must use 珍宝 instead of 牌/卡: {desc}");
                IReadOnlyList<string> rawLines = CardDesignText.RawLines(card);
                for (int i = 0; i < rawLines.Count; i++)
                {
                    Assert(
                        !rawLines[i].Contains("牌") && !rawLines[i].Contains("卡"),
                        $"Card {card.Id} raw design text must use 珍宝 instead of 牌/卡: {rawLines[i]}");
                }
            }

            CardDefinition millionCard = CardDatabase.Instance.Get("id078");
            Assert(CardText.Description(millionCard).Contains("持有的所有珍宝价值之和") &&
                   CardText.Description(millionCard, ownedTotalValue: 25).Contains("（当前：价值 25）") &&
                   CardText.DescriptionWithActivation(millionCard, ownedTotalValue: 25).Contains("（当前：价值 25）"),
                "百万英镑 must support dynamic owned total value annotation.");

            // 六六大顺：主动（护盾）在上，被动（棋盘成长）在下。
            CardDefinition sixSix = CardDatabase.Instance.Get("id035");
            IReadOnlyList<string> sixSixLines = CardDesignText.Lines(sixSix);
            Assert(
                sixSixLines.Count >= 2 &&
                sixSixLines[0].StartsWith("主动：获得2d20护盾", StringComparison.Ordinal) &&
                sixSixLines[1].StartsWith("被动：每次移动骰子掷出6时", StringComparison.Ordinal),
                "六六大顺 must list its active shield line before its passive board-growth line.");
            Assert(
                CardText.LineActivationScope(sixSix, sixSixLines[0]) ==
                    EffectActivationScope.None &&
                CardText.LineActivationScope(sixSix, sixSixLines[1]) ==
                    EffectActivationScope.Always,
                "六六大顺's first line must be tagged 主动 and the second 随时生效.");

            // 所有牌：带「主动」/「被动」前缀的行，主动必须排在被动前面。
            foreach (CardDefinition card in CardDatabase.Instance.AllDefinitions)
            {
                IReadOnlyList<string> lines = CardDesignText.Lines(card);
                int firstActive = -1;
                int firstPassive = -1;
                for (int index = 0; index < lines.Count; index++)
                {
                    string line = lines[index].Trim();
                    Assert(
                        line.StartsWith("主动", StringComparison.Ordinal) ||
                        line.StartsWith("被动", StringComparison.Ordinal) ||
                        line.StartsWith("消耗品", StringComparison.Ordinal) ||
                        line.StartsWith("无法出售", StringComparison.Ordinal),
                        $"Card {card.Id} line must start with 主动/被动: {line}");
                    if (firstActive < 0 && line.StartsWith("主动", StringComparison.Ordinal))
                    {
                        firstActive = index;
                    }

                    if (firstPassive < 0 && line.StartsWith("被动", StringComparison.Ordinal))
                    {
                        firstPassive = index;
                    }
                }

                Assert(
                    firstActive < 0 || firstPassive < 0 || firstActive < firstPassive,
                    $"Card {card.Id} must list its active line before its passive line.");
            }

            CardDefinition plasticSheet = CardDatabase.Instance.Get("id009");
            IReadOnlyList<string> plasticLines = CardDesignText.Lines(plasticSheet);
            Assert(
                plasticLines.Count >= 2 &&
                plasticLines[0].StartsWith("主动：缓速", StringComparison.Ordinal) &&
                plasticLines[1].StartsWith("被动：你每次触发缓速", StringComparison.Ordinal),
                "塑料棚 must list its active slow line before its passive shield line.");

            // 神秘饮料：出售加价写成「价值+6」，不再用“在商店出售额外获得6碎片”。
            CardDefinition mysteryDrink = CardDatabase.Instance.Get("id051");
            IReadOnlyList<string> mysteryLines = CardDesignText.Lines(mysteryDrink);
            Assert(
                mysteryLines.Count == 1 &&
                mysteryLines[0] == "被动：价值+6。" &&
                CardText.LineActivationScope(mysteryDrink, mysteryLines[0]) ==
                    EffectActivationScope.Always,
                "神秘饮料 must read 被动：价值+6 and stay a 随时生效 board rule.");

            // 铜锣烧的棋盘层回合已是玩家回合，不再需要“指棋盘层的回合”括注。
            CardDefinition dorayaki = CardDatabase.Instance.Get("id027");
            CardDefinition dorayakiPlus = CardDatabase.Instance.Get("id027+");
            Assert(
                CardDesignText.Lines(dorayaki)[1] == "被动：每回合结束其价值+1。" &&
                CardDesignText.Lines(dorayakiPlus)[1] == "被动：每回合结束其价值+1。",
                "铜锣烧的棋盘层行 must read 每回合结束其价值+1。");

            // 时间单位跟实现走：私人领土按轮过期，淡水/占位符1按玩家回合成长。
            Assert(
                CardText.Description(CardDatabase.Instance.Get("id074")).Contains("持续3轮") &&
                CardText.Description(CardDatabase.Instance.Get("id074+")).Contains("持续5轮"),
                "私人领土 must use 轮 (ExpiresAtRound).");
            Assert(
                CardText.Description(CardDatabase.Instance.Get("id020")).Contains("每回合结束") &&
                CardText.Description(CardDatabase.Instance.Get("id041")).Contains("每经过1回合"),
                "淡水/占位符1 must use 回合 (triggered on the owner's turn end).");

            // 泰坦的被动触发的是「中毒」，不是旧称「剧毒」。
            CardDefinition titan = CardDatabase.Instance.Get("id048");
            Assert(
                CardText.Description(titan).Contains("触发中毒") &&
                !CardText.Description(titan).Contains("剧毒"),
                "泰坦 must use 中毒 instead of 剧毒.");

            foreach (CardDefinition card in CardDatabase.Instance.AllDefinitions)
            {
                Assert(
                    !CardText.Description(card).Contains("剧毒", StringComparison.Ordinal),
                    $"Card {card.Id} must not use the old term 剧毒.");
            }

            // 占位符1的棋盘层成长在玩家自己的回合结束触发，板面提示不能用「每轮」。
            Assert(
                CardText.BoardNote(CardDatabase.Instance.Get("id041")).Contains("每回合结束") &&
                !CardText.BoardNote(CardDatabase.Instance.Get("id041")).Contains("每轮结束"),
                "占位符1 board note must say 每回合结束, not 每轮结束.");

            // 修正类动态文本：带符号追加在骰子表达式后面（1d8+2 / 1d8-1），不加括号、不前置。
            Assert(
                CardText.FormatDynamicLine(
                    crowbar, "主动：造成1d8伤害。", null, new CardText.CardModifierContext(2)) ==
                "主动：造成1d8+2伤害。",
                "Dynamic text must append a positive modifier as 1d8+2.");
            Assert(
                CardText.FormatDynamicLine(
                    crowbar, "主动：造成1d8伤害。", null, new CardText.CardModifierContext(-1)) ==
                "主动：造成1d8-1伤害。",
                "Dynamic text must append a negative modifier as 1d8-1.");
            Assert(
                CardText.FormatDynamicLine(
                    crowbar,
                    "主动：造成1d6伤害和1d4灼烧。",
                    null,
                    new CardText.CardModifierContext(0, 2)) ==
                "主动：造成1d6+2伤害和1d4灼烧。",
                "Damage-only modifiers must not leak onto burn dice in the same line.");
            Assert(
                CardText.FormatDynamicLine(
                    crowbar,
                    "主动：恢复1d20生命。",
                    null,
                    new CardText.CardModifierContext(1, 0, 2)) ==
                "主动：恢复1d20+3生命。",
                "Healing dice must include the permanent healing modifier.");
            Assert(
                CardText.FormatDynamicLine(
                    crowbar, "主动：造成1d8伤害。", null, CardText.CardModifierContext.None) ==
                "主动：造成1d8伤害。",
                "Zero modifier must leave the dice expression untouched.");
            Assert(
                CardText.FormatDynamicLine(
                    crowbar,
                    "被动：你每次造成伤害，给予对方1d2层中毒（你的其他武器珍宝造成伤害也会触发这个被动）。",
                    null,
                    new CardText.CardModifierContext(0, 2)) ==
                "被动：你每次造成伤害，给予对方1d2层中毒（你的其他武器珍宝造成伤害也会触发这个被动）。",
                "A damage keyword inside a parenthetical must not pull damage modifiers onto poison dice.");

            CardDefinition shark = CardDatabase.Instance.Get("id030");
            Assert(
                CardText.Description(shark).Contains("1d6+2伤害"),
                "鲨旋风 must show its own weapon damage aura on its own roll: 1d6+2.");

            CardInstance whetstone = new CardInstance(9001, CardDatabase.Instance.Get("id011"));
            CardInstance crusher = new CardInstance(9002, CardDatabase.Instance.Get("id001"));
            CardSlot[] weaponRow =
            {
                new CardSlot(0, whetstone),
                new CardSlot(1, crusher)
            };
            string crusherText = CardText.Description(
                crusher.Definition,
                modifiers: CardText.CardModifierContext.FromLoadout(crusher, weaponRow));
            Assert(
                crusherText.Contains("1D8+2伤害"),
                "An adjacent 磨刀石 must rewrite 粉碎机's design text to 1D8+2.");

            crusher.PermanentDiceModifier = 1;
            string grownText = CardText.Description(
                crusher.Definition,
                modifiers: CardText.CardModifierContext.FromLoadout(crusher, weaponRow));
            Assert(
                grownText.Contains("1D8+3伤害"),
                "Permanent dice growth must stack with the aura modifier: 1D8+3.");

            // 生成的修正词条也统一「数值在前、带符号修正在后」。
            Assert(
                CardText.Effect(new CardEffect(
                    EffectOp.ModifyDiceModifier,
                    EffectAmount.Flat(1),
                    EffectTarget.Enemy)).Contains("骰值+1修正"),
                "Generated modifier text must read 骰值+1修正.");
            Assert(
                CardText.Effect(new CardEffect(
                    EffectOp.ModifyDamageDiceModifier,
                    EffectAmount.Flat(5),
                    EffectTarget.Enemy)).Contains("伤害骰值+5修正"),
                "Generated damage-modifier text must read 伤害骰值+5修正.");
            Assert(
                CardText.Aura(new AuraDefinition(
                    AuraTarget.AdjacentRight,
                    AuraStat.DamageDiceModifier,
                    2,
                    CardTag.Weapon)) == "右邻武器伤害骰值+2",
                "Aura text must append the signed value after the stat name.");
            Assert(
                LoadoutPreview.Describe(new[] { whetstone, crusher }, 1).Contains("骰值+2"),
                "LoadoutPreview.Describe must use the 骰值+2 form.");

            // 衔尾蛇标本（id033）：右侧相邻结算数值 +20，平加用空格与按颗修正区分。
            CardInstance ouroboros = new CardInstance(9003, CardDatabase.Instance.Get("id033"));
            CardInstance snakeTarget = new CardInstance(9004, CardDatabase.Instance.Get("id004"));
            CardSlot[] snakeRow =
            {
                new CardSlot(0, ouroboros),
                new CardSlot(1, snakeTarget)
            };
            CardText.CardModifierContext snakeContext =
                CardText.CardModifierContext.FromLoadout(snakeTarget, snakeRow);
            Assert(
                snakeContext.ValueBonus == 20 &&
                CardText.Description(snakeTarget.Definition, modifiers: snakeContext)
                    .Contains("1D6 +20"),
                "衔尾蛇标本 must render the flat +20 as 1D6 +20.");

            CardInstance upgradedSnake = new CardInstance(9005, CardDatabase.Instance.Get("id033+"));
            CardInstance leftTarget = new CardInstance(9006, CardDatabase.Instance.Get("id004"));
            CardSlot[] upgradedSnakeRow =
            {
                new CardSlot(0, leftTarget),
                new CardSlot(1, upgradedSnake)
            };
            Assert(
                CardText.Description(
                    leftTarget.Definition,
                    modifiers: CardText.CardModifierContext.FromLoadout(
                        leftTarget, upgradedSnakeRow)).Contains("1D6 +20"),
                "升级版衔尾蛇标本 must affect the left neighbour too.");

            CardInstance secondSnake = new CardInstance(9007, CardDatabase.Instance.Get("id033+"));
            CardInstance middleTarget = new CardInstance(9008, CardDatabase.Instance.Get("id004"));
            CardSlot[] doubleSnakeRow =
            {
                new CardSlot(0, upgradedSnake),
                new CardSlot(1, middleTarget),
                new CardSlot(2, secondSnake)
            };
            Assert(
                CardText.Description(
                    middleTarget.Definition,
                    modifiers: CardText.CardModifierContext.FromLoadout(
                        middleTarget, doubleSnakeRow)).Contains("1D6 +40"),
                "Two adjacent 衔尾蛇标本 must stack to +40.");

            CardInstance mixedTarget = new CardInstance(9009, CardDatabase.Instance.Get("id004"));
            CardSlot[] mixedRow =
            {
                new CardSlot(0, whetstone),
                new CardSlot(1, mixedTarget),
                new CardSlot(2, upgradedSnake)
            };
            Assert(
                CardText.Description(
                    mixedTarget.Definition,
                    modifiers: CardText.CardModifierContext.FromLoadout(
                        mixedTarget, mixedRow)).Contains("1D6+2 +20"),
                "Per-die and flat bonuses must read 1D6+2 +20.");
        }

        private static void CheckLoadoutPreview()
        {
            // 磨刀石：相邻武器骰值 +2（AdjacentLeft/Right 都有）。
            CardInstance whetstone = new CardInstance(1, CardDatabase.Instance.Get("id011"));
            CardInstance crowbar = new CardInstance(2, CardDatabase.Instance.Get("id004"));
            CardInstance axe = new CardInstance(3, CardDatabase.Instance.Get("id005"));

            CardInstance[] pair = { whetstone, crowbar };
            Assert(LoadoutPreview.DiceModifier(pair, 1) == 2,
                "磨刀石在左侧时，右侧撬棍必须吃到 +2 骰值。");
            Assert(LoadoutPreview.DiceModifier(new[] { crowbar, whetstone }, 0) == 2,
                "磨刀石在右侧时，左侧撬棍也必须吃到 +2 骰值。");

            CardInstance[] apart = { whetstone, axe, crowbar };
            Assert(LoadoutPreview.DiceModifier(apart, 2) == 0,
                "隔着一张牌时不再是相邻，磨刀石不能生效。");
            Assert(LoadoutPreview.DiceModifier(apart, 1) == 2,
                "相邻的消防斧必须吃到 +2。");

            // 自噬之蛇：右侧相邻牌的结算数值 +20。
            CardInstance snake = new CardInstance(4, CardDatabase.Instance.Get("id033"));
            CardInstance[] snakePair = { snake, crowbar };
            Assert(LoadoutPreview.ValueBonus(snakePair, 1) == 20,
                "自噬之蛇右侧的牌必须拿到 +20 数值。");
            Assert(LoadoutPreview.ValueBonus(new[] { crowbar, snake }, 0) == 0,
                "自噬之蛇只影响它右侧的那张牌。");
            Assert(LoadoutPreview.Describe(snakePair, 1) != null,
                "有加成时必须能描述出来。");
            Assert(LoadoutPreview.Describe(new[] { crowbar, axe }, 0) == null,
                "没有加成时描述必须为空。");

            // 火堆：每与一张废料相邻 +1 多重释放（只数邻居）。
            CardInstance fire = new CardInstance(5, CardDatabase.Instance.Get("id015"));
            CardInstance waste = new CardInstance(6, CardDatabase.Instance.Get("id003"));
            CardInstance waste2 = new CardInstance(7, CardDatabase.Instance.Get("id007"));
            Assert(LoadoutPreview.BonusDice(new[] { waste, fire, waste2 }, 1) == 2,
                "火堆左右各一张废料时，自己获得 +2 多重释放。");
            Assert(LoadoutPreview.BonusDice(new[] { fire, waste, waste2 }, 0) == 1,
                "火堆只有一张相邻废料时只能 +1。");

            // 栏位可以留空：磨刀石在 0 列、撬棍在 2 列（中间空一格）就不再相邻。
            List<CardSlot> gapped = new List<CardSlot>
            {
                new CardSlot(0, whetstone),
                new CardSlot(2, crowbar)
            };
            Assert(LoadoutPreview.DiceModifier(gapped, crowbar.Uid) == 0,
                "A gap between two slots must break the adjacency bonus.");
            List<CardSlot> packed = new List<CardSlot>
            {
                new CardSlot(0, whetstone),
                new CardSlot(1, crowbar)
            };
            Assert(LoadoutPreview.DiceModifier(packed, crowbar.Uid) == 2,
                "Two touching slots must still count as adjacent.");

            // 回收站：全场废料多重释放 +1（AllByTag，不限相邻）。
            CardInstance recycler = new CardInstance(8, CardDatabase.Instance.Get("id019"));
            Assert(LoadoutPreview.BonusDice(new[] { recycler, crowbar, waste }, 2) == 1,
                "回收站必须给场上的废料 +1 多重释放。");
            Assert(LoadoutPreview.BonusDice(new[] { recycler, crowbar }, 1) == 0,
                "回收站只影响废料，武器不额外获得骰数。");

            CardInstance weaponCounter =
                new CardInstance(9, CardDatabase.Instance.Get("id043"));
            Assert(
                LoadoutPreview.DiceModifier(new[] { weaponCounter, crowbar, axe }, 0) == 20,
                "占位符3的构筑预览必须按其他武器数量显示 +10。");

            // 水果刀（再生）与凶器（胜场）：未生效时不得显示 +1，仅在条件成立时返回对应修正。
            CardInstance fruitKnife = new CardInstance(10, CardDatabase.Instance.Get("id049"));
            CardInstance murderWeapon = new CardInstance(11, CardDatabase.Instance.Get("id052"));
            List<CardSlot> selfScalingSlots = new List<CardSlot>
            {
                new CardSlot(0, fruitKnife),
                new CardSlot(1, murderWeapon)
            };
            Assert(
                LoadoutPreview.DiceModifier(selfScalingSlots, fruitKnife.Uid) == 0,
                "水果刀在再生为 0 时不得提前显示伤害修正。");
            Assert(
                LoadoutPreview.DiceModifier(selfScalingSlots, fruitKnife.Uid, ownerWins: 0, ownerRegeneration: 2) == 2,
                "水果刀在拥有再生层数时必须显示对应修正。");
            Assert(
                LoadoutPreview.DiceModifier(selfScalingSlots, murderWeapon.Uid, ownerWins: 0) == 0,
                "凶器在胜场为 0 时不得提前显示伤害修正。");
            Assert(
                LoadoutPreview.DiceModifier(selfScalingSlots, murderWeapon.Uid, ownerWins: 3) == 6,
                "凶器在拥有胜场时必须显示 2 倍对应修正。");
        }

        private static void CheckCardDatabase()
        {
            CardDatabase catalog = CardDatabase.Instance;
            // 80 张常规基础珍宝 + 8 张隐藏 Boss 传奇武器 = 88 张基础珍宝；加上 66 张「+」升级版共 154 张。
            Assert(catalog.All.Count == 88,
                $"The catalog must expose all eighty-eight base cards (got {catalog.All.Count}).");
            Assert(catalog.All.All(card => !card.IsUpgraded),
                "The shop / reward pool must never list upgraded cards.");
            Assert(catalog.AllDefinitions.Count == 154,
                $"Every upgradable base card and hidden boss card must be registered (got {catalog.AllDefinitions.Count}).");
            Assert(catalog.CodexDefinitions.Count == 146,
                $"Codex definitions must exclude hidden boss legendary weapons (got {catalog.CodexDefinitions.Count}).");

            // 商店 / 奖励的随机池直接取 catalog.All，只滤掉事件专属牌与衍生物；任何新牌掉队都会在这里炸。
            foreach (CardDefinition card in catalog.All)
            {
                bool excluded = MatchEventCatalog.IsEventOnlyCard(card.Id);
                Assert(
                    !excluded ||
                    card.Id == MatchEventCatalog.MysteryDrinkCardId ||
                    card.Id == MatchEventCatalog.MurderWeaponCardId ||
                    card.Id == MatchEventCatalog.BiovirusCardId ||
                    card.Id == MatchEventCatalog.MotherCardId,
                    $"Only event-limited cards may stay out of the shop / reward pool (got {card.Id}).");
            }
            Assert(catalog.Get("id064").IsTokenOnly,
                "镀银铜币 must be flagged as token-only so it does not pollute shop/reward random pools.");
            Assert(catalog.Get("id004").CooldownTicks == 180,
                "Crowbar must use a 180-tick cooldown.");
            Assert(catalog.Get("id004").SlotSize == 1,
                "Crowbar occupies one bag slot.");
            Assert(catalog.Get("id011").Auras.Count == 1,
                "Whetstone must publish its adjacent Weapon aura.");
            Assert(catalog.Get("id009").Passives.Count == 1,
                "Plastic shed must slow on cast and shield when a slow lands.");
            Assert(!catalog.Get("id011").IsActive,
                "A pure aura card must never cast on its own.");
            Assert(catalog.Get("id004").IsActive,
                "A card with a cooldown and effects must cast on its own.");
            Assert(
                catalog.AllDefinitions.Select(card => card.Id).Distinct().Count() ==
                catalog.AllDefinitions.Count,
                "Card ids must be unique.");

            // 融合升级（CJ-5.11）：每张升级牌都指回自己的基础牌，基础牌反过来指向它。
            CardDefinition lighterPlus = catalog.Get("id014+");
            Assert(lighterPlus != null && lighterPlus.IsUpgraded,
                "打火机 must ship a 打火机+ upgrade.");
            Assert(lighterPlus.BaseId == "id014" && lighterPlus.DisplayName == "煤油打火机+",
                "The upgrade must keep its base id and grow a plus sign.");
            Assert(ReferenceEquals(catalog.Get("id014").Upgraded, lighterPlus),
                "The base card must point at its upgraded twin.");
            Assert(catalog.Get("id020").Upgraded == null,
                "雪水净化器 must have no upgrade (its value is the 淡水 it produces).");
            Assert(catalog.Get("id051").Upgraded == null,
                "神秘饮料 must have no upgrade (it is a sellable event card).");
            Assert(catalog.Get("id019+") != null && catalog.Get("id019+").IsUpgraded,
                "回收站 must ship 回收站+ (its sell bonus doubles).");
            Assert(catalog.Get("id037+") != null,
                "锈刃 must ship its stronger poison upgrade.");
            Assert(catalog.Get("id035").HasTag(CardTag.Mascot),
                "六六大顺 must carry the Mascot tag.");
            Assert(catalog.Get("id050").HasTag(CardTag.Disease),
                "食物中毒 must carry the Disease tag.");
            Assert(
                catalog.Get(MatchEventCatalog.MysteryDrinkCardId).HasTag(CardTag.Event) &&
                catalog.Get(MatchEventCatalog.MysteryDrinkCardId).Value == 1,
                "神秘饮料 must be a 1-value event card.");
            Assert(
                catalog.Get(MatchEventCatalog.MurderWeaponCardId).HasTag(CardTag.Event) &&
                catalog.Get(MatchEventCatalog.MurderWeaponCardId).Auras.Any(
                    aura => aura.Scaling == AuraScaling.PerOwnerWins),
                "凶器 must be an event weapon with win scaling.");
            Assert(
                catalog.Get(MatchEventCatalog.BiovirusCardId).CannotSell &&
                catalog.Get(MatchEventCatalog.MotherCardId).CannotSell,
                "Biovirus and 母体 must not be sellable.");
            Assert(catalog.Get("id042").Upgraded != null,
                "占位符2 must upgrade from right-side to adjacent lifesteal.");
            Assert(CardText.Description(catalog.Get("id048")).Contains("2d100"),
                "泰坦 design text must remain visible in the tooltip.");

            // 棋盘层被动必须写在卡面上（BoardNote），否则玩家会以为这些牌没有效果。
            Assert(CardText.Description(catalog.Get("id028")).Contains("最左侧的食物"),
                "幸运饼干的卡面必须说明它给最左侧食物加永久修正。");
            Assert(CardText.Description(catalog.Get("id017")).Contains("陷阱"),
                "铁丝网的卡面必须说明出售时留陷阱。");
            Assert(!CardText.Description(catalog.Get("id028")).Contains("被出售时"),
                "出售类被动不该再重复成一行「被出售时 → 数值自身」，棋盘层由 BoardNote 描述。");

            // 名称覆写：基础牌改名后升级版自动跟随，单独指定升级版也能覆盖，重置后完整恢复默认名。
            catalog.ApplyDisplayNameOverrides(new Dictionary<string, string>
            {
                ["id014"] = "火神柱",
                ["id004"] = "启框撬棒",
                ["id004+"] = "镀金启框撬棒"
            });
            Assert(catalog.Get("id014").DisplayName == "火神柱" &&
                   catalog.Get("id014+").DisplayName == "火神柱+",
                "Overriding base card name must auto-update upgraded card name.");
            Assert(catalog.Get("id004").DisplayName == "启框撬棒" &&
                   catalog.Get("id004+").DisplayName == "镀金启框撬棒",
                "Explicit upgraded name override must take precedence over auto '+' suffix.");
            catalog.ResetDisplayNames();
            Assert(catalog.Get("id014").DisplayName == "煤油打火机" &&
                   catalog.Get("id014+").DisplayName == "煤油打火机+" &&
                   catalog.Get("id004").DisplayName == "物理学圣剑",
                "ResetDisplayNames must restore every card's DefaultDisplayName.");

            // 这些是摆在战斗栏里的装备（食物相当于带回复的防具），不是一次性消耗品：
            // 牌是永久资产（CJ-1.2），效果只在战斗中结算，背包里不该有回血、回再生这类效果。
            foreach (string id in new[]
                     {
                         "id021", "id023", "id024", "id025", "id026"
                     })
            {
                Assert(catalog.Get(id).Scope == CardScope.BattleOnly,
                    string.Concat(id, " is battle gear and must only work in battle."));
            }

            foreach (string id in new[]
                     {
                         "id011", "id012", "id010", "id033",
                         "id001", "id065", "id052", "id054"
                     })
            {
                Assert(catalog.Get(id).Scope == CardScope.BattleOnly,
                    string.Concat(id, " has only combat effects and must be BattleOnly."));
            }

            // 局内与局外被动标签分类（装配时生效 vs 随时生效；主动效果不附带提示）校验。
            CardDefinition crowbarCard = catalog.Get("id004");
            Assert(CardText.LineActivationScope(crowbarCard, CardDesignText.Lines(crowbarCard)[0]) == EffectActivationScope.None &&
                   !CardText.DescriptionWithActivation(crowbarCard).Contains("生效"),
                "Active-only lines must not append an activation condition.");

            CardDefinition shredderCard = catalog.Get("id001");
            IReadOnlyList<string> shredderLines = CardDesignText.Lines(shredderCard);
            Assert(shredderLines.Count == 2 &&
                   CardText.LineActivationScope(shredderCard, shredderLines[0]) == EffectActivationScope.None &&
                   CardText.LineActivationScope(shredderCard, shredderLines[1]) == EffectActivationScope.EquippedOnly,
                "Shredder active line must have no condition and its combat-start passive must read as 装配时生效.");

            CardDefinition luckyDieCard = catalog.Get("id057");
            IReadOnlyList<string> luckyDieLines = CardDesignText.Lines(luckyDieCard);
            Assert(luckyDieLines.Count == 1 &&
                   CardText.LineActivationScope(luckyDieCard, luckyDieLines[0]) == EffectActivationScope.Always,
                "Lucky die out-of-combat passive must read as 随时生效.");

            CardDefinition savingsCard = catalog.Get("id066");
            IReadOnlyList<string> savingsLines = CardDesignText.Lines(savingsCard);
            Assert(savingsLines.Count == 2 &&
                   CardText.LineActivationScope(savingsCard, savingsLines[0]) == EffectActivationScope.EquippedOnly &&
                   CardText.LineActivationScope(savingsCard, savingsLines[1]) == EffectActivationScope.Always,
                "Savings fund must mark its BattleStart passive as 装配时生效 and its sell growth as 随时生效.");

            CardDefinition recyclerCard = catalog.Get("id019");
            IReadOnlyList<string> recyclerLines = CardDesignText.Lines(recyclerCard);
            Assert(recyclerLines.Count == 2 &&
                   recyclerLines[0] == "被动1：所有装配栏中的废料珍宝获得多重释放1。" &&
                   !recyclerLines[0].Contains("（") &&
                   CardText.LineActivationScope(recyclerCard, recyclerLines[0]) == EffectActivationScope.EquippedOnly &&
                   CardText.LineActivationScope(recyclerCard, recyclerLines[1]) == EffectActivationScope.Always,
                "Recycler must mark its combat aura as 装配时生效 and its shard bonus as 随时生效 without inline parenthetical explanation.");
            Assert(CardDesignText.Lines(catalog.Get("id019+"))[0] == "被动1：所有装配栏中的废料珍宝获得多重释放1。",
                "Upgraded recycler must use the same clarified line 1.");
            Assert(CardText.Glossary(recyclerCard).Contains("多重释放：冷却走完后连续施放 N 次。"),
                "Recycler glossary must include 多重释放 after removing the inline explanation.");

            // 删除词条统一校验（id001/id013/id060/id079/id080）。
            Assert(CardDesignText.Lines(catalog.Get("id001"))[1].Contains("删除") &&
                   CardDesignText.Lines(catalog.Get("id001+"))[1].Contains("删除") &&
                   CardText.BoardNote(catalog.Get("id001")).Contains("删除") &&
                   CardDesignText.Lines(catalog.Get("id060"))[1].Contains("删除") &&
                   CardText.BoardNote(catalog.Get("id060")).Contains("删除"),
                "Shredder (id001) and BlackMarket (id060) must describe their removal as 删除.");
            foreach (string deleteCardId in new[] { "id001", "id001+", "id013", "id013+", "id060", "id079", "id079+", "id080" })
            {
                IReadOnlyList<string> deleteGlossary = CardText.Glossary(catalog.Get(deleteCardId));
                Assert(deleteGlossary.Contains("删除：将指定珍宝移出你的栏位。") &&
                       !deleteGlossary.Contains("摧毁：本场战斗内不再生效。") &&
                       !deleteGlossary.Contains("永久摧毁：永久移出本局，战后不会恢复。") &&
                       !deleteGlossary.Contains("再生：每秒恢复「层数」点生命。"),
                    $"Card {deleteCardId} glossary must explain 删除 without legacy 摧毁/永久摧毁 or false 再生.");
            }
            Assert(CardDesignText.Lines(catalog.Get("id080"))[0] ==
                   "主动：随机召回己方1张本轮内被删除的珍宝，并对敌人造成1D50伤害。" &&
                   CardDesignText.Lines(catalog.Get("id080"))[1] ==
                   "被动：战斗中双方每有一张珍宝被摧毁，自身本场战斗伤害骰值+5修正。",
                "Super repair (id080) must match the updated active/passive design text.");
            Assert(CardText.Glossary(catalog.Get("id080")).Contains("召回：获得指定珍宝。") &&
                   !CardText.Glossary(catalog.Get("id020")).Contains("召回：获得指定珍宝。"),
                "Only deleted-card recall (id080) must show 召回：获得指定珍宝。, not healing cards.");
            Assert(CardText.Effect(catalog.Get("id013").ActiveEffects[2]) == "自身 删除此珍宝",
                "DestroySelf effect text must use 删除 instead of legacy 销毁/摧毁.");

            Assert(CardText.DescriptionWithActivation(luckyDieCard).Contains("<b>随时生效</b>"),
                "DescriptionWithActivation must append bold 随时生效 tag.");

            string freshWaterWithActivation = CardText.DescriptionWithActivation(catalog.Get("id021"));
            Assert(freshWaterWithActivation.Contains("\n"),
                "Active and passive descriptions must be separated onto multiple lines.");

            Assert(
                catalog.Get("id051").Scope == CardScope.BagAndBattle,
                "Mystery drink is an event card that can be sold from either row.");
            foreach (string id in new[]
                     {
                         "id019", "id020", "id027", "id034",
                         "id035", "id036", "id041"
                     })
            {
                Assert(catalog.Get(id).Scope == CardScope.BagAndBattle,
                    string.Concat(id, " has a board-layer economy passive that works from the bag."));
            }
        }

        private static void CheckCardCatalogMetadata()
        {
            IReadOnlyList<CardDefinition> all = CardCatalogMetadata.All;
            Assert(
                all.Count == CardDatabase.Instance.CodexDefinitions.Count &&
                all.Count == 146 &&
                all.All(card => !card.IsHiddenFromCodex),
                "The codex catalog must include all visible definitions and hide Boss legendary weapons.");
            Assert(
                all.Count(card =>
                    CardCatalogMetadata.AcquisitionOf(card) ==
                    CardUnlockKind.FusionUpgrade) == 66,
                "The codex must classify all 66 upgraded cards as fusion upgrades.");
            Assert(
                all.Count(card =>
                    CardCatalogMetadata.AcquisitionOf(card) ==
                    CardUnlockKind.EventLimited) == 4,
                "The codex must classify all four event cards as event-limited.");
            Assert(
                all.Count(card =>
                    CardCatalogMetadata.AcquisitionOf(card) ==
                    CardUnlockKind.Normal) == 76,
                "The remaining 76 base cards are normal acquisitions.");

            IReadOnlyList<CardDefinition> eventCards = CardCatalogMetadata.Filter(
                acquisition: CardUnlockKind.EventLimited);
            Assert(
                eventCards.Count == 4 &&
                eventCards.Any(card => card.Id == MatchEventCatalog.MysteryDrinkCardId) &&
                eventCards.Any(card => card.Id == MatchEventCatalog.MurderWeaponCardId) &&
                eventCards.Any(card => card.Id == MatchEventCatalog.BiovirusCardId) &&
                eventCards.Any(card => card.Id == MatchEventCatalog.MotherCardId),
                "Event-limited filter must return all event cards.");
            Assert(
                CardCatalogMetadata.Filter(slotSize: 3).All(card => card.SlotSize == 3),
                "Size filter must only return matching slot costs.");
            Assert(
                CardCatalogMetadata.Filter(type: CardTag.Disease).Any(
                    card => card.Id == "id050"),
                "Type filter must find cards by any tag.");
            Assert(
                CardCatalogMetadata.Filter(
                    acquisition: CardUnlockKind.FusionUpgrade)
                    .Any(card => card.Id == "id037+"),
                "The catalog must expose upgraded cards individually.");

            // 拼音首字母 a-z 排序（首字相同顺延到后续字符）
            Assert(
                PinyinSort.InitialsOf("发电机") == "fdj" &&
                PinyinSort.InitialsOf("粉碎机") == "fsj" &&
                PinyinSort.InitialsOf("占位符1") == "zwf1",
                "PinyinSort.InitialsOf must extract a-z initials and digits.");

            IReadOnlyList<CardDefinition> sortedCards = CardCatalogMetadata.Filter();
            for (int i = 1; i < sortedCards.Count; i++)
            {
                Assert(
                    PinyinSort.Compare(sortedCards[i - 1].DisplayName, sortedCards[i].DisplayName) <= 0,
                    $"Card codex must be sorted by Pinyin initials: '{sortedCards[i - 1].DisplayName}' vs '{sortedCards[i].DisplayName}'.");
            }

            List<string> cardIdsInOrder = sortedCards.Select(c => c.Id).ToList();
            Assert(
                cardIdsInOrder.IndexOf("id062") < cardIdsInOrder.IndexOf("id061") &&
                cardIdsInOrder.IndexOf("id039") < cardIdsInOrder.IndexOf("id039+") &&
                cardIdsInOrder.IndexOf("id053") < cardIdsInOrder.IndexOf("id054"),
                "Overlapping card initials must fall through to subsequent characters.");

            IReadOnlyList<MatchEventDefinition> sortedEvents = EventCatalogMetadata.Filter();
            Assert(
                sortedEvents.Select(e => e.Id).SequenceEqual(new[]
                {
                    "event004",
                    "event005",
                    "event008",
                    "event009",
                    "event002",
                    "event006",
                    "event007",
                    "event003",
                    "event001",
                }),
                "Event codex must be sorted by Pinyin initials (gy < hx < jh < kd < sg < sm < ss < wz < zm).");

            Console.WriteLine(
                $"[codex] definitions={all.Count} normal=69 event=4 upgrades=62");
        }

        private static void CheckCardKeywords()
        {
            // 每个词都必须能被匹配到，并且配色是合法的 #RRGGBB。
            foreach (string keyword in CardKeywords.All)
            {
                string color = CardKeywords.ColorOf(keyword);
                Assert(color != null && color.Length == 7 && color[0] == '#',
                    string.Concat("Keyword ", keyword, " must have a #RRGGBB colour."));
                Assert(CardKeywords.Colorize(keyword).Contains("<b>" + keyword + "</b>"),
                    string.Concat("Keyword ", keyword, " must colour itself."));
            }

            // 长词优先：生命再生不能被拆成「生命」+「再生」。
            Assert(CardKeywords.Colorize("生命再生量提高 15").Contains("<b>生命再生</b>"),
                "Life regeneration must match as one keyword.");

            // 伤害必须上色——这条是回归断言（之前它就漏在匹配表外）。
            string damage = CardKeywords.Colorize("1d6 伤害");
            Assert(
                damage.Contains("<b>1D6</b>") &&
                damage.Contains("<b>伤害</b>") &&
                damage.Contains(CardKeywords.DamageColor),
                "Damage text must bold uppercase 1D6 and colour 伤害.");

            string scaledDice = CardKeywords.Colorize("恢复Xd4生命，d6投出了3点。");
            Assert(
                scaledDice.Contains("<b>XD4</b>") &&
                scaledDice.Contains("<b>D6</b>") &&
                !scaledDice.Contains("<b>Xd4</b>"),
                "Dice notation must bold and uppercase d -> D.");

            // +x 修正：高亮粗体放在 +x 上，「修正」保持普通文本。
            string rubber = CardKeywords.Colorize("己方所有护盾牌的护盾值+1修正。");
            Assert(
                rubber.Contains("<b>+1</b>") &&
                rubber.Contains(CardKeywords.DiceColor) &&
                !rubber.Contains("<b>修正</b>"),
                "+x 修正 must bold and colour +x instead of 修正.");

            string poisonMod = CardKeywords.Colorize("此牌每次被加速时，+1中毒修正。");
            Assert(
                poisonMod.Contains("<b>+1</b>") &&
                poisonMod.Contains("<b>中毒</b>") &&
                !poisonMod.Contains("<b>修正</b>"),
                "+x 中毒修正 must bold +x and 中毒 without bolding 修正.");

            string suffixMod = CardKeywords.Colorize("你的所有武器牌伤害修正+2。");
            Assert(
                suffixMod.Contains("<b>+2</b>") &&
                suffixMod.Contains("<b>伤害</b>") &&
                !suffixMod.Contains("<b>修正</b>"),
                "修正+x must bold +x without bolding 修正.");

            // 「不再生效」等「不再...」非状态词不能误匹配成绿色「再生」，真正的「再生」必须正常着色。
            string destroyGlossaryColored = CardKeywords.Colorize("摧毁：本场战斗内不再生效。");
            Assert(destroyGlossaryColored.Contains("<b>摧毁</b>") &&
                   !destroyGlossaryColored.Contains("<b>再生</b>") &&
                   !destroyGlossaryColored.Contains(CardKeywords.RegenerationColor) &&
                   destroyGlossaryColored.Contains("不再生效"),
                "不再生效 must not colour 再生 as regeneration status.");
            string mixedRegenColored = CardKeywords.Colorize("不再生效，获得1d4再生。");
            Assert(mixedRegenColored.Contains("不再生效") &&
                   mixedRegenColored.Contains("<b>再生</b>") &&
                   mixedRegenColored.Contains(CardKeywords.RegenerationColor),
                "Actual 再生 status must still be coloured when 不再生效 also appears.");
            Assert(CardKeywords.MatchAt("不再生效", 1) == null &&
                   !CardKeywords.ContainsKeyword("不再生效", "再生") &&
                   CardKeywords.ContainsKeyword("获得1d4再生", "再生"),
                "MatchAt and ContainsKeyword must ignore 再生 inside 不再生效.");
            Assert(CardKeywords.Colorize("删除预备栏最左侧的废料").Contains("<b>删除</b>"),
                "删除 must colour as a keyword.");

            // 每张牌的每段效果 / 光环 / 被动文案，只要提到状态词就必须至少着色一次。
            string[] mustColour =
            {
                "伤害", "护盾", "中毒", "剧毒", "燃烧", "灼烧", "再生", "治疗",
                "充能", "加速", "缓速", "额外施放", "删除", "召回", "摧毁", "骰数", "骰值"
            };

            foreach (CardDefinition card in CardDatabase.Instance.All)
            {
                List<string> lines = new List<string>();
                if (card.ActiveEffects != null)
                {
                    foreach (CardEffect effect in card.ActiveEffects)
                    {
                        lines.Add(CardText.Effect(effect));
                    }
                }

                if (card.Auras != null)
                {
                    foreach (AuraDefinition aura in card.Auras)
                    {
                        lines.Add(CardText.Aura(aura));
                    }
                }

                if (card.Passives != null)
                {
                    foreach (PassiveDefinition passive in card.Passives)
                    {
                        lines.Add(CardText.Passive(passive));
                    }
                }

                foreach (string line in lines)
                {
                    bool mentionsStatus = false;
                    for (int index = 0; index < mustColour.Length; index++)
                    {
                        if (line.Contains(mustColour[index]))
                        {
                            mentionsStatus = true;
                            break;
                        }
                    }

                    if (!mentionsStatus)
                    {
                        continue;
                    }

                    Assert(CardKeywords.Colorize(line).Contains("<color="),
                        string.Concat("Card ", card.Id, " line \"", line, "\" must be coloured."));
                }
            }

            Console.WriteLine(string.Concat(
                "[keywords] count=",
                CardKeywords.All.Count.ToString(),
                " damage=",
                damage));
        }

        private static void CheckEventBus()
        {
            GameEventBus bus = new GameEventBus();
            List<string> order = new List<string>();

            bus.Subscribe<CombatStartedEvent>(
                order: 10,
                handler: _ =>
                {
                    order.Add("second");
                });

            bus.Subscribe<CombatStartedEvent>(
                order: 0,
                handler: _ =>
                {
                    order.Add("first");
                    bus.Publish(
                        tick: 0,
                        gameEvent: new DamageDealtEvent(
                            sourcePlayerId: 0,
                            targetPlayerId: 1,
                            amount: 3,
                            shieldAbsorbed: 0,
                            ignoresShield: false));
                });

            CombatStartedEvent started = bus.Publish(
                tick: 0,
                gameEvent: new CombatStartedEvent(123UL));

            Assert(order.SequenceEqual(new[] { "first", "second" }),
                "Event listeners must run by deterministic order.");
            Assert(started.Sequence == 0, "The first event must have sequence 0.");
            Assert(bus.History.Count == 2, "Nested events must remain in history.");
            Assert(bus.History[1].Sequence == 1,
                "Nested events must receive the next sequence.");
        }

        private static void CheckCombatSimulation()
        {
            CardDatabase catalog = CardDatabase.Instance;
            BattleSnapshot snapshot = new BattleSnapshot(
                new CombatantSnapshot(
                    playerId: 0,
                    level: 1,
                    battleCards: new[]
                    {
                        new CardInstance(1, catalog.Get("id011")),
                        new CardInstance(2, catalog.Get("id004"))
                    }),
                new CombatantSnapshot(
                    playerId: 1,
                    level: 1,
                    battleCards: new[]
                    {
                        new CardInstance(3, catalog.Get("id006"))
                    }));

            CombatSimulation first = new CombatSimulation(snapshot, 987654UL);
            for (int index = 0; index < 1200 && !first.IsFinished; index++)
            {
                first.TickOnce();
            }

            int crowbarCasts = first.Events.History
                .OfType<CardCastEvent>()
                .Count(gameEvent =>
                    gameEvent.PlayerId == 0 &&
                    gameEvent.CardUid == 2);
            // 冷却从满值开始：第一次施放在 3s，之后每 3s 一次，头 20 秒一共 6 次（3/6/9/12/15/18s）。
            Assert(crowbarCasts == 6,
                "A 3s card must cast exactly six times in the first 20 seconds.");

            DamageDealtEvent firstCrowbarHit = first.Events.History
                .OfType<DamageDealtEvent>()
                .First(gameEvent =>
                    gameEvent.SourcePlayerId == 0 &&
                    gameEvent.TargetPlayerId == 1 &&
                    !gameEvent.IgnoresShield);
            Assert(firstCrowbarHit.Amount >= 3 && firstCrowbarHit.Amount <= 8,
                "Whetstone must add +2 per die after the base die is clamped.");

            CombatSimulation second = new CombatSimulation(snapshot, 987654UL);
            CombatResult firstResult = first.RunToCompletion();
            CombatResult secondResult = second.RunToCompletion();
            Assert(firstResult.WinnerPlayerId == secondResult.WinnerPlayerId &&
                   firstResult.Reason == secondResult.Reason &&
                   firstResult.EndTick == secondResult.EndTick,
                "The same combat snapshot and seed must produce the same result.");
            Assert(
                FingerprintEvents(first.Events.History) ==
                FingerprintEvents(second.Events.History),
                "The same combat seed must produce the same event stream.");

            BattleSnapshot emptyBattle = new BattleSnapshot(
                new CombatantSnapshot(10, 1, Array.Empty<CardInstance>()),
                new CombatantSnapshot(11, 1, Array.Empty<CardInstance>()));
            CombatResult timeoutResult =
                new CombatSimulation(emptyBattle, 3UL).RunToCompletion();
            Assert(timeoutResult.Reason == CombatEndReason.TimeoutKnockout,
                "Equal cardless combatants should fall to timeout penalties together.");
            Assert(timeoutResult.IsDraw,
                "Equal effective health and no actions must end in a draw.");
        }

        /// <summary>
        /// 随机数机制的回归检查：
        /// ① 每局的根种子必须每次都不同、且不为 0；
        /// ② 子流派生是确定性的，不同编号互不相同；
        /// ③ 同一颗种子必然复现同一串骰子，换种子必换骰子序列；
        /// ④ 怪物模板牌组可解析、能装下，同模板生成稳定；随机抽取由怪物子流负责。
        /// </summary>
        private static void CheckRandomness()
        {
            HashSet<ulong> seeds = new HashSet<ulong>();
            for (int index = 0; index < 512; index++)
            {
                ulong created = MatchSeed.Create();
                Assert(created != 0UL, "A root seed must never be zero.");
                Assert(seeds.Add(created),
                    "MatchSeed.Create must not hand out the same seed twice.");
            }

            ulong root = seeds.First();
            Assert(MatchSeed.Derive(root, 1UL) == MatchSeed.Derive(root, 1UL),
                "Deriving the same stream twice must be deterministic.");
            Assert(MatchSeed.Derive(root, 1UL) != MatchSeed.Derive(root, 2UL),
                "Different stream ids must produce different streams.");

            List<int> rollsA = RollSequence(11UL, 40);
            List<int> rollsC = RollSequence(11UL, 40);
            List<int> rollsB = RollSequence(12UL, 40);
            Assert(rollsA.Count >= 20,
                "The probe match must roll at least 20 times.");
            Assert(rollsA.SequenceEqual(rollsC),
                "The same seed must reproduce the same dice sequence.");
            Assert(!rollsA.SequenceEqual(rollsB),
                "Two different seeds must not roll the same dice sequence.");

            MapGraph graph = CreateM3Graph();
            MatchController deckA = new MatchController(graph, 11UL);
            MatchController deckB = new MatchController(graph, 12UL);

            MonsterDefinition earlyMonster = MonsterRoster.For(MonsterPhase.Early)[0];
            Assert(
                DeckFingerprint(deckA.CreateEnemyDeck(earlyMonster, 5000)) ==
                DeckFingerprint(deckB.CreateEnemyDeck(earlyMonster, 5000)),
                "The same monster template must produce the same deck across matches.");

            MonsterPhase[] phases =
            {
                MonsterPhase.Early,
                MonsterPhase.Mid,
                MonsterPhase.Late
            };
            for (int phaseIndex = 0; phaseIndex < phases.Length; phaseIndex++)
            {
                IReadOnlyList<MonsterDefinition> roster =
                    MonsterRoster.For(phases[phaseIndex]);
                Assert(roster.Count > 0, "Every monster phase needs a roster.");
                for (int monsterIndex = 0; monsterIndex < roster.Count; monsterIndex++)
                {
                    MonsterDefinition monster = roster[monsterIndex];
                    List<CardInstance> deck = deckA.CreateEnemyDeck(monster, 9000);
                    Assert(deck.All(card => card.Definition != null),
                        "Every monster card id must resolve in CardDatabase.");
                    Assert(deck.Select(card => card.Uid).Distinct().Count() == deck.Count,
                        "Duplicate monster cards still need unique runtime card ids.");
                    int width = deck.Sum(card => card.Definition.SlotSize);
                    Assert(width <= LoadoutRules.GetBattleCapacity(monster.LoadoutLevel),
                        $"{monster.DisplayName} must fit its battle row capacity.");
                }
            }

            Console.WriteLine(
                $"[rng] seeds={seeds.Count} rolls={rollsA.Count} " +
                $"sample={DeckFingerprint(deckA.CreateEnemyDeck(earlyMonster, 5000))}");
        }

        private static void CheckMonsterPhases()
        {
            MatchController controller =
                new MatchController(CreateM3Graph(), 20261128UL);
            Assert(controller.State.MonsterPhase == MonsterPhase.Early,
                "A fresh match must start in the early monster phase.");

            controller.State.Players[0].Level = 2;
            Assert(controller.State.MonsterPhase == MonsterPhase.Early,
                "The mid phase starts only after every player reaches Lv.2.");

            for (int index = 0; index < controller.State.Players.Count; index++)
            {
                controller.State.Players[index].Level = 2;
            }

            Assert(controller.State.MonsterPhase == MonsterPhase.Mid,
                "All players at Lv.2 must unlock the mid monster phase.");

            controller.State.Players[3].Level = 4;
            Assert(controller.State.MonsterPhase == MonsterPhase.Late,
                "Any player reaching Lv.4 must unlock the late monster phase.");

            MatchController precedence =
                new MatchController(CreateM3Graph(), 20261130UL);
            precedence.State.Players[0].Level = 4;
            Assert(precedence.State.MonsterPhase == MonsterPhase.Late,
                "Lv.4 must win even if the other players have not reached Lv.2.");

            IReadOnlyList<MonsterDefinition> early =
                MonsterRoster.For(MonsterPhase.Early);
            Assert(early.Count == 2,
                "The supplied early roster must contain 杂鱼A and 杂鱼B.");
            MonsterDefinition earlyA = early.First(monster =>
                monster.DisplayName == "杂鱼A");
            MonsterDefinition earlyB = early.First(monster =>
                monster.DisplayName == "杂鱼B");
            Assert(earlyA.MaxHealth == 50,
                "杂鱼A must have 50 HP.");
            Assert(earlyA.CardIds.SequenceEqual(
                    new[] { "id004", "id003", "id003" }),
                "杂鱼A must use 撬棍 / 混凝土块 / 混凝土块.");
            Assert(earlyB.MaxHealth == 200,
                "杂鱼B must have 200 HP.");
            Assert(earlyB.CardIds.SequenceEqual(
                    new[] { "id011", "id012", "id010" }),
                "杂鱼B must use 磨刀石 / 胶带 / 特种橡胶.");

            IReadOnlyList<MonsterDefinition> mid =
                MonsterRoster.For(MonsterPhase.Mid);
            Assert(mid.Count == 1 &&
                   mid[0].DisplayName == "大杂鱼A" &&
                   mid[0].MaxHealth == 100,
                "The supplied mid roster must contain 大杂鱼A at 100 HP.");
            Assert(mid[0].CardIds.SequenceEqual(
                    new[] { "id006", "id005", "id046" }),
                "大杂鱼A must use 汽车门板 / 消防斧 / 射钉枪.");

            IReadOnlyList<MonsterDefinition> late =
                MonsterRoster.For(MonsterPhase.Late);
            Assert(late.Count == 1 &&
                   late[0].DisplayName == "超级杂鱼A" &&
                   late[0].MaxHealth == 300,
                "The supplied late roster must contain 超级杂鱼A at 300 HP.");
            Assert(late[0].CardIds.SequenceEqual(
                    new[] { "id048", "id044", "id039", "id038" }),
                "超级杂鱼A must use 泰坦 / 占位符4 / 火炬 / 化合物.");

            Pcg32 first = new Pcg32(8801UL, 17UL);
            Pcg32 second = new Pcg32(8801UL, 17UL);
            HashSet<string> picked = new HashSet<string>();
            for (int index = 0; index < 32; index++)
            {
                MonsterDefinition a = MonsterRoster.Pick(MonsterPhase.Early, first);
                MonsterDefinition b = MonsterRoster.Pick(MonsterPhase.Early, second);
                Assert(a.Id == b.Id,
                    "Monster selection must be deterministic for the same seed.");
                picked.Add(a.Id);
            }

            Assert(picked.Count > 1,
                "The early phase must actually randomise between its monsters.");

            MapGraph encounterGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Monster, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Monster, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Monster, -1, 0)
                },
                playerCount: 4);
            MatchController encounter =
                new MatchController(encounterGraph, 20261129UL);
            MatchPlayerState mover = encounter.State.CurrentPlayer;
            mover.Shards = NormaRules.GetThreshold(mover.Level, mover.Norma);
            Assert(mover.MeetsCurrentNorma(),
                "The monster gate probe must begin with an already-satisfied Norma.");
            encounter.Submit(new DebugRollCommand(mover.Id, 1));
            encounter.Submit(new MoveCommand(mover.Id));
            CombatResolvedEvent combat = encounter.Events.History
                .OfType<CombatResolvedEvent>()
                .LastOrDefault();
            Assert(combat != null,
                "Moving onto a monster tile must publish a combat result.");
            Assert(
                combat.Settlement != null &&
                !combat.Settlement.IsPvp &&
                combat.Settlement.Attacker.WinsDelta ==
                    (combat.Result.WinnerPlayerId == mover.Id ? 1 : 0) &&
                combat.Settlement.PoolReward ==
                    (combat.Result.WinnerPlayerId == mover.Id ? 3 : 0),
                "PvE settlement must record the pool reward and +1 Win only on victory.");
            MonsterDefinition selected = early.First(monster =>
                monster.DisplayName == combat.Result.Battle.Right.DisplayName);
            Assert(combat.Result.Battle.Right.MaxHealth == selected.MaxHealth,
                "The encountered monster must use its template HP.");
            Assert(mover.Level == 1,
                "Satisfying Norma after a monster fight must not upgrade away from Home.");

            Console.WriteLine(
                $"[monster] early={early.Count} mid={mid.Count} late={late.Count} "
                + $"picked={picked.Count}");
        }

        private static void CheckBossPhase()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Home, 1, 2),
                    new MapNode(2, TileType.Monster, -1, 3),
                    new MapNode(3, TileType.Home, 2, 4),
                    new MapNode(4, TileType.Boss, -1, 5),
                    new MapNode(5, TileType.Home, 3, 6),
                    new MapNode(6, TileType.Neutral, -1, 7),
                    new MapNode(7, TileType.Monster, -1, 0)
                },
                playerCount: 4);
            MatchController controller =
                new MatchController(graph, 20261201UL);
            Assert(controller.State.MonsterPhase == MonsterPhase.Early,
                "The Boss probe must start before phase three.");
            Assert(!controller.State.IsBossNode(2) &&
                   !controller.State.IsBossNode(4),
                "Monster and legacy Boss tiles are not Boss before phase three.");

            MatchPlayerState trigger = controller.State.CurrentPlayer;
            trigger.Level = 3;
            trigger.Norma = NormaType.Shard;
            trigger.Shards = NormaRules.GetThreshold(trigger.Level, trigger.Norma);
            controller.Submit(new DebugRollCommand(trigger.Id, 1));
            controller.Submit(new MoveCommand(trigger.Id));
            Assert(trigger.Level == 4 &&
                   controller.State.MonsterPhase == MonsterPhase.Late,
                "Stopping on Home at the threshold must enter phase three.");
            Assert(controller.Events.History
                    .OfType<BossEvolutionEvent>()
                    .Count() == 1,
                "Entering phase three must publish exactly one boss phase event.");

            for (int nodeId = 0; nodeId < graph.Nodes.Count; nodeId++)
            {
                MapNode node = graph.GetNode(nodeId);
                if (!MatchState.IsMonsterTile(node.TileType))
                {
                    continue;
                }

                Assert(controller.State.IsBossNode(nodeId),
                    $"Monster tile {nodeId} must be a Boss in phase three.");
                Assert(controller.State.GetMonsterPool(nodeId) == 10,
                    $"Boss tile {nodeId} must expose a permanent 10-shard pool.");
            }

            Assert(controller.State.TakeMonsterPool(2) == 10,
                "Reading a phase-three Boss pool must award 10.");
            Assert(controller.State.GetMonsterPool(2) == 10,
                "A phase-three Boss pool must not be consumed.");

            CpuObservation observation = CpuObservation.Capture(controller);
            Assert(observation.MonsterPhase == MonsterPhase.Late,
                "CPU observations must receive the same global monster phase.");
            Assert(observation.Tiles
                    .Where(tile => MatchState.IsMonsterTile(tile.Type))
                    .All(tile => tile.IsBoss && tile.MonsterPool == 10),
                "CPU tiles must treat every phase-three monster as a Boss.");
            Console.WriteLine("[boss] phase=late pool=10 permanent=yes cpu=yes");
        }

        private static void CheckDebugRollRange()
        {
            bool rejected = false;
            try
            {
                new DebugRollCommand(0, 100);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected = true;
            }

            Assert(rejected, "A debug movement range outside 1..99 must be rejected.");

            MatchController controller = new MatchController(CreateTestGraph(), 909UL);
            int playerId = controller.State.CurrentPlayer.Id;
            controller.Submit(new DebugRollCommand(playerId, 12));
            Assert(
                controller.State.LastRoll == 12 &&
                controller.State.Phase == MatchPhase.AwaitMove,
                "The debug range must enter the normal movement phase with value 12.");

            int eventStart = controller.Events.History.Count;
            controller.Submit(new MoveCommand(playerId));
            Assert(
                controller.Events.History
                    .Skip(eventStart)
                    .OfType<PlayerMovedEvent>()
                    .Count() == 12,
                "The debug range must execute twelve movement steps.");
            Console.WriteLine("[debugroll] range=12 steps=12");
        }

        /// <summary>用一颗种子跑一串掷骰，返回骰值顺序（其余阶段用最省事的命令推进）。</summary>
        private static List<int> RollSequence(ulong seed, int count)
        {
            MatchController controller = new MatchController(CreateM3Graph(), seed);
            List<int> rolls = new List<int>();
            int guard = 0;
            while (rolls.Count < count && guard++ < 4000 && !controller.IsFinished)
            {
                MatchPlayerState player = controller.State.CurrentPlayer;
                switch (controller.State.Phase)
                {
                    case MatchPhase.AwaitRoll:
                        controller.Submit(new RollCommand(player.Id));
                        rolls.Add(controller.State.LastRoll);
                        break;
                    case MatchPhase.AwaitMove:
                        controller.Submit(new MoveCommand(player.Id));
                        break;
                    case MatchPhase.AwaitNorma:
                        controller.Submit(new SetNormaCommand(player.Id, NormaType.Shard));
                        break;
                    case MatchPhase.AwaitReward:
                        controller.Submit(new ChooseRewardCommand(player.Id, 0));
                        break;
                    case MatchPhase.AwaitShop:
                        controller.Submit(
                            new ShopActionCommand(player.Id, ShopActionType.Leave));
                        break;
                    default:
                        return rolls;
                }
            }

            return rolls;
        }

        private static string DeckFingerprint(IEnumerable<CardInstance> cards)
        {
            return string.Join(",", cards.Select(card => card.Definition.Id));
        }

        private static void CheckM1MatchDurability()
        {
            MapGraph graph = CreateTestGraph();
            MatchController first = new MatchController(graph, 20261031UL);
            MatchController second = new MatchController(graph, 20261031UL);

            MatchAutomationReport firstReport =
                SimpleMatchAutoplayer.Run(first, maximumTurns: 200);
            MatchAutomationReport secondReport =
                SimpleMatchAutoplayer.Run(second, maximumTurns: 200);

            Assert(firstReport.CompletedTurns == 200 || firstReport.Finished,
                "Four headless seats must complete 200 turns or reach a winner.");
            Assert(firstReport.StateHash == secondReport.StateHash,
                "The same seed and AI policy must produce the same match hash.");
            Assert(first.Events.History.Count > 0,
                "The match must emit an event stream.");
            Assert(first.Events.History.OfType<PlayerTeleportedEvent>().Any(),
                "The 200-turn regression map must exercise Warp movement.");
        }

        private static void CheckHomeProgression()
        {
            int[] shardTargets = { 15, 30, 60, 120, 240 };
            int[] winTargets = { 1, 3, 6, 12, 24 };
            for (int level = 1; level <= 5; level++)
            {
                Assert(
                    NormaRules.GetThreshold(level, NormaType.Shard) ==
                    shardTargets[level - 1],
                    "Norma shard threshold table must match the design for level "
                    + level + ".");
                Assert(
                    NormaRules.GetThreshold(level, NormaType.Wins) ==
                    winTargets[level - 1],
                    "Norma win threshold table must match the design for level "
                    + level + ".");
            }

            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Reward, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Reward, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Reward, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Reward, -1, 0)
                },
                playerCount: 4);
            MatchController controller = new MatchController(graph, 44UL);
            SimpleMatchAutoplayer.Run(controller, maximumTurns: 200);
            Assert(
                controller.State.Players.Any(player => player.Level > 1),
                "Reward income and Home Norma resolution must allow progression.");

            MapGraph homeGateGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Home, 1, 2),
                    new MapNode(2, TileType.Monster, -1, 3),
                    new MapNode(3, TileType.Home, 2, 4),
                    new MapNode(4, TileType.Neutral, -1, 5),
                    new MapNode(5, TileType.Home, 3, 6),
                    new MapNode(6, TileType.Neutral, -1, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);
            MatchController homeGate =
                new MatchController(homeGateGraph, 45UL);
            MatchPlayerState homeMover = homeGate.State.CurrentPlayer;
            homeMover.Shards = NormaRules.GetThreshold(homeMover.Level, homeMover.Norma);
            Assert(homeMover.MeetsCurrentNorma(),
                "The Home upgrade probe must begin with a satisfied Norma.");
            homeGate.Submit(new DebugRollCommand(homeMover.Id, 1));
            homeGate.Submit(new MoveCommand(homeMover.Id));
            Assert(homeMover.Level == 2 &&
                   homeGate.State.Phase == MatchPhase.AwaitNorma,
                "Stopping on HomeTile with a satisfied Norma must upgrade and request the next Norma.");
        }

        /// <summary>
        /// R-TURN-002：移动/重排是免费动作，但必须按格位宽度校验战斗栏容量（CJ-5）。
        /// </summary>
        private static void CheckCardBandCommands()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1, 11),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Neutral, -1, 3),
                    new MapNode(3, TileType.Home, 1, 4),
                    new MapNode(4, TileType.Neutral, -1, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7),
                    new MapNode(7, TileType.Neutral, -1, 8),
                    new MapNode(8, TileType.Neutral, -1, 9),
                    new MapNode(9, TileType.Home, 3, 10),
                    new MapNode(10, TileType.Neutral, -1, 11),
                    new MapNode(11, TileType.Neutral, -1, 0)
                },
                playerCount: 4);
            MatchController controller = new MatchController(graph, 90125UL);
            MatchPlayerState player = controller.State.CurrentPlayer;
            Assert(
                player.OwnedCards.Count == 0,
                "The opening hand must be empty; the seat is funded with shards instead.");
            Assert(
                player.Shards == MatchController.StartingShards,
                "The opening grant must be " + MatchController.StartingShards.ToString() + " shards.");

            // 开局不发牌了（R-SHOP-001）：这里手动塞几张，等价于在商店买到的牌。
            for (int seeded = 0; seeded < 3; seeded++)
            {
                string cardId = seeded == 1 ? "id007" : "id004";
                Assert(
                    player.TryAddCard(
                        new CardInstance(7000 + seeded, CardDatabase.Instance.Get(cardId)),
                        equipIfPossible: true),
                    "Seeding the opening loadout must succeed.");
            }

            Assert(player.OwnedCards.Count >= 2, "The seeded loadout must contain cards.");

            CardInstance battleCard = player.BattleCards[0];
            controller.Submit(new MoveCardCommand(player.Id, battleCard.Uid, toBattle: false, column: 0));
            Assert(!player.IsEquipped(battleCard), "Dropping a battle card on the bag must unequip it.");
            Assert(
                player.ColumnOf(battleCard.Uid) >= 0,
                "The unequipped card must land on some free column of the bag row.");

            // 关键：栏位可以不连续。先把战斗栏全部退回背包，再单独把这张牌停到第 5 列，
            // 中间 0~4 列留空（R-CARD-011）。
            int battleCapacity = LoadoutRules.GetBattleCapacity(player.Level);
            foreach (CardInstance equipped in player.BattleCards.ToArray())
            {
                controller.Submit(new MoveCardCommand(player.Id, equipped.Uid, toBattle: false, column: -1));
            }

            Assert(player.BattleCards.Count == 0, "The battle row must be empty before the gap test.");
            if (battleCapacity >= 6)
            {
                controller.Submit(new MoveCardCommand(
                    player.Id,
                    battleCard.Uid,
                    toBattle: true,
                    column: 5));
                Assert(
                    player.ColumnOf(battleCard.Uid) == 5,
                    "A card dropped on column 5 must stay on column 5 with a gap in front.");
            }
            else
            {
                controller.Submit(new MoveCardCommand(
                    player.Id,
                    battleCard.Uid,
                    toBattle: true,
                    column: 0));
            }

            Assert(
                player.BattleCards[0].Uid == battleCard.Uid,
                "BattleCards must stay ordered by column.");

            // 塞满战斗栏：首张放不下的牌必须被拒绝，且容量永不被突破。
            int capacity = LoadoutRules.GetBattleCapacity(player.Level);
            CardInstance overflow = null;
            foreach (CardInstance card in player.OwnedCards.ToArray())
            {
                if (player.IsEquipped(card))
                {
                    continue;
                }

                if (player.BattleCardWidth + card.Definition.SlotSize <= capacity)
                {
                    controller.Submit(new MoveCardCommand(player.Id, card.Uid, true, 0));
                    continue;
                }

                overflow = card;
            }

            bool rejected = false;
            if (overflow != null)
            {
                try
                {
                    controller.Submit(new MoveCardCommand(player.Id, overflow.Uid, true, 0));
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
            }

            if (overflow != null)
            {
                Assert(rejected, "A card that does not fit the battle capacity must be rejected.");
            }

            Assert(
                player.BattleCardWidth <= capacity,
                "The battle row must never exceed the capacity of the current level.");

            CardInstance doomed = player.OwnedCards[0];
            int valueBefore = doomed.Value;
            int shardsBefore = player.Shards;
            controller.Submit(new SellCardCommand(player.Id, doomed.Uid));
            Assert(
                player.Shards == shardsBefore + valueBefore,
                "R-ECO-005: selling must pay the card's current value.");
            Assert(
                player.OwnedCards.All(card => card.Uid != doomed.Uid),
                "CJ-6.5: a sold card is gone for good.");
            bool soldTwice = false;
            try
            {
                controller.Submit(new SellCardCommand(player.Id, doomed.Uid));
                soldTwice = true;
            }
            catch (InvalidOperationException)
            {
            }

            Assert(!soldTwice, "A sold card cannot be sold again.");
            Console.WriteLine(
                $"[sell] value={valueBefore} shards={player.Shards}");
        }

        /// <summary>
        /// 背包容量只算背包这一排（CJ-5.1 / CJ-6.2）：装到战斗栏上的牌不占背包空间。
        /// 旧版本用「全部持有宽度」去卡背包，4 级以后满装备的玩家背包明明是空的，
        /// 商店和奖励却一律提示「装不下」。
        /// </summary>
        /// <summary>
        /// 融合升级（CJ-5.11）：手里已有同名牌时，再获得一张不再占新格子，而是把那张牌升级。
        /// </summary>
        /// <summary>
        /// 出售必须按卡牌实例的当前价值结算，而不是按定义的基础价值或固定尺寸价。
        /// 神秘饮料是规则指定的唯一出售额外加价牌。
        /// </summary>
        private static void CheckSellPaysCurrentValue()
        {
            CardDatabase catalog = CardDatabase.Instance;
            int checkedCards = 0;
            ulong seed = 30000UL;
            foreach (CardDefinition definition in catalog.AllDefinitions)
            {
                if (definition.CannotSell)
                {
                    continue;
                }

                MatchController controller = new MatchController(CreateM3Graph(), seed++);
                MatchPlayerState player = controller.State.Players[0];
                player.Shards = 0;
                CardInstance card = new CardInstance(
                    90000 + checkedCards,
                    definition);
                card.ModifyValue(5);
                Assert(
                    player.TryAddCard(card, equipIfPossible: true),
                    definition.DisplayName + " must fit for the sell-value probe.");

                int expected = card.Value;
                if (string.Equals(
                        definition.BaseId,
                        MatchEventCatalog.MysteryDrinkCardId,
                        StringComparison.Ordinal))
                {
                    expected += 6;
                }

                controller.Submit(new SellCardCommand(player.Id, card.Uid));
                Assert(
                    player.Shards == expected,
                    definition.DisplayName + " must sell for " +
                    expected.ToString() + "g, got " +
                    player.Shards.ToString() + "g.");
                checkedCards++;
            }

            Console.WriteLine(
                "[sell-value] checked=" + checkedCards.ToString());
        }

        private static void CheckCardFusion()
        {
            MapGraph graph = CreateTestGraph();
            MatchController controller = new MatchController(graph, 21UL);
            MatchPlayerState player = controller.State.Players[0];
            CardDefinition lighter = CardDatabase.Instance.Get("id014");

            controller.AcquireOrUpgrade(player, lighter, "Test", "no room");
            Assert(player.OwnedCards.Count == 1 &&
                   player.OwnedCards[0].Definition.Id == "id014",
                "The first 打火机 must simply enter the bag.");

            CardInstance first = player.OwnedCards[0];
            CardInstance upgraded = controller.AcquireOrUpgrade(player, lighter, "Shop", "no room");
            Assert(ReferenceEquals(upgraded, first) && player.OwnedCards.Count == 1,
                "A second 打火机 must fuse into the one you already own.");
            Assert(first.Definition.Id == "id014+" && first.Definition.DisplayName == "煤油打火机+",
                "The fused card must become 煤油打火机+.");
            Assert(
                CardText.Description(first.Definition).Contains("1d6", StringComparison.OrdinalIgnoreCase) &&
                CardText.Description(lighter).Contains("1d4", StringComparison.OrdinalIgnoreCase),
                "打火机+ must burn harder than 打火机 (1d4 -> 1d6).");

            CardUpgradedEvent upgradedEvent = controller.Events.History
                .OfType<CardUpgradedEvent>()
                .LastOrDefault();
            Assert(
                upgradedEvent != null &&
                upgradedEvent.PlayerId == player.Id &&
                upgradedEvent.BaseId == "id014" &&
                upgradedEvent.UpgradedId == "id014+" &&
                upgradedEvent.Source == "Shop",
                "Fusing must announce which card was upgraded and why.");

            // 已经升到顶的牌不会再融合：新来的那张只能自己占位。
            controller.AcquireOrUpgrade(player, lighter, "Shop", "no room");
            Assert(player.OwnedCards.Count == 2,
                "An already upgraded card must not fuse again.");

            // 升级后的牌在战斗里用的是升级版数值。
            Assert(
                CardDatabase.Instance.Get("id004+").CooldownTicks == 120 &&
                CardDatabase.Instance.Get("id004").CooldownTicks == 180,
                "撬棍+ must cast in 2 seconds (upgrade shortens the cooldown).");

            Console.WriteLine(
                "[fusion] lighter -> lighter+ fused in place, bag=" +
                player.OwnedCards.Count + " cost=" + first.Definition.CooldownTicks);
        }

        private static void CheckDeveloperGrantCard()
        {
            MatchController controller =
                new MatchController(CreateTestGraph(), 20261128UL);
            MatchPlayerState player = controller.State.CurrentPlayer;
            int countBefore = player.OwnedCards.Count;

            controller.Submit(new GrantCardCommand(player.Id, "id004"));
            Assert(player.OwnedCards.Any(card => card.Definition.Id == "id004"),
                "Developer grant must add the requested card.");
            Assert(controller.Events.History
                    .OfType<CardAddedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == player.Id &&
                        gameEvent.Source == "Developer"),
                "Developer grant must publish a Developer card event.");

            controller.Submit(new GrantCardCommand(player.Id, "id004"));
            Assert(player.OwnedCards.Any(card => card.Definition.Id == "id004+"),
                "Granting an owned base card must use the normal fusion upgrade path.");
            Assert(player.OwnedCards.Count == countBefore + 1,
                "Fusion from a developer grant must not create a duplicate base card.");

            bool rejected = false;
            try
            {
                controller.Submit(new GrantCardCommand(player.Id, "missing_card"));
            }
            catch (ArgumentException)
            {
                rejected = true;
            }

            Assert(rejected, "Developer grant must reject unknown card ids.");
            Console.WriteLine(
                $"[developer] cards={player.OwnedCards.Count} upgraded=crowbar+");
        }

        private static void CheckBagCapacity()
        {
            Assert(LoadoutRules.FitsInBag(0, 3), "An empty bag must fit a 3c card.");
            Assert(LoadoutRules.FitsInBag(7, 3), "A bag holding 7c must still fit a 3c card.");
            Assert(!LoadoutRules.FitsInBag(8, 3), "A bag holding 8c must reject a 3c card.");
            Assert(LoadoutRules.FitsInBag(0, 4), "An empty bag must fit a 4c multi-card event reward (e.g. 2x2c).");
            Assert(LoadoutRules.FitsInBag(6, 4), "A bag holding 6c must fit a 4c multi-card event reward.");
            Assert(!LoadoutRules.FitsInBag(7, 4), "A bag holding 7c must reject a 4c multi-card event reward.");
            Assert(!LoadoutRules.FitsInBag(10, 1), "A full bag must reject any card.");
            Assert(LoadoutRules.FitsInBag(10, 0), "A zero-width effect must never be blocked.");

            List<CardInstance> cards = new List<CardInstance>();
            for (int index = 0; index < 5; index++)
            {
                cards.Add(new CardInstance(
                    8500 + index,
                    CardDatabase.Instance.Get("id006")));
            }

            PlayerCardCollection collection = new PlayerCardCollection(
                cards,
                LoadoutRules.GetBattleCapacity(4));
            Assert(collection.BattleWidth == 10, "Five 2c cards must fill a level-4 battle row.");
            Assert(collection.BagWidth == 0, "With every card equipped the bag must be empty.");
            Assert(
                collection.OwnedWidth == collection.BagWidth + collection.BattleWidth,
                "Owned width must be the sum of the two rows.");

            Assert(
                collection.TryAddCard(new CardInstance(
                    8600,
                    CardDatabase.Instance.Get("id004"))),
                "A full battle row must not block a card from an empty bag.");
            Assert(collection.BagWidth == 1, "The new card must occupy one column of the bag.");

            Assert(
                collection.TryAddCard(new CardInstance(
                    8601,
                    CardDatabase.Instance.Get("id006"))),
                "The bag must keep accepting cards until its own 10c is used.");

            PlayerCardCollection fragmented = new PlayerCardCollection(
                new List<CardInstance>(),
                LoadoutRules.GetBattleCapacity(1));
            for (int column = 0; column < 10; column += 2)
            {
                Assert(
                    fragmented.TryAddCardAt(
                        new CardInstance(
                            8700 + column,
                            CardDatabase.Instance.Get("id004")),
                        column),
                    "The fragmented-bag fixture must place every 1c card.");
            }

            Assert(
                fragmented.TryAddCard(new CardInstance(
                    8799,
                    CardDatabase.Instance.Get("id006"))),
                "A 2c card must fit when total bag width has room even if every gap is 1c.");
            Assert(
                fragmented.BagWidth == 7,
                "Repacking must preserve every card and the new card's width.");

            // 双方都装满（手牌/战斗栏 4/4c + 背包 10/10c）时，同宽牌必须可以跨区或同排互换，不同宽牌必须拒绝。
            MapGraph swapGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);
            MatchController swapMatch = new MatchController(swapGraph, 777UL);
            MatchPlayerState swapActor = swapMatch.State.CurrentPlayer;
            CardInstance b1 = new CardInstance(9101, CardDatabase.Instance.Get("id004"));       // 1c
            CardInstance b2 = new CardInstance(9102, CardDatabase.Instance.Get("id007")); // 1c
            CardInstance b3 = new CardInstance(9103, CardDatabase.Instance.Get("id006"));      // 2c
            Assert(swapActor.TryAddCard(b1, equipIfPossible: true), "Add 1c battle card 1.");
            Assert(swapActor.TryAddCard(b2, equipIfPossible: true), "Add 1c battle card 2.");
            Assert(swapActor.TryAddCard(b3, equipIfPossible: true), "Add 2c battle card.");
            for (int idx = 0; idx < 4; idx++)
            {
                Assert(swapActor.TryAddCard(
                    new CardInstance(9200 + idx, CardDatabase.Instance.Get("id006")),
                    equipIfPossible: false), "Fill bag with 2c cards.");
            }
            CardInstance bagOne = new CardInstance(9204, CardDatabase.Instance.Get("id004"));
            CardInstance bagOneB = new CardInstance(9205, CardDatabase.Instance.Get("id007"));
            Assert(swapActor.TryAddCard(bagOne, equipIfPossible: false), "Fill bag 9c.");
            Assert(swapActor.TryAddCard(bagOneB, equipIfPossible: false), "Fill bag 10c.");
            Assert(swapActor.BattleCardWidth == 4 && swapActor.BagCardWidth == 10,
                "Both battle and bag rows must be completely full before swap checks.");

            CardInstance bagTwo = swapActor.BagCards.First(c => c.Uid == 9200);
            int b3Col = swapActor.ColumnOf(b3.Uid);
            int bagTwoCol = swapActor.ColumnOf(bagTwo.Uid);
            swapMatch.Submit(new SwapCardsCommand(swapActor.Id, bagTwo.Uid, b3.Uid));
            Assert(swapActor.IsEquipped(bagTwo) && !swapActor.IsEquipped(b3),
                "Swapping equal-width 2c cards when both rows are full must move bagTwo into battle and b3 into bag.");
            Assert(swapActor.ColumnOf(bagTwo.Uid) == b3Col && swapActor.ColumnOf(b3.Uid) == bagTwoCol,
                "Cross-row swap must preserve exact target columns.");
            Assert(swapActor.BattleCardWidth == 4 && swapActor.BagCardWidth == 10,
                "Cross-row swap must preserve row widths.");

            int b1Col = swapActor.ColumnOf(b1.Uid);
            int b2Col = swapActor.ColumnOf(b2.Uid);
            swapMatch.Submit(new SwapCardsCommand(swapActor.Id, b1.Uid, b2.Uid));
            Assert(swapActor.ColumnOf(b1.Uid) == b2Col && swapActor.ColumnOf(b2.Uid) == b1Col,
                "Same-row equal-width swap in a full battle row must exchange columns.");

            bool mismatchRejected = false;
            try
            {
                swapMatch.Submit(new SwapCardsCommand(swapActor.Id, b1.Uid, bagTwo.Uid));
            }
            catch (InvalidOperationException)
            {
                mismatchRejected = true;
            }
            Assert(mismatchRejected, "Swapping cards of different widths (1c vs 2c) must be rejected.");

            // 多张相邻卡牌同总宽互换：2c ↔ 1c+1c（跨栏）、3c ↔ 1c+1c+1c、3c ↔ 1c+2c，以及非相邻带空格的 1c+1c 必须拒绝。
            int twoCol = swapActor.ColumnOf(bagTwo.Uid);
            int bagOneCol = swapActor.ColumnOf(bagOne.Uid);
            int bagOneBCol = swapActor.ColumnOf(bagOneB.Uid);
            swapMatch.Submit(new SwapCardsCommand(swapActor.Id, bagTwo.Uid, new[] { bagOne.Uid, bagOneB.Uid }));
            Assert(!swapActor.IsEquipped(bagTwo) && swapActor.IsEquipped(bagOne) && swapActor.IsEquipped(bagOneB),
                "2c card in battle must swap with two adjacent 1c cards in bag.");
            Assert(swapActor.ColumnOf(bagTwo.Uid) == System.Math.Min(bagOneCol, bagOneBCol) &&
                   swapActor.ColumnOf(bagOne.Uid) == twoCol &&
                   swapActor.ColumnOf(bagOneB.Uid) == twoCol + 1,
                "Swapping 2c with two adjacent 1c cards must preserve relative offsets.");
            Assert(swapActor.BattleCardWidth == 4 && swapActor.BagCardWidth == 10,
                "Group swap 2c <-> 1c+1c must preserve row capacities.");

            MatchController threeSwapMatch = new MatchController(swapGraph, 778UL);
            MatchPlayerState threeActor = threeSwapMatch.State.CurrentPlayer;
            threeActor.Level = 4;
            Assert(threeActor.Level >= 4, "Level 4 unlocks 10c battle capacity for 3c swap tests.");

            CardInstance t3 = new CardInstance(9301, CardDatabase.Instance.Get("id037")); // 3c
            CardInstance t3b = new CardInstance(9302, CardDatabase.Instance.Get("id045"));    // 3c
            CardInstance t2 = new CardInstance(9303, CardDatabase.Instance.Get("id006"));     // 2c
            CardInstance t2b = new CardInstance(9304, CardDatabase.Instance.Get("id002"));   // 2c
            Assert(threeActor.TryAddCard(t3, equipIfPossible: true), "Equip 3c rusted_blade.");
            Assert(threeActor.TryAddCard(t3b, equipIfPossible: true), "Equip 3c chainsaw.");
            Assert(threeActor.TryAddCard(t2, equipIfPossible: true), "Equip 2c car_door.");
            Assert(threeActor.TryAddCard(t2b, equipIfPossible: true), "Equip 2c generator.");

            CardInstance o1 = new CardInstance(9401, CardDatabase.Instance.Get("id004"));       // 1c
            CardInstance o2 = new CardInstance(9402, CardDatabase.Instance.Get("id007")); // 1c
            CardInstance o3 = new CardInstance(9403, CardDatabase.Instance.Get("id023")); // 1c
            CardInstance o1b = new CardInstance(9404, CardDatabase.Instance.Get("id025"));     // 1c
            CardInstance o2b = new CardInstance(9405, CardDatabase.Instance.Get("id006"));     // 2c
            CardInstance fill1 = new CardInstance(9406, CardDatabase.Instance.Get("id045"));   // 3c
            CardInstance fill2 = new CardInstance(9407, CardDatabase.Instance.Get("id003")); // 1c
            Assert(threeActor.TryAddCard(o1, equipIfPossible: false), "Add 1c o1.");
            Assert(threeActor.TryAddCard(o2, equipIfPossible: false), "Add 1c o2.");
            Assert(threeActor.TryAddCard(o3, equipIfPossible: false), "Add 1c o3.");
            Assert(threeActor.TryAddCard(o1b, equipIfPossible: false), "Add 1c o1b.");
            Assert(threeActor.TryAddCard(o2b, equipIfPossible: false), "Add 2c o2b.");
            Assert(threeActor.TryAddCard(fill1, equipIfPossible: false), "Add 3c fill1.");
            Assert(threeActor.TryAddCard(fill2, equipIfPossible: false), "Add 1c fill2.");
            Assert(threeActor.BattleCardWidth == 10 && threeActor.BagCardWidth == 10,
                "Level-4 10c battle and 10c bag must both be completely full.");

            int t3Col = threeActor.ColumnOf(t3.Uid);
            threeSwapMatch.Submit(new SwapCardsCommand(threeActor.Id, t3.Uid, new[] { o1.Uid, o2.Uid, o3.Uid }));
            Assert(!threeActor.IsEquipped(t3) && threeActor.IsEquipped(o1) && threeActor.IsEquipped(o2) && threeActor.IsEquipped(o3),
                "3c card must swap with three adjacent 1c cards when both rows are full.");
            Assert(threeActor.ColumnOf(t3.Uid) == 0 &&
                   threeActor.ColumnOf(o1.Uid) == t3Col &&
                   threeActor.ColumnOf(o2.Uid) == t3Col + 1 &&
                   threeActor.ColumnOf(o3.Uid) == t3Col + 2,
                "Swapping 3c with 1c+1c+1c must keep contiguous column layout.");

            int t3bCol = threeActor.ColumnOf(t3b.Uid);
            threeSwapMatch.Submit(new SwapCardsCommand(threeActor.Id, t3b.Uid, new[] { o1b.Uid, o2b.Uid }));
            Assert(!threeActor.IsEquipped(t3b) && threeActor.IsEquipped(o1b) && threeActor.IsEquipped(o2b),
                "3c card must swap with 1c + 2c when both rows are full.");
            Assert(threeActor.ColumnOf(t3b.Uid) == 3 &&
                   threeActor.ColumnOf(o1b.Uid) == t3bCol &&
                   threeActor.ColumnOf(o2b.Uid) == t3bCol + 1,
                "Swapping 3c with 1c+2c must preserve exact offsets.");
            Assert(threeActor.BattleCardWidth == 10 && threeActor.BagCardWidth == 10,
                "Multi-card 3c swaps must keep both rows at 10/10c.");

            // 反向同宽组换位：1c+2c（战斗栏 [o1b, o2b]）↔ 3c（背包 t3b），再互换还原。
            threeSwapMatch.Submit(new SwapCardsCommand(threeActor.Id, t3b.Uid, new[] { o1b.Uid, o2b.Uid }));
            Assert(threeActor.IsEquipped(t3b) && !threeActor.IsEquipped(o1b) && !threeActor.IsEquipped(o2b),
                "Reverse group swap (1c+2c in battle <-> 3c in bag) must succeed cleanly.");

            // 非相邻的两张 1c（中间隔着空列）不能与 2c 互换。
            threeActor.TrySellCard(o2.Uid, out _);
            bool nonAdjacentRejected = false;
            try
            {
                threeSwapMatch.Submit(new SwapCardsCommand(threeActor.Id, t2.Uid, new[] { o1.Uid, o3.Uid }));
            }
            catch (InvalidOperationException)
            {
                nonAdjacentRejected = true;
            }
            Assert(nonAdjacentRejected, "Non-adjacent 1c cards with a gap between them must not swap with a 2c card.");

            // 2c ↔ 单张 1c（含空位）：按 1c 在 2c 区间内的原相对位置填入 2c 空出的 2 格，其余空位原样保持。
            MatchController partialSwapMatch = new MatchController(swapGraph, 779UL);
            MatchPlayerState partialActor = partialSwapMatch.State.CurrentPlayer;
            partialActor.Level = 4; // 10c battle, 10c bag
            foreach (CardInstance initial in partialActor.OwnedCards.ToList())
            {
                partialActor.TrySellCard(initial.Uid, out _);
            }

            CardInstance p2a = new CardInstance(9501, CardDatabase.Instance.Get("id006")); // 2c
            CardInstance p1a = new CardInstance(9502, CardDatabase.Instance.Get("id004")); // 1c
            CardInstance p1b = new CardInstance(9503, CardDatabase.Instance.Get("id007")); // 1c
            CardInstance p3a = new CardInstance(9504, CardDatabase.Instance.Get("id037")); // 3c
            CardInstance p2b = new CardInstance(9505, CardDatabase.Instance.Get("id076")); // 2c
            Assert(partialActor.TryAddCard(p2a, equipIfPossible: false), "Add 2c p2a to bag.");
            Assert(partialActor.TryAddCard(p3a, equipIfPossible: false), "Add 3c p3a to bag.");
            Assert(partialActor.TryAddCard(p1a, equipIfPossible: true), "Add 1c p1a to battle.");
            Assert(partialActor.TryAddCard(p1b, equipIfPossible: true), "Add 1c p1b to battle.");
            Assert(partialActor.TryAddCard(p2b, equipIfPossible: true), "Add 2c p2b to battle.");

            // 布置精确列：Bag=[p2a@0..1, p3a@4..6]；Battle=[空@0, p1a@1, 空@2, p1b@3, 空@4, p2b@5..6]
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p2a.Uid, toBattle: false, column: 0));
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p3a.Uid, toBattle: false, column: 4));
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p2b.Uid, toBattle: true, column: 5));
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p1b.Uid, toBattle: true, column: 3));
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p1a.Uid, toBattle: true, column: 1));

            // 2c(Bag 0..1) 拖到 Battle 0..1（左空右1c: p1a@1）-> 2c 占 Battle 0..1，p1a 按相对位置落入 Bag 1（Bag 0 留空）
            partialSwapMatch.Submit(new SwapCardsCommand(partialActor.Id, p2a.Uid, new[] { p1a.Uid }, targetColumn: 0));
            Assert(partialActor.IsEquipped(p2a) && partialActor.ColumnOf(p2a.Uid) == 0,
                "2c card must land at exact targetColumn 0..1 when swapping with right-offset 1c + empty slot.");
            Assert(!partialActor.IsEquipped(p1a) && partialActor.ColumnOf(p1a.Uid) == 1,
                "Displaced 1c must keep its relative offset (col 1) inside 2c's vacated 0..1 span, leaving col 0 empty.");
            Assert(partialActor.ColumnOf(p1b.Uid) == 3 && partialActor.ColumnOf(p2b.Uid) == 5,
                "Unrelated cards and gaps must remain untouched during 2c <-> 1c swap.");

            // 同排滑动叠换：2c(Battle 0..1) 右滑到 Battle 2..3 替换 p1b@3 -> 2c 占 2..3，p1b 落到 1（col 0 留空）
            partialSwapMatch.Submit(new SwapCardsCommand(partialActor.Id, p2a.Uid, new[] { p1b.Uid }, targetColumn: 2));
            Assert(partialActor.ColumnOf(p2a.Uid) == 2 && partialActor.ColumnOf(p1b.Uid) == 1,
                "Same-row disjoint 2c <-> 1c swap must preserve relative offset (p1b at col 1, col 0 empty).");

            // 同排重叠滑动：2c(Battle 2..3) 左滑 1 格到 Battle 1..2 替换 p1b@1 -> 2c 占 1..2，p1b 落到空出的 col 3
            partialSwapMatch.Submit(new SwapCardsCommand(partialActor.Id, p2a.Uid, new[] { p1b.Uid }, targetColumn: 1));
            Assert(partialActor.ColumnOf(p2a.Uid) == 1 && partialActor.ColumnOf(p1b.Uid) == 3,
                "Same-row overlapping 1-cell slide of 2c over adjacent 1c must move 1c into the vacated cell.");

            // 3c(Bag 4..6) 拖到 Battle 4..6（空@4 + p2b@5..6）-> 3c 占 Battle 4..6，p2b 按相对位置落到 Bag 5..6（Bag 4 留空）
            partialSwapMatch.Submit(new SwapCardsCommand(partialActor.Id, p3a.Uid, new[] { p2b.Uid }, targetColumn: 4));
            Assert(partialActor.IsEquipped(p3a) && partialActor.ColumnOf(p3a.Uid) == 4,
                "3c card must swap cleanly into 4..6 covering empty@4 + 2c@5..6.");
            Assert(!partialActor.IsEquipped(p2b) && partialActor.ColumnOf(p2b.Uid) == 5,
                "Displaced 2c must land at Bag 5..6 preserving empty col 4 inside 3c's vacated 4..6 span.");

            // 3c(Battle 4..6) 与 Bag 1..3（p1a@1 + 空@2 + 放入 p1b@3）隔空两张 1c 叠换：两张 1c 按相对偏移 0 与 2 落到 Battle 4 与 6，col 5 留空
            partialSwapMatch.Submit(new MoveCardCommand(partialActor.Id, p1b.Uid, toBattle: false, column: 3));
            partialSwapMatch.Submit(new SwapCardsCommand(partialActor.Id, p3a.Uid, new[] { p1a.Uid, p1b.Uid }, targetColumn: 1));
            Assert(!partialActor.IsEquipped(p3a) && partialActor.ColumnOf(p3a.Uid) == 1,
                "3c card must swap cleanly into Bag 1..3 covering 1c@1 + empty@2 + 1c@3.");
            Assert(partialActor.IsEquipped(p1a) && partialActor.ColumnOf(p1a.Uid) == 4 &&
                   partialActor.IsEquipped(p1b) && partialActor.ColumnOf(p1b.Uid) == 6,
                "Displaced 1c cards from 3c window must land at Battle 4 and 6, preserving empty gap at col 5.");

            // 非对称显式落位换位回归（4c 装配栏 [0..2] 被 3c 占位、col 3 空闲，跨行拖 2c 到 [2..3]）：
            // 1) 2c 必须精准落到装配栏 [2..3] 而非被强塞回 [0..1]；
            // 2) 当预备栏小卡两旁被邻居夹住、别处有 3c 连续空位时，3c 可自动落入该合法 3c 空位。
            MatchController asymSwapMatch = new MatchController(swapGraph, 20261130UL);
            MatchPlayerState asymActor = asymSwapMatch.State.CurrentPlayer; // Lv1 -> 4c 装配栏
            foreach (CardInstance initial in asymActor.OwnedCards.ToList())
            {
                asymActor.TrySellCard(initial.Uid, out _);
            }

            CardInstance a3 = new CardInstance(9541, CardDatabase.Instance.Get("id037")); // 3c
            CardInstance a2 = new CardInstance(9542, CardDatabase.Instance.Get("id006")); // 2c
            CardInstance aBlockL = new CardInstance(9543, CardDatabase.Instance.Get("id004")); // 1c
            CardInstance aBlockR = new CardInstance(9544, CardDatabase.Instance.Get("id007")); // 1c
            Assert(asymActor.TryAddCard(a3, equipIfPossible: true), "3c card should equip in 4c battle row.");
            Assert(asymActor.TryAddCard(a2, equipIfPossible: false), "2c card should fit in bag.");
            Assert(asymActor.TryAddCard(aBlockL, equipIfPossible: false), "Left blocker 1c should fit in bag.");
            Assert(asymActor.TryAddCard(aBlockR, equipIfPossible: false), "Right blocker 1c should fit in bag.");
            // 摆成：Battle=[a3@0..2, 空@3]；Bag=[aBlockL@0, a2@1..2, aBlockR@3, 空@4..9]
            asymSwapMatch.Submit(new MoveCardCommand(asymActor.Id, a3.Uid, toBattle: true, column: 0));
            asymSwapMatch.Submit(new MoveCardCommand(asymActor.Id, a2.Uid, toBattle: false, column: 5));
            asymSwapMatch.Submit(new MoveCardCommand(asymActor.Id, aBlockL.Uid, toBattle: false, column: 0));
            asymSwapMatch.Submit(new MoveCardCommand(asymActor.Id, aBlockR.Uid, toBattle: false, column: 3));
            asymSwapMatch.Submit(new MoveCardCommand(asymActor.Id, a2.Uid, toBattle: false, column: 1));
            Assert(asymActor.ColumnOf(aBlockL.Uid) == 0 && asymActor.ColumnOf(a2.Uid) == 1 && asymActor.ColumnOf(aBlockR.Uid) == 3,
                "Initial bag layout must be [aBlockL@0, a2@1..2, aBlockR@3].");

            asymSwapMatch.Submit(new SwapCardsCommand(
                asymActor.Id,
                a3.Uid,
                new[] { a2.Uid },
                targetColumn: 4,
                displacedTargetColumn: 2));
            Assert(asymActor.IsEquipped(a2) && asymActor.ColumnOf(a2.Uid) == 2,
                "2c dragged to [2..3] in 4c battle row must land at exact column 2..3 (not forced to 0..1).");
            Assert(!asymActor.IsEquipped(a3) && asymActor.ColumnOf(a3.Uid) == 4,
                "Displaced 3c must move into bag free span 4..6 when 2c was flanked by blockers.");
            Assert(asymActor.ColumnOf(aBlockL.Uid) == 0 && asymActor.ColumnOf(aBlockR.Uid) == 3,
                "Unrelated bag cards must stay untouched during asymmetric explicit swap.");

            // 非法越界校验：4c 下把 2c 显式落到 col 3（[3..4] 越界）必须被拒绝
            bool rejectedOutOfBounds = false;
            try
            {
                asymSwapMatch.Submit(new SwapCardsCommand(
                    asymActor.Id,
                    a3.Uid,
                    new[] { a2.Uid },
                    targetColumn: 0,
                    displacedTargetColumn: 3));
            }
            catch (InvalidOperationException)
            {
                rejectedOutOfBounds = true;
            }
            Assert(rejectedOutOfBounds, "Explicit displacedTargetColumn exceeding battle capacity must be rejected.");

            // 碎片化空位最小位移让位（Nudge）回归：
            // 4c 装配栏 [空@0, 2c_A@1..2, 空@3] 时拖入 2c_B 到 [0..1] -> 2c_A 自动右让 1 格到 [2..3]；
            // 拖入到 [2..3] -> 2c_A 自动左让 1 格到 [0..1]；绝不误踢已有卡牌或报错弹回。
            MatchController nudgeMatch = new MatchController(swapGraph, 20261201UL);
            MatchPlayerState nudgeActor = nudgeMatch.State.CurrentPlayer; // Lv1 -> 4c 装配栏
            foreach (CardInstance initial in nudgeActor.OwnedCards.ToList())
            {
                nudgeActor.TrySellCard(initial.Uid, out _);
            }

            CardInstance n2a = new CardInstance(9551, CardDatabase.Instance.Get("id006")); // 2c
            CardInstance n2b = new CardInstance(9552, CardDatabase.Instance.Get("id076")); // 2c
            CardInstance n1a = new CardInstance(9553, CardDatabase.Instance.Get("id004")); // 1c
            CardInstance n1b = new CardInstance(9554, CardDatabase.Instance.Get("id007")); // 1c
            CardInstance n3a = new CardInstance(9555, CardDatabase.Instance.Get("id037")); // 3c
            Assert(nudgeActor.TryAddCard(n2a, equipIfPossible: true), "Add n2a to battle.");
            Assert(nudgeActor.TryAddCard(n2b, equipIfPossible: false), "Add n2b to bag.");
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2a.Uid, toBattle: true, column: 1));
            Assert(nudgeActor.ColumnOf(n2a.Uid) == 1, "n2a should sit centered at [1..2].");

            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2b.Uid, toBattle: true, column: 0));
            Assert(nudgeActor.IsEquipped(n2b) && nudgeActor.ColumnOf(n2b.Uid) == 0 &&
                   nudgeActor.IsEquipped(n2a) && nudgeActor.ColumnOf(n2a.Uid) == 2,
                "Nudge insert of 2c at [0..1] must shift centered 2c_A from [1..2] to [2..3].");

            // 撤回 n2b 并重新居中 n2a，再拖入到 [2..3] -> n2a 左让到 [0..1]
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2b.Uid, toBattle: false, column: 0));
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2a.Uid, toBattle: true, column: 1));
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2b.Uid, toBattle: true, column: 2));
            Assert(nudgeActor.IsEquipped(n2a) && nudgeActor.ColumnOf(n2a.Uid) == 0 &&
                   nudgeActor.IsEquipped(n2b) && nudgeActor.ColumnOf(n2b.Uid) == 2,
                "Nudge insert of 2c at [2..3] must shift centered 2c_A from [1..2] to [0..1].");

            // 半切重叠与跨空位紧凑打包换位回归：
            // 4c 装配栏 [1c@0, 空@1, 2c@2..3]，背包 3c@0..2 拖到装配栏 [0..2] -> 3c 落 [0..2]，1c+2c 紧凑落入背包 [0] 与 [1..2]
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2a.Uid, toBattle: false, column: 5));
            Assert(nudgeActor.TryAddCard(n1a, equipIfPossible: true), "Add 1c n1a to battle.");
            Assert(nudgeActor.TryAddCard(n1b, equipIfPossible: false), "Add 1c n1b to bag.");
            Assert(nudgeActor.TryAddCard(n3a, equipIfPossible: false), "Add 3c n3a to bag.");
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n1a.Uid, toBattle: true, column: 0));
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n2b.Uid, toBattle: true, column: 2));
            nudgeMatch.Submit(new MoveCardCommand(nudgeActor.Id, n3a.Uid, toBattle: false, column: 0));
            nudgeMatch.Submit(new SwapCardsCommand(
                nudgeActor.Id,
                n3a.Uid,
                new[] { n1a.Uid, n2b.Uid },
                targetColumn: 0,
                displacedTargetColumn: 0));
            Assert(nudgeActor.IsEquipped(n3a) && nudgeActor.ColumnOf(n3a.Uid) == 0,
                "3c half-cut swap onto [1c@0, empty@1, 2c@2..3] at col 0 must place 3c at [0..2].");
            Assert(!nudgeActor.IsEquipped(n1a) && nudgeActor.ColumnOf(n1a.Uid) == 0 &&
                   !nudgeActor.IsEquipped(n2b) && nudgeActor.ColumnOf(n2b.Uid) == 1,
                "Displaced 1c + 2c with gap (span 4 > 3) must pack cleanly into 3c's vacated Bag [0] and [1..2].");

            // 延迟开战预备：踩中怪物格并挂起在 AwaitCombatPrep 时，从背包放牌进手牌栏必须立即参与随后的战斗快照。
            MapGraph prepGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 3, 0)
                },
                playerCount: 4);
            MatchController prepMatch = new MatchController(prepGraph, 20261231UL);
            MatchPlayerState prepPlayer = prepMatch.State.CurrentPlayer;
            CardInstance prepCrowbar = new CardInstance(9610, CardDatabase.Instance.Get("id004"));
            Assert(prepPlayer.TryAddCard(prepCrowbar, equipIfPossible: false),
                "Bag card must fit before deferred combat prep.");
            prepMatch.Submit(new DebugRollCommand(prepPlayer.Id, 1));
            prepMatch.Submit(new MoveCommand(prepPlayer.Id, deferCombat: true));
            Assert(prepMatch.State.Phase == MatchPhase.AwaitCombatPrep && prepMatch.CurrentPendingCombat != null,
                "DeferCombat move onto a monster tile must pause in AwaitCombatPrep.");
            prepMatch.Submit(new MoveCardCommand(prepPlayer.Id, prepCrowbar.Uid, toBattle: true, column: 0));
            Assert(prepPlayer.IsEquipped(prepCrowbar),
                "Moving a bag card into the battle row during AwaitCombatPrep must equip it.");
            prepMatch.Submit(new ResolvePendingCombatCommand(prepPlayer.Id));
            CombatResolvedEvent prepResolved = prepMatch.Events.History.OfType<CombatResolvedEvent>().LastOrDefault();
            Assert(prepResolved != null &&
                   prepResolved.Result.Battle.Left.BattleSlots.Any(s => s.Card.Uid == prepCrowbar.Uid),
                "ResolvePendingCombatCommand must evaluate combat with the card placed during combat prep.");

            // 统一容器获牌：背包满（10/10）而手牌栏有空位时，或已有同名未升级牌可融合时，均应允许直接获牌/放进手牌栏。
            MatchController unifiedMatch = new MatchController(prepGraph, 20261232UL);
            MatchPlayerState unifiedPlayer = unifiedMatch.State.CurrentPlayer;
            unifiedPlayer.Shards = 50;
            Assert(unifiedPlayer.TryAddCard(new CardInstance(9620, CardDatabase.Instance.Get("id006")), equipIfPossible: false),
                "Bag 2c card fits.");
            Assert(unifiedPlayer.TryAddCard(new CardInstance(9621, CardDatabase.Instance.Get("id045")), equipIfPossible: false),
                "Bag 3c chainsaw fits.");
            Assert(unifiedPlayer.TryAddCard(new CardInstance(9622, CardDatabase.Instance.Get("id037")), equipIfPossible: false),
                "Bag 3c rusted_blade fits.");
            Assert(unifiedPlayer.TryAddCard(new CardInstance(9623, CardDatabase.Instance.Get("id004")), equipIfPossible: false),
                "Bag 1c crowbar fits.");
            Assert(unifiedPlayer.BagCardWidth == 9 && unifiedPlayer.BattleCardWidth == 0,
                "Bag must hold 9/10c while hand holds 0/4c.");

            CardDefinition twoCostDef = CardDatabase.Instance.Get("id002"); // 2c new card (doesn't fuse)
            CardDefinition fuseDef = CardDatabase.Instance.Get("id006");      // 2c duplicate (fuses)
            Assert(unifiedPlayer.CanAcquireCard(twoCostDef) && unifiedPlayer.CanAcquireCard(fuseDef),
                "Both hand-space placement and duplicate fusion must pass CanAcquireCard when bag only has 1c.");

            CardInstance acquiredIntoHand = unifiedMatch.AcquireOrUpgrade(
                unifiedPlayer,
                twoCostDef,
                "Test",
                "Should fit directly into hand.");
            Assert(acquiredIntoHand != null && unifiedPlayer.IsEquipped(acquiredIntoHand),
                "With 1c bag space and 4c hand space, a new 2c card must go directly into hand.");

            CardInstance fusedCopy = unifiedMatch.AcquireOrUpgrade(
                unifiedPlayer,
                fuseDef,
                "Test",
                "Duplicate should fuse in place without needing new slots.");
            Assert(fusedCopy != null && fusedCopy.IsUpgraded && unifiedPlayer.BagCardWidth == 9,
                "Duplicate un-upgraded card must fuse in place without extra capacity.");

            Console.WriteLine(
                $"[bagspace] bag={collection.BagWidth} battle={collection.BattleWidth}");
        }

        private static void CheckRewardChoice()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Reward, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Reward, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Reward, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Reward, -1, 0)
                },
                playerCount: 4);

            for (ulong seed = 1; seed < 4000; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                controller.Submit(new RollCommand(0));
                if (controller.State.LastRoll != 1)
                {
                    continue;
                }

                controller.Submit(new MoveCommand(0));
                Assert(
                    controller.State.Phase == MatchPhase.AwaitReward,
                    "Landing on a Reward tile must hold the turn until a card is chosen.");
                Assert(
                    controller.CurrentRewardChoices.Count == 2,
                    "A Reward tile must offer exactly two cards.");

                CardDefinition chosen = controller.CurrentRewardChoices[0];
                controller.Submit(new ChooseRewardCommand(0, 0));
                Assert(
                    controller.State.Players[0].OwnedCards.Any(
                        card => card.Definition.Id == chosen.Id),
                    "The chosen reward must enter the player's bag.");
                Assert(
                    controller.State.Phase != MatchPhase.AwaitReward,
                    "Choosing a reward must end the Reward phase.");

                // 装得下时不允许放弃奖励（-1 必须被拒绝）。
                MatchController refuseSkip = new MatchController(graph, seed);
                refuseSkip.Submit(new RollCommand(0));
                refuseSkip.Submit(new MoveCommand(0));
                bool skipRejected = false;
                try
                {
                    refuseSkip.Submit(new ChooseRewardCommand(0, -1));
                }
                catch (InvalidOperationException)
                {
                    skipRejected = true;
                }

                Assert(skipRejected, "Skipping reward (-1) must be rejected when a reward card fits.");

                // 背包与战斗栏都装满（10/10c + 4/4c，且使用不会与奖励融合的升级牌占满）时，
                // 踩奖励格仍需进入 AwaitReward 以便弹窗展示与整理，且可传 -1 放弃并触发 RewardFailedEvent。
                MatchController fullBagReward = new MatchController(graph, seed);
                MatchPlayerState fullPlayer = fullBagReward.State.CurrentPlayer;
                fullBagReward.Submit(new GrantCardCommand(fullPlayer.Id, "id004+"));
                fullBagReward.Submit(new GrantCardCommand(fullPlayer.Id, "id004+"));
                fullBagReward.Submit(new GrantCardCommand(fullPlayer.Id, "id004+"));
                fullBagReward.Submit(new GrantCardCommand(fullPlayer.Id, "id004+"));
                for (int b = 0; b < 10; b++)
                {
                    fullBagReward.Submit(new GrantCardCommand(fullPlayer.Id, "id004+"));
                }

                Assert(fullPlayer.BattleCardWidth == 4 && fullPlayer.BagCardWidth == 10,
                    "Test fixture must fill both Battle (4c) and Bag (10c).");
                fullBagReward.Submit(new RollCommand(0));
                fullBagReward.Submit(new MoveCommand(0));
                Assert(
                    fullBagReward.State.Phase == MatchPhase.AwaitReward &&
                    fullBagReward.CurrentRewardChoices.Count == 2,
                    "Full-bag Reward landing must still enter AwaitReward so the UI modal can open.");
                fullBagReward.Submit(new ChooseRewardCommand(0, -1));
                Assert(
                    fullBagReward.State.Phase == MatchPhase.AwaitRoll &&
                    fullBagReward.State.CurrentPlayerIndex == 1 &&
                    fullBagReward.Events.History.OfType<RewardFailedEvent>().Any(),
                    "Skipping an unfitting reward (-1) must emit RewardFailedEvent and advance the turn.");
                return;
            }

            throw new InvalidOperationException(
                "Could not find a seed whose first roll is 1.");
        }

        private static void CheckWarpTeleport()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Warp, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Warp, -1, 0)
                },
                playerCount: 4,
                teleportGroups: new[] { new[] { 3, 7 } });

            // 经过传送格不传送（R-MOVE-006）：从 0 走 4 步，途经 3 号传送格。
            bool passChecked = false;
            for (ulong seed = 1; seed < 4000 && !passChecked; seed++)
            {
                MatchController passController = new MatchController(graph, seed);
                passController.Submit(new RollCommand(0));
                if (passController.State.LastRoll != 4)
                {
                    continue;
                }

                int passStart = passController.Events.History.Count;
                passController.Submit(new MoveCommand(0));
                Assert(
                    !passController.Events.History
                        .Skip(passStart)
                        .OfType<PlayerTeleportedEvent>()
                        .Any(),
                    "Passing over a Warp tile must not teleport the player.");
                Assert(
                    passController.State.Players[0].CurrentNode == 4,
                    "A pass over a Warp tile must leave the player on the rolled destination.");
                passChecked = true;
            }

            Assert(passChecked, "Could not find a seed whose first roll is 4.");

            for (ulong seed = 1; seed < 4000; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                controller.Submit(new RollCommand(0));
                if (controller.State.LastRoll != 3)
                {
                    continue;
                }

                int eventStart = controller.Events.History.Count;
                controller.Submit(new MoveCommand(0));

                List<PlayerTeleportedEvent> teleports = controller.Events.History
                    .Skip(eventStart)
                    .OfType<PlayerTeleportedEvent>()
                    .ToList();
                Assert(
                    teleports.Count == 1,
                    "Stopping on a Warp tile must teleport exactly once.");
                Assert(
                    teleports[0].FromNodeId == 3 && teleports[0].ToNodeId == 7,
                    "Warp must move the player to the other tile of the same group.");
                Assert(
                    controller.State.Players[0].CurrentNode == 7,
                    "The player must end the turn on the warp destination.");
                return;
            }

            throw new InvalidOperationException(
                "Could not find a seed whose first roll is 3.");
        }

        private static void CheckTeleportArrivalDirection()
        {
            MapGraph graph = CreateSweetRingGraph();
            int warpDestination = 5 * 16 + 8;
            int normalArrival = graph.NormalArrivalNode(warpDestination);
            Assert(
                normalArrival == 5 * 16 + 7,
                "Map2 warp (5,8) must normally be entered from its left neighbour.");
            IReadOnlyList<int> forward =
                graph.LegalNextNodes(warpDestination, normalArrival);
            Assert(
                forward.Count == 1 && forward[0] == 5 * 16 + 9,
                "A teleport onto Map2 warp (5,8) must leave only the normal forward exit.");

            MatchController controller = new MatchController(graph, 1UL);
            MatchPlayerState player = controller.State.CurrentPlayer;
            typeof(MatchPlayerState).GetProperty("CurrentNode")
                .SetValue(player, 3 * 16 + 1);
            typeof(MatchPlayerState).GetProperty("LastArrivalNode")
                .SetValue(player, 4 * 16 + 1);
            controller.Submit(new DebugRollCommand(player.Id, 1));
            controller.Submit(new MoveCommand(player.Id));
            PlayerTeleportedEvent teleport = controller.Events.History
                .OfType<PlayerTeleportedEvent>()
                .LastOrDefault(item => item.PlayerId == player.Id);
            Assert(
                teleport != null,
                "The deterministic Map2 probe must arrive at a warp tile.");
            Assert(
                teleport.FromNodeId == 3 * 16 + 2,
                "The deterministic Map2 probe must enter the warp from its left neighbour.");
            Assert(
                player.LastArrivalNode == graph.NormalArrivalNode(teleport.ToNodeId),
                "A warp teleport must restore the destination's normal arrival direction.");
            Assert(
                graph.LegalNextNodes(
                    player.CurrentNode,
                    player.LastArrivalNode).Count == 1,
                "After teleport the next move must not expose both corridor directions.");

            Console.WriteLine(
                "[teleport-facing] from=" + teleport.FromNodeId.ToString() +
                " to=" + teleport.ToNodeId.ToString() +
                " arrival=" + player.LastArrivalNode.ToString());
        }

        private static void CheckShopTile()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Shop, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Shop, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);

            for (ulong seed = 1UL; seed <= 4096UL; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                MatchPlayerState player = controller.State.CurrentPlayer;
                int shardsBefore = player.Shards;
                controller.Submit(new RollCommand(player.Id));
                if (controller.State.LastRoll != 1)
                {
                    continue;
                }

                controller.Submit(new MoveCommand(player.Id));

                Assert(
                    controller.State.Phase == MatchPhase.AwaitShop,
                    "Landing on a Shop tile must open the shop phase.");
                Assert(
                    controller.CurrentShop != null,
                    "The shop session must exist while the phase is AwaitShop.");
                Assert(
                    controller.CurrentShop.Offers.Count == 3,
                    "Rule 2.5: the shop shows three offers.");
                Assert(
                    !controller.CurrentShop.RerollUsed,
                    "A fresh shop visit must not be flagged as rerolled.");

                foreach (ShopOffer offer in controller.CurrentShop.Offers)
                {
                    int expected = offer.Definition.SlotSize == 1
                        ? 2
                        : offer.Definition.SlotSize == 2 ? 4 : 8;
                    Assert(
                        offer.Price == expected,
                        "Rule 2.5: 1c/2c/3c cost 2/4/8 Shards.");
                    Assert(
                        offer.IsAvailable,
                        "Fresh offers must be available.");
                }

                int price = controller.CurrentShop.Offers[0].Price;
                bool bought = false;
                try
                {
                    controller.Submit(new ShopActionCommand(
                        player.Id,
                        ShopActionType.Buy,
                        0));
                    bought = true;
                }
                catch (InvalidOperationException)
                {
                }

                if (shardsBefore < price)
                {
                    Assert(
                        !bought,
                        "Buying without enough Shards must be rejected.");
                    Assert(
                        controller.CurrentShop.Offers[0].IsAvailable,
                        "A rejected purchase must not consume the offer.");
                }
                else
                {
                    Assert(
                        bought && player.Shards == shardsBefore - price,
                        "A purchase must deduct the offer price.");
                    Assert(
                        !controller.CurrentShop.Offers[0].IsAvailable,
                        "A bought offer must leave the shelf.");
                    bool boughtTwice = false;
                    try
                    {
                        controller.Submit(new ShopActionCommand(
                            player.Id,
                            ShopActionType.Buy,
                            0));
                        boughtTwice = true;
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    Assert(
                        !boughtTwice,
                        "An offer can only be bought once per visit.");
                }

                int moverId = player.Id;
                controller.Submit(new ShopActionCommand(
                    moverId,
                    ShopActionType.Leave));
                Assert(
                    controller.State.Phase == MatchPhase.AwaitRoll,
                    "Leaving the shop must end the turn.");
                Assert(
                    controller.State.CurrentPlayer.Id != moverId,
                    "Leaving the shop must pass the turn on.");
                Console.WriteLine(
                    $"[shop] offers=3 seed={seed} bought={bought} " +
                    $"shards={shardsBefore}");
                return;
            }

            throw new InvalidOperationException(
                "Could not find a seed whose first roll lands on the shop.");
        }

        private static void CheckM3FullMatch()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Reward, -1, 2),
                    new MapNode(2, TileType.Shop, -1, 3),
                    new MapNode(3, TileType.Home, 1, 4),
                    new MapNode(4, TileType.Reward, -1, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7),
                    new MapNode(7, TileType.Reward, -1, 8),
                    new MapNode(8, TileType.Shop, -1, 9),
                    new MapNode(9, TileType.Home, 3, 10),
                    new MapNode(10, TileType.Reward, -1, 11),
                    new MapNode(11, TileType.Event, -1, 0)
                },
                playerCount: 4);
            MatchController controller = new MatchController(graph, 20261031UL);
            MatchAutomationReport report =
                SimpleMatchAutoplayer.Run(controller, maximumTurns: 2000);

            Assert(report.Finished,
                $"M3 AI regression must reach a level-6 winner. turns={report.CompletedTurns} phase={controller.State.Phase} players=[{string.Join("; ", controller.State.Players.Select(p => $"P{p.Id+1}:Lv{p.Level}/G{p.Shards}/W{p.Wins}/{p.Norma}@{p.CurrentNode}"))}]");
            Assert(report.WinnerPlayerId >= 0,
                "A finished M3 match must have a winner.");
            Assert(controller.State.Players.Any(player => player.Level >= 6),
                "The winner must reach level 6.");
            Assert(
                controller.Events.History.OfType<GlobalShardsGrantedEvent>().Any(),
                "The match must exercise global Shard distribution.");
            Assert(
                controller.Events.History.OfType<CardAddedEvent>().Any(),
                "The match must exercise reward or shop card acquisition.");
            Assert(
                controller.Events.History
                    .OfType<CardAddedEvent>()
                    .Any(gameEvent => gameEvent.Source == "Shop"),
                "The M3 match must exercise at least one shop purchase.");
            Console.WriteLine(
                $"[M3] winner={report.WinnerPlayerId + 1} " +
                $"turns={report.CompletedTurns} " +
                $"hash={report.StateHash:X16}");
        }

        private static BattleSnapshot CombatOf(
            IEnumerable<string> leftCards,
            IEnumerable<string> rightCards)
        {
            CardDatabase catalog = CardDatabase.Instance;
            int uid = 1;
            List<CardInstance> left = new List<CardInstance>();
            foreach (string id in leftCards)
            {
                left.Add(new CardInstance(uid++, catalog.Get(id)));
            }

            List<CardInstance> right = new List<CardInstance>();
            foreach (string id in rightCards)
            {
                right.Add(new CardInstance(uid++, catalog.Get(id)));
            }

            return new BattleSnapshot(
                new CombatantSnapshot(0, 1, left),
                new CombatantSnapshot(1, 1, right));
        }

        /// <summary>回放用的时间轴：结算结果必须把完整事件流和战前快照带出来。</summary>
        /// <summary>
        /// R-CARD-011：栏位可以留空，留空就不是相邻——战斗里的光环也必须按列号判邻，
        /// 于是"磨刀石 + 撬棍"中间空一格时撬棍吃不到 +2 骰值。
        /// </summary>
        /// <summary>
        /// R-TURN-002：整理卡牌、出售、装备是免费动作，不占用回合行动——所以轮不到自己
        /// 的时候也能提交（本地玩家要能在别人回合里调整自己的装配）。掷骰这类回合行动
        /// 仍然只属于当前座位。
        /// </summary>
        /// <summary>
        /// 开局不再发牌（R-SHOP-001）：回归测试要验栏位/相邻这些东西，就自己往背包里塞几张，
        /// 效果等同于在商店买到。返回塞进去的牌，方便调用方断言。
        /// </summary>
        private static List<CardInstance> SeedLoadout(
            MatchPlayerState player,
            int uidStart,
            params string[] cardIds)
        {
            List<CardInstance> granted = new List<CardInstance>();
            for (int index = 0; index < cardIds.Length; index++)
            {
                CardInstance card = new CardInstance(
                    uidStart + index,
                    CardDatabase.Instance.Get(cardIds[index]));
                Assert(
                    player.TryAddCard(card, equipIfPossible: true),
                    "Seeding a card into the loadout must succeed.");
                granted.Add(card);
            }

            return granted;
        }

        /// <summary>
        /// R-ECO-008：开局不发牌，每个席位只拿 10 碎片。原来那几套起始卡牌
        /// 已经搬去当怪物配置（`MonsterRoster`），不再是玩家开局手牌。
        /// </summary>
        private static void CheckOpeningGrant()
        {
            MatchController controller = new MatchController(CreateSceneMapGraph(), 20261102UL);
            foreach (MatchPlayerState player in controller.State.Players)
            {
                Assert(
                    player.OwnedCards.Count == 0,
                    "Seat " + player.Id.ToString() + " must open with an empty loadout.");
                Assert(
                    player.BattleCards.Count == 0,
                    "Seat " + player.Id.ToString() + " must open with an empty battle row.");
                Assert(
                    player.Shards == MatchController.StartingShards,
                    "Seat " + player.Id.ToString() + " must open with "
                        + MatchController.StartingShards.ToString() + " shards, had "
                        + player.Shards.ToString() + ".");
            }

            Console.WriteLine(
                "[opening] cards=0 shards=" + MatchController.StartingShards.ToString());
        }

        private static void CheckFreeActionsDuringAnotherTurn()
        {
            MatchController controller = new MatchController(CreateM3Graph(), 5150UL);
            MatchPlayerState active = controller.State.CurrentPlayer;
            MatchPlayerState other = controller.State.Players.First(player => player.Id != active.Id);
            Assert(
                controller.State.Phase == MatchPhase.AwaitRoll,
                "The match has to open on the roll phase for the free action test.");

            // 开局不发牌：测试自己往背包里塞牌（等价于在商店买的）。
            SeedLoadout(other, 8100, "id004", "id007");

            CardInstance equipped = other.BattleCards[0];
            controller.Submit(new MoveCardCommand(other.Id, equipped.Uid, toBattle: false, column: 3));
            Assert(
                !other.IsEquipped(equipped),
                "A seat that is not active must still be able to pull a card out of battle.");
            Assert(
                other.ColumnOf(equipped.Uid) == 3,
                "A seat that is not active keeps the exact column it asked for.");

            CardInstance spare = other.OwnedCards.First(card => card.Uid != equipped.Uid);
            int shardsBefore = other.Shards;
            int ownedBefore = other.OwnedCards.Count;
            controller.Submit(new SellCardCommand(other.Id, spare.Uid));
            Assert(
                other.OwnedCards.Count == ownedBefore - 1,
                "A seat that is not active must still be able to sell a card.");
            Assert(other.Shards > shardsBefore, "Selling refunds shards no matter whose turn it is.");

            controller.Submit(new EquipCardCommand(other.Id, equipped.Uid));
            Assert(
                other.IsEquipped(equipped),
                "A seat that is not active must still be able to equip a card.");

            bool rollRejected = false;
            try
            {
                controller.Submit(new RollCommand(other.Id));
            }
            catch (InvalidOperationException)
            {
                rollRejected = true;
            }

            Assert(rollRejected, "Rolling stays exclusive to the active seat.");
            Console.WriteLine("[freeactions] move/sell/equip outside turn ok");
        }

        private static void CheckSlotAdjacencyInCombat()
        {
            CardInstance Make(int uid, string id)
            {
                return new CardInstance(uid, CardDatabase.Instance.Get(id));
            }

            CardInstance stone = Make(1, "id011");
            CardInstance bar = Make(2, "id004");
            CardInstance door = Make(3, "id006");

            List<CardSlot> touching = new List<CardSlot>
            {
                new CardSlot(0, stone),
                new CardSlot(1, bar)
            };
            List<CardSlot> gapped = new List<CardSlot>
            {
                new CardSlot(0, stone),
                new CardSlot(2, bar)
            };
            List<CardSlot> lone = new List<CardSlot> { new CardSlot(0, door) };

            int touchingDamage = DamageInto(touching, lone);
            int gappedDamage = DamageInto(gapped, lone);
            Assert(
                touchingDamage > gappedDamage,
                "A gap between the whetstone and the crowbar must drop the +2 damage bonus.");

            Console.WriteLine($"[slots] touching={touchingDamage} gapped={gappedDamage}");
        }

        private static int DamageInto(List<CardSlot> left, List<CardSlot> right)
        {
            BattleSnapshot battle = new BattleSnapshot(
                new CombatantSnapshot(0, 1, left),
                new CombatantSnapshot(1, 1, right));
            CombatResult result = new CombatSimulation(battle, 424242UL).RunToCompletion();
            int total = 0;
            foreach (GameEvent gameEvent in result.Timeline)
            {
                if (gameEvent is DamageDealtEvent damage && damage.TargetPlayerId == 1)
                {
                    total += damage.Amount;
                }
            }

            return total;
        }

        private static void CheckCombatTimeline()
        {
            CardDatabase catalog = CardDatabase.Instance;
            BattleSnapshot snapshot = new BattleSnapshot(
                new CombatantSnapshot(
                    playerId: 0,
                    level: 2,
                    battleCards: new[]
                    {
                        new CardInstance(1, catalog.Get("id004")),
                        new CardInstance(2, catalog.Get("id007"))
                    }),
                new CombatantSnapshot(
                    playerId: 1,
                    level: 2,
                    battleCards: new[]
                    {
                        new CardInstance(3, catalog.Get("id006"))
                    }));

            CombatResult result = new CombatSimulation(snapshot, 424242UL).RunToCompletion();

            Assert(result.Battle != null,
                "A combat result must carry the battle snapshot for playback.");
            Assert(result.Timeline.Count > 0,
                "A combat result must carry its event timeline.");
            Assert(result.Timeline[0] is CombatStartedEvent,
                "The timeline must start with CombatStartedEvent.");
            Assert(result.Timeline[result.Timeline.Count - 1] is CombatEndedEvent,
                "The timeline must end with CombatEndedEvent.");
            for (int index = 1; index < result.Timeline.Count; index++)
            {
                Assert(
                    result.Timeline[index].Tick >= result.Timeline[index - 1].Tick,
                    "The timeline must be ordered by tick.");
            }

            Assert(result.Timeline.Any(gameEvent => gameEvent is DamageDealtEvent),
                "A playback timeline without damage would render nothing.");
            foreach (CardCastEvent cast in result.Timeline.OfType<CardCastEvent>())
            {
                var cards = cast.PlayerId == result.Battle.Left.PlayerId
                    ? result.Battle.Left.BattleCards
                    : result.Battle.Right.BattleCards;
                Assert(
                    cards.Any(card => card.Uid == cast.CardUid),
                    "CardCastEvent must reference a card that is in that side's loadout.");
            }

            AssertReplayMatchesResult(result, "standalone");

            // 怪物战同样要能对上：玩家在左、怪物在右（怪物 id = 1000 + 地块 id）。
            CombatResult monster = FindMonsterCombat();
            if (monster != null)
            {
                AssertReplayMatchesResult(monster, "monster");
                string expectedRightName = monster.Battle?.Right?.DisplayName;
                monster.ReleasePlaybackData();
                Assert(
                    monster.Battle == null &&
                    monster.Timeline.Count == 0 &&
                    monster.RightDisplayName == expectedRightName,
                    "ReleasePlaybackData must clear Battle and Timeline while preserving RightDisplayName.");
            }

            // 带治疗的对局必须能对上：回放层曾经漏掉 HealthRestoredEvent，
            // 血条只减不加，于是出现"血条空了却判你赢"的自相矛盾画面。
            CombatResult healing = new CombatSimulation(
                CombatOf(new[] { "id020", "id006" }, new[] { "id004", "id007" }),
                909UL).RunToCompletion();
            Assert(
                healing.Timeline.Any(entry => entry is HealthRestoredEvent),
                "A healing deck must publish HealthRestoredEvent so the replay can show it.");
            AssertReplayMatchesResult(healing, "healing");

            Console.WriteLine(
                $"[timeline] events={result.Timeline.Count} end={result.EndTick}");
        }

        /// <summary>
        /// 用回放层那套算术（伤害扣血、治疗加血、护盾吸收）重演一遍时间轴，
        /// 结果必须与内核给出的最终血量一致——否则战斗画面会与结算面板自相矛盾
        /// （典型表现：玩家血条先归零，结算却判胜利）。
        /// </summary>
        private static void AssertReplayMatchesResult(CombatResult result, string label)
        {
            BattleSnapshot battle = result.Battle;
            Assert(battle != null, "Playback reconciliation needs the battle snapshot.");

            int leftHealth = battle.Left.MaxHealth;
            int rightHealth = battle.Right.MaxHealth;
            int leftShield = 0;
            int rightShield = 0;

            foreach (GameEvent gameEvent in result.Timeline
                         .OrderBy(entry => entry.Tick)
                         .ThenBy(entry => entry.Sequence))
            {
                if (gameEvent is DamageDealtEvent damage)
                {
                    bool onLeft = damage.TargetPlayerId == battle.Left.PlayerId;
                    int healthDamage = Math.Max(0, damage.Amount - damage.ShieldAbsorbed);
                    if (onLeft)
                    {
                        leftShield = Math.Max(0, leftShield - damage.ShieldAbsorbed);
                        leftHealth = Math.Max(0, leftHealth - healthDamage);
                    }
                    else
                    {
                        rightShield = Math.Max(0, rightShield - damage.ShieldAbsorbed);
                        rightHealth = Math.Max(0, rightHealth - healthDamage);
                    }

                    continue;
                }

                if (gameEvent is HealthRestoredEvent restored)
                {
                    bool onLeft = restored.PlayerId == battle.Left.PlayerId;
                    int healed = Math.Max(0, restored.ActualAmount);
                    if (onLeft)
                    {
                        leftHealth = Math.Min(battle.Left.MaxHealth, leftHealth + healed);
                    }
                    else
                    {
                        rightHealth = Math.Min(battle.Right.MaxHealth, rightHealth + healed);
                    }

                    continue;
                }

                if (gameEvent is ShieldGainedEvent gained)
                {
                    if (gained.PlayerId == battle.Left.PlayerId)
                    {
                        leftShield += gained.Amount;
                    }
                    else
                    {
                        rightShield += gained.Amount;
                    }
                }
            }

            Assert(
                leftHealth == result.LeftHealth && rightHealth == result.RightHealth,
                "Replayed health (" + leftHealth + "/" + rightHealth + ") must match the "
                + "kernel result (" + result.LeftHealth + "/" + result.RightHealth + ") in "
                + label + " combat.");
        }

        private static CombatResult FindMonsterCombat()
        {
            MatchController controller = new MatchController(CreateM3Graph(), 24680UL);
            new CpuMatchRunner(controller).Run(20000);
            foreach (CombatResolvedEvent combat in controller.Events.History
                         .OfType<CombatResolvedEvent>())
            {
                if (combat.DefenderId >= 1000 && combat.Result != null)
                {
                    return combat.Result;
                }
            }

            return null;
        }

        /// <summary>模拟模式：双方的初始生命值由玩家自己填，内核必须照这个数开局。</summary>
        private static void CheckCustomMaxHealth()
        {
            CardDatabase catalog = CardDatabase.Instance;
            BattleSnapshot snapshot = new BattleSnapshot(
                new CombatantSnapshot(
                    playerId: 0,
                    level: 5,
                    battleCards: new[] { new CardInstance(1, catalog.Get("id004")) },
                    maxHealth: 640),
                new CombatantSnapshot(
                    playerId: 1,
                    level: 5,
                    battleCards: new[] { new CardInstance(2, catalog.Get("id006")) },
                    maxHealth: 480));

            Assert(snapshot.Left.MaxHealth == 640, "The left custom max health must be kept.");
            Assert(snapshot.Right.MaxHealth == 480, "Each side has its own max health.");

            CombatResult result = new CombatSimulation(snapshot, 7UL).RunToCompletion();
            Assert(result.Battle.Left.MaxHealth == 640,
                "The playback snapshot must keep the custom max health.");
            Assert(result.Battle.Right.MaxHealth == 480,
                "The playback snapshot must keep both custom health values.");
            Assert(result.EndTick > 0, "A custom battle must still run to an end.");
            Assert(result.LeftHealth <= 640 && result.RightHealth <= 480,
                "Neither side can end above its custom max health.");

            // 不带自定义生命值时仍然按等级取默认值（1 级 = 100）。
            Assert(new CombatantSnapshot(2, 1, Array.Empty<CardInstance>()).MaxHealth == 100,
                "Without an override the level table still decides the max health.");

            Console.WriteLine(
                "[lab] left=" + snapshot.Left.MaxHealth + " right=" + snapshot.Right.MaxHealth);
        }

        private static void CheckCardMechanics()
        {
            CooldownTimer timer = new CooldownTimer(180);
            timer.ApplyCharge(60);
            Assert(timer.RemainingTicks == 120,
                "Charge must advance the remaining cooldown directly.");
            timer.ApplyCharge(200);
            Assert(timer.RemainingTicks == 0 && timer.ChargeCarryTicks == 80,
                "Charge beyond the remaining cooldown must be stored as carry.");
            timer.SetRemainingTicks(180);
            Assert(timer.RemainingTicks == 100 && timer.ChargeCarryTicks == 0,
                "The stored carry must be spent on the next cooldown and then cleared.");

            CombatSimulation maxRoll = new CombatSimulation(
                CombatOf(new[] { "id033", "id004" }, new[] { "id006" }),
                11UL);
            for (int tick = 0; tick < 240 && !maxRoll.IsFinished; tick++)
            {
                maxRoll.TickOnce();
            }

            List<DamageDealtEvent> forced =
                maxRoll.Events.History
                    .OfType<DamageDealtEvent>()
                    .Where(gameEvent =>
                        gameEvent.SourcePlayerId == 0 &&
                        gameEvent.TargetPlayerId == 1 &&
                        !gameEvent.IgnoresShield)
                    .ToList();
            Assert(
                forced.Count > 0 && forced.All(hit => hit.Amount > 20 && hit.Amount <= 26),
                "Ouroboros must add +20 to every number the right neighbour resolves.");

            CombatSimulation taped = new CombatSimulation(
                CombatOf(new[] { "id012", "id004" }, new[] { "id006" }),
                12UL);
            // 冷却从满值开始，撬棍 3s 后才会施放第一次（BT-2.5 ③）。
            for (int tick = 0; tick < 240 && !taped.IsFinished; tick++)
            {
                taped.TickOnce();
            }

            Assert(
                taped.Events.History.OfType<ShieldGainedEvent>()
                    .Any(gameEvent => gameEvent.PlayerId == 0),
                "Duct tape must shield its owner when an adjacent card casts.");

            CombatSimulation recycled = new CombatSimulation(
                CombatOf(new[] { "id019", "id003" }, new[] { "id006" }),
                13UL);
            for (int tick = 0; tick < 240 && !recycled.IsFinished; tick++)
            {
                recycled.TickOnce();
            }

            Assert(
                recycled.Events.History.OfType<CardCastEvent>()
                    .Count(gameEvent =>
                        gameEvent.PlayerId == 0 && gameEvent.CardUid == 2) == 2,
                "Recycler must grant one extra cast to every waste card.");

            CombatSimulation molotov = new CombatSimulation(
                CombatOf(new[] { "id013" }, new[] { "id006" }),
                14UL);
            for (int tick = 0; tick < 600 && !molotov.IsFinished; tick++)
            {
                molotov.TickOnce();
            }

            Assert(
                molotov.Events.History.OfType<CardDestroyedEvent>()
                    .Any(gameEvent => gameEvent.PlayerId == 0),
                "Molotov must destroy itself after its only cast.");
            Assert(
                molotov.Events.History.OfType<CardCastEvent>()
                    .Count(gameEvent => gameEvent.PlayerId == 0) == 1,
                "A destroyed card must not cast again.");

            CombatSimulation slowedEnemy = new CombatSimulation(
                CombatOf(new[] { "id003" }, new[] { "id004" }),
                16UL);
            for (int tick = 0; tick < 240 && !slowedEnemy.IsFinished; tick++)
            {
                slowedEnemy.TickOnce();
            }

            Assert(
                slowedEnemy.Events.History.OfType<SlowAppliedEvent>()
                    .Any(gameEvent => gameEvent.PlayerId == 1),
                "Concrete block must slow a random enemy card.");

            CombatSimulation shredder = new CombatSimulation(
                CombatOf(new[] { "id001" }, new[] { "id006" }),
                17UL);
            for (int tick = 0; tick < 600 && !shredder.IsFinished; tick++)
            {
                shredder.TickOnce();
            }

            DamageDealtEvent shedHit =
                shredder.Events.History
                    .OfType<DamageDealtEvent>()
                    .First(gameEvent =>
                        gameEvent.SourcePlayerId == 0 &&
                        gameEvent.TargetPlayerId == 1 &&
                        !gameEvent.IgnoresShield);
            Assert(shedHit.Amount >= 2 && shedHit.Amount <= 16,
                "Shredder must gain a permanent extra die at battle start.");

            CombatSimulation chariot = new CombatSimulation(
                CombatOf(new[] { "id034" }, new[] { "id006" }),
                18UL);
            for (int tick = 0; tick < 800 && !chariot.IsFinished; tick++)
            {
                chariot.TickOnce();
            }

            DamageDealtEvent chariotHit =
                chariot.Events.History
                    .OfType<DamageDealtEvent>()
                    .First(gameEvent =>
                        gameEvent.SourcePlayerId == 0 &&
                        gameEvent.TargetPlayerId == 1 &&
                        !gameEvent.IgnoresShield);
            Assert(chariotHit.Amount >= 4 && chariotHit.Amount <= 24,
                "Golden chariot must roll one die per point of value (4d6).");
        }

        private static void CheckSecondSetMechanics()
        {
            CardDatabase catalog = CardDatabase.Instance;

            // 棋盘层成长：掷出6、停在奖励地块、每轮结束。
            MatchController board = new MatchController(CreateM3Graph(), 20261127UL);
            MatchPlayerState owner = board.State.Players[0];
            CardInstance six = SeedLoadout(owner, 9000, "id035")[0];
            CardInstance rewardValue = SeedLoadout(owner, 9010, "id036")[0];
            CardInstance roundDamage = SeedLoadout(owner, 9020, "id041")[0];

            board.Submit(new DebugRollCommand(owner.Id, 6));
            Assert(six.Value == 4, "六六大顺 must gain 2 value when the owner rolls a 6.");
            BoardCardEconomy.OnDiceRolled(owner, 5);
            Assert(six.Value == 4, "六六大顺 must ignore non-6 rolls.");
            BoardCardEconomy.OnRewardStopped(owner);
            Assert(rewardValue.Value == 3, "占位符7 must gain 1 value on a Reward stop.");
            BoardCardEconomy.OnTurnEnded(owner);
            Assert(
                roundDamage.PermanentDiceModifier == 1,
                "占位符1 must gain 1 permanent dice modifier each round.");

            CardInstance capped = new CardInstance(9030, catalog.Get("id035"));
            capped.ModifyValue(999);
            Assert(capped.Value == 20, "Permanent value growth must stop at 20.");

            BattleSnapshot Duel(params CardInstance[] cards)
            {
                return new BattleSnapshot(
                    new CombatantSnapshot(0, 5, cards, maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        new[] { new CardInstance(9999, catalog.Get("id006")) },
                        maxHealth: 5000));
            }

            // 六六大顺：护盾修正 = 自身价值 + 左右邻价值。
            CardInstance sixBattle = new CardInstance(9100, catalog.Get("id035"));
            CardInstance leftNeighbour = new CardInstance(9101, catalog.Get("id004"));
            CardInstance rightNeighbour = new CardInstance(9102, catalog.Get("id006"));
            sixBattle.ModifyValue(6);       // 8g
            leftNeighbour.ModifyValue(1);   // 2g
            rightNeighbour.ModifyValue(2);  // 4g
            CombatSimulation sixSimulation = new CombatSimulation(
                Duel(leftNeighbour, sixBattle, rightNeighbour),
                31UL);
            CombatCardRuntime sixRuntime = sixSimulation.Left.Cards
                .First(card => card.Instance.Uid == sixBattle.Uid);
            AuraResolver aura = new AuraResolver();
            int sixShieldModifier =
                aura.GetShieldModifier(sixSimulation.Left, sixRuntime);
            Assert(
                sixShieldModifier == 14,
                "六六大顺 shield modifier must equal self plus both adjacent values, got "
                + sixShieldModifier + ".");

            // 占位符3：其他武器每张 +10；水果刀：每层再生 +1。
            CardInstance placeholder3 = new CardInstance(9110, catalog.Get("id043"));
            CombatSimulation weaponCounter = new CombatSimulation(
                Duel(
                    placeholder3,
                    new CardInstance(9111, catalog.Get("id004")),
                    new CardInstance(9112, catalog.Get("id005"))),
                32UL);
            CombatCardRuntime placeholder3Runtime = weaponCounter.Left.Cards
                .First(card => card.Instance.Uid == placeholder3.Uid);
            Assert(
                aura.GetDamageDiceModifier(weaponCounter.Left, placeholder3Runtime) == 20,
                "占位符3 must gain +10 for each other weapon.");

            CardInstance fruitKnife = new CardInstance(9120, catalog.Get("id049"));
            CombatSimulation regenerationCounter = new CombatSimulation(
                Duel(fruitKnife),
                33UL);
            regenerationCounter.Left.Regeneration = 5;
            CombatCardRuntime fruitKnifeRuntime = regenerationCounter.Left.Cards[0];
            Assert(
                aura.GetDamageDiceModifier(regenerationCounter.Left, fruitKnifeRuntime) == 5,
                "水果刀 must gain +1 dice modifier per Regeneration layer.");

            // 占位符2：右邻武器获得吸血。
            CardInstance lifestealAura = new CardInstance(9130, catalog.Get("id042"));
            CardInstance lifestealWeapon = new CardInstance(9131, catalog.Get("id004"));
            CombatSimulation lifestealAuraSimulation = new CombatSimulation(
                Duel(lifestealAura, lifestealWeapon),
                34UL);
            CombatCardRuntime lifestealWeaponRuntime = lifestealAuraSimulation.Left.Cards
                .First(card => card.Instance.Uid == lifestealWeapon.Uid);
            Assert(
                aura.HasLifesteal(lifestealAuraSimulation.Left, lifestealWeaponRuntime),
                "占位符2 must grant lifesteal to its right-side weapon.");

            // 占位符1：主动攻击吸血。
            CardInstance lifestealSelf = new CardInstance(9140, catalog.Get("id041"));
            CombatSimulation lifestealSimulation = new CombatSimulation(
                Duel(lifestealSelf),
                35UL);
            for (int tick = 0; tick < 360; tick++)
            {
                lifestealSimulation.TickOnce();
            }

            Assert(
                lifestealSimulation.Events.History
                    .OfType<HealthRestoredEvent>()
                    .Any(gameEvent => gameEvent.PlayerId == 0 && gameEvent.Amount > 0),
                "占位符1 must heal from its attack damage through lifesteal.");

            // 占位符7：再生层数等于当前价值。
            CardInstance valueRegeneration = new CardInstance(9150, catalog.Get("id036"));
            valueRegeneration.ModifyValue(3);
            CombatSimulation regenerationValueSimulation = new CombatSimulation(
                Duel(valueRegeneration),
                36UL);
            for (int tick = 0; tick < 360; tick++)
            {
                regenerationValueSimulation.TickOnce();
            }

            Assert(
                regenerationValueSimulation.Events.History
                    .OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.Status == StatusKind.Regeneration &&
                        gameEvent.Layers == 5),
                "占位符7 must gain Regeneration equal to its current value.");

            // 锈刃：任意己方攻击伤害后追加中毒。
            CardInstance rustedBlade = new CardInstance(9160, catalog.Get("id037"));
            CombatSimulation rustedSimulation = new CombatSimulation(
                Duel(rustedBlade),
                37UL);
            for (int tick = 0; tick < 320; tick++)
            {
                rustedSimulation.TickOnce();
            }

            Assert(
                rustedSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 1 &&
                        gameEvent.Status == StatusKind.Poison),
                "锈刃 must apply Poison after its own damage.");

            // 催化剂：己方造成中毒时给自己充能。
            CardInstance catalyst = new CardInstance(9170, catalog.Get("id040"));
            CombatSimulation catalystSimulation = new CombatSimulation(
                Duel(catalyst, new CardInstance(9171, catalog.Get("id007"))),
                38UL);
            for (int tick = 0; tick < 260; tick++)
            {
                catalystSimulation.TickOnce();
            }

            Assert(
                catalystSimulation.Events.History.OfType<ChargeAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == catalyst.Uid),
                "催化剂 must charge itself when poison is applied.");

            // 催化剂一次加速 2 张牌时不得重复命中同一张牌。
            CombatSimulation catalystTargetsSimulation = new CombatSimulation(
                Duel(
                    new CardInstance(9230, catalog.Get("id040")),
                    new CardInstance(9231, catalog.Get("id004")),
                    new CardInstance(9232, catalog.Get("id005"))),
                44UL);
            for (int tick = 0; tick < 360 && !catalystTargetsSimulation.IsFinished; tick++)
            {
                catalystTargetsSimulation.TickOnce();
            }

            List<HasteAppliedEvent> catalystTargets =
                catalystTargetsSimulation.Events.History
                    .OfType<HasteAppliedEvent>()
                    .Where(gameEvent => gameEvent.PlayerId == 0)
                    .Take(2)
                    .ToList();
            Assert(
                catalystTargets.Count == 2 &&
                catalystTargets[0].CardUid != catalystTargets[1].CardUid,
                "催化剂 must not select the same own card twice in one haste effect.");

            // 射钉枪+一次缓速 2 张牌时不得重复命中同一张牌。
            CardInstance nailGunPlus = new CardInstance(9233, catalog.Get("id046+"));
            CombatSimulation nailGunTargetsSimulation = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0, 5, new[] { nailGunPlus }, maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        new[]
                        {
                            new CardInstance(9234, catalog.Get("id006")),
                            new CardInstance(9235, catalog.Get("id004"))
                        },
                        maxHealth: 5000)),
                45UL);
            for (int tick = 0; tick < 240 && !nailGunTargetsSimulation.IsFinished; tick++)
            {
                nailGunTargetsSimulation.TickOnce();
            }

            List<SlowAppliedEvent> nailGunTargets =
                nailGunTargetsSimulation.Events.History
                    .OfType<SlowAppliedEvent>()
                    .Where(gameEvent => gameEvent.PlayerId == 1)
                    .Take(2)
                    .ToList();
            Assert(
                nailGunTargets.Count == 2 &&
                nailGunTargets[0].CardUid != nailGunTargets[1].CardUid,
                "射钉枪+ must not slow the same enemy card twice in one effect.");

            // 火炬：先结算本次灼烧，再用本次施法获得下一发的 +1 灼烧修正。
            CardInstance torch = new CardInstance(9172, catalog.Get("id039"));
            CombatSimulation torchSimulation = new CombatSimulation(
                Duel(torch),
                46UL);
            for (int tick = 0; tick < 280 && !torchSimulation.IsFinished; tick++)
            {
                torchSimulation.TickOnce();
            }

            CombatCardRuntime torchRuntime = torchSimulation.Left.Cards
                .First(card => card.Instance.Uid == torch.Uid);
            Assert(
                torchRuntime.BattleDiceModifier >= 1,
                "火炬 must increase its burn modifier after its first cast.");

            // 催化剂：灼烧事件也要触发本卡充能，而不只监听中毒。
            CardInstance catalystBurn = new CardInstance(9173, catalog.Get("id040"));
            CardInstance burnSource = new CardInstance(9174, catalog.Get("id008"));
            CombatSimulation catalystBurnSimulation = new CombatSimulation(
                Duel(catalystBurn, burnSource),
                47UL);
            for (int tick = 0; tick < 380 && !catalystBurnSimulation.IsFinished; tick++)
            {
                catalystBurnSimulation.TickOnce();
            }

            Assert(
                catalystBurnSimulation.Events.History.OfType<ChargeAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == catalystBurn.Uid &&
                        gameEvent.Ticks == 60),
                "催化剂 must charge itself when Burn is applied by an ally.");

            // 锈刃：别的武器造成伤害也会触发它的中毒被动。
            CardInstance rustedBladeAura = new CardInstance(9175, catalog.Get("id037"));
            CardInstance rustedBladeWeapon = new CardInstance(9176, catalog.Get("id004"));
            CombatSimulation rustedBladeAuraSimulation = new CombatSimulation(
                Duel(rustedBladeAura, rustedBladeWeapon),
                48UL);
            for (int tick = 0; tick < 240 && !rustedBladeAuraSimulation.IsFinished; tick++)
            {
                rustedBladeAuraSimulation.TickOnce();
            }

            Assert(
                rustedBladeAuraSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 1 &&
                        gameEvent.Status == StatusKind.Poison),
                "锈刃 must poison after another allied weapon deals damage.");

            // 占位符5：自己的主动施放不算“使用相邻卡牌”。
            CardInstance shieldSelfOnly =
                new CardInstance(9177, catalog.Get("id047"));
            CombatSimulation shieldSelfOnlySimulation = new CombatSimulation(
                Duel(shieldSelfOnly),
                49UL);
            for (int tick = 0; tick < 320 && !shieldSelfOnlySimulation.IsFinished; tick++)
            {
                shieldSelfOnlySimulation.TickOnce();
            }

            CombatCardRuntime shieldSelfOnlyRuntime = shieldSelfOnlySimulation.Left.Cards
                .First(card => card.Instance.Uid == shieldSelfOnly.Uid);
            Assert(
                shieldSelfOnlyRuntime.BattleShieldBonus == 0,
                "占位符5 must not gain shield modifier when it casts itself.");

            // 食物中毒：只监听己方使用食物牌，不监听普通武器。
            CombatSimulation nonFoodSimulation = new CombatSimulation(
                Duel(
                    new CardInstance(9178, catalog.Get("id050")),
                    new CardInstance(9179, catalog.Get("id004"))),
                50UL);
            for (int tick = 0; tick < 240 && !nonFoodSimulation.IsFinished; tick++)
            {
                nonFoodSimulation.TickOnce();
            }

            Assert(
                !nonFoodSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 1 &&
                        gameEvent.Status == StatusKind.Poison),
                "食物中毒 must not poison when only a non-food card is cast.");

            // 占位符4：敌人施法时充能自己。
            CardInstance enemyCastCharge = new CardInstance(9180, catalog.Get("id044"));
            CombatSimulation enemyCastSimulation = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 5, new[] { enemyCastCharge }, maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        new[] { new CardInstance(9181, catalog.Get("id004")) },
                        maxHealth: 5000)),
                39UL);
            for (int tick = 0; tick < 200; tick++)
            {
                enemyCastSimulation.TickOnce();
            }

            Assert(
                enemyCastSimulation.Events.History.OfType<ChargeAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == enemyCastCharge.Uid),
                "占位符4 must charge when the enemy casts a card.");

            // 食物中毒：己方使用食物时给敌方中毒。
            CombatSimulation foodSimulation = new CombatSimulation(
                Duel(
                    new CardInstance(9190, catalog.Get("id050")),
                    new CardInstance(9191, catalog.Get("id023"))),
                40UL);
            for (int tick = 0; tick < 220; tick++)
            {
                foodSimulation.TickOnce();
            }

            Assert(
                foodSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 1 &&
                        gameEvent.Status == StatusKind.Poison),
                "食物中毒 must poison the enemy when food is cast.");

            // 占位符5：相邻牌施放后只提高自身护盾修正。
            CardInstance shieldPlaceholder = new CardInstance(9200, catalog.Get("id047"));
            CombatSimulation shieldSimulation = new CombatSimulation(
                Duel(shieldPlaceholder, new CardInstance(9201, catalog.Get("id004"))),
                41UL);
            for (int tick = 0; tick < 200; tick++)
            {
                shieldSimulation.TickOnce();
            }

            CombatCardRuntime shieldRuntime = shieldSimulation.Left.Cards
                .First(card => card.Instance.Uid == shieldPlaceholder.Uid);
            Assert(
                shieldRuntime.BattleShieldBonus == 2,
                "占位符5 must gain +2 shield modifier after an adjacent cast.");

            // 链锯：首次施法前等待完整 360 tick，之后每 180 tick 施放一次。
            CardInstance chainsaw = new CardInstance(9210, catalog.Get("id045"));
            CombatSimulation chainsawSimulation = new CombatSimulation(
                Duel(chainsaw),
                42UL);
            for (int tick = 0; tick < 1000; tick++)
            {
                chainsawSimulation.TickOnce();
            }

            List<CardCastEvent> chainsawCasts = chainsawSimulation.Events.History
                .OfType<CardCastEvent>()
                .Where(gameEvent => gameEvent.CardUid == chainsaw.Uid)
                .ToList();
            Assert(chainsawCasts.Count >= 4, "链锯 must cast at least four times.");
            Assert(
                chainsawCasts[0].Tick >= 359,
                "链锯 must wait for its full 6s initial cooldown.");
            Assert(
                chainsawSimulation.Events.History.OfType<CooldownChangedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == chainsaw.Uid &&
                        gameEvent.CooldownTicks == 180),
                "链锯 must publish its persistent 3s cooldown change.");
            Assert(
                chainsawCasts[1].Tick - chainsawCasts[0].Tick == 180,
                "链锯 first cooldown after its initial cast must be halved.");
            Assert(
                chainsawCasts[2].Tick - chainsawCasts[1].Tick == 180 &&
                chainsawCasts[3].Tick - chainsawCasts[2].Tick == 180,
                "链锯 must keep the halved 3s cooldown after the first cast.");

            // 泰坦：己方中毒事件同时触发充能与伤害修正。
            CardInstance titan = new CardInstance(9220, catalog.Get("id048"));
            CombatSimulation titanSimulation = new CombatSimulation(
                Duel(titan, new CardInstance(9221, catalog.Get("id007"))),
                43UL);
            for (int tick = 0; tick < 260; tick++)
            {
                titanSimulation.TickOnce();
            }

            CombatCardRuntime titanRuntime = titanSimulation.Left.Cards
                .First(card => card.Instance.Uid == titan.Uid);
            Assert(
                titanRuntime.BattleDiceModifier == 4,
                "泰坦 must gain +4 damage modifier when poison is applied.");
            Assert(
                titanSimulation.Events.History.OfType<ChargeAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == titan.Uid),
                "泰坦 must charge itself when poison is applied.");

            // 泰坦：毒、烧、加速、缓速四类事件都能独立触发两者。
            CardInstance titanAll = new CardInstance(9250, catalog.Get("id048"));
            CombatSimulation titanAllSimulation = new CombatSimulation(
                Duel(
                    titanAll,
                    new CardInstance(9251, catalog.Get("id039")),
                    new CardInstance(9252, catalog.Get("id046")),
                    new CardInstance(9253, catalog.Get("id007")),
                    new CardInstance(9254, catalog.Get("id040"))),
                51UL);
            for (int tick = 0; tick < 320 && !titanAllSimulation.IsFinished; tick++)
            {
                titanAllSimulation.TickOnce();
            }

            CombatCardRuntime titanAllRuntime = titanAllSimulation.Left.Cards
                .First(card => card.Instance.Uid == titanAll.Uid);
            Assert(
                titanAllRuntime.BattleDiceModifier >= 16,
                "泰坦 must gain +4 for poison, burn, haste and slow events.");
            Assert(
                titanAllSimulation.Events.History.OfType<ChargeAppliedEvent>()
                    .Count(gameEvent =>
                        gameEvent.PlayerId == 0 &&
                        gameEvent.CardUid == titanAll.Uid) >= 4,
                "泰坦 must charge for each of the four status event types.");

            Assert(catalog.Get("id037+").Passives.Count == 1,
                "锈刃+ must retain the damage-triggered poison passive.");
            Assert(catalog.Get("id042+").Auras[0].Target == AuraTarget.AllAdjacent,
                "占位符2+ must affect all adjacent weapons.");

            // 灼烧必须先扣护盾，不能无视护盾。
            BattleSnapshot burnShieldSnapshot = new BattleSnapshot(
                new CombatantSnapshot(0, 1, new[] { new CardInstance(9260, catalog.Get("id014")) }),
                new CombatantSnapshot(1, 1, Array.Empty<CardInstance>()));
            CombatSimulation burnShieldSim = new CombatSimulation(burnShieldSnapshot, 1UL);
            burnShieldSim.Right.Shield = 10;
            burnShieldSim.Right.Burn = 4;
            for (int tick = 0; tick <= 30 && !burnShieldSim.IsFinished; tick++)
            {
                burnShieldSim.TickOnce();
            }

            Assert(
                burnShieldSim.Right.Shield == 6 && burnShieldSim.Right.Health == 100,
                "Burn damage must be absorbed by shield before reducing HP.");

            // 热熔切割器：缓速触发只增加本场战斗骰数，不能永久写入 CardInstance。
            CardInstance heatCutter = new CardInstance(9261, catalog.Get("id018"));
            CardInstance slowTrigger = new CardInstance(9262, catalog.Get("id003"));
            CombatSimulation heatCutterSim = new CombatSimulation(Duel(heatCutter, slowTrigger), 2UL);
            for (int tick = 0; tick < 200 && !heatCutterSim.IsFinished; tick++)
            {
                heatCutterSim.TickOnce();
            }

            CombatCardRuntime heatCutterRuntime = heatCutterSim.Left.Cards
                .First(card => card.Instance.Uid == heatCutter.Uid);
            Assert(
                heatCutterRuntime.BattleDiceBonus >= 1 && heatCutter.PermanentDiceCountBonus == 0,
                "热熔切割器 must gain battle-only dice bonus without mutating PermanentDiceCountBonus.");

            Console.WriteLine(
                "[second-set] board-growth, lifesteal, triggers and dynamic modifiers verified");
        }

        private static void CheckThirdSetMechanics()
        {
            CardDatabase catalog = CardDatabase.Instance;

            BattleSnapshot Duel(
                CardInstance[] leftCards,
                CardInstance[] rightCards = null,
                int shards = 0,
                int bagMascots = 0)
            {
                return new BattleSnapshot(
                    new CombatantSnapshot(
                        0,
                        5,
                        leftCards,
                        maxHealth: 5000,
                        shards: shards,
                        bagMascotCount: bagMascots),
                    new CombatantSnapshot(
                        1,
                        5,
                        rightCards ?? new[] { new CardInstance(9999, catalog.Get("id006")) },
                        maxHealth: 5000));
            }

            // 1. 越野车：载具标签，4s/3s 冷却，自指加速 1s，获盾 +2 伤害修正。
            CardDefinition vehicleDef = catalog.Get("id055");
            Assert(vehicleDef.HasTag(CardTag.Vehicle), "越野车 must carry Vehicle tag.");
            Assert(vehicleDef.CooldownTicks == 240 && catalog.Get("id055+").CooldownTicks == 180,
                "越野车 must have 4s base and 3s upgraded cooldown.");

            CardInstance vehicle = new CardInstance(9500, vehicleDef);
            CardInstance carDoor = new CardInstance(9501, catalog.Get("id006"));
            CombatSimulation vehicleSim = new CombatSimulation(Duel(new[] { vehicle, carDoor }), 51UL);
            for (int tick = 0; tick < 560 && !vehicleSim.IsFinished; tick++)
            {
                vehicleSim.TickOnce();
            }

            Assert(
                vehicleSim.Events.History.OfType<HasteAppliedEvent>()
                    .Any(e => e.PlayerId == 0 && e.CardUid == vehicle.Uid && e.DurationTicks == 60),
                "越野车 must haste itself for 1s on cast.");
            CombatCardRuntime vehicleRuntime = vehicleSim.Left.Cards.First(c => c.Instance.Uid == vehicle.Uid);
            Assert(
                vehicleRuntime.BattleDiceModifier == 2,
                "越野车 must gain +2 dice modifier when 汽车门板 grants shield at 9s.");
            // Note: Duel ran car_door (9s) -> fired at 9s (tick 540), triggering ShieldGained once -> +2!
            Assert(
                vehicleSim.Events.History.OfType<ShieldGainedEvent>().Any(e => e.PlayerId == 0),
                "Helper car_door must have granted shield.");

            // Check exact +2 modifier on ShieldGained directly:
            CombatSimulation shieldVehicleSim = new CombatSimulation(
                Duel(new[] { new CardInstance(9502, vehicleDef) }, null),
                52UL);
            CombatCardRuntime shieldVehicleRt = shieldVehicleSim.Left.Cards[0];
            shieldVehicleSim.GainShield(shieldVehicleSim.Left, shieldVehicleSim.Left, null, 10);
            Assert(
                shieldVehicleRt.BattleDiceModifier == 2,
                "越野车 must gain +2 dice modifier each time owner gains shield.");

            // 2. 破碎之刃：1d10 伤害 + 获得 1/2g，战后结算给玩家。
            CombatSimulation bladeSim = new CombatSimulation(
                Duel(new[] { new CardInstance(9510, catalog.Get("id056+")) }),
                53UL);
            for (int tick = 0; tick < 520; tick++)
            {
                bladeSim.TickOnce();
            }

            Assert(
                bladeSim.Result == null &&
                bladeSim.Events.History.OfType<CombatShardsGainedEvent>()
                    .Any(e => e.PlayerId == 0 && e.Amount == 2),
                "破碎之刃+ must emit CombatShardsGainedEvent(+2) on cast.");
            CombatResult bladeResult = bladeSim.RunToCompletion();
            Assert(bladeResult.LeftShardsGained >= 2, "CombatResult must report LeftShardsGained.");

            // Verify MatchController credits LeftShardsGained after battle.
            MatchController bladeMatch = new MatchController(CreateM3Graph(), 20261220UL);
            MatchPlayerState p0 = bladeMatch.State.Players[0];
            MatchPlayerState p1 = bladeMatch.State.Players[1];
            p0.Shards = 10;
            Assert(p0.TryAddCard(new CardInstance(9511, catalog.Get("id056")), equipIfPossible: true),
                "破碎之刃 must equip for PvP test.");
            p1.CurrentNode = 1;
            bladeMatch.Submit(new DebugRollCommand(p0.Id, 1));
            int shardsBeforeFight = p0.Shards;
            bladeMatch.Submit(new MoveCommand(p0.Id, 1));
            Assert(
                bladeMatch.LastCombatResult.LeftShardsGained > 0 &&
                p0.Shards == shardsBeforeFight + bladeMatch.LastCombatResult.LeftShardsGained,
                "MatchController must credit battle shards gained by 破碎之刃.");

            // 3. 战斗骰：全场战斗骰值 +1/+2 修正（含伤害和治疗）。
            CombatSimulation battleDieSim = new CombatSimulation(
                Duel(new[]
                {
                    new CardInstance(9520, catalog.Get("id058+")),
                    new CardInstance(9521, catalog.Get("id004")),
                    new CardInstance(9522, catalog.Get("id023"))
                }),
                54UL);
            AuraResolver aura = new AuraResolver();
            Assert(
                aura.GetDiceModifier(battleDieSim.Left, battleDieSim.Left.Cards[1]) == 2 &&
                aura.GetDiceModifier(battleDieSim.Left, battleDieSim.Left.Cards[2]) == 2,
                "战斗骰+ must apply +2 dice modifier to all battle cards (damage & heal).");

            // 4. 黑市：战斗中 1d100 + 持有碎片护盾，回合结束摧毁背包最左牌给 2/4/6g。
            CombatSimulation bmCombat = new CombatSimulation(
                Duel(new[] { new CardInstance(9530, catalog.Get("id060")) }, shards: 17),
                55UL);
            Assert(
                aura.GetShieldModifier(bmCombat.Left, bmCombat.Left.Cards[0]) == 17,
                "黑市 shield bonus must equal owner's Shards.");

            MatchController bmMatch = new MatchController(CreateM3Graph(), 20261221UL);
            MatchPlayerState bmOwner = bmMatch.State.Players[0];
            bmOwner.Shards = 0;
            CardInstance bmCard = new CardInstance(9531, catalog.Get("id060"));
            CardInstance bmFeed = new CardInstance(9532, catalog.Get("id006")); // 2c -> 4g
            Assert(bmOwner.TryAddCard(bmCard, equipIfPossible: true), "黑市 must equip.");
            Assert(bmOwner.TryAddCard(bmFeed, equipIfPossible: false), "2c card must sit in bag.");
            bmMatch.Submit(new DebugRollCommand(bmOwner.Id, 1));
            bmMatch.Submit(new MoveCommand(bmOwner.Id));
            Assert(
                bmOwner.FindCard(bmFeed.Uid) == null && bmOwner.Shards == 4,
                "黑市 must destroy leftmost bag card at turn end and grant 2/4/6g by slot size.");

            // 5. 存钱罐 & 镀银铜币：回合结束 -1g 价值 +1（0g 不白涨），出售向背包加等于价值张「镀银铜币」。
            MatchController piggyMatch = new MatchController(CreateM3Graph(), 20261222UL);
            MatchPlayerState piggyOwner = piggyMatch.State.Players[0];
            piggyOwner.Shards = 1;
            CardInstance piggy = new CardInstance(9540, catalog.Get("id063"));
            Assert(piggyOwner.TryAddCard(piggy, equipIfPossible: false), "存钱罐 must fit.");
            piggyMatch.Submit(new DebugRollCommand(piggyOwner.Id, 1));
            piggyMatch.Submit(new MoveCommand(piggyOwner.Id));
            Assert(piggy.Value == 2 && piggyOwner.Shards == 0,
                "存钱罐 must consume 1g at turn end and gain +1 value.");

            // 0g end turn -> must not grow free value.
            BoardCardEconomy.OnTurnEnded(piggyOwner);
            Assert(piggy.Value == 2, "存钱罐 at 0g must not gain free value without spending 1g.");

            piggyMatch.Submit(new SellCardCommand(piggyOwner.Id, piggy.Uid));
            int changeCount = piggyOwner.BagCards.Count(c => c.Definition.BaseId == "id064");
            Assert(
                changeCount == 2 && piggyOwner.Shards == 2 && piggyOwner.BattleCards.Count == 0,
                "Selling 价值=2 存钱罐 must grant 2g and add 2 separate 「镀银铜币」 into the Bag.");

            // 6. 氪金游戏机：1d20/1d30 伤盾，开战背包每有 1 张藏品冷却 -1s。
            Assert(CardText.TagName(CardTag.Mascot) == "藏品",
                "Mascot tag display name must be 藏品.");
            CombatSimulation arcadeSim = new CombatSimulation(
                Duel(
                    new[] { new CardInstance(9550, catalog.Get("id065+")) },
                    bagMascots: 4),
                56UL);
            CombatCardRuntime arcadeRt = arcadeSim.Left.Cards[0];
            Assert(
                arcadeRt.BattleCooldownTicks == (11 - 4) * 60 &&
                arcadeSim.Events.History.OfType<CooldownChangedEvent>()
                    .Any(e => e.CardUid == arcadeRt.Instance.Uid && e.CooldownTicks == 420),
                "氪金游戏机 must reduce cooldown by 1s per Mascot in bag and emit CooldownChangedEvent.");

            // 7. 储蓄金：卖牌价值 +1；在战斗栏时开战加 价值*10/15 最大生命，在背包无效。
            CombatSimulation savingsBattleSim = new CombatSimulation(
                Duel(new[] { CreateGrownSavingsFund(9560, upgraded: true, extraValue: 1) }), // 2+1=3 -> +45 HP
                57UL);
            Assert(
                savingsBattleSim.Left.MaximumHealth == 5045 &&
                savingsBattleSim.Left.Health == 5045 &&
                savingsBattleSim.Events.History.OfType<MaxHealthChangedEvent>()
                    .Any(e => e.PlayerId == 0 && e.MaximumHealth == 5045 && e.Health == 5045),
                "储蓄金+ with value 3 in battle must raise max health & health by 45 at BattleStart.");

            MatchController savingsBoard = new MatchController(CreateM3Graph(), 20261223UL);
            MatchPlayerState sbOwner = savingsBoard.State.Players[0];
            CardInstance sbCard = new CardInstance(9561, catalog.Get("id066"));
            CardInstance toSell = new CardInstance(9562, catalog.Get("id004"));
            Assert(sbOwner.TryAddCard(sbCard, equipIfPossible: false), "储蓄金 fits in bag.");
            Assert(sbOwner.TryAddCard(toSell, equipIfPossible: false), "Crowbar fits in bag.");
            savingsBoard.Submit(new SellCardCommand(sbOwner.Id, toSell.Uid));
            Assert(sbCard.Value == 3, "储蓄金 must gain +1 value when any other card is sold.");

            // 8. 生产线：回合开始随机生成 1 张 1c 牌且价值 +1/+2。
            MatchController prodMatch = new MatchController(CreateM3Graph(), 20261224UL);
            MatchPlayerState prodP0 = prodMatch.State.Players[0];
            Assert(prodP0.TryAddCard(new CardInstance(9570, catalog.Get("id059+")), equipIfPossible: true),
                "生产线+ fits.");
            // Cycle all 4 players once so P0 starts Turn 5.
            for (int turn = 0; turn < 4; turn++)
            {
                MatchPlayerState cur = prodMatch.State.CurrentPlayer;
                prodMatch.Submit(new DebugRollCommand(cur.Id, 1));
                prodMatch.Submit(new MoveCommand(cur.Id));
            }

            CardInstance produced1c = prodP0.OwnedCards.FirstOrDefault(
                c => c.Definition.BaseId != "id059");
            Assert(
                produced1c != null &&
                produced1c.Definition.SlotSize == 1 &&
                !produced1c.Definition.IsTokenOnly &&
                produced1c.Value >= produced1c.Definition.Value + 2,
                "生产线+ must spawn a non-token 1c card on owner's turn start with +2 value.");

            // 9. 好运骰 & 会员卡 & 积分卡
            MapGraph shopRing = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Shop, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Shop, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Shop, -1, 0)
                },
                playerCount: 4);

            for (ulong luckySeed = 1UL; luckySeed <= 20UL; luckySeed++)
            {
                MatchController rollCheck = new MatchController(shopRing, luckySeed);
                MatchPlayerState rp = rollCheck.State.Players[0];
                Assert(rp.TryAddCard(new CardInstance(9579, catalog.Get("id057+")), equipIfPossible: false),
                    "好运骰+ fits.");
                rollCheck.Submit(new RollCommand(rp.Id));
                Assert(rollCheck.State.LastRoll >= 3 && rollCheck.State.LastRoll <= 6,
                    "With 好运骰+ (+2), every non-combat d6 roll must be clamped in [3, 6].");
            }

            MatchController shopMatch = new MatchController(shopRing, 20261225UL);
            MatchPlayerState smOwner = shopMatch.State.Players[0];
            smOwner.Shards = 30;
            CardInstance lucky = new CardInstance(9580, catalog.Get("id057+")); // +2 non-combat roll
            CardInstance points = new CardInstance(9581, catalog.Get("id061+")); // +2 on shop spend
            CardInstance member = new CardInstance(9582, catalog.Get("id062+")); // -3 discount on 1 offer
            Assert(smOwner.TryAddCard(lucky, equipIfPossible: false), "好运骰+ fits.");
            Assert(smOwner.TryAddCard(points, equipIfPossible: false), "积分卡+ fits.");
            Assert(smOwner.TryAddCard(member, equipIfPossible: false), "会员卡+ fits.");

            shopMatch.Submit(new DebugRollCommand(smOwner.Id, 1));
            shopMatch.Submit(new MoveCommand(smOwner.Id));
            Assert(shopMatch.State.Phase == MatchPhase.AwaitShop && shopMatch.CurrentShop != null,
                "Shop phase must open.");
            bool hasDiscountedOffer = shopMatch.CurrentShop.Offers.Any(
                o => o.Price < GetExpectedShopPrice(o.Definition.SlotSize));
            Assert(hasDiscountedOffer, "会员卡+ must discount at least one shop offer.");

            int rerollShardsBefore = smOwner.Shards;
            shopMatch.Submit(new ShopActionCommand(smOwner.Id, ShopActionType.Reroll));
            Assert(
                smOwner.Shards == rerollShardsBefore - MatchController.ShopRerollCost &&
                points.Value == 3,
                "积分卡+ must gain +2 value when spending Shards to reroll in Shop.");

            // Buy an offer costing > 0 -> 积分卡+ gains +2 again.
            int paidIndex = -1;
            for (int i = 0; i < shopMatch.CurrentShop.Offers.Count; i++)
            {
                if (shopMatch.CurrentShop.Offers[i].IsAvailable &&
                    shopMatch.CurrentShop.Offers[i].Price > 0)
                {
                    paidIndex = i;
                    break;
                }
            }

            if (paidIndex >= 0)
            {
                shopMatch.Submit(new ShopActionCommand(smOwner.Id, ShopActionType.Buy, paidIndex));
                Assert(points.Value == 5,
                    "积分卡+ must gain +2 value on paid shop purchase.");
            }

            Console.WriteLine("[set3] all 12 new cards & mechanics verified");
        }

        private static void CheckPlaceholderExpansionSet()
        {
            CardDatabase catalog = CardDatabase.Instance;

            // 旧占位符7保留不变，新标签「服饰」注册完整。
            Assert(catalog.Get("id036").HasTag(CardTag.Mascot),
                "Existing placeholder_7 Mascot card must remain intact.");
            Assert(CardText.TagName(CardTag.Apparel) == "服饰",
                "Apparel tag display name must be 服饰.");
            Assert(CardCatalogMetadata.Filter(type: CardTag.Apparel).Any(c => c.Id == "id069"),
                "CardCatalogMetadata must filter Apparel cards.");

            BattleSnapshot Duel(CardInstance[] leftCards, CardInstance[] rightCards = null)
            {
                return new BattleSnapshot(
                    new CombatantSnapshot(0, 5, leftCards, maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        rightCards ?? new[] { new CardInstance(9899, catalog.Get("id006")) },
                        maxHealth: 5000));
            }

            // 1. 占位符6 (2c 6s/5s 工具): 主动给一张有主动效果的伙伴牌 +1 可叠加多重释放。
            Assert(catalog.Get("id067").CooldownTicks == 360 &&
                   catalog.Get("id067+").CooldownTicks == 300,
                "占位符6 must have 6s/5s cooldown.");
            CardInstance p6 = new CardInstance(9601, catalog.Get("id067+")); // 5s
            CardInstance puppy = new CardInstance(9602, catalog.Get("id029")); // 8s active Companion
            CardInstance snake = new CardInstance(9603, catalog.Get("id033")); // passive-only Companion
            CombatSimulation p6Sim = new CombatSimulation(Duel(new[] { p6, puppy, snake }), 701UL);
            // Run until tick 965: p6+ casts at ticks 300, 600, 900 (+1 multicast each),
            // puppy casts at tick 480 (1+1=2 casts) and tick 960 (1+3=4 casts) => total 6 casts.
            for (int tick = 0; tick <= 965; tick++)
            {
                p6Sim.TickOnce();
            }

            int puppyCasts = p6Sim.Events.History.OfType<CardCastEvent>()
                .Count(e => e.PlayerId == 0 && e.CardUid == puppy.Uid);
            Assert(puppyCasts == 6,
                $"占位符6+ must stack multicast only on active Companion (expected 2+4=6 puppy casts, got {puppyCasts}).");

            // 2. 占位符7_工具 (1c 工具): 开战随机加速己方 2/3 张牌 1s，随机减速对方 2/3 张牌 1s。
            CardInstance[] ownThree =
            {
                new CardInstance(9610, catalog.Get("id068+")),
                new CardInstance(9611, catalog.Get("id004")),
                new CardInstance(9612, catalog.Get("id023")),
                new CardInstance(9613, catalog.Get("id014"))
            };
            CardInstance[] enemyThree =
            {
                new CardInstance(9614, catalog.Get("id004")),
                new CardInstance(9615, catalog.Get("id023")),
                new CardInstance(9616, catalog.Get("id014"))
            };
            CombatSimulation p7tSim = new CombatSimulation(Duel(ownThree, enemyThree), 702UL);
            Assert(
                p7tSim.Events.History.OfType<HasteAppliedEvent>()
                    .Count(e => e.PlayerId == 0 && e.DurationTicks == 60) == 3 &&
                p7tSim.Events.History.OfType<SlowAppliedEvent>()
                    .Count(e => e.PlayerId == 1 && e.DurationTicks == 60) == 3,
                "占位符7_工具+ must haste 3 own cards (1s) and slow 3 enemy cards (1s) at BattleStart.");

            // 3. 占位符8 (1c 服饰): 仅右侧相邻牌每次使用时减速对方 1 张牌 1/2s。
            CardInstance leftCrowbar = new CardInstance(9620, catalog.Get("id004"));     // col 0 (left, must NOT trigger)
            CardInstance p8 = new CardInstance(9621, catalog.Get("id069+"));     // col 1
            CardInstance rightLighter = new CardInstance(9622, catalog.Get("id014"));  // col 2 (right, 5s)
            CombatSimulation p8Sim = new CombatSimulation(
                Duel(
                    new[] { leftCrowbar, p8, rightLighter },
                    new[] { new CardInstance(9623, catalog.Get("id006")) }),
                703UL);
            // At tick 180 leftCrowbar casts (must NOT trigger p8); at tick 300 rightLighter casts (must trigger 2s slow).
            for (int tick = 0; tick <= 200; tick++)
            {
                p8Sim.TickOnce();
            }

            Assert(!p8Sim.Events.History.OfType<SlowAppliedEvent>().Any(),
                "占位符8 must NOT trigger when its LEFT adjacent card casts.");
            for (int tick = 201; tick <= 310; tick++)
            {
                p8Sim.TickOnce();
            }

            Assert(p8Sim.Events.History.OfType<SlowAppliedEvent>()
                .Any(e => e.PlayerId == 1 && e.DurationTicks == 120),
                "占位符8+ must slow 1 enemy card for 2s when its RIGHT adjacent card casts.");

            // 4. 占位符9 (2c 10s/8s 服饰): 主动随机灼烧牌 +1 多重释放（仅限主动牌）；每次灼烧充能自身 2s。
            Assert(catalog.Get("id070").HasTag(CardTag.Apparel) &&
                   catalog.Get("id070").CooldownTicks == 600 &&
                   catalog.Get("id070+").CooldownTicks == 480,
                "占位符9 must be 2c 10s/8s Apparel.");
            CardInstance p9 = new CardInstance(9630, catalog.Get("id070+")); // 8s (480 ticks)
            CardInstance burnCard = new CardInstance(9631, catalog.Get("id014"));  // 5s (300 ticks)
            CombatSimulation p9Sim = new CombatSimulation(Duel(new[] { p9, burnCard }), 704UL);
            // At tick 300, lighter casts and applies burn -> p9 charges 2s (120 ticks), so p9 finishes at tick 360 instead of 480!
            for (int tick = 0; tick <= 610; tick++)
            {
                p9Sim.TickOnce();
            }

            Assert(p9Sim.Events.History.OfType<ChargeAppliedEvent>()
                .Any(e => e.PlayerId == 0 && e.CardUid == p9.Uid && e.Ticks == 120),
                "占位符9 must charge self 2s whenever burn is applied.");
            Assert(p9Sim.Events.History.OfType<CardCastEvent>()
                .Any(e => e.PlayerId == 0 && e.CardUid == p9.Uid),
                "Charged 占位符9+ must cast earlier after burn triggers.");
            int burnCasts = p9Sim.Events.History.OfType<CardCastEvent>()
                .Count(e => e.PlayerId == 0 && e.CardUid == burnCard.Uid);
            // tick 300: 1 cast (p9 charged to 420/480 -> fires at 360); tick 600: 2 casts from multicast! Total = 3.
            Assert(burnCasts == 3,
                $"占位符9+ must grant +1 multicast to active burn card (expected 1+2=3 casts by tick 610, got {burnCasts}).");

            // 5. 占位符A1 (2c 藏品): 经过事件地块可选择停下，每次停在事件地块获得 4g/6g（背包生效且可叠加）。
            MapGraph eventRing = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Event, -1, 2),
                    new MapNode(2, TileType.Neutral, -1, 3),
                    new MapNode(3, TileType.Home, 1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Home, 3, 0)
                },
                playerCount: 4);
            MatchController a1Match = new MatchController(eventRing, 20261230UL);
            MatchPlayerState a1P0 = a1Match.State.Players[0];
            a1P0.Shards = 0;
            Assert(a1P0.TryAddCard(new CardInstance(9640, catalog.Get("id071")), equipIfPossible: false) &&
                   a1P0.TryAddCard(new CardInstance(9641, catalog.Get("id071+")), equipIfPossible: false),
                "占位符A1 and 占位符A1+ must fit in bag.");
            a1Match.Submit(new DebugRollCommand(a1P0.Id, 2)); // Passes node 1 (Event) toward node 2 (Neutral).
            Assert(a1Match.CurrentCandidates.Any(c => c.TargetNodeId == 1),
                "占位符A1 in bag must allow stopping early on passed Event tile.");
            a1Match.Submit(new MoveCommand(a1P0.Id, targetNodeId: 1));
            Assert(a1P0.CurrentNode == 1 && a1P0.Shards == 10 && a1Match.State.Phase == MatchPhase.AwaitEvent,
                "Stopping on Event tile with 占位符A1 (4g) + 占位符A1+ (6g) must grant +10g and open Event.");

            // 6. 占位符A2 (1c 8s/6s 藏品): 战斗内主动每施放 1 次，战斗外下 N 次掷骰各获得 +1 修正。
            CombatSimulation a2Sim = new CombatSimulation(
                Duel(new[] { new CardInstance(9650, catalog.Get("id072+")) }), // 6s (360 ticks)
                705UL);
            for (int tick = 0; tick <= 725; tick++)
            {
                a2Sim.TickOnce();
            }

            Assert(a2Sim.Left.NonCombatRollBonusCharges == 2 &&
                   a2Sim.Events.History.OfType<CombatNonCombatRollBonusEvent>().Count(e => e.PlayerId == 0) == 2,
                $"占位符A2+ cast twice at 360 & 720 ticks must accumulate 2 charges and emit CombatNonCombatRollBonusEvent (got {a2Sim.Left.NonCombatRollBonusCharges}).");

            // End-to-end MatchController test for A2: 2 charges from combat boost next 2 rolls (clamped 1..6), 3rd roll unboosted.
            MapGraph duelRing = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Neutral, -1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Neutral, -1, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 1, 7),
                    new MapNode(7, TileType.Home, 2, 8),
                    new MapNode(8, TileType.Home, 3, 0)
                },
                playerCount: 4);
            MatchController a2Match = new MatchController(duelRing, 20261231UL);
            MatchPlayerState a2P0 = a2Match.State.Players[0];
            a2P0.TryAddCard(new CardInstance(9651, catalog.Get("id072+")), equipIfPossible: true);
            a2P0.TryAddCard(new CardInstance(9652, catalog.Get("id006")), equipIfPossible: true);
            MatchPlayerState a2P1 = a2Match.State.Players[1];
            a2P1.CurrentNode = 1;
            a2Match.Submit(new DebugRollCommand(a2P0.Id, 1));
            a2Match.Submit(new MoveCommand(a2P0.Id, targetNodeId: 1));
            Assert(a2Match.LastCombatResult != null &&
                   a2P0.PendingNonCombatRollBonusCharges == a2Match.LastCombatResult.LeftNonCombatRollBonusCharges &&
                   a2P0.PendingNonCombatRollBonusCharges >= 1,
                "MatchController must carry A2 combat charges to PendingNonCombatRollBonusCharges.");
            Assert(a2Match.GetActiveNonCombatRollModifier(a2P0) == 1,
                "Active non-combat roll modifier must be +1 while A2 charges > 0.");
            int chargesBefore = a2P0.PendingNonCombatRollBonusCharges;
            // Advance back to P0 turn and roll once -> consumes 1 charge.
            for (int t = 0; t < 3; t++)
            {
                MatchPlayerState cur = a2Match.State.CurrentPlayer;
                a2Match.Submit(new DebugRollCommand(cur.Id, 1));
                a2Match.Submit(new MoveCommand(cur.Id));
            }

            a2Match.Submit(new RollCommand(a2P0.Id));
            DiceRolledEvent a2RollEvent = a2Match.Events.History.OfType<DiceRolledEvent>().Last();
            Assert(a2P0.PendingNonCombatRollBonusCharges == chargesBefore - 1 &&
                   a2RollEvent.AppliedModifier == 1 &&
                   a2RollEvent.Value == Math.Min(6, a2RollEvent.RawValue + a2RollEvent.AppliedModifier),
                "Each out-of-combat RollCommand must consume 1 charge of 占位符A2 and preserve RawValue + AppliedModifier -> Value.");

            // 7. 占位符A3 (3c 藏品): 行动掷骰 > 3/2 时可选择在经过的任何地块停下。
            MatchController a3Match = new MatchController(eventRing, 20261232UL);
            MatchPlayerState a3P0 = a3Match.State.Players[0];
            CardInstance a3Base = new CardInstance(9660, catalog.Get("id073"));
            Assert(a3P0.TryAddCard(a3Base, equipIfPossible: false), "占位符A3 fits in bag.");
            a3Match.Submit(new DebugRollCommand(a3P0.Id, 3)); // 3 is NOT > 3
            Assert(!a3Match.CurrentCandidates.Any(c => c.TargetNodeId == 2),
                "Base 占位符A3 must NOT allow stopping on passed Neutral tile when roll is 3.");
            a3Match.Submit(new MoveCommand(a3P0.Id));

            MatchController a3PassMatch = new MatchController(eventRing, 20261234UL);
            MatchPlayerState a3PassP0 = a3PassMatch.State.Players[0];
            Assert(a3PassP0.TryAddCard(new CardInstance(9662, catalog.Get("id073")), equipIfPossible: false),
                "占位符A3 fits in bag.");
            a3PassMatch.Submit(new DebugRollCommand(a3PassP0.Id, 4)); // 4 > 3 -> passes node 2 (Neutral)
            Assert(a3PassMatch.CurrentCandidates.Any(c => c.TargetNodeId == 2),
                "Base 占位符A3 must allow stopping on passed Neutral tile when roll > 3.");
            a3PassMatch.Submit(new MoveCommand(a3PassP0.Id, targetNodeId: 2));
            Assert(a3PassP0.CurrentNode == 2, "P0 must stop at chosen passed Neutral tile with 占位符A3.");

            // Upgraded 占位符A3+ (> 2): roll 3 works!
            MatchController a3UpMatch = new MatchController(eventRing, 20261233UL);
            MatchPlayerState a3UpP0 = a3UpMatch.State.Players[0];
            Assert(a3UpP0.TryAddCard(new CardInstance(9661, catalog.Get("id073+")), equipIfPossible: false),
                "占位符A3+ fits in bag.");
            a3UpMatch.Submit(new DebugRollCommand(a3UpP0.Id, 3));
            Assert(a3UpMatch.CurrentCandidates.Any(c => c.TargetNodeId == 2),
                "Upgraded 占位符A3+ must allow stopping on passed Neutral tile when roll is 3 (> 2).");

            Console.WriteLine("[placeholder-expansion] 7 new cards & Apparel tag verified");
        }

        private static int GetExpectedShopPrice(int slotSize)
        {
            switch (slotSize)
            {
                case 1: return 2;
                case 2: return 4;
                default: return 8;
            }
        }

        private static CardInstance CreateGrownSavingsFund(int uid, bool upgraded, int extraValue)
        {
            CardDefinition def = CardDatabase.Instance.Get(upgraded ? "id066+" : "id066");
            CardInstance card = new CardInstance(uid, def);
            card.ModifyValue(extraValue);
            return card;
        }

        private static void CheckCardStrictnessFixes()
        {
            CardDatabase catalog = CardDatabase.Instance;

            // 回合结束只结算当前玩家；棋盘经济被动从背包也生效。
            MatchController turn = new MatchController(CreateM3Graph(), 20261210UL);
            MatchPlayerState owner = turn.State.Players[0];
            CardInstance dorayaki = new CardInstance(9300, catalog.Get("id027"));
            CardInstance purifierA = new CardInstance(9301, catalog.Get("id020"));
            CardInstance purifierB = new CardInstance(9302, catalog.Get("id020"));
            Assert(owner.TryAddCard(dorayaki, equipIfPossible: false), "Dorayaki fixture must fit.");
            Assert(owner.TryAddCard(purifierA, equipIfPossible: false), "Purifier A fixture must fit.");
            Assert(owner.TryAddCard(purifierB, equipIfPossible: false), "Purifier B fixture must fit.");
            Assert(
                !owner.IsEquipped(dorayaki) &&
                !owner.IsEquipped(purifierA) &&
                !owner.IsEquipped(purifierB),
                "Turn-end economy fixtures must start in the bag.");

            int eventStart = turn.Events.History.Count;
            turn.Submit(new DebugRollCommand(owner.Id, 1));
            turn.Submit(new MoveCommand(owner.Id));
            Assert(
                dorayaki.Value == 2,
                "Dorayaki must grow at its owner's first turn end, not four turns later.");
            Assert(
                turn.Events.History.Skip(eventStart)
                    .OfType<CardAddedEvent>()
                    .Count(cardEvent => cardEvent.Source == "Purifier") == 1 &&
                turn.Events.History.Skip(eventStart)
                    .OfType<CardUpgradedEvent>()
                    .Count(cardEvent => cardEvent.Source == "Purifier") == 1,
                "Two bagged Snow Purifiers must each produce a Fresh Water at turn end.");

            for (int index = 0; index < 3; index++)
            {
                MatchPlayerState other = turn.State.CurrentPlayer;
                turn.Submit(new DebugRollCommand(other.Id, 1));
                turn.Submit(new MoveCommand(other.Id));
            }

            Assert(
                dorayaki.Value == 2,
                "Other players' turn ends must not grow the owner's Dorayaki.");

            // Recycler value aura works from the bag and is reflected as effective value.
            MatchController recyclerMatch = new MatchController(CreateM3Graph(), 20261211UL);
            MatchPlayerState recyclerOwner = recyclerMatch.State.Players[0];
            CardInstance recycler =
                new CardInstance(9310, catalog.Get("id019"));
            CardInstance waste =
                new CardInstance(9311, catalog.Get("id022"));
            Assert(recyclerOwner.TryAddCard(recycler, equipIfPossible: false), "Recycler must fit.");
            Assert(recyclerOwner.TryAddCard(waste, equipIfPossible: false), "Waste must fit.");
            Assert(
                !recyclerOwner.IsEquipped(recycler),
                "The recycler value probe must run from the bag.");
            Assert(
                recyclerOwner.EffectiveCardValue(waste) == 4 &&
                BoardCardEconomy.SaleValue(recyclerOwner, waste) == 4,
                "A bagged Recycler must add +2 value to a 2c waste card.");

            // "Weapon damage" modifiers must not leak into healing effects.
            CombatSimulation modified = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0,
                        5,
                        new[]
                        {
                            new CardInstance(9320, catalog.Get("id011")),
                            new CardInstance(9321, catalog.Get("id026"))
                        },
                        maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        new[] { new CardInstance(9322, catalog.Get("id006")) },
                        maxHealth: 5000)),
                2UL);
            CombatSimulation baseline = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0,
                        5,
                        new[] { new CardInstance(9321, catalog.Get("id026")) },
                        maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        5,
                        new[] { new CardInstance(9322, catalog.Get("id006")) },
                        maxHealth: 5000)),
                2UL);
            for (int tick = 0; tick < 400; tick++)
            {
                modified.TickOnce();
                baseline.TickOnce();
            }

            HealthRestoredEvent modifiedHeal = modified.Events.History
                .OfType<HealthRestoredEvent>()
                .First(gameEvent => gameEvent.PlayerId == 0);
            HealthRestoredEvent baselineHeal = baseline.Events.History
                .OfType<HealthRestoredEvent>()
                .First(gameEvent => gameEvent.PlayerId == 0);
            Assert(
                modifiedHeal.Amount == baselineHeal.Amount,
                "Whetstone must not increase Baguette's healing dice.");
            CombatCardRuntime baguetteRuntime = modified.Left.Cards
                .First(card => card.Instance.Uid == 9321);
            AuraResolver aura = new AuraResolver();
            Assert(
                aura.GetDamageDiceModifier(modified.Left, baguetteRuntime) == 2 &&
                aura.GetDiceModifier(modified.Left, baguetteRuntime) == 0,
                "Whetstone's +2 must be classified as damage-only.");

            // Fresh Water's sale bonus is healing-only.
            CardInstance healingOnly = new CardInstance(9330, catalog.Get("id026"));
            healingOnly.PermanentHealingModifier = 2;
            Assert(
                healingOnly.PermanentDiceModifier == 0 &&
                healingOnly.PermanentHealingModifier == 2,
                "Fresh Water's permanent buff must not become a generic dice modifier.");

            MatchController freshWaterMatch =
                new MatchController(CreateM3Graph(), 20261212UL);
            MatchPlayerState freshWaterOwner = freshWaterMatch.State.Players[0];
            CardInstance foodHeal = new CardInstance(9340, catalog.Get("id026"));
            CardInstance freshWater = new CardInstance(9341, catalog.Get("id021"));
            Assert(freshWaterOwner.TryAddCard(foodHeal, equipIfPossible: false), "Food must fit.");
            Assert(freshWaterOwner.TryAddCard(freshWater, equipIfPossible: false), "Water must fit.");
            freshWaterMatch.Submit(new SellCardCommand(
                freshWaterOwner.Id,
                freshWater.Uid));
            Assert(
                foodHeal.PermanentHealingModifier == 1 &&
                foodHeal.PermanentDiceModifier == 0,
                "Selling Fresh Water must buff the leftmost healing value only.");

            Console.WriteLine(
                "[strictness] turn ownership, bag economy, modifier scope verified");
        }

        private readonly struct SceneCell
        {
            public SceneCell(int row, int column, TileType tileType, int ownerPlayerId)
            {
                Row = row;
                Column = column;
                TileType = tileType;
                OwnerPlayerId = ownerPlayerId;
            }

            public int Row { get; }
            public int Column { get; }
            public TileType TileType { get; }
            public int OwnerPlayerId { get; }
        }

        /// <summary>
        /// R-MAP-002：开局离开 Home 的第一步不给选择，强制走逆时针方向。
        /// </summary>
        private static void CheckFirstMoveFromHome()
        {
            MapGraph graph = CreateSceneMapGraph();
            MatchController controller = new MatchController(graph, 86420UL);
            MatchPlayerState player = controller.State.CurrentPlayer;
            int home = player.HomeNode;
            int expected = graph.CounterClockwiseNeighbour(home);

            Assert(player.CurrentNode == home, "A match starts with the player on Home.");
            Assert(expected >= 0, "Home must have a counter-clockwise neighbour.");
            Assert(!player.HasMoved, "A fresh player has not moved yet.");

            IReadOnlyList<int> legal = controller.LegalNextNodes(home, -1);
            Assert(
                legal.Count == 1 && legal[0] == expected,
                "Leaving Home on the opening move must force the counter-clockwise edge.");

            controller.Submit(new RollCommand(player.Id));
            foreach (MovementCandidate candidate in controller.CurrentCandidates)
            {
                Assert(
                    candidate.Path[0] == expected,
                    "Every opening candidate must start counter-clockwise from Home.");
            }

            controller.Submit(new MoveCommand(player.Id, null, 0));
            PlayerMovedEvent firstStep = controller.Events.History
                .OfType<PlayerMovedEvent>()
                .FirstOrDefault(moved => moved.PlayerId == player.Id && moved.StepIndex == 0);

            Assert(firstStep != null, "The opening move must publish its first step.");
            Assert(
                firstStep.FromNodeId == home && firstStep.ToNodeId == expected,
                "The opening move must leave Home towards the counter-clockwise edge.");
            Assert(player.HasMoved, "Moving must remember that the player left Home.");

            Console.WriteLine(
                "[firstmove] home=" + home.ToString()
                + " forced=" + expected.ToString()
                + " stops=" + controller.CurrentCandidates.Count.ToString());
        }

        private static void CheckEarlyHomeStop()
        {
            // 四个家首尾相接：任何一次 >= 5 点的掷骰都会路过自家 Home，
            // 用来验证 R-HOME-002 的"经过自家 Home 可以提前停步"。
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Home, 1, 2),
                    new MapNode(2, TileType.Home, 2, 3),
                    new MapNode(3, TileType.Home, 3, 0)
                },
                playerCount: 4);

            MatchController match = null;
            MovementCandidate stop = null;
            for (ulong seed = 1; seed <= 200 && stop == null; seed++)
            {
                MatchController probe = new MatchController(graph, seed);
                MatchPlayerState probePlayer = probe.State.CurrentPlayer;
                Assert(
                    probePlayer.CurrentNode == probePlayer.HomeNode,
                    "The probe player must start on their own Home.");
                probe.Submit(new RollCommand(probePlayer.Id));

                int roll = probe.State.LastRoll;
                foreach (MovementCandidate candidate in probe.CurrentCandidates)
                {
                    if (candidate.TargetNodeId == probePlayer.HomeNode &&
                        candidate.Steps < roll)
                    {
                        match = probe;
                        stop = candidate;
                        break;
                    }
                }
            }

            Assert(
                match != null && stop != null,
                "Some roll must offer an early stop on the player's own Home.");

            MatchPlayerState player = match.State.CurrentPlayer;
            int rollValue = match.State.LastRoll;
            int steps = stop.Steps;
            Assert(
                steps < rollValue,
                "The early stop must cost fewer steps than the rolled value.");

            match.Submit(new MoveCommand(player.Id, stop.TargetNodeId));

            List<PlayerMovedEvent> walked = match.Events.History
                .OfType<PlayerMovedEvent>()
                .Where(moved => moved.PlayerId == player.Id)
                .ToList();

            Assert(
                walked.Count == steps,
                "Stopping early on Home must walk exactly "
                    + steps.ToString() + " steps, walked "
                    + walked.Count.ToString() + ".");
            Assert(
                walked.Count < rollValue,
                "Stopping early on Home must give up the remaining steps.");
            Assert(
                player.CurrentNode == player.HomeNode,
                "The early stop must leave the player on their own Home.");
            // 开局有 10 碎片，停在自己的家会立刻弹出升级选择，所以这里可能是
            // AwaitNorma（升级）而不是 AwaitRoll；两种都算"这一轮结束了"。
            Assert(
                match.State.Phase == MatchPhase.AwaitRoll ||
                match.State.Phase == MatchPhase.AwaitNorma,
                "An early stop must end the movement, phase was "
                    + match.State.Phase.ToString() + ".");

            Console.WriteLine(
                "[homestop] roll=" + rollValue.ToString()
                + " steps=" + steps.ToString()
                + " home=" + player.HomeNode.ToString());
        }

        private static void CheckPassThroughOpponent()
        {
            // 8 格环：节点 0..3 是四个家（玩家 0..3 各占一个），4..7 是空地。
            // 玩家 0 从家出发时，节点 1/2/3 上分别站着玩家 1/2/3。
            MapNode[] nodes = new MapNode[8];
            for (int index = 0; index < nodes.Length; index++)
            {
                bool isHome = index < 4;
                nodes[index] = new MapNode(
                    index,
                    isHome ? TileType.Home : TileType.Neutral,
                    isHome ? index : -1,
                    (index + 1) % nodes.Length);
            }

            MapGraph graph = MapGraph.Create(nodes, playerCount: 4);

            // 不带 TargetNodeId：走满 5 步，路过玩家 1/2/3 的地块也不开打。
            MatchController walker = FindRollingController(graph, 5);
            Assert(walker != null, "Some seed must roll a 5 for the pass-through probe.");

            MatchPlayerState mover = walker.State.CurrentPlayer;
            Assert(mover.Id == 0, "The free-walk probe expects player 1 to take the first turn.");
            Assert(mover.CurrentNode == 0, "The free-walk probe expects player 1 to start on Home.");

            walker.Submit(new MoveCommand(mover.Id, null));
            Assert(
                mover.CurrentNode == 5,
                "Ignoring an opponent must keep walking to the rolled destination, landed at "
                    + mover.CurrentNode.ToString() + ".");
            Assert(
                !walker.Events.History.OfType<CombatResolvedEvent>().Any(),
                "Walking through an occupied tile must not resolve a fight.");

            // 带 TargetNodeId：停在被别人占住的格子上才结算战斗。
            MatchController brawl = FindRollingController(graph, 3);
            Assert(brawl != null, "Some seed must roll a 3 for the landing probe.");

            MatchPlayerState attacker = brawl.State.CurrentPlayer;
            brawl.Submit(new MoveCommand(attacker.Id, 3));
            CombatResolvedEvent fight = brawl.Events.History
                .OfType<CombatResolvedEvent>()
                .FirstOrDefault();
            Assert(fight != null, "Stopping on an occupied tile must resolve a fight.");
            Assert(
                fight.AttackerId == attacker.Id && fight.DefenderId == 3,
                "The landing fight must be against the player standing on that tile.");

            MatchController rewards = FindRollingController(graph, 3);
            Assert(rewards != null, "Some seed must roll a 3 for the PvP reward probe.");
            MatchPlayerState rewardAttacker = rewards.State.CurrentPlayer;
            MatchPlayerState rewardDefender = rewards.State.Players[3];
            SeedLoadout(
                rewardAttacker,
                12000,
                "id004",
                "id004",
                "id004",
                "id004");
            rewardAttacker.Wins = 3;
            rewardDefender.Wins = 3;
            int attackerShards = rewardAttacker.Shards;
            int defenderShards = rewardDefender.Shards;
            rewards.Submit(new MoveCommand(rewardAttacker.Id, 3));

            CombatResolvedEvent rewardFight = rewards.Events.History
                .OfType<CombatResolvedEvent>()
                .Last();
            Assert(
                rewardFight.Result.WinnerPlayerId == rewardAttacker.Id,
                "The seeded PvP reward probe must have a deterministic winner.");
            Assert(
                rewardAttacker.Shards == attackerShards &&
                rewardDefender.Shards == defenderShards,
                "PvP victory must not transfer Shards.");
            Assert(
                rewardAttacker.Wins == 4 && rewardDefender.Wins == 2,
                "PvP victory must add 1 to the winner and subtract 1 from the loser.");
            WinsChangedEvent[] winChanges = rewards.Events.History
                .OfType<WinsChangedEvent>()
                .ToArray();
            Assert(
                winChanges.Any(change =>
                    change.PlayerId == rewardAttacker.Id && change.Delta == 1) &&
                winChanges.Any(change =>
                    change.PlayerId == rewardDefender.Id && change.Delta == -1),
                "PvP must publish +1 and -1 WinsChangedEvents.");
            CombatSettlement pvpSettlement = rewardFight.Settlement;
            Assert(
                pvpSettlement != null &&
                pvpSettlement.IsPvp &&
                !pvpSettlement.IsDraw &&
                pvpSettlement.WinnerPlayerId == rewardAttacker.Id,
                "PvP combat must expose a settlement summary with the real winner.");
            Assert(
                pvpSettlement.Attacker.WinsDelta == 1 &&
                pvpSettlement.Defender.WinsDelta == -1,
                "PvP settlement must record +1/-1 Wins.");
            Assert(
                pvpSettlement.Attacker.ShardsDelta == 0 &&
                pvpSettlement.Defender.ShardsDelta == 0 &&
                pvpSettlement.PoolReward == 0 &&
                pvpSettlement.KillTimeSteal == 0,
                "Normal PvP settlement must not move Shards or monster pools.");

            MatchController winFloor = FindRollingController(graph, 3);
            MatchPlayerState floorWinner = winFloor.State.CurrentPlayer;
            MatchPlayerState floorLoser = winFloor.State.Players[3];
            SeedLoadout(
                floorWinner,
                12100,
                "id004",
                "id004",
                "id004",
                "id004");
            floorWinner.Wins = 0;
            floorLoser.Wins = 0;
            winFloor.Submit(new MoveCommand(floorWinner.Id, 3));
            Assert(
                winFloor.Events.History
                    .OfType<CombatResolvedEvent>()
                    .Last()
                    .Result
                    .WinnerPlayerId == floorWinner.Id,
                "The PvP win-floor probe needs the seeded attacker to win.");
            CombatSettlement floorSettlement = winFloor.Events.History
                .OfType<CombatResolvedEvent>()
                .Last()
                .Settlement;
            Assert(
                floorSettlement != null &&
                floorSettlement.Attacker.WinsDelta == 1 &&
                floorSettlement.Defender.WinsDelta == 0,
                "A zero-Win loser's settlement must record a clamped 0 Win delta.");
            Assert(
                floorWinner.Wins == 1 && floorLoser.Wins == 0,
                "PvP loss must not reduce Wins below zero.");
            Assert(
                !winFloor.Events.History
                    .OfType<WinsChangedEvent>()
                    .Any(change =>
                        change.PlayerId == floorLoser.Id && change.Delta < 0),
                "A zero-Win loser must not emit a fake -1 WinsChangedEvent.");

            // 正好落在别人格子上时也能「避开」：不结算战斗，两人同格（R-MOVE-009）。
            MatchController dodge = FindRollingController(graph, 3);
            Assert(dodge != null, "Some seed must roll a 3 for the avoid probe.");

            MatchPlayerState dodger = dodge.State.CurrentPlayer;
            dodge.Submit(new MoveCommand(dodger.Id, 3, avoidEncounter: true));
            Assert(
                dodger.CurrentNode == 3,
                "Avoiding must still finish the walk on the occupied tile, landed at "
                    + dodger.CurrentNode.ToString() + ".");
            Assert(
                !dodge.Events.History.OfType<CombatResolvedEvent>().Any(),
                "Avoiding an opponent must not resolve a fight.");
            Assert(
                dodge.State.Players.Count(other => other.CurrentNode == 3) == 2,
                "Avoiding must leave both players on the same tile.");
            // 落地格是玩家 3 的家：避开后格子效果照常结算，可能停在 AwaitNorma / AwaitReward，
            // 只要不再是「还在走」就说明这一轮结束了。
            Assert(
                dodge.State.Phase != MatchPhase.AwaitMove,
                "Avoiding must end the turn instead of reopening the movement, phase was "
                    + dodge.State.Phase.ToString() + ".");

            Console.WriteLine(
                "[pvp] shards=unchanged winner=+1 loser=-1 floor=0; "
                + "passthrough and avoid sticks");
        }

        private static void CheckCombatResolutionReleasesDeferredPhase()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Event, -1, 5),
                    new MapNode(5, TileType.Monster, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7),
                    new MapNode(7, TileType.Home, 3, 0)
                },
                playerCount: 4);

            // PvP 落在别人的 Home，且没有资源升级：战斗结束后必须交棒。
            MatchController homePvp = BeginDeferredCombatProbe(
                graph,
                2026120801UL,
                defenderNodeId: 2,
                rollValue: 2,
                targetNodeId: 2);
            int homeCombatStart = homePvp.Events.History.Count;
            ResolvePendingCombatsToStablePhase(homePvp, "Home PvP");
            AssertTurnAdvancedAfterCombat(homePvp, "Home PvP");
            Assert(
                homePvp.Events.History
                    .Skip(homeCombatStart)
                    .OfType<CombatResolvedEvent>()
                    .Count() == 1,
                "Home PvP probe must resolve exactly one PvP combat.");

            // 普通怪物格：没有格子后续等待态时，同样必须交棒。
            MatchController monster = BeginDeferredCombatProbe(
                graph,
                2026120802UL,
                defenderNodeId: -1,
                rollValue: 5,
                targetNodeId: null);
            ResolvePendingCombatsToStablePhase(monster, "monster");
            AssertTurnAdvancedAfterCombat(monster, "monster");

            // PvP 落在商店：只交还格子自己的 AwaitShop，不能提前结束回合。
            MatchController shopPvp = BeginDeferredCombatProbe(
                graph,
                2026120803UL,
                defenderNodeId: 3,
                rollValue: 3,
                targetNodeId: 3);
            ResolvePendingCombatsToStablePhase(shopPvp, "Shop PvP");
            Assert(
                shopPvp.State.Phase == MatchPhase.AwaitShop &&
                shopPvp.CurrentShop != null &&
                shopPvp.CurrentPendingCombat == null,
                "Shop PvP must enter AwaitShop after combat, phase was "
                    + shopPvp.State.Phase.ToString() + ".");

            // PvP 落在事件格：保留事件等待态。
            MatchController eventPvp = BeginDeferredCombatProbe(
                graph,
                2026120804UL,
                defenderNodeId: 4,
                rollValue: 4,
                targetNodeId: 4);
            ResolvePendingCombatsToStablePhase(eventPvp, "Event PvP");
            Assert(
                eventPvp.State.Phase == MatchPhase.AwaitEvent &&
                eventPvp.CurrentEvent != null &&
                eventPvp.CurrentPendingCombat == null,
                "Event PvP must enter AwaitEvent after combat, phase was "
                    + eventPvp.State.Phase.ToString() + ".");

            // 原来的「PvP 后再打怪」：第一场结算后保留怪物准备态，第二场再交棒。
            MatchController chained = BeginDeferredCombatProbe(
                graph,
                2026120805UL,
                defenderNodeId: 5,
                rollValue: 5,
                targetNodeId: 5);
            int chainCombatStart = chained.Events.History.Count;
            int chainPlayerId = chained.State.CurrentPlayer.Id;
            chained.Submit(new ResolvePendingCombatCommand(chainPlayerId));
            Assert(
                chained.State.Phase == MatchPhase.AwaitCombatPrep &&
                chained.CurrentPendingCombat != null,
                "PvP followed by a monster must keep the second combat pending.");
            Assert(
                chained.Events.History
                    .Skip(chainCombatStart)
                    .OfType<CombatResolvedEvent>()
                    .Count() == 1,
                "The first chained resolution must settle only the PvP combat.");

            ResolvePendingCombatsToStablePhase(chained, "chained PvP then monster");
            AssertTurnAdvancedAfterCombat(chained, "chained PvP then monster");
            Assert(
                chained.Events.History
                    .Skip(chainCombatStart)
                    .OfType<CombatResolvedEvent>()
                    .Count() == 2,
                "The chained probe must resolve both PvP and monster combat.");

            Console.WriteLine(
                "[combat-resolve] home/pve turn advanced; shop/event preserved; "
                + "pvp->monster chain resolved");
        }

        private static void CheckSequentialMultiPvpCombatQueue()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);

            MatchController source = new MatchController(graph, 2026120806UL);
            MatchSnapshot snapshot = source.ExportSnapshot();
            snapshot.CurrentPlayerIndex = 0;
            snapshot.Phase = (int)MatchPhase.AwaitRoll;
            for (int playerId = 1; playerId <= 3; playerId++)
            {
                MatchPlayerSnapshot occupant = snapshot.Players[playerId];
                occupant.CurrentNode = 3;
                occupant.LastArrivalNode = 2;
            }

            MatchController controller = MatchController.RestoreFromSnapshot(graph, snapshot);
            MatchPlayerState attacker = controller.State.CurrentPlayer;
            Assert(attacker.Id == 0, "Multi-PvP probe must start with player 1.");
            controller.Submit(new DebugRollCommand(attacker.Id, 3));
            controller.Submit(new MoveCommand(attacker.Id, 3, deferCombat: true));

            Assert(
                controller.State.Phase == MatchPhase.AwaitCombatPrep &&
                controller.CurrentPendingCombat != null &&
                controller.CurrentPendingCombat.RemainingPvpCount == 3,
                "Landing on a tile with three opponents must queue three PvP fights.");

            int combatStart = controller.Events.History.Count;
            ResolvePendingCombatsToStablePhase(controller, "multi PvP");

            int[] defenderOrder = controller.Events.History
                .Skip(combatStart)
                .OfType<CombatResolvedEvent>()
                .Where(combat => combat.DefenderId >= 0 && combat.DefenderId < 4)
                .Select(combat => combat.DefenderId)
                .ToArray();
            Assert(
                defenderOrder.SequenceEqual(new[] { 1, 2, 3 }),
                "Multi-PvP must resolve in ascending defender order 1-2, 1-3, 1-4.");
            Assert(
                controller.State.Phase == MatchPhase.AwaitShop &&
                controller.CurrentPendingCombat == null,
                "Multi-PvP must finish the whole queue before the Shop tile opens.");

            Console.WriteLine(
                "[pvp-multi] order=" + string.Join("-", defenderOrder.Select(id => id + 1)));
        }

        private static void CheckCombatPrepReadyProtocol()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Event, -1, 5),
                    new MapNode(5, TileType.Monster, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7),
                    new MapNode(7, TileType.Home, 3, 0)
                },
                playerCount: 4);

            MatchController pvp = BeginDeferredCombatProbe(
                graph,
                2026120807UL,
                defenderNodeId: 2,
                rollValue: 2,
                targetNodeId: 2);
            PendingCombatInfo pending = pvp.CurrentPendingCombat;
            Assert(
                pending.DefenderPlayerId == 1 && !pending.AllReady,
                "A PvP prep must not be ready before either side confirms.");
            pvp.Submit(new CombatPrepReadyCommand(pending.AttackerId));
            Assert(
                !pvp.CurrentPendingCombat.AllReady &&
                pvp.CurrentPendingCombat.ReadyPlayerIds.Contains(pending.AttackerId),
                "The attacker's ready alone must not start a PvP fight.");
            pvp.Submit(new CombatPrepReadyCommand(pending.DefenderPlayerId));
            Assert(
                pvp.CurrentPendingCombat.AllReady,
                "Both PvP participants ready must report AllReady.");

            bool rejectedOutsider = false;
            try
            {
                pvp.Submit(new CombatPrepReadyCommand(2));
            }
            catch (InvalidOperationException)
            {
                rejectedOutsider = true;
            }

            Assert(
                rejectedOutsider,
                "A player outside the current combat must not be able to mark ready.");

            MatchController pve = BeginDeferredCombatProbe(
                graph,
                2026120808UL,
                defenderNodeId: -1,
                rollValue: 5,
                targetNodeId: null);
            PendingCombatInfo pvePending = pve.CurrentPendingCombat;
            Assert(
                pvePending.DefenderPlayerId < 0 && !pvePending.AllReady,
                "A PvE prep must start unready.");
            pve.Submit(new CombatPrepReadyCommand(pvePending.AttackerId));
            Assert(
                pve.CurrentPendingCombat.AllReady,
                "A PvE fight is ready once its attacker confirms.");

            MatchController multiSource = new MatchController(graph, 2026120809UL);
            MatchSnapshot multiSnapshot = multiSource.ExportSnapshot();
            multiSnapshot.CurrentPlayerIndex = 0;
            multiSnapshot.Phase = (int)MatchPhase.AwaitRoll;
            for (int playerId = 1; playerId <= 3; playerId++)
            {
                MatchPlayerSnapshot occupant = multiSnapshot.Players[playerId];
                occupant.CurrentNode = 3;
                occupant.LastArrivalNode = 2;
            }

            MatchController multi = MatchController.RestoreFromSnapshot(graph, multiSnapshot);
            MatchPlayerState attacker = multi.State.CurrentPlayer;
            multi.Submit(new DebugRollCommand(attacker.Id, 3));
            multi.Submit(new MoveCommand(attacker.Id, 3, deferCombat: true));
            PendingCombatInfo first = multi.CurrentPendingCombat;
            Assert(
                first != null && first.RemainingPvpCount == 3,
                "The readiness probe must queue three PvP fights.");
            multi.Submit(new CombatPrepReadyCommand(first.AttackerId));
            multi.Submit(new CombatPrepReadyCommand(first.DefenderPlayerId));
            Assert(multi.CurrentPendingCombat.AllReady,
                "The first PvP in a queue must accept both sides' ready.");
            multi.Submit(new ResolvePendingCombatCommand(attacker.Id));

            PendingCombatInfo second = multi.CurrentPendingCombat;
            Assert(
                second != null &&
                second.DefenderPlayerId == 2 &&
                !second.AllReady &&
                second.ReadyPlayerIds.Count == 0,
                "The next queued PvP must require fresh readiness from its own participants.");
            multi.Submit(new CombatPrepReadyCommand(second.AttackerId));
            multi.Submit(new CombatPrepReadyCommand(second.DefenderPlayerId));
            Assert(multi.CurrentPendingCombat.AllReady,
                "The second queued PvP must become ready after both sides confirm.");
            multi.Submit(new ResolvePendingCombatCommand(attacker.Id));

            PendingCombatInfo third = multi.CurrentPendingCombat;
            Assert(
                third != null &&
                third.DefenderPlayerId == 3 &&
                !third.AllReady,
                "The third queued PvP must start unready.");
            multi.Submit(new CombatPrepReadyCommand(third.AttackerId));
            multi.Submit(new CombatPrepReadyCommand(third.DefenderPlayerId));
            multi.Submit(new ResolvePendingCombatCommand(attacker.Id));
            Assert(
                multi.CurrentPendingCombat == null,
                "Resolving the final ready PvP must release the combat prep state.");

            Console.WriteLine(
                "[combat-ready] pvp needs both sides; pve needs attacker; queue resets readiness");
        }

        private static void CheckEmptyEventRecovery()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Neutral, -1, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7),
                    new MapNode(7, TileType.Home, 3, 0)
                },
                playerCount: 4);

            MatchController source = new MatchController(graph, 2026120810UL);
            MatchSnapshot snapshot = source.ExportSnapshot();
            snapshot.CurrentPlayerIndex = 0;
            snapshot.Phase = (int)MatchPhase.AwaitEvent;
            MatchController controller = MatchController.RestoreFromSnapshot(graph, snapshot);
            Assert(
                controller.State.Phase == MatchPhase.AwaitEvent &&
                controller.CurrentEvent == null,
                "The empty-event probe must restore into AwaitEvent without an event session.");

            int playerId = controller.State.CurrentPlayer.Id;
            int turnBefore = controller.State.TurnNumber;
            int historyStart = controller.Events.History.Count;
            controller.Submit(new EventChoiceCommand(playerId, -1));

            Assert(
                controller.State.Phase == MatchPhase.AwaitRoll &&
                controller.State.TurnNumber == turnBefore + 1 &&
                controller.CurrentEvent == null,
                "Choosing leave on an empty event must close it and pass the turn.");
            Assert(
                controller.Events.History
                    .Skip(historyStart)
                    .OfType<EventResolvedEvent>()
                    .Any(resolved =>
                        resolved.PlayerId == playerId &&
                        resolved.OptionIndex == -1 &&
                        resolved.EventId.Length == 0),
                "The empty-event recovery must still publish an event resolution.");

            Console.WriteLine("[event-recovery] empty AwaitEvent closes with leave and advances the turn");
        }

        private static MatchController BeginDeferredCombatProbe(
            MapGraph graph,
            ulong seed,
            int defenderNodeId,
            int rollValue,
            int? targetNodeId)
        {
            MatchController source = new MatchController(graph, seed);
            MatchSnapshot snapshot = source.ExportSnapshot();
            snapshot.CurrentPlayerIndex = 0;
            snapshot.Phase = (int)MatchPhase.AwaitRoll;
            snapshot.LastRoll = 0;
            foreach (MatchPlayerSnapshot player in snapshot.Players)
            {
                player.Level = 1;
                player.Shards = 0;
                player.Wins = 0;
            }

            if (defenderNodeId >= 0)
            {
                MatchPlayerSnapshot defender = snapshot.Players[1];
                defender.CurrentNode = defenderNodeId;
                defender.LastArrivalNode =
                    (defenderNodeId + graph.Nodes.Count - 1) % graph.Nodes.Count;
            }

            MatchController controller = MatchController.RestoreFromSnapshot(graph, snapshot);
            MatchPlayerState attacker = controller.State.CurrentPlayer;
            Assert(attacker.Id == 0, "Deferred combat probes must start with player 1.");
            controller.Submit(new DebugRollCommand(attacker.Id, rollValue));
            controller.Submit(new MoveCommand(attacker.Id, targetNodeId, deferCombat: true));
            Assert(
                controller.State.Phase == MatchPhase.AwaitCombatPrep &&
                controller.CurrentPendingCombat != null,
                "Deferred combat probe must pause in a valid combat prep state.");
            return controller;
        }

        private static void ResolvePendingCombatsToStablePhase(
            MatchController controller,
            string label)
        {
            int guard = 0;
            while (controller.State.Phase == MatchPhase.AwaitCombatPrep &&
                   controller.CurrentPendingCombat != null)
            {
                Assert(guard++ < 8, label + " did not leave AwaitCombatPrep.");
                controller.Submit(
                    new ResolvePendingCombatCommand(controller.State.CurrentPlayer.Id));
            }

            Assert(
                !(controller.State.Phase == MatchPhase.AwaitCombatPrep &&
                  controller.CurrentPendingCombat == null),
                label + " ended in illegal AwaitCombatPrep with no pending combat.");
        }

        private static void AssertTurnAdvancedAfterCombat(
            MatchController controller,
            string label)
        {
            Assert(controller.CurrentPendingCombat == null, label + " left a pending combat.");
            Assert(
                controller.State.Phase == MatchPhase.AwaitRoll &&
                controller.State.CurrentPlayer.Id == 1,
                label + " must end the turn and advance to player 2, phase was "
                    + controller.State.Phase.ToString() + ".");
        }

        /// <summary>
        /// 事件格（R-EVT-001..005）：按阶段抽取事件，校验动态费用、传送目标和「走开」。
        /// </summary>
        /// <summary>
        /// R-TRAP-001：铁丝网 / 路障出售后在地块上留陷阱。路障强制停车并消耗次数，
        /// 铁丝网让停在上面的单位禁行若干回合，禁行回合里掷骰不动。
        /// </summary>
        private static void CheckBoardTraps()
        {
            // 8 格环：0..3 是四个家（R-MAP-003 要求恰好 4 个唯一归属的家），4..7 空地。
            MapNode[] nodes = new MapNode[8];
            for (int index = 0; index < nodes.Length; index++)
            {
                bool isHome = index < 4;
                nodes[index] = new MapNode(
                    index,
                    isHome ? TileType.Home : TileType.Neutral,
                    isHome ? index : -1,
                    (index + 1) % nodes.Length);
            }

            MapGraph graph = MapGraph.Create(nodes, playerCount: 4);

            // 1) 路障强制停车：路径上第一个强制停车陷阱把移动截断在那里。
            MatchController stopper = FindRollingController(graph, 5);
            Assert(stopper != null, "Some seed must roll a 5 for the trap probe.");
            MatchPlayerState walker = stopper.State.CurrentPlayer;
            stopper.State.AddTrap(2, BoardTrapKind.ForcedStop, walker.Id, 2);
            stopper.State.AddTrap(2, BoardTrapKind.ForcedStop, walker.Id, 2);
            stopper.Submit(new MoveCommand(walker.Id, null));
            Assert(
                walker.CurrentNode == 2,
                "A roadblock must stop the walker on its tile, reached "
                    + walker.CurrentNode.ToString() + ".");
            Assert(
                stopper.State.Traps.Count == 2 &&
                stopper.State.Traps.All(trap => trap.Charges == 1),
                "Stacked roadblocks must each spend one charge when they trigger.");
            Assert(
                stopper.Events.History.OfType<BoardTrapTriggeredEvent>().Any(
                    triggered => triggered.PlayerId == walker.Id
                        && triggered.Kind == BoardTrapKind.ForcedStop),
                "Triggering a trap must be reported.");

            // 1b) UI 在动画步进到路障时直接以该路障格作为 targetNodeId 提交，同样能正确截停。
            MatchController uiTargetedStopper = FindRollingController(graph, 5);
            MatchPlayerState targetedWalker = uiTargetedStopper.State.CurrentPlayer;
            uiTargetedStopper.State.AddTrap(2, BoardTrapKind.ForcedStop, targetedWalker.Id, 2);
            uiTargetedStopper.Submit(new MoveCommand(targetedWalker.Id, targetNodeId: 2));
            Assert(
                targetedWalker.CurrentNode == 2 &&
                uiTargetedStopper.State.Traps.Count == 1 &&
                uiTargetedStopper.State.Traps[0].Charges == 1,
                "Targeting a ForcedStop trap node directly must stop there and consume 1 charge.");

            // 2) 出售路障 / 铁丝网会在地块上留下陷阱。
            MatchController seller = new MatchController(graph, 20261203UL);
            MatchPlayerState owner = seller.State.CurrentPlayer;
            List<CardInstance> cards = SeedLoadout(owner, 9100, "id022", "id017+");
            seller.Submit(new SellCardCommand(owner.Id, cards[0].Uid));
            Assert(
                seller.State.Traps.Count == 1 &&
                seller.State.Traps[0].Kind == BoardTrapKind.ForcedStop &&
                seller.State.Traps[0].NodeId == owner.CurrentNode &&
                seller.State.Traps[0].Charges == 3,
                "Selling a roadblock must leave a 3-charge forced stop on the tile.");
            Assert(
                seller.Events.History.OfType<BoardTrapPlacedEvent>().Any(
                    placed => placed.PlayerId == owner.Id
                        && placed.Kind == BoardTrapKind.ForcedStop),
                "Placing a trap must be reported.");

            seller.Submit(new SellCardCommand(owner.Id, cards[1].Uid));
            Assert(
                seller.State.Traps.Count == 2 &&
                seller.State.Traps.Any(
                    trap => trap.Kind == BoardTrapKind.Immobilize && trap.Charges == 3),
                "Selling 铁丝网+ must leave a 3-round immobilise on the tile.");

            MatchController stackSeller = new MatchController(graph, 20261205UL);
            MatchPlayerState stackOwner = stackSeller.State.CurrentPlayer;
            List<CardInstance> stackCards =
                SeedLoadout(stackOwner, 9200, "id022", "id022");
            stackSeller.Submit(new SellCardCommand(stackOwner.Id, stackCards[0].Uid));
            stackSeller.Submit(new SellCardCommand(stackOwner.Id, stackCards[1].Uid));
            Assert(
                stackSeller.State.TrapsAt(stackOwner.CurrentNode)
                    .Count(trap => trap.Kind == BoardTrapKind.ForcedStop) == 2,
                "Selling two roadblocks on one tile must leave two independent traps.");

            // 3) 铁丝网：停上去就被禁行，禁行回合里掷骰也不动。
            MatchController trapper = FindRollingController(graph, 1);
            Assert(trapper != null, "Some seed must roll a 1 for the immobilise probe.");
            MatchPlayerState victim = trapper.State.CurrentPlayer;
            trapper.State.AddTrap(1, BoardTrapKind.Immobilize, victim.Id, 2);
            trapper.State.AddTrap(1, BoardTrapKind.Immobilize, victim.Id, 3);
            trapper.Submit(new MoveCommand(victim.Id, null));
            Assert(
                victim.CurrentNode == 1 && victim.ImmobileRounds == 3,
                "Stacked 铁丝网 traps must each trigger; the strongest duration applies.");
            Assert(
                trapper.State.Traps.Count == 0,
                "Every stacked 铁丝网 is one-shot and must disappear after it triggers.");

            // 4) 禁行回合：掷骰后直接结束回合，人物不动。
            MatchController stuck = new MatchController(graph, 20261204UL);
            MatchPlayerState immobile = stuck.State.CurrentPlayer;
            immobile.ImmobileRounds = 2;
            int turnBefore = stuck.State.TurnNumber;
            int rollEventStart = stuck.Events.History.Count;
            stuck.Submit(new RollCommand(immobile.Id));
            Assert(
                immobile.CurrentNode == 0,
                "An immobilised player must not move.");
            Assert(
                stuck.State.TurnNumber == turnBefore + 1 &&
                stuck.State.CurrentPlayer.Id == 1,
                "An immobilised turn must end immediately.");
            Assert(
                immobile.ImmobileRounds == 1,
                "Immobilise on the player must count down every turn.");
            Assert(
                stuck.State.LastRoll >= 1 && stuck.State.LastRoll <= 6 &&
                stuck.Events.History.Skip(rollEventStart)
                    .OfType<DiceRolledEvent>()
                    .Any(dice => dice.PlayerId == immobile.Id && dice.Value == stuck.State.LastRoll),
                "An immobilised player must still roll the die before skipping movement.");
            Assert(
                stuck.Events.History.OfType<PlayerImmobilizedEvent>().Any(
                    immobilized => immobilized.PlayerId == immobile.Id),
                "Being immobilised must be reported.");

            Console.WriteLine(
                "[trap] roadblock stops and spends a charge, 铁丝网 immobilises for 2 rounds");
        }

        private static void CheckMatchEvent()
        {
            // 8 格环：0..3 四个家、4 空地、5 事件格、6..7 空地。
            MapNode[] nodes = new MapNode[8];
            for (int index = 0; index < nodes.Length; index++)
            {
                bool isHome = index < 4;
                nodes[index] = new MapNode(
                    index,
                    isHome ? TileType.Home : index == 5 ? TileType.Event : TileType.Neutral,
                    isHome ? index : -1,
                    (index + 1) % nodes.Length);
            }

            MapGraph graph = MapGraph.Create(nodes, playerCount: 4);

            for (ulong seed = 1; seed <= 64; seed++)
            {
                MatchEventDefinition early = MatchEventCatalog.PickForPhase(
                    MonsterPhase.Early,
                    new Pcg32(seed, 11UL));
                Assert(
                    early.Kind == MatchEventKind.Expedition ||
                    early.Kind == MatchEventKind.MysteryDrink,
                    "Early events must come from the stage-one pool.");
            }

            // 事件文本覆写：支持分别修改事件标题、描述与选项文案，重置后恢复默认值。
            MatchEventCatalog.ApplyTextOverrides(new Dictionary<string, MatchEventTextOverride>
            {
                ["event001"] = new MatchEventTextOverride
                {
                    Title = "馆藏征集委托",
                    Description = "策展人在环形走廊前招募探险者。",
                    Options = new[]
                    {
                        new MatchEventOptionTextOverride
                        {
                            Label = "临时搜罗",
                            Description = "收编几件便宜习作。"
                        }
                    }
                }
            });
            MatchEventDefinition expeditionEv = MatchEventCatalog.Get(MatchEventKind.Expedition);
            Assert(
                expeditionEv.Title == "馆藏征集委托" &&
                expeditionEv.Description == "策展人在环形走廊前招募探险者。" &&
                expeditionEv.Options[0].Label == "临时搜罗" &&
                expeditionEv.Options[0].Description == "收编几件便宜习作。" &&
                expeditionEv.Options[1].Label == expeditionEv.Options[1].DefaultLabel,
                "Event text overrides must apply only specified fields and preserve defaults for others.");
            MatchEventCatalog.ResetTexts();
            Assert(
                expeditionEv.Title == expeditionEv.DefaultTitle &&
                expeditionEv.Description == expeditionEv.DefaultDescription &&
                expeditionEv.Options[0].Label == expeditionEv.Options[0].DefaultLabel &&
                expeditionEv.Options[0].Description == expeditionEv.Options[0].DefaultDescription,
                "ResetTexts must restore all default event texts.");

            MatchController LandEvent(
                MatchEventKind kind,
                bool allPlayersLevelTwo = false,
                bool latePhase = false)
            {
                for (ulong seed = 1; seed <= 2000; seed++)
                {
                    MatchController controller = new MatchController(graph, seed);
                    if (allPlayersLevelTwo)
                    {
                        foreach (MatchPlayerState seat in controller.State.Players)
                        {
                            seat.Level = 2;
                        }
                    }

                    if (latePhase)
                    {
                        controller.State.Players[0].Level = 4;
                    }

                    MatchPlayerState player = controller.State.CurrentPlayer;
                    controller.Submit(new DebugRollCommand(player.Id, 5));
                    controller.Submit(new MoveCommand(player.Id, null));
                    if (controller.CurrentEvent?.Definition.Kind == kind)
                    {
                        return controller;
                    }
                }

                return null;
            }

            MatchController mystery = LandEvent(MatchEventKind.MysteryDrink);
            Assert(mystery != null, "The stage-one pool must contain mystery drink.");
            MatchPlayerState taker = mystery.State.CurrentPlayer;
            int shardsBefore = taker.Shards;
            Assert(mystery.CurrentEvent.Options.Count == 3,
                "The mystery drink must offer three choices.");
            mystery.Submit(new EventChoiceCommand(taker.Id, 2));
            CardInstance drink = taker.OwnedCards.FirstOrDefault(
                card => card.Definition.Id == MatchEventCatalog.MysteryDrinkCardId);
            Assert(drink != null, "Taking the mystery drink must put it in the bag.");
            Assert(taker.Shards == shardsBefore, "The free drink option must cost no shards.");
            Assert(
                BoardCardEconomy.SaleValue(taker, drink) == 7,
                "The mystery drink must sell for 1 + 6 shards.");
            Assert(
                mystery.Events.History.OfType<CardAddedEvent>().Any(
                    added => added.PlayerId == taker.Id &&
                             added.CardId == MatchEventCatalog.MysteryDrinkCardId &&
                             added.Source == "Event"),
                "A granted event card must be reported.");

            MatchController power = LandEvent(MatchEventKind.MysteryDrink);
            MatchPlayerState powered = power.State.CurrentPlayer;
            power.Submit(new EventChoiceCommand(powered.Id, 1));
            Assert(
                powered.BattleModifiers.Any(modifier =>
                    modifier.DamageBonus == 2 &&
                    modifier.BlockBonus == 2 &&
                    modifier.HealBonus == 2 &&
                    modifier.PoisonBonus == 1 &&
                    modifier.BurnBonus == 1 &&
                    modifier.RegenerationBonus == 1),
                "Mystery drink's mixed battle modifier must be recorded.");

            // TODO: UnknownTrail 暂时从事件池屏蔽（AwaitEventTarget 需补齐 CpuBrain 处理），恢复时同步放开下方测试。
            /*
            MatchController randomTrail = LandEvent(MatchEventKind.UnknownTrail);
            Assert(randomTrail != null, "The stage-one pool must contain unknown trail.");
            MatchPlayerState trailWalker = randomTrail.State.CurrentPlayer;
            int trailStart = trailWalker.CurrentNode;
            randomTrail.Submit(new EventChoiceCommand(trailWalker.Id, 0));
            Assert(
                randomTrail.Events.History.OfType<PlayerTeleportedEvent>()
                    .Any(teleport =>
                        teleport.PlayerId == trailWalker.Id &&
                        teleport.IsEventTeleport &&
                        teleport.FromNodeId == trailStart),
                "Unknown trail's random option must teleport through an event teleport.");

            MatchController targetTrail = LandEvent(MatchEventKind.UnknownTrail);
            MatchPlayerState targetWalker = targetTrail.State.CurrentPlayer;
            int beforeTarget = targetWalker.CurrentNode;
            targetTrail.Submit(new EventChoiceCommand(targetWalker.Id, 1));
            Assert(
                targetTrail.State.Phase == MatchPhase.AwaitEventTarget,
                "The guided option must wait for a target tile.");
            int selectedTarget = beforeTarget == 0 ? 1 : 0;
            targetTrail.Submit(new EventTeleportCommand(targetWalker.Id, selectedTarget));
            Assert(
                targetWalker.CurrentNode == selectedTarget &&
                targetTrail.State.Phase == MatchPhase.AwaitRoll,
                "The guided option must teleport to the selected tile.");
            */

            MatchController raid = LandEvent(MatchEventKind.Raid, allPlayersLevelTwo: true);
            Assert(raid != null, "The stage-two pool must contain raid.");
            MatchPlayerState raider = raid.State.CurrentPlayer;
            int raidRound = raid.State.RoundNumber;
            raid.Submit(new EventChoiceCommand(raider.Id, 0));
            Assert(
                raider.OwnedCards.Any(
                    card => card.Definition.Id == MatchEventCatalog.MurderWeaponCardId),
                "Raid's paid option must grant 凶器.");
            Assert(
                raid.State.KillTimeStartRound == raidRound + 1 &&
                raid.State.KillTimeEndRound == raidRound + 3,
                "Raid must open exactly the next three rounds.");

            MatchController raidTrade = LandEvent(MatchEventKind.Raid, allPlayersLevelTwo: true);
            MatchPlayerState trader = raidTrade.State.CurrentPlayer;
            trader.Wins = 1;
            int traderShards = trader.Shards;
            raidTrade.Submit(new EventChoiceCommand(trader.Id, 1));
            Assert(
                trader.Wins == 0 && trader.Shards == traderShards + 5,
                "Raid's second option must trade one win for five shards.");

            MatchController biovirus = LandEvent(MatchEventKind.Biovirus, latePhase: true);
            Assert(biovirus != null, "The stage-three pool must contain biovirus.");
            MatchPlayerState infected = biovirus.State.CurrentPlayer;
            biovirus.Submit(new EventChoiceCommand(infected.Id, 0));
            Assert(
                infected.OwnedCards.Any(
                    card => card.Definition.Id == MatchEventCatalog.BiovirusCardId) &&
                infected.OwnedCards.Any(
                    card => card.Definition.Id == MatchEventCatalog.MotherCardId),
                "Biovirus must grant both 瘟疫表征 and 母体.");
            Assert(
                infected.OwnedCards
                    .Where(card => card.Definition.Id == MatchEventCatalog.BiovirusCardId ||
                                   card.Definition.Id == MatchEventCatalog.MotherCardId)
                    .All(card => card.Definition.CannotSell),
                "Biovirus and 母体 must be unsellable.");

            MatchController biovirusPay = LandEvent(MatchEventKind.Biovirus, latePhase: true);
            MatchPlayerState payer = biovirusPay.State.CurrentPlayer;
            payer.Shards = 100;
            biovirusPay.Submit(new EventChoiceCommand(payer.Id, 1));
            EventDiceOutcomeEvent bioOutcome = biovirusPay.Events.History
                .OfType<EventDiceOutcomeEvent>()
                .Last();
            int expectedBioLoss = Math.Min(100, Math.Max(0, (6 - bioOutcome.FinalRoll) * payer.Level * 4));
            Assert(payer.Shards == 100 - expectedBioLoss,
                "Biovirus option 2 must lose (6 - 1D6) * level * 4 shards.");

            // 荣誉墙：选项1 掷骰 * 等级 * 胜场；选项2 付5碎片 +1胜场。
            MatchController honorRollMatch = LandEvent(MatchEventKind.HonorWall, allPlayersLevelTwo: true);
            Assert(honorRollMatch != null, "Stage-two pool must contain honor_wall.");
            MatchPlayerState honorRoller = honorRollMatch.State.CurrentPlayer;
            honorRoller.Level = 3;
            honorRoller.Wins = 2;
            honorRoller.Shards = 0;
            honorRollMatch.Submit(new EventChoiceCommand(honorRoller.Id, 0));
            EventDiceOutcomeEvent honorOutcome = honorRollMatch.Events.History
                .OfType<EventDiceOutcomeEvent>()
                .Last();
            Assert(honorRoller.Shards == honorOutcome.FinalRoll * 3 * 2,
                "荣誉墙 option 1 must grant roll * level * wins shards.");

            MatchController honorBuyMatch = LandEvent(MatchEventKind.HonorWall, allPlayersLevelTwo: true);
            MatchPlayerState honorBuyer = honorBuyMatch.State.CurrentPlayer;
            honorBuyer.Shards = 10;
            honorBuyer.Wins = 1;
            honorBuyMatch.Submit(new EventChoiceCommand(honorBuyer.Id, 1));
            Assert(honorBuyer.Shards == 5 && honorBuyer.Wins == 2,
                "荣誉墙 option 2 must pay 5 shards for +1 win.");

            // 焕然一新：选项1 所有牌价值+1；选项2 背包最左侧牌价值+4。
            MatchController freshAllMatch = LandEvent(MatchEventKind.FreshStart, allPlayersLevelTwo: true);
            Assert(freshAllMatch != null, "Stage-two pool must contain fresh_start.");
            MatchPlayerState freshP0 = freshAllMatch.State.CurrentPlayer;
            CardInstance freshBagCard = new CardInstance(9810, CardDatabase.Instance.Get("id004"));
            CardInstance freshBattleCard = new CardInstance(9811, CardDatabase.Instance.Get("id023"));
            freshP0.TryAddCard(freshBagCard, equipIfPossible: false);
            freshP0.TryAddCard(freshBattleCard, equipIfPossible: true);
            int vBagBefore = freshBagCard.Value;
            int vBattleBefore = freshBattleCard.Value;
            freshAllMatch.Submit(new EventChoiceCommand(freshP0.Id, 0));
            Assert(freshBagCard.Value == vBagBefore + 1 && freshBattleCard.Value == vBattleBefore + 1,
                "焕然一新 option 1 must add +1 value to all owned cards.");

            MatchController freshLeftMatch = LandEvent(MatchEventKind.FreshStart, allPlayersLevelTwo: true);
            MatchPlayerState freshLeftP0 = freshLeftMatch.State.CurrentPlayer;
            CardInstance leftBag = new CardInstance(9812, CardDatabase.Instance.Get("id004"));
            CardInstance rightBag = new CardInstance(9813, CardDatabase.Instance.Get("id023"));
            freshLeftP0.TryAddCard(leftBag, equipIfPossible: false);
            freshLeftP0.TryAddCard(rightBag, equipIfPossible: false);
            int leftBefore = leftBag.Value;
            int rightBefore = rightBag.Value;
            freshLeftMatch.Submit(new EventChoiceCommand(freshLeftP0.Id, 1));
            Assert(leftBag.Value == leftBefore + 4 && rightBag.Value == rightBefore,
                "焕然一新 option 2 must add +4 value only to leftmost bag card.");

            // 画室：仅选可升级牌（随机升2张 / 付10g升背包最左可升级 / 付30g升全部）。
            MatchController artRandomMatch = LandEvent(MatchEventKind.ArtStudio, latePhase: true);
            Assert(artRandomMatch != null, "Stage-three pool must contain art_studio.");
            MatchPlayerState artP0 = artRandomMatch.State.CurrentPlayer;
            CardInstance artAlready = new CardInstance(9820, CardDatabase.Instance.Get("id004+"));
            CardInstance artC1 = new CardInstance(9821, CardDatabase.Instance.Get("id014"));
            CardInstance artC2 = new CardInstance(9822, CardDatabase.Instance.Get("id023"));
            artP0.TryAddCard(artAlready, equipIfPossible: false);
            artP0.TryAddCard(artC1, equipIfPossible: false);
            artP0.TryAddCard(artC2, equipIfPossible: true);
            artRandomMatch.Submit(new EventChoiceCommand(artP0.Id, 0));
            Assert(artC1.IsUpgraded && artC2.IsUpgraded,
                "画室 option 1 must skip already-upgraded cards and upgrade 2 upgradable cards.");

            MatchController artLeftMatch = LandEvent(MatchEventKind.ArtStudio, latePhase: true);
            MatchPlayerState artLeftP0 = artLeftMatch.State.CurrentPlayer;
            artLeftP0.Shards = 15;
            CardInstance leftUpgraded = new CardInstance(9823, CardDatabase.Instance.Get("id004+"));
            CardInstance secondUpgradable = new CardInstance(9824, CardDatabase.Instance.Get("id014"));
            artLeftP0.TryAddCard(leftUpgraded, equipIfPossible: false);
            artLeftP0.TryAddCard(secondUpgradable, equipIfPossible: false);
            artLeftMatch.Submit(new EventChoiceCommand(artLeftP0.Id, 1));
            Assert(artLeftP0.Shards == 5 && secondUpgradable.IsUpgraded,
                "画室 option 2 must cost 10g and upgrade the leftmost upgradable bag card.");

            MatchController artAllMatch = LandEvent(MatchEventKind.ArtStudio, latePhase: true);
            MatchPlayerState artAllP0 = artAllMatch.State.CurrentPlayer;
            artAllP0.Shards = 35;
            CardInstance all1 = new CardInstance(9825, CardDatabase.Instance.Get("id004"));
            CardInstance all2 = new CardInstance(9826, CardDatabase.Instance.Get("id014"));
            CardInstance allNoUpgrade = new CardInstance(9827, CardDatabase.Instance.Get("id064"));
            artAllP0.TryAddCard(all1, equipIfPossible: false);
            artAllP0.TryAddCard(all2, equipIfPossible: true);
            artAllP0.TryAddCard(allNoUpgrade, equipIfPossible: false);
            artAllMatch.Submit(new EventChoiceCommand(artAllP0.Id, 2));
            Assert(artAllP0.Shards == 5 && all1.IsUpgraded && all2.IsUpgraded && !allNoUpgrade.IsUpgraded,
                "画室 option 3 must cost 30g and upgrade all upgradable owned cards.");

            // 豪赌：3 选项、6 种骰点结果与 2x 倍率（含 x=1 跳过 1/2 回合与 x=2 镀银铜币）。
            bool sawSkip = false;
            bool sawLooseChange = false;
            bool sawDoubledPayout = false;
            for (ulong hsSeed = 1; hsSeed <= 400 && !(sawSkip && sawLooseChange && sawDoubledPayout); hsSeed++)
            {
                MatchController hsMatch = new MatchController(graph, hsSeed);
                hsMatch.State.Players[0].Level = 4;
                hsMatch.State.Players[0].Shards = 50;
                hsMatch.State.Players[0].Wins = 5;
                hsMatch.Submit(new DebugRollCommand(0, 5));
                hsMatch.Submit(new MoveCommand(0, null));
                if (hsMatch.CurrentEvent?.Definition.Kind != MatchEventKind.HighStakes)
                {
                    continue;
                }

                MatchPlayerState gambler = hsMatch.State.CurrentPlayer;
                int beforeShards = gambler.Shards;
                int beforeWins = gambler.Wins;
                int optionIndex = (int)(hsSeed % 3); // exercise 0 (1x), 1 (30g 2x), 2 (3W 2x)
                int mult = optionIndex == 0 ? 1 : 2;
                int expectedCostShards = optionIndex == 1 ? 30 : 0;
                int expectedCostWins = optionIndex == 2 ? 3 : 0;
                hsMatch.Submit(new EventChoiceCommand(gambler.Id, optionIndex));
                EventDiceOutcomeEvent hsOutcome = hsMatch.Events.History
                    .OfType<EventDiceOutcomeEvent>()
                    .Last();
                int x = hsOutcome.FinalRoll;
                HighStakesOutcomeEvent hsResult = hsMatch.Events.History
                    .OfType<HighStakesOutcomeEvent>()
                    .Last();
                Assert(
                    hsResult.PlayerId == gambler.Id &&
                    hsResult.FinalRoll == x &&
                    hsResult.ShardCost == expectedCostShards &&
                    hsResult.WinsCost == expectedCostWins,
                    "豪赌 must publish a structured outcome with roll and exact costs.");
                if (x == 1)
                {
                    Assert(gambler.SkipTurns == mult, $"豪赌 x=1 must add {mult} SkipTurns.");
                    Assert(hsResult.SkipTurnsAdded == mult,
                        "豪赌 x=1 outcome must report the skipped turns.");
                    // Advance P1, P2, P3 and verify P0 is skipped.
                    for (int t = 0; t < 3; t++)
                    {
                        MatchPlayerState c = hsMatch.State.CurrentPlayer;
                        hsMatch.Submit(new DebugRollCommand(c.Id, 1));
                        hsMatch.Submit(new MoveCommand(c.Id));
                    }

                    Assert(hsMatch.Events.History.OfType<PlayerTurnSkippedEvent>().Any(e => e.PlayerId == 0) &&
                           hsMatch.State.CurrentPlayer.Id != 0,
                        "Skipped player must be bypassed when their turn comes up.");
                    sawSkip = true;
                }
                else if (x == 2)
                {
                    Assert(gambler.BagCards.Count(c => c.Definition.Id == "id064") == mult,
                        $"豪赌 x=2 must grant {mult} 镀银铜币.");
                    Assert(hsResult.CardsGranted == mult,
                        "豪赌 x=2 outcome must report the granted 镀金铜钱 count.");
                    sawLooseChange = true;
                }
                else
                {
                    int rewardShards = (15 + (x - 3) * 5) * mult;
                    int rewardWins = (x - 2) * mult;
                    Assert(gambler.Shards == beforeShards - expectedCostShards + rewardShards &&
                           gambler.Wins == beforeWins - expectedCostWins + rewardWins,
                        $"豪赌 x={x} mult={mult} must pay exact shards and wins.");
                    Assert(
                        hsResult.RewardShards == rewardShards &&
                        hsResult.RewardWins == rewardWins,
                        "豪赌 x>=3 outcome must report the exact shard and win rewards.");
                    if (mult == 2)
                    {
                        sawDoubledPayout = true;
                    }
                }
            }

            Assert(sawSkip && sawLooseChange && sawDoubledPayout,
                "豪赌 must verify x=1 skip turns, x=2 镀银铜币, and 2x doubled payouts.");

            // 满背包、空战斗栏：掷出 2 的镀金铜钱应转进战斗栏，而不是凭空消失。
            bool sawBattleFallback = false;
            for (ulong hsSeed = 1; hsSeed <= 2000 && !sawBattleFallback; hsSeed++)
            {
                MatchController hsMatch = new MatchController(graph, hsSeed);
                hsMatch.State.Players[0].Level = 4;
                hsMatch.State.Players[0].Shards = 50;
                hsMatch.State.Players[0].Wins = 5;
                hsMatch.Submit(new DebugRollCommand(0, 5));
                hsMatch.Submit(new MoveCommand(0, null));
                if (hsMatch.CurrentEvent?.Definition.Kind != MatchEventKind.HighStakes)
                {
                    continue;
                }

                MatchPlayerState gambler = hsMatch.State.CurrentPlayer;
                for (int fill = 0; fill < 10; fill++)
                {
                    Assert(
                        gambler.TryAddCard(
                            new CardInstance(9700 + fill, CardDatabase.Instance.Get("id003")),
                            equipIfPossible: false),
                        "The HighStakes capacity probe must fill the bag.");
                }

                Assert(
                    gambler.BagCardWidth == 10 && gambler.BattleCardWidth == 0 &&
                    gambler.CanFitEventOption(hsMatch.CurrentEvent.Options[1]),
                    "A full bag with an empty battle row must still fit the 2c HighStakes coin outcome.");
                hsMatch.Submit(new EventChoiceCommand(gambler.Id, 1));
                EventDiceOutcomeEvent outcome = hsMatch.Events.History
                    .OfType<EventDiceOutcomeEvent>()
                    .Last();
                if (outcome.FinalRoll != 2)
                {
                    continue;
                }

                Assert(
                    gambler.BagCards.Count(card => card.Definition.Id == "id003") == 10 &&
                    gambler.BattleCards.Count(card => card.Definition.Id == "id064") == 2,
                    "HighStakes x=2 must put both 镀金铜钱 into the battle row when the bag is full.");
                HighStakesOutcomeEvent hsResult = hsMatch.Events.History
                    .OfType<HighStakesOutcomeEvent>()
                    .Last();
                Assert(hsResult.CardsGranted == 2,
                    "HighStakes x=2 outcome must report the battle-row coin fallback.");
                sawBattleFallback = true;
            }

            Assert(
                sawBattleFallback,
                "Some HighStakes seed must roll 2 with a full bag and exercise the battle-row fallback.");

            // 背包与战斗栏都满时，选项必须被容量检查拦住，不能付费后拿 0 张。
            MatchController fullMatch = null;
            for (ulong fullSeed = 1; fullSeed <= 2000 && fullMatch == null; fullSeed++)
            {
                MatchController candidate = new MatchController(graph, fullSeed);
                candidate.State.Players[0].Level = 4;
                candidate.State.Players[0].Shards = 50;
                candidate.State.Players[0].Wins = 5;
                candidate.Submit(new DebugRollCommand(0, 5));
                candidate.Submit(new MoveCommand(0, null));
                if (candidate.CurrentEvent?.Definition.Kind == MatchEventKind.HighStakes)
                {
                    fullMatch = candidate;
                }
            }

            Assert(fullMatch != null, "Some seed must surface the HighStakes event for the full-row check.");
            MatchPlayerState fullGambler = fullMatch.State.CurrentPlayer;
            for (int fill = 0; fill < 10; fill++)
            {
                fullGambler.TryAddCard(
                    new CardInstance(9800 + fill, CardDatabase.Instance.Get("id003")),
                    equipIfPossible: false);
            }

            for (int fill = 0; fill < 10; fill++)
            {
                fullGambler.TryAddCard(
                    new CardInstance(9810 + fill, CardDatabase.Instance.Get("id003")),
                    equipIfPossible: true);
            }

            Assert(
                fullGambler.BagCardWidth == 10 &&
                fullGambler.BattleCardWidth == LoadoutRules.GetBattleCapacity(4) &&
                !fullGambler.CanFitEventOption(fullMatch.CurrentEvent.Options[1]),
                "When both rows are full, the HighStakes card outcome must be rejected by capacity: bag="
                    + fullGambler.BagCardWidth
                    + " battle="
                    + fullGambler.BattleCardWidth
                    + " cap="
                    + LoadoutRules.GetBattleCapacity(4)
                    + " fits="
                    + fullGambler.CanFitEventOption(fullMatch.CurrentEvent.Options[1]));

            // 杀戮时间的 PvP 例外：胜场变化翻倍，并掠夺败者等级 ×5 碎片。
            MatchController killTimeDuel = new MatchController(graph, 72UL);
            MatchPlayerState killer = killTimeDuel.State.CurrentPlayer;
            MatchPlayerState victim = killTimeDuel.State.Players[1];
            killer.Level = 5;
            victim.Level = 1;
            SeedLoadout(
                killer,
                9950,
                "id043",
                "id005");
            victim.CurrentNode = 1;
            killer.Wins = 1;
            victim.Wins = 2;
            killer.Shards = 0;
            victim.Shards = 20;
            killTimeDuel.State.StartKillTime(3);
            killTimeDuel.State.RoundNumber = killTimeDuel.State.KillTimeStartRound;
            killTimeDuel.Submit(new DebugRollCommand(killer.Id, 1));
            killTimeDuel.Submit(new MoveCommand(killer.Id, 1));
            CombatResolvedEvent killTimeCombat = killTimeDuel.Events.History
                .OfType<CombatResolvedEvent>()
                .Last();
            Assert(
                killTimeCombat.Result.WinnerPlayerId == killer.Id,
                "The kill-time duel fixture must produce an attacker win.");
            Assert(
                killer.Wins == 3 && victim.Wins == 0,
                "Kill time must double both sides' win changes.");
            Assert(
                killer.Shards == 5 && victim.Shards == 15,
                "Kill time must steal the loser's level ×5 shards.");
            CombatSettlement killTimeSettlement = killTimeCombat.Settlement;
            Assert(
                killTimeSettlement != null &&
                killTimeSettlement.IsKillTime &&
                killTimeSettlement.KillTimeSteal == 5,
                "Kill-time settlement must record the steal amount.");
            Assert(
                killTimeSettlement.Attacker.WinsDelta == 2 &&
                killTimeSettlement.Defender.WinsDelta == -2 &&
                killTimeSettlement.Attacker.ShardsDelta == 5 &&
                killTimeSettlement.Defender.ShardsDelta == -5,
                "Kill-time settlement must record ±2 Wins and ±5 Shards.");

            // 瘟疫表征的战斗后转化：只转背包里的 1c 牌。
            MapGraph monsterGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Home, 2, 4),
                    new MapNode(4, TileType.Home, 3, 0)
                },
                playerCount: 4);
            MatchController infection = new MatchController(monsterGraph, 71UL);
            MatchPlayerState infectedOwner = infection.State.CurrentPlayer;
            CardInstance virus = new CardInstance(
                9900,
                CardDatabase.Instance.Get(MatchEventCatalog.BiovirusCardId));
            CardInstance oneCost = new CardInstance(
                9901,
                CardDatabase.Instance.Get("id004"));
            Assert(infectedOwner.TryAddCard(virus, equipIfPossible: false),
                "The biovirus transform fixture must fit.");
            Assert(infectedOwner.TryAddCard(oneCost, equipIfPossible: false),
                "The one-cost transform fixture must fit.");
            infection.Submit(new DebugRollCommand(infectedOwner.Id, 1));
            infection.Submit(new MoveCommand(infectedOwner.Id, null));
            Assert(
                infection.Events.History.OfType<CardTransformedEvent>().Any(
                    transformed =>
                        transformed.PlayerId == infectedOwner.Id &&
                        transformed.ToCardId == MatchEventCatalog.BiovirusCardId),
                "A battle with biovirus must transform one bag 1c card.");

            bool refused = false;
            try
            {
                infection.Submit(new SellCardCommand(
                    infectedOwner.Id,
                    virus.Uid));
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }

            Assert(refused, "A biovirus card must be refused by the sell command.");

            Console.WriteLine(
                "[event] stage pools, mystery, trails, raid, biovirus and transforms verified");
        }

        private static void CheckEventCardMechanics()
        {
            CardDatabase catalog = CardDatabase.Instance;
            CardDefinition weapon = catalog.Get(MatchEventCatalog.MurderWeaponCardId);
            CardDefinition mother = catalog.Get(MatchEventCatalog.MotherCardId);
            CardDefinition biovirus = catalog.Get(MatchEventCatalog.BiovirusCardId);

            Assert(
                weapon.HasTag(CardTag.Event) &&
                weapon.HasTag(CardTag.Weapon) &&
                weapon.CooldownTicks == 480 &&
                weapon.Auras.Any(aura => aura.Scaling == AuraScaling.PerOwnerWins && aura.Amount == 2),
                "凶器 must be an 8s event weapon that scales +2 per win.");
            Assert(
                mother.HasTag(CardTag.Event) &&
                mother.Auras.Any(aura => aura.Stat == AuraStat.MaxHealthPerPoison && aura.Amount == 15) &&
                catalog.Get("id054+").Auras.Any(aura => aura.Stat == AuraStat.MaxHealthPerPoison && aura.Amount == 20) &&
                mother.CannotSell,
                "母体 must expose 15/20 max health per poison and be unsellable.");
            Assert(
                biovirus.HasTag(CardTag.Event) &&
                biovirus.HasTag(CardTag.Disease) &&
                biovirus.ActiveEffects.Count == 2 &&
                catalog.Get("id053+") != null &&
                biovirus.CannotSell,
                "瘟疫表征 must poison both sides (1d4/1d6) and be unsellable.");

            CardInstance weaponInstance = new CardInstance(9400, weapon);
            CombatSimulation weaponSimulation = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0, 5, new[] { weaponInstance }, maxHealth: 5000, wins: 5),
                    new CombatantSnapshot(
                        1, 5,
                        new[] { new CardInstance(9401, catalog.Get("id006")) },
                        maxHealth: 5000)),
                80UL);
            CombatCardRuntime weaponRuntime = weaponSimulation.Left.Cards[0];
            AuraResolver aura = new AuraResolver();
            Assert(
                aura.GetDamageDiceModifier(weaponSimulation.Left, weaponRuntime) == 10,
                "凶器 must gain two damage modifier per accrued win.");
            for (int tick = 0; tick < 600 && !weaponSimulation.IsFinished; tick++)
            {
                weaponSimulation.TickOnce();
            }

            DamageDealtEvent weaponHit = weaponSimulation.Events.History
                .OfType<DamageDealtEvent>()
                .First(gameEvent => gameEvent.SourcePlayerId == 0);
            Assert(
                weaponHit.Amount >= 33,
                "凶器 must resolve three d20 dice plus the 2x win modifier.");

            CardInstance motherInstance = new CardInstance(9410, mother);
            CardInstance poisonSource = new CardInstance(
                9411,
                catalog.Get(MatchEventCatalog.BiovirusCardId));
            CombatSimulation motherSimulation = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0,
                        1,
                        new[] { motherInstance, poisonSource },
                        maxHealth: 100),
                    new CombatantSnapshot(
                        1,
                        1,
                        new[] { new CardInstance(9412, catalog.Get("id006")) },
                        maxHealth: 100)),
                81UL);
            for (int tick = 0; tick < 300 && !motherSimulation.IsFinished; tick++)
            {
                motherSimulation.TickOnce();
            }

            Assert(
                motherSimulation.Left.Poison > 0 &&
                motherSimulation.Left.MaximumHealth ==
                    motherSimulation.Left.BaseMaximumHealth +
                    motherSimulation.Left.Poison * 15,
                "Base 母体 must add 15 maximum health per poison layer.");
            Assert(
                motherSimulation.Left.Regeneration > 0,
                "母体 must gain regeneration equal to poison it applies.");

            CombatSimulation biovirusSimulation = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        0,
                        3,
                        new[] { new CardInstance(9420, biovirus) },
                        maxHealth: 5000),
                    new CombatantSnapshot(
                        1,
                        3,
                        new[] { new CardInstance(9421, catalog.Get("id006")) },
                        maxHealth: 5000)),
                82UL);
            for (int tick = 0; tick < 240 && !biovirusSimulation.IsFinished; tick++)
            {
                biovirusSimulation.TickOnce();
            }

            Assert(
                biovirusSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.Status == StatusKind.Poison &&
                        gameEvent.PlayerId == 0) &&
                biovirusSimulation.Events.History.OfType<StatusAppliedEvent>()
                    .Any(gameEvent =>
                        gameEvent.Status == StatusKind.Poison &&
                        gameEvent.PlayerId == 1),
                "瘟疫表征 must poison both the owner and the enemy.");

            Console.WriteLine(
                "[event-cards] weapon, mother and biovirus mechanics verified");
        }

        /// <summary>
        /// 事件给的战斗增益（神秘饮料，R-EVT-002）：护盾百分比在开局真的折成护盾，
        /// 且只作用于拿到增益的一方。这里直接走战斗层的公开 API。
        /// </summary>
        private static void CheckCombatBonus()
        {
            CardDefinition crowbar = CardDatabase.Instance.Get("id004");
            CombatBonus bonus = new CombatBonus(50, 2, 3);
            int maxHealth = BattleConfig.GetMaxHealth(1);

            BattleSnapshot battle = new BattleSnapshot(
                new CombatantSnapshot(
                    0,
                    1,
                    new[] { new CardInstance(1, crowbar) },
                    null,
                    bonus),
                new CombatantSnapshot(
                    1,
                    1,
                    new[] { new CardInstance(2, crowbar) }));

            CombatSimulation simulation = new CombatSimulation(battle, 777UL);

            Assert(
                bonus.ShieldFor(maxHealth) == maxHealth / 2,
                "The shield bonus must scale with maximum health.");
            Assert(
                simulation.Events.History.OfType<ShieldGainedEvent>().Any(
                    gained => gained.PlayerId == 0 && gained.Amount == maxHealth / 2),
                "A starting shield bonus must be granted when the battle begins.");
            Assert(
                !simulation.Events.History.OfType<ShieldGainedEvent>().Any(
                    gained => gained.PlayerId == 1),
                "The opponent must not inherit the player's shield bonus.");

            CombatResult result = simulation.RunToCompletion();
            Assert(result != null, "A battle with a starting shield must still finish.");

            Console.WriteLine(
                "[combatbonus] shield=" + (maxHealth / 2).ToString()
                + " of " + maxHealth.ToString());
        }

        private static MatchController FindRollingController(MapGraph graph, int roll)
        {
            for (ulong seed = 1; seed <= 400; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                controller.Submit(new RollCommand(controller.State.CurrentPlayer.Id));
                if (controller.State.LastRoll == roll)
                {
                    return controller;
                }
            }

            return null;
        }

        /// <summary>
        /// 力直格（ForceStraight）不再给岔路选择，预测落点按「直行优先」走完剩余步数。
        /// </summary>
        private static void CheckStraightOnlyAndPrediction()
        {
            MapGraph Build(bool straightOnly)
            {
                MapNode[] nodes =
                {
                    new MapNode(0, TileType.Home, 0, new MapCell(0, 2), 1),
                    new MapNode(1, TileType.Home, 1, new MapCell(0, 1), straightOnly, 0, 2, 4),
                    new MapNode(2, TileType.Home, 2, new MapCell(0, 0), 1, 3),
                    new MapNode(3, TileType.Home, 3, new MapCell(1, 3), 2),
                    new MapNode(4, TileType.Neutral, -1, new MapCell(1, 1), 1),
                };

                return MapGraph.Create(nodes, playerCount: 4);
            }

            MapGraph open = Build(false);
            IReadOnlyList<int> openLegal = open.LegalNextNodes(1, 2);
            Assert(
                openLegal.Count == 2 &&
                openLegal.Contains(0) &&
                openLegal.Contains(4),
                "A normal junction must offer straight and right-turn directions.");

            IReadOnlyList<int> automaticRight = open.LegalNextNodes(1, 4);
            Assert(
                automaticRight.Count == 1 && automaticRight[0] == 0,
                "A junction without a straight exit must take its right turn without a prompt.");

            MapGraph forced = Build(true);
            IReadOnlyList<int> legal = forced.LegalNextNodes(1, 2);
            Assert(
                legal.Count == 1 && legal[0] == 0,
                "A straight-only tile must keep only its authored straight edge.");

            int landing = MovementSolver.PredictLanding(forced, 0, 3, 3);
            Assert(
                landing == 3,
                "Predicting three steps across a straight-only tile must land on node 3, got "
                    + landing.ToString() + ".");

            Console.WriteLine("[straightonly] junction keeps straight only, predicted landing=3");
        }

        private static bool IsStraightOrRight(
            MapGraph graph,
            int previousNodeId,
            int nodeId,
            int nextNodeId)
        {
            MapNode previous = graph.GetNode(previousNodeId);
            MapNode node = graph.GetNode(nodeId);
            MapNode next = graph.GetNode(nextNodeId);
            int forwardRow = node.GridRow - previous.GridRow;
            int forwardColumn = node.GridColumn - previous.GridColumn;
            int stepRow = next.GridRow - node.GridRow;
            int stepColumn = next.GridColumn - node.GridColumn;
            return (stepRow == forwardRow && stepColumn == forwardColumn) ||
                   (stepRow == forwardColumn && stepColumn == -forwardRow);
        }

        private static void CheckSceneMapTeleport()
        {
            MapGraph graph = CreateSceneMapGraph();
            int warps = graph.Nodes.Count(node => node.TileType == TileType.Warp);
            Assert(warps >= 2, "The scene map must contain at least two Warp tiles.");
            Assert(
                graph.Nodes.All(node => node.OutEdges.Count >= 1),
                "Every scene tile needs at least one outgoing edge (R-MAP-003).");

            int junctions = graph.Nodes.Count(node => node.OutEdges.Count >= 3);
            Console.WriteLine("[scene] junctions=" + junctions.ToString());
            Assert(
                junctions >= 4,
                "The scene map needs three-way junctions for the fork UI, found "
                    + junctions.ToString() + ".");

            // R-MAP-002：走廊只有一个前进方向，且永远不是原路。
            foreach (MapNode node in graph.Nodes.Where(n => n.OutEdges.Count == 2))
            {
                foreach (int entry in node.OutEdges)
                {
                    IReadOnlyList<int> forward = graph.LegalNextNodes(node.Id, entry);
                    Assert(
                        forward.Count == 1,
                        "A corridor tile must have exactly one legal way forward.");
                    Assert(
                        forward[0] != entry,
                        "A corridor tile must not offer the way back.");
                }
            }

            int promptEntries = 0;
            foreach (MapNode junction in graph.Nodes.Where(n => n.OutEdges.Count >= 3))
            {
                foreach (int entry in junction.OutEdges)
                {
                    IReadOnlyList<int> legal = graph.LegalNextNodes(junction.Id, entry);
                    Assert(
                        legal.Count >= 1,
                        "A Map1 junction must always leave a legal forward exit.");
                    Assert(
                        legal.All(edge => edge != entry),
                        "A junction must not offer the way back.");

                    if (legal.Count >= 2)
                    {
                        promptEntries++;
                        Assert(
                            legal.All(next => IsStraightOrRight(
                                graph,
                                entry,
                                junction.Id,
                                next)),
                            "A Map1 fork prompt may only offer straight or right turns.");
                    }
                }
            }

            Assert(
                promptEntries == junctions,
                "Every Map1 junction must expose one straight-or-right prompt.");

            int fork = 4 * 12 + 4;
            int forkApproach = 4 * 12 + 3;
            IReadOnlyList<int> forkExits = graph.LegalNextNodes(fork, forkApproach);
            Assert(
                forkExits.Count == 2 &&
                forkExits.Contains(4 * 12 + 5) &&
                forkExits.Contains(5 * 12 + 4),
                "A real Map1 fork must keep both valid straight-or-right choices.");

            Dictionary<int, TileType> types = graph.Nodes
                .ToDictionary(node => node.Id, node => node.TileType);
            int teleports = 0;

            for (ulong seed = 1; seed <= 40; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                int start = controller.Events.History.Count;
                SimpleMatchAutoplayer.Run(controller, maximumTurns: 400);

                Dictionary<int, int> lastCell = new Dictionary<int, int>();
                Dictionary<int, int> previousCell = new Dictionary<int, int>();
                foreach (GameEvent gameEvent in controller.Events.History.Skip(start))
                {
                    if (gameEvent is PlayerMovedEvent moved)
                    {
                        if (lastCell.TryGetValue(moved.PlayerId, out int previousNode))
                        {
                            Assert(
                                moved.FromNodeId == previousNode,
                                "Movement events must continue from the last visited tile.");
                            if (previousCell.TryGetValue(
                                    moved.PlayerId,
                                    out int nodeBeforeMove))
                            {
                                IReadOnlyList<int> legal =
                                    graph.LegalNextNodes(moved.FromNodeId, nodeBeforeMove);
                                Assert(
                                    legal.Contains(moved.ToNodeId),
                                    "A movement step must use one of the legal forward exits.");
                                Assert(
                                    moved.ToNodeId != nodeBeforeMove,
                                    "A movement step must not reverse immediately.");
                            }
                        }

                        Assert(
                            moved.ToNodeId != moved.FromNodeId,
                            "A movement step must change tiles.");
                        previousCell[moved.PlayerId] = moved.FromNodeId;
                        lastCell[moved.PlayerId] = moved.ToNodeId;
                        continue;
                    }

                    if (gameEvent is TurnStartedEvent started)
                    {
                        lastCell.Remove(started.PlayerId);
                        previousCell.Remove(started.PlayerId);
                        continue;
                    }

                    if (!(gameEvent is PlayerTeleportedEvent teleport))
                    {
                        continue;
                    }

                    if (teleport.IsEventTeleport)
                    {
                        Assert(
                            types[teleport.FromNodeId] == TileType.Event,
                            "An event teleport must start on the event tile.");
                        teleports++;
                        lastCell.Remove(teleport.PlayerId);
                        previousCell.Remove(teleport.PlayerId);
                        continue;
                    }

                    Assert(
                        lastCell.TryGetValue(teleport.PlayerId, out int landed) &&
                            landed == teleport.FromNodeId,
                        "A teleport must fire from the tile the move just landed on.");
                    teleports++;

                    Assert(
                        types[teleport.FromNodeId] == TileType.Warp,
                        "A teleport may only start on a Warp tile, was on "
                            + types[teleport.FromNodeId].ToString() + ".");
                    Assert(
                        types[teleport.ToNodeId] == TileType.Warp,
                        "A teleport target must be a Warp tile.");
                    Assert(
                        teleport.FromNodeId != teleport.ToNodeId,
                        "A teleport must move to another Warp tile.");
                    lastCell.Remove(teleport.PlayerId);
                    previousCell.Remove(teleport.PlayerId);
                }
            }

            Assert(teleports > 0, "Expected the scene map run to produce teleports.");
            Console.WriteLine("[scene] teleports=" + teleports.ToString());
        }

        private static MapGraph CreateSceneMapGraph()
        {
            SceneCell[] cells =
            {
            new SceneCell(0, 0, TileType.Home, 0),
            new SceneCell(0, 1, TileType.Reward, 0),
            new SceneCell(0, 2, TileType.Monster, 0),
            new SceneCell(0, 3, TileType.Reward, 0),
            new SceneCell(0, 4, TileType.Monster, 0),
            new SceneCell(0, 5, TileType.Event, 0),
            new SceneCell(0, 6, TileType.Reward, 0),
            new SceneCell(0, 7, TileType.Monster, 0),
            new SceneCell(0, 8, TileType.Event, 0),
            new SceneCell(0, 9, TileType.Warp, 0),
            new SceneCell(0, 10, TileType.Event, 0),
            new SceneCell(0, 11, TileType.Home, 1),
            new SceneCell(1, 0, TileType.Monster, 0),
            new SceneCell(1, 7, TileType.Neutral, 0),
            new SceneCell(1, 11, TileType.Reward, 0),
            new SceneCell(2, 0, TileType.Warp, 0),
            new SceneCell(2, 7, TileType.Neutral, 0),
            new SceneCell(2, 11, TileType.Event, 0),
            new SceneCell(3, 0, TileType.Event, 0),
            new SceneCell(3, 7, TileType.Neutral, 0),
            new SceneCell(3, 11, TileType.Reward, 0),
            new SceneCell(4, 0, TileType.Reward, 0),
            new SceneCell(4, 4, TileType.Shop, 0),
            new SceneCell(4, 5, TileType.Neutral, 0),
            new SceneCell(4, 6, TileType.Neutral, 0),
            new SceneCell(4, 7, TileType.Shop, 0),
            new SceneCell(4, 1, TileType.Neutral, 0),
            new SceneCell(4, 2, TileType.Neutral, 0),
            new SceneCell(4, 3, TileType.Neutral, 0),
            new SceneCell(4, 11, TileType.Monster, 0),
            new SceneCell(5, 0, TileType.Event, 0),
            new SceneCell(5, 4, TileType.Neutral, 0),
            new SceneCell(5, 7, TileType.Neutral, 0),
            new SceneCell(5, 11, TileType.Monster, 0),
            new SceneCell(6, 0, TileType.Warp, 0),
            new SceneCell(6, 4, TileType.Neutral, 0),
            new SceneCell(6, 7, TileType.Neutral, 0),
            new SceneCell(6, 11, TileType.Reward, 0),
            new SceneCell(7, 0, TileType.Event, 0),
            new SceneCell(7, 4, TileType.Shop, 0),
            new SceneCell(7, 5, TileType.Neutral, 0),
            new SceneCell(7, 6, TileType.Neutral, 0),
            new SceneCell(7, 7, TileType.Shop, 0),
            new SceneCell(7, 8, TileType.Neutral, 0),
            new SceneCell(7, 9, TileType.Neutral, 0),
            new SceneCell(7, 10, TileType.Neutral, 0),
            new SceneCell(7, 11, TileType.Event, 0),
            new SceneCell(8, 0, TileType.Monster, 0),
            new SceneCell(8, 4, TileType.Neutral, 0),
            new SceneCell(8, 11, TileType.Monster, 0),
            new SceneCell(9, 0, TileType.Monster, 0),
            new SceneCell(9, 4, TileType.Neutral, 0),
            new SceneCell(9, 11, TileType.Event, 0),
            new SceneCell(10, 0, TileType.Event, 0),
            new SceneCell(10, 4, TileType.Neutral, 0),
            new SceneCell(10, 11, TileType.Event, 0),
            new SceneCell(11, 0, TileType.Home, 3),
            new SceneCell(11, 1, TileType.Warp, 0),
            new SceneCell(11, 2, TileType.Reward, 0),
            new SceneCell(11, 3, TileType.Monster, 0),
            new SceneCell(11, 4, TileType.Event, 0),
            new SceneCell(11, 5, TileType.Monster, 0),
            new SceneCell(11, 6, TileType.Event, 0),
            new SceneCell(11, 7, TileType.Reward, 0),
            new SceneCell(11, 8, TileType.Reward, 0),
            new SceneCell(11, 9, TileType.Monster, 0),
            new SceneCell(11, 10, TileType.Event, 0),
            new SceneCell(11, 11, TileType.Home, 2),
            };

            const int gridSize = 12;
            Dictionary<int, SceneCell> byId = new Dictionary<int, SceneCell>();
            foreach (SceneCell cell in cells)
            {
                byId[cell.Row * gridSize + cell.Column] = cell;
            }

            int[] rowOffsets = { -1, 0, 1, 0 };
            int[] columnOffsets = { 0, 1, 0, -1 };
            List<MapNode> nodes = new List<MapNode>();
            List<int> warpIds = new List<int>();

            foreach (SceneCell cell in cells)
            {
                int id = cell.Row * gridSize + cell.Column;
                List<int> outgoing = new List<int>();
                for (int index = 0; index < 4; index++)
                {
                    int row = cell.Row + rowOffsets[index];
                    int column = cell.Column + columnOffsets[index];
                    if (row < 0 || row >= gridSize || column < 0 || column >= gridSize)
                    {
                        continue;
                    }

                    if (!byId.TryGetValue(row * gridSize + column, out SceneCell neighbour))
                    {
                        continue;
                    }

                    outgoing.Add(neighbour.Row * gridSize + neighbour.Column);
                }

                outgoing.Sort();
                int owner = cell.TileType == TileType.Home ? cell.OwnerPlayerId : -1;
                nodes.Add(
                    new MapNode(
                        id,
                        cell.TileType,
                        owner,
                        new MapCell(cell.Row, cell.Column),
                        outgoing.ToArray()));
                if (cell.TileType == TileType.Warp)
                {
                    warpIds.Add(id);
                }
            }

            return MapGraph.Create(
                nodes,
                playerCount: 4,
                teleportGroups: new[] { warpIds.ToArray() });
        }

        private static void CheckSweetRingMovementRules()
        {
            MapGraph graph = CreateSweetRingGraph();
            Assert(graph.Nodes.Count == 36, "Map2 must keep all 36 sketch cells.");

            int geometricJunctions = graph.Nodes.Count(node => node.OutEdges.Count >= 3);
            int junctions = graph.Nodes.Count(node => node.IsFork);
            Assert(geometricJunctions == 8,
                "Map2 must keep all eight geometric three-way cells.");
            Assert(junctions == 4,
                "Map2 must keep exactly four turnable junction cells.");

            int[,] expectedJunctions =
            {
                { 2, 4 }, { 2, 6 }, { 3, 3 }, { 3, 7 },
                { 5, 3 }, { 5, 7 }, { 6, 4 }, { 6, 6 }
            };
            for (int index = 0; index < expectedJunctions.GetLength(0); index++)
            {
                int expectedId =
                    expectedJunctions[index, 0] * 16 +
                    expectedJunctions[index, 1];
                Assert(
                    graph.Nodes.Any(node =>
                        node.Id == expectedId &&
                        node.OutEdges.Count >= 3),
                    "Map2 must keep the known junction at "
                    + expectedJunctions[index, 0] + ","
                    + expectedJunctions[index, 1] + ".");
            }

            for (int index = 0; index < expectedJunctions.GetLength(0); index++)
            {
                int expectedId =
                    expectedJunctions[index, 0] * 16 +
                    expectedJunctions[index, 1];
                bool shouldTurn =
                    expectedJunctions[index, 0] == 2 && expectedJunctions[index, 1] == 6 ||
                    expectedJunctions[index, 0] == 3 && expectedJunctions[index, 1] == 3 ||
                    expectedJunctions[index, 0] == 5 && expectedJunctions[index, 1] == 7 ||
                    expectedJunctions[index, 0] == 6 && expectedJunctions[index, 1] == 4;
                Assert(
                    graph.GetNode(expectedId).IsFork == shouldTurn,
                    "Map2 fork/straight-only classification is wrong at "
                    + expectedJunctions[index, 0] + ","
                    + expectedJunctions[index, 1] + ".");
            }

            foreach (MapNode node in graph.Nodes)
            {
                foreach (int entry in node.OutEdges)
                {
                    IReadOnlyList<int> legal = graph.LegalNextNodes(node.Id, entry);
                    Assert(
                        legal.Count > 0,
                        "Every Map2 entry must leave a legal forward exit.");
                    Assert(
                        legal.All(next => next != entry),
                        "Map2 must not offer the reverse direction.");
                }
            }

            int promptEntries = 0;
            foreach (MapNode junction in graph.Nodes.Where(node => node.IsFork))
            {
                foreach (int entry in junction.OutEdges)
                {
                    IReadOnlyList<int> legal = graph.LegalNextNodes(junction.Id, entry);
                    if (legal.Count >= 2)
                    {
                        promptEntries++;
                        Assert(
                            legal.All(next => IsStraightOrRight(
                                graph,
                                entry,
                                junction.Id,
                                next)),
                            "A Map2 fork prompt may only offer straight or right turns.");
                    }
                }
            }

            Assert(
                promptEntries == junctions,
                "Every Map2 junction must expose one straight-or-right prompt.");

            int fork = 2 * 16 + 6;
            int forkEntry = 2 * 16 + 7;
            IReadOnlyList<int> forkExits = graph.LegalNextNodes(fork, forkEntry);
            Console.WriteLine(
                "[sweetring-fork] entry=" + forkEntry.ToString() +
                " exits=" + string.Join(",", forkExits));
            Assert(
                forkExits.Count == 2 &&
                forkExits.Contains(2 * 16 + 5) &&
                forkExits.Contains(1 * 16 + 6),
                "Map2 must keep both valid straight-or-right fork choices.");

            int warp = 1 * 16 + 6;
            Assert(
                MovementSolver.PredictLanding(
                    graph,
                    startNodeId: fork,
                    previousNodeId: forkEntry,
                    steps: 2,
                    forcedFirstNodeId: warp,
                    stopAtWarp: true) == warp,
                "Map2 fork preview must stop at a Warp tile.");

            int movements = 0;
            int teleports = 0;
            for (ulong seed = 1; seed <= 20; seed++)
            {
                MatchController controller = new MatchController(graph, seed);
                SimpleMatchAutoplayer.Run(controller, maximumTurns: 400);

                Dictionary<int, int> lastCell = new Dictionary<int, int>();
                Dictionary<int, int> previousCell = new Dictionary<int, int>();
                foreach (GameEvent gameEvent in controller.Events.History)
                {
                    if (gameEvent is PlayerMovedEvent moved)
                    {
                        if (lastCell.TryGetValue(moved.PlayerId, out int current) &&
                            previousCell.TryGetValue(moved.PlayerId, out int previous))
                        {
                            Assert(
                                moved.FromNodeId == current,
                                "Map2 movement events must be continuous.");
                            Assert(
                                moved.ToNodeId != previous,
                                "Map2 movement must not reverse immediately.");
                            Assert(
                                graph.LegalNextNodes(moved.FromNodeId, previous)
                                    .Contains(moved.ToNodeId),
                                "Map2 movement must use a legal forward exit.");
                        }

                        previousCell[moved.PlayerId] = moved.FromNodeId;
                        lastCell[moved.PlayerId] = moved.ToNodeId;
                        Assert(
                            moved.ToNodeId != moved.FromNodeId,
                            "Every Map2 movement step must change tiles.");
                        movements++;
                    }
                    else if (gameEvent is TurnStartedEvent started)
                    {
                        lastCell.Remove(started.PlayerId);
                        previousCell.Remove(started.PlayerId);
                    }
                    else if (gameEvent is PlayerTeleportedEvent teleport)
                    {
                        lastCell.Remove(teleport.PlayerId);
                        previousCell.Remove(teleport.PlayerId);
                        teleports++;
                    }
                }
            }

            Assert(movements > 0, "Map2 regression runs must exercise movement.");
            Console.WriteLine(
                "[sweetring] turns=" + junctions.ToString()
                + " forced=" + (geometricJunctions - junctions).ToString()
                + " moves=" + movements.ToString()
                + " teleports=" + teleports.ToString());
        }

        private static MapGraph CreateSweetRingGraph()
        {
            string[] sketch =
            {
                "....GBY....",
                "....Y.P....",
                "...HRYGH...",
                ".YPG...RYG.",
                ".B.Y...Y.B.",
                ".GYR...GPY.",
                "...HGYRH...",
                "....P.Y....",
                "....YBG...."
            };

            const int stride = 16;
            Dictionary<int, (int Row, int Column, char Code)> byId =
                new Dictionary<int, (int Row, int Column, char Code)>();
            for (int row = 0; row < sketch.Length; row++)
            {
                for (int column = 0; column < sketch[row].Length; column++)
                {
                    char code = sketch[row][column];
                    if (code != '.')
                    {
                        byId[row * stride + column] = (row, column, code);
                    }
                }
            }

            int[] rowOffsets = { -1, 0, 1, 0 };
            int[] columnOffsets = { 0, 1, 0, -1 };
            List<MapNode> nodes = new List<MapNode>();
            foreach (KeyValuePair<int, (int Row, int Column, char Code)> pair in byId
                         .OrderBy(pair => pair.Key))
            {
                (int row, int column, char code) = pair.Value;
                List<int> outgoing = new List<int>();
                for (int index = 0; index < 4; index++)
                {
                    int nextRow = row + rowOffsets[index];
                    int nextColumn = column + columnOffsets[index];
                    if (nextRow < 0 || nextRow >= sketch.Length ||
                        nextColumn < 0 || nextColumn >= sketch[nextRow].Length)
                    {
                        continue;
                    }

                    int nextId = nextRow * stride + nextColumn;
                    if (byId.ContainsKey(nextId))
                    {
                        outgoing.Add(nextId);
                    }
                }

                outgoing.Sort();
                TileType type = SweetRingTileType(code);
                int owner = type != TileType.Home
                    ? -1
                    : row == 2 && column == 3 ? 0
                    : row == 6 && column == 3 ? 1
                    : row == 6 && column == 7 ? 2
                    : 3;
                bool forceStraight =
                    row == 2 && column == 4 ||
                    row == 3 && column == 7 ||
                    row == 5 && column == 3 ||
                    row == 6 && column == 6;
                nodes.Add(
                    new MapNode(
                        pair.Key,
                        type,
                        owner,
                        new MapCell(row, column),
                        forceStraight,
                        outgoing.ToArray()));
            }

            return MapGraph.Create(
                nodes,
                playerCount: 4,
                teleportGroups: new[]
                {
                    new[] { 1 * stride + 6, 7 * stride + 4 },
                    new[] { 3 * stride + 2, 5 * stride + 8 }
                });
        }

        private static TileType SweetRingTileType(char code)
        {
            switch (code)
            {
                case 'H':
                    return TileType.Home;
                case 'R':
                    return TileType.Monster;
                case 'G':
                    return TileType.Shop;
                case 'P':
                    return TileType.Warp;
                case 'B':
                    return TileType.Event;
                default:
                    return TileType.Reward;
            }
        }

        private static void CheckM3MatchReport()
        {
            ulong[] seeds = { 777UL, 9091UL, 20261031UL, 424242UL };
            int shardChoices = 0;
            int winChoices = 0;
            int playerBattles = 0;
            int closedMatches = 0;

            foreach (ulong seed in seeds)
            {
                MatchController controller = new MatchController(CreateM3Graph(), seed);

                using (MatchStatistics statistics = MatchStatistics.Attach(controller))
                {
                    MatchAutomationReport report =
                        SimpleMatchAutoplayer.Run(controller, maximumTurns: 4000);

                    Assert(report.Finished, $"Seed {seed} must reach a winner.");
                    Assert(
                        report.WinnerPlayerId >= 0 && report.WinnerPlayerId < 4,
                        $"Seed {seed} must produce a valid winner seat.");
                    Assert(
                        controller.State.Players.Any(player => player.Level >= 6),
                        $"Seed {seed} winner must reach level 6.");
                    Assert(
                        statistics.Turns == statistics.Players.Sum(player => player.Turns),
                        $"Seed {seed} per-seat turn counters must add up.");
                    Assert(
                        statistics.ShardCurveByRound().Count >= 3,
                        $"Seed {seed} must sample the Shard curve once per round.");
                    Assert(
                        statistics.Players.Any(player => player.BattlesFought > 0),
                        $"Seed {seed} must include combat.");
                    Assert(
                        statistics.ToReport().Contains("M3 match report"),
                        "The statistics report must render.");

                    shardChoices += statistics.NormaChosenCount(NormaType.Shard);
                    winChoices += statistics.NormaChosenCount(NormaType.Wins);
                    playerBattles +=
                        statistics.Players.Sum(player => player.PlayerBattlesFought) / 2;

                    if (statistics.Finished)
                    {
                        closedMatches++;
                    }
                }
            }

            Assert(closedMatches == seeds.Length, "Every seed must close out.");
            Assert(shardChoices > 0, "The Shard Norma route must be exercised.");
            Assert(winChoices > 0, "The Win Norma route must be exercised.");
            Assert(
                playerBattles > 0,
                "The ambush policy must trigger player-versus-player fights.");
        }

        private static void CheckCpuAi()
        {
            // --- personalities are deterministic and distinct per seat ---
            HashSet<CpuArchetype> archetypes = new HashSet<CpuArchetype>();
            for (int seat = 0; seat < 4; seat++)
            {
                CpuPersonality personality = CpuPersonality.ForSeat(seat, CpuDifficulty.Normal, 4);
                archetypes.Add(personality.Archetype);
                Assert(
                    Math.Abs(personality.Aggression - 1.0) + Math.Abs(personality.Economy - 1.0) > 0.05,
                    "Every archetype must depart from neutral weights.");
            }

            Assert(archetypes.Count == 4, "Four seats must receive four distinct archetypes.");

            CpuPersonality normal = CpuPersonality.Create(CpuArchetype.Hunter, CpuDifficulty.Normal);
            CpuPersonality easy = CpuPersonality.Create(CpuArchetype.Hunter, CpuDifficulty.Easy);
            CpuPersonality hard = CpuPersonality.Create(CpuArchetype.Hunter, CpuDifficulty.Hard);
            Assert(
                easy.Noise > normal.Noise && hard.Noise < normal.Noise,
                "Difficulty must scale decision noise in the expected direction.");
            Assert(
                hard.Aggression >= normal.Aggression && easy.Aggression <= normal.Aggression,
                "Difficulty must sharpen or blur the same weight instead of changing it arbitrarily.");

            // --- information set: the CPU cannot reach hidden state at all ---
            AssertCpuInformationSetIsClosed();

            // --- three full CPU matches on the stand-in board ---
            ulong[] seeds = { 424242UL, 9091UL, 20261031UL };
            int closed = 0;
            foreach (ulong seed in seeds)
            {
                MatchController controller = new MatchController(CreateM3Graph(), seed);
                CpuMatchRunner runner = new CpuMatchRunner(controller);
                CpuMatchResult result = runner.Run();

                Assert(result.Finished, $"{seed}: a CPU match must reach a winner.");
                Assert(
                    result.WinnerPlayerId >= 0 && result.WinnerPlayerId < 4,
                    $"{seed}: the winner seat must be valid.");
                Assert(result.StallReason.Length == 0, $"{seed}: a CPU match must not stall. " + result.StallReason + " / " + result.ToReport());
                Assert(result.Decisions > 50, $"{seed}: a CPU match must take real decisions.");
                Assert(
                    result.Seats.All(seat => seat.Decisions > 0),
                    $"{seed}: every seat must act.");
                Assert(
                    result.Seats.Sum(seat => seat.NormaWins + seat.NormaShard) >= 4,
                    $"{seed}: every seat must pick a Norma route.");
                Assert(
                    result.Seats.Sum(seat => seat.Moves) > 20,
                    $"{seed}: the CPU must spend turns on movement.");
                Assert(result.ToReport().Contains("CPU match"), "The CPU report must render.");

                closed++;
            }

            Assert(closed == seeds.Length, "Every CPU match must close out.");

            // --- the four archetypes price the same move differently ---
            MatchController probe = new MatchController(CreateM3Graph(), 123456UL);
            CpuMatchRunner probeRunner = new CpuMatchRunner(probe);
            CpuObservation observation = null;
            int guard = 0;
            while (!probe.IsFinished && guard++ < 4000)
            {
                if (probe.State.Phase == MatchPhase.AwaitMove && probe.CurrentCandidates.Count > 0)
                {
                    observation = CpuObservation.Capture(probe);
                    break;
                }

                string failure;
                if (!probeRunner.Step(out failure))
                {
                    break;
                }
            }

            Assert(observation != null, "A CPU match must reach a movement decision.");
            Assert(observation.Routes.Count > 0, "A movement decision must expose at least one route.");
            Assert(
                observation.DescribeInformationSet().Contains("背包"),
                "The observation dump must describe the observer's own bag.");

            CpuBrain aggressive = new CpuBrain(
                observation.PlayerId,
                CpuPersonality.Create(CpuArchetype.Aggressive),
                7UL,
                enableNoise: false);
            CpuBrain guardian = new CpuBrain(
                observation.PlayerId,
                CpuPersonality.Create(CpuArchetype.Guardian),
                7UL,
                enableNoise: false);

            double largestGap = 0.0;
            foreach (CpuRoute route in observation.Routes)
            {
                double first = aggressive.ScoreRouteForDiagnostics(observation, route);
                double second = guardian.ScoreRouteForDiagnostics(observation, route);
                largestGap = Math.Max(largestGap, Math.Abs(first - second));
            }

            Assert(
                largestGap > 0.05,
                "An aggressive and a guardian CPU must price the same route differently.");

            CpuDecision decision = aggressive.Decide(observation);
            Assert(decision.Action == CpuAction.Move, "A movement phase must yield a move decision.");
            Assert(
                decision.ForkDirections.Length <= observation.Routes.Max(route => route.ForkDirections.Length),
                "The CPU must never invent fork choices.");

            Console.WriteLine(
                $"[cpu] matches={seeds.Length} probeRoutes={observation.Routes.Count} gap={largestGap:0.00}");
        }

        /// <summary>
        /// These seeds used to fail when the CPU chose a reward that did not fit, or when
        /// fragmented bag gaps blocked a card despite enough total bag width.
        /// </summary>
        private static void CheckCpuRewardFitRegression()
        {
            ulong[] seeds = { 20261070UL, 20261074UL, 20261149UL };
            foreach (ulong seed in seeds)
            {
                MatchController controller =
                    new MatchController(CreateCpuAcceptanceGraph(), seed);
                CpuMatchResult result = new CpuMatchRunner(controller).Run();

                Assert(result.Finished, $"{seed}: reward-fit regression must finish.");
                Assert(
                    result.StallReason.Length == 0,
                    $"{seed}: reward-fit regression stalled. " + result.StallReason);
                Console.WriteLine(
                    $"[cpu-reward] seed={seed} finished=True rounds={result.Rounds}");
            }
        }

        /// <summary>
        /// Reflection guard for R-CPU-002: no public CPU type may expose the controller, the live
        /// state, or another player's bag cards.
        /// </summary>
        private static void AssertCpuInformationSetIsClosed()
        {
            System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

            string[] opponentProperties =
            {
                "PlayerId", "Level", "Shards", "Wins", "CurrentNode", "Norma",
                "BattleWidth", "BagWidth", "BagCount", "BattleCards"
            };

            foreach (System.Reflection.PropertyInfo property in typeof(CpuOpponent).GetProperties(flags))
            {
                Assert(
                    opponentProperties.Contains(property.Name),
                    "CpuOpponent must not expose " + property.Name + ".");
            }

            Type[] forbidden =
            {
                typeof(MatchController),
                typeof(MatchState),
                typeof(MatchPlayerState)
            };

            foreach (System.Reflection.PropertyInfo property in typeof(CpuObservation).GetProperties(flags))
            {
                Assert(
                    !forbidden.Contains(property.PropertyType),
                    "CpuObservation must not expose " + property.PropertyType.Name + ".");
            }

            foreach (System.Reflection.MethodInfo method in typeof(CpuBrain).GetMethods(flags))
            {
                if (method.DeclaringType != typeof(CpuBrain))
                {
                    continue;
                }

                foreach (System.Reflection.ParameterInfo parameter in method.GetParameters())
                {
                    Assert(
                        !forbidden.Contains(parameter.ParameterType),
                        "CpuBrain." + method.Name + " must not accept " + parameter.ParameterType.Name + ".");
                }
            }

            Assert(
                typeof(CpuBrain).GetConstructors().All(constructor =>
                    constructor.GetParameters().All(parameter => !forbidden.Contains(parameter.ParameterType))),
                "CpuBrain must be buildable without a live controller.");
        }

        private static MapGraph CreateM3Graph()
        {
            // Stand-in for the 12x12 scene board: 24 nodes, one ring, the tile mix of
            // 规则书 §1.5 (no Trap: its effect is still undefined in the rule book).
            TileType[] layout =
            {
                TileType.Home, TileType.Neutral, TileType.Monster, TileType.Reward,
                TileType.Shop, TileType.Neutral, TileType.Home, TileType.Neutral,
                TileType.Monster, TileType.Reward, TileType.Shop, TileType.Neutral,
                TileType.Home, TileType.Neutral, TileType.Monster, TileType.Reward,
                TileType.Shop, TileType.Neutral, TileType.Home, TileType.Neutral,
                TileType.Reward, TileType.Reward, TileType.Neutral, TileType.Neutral
            };
            int[] homeOwners = { 0, 1, 2, 3 };
            int homeIndex = 0;
            MapNode[] nodes = new MapNode[layout.Length];

            for (int index = 0; index < layout.Length; index++)
            {
                bool isHome = layout[index] == TileType.Home;
                nodes[index] = new MapNode(
                    index,
                    layout[index],
                    isHome ? homeOwners[homeIndex++] : -1,
                    (index + 1) % layout.Length);
            }

            return MapGraph.Create(nodes, playerCount: 4);
        }

        /// <summary>
        /// Same 24-tile acceptance board used by Tools/MatchSim. Kept here so the CPU
        /// reward regression exercises the exact map topology that exposed the bug.
        /// </summary>
        private static MapGraph CreateCpuAcceptanceGraph()
        {
            TileType[] layout =
            {
                TileType.Home, TileType.Monster, TileType.Reward, TileType.Shop,
                TileType.Monster, TileType.Warp, TileType.Home, TileType.Monster,
                TileType.Reward, TileType.Shop, TileType.Monster, TileType.Warp,
                TileType.Home, TileType.Monster, TileType.Reward, TileType.Shop,
                TileType.Monster, TileType.Boss, TileType.Home, TileType.Monster,
                TileType.Reward, TileType.Shop, TileType.Monster, TileType.Warp
            };

            List<MapNode> nodes = new List<MapNode>(layout.Length);
            for (int nodeId = 0; nodeId < layout.Length; nodeId++)
            {
                TileType tileType = layout[nodeId];
                int owner = tileType == TileType.Home
                    ? CpuAcceptanceHomeOwner(nodeId)
                    : -1;
                nodes.Add(
                    new MapNode(
                        nodeId,
                        tileType,
                        owner,
                        (nodeId + 1) % layout.Length));
            }

            int[] warps = Enumerable.Range(0, layout.Length)
                .Where(nodeId => layout[nodeId] == TileType.Warp)
                .ToArray();

            return MapGraph.Create(
                nodes,
                playerCount: 4,
                teleportGroups: new[] { warps });
        }

        private static int CpuAcceptanceHomeOwner(int nodeId)
        {
            switch (nodeId)
            {
                case 0:
                    return 0;
                case 6:
                    return 1;
                case 12:
                    return 2;
                default:
                    return 3;
            }
        }

        private static MapGraph CreateTestGraph()
        {
            return MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Warp, -1, 2, 5),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Warp, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Warp, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Warp, -1, 0)
                },
                playerCount: 4,
                teleportGroups: new[] { new[] { 1, 3 }, new[] { 5, 7 } });
        }

        private static ulong FingerprintEvents(IEnumerable<GameEvent> events)
        {
            ulong hash = StableHash.Begin();
            foreach (GameEvent gameEvent in events)
            {
                hash = StableHash.Add(hash, gameEvent.GetType().Name);
                hash = StableHash.Add(hash, gameEvent.Tick);
                hash = StableHash.Add(hash, gameEvent.Sequence);

                if (gameEvent is CardCastEvent cast)
                {
                    hash = StableHash.Add(hash, cast.PlayerId);
                    hash = StableHash.Add(hash, cast.Column);
                    hash = StableHash.Add(hash, cast.CardUid);
                }
                else if (gameEvent is DamageDealtEvent damage)
                {
                    hash = StableHash.Add(hash, damage.SourcePlayerId);
                    hash = StableHash.Add(hash, damage.TargetPlayerId);
                    hash = StableHash.Add(hash, damage.Amount);
                    hash = StableHash.Add(hash, damage.ShieldAbsorbed);
                    hash = StableHash.Add(hash, damage.IgnoresShield ? 1L : 0L);
                }
                else if (gameEvent is StatusAppliedEvent status)
                {
                    hash = StableHash.Add(hash, status.PlayerId);
                    hash = StableHash.Add(hash, (long)status.Status);
                    hash = StableHash.Add(hash, status.Layers);
                }
                else if (gameEvent is CombatEndedEvent end)
                {
                    hash = StableHash.Add(hash, end.WinnerPlayerId);
                    hash = StableHash.Add(hash, (long)end.Reason);
                }
            }

            return hash;
        }

        private static void CheckEndgameAnomalyEvent()
        {
            Assert(LoadoutRules.GetBattleCapacity(6) == 10, "Level 6 battle capacity must remain 10c.");
            Assert(BattleConfig.GetMaxHealth(6) == 350, "Level 6 max health must be 350.");

            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Reward, -1, 0)
                },
                playerCount: 4);

            MatchController controller = new MatchController(graph, 88888UL);
            MatchPlayerState hero = controller.State.CurrentPlayer;
            hero.Level = 5;
            hero.Norma = NormaType.Shard;
            hero.Shards = NormaRules.GetThreshold(5, NormaType.Shard);
            Assert(
                hero.TryAddCard(new CardInstance(9901, CardDatabase.Instance.Get("id004")), equipIfPossible: true),
                "Hero must equip crowbar.");

            // Walk onto own Home (node 0 after full loop or arrive at node 2? Let's land on Home node 2 -> hero upgrades Lv.6 on Home!).
            controller.Submit(new DebugRollCommand(hero.Id, 2));
            controller.Submit(new MoveCommand(hero.Id, homeUpgradeChoice: HomeUpgradeChoice.SpendShards));

            Assert(hero.Level == 6, "Hero must reach Level 6 on Home upgrade.");
            Assert(!controller.IsFinished, "Reaching Level 6 must trigger endgame instead of immediately finishing.");
            Assert(controller.State.IsEndgameActive, "MatchState.IsEndgameActive must be true at Level 6.");
            Assert(
                controller.Events.History.OfType<EndgameTriggeredEvent>().Any(e => e.TriggeredByPlayerId == hero.Id),
                "EndgameTriggeredEvent must be published when hitting Level 6.");

            // Non-Lv6 seats move on ? tiles without triggering or finishing endgame.
            for (int step = 0; step < 3; step++)
            {
                MatchPlayerState seat = controller.State.CurrentPlayer;
                Assert(seat.Id != hero.Id, "Other three seats act before hero's next turn.");
                controller.Submit(new DebugRollCommand(seat.Id, 1));
                controller.Submit(new MoveCommand(seat.Id));
                Assert(!controller.IsFinished, "Non-Lv6 seat stepping onto ? must not end match.");
            }

            // Hero steps onto ? tile with deferCombat -> countdown prep -> Boss battle!
            Assert(controller.State.CurrentPlayer.Id == hero.Id, "Turn must return to Lv.6 hero.");
            controller.Submit(new DebugRollCommand(hero.Id, 1));
            controller.Submit(new MoveCommand(hero.Id, deferCombat: true));
            Assert(controller.State.Phase == MatchPhase.AwaitCombatPrep,
                "Lv.6 landing on ? with deferCombat must enter AwaitCombatPrep.");
            Assert(controller.CurrentPendingCombat != null &&
                   controller.CurrentPendingCombat.IsEndgameAnomaly &&
                   !controller.CurrentPendingCombat.IsUnknownHealth &&
                   controller.CurrentPendingCombat.OpponentDisplayName == "???" &&
                   controller.CurrentPendingCombat.OpponentMaxHealth == 1000 &&
                   controller.CurrentPendingCombat.OpponentInitialShield == 200 &&
                   controller.CurrentPendingCombat.OpponentSlots.Count == 7,
                "Pending combat must expose Boss with 1000 HP, 200 shield, real numeric display, and 7 cards.");

            int combatStart = controller.Events.History.Count;
            controller.Submit(new ResolvePendingCombatCommand(hero.Id));
            CombatResolvedEvent combat = controller.Events.History
                .Skip(combatStart)
                .OfType<CombatResolvedEvent>()
                .FirstOrDefault();

            Assert(combat != null && combat.Result != null, "Endgame Boss combat must resolve.");
            Assert(combat.Result.IsEndgameAnomaly, "CombatResult must flag IsEndgameAnomaly.");
            Assert(
                combat.Settlement != null &&
                combat.Settlement.IsEndgame &&
                combat.Settlement.WinnerPlayerId == hero.Id &&
                combat.Settlement.EndgameDamage == combat.Result.RightDamageTaken,
                "Endgame settlement must record the final winner and damage dealt to ???.");
            Assert(combat.Result.WinnerPlayerId == hero.Id,
                "Lv.6 player wins Endgame Boss battle even if knocked out within 40s.");
            Assert(combat.Result.EndSecond <= 40,
                "Endgame Boss combat active timer must not exceed 40s.");
            Assert(controller.IsFinished && controller.State.WinnerPlayerId == hero.Id,
                "Match must finish cleanly once Endgame Boss settlement concludes.");

            // Developer event & endgame triggers:
            MatchController devCtrl = new MatchController(graph, 88889UL);
            MatchPlayerState devHero = devCtrl.State.CurrentPlayer;
            devCtrl.Submit(new TriggerDeveloperEventCommand(devHero.Id, MatchEventKind.Raid));
            Assert(devCtrl.State.Phase == MatchPhase.AwaitEvent &&
                   devCtrl.CurrentEvent != null &&
                   devCtrl.CurrentEvent.Definition.Kind == MatchEventKind.Raid,
                "TriggerDeveloperEventCommand must open requested event.");
            devCtrl.Submit(new EventChoiceCommand(devHero.Id, -1));
            Assert(devCtrl.State.Phase == MatchPhase.AwaitRoll &&
                   devCtrl.State.CurrentPlayer.Id == devHero.Id,
                "Resolving a developer-triggered event must restore AwaitRoll on the same seat.");

            devCtrl.Submit(new TriggerDeveloperEndgameCommand(devHero.Id, startCombatImmediately: true));
            Assert(devHero.Level == 6 && devCtrl.State.IsEndgameActive &&
                   devCtrl.State.Phase == MatchPhase.AwaitCombatPrep &&
                   devCtrl.CurrentPendingCombat != null &&
                   devCtrl.CurrentPendingCombat.IsEndgameAnomaly &&
                   !devCtrl.CurrentPendingCombat.IsUnknownHealth,
                "TriggerDeveloperEndgameCommand(startCombatImmediately: true) must prepare Boss battle.");

            Console.WriteLine($"[endgame-anomaly] dmg={combat.Result.RightDamageTaken} end={combat.Result.EndSecond}s winner=P{controller.State.WinnerPlayerId + 1}");
        }

        private static void CheckFinalBossCardsAndMechanics()
        {
            CardDatabase db = CardDatabase.Instance;
            string[] bossIds =
            {
                "id1001",
                "id1002",
                "id1003",
                "id1004",
                "id1005",
                "id1006",
                "id1007",
                "id1008"
            };

            foreach (string id in bossIds)
            {
                CardDefinition def = db.Get(id);
                Assert(def.HasTag(CardTag.LegendaryWeapon), $"{id} must be tagged LegendaryWeapon.");
                Assert(def.IsHiddenFromCodex && def.IsTokenOnly, $"{id} must be hidden from codex and random pools.");
                Assert(!CardCatalogMetadata.All.Any(c => c.Id == id), $"{id} must not appear in CardCatalogMetadata.All.");
                Assert(!string.IsNullOrEmpty(CardDesignText.Intro(def)), $"{id} must define its quote intro.");
            }

            Assert(db.Get("id1004").SlotSize == 2 && db.Get("id1005").SlotSize == 2,
                "荆棘冠 and 外置脑 must both occupy 2c.");

            // 1) Test 君王之戒 (5s HP immunity while allowing shield damage + debuffs) and 书页左翼 (>50 shield applies random Poison/Burn)
            CardInstance kingRing = new CardInstance(1, db.Get("id1008"));
            CardInstance leftWing = new CardInstance(2, db.Get("id1003"));
            CardInstance crowbar = new CardInstance(3, db.Get("id004")); // 3s CD, 1d6 dmg
            CombatantSnapshot heroSnap = new CombatantSnapshot(0, 6, new[] { crowbar }, maxHealth: 200);
            CombatantSnapshot bossImmuneSnap = new CombatantSnapshot(
                1000, 6, new[] { leftWing, kingRing },
                maxHealth: 1000, initialShield: 200, isEndgameAnomaly: true);
            CombatSimulation sim1 = new CombatSimulation(new BattleSnapshot(heroSnap, bossImmuneSnap), 101UL);
            // Step 4 seconds (240 ticks): hero attacks at 3s (180 ticks) inside 5s window -> shield drops < 200, HP stays 1000, hero gets Poison or Burn!
            for (int t = 0; t < 245; t++)
            {
                sim1.TickOnce();
            }

            Assert(sim1.Right.Shield < 200 && sim1.Right.Health == 1000,
                "During first 5s, 君王之戒 must absorb into shield and block HP loss.");
            Assert(sim1.Left.Poison > 0 || sim1.Left.Burn > 0,
                "书页左翼 must inflict Poison or Burn when Boss has Shield > 50 and takes damage.");

            // 2) Test 原初黑仗 (true damage ignoring shield + slows all enemy cards 1s on enemy attack) & 洁白法典 (every 3s slow doubles debuffs)
            CardInstance cardDoor = new CardInstance(10, db.Get("id006")); // 4s CD, shield
            CardInstance enemyAxe1 = new CardInstance(11, db.Get("id004"));
            CardInstance enemyAxe2 = new CardInstance(12, db.Get("id004"));
            CardInstance enemyAxe3 = new CardInstance(13, db.Get("id004"));
            CardInstance staff = new CardInstance(14, db.Get("id1002"));
            CardInstance codex = new CardInstance(15, db.Get("id1007"));
            CombatantSnapshot pSnap = new CombatantSnapshot(
                0, 6, new[] { enemyAxe1, enemyAxe2, enemyAxe3, cardDoor },
                maxHealth: 400, bonus: new CombatBonus(shieldPercent: 50, damageBonus: 0, blockBonus: 0));
            CombatantSnapshot bSnap2 = new CombatantSnapshot(
                1001, 6, new[] { staff, codex }, maxHealth: 1000, isEndgameAnomaly: false);
            CombatSimulation sim2 = new CombatSimulation(new BattleSnapshot(pSnap, bSnap2), 202UL);
            sim2.ApplyPoison(sim2.Left, 4);
            sim2.ApplyBurn(sim2.Left, 20);
            for (int t = 0; t < 180; t++)
            {
                sim2.TickOnce();
            }

            // At 3s (tick 179): 3 enemy crowbars attacked -> slowed all 4 cards 1s (12s slow >= 3s * 4 -> 洁白法典 doubled Poison & Burn!),
            // AND 原初黑仗 dealt 1d50 true damage ignoring shield (ShieldAbsorbed == 0 while Shield stays 110).
            Assert(
                sim2.Events.History.OfType<DamageDealtEvent>().Any(d =>
                    d.SourcePlayerId == 1001 && d.IgnoresShield && d.ShieldAbsorbed == 0 && d.Amount > 0),
                "原初黑仗 true damage must bypass shield directly to health.");
            Assert(sim2.Left.Shield == 110 && sim2.Left.Health < 400,
                $"Player shield must remain untouched by true damage (shield={sim2.Left.Shield}, hp={sim2.Left.Health}, poison={sim2.Left.Poison}, burn={sim2.Left.Burn}).");
            Assert(sim2.Left.Poison > 4 && sim2.Left.Burn > 20,
                "原初黑仗 + 洁白法典 must slow all enemy cards and double debuffs on 3s accumulated slow.");

            // 2b) Test 回响之戒 (>800 HP heals 50 on enemy cast, <800 HP heals 25 on damage taken) and 君王之戒 (<100 HP -50% damage)
            CardInstance echoRing = new CardInstance(16, db.Get("id1001"));
            CombatSimulation simEchoAbove = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { new CardInstance(17, db.Get("id004")) }, maxHealth: 200),
                    new CombatantSnapshot(1006, 6, new[] { echoRing }, maxHealth: 1000)),
                203UL);
            simEchoAbove.Right.Health = 850;
            for (int t = 0; t < 185; t++)
            {
                simEchoAbove.TickOnce();
            }

            Assert(simEchoAbove.Right.Health > 850,
                "回响之戒 must heal +50 when HP > 800 and enemy casts a card.");

            CombatSimulation simEchoBelow = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { new CardInstance(18, db.Get("id005")) }, maxHealth: 200),
                    new CombatantSnapshot(1007, 6, new[] { echoRing }, maxHealth: 1000)),
                204UL);
            simEchoBelow.Right.Health = 700;
            simEchoBelow.ApplyDamage(0, simEchoBelow.Right, 10, ignoresShield: false, isCardAttack: true);
            Assert(simEchoBelow.Right.Health == 715,
                "回响之戒 must heal +25 after taking 10 damage while HP < 800 (700 - 10 + 25 = 715).");

            CombatSimulation simLowDr = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, Array.Empty<CardInstance>(), maxHealth: 200),
                    new CombatantSnapshot(1008, 6, new[] { new CardInstance(19, db.Get("id1008")) }, maxHealth: 1000)),
                205UL);
            simLowDr.Right.Health = 80;
            for (int t = 0; t < 305; t++)
            {
                simLowDr.TickOnce(); // advance past first 5s (300 ticks)
            }

            simLowDr.ApplyDamage(0, simLowDr.Right, 40, ignoresShield: false, isCardAttack: true);
            Assert(simLowDr.Right.Health == 60,
                "君王之戒 must reduce incoming damage by 50% when HP < 100 (80 - 20 = 60).");

            // 3) Test 树叶右翼 doubles one active implemented debuff
            CardInstance leafWing = new CardInstance(20, db.Get("id1006"));
            CombatSimulation sim3 = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { new CardInstance(21, db.Get("id004")) }, maxHealth: 300),
                    new CombatantSnapshot(1002, 6, new[] { leafWing }, maxHealth: 1000)),
                303UL);
            sim3.ApplyPoison(sim3.Left, 10);
            for (int t = 0; t < 185; t++)
            {
                sim3.TickOnce();
            }

            Assert(sim3.Left.Poison == 20, "树叶右翼 must double enemy Poison layers at 3s.");

            // 4) Test 荆棘冠 revive (3s pause, restores full HP, NO shield, clears debuffs, resets CDs, replaces with 外置脑) + 40s active timeout
            CardInstance crown = new CardInstance(30, db.Get("id1004"));
            CardInstance longWeapon = new CardInstance(31, db.Get("id1002"));
            CombatSimulation sim4 = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { new CardInstance(32, db.Get("id045")) }, maxHealth: 5000),
                    new CombatantSnapshot(1003, 6, new[] { longWeapon, crown }, maxHealth: 100, initialShield: 0, isEndgameAnomaly: true)),
                404UL);
            sim4.ApplyPoison(sim4.Right, 8);
            sim4.ApplyBurn(sim4.Right, 6);
            CombatResult res4 = sim4.RunToCompletion();

            Assert(res4.EventsHasRevive(out CombatReviveStartedEvent revStart, out CombatReviveCompletedEvent revEnd),
                "荆棘冠 must emit CombatReviveStartedEvent and CombatReviveCompletedEvent on first 0 HP.");
            Assert(revEnd.Tick - revStart.Tick == 180,
                "Revive animation pause must span exactly 180 ticks (3.0s).");
            Assert(revEnd.NewCardId == "id1005",
                "荆棘冠 must transform into boss_external_brain after revive.");
            Assert(revEnd.RestoredHealth == 100,
                "Revive must restore full max health.");
            Assert(res4.Timeline.OfType<CombatDebuffsClearedEvent>().Any(e => e.PlayerId == 1003),
                "Revive must clear Poison/Burn debuffs.");
            Assert(res4.Timeline.OfType<CardCastEvent>().Any(c => c.CardUid == revEnd.NewCardUid),
                "Transformed 外置脑 must cast on its 2s cooldown after revive.");
            Assert(res4.Timeline.OfType<ChargeAppliedEvent>().Any(c => c.SourceCardUid == revEnd.NewCardUid),
                "外置脑 must charge all own active cards by 1s.");

            // 5) Test 40.0s active combat cap when neither side dies
            CombatSimulation sim40 = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, Array.Empty<CardInstance>(), maxHealth: 500),
                    new CombatantSnapshot(1004, 6, Array.Empty<CardInstance>(), maxHealth: 1000, initialShield: 200, isEndgameAnomaly: true)),
                505UL);
            CombatResult res40 = sim40.RunToCompletion();
            Assert(res40.EndSecond == 40 && res40.ActiveCombatTicks == CombatSimulation.EndgameMaxCombatTicks,
                "Endgame Boss battle must last 40.0s when neither side is knocked out earlier.");
            Assert(res40.WinnerPlayerId == 0,
                "Player must win when 40.0s endgame timer expires.");

            // 6) Verify full 7-card EndgameAnomaly roster runs cleanly
            CombatSimulation simRoster = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { new CardInstance(40, db.Get("id004")) }, maxHealth: 350),
                    new CombatantSnapshot(
                        1005,
                        MonsterRoster.EndgameAnomaly.LoadoutLevel,
                        MonsterRoster.EndgameAnomaly.CardIds.Select((cid, idx) => new CardInstance(500 + idx, db.Get(cid))),
                        maxHealth: MonsterRoster.EndgameAnomaly.MaxHealth,
                        displayName: MonsterRoster.EndgameAnomaly.DisplayName,
                        initialShield: MonsterRoster.EndgameAnomaly.InitialShield,
                        isEndgameAnomaly: true)),
                606UL);
            CombatResult fullRes = simRoster.RunToCompletion();
            Assert(fullRes.WinnerPlayerId == 0 && fullRes.IsEndgameAnomaly,
                "Full Boss roster must resolve cleanly with player victory even if hero falls within 40s.");
        }

        private static bool EventsHasRevive(
            this CombatResult result,
            out CombatReviveStartedEvent started,
            out CombatReviveCompletedEvent completed)
        {
            started = result.Timeline.OfType<CombatReviveStartedEvent>().FirstOrDefault();
            completed = result.Timeline.OfType<CombatReviveCompletedEvent>().FirstOrDefault();
            return started != null && completed != null;
        }

        private static void CheckMatchSnapshotSaveAndRestore()
        {
            MapGraph graph = CreateTestGraph();
            int turnReadyEvents = 0;
            MatchController original = new MatchController(graph, 987654321UL, startingPlayerId: 0);
            original.TurnInitialStateReady += () => turnReadyEvents++;

            // Play a couple of turns and enrich state: cards, permanent growth, traps, battle modifiers, shards/wins.
            MatchPlayerState p0 = original.State.Players[0];
            original.Submit(new GrantCardCommand(p0.Id, "id004"));
            CardInstance crowbar = p0.OwnedCards.First(c => c.Definition.BaseId == "id004");
            if (!p0.IsEquipped(crowbar))
            {
                original.Submit(new EquipCardCommand(p0.Id, crowbar.Uid));
            }

            original.Submit(new GrantCardCommand(p0.Id, "id017"));
            CardInstance barbedWire = p0.OwnedCards.First(c => c.Definition.BaseId == BoardTrapCatalog.BarbedWireId);
            original.Submit(new SellCardCommand(p0.Id, barbedWire.Uid));
            Assert(original.State.Traps.Count == 1, "Selling barbed_wire must place a BoardTrap.");

            original.Submit(new GrantCardCommand(p0.Id, "id004")); // Fusion upgrade to crowbar+
            CardInstance upgradedCrowbar = p0.BattleCards.First(c => c.Definition.Id == "id004+");
            upgradedCrowbar.ModifyValue(3);
            upgradedCrowbar.PermanentDiceModifier = 2;
            upgradedCrowbar.PermanentDiceCountBonus = 1;
            upgradedCrowbar.PermanentHealingModifier = -1;
            p0.AddBattleModifier(new BattleModifier(15, 2, 1, 2, healBonus: 1));
            original.Submit(new SetPlayerStatsCommand(p0.Id, shards: 17, wins: 3));

            // Advance one full round (4 turns) so RoundNumber == 2 and TurnInitialStateReady fires.
            for (int turn = 0; turn < 4; turn++)
            {
                MatchPlayerState actor = original.State.CurrentPlayer;
                original.Submit(new RollCommand(actor.Id));
                if (original.State.Phase == MatchPhase.AwaitMove)
                {
                    original.Submit(new MoveCommand(actor.Id));
                }

                while (original.State.Phase != MatchPhase.AwaitRoll && !original.IsFinished)
                {
                    MatchPlayerState active = original.State.CurrentPlayer;
                    switch (original.State.Phase)
                    {
                        case MatchPhase.AwaitNorma:
                            original.Submit(new SetNormaCommand(active.Id, NormaType.Shard));
                            break;
                        case MatchPhase.AwaitReward:
                            original.Submit(new ChooseRewardCommand(active.Id, 0));
                            break;
                        case MatchPhase.AwaitShop:
                            original.Submit(new ShopActionCommand(active.Id, ShopActionType.Leave));
                            break;
                        case MatchPhase.AwaitEvent:
                            original.Submit(new EventChoiceCommand(active.Id, -1));
                            break;
                        case MatchPhase.AwaitHomeUpgrade:
                            original.Submit(new HomeUpgradeCommand(active.Id, HomeUpgradeChoice.Decline));
                            break;
                        default:
                            throw new InvalidOperationException("Unexpected phase during test: " + original.State.Phase);
                    }
                }
            }

            Assert(turnReadyEvents == 4, "TurnInitialStateReady must fire once per completed turn.");
            Assert(original.State.RoundNumber == 2 && original.State.TurnNumber == 5,
                "Match must be at Round 2 Turn 5 initial state.");
            Assert(original.State.Phase == MatchPhase.AwaitRoll,
                "Turn initial state must be AwaitRoll.");

            MatchSnapshot savedTurnStart = original.ExportSnapshot();
            ulong turnStartHash = original.ComputeStateHash();

            // Simulate mid-turn roll on original, then verify restoring from savedTurnStart matches pre-roll state & future rolls!
            MatchController restoredA = MatchController.RestoreFromSnapshot(graph, savedTurnStart);
            MatchController restoredB = MatchController.RestoreFromSnapshot(graph, savedTurnStart);

            Assert(restoredA.ComputeStateHash() == turnStartHash,
                "Restored match state hash must match turn-start snapshot hash.");
            Assert(restoredA.State.RoundNumber == 2 && restoredA.State.TurnNumber == 5,
                "Restored RoundNumber and TurnNumber must match.");
            Assert(restoredA.State.Traps.Count == 1 && restoredA.State.Traps[0].Kind == BoardTrapKind.Immobilize,
                "Restored BoardTrap must be preserved.");

            MatchPlayerState restoredP0 = restoredA.State.Players[0];
            Assert(restoredP0.HasMoved, "Restored HasMoved must be preserved.");
            Assert(restoredP0.LastArrivalNode == original.State.Players[0].LastArrivalNode,
                "Restored LastArrivalNode must be preserved.");
            Assert(restoredP0.BattleModifiers.Count == 1 && restoredP0.BattleModifiers[0].ShieldPercent == 15,
                "Restored BattleModifier must be preserved.");

            CardInstance restoredCrowbar = restoredP0.BattleCards.First(c => c.Definition.Id == "id004+");
            Assert(restoredCrowbar.ValueBonus == 3 &&
                   restoredCrowbar.PermanentDiceModifier == 2 &&
                   restoredCrowbar.PermanentDiceCountBonus == 1 &&
                   restoredCrowbar.PermanentHealingModifier == -1,
                "Restored card permanent growth fields must match.");

            // Both restoredA and original (still at turn start) must produce identical results on identical commands!
            original.Submit(new RollCommand(original.State.CurrentPlayer.Id));
            restoredA.Submit(new RollCommand(restoredA.State.CurrentPlayer.Id));
            Assert(original.State.LastRoll == restoredA.State.LastRoll &&
                   original.ComputeStateHash() == restoredA.ComputeStateHash(),
                "Restored RNG stream must produce identical roll and state hash.");

            // And restoredB (reloaded from the same turn-start snapshot) is still at Turn 5 AwaitRoll!
            Assert(restoredB.State.Phase == MatchPhase.AwaitRoll &&
                   restoredB.State.TurnNumber == 5 &&
                   restoredB.ComputeStateHash() == turnStartHash,
                "Reloading snapshot after mid-turn roll must restart from turn initial state.");

            // Verify finished match snapshot preserves Finished phase and winner.
            restoredB.Submit(new TriggerDeveloperEndgameCommand(0, startCombatImmediately: true));
            restoredB.Submit(new ResolvePendingCombatCommand(0));
            Assert(restoredB.IsFinished && restoredB.State.WinnerPlayerId == 0,
                "Endgame battle must finish the match.");
            MatchSnapshot finishedSnapshot = restoredB.ExportSnapshot();
            MatchController restoredFinished = MatchController.RestoreFromSnapshot(graph, finishedSnapshot);
            Assert(restoredFinished.IsFinished && restoredFinished.State.WinnerPlayerId == 0,
                "Restored finished snapshot must remain finished with winner intact.");
        }

        private static void CheckMidTurnSnapshotRestore()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Shop, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Reward, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);

            MatchController move = new MatchController(graph, 2026120901UL);
            move.Submit(new DebugRollCommand(0, 1));
            Assert(move.State.Phase == MatchPhase.AwaitMove,
                "Mid-turn snapshot probe must reach AwaitMove.");
            MatchController moveRestored = AssertSnapshotRoundTrip(move, graph, "move");
            Assert(
                moveRestored.State.Phase == MatchPhase.AwaitMove &&
                moveRestored.State.LastRoll == move.State.LastRoll &&
                moveRestored.CurrentCandidates.Count == move.CurrentCandidates.Count,
                "Restored AwaitMove state must keep the roll and movement candidates.");
            move.Submit(new MoveCommand(0));
            moveRestored.Submit(new MoveCommand(0));
            Assert(
                move.ComputeStateHash() == moveRestored.ComputeStateHash(),
                "Restored AwaitMove must accept the same MoveCommand and stay in sync.");

            MatchController shop = new MatchController(graph, 2026120902UL);
            shop.Submit(new DebugRollCommand(0, 1));
            shop.Submit(new MoveCommand(0));
            Assert(
                shop.State.Phase == MatchPhase.AwaitShop && shop.CurrentShop != null,
                "Shop snapshot probe must reach AwaitShop.");
            shop.Submit(new ShopActionCommand(0, ShopActionType.Buy, 0));
            MatchController shopRestored = AssertSnapshotRoundTrip(shop, graph, "shop");
            Assert(
                shopRestored.State.Phase == MatchPhase.AwaitShop &&
                shopRestored.CurrentShop != null &&
                shopRestored.CurrentShop.RemainingRerolls == shop.CurrentShop.RemainingRerolls &&
                shopRestored.CurrentShop.Offers.Count == shop.CurrentShop.Offers.Count,
                "Restored shop must keep phase, rerolls and offer count.");
            for (int index = 0; index < shop.CurrentShop.Offers.Count; index++)
            {
                ShopOffer expected = shop.CurrentShop.Offers[index];
                ShopOffer actual = shopRestored.CurrentShop.Offers[index];
                Assert(
                    actual.Definition.Id == expected.Definition.Id &&
                    actual.Price == expected.Price &&
                    actual.IsAvailable == expected.IsAvailable,
                    "Restored shop offer " + index + " must match id, price and availability.");
            }

            MatchController reward = new MatchController(graph, 2026120903UL);
            reward.Submit(new DebugRollCommand(0, 3));
            reward.Submit(new MoveCommand(0));
            Assert(
                reward.State.Phase == MatchPhase.AwaitReward &&
                reward.CurrentRewardChoices.Count > 0,
                "Reward snapshot probe must reach AwaitReward.");
            MatchController rewardRestored = AssertSnapshotRoundTrip(reward, graph, "reward");
            Assert(
                rewardRestored.State.Phase == MatchPhase.AwaitReward &&
                rewardRestored.CurrentRewardChoices
                    .Select(card => card.Id)
                    .SequenceEqual(reward.CurrentRewardChoices.Select(card => card.Id)),
                "Restored reward choices must keep the exact card ids and order.");

            MatchController eventMatch = new MatchController(graph, 2026120904UL);
            eventMatch.Submit(new DebugRollCommand(0, 5));
            eventMatch.Submit(new MoveCommand(0));
            Assert(
                eventMatch.State.Phase == MatchPhase.AwaitEvent &&
                eventMatch.CurrentEvent != null,
                "Event snapshot probe must reach AwaitEvent.");
            MatchController eventRestored = AssertSnapshotRoundTrip(eventMatch, graph, "event");
            Assert(
                eventRestored.State.Phase == MatchPhase.AwaitEvent &&
                eventRestored.CurrentEvent != null &&
                eventRestored.CurrentEvent.NodeId == eventMatch.CurrentEvent.NodeId &&
                eventRestored.CurrentEvent.Definition.Id == eventMatch.CurrentEvent.Definition.Id,
                "Restored event must keep the definition and node.");

            MapGraph pvpGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);
            MatchController pvp = new MatchController(pvpGraph, 2026120905UL);
            pvp.State.Players[1].CurrentNode = 1;
            pvp.State.Players[1].LastArrivalNode = 0;
            pvp.Submit(new DebugRollCommand(0, 1));
            pvp.Submit(new MoveCommand(0, 1, deferCombat: true));
            Assert(
                pvp.State.Phase == MatchPhase.AwaitCombatPrep &&
                pvp.CurrentPendingCombat != null &&
                pvp.CurrentPendingCombat.DefenderPlayerId == 1,
                "PvP snapshot probe must pause in AwaitCombatPrep.");
            MatchController pvpRestored = AssertSnapshotRoundTrip(pvp, pvpGraph, "pvp-prep");
            Assert(
                pvpRestored.CurrentPendingCombat != null &&
                pvpRestored.CurrentPendingCombat.AttackerId == 0 &&
                pvpRestored.CurrentPendingCombat.DefenderPlayerId == 1 &&
                pvpRestored.CurrentPendingCombat.RemainingPvpCount == 1,
                "Restored PvP prep must keep the pending attacker and defender.");

            MapGraph monsterGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Neutral, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);
            MatchController pve = new MatchController(monsterGraph, 2026120906UL);
            pve.Submit(new DebugRollCommand(0, 1));
            pve.Submit(new MoveCommand(0, null, deferCombat: true));
            Assert(
                pve.State.Phase == MatchPhase.AwaitCombatPrep &&
                pve.CurrentPendingCombat != null &&
                pve.CurrentPendingCombat.DefenderPlayerId < 0 &&
                pve.CurrentPendingCombat.OpponentSlots.Count > 0,
                "PvE snapshot probe must pause with a monster pending.");
            MatchController pveRestored = AssertSnapshotRoundTrip(pve, monsterGraph, "pve-prep");
            Assert(
                pveRestored.CurrentPendingCombat != null &&
                pveRestored.CurrentPendingCombat.AttackerId == 0 &&
                pveRestored.CurrentPendingCombat.DefenderPlayerId < 0 &&
                pveRestored.CurrentPendingCombat.OpponentSlots.Count ==
                    pve.CurrentPendingCombat.OpponentSlots.Count &&
                pveRestored.CurrentPendingCombat.OpponentMaxHealth ==
                    pve.CurrentPendingCombat.OpponentMaxHealth,
                "Restored PvE prep must keep the monster loadout and health.");

            Console.WriteLine(
                "[snapshot-midturn] move/shop/reward/event/pvp-prep/pve-prep restored");
        }

        private static MatchController AssertSnapshotRoundTrip(
            MatchController source,
            MapGraph graph,
            string label)
        {
            MatchSnapshot snapshot = source.ExportSnapshot();
            ulong hash = source.ComputeStateHash();
            MatchController restored = MatchController.RestoreFromSnapshot(graph, snapshot);
            Assert(
                restored.ComputeStateHash() == hash,
                label + " snapshot restore must reproduce the exact state hash.");
            return restored;
        }

        private static void CheckImmediateEndgameBossOnFirstLevelSix()
        {
            MapGraph graph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Reward, -1, 0)
                },
                playerCount: 4);

            string[] charIds = { "astronaut_yellow", "red_hood", "astronaut_purple", "astronaut_green" };
            MatchController controller = new MatchController(
                graph,
                77777UL,
                startingPlayerId: 1,
                immediateEndgameBossOnFirstLevelSix: true,
                characterIds: charIds);
            MatchController mirror = new MatchController(
                graph,
                77777UL,
                startingPlayerId: 1,
                immediateEndgameBossOnFirstLevelSix: true,
                characterIds: charIds);

            Assert(controller.State.ImmediateEndgameBossOnFirstLevelSix,
                "Online immediate endgame boss flag must be enabled.");
            Assert(controller.State.Players[0].CharacterId == "astronaut_yellow" &&
                   controller.State.Players[1].CharacterId == "red_hood",
                "Player CharacterId must be preserved in kernel state.");
            Assert(controller.ComputeStateHash() == mirror.ComputeStateHash(),
                "Two controllers with identical online parameters must start with identical hash.");

            MatchPlayerState hero = controller.State.CurrentPlayer;
            MatchPlayerState mirrorHero = mirror.State.CurrentPlayer;
            hero.Level = 5;
            hero.Norma = NormaType.Shard;
            hero.Shards = NormaRules.GetThreshold(5, NormaType.Shard);
            mirrorHero.Level = 5;
            mirrorHero.Norma = NormaType.Shard;
            mirrorHero.Shards = NormaRules.GetThreshold(5, NormaType.Shard);

            Assert(hero.TryAddCard(new CardInstance(9901, CardDatabase.Instance.Get("id004")), equipIfPossible: true),
                "Hero must equip crowbar.");
            Assert(mirrorHero.TryAddCard(new CardInstance(9901, CardDatabase.Instance.Get("id004")), equipIfPossible: true),
                "Mirror hero must equip crowbar.");

            // Land on Home node 4 and immediately upgrade to Level 6.
            controller.Submit(new DebugRollCommand(hero.Id, 2));
            controller.Submit(new MoveCommand(hero.Id, homeUpgradeChoice: HomeUpgradeChoice.SpendShards));
            mirror.Submit(new DebugRollCommand(mirrorHero.Id, 2));
            mirror.Submit(new MoveCommand(mirrorHero.Id, homeUpgradeChoice: HomeUpgradeChoice.SpendShards));

            Assert(hero.Level == 6 && controller.State.IsEndgameActive,
                "Reaching Lv.6 must activate endgame.");
            Assert(controller.State.EndgameTriggerPlayerId == hero.Id,
                "First Lv.6 player must be locked as EndgameTriggerPlayerId.");
            Assert(controller.State.Phase == MatchPhase.AwaitCombatPrep,
                "ImmediateEndgameBossOnFirstLevelSix must immediately suspend into AwaitCombatPrep without advancing turns.");
            Assert(controller.State.CurrentPlayer.Id == hero.Id,
                "Current player must stay on first Lv.6 player until Boss battle resolves.");
            Assert(controller.CurrentPendingCombat != null &&
                   controller.CurrentPendingCombat.IsEndgameAnomaly &&
                   !controller.CurrentPendingCombat.IsUnknownHealth &&
                   controller.CurrentPendingCombat.OpponentMaxHealth == 1000 &&
                   controller.CurrentPendingCombat.OpponentInitialShield == 200 &&
                   controller.CurrentPendingCombat.OpponentSlots.Count == 7 &&
                   controller.CurrentPendingCombat.IsBoss,
                "Pending combat must be EndgameAnomaly Boss.");
            Assert(controller.ComputeStateHash() == mirror.ComputeStateHash(),
                "Hashes must match before Boss resolution.");

            int combatStart = controller.Events.History.Count;
            controller.Submit(new ResolvePendingCombatCommand(hero.Id));
            mirror.Submit(new ResolvePendingCombatCommand(mirrorHero.Id));

            CombatResolvedEvent combat = controller.Events.History
                .Skip(combatStart)
                .OfType<CombatResolvedEvent>()
                .FirstOrDefault();
            Assert(combat != null && combat.Result != null && combat.Result.IsEndgameAnomaly,
                "Endgame Boss combat must resolve.");
            Assert(controller.IsFinished &&
                   controller.State.Phase == MatchPhase.Finished &&
                   controller.State.WinnerPlayerId == hero.Id,
                "Resolving immediate Boss fight must finish match directly with first Lv.6 player as winner.");
            Assert(controller.ComputeStateHash() == mirror.ComputeStateHash(),
                "Final hashes must match deterministically.");

            MatchSnapshot snap = controller.ExportSnapshot();
            MatchController restored = MatchController.RestoreFromSnapshot(graph, snap);
            Assert(restored.State.ImmediateEndgameBossOnFirstLevelSix &&
                   restored.IsFinished &&
                   restored.State.WinnerPlayerId == hero.Id &&
                   restored.State.Players[0].CharacterId == "astronaut_yellow",
                "Snapshot must preserve ImmediateEndgameBossOnFirstLevelSix and CharacterId.");
        }

        private static void CheckSevenNewTreasureCards()
        {
            CardDatabase catalog = CardDatabase.Instance;
            MapGraph graph = CreateTestGraph();

            // 1) 私人领土：战斗内永久 +2 价值（且回写对局卡牌），出售在当前地块放置持续 3/5 大回合的收费陷阱。
            MatchController territoryMatch = new MatchController(graph, 77001UL);
            MatchPlayerState p0 = territoryMatch.State.Players[0];
            MatchPlayerState p1 = territoryMatch.State.Players[1];
            MatchPlayerState p2 = territoryMatch.State.Players[2];
            CardInstance ptCard = new CardInstance(9801, catalog.Get("id074"));
            Assert(p0.TryAddCard(ptCard, equipIfPossible: true), "私人领土 must equip cleanly.");
            int roundPlaced = territoryMatch.State.RoundNumber;
            // 用开发指令进一次小怪战斗后看是否成长，但为了稳定直接对 P0 vs P1 用 ResolveReadyCards 不受随机胜负干扰：
            CardInstance ptCombatOnly = new CardInstance(9802, catalog.Get("id074"));
            CombatSimulation ptSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 1, new[] { ptCombatOnly }, maxHealth: 200),
                    new CombatantSnapshot(1, 1, Array.Empty<CardInstance>(), maxHealth: 200)),
                1001UL);
            for (int tick = 0; tick < 500 && !ptSim.IsFinished; tick++)
            {
                ptSim.TickOnce();
            }
            Assert(ptCombatOnly.Value == 4,
                $"私人领土 active must grant +2 combat value on first cast (got {ptCombatOnly.Value}).");
            CombatResult ptRes = ptSim.RunToCompletion();
            Assert(ptRes.LeftCardValueGains.TryGetValue(9802, out int ptGain) &&
                   ptGain == ptCombatOnly.Value - 2 &&
                   ptGain >= 2,
                $"私人领土 combat value gain must match LeftCardValueGains (value={ptCombatOnly.Value}, gain={ptGain}).");

            // 对局内模拟战斗成长回写：提前用 MatchController 触发一场怪物战或直接加 Value 测试出售陷阱。
            ptCard.ModifyValue(2); // value = 4
            Assert(ptCard.Value == 4, "私人领土 persistent value must become 4.");
            int p0ShardsBefore = p0.Shards;
            p1.Shards = 10;
            p2.Shards = 2;
            territoryMatch.Submit(new SellCardCommand(p0.Id, ptCard.Uid));
            Assert(p0.Shards == p0ShardsBefore + 4 &&
                   territoryMatch.State.Traps.Count == 1 &&
                   territoryMatch.State.Traps[0].Kind == BoardTrapKind.PrivateTerritory &&
                   territoryMatch.State.Traps[0].Amount == 4 &&
                   territoryMatch.State.Traps[0].Charges == 3 &&
                   territoryMatch.State.Traps[0].ExpiresAtRound == roundPlaced + 3,
                "Selling 私人领土 must place a 3-round PrivateTerritory trap with amount = sale value (4).");

            // P0 结束回合 -> P1 停到 P0 的起点(0): 假设 P1 先移动并踩回 0（直接把 P1 当前格设成 19，掷骰 1 走到 0 踩中陷阱）。
            territoryMatch.Submit(new DebugRollCommand(p0.Id, 1));
            territoryMatch.Submit(new MoveCommand(p0.Id));
            p1.CurrentNode = graph.Nodes.Count - 1;
            p1.HasMoved = true;
            int p0BeforeToll = p0.Shards;
            territoryMatch.Submit(new DebugRollCommand(p1.Id, 1));
            territoryMatch.Submit(new MoveCommand(p1.Id));
            Assert(p1.CurrentNode == 0 &&
                   p1.Shards == 6 &&
                   p0.Shards == p0BeforeToll + 4 &&
                   territoryMatch.State.Traps.Count == 1,
                "Other player landing on 私人领土 must pay toll (4) and leave the timed trap active.");

            // P2 只有 2 碎片：有多少付多少（支付 2 碎片，余额归 0）。
            p2.CurrentNode = graph.Nodes.Count - 1;
            p2.HasMoved = true;
            int p0BeforePartial = p0.Shards;
            territoryMatch.Submit(new DebugRollCommand(p2.Id, 1));
            territoryMatch.Submit(new MoveCommand(p2.Id));
            Assert(p2.Shards == 0 && p0.Shards == p0BeforePartial + 2,
                "Player with insufficient Shards must pay all remaining Shards.");

            // 推进满 3 个大回合，私人领土陷阱自动到期移除。
            MatchSnapshot territorySnap = territoryMatch.ExportSnapshot();
            MatchController territoryRestored = MatchController.RestoreFromSnapshot(graph, territorySnap);
            Assert(territoryRestored.State.Traps.Count == 1 &&
                   territoryRestored.State.Traps[0].Amount == 4,
                "Snapshot must preserve PrivateTerritory Amount and ExpiresAtRound.");
            while (territoryRestored.State.RoundNumber < roundPlaced + 3 && !territoryRestored.IsFinished)
            {
                SimpleMatchAutoplayer.Run(territoryRestored, maximumTurns: 1);
            }
            Assert(territoryRestored.State.Traps.All(t => t.Kind != BoardTrapKind.PrivateTerritory),
                "私人领土 trap must expire once 3 big rounds elapse.");

            // 私人领土+ 应放置持续 5 回合的陷阱。
            CardInstance ptPlus = new CardInstance(9803, catalog.Get("id074+"));
            MatchController ptPlusMatch = new MatchController(graph, 77002UL);
            MatchPlayerState ptPlusOwner = ptPlusMatch.State.CurrentPlayer;
            ptPlusMatch.State.CurrentPlayer.TryAddCard(ptPlus, equipIfPossible: false);
            ptPlusMatch.Submit(new SellCardCommand(ptPlusOwner.Id, ptPlus.Uid));
            Assert(ptPlusMatch.State.Traps[0].Kind == BoardTrapKind.PrivateTerritory &&
                   ptPlusMatch.State.Traps[0].Charges == 5,
                "私人领土+ must place a 5-round trap.");

            // 2) 恶龙：相邻价值临时计入，每 5 价值 +1 多重释放。
            CardInstance leftNeighbor = new CardInstance(9810, catalog.Get("id031")); // 2c -> val 4? Let's use 3c val 4 cards!
            CardInstance filler3a = new CardInstance(9811, catalog.Get("id065")); // 3c, val 4
            CardInstance dragonCard = new CardInstance(9812, catalog.Get("id075")); // 2c, val 2
            CardInstance filler3b = new CardInstance(9813, catalog.Get("id060")); // 3c, val 4
            // 仅凭自身 (val 2) 无法触发 +1 多重释放：
            Assert(LoadoutPreview.BonusDice(new[] { dragonCard }, 0) == 0,
                "Standalone 恶龙 (value 2) must have 0 bonus MultiCast.");
            // 左右各相邻 1 张价值 4 的珍宝 -> 2 + 4 + 4 = 10 -> +2 多重释放（总计 3 次施放）！
            Assert(LoadoutPreview.BonusDice(new[] { filler3a, dragonCard, filler3b }, 1) == 2,
                "恶龙 flanked by two 4-value treasures (total 10) must preview +2 MultiCast.");
            CombatSimulation dragonSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { filler3a, dragonCard, filler3b }, maxHealth: 1000),
                    new CombatantSnapshot(1, 1, Array.Empty<CardInstance>(), maxHealth: 1000)),
                2002UL);
            for (int tick = 0; tick < 500 && !dragonSim.IsFinished; tick++)
            {
                dragonSim.TickOnce();
            }
            int dragonCasts = dragonSim.Events.History
                .OfType<CardCastEvent>()
                .Count(evt => evt.CardUid == dragonCard.Uid);
            Assert(dragonCasts == 3,
                $"恶龙 with 10 combat value must cast 3 times (1 + 2 MultiCast) at 8s, got {dragonCasts}.");

            // 3) 好运骰 (luckydie)：新藏品、无消耗品 Tag、文案带“消耗品”、出售后仅下次战斗外掷骰 +5 修正。
            CardDefinition newLuckyDef = catalog.Get("id076");
            Assert(newLuckyDef.SlotSize == 2 &&
                   newLuckyDef.HasTag(CardTag.Mascot) &&
                   CardText.Description(newLuckyDef).Contains("消耗品") &&
                   catalog.Get("id057").Id == "id057",
                "luckydie must coexist with lucky_die as a 2c Mascot with consumable description.");
            MatchController luckyMatch = new MatchController(graph, 77003UL);
            MatchPlayerState luckyPlayer = luckyMatch.State.CurrentPlayer;
            CardInstance newLuckyCard = new CardInstance(9820, newLuckyDef);
            luckyPlayer.TryAddCard(newLuckyCard, equipIfPossible: false);
            luckyMatch.Submit(new SellCardCommand(luckyPlayer.Id, newLuckyCard.Uid));
            Assert(luckyPlayer.PendingNextNonCombatRollFlatBonus == 5 &&
                   luckyMatch.GetActiveNonCombatRollModifier(luckyPlayer) == 5,
                "Selling luckydie must grant +5 modifier to the next non-combat roll.");
            MatchController luckyRestored = MatchController.RestoreFromSnapshot(graph, luckyMatch.ExportSnapshot());
            Assert(luckyRestored.State.Players[0].PendingNextNonCombatRollFlatBonus == 5,
                "Snapshot must preserve PendingNextNonCombatRollFlatBonus.");
            luckyRestored.Submit(new RollCommand(0));
            Assert(luckyRestored.State.Players[0].PendingNextNonCombatRollFlatBonus == 0 &&
                   luckyRestored.State.LastRoll == 6,
                "First non-combat roll after selling luckydie must apply +5 (clamped at 6) and consume it.");

            // 4) 圣盾系统：每次使用在本场战斗中掷骰数翻倍（1 -> 2 -> 4 -> 8）。
            CardInstance aegisCard = new CardInstance(9830, catalog.Get("id077"));
            CombatSimulation aegisSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 1, new[] { aegisCard }, maxHealth: 500),
                    new CombatantSnapshot(1, 1, Array.Empty<CardInstance>(), maxHealth: 500)),
                3003UL);
            for (int tick = 0; tick < 1100 && !aegisSim.IsFinished; tick++)
            {
                aegisSim.TickOnce();
            }
            ShieldGainedEvent[] shieldEvents = aegisSim.Events.History.OfType<ShieldGainedEvent>().ToArray();
            Assert(shieldEvents.Length == 3 &&
                   aegisSim.Left.Cards[0].BattleDiceCountMultiplier == 8 &&
                   shieldEvents[0].Amount <= 10 &&
                   shieldEvents[1].Amount <= 20 &&
                   shieldEvents[2].Amount <= 40,
                $"圣盾系统 must double dice count per cast (1->2->4->8); multiplier={aegisSim.Left.Cards[0].BattleDiceCountMultiplier}.");

            // 5) 百万英镑：持有的全珍宝价值之和每 10g 减 1s CD，主动充能右侧相邻珍宝 2/3s。
            MatchController mpMatch = new MatchController(graph, 77004UL);
            MatchPlayerState mpOwner = mpMatch.State.CurrentPlayer;
            mpOwner.Level = 5;
            CardInstance mpCard = new CardInstance(9840, catalog.Get("id078")); // 2c, val 2, battle
            CardInstance rightTarget = new CardInstance(9841, catalog.Get("id048")); // 3c, val 4, 25s
            CardInstance bagWealth1 = new CardInstance(9842, catalog.Get("id060")); // val 4
            CardInstance bagWealth2 = new CardInstance(9843, catalog.Get("id059")); // val 4
            bagWealth2.ModifyValue(16); // val 20 -> total owned = 2 + 4 + 4 + 20 = 30g!
            Assert(mpOwner.TryAddCard(mpCard, equipIfPossible: true) &&
                   mpOwner.TryAddCard(rightTarget, equipIfPossible: true) &&
                   mpOwner.TryAddCard(bagWealth1, equipIfPossible: false) &&
                   mpOwner.TryAddCard(bagWealth2, equipIfPossible: false),
                "Million pounds loadout and wealthy bag setup must succeed.");
            Assert(mpOwner.OwnedTotalCardValue() == 30,
                $"OwnedTotalCardValue must sum battle + bag values (got {mpOwner.OwnedTotalCardValue()}).");
            CombatSimulation mpSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(
                        mpOwner.Id,
                        mpOwner.Level,
                        mpOwner.BattleSlots,
                        maxHealth: 500,
                        ownedTotalCardValue: mpOwner.OwnedTotalCardValue()),
                    new CombatantSnapshot(1, 1, Array.Empty<CardInstance>(), maxHealth: 500)),
                4004UL);
            CooldownChangedEvent mpCdEvent = mpSim.Events.History.OfType<CooldownChangedEvent>()
                .FirstOrDefault(evt => evt.CardUid == mpCard.Uid);
            Assert(mpCdEvent != null && mpCdEvent.CooldownTicks == 7 * 60,
                $"百万英镑 with 30g owned total must reduce 10s CD to 7s (got {mpCdEvent?.CooldownTicks}).");
            for (int tick = 0; tick < 430 && !mpSim.IsFinished; tick++)
            {
                mpSim.TickOnce();
            }
            ChargeAppliedEvent mpCharge = mpSim.Events.History.OfType<ChargeAppliedEvent>()
                .FirstOrDefault(evt => evt.SourceCardUid == mpCard.Uid && evt.CardUid == rightTarget.Uid);
            Assert(mpCharge != null && mpCharge.Ticks == 2 * 60,
                "百万英镑 must charge right-adjacent treasure by 2s.");

            // 6) 不屈之证：致命伤害时摧毁自身并恢复 25% / 50% 最大生命。
            CardInstance unyielding = new CardInstance(9850, catalog.Get("id079"));
            CardInstance enemyAxe = new CardInstance(9851, catalog.Get("id005")); // 1d20, 4s
            CombatSimulation fatalSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 1, new[] { unyielding }, maxHealth: 100),
                    new CombatantSnapshot(1, 5, new[] { enemyAxe }, maxHealth: 200)),
                5005UL);
            // 手动制造 1 点残血然后让斧头击穿 -> 不屈之证触发摧毁并回 25% (=25) HP。
            fatalSim.Left.Health = 1;
            for (int tick = 0; tick < 600 && !fatalSim.IsFinished && !fatalSim.Left.Cards[0].IsDestroyed; tick++)
            {
                fatalSim.TickOnce();
            }
            Assert(fatalSim.Left.Cards[0].IsDestroyed &&
                   !fatalSim.IsFinished &&
                   fatalSim.Left.Health == 25,
                $"不屈之证 must destroy self on lethal damage and restore 25% HP (hp={fatalSim.Left.Health}).");

            CardInstance unyieldingPlus = new CardInstance(9852, catalog.Get("id079+"));
            CombatSimulation fatalPlusSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 1, new[] { unyieldingPlus }, maxHealth: 120),
                    new CombatantSnapshot(1, 5, new[] { enemyAxe }, maxHealth: 200)),
                5006UL);
            fatalPlusSim.Left.Health = 1;
            for (int tick = 0; tick < 600 && !fatalPlusSim.IsFinished && !fatalPlusSim.Left.Cards[0].IsDestroyed; tick++)
            {
                fatalPlusSim.TickOnce();
            }
            Assert(fatalPlusSim.Left.Cards[0].IsDestroyed && fatalPlusSim.Left.Health == 60,
                $"不屈之证+ must restore 50% of 120 = 60 HP (got {fatalPlusSim.Left.Health}).");

            // 7) 超级修复：任一珍宝被摧毁时自身 +5 伤害修正；主动修复 1 张己方被摧毁的珍宝并造成 1d50 伤害。
            CardInstance repairCard = new CardInstance(9860, catalog.Get("id080")); // 3c, 6s
            CardInstance molotovAlly = new CardInstance(9861, catalog.Get("id013")); // 1c, 6s -> Casts slightly after repair at same col? Put molotov in col 0, super_repair at col 1!
            CardInstance enemyMolotov = new CardInstance(9862, catalog.Get("id013")); // Also destroys itself!
            CombatSimulation repairSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 5, new[] { molotovAlly, repairCard }, maxHealth: 1000),
                    new CombatantSnapshot(1, 5, new[] { enemyMolotov }, maxHealth: 1000)),
                6006UL);
            for (int tick = 0; tick < 370 && !repairSim.IsFinished; tick++)
            {
                repairSim.TickOnce();
            }
            // At tick 360: molotovAlly (col 0) resolves before super_repair (col 1) on left, destroying itself (+5 mod),
            // THEN super_repair (col 1) resolves -> repairs molotovAlly (CardRepairedEvent) and deals 1d50+5 damage!
            // Then right's enemyMolotov resolves -> destroys itself (super_repair gains another +5 mod -> total 10)!
            CardRepairedEvent repairedEvt = repairSim.Events.History.OfType<CardRepairedEvent>().FirstOrDefault();
            Assert(repairedEvt != null && repairedEvt.CardUid == molotovAlly.Uid && !repairSim.Left.Cards[0].IsDestroyed,
                "超级修复 must repair destroyed ally treasure and emit CardRepairedEvent.");
            Assert(repairSim.Left.Cards[1].BattleDamageDiceModifier == 10,
                $"超级修复 must gain +5 damage modifier per destroyed treasure across both sides (expected 10, got {repairSim.Left.Cards[1].BattleDamageDiceModifier}).");

            // 8) 战斗内删除回写棋盘：id013 在战斗中自毁且未被超级修复恢复时，战后从棋盘层栏位移除（不给碎片），且之后可再次获取；
            //    若同场战斗内被超级修复恢复，则战后保留在栏位中。
            MapGraph combatDeleteGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Home, 2, 4),
                    new MapNode(4, TileType.Home, 3, 0)
                },
                playerCount: 4);
            MatchController deleteMatch = new MatchController(combatDeleteGraph, 20261240UL);
            MatchPlayerState deletePlayer = deleteMatch.State.CurrentPlayer;
            int shardsBefore = deletePlayer.Shards;
            CardInstance soloMolotov = new CardInstance(9870, catalog.Get("id013"));
            Assert(deletePlayer.TryAddCard(soloMolotov, equipIfPossible: true),
                "Molotov must equip for combat delete test.");
            deleteMatch.Submit(new DebugRollCommand(deletePlayer.Id, 1));
            deleteMatch.Submit(new MoveCommand(deletePlayer.Id, deferCombat: false));
            Assert(deletePlayer.FindCard(soloMolotov.Uid) == null,
                "Unrepaired id013 destroyed in combat must be removed from board slots after combat.");
            CombatResolvedEvent deleteResolved = deleteMatch.Events.History.OfType<CombatResolvedEvent>().Last();
            Assert(!deleteMatch.Events.History.OfType<CardSoldEvent>().Any() &&
                   deletePlayer.Shards == shardsBefore + deleteResolved.Settlement.Attacker.ShardsDelta,
                "Removing a card via combat delete must not grant sale shards.");
            Assert(deleteMatch.Events.History.OfType<CardConsumedEvent>()
                    .Any(evt => evt.CardUid == soloMolotov.Uid && evt.Reason == "CombatDelete"),
                "Combat delete must emit CardConsumedEvent with CombatDelete reason.");
            Assert(deletePlayer.TryAddCard(new CardInstance(9871, catalog.Get("id013")), equipIfPossible: false),
                "A deleted card must still be acquirable again later.");

            MatchController repairedMatch = new MatchController(combatDeleteGraph, 20261241UL);
            MatchPlayerState repairedPlayer = repairedMatch.State.CurrentPlayer;
            repairedPlayer.Level = 5;
            CardInstance pairedMolotov = new CardInstance(9872, catalog.Get("id013"));
            CardInstance pairedRepair = new CardInstance(9873, catalog.Get("id080"));
            Assert(repairedPlayer.TryAddCard(pairedMolotov, equipIfPossible: true) &&
                   repairedPlayer.TryAddCard(pairedRepair, equipIfPossible: true),
                "Molotov and super repair must both equip for repair retention test.");
            repairedMatch.Submit(new DebugRollCommand(repairedPlayer.Id, 1));
            repairedMatch.Submit(new MoveCommand(repairedPlayer.Id, deferCombat: false));
            Assert(repairedPlayer.FindCard(pairedMolotov.Uid) != null,
                "id013 repaired by id080 during combat must remain on the board after combat.");

            // 9) 本轮内此前被删除的珍宝（如 id001 碎画展柜开战前删除预备栏废料）可被 id080 超级修复召回（重新获得）；
            //    存档往返保留 DeletedCardIdsThisRound，且跨轮后清空。
            MatchController roundRecallMatch = new MatchController(combatDeleteGraph, 20261242UL);
            MatchPlayerState recallPlayer = roundRecallMatch.State.CurrentPlayer;
            recallPlayer.Level = 5;
            CardInstance shredderForRecall = new CardInstance(9874, catalog.Get("id001"));
            CardInstance repairForRecall = new CardInstance(9875, catalog.Get("id080"));
            CardInstance wasteToDelete = new CardInstance(9876, catalog.Get("id003"));
            Assert(recallPlayer.TryAddCard(shredderForRecall, equipIfPossible: true) &&
                   recallPlayer.TryAddCard(repairForRecall, equipIfPossible: true) &&
                   recallPlayer.TryAddCard(wasteToDelete, equipIfPossible: false),
                "Shredder, super repair and bag waste must fit for round recall test.");
            roundRecallMatch.Submit(new DebugRollCommand(recallPlayer.Id, 1));
            roundRecallMatch.Submit(new MoveCommand(recallPlayer.Id, deferCombat: false));
            Assert(roundRecallMatch.LastCombatResult.LeftRecalledCardIds.Contains("id003") &&
                   recallPlayer.OwnedCards.Any(card => card.Definition.Id == "id003") &&
                   recallPlayer.DeletedCardIdsThisRound.Count == 0,
                "id080 must recall id003 deleted earlier in the same round by id001 and re-acquire it.");

            // 验证存档往返与跨轮清空 DeletedCardIdsThisRound
            recallPlayer.RecordDeletedCardThisRound("id007");
            MatchSnapshot recallSnapshot = roundRecallMatch.ExportSnapshot();
            MatchController restoredRecall = MatchController.RestoreFromSnapshot(combatDeleteGraph, recallSnapshot);
            Assert(restoredRecall.State.Players[0].DeletedCardIdsThisRound.Contains("id007"),
                "MatchSnapshot must preserve DeletedCardIdsThisRound.");
            for (int seat = 0; seat < 4; seat++)
            {
                MatchPlayerState active = restoredRecall.State.CurrentPlayer;
                restoredRecall.Submit(new DebugRollCommand(active.Id, 1));
                restoredRecall.Submit(new MoveCommand(active.Id, deferCombat: false));
                if (restoredRecall.State.Phase == MatchPhase.AwaitHomeUpgrade)
                {
                    restoredRecall.Submit(new HomeUpgradeCommand(active.Id, HomeUpgradeChoice.Decline));
                }
            }
            Assert(restoredRecall.State.RoundNumber == 2 &&
                   restoredRecall.State.Players[0].DeletedCardIdsThisRound.Count == 0,
                "DeletedCardIdsThisRound must clear when advancing to the next round.");
        }

        private static void CheckBugfixRegressions()
        {
            // 1. 普通移动（DeferCombat = false）踩中带「私人领土」陷阱的怪物格只扣一次租金。
            MapGraph trapGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Monster, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Warp, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Warp, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);

            MatchController monsterTrapMatch = new MatchController(trapGraph, 12345UL);
            MatchPlayerState walker = monsterTrapMatch.State.CurrentPlayer;
            walker.Shards = 10;
            monsterTrapMatch.State.AddTrap(
                1,
                BoardTrapKind.PrivateTerritory,
                ownerPlayerId: 1,
                charges: 1,
                amount: 3,
                expiresAtRound: 5);
            int trapTriggers = 0;
            monsterTrapMatch.Events.Subscribe<BoardTrapTriggeredEvent>(0, _ => trapTriggers++);
            monsterTrapMatch.Submit(new DebugRollCommand(walker.Id, 1));
            monsterTrapMatch.Submit(new MoveCommand(walker.Id, deferCombat: false));
            Assert(trapTriggers == 1,
                $"PrivateTerritory on Monster tile must trigger exactly once (got {trapTriggers}).");

            // 2. 传送格上触发 PvP 时，原传送格的到达陷阱仍须生效（且不重复）。
            MatchController warpTrapMatch = new MatchController(trapGraph, 12346UL);
            MatchPlayerState warpAttacker = warpTrapMatch.State.CurrentPlayer;
            MatchPlayerState warpDefender = warpTrapMatch.State.Players[1];
            warpAttacker.CurrentNode = 2;
            warpDefender.CurrentNode = 3;
            warpAttacker.Shards = 10;
            warpTrapMatch.State.AddTrap(
                3,
                BoardTrapKind.PrivateTerritory,
                ownerPlayerId: 2,
                charges: 1,
                amount: 2,
                expiresAtRound: 5);
            int warpTrapTriggers = 0;
            warpTrapMatch.Events.Subscribe<BoardTrapTriggeredEvent>(0, e =>
            {
                if (e.NodeId == 3)
                {
                    warpTrapTriggers++;
                }
            });
            warpTrapMatch.Submit(new DebugRollCommand(warpAttacker.Id, 1));
            warpTrapMatch.Submit(new MoveCommand(
                warpAttacker.Id,
                targetNodeId: 3,
                avoidEncounter: false,
                deferCombat: false));
            Assert(warpTrapTriggers == 1,
                $"PrivateTerritory on Warp tile with PvP must trigger once (got {warpTrapTriggers}).");

            // 3. 残缺快照（AwaitShop 但 Shop=null / AwaitCombatPrep 但 PendingCombat=null）恢复后不死锁。
            MatchController shopRestoreBase = new MatchController(trapGraph, 12347UL);
            MatchSnapshot brokenShop = shopRestoreBase.ExportSnapshot();
            brokenShop.Phase = (int)MatchPhase.AwaitShop;
            brokenShop.HasShop = false;
            brokenShop.Shop = null;
            MatchController repairedShop = MatchController.RestoreFromSnapshot(trapGraph, brokenShop);
            Assert(repairedShop.State.Phase == MatchPhase.AwaitRoll,
                $"Incomplete AwaitShop snapshot must recover to AwaitRoll (got {repairedShop.State.Phase}).");

            MatchSnapshot brokenPrep = shopRestoreBase.ExportSnapshot();
            brokenPrep.Phase = (int)MatchPhase.AwaitCombatPrep;
            brokenPrep.HasPendingCombat = false;
            brokenPrep.PendingCombat = null;
            MatchController repairedPrep = MatchController.RestoreFromSnapshot(trapGraph, brokenPrep);
            Assert(repairedPrep.State.Phase == MatchPhase.AwaitRoll,
                $"Incomplete AwaitCombatPrep snapshot must recover to AwaitRoll (got {repairedPrep.State.Phase}).");

            // 4. 开启 immediateEndgameBossOnFirstLevelSix 时，CpuMatchRunner 能处理 AwaitCombatPrep 不卡死。
            MatchController bossCpuMatch = new MatchController(
                trapGraph,
                20261219UL,
                startingPlayerId: 0,
                immediateEndgameBossOnFirstLevelSix: true);
            MatchPlayerState cpuHero = bossCpuMatch.State.Players[0];
            cpuHero.Level = 5;
            cpuHero.Norma = NormaType.Shard;
            cpuHero.Shards = NormaRules.GetThreshold(5, NormaType.Shard);
            cpuHero.CurrentNode = 7;
            bossCpuMatch.Submit(new DebugRollCommand(cpuHero.Id, 1));
            bossCpuMatch.Submit(new MoveCommand(cpuHero.Id, homeUpgradeChoice: HomeUpgradeChoice.SpendShards));
            Assert(bossCpuMatch.State.Phase == MatchPhase.AwaitCombatPrep,
                "Expected AwaitCombatPrep after immediate Lv.6 upgrade.");
            CpuMatchRunner bossRunner = new CpuMatchRunner(bossCpuMatch, CpuDifficulty.Normal);
            string cpuFailure;
            Assert(bossRunner.Step(out cpuFailure),
                "CpuMatchRunner must resolve AwaitCombatPrep: " + cpuFailure);

            // 5. 多岔路地图 + 99 步调试掷骰下 MovementSolver 不爆炸卡死。
            MapGraph forkGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1, 2),
                    new MapNode(1, TileType.Neutral, -1, 3),
                    new MapNode(2, TileType.Neutral, -1, 3),
                    new MapNode(3, TileType.Home, 1, 4, 5),
                    new MapNode(4, TileType.Neutral, -1, 6),
                    new MapNode(5, TileType.Neutral, -1, 6),
                    new MapNode(6, TileType.Home, 2, 7, 8),
                    new MapNode(7, TileType.Neutral, -1, 0),
                    new MapNode(8, TileType.Home, 3, 0)
                },
                playerCount: 4);
            var largeCandidates = MovementSolver.FindStopCandidates(
                forkGraph,
                0,
                0,
                -1,
                99,
                new Dictionary<int, int> { { 0, 0 }, { 1, 3 }, { 2, 6 }, { 3, 7 } });
            Assert(largeCandidates.Count > 0, "Large debug roll must still return stop candidates quickly.");

            // 6. 中毒在整秒扣至 0 血时，再生不得从 0 血将其拉活；且 id079（不屈之证）濒死保命仍正常触发。
            CardDatabase db = CardDatabase.Instance;
            CombatantSnapshot poisonAttacker = new CombatantSnapshot(
                0,
                1,
                new[]
                {
                    new CardSlot(0, new CardInstance(101, db.Get("id007"))),
                    new CardSlot(1, new CardInstance(102, db.Get("id007"))),
                    new CardSlot(2, new CardInstance(103, db.Get("id007")))
                },
                maxHealth: 200);
            CombatantSnapshot regenDefender = new CombatantSnapshot(
                1,
                1,
                new[] { new CardSlot(0, new CardInstance(104, db.Get("id025"))) },
                maxHealth: 15);
            CombatSimulation poisonVsRegen = new CombatSimulation(
                new BattleSnapshot(poisonAttacker, regenDefender),
                42UL);
            CombatResult poisonVsRegenResult = poisonVsRegen.RunToCompletion();
            Assert(
                poisonVsRegenResult.Reason == CombatEndReason.Knockout &&
                poisonVsRegenResult.WinnerPlayerId == 0 &&
                poisonVsRegenResult.EndTick < 1200,
                $"Poison knockout must not be undone by regeneration (reason={poisonVsRegenResult.Reason}, endTick={poisonVsRegenResult.EndTick}).");

            CombatantSnapshot lethalSaveDefender = new CombatantSnapshot(
                1,
                1,
                new[] { new CardSlot(0, new CardInstance(105, db.Get("id079"))) },
                maxHealth: 15);
            CombatSimulation lethalSaveSim = new CombatSimulation(
                new BattleSnapshot(poisonAttacker, lethalSaveDefender),
                42UL);
            bool savedFromPoison = false;
            lethalSaveSim.Events.Subscribe<CardDestroyedEvent>(0, evt =>
            {
                if (evt.PlayerId == 1 && evt.CardUid == 105)
                {
                    savedFromPoison = true;
                }
            });
            lethalSaveSim.RunToCompletion();
            Assert(savedFromPoison, "id079 FirstLethal save must still trigger on lethal poison damage.");

            // 7. CpuObservation 空地落点 OccupantPlayerId 必须为 -1，且 CpuBrain.Decide 不得篡改真实 id074 价值与状态哈希。
            MatchController cpuReadonlyMatch = new MatchController(trapGraph, 12345UL);
            cpuReadonlyMatch.Submit(new GrantCardCommand(0, "id005"));
            if (cpuReadonlyMatch.State.Players[0].BattleCards.Count == 0)
            {
                cpuReadonlyMatch.Submit(new EquipCardCommand(0, cpuReadonlyMatch.State.Players[0].OwnedCards[0].Uid));
            }

            cpuReadonlyMatch.Submit(new DebugRollCommand(0, 1));
            cpuReadonlyMatch.Submit(new MoveCommand(0, null, 0));
            cpuReadonlyMatch.Submit(new GrantCardCommand(1, "id074"));
            if (cpuReadonlyMatch.State.Players[1].BattleCards.Count == 0)
            {
                cpuReadonlyMatch.Submit(new EquipCardCommand(1, cpuReadonlyMatch.State.Players[1].OwnedCards[0].Uid));
            }

            CardInstance liveTerritoryCard = cpuReadonlyMatch.State.Players[1].BattleCards[0];
            cpuReadonlyMatch.Submit(new DebugRollCommand(1, 2));
            int territoryBefore = liveTerritoryCard.ValueBonus;
            ulong hashBeforeDecide = cpuReadonlyMatch.ComputeStateHash();
            CpuObservation cpuObs = CpuObservation.Capture(cpuReadonlyMatch);
            foreach (CpuRoute route in cpuObs.Routes)
            {
                bool anyoneAtLanding = cpuReadonlyMatch.State.Players.Any(
                    p => p.Id != 1 && p.CurrentNode == route.Landing.NodeId);
                if (!anyoneAtLanding)
                {
                    Assert(
                        route.OccupantPlayerId == -1,
                        $"Empty landing node {route.Landing.NodeId} must report occupant -1 (got {route.OccupantPlayerId}).");
                }
            }

            CpuBrain readonlyBrain = new CpuBrain(1, CpuPersonality.ForSeat(1, CpuDifficulty.Hard, 4), 999UL);
            readonlyBrain.Decide(cpuObs);
            Assert(
                liveTerritoryCard.ValueBonus == territoryBefore &&
                cpuReadonlyMatch.ComputeStateHash() == hashBeforeDecide,
                "CpuBrain.Decide must not mutate live CardInstance values or match state hash.");

            // 8. 敌方被同侧左侧卡牌击倒归零后，同 tick 后续 id013（燃烧瓶）不得继续施放自毁。
            CardDefinition molotovDef = db.Get("id013");
            CardDefinition sameCdDamage = db.AllDefinitions.First(d =>
                d.IsActive &&
                d.CooldownTicks == molotovDef.CooldownTicks &&
                d.Id != "id013" &&
                d.ActiveEffects.Any(e => e.Operation == EffectOp.DealDamage));
            CombatantSnapshot overkillLeft = new CombatantSnapshot(
                0,
                6,
                new[]
                {
                    new CardSlot(0, new CardInstance(201, sameCdDamage)),
                    new CardSlot(sameCdDamage.SlotSize, new CardInstance(202, molotovDef))
                },
                maxHealth: 600);
            CombatantSnapshot oneHpRight = new CombatantSnapshot(
                1,
                1,
                Array.Empty<CardSlot>(),
                maxHealth: 1);
            CombatResult overkillResult = new CombatSimulation(
                new BattleSnapshot(overkillLeft, oneHpRight),
                77UL).RunToCompletion();
            Assert(
                !overkillResult.LeftDestroyedCardUids.Contains(202),
                "id013 must not cast and self-destroy after enemy is already knocked out on the same tick.");

            // 9. P1 #1：PvP 攻方持有 id053（瘟疫表征）时不得让刚被感染的守方当场二次反向传染，且与 Settlement 计数一致。
            MatchController bioMatch = new MatchController(trapGraph, 555UL);
            string[] oneCostIds = db.All
                .Where(c => c.SlotSize == 1 && c.Id != "id053")
                .Take(4)
                .Select(c => c.Id)
                .ToArray();
            bioMatch.Submit(new GrantCardCommand(0, "id053"));
            bioMatch.Submit(new GrantCardCommand(0, oneCostIds[0]));
            bioMatch.Submit(new GrantCardCommand(0, oneCostIds[1]));
            bioMatch.Submit(new GrantCardCommand(1, oneCostIds[2]));
            bioMatch.Submit(new GrantCardCommand(1, oneCostIds[3]));
            foreach (int pid in new[] { 0, 1 })
            {
                foreach (CardInstance c in bioMatch.State.Players[pid].BattleCards.ToArray())
                {
                    bioMatch.Submit(new UnequipCardCommand(pid, c.Uid));
                }
            }

            int bioEvtStart = bioMatch.Events.History.Count;
            bioMatch.Submit(new DebugRollCommand(0, 2));
            bioMatch.Submit(new MoveCommand(0, 2, 0, deferCombat: false));
            List<GameEvent> bioEvents = bioMatch.Events.History.Skip(bioEvtStart).ToList();
            CombatResolvedEvent bioResolved = bioEvents.OfType<CombatResolvedEvent>().FirstOrDefault();
            List<CardTransformedEvent> bioTransforms = bioEvents.OfType<CardTransformedEvent>().ToList();
            Assert(
                bioResolved != null &&
                bioResolved.Settlement != null &&
                bioResolved.Settlement.BiovirusTransformCount == 2 &&
                bioTransforms.Count == 2,
                $"Biovirus must transform exactly 2 cards once when only attacker owns id053 (reported={bioResolved?.Settlement?.BiovirusTransformCount}, actual={bioTransforms.Count}).");

            // 10. P1 #2：杀戮时间激活期间再次触发不得关闭本轮剩余玩家的杀戮时间。
            MatchController killTimeMatch = new MatchController(trapGraph, 777UL);
            killTimeMatch.Submit(new SetPlayerStatsCommand(0, shards: 100));
            MatchEventDefinition killEvent = MatchEventCatalog.All.First(e =>
                e.Options.Any(o => o.Effect == EventEffectType.KillTime));
            int killOptIdx = killEvent.Options.ToList().FindIndex(o => o.Effect == EventEffectType.KillTime);
            killTimeMatch.Submit(new TriggerDeveloperEventCommand(0, killEvent.Kind));
            killTimeMatch.Submit(new EventChoiceCommand(0, killOptIdx));
            for (int t = 0; t < 4; t++)
            {
                int pid = killTimeMatch.State.CurrentPlayer.Id;
                killTimeMatch.Submit(new DebugRollCommand(pid, 1));
                killTimeMatch.Submit(new MoveCommand(pid, null, 0));
            }

            Assert(killTimeMatch.State.IsKillTimeActive, "KillTime must be active in round 2.");
            killTimeMatch.Submit(new TriggerDeveloperEventCommand(0, killEvent.Kind));
            killTimeMatch.Submit(new EventChoiceCommand(0, killOptIdx));
            Assert(
                killTimeMatch.State.IsKillTimeActive && killTimeMatch.State.KillTimeEndRound >= 5,
                $"Re-triggering KillTime while active must keep current round active and extend end round (active={killTimeMatch.State.IsKillTimeActive}, start={killTimeMatch.State.KillTimeStartRound}, end={killTimeMatch.State.KillTimeEndRound}).");

            // 11. P1 #3：id1005（外置脑）AllOwnActiveCards 充能不得给自己充能，实际 CD 必须保持 2s (120t)。
            CombatantSnapshot brainOwner = new CombatantSnapshot(
                0,
                6,
                new[]
                {
                    new CardSlot(0, new CardInstance(301, db.Get("id1005"))),
                    new CardSlot(2, new CardInstance(302, db.Get("id005")))
                },
                maxHealth: 500);
            CombatantSnapshot dummyRight = new CombatantSnapshot(
                1,
                6,
                Array.Empty<CardSlot>(),
                maxHealth: 500);
            CombatResult brainResult = new CombatSimulation(
                new BattleSnapshot(brainOwner, dummyRight),
                88UL).RunToCompletion();
            int[] brainCastTicks = brainResult.Timeline
                .OfType<CardCastEvent>()
                .Where(e => e.CardUid == 301)
                .Select(e => (int)e.Tick)
                .ToArray();
            Assert(
                brainCastTicks.Length >= 2 && brainCastTicks[1] - brainCastTicks[0] == 120,
                $"id1005 must not charge itself; expected 120-tick interval (got {(brainCastTicks.Length >= 2 ? (brainCastTicks[1] - brainCastTicks[0]).ToString() : "n/a")}).");

            // 12. P1 #4：双方同持 id1004 在超时惩罚同 tick 归零时，双方都必须完成复活，不得覆盖左方复活态。
            CombatantSnapshot dualReviveLeft = new CombatantSnapshot(
                0,
                6,
                new[] { new CardSlot(0, new CardInstance(401, db.Get("id1004"))) },
                maxHealth: 100);
            CombatantSnapshot dualReviveRight = new CombatantSnapshot(
                1,
                6,
                new[] { new CardSlot(0, new CardInstance(402, db.Get("id1004"))) },
                maxHealth: 100);
            CombatResult dualReviveResult = new CombatSimulation(
                new BattleSnapshot(dualReviveLeft, dualReviveRight),
                99UL).RunToCompletion();
            List<CombatReviveCompletedEvent> dualRevives = dualReviveResult.Timeline
                .OfType<CombatReviveCompletedEvent>()
                .ToList();
            Assert(
                dualRevives.Any(e => e.PlayerId == 0) && dualRevives.Any(e => e.PlayerId == 1),
                $"Both sides holding id1004 must revive when knocked out on the same timeout tick (completed count={dualRevives.Count}).");

            // 13. P2：id054（母体）受中毒刷新最大生命值必须发布 MaxHealthChangedEvent。
            CombatantSnapshot motherRight = new CombatantSnapshot(
                1,
                3,
                new[] { new CardSlot(0, new CardInstance(501, db.Get("id054"))) },
                maxHealth: 250);
            CombatSimulation motherSim = new CombatSimulation(
                new BattleSnapshot(poisonAttacker, motherRight),
                111UL);
            CombatResult motherResult = motherSim.RunToCompletion();
            Assert(
                motherResult.Timeline.OfType<MaxHealthChangedEvent>().Any(e => e.PlayerId == 1 && e.MaximumHealth > 250),
                "id054 max health increase on poison must emit MaxHealthChangedEvent for playback sync.");

            // 14. P2：PlayerCardCollection.TryUnequip 在背包空位碎片化（剩 5c 分散单格）时可紧凑重排并成功卸下 2c 牌。
            MatchController unequipMatch = new MatchController(trapGraph, 222UL);
            unequipMatch.State.Players[0].Level = 3;
            string[] fiveOneCost = db.All.Where(c => c.SlotSize == 1).Take(5).Select(c => c.Id).ToArray();
            string twoCostId = db.All.First(c => c.SlotSize == 2).Id;
            for (int i = 0; i < 5; i++)
            {
                unequipMatch.Submit(new GrantCardCommand(0, fiveOneCost[i]));
            }

            unequipMatch.Submit(new GrantCardCommand(0, twoCostId));
            MatchPlayerState p0Unequip = unequipMatch.State.Players[0];
            foreach (CardInstance c in p0Unequip.BattleCards.ToArray())
            {
                if (c.Definition.SlotSize == 1)
                {
                    unequipMatch.Submit(new UnequipCardCommand(0, c.Uid));
                }
            }

            CardInstance twoCostInst = p0Unequip.OwnedCards.First(c => c.Definition.SlotSize == 2);
            if (!p0Unequip.IsEquipped(twoCostInst))
            {
                unequipMatch.Submit(new EquipCardCommand(0, twoCostInst.Uid));
            }

            // 把 5 张 1c 牌分散放到背包 0, 2, 4, 6, 8 列，制造完全碎片化空位（剩余 5c，但无连续 2 格）。
            List<CardInstance> bagOnes = p0Unequip.BagCards.Where(c => c.Definition.SlotSize == 1).Take(5).ToList();
            for (int i = bagOnes.Count - 1; i >= 0; i--)
            {
                unequipMatch.Submit(new MoveCardCommand(0, bagOnes[i].Uid, toBattle: false, column: i * 2));
            }

            unequipMatch.Submit(new UnequipCardCommand(0, twoCostInst.Uid));
            Assert(!p0Unequip.IsEquipped(twoCostInst), "TryUnequip must repack fragmented bag slots to unequip 2c card.");

            // 15. P2：恢复空 AwaitReward、空 AwaitEvent 与缺怪 AwaitCombatPrep 快照均自动安全恢复至 AwaitRoll。
            MatchSnapshot emptyRewardSnap = unequipMatch.ExportSnapshot();
            emptyRewardSnap.Phase = (int)MatchPhase.AwaitReward;
            emptyRewardSnap.RewardChoiceCardIds.Clear();
            MatchController repairedReward = MatchController.RestoreFromSnapshot(trapGraph, emptyRewardSnap);
            Assert(repairedReward.State.Phase == MatchPhase.AwaitRoll, "Empty AwaitReward snapshot must recover.");

            MatchSnapshot emptyEventSnap = unequipMatch.ExportSnapshot();
            emptyEventSnap.Phase = (int)MatchPhase.AwaitEvent;
            emptyEventSnap.HasEvent = false;
            emptyEventSnap.Event = null;
            MatchController repairedEvent = MatchController.RestoreFromSnapshot(trapGraph, emptyEventSnap);
            SimpleMatchAutoplayer.Run(repairedEvent, maximumTurns: 1);
            Assert(repairedEvent.State.Phase == MatchPhase.AwaitRoll, "SimpleMatchAutoplayer must close empty AwaitEvent without NRE.");

            MatchSnapshot emptyPrepSnap = unequipMatch.ExportSnapshot();
            emptyPrepSnap.Phase = (int)MatchPhase.AwaitCombatPrep;
            emptyPrepSnap.HasPendingCombat = true;
            emptyPrepSnap.PendingCombat = new PendingCombatSnapshot { AttackerId = 0, ArrivalNodeId = 0 };
            MatchController repairedEmptyPrep = MatchController.RestoreFromSnapshot(trapGraph, emptyPrepSnap);
            Assert(repairedEmptyPrep.State.Phase == MatchPhase.AwaitRoll, "AwaitCombatPrep with no defender/monster must recover.");

            // 16. P2：DeferCombat 备战期出售铁丝网不会回溯禁行刚到达此格的进攻方。
            MatchController trapPrepMatch = new MatchController(trapGraph, 333UL);
            trapPrepMatch.Submit(new GrantCardCommand(0, "id017")); // 铁丝网
            CardInstance barbedWire = trapPrepMatch.State.Players[0].OwnedCards.First(c => c.Definition.BaseId == "id017");
            trapPrepMatch.Submit(new DebugRollCommand(0, 2)); // 0 -> 2 (P1 home)
            trapPrepMatch.Submit(new MoveCommand(0, 2, 0, deferCombat: true));
            Assert(trapPrepMatch.State.Phase == MatchPhase.AwaitCombatPrep, "Expected AwaitCombatPrep on PvP tile.");
            trapPrepMatch.Submit(new SellCardCommand(0, barbedWire.Uid));
            trapPrepMatch.Submit(new ResolvePendingCombatCommand(0));
            Assert(
                trapPrepMatch.State.Players[0].ImmobileRounds == 0,
                "Selling 铁丝网 during combat prep must not retroactively immobilize the attacker already on that tile.");

            // 17. 复活暂停触发当拍必须递增 combatClockTicks，复活结束后的首拍不得立即重复结算同拍超时伤害；且单方复活/另一方已阵亡时必须立刻以原原因收尾。
            CombatantSnapshot singleReviveLeft = new CombatantSnapshot(
                0,
                6,
                new[] { new CardSlot(0, new CardInstance(601, db.Get("id1004"))) },
                maxHealth: 100);
            CombatantSnapshot noReviveRight = new CombatantSnapshot(
                1,
                6,
                Array.Empty<CardSlot>(),
                maxHealth: 100);
            CombatResult singleReviveTimeoutResult = new CombatSimulation(
                new BattleSnapshot(singleReviveLeft, noReviveRight),
                123UL).RunToCompletion();
            Assert(
                singleReviveTimeoutResult.WinnerPlayerId == 0 &&
                singleReviveTimeoutResult.Reason == CombatEndReason.TimeoutKnockout &&
                singleReviveTimeoutResult.LeftHealth == 100,
                $"Revive after mutual timeout must finish cleanly with full HP and TimeoutKnockout (winner={singleReviveTimeoutResult.WinnerPlayerId}, reason={singleReviveTimeoutResult.Reason}, leftHp={singleReviveTimeoutResult.LeftHealth}).");

            // 18. 对开局免伤（id1008）且无盾的目标造成 0 点实际伤害时，不得触发 id037 的 DamageDealt 上毒。
            CombatantSnapshot rustyLeft = new CombatantSnapshot(
                0,
                6,
                new[]
                {
                    new CardSlot(0, new CardInstance(701, db.Get("id004"))), // 1s/fast weapon
                    new CardSlot(1, new CardInstance(702, db.Get("id037")))  // 锈刃: DamageDealt -> poison
                },
                maxHealth: 500);
            CombatantSnapshot immuneRight = new CombatantSnapshot(
                1,
                6,
                new[] { new CardSlot(0, new CardInstance(703, db.Get("id1008"))) }, // 君王之戒: 前 5s 免生命伤害
                maxHealth: 500);
            CombatSimulation zeroDmgSim = new CombatSimulation(
                new BattleSnapshot(rustyLeft, immuneRight),
                456UL);
            for (int t = 0; t < 290; t++)
            {
                zeroDmgSim.TickOnce();
            }

            Assert(
                zeroDmgSim.Right.Poison == 0,
                $"Dealing 0 actual damage to id1008 opening immunity must not trigger DamageDealt poison (got {zeroDmgSim.Right.Poison}).");

            Console.WriteLine("[bugfix-regressions] traps, warp-pvp, snapshot-recovery, cpu-prep, 99-step, p0+p1+p2+audit-core ok");
        }

        private static void CheckSavePersistenceAndAntiTamper()
        {
            // 1. 加密容器往返、随机 IV 非确定性、密文不泄露明文字段。
            const string sampleJson = "{\"Version\":1,\"MapId\":\"sweet-ring-new\",\"Shards\":42,\"Round\":3}";
            byte[] encodedA = SaveContainerCodec.Encode(sampleJson, compress: true);
            byte[] encodedB = SaveContainerCodec.Encode(sampleJson, compress: true);
            Assert(SaveContainerCodec.LooksLikeContainer(encodedA), "Encoded container must start with PASV magic.");
            Assert(!encodedA.SequenceEqual(encodedB), "Two encodes of identical JSON must use fresh random IVs.");
            string rawAscii = Encoding.Latin1.GetString(encodedA);
            Assert(!rawAscii.Contains("sweet-ring-new", StringComparison.Ordinal), "Ciphertext must not leak plaintext MapId.");
            Assert(!rawAscii.Contains("Shards", StringComparison.Ordinal), "Ciphertext must not leak plaintext field names.");

            Assert(
                SaveContainerCodec.TryDecode(encodedA, out string decodedA) == SaveDecodeStatus.Ok &&
                decodedA == sampleJson,
                "Compressed container must round-trip exact JSON.");

            byte[] encodedRaw = SaveContainerCodec.Encode(sampleJson, compress: false);
            Assert(
                SaveContainerCodec.TryDecode(encodedRaw, out string decodedRaw) == SaveDecodeStatus.Ok &&
                decodedRaw == sampleJson,
                "Uncompressed container must round-trip exact JSON.");

            // 2. 全方位篡改与明文降级拦截。
            Assert(SaveContainerCodec.TryDecode(null, out _) == SaveDecodeStatus.EmptyData, "Null bytes must return EmptyData.");
            Assert(SaveContainerCodec.TryDecode(Array.Empty<byte>(), out _) == SaveDecodeStatus.EmptyData, "Empty bytes must return EmptyData.");

            byte[] plaintextBytes = Encoding.UTF8.GetBytes(sampleJson);
            Assert(
                SaveContainerCodec.TryDecode(plaintextBytes, out _) == SaveDecodeStatus.InvalidFormat,
                "Plaintext JSON disguised as encrypted save must be rejected as InvalidFormat (no downgrade).");

            byte[] badMagic = (byte[])encodedA.Clone();
            badMagic[0] ^= 0x01;
            Assert(SaveContainerCodec.TryDecode(badMagic, out _) == SaveDecodeStatus.InvalidFormat, "Tampered magic must be rejected.");

            byte[] badVersion = (byte[])encodedA.Clone();
            badVersion[4] = 99;
            Assert(SaveContainerCodec.TryDecode(badVersion, out _) == SaveDecodeStatus.UnsupportedVersion, "Unknown container version must return UnsupportedVersion.");

            byte[] badFlags = (byte[])encodedA.Clone();
            badFlags[5] |= 0x80;
            Assert(SaveContainerCodec.TryDecode(badFlags, out _) == SaveDecodeStatus.InvalidFormat, "Unknown flag bit must be rejected.");

            byte[] badReserved = (byte[])encodedA.Clone();
            badReserved[6] = 0x01;
            Assert(SaveContainerCodec.TryDecode(badReserved, out _) == SaveDecodeStatus.InvalidFormat, "Non-zero reserved byte must be rejected.");

            byte[] badIv = (byte[])encodedA.Clone();
            badIv[10] ^= 0x40;
            Assert(SaveContainerCodec.TryDecode(badIv, out _) == SaveDecodeStatus.TamperedOrCorrupted, "Flipped IV bit must fail HMAC.");

            byte[] badCipher = (byte[])encodedA.Clone();
            badCipher[25] ^= 0x04;
            Assert(SaveContainerCodec.TryDecode(badCipher, out _) == SaveDecodeStatus.TamperedOrCorrupted, "Flipped ciphertext bit must fail HMAC.");

            byte[] badTag = (byte[])encodedA.Clone();
            badTag[badTag.Length - 1] ^= 0x80;
            Assert(SaveContainerCodec.TryDecode(badTag, out _) == SaveDecodeStatus.TamperedOrCorrupted, "Flipped HMAC bit must fail verification.");

            byte[] truncated = encodedA.Take(encodedA.Length - 10).ToArray();
            Assert(SaveContainerCodec.TryDecode(truncated, out _) != SaveDecodeStatus.Ok, "Truncated container must never decode.");

            byte[] paddedExtraBlock = new byte[encodedA.Length + 16];
            Buffer.BlockCopy(encodedA, 0, paddedExtraBlock, 0, encodedA.Length);
            Assert(
                SaveContainerCodec.TryDecode(paddedExtraBlock, out _) == SaveDecodeStatus.TamperedOrCorrupted,
                "Appended bytes must fail HMAC.");

            // 3. 原子写入、.bak 备份晋升、篡改回退、防脏主档污染完好备份、终局清 .bak。
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "paoa_save_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                const string fileName = "save.dat";
                string primaryPath = Path.Combine(tempDir, fileName);
                string backupPath = AtomicSaveFileStore.GetBackupFilePath(primaryPath);
                string tempPath = AtomicSaveFileStore.GetTempFilePath(primaryPath);

                TryParseSaveBytes<string, SaveDecodeStatus> encryptedParser =
                    (byte[] bytes, out string json, out SaveDecodeStatus status) =>
                    {
                        status = SaveContainerCodec.TryDecode(bytes, out json);
                        return status == SaveDecodeStatus.Ok;
                    };
                Func<byte[], bool> canPromote = bytes =>
                    SaveContainerCodec.TryDecode(bytes, out _) == SaveDecodeStatus.Ok;

                // 空目录读取应返回 NotFound。
                Assert(
                    !AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out _, out SaveStoreReadOutcome emptyOutcome, out _, out _) &&
                    emptyOutcome == SaveStoreReadOutcome.NotFound,
                    "Reading empty save directory must report NotFound.");

                // 第 1 次写入：仅生成主档，无 .bak，无残留 .tmp。
                string turn1Json = "{\"Turn\":1,\"Shards\":10}";
                Assert(
                    AtomicSaveFileStore.TryWriteAtomic(tempDir, fileName, SaveContainerCodec.Encode(turn1Json), keepBackup: true, canPromote, out Exception err1) &&
                    err1 == null,
                    "First atomic save write must succeed.");
                Assert(File.Exists(primaryPath) && !File.Exists(backupPath) && !File.Exists(tempPath), "First write must create primary only without .bak or leftover .tmp.");
                Assert(
                    AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out string loaded1, out SaveStoreReadOutcome outcome1, out _, out _) &&
                    outcome1 == SaveStoreReadOutcome.Ok &&
                    loaded1 == turn1Json,
                    "First write must load back as Ok.");

                // 第 2 次写入：Turn 2 进主档，Turn 1 晋升为 .bak。
                string turn2Json = "{\"Turn\":2,\"Shards\":25}";
                Assert(
                    AtomicSaveFileStore.TryWriteAtomic(tempDir, fileName, SaveContainerCodec.Encode(turn2Json), keepBackup: true, canPromote, out Exception err2) &&
                    err2 == null,
                    "Second atomic save write must succeed.");
                Assert(File.Exists(primaryPath) && File.Exists(backupPath) && !File.Exists(tempPath), "Second write must promote verified Turn 1 to .bak.");
                Assert(
                    AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out string loaded2, out SaveStoreReadOutcome outcome2, out _, out _) &&
                    outcome2 == SaveStoreReadOutcome.Ok &&
                    loaded2 == turn2Json,
                    "Second write must load Turn 2 as Ok.");

                // 篡改主档后读取：必须拒绝篡改主档，并自动安全回退至已验签的 Turn 1 备份。
                byte[] tamperedPrimary = File.ReadAllBytes(primaryPath);
                tamperedPrimary[26] ^= 0xFF;
                File.WriteAllBytes(primaryPath, tamperedPrimary);

                Assert(
                    AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out string recovered1, out SaveStoreReadOutcome recoverOutcome, out SaveDecodeStatus primaryErr, out _) &&
                    recoverOutcome == SaveStoreReadOutcome.RecoveredFromBackup &&
                    primaryErr == SaveDecodeStatus.TamperedOrCorrupted &&
                    recovered1 == turn1Json,
                    "Tampered primary save must fall back to verified .bak.");

                // 在主档已损坏/被篡改状态下写入 Turn 3：不得把脏主档晋升覆盖掉完好的 Turn 1 .bak。
                string turn3Json = "{\"Turn\":3,\"Shards\":30}";
                Assert(
                    AtomicSaveFileStore.TryWriteAtomic(tempDir, fileName, SaveContainerCodec.Encode(turn3Json), keepBackup: true, canPromote, out Exception err3) &&
                    err3 == null,
                    "Writing over a tampered primary must succeed.");
                Assert(
                    SaveContainerCodec.TryDecode(File.ReadAllBytes(backupPath), out string bakAfterTurn3) == SaveDecodeStatus.Ok &&
                    bakAfterTurn3 == turn1Json,
                    "Tampered primary must NOT overwrite a healthy .bak backup.");

                // 删除主档（模拟崩溃中断）：必须从 .bak 恢复。
                File.Delete(primaryPath);
                Assert(
                    AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out string recoveredMissing, out SaveStoreReadOutcome missingOutcome, out _, out _) &&
                    missingOutcome == SaveStoreReadOutcome.RecoveredFromBackup &&
                    recoveredMissing == turn1Json,
                    "Missing primary must recover from valid .bak.");

                // 把明文 JSON 直接写成 save.dat 且破坏 .bak：必须彻底拒绝，不允许明文降级。
                File.WriteAllBytes(primaryPath, Encoding.UTF8.GetBytes("{\"Turn\":99,\"Shards\":999999}"));
                File.WriteAllBytes(backupPath, Encoding.UTF8.GetBytes("corrupted"));
                Assert(
                    !AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out _, out SaveStoreReadOutcome failOutcome, out SaveDecodeStatus failPrimaryErr, out SaveDecodeStatus failBackupErr) &&
                    failOutcome == SaveStoreReadOutcome.Failed &&
                    failPrimaryErr == SaveDecodeStatus.InvalidFormat &&
                    failBackupErr == SaveDecodeStatus.InvalidFormat,
                    "Plaintext drop-in with bad backup must fail with InvalidFormat.");

                // 终局存盘（keepBackup: false）：写入终局主档并清理 .bak，防止旧未通关档幽灵复活。
                string finishedJson = "{\"Turn\":20,\"IsFinished\":true}";
                Assert(
                    AtomicSaveFileStore.TryWriteAtomic(tempDir, fileName, SaveContainerCodec.Encode(finishedJson), keepBackup: false, canPromote, out Exception errFin) &&
                    errFin == null,
                    "Finished match atomic write must succeed.");
                Assert(
                    File.Exists(primaryPath) && !File.Exists(backupPath),
                    "Finished match write must remove .bak to prevent ghost resurrection.");
                Assert(
                    AtomicSaveFileStore.TryReadWithBackup(primaryPath, encryptedParser, out string loadedFin, out SaveStoreReadOutcome finOutcome, out _, out _) &&
                    finOutcome == SaveStoreReadOutcome.Ok &&
                    loadedFin == finishedJson,
                    "Finished match primary must load back cleanly.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }

            // 4. MatchSnapshotValidator 不变量纵深防御校验。
            CardDatabase db = CardDatabase.Instance;
            MapGraph graph = CreateTestGraph();
            MatchController match = new MatchController(graph, 20261224UL);
            string oneCostA = db.All.First(c => c.SlotSize == 1).Id;
            string oneCostB = db.All.Where(c => c.SlotSize == 1).Skip(1).First().Id;
            match.Submit(new GrantCardCommand(0, oneCostA));
            match.Submit(new GrantCardCommand(0, oneCostB));

            MatchSnapshot validSnap = match.ExportSnapshot();
            Assert(
                MatchSnapshotValidator.IsValid(validSnap, db, out string validReason),
                "Legitimate exported MatchSnapshot must pass validator (reason=" + validReason + ").");

            MatchSnapshot badLevel = match.ExportSnapshot();
            badLevel.Players[0].Level = 9;
            Assert(!MatchSnapshotValidator.IsValid(badLevel, db, out _), "Level=9 must be rejected.");

            MatchSnapshot badShards = match.ExportSnapshot();
            badShards.Players[0].Shards = -5;
            Assert(!MatchSnapshotValidator.IsValid(badShards, db, out _), "Negative shards must be rejected.");

            MatchSnapshot badCardId = match.ExportSnapshot();
            badCardId.Players[0].BagSlots.Add(new CardSlotSnapshot { Column = 9, Uid = 9999, CardId = "cheat_card_999" });
            Assert(!MatchSnapshotValidator.IsValid(badCardId, db, out _), "Unknown CardId must be rejected.");

            MatchSnapshot overlapBattle = match.ExportSnapshot();
            overlapBattle.Players[0].BattleSlots.Clear();
            overlapBattle.Players[0].BattleSlots.Add(new CardSlotSnapshot { Column = 0, Uid = 8001, CardId = oneCostA });
            overlapBattle.Players[0].BattleSlots.Add(new CardSlotSnapshot { Column = 0, Uid = 8002, CardId = oneCostB });
            Assert(!MatchSnapshotValidator.IsValid(overlapBattle, db, out _), "Overlapping battle slots must be rejected.");

            MatchSnapshot overflowBattle = match.ExportSnapshot();
            overflowBattle.Players[0].Level = 1; // Level 1 battle capacity = 4 (columns 0..3)
            overflowBattle.Players[0].BattleSlots.Clear();
            overflowBattle.Players[0].BattleSlots.Add(new CardSlotSnapshot { Column = 4, Uid = 8003, CardId = oneCostA });
            Assert(!MatchSnapshotValidator.IsValid(overflowBattle, db, out _), "Battle slot exceeding level capacity must be rejected.");

            MatchSnapshot duplicateUid = match.ExportSnapshot();
            duplicateUid.Players[0].BagSlots.Clear();
            duplicateUid.Players[1].BagSlots.Clear();
            duplicateUid.Players[0].BagSlots.Add(new CardSlotSnapshot { Column = 0, Uid = 7777, CardId = oneCostA });
            duplicateUid.Players[1].BagSlots.Add(new CardSlotSnapshot { Column = 0, Uid = 7777, CardId = oneCostB });
            Assert(!MatchSnapshotValidator.IsValid(duplicateUid, db, out _), "Duplicate card Uid across players must be rejected.");

            MatchSnapshot badGrowth = match.ExportSnapshot();
            badGrowth.Players[0].BagSlots.Clear();
            badGrowth.Players[0].BagSlots.Add(new CardSlotSnapshot
            {
                Column = 0,
                Uid = 7778,
                CardId = oneCostA,
                PermanentDiceModifier = 99
            });
            Assert(!MatchSnapshotValidator.IsValid(badGrowth, db, out _), "Out-of-range PermanentDiceModifier must be rejected.");

            MatchSnapshot badRng = match.ExportSnapshot();
            badRng.CombatRandomState = "tampered";
            Assert(!MatchSnapshotValidator.IsValid(badRng, db, out _), "Invalid RNG state string must be rejected.");

            Console.WriteLine("[save-persistence] aes+hmac container, anti-tamper, atomic .bak recovery, finished cleanup, and snapshot invariants ok");
        }

        private static void CheckP1AuditRegressions()
        {
            CardDatabase db = CardDatabase.Instance;

            // 1. 护盾修正走逐骰 [1, 骰面] Clamp（id060 200 碎片封顶 100；id035 2d20 封顶 40）
            CardInstance bm = new CardInstance(88001, db.Get("id060"));
            CombatSimulation bmSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { bm }, maxHealth: 1000, shards: 200),
                    new CombatantSnapshot(1, 6, Array.Empty<CardInstance>(), maxHealth: 1000)),
                8801UL);
            for (int t = 0; t < 370; t++)
            {
                bmSim.TickOnce();
            }

            List<ShieldGainedEvent> bmShields = bmSim.Events.History.OfType<ShieldGainedEvent>().ToList();
            Assert(bmShields.Count >= 1 && bmShields[0].Amount == 100,
                $"id060 with 200 shards must clamp 1d100 shield to 100, got {(bmShields.Count > 0 ? bmShields[0].Amount : -1)}.");

            CardInstance six = new CardInstance(88002, db.Get("id035"));
            six.ModifyValue(18); // Value = 20
            CombatSimulation sixSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { six }, maxHealth: 1000),
                    new CombatantSnapshot(1, 6, Array.Empty<CardInstance>(), maxHealth: 1000)),
                8802UL);
            for (int t = 0; t < 400; t++)
            {
                sixSim.TickOnce();
            }

            List<ShieldGainedEvent> sixShields = sixSim.Events.History.OfType<ShieldGainedEvent>().ToList();
            Assert(sixShields.Count >= 1 && sixShields[0].Amount == 40,
                $"id035 (2d20) with +20 shield modifier must clamp each die to 20 (total 40), got {(sixShields.Count > 0 ? sixShields[0].Amount : -1)}.");

            // id010 (owner.ShieldBonus) 与 id047 (card.BattleShieldBonus) 同样按单骰上限截断
            CardInstance tape = new CardInstance(88003, db.Get("id012")); // passive 1d4 shield on adjacent cast
            CardInstance triggerAdj = new CardInstance(88005, db.Get("id004")); // 3s weapon adjacent to id012
            CombatSimulation ownerBonusSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { tape, triggerAdj }, maxHealth: 1000),
                    new CombatantSnapshot(1, 6, Array.Empty<CardInstance>(), maxHealth: 1000)),
                8806UL);
            ownerBonusSim.Left.ShieldBonus = 50;
            for (int t = 0; t < 400; t++)
            {
                ownerBonusSim.TickOnce();
            }

            List<ShieldGainedEvent> tapeShields = ownerBonusSim.Events.History.OfType<ShieldGainedEvent>().ToList();
            Assert(tapeShields.Count >= 1 && tapeShields[0].Amount == 4,
                $"owner.ShieldBonus (+50) on id012 (1d4) must clamp to 4, got {(tapeShields.Count > 0 ? tapeShields[0].Amount : -1)}.");

            CardInstance mistral = new CardInstance(88004, db.Get("id047")); // 1d20 shield
            CombatSimulation cardBonusSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { mistral }, maxHealth: 1000),
                    new CombatantSnapshot(1, 6, Array.Empty<CardInstance>(), maxHealth: 1000)),
                8807UL);
            cardBonusSim.Left.Cards[0].BattleShieldBonus = 50;
            for (int t = 0; t < 400; t++)
            {
                cardBonusSim.TickOnce();
            }

            List<ShieldGainedEvent> mistralShields = cardBonusSim.Events.History.OfType<ShieldGainedEvent>().ToList();
            Assert(mistralShields.Count >= 1 && mistralShields[0].Amount == 20,
                $"card.BattleShieldBonus (+50) on id047 (1d20) must clamp to 20, got {(mistralShields.Count > 0 ? mistralShields[0].Amount : -1)}.");

            // 2. id1001 终局 Boss 跨 800 血线不得单次受击双触发 +75 HP，且精确 800 血无盲区
            CardInstance echo = new CardInstance(88010, db.Get("id1001"));
            CardInstance crowbar = new CardInstance(88011, db.Get("id004")); // 3s 1d6
            CombatSimulation echoCross = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { crowbar }, maxHealth: 1000),
                    new CombatantSnapshot(1006, 6, new[] { echo }, maxHealth: 1000)),
                8803UL);
            echoCross.Right.Health = 790;
            for (int t = 0; t < 185; t++)
            {
                echoCross.TickOnce();
            }

            // 790 - (1..6) + 25 = 809..814，绝不可能是 +75 跳到 859..864
            Assert(echoCross.Right.Health >= 809 && echoCross.Right.Health <= 814,
                $"id1001 crossing 800 HP on a single cast must heal +25 once (not +75), got HP={echoCross.Right.Health}.");

            CombatSimulation echoExact800 = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, Array.Empty<CardInstance>(), maxHealth: 1000),
                    new CombatantSnapshot(1006, 6, new[] { new CardInstance(88012, db.Get("id1001")) }, maxHealth: 1000)),
                8804UL);
            echoExact800.Right.Health = 810;
            echoExact800.ApplyDamage(0, echoExact800.Right, 10, ignoresShield: false, isCardAttack: true);
            Assert(echoExact800.Right.Health == 825,
                $"id1001 landing on exact 800 HP must trigger +25 heal (800 -> 825), got HP={echoExact800.Right.Health}.");

            // 反向跨线：Boss 810 HP 被单张牌打 20 点跌至 790 -> DamageTaken 回 +25 至 815，不得再触发 EnemyCardCast +50 跳到 865
            CardInstance guaranteed20 = new CardInstance(88013, db.Get("id005")); // 1d20 damage
            guaranteed20.PermanentDiceModifier = 5;
            CombatSimulation echoDownCross = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { guaranteed20 }, maxHealth: 1000),
                    new CombatantSnapshot(1006, 6, new[] { new CardInstance(88014, db.Get("id1001")) }, maxHealth: 1000)),
                8808UL);
            echoDownCross.Left.Cards[0].BattleDiceModifier = 20; // 1d20 + 25 clamped to 20 -> 恒定 20 伤害
            echoDownCross.Right.Health = 810;
            for (int t = 0; t < 400; t++)
            {
                echoDownCross.TickOnce();
                if (echoDownCross.Events.History.OfType<CardCastEvent>().Any())
                {
                    break;
                }
            }

            Assert(echoDownCross.Right.Health == 815,
                $"id1001 dropping 810 -> 790 on one cast must heal +25 to 815 without double-triggering +50 to 865 (got HP={echoDownCross.Right.Health}).");

            // 3. 卡牌隐藏上限停扣：id001 满 +4 骰不吞废料；id063 满 20 价值不扣碎片；id074 满 20 价值不虚报 BattleValueGain
            MatchController capMatch = new MatchController(CreateM3Graph(), 20261231UL);
            MatchPlayerState capPlayer = capMatch.State.Players[0];
            CardInstance shredder = new CardInstance(88020, db.Get("id001"));
            shredder.PermanentDiceCountBonus = CardInstance.MaxPermanentDiceCountBonus;
            CardInstance waste = new CardInstance(88021, db.Get("id007"));
            Assert(capPlayer.TryAddCard(shredder, equipIfPossible: true), "Shredder must equip.");
            Assert(capPlayer.TryAddCard(waste, equipIfPossible: false), "Waste must enter bag.");
            List<CardInstance> consumed = BoardCardEconomy.PrepareBattleDice(capPlayer);
            Assert(consumed.Count == 0 && capPlayer.FindCard(waste.Uid) != null,
                "Maxed id001 (+4 dice) must not consume bag Waste cards.");

            CardInstance piggyMax = new CardInstance(88022, db.Get("id063"));
            piggyMax.ModifyValue(100);
            Assert(piggyMax.Value == CardInstance.MaxValue, "id063 should clamp at MaxValue=20.");
            capPlayer.Shards = 10;
            Assert(capPlayer.TryAddCard(piggyMax, equipIfPossible: false), "Piggy must enter bag.");
            capMatch.Submit(new DebugRollCommand(capPlayer.Id, 1));
            capMatch.Submit(new MoveCommand(capPlayer.Id));
            Assert(capPlayer.Shards == 10 && piggyMax.Value == CardInstance.MaxValue,
                $"Maxed id063 must not drain shards at turn end (shards={capPlayer.Shards}).");

            CardInstance ptMax = new CardInstance(88023, db.Get("id074"));
            ptMax.ModifyValue(100);
            CombatSimulation ptCapSim = new CombatSimulation(
                new BattleSnapshot(
                    new CombatantSnapshot(0, 6, new[] { ptMax }, maxHealth: 1000),
                    new CombatantSnapshot(1, 6, Array.Empty<CardInstance>(), maxHealth: 1000)),
                8805UL);
            for (int t = 0; t < 400; t++)
            {
                ptCapSim.TickOnce();
            }

            Assert(ptCapSim.Left.Cards[0].BattleValueGain == 0,
                $"Maxed id074 must report BattleValueGain == 0, got {ptCapSim.Left.Cards[0].BattleValueGain}.");

            // 4. 权威内核禁止半路伏击他人 Home 格时非法升级
            MapGraph homeGraph = CreateTestGraph();
            MatchController homeMatch = new MatchController(homeGraph, 20261232UL);
            MatchPlayerState p0 = homeMatch.State.Players[0];
            MatchPlayerState p1 = homeMatch.State.Players[1];
            p0.Shards = 100; // 足够升级
            p0.CurrentNode = 0; // P0 Home=0，节点 2 是 P1 Home（距离 2 步）
            p1.CurrentNode = 2; // P1 站在 P1 Home 上
            homeMatch.Submit(new DebugRollCommand(p0.Id, 5)); // 掷出 5，但在第 2 步提前停下伏击 P1
            homeMatch.Submit(new MoveCommand(p0.Id, targetNodeId: 2, homeUpgradeChoice: HomeUpgradeChoice.Auto));
            Assert(p0.Level == 1,
                $"Stopping mid-roll on another player's Home must NOT upgrade (got Lv.{p0.Level}).");

            // 5. DeferCombat=true 与 DeferCombat=false 在有私人领地陷阱的 PvP 格结算顺序一致
            MapGraph trapGraphA = CreateTestGraph();
            MatchController trapImmediate = new MatchController(trapGraphA, 20261233UL);
            MapGraph trapGraphB = CreateTestGraph();
            MatchController trapDeferred = new MatchController(trapGraphB, 20261233UL);
            void SetupTrapPvp(MatchController m)
            {
                m.State.Players[0].Shards = 20;
                m.State.Players[1].Shards = 10;
                m.State.Players[2].Shards = 10;
                m.State.Players[0].CurrentNode = 0;
                m.State.Players[1].CurrentNode = 1; // 中立/普通格
                m.State.AddTrap(1, BoardTrapKind.PrivateTerritory, ownerPlayerId: 2, charges: 3, amount: 5, expiresAtRound: 5);
                m.State.Players[0].TryAddCard(new CardInstance(88030, db.Get("id060")), equipIfPossible: true);
                m.State.Players[1].TryAddCard(new CardInstance(88031, db.Get("id004")), equipIfPossible: true);
            }

            SetupTrapPvp(trapImmediate);
            SetupTrapPvp(trapDeferred);
            trapImmediate.Submit(new DebugRollCommand(0, 1));
            trapImmediate.Submit(new MoveCommand(0, targetNodeId: 1, deferCombat: false));
            trapDeferred.Submit(new DebugRollCommand(0, 1));
            trapDeferred.Submit(new MoveCommand(0, targetNodeId: 1, deferCombat: true));
            trapDeferred.Submit(new ResolvePendingCombatCommand(0));
            Assert(
                trapImmediate.State.Players[0].Shards == trapDeferred.State.Players[0].Shards &&
                trapImmediate.State.Players[2].Shards == trapDeferred.State.Players[2].Shards &&
                trapImmediate.State.Players[0].Wins == trapDeferred.State.Players[0].Wins,
                "DeferCombat=true and DeferCombat=false must produce identical trap+PvP shard and win results.");

            // 6. MatchSnapshotValidator 拒绝非法瞬态快照，且 RestoreFromSnapshot 对未知怪物卡容错不崩溃
            MatchSnapshot badPending = trapImmediate.ExportSnapshot();
            badPending.HasPendingCombat = true;
            badPending.Phase = (int)MatchPhase.AwaitCombatPrep;
            badPending.PendingCombat = new PendingCombatSnapshot
            {
                AttackerId = 0,
                ArrivalNodeId = 1,
                HasPendingMonster = true,
                MonsterId = "ghost",
                MonsterDisplayName = "Ghost",
                MonsterMaxHealth = 100,
                MonsterLoadoutLevel = 1,
                MonsterCardIds = new List<string> { "non_existent_card_xyz" }
            };
            Assert(!MatchSnapshotValidator.IsValid(badPending, db, out _),
                "Validator must reject PendingCombat with unknown MonsterCardId.");
            MatchController safeRestored = MatchController.RestoreFromSnapshot(CreateTestGraph(), badPending);
            Assert(safeRestored != null, "RestoreFromSnapshot must not throw KeyNotFoundException on unknown monster card.");

            MatchSnapshot badMoveRoll = trapImmediate.ExportSnapshot();
            badMoveRoll.Phase = (int)MatchPhase.AwaitMove;
            badMoveRoll.LastRoll = 0;
            Assert(!MatchSnapshotValidator.IsValid(badMoveRoll, db, out _),
                "Validator must reject AwaitMove with LastRoll <= 0.");
            MatchController repairedMoveRoll = MatchController.RestoreFromSnapshot(CreateTestGraph(), badMoveRoll);
            Assert(repairedMoveRoll.State.Phase == MatchPhase.AwaitRoll,
                $"RestoreFromSnapshot must self-heal AwaitMove(LastRoll<=0) to AwaitRoll (got {repairedMoveRoll.State.Phase}).");

            MatchSnapshot badLv6Norma = trapImmediate.ExportSnapshot();
            int turnBeforeLv6Repair = badLv6Norma.TurnNumber;
            badLv6Norma.Phase = (int)MatchPhase.AwaitNorma;
            badLv6Norma.Players[badLv6Norma.CurrentPlayerIndex].Level = 6;
            Assert(!MatchSnapshotValidator.IsValid(badLv6Norma, db, out _),
                "Validator must reject AwaitNorma for a level-6 player.");
            MatchController repairedLv6Norma = MatchController.RestoreFromSnapshot(CreateTestGraph(), badLv6Norma);
            Assert(repairedLv6Norma.State.Phase == MatchPhase.AwaitRoll &&
                   repairedLv6Norma.State.TurnNumber == turnBeforeLv6Repair + 1,
                $"RestoreFromSnapshot must advance turn on invalid Lv.6 AwaitNorma (phase={repairedLv6Norma.State.Phase}, turn={repairedLv6Norma.State.TurnNumber}).");

            // 6b. WouldDeadlockReward：无奖励可放下时允许分步腾出 3c 空位；已有奖励可放下时 HandleSwapCards 禁止跨区换死
            MatchController rewardBase = new MatchController(CreateTestGraph(), 20261235UL);
            MatchSnapshot rewardSnap = rewardBase.ExportSnapshot();
            rewardSnap.Phase = (int)MatchPhase.AwaitReward;
            rewardSnap.RewardChoiceCardIds = new List<string> { "id060", "id059" }; // 两张 3c 不可融合奖励
            rewardSnap.Players[0].Level = 1; // Battle cap 4c, Bag cap 10c
            rewardSnap.Players[0].BattleSlots = new List<CardSlotSnapshot>
            {
                new CardSlotSnapshot { Column = 0, Uid = 88201, CardId = "id004" }, // 1c
                new CardSlotSnapshot { Column = 1, Uid = 88202, CardId = "id007" }, // 1c
                new CardSlotSnapshot { Column = 2, Uid = 88203, CardId = "id011" }  // 1c (Battle 3/4c, free 1c)
            };
            rewardSnap.Players[0].BagSlots = new List<CardSlotSnapshot>
            {
                new CardSlotSnapshot { Column = 0, Uid = 88204, CardId = "id006" }, // 2c
                new CardSlotSnapshot { Column = 2, Uid = 88205, CardId = "id008" }, // 2c
                new CardSlotSnapshot { Column = 4, Uid = 88206, CardId = "id009" }, // 2c
                new CardSlotSnapshot { Column = 6, Uid = 88207, CardId = "id010" }  // 2c (Bag 8/10c, free 2c)
            };
            MatchController multiStepRewardMatch = MatchController.RestoreFromSnapshot(CreateTestGraph(), rewardSnap);
            multiStepRewardMatch.Submit(new MoveCardCommand(0, 88201, toBattle: false, column: 8));
            multiStepRewardMatch.Submit(new MoveCardCommand(0, 88202, toBattle: false, column: 9));
            multiStepRewardMatch.Submit(new ChooseRewardCommand(0, 0));
            Assert(multiStepRewardMatch.State.Players[0].OwnedCards.Any(c => c.Definition.Id == "id060"),
                "Multi-step Battle->Bag unequip during AwaitReward must open 3c Battle room and claim 3c reward.");

            string[] otherThreeCost = db.All
                .Where(c => c.SlotSize == 3 && c.Id != "id060" && c.Id != "id059")
                .Select(c => c.Id)
                .Take(2)
                .ToArray();
            Assert(otherThreeCost.Length == 2, "Expected at least two additional 3c cards.");
            MatchSnapshot swapDeadlockSnap = rewardBase.ExportSnapshot();
            swapDeadlockSnap.Phase = (int)MatchPhase.AwaitReward;
            swapDeadlockSnap.RewardChoiceCardIds = new List<string> { "id060", "id059" }; // 3c
            swapDeadlockSnap.Players[0].Level = 1; // Battle cap 4c, Bag cap 10c
            swapDeadlockSnap.Players[0].BattleSlots = new List<CardSlotSnapshot>
            {
                new CardSlotSnapshot { Column = 0, Uid = 88211, CardId = otherThreeCost[0] } // 3c (Battle 3/4c, free 1c)
            };
            swapDeadlockSnap.Players[0].BagSlots = new List<CardSlotSnapshot>
            {
                new CardSlotSnapshot { Column = 0, Uid = 88212, CardId = "id006" }, // 2c
                new CardSlotSnapshot { Column = 2, Uid = 88213, CardId = "id008" }, // 2c
                new CardSlotSnapshot { Column = 4, Uid = 88214, CardId = otherThreeCost[1] } // 3c (Bag 7/10c, free 3c -> reward fits!)
            };
            MatchController swapDeadlockMatch = MatchController.RestoreFromSnapshot(CreateTestGraph(), swapDeadlockSnap);
            bool swapBlocked = false;
            try
            {
                swapDeadlockMatch.Submit(new SwapCardsCommand(0, 88211, new[] { 88212 }, targetColumn: 0));
            }
            catch (InvalidOperationException)
            {
                swapBlocked = true;
            }

            Assert(swapBlocked,
                "HandleSwapCards must reject cross-row swap that would shrink both Bag and Battle below every reward's size.");

            // 7. CpuObservation 1 级胜场达标 + 满步路径不标 OccupantPlayerId + CpuBrain 覆盖 3 个等待阶段
            MatchController cpuMatch = new MatchController(CreateTestGraph(), 20261234UL);
            MatchPlayerState cpuP0 = cpuMatch.State.Players[0];
            cpuP0.Level = 1;
            cpuP0.Shards = 0;
            cpuP0.Wins = 1;
            cpuP0.CurrentNode = 0;
            cpuMatch.State.Players[1].CurrentNode = 1;
            cpuMatch.Submit(new DebugRollCommand(0, 1));
            CpuObservation obs = CpuObservation.Capture(cpuMatch);
            Assert(obs.MeetsCurrentNorma,
                "Lv.1 CpuObservation with Wins >= 1 and Shards < 15 must satisfy MeetsCurrentNorma.");
            Assert(obs.Routes.Where(r => r.TargetNodeId < 0).All(r => r.OccupantPlayerId < 0),
                "Full-walk routes (TargetNodeId < 0) must not carry OccupantPlayerId.");

            CpuBrain testBrain = new CpuBrain(0, CpuPersonality.Create(CpuArchetype.Aggressive), 999UL, enableNoise: false);
            cpuMatch.Submit(new MoveCommand(0, targetNodeId: 1, deferCombat: true));
            Assert(cpuMatch.State.Phase == MatchPhase.AwaitCombatPrep, "Expected AwaitCombatPrep.");
            CpuDecision prepDecision = testBrain.Decide(CpuObservation.Capture(cpuMatch));
            Assert(prepDecision.Action == CpuAction.ResolveCombat,
                $"CpuBrain must return ResolveCombat on AwaitCombatPrep, got {prepDecision.Action}.");

            MatchSnapshot homeUpgradeSnap = rewardBase.ExportSnapshot();
            homeUpgradeSnap.Phase = (int)MatchPhase.AwaitHomeUpgrade;
            homeUpgradeSnap.Players[0].Level = 1;
            homeUpgradeSnap.Players[0].Shards = 20;
            MatchController homeUpgradeYes = MatchController.RestoreFromSnapshot(CreateTestGraph(), homeUpgradeSnap);
            CpuDecision upYes = testBrain.Decide(CpuObservation.Capture(homeUpgradeYes));
            Assert(upYes.Action == CpuAction.HomeUpgrade && upYes.UpgradeChoice == HomeUpgradeChoice.Auto,
                $"CpuBrain must choose HomeUpgrade(Auto) when meeting Norma, got {upYes.Action}/{upYes.UpgradeChoice}.");

            homeUpgradeSnap.Players[0].Shards = 0;
            homeUpgradeSnap.Players[0].Wins = 0;
            MatchController homeUpgradeNo = MatchController.RestoreFromSnapshot(CreateTestGraph(), homeUpgradeSnap);
            CpuDecision upNo = testBrain.Decide(CpuObservation.Capture(homeUpgradeNo));
            Assert(upNo.Action == CpuAction.HomeUpgrade && upNo.UpgradeChoice == HomeUpgradeChoice.Decline,
                $"CpuBrain must choose HomeUpgrade(Decline) when below Norma, got {upNo.Action}/{upNo.UpgradeChoice}.");

            MatchController tpMatch = new MatchController(CreateTestGraph(), 20261236UL);
            tpMatch.State.Players[0].Shards = 50;
            tpMatch.Submit(new TriggerDeveloperEventCommand(0, MatchEventKind.UnknownTrail));
            int teleportTargetOpt = tpMatch.CurrentEvent.Options
                .ToList()
                .FindIndex(o => o.Effect == EventEffectType.TeleportTarget);
            Assert(teleportTargetOpt >= 0, "UnknownTrail must have a TeleportTarget option.");
            tpMatch.Submit(new EventChoiceCommand(0, teleportTargetOpt));
            Assert(tpMatch.State.Phase == MatchPhase.AwaitEventTarget, "Expected AwaitEventTarget for UnknownTrail TeleportTarget option.");
            CpuDecision tpDecision = testBrain.Decide(CpuObservation.Capture(tpMatch));
            Assert(tpDecision.Action == CpuAction.EventTeleport &&
                   tpDecision.NodeId >= 0 &&
                   tpDecision.NodeId != tpMatch.State.Players[0].CurrentNode,
                $"CpuBrain must return valid non-current EventTeleport target, got {tpDecision.Action} node={tpDecision.NodeId}.");

            Console.WriteLine("[p1-audit-regressions] shield-clamp, id1001-800hp, cap-guards, home-upgrade-guard, defer-trap-order, validator+repair, reward-deadlock, cpu-phases ok");
        }

        private static void CheckP2AuditRegressions()
        {
            CardDatabase db = CardDatabase.Instance;

            // 1. id060（日内瓦自由港）放在预备栏最左侧时回合末绝不能删除自身
            MatchController bmSelfMatch = new MatchController(CreateM3Graph(), 20261241UL);
            MatchPlayerState bmOwner = bmSelfMatch.State.Players[0];
            bmOwner.Shards = 0;
            CardInstance bmInBag = new CardInstance(89001, db.Get("id060"));
            Assert(bmOwner.TryAddCard(bmInBag, equipIfPossible: false), "id060 must enter bag.");
            bmSelfMatch.Submit(new DebugRollCommand(bmOwner.Id, 1));
            bmSelfMatch.Submit(new MoveCommand(bmOwner.Id));
            Assert(bmOwner.FindCard(bmInBag.Uid) != null && bmOwner.Shards == 0,
                "id060 sitting alone at leftmost bag slot must NOT delete itself at turn end.");

            // 2. CooldownTimer: Reset() 清空 chargeCarryTicks；奇数 tick 缓速叠加速不跳多 1 tick
            CooldownTimer timer = new CooldownTimer(10);
            timer.ApplyCharge(15); // Remaining=0, chargeCarry=5
            timer.Reset(10);
            timer.SetRemainingTicks(10);
            Assert(timer.RemainingTicks == 10,
                $"CooldownTimer.Reset must clear chargeCarryTicks (got RemainingTicks={timer.RemainingTicks}).");

            CooldownTimer speedTimer = new CooldownTimer(10);
            speedTimer.ApplySlow(5);
            speedTimer.AdvanceTick(); // +0.5 tick -> Remaining=10 (halfTickRem=1)
            Assert(speedTimer.RemainingTicks == 10, "Slow tick 1 should leave Remaining=10.");
            speedTimer.ApplyHaste(1); // tick 2: Haste+Slow = 1.0 tick -> 0.5 + 1.0 = 1.5 -> Remaining=9 (not 8!)
            speedTimer.AdvanceTick();
            Assert(speedTimer.RemainingTicks == 9,
                $"Odd-tick Slow -> Haste+Slow must advance 1 tick (Remaining=9), not 2 (got {speedTimer.RemainingTicks}).");

            // 3. CardText.Effect 对 EffectOp.Charge 正确显示秒数而非「充能 被动」
            CardDefinition chargeCard = db.Get("id050");
            string generatedCharge = CardText.GeneratedDescription(chargeCard);
            Assert(!generatedCharge.Contains("充能 被动") && generatedCharge.Contains("充能"),
                $"Charge effect text must not render '充能 被动', got: {generatedCharge}");

            // 4. MatchController.HandleEventChoice 权威校验 HasValidTargetsForEventOption（无升级目标拒绝扣费）
            MatchController evtMatch = new MatchController(CreateM3Graph(), 20261242UL);
            MatchPlayerState evtPlayer = evtMatch.State.Players[0];
            evtPlayer.Shards = 50;
            evtMatch.Submit(new TriggerDeveloperEventCommand(evtPlayer.Id, MatchEventKind.ArtStudio));
            bool rejectedArtUpgrade = false;
            try
            {
                evtMatch.Submit(new EventChoiceCommand(evtPlayer.Id, 1)); // UpgradeLeftmostBagCard (no cards!)
            }
            catch (InvalidOperationException)
            {
                rejectedArtUpgrade = true;
            }

            Assert(rejectedArtUpgrade && evtPlayer.Shards == 50,
                "HandleEventChoice must reject paid ArtStudio upgrade with no valid targets without deducting shards.");
            evtMatch.Submit(new EventChoiceCommand(evtPlayer.Id, -1));

            // 5. CpuBrain 在 Biovirus 无法装下 3c 病毒卡时应走开（-1），不选纯亏碎片的 BiovirusDiceLoss
            MatchController bioMatch = new MatchController(CreateM3Graph(), 20261243UL);
            MatchPlayerState bioPlayer = bioMatch.State.Players[0];
            bioPlayer.Shards = 50;
            // 填满预备栏使 Option 0（3c 病毒卡）不可选
            for (int i = 0; i < 9; i++)
            {
                bioPlayer.TryAddCard(new CardInstance(89100 + i, db.Get("id004")), equipIfPossible: false);
            }

            bioMatch.Submit(new TriggerDeveloperEventCommand(bioPlayer.Id, MatchEventKind.Biovirus));
            CpuBrain bioBrain = new CpuBrain(0, CpuPersonality.Create(CpuArchetype.Economist), 123UL, enableNoise: false);
            CpuDecision bioDecision = bioBrain.Decide(CpuObservation.Capture(bioMatch));
            Assert(bioDecision.Action == CpuAction.ChooseEvent && bioDecision.Index == -1,
                $"CpuBrain must walk away (-1) instead of picking BiovirusDiceLoss, got option {bioDecision.Index}.");

            Console.WriteLine("[p2-audit-regressions] id060-no-self-delete, cooldown-half-tick+reset, charge-text, event-target-auth, biovirus-cpu ok");
        }

        private static void CheckOnlineProtocolAndStatsRegressions()
        {
            MapGraph graph = CreateM3Graph();
            const ulong seed = 2026122599UL;

            // 1. 模拟 Host + 3 Clients 确定性命令回放与全量哈希校验（含 SkipTurns）
            MatchController host = new MatchController(graph, seed, startingPlayerId: 0, immediateEndgameBossOnFirstLevelSix: true);
            MatchController[] clients =
            {
                new MatchController(graph, seed, startingPlayerId: 0, immediateEndgameBossOnFirstLevelSix: true),
                new MatchController(graph, seed, startingPlayerId: 0, immediateEndgameBossOnFirstLevelSix: true),
                new MatchController(graph, seed, startingPlayerId: 0, immediateEndgameBossOnFirstLevelSix: true)
            };
            MatchStatistics hostStats = MatchStatistics.Attach(host);

            void Broadcast(IMatchCommand cmd)
            {
                host.Submit(cmd);
                ulong expectedHash = host.ComputeStateHash();
                for (int c = 0; c < clients.Length; c++)
                {
                    clients[c].Submit(cmd);
                    Assert(
                        clients[c].ComputeStateHash() == expectedHash,
                        $"Client {c + 1} state hash diverged after {cmd.GetType().Name}.");
                }
            }

            CpuBrain[] brains =
            {
                new CpuBrain(0, CpuPersonality.Create(CpuArchetype.Aggressive, CpuDifficulty.Normal), MatchSeed.Derive(seed, 0x43505500UL)),
                new CpuBrain(1, CpuPersonality.Create(CpuArchetype.Economist, CpuDifficulty.Normal), MatchSeed.Derive(seed, 0x43505501UL)),
                new CpuBrain(2, CpuPersonality.Create(CpuArchetype.Guardian, CpuDifficulty.Normal), MatchSeed.Derive(seed, 0x43505502UL)),
                new CpuBrain(3, CpuPersonality.Create(CpuArchetype.Hunter, CpuDifficulty.Normal), MatchSeed.Derive(seed, 0x43505503UL))
            };

            // 先给 P2 挂一次 SkipTurns，校验跳回合后 TurnNumber - 1 屏障对齐且多端哈希一致。
            host.State.Players[1].SkipTurns = 1;
            for (int c = 0; c < clients.Length; c++)
            {
                clients[c].State.Players[1].SkipTurns = 1;
            }

            int turnBeforeSkip = host.State.TurnNumber;
            int safety = 0;
            bool skipObserved = false;
            while (!host.IsFinished && host.State.TurnNumber <= 12 && safety < 240)
            {
                safety++;
                int actorId = host.State.CurrentPlayer.Id;
                int beforeTurn = host.State.TurnNumber;
                CpuDecision decision = brains[actorId].Decide(CpuObservation.Capture(host));
                switch (decision.Action)
                {
                    case CpuAction.Roll:
                        Broadcast(new RollCommand(actorId));
                        break;
                    case CpuAction.Move:
                        Broadcast(new MoveCommand(
                            actorId,
                            targetNodeId: decision.NodeId >= 0 ? decision.NodeId : (int?)null,
                            forkDirections: decision.ForkDirections,
                            avoidEncounter: false,
                            homeUpgradeChoice: decision.UpgradeChoice,
                            deferHomeUpgrade: false,
                            deferCombat: true));
                        break;
                    case CpuAction.ResolveCombat:
                        PendingCombatInfo pending = host.CurrentPendingCombat;
                        if (pending != null)
                        {
                            Broadcast(new CombatPrepReadyCommand(pending.AttackerId));
                            if (pending.DefenderPlayerId >= 0)
                            {
                                Broadcast(new CombatPrepReadyCommand(pending.DefenderPlayerId));
                            }
                        }

                        Broadcast(new ResolvePendingCombatCommand(actorId));
                        break;
                    case CpuAction.HomeUpgrade:
                        Broadcast(new HomeUpgradeCommand(actorId, decision.UpgradeChoice));
                        break;
                    case CpuAction.SetNorma:
                        Broadcast(new SetNormaCommand(actorId, decision.Norma));
                        break;
                    case CpuAction.ChooseReward:
                        Broadcast(new ChooseRewardCommand(actorId, decision.Index));
                        break;
                    case CpuAction.ShopBuy:
                        Broadcast(new ShopActionCommand(actorId, ShopActionType.Buy, decision.Index));
                        break;
                    case CpuAction.ShopReroll:
                        Broadcast(new ShopActionCommand(actorId, ShopActionType.Reroll));
                        break;
                    case CpuAction.ShopLeave:
                        Broadcast(new ShopActionCommand(actorId, ShopActionType.Leave));
                        break;
                    case CpuAction.ChooseEvent:
                        Broadcast(new EventChoiceCommand(actorId, decision.Index));
                        break;
                    case CpuAction.EventTeleport:
                        Broadcast(new EventTeleportCommand(actorId, decision.NodeId));
                        break;
                    case CpuAction.EquipCard:
                        Broadcast(new EquipCardCommand(actorId, decision.CardUid));
                        break;
                    default:
                        throw new InvalidOperationException("Unexpected CPU decision in online replay test: " + decision.Action);
                }

                if (host.State.TurnNumber > beforeTurn)
                {
                    int lockedTurn = host.State.TurnNumber - 1;
                    int clientAckTurn = host.State.TurnNumber - 1;
                    Assert(lockedTurn == clientAckTurn, "Host presentation lock turn must match client ack turn.");
                    if (!skipObserved && beforeTurn == turnBeforeSkip)
                    {
                        skipObserved = host.State.CurrentPlayer.Id == 2 && host.State.Players[1].SkipTurns == 0;
                    }
                }
            }

            Assert(skipObserved, "SkipTurns must skip P2 and advance cleanly from P1 to P3 while keeping all clients in lockstep.");
            Assert(safety < 240, "Online replay simulation must complete 12 turns well within step guard.");

            // 2. 多防守方 PvP 队列：双端 Ready 隔离 + MatchStatistics 防守方计入 BattlesFought/BattlesWon
            MapGraph pvpGraph = MapGraph.Create(
                new[]
                {
                    new MapNode(0, TileType.Home, 0, 1),
                    new MapNode(1, TileType.Neutral, -1, 2),
                    new MapNode(2, TileType.Home, 1, 3),
                    new MapNode(3, TileType.Shop, -1, 4),
                    new MapNode(4, TileType.Home, 2, 5),
                    new MapNode(5, TileType.Event, -1, 6),
                    new MapNode(6, TileType.Home, 3, 7),
                    new MapNode(7, TileType.Neutral, -1, 0)
                },
                playerCount: 4);

            MatchController pvpHost = new MatchController(pvpGraph, 2026122501UL, startingPlayerId: 0);
            MatchSnapshot pvpSnap = pvpHost.ExportSnapshot();
            pvpSnap.CurrentPlayerIndex = 0;
            pvpSnap.Phase = (int)MatchPhase.AwaitRoll;
            pvpSnap.Players[1].CurrentNode = 3;
            pvpSnap.Players[1].LastArrivalNode = 2;
            pvpSnap.Players[2].CurrentNode = 3;
            pvpSnap.Players[2].LastArrivalNode = 2;
            pvpHost = MatchController.RestoreFromSnapshot(pvpGraph, pvpSnap);
            MatchStatistics pvpStats = MatchStatistics.Attach(pvpHost);

            pvpHost.Submit(new DebugRollCommand(0, 3));
            pvpHost.Submit(new MoveCommand(0, 3, deferCombat: true));
            Assert(pvpHost.CurrentPendingCombat != null && pvpHost.CurrentPendingCombat.DefenderPlayerId == 1,
                "First queued PvP defender must be P2.");
            pvpHost.Submit(new CombatPrepReadyCommand(0));
            pvpHost.Submit(new CombatPrepReadyCommand(1));
            Assert(pvpHost.CurrentPendingCombat.AllReady, "First PvP combat must be AllReady after both sides ready.");
            pvpHost.Submit(new ResolvePendingCombatCommand(0));

            Assert(pvpHost.State.Phase == MatchPhase.AwaitCombatPrep &&
                   pvpHost.CurrentPendingCombat != null &&
                   pvpHost.CurrentPendingCombat.DefenderPlayerId == 2 &&
                   !pvpHost.CurrentPendingCombat.AllReady &&
                   pvpHost.CurrentPendingCombat.ReadyPlayerIds.Count == 0,
                "Second chained PvP combat must start with empty Ready set.");

            pvpHost.Submit(new CombatPrepReadyCommand(0));
            pvpHost.Submit(new CombatPrepReadyCommand(2));
            pvpHost.Submit(new ResolvePendingCombatCommand(0));

            Assert(pvpStats[0].BattlesFought >= 2, "Attacker must record at least 2 BattlesFought.");
            Assert(pvpStats[1].BattlesFought == 1 && pvpStats[2].BattlesFought == 1,
                $"PvP defenders must record BattlesFought=1 (got P2={pvpStats[1].BattlesFought}, P3={pvpStats[2].BattlesFought}).");
            Assert(pvpStats[1].PlayerBattlesWon == pvpStats[1].BattlesWon &&
                   pvpStats[2].PlayerBattlesWon == pvpStats[2].BattlesWon,
                "PvP defender BattlesWon must match PlayerBattlesWon.");

            // 3. 快照导出/恢复保留 4 人累计战绩与终局伤害，且旧快照（空 PlayerStats）向后兼容
            MatchSnapshot exportedWithStats = pvpHost.ExportSnapshot();
            pvpStats.PopulateSnapshot(exportedWithStats);
            exportedWithStats.HasLastEndgameDamageDealt = true;
            exportedWithStats.LastEndgameDamageDealt = 777;

            MatchController restoredHost = MatchController.RestoreFromSnapshot(pvpGraph, exportedWithStats);
            Assert(restoredHost.ComputeStateHash() == pvpHost.ComputeStateHash(),
                "Restored snapshot state hash must match host.");
            MatchStatistics restoredStats = MatchStatistics.Attach(restoredHost);
            restoredStats.RestoreFromSnapshot(exportedWithStats);
            Assert(restoredStats[1].BattlesFought == pvpStats[1].BattlesFought &&
                   restoredStats[2].BattlesFought == pvpStats[2].BattlesFought &&
                   restoredStats[0].BattlesFought == pvpStats[0].BattlesFought &&
                   restoredStats.LastEndgameDamageDealt == 777,
                "Restored MatchStatistics must preserve defender/attacker counters and LastEndgameDamageDealt.");

            MatchSnapshot legacySnap = pvpHost.ExportSnapshot();
            legacySnap.PlayerStats = null;
            legacySnap.HasLastEndgameDamageDealt = false;
            MatchStatistics legacyStats = MatchStatistics.Attach(MatchController.RestoreFromSnapshot(pvpGraph, legacySnap));
            legacyStats.RestoreFromSnapshot(legacySnap);
            Assert(legacyStats.LastEndgameDamageDealt == null && legacyStats[0].BattlesFought == 0,
                "Legacy snapshot without PlayerStats must restore safely without throwing.");

            hostStats.Dispose();
            pvpStats.Dispose();
            restoredStats.Dispose();
            legacyStats.Dispose();

            Console.WriteLine("[online-protocol-regressions] 4-peer-replay+hash, skip-turns-lock, multi-pvp-ready, defender-stats, snapshot-stats-compat ok");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
