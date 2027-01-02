using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Combat;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.Net;
using ProjectArtOfAll.UI;
using ProjectArtOfAll.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;

namespace ProjectArtOfAll.Board
{
    public readonly struct BoardForkChoice
    {
        public BoardForkChoice(
            Vector3 screenPosition,
            string arrow,
            Color color,
            Vector3? worldAnchor = null,
            Vector3? originAnchor = null,
            float screenAngleDegrees = 0f)
        {
            ScreenPosition = screenPosition;
            Arrow = arrow;
            Color = color;
            HasWorldAnchor = worldAnchor.HasValue;
            WorldAnchor = worldAnchor ?? Vector3.zero;
            HasOriginAnchor = originAnchor.HasValue;
            OriginAnchor = originAnchor ?? Vector3.zero;
            ScreenAngleDegrees = screenAngleDegrees;
        }

        public Vector3 ScreenPosition { get; }
        public string Arrow { get; }

        /// <summary>这个方向在棋盘上的辅助配色。</summary>
        public Color Color { get; }

        public bool HasWorldAnchor { get; }
        public Vector3 WorldAnchor { get; }
        public bool HasOriginAnchor { get; }
        public Vector3 OriginAnchor { get; }
        public float ScreenAngleDegrees { get; }
    }

    [DisallowMultipleComponent]
    public sealed class BoardGameplayController : MonoBehaviour
    {
        [Header("Match")]
        [Tooltip("打开后每局都用下面这个固定种子（调试、复现某一局时用）；关闭则每局随机种子。")]
        [SerializeField] private bool useFixedSeed;

        [Tooltip("固定种子的值，仅在 useFixedSeed 打开时生效。")]
        [SerializeField] private ulong matchSeed;

        /// <summary>本局实际使用的根种子（固定或随机，开局时决定一次）。</summary>
        private ulong activeSeed;

        /// <summary>本局实际使用的根种子（0 表示还没开局）。</summary>
        public ulong ActiveSeed => activeSeed;

        /// <summary>是否使用固定种子（调试/复现用）。</summary>
        public bool UsesFixedSeed => useFixedSeed && matchSeed != 0UL;

        /// <summary>
        /// CPU 思考延迟区间（秒）。R-CPU-003 要求 0.8~1.5 秒的随机停顿，
        /// 决策本身在 300ms 内完成，停顿只是让对局看起来像人在想。
        /// </summary>
        private const float CpuThinkMinSeconds = 0.8f;
        private const float CpuThinkMaxSeconds = 1.5f;

        [Header("Movement")]
        [SerializeField, Min(0.05f)] private float stepDuration = 0.2f;
        [SerializeField, Min(0f)] private float hopHeight = 0.18f;

        [Header("Opening Animation")]
        [FormerlySerializedAs("enableMap2OpeningAnimation")]
        [SerializeField] private bool enableOpeningAnimation = true;
        [SerializeField] private Transform openingBoardRoot;
        [FormerlySerializedAs("map2BoardRiseDuration")]
        [SerializeField, Min(0.1f)] private float boardRiseDuration = 6f;
        [FormerlySerializedAs("map2BoardRiseDepth")]
        [SerializeField, Min(1f)] private float boardRiseDepth = 15f;
        [SerializeField] private bool riseFromMeadowIntro;
        [SerializeField, Min(0.5f)] private float meadowIntroRiseDistance = 4.88f;
        [SerializeField, Min(0f)] private float meadowIntroHoldSeconds = 0.28f;
        private const float MeadowIntroMinHoldSeconds = 0.28f;
        private const float MeadowIntroMinRiseDuration = 1.25f;
        private const float MeadowIntroCenterDiscLagSeconds = 0.08f;
        private const float StandeeDropImpactPoint = 0.82f;
        private const float OpeningHomeDropBounceIntensity = 1.40f;
        private const float WarpArrivalBounceIntensity = 1.35f;
        [FormerlySerializedAs("map2CenterDiscDropHeight")]
        [SerializeField, Min(1f)] private float centerDiscDropHeight = 34f;
        private const float CenterDiscStartViewportY = 0.75f;
        [FormerlySerializedAs("map2PauseBeforeStandees")]
        [SerializeField, Min(0f)] private float pauseBeforeStandees = 0.06f;
        [FormerlySerializedAs("map2StandeeDropDuration")]
        [SerializeField, Min(0.1f)] private float standeeDropDuration = 0.48f;
        [FormerlySerializedAs("map2StandeeDropHeight")]
        [SerializeField, Min(1f)] private float standeeDropHeight = 36.4f;
        [FormerlySerializedAs("map2StandeeStaggerSeconds")]
        [SerializeField, Min(0f)] private float standeeStaggerSeconds = 0.06f;
        [FormerlySerializedAs("map2StandeeBounceHeight")]
        [SerializeField, Min(0f)] private float standeeBounceHeight = 0.28f;

        private const string LegacyMap2BoardObjectName = "Board_Map2_SweetRing";
        private const string GeneratedBoardObjectName = "GeneratedBoard";

        private readonly struct StandeeIntroTarget
        {
            public StandeeIntroTarget(
                BoardPlayerToken token,
                Vector3 restPosition,
                List<Renderer> renderers)
            {
                Token = token;
                RestPosition = restPosition;
                Renderers = renderers;
            }

            public BoardPlayerToken Token { get; }
            public Vector3 RestPosition { get; }
            public List<Renderer> Renderers { get; }
        }

        private readonly Dictionary<int, BoardTileView> tilesByNode =
            new Dictionary<int, BoardTileView>();
        private string mapDisplayName = "经典广场";
        private readonly Dictionary<int, BoardPlayerToken> tokensByPlayer =
            new Dictionary<int, BoardPlayerToken>();
        private readonly Dictionary<int, Vector3> pendingCrowdTargets =
            new Dictionary<int, Vector3>();
        private readonly List<int> arrivedCrowdIds = new List<int>(4);
        private readonly List<int> pendingForkEdges = new List<int>();

        private BoardHudController hud;
        private int humanPlayerId;
        private BoardCameraController cameraController;
        private bool cameraFollowEnabled = true;
        private BoardPlayerToken activeToken;
        private MapGraph graph;
        private MatchController match;
        private BoardForkHighlight forkHighlight;
        private BoardCenterIndicator centerIndicator;
        private BoardCenterPhaseRing centerPhaseRing;
        private BoardTurnHighlightRig turnHighlightRig;
        private BoardWarpEffects warpEffects;
        private BoardGalleryAtmosphereVfx atmosphereVfx;
        private readonly List<BoardTileView> forkTargetTiles =
            new List<BoardTileView>();
        private readonly List<Color> forkTargetColors = new List<Color>();

        /// <summary>
        /// 每个岔路方向的配色：箭头按钮与目标地块薄片用同一种颜色，
        /// 让"点哪个按钮会走到哪块地"直接可读。
        /// </summary>
        private static readonly Color[] ForkChoiceColors =
        {
            new Color(0.99f, 0.82f, 0.40f),
            new Color(0.52f, 0.84f, 0.97f),
            new Color(0.62f, 0.93f, 0.70f),
            new Color(0.86f, 0.74f, 0.99f),
        };
        private int pendingForkSelection = -1;
        private int lastDicePromptTurn = -1;
        private bool isMoving;
        private float matchElapsedSeconds;
        private bool victoryShown;
        private bool deferVictoryOverlay;
        private int deferredEventPumpEndIndex = -1;
        private bool endgameVisualsApplied;
        private int? lastEndgameDamageDealt;
        private bool awaitingFork;
        private bool awaitingNormaChoice;
        private bool awaitingRewardChoice;
        private bool awaitingShop;
        private bool awaitingEvent;
        private bool awaitingEventTarget;
        private bool awaitingEncounterAcceptance;
        private MonsterPhase lastMonsterPhase = (MonsterPhase)(-1);

        /// <summary>真人席位数：正常模式固定 0；无CPU测试模式为 -1（表示"当前行动者"）。</summary>
        private int humanSeat = -1;

        /// <summary>本回合由 CPU 自动推进：跳过岔路弹窗与遭遇确认，岔路取合法列表第一项。</summary>
        private bool automaticTurn;

        /// <summary>CPU 下一次行动的时间点（表现延迟，便于看清它做了什么）。</summary>
        private float cpuActAfter;
        private bool teleportTransitionRunning;
        private bool playingOpeningAnimation;
        private readonly Dictionary<int, CpuBrain> cpuBrains =
            new Dictionary<int, CpuBrain>();
        private GameSaveData currentTurnStartSave;
        private IDisposable matchFinishedSubscription;
        private bool finishedSaveWritten;

        private IMatchCommandBus commandBus;
        private MatchStatistics matchStats;
        private bool isOnlineMatch;
        private bool onlinePresentationRunning;
        private bool awaitingLocalCommandCommit;
        private bool cpuActionInFlight;
        private int localPreAnimatedMovePlayerId = -1;
        private int pendingOnlineCountdownDefenderId = -1;
        private bool onlinePendingCombatCompleted;
        private bool onlineAwaitingCombatResolution;
        private bool onlineCombatLoopRunning;
        private bool onlineDefenderCountdownActive;
        private bool onlineHostDisconnected;
        private bool handlingCommandRejection;
        private bool onlineSelfSyncInFlight;
        private Coroutine activeMovePlanCoroutine;
        private int activeMovePlanPlayerId = -1;
        private float awaitingLocalCommitStartedAt = -1f;
        private int inFlightCpuCommandPlayerId = -1;
        private bool homeUpgradePromptRunning;
        private bool isPlayingCombatPlayback;
        private List<DeferredCombatSlice> onlinePendingCombatSlices;
        private int lastEndgameTriggerPlayerId = -1;
        private int observedTurnNumber = -1;
        private int observedCurrentSeat = -1;
        private int pendingPresentationAckTurn = -1;
        private int lastPresentationAckTurn = -1;

        private void Start()
        {
            // Map1 / Map2 already contain their baked boards. The shared definition is
            // only used for shaped-board rules (force-straight cells and paired warps).
            BoardMapInfo selectedMap = MapCatalog.Selected;
            BoardMapDefinition bakedMapRules = BoardMapLibrary.For(selectedMap.Id);
            mapDisplayName = selectedMap.DisplayName;

            BuildSceneLookup();
            if (selectedMap.UseCenterVisuals ||
                transform.Find(BoardCenterDisc.ObjectName) != null ||
                transform.Find(BoardOuterBorder.ObjectName) != null)
            {
                BoardCenterDisc.Ensure(transform, tilesByNode.Values);
                BoardOuterBorder.Ensure(transform, tilesByNode.Values);
                RefreshCenterRuntimeVisuals();
            }
            // map2 带非默认连线/传送配对，仍从地图数据取规则；视觉地块来自 Map2。
            graph = bakedMapRules != null
                ? UnityMapGraphFactory.BuildFromDefinition(bakedMapRules)
                : UnityMapGraphFactory.Build(tilesByNode.Values);
            forkHighlight = BoardForkHighlight.Create(transform);
            centerPhaseRing = GetComponentInChildren<BoardCenterPhaseRing>(true);
            turnHighlightRig = GetComponentInChildren<BoardTurnHighlightRig>(true);
            warpEffects = GetComponentInChildren<BoardWarpEffects>(true);
            atmosphereVfx = GetComponentInChildren<BoardGalleryAtmosphereVfx>(true);

            bool isResumedMatch = false;
            isOnlineMatch = GameSession.IsOnlineMatch &&
                            SteamLobbyService.InstanceOrNull != null &&
                            SteamLobbyService.InstanceOrNull.IsOnlineLobbyActive;
            GameSaveData pendingSave = null;
            if (!isOnlineMatch && GameSaveSystem.TryConsumePendingLoad(out pendingSave))
            {
                try
                {
                    match = MatchController.RestoreFromSnapshot(graph, pendingSave.Match);
                    activeSeed = match.Seed;
                    matchElapsedSeconds = Mathf.Max(0f, pendingSave.ElapsedSeconds);
                    isResumedMatch = true;
                    Debug.Log(string.Concat(
                        "[Board] resumed save seed ", MatchSeed.Describe(activeSeed),
                        " round=", match.State.RoundNumber.ToString(),
                        " turn=", match.State.TurnNumber.ToString()));
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[Board] Failed to restore save, starting fresh match: " + exception.Message);
                    match = null;
                    pendingSave = null;
                }
            }

            if (!isResumedMatch)
            {
                if (isOnlineMatch)
                {
                    int startingPlayer = GameSession.OnlineStartingPlayer;
                    activeSeed = GameSession.OnlineMatchSeed;
                    string[] characterIds = LobbyState.ExportCharacterIds();
                    Debug.Log(string.Concat(
                        "[Board] online match seed ", MatchSeed.Describe(activeSeed),
                        " start=", startingPlayer.ToString()));
                    match = new MatchController(
                        graph,
                        activeSeed,
                        startingPlayerId: startingPlayer,
                        immediateEndgameBossOnFirstLevelSix: true,
                        characterIds: characterIds);
                    commandBus = new SteamCommandBus(
                        SteamLobbyService.Instance,
                        graph,
                        activeSeed,
                        startingPlayer,
                        characterIds);
                    commandBus.CommandRejected += OnCommandRejected;
                    commandBus.SnapshotSyncReceived += OnSnapshotSyncReceived;
                    SteamLobbyService.Instance.SeatDisconnectedInMatch += OnOnlineSeatDisconnected;
                    SteamLobbyService.Instance.SeatReconnectedInMatch += OnOnlineSeatReconnected;
                    SteamLobbyService.Instance.HostLeftInMatch += OnOnlineHostLeft;
                    if (!commandBus.IsHost)
                    {
                        // 客机刚挂载 SteamCommandBus 时主动请求一次快照，防止重连期间房主推送的快照丢失。
                        commandBus.RequestSnapshotSync();
                    }
                }
                else
                {
                    // 正常模式让真人先手（从主页面进来的第一回合就能操作）；
                    // 无CPU测试模式没有固定真人，沿用准备室选的门。
                    int startingPlayer = GameSession.HumanSeat >= 0
                        ? GameSession.HumanSeat
                        : ResolveEntryPlayerId();
                    activeSeed = useFixedSeed && matchSeed != 0UL
                        ? matchSeed
                        : MatchSeed.Create();
                    Debug.Log(string.Concat(
                        "[Board] match seed ", MatchSeed.Describe(activeSeed),
                        useFixedSeed ? " (fixed)" : " (random)"));
                    match = new MatchController(
                        graph,
                        activeSeed,
                        startingPlayerId: startingPlayer);
                    commandBus = new LocalCommandBus();
                }
            }
            else
            {
                commandBus = new LocalCommandBus();
            }

            matchStats = MatchStatistics.Attach(match);

            cameraController = Camera.main != null
                ? Camera.main.GetComponent<BoardCameraController>()
                : null;
            BoardTileIconVisual.ApplyTileIcons(tilesByNode.Values);
            // Replace only player 1's visible block; movement data stays on the token.
            BoardStandeeVisual.ApplyMainCharacter(tokensByPlayer, Camera.main);
            ConfigureCameraMap();
            humanSeat = GameSession.HumanSeat;
            if (isResumedMatch)
            {
                RestoreCpuBrains(pendingSave);
            }
            else
            {
                BuildCpuBrains();
            }

            match.TurnInitialStateReady += OnTurnInitialStateReady;
            matchFinishedSubscription = match.Events.Subscribe<MatchFinishedEvent>(0, OnMatchFinishedEvent);
            if (isResumedMatch)
            {
                currentTurnStartSave = pendingSave;
            }
            else
            {
                CaptureAndSaveTurnStartSnapshot();
            }

            humanPlayerId = humanSeat >= 0
                ? humanSeat
                : match.State.CurrentPlayer.Id;
            BindHud();
            SynchronizeTokensFromCore(true);
            InitializeCenterIndicator();
            if (isOnlineMatch &&
                SteamLobbyService.Instance != null &&
                SteamLobbyService.Instance.HasHostLeftInMatch)
            {
                OnOnlineHostLeft();
                return;
            }

            if (!isResumedMatch && TryStartOpeningAnimation(selectedMap))
            {
                return;
            }

            if (isResumedMatch)
            {
                StartCoroutine(RevealRestoredCenterIndicatorAfterLayout());
            }
            else
            {
                centerIndicator?.Reveal(
                    match.State.RoundNumber,
                    match.State.MonsterPhase,
                    match.State.IsEndgameActive);
                SyncStagePhaseVfx(forcePulse: true);
            }

            ActivateCurrentPlayer();
            if (isResumedMatch)
            {
                UpdateHudStatus($"已读档 · 第 {match.State.RoundNumber} 轮初始状态");
                if (!isOnlineMatch && !match.IsFinished && match.State.Phase != MatchPhase.AwaitRoll)
                {
                    ResolveDeferredCorePhase();
                    if (match.State.Phase == MatchPhase.AwaitMove &&
                        !isMoving &&
                        !awaitingLocalCommandCommit)
                    {
                        MatchPlayerState activePlayer = match.State.CurrentPlayer;
                        automaticTurn = !IsHumanSeat(activePlayer);
                        StartCoroutine(PlanAndSubmitMove(activePlayer.Id, match.State.LastRoll));
                    }
                }
            }
            else
            {
                UpdateHudStatus();
                hud?.ShowOpeningHints();
            }
        }

        private System.Collections.IEnumerator RevealRestoredCenterIndicatorAfterLayout()
        {
            // 读档发生在场景 Start 阶段，Renderer.bounds 可能尚未完成首帧更新。
            // 等一帧后按稳定的圆柱 bounds 重建，否则世界空间 Canvas 可能落到圆柱内部。
            yield return null;
            InitializeCenterIndicator();
            centerIndicator?.Reveal(
                match.State.RoundNumber,
                match.State.MonsterPhase,
                match.State.IsEndgameActive);
            SyncStagePhaseVfx(forcePulse: true);
        }

        private Transform ResolveOpeningBoardRoot()
        {
            if (openingBoardRoot != null)
            {
                return openingBoardRoot;
            }

            Transform legacyRoot = transform.Find(LegacyMap2BoardObjectName);
            if (legacyRoot != null)
            {
                return legacyRoot;
            }

            Transform generatedRoot = transform.Find(GeneratedBoardObjectName);
            if (generatedRoot != null)
            {
                return generatedRoot;
            }

            foreach (BoardTileView tile in tilesByNode.Values)
            {
                if (tile != null && tile.transform.parent != null && tile.transform.parent != transform)
                {
                    return tile.transform.parent;
                }
            }

            return null;
        }

        private void InitializeCenterIndicator()
        {
            Transform centerDisc = transform.Find(BoardCenterDisc.ObjectName);
            if (centerDisc == null)
            {
                return;
            }

            Vector3 discRestLocal = ResolveCenterDiscRestLocalPosition(
                centerDisc,
                out Vector3 discTopWorld);
            centerDisc.localPosition = discRestLocal;
            Renderer discRenderer = centerDisc.GetComponent<Renderer>();
            float discRadius = discRenderer != null
                ? Mathf.Max(
                    BoardCenterDisc.MinimumRadius,
                    Mathf.Min(discRenderer.bounds.extents.x, discRenderer.bounds.extents.z))
                : Mathf.Max(
                    BoardCenterDisc.MinimumRadius,
                    Mathf.Abs(centerDisc.lossyScale.x) * 0.5f);

            centerIndicator = BoardCenterIndicator.Create(
                transform,
                discTopWorld,
                discRadius,
                Camera.main);
        }

        private bool TryStartOpeningAnimation(BoardMapInfo selectedMap)
        {
            if (!enableOpeningAnimation || selectedMap == null || !selectedMap.PlayOpeningAnimation)
            {
                return false;
            }

            Transform boardRoot = ResolveOpeningBoardRoot();
            Transform outerBorder = transform.Find(BoardOuterBorder.ObjectName);
            if (outerBorder != null && !outerBorder.gameObject.activeSelf)
            {
                outerBorder = null;
            }

            Transform centerDisc = transform.Find(BoardCenterDisc.ObjectName);
            if (boardRoot == null && outerBorder == null && centerDisc == null)
            {
                return false;
            }

            Vector3 boardRootRest = boardRoot != null
                ? boardRoot.localPosition
                : Vector3.zero;
            Vector3 outerBorderRest = outerBorder != null
                ? outerBorder.localPosition
                : Vector3.zero;
            Vector3 centerDiscRest = Vector3.zero;
            Vector3 centerDiscStartOffset = Vector3.up * centerDiscDropHeight;
            float activeRiseDepth = riseFromMeadowIntro ? meadowIntroRiseDistance : boardRiseDepth;
            if (centerDisc != null)
            {
                centerDiscRest = ResolveCenterDiscRestLocalPosition(
                    centerDisc,
                    out Vector3 discTopWorld);
                if (riseFromMeadowIntro)
                {
                    // 方案 C 开场：中心圆柱与白色包边、石阶一起从草地低位（-4.25）同步上浮
                    centerDiscStartOffset = centerDisc.parent != null
                        ? centerDisc.parent.InverseTransformVector(Vector3.down * activeRiseDepth)
                        : Vector3.down * activeRiseDepth;
                }
                else
                {
                    float dropHeight = ResolveCenterDiscDropHeight(discTopWorld);
                    centerDiscStartOffset = centerDisc.parent != null
                        ? centerDisc.parent.InverseTransformVector(Vector3.up * dropHeight)
                        : Vector3.up * dropHeight;
                }

                centerDisc.localPosition = centerDiscRest + centerDiscStartOffset;
            }

            if (outerBorder != null)
            {
                outerBorder.localPosition = outerBorderRest + Vector3.down * activeRiseDepth;
            }

            if (boardRoot != null)
            {
                boardRoot.localPosition = boardRootRest + Vector3.down * activeRiseDepth;
            }

            List<StandeeIntroTarget> standees = new List<StandeeIntroTarget>(tokensByPlayer.Count);
            foreach (KeyValuePair<int, BoardPlayerToken> pair in tokensByPlayer.OrderBy(kv => kv.Key))
            {
                BoardPlayerToken token = pair.Value;
                if (token == null)
                {
                    continue;
                }

                Vector3 restPosition = token.transform.position;
                Renderer[] allRenderers = token.GetComponentsInChildren<Renderer>(true);
                List<Renderer> enabledRenderers = new List<Renderer>(allRenderers.Length);
                for (int index = 0; index < allRenderers.Length; index++)
                {
                    Renderer renderer = allRenderers[index];
                    if (renderer != null && renderer.enabled)
                    {
                        enabledRenderers.Add(renderer);
                        renderer.enabled = false;
                    }
                }

                token.transform.position = restPosition + Vector3.up * standeeDropHeight;
                standees.Add(new StandeeIntroTarget(token, restPosition, enabledRenderers));
            }

            activeOpeningState = new OpeningAnimationState(
                outerBorder,
                outerBorderRest,
                boardRoot,
                boardRootRest,
                centerDisc,
                centerDiscRest,
                standees);

            playingOpeningAnimation = true;
            isMoving = true;
            turnHighlightRig?.SetVisible(false);
            cameraController?.SetFollowTarget(null);
            hud?.SetDiceInteractable(false);
            hud?.ShowCards(HumanPlayer);
            hud?.RefreshPlayerPanels(match.State);
            hud?.SetMatchStatus($"{mapDisplayName}  ·  入场中…");

            StartCoroutine(PlayOpeningSequence(
                outerBorder,
                outerBorderRest,
                boardRoot,
                boardRootRest,
                centerDisc,
                centerDiscRest,
                centerDiscStartOffset,
                activeRiseDepth,
                riseFromMeadowIntro,
                standees));
            return true;
        }

        private sealed class OpeningAnimationState
        {
            public OpeningAnimationState(
                Transform outerBorder,
                Vector3 outerBorderRest,
                Transform boardRoot,
                Vector3 boardRootRest,
                Transform centerDisc,
                Vector3 centerDiscRest,
                List<StandeeIntroTarget> standees)
            {
                OuterBorder = outerBorder;
                OuterBorderRest = outerBorderRest;
                BoardRoot = boardRoot;
                BoardRootRest = boardRootRest;
                CenterDisc = centerDisc;
                CenterDiscRest = centerDiscRest;
                Standees = standees;
            }

            public Transform OuterBorder { get; }
            public Vector3 OuterBorderRest { get; }
            public Transform BoardRoot { get; }
            public Vector3 BoardRootRest { get; }
            public Transform CenterDisc { get; }
            public Vector3 CenterDiscRest { get; }
            public List<StandeeIntroTarget> Standees { get; }
        }

        private OpeningAnimationState activeOpeningState;

        private void AbortAndRestoreOpeningAnimation()
        {
            if (activeOpeningState != null)
            {
                if (activeOpeningState.OuterBorder != null)
                {
                    activeOpeningState.OuterBorder.localPosition = activeOpeningState.OuterBorderRest;
                }

                if (activeOpeningState.BoardRoot != null)
                {
                    activeOpeningState.BoardRoot.localPosition = activeOpeningState.BoardRootRest;
                }

                if (activeOpeningState.CenterDisc != null)
                {
                    activeOpeningState.CenterDisc.localPosition = activeOpeningState.CenterDiscRest;
                }

                foreach (BoardTileView tile in tilesByNode.Values)
                {
                    if (tile != null)
                    {
                        tile.ResetBounceImmediate();
                    }
                }

                List<StandeeIntroTarget> standees = activeOpeningState.Standees;
                if (standees != null)
                {
                    for (int index = 0; index < standees.Count; index++)
                    {
                        StandeeIntroTarget entry = standees[index];
                        SetStandeeRenderersEnabled(entry.Renderers, true);
                        if (entry.Token != null)
                        {
                            entry.Token.transform.position = entry.RestPosition;
                        }
                    }
                }

                activeOpeningState = null;
            }

            playingOpeningAnimation = false;
        }

        private Vector3 ResolveCenterDiscRestLocalPosition(
            Transform centerDisc,
            out Vector3 discTopWorld)
        {
            Vector3 restLocal = centerDisc.localPosition;
            Vector3 restWorld = centerDisc.position;
            Renderer discRenderer = centerDisc.GetComponent<Renderer>();
            float currentTopY = discRenderer != null
                ? discRenderer.bounds.max.y
                : restWorld.y + Mathf.Abs(centerDisc.lossyScale.y);
            Vector3 centerXZ = discRenderer != null
                ? discRenderer.bounds.center
                : restWorld;

            if (TryGetBoardTopY(out float boardTopY))
            {
                float deltaY = boardTopY - currentTopY;
                if (Mathf.Abs(deltaY) > 0.0001f)
                {
                    Vector3 alignedWorld = restWorld + Vector3.up * deltaY;
                    restLocal = centerDisc.parent != null
                        ? centerDisc.parent.InverseTransformPoint(alignedWorld)
                        : alignedWorld;
                }

                discTopWorld = new Vector3(centerXZ.x, boardTopY, centerXZ.z);
                return restLocal;
            }

            discTopWorld = new Vector3(centerXZ.x, currentTopY, centerXZ.z);
            return restLocal;
        }

        private bool TryGetBoardTopY(out float boardTopY)
        {
            boardTopY = 0f;
            bool found = false;
            foreach (BoardTileView tile in tilesByNode.Values)
            {
                if (tile == null)
                {
                    continue;
                }

                Renderer tileRenderer = tile.GetComponent<Renderer>();
                float topY = tileRenderer != null
                    ? tileRenderer.bounds.max.y
                    : tile.transform.position.y + Mathf.Abs(tile.transform.lossyScale.y) * 0.5f;
                if (!found || topY > boardTopY)
                {
                    boardTopY = topY;
                    found = true;
                }
            }

            return found;
        }

        private float ResolveCenterDiscDropHeight(Vector3 discTopWorld)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return centerDiscDropHeight;
            }

            float restViewportY = cam.WorldToViewportPoint(discTopWorld).y;
            float deltaViewportY = CenterDiscStartViewportY - restViewportY;
            if (deltaViewportY <= 0f)
            {
                return 0f;
            }

            if (cam.orthographic)
            {
                float upProjection = Vector3.Dot(Vector3.up, cam.transform.up);
                if (upProjection > 0.001f)
                {
                    return (deltaViewportY * (cam.orthographicSize * 2f)) / upProjection;
                }
            }

            float low = 0f;
            float high = Mathf.Max(1f, centerDiscDropHeight * 4f);
            while (cam.WorldToViewportPoint(discTopWorld + Vector3.up * high).y < CenterDiscStartViewportY &&
                   high < 1000f)
            {
                high *= 2f;
            }

            for (int iteration = 0; iteration < 24; iteration++)
            {
                float mid = (low + high) * 0.5f;
                if (cam.WorldToViewportPoint(discTopWorld + Vector3.up * mid).y < CenterDiscStartViewportY)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return (low + high) * 0.5f;
        }

        private IEnumerator PlayOpeningSequence(
            Transform outerBorder,
            Vector3 outerBorderRest,
            Transform boardRoot,
            Vector3 boardRootRest,
            Transform centerDisc,
            Vector3 centerDiscRest,
            Vector3 centerDiscStartOffset,
            float activeRiseDepth,
            bool useMeadowRiseIntro,
            List<StandeeIntroTarget> standees)
        {
            yield return null;
            while (AvgStoryPlayer.IsAnyPlaying || SceneTransitionOverlay.IsActive)
            {
                yield return null;
            }

            if (useMeadowRiseIntro && meadowIntroHoldSeconds > 0f)
            {
                float holdDuration = Mathf.Max(meadowIntroHoldSeconds, MeadowIntroMinHoldSeconds);
                float holdElapsed = 0f;
                while (holdElapsed < holdDuration)
                {
                    holdElapsed += Mathf.Min(Time.deltaTime, 0.05f);
                    yield return null;
                }
            }

            float riseDuration = Mathf.Max(
                0.05f,
                useMeadowRiseIntro
                    ? Mathf.Max(boardRiseDuration, MeadowIntroMinRiseDuration)
                    : boardRiseDuration);
            float centerLag = useMeadowRiseIntro
                ? Mathf.Min(MeadowIntroCenterDiscLagSeconds, riseDuration * 0.25f)
                : 0f;
            float centerRiseSpan = Mathf.Max(0.05f, riseDuration - centerLag);
            float riseElapsed = 0f;
            while (riseElapsed < riseDuration)
            {
                riseElapsed += Mathf.Min(Time.deltaTime, 0.05f);
                float progress = Mathf.Clamp01(riseElapsed / riseDuration);
                float eased = useMeadowRiseIntro
                    ? EaseArchitecturalRise(progress)
                    : EaseOutCubic(progress);
                float boardOffsetY = Mathf.Lerp(-activeRiseDepth, 0f, eased);

                if (outerBorder != null)
                {
                    outerBorder.localPosition = outerBorderRest + Vector3.up * boardOffsetY;
                }

                if (boardRoot != null)
                {
                    boardRoot.localPosition = boardRootRest + Vector3.up * boardOffsetY;
                }

                if (centerDisc != null)
                {
                    float centerEased;
                    if (useMeadowRiseIntro)
                    {
                        float centerProgress = Mathf.Clamp01((riseElapsed - centerLag) / centerRiseSpan);
                        centerEased = EaseCenterDiscRise(centerProgress);
                    }
                    else
                    {
                        centerEased = eased;
                    }

                    centerDisc.localPosition = Vector3.Lerp(
                        centerDiscRest + centerDiscStartOffset,
                        centerDiscRest,
                        centerEased);
                }

                yield return null;
            }

            if (outerBorder != null)
            {
                outerBorder.localPosition = outerBorderRest;
            }

            if (boardRoot != null)
            {
                boardRoot.localPosition = boardRootRest;
            }

            if (centerDisc != null)
            {
                centerDisc.localPosition = centerDiscRest;
            }

            if (centerIndicator != null && match != null)
            {
                centerIndicator.Reveal(
                    match.State.RoundNumber,
                    match.State.MonsterPhase,
                    match.State.IsEndgameActive);
                SyncStagePhaseVfx(forcePulse: true);
            }

            if (pauseBeforeStandees > 0f)
            {
                float pauseElapsed = 0f;
                while (pauseElapsed < pauseBeforeStandees)
                {
                    pauseElapsed += Mathf.Min(Time.deltaTime, 0.05f);
                    yield return null;
                }
            }

            if (standees.Count > 0)
            {
                float dropDuration = Mathf.Max(0.05f, standeeDropDuration);
                float stagger = Mathf.Max(0f, standeeStaggerSeconds);
                float totalStandeeTime = dropDuration + stagger * Mathf.Max(0, standees.Count - 1);
                float standeeElapsed = 0f;
                bool[] revealed = new bool[standees.Count];
                bool[] bounced = new bool[standees.Count];

                while (standeeElapsed < totalStandeeTime)
                {
                    standeeElapsed += Mathf.Min(Time.deltaTime, 0.05f);
                    for (int index = 0; index < standees.Count; index++)
                    {
                        StandeeIntroTarget entry = standees[index];
                        if (entry.Token == null)
                        {
                            continue;
                        }

                        float localTime = standeeElapsed - index * stagger;
                        if (localTime < 0f)
                        {
                            continue;
                        }

                        if (!revealed[index])
                        {
                            revealed[index] = true;
                            SetStandeeRenderersEnabled(entry.Renderers, true);
                        }

                        float progress = Mathf.Clamp01(localTime / dropDuration);
                        float offsetY = EvaluateStandeeDropOffset(
                            progress,
                            standeeDropHeight,
                            standeeBounceHeight);
                        entry.Token.transform.position = entry.RestPosition + Vector3.up * offsetY;

                        // 立牌精确触底瞬间（与 EvaluateStandeeDropOffset 的触地点同步）触发对应 Home 石阶弹性压沉回弹
                        if (!bounced[index] && progress >= StandeeDropImpactPoint)
                        {
                            bounced[index] = true;
                            int pid = entry.Token.PlayerId;
                            if (match != null && pid >= 0 && pid < match.State.Players.Count)
                            {
                                int seatNode = match.State.Players[pid].CurrentNode;
                                if (tilesByNode.TryGetValue(seatNode, out BoardTileView homeTile) && homeTile != null)
                                {
                                    homeTile.TriggerLandingBounce(Vector3.zero, OpeningHomeDropBounceIntensity, null);
                                }
                            }
                        }
                    }

                    yield return null;
                }

                for (int index = 0; index < standees.Count; index++)
                {
                    StandeeIntroTarget entry = standees[index];
                    if (entry.Token == null)
                    {
                        continue;
                    }

                    SetStandeeRenderersEnabled(entry.Renderers, true);
                    entry.Token.transform.position = entry.RestPosition;
                }
            }

            activeOpeningState = null;
            playingOpeningAnimation = false;
            isMoving = false;
            ActivateCurrentPlayer();
            UpdateHudStatus();
            hud?.ShowOpeningHints();
        }

        private static void SetStandeeRenderersEnabled(List<Renderer> renderers, bool enabled)
        {
            if (renderers == null)
            {
                return;
            }

            for (int index = 0; index < renderers.Count; index++)
            {
                if (renderers[index] != null)
                {
                    renderers[index].enabled = enabled;
                }
            }
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        private static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.5f)
            {
                return 4f * t * t * t;
            }

            float f = -2f * t + 2f;
            return 1f - (f * f * f) * 0.5f;
        }

        private static float EaseOutQuart(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            float inv2 = inv * inv;
            return 1f - inv2 * inv2;
        }

        /// <summary>
        /// 草坪抬升开场建筑缓动：零初速平滑脱离草坪、中段稳重上升、末段柔缓阻尼锁位。
        /// </summary>
        private static float EaseArchitecturalRise(float t)
        {
            t = Mathf.Clamp01(t);
            float weight = 0.35f * Mathf.SmoothStep(0f, 1f, t);
            return Mathf.Lerp(EaseInOutCubic(t), EaseOutQuart(t), weight);
        }

        /// <summary>
        /// 中心圆柱滞后抬升缓动：略微紧凑，与石阶环在终点同刻齐平锁位。
        /// </summary>
        private static float EaseCenterDiscRise(float t)
        {
            t = Mathf.Clamp01(t);
            float weight = 0.48f * Mathf.SmoothStep(0f, 1f, t);
            return Mathf.Lerp(EaseInOutCubic(t), EaseOutQuart(t), weight);
        }

        private static float EvaluateStandeeDropOffset(
            float progress,
            float dropHeight,
            float bounceHeight)
        {
            if (progress <= StandeeDropImpactPoint)
            {
                float fallT = progress / StandeeDropImpactPoint;
                return Mathf.Lerp(dropHeight, 0f, fallT * fallT * fallT);
            }

            if (bounceHeight <= 0f)
            {
                return 0f;
            }

            float bounceT = (progress - StandeeDropImpactPoint) / (1f - StandeeDropImpactPoint);
            return Mathf.Sin(bounceT * Mathf.PI) * bounceHeight;
        }

        private void ConfigureCameraMap()
        {
            if (cameraController == null || tilesByNode.Count == 0)
            {
                return;
            }

            bool hasBounds = false;
            Bounds bounds = default;
            foreach (BoardTileView tile in tilesByNode.Values)
            {
                if (tile == null)
                {
                    continue;
                }

                Renderer renderer = tile.GetComponent<Renderer>();
                Bounds tileBounds = renderer != null
                    ? renderer.bounds
                    : new Bounds(tile.transform.position, Vector3.one);
                if (!hasBounds)
                {
                    bounds = tileBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(tileBounds);
                }
            }

            if (hasBounds)
            {
                Vector3 overviewFocus = new Vector3(
                    bounds.center.x,
                    bounds.max.y,
                    bounds.center.z);
                Transform centerDisc = transform.Find(BoardCenterDisc.ObjectName);
                if (centerDisc != null)
                {
                    Renderer discRenderer = centerDisc.GetComponent<Renderer>();
                    if (discRenderer != null)
                    {
                        Bounds discBounds = discRenderer.bounds;
                        overviewFocus = new Vector3(
                            discBounds.center.x,
                            discBounds.max.y,
                            discBounds.center.z);
                    }
                    else
                    {
                        overviewFocus = centerDisc.position +
                            Vector3.up * Mathf.Abs(centerDisc.lossyScale.y);
                    }
                }

                cameraController.SetMapBounds(bounds, overviewFocus);
            }
        }

        private void SyncStagePhaseVfx(bool forcePulse = false)
        {
            if (match == null)
            {
                return;
            }

            centerPhaseRing?.SetState(
                match.State.RoundNumber,
                match.State.MonsterPhase,
                match.State.IsEndgameActive,
                forcePulse);
            atmosphereVfx?.SetPhase(
                match.State.MonsterPhase,
                match.State.IsEndgameActive);
        }

        private void TriggerWarpBurstVfx(PlayerTeleportedEvent teleport)
        {
            if (warpEffects == null || teleport == null)
            {
                return;
            }

            tilesByNode.TryGetValue(teleport.FromNodeId, out BoardTileView fromTile);
            tilesByNode.TryGetValue(teleport.ToNodeId, out BoardTileView toTile);
            warpEffects.PlayWarpBurst(fromTile, toTile);
        }

        private void TriggerWarpArrivalBounce(int targetNodeId, BoardPlayerToken riderToken)
        {
            if (tilesByNode.TryGetValue(targetNodeId, out BoardTileView toTile) && toTile != null)
            {
                toTile.TriggerLandingBounce(
                    Vector3.zero,
                    WarpArrivalBounceIntensity,
                    riderToken != null ? riderToken.transform : null);
            }
        }

        private void RefreshCenterRuntimeVisuals()
        {
            BoardCenterRing[] rings =
                GetComponentsInChildren<BoardCenterRing>(true);
            for (int index = 0; index < rings.Length; index++)
            {
                if (rings[index] != null)
                {
                    rings[index].Rebuild();
                }
            }

            BoardCenterShadowMask[] shadows =
                GetComponentsInChildren<BoardCenterShadowMask>(true);
            for (int index = 0; index < shadows.Length; index++)
            {
                if (shadows[index] != null)
                {
                    shadows[index].Rebuild();
                }
            }

            BoardOuterBorder[] borders =
                GetComponentsInChildren<BoardOuterBorder>(true);
            for (int index = 0; index < borders.Length; index++)
            {
                if (borders[index] != null)
                {
                    borders[index].Rebuild();
                }
            }
        }

        /// <summary>设置：镜头是否跟随当前行动的棋子（GameSettings.CameraFollow）。</summary>
        public void SetCameraFollow(bool enabled)
        {
            cameraFollowEnabled = enabled;
            if (match == null || match.IsFinished)
            {
                return;
            }

            if (!enabled)
            {
                cameraController?.SetFollowTarget(null);
                return;
            }

            if (!tokensByPlayer.TryGetValue(match.State.CurrentPlayer.Id, out BoardPlayerToken token)
                || token == null
                || cameraController == null)
            {
                return;
            }

            // token == null 走的是 Unity 重载的 ==：棋子所在的场景已经卸载时这里为 true，
            // 不加这个判断就会去读 token.transform 并抛 MissingReferenceException。
            cameraController.SetFollowTarget(token.transform);
        }

        /// <summary>人类席位；卡槽带始终显示这一位玩家的牌。</summary>
        public MatchPlayerState HumanPlayer => match == null
            ? null
            : match.State.Players[humanPlayerId];

        public MonsterPhase CurrentMonsterPhase =>
            match == null ? MonsterPhase.Early : match.State.MonsterPhase;

        public bool IsEndgameActive =>
            match != null && match.State.IsEndgameActive;

        /// <summary>棋盘上的全部地块（悬停说明用；运行时生成的板也能取到）。</summary>
        public IReadOnlyCollection<BoardTileView> Tiles => tilesByNode.Values;
        public IReadOnlyList<GameEvent> MatchEventHistory => match != null ? match.Events.History : null;
        public bool IsCardBandDragging => hud != null && hud.IsCardBandDragging;

        /// <summary>跨区移动 / 同排重排（R-TURN-002 免费动作）。返回 false 表示被拒绝。</summary>
        public bool SubmitCardMove(int cardUid, bool toBattle, int column)
        {
            if (match == null || match.IsFinished || onlineHostDisconnected || (isOnlineMatch && commandBus == null))
            {
                return false;
            }

            if (hud != null && (hud.IsCardAdjustmentLocked || hud.IsPaused))
            {
                return false;
            }

            if (isOnlineMatch)
            {
                commandBus.RequestCommand(new MoveCardCommand(humanPlayerId, cardUid, toBattle, column));
                return true;
            }

            try
            {
                SubmitOfflineCommand(new MoveCardCommand(humanPlayerId, cardUid, toBattle, column));
            }
            catch (System.InvalidOperationException error)
            {
                hud?.SetMatchStatus(string.Concat("珍宝放不下：", error.Message));
                return false;
            }

            UpdateHudStatus();
            RefreshActiveAcquisitionPanels();
            return true;
        }

        /// <summary>卡牌叠换位置（支持等宽互换、2c/3c 按自身位置替换单张或多张小卡并保留空位，以及非对称显式落位）。返回 false 表示被拒绝。</summary>
        public bool SubmitCardSwap(
            int cardUid,
            System.Collections.Generic.IReadOnlyList<int> targetCardUids,
            int targetColumn = -1,
            int displacedTargetColumn = -1)
        {
            if (match == null || match.IsFinished || onlineHostDisconnected || (isOnlineMatch && commandBus == null))
            {
                return false;
            }

            if (hud != null && (hud.IsCardAdjustmentLocked || hud.IsPaused))
            {
                return false;
            }

            if (isOnlineMatch)
            {
                commandBus.RequestCommand(new SwapCardsCommand(
                    humanPlayerId,
                    cardUid,
                    targetCardUids,
                    targetColumn,
                    displacedTargetColumn));
                return true;
            }

            try
            {
                SubmitOfflineCommand(new SwapCardsCommand(
                    humanPlayerId,
                    cardUid,
                    targetCardUids,
                    targetColumn,
                    displacedTargetColumn));
            }
            catch (System.InvalidOperationException error)
            {
                hud?.SetMatchStatus(string.Concat("无法替换：", error.Message));
                return false;
            }

            UpdateHudStatus();
            RefreshActiveAcquisitionPanels();
            return true;
        }

        /// <summary>拖进出售区松手 = 立即出售，无确认无撤销（UI-4.1.1）。返回 false 表示无法出售。</summary>
        public bool SubmitSellCard(int cardUid)
        {
            if (match == null)
            {
                return false;
            }

            if (match.IsFinished || onlineHostDisconnected || (isOnlineMatch && commandBus == null))
            {
                if (match.IsFinished)
                {
                    hud?.SetMatchStatus("对局已经结束，不能再出售珍宝。");
                }

                return false;
            }

            if (hud != null && (hud.IsCardAdjustmentLocked || hud.IsPaused))
            {
                return false;
            }

            if (isOnlineMatch)
            {
                commandBus.RequestCommand(new SellCardCommand(humanPlayerId, cardUid));
                return true;
            }

            int eventStart = match.Events.History.Count;
            try
            {
                SubmitOfflineCommand(new SellCardCommand(humanPlayerId, cardUid));
            }
            catch (System.InvalidOperationException error)
            {
                hud?.SetMatchStatus(string.Concat("出售失败：", error.Message));
                return false;
            }

            CardSoldEvent sold = match.Events.History
                .Skip(eventStart)
                .OfType<CardSoldEvent>()
                .LastOrDefault();
            string soldName = sold == null
                ? "珍宝"
                : CardDatabase.Instance.Get(sold.CardId).DisplayName;
            int refund = sold == null ? 0 : sold.Shards;

            hud?.RefreshCardBand(HumanPlayer);
            UpdateHudStatus(string.Concat(
                "玩家 ",
                (humanPlayerId + 1).ToString(),
                " 出售 ",
                soldName,
                "  +",
                refund.ToString(),
                " 碎片"));
            RefreshActiveAcquisitionPanels();
            return true;
        }

        public void RefreshCardBand()
        {
            hud?.RefreshCardBand(HumanPlayer);
        }

        public void BeginTearCurrencyHold(int preSellShards)
        {
            hud?.HoldTopLeftCurrencyForTear(preSellShards);
        }

        public void ReleaseTearCurrencyHold()
        {
            hud?.ReleaseTopLeftCurrencyAfterTear();
        }

        /// <summary>
        /// 开发者图鉴发牌入口：只发给本地真人，不推进当前阶段或回合。
        /// </summary>
        public string GrantDeveloperCard(string cardId)
        {
            if (isOnlineMatch)
            {
                return "联机模式下禁用开发者指令";
            }

            if (!GameSettings.DeveloperMode)
            {
                return "开发者模式未开启";
            }

            if (match == null || HumanPlayer == null)
            {
                return "当前没有可接收珍宝的玩家";
            }

            if (match.IsFinished)
            {
                return "对局已经结束";
            }

            if (!CardDatabase.Instance.TryGet(cardId, out CardDefinition definition))
            {
                return "未知珍宝：" + cardId;
            }

            int eventStart = match.Events.History.Count;
            try
            {
                match.Submit(new GrantCardCommand(humanPlayerId, cardId));
            }
            catch (InvalidOperationException error)
            {
                string failure = string.Concat("获得失败：", error.Message);
                hud?.SetMatchStatus(failure);
                return failure;
            }

            CardUpgradedEvent upgraded = match.Events.History
                .Skip(eventStart)
                .OfType<CardUpgradedEvent>()
                .LastOrDefault();
            CardDefinition resultDefinition = upgraded == null
                ? definition
                : CardDatabase.Instance.Get(upgraded.UpgradedId);
            string message = upgraded == null
                ? string.Concat("已获得【", definition.DisplayName, "】")
                : string.Concat(
                    "已升级为【",
                    resultDefinition == null ? upgraded.UpgradedId : resultDefinition.DisplayName,
                    "】");
            hud?.ShowCards(HumanPlayer);
            hud?.RefreshPlayerPanels(match.State);
            hud?.PumpEvents(match);
            hud?.RefreshFieldInfo(match.State, mapDisplayName);
            RefreshActiveAcquisitionPanels();
            UpdateHudStatus(message);
            return message;
        }

        /// <summary>
        /// 开发者快捷数值修改入口：右键左上角信息栏 G/P 直接设置碎片数或胜场，不推进回合。
        /// </summary>
        public bool SetDeveloperPlayerStats(int playerId, int? shards = null, int? wins = null)
        {
            if (isOnlineMatch)
            {
                return false;
            }

            if (!GameSettings.DeveloperMode || match == null || match.IsFinished)
            {
                return false;
            }

            try
            {
                match.Submit(new SetPlayerStatsCommand(playerId, shards, wins));
            }
            catch (System.Exception error)
            {
                hud?.SetMatchStatus("修改失败：" + error.Message);
                return false;
            }

            string msg = shards.HasValue
                ? $"开发者修改：玩家 {playerId + 1} 碎片设为 {Mathf.Max(0, shards.Value)}"
                : (wins.HasValue
                    ? $"开发者修改：玩家 {playerId + 1} 胜场设为 {Mathf.Max(0, wins.Value)}"
                    : string.Empty);

            hud?.RefreshPlayerPanels(match.State);
            hud?.PumpEvents(match);
            hud?.RefreshFieldInfo(match.State, mapDisplayName);
            if (!string.IsNullOrEmpty(msg))
            {
                UpdateHudStatus(msg);
            }

            return true;
        }

        public string TriggerDeveloperEvent(MatchEventKind kind)
        {
            if (isOnlineMatch)
            {
                return "联机模式下禁用开发者事件";
            }

            if (!TryValidateDeveloperEventIdle(out string error))
            {
                return error;
            }

            try
            {
                match.Submit(new TriggerDeveloperEventCommand(humanPlayerId, kind));
            }
            catch (System.Exception exception)
            {
                return "呼出事件失败：" + exception.Message;
            }

            ResolveDeferredCorePhase();
            string title = MatchEventCatalog.Get(kind).Title;
            UpdateHudStatus("开发者呼出事件：" + title);
            return null;
        }

        public string TriggerDeveloperEndgame(bool startCombatImmediately)
        {
            if (isOnlineMatch)
            {
                return "联机模式下禁用开发者终局指令";
            }

            if (!TryValidateDeveloperEventIdle(out string error))
            {
                return error;
            }

            if (!startCombatImmediately)
            {
                try
                {
                    match.Submit(new TriggerDeveloperEndgameCommand(humanPlayerId, false));
                }
                catch (System.Exception exception)
                {
                    return "呼出终局异变失败：" + exception.Message;
                }

                hud?.ShowCards(HumanPlayer);
                UpdateHudStatus("开发者触发：Lv.6 终局异变");
                return null;
            }

            StartCoroutine(TriggerDeveloperEndgameCombatRoutine());
            return null;
        }

        private bool TryValidateDeveloperEventIdle(out string error)
        {
            if (!GameSettings.DeveloperMode)
            {
                error = "开发者模式未开启";
                return false;
            }

            if (match == null || HumanPlayer == null)
            {
                error = "当前没有进行中的对局";
                return false;
            }

            if (match.IsFinished)
            {
                error = "对局已经结束";
                return false;
            }

            if (isMoving ||
                awaitingFork ||
                awaitingNormaChoice ||
                awaitingRewardChoice ||
                awaitingShop ||
                awaitingEvent ||
                awaitingEventTarget ||
                awaitingEncounterAcceptance ||
                match.State.Phase != MatchPhase.AwaitRoll ||
                !IsHumanSeat(match.State.CurrentPlayer))
            {
                error = "请在当前回合未掷骰前空闲时呼出事件";
                return false;
            }

            error = null;
            return true;
        }

        private IEnumerator TriggerDeveloperEndgameCombatRoutine()
        {
            isMoving = true;
            deferVictoryOverlay = true;
            hud?.SetDiceInteractable(false);

            try
            {
                match.Submit(new TriggerDeveloperEndgameCommand(humanPlayerId, true));
            }
            catch (System.Exception exception)
            {
                deferVictoryOverlay = false;
                isMoving = false;
                hud?.SetDiceInteractable(
                    !match.IsFinished &&
                    IsHumanSeat(match.State.CurrentPlayer) &&
                    match.State.Phase == MatchPhase.AwaitRoll);
                hud?.SetMatchStatus("呼出终局战斗失败：" + exception.Message);
                yield break;
            }

            hud?.ShowCards(HumanPlayer);
            UpdateHudStatus("开发者触发：直面终局「???」");

            yield return ResolvePendingCombatLoop(
                humanPlayerId,
                HumanPlayer,
                countdownPlayedForDefenderId: -1);

            deferVictoryOverlay = false;
            isMoving = false;
            hud?.SetDiceInteractable(
                !match.IsFinished &&
                !awaitingRewardChoice &&
                !awaitingShop &&
                IsHumanSeat(match.State.CurrentPlayer) &&
                match.State.Phase == MatchPhase.AwaitRoll);
            UpdateHudStatus();
        }

        public void RollDice()
        {
            RollDice(null);
        }

        /// <summary>调试入口：跳过随机 D6，并按指定值执行完整移动流程。</summary>
        public void DebugRollDice(int steps)
        {
#if UNITY_EDITOR
            if (steps < 1 || steps > 99)
            {
                return;
            }

            RollDice(steps);
#endif
        }

        private void RollDice(int? forcedSteps)
        {
            if (isMoving || awaitingFork || awaitingLocalCommandCommit || match == null)
            {
                return;
            }

            ResolveDeferredCorePhase();
            if (match.IsFinished)
            {
                hud?.SetDiceInteractable(false);
                return;
            }

            if (match.State.Phase != MatchPhase.AwaitRoll)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            if (isOnlineMatch)
            {
                if (!IsLocalHumanSeat(player))
                {
                    return;
                }

                // 若上一回合动画刚结束且确认包尚待发送，先立即冲刷再发起新回合 RollCommand。
                TickOnlineTurnPresentation();
                awaitingLocalCommandCommit = true;
                hud?.SetDiceInteractable(false);
                commandBus.RequestCommand(new RollCommand(player.Id));
                return;
            }

            int eventStart = match.Events.History.Count;
            SubmitOfflineCommand(
                forcedSteps.HasValue
                    ? (IMatchCommand)new DebugRollCommand(player.Id, forcedSteps.Value)
                    : new RollCommand(player.Id));
            int roll = match.State.LastRoll;
            DiceRolledEvent diceEvent = match.Events.History
                .Skip(eventStart)
                .OfType<DiceRolledEvent>()
                .LastOrDefault();
            int displayDice = !forcedSteps.HasValue && diceEvent != null
                ? diceEvent.RawValue
                : roll;
            int appliedMod = !forcedSteps.HasValue && diceEvent != null
                ? diceEvent.AppliedModifier
                : 0;
            hud?.SetDiceResult(displayDice, appliedMod);
            hud?.SetDiceModifier(GetActiveRollModifier(player));
            string rollModSuffix = appliedMod > 0
                ? string.Concat("+", appliedMod.ToString(), " → 前进 ", roll.ToString())
                : string.Empty;
            UpdateHudStatus(
                forcedSteps.HasValue
                    ? $"调试前进 {roll}"
                    : $"掷出 {displayDice}{rollModSuffix}");

            PlayerImmobilizedEvent immobilized = match.Events.History
                .Skip(eventStart)
                .OfType<PlayerImmobilizedEvent>()
                .LastOrDefault();
            if (immobilized != null)
            {
                UpdateHudStatus(string.Concat(
                    "铁丝网禁行 · 掷出 ",
                    roll.ToString(),
                    " · 剩余 ",
                    immobilized.RoundsLeft.ToString(),
                    " 回合"));
                StartCoroutine(FinishImmobilizedAfterDiceRoutine(isOnline: false));
                return;
            }

            StartCoroutine(PlanAndSubmitMove(player.Id, roll));
        }

        private IEnumerator WaitForDiceRollAnimation()
        {
            if (hud == null || !hud.IsDiceRolling)
            {
                yield break;
            }

            float elapsed = 0f;
            while (hud != null && hud.IsDiceRolling && elapsed < 1.5f)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // 骰子定格后留极短顿挫，让玩家看清点数再起步
            if (elapsed > 0f)
            {
                yield return new WaitForSeconds(0.10f);
            }
        }

        private IEnumerator FinishImmobilizedAfterDiceRoutine(bool isOnline)
        {
            isMoving = true;
            hud?.SetDiceInteractable(false);
            yield return WaitForDiceRollAnimation();
            isMoving = false;
            automaticTurn = false;
            if (isOnline)
            {
                TickOnlineTurnPresentation();
            }

            ActivateCurrentPlayer();
        }

        public void SelectFork(int index)
        {
            if (!awaitingFork || index < 0 || index >= pendingForkEdges.Count)
            {
                return;
            }

            pendingForkSelection = index;
        }

        private void BuildSceneLookup()
        {
            tilesByNode.Clear();
            tokensByPlayer.Clear();

            foreach (BoardTileView tile in GetComponentsInChildren<BoardTileView>(true))
            {
                tilesByNode[UnityMapGraphFactory.NodeId(tile.Row, tile.Column)] = tile;
            }

            foreach (BoardPlayerToken token in GetComponentsInChildren<BoardPlayerToken>(true))
            {
                tokensByPlayer[token.PlayerId] = token;
            }
        }

        private void BindHud()
        {
            hud = FindObjectOfType<BoardHudController>();
            if (hud != null)
            {
                hud.BindGameplayController(this);
            }
        }

        private IEnumerator PlanAndSubmitMove(
            int playerId,
            int steps,
            CpuDecision plan = null)
        {
            isMoving = true;
            hud?.SetDiceInteractable(false);
            yield return WaitForDiceRollAnimation();
            cameraController?.SetPlayerMoving(true);

            MatchPlayerState movingPlayer = match.State.CurrentPlayer;
            bool automaticPlayer = automaticTurn && !IsHumanSeat(movingPlayer);
            int current = movingPlayer.CurrentNode;
            int previous = movingPlayer.LastArrivalNode;
            List<int> forkDirections = new List<int>();
            int encounterNode = -1;
            bool avoidEncounter = false;
            int countdownPlayedForDefenderId = -1;
            HomeUpgradeChoice homeUpgradeChoice = HomeUpgradeChoice.Auto;
            bool deferHomeUpgrade = false;
            int[] plannedForks = plan != null ? plan.ForkDirections : null;
            int plannedForkCursor = 0;
            int targetNodeId = plan != null ? plan.NodeId : -1;

            for (int step = 0; step < steps; step++)
            {
                MapNode node = graph.GetNode(current);
                IReadOnlyList<int> legalEdges = match.LegalNextNodes(current, previous);
                if (legalEdges.Count == 0)
                {
                    break;
                }

                int selectedEdgeIndex;
                if (legalEdges.Count == 1)
                {
                    selectedEdgeIndex = 0;
                }
                else if (automaticPlayer)
                {
                    // CPU 走 AI 规划好的岔路；没规划（无 CPU 测试模式）时取合法列表第一项。
                    selectedEdgeIndex =
                        plannedForks != null && plannedForkCursor < plannedForks.Length
                            ? plannedForks[plannedForkCursor]
                            : 0;
                    if (selectedEdgeIndex < 0 || selectedEdgeIndex >= legalEdges.Count)
                    {
                        selectedEdgeIndex = 0;
                    }

                    plannedForkCursor++;
                    forkDirections.Add(selectedEdgeIndex);
                }
                else
                {
                    pendingForkEdges.Clear();
                    pendingForkEdges.AddRange(legalEdges);
                    pendingForkSelection = -1;
                    awaitingFork = true;

                    cameraController?.EnterForkZoom(
                        activeToken != null ? activeToken.transform : null);
                    hud?.ShowForkChoices(
                        CreateForkChoices(current, previous, legalEdges, steps - step),
                        SelectFork);

                    while (pendingForkSelection < 0)
                    {
                        yield return null;
                    }

                    selectedEdgeIndex = pendingForkSelection;
                    awaitingFork = false;
                    hud?.HideForkChoices();
                    cameraController?.ExitForkZoom();
                    forkDirections.Add(selectedEdgeIndex);
                }

                int next = legalEdges[selectedEdgeIndex];
                BoardTileView fromTile = tilesByNode[current];
                BoardTileView toTile = tilesByNode[next];
                bool isFinalStepBounce = (step == steps - 1) || (targetNodeId >= 0 && next == targetNodeId);
                UpdateHudStatus(
                    $"掷出 {match.State.LastRoll}  ·  移动 {step + 1}/{steps}");
                yield return AnimateStep(activeToken, fromTile, toTile, isFinalStepBounce);

                previous = current;
                current = next;
                Vector2Int currentCell =
                    UnityMapGraphFactory.CellFromNodeId(current);
                activeToken.SetBoardCell(currentCell.x, currentCell.y);

                if (targetNodeId >= 0 && current == targetNodeId)
                {
                    break;
                }

                MapNode currentNode = graph.GetNode(current);
                bool hitRoadblock = match.State.TrapsAt(current)
                    .Any(trap => trap.Kind == BoardTrapKind.ForcedStop);
                if (hitRoadblock)
                {
                    targetNodeId = current;
                    if (!automaticPlayer && IsHumanSeat(movingPlayer) && hud != null)
                    {
                        int remainingSteps = steps - (step + 1);
                        string roadblockBody = remainingSteps > 0
                            ? $"在 {TileDisplayName(currentNode)} 遭遇路障，剩余 {remainingSteps} 步无法继续前进，被迫停在此处。"
                            : $"在 {TileDisplayName(currentNode)} 遭遇路障，被迫停在此处。";
                        bool confirmed = false;
                        if (hud.ShowRoadblockPrompt(
                                () => confirmed = true,
                                "被拦住去路",
                                roadblockBody,
                                "确定"))
                        {
                            while (!confirmed)
                            {
                                yield return null;
                            }
                        }
                    }
                    else
                    {
                        UpdateHudStatus($"被拦住去路 · 停在 {TileDisplayName(currentNode)}");
                    }
                }

                bool isFinalStep = hitRoadblock || step + 1 >= steps;
                bool isHomeTile = currentNode.TileType == TileType.Home;
                bool isOwnHome = isHomeTile && currentNode.OwnerPlayerId == movingPlayer.Id;
                bool canStopAtHome = isOwnHome || (isHomeTile && isFinalStep);
                List<MatchPlayerState> defenders = FindPlayersAtNode(
                    current,
                    movingPlayer.Id);
                MatchPlayerState defender = defenders.FirstOrDefault();

                bool endgameActive = match.State.IsEndgameActive;

                // 1. 先判断是否遭遇其他玩家并选择是否开战（无论是否 Home 格）；全图异变后跳过。
                if (!endgameActive && !automaticPlayer && defender != null && hud != null)
                {
                    if (!isFinalStep)
                    {
                        bool fight = true;
                        bool answered = false;
                        string passingBody = defenders.Count > 1
                            ? string.Concat(
                                "同格有 ",
                                defenders.Count.ToString(),
                                " 名其他玩家。开战后将按 ",
                                string.Join(
                                    " → ",
                                    defenders.Select(player => "P" + (player.Id + 1).ToString())),
                                " 的顺序逐个结算。")
                            : null;
                        if (hud.ShowPlayerEncounter(
                                movingPlayer,
                                defender,
                                () =>
                                {
                                    fight = true;
                                    answered = true;
                                },
                                () =>
                                {
                                    fight = false;
                                    answered = true;
                                },
                                subtitle: passingBody,
                                startCountdownOnAccept: !isOnlineMatch))
                        {
                            while (!answered)
                            {
                                yield return null;
                            }
                        }

                        if (fight)
                        {
                            targetNodeId = current;
                            encounterNode = current;
                            avoidEncounter = false;
                            countdownPlayedForDefenderId = isOnlineMatch ? -1 : defender.Id;
                            if (isHomeTile && !canStopAtHome)
                            {
                                homeUpgradeChoice = HomeUpgradeChoice.Decline;
                            }
                            UpdateHudStatus("停下开战  ·  玩家 " + (defender.Id + 1).ToString());
                        }
                        else if ((!canStopAtHome || movingPlayer.Level >= 6) &&
                                 !match.CanVoluntarilyStopAt(movingPlayer, currentNode, match.State.LastRoll))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        // 正好停在别人所在的格子上：应战之外还给一个「避开」——不结算战斗、两人同格（R-MOVE-009）。
                        encounterNode = current;
                        bool avoid = false;
                        bool onMonsterTile = currentNode.TileType == TileType.Monster ||
                                             currentNode.TileType == TileType.Boss;
                        string encounterBody;
                        if (defenders.Count > 1)
                        {
                            encounterBody = string.Concat(
                                "同格有 ",
                                defenders.Count.ToString(),
                                " 名其他玩家。开战后将按 ",
                                string.Join(
                                    " → ",
                                    defenders.Select(player => "P" + (player.Id + 1).ToString())),
                                " 的顺序逐个结算",
                                onMonsterTile ? "，全部 PvP 结束后再打野怪。" : "。");
                        }
                        else
                        {
                            encounterBody = onMonsterTile
                                ? string.Concat(
                                    "玩家 ",
                                    (movingPlayer.Id + 1).ToString(),
                                    " 与玩家 ",
                                    (defender.Id + 1).ToString(),
                                    " 在怪物地块相遇。应战会先与玩家战斗，再触发与野怪的战斗；避开则只触发野怪战斗。")
                                : string.Concat(
                                    "玩家 ",
                                    (movingPlayer.Id + 1).ToString(),
                                    " 停在玩家 ",
                                    (defender.Id + 1).ToString(),
                                    " 所在的地块。开战会立刻结算这场战斗；避开则两人同格，这一回合就结束。");
                        }
                        awaitingEncounterAcceptance = hud.ShowPlayerEncounter(
                            movingPlayer,
                            defender,
                            () =>
                            {
                                avoid = false;
                                awaitingEncounterAcceptance = false;
                            },
                            () =>
                            {
                                avoid = true;
                                awaitingEncounterAcceptance = false;
                            },
                            "避开",
                            encounterBody,
                            startCountdownOnAccept: !isOnlineMatch);
                        while (awaitingEncounterAcceptance)
                        {
                            yield return null;
                        }

                        avoidEncounter = avoid;
                        if (avoid)
                        {
                            UpdateHudStatus(
                                "避开  ·  玩家 " + (defender.Id + 1).ToString() + "  ·  两人同格");
                        }
                        else
                        {
                            targetNodeId = current;
                            countdownPlayedForDefenderId = isOnlineMatch ? -1 : defender.Id;
                        }
                    }
                }

                // 2. 战斗判断结束后：若刚刚选择了开战，则先结算战斗并在战后再按最新碎片/胜场弹出升级窗口；
                // 否则立即核对玩家持有的碎片和胜场并弹出升级窗口。
                // 自家 Home 经过或抵达都可停留升级；他人 Home 只有抵达（isFinalStep）才可停留升级。
                if (!endgameActive && !automaticPlayer && canStopAtHome && movingPlayer.Level < 6)
                {
                    if (encounterNode == current && !avoidEncounter)
                    {
                        deferHomeUpgrade = true;
                        break;
                    }

                    bool stoppingAtHome = isFinalStep;
                    HomeUpgradeChoice chosenUpgrade = HomeUpgradeChoice.Decline;
                    yield return PromptHomeUpgradeDecision(
                        movingPlayer,
                        currentNode,
                        stoppingAtHome,
                        value => chosenUpgrade = value);

                    if (chosenUpgrade == HomeUpgradeChoice.SpendShards ||
                        chosenUpgrade == HomeUpgradeChoice.SpendWins)
                    {
                        homeUpgradeChoice = chosenUpgrade;
                        targetNodeId = current;
                        if (defender != null)
                        {
                            avoidEncounter = true;
                        }

                        UpdateHudStatus(
                            current == movingPlayer.HomeNode
                                ? "停在自己的家  ·  升级结算"
                                : "停在 Home  ·  升级结算");
                        break;
                    }

                    if (stoppingAtHome)
                    {
                        homeUpgradeChoice = HomeUpgradeChoice.Decline;
                        if (defender != null)
                        {
                            avoidEncounter = true;
                        }

                        break;
                    }

                    // 经过 Home 且选择继续前进：清除临时状态继续走剩余步数
                    avoidEncounter = false;
                    continue;
                }

                if (encounterNode == current)
                {
                    break;
                }

                if (!endgameActive &&
                    !automaticPlayer &&
                    !isFinalStep &&
                    !(isHomeTile && canStopAtHome) &&
                    hud != null &&
                    match.CanVoluntarilyStopAt(movingPlayer, currentNode, match.State.LastRoll))
                {
                    bool stopHere = false;
                    yield return PromptTileStopDecision(
                        currentNode,
                        steps - (step + 1),
                        value => stopHere = value);
                    if (stopHere)
                    {
                        targetNodeId = current;
                        if (defender != null)
                        {
                            avoidEncounter = true;
                        }

                        UpdateHudStatus($"停在 {TileDisplayName(currentNode)}");
                        break;
                    }
                }

                if (!hitRoadblock && !isFinalStep)
                {
                    continue;
                }

                break;
            }

            deferVictoryOverlay = true;
            MoveCommand moveCommand = new MoveCommand(
                playerId,
                targetNodeId: targetNodeId >= 0
                    ? targetNodeId
                    : encounterNode >= 0 ? encounterNode : (int?)null,
                forkDirections: forkDirections,
                avoidEncounter: avoidEncounter,
                homeUpgradeChoice: homeUpgradeChoice,
                deferHomeUpgrade: deferHomeUpgrade,
                deferCombat: true);

            if (isOnlineMatch)
            {
                localPreAnimatedMovePlayerId = playerId;
                pendingOnlineCountdownDefenderId = countdownPlayedForDefenderId;
                // 本地预动画已经结束；必须释放移动锁，committed MoveCommand 才能被消费。
                // 按命令归属方分别置本地人类锁或房主 CPU 锁，确保消费时精准解锁。
                cameraController?.SetPlayerMoving(false);
                isMoving = false;
                if (IsLocalHumanSeat(movingPlayer))
                {
                    awaitingLocalCommandCommit = true;
                }
                else if (commandBus.IsHost && IsCpuSeat(movingPlayer))
                {
                    BeginCpuCommandInFlight(playerId);
                }

                commandBus.RequestCommand(moveCommand);
                yield break;
            }

            int eventStart = match.Events.History.Count;
            SubmitOfflineCommand(moveCommand);

            List<GameEvent> turnEvents = match.Events.History
                .Skip(eventStart)
                .ToList();
            List<DeferredCombatSlice> turnCombatSlices = DeferCombatSlices(turnEvents, eventStart, movingPlayer);

            PlayerTeleportedEvent teleport = turnEvents
                .OfType<PlayerTeleportedEvent>()
                .LastOrDefault();
            if (teleport != null)
            {
                TriggerWarpBurstVfx(teleport);
                // R-MOVE-006：只有移动结束后停在这格才传送；目标在其余传送格里随机。
                UpdateHudStatus(string.Concat(
                    "传送 ",
                    NodeLabel(teleport.FromNodeId),
                    " → ",
                    NodeLabel(teleport.ToNodeId)));
                Debug.Log(string.Concat(
                    "[Board] warp p",
                    (movingPlayer.Id + 1).ToString(),
                    ": ",
                    NodeLabel(teleport.FromNodeId),
                    " -> ",
                    NodeLabel(teleport.ToNodeId)));

                if (hud != null)
                {
                    yield return hud.FadeOutForWarp(1f);
                }
                else
                {
                    yield return new WaitForSeconds(1f);
                }

                Vector2Int warpCell = UnityMapGraphFactory.CellFromNodeId(teleport.ToNodeId);
                activeToken.SetBoardCell(warpCell.x, warpCell.y);
                SynchronizeTokensFromCore(true);
                cameraController?.NotifyPlayerMoved();

                if (hud != null)
                {
                    yield return hud.FadeInFromWarp(1f);
                }
                else
                {
                    yield return new WaitForSeconds(1f);
                }

                TriggerWarpArrivalBounce(teleport.ToNodeId, activeToken);
            }

            SynchronizeTokensFromCore(false);
            LogPlayerCells("移动结束");
            cameraController?.SetPlayerMoving(false);
            cameraController?.NotifyPlayerMoved();
            hud?.RefreshCardBand(HumanPlayer);
            UpdateHudStatus();

            CombatResolvedEvent lastCombat = null;
            for (int combatIdx = 0; combatIdx < turnCombatSlices.Count; combatIdx++)
            {
                DeferredCombatSlice slice = turnCombatSlices[combatIdx];
                CombatResolvedEvent combat = slice.Combat;
                lastCombat = combat;

                yield return PlayCombat(combat, movingPlayer, countdownPlayedForDefenderId);
                ReleaseDeferredCombatSlice(turnCombatSlices, combatIdx);
                hud?.RefreshCardBand(HumanPlayer);
                UpdateHudStatus();
                ReportCombat(combat, movingPlayer);
                combat.Result?.ReleasePlaybackData();
                while (hud != null && hud.IsCombatResultVisible)
                {
                    yield return null;
                }
            }

            ResetDeferredEventPump();

            yield return ResolvePendingCombatLoop(
                playerId,
                movingPlayer,
                countdownPlayedForDefenderId,
                combat => lastCombat = combat);

            if (match.State.Phase == MatchPhase.AwaitHomeUpgrade)
            {
                HomeUpgradeChoice postCombatUpgrade = HomeUpgradeChoice.Decline;
                if (!automaticPlayer && IsHumanSeat(movingPlayer) && movingPlayer.Level < 6)
                {
                    MapNode arrivalNode = graph.GetNode(movingPlayer.CurrentNode);
                    yield return PromptHomeUpgradeDecision(
                        movingPlayer,
                        arrivalNode,
                        stoppingHere: true,
                        value => postCombatUpgrade = value);
                }

                SubmitOfflineCommand(new HomeUpgradeCommand(playerId, postCombatUpgrade));
                hud?.RefreshCardBand(HumanPlayer);
                UpdateHudStatus();
            }

            if (match.State.Phase == MatchPhase.AwaitCombatPrep && match.CurrentPendingCombat != null)
            {
                yield return ResolvePendingCombatLoop(
                    playerId,
                    movingPlayer,
                    countdownPlayedForDefenderId: -1,
                    combat => lastCombat = combat);
            }

            deferVictoryOverlay = false;
            if (match.IsFinished)
            {
                UpdateHudStatus();
            }

            ResolveDeferredCorePhase();
            if (!teleportTransitionRunning)
            {
                isMoving = false;
                automaticTurn = false;
                hud?.SetDiceInteractable(
                    !match.IsFinished &&
                    !awaitingRewardChoice &&
                    !awaitingShop &&
                    IsHumanSeat(match.State.CurrentPlayer) &&
                    match.State.Phase == MatchPhase.AwaitRoll);
                ActivateCurrentPlayer();
            }

            string action = lastCombat == null
                ? null
                : lastCombat.Result.IsDraw
                    ? "战斗平局"
                    : $"战斗胜者：玩家 {lastCombat.Result.WinnerPlayerId + 1}";

            bool rewardFailed = match.Events.History
                .Skip(eventStart)
                .OfType<RewardFailedEvent>()
                .Any();
            if (rewardFailed)
            {
                action = "预备栏已满，这次奖励没拿到（R-ECO-006）";
            }

            UpdateHudStatus(action);
        }

        private IEnumerator ResolvePendingCombatLoop(
            int playerId,
            MatchPlayerState movingPlayer,
            int countdownPlayedForDefenderId,
            System.Action<CombatResolvedEvent> onCombatResolved = null)
        {
            while (match.State.Phase == MatchPhase.AwaitCombatPrep && match.CurrentPendingCombat != null)
            {
                PendingCombatInfo pending = match.CurrentPendingCombat;
                MatchPlayerState defenderPlayer = pending.DefenderPlayerId >= 0 &&
                                                  pending.DefenderPlayerId < match.State.Players.Count
                    ? match.State.Players[pending.DefenderPlayerId]
                    : null;
                bool defenderIsHuman = defenderPlayer != null && IsHumanSeat(defenderPlayer);
                bool humanInvolved = IsHumanSeat(movingPlayer) || defenderIsHuman;
                bool countdownAlreadyPlayed =
                    pending.DefenderPlayerId >= 0 &&
                    pending.DefenderPlayerId == countdownPlayedForDefenderId;

                if (hud != null && humanInvolved && !countdownAlreadyPlayed)
                {
                    MatchPlayerState leftPlayer = movingPlayer;
                    MatchPlayerState rightPlayer = defenderPlayer;
                    string countdownOpponentName = pending.IsUnknownHealth
                        ? "???"
                        : (defenderPlayer == null
                            ? pending.OpponentDisplayName
                            : $"玩家 {defenderPlayer.Id + 1}");
                    int enemyLevel = pending.OpponentLevel;
                    int enemyMaxHealth = pending.OpponentMaxHealth;
                    bool isBoss = pending.IsBoss;
                    bool isUnknownEnemy = pending.IsUnknownHealth;
                    IReadOnlyList<CardSlot> enemySlots = pending.OpponentSlots;

                    if (!isUnknownEnemy && defenderPlayer != null && humanSeat >= 0 && defenderPlayer.Id == humanSeat)
                    {
                        leftPlayer = defenderPlayer;
                        rightPlayer = movingPlayer;
                        countdownOpponentName = $"玩家 {movingPlayer.Id + 1}";
                        enemyLevel = movingPlayer.Level;
                        enemyMaxHealth = BattleConfig.GetMaxHealth(movingPlayer.Level);
                        isBoss = false;
                        enemySlots = movingPlayer.BattleSlots;
                    }

                    bool countdownDone = false;
                    hud.ShowCombatCountdown(
                        leftPlayer,
                        rightPlayer,
                        countdownOpponentName,
                        enemyLevel,
                        enemyMaxHealth,
                        isBoss,
                        enemySlots,
                        () => countdownDone = true,
                        isUnknownEnemy,
                        infinitePrep: pending.IsEndgameAnomaly || isUnknownEnemy);
                    while (!countdownDone)
                    {
                        yield return null;
                    }
                }

                int combatEventStart = match.Events.History.Count;
                SubmitOfflineCommand(new ResolvePendingCombatCommand(playerId));
                List<GameEvent> combatEvents = match.Events.History
                    .Skip(combatEventStart)
                    .ToList();
                List<DeferredCombatSlice> combatSlices = DeferCombatSlices(
                    combatEvents,
                    combatEventStart,
                    movingPlayer);
                hud?.RefreshCardBand(HumanPlayer);
                UpdateHudStatus();

                for (int idx = 0; idx < combatSlices.Count; idx++)
                {
                    DeferredCombatSlice slice = combatSlices[idx];
                    CombatResolvedEvent combat = slice.Combat;
                    onCombatResolved?.Invoke(combat);

                    // 倒计时预备已在此轮之前完成并提交了最新手牌快照，PlayCombat 内直接进入战斗回放。
                    yield return PlayCombat(combat, movingPlayer, countdownAlreadyHandled: true);
                    ReleaseDeferredCombatSlice(combatSlices, idx);
                    hud?.RefreshCardBand(HumanPlayer);
                    UpdateHudStatus();
                    ReportCombat(combat, movingPlayer);
                    combat.Result?.ReleasePlaybackData();
                    while (hud != null && hud.IsCombatResultVisible)
                    {
                        yield return null;
                    }
                }

                PlayerTeleportedEvent postCombatTeleport = combatEvents
                    .OfType<PlayerTeleportedEvent>()
                    .LastOrDefault(e => e.PlayerId == playerId);
                if (postCombatTeleport != null)
                {
                    yield return PlayPostCombatWarpTransition(postCombatTeleport, movingPlayer);
                }

                ResetDeferredEventPump();
            }
        }

        private PlayerTeleportedEvent onlinePendingCombatTeleport;

        private IEnumerator PlayPostCombatWarpTransition(
            PlayerTeleportedEvent teleport,
            MatchPlayerState movingPlayer)
        {
            if (teleport == null || movingPlayer == null)
            {
                yield break;
            }

            TriggerWarpBurstVfx(teleport);

            UpdateHudStatus(string.Concat(
                "传送 ",
                NodeLabel(teleport.FromNodeId),
                " → ",
                NodeLabel(teleport.ToNodeId)));

            if (hud != null)
            {
                yield return hud.FadeOutForWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            BoardPlayerToken warpedToken = null;
            if (tokensByPlayer.TryGetValue(movingPlayer.Id, out BoardPlayerToken token) && token != null)
            {
                warpedToken = token;
                Vector2Int warpCell = UnityMapGraphFactory.CellFromNodeId(teleport.ToNodeId);
                token.SetBoardCell(warpCell.x, warpCell.y);
            }

            SynchronizeTokensFromCore(true);
            cameraController?.NotifyPlayerMoved();

            if (hud != null)
            {
                yield return hud.FadeInFromWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            TriggerWarpArrivalBounce(teleport.ToNodeId, warpedToken);
        }

        private sealed class DeferredCombatSlice
        {
            public CombatResolvedEvent Combat;
            public int HistoryEventIndex;
            public bool PlaysPlayback;
            public readonly List<KeyValuePair<int, int>> WinDeltas = new List<KeyValuePair<int, int>>();
        }

        private bool WillPlayCombatPlayback(CombatResolvedEvent combat, MatchPlayerState attacker)
        {
            if (hud == null || combat == null || combat.Result == null || attacker == null)
            {
                return false;
            }

            bool isEndgameBoss = combat.Result.IsEndgameAnomaly ||
                                 (combat.Result.Battle?.Right?.IsUnknownHealth ?? false);
            if (isOnlineMatch && isEndgameBoss)
            {
                return true;
            }

            MatchPlayerState defenderPlayer = match.State.Players
                .FirstOrDefault(player => player.Id == combat.DefenderId);
            bool defenderIsHuman = defenderPlayer != null && IsHumanSeat(defenderPlayer);
            return IsHumanSeat(attacker) || defenderIsHuman;
        }

        private List<DeferredCombatSlice> DeferCombatSlices(
            IReadOnlyList<GameEvent> events,
            int historyOffset,
            MatchPlayerState attacker)
        {
            var slices = new List<DeferredCombatSlice>();
            if (events == null || events.Count == 0)
            {
                return slices;
            }

            var combatIndices = new List<int>();
            for (int index = 0; index < events.Count; index++)
            {
                if (events[index] is CombatResolvedEvent)
                {
                    combatIndices.Add(index);
                }
            }

            for (int i = 0; i < combatIndices.Count; i++)
            {
                int eventIndex = combatIndices[i];
                int sliceEnd = i + 1 < combatIndices.Count
                    ? combatIndices[i + 1]
                    : events.Count;
                CombatResolvedEvent combat = (CombatResolvedEvent)events[eventIndex];
                var slice = new DeferredCombatSlice
                {
                    Combat = combat,
                    HistoryEventIndex = historyOffset + eventIndex,
                    PlaysPlayback = WillPlayCombatPlayback(combat, attacker),
                };

                for (int k = eventIndex + 1; k < sliceEnd; k++)
                {
                    if (events[k] is WinsChangedEvent wc)
                    {
                        slice.WinDeltas.Add(new KeyValuePair<int, int>(wc.PlayerId, wc.Delta));
                        if (slice.PlaysPlayback)
                        {
                            hud?.AddDeferredWinDelta(wc.PlayerId, wc.Delta);
                        }
                    }
                }

                slices.Add(slice);
            }

            UpdateDeferredEventPumpCeiling(slices, 0);
            return slices;
        }

        private void ReleaseDeferredCombatSlice(List<DeferredCombatSlice> slices, int completedIndex)
        {
            if (slices == null || completedIndex < 0 || completedIndex >= slices.Count)
            {
                return;
            }

            DeferredCombatSlice completed = slices[completedIndex];
            if (completed.PlaysPlayback && hud != null)
            {
                for (int i = 0; i < completed.WinDeltas.Count; i++)
                {
                    KeyValuePair<int, int> pair = completed.WinDeltas[i];
                    hud.AddDeferredWinDelta(pair.Key, -pair.Value);
                }
            }

            UpdateDeferredEventPumpCeiling(slices, completedIndex + 1);
        }

        private void UpdateDeferredEventPumpCeiling(List<DeferredCombatSlice> slices, int startIndex)
        {
            deferredEventPumpEndIndex = -1;
            if (slices == null)
            {
                return;
            }

            for (int i = startIndex; i < slices.Count; i++)
            {
                if (slices[i].PlaysPlayback)
                {
                    deferredEventPumpEndIndex = slices[i].HistoryEventIndex;
                    return;
                }
            }
        }

        private void ResetDeferredEventPump()
        {
            deferredEventPumpEndIndex = -1;
        }

        private IEnumerator PromptTileStopDecision(
            MapNode node,
            int remainingSteps,
            Action<bool> onResult)
        {
            if (node == null || hud == null)
            {
                onResult?.Invoke(false);
                yield break;
            }

            string tileName = TileDisplayName(node);
            string title = $"经过 {tileName}";
            string body = $"当前剩余 {remainingSteps} 步。藏品效果允许你在此停下，是否停在该地块？";
            bool answered = false;
            bool chosen = false;
            if (hud.ShowTileStopPrompt(
                    value =>
                    {
                        chosen = value;
                        answered = true;
                    },
                    title,
                    body))
            {
                while (!answered)
                {
                    yield return null;
                }
            }

            onResult?.Invoke(chosen);
        }

        private static string TileDisplayName(MapNode node)
        {
            if (node == null)
            {
                return "地块";
            }

            switch (node.TileType)
            {
                case TileType.Home:
                    return node.OwnerPlayerId >= 0 ? $"P{node.OwnerPlayerId + 1} 的家" : "Home";
                case TileType.Reward:
                    return "奖励地块";
                case TileType.Monster:
                    return "野怪地块";
                case TileType.Boss:
                    return "Boss 地块";
                case TileType.Shop:
                    return "商店地块";
                case TileType.Event:
                    return "事件地块";
                case TileType.Warp:
                    return "传送地块";
                default:
                    return "普通地块";
            }
        }

        private IEnumerator PromptHomeUpgradeDecision(
            MatchPlayerState player,
            MapNode node,
            bool stoppingHere,
            Action<HomeUpgradeChoice> onResult)
        {
            if (player == null || player.Level >= 6 || hud == null)
            {
                onResult?.Invoke(HomeUpgradeChoice.Decline);
                yield break;
            }

            int requiredShards = NormaRules.GetThreshold(player.Level, NormaType.Shard);
            int requiredWins = NormaRules.GetThreshold(player.Level, NormaType.Wins);
            bool isFirstUpgrade = player.Level <= 1;
            bool isShardRoute = player.Norma == NormaType.Shard;
            bool hasEnoughC = (isFirstUpgrade || isShardRoute) && player.Shards >= requiredShards;
            bool hasEnoughP = (isFirstUpgrade || !isShardRoute) && player.Wins >= requiredWins;
            bool canUpgrade = hasEnoughC || hasEnoughP;

            string title = node.Id == player.HomeNode
                ? (stoppingHere ? "停在自己的家" : "经过自己的家")
                : (node.OwnerPlayerId >= 0
                    ? (stoppingHere
                        ? $"停在 P{node.OwnerPlayerId + 1} 的家"
                        : $"经过 P{node.OwnerPlayerId + 1} 的家")
                    : (stoppingHere ? "停在 Home" : "经过 Home"));

            int nextLevel = Mathf.Min(6, player.Level + 1);
            int nextCapacity = nextLevel >= 6
                ? LoadoutRules.BagCapacity
                : LoadoutRules.GetBattleCapacity(nextLevel);
            string requirementSummary = isFirstUpgrade
                ? $"首次升级不限路线：G {player.Shards}/{requiredShards}（碎片）  或  P {player.Wins}/{requiredWins}（胜场）"
                : (isShardRoute
                    ? $"当前指定路线：碎片路线 (G) · G {player.Shards}/{requiredShards}"
                    : $"当前指定路线：胜场路线 (P) · P {player.Wins}/{requiredWins}");
            string body;
            if (canUpgrade)
            {
                body = stoppingHere
                    ? $"{requirementSummary}\n已达到升级目标，可直接升级：Lv.{player.Level} → Lv.{nextLevel}（装配栏开放至 {nextCapacity}c，不消耗碎片/胜场）。"
                    : $"{requirementSummary}\n已达到升级目标，可停下直接升级为 Lv.{nextLevel}（装配栏开放至 {nextCapacity}c，不消耗碎片/胜场，会放弃本回合剩余步数）。";
            }
            else
            {
                body = stoppingHere
                    ? $"{requirementSummary}\n尚未达到升级目标，暂无法升级。"
                    : $"{requirementSummary}\n尚未达到升级目标，暂无法升级（继续前进可保留剩余步数）。";
            }

            string shardsBtnLabel = (isFirstUpgrade || isShardRoute)
                ? (isFirstUpgrade ? $"G 达标 ({requiredShards})\n立即升级" : $"碎片路线升级 (G ≥ {requiredShards})")
                : string.Empty;
            string winsBtnLabel = (isFirstUpgrade || !isShardRoute)
                ? (isFirstUpgrade ? $"P 达标 ({requiredWins})\n立即升级" : $"胜场路线升级 (P ≥ {requiredWins})")
                : string.Empty;
            string skipBtnLabel = stoppingHere
                ? (canUpgrade ? "暂不升级" : "跳过")
                : "继续前进";

            bool answered = false;
            HomeUpgradeChoice chosen = HomeUpgradeChoice.Decline;
            if (hud.ShowHomeStopPrompt(
                    value =>
                    {
                        chosen = value;
                        answered = true;
                    },
                    title,
                    body,
                    shardsBtnLabel,
                    hasEnoughC,
                    winsBtnLabel,
                    hasEnoughP,
                    skipBtnLabel))
            {
                while (!answered)
                {
                    yield return null;
                }
            }

            if (chosen == HomeUpgradeChoice.SpendShards && !hasEnoughC)
            {
                chosen = HomeUpgradeChoice.Decline;
            }
            else if (chosen == HomeUpgradeChoice.SpendWins && !hasEnoughP)
            {
                chosen = HomeUpgradeChoice.Decline;
            }

            onResult?.Invoke(chosen);
        }

        /// <summary>
        /// 战斗可视化：只有涉及玩家的战斗才回放（CPU 互殴只看状态行），
        /// 播完再继续后面的地块结算与回合流转。
        /// </summary>
        /// <summary>
        /// 联机快照/命令被拒后重新进入 Home 升级选择；选完再提交 HomeUpgradeCommand。
        /// </summary>
        private IEnumerator ResumeHomeUpgradePrompt()
        {
            if (homeUpgradePromptRunning || match == null)
            {
                yield break;
            }

            homeUpgradePromptRunning = true;
            MatchPlayerState player = match.State.CurrentPlayer;
            HomeUpgradeChoice choice = HomeUpgradeChoice.Decline;
            if (player != null && player.Level < 6 && hud != null && IsHumanSeat(player))
            {
                MapNode arrival = graph.GetNode(player.CurrentNode);
                yield return PromptHomeUpgradeDecision(
                    player,
                    arrival,
                    stoppingHere: true,
                    value => choice = value);
            }

            homeUpgradePromptRunning = false;
            if (player == null ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitHomeUpgrade ||
                match.State.CurrentPlayer.Id != player.Id)
            {
                yield break;
            }

            if (isOnlineMatch)
            {
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new HomeUpgradeCommand(player.Id, choice));
                yield break;
            }

            try
            {
                SubmitOfflineCommand(new HomeUpgradeCommand(player.Id, choice));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus("升级结算失败：" + exception.Message);
            }

            FinishDeferredPhase(null);
        }

        private IEnumerator PlayCombat(
            CombatResolvedEvent combat,
            MatchPlayerState attacker,
            int countdownPlayedForDefenderId = -1,
            bool countdownAlreadyHandled = false)
        {
            if (hud == null || combat == null || combat.Result == null)
            {
                yield break;
            }

            MatchPlayerState defenderPlayer = match.State.Players
                .FirstOrDefault(player => player.Id == combat.DefenderId);
            bool defenderIsHuman = defenderPlayer != null && IsHumanSeat(defenderPlayer);
            bool isEndgameBoss = combat.Result.IsEndgameAnomaly;
            bool isUnknownEnemy = combat.Result.Battle?.Right?.IsUnknownHealth ?? false;
            bool forceOnlineBossSpectate = isOnlineMatch && (isEndgameBoss || isUnknownEnemy);
            if (!forceOnlineBossSpectate && !IsHumanSeat(attacker) && !defenderIsHuman)
            {
                yield break;
            }

            string leftTitle = string.Concat(
                "玩家 ",
                (attacker.Id + 1).ToString(),
                " · Lv.",
                attacker.Level.ToString());
            bool isBossMonster = defenderPlayer == null &&
                                 (isEndgameBoss || isUnknownEnemy || CurrentMonsterPhase == MonsterPhase.Late);
            string rightTitle = isUnknownEnemy
                ? "???"
                : (defenderPlayer == null
                    ? string.Concat(
                        isBossMonster ? "首领 · " : string.Empty,
                        combat.Result.Battle.Right.DisplayName)
                    : string.Concat(
                        "玩家 ",
                        (defenderPlayer.Id + 1).ToString(),
                        " · Lv.",
                        defenderPlayer.Level.ToString()));

            if (!countdownAlreadyHandled && combat.DefenderId != countdownPlayedForDefenderId)
            {
                MatchPlayerState leftPlayer = attacker;
                MatchPlayerState rightPlayer = defenderPlayer;
                string countdownOpponentName = isUnknownEnemy
                    ? "???"
                    : (defenderPlayer == null
                        ? rightTitle
                        : $"玩家 {defenderPlayer.Id + 1}");

                CombatantSnapshot enemySnapshot = combat.Result.Battle != null
                    ? combat.Result.Battle.Right
                    : null;
                if (!isUnknownEnemy && defenderPlayer != null && humanSeat >= 0 && defenderPlayer.Id == humanSeat)
                {
                    leftPlayer = defenderPlayer;
                    rightPlayer = attacker;
                    countdownOpponentName = $"玩家 {attacker.Id + 1}";
                    if (combat.Result.Battle != null)
                    {
                        enemySnapshot = combat.Result.Battle.Left;
                    }
                }

                int monsterLevel = enemySnapshot != null ? enemySnapshot.Level : 1;
                int monsterMaxHealth = enemySnapshot != null ? enemySnapshot.MaxHealth : 0;
                var enemySlots = enemySnapshot != null ? enemySnapshot.BattleSlots : null;

                bool countdownDone = false;
                hud.ShowCombatCountdown(
                    leftPlayer,
                    rightPlayer,
                    countdownOpponentName,
                    monsterLevel,
                    monsterMaxHealth,
                    isBossMonster,
                    enemySlots,
                    () => countdownDone = true,
                    isUnknownEnemy,
                    infinitePrep: isEndgameBoss || isUnknownEnemy);
                while (!countdownDone)
                {
                    yield return null;
                }
            }

            bool selfIsLeftInBattle = !(defenderPlayer != null &&
                humanSeat >= 0 &&
                defenderPlayer.Id == humanSeat);
            bool done = false;
            isPlayingCombatPlayback = true;
            hud.PlayCombat(combat, leftTitle, rightTitle, selfIsLeftInBattle, () => done = true);
            while (!done)
            {
                yield return null;
            }

            isPlayingCombatPlayback = false;
            hud.ExitCombatCornerMode();
        }

        private void ReportCombat(
            CombatResolvedEvent combat,
            MatchPlayerState movingPlayer)
        {
            if (hud == null || combat == null || combat.Settlement == null)
            {
                return;
            }

            CombatSettlement settlement = combat.Settlement;
            MatchPlayerState viewer = ResolveCombatSettlementViewer(combat);
            bool viewerIsAttacker = viewer != null && viewer.Id == combat.AttackerId;

            if (settlement.IsEndgame)
            {
                lastEndgameDamageDealt = settlement.EndgameDamage;
                lastEndgameTriggerPlayerId = movingPlayer != null
                    ? movingPlayer.Id
                    : combat.AttackerId;

                if (isOnlineMatch || viewer == null)
                {
                    hud.HideCombatResult();
                    return;
                }

                string endgameBody = string.Concat(
                    "对???造成",
                    settlement.EndgameDamage.ToString(),
                    "点伤害");
                string endgameExtra = BuildCombatSideExtraText(
                    viewerIsAttacker ? settlement.Attacker : settlement.Defender,
                    settlement.BiovirusTransformCount);
                CombatSideSettlement endgameSide = viewerIsAttacker
                    ? settlement.Attacker
                    : settlement.Defender;
                if (endgameSide.ShardsDelta > 0)
                {
                    endgameExtra = string.IsNullOrEmpty(endgameExtra)
                        ? string.Concat(
                            "战斗内获得",
                            endgameSide.ShardsDelta.ToString(),
                            "碎片")
                        : string.Concat(
                            "战斗内获得",
                            endgameSide.ShardsDelta.ToString(),
                            "碎片  ",
                            endgameExtra);
                }

                if (!string.IsNullOrEmpty(endgameExtra))
                {
                    endgameBody = string.Concat(endgameBody, "\n", endgameExtra);
                }

                hud.ShowCombatResult(
                    "战斗胜利",
                    string.Concat("用时", settlement.EndSecond.ToString(), "秒"),
                    endgameBody);
                hud.SetCombatResultTint(new Color(0.12f, 0.56f, 0.28f, 1f));
                return;
            }

            if (viewer == null)
            {
                // CPU 对 CPU / 非本地玩家的战斗不弹结算面板，避免面板盖住棋盘。
                hud.HideCombatResult();
                return;
            }

            bool viewerWon = !settlement.IsDraw &&
                             settlement.WinnerPlayerId == viewer.Id;
            string title = settlement.IsDraw
                ? "战斗平局"
                : viewerWon
                    ? "战斗胜利"
                    : "战斗失败";
            string subtitle = string.Concat("用时", settlement.EndSecond.ToString(), "秒");

            CombatSideSettlement side = viewerIsAttacker
                ? settlement.Attacker
                : settlement.Defender;

            string shardText;
            if (side.ShardsDelta > 0)
            {
                shardText = string.Concat("获得", side.ShardsDelta.ToString(), "碎片");
            }
            else if (side.ShardsDelta < 0)
            {
                shardText = string.Concat("失去", (-side.ShardsDelta).ToString(), "碎片");
            }
            else
            {
                shardText = "碎片不变";
            }

            List<string> shardNotes = new List<string>();
            if (settlement.IsKillTime && settlement.KillTimeSteal > 0)
            {
                shardNotes.Add(
                    viewerWon
                        ? string.Concat("掠夺", settlement.KillTimeSteal.ToString())
                        : string.Concat("被掠夺", settlement.KillTimeSteal.ToString()));
            }

            if (side.InCombatShards != 0)
            {
                shardNotes.Add(
                    string.Concat(
                        "战斗内",
                        side.InCombatShards > 0 ? "+" : string.Empty,
                        side.InCombatShards.ToString()));
            }

            if (shardNotes.Count > 0)
            {
                shardText = string.Concat(
                    shardText,
                    "（",
                    string.Join("，", shardNotes),
                    "）");
            }

            string winText = side.WinsDelta > 0
                ? string.Concat("胜场+", side.WinsDelta.ToString())
                : side.WinsDelta < 0
                    ? string.Concat("胜场", side.WinsDelta.ToString())
                    : "胜场不变";

            string extra = BuildCombatSideExtraText(
                side,
                settlement.BiovirusTransformCount);
            string body = string.IsNullOrEmpty(extra)
                ? string.Concat(shardText, " ", winText)
                : string.Concat(shardText, " ", winText, "\n", extra);

            hud.ShowCombatResult(title, subtitle, body);
            hud.SetCombatResultTint(
                settlement.IsDraw
                    ? new Color(0.42f, 0.46f, 0.52f, 1f)
                    : viewerWon
                        ? new Color(0.12f, 0.56f, 0.28f, 1f)
                        : new Color(0.84f, 0.22f, 0.20f, 1f));
        }

        private static string BuildCombatSideExtraText(
            CombatSideSettlement side,
            int biovirusTransformCount)
        {
            if (side == null)
            {
                return string.Empty;
            }

            List<string> parts = new List<string>();
            if (side.NonCombatRollCharges > 0)
            {
                parts.Add(
                    string.Concat(
                        "下",
                        side.NonCombatRollCharges.ToString(),
                        "次掷骰+1"));
            }

            if (side.CardValueGain != 0)
            {
                parts.Add(
                    side.CardValueGain > 0
                        ? string.Concat("珍宝价值+", side.CardValueGain.ToString())
                        : string.Concat("珍宝价值", side.CardValueGain.ToString()));
            }

            if (biovirusTransformCount > 0)
            {
                parts.Add(
                    string.Concat(
                        "瘟疫表征转化",
                        biovirusTransformCount.ToString(),
                        "张"));
            }

            return string.Join("  ", parts);
        }

        private MatchPlayerState ResolveCombatSettlementViewer(
            CombatResolvedEvent combat)
        {
            if (combat == null || match == null)
            {
                return null;
            }

            MatchPlayerState attacker = match.State.Players.FirstOrDefault(
                player => player.Id == combat.AttackerId);
            if (attacker != null && IsHumanSeat(attacker))
            {
                return attacker;
            }

            if (combat.DefenderId >= 0 && combat.DefenderId < 1000)
            {
                MatchPlayerState defender = match.State.Players.FirstOrDefault(
                    player => player.Id == combat.DefenderId);
                if (defender != null && IsHumanSeat(defender))
                {
                    return defender;
                }
            }

            return null;
        }

        private List<MatchPlayerState> FindPlayersAtNode(int nodeId, int movingPlayerId)
        {
            return match.State.Players
                .Where(player => player.Id != movingPlayerId)
                .Where(player => player.CurrentNode == nodeId)
                .OrderBy(player => player.Id)
                .ToList();
        }

        private void ResolveDeferredCorePhase()
        {
            if (awaitingNormaChoice || awaitingRewardChoice || awaitingShop ||
                awaitingEvent || awaitingEventTarget)
            {
                return;
            }

            for (int guard = 0; guard < 8; guard++)
            {
                MatchPlayerState player = match.State.CurrentPlayer;
                switch (match.State.Phase)
                {
                    case MatchPhase.AwaitCombatPrep:
                        if (match.CurrentPendingCombat == null)
                        {
                            Debug.LogError(
                                "AwaitCombatPrep has no pending combat. playerId="
                                + (player != null ? player.Id.ToString() : "null")
                                + ", nodeId="
                                + (player != null ? player.CurrentNode.ToString() : "null")
                                + ", turn="
                                + match.State.TurnNumber.ToString()
                                + ".");
                            return;
                        }

                        if (isOnlineMatch)
                        {
                            if (!onlinePresentationRunning &&
                                !isPlayingCombatPlayback &&
                                !onlineCombatLoopRunning)
                            {
                                StartCoroutine(PresentCommittedPostUpgradeCombatRoutine(player.Id));
                            }

                            return;
                        }

                        if (hud != null)
                        {
                            if (!isMoving && !isPlayingCombatPlayback)
                            {
                                StartCoroutine(ResolveDeferredOfflineCombatPrepRoutine(player.Id));
                            }

                            return;
                        }

                        SubmitOfflineCommand(new ResolvePendingCombatCommand(player.Id));
                        continue;
                    case MatchPhase.AwaitNorma:
                        if (hud != null && IsHumanSeat(player))
                        {
                            awaitingNormaChoice = true;
                            hud.SetDiceInteractable(false);
                            if (hud.ShowNormaChoice(player, OnNormaChosen))
                            {
                                return;
                            }

                            awaitingNormaChoice = false;
                        }

                        if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(player)))
                        {
                            return;
                        }

                        RequestOrSubmitCommand(new SetNormaCommand(player.Id, NormaType.Shard));
                        if (isOnlineMatch)
                        {
                            return;
                        }
                        continue;
                    case MatchPhase.AwaitReward:
                        if (hud != null &&
                            IsHumanSeat(player) &&
                            match.CurrentRewardChoices.Count > 0)
                        {
                            awaitingRewardChoice = true;
                            hud?.SetDiceInteractable(false);
                            hud.ShowRewardChoices(
                                player,
                                match.CurrentRewardChoices,
                                OnRewardChosen);
                            return;
                        }

                        if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(player)))
                        {
                            return;
                        }

                        int rewardIndex = FindFirstFittingReward(player);
                        RequestOrSubmitCommand(new ChooseRewardCommand(player.Id, rewardIndex));
                        if (isOnlineMatch)
                        {
                            return;
                        }
                        continue;
                    case MatchPhase.AwaitShop:
                        if (hud != null &&
                            IsHumanSeat(player) &&
                            match.CurrentShop != null)
                        {
                            awaitingShop = true;
                            hud.SetDiceInteractable(false);
                            hud.ShowShop(
                                player,
                                match.CurrentShop,
                                OnShopBuy,
                                OnShopReroll,
                                OnShopLeave);
                            return;
                        }

                        if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(player)))
                        {
                            return;
                        }

                        RequestOrSubmitCommand(new ShopActionCommand(player.Id, ShopActionType.Leave));
                        if (isOnlineMatch)
                        {
                            return;
                        }
                        continue;
                    case MatchPhase.AwaitEvent:
                        if (match.CurrentEvent == null &&
                            isOnlineMatch &&
                            IsHumanSeat(player))
                        {
                            // 断线快照可能落在事件中途而丢失 CurrentEvent；本地真人直接走开收尾。
                            RequestOrSubmitCommand(new EventChoiceCommand(player.Id, -1));
                            return;
                        }

                        if (hud != null &&
                            IsHumanSeat(player) &&
                            match.CurrentEvent != null)
                        {
                            awaitingEvent = true;
                            hud.SetDiceInteractable(false);
                            hud.ShowEvent(player, match.CurrentEvent, OnEventChosen);
                            return;
                        }

                        if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(player)))
                        {
                            return;
                        }

                        int eventIndex = FindFirstAffordableEventOption(player);
                        RequestOrSubmitCommand(new EventChoiceCommand(player.Id, eventIndex));
                        if (isOnlineMatch)
                        {
                            return;
                        }
                        continue;
                    case MatchPhase.AwaitEventTarget:
                        if (IsHumanSeat(player))
                        {
                            awaitingEventTarget = true;
                            hud?.SetDiceInteractable(false);
                            hud?.SetMatchStatus("未知小径：点击目标地块传送");
                            return;
                        }

                        if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(player)))
                        {
                            return;
                        }

                        int targetNode = -1;
                        if (cpuBrains.TryGetValue(player.Id, out CpuBrain teleportBrain) && teleportBrain != null)
                        {
                            CpuDecision teleportDecision = teleportBrain.Decide(CpuObservation.Capture(match));
                            if (teleportDecision.Action == CpuAction.EventTeleport &&
                                teleportDecision.NodeId >= 0 &&
                                teleportDecision.NodeId != player.CurrentNode)
                            {
                                targetNode = teleportDecision.NodeId;
                            }
                        }

                        if (targetNode < 0)
                        {
                            targetNode = graph.Nodes
                                .Select(node => node.Id)
                                .FirstOrDefault(nodeId => nodeId != player.CurrentNode);
                        }

                        if (isOnlineMatch)
                        {
                            BeginCpuCommandInFlight(player.Id);
                            commandBus.RequestCommand(new EventTeleportCommand(player.Id, targetNode));
                            return;
                        }

                        SubmitOfflineCommand(new EventTeleportCommand(player.Id, targetNode));
                        StartCoroutine(PlayTeleportFadeTransition(player.Id));
                        return;
                    case MatchPhase.AwaitHomeUpgrade:
                        if (hud != null && IsHumanSeat(player) && player.Level < 6)
                        {
                            if (!homeUpgradePromptRunning && !awaitingLocalCommandCommit)
                            {
                                StartCoroutine(ResumeHomeUpgradePrompt());
                            }

                            return;
                        }

                        if (isOnlineMatch &&
                            (!(commandBus.IsHost && IsCpuSeat(player)) ||
                             onlinePresentationRunning ||
                             isPlayingCombatPlayback ||
                             isMoving ||
                             cpuActionInFlight ||
                             HasQueuedPrimaryCommand(player.Id)))
                        {
                            return;
                        }

                        HomeUpgradeChoice cpuUpgradeChoice = player.MeetsCurrentNorma()
                            ? HomeUpgradeChoice.Auto
                            : HomeUpgradeChoice.Decline;
                        if (cpuBrains.TryGetValue(player.Id, out CpuBrain upgradeBrain) && upgradeBrain != null)
                        {
                            CpuDecision upgradeDecision = upgradeBrain.Decide(CpuObservation.Capture(match));
                            if (upgradeDecision.Action == CpuAction.HomeUpgrade)
                            {
                                cpuUpgradeChoice = upgradeDecision.UpgradeChoice;
                            }
                        }

                        if (isOnlineMatch)
                        {
                            BeginCpuCommandInFlight(player.Id);
                            commandBus.RequestCommand(new HomeUpgradeCommand(player.Id, cpuUpgradeChoice));
                            return;
                        }

                        RequestOrSubmitCommand(
                            new HomeUpgradeCommand(player.Id, cpuUpgradeChoice));
                        continue;
                    default:
                        return;
                }
            }
        }

        private IEnumerator ResolveDeferredOfflineCombatPrepRoutine(int playerId)
        {
            if (match == null ||
                isMoving ||
                isPlayingCombatPlayback ||
                match.State.Phase != MatchPhase.AwaitCombatPrep ||
                match.CurrentPendingCombat == null)
            {
                yield break;
            }

            isMoving = true;
            deferVictoryOverlay = true;
            MatchPlayerState movingPlayer = match.State.Players[playerId];
            yield return ResolvePendingCombatLoop(playerId, movingPlayer, -1);
            deferVictoryOverlay = false;
            FinishDeferredPhase(null);
        }

        private void OnNormaChosen(NormaType norma)
        {
            if (!awaitingNormaChoice ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitNorma)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            awaitingNormaChoice = false;
            hud?.HideNormaChoice();
            if (isOnlineMatch)
            {
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new SetNormaCommand(player.Id, norma));
                return;
            }

            try
            {
                SubmitOfflineCommand(new SetNormaCommand(player.Id, norma));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus(string.Concat("Norma 选择失败：", exception.Message));
                if (match.State.Phase == MatchPhase.AwaitNorma)
                {
                    ResolveDeferredCorePhase();
                }

                return;
            }

            FinishDeferredPhase(string.Concat(
                "玩家 ",
                (player.Id + 1).ToString(),
                " 选择",
                norma == NormaType.Shard ? "碎片" : "胜场",
                " Norma（目标 ",
                NormaRules.GetThreshold(player.Level, norma).ToString(),
                "）"));
        }

        private void OnRewardChosen(int index)
        {
            if (!awaitingRewardChoice ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitReward)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            if (index == -1)
            {
                if (FindFirstFittingReward(player) >= 0)
                {
                    return;
                }

                awaitingRewardChoice = false;
                hud?.HideRewardChoices();
                if (isOnlineMatch)
                {
                    awaitingLocalCommandCommit = true;
                    commandBus.RequestCommand(new ChooseRewardCommand(player.Id, -1));
                    return;
                }

                SubmitOfflineCommand(new ChooseRewardCommand(player.Id, -1));
                FinishDeferredPhase("预备栏空位不足，已放弃本次奖励");
                return;
            }

            if (index < 0 || index >= match.CurrentRewardChoices.Count)
            {
                return;
            }

            CardDefinition chosenDef = match.CurrentRewardChoices[index];
            if (!player.CanAcquireCard(chosenDef))
            {
                return;
            }

            string chosenName = chosenDef.DisplayName;
            awaitingRewardChoice = false;
            hud?.HideRewardChoices();
            if (isOnlineMatch)
            {
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new ChooseRewardCommand(player.Id, index));
                return;
            }

            SubmitOfflineCommand(new ChooseRewardCommand(player.Id, index));
            FinishDeferredPhase(string.Concat(
                "玩家 ",
                (player.Id + 1).ToString(),
                " 获得 ",
                chosenName));
        }

        /// <summary>事件选项回调：-1 是「走开」，其余是选项下标（R-EVT-002）。</summary>
        private void OnEventChosen(int index)
        {
            if (!awaitingEvent ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitEvent ||
                match.CurrentEvent == null)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            MatchEventSession session = match.CurrentEvent;
            string eventTitle = session.Definition.Title;

            if (index >= 0)
            {
                if (index >= session.Options.Count)
                {
                    return;
                }

                MatchEventOption option = session.Options[index];
                if (option.GetShardCost(player.Level) > player.Shards ||
                    option.WinsCost > player.Wins ||
                    !player.CanFitEventOption(option) ||
                    !player.HasValidTargetsForEventOption(option))
                {
                    return;
                }
            }

            awaitingEvent = false;
            hud?.HideEvent();

            if (isOnlineMatch)
            {
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new EventChoiceCommand(player.Id, index));
                return;
            }

            int eventHistoryStart = match.Events.History.Count;
            try
            {
                SubmitOfflineCommand(new EventChoiceCommand(player.Id, index));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus(string.Concat("事件结算失败：", exception.Message));
                FinishDeferredPhase(null);
                return;
            }

            if (match.State.Phase == MatchPhase.AwaitEventTarget)
            {
                awaitingEventTarget = true;
                hud?.SetDiceInteractable(false);
                hud?.SetMatchStatus("未知小径：点击目标地块传送");
                return;
            }

            EventDiceOutcomeEvent diceOutcome = match.Events.History
                .Skip(eventHistoryStart)
                .OfType<EventDiceOutcomeEvent>()
                .LastOrDefault();
            if (diceOutcome != null)
            {
                hud?.SetDiceResult(diceOutcome.RawRoll, diceOutcome.AppliedModifier);
                hud?.SetDiceModifier(GetActiveRollModifier(player));
            }

            string diceSuffix = diceOutcome != null
                ? (diceOutcome.AppliedModifier > 0
                    ? $"（掷出 {diceOutcome.RawRoll}+{diceOutcome.AppliedModifier} → {diceOutcome.FinalRoll}：{diceOutcome.Summary}）"
                    : $"（掷出 {diceOutcome.FinalRoll}：{diceOutcome.Summary}）")
                : string.Empty;

            string message = index < 0
                ? string.Concat("玩家 ", (player.Id + 1).ToString(), " 离开了「", eventTitle, "」")
                : string.Concat(
                    "玩家 ",
                    (player.Id + 1).ToString(),
                    " 在「",
                    eventTitle,
                    "」选择「",
                    session.Options[index].Label,
                    "」",
                    diceSuffix);
            FinishDeferredPhase(message);
            hud?.RefreshCardBand(HumanPlayer);
            TryShowHighStakesOutcome(eventHistoryStart, player.Id);
        }

        /// <summary>
        /// 空赌桌的结果弹窗：只给做出选择的本地真人显示；联机远端玩家不弹。
        /// </summary>
        private void TryShowHighStakesOutcome(int eventStart, int playerId)
        {
            if (hud == null || match == null || humanSeat != playerId)
            {
                return;
            }

            HighStakesOutcomeEvent outcome = match.Events.History
                .Skip(eventStart)
                .OfType<HighStakesOutcomeEvent>()
                .LastOrDefault();
            if (outcome == null)
            {
                return;
            }

            List<string> lines = new List<string>();
            if (outcome.ShardCost > 0)
            {
                lines.Add($"支付 {outcome.ShardCost} 碎片");
            }

            if (outcome.WinsCost > 0)
            {
                lines.Add($"支付 {outcome.WinsCost} 胜场");
            }

            if (outcome.SkipTurnsAdded > 0)
            {
                lines.Add(outcome.SkipTurnsAdded == 1
                    ? "跳过你在下一轮中的回合"
                    : $"跳过你接下来 {outcome.SkipTurnsAdded} 个回合（分别落在接下来的 {outcome.SkipTurnsAdded} 轮）");
            }

            if (outcome.CardsGranted > 0)
            {
                lines.Add($"获得 {outcome.CardsGranted} 张「镀金铜钱」");
            }
            else if (outcome.FinalRoll == 2)
            {
                lines.Add("没有空位放入「镀金铜钱」");
            }

            if (outcome.RewardShards > 0)
            {
                lines.Add($"获得 {outcome.RewardShards} 碎片");
            }

            if (outcome.RewardWins > 0)
            {
                lines.Add($"获得 {outcome.RewardWins} 胜场");
            }

            if (lines.Count == 0)
            {
                lines.Add("资源没有变化");
            }

            string title = string.IsNullOrEmpty(outcome.EventTitle)
                ? "空赌桌 · 结果"
                : outcome.EventTitle + " · 结果";
            string roll = outcome.AppliedModifier == 0
                ? outcome.FinalRoll.ToString()
                : string.Concat(
                    outcome.RawRoll.ToString(),
                    outcome.AppliedModifier > 0 ? "+" : string.Empty,
                    outcome.AppliedModifier.ToString(),
                    " → ",
                    outcome.FinalRoll.ToString());
            string subtitle = string.IsNullOrEmpty(outcome.OptionLabel)
                ? "掷出 " + roll
                : "选择「" + outcome.OptionLabel + "」 · 掷出 " + roll;

            hud.ShowEventOutcome(title, subtitle, string.Join("\n", lines));
        }

        private int FindFirstAffordableEventOption(MatchPlayerState player)
        {
            if (match.CurrentEvent == null)
            {
                return -1;
            }

            int bestIndex = -1;
            int bestPrice = int.MaxValue;
            IReadOnlyList<MatchEventOption> options = match.CurrentEvent.Options;
            for (int index = 0; index < options.Count; index++)
            {
                MatchEventOption option = options[index];
                int shardCost = option.GetShardCost(player.Level);
                if (shardCost > player.Shards ||
                    option.WinsCost > player.Wins ||
                    !player.CanFitEventOption(option) ||
                    !player.HasValidTargetsForEventOption(option))
                {
                    continue;
                }

                if (shardCost < bestPrice)
                {
                    bestPrice = shardCost;
                    bestIndex = index;
                }
            }

            return bestIndex;
        }

        private void OnShopBuy(int offerIndex)
        {
            if (!awaitingShop ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitShop ||
                match.CurrentShop == null)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            if (offerIndex < 0 || offerIndex >= match.CurrentShop.Offers.Count)
            {
                return;
            }

            ShopOffer offer = match.CurrentShop.Offers[offerIndex];
            if (!offer.IsAvailable ||
                player.Shards < offer.Price ||
                !player.CanAcquireCard(offer.Definition))
            {
                return;
            }

            if (isOnlineMatch)
            {
                if (awaitingLocalCommandCommit)
                {
                    return;
                }

                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new ShopActionCommand(player.Id, ShopActionType.Buy, offerIndex));
                return;
            }

            try
            {
                SubmitOfflineCommand(new ShopActionCommand(
                    player.Id,
                    ShopActionType.Buy,
                    offerIndex));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus(string.Concat("买不了：", exception.Message));
                return;
            }

            hud?.SetMatchStatus(string.Concat(
                "玩家 ",
                (player.Id + 1).ToString(),
                " 买下 ",
                offer.Definition.DisplayName,
                "（-",
                offer.Price.ToString(),
                " 碎片）"));
            hud?.RefreshCardBand(HumanPlayer);
            RefreshShopPanel();
        }

        private void OnShopReroll()
        {
            if (!awaitingShop ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitShop ||
                match.CurrentShop == null)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            if (match.CurrentShop.RerollUsed ||
                player.Shards < MatchController.ShopRerollCost)
            {
                return;
            }

            if (isOnlineMatch)
            {
                if (awaitingLocalCommandCommit)
                {
                    return;
                }

                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new ShopActionCommand(player.Id, ShopActionType.Reroll));
                return;
            }

            try
            {
                SubmitOfflineCommand(new ShopActionCommand(player.Id, ShopActionType.Reroll));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus(string.Concat("重掷失败：", exception.Message));
                return;
            }

            hud?.SetMatchStatus("货架已重掷（-2 碎片）");
            RefreshShopPanel();
        }

        private void OnShopLeave()
        {
            if (!awaitingShop ||
                match == null ||
                match.State.Phase != MatchPhase.AwaitShop ||
                (isOnlineMatch && awaitingLocalCommandCommit))
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            awaitingShop = false;
            hud?.HideShop();
            if (isOnlineMatch)
            {
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new ShopActionCommand(player.Id, ShopActionType.Leave));
                return;
            }

            SubmitOfflineCommand(new ShopActionCommand(player.Id, ShopActionType.Leave));
            FinishDeferredPhase(string.Concat(
                "玩家 ",
                (player.Id + 1).ToString(),
                " 离开商店"));
        }

        /// <summary>买完 / 重掷后按当前货架重画；商店已结束就收起面板。</summary>
        private void RefreshShopPanel()
        {
            if (match.State.Phase == MatchPhase.AwaitShop &&
                match.CurrentShop != null)
            {
                MatchPlayerState player = match.State.CurrentPlayer;
                hud?.ShowShop(
                    player,
                    match.CurrentShop,
                    OnShopBuy,
                    OnShopReroll,
                    OnShopLeave);
                hud?.RefreshPlayerPanels(match.State);
                return;
            }

            awaitingShop = false;
            hud?.HideShop();
            FinishDeferredPhase(null);
        }

        private void FinishDeferredPhase(string message)
        {
            awaitingNormaChoice = false;
            awaitingShop = false;
            awaitingEvent = false;
            awaitingEventTarget = false;
            hud?.HideNormaChoice();
            hud?.HideShop();
            hud?.HideEvent();
            ResolveDeferredCorePhase();
            if (teleportTransitionRunning)
            {
                // 离线传送黑幕协程已接管棋子同步与回合解锁，不得在此提前放开 isMoving 锁。
                return;
            }

            SynchronizeTokensFromCore(true);
            isMoving = false;
            automaticTurn = false;
            if (isOnlineMatch && !onlinePresentationRunning)
            {
                TickOnlineTurnPresentation();
            }

            hud?.SetDiceInteractable(
                !match.IsFinished &&
                IsHumanSeat(match.State.CurrentPlayer) &&
                match.State.Phase == MatchPhase.AwaitRoll);
            ActivateCurrentPlayer();
            UpdateHudStatus(message);
        }

        private static string NodeLabel(int nodeId)
        {
            Vector2Int cell = UnityMapGraphFactory.CellFromNodeId(nodeId);
            return "R" + (cell.x + 1).ToString("D2") + " C" +
                (cell.y + 1).ToString("D2");
        }

        /// <summary>玩家调整手牌/背包或出售后，立刻重检当前打开的商店/奖励/事件可选状态。</summary>
        private void RefreshActiveAcquisitionPanels()
        {
            if (match == null || hud == null)
            {
                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            if (player == null || !IsHumanSeat(player))
            {
                return;
            }

            if (awaitingShop &&
                match.State.Phase == MatchPhase.AwaitShop &&
                match.CurrentShop != null)
            {
                RefreshShopPanel();
                return;
            }

            if (awaitingRewardChoice &&
                match.State.Phase == MatchPhase.AwaitReward &&
                match.CurrentRewardChoices.Count > 0)
            {
                hud.ShowRewardChoices(
                    player,
                    match.CurrentRewardChoices,
                    OnRewardChosen);
                hud.RefreshPlayerPanels(match.State);
                return;
            }

            if (awaitingEvent &&
                match.State.Phase == MatchPhase.AwaitEvent &&
                match.CurrentEvent != null)
            {
                hud.ShowEvent(player, match.CurrentEvent, OnEventChosen);
                hud.RefreshPlayerPanels(match.State);
            }
        }

        private int FindFirstFittingReward(MatchPlayerState player)
        {
            for (int index = 0; index < match.CurrentRewardChoices.Count; index++)
            {
                if (player.CanAcquireCard(match.CurrentRewardChoices[index]))
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// 岔路按钮：箭头朝着「下一步」的方向，高亮的那块地是「这一回合剩下的步数走完预计停下的地方」。
        /// 后面的岔路按直行优先预测（提前没法再问一次），箭头按钮放在预测落点上。
        /// </summary>
        private IReadOnlyList<BoardForkChoice> CreateForkChoices(
            int currentNodeId,
            int previousNodeId,
            IReadOnlyList<int> edges,
            int remainingSteps)
        {
            List<BoardForkChoice> choices = new List<BoardForkChoice>(edges.Count);
            Vector2Int currentCell = UnityMapGraphFactory.CellFromNodeId(currentNodeId);
            forkTargetTiles.Clear();
            forkTargetColors.Clear();
            BoardTileView originTile = tilesByNode.TryGetValue(currentNodeId, out BoardTileView origin)
                ? origin
                : null;
            Camera camera = Camera.main;
            Vector3 originAnchor = originTile != null
                ? originTile.transform.position +
                  Vector3.up * (Mathf.Abs(originTile.transform.lossyScale.y) * 0.5f + 0.85f)
                : Vector3.zero;
            Vector3 originScreen = camera != null && originTile != null
                ? camera.WorldToScreenPoint(originAnchor)
                : Vector3.zero;

            foreach (int edge in edges)
            {
                Vector2Int targetCell = UnityMapGraphFactory.CellFromNodeId(edge);
                BoardTileView branchTile = tilesByNode[edge];
                Vector3 worldAnchor = branchTile.transform.position +
                    Vector3.up * (Mathf.Abs(branchTile.transform.lossyScale.y) * 0.5f + 0.85f);
                Vector3 screen = camera != null
                    ? camera.WorldToScreenPoint(worldAnchor)
                    : Vector3.zero;
                Vector2 screenDir = new Vector2(
                    screen.x - originScreen.x,
                    screen.y - originScreen.y);
                float angleDeg = screenDir.sqrMagnitude > 0.001f
                    ? Mathf.Atan2(screenDir.y, screenDir.x) * Mathf.Rad2Deg
                    : 0f;
                string arrowSymbol = screenDir.sqrMagnitude > 0.001f
                    ? GetScreenArrowSymbol(angleDeg)
                    : GetArrowSymbol(currentCell, targetCell);

                Color color = ForkChoiceColors[choices.Count % ForkChoiceColors.Length];
                choices.Add(
                    new BoardForkChoice(
                        screen,
                        arrowSymbol,
                        color,
                        worldAnchor,
                        originTile != null ? originAnchor : (Vector3?)null,
                        angleDeg));
                forkTargetTiles.Add(branchTile);
                forkTargetColors.Add(color);
            }

            return choices;
        }

        private static string GetScreenArrowSymbol(float angleDeg)
        {
            float normalized = Mathf.Repeat(angleDeg + 22.5f, 360f);
            int sector = Mathf.FloorToInt(normalized / 45f);
            switch (sector)
            {
                case 0:
                    return "→";
                case 1:
                    return "↗";
                case 2:
                    return "↑";
                case 3:
                    return "↖";
                case 4:
                    return "←";
                case 5:
                    return "↙";
                case 6:
                    return "↓";
                default:
                    return "↘";
            }
        }

        private IEnumerator AnimateStep(
            BoardPlayerToken token,
            BoardTileView from,
            BoardTileView to,
            bool isFinalStep = false)
        {
            if (from != null)
            {
                from.DetachBounceRider(token.transform);
            }

            if (to != null)
            {
                to.DetachBounceRider(token.transform);
            }

            Vector3 start = GetStandingPosition(token, from);
            Vector3 end = GetStandingPosition(token, to);
            Vector3 moveDir = end - start;

            // 起跳瞬间给起跳石阶极轻微的蹬地压沉反冲
            if (from != null)
            {
                from.TriggerLandingBounce(-moveDir, 0.30f, null);
            }

            float elapsed = 0f;
            float effectiveHop = Mathf.Max(hopHeight, 0.24f);

            while (elapsed < stepDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / stepDuration);
                float eased = Mathf.SmoothStep(0f, 1f, progress);
                Vector3 position = Vector3.LerpUnclamped(start, end, eased);
                // 略带弹性加速的跳跃抛物线，落地更有“踏上石阶”的顿点感
                float arc = Mathf.Sin(progress * Mathf.PI);
                position.y += Mathf.Pow(Mathf.Max(0f, arc), 0.85f) * effectiveHop;
                token.transform.position = position;
                yield return null;
            }

            token.transform.position = end;

            // 落格瞬间触发目标石阶弹簧下压 + 来向微倾回弹，立牌同步贴合踏面沉浮
            if (to != null)
            {
                to.TriggerLandingBounce(moveDir, isFinalStep ? 1.38f : 1.0f, token.transform);
            }
        }

        private void LogPlayerCells(string tag)
        {
            if (match == null)
            {
                return;
            }

            System.Text.StringBuilder builder = new System.Text.StringBuilder(
                "[Board] ");

            builder.Append(tag);

            foreach (MatchPlayerState player in match.State.Players)
            {
                builder.Append("  |  p");
                builder.Append((player.Id + 1).ToString());
                builder.Append('@');
                builder.Append(NodeLabel(player.CurrentNode));

                if (graph != null)
                {
                    builder.Append('(');
                    builder.Append(graph.GetNode(player.CurrentNode).TileType.ToString());
                    builder.Append(')');
                }
            }

            Debug.Log(builder.ToString());
        }

        private void SynchronizeTokensFromCore(bool instant = false)
        {
            foreach (MatchPlayerState player in match.State.Players)
            {
                if (!tokensByPlayer.TryGetValue(player.Id, out BoardPlayerToken token))
                {
                    continue;
                }

                Vector2Int cell = UnityMapGraphFactory.CellFromNodeId(player.CurrentNode);
                token.SetBoardCell(cell.x, cell.y);
            }

            foreach (MatchPlayerState player in match.State.Players)
            {
                if (!tokensByPlayer.TryGetValue(player.Id, out BoardPlayerToken token) ||
                    !tilesByNode.TryGetValue(player.CurrentNode, out BoardTileView tile))
                {
                    continue;
                }

                Vector3 targetPos = GetStandingPosition(token, tile) +
                    GetTileCrowdOffset(player.Id, player.CurrentNode, tile);
                if (instant)
                {
                    tile.DetachBounceRider(token.transform);
                    pendingCrowdTargets.Remove(player.Id);
                    token.transform.position = targetPos;
                    if (Mathf.Abs(tile.CurrentBounceOffsetY) > 0.0001f)
                    {
                        tile.AttachBounceRider(token.transform);
                    }
                }
                else
                {
                    pendingCrowdTargets[player.Id] = targetPos;
                }
            }
        }

        private void TickCrowdTransitions()
        {
            if (pendingCrowdTargets.Count == 0)
            {
                return;
            }

            float factor = 1f - Mathf.Exp(-12f * Time.deltaTime);
            arrivedCrowdIds.Clear();
            foreach (var kv in pendingCrowdTargets)
            {
                if (!tokensByPlayer.TryGetValue(kv.Key, out BoardPlayerToken token) || token == null)
                {
                    arrivedCrowdIds.Add(kv.Key);
                    continue;
                }

                bool isRidingBounce =
                    match != null &&
                    kv.Key >= 0 &&
                    kv.Key < match.State.Players.Count &&
                    tilesByNode.TryGetValue(match.State.Players[kv.Key].CurrentNode, out BoardTileView ridingTile) &&
                    ridingTile != null &&
                    ridingTile.IsBounceRider(token.transform);

                Vector3 current = token.transform.position;
                Vector3 target = isRidingBounce
                    ? new Vector3(kv.Value.x, current.y, kv.Value.z)
                    : kv.Value;
                Vector3 next = Vector3.Lerp(current, target, factor);
                if ((next - target).sqrMagnitude <= 0.0001f)
                {
                    token.transform.position = target;
                    arrivedCrowdIds.Add(kv.Key);
                }
                else
                {
                    token.transform.position = next;
                }
            }

            for (int i = 0; i < arrivedCrowdIds.Count; i++)
            {
                pendingCrowdTargets.Remove(arrivedCrowdIds[i]);
            }
        }

        private Vector3 GetTileCrowdOffset(int playerId, int nodeId, BoardTileView tile)
        {
            List<int> occupants = new List<int>(4);
            foreach (MatchPlayerState p in match.State.Players)
            {
                if (p.CurrentNode == nodeId && tokensByPlayer.ContainsKey(p.Id))
                {
                    occupants.Add(p.Id);
                }
            }

            if (occupants.Count <= 1)
            {
                return Vector3.zero;
            }

            occupants.Sort();
            int slotIndex = occupants.IndexOf(playerId);
            if (slotIndex < 0)
            {
                return Vector3.zero;
            }

            float tileSpan = Mathf.Min(tile.transform.lossyScale.x, tile.transform.lossyScale.z);
            float spread = Mathf.Clamp(tileSpan * 0.24f, 0.55f, 1.15f);

            Vector3 right = Vector3.right;
            Vector3 forward = Vector3.forward;
            if (Camera.main != null)
            {
                right = Camera.main.transform.right;
                right.y = 0f;
                right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;

                forward = Camera.main.transform.forward;
                forward.y = 0f;
                forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            }

            if (occupants.Count == 2)
            {
                float sign = slotIndex == 0 ? -1f : 1f;
                return right * (sign * spread * 0.95f) + forward * (sign * spread * 0.35f);
            }

            if (occupants.Count == 3)
            {
                switch (slotIndex)
                {
                    case 0:
                        return -right * spread - forward * (spread * 0.55f);
                    case 1:
                        return right * spread - forward * (spread * 0.55f);
                    default:
                        return forward * (spread * 0.85f);
                }
            }

            float sx = (slotIndex % 2 == 0) ? -1f : 1f;
            float sz = (slotIndex < 2) ? -1f : 1f;
            return right * (sx * spread * 0.85f) + forward * (sz * spread * 0.85f);
        }

        private void ActivateCurrentPlayer()
        {
            if (match == null || match.IsFinished)
            {
                hud?.SetDiceInteractable(false);
                turnHighlightRig?.SetVisible(false);
                return;
            }

            centerIndicator?.SetState(
                match.State.RoundNumber,
                match.State.MonsterPhase,
                match.State.IsEndgameActive);
            SyncStagePhaseVfx();

            MatchPlayerState actor = match.State.CurrentPlayer;
            if (humanSeat < 0)
            {
                // 无 CPU 测试模式：卡槽跟着当前行动者走，四个座位都由玩家一人操作。
                humanPlayerId = actor.Id;
            }

            ScheduleCpuTurn(actor);

            if (!tokensByPlayer.TryGetValue(actor.Id, out activeToken))
            {
                return;
            }

            turnHighlightRig?.SetActiveToken(activeToken, actor.Id, !playingOpeningAnimation);

            cameraController?.SetFollowTarget(
                cameraFollowEnabled ? activeToken.transform : null);

            bool canRoll =
                !match.IsFinished &&
                !awaitingRewardChoice &&
                !awaitingShop &&
                IsHumanSeat(actor) &&
                match.State.Phase == MatchPhase.AwaitRoll;
            if (canRoll && !isMoving && hud != null && hud.IsCombatCornerActive)
            {
                hud.ExitCombatCornerMode();
            }

            if (canRoll && lastDicePromptTurn != match.State.TurnNumber)
            {
                lastDicePromptTurn = match.State.TurnNumber;
                hud?.SetDiceModifier(GetActiveRollModifier(actor));
                hud?.ResetDiceResult();
            }
            else if (IsHumanSeat(HumanPlayer))
            {
                hud?.SetDiceModifier(GetActiveRollModifier(HumanPlayer));
            }

            hud?.SetDiceInteractable(canRoll);
        }

        public int GetActiveRollModifier(MatchPlayerState player)
        {
            return match != null ? match.GetActiveNonCombatRollModifier(player) : 0;
        }

        /// <summary>当前席位是否由本地真人操作（无 CPU 测试模式下恒为真）。</summary>
        private bool IsLocalHumanSeat(MatchPlayerState player)
        {
            return humanSeat < 0 || player == null || player.Id == humanSeat;
        }

        private bool IsHumanSeat(MatchPlayerState player)
        {
            return IsLocalHumanSeat(player);
        }

        private bool IsCpuSeat(MatchPlayerState player)
        {
            if (player == null || humanSeat < 0)
            {
                return false;
            }

            if (!isOnlineMatch)
            {
                return player.Id != humanSeat;
            }

            return LobbyState.Get(player.Id).Kind == LobbySeatKind.Cpu ||
                   (commandBus != null &&
                    commandBus.IsHost &&
                    cpuBrains.ContainsKey(player.Id));
        }

        /// <summary>
        /// 给每个非真人席位建一个 AI。联机模式下仅房主端为 CPU 席位创建 AI，客机不运行本地 CpuBrain。
        /// </summary>
        private void BuildCpuBrains()
        {
            cpuBrains.Clear();
            if (match == null || humanSeat < 0)
            {
                return;
            }

            if (isOnlineMatch && commandBus != null && !commandBus.IsHost)
            {
                return;
            }

            foreach (MatchPlayerState player in match.State.Players)
            {
                if (!IsCpuSeat(player))
                {
                    continue;
                }

                // 联机尊重房间逐席配置的 CPU 难度；单机沿用全局设置。
                CpuPersonality basePersonality = LobbyState.PersonalityFor(player.Id);
                CpuPersonality personality = isOnlineMatch
                    ? basePersonality
                    : CpuPersonality.Create(
                        basePersonality.Archetype,
                        (CpuDifficulty)GameSettings.CpuDifficultyLevel);
                cpuBrains[player.Id] = new CpuBrain(
                    player.Id,
                    personality,
                    MatchSeed.Derive(activeSeed, 0x43505500UL + (ulong)player.Id));
                Debug.Log(string.Concat(
                    "[Board] cpu seat ", player.Id.ToString(),
                    " personality=", personality.Label));
            }

            Debug.Log(string.Concat(
                "[Board] cpu brains ", cpuBrains.Count.ToString(),
                " map=", GameSession.SelectedMapId));
        }

        /// <summary>局内调整 CPU 难度后立即刷新所有非真人席位的 AI 决策参数。</summary>
        public void ApplyCpuDifficulty(CpuDifficulty difficulty)
        {
            if (isOnlineMatch || match == null || humanSeat < 0 || cpuBrains.Count == 0)
            {
                return;
            }

            List<int> seatIds = cpuBrains.Keys.ToList();
            for (int i = 0; i < seatIds.Count; i++)
            {
                int seatId = seatIds[i];
                CpuBrain current = cpuBrains[seatId];
                if (current == null || current.Personality.Difficulty == difficulty)
                {
                    continue;
                }

                CpuPersonality updated = CpuPersonality.Create(
                    current.Personality.Archetype,
                    difficulty);
                cpuBrains[seatId] = new CpuBrain(
                    seatId,
                    updated,
                    MatchSeed.Derive(activeSeed, 0x43505500UL + (ulong)seatId + (ulong)((int)difficulty * 31)));
            }
        }

        /// <summary>状态行里显示的 CPU 人格标签。</summary>
        private string CpuLabel(MatchPlayerState player)
        {
            CpuBrain brain;
            return cpuBrains.TryGetValue(player.Id, out brain) && brain != null
                ? brain.Personality.Label
                : "CPU";
        }

        /// <summary>轮到 CPU 时把骰子锁掉，并排一次带表现延迟的自动行动。</summary>
        private void ScheduleCpuTurn(MatchPlayerState actor)
        {
            if (actor == null || match.IsFinished || IsHumanSeat(actor))
            {
                cpuActAfter = 0f;
                return;
            }

            if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(actor)))
            {
                cpuActAfter = 0f;
                hud?.SetDiceInteractable(false);
                hud?.SetMatchStatus(string.Concat(
                    "等待 P", (actor.Id + 1).ToString(),
                    " 行动…"));
                return;
            }

            cpuActAfter = Time.unscaledTime +
                UnityEngine.Random.Range(CpuThinkMinSeconds, CpuThinkMaxSeconds);
            hud?.SetDiceInteractable(false);
            hud?.SetMatchStatus(string.Concat(
                "CPU P", (actor.Id + 1).ToString(),
                "（", CpuLabel(actor), "）正在思考…"));
        }

        private void Update()
        {
            if (!Application.isPlaying || match == null || onlineHostDisconnected)
            {
                return;
            }

            if (commandBus != null)
            {
                commandBus.Tick();
                if (isOnlineMatch)
                {
                    DrainCommittedCommands();
                    TickOnlineTurnPresentation();
                }
            }

            if (playingOpeningAnimation)
            {
                return;
            }

            RecoverTransientUiState();
            TickCrowdTransitions();

            if (lastMonsterPhase != match.State.MonsterPhase ||
                (match.State.IsEndgameActive && !endgameVisualsApplied))
            {
                RefreshMonsterPresentation();
                centerIndicator?.SetState(
                    match.State.RoundNumber,
                    match.State.MonsterPhase,
                    match.State.IsEndgameActive);
                hud?.RefreshFieldInfo(match.State, mapDisplayName);
                hud?.RefreshPlayerPanels(match.State);
                hud?.PumpEvents(match);
            }

            if (match.IsFinished)
            {
                return;
            }

            matchElapsedSeconds += Time.deltaTime;

            if (AvgStoryPlayer.IsAnyPlaying)
            {
                return;
            }

            if (awaitingEventTarget)
            {
                UpdateEventTargetInput();
                return;
            }

            if (isOnlineMatch && commandBus != null && !commandBus.IsHost)
            {
                if (awaitingLocalCommandCommit)
                {
                    if (awaitingLocalCommitStartedAt < 0f)
                    {
                        awaitingLocalCommitStartedAt = Time.unscaledTime;
                    }
                    else if (Time.unscaledTime - awaitingLocalCommitStartedAt >= 38f)
                    {
                        // 客机命令请求超过房主 30s 表现屏障 + 网络缓冲仍无回包：主动拉取快照兜底，防止永久软锁。
                        awaitingLocalCommitStartedAt = Time.unscaledTime;
                        commandBus.RequestSnapshotSync();
                    }
                }
                else
                {
                    awaitingLocalCommitStartedAt = -1f;
                }
            }

            if (isMoving || teleportTransitionRunning || onlinePresentationRunning ||
                isPlayingCombatPlayback || onlineCombatLoopRunning ||
                awaitingLocalCommandCommit || cpuActionInFlight || awaitingFork ||
                awaitingNormaChoice || awaitingRewardChoice || awaitingShop ||
                awaitingEvent || awaitingEventTarget || homeUpgradePromptRunning ||
                awaitingEncounterAcceptance)
            {
                return;
            }

            MatchPlayerState actor = match.State.CurrentPlayer;
            if (IsHumanSeat(actor))
            {
                return;
            }

            if (match.State.Phase == MatchPhase.AwaitMove)
            {
                // 房主在开场动画/移动动画期间遇客机掉线时，待动画锁释放后由此处补接管托管 CPU 的移动。
                if (isOnlineMatch &&
                    commandBus != null &&
                    commandBus.IsHost &&
                    IsCpuSeat(actor) &&
                    !HasQueuedMoveCommand(actor.Id))
                {
                    automaticTurn = true;
                    LaunchMovePlan(actor.Id, match.State.LastRoll);
                }

                return;
            }

            if (isOnlineMatch && !(commandBus.IsHost && IsCpuSeat(actor)))
            {
                return;
            }

            if (!isOnlineMatch &&
                (Time.timeScale <= 0f ||
                 (hud != null && (hud.IsPaused || hud.IsCombatResultVisible))))
            {
                cpuActAfter = Mathf.Max(cpuActAfter, Time.unscaledTime + 0.15f);
                return;
            }

            if (Time.unscaledTime < cpuActAfter)
            {
                return;
            }

            cpuActAfter = Time.unscaledTime +
                UnityEngine.Random.Range(CpuThinkMinSeconds, CpuThinkMaxSeconds);
            AdvanceCpuTurn(actor);
        }

        /// <summary>
        /// 联机回合同步：本地（或房主控制的 CPU）完成上一回合的移动/战斗/结算表现后，
        /// 向房主确认该回合已播完，房主才会放行下一回合的命令。
        /// </summary>
        private void TickOnlineTurnPresentation()
        {
            if (!isOnlineMatch || commandBus == null || match == null)
            {
                return;
            }

            MatchPlayerState current = match.State.CurrentPlayer;
            if (current == null)
            {
                return;
            }

            int turn = match.State.TurnNumber;
            if (observedTurnNumber < 0)
            {
                observedTurnNumber = turn;
                observedCurrentSeat = current.Id;
                return;
            }

            if (turn != observedTurnNumber ||
                current.Id != observedCurrentSeat)
            {
                // 若慢客机一次跨越多回合追赶，确认目标取最新已结束回合 (turn - 1)，避免房主在中间回合再次卡满 30s 超时。
                int completedTurn = turn > observedTurnNumber
                    ? turn - 1
                    : observedTurnNumber;
                if (completedTurn > lastPresentationAckTurn)
                {
                    pendingPresentationAckTurn = Math.Max(pendingPresentationAckTurn, completedTurn);
                }

                observedTurnNumber = turn;
                observedCurrentSeat = current.Id;
            }

            if (pendingPresentationAckTurn < 0 ||
                !CanSendOnlinePresentationAck())
            {
                return;
            }

            int ackTurn = pendingPresentationAckTurn;
            int ackSeat = commandBus.LocalSeat >= 0
                ? commandBus.LocalSeat
                : humanSeat;
            if (ackSeat < 0)
            {
                return;
            }

            pendingPresentationAckTurn = -1;
            lastPresentationAckTurn = ackTurn;
            commandBus.RequestCommand(
                new TurnPresentationCompleteCommand(ackSeat, ackTurn));
        }

        private bool CanSendOnlinePresentationAck()
        {
            if (match == null || match.State.Phase == MatchPhase.Finished)
            {
                return false;
            }

            bool blockOnLocalCommit = awaitingLocalCommandCommit &&
                                      pendingPresentationAckTurn >= match.State.TurnNumber;
            return !playingOpeningAnimation &&
                   !teleportTransitionRunning &&
                   !isPlayingCombatPlayback &&
                   !isMoving &&
                   !onlinePresentationRunning &&
                   !blockOnLocalCommit &&
                   (hud == null || !hud.IsCombatResultVisible) &&
                   !awaitingNormaChoice &&
                   !awaitingRewardChoice &&
                   !awaitingShop &&
                   !awaitingEvent &&
                   !awaitingEventTarget &&
                   !awaitingEncounterAcceptance;
        }

        /// <summary>
        /// 轻量自愈：阶段已经离开某个等待态、但旧面板/旧标志还挂着时，清掉它，
        /// 避免「事件/商店关了但骰子永远不可点」「卡槽带一直处于战斗锁定」。
        /// </summary>
        private void RecoverTransientUiState()
        {
            if (match == null)
            {
                return;
            }

            MatchPhase phase = match.State.Phase;
            bool recovered = false;
            if (awaitingEvent &&
                (phase != MatchPhase.AwaitEvent || match.CurrentEvent == null))
            {
                awaitingEvent = false;
                recovered = true;
                hud?.HideEvent();
            }

            if (awaitingEventTarget && phase != MatchPhase.AwaitEventTarget)
            {
                awaitingEventTarget = false;
                recovered = true;
            }

            if (awaitingShop && phase != MatchPhase.AwaitShop)
            {
                awaitingShop = false;
                recovered = true;
                hud?.HideShop();
            }

            if (awaitingRewardChoice && phase != MatchPhase.AwaitReward)
            {
                awaitingRewardChoice = false;
                recovered = true;
                hud?.HideRewardChoices();
            }

            if (awaitingNormaChoice && phase != MatchPhase.AwaitNorma)
            {
                awaitingNormaChoice = false;
                recovered = true;
                hud?.HideNormaChoice();
            }

            if (awaitingFork && phase != MatchPhase.AwaitMove)
            {
                awaitingFork = false;
                recovered = true;
                hud?.HideForkChoices();
            }

            if (!isPlayingCombatPlayback &&
                !onlinePresentationRunning &&
                !isMoving &&
                phase != MatchPhase.AwaitCombatPrep &&
                hud != null &&
                hud.IsCombatCornerActive)
            {
                hud.ExitCombatCornerMode();
            }

            if (phase == MatchPhase.AwaitEvent &&
                match.CurrentEvent == null)
            {
                MatchPlayerState current = match.State.CurrentPlayer;
                if (!isOnlineMatch ||
                    IsHumanSeat(current) ||
                    (commandBus != null && commandBus.IsHost && IsCpuSeat(current)))
                {
                    ResolveDeferredCorePhase();
                }
            }

            if (isOnlineMatch &&
                phase == MatchPhase.AwaitCombatPrep &&
                match.CurrentPendingCombat != null &&
                !onlineCombatLoopRunning &&
                !onlinePresentationRunning &&
                !isMoving &&
                !isPlayingCombatPlayback &&
                !teleportTransitionRunning &&
                !playingOpeningAnimation)
            {
                int attackerId = match.CurrentPendingCombat.AttackerId;
                if (attackerId >= 0 && attackerId < match.State.Players.Count)
                {
                    StartCoroutine(ResumeOnlineCombatAfterSnapshot(
                        attackerId,
                        match.State.Players[attackerId]));
                }
            }

            if (recovered)
            {
                // 面板/等待标志被清掉后重算一次骰子可用性，避免「能掷骰但按钮永远灰着」。
                ActivateCurrentPlayer();
                hud?.RefreshCardBand(HumanPlayer);
            }
        }

        private int eventTargetClickConsumedFrame = -1;
        public bool IsAwaitingEventTarget =>
            awaitingEventTarget || eventTargetClickConsumedFrame == Time.frameCount;

        private void UpdateEventTargetInput()
        {
            if (!Input.GetMouseButtonDown(0) ||
                EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject() ||
                Camera.main == null)
            {
                return;
            }

            Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            RaycastHit[] hits = Physics.RaycastAll(ray, 200f);
            if (hits == null || hits.Length == 0)
            {
                return;
            }

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            BoardTileView tile = null;
            for (int index = 0; index < hits.Length; index++)
            {
                BoardTileView candidate = hits[index].collider != null
                    ? hits[index].collider.GetComponent<BoardTileView>()
                    : null;
                if (candidate != null)
                {
                    tile = candidate;
                    break;
                }
            }

            if (tile == null)
            {
                return;
            }

            int targetNodeId = UnityMapGraphFactory.NodeId(tile.Row, tile.Column);
            MatchPlayerState player = match.State.CurrentPlayer;
            if (targetNodeId == player.CurrentNode)
            {
                hud?.SetMatchStatus("请选择另一个地块作为传送目标。");
                return;
            }

            if (isOnlineMatch)
            {
                eventTargetClickConsumedFrame = Time.frameCount;
                awaitingEventTarget = false;
                awaitingLocalCommandCommit = true;
                commandBus.RequestCommand(new EventTeleportCommand(player.Id, targetNodeId));
                return;
            }

            try
            {
                SubmitOfflineCommand(new EventTeleportCommand(player.Id, targetNodeId));
            }
            catch (InvalidOperationException exception)
            {
                hud?.SetMatchStatus(string.Concat("传送失败：", exception.Message));
                return;
            }

            eventTargetClickConsumedFrame = Time.frameCount;
            awaitingEventTarget = false;
            StartCoroutine(PlayHumanEventTeleportTransition(player.Id, targetNodeId));
        }

        private IEnumerator PlayHumanEventTeleportTransition(int playerId, int targetNodeId)
        {
            isMoving = true;
            if (hud != null)
            {
                yield return hud.FadeOutForWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            SynchronizeTokensFromCore(true);
            cameraController?.NotifyPlayerMoved();

            if (hud != null)
            {
                yield return hud.FadeInFromWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            tokensByPlayer.TryGetValue(playerId, out BoardPlayerToken eventWarpToken);
            TriggerWarpArrivalBounce(targetNodeId, eventWarpToken);

            isMoving = false;
            FinishDeferredPhase(string.Concat(
                "玩家 ",
                (playerId + 1).ToString(),
                " 传送到 ",
                NodeLabel(targetNodeId)));
            TickOnlineTurnPresentation();
            hud?.RefreshCardBand(HumanPlayer);
        }

        private IEnumerator PlayTeleportFadeTransition(int playerId)
        {
            teleportTransitionRunning = true;
            isMoving = true;
            if (hud != null)
            {
                yield return hud.FadeOutForWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            SynchronizeTokensFromCore(true);
            cameraController?.NotifyPlayerMoved();

            if (hud != null)
            {
                yield return hud.FadeInFromWarp(1f);
            }
            else
            {
                yield return new WaitForSeconds(1f);
            }

            if (match != null && playerId >= 0 && playerId < match.State.Players.Count)
            {
                tokensByPlayer.TryGetValue(playerId, out BoardPlayerToken teleportedToken);
                TriggerWarpArrivalBounce(match.State.Players[playerId].CurrentNode, teleportedToken);
            }

            teleportTransitionRunning = false;
            isMoving = false;
            automaticTurn = false;
            ResolveDeferredCorePhase();
            hud?.SetDiceInteractable(
                !match.IsFinished &&
                !awaitingRewardChoice &&
                !awaitingShop &&
                IsHumanSeat(match.State.CurrentPlayer) &&
                match.State.Phase == MatchPhase.AwaitRoll);
            ActivateCurrentPlayer();
            hud?.RefreshCardBand(HumanPlayer);
            hud?.RefreshPlayerPanels(match?.State);
            hud?.PumpEvents(match);
        }

        /// <summary>
        /// CPU 的一步：让 AI 看当前信息集做出决策，再把决策翻成一条合法命令。
        /// AI 只能读 <see cref="CpuObservation"/>（公共信息 + 自己的卡槽），也只能 Submit，
        /// 不碰 state —— 这是 R-CPU-001 / R-CPU-002 的硬性要求。
        /// </summary>
        private void AdvanceCpuTurn(MatchPlayerState actor)
        {
            if (isOnlineMatch && HasQueuedPrimaryCommand(actor.Id))
            {
                return;
            }

            if (match.State.Phase == MatchPhase.AwaitCombatPrep)
            {
                if (isOnlineMatch &&
                    match.CurrentPendingCombat != null &&
                    !onlineCombatLoopRunning &&
                    !onlinePresentationRunning &&
                    !isMoving &&
                    !isPlayingCombatPlayback)
                {
                    int attackerId = match.CurrentPendingCombat.AttackerId;
                    StartCoroutine(ResumeOnlineCombatAfterSnapshot(
                        attackerId,
                        match.State.Players[attackerId]));
                }
                else if (!isOnlineMatch)
                {
                    ResolveDeferredCorePhase();
                }

                return;
            }

            if (match.State.Phase != MatchPhase.AwaitRoll &&
                match.State.Phase != MatchPhase.AwaitNorma &&
                match.State.Phase != MatchPhase.AwaitReward &&
                match.State.Phase != MatchPhase.AwaitShop &&
                match.State.Phase != MatchPhase.AwaitEvent &&
                match.State.Phase != MatchPhase.AwaitEventTarget &&
                match.State.Phase != MatchPhase.AwaitHomeUpgrade)
            {
                return;
            }

            CpuBrain brain;
            if (!cpuBrains.TryGetValue(actor.Id, out brain) || brain == null)
            {
                return;
            }

            CpuDecision decision = brain.Decide(CpuObservation.Capture(match));
            switch (decision.Action)
            {
                case CpuAction.Roll:
                    automaticTurn = true;
                    isMoving = true;
                    hud?.SetDiceInteractable(false);
                    if (isOnlineMatch)
                    {
                        // CPU 的 RollCommand 必须先被 committed 队列消费；
                        // 真正的移动锁由 HandleCommittedRoll -> PlanAndSubmitMove 再设置。
                        isMoving = false;
                        BeginCpuCommandInFlight(actor.Id);
                        commandBus.RequestCommand(new RollCommand(actor.Id));
                        break;
                    }

                    int eventStart = match.Events.History.Count;
                    SubmitOfflineCommand(new RollCommand(actor.Id));
                    int roll = match.State.LastRoll;
                    DiceRolledEvent cpuDiceEvent = match.Events.History
                        .Skip(eventStart)
                        .OfType<DiceRolledEvent>()
                        .LastOrDefault();
                    int cpuRaw = cpuDiceEvent != null ? cpuDiceEvent.RawValue : roll;
                    int cpuMod = cpuDiceEvent != null ? cpuDiceEvent.AppliedModifier : 0;
                    hud?.SetDiceResult(cpuRaw, cpuMod);
                    string cpuModSuffix = cpuMod > 0
                        ? string.Concat("+", cpuMod.ToString(), " → ", roll.ToString())
                        : string.Empty;
                    UpdateHudStatus(string.Concat(
                        "CPU P", (actor.Id + 1).ToString(),
                        "（", brain.Personality.Label, "）掷出 ", cpuRaw.ToString(), cpuModSuffix));

                    if (match.Events.History
                        .Skip(eventStart)
                        .OfType<PlayerImmobilizedEvent>()
                        .Any())
                    {
                        UpdateHudStatus(string.Concat(
                            "CPU P", (actor.Id + 1).ToString(),
                            " 被铁丝网禁行，掷出 ", roll.ToString()));
                        StartCoroutine(FinishImmobilizedAfterDiceRoutine(isOnline: false));
                        break;
                    }

                    // 掷完才轮到"走哪条路"，此时 Phase 已经是 AwaitMove，重新观察一次。
                    CpuDecision move = brain.Decide(CpuObservation.Capture(match));
                    StartCoroutine(PlanAndSubmitMove(
                        actor.Id,
                        roll,
                        move.Action == CpuAction.Move ? move : null));
                    break;
                case CpuAction.Move:
                    // 没有先掷骰就拿到 Move（不该发生）：丢掉，下一拍重新决策。
                    break;
                case CpuAction.SetNorma:
                    RequestOrSubmitCommand(new SetNormaCommand(actor.Id, decision.Norma));
                    UpdateHudStatus(string.Concat(
                        "CPU P", (actor.Id + 1).ToString(), " 选了",
                        decision.Norma == NormaType.Shard ? "碎片" : "胜场",
                        "路线"));
                    break;
                case CpuAction.ChooseReward:
                    if (decision.Index == -1 ||
                        (decision.Index >= 0 &&
                         decision.Index < match.CurrentRewardChoices.Count))
                    {
                        RequestOrSubmitCommand(new ChooseRewardCommand(actor.Id, decision.Index));
                    }

                    UpdateHudStatus();
                    break;
                case CpuAction.ShopBuy:
                    RequestOrSubmitCommand(new ShopActionCommand(
                        actor.Id, ShopActionType.Buy, decision.Index));
                    UpdateHudStatus();
                    break;
                case CpuAction.ShopReroll:
                    RequestOrSubmitCommand(new ShopActionCommand(
                        actor.Id, ShopActionType.Reroll, -1));
                    UpdateHudStatus();
                    break;
                case CpuAction.ShopLeave:
                    RequestOrSubmitCommand(new ShopActionCommand(
                        actor.Id, ShopActionType.Leave, -1));
                    UpdateHudStatus();
                    break;
                case CpuAction.EquipCard:
                    RequestOrSubmitCommand(new EquipCardCommand(actor.Id, decision.CardUid));
                    UpdateHudStatus();
                    break;
                case CpuAction.ChooseEvent:
                    RequestOrSubmitCommand(new EventChoiceCommand(actor.Id, decision.Index));
                    UpdateHudStatus();
                    break;
                case CpuAction.EventTeleport:
                    int teleportNode = decision.NodeId >= 0 && decision.NodeId != actor.CurrentNode
                        ? decision.NodeId
                        : graph.Nodes.Select(node => node.Id).FirstOrDefault(nodeId => nodeId != actor.CurrentNode);
                    if (isOnlineMatch)
                    {
                        BeginCpuCommandInFlight(actor.Id);
                        commandBus.RequestCommand(new EventTeleportCommand(actor.Id, teleportNode));
                    }
                    else
                    {
                        SubmitOfflineCommand(new EventTeleportCommand(actor.Id, teleportNode));
                        StartCoroutine(PlayTeleportFadeTransition(actor.Id));
                    }
                    UpdateHudStatus();
                    break;
                case CpuAction.HomeUpgrade:
                    HomeUpgradeChoice chosenUpgrade = decision.UpgradeChoice;
                    if (isOnlineMatch)
                    {
                        BeginCpuCommandInFlight(actor.Id);
                        commandBus.RequestCommand(new HomeUpgradeCommand(actor.Id, chosenUpgrade));
                    }
                    else
                    {
                        SubmitOfflineCommand(new HomeUpgradeCommand(actor.Id, chosenUpgrade));
                        FinishDeferredPhase(null);
                    }
                    UpdateHudStatus();
                    break;
            }
        }

        private void UpdateHudStatus(string action = null)
        {
            if (match == null)
            {
                return;
            }

            RefreshMonsterPresentation();
            centerIndicator?.SetState(
                match.State.RoundNumber,
                match.State.MonsterPhase,
                match.State.IsEndgameActive);
            SyncStagePhaseVfx();
            if (hud == null)
            {
                return;
            }

            if (match.IsFinished)
            {
                hud.SetMatchStatus(
                    $"对局结束  ·  玩家 {match.State.WinnerPlayerId + 1} 获胜");
                hud.RefreshPlayerPanels(match.State);
                hud.PumpEvents(match, deferredEventPumpEndIndex);
                hud.RefreshFieldInfo(match.State, mapDisplayName);
                if (!deferVictoryOverlay && !victoryShown)
                {
                    victoryShown = true;
                    if (isOnlineMatch)
                    {
                        hud.ShowOnlineVictory(BuildOnlineVictorySummary(), ReturnToStartMenu);
                    }
                    else
                    {
                        hud.ShowVictory(
                            matchElapsedSeconds,
                            match.State.RoundNumber,
                            ReturnToStartMenu,
                            lastEndgameDamageDealt);
                    }
                }

                return;
            }

            MatchPlayerState player = match.State.CurrentPlayer;
            int battleCapacity = player.Level <= 5
                ? LoadoutRules.GetBattleCapacity(player.Level)
                : 10;
            string roundSummary = match.State.IsEndgameActive
                ? "阶段 ?  ·  轮次 ??"
                : $"回合 {match.State.TurnNumber}  ·  轮次 {match.State.RoundNumber}";
            int displayedWins = hud.GetDisplayedWins(player);
            string status =
                $"{GameSession.CurrentModeLabel}  ·  " +
                $"{roundSummary}  ·  " +
                $"玩家 {player.Id + 1}  ·  碎片 {player.Shards}  ·  胜场 {displayedWins}  ·  " +
                $"装配 {player.BattleCardWidth}/{battleCapacity}c  ·  " +
                $"预备栏 {player.BagCardWidth}/{LoadoutRules.BagCapacity}c";
            if (!string.IsNullOrWhiteSpace(action))
            {
                status += $"  ·  {action}";
            }

            hud.SetMatchStatus(status);
            // 卡槽带永远只显示本地玩家自己的藏品：轮到别人时也不能变成别人的牌，
            // 这样玩家在自己的回合之外也能整理装配（R-TURN-002 免费动作）。
            hud.ShowCards(HumanPlayer);
            hud.RefreshPlayerPanels(match.State);
            hud.PumpEvents(match, deferredEventPumpEndIndex);
            hud.RefreshFieldInfo(match.State, mapDisplayName);
        }

        private static void ReturnToStartMenu()
        {
            Time.timeScale = 1f;
            GameSession.BackToMenu();
        }

        public void SaveAndReturnToMenu()
        {
            FlushCurrentSave();
            Time.timeScale = 1f;
            GameSession.BackToMenu();
        }

        private void OnDestroy()
        {
            if (match != null)
            {
                match.TurnInitialStateReady -= OnTurnInitialStateReady;
            }

            matchFinishedSubscription?.Dispose();
            matchFinishedSubscription = null;
            matchStats?.Dispose();
            matchStats = null;

            if (commandBus != null)
            {
                commandBus.CommandRejected -= OnCommandRejected;
                commandBus.SnapshotSyncReceived -= OnSnapshotSyncReceived;
                commandBus.Dispose();
                commandBus = null;
            }

            SteamLobbyService lobby = SteamLobbyService.InstanceOrNull;
            if (lobby != null)
            {
                lobby.SeatDisconnectedInMatch -= OnOnlineSeatDisconnected;
                lobby.SeatReconnectedInMatch -= OnOnlineSeatReconnected;
                lobby.HostLeftInMatch -= OnOnlineHostLeft;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                FlushCurrentSave();
            }
        }

        private void OnApplicationQuit()
        {
            FlushCurrentSave();
        }

        private void OnTurnInitialStateReady()
        {
            if (isOnlineMatch || match == null || match.IsFinished)
            {
                return;
            }

            CaptureAndSaveTurnStartSnapshot();
        }

        private void OnMatchFinishedEvent(MatchFinishedEvent _)
        {
            if (isOnlineMatch)
            {
                // 联机模式下跳过所有本地存档逻辑；完赛后通知大厅不再弹出断线阻断窗。
                SteamLobbyService.InstanceOrNull?.MarkMatchFinished();
                return;
            }

            SaveFinishedMatchSnapshot();
        }

        private void CaptureAndSaveTurnStartSnapshot()
        {
            if (isOnlineMatch || match == null)
            {
                return;
            }

            currentTurnStartSave = BuildSaveData(isFinished: match.IsFinished);
            GameSaveSystem.SaveMatch(currentTurnStartSave);
        }

        private void SaveFinishedMatchSnapshot()
        {
            if (isOnlineMatch || match == null || finishedSaveWritten)
            {
                return;
            }

            finishedSaveWritten = true;
            currentTurnStartSave = BuildSaveData(isFinished: true);
            GameSaveSystem.SaveMatch(currentTurnStartSave);
        }

        private void FlushCurrentSave()
        {
            if (isOnlineMatch || match == null)
            {
                return;
            }

            if (match.IsFinished)
            {
                SaveFinishedMatchSnapshot();
                return;
            }

            if (currentTurnStartSave == null)
            {
                currentTurnStartSave = BuildSaveData(isFinished: false);
            }

            GameSaveSystem.SaveMatch(currentTurnStartSave);
        }

        private GameSaveData BuildSaveData(bool isFinished)
        {
            GameSaveData data = new GameSaveData
            {
                Version = GameSaveSystem.CurrentVersion,
                IsFinished = isFinished,
                WinnerPlayerId = isFinished ? match.State.WinnerPlayerId : -1,
                MapId = GameSession.SelectedMapId,
                GameMode = (int)GameSession.Mode,
                HumanSeat = humanSeat,
                UseFixedSeed = useFixedSeed,
                FixedMatchSeed = matchSeed.ToString(CultureInfo.InvariantCulture),
                ElapsedSeconds = matchElapsedSeconds,
                Match = match.ExportSnapshot()
            };

            IReadOnlyList<LobbySeat> seats = LobbyState.Seats;
            for (int index = 0; index < seats.Count; index++)
            {
                LobbySeat seat = seats[index];
                data.LobbySeats.Add(new LobbySeatSaveData
                {
                    Index = seat.Index,
                    Kind = (int)seat.Kind,
                    Archetype = (int)seat.Archetype,
                    Difficulty = (int)seat.Difficulty,
                    Ready = seat.Ready,
                    CharacterId = seat.CharacterId ?? string.Empty
                });
            }

            foreach (KeyValuePair<int, CpuBrain> pair in cpuBrains.OrderBy(entry => entry.Key))
            {
                if (pair.Value == null)
                {
                    continue;
                }

                data.CpuBrains.Add(new CpuBrainSaveData
                {
                    PlayerId = pair.Key,
                    Archetype = (int)pair.Value.Personality.Archetype,
                    Difficulty = (int)pair.Value.Personality.Difficulty,
                    RandomState = pair.Value.RandomState.ToString(CultureInfo.InvariantCulture)
                });
            }

            return data;
        }

        private void RestoreCpuBrains(GameSaveData saveData)
        {
            cpuBrains.Clear();
            if (match == null || humanSeat < 0)
            {
                return;
            }

            Dictionary<int, CpuBrainSaveData> savedBySeat = new Dictionary<int, CpuBrainSaveData>();
            if (saveData != null && saveData.CpuBrains != null)
            {
                for (int index = 0; index < saveData.CpuBrains.Count; index++)
                {
                    CpuBrainSaveData entry = saveData.CpuBrains[index];
                    if (entry != null)
                    {
                        savedBySeat[entry.PlayerId] = entry;
                    }
                }
            }

            foreach (MatchPlayerState player in match.State.Players)
            {
                if (player.Id == humanSeat)
                {
                    continue;
                }

                if (savedBySeat.TryGetValue(player.Id, out CpuBrainSaveData saved) &&
                    Enum.IsDefined(typeof(CpuArchetype), saved.Archetype) &&
                    Enum.IsDefined(typeof(CpuDifficulty), saved.Difficulty))
                {
                    CpuPersonality personality = CpuPersonality.Create(
                        (CpuArchetype)saved.Archetype,
                        (CpuDifficulty)saved.Difficulty);
                    CpuBrain brain = new CpuBrain(
                        player.Id,
                        personality,
                        MatchSeed.Derive(activeSeed, 0x43505500UL + (ulong)player.Id));
                    if (ulong.TryParse(
                            saved.RandomState,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out ulong rngState))
                    {
                        brain.RestoreRandomState(rngState);
                    }

                    cpuBrains[player.Id] = brain;
                }
                else
                {
                    CpuPersonality basePersonality = LobbyState.PersonalityFor(player.Id);
                    CpuPersonality personality = CpuPersonality.Create(
                        basePersonality.Archetype,
                        (CpuDifficulty)GameSettings.CpuDifficultyLevel);
                    cpuBrains[player.Id] = new CpuBrain(
                        player.Id,
                        personality,
                        MatchSeed.Derive(activeSeed, 0x43505500UL + (ulong)player.Id));
                }
            }
        }

        private void RefreshMonsterPresentation()
        {
            if (match == null)
            {
                return;
            }

            if (match.State.IsEndgameActive)
            {
                if (!endgameVisualsApplied)
                {
                    endgameVisualsApplied = true;
                    int idx = 0;
                    foreach (BoardTileView tile in tilesByNode.Values
                                 .OrderBy(t => t != null ? t.Row + t.Column : 0)
                                 .ThenBy(t => t != null ? t.Column : 0))
                    {
                        if (tile == null)
                        {
                            continue;
                        }

                        float delay = Mathf.Min(0.28f, idx * 0.006f);
                        tile.SetEndgamePresentation(true, delay);
                        idx++;
                    }
                }

                return;
            }

            bool boss = match.State.MonsterPhase == MonsterPhase.Late;
            lastMonsterPhase = match.State.MonsterPhase;
            foreach (KeyValuePair<int, BoardTileView> pair in tilesByNode)
            {
                BoardTileView tile = pair.Value;
                if (tile != null && MatchState.IsMonsterTile(tile.TileType))
                {
                    tile.SetBossPresentation(boss);
                }
            }
        }

        private int ResolveEntryPlayerId()
        {
            switch (GameEntryContext.EntryAngleDegrees)
            {
                case 0:
                    return 1;
                case 90:
                    return 0;
                case 180:
                    return 3;
                case 270:
                    return 2;
                default:
                    return 0;
            }
        }

        private static string GetArrowSymbol(Vector2Int from, Vector2Int to)
        {
            int rowDelta = to.x - from.x;
            int columnDelta = to.y - from.y;
            if (Mathf.Abs(columnDelta) > Mathf.Abs(rowDelta))
            {
                return columnDelta > 0 ? "→" : "←";
            }

            return rowDelta > 0 ? "↓" : "↑";
        }

        private static Vector3 GetStandingPosition(
            BoardPlayerToken token,
            BoardTileView tile)
        {
            Vector3 tilePosition = tile.transform.position;
            float tokenHalfHeight = token.transform.lossyScale.y * 0.5f;
            tilePosition.y = tile.RestTopWorldY + tokenHalfHeight + 0.01f;
            return tilePosition;
        }

        // ------------------------------------------------------------------ 联机命令总线与观战演出

        private void SubmitOfflineCommand(IMatchCommand command)
        {
            if (commandBus != null)
            {
                commandBus.RequestCommand(command);
                while (commandBus.TryDequeueCommitted(out CommittedCommand committed))
                {
                    match.Submit(committed.Command);
                }

                return;
            }

            match.Submit(command);
        }

        private void RequestOrSubmitCommand(IMatchCommand command)
        {
            if (isOnlineMatch)
            {
                if (CommandSerializer.TryGetPlayerId(command, out int pid) &&
                    pid >= 0 &&
                    pid < match.State.Players.Count)
                {
                    MatchPlayerState cmdPlayer = match.State.Players[pid];
                    if (IsLocalHumanSeat(cmdPlayer))
                    {
                        awaitingLocalCommandCommit = true;
                    }
                    else if (commandBus.IsHost && IsCpuSeat(cmdPlayer))
                    {
                        BeginCpuCommandInFlight(pid);
                    }
                }
                else
                {
                    BeginCpuCommandInFlight(-1);
                }

                commandBus.RequestCommand(command);
                return;
            }

            SubmitOfflineCommand(command);
        }

        private void DrainCommittedCommands()
        {
            if (commandBus == null || match == null)
            {
                return;
            }

            while (commandBus.TryPeekNextCommitted(out CommittedCommand next))
            {
                if (!CanConsumeCommittedCommand(next.Command))
                {
                    break;
                }

                commandBus.TryDequeueCommitted(out CommittedCommand committed);
                if (!ExecuteCommittedCommand(committed))
                {
                    break;
                }
            }
        }

        private bool CanConsumeCommittedCommand(IMatchCommand command)
        {
            if (playingOpeningAnimation || teleportTransitionRunning || isPlayingCombatPlayback)
            {
                return false;
            }

            if (command is CombatPrepReadyCommand)
            {
                return match != null &&
                       match.State.Phase == MatchPhase.AwaitCombatPrep;
            }

            if (CommandSerializer.IsFreeCardCommand(command))
            {
                return true;
            }

            if (command is ResolvePendingCombatCommand)
            {
                return onlineAwaitingCombatResolution && !onlineDefenderCountdownActive;
            }

            return !onlinePresentationRunning && !isMoving;
        }

        private bool ExecuteCommittedCommand(CommittedCommand committed)
        {
            IMatchCommand cmd = committed.Command;
            if (cmd == null)
            {
                return true;
            }

            int eventStart = match.Events.History.Count;
            try
            {
                match.Submit(cmd);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Online] Committed command failed locally: " + ex.Message);
                if (!commandBus.IsHost)
                {
                    commandBus.RequestSnapshotSync();
                    return false;
                }

                TryHostSelfSyncFromAuthoritativeMatch();
                return false;
            }

            if (committed.HasAuthoritativeHash)
            {
                ulong localHash = match.ComputeStateHash();
                if (localHash != committed.ExpectedStateHash)
                {
                    Debug.LogWarning(
                        $"[Online] Hash mismatch at seq={committed.Seq}: local={localHash} expected={committed.ExpectedStateHash}");
                    if (!commandBus.IsHost)
                    {
                        commandBus.RequestSnapshotSync();
                        return false;
                    }

                    TryHostSelfSyncFromAuthoritativeMatch();
                    return false;
                }
            }

            // 免费卡槽命令与战前 Ready 信号不会占用本地真人主流程锁；
            // 但若房主 CPU 通过 RequestOrSubmitCommand 发出了 EquipCard 等卡槽指令，仍须按归属释放 cpuActionInFlight。
            if (CommandSerializer.IsFreeCardCommand(cmd))
            {
                if (commandBus != null &&
                    commandBus.IsHost &&
                    CommandSerializer.TryGetPlayerId(cmd, out int freePid) &&
                    freePid >= 0 &&
                    freePid < match.State.Players.Count &&
                    (inFlightCpuCommandPlayerId < 0
                        ? IsCpuSeat(match.State.Players[freePid])
                        : freePid == inFlightCpuCommandPlayerId))
                {
                    ClearCpuCommandInFlight();
                }

                hud?.RefreshCardBand(HumanPlayer);
                UpdateHudStatus();
                RefreshActiveAcquisitionPanels();
                return true;
            }

            if (cmd is CombatPrepReadyCommand)
            {
                UpdateHudStatus();
                return true;
            }

            if (CommandSerializer.TryGetPlayerId(cmd, out int cmdPlayerId) &&
                cmdPlayerId >= 0 &&
                cmdPlayerId < match.State.Players.Count)
            {
                MatchPlayerState cmdPlayer = match.State.Players[cmdPlayerId];
                if (IsLocalHumanSeat(cmdPlayer))
                {
                    awaitingLocalCommandCommit = false;
                }

                if (commandBus != null &&
                    commandBus.IsHost &&
                    (inFlightCpuCommandPlayerId < 0
                        ? IsCpuSeat(cmdPlayer)
                        : cmdPlayerId == inFlightCpuCommandPlayerId))
                {
                    ClearCpuCommandInFlight();
                }
            }
            else
            {
                awaitingLocalCommandCommit = false;
                ClearCpuCommandInFlight();
            }

            switch (cmd)
            {
                case RollCommand rollCmd:
                    HandleCommittedRoll(rollCmd.PlayerId, eventStart);
                    break;
                case MoveCommand moveCmd:
                    List<GameEvent> moveEvents = match.Events.History.Skip(eventStart).ToList();
                    StartCoroutine(PresentCommittedMoveRoutine(moveCmd, moveEvents));
                    break;
                case ResolvePendingCombatCommand resolveCmd:
                    List<GameEvent> combatEvents = match.Events.History.Skip(eventStart).ToList();
                    int attackerId = resolveCmd.PlayerId;
                    CombatResolvedEvent firstResolved = combatEvents.OfType<CombatResolvedEvent>().FirstOrDefault();
                    if (firstResolved != null && firstResolved.AttackerId >= 0 && firstResolved.AttackerId < match.State.Players.Count)
                    {
                        attackerId = firstResolved.AttackerId;
                    }

                    MatchPlayerState combatAttacker =
                        attackerId >= 0 && attackerId < match.State.Players.Count
                            ? match.State.Players[attackerId]
                            : match.State.CurrentPlayer;
                    onlinePendingCombatSlices = DeferCombatSlices(combatEvents, eventStart, combatAttacker);
                    onlinePendingCombatTeleport = combatEvents
                        .OfType<PlayerTeleportedEvent>()
                        .LastOrDefault(e => combatAttacker != null && e.PlayerId == combatAttacker.Id);
                    onlinePendingCombatCompleted = true;
                    onlineAwaitingCombatResolution = false;
                    hud?.RefreshCardBand(HumanPlayer);
                    UpdateHudStatus();
                    break;
                case ShopActionCommand shopCmd:
                    hud?.RefreshCardBand(HumanPlayer);
                    if (shopCmd.Action != ShopActionType.Leave &&
                        match.State.Phase == MatchPhase.AwaitShop &&
                        match.CurrentShop != null)
                    {
                        // 仅本机行动方且商店仍处于等待态时刷新弹窗，防止远程玩家逛店或刚点击离开后被滞后 Buy 复活死窗。
                        if (IsLocalHumanSeat(match.State.CurrentPlayer) && awaitingShop)
                        {
                            RefreshShopPanel();
                        }

                        UpdateHudStatus();
                    }
                    else
                    {
                        FinishDeferredPhase(null);
                    }
                    break;
                case HomeUpgradeCommand upgradeCmd:
                    hud?.RefreshCardBand(HumanPlayer);
                    UpdateHudStatus();
                    if (match.State.Phase == MatchPhase.AwaitCombatPrep && match.CurrentPendingCombat != null)
                    {
                        StartCoroutine(PresentCommittedPostUpgradeCombatRoutine(upgradeCmd.PlayerId));
                    }
                    else
                    {
                        FinishDeferredPhase(null);
                    }
                    break;
                case EventTeleportCommand teleportCmd:
                    StartCoroutine(PlayHumanEventTeleportTransition(teleportCmd.PlayerId, teleportCmd.TargetNodeId));
                    break;
                case EventChoiceCommand eventChoiceCmd:
                    hud?.RefreshCardBand(HumanPlayer);
                    FinishDeferredPhase(null);
                    TryShowHighStakesOutcome(eventStart, eventChoiceCmd.PlayerId);
                    break;
                default:
                    hud?.RefreshCardBand(HumanPlayer);
                    FinishDeferredPhase(null);
                    break;
            }

            return true;
        }

        private void HandleCommittedRoll(int playerId, int eventStart)
        {
            MatchPlayerState roller = match.State.Players[playerId];
            int roll = match.State.LastRoll;
            DiceRolledEvent diceEvent = match.Events.History
                .Skip(eventStart)
                .OfType<DiceRolledEvent>()
                .LastOrDefault();
            int raw = diceEvent != null ? diceEvent.RawValue : roll;
            int mod = diceEvent != null ? diceEvent.AppliedModifier : 0;
            hud?.SetDiceResult(raw, mod);
            hud?.SetDiceModifier(GetActiveRollModifier(roller));

            PlayerImmobilizedEvent immobilized = match.Events.History
                .Skip(eventStart)
                .OfType<PlayerImmobilizedEvent>()
                .LastOrDefault();
            if (immobilized != null)
            {
                UpdateHudStatus($"玩家 {playerId + 1} 被铁丝网禁行，掷出 {roll}");
                StartCoroutine(FinishImmobilizedAfterDiceRoutine(isOnline: true));
                return;
            }

            if (HasQueuedMoveCommand(playerId))
            {
                // 队列中已存在该玩家的 MoveCommand（例如断线期间连发 Roll+Move），交由 DrainCommittedCommands 直接消费，避免循环重走。
                return;
            }

            if (IsLocalHumanSeat(roller))
            {
                LaunchMovePlan(playerId, roll);
                return;
            }

            if (commandBus.IsHost && IsCpuSeat(roller) &&
                cpuBrains.TryGetValue(playerId, out CpuBrain brain) && brain != null)
            {
                automaticTurn = true;
                CpuDecision movePlan = brain.Decide(CpuObservation.Capture(match));
                LaunchMovePlan(
                    playerId,
                    roll,
                    movePlan.Action == CpuAction.Move ? movePlan : null);
                return;
            }

            UpdateHudStatus($"玩家 {playerId + 1} 掷出 {roll}，移动中…");
        }

        private IEnumerator PresentCommittedMoveRoutine(
            MoveCommand moveCmd,
            List<GameEvent> turnEvents)
        {
            onlinePresentationRunning = true;
            isMoving = true;
            deferVictoryOverlay = true;

            int playerId = moveCmd.PlayerId;
            MatchPlayerState movingPlayer = match.State.Players[playerId];
            tokensByPlayer.TryGetValue(playerId, out activeToken);
            turnHighlightRig?.SetActiveToken(activeToken, playerId, !playingOpeningAnimation);
            cameraController?.SetFollowTarget(
                cameraFollowEnabled && activeToken != null ? activeToken.transform : null);

            bool alreadyWalked = localPreAnimatedMovePlayerId == playerId;
            int countdownPlayedForDefenderId = alreadyWalked ? pendingOnlineCountdownDefenderId : -1;
            List<PlayerMovedEvent> moveSteps = turnEvents.OfType<PlayerMovedEvent>().ToList();
            int walkStepCount = moveSteps.Count;
            if (alreadyWalked)
            {
                localPreAnimatedMovePlayerId = -1;
                pendingOnlineCountdownDefenderId = -1;
            }
            else if (activeToken != null)
            {
                yield return WaitForDiceRollAnimation();
                cameraController?.SetPlayerMoving(true);
                for (int s = 0; s < moveSteps.Count; s++)
                {
                    PlayerMovedEvent stepEvent = moveSteps[s];
                    if (tilesByNode.TryGetValue(stepEvent.FromNodeId, out BoardTileView fromTile) &&
                        tilesByNode.TryGetValue(stepEvent.ToNodeId, out BoardTileView toTile))
                    {
                        UpdateHudStatus($"玩家 {playerId + 1} 移动 {s + 1}/{moveSteps.Count}");
                        yield return AnimateStep(activeToken, fromTile, toTile, s == moveSteps.Count - 1);
                        Vector2Int stepCell = UnityMapGraphFactory.CellFromNodeId(stepEvent.ToNodeId);
                        activeToken.SetBoardCell(stepCell.x, stepCell.y);
                    }
                }

                cameraController?.SetPlayerMoving(false);
            }

            PlayerTeleportedEvent teleport = turnEvents
                .OfType<PlayerTeleportedEvent>()
                .LastOrDefault();
            if (teleport != null)
            {
                TriggerWarpBurstVfx(teleport);
                UpdateHudStatus($"传送 {NodeLabel(teleport.FromNodeId)} → {NodeLabel(teleport.ToNodeId)}");
                if (hud != null)
                {
                    yield return hud.FadeOutForWarp(1f);
                }
                else
                {
                    yield return new WaitForSeconds(1f);
                }

                if (activeToken != null)
                {
                    Vector2Int warpCell = UnityMapGraphFactory.CellFromNodeId(teleport.ToNodeId);
                    activeToken.SetBoardCell(warpCell.x, warpCell.y);
                }

                SynchronizeTokensFromCore(true);
                cameraController?.NotifyPlayerMoved();
                if (hud != null)
                {
                    yield return hud.FadeInFromWarp(1f);
                }
                else
                {
                    yield return new WaitForSeconds(1f);
                }

                TriggerWarpArrivalBounce(teleport.ToNodeId, activeToken);
            }

            SynchronizeTokensFromCore(false);
            cameraController?.SetPlayerMoving(false);
            cameraController?.NotifyPlayerMoved();
            hud?.RefreshCardBand(HumanPlayer);
            UpdateHudStatus();

            if (match.State.Phase == MatchPhase.AwaitCombatPrep && match.CurrentPendingCombat != null)
            {
                yield return ResolvePendingCombatOnlineLoop(
                    playerId,
                    movingPlayer,
                    countdownPlayedForDefenderId,
                    alreadyWalked ? walkStepCount : 0,
                    alreadyWalked && teleport != null);
            }

            deferVictoryOverlay = false;
            onlinePresentationRunning = false;

            if (match.State.Phase == MatchPhase.AwaitHomeUpgrade)
            {
                if (IsLocalHumanSeat(movingPlayer))
                {
                    HomeUpgradeChoice choice = HomeUpgradeChoice.Decline;
                    MapNode arrivalNode = graph.GetNode(movingPlayer.CurrentNode);
                    yield return PromptHomeUpgradeDecision(
                        movingPlayer,
                        arrivalNode,
                        stoppingHere: true,
                        value => choice = value);
                    // 升级选择已经结束本地移动表现；释放移动锁后 committed
                    // HomeUpgradeCommand 才能在下一帧被消费。
                    cameraController?.SetPlayerMoving(false);
                    isMoving = false;
                    awaitingLocalCommandCommit = true;
                    commandBus.RequestCommand(new HomeUpgradeCommand(playerId, choice));
                    yield break;
                }

                if (commandBus.IsHost && IsCpuSeat(movingPlayer) && !HasQueuedPrimaryCommand(playerId))
                {
                    HomeUpgradeChoice cpuUpgradeChoice = movingPlayer.MeetsCurrentNorma()
                        ? HomeUpgradeChoice.Auto
                        : HomeUpgradeChoice.Decline;
                    if (cpuBrains.TryGetValue(playerId, out CpuBrain upgradeBrain) && upgradeBrain != null)
                    {
                        CpuDecision upgradeDecision = upgradeBrain.Decide(CpuObservation.Capture(match));
                        if (upgradeDecision.Action == CpuAction.HomeUpgrade)
                        {
                            cpuUpgradeChoice = upgradeDecision.UpgradeChoice;
                        }
                    }

                    BeginCpuCommandInFlight(playerId);
                    commandBus.RequestCommand(new HomeUpgradeCommand(playerId, cpuUpgradeChoice));
                }

                isMoving = false;
                yield break;
            }

            if (match.IsFinished)
            {
                UpdateHudStatus();
            }

            if (!HasQueuedPrimaryCommand())
            {
                ResolveDeferredCorePhase();
            }

            if (!teleportTransitionRunning)
            {
                isMoving = false;
                automaticTurn = false;
                TickOnlineTurnPresentation();
                hud?.SetDiceInteractable(
                    !match.IsFinished &&
                    !awaitingRewardChoice &&
                    !awaitingShop &&
                    IsHumanSeat(match.State.CurrentPlayer) &&
                    match.State.Phase == MatchPhase.AwaitRoll);
                ActivateCurrentPlayer();
            }

            UpdateHudStatus();
        }

        private IEnumerator PresentCommittedPostUpgradeCombatRoutine(int playerId)
        {
            onlinePresentationRunning = true;
            isMoving = true;
            deferVictoryOverlay = true;
            MatchPlayerState movingPlayer = match.State.Players[playerId];
            yield return ResolvePendingCombatOnlineLoop(playerId, movingPlayer, -1);
            deferVictoryOverlay = false;
            onlinePresentationRunning = false;
            isMoving = false;
            automaticTurn = false;
            TickOnlineTurnPresentation();
            UpdateHudStatus();
            if (!HasQueuedPrimaryCommand())
            {
                ResolveDeferredCorePhase();
            }

            ActivateCurrentPlayer();
        }

        private IEnumerator ResolvePendingCombatOnlineLoop(
            int playerId,
            MatchPlayerState movingPlayer,
            int countdownPlayedForDefenderId,
            int remoteWalkSteps = 0,
            bool hadRemoteWarp = false)
        {
            if (onlineCombatLoopRunning)
            {
                yield break;
            }

            onlineCombatLoopRunning = true;
            int combatIndex = 0;
            while (match.State.Phase == MatchPhase.AwaitCombatPrep && match.CurrentPendingCombat != null)
            {
                PendingCombatInfo pending = match.CurrentPendingCombat;
                MatchPlayerState defenderPlayer = pending.DefenderPlayerId >= 0 &&
                                                  pending.DefenderPlayerId < match.State.Players.Count
                    ? match.State.Players[pending.DefenderPlayerId]
                    : null;
                bool defenderIsHuman = defenderPlayer != null && IsLocalHumanSeat(defenderPlayer);
                bool humanInvolved = IsLocalHumanSeat(movingPlayer) || defenderIsHuman;
                bool isEndgameBoss = pending.IsUnknownHealth || pending.IsEndgameAnomaly;
                bool isPvpOnline = isOnlineMatch && defenderPlayer != null && !isEndgameBoss;
                bool countdownAlreadyPlayed =
                    pending.DefenderPlayerId >= 0 &&
                    pending.DefenderPlayerId == countdownPlayedForDefenderId;
                bool canLocalResolve = IsLocalHumanSeat(movingPlayer) ||
                                       (commandBus.IsHost && IsCpuSeat(movingPlayer));
                bool hostTakeoverNeeded = !canLocalResolve;

                onlinePendingCombatCompleted = false;
                onlinePendingCombatSlices = null;
                onlinePendingCombatTeleport = null;
                onlineAwaitingCombatResolution = true;

                bool localIsAttacker = IsLocalHumanSeat(movingPlayer);
                bool localIsDefender = defenderIsHuman;
                bool localIsParticipant = localIsAttacker || localIsDefender;
                bool allowSkip = isEndgameBoss
                    ? canLocalResolve
                    : localIsParticipant;
                float prepDeadline = Time.unscaledTime + 7f;
                // 进攻方（含房主托管/CPU 预走格）已播完走格/传送动画，防守方晚 1.5~4.5s 才开始 7s 计时；
                // 仅在超时路径补偿缓冲（附 0.5s 倒计时尾停与网络往返余量），双端 Ready 立即结算。
                float remoteWalkCompensation =
                    combatIndex == 0 && isPvpOnline && canLocalResolve && !localIsDefender &&
                    (remoteWalkSteps > 0 || hadRemoteWarp)
                        ? Mathf.Min(5f, remoteWalkSteps * stepDuration + (hadRemoteWarp ? 2f : 0f) + 0.5f)
                        : 0f;

                // CPU 参战方由房主自动 Ready；人类参战方点击 Skip 时再发送 Ready。
                if (commandBus.IsHost)
                {
                    if (IsCpuSeat(movingPlayer))
                    {
                        commandBus.RequestCommand(new CombatPrepReadyCommand(movingPlayer.Id));
                    }

                    if (defenderPlayer != null && IsCpuSeat(defenderPlayer))
                    {
                        commandBus.RequestCommand(new CombatPrepReadyCommand(defenderPlayer.Id));
                    }
                }

                int localReadyId = -1;
                if (localIsParticipant)
                {
                    localReadyId = humanSeat >= 0
                        ? humanSeat
                        : (localIsAttacker
                            ? movingPlayer.Id
                            : defenderPlayer != null ? defenderPlayer.Id : -1);
                }

                bool shouldShowIntro = hud != null && (humanInvolved || isEndgameBoss) && !countdownAlreadyPlayed;
                bool localCountdownDone = false;
                bool localSkipped = false;
                onlineDefenderCountdownActive = localIsDefender && !canLocalResolve && shouldShowIntro && !isEndgameBoss;
                Action onLocalSkipped = null;
                if (allowSkip)
                {
                    // 点击 Skip 就立刻把本方标记为 Ready；PvP 只有攻守双方都 Ready 才会提前开战。
                    onLocalSkipped = () =>
                    {
                        localSkipped = true;
                        onlineDefenderCountdownActive = false;
                        if (localReadyId >= 0)
                        {
                            commandBus.RequestCommand(new CombatPrepReadyCommand(localReadyId));
                        }
                    };
                }

                if (shouldShowIntro)
                {
                    MatchPlayerState leftPlayer = movingPlayer;
                    MatchPlayerState rightPlayer = defenderPlayer;
                    string countdownOpponentName = isEndgameBoss
                        ? "???"
                        : (defenderPlayer == null
                            ? pending.OpponentDisplayName
                            : $"玩家 {defenderPlayer.Id + 1}");
                    int enemyLevel = pending.OpponentLevel;
                    int enemyMaxHealth = pending.OpponentMaxHealth;
                    bool isBoss = pending.IsBoss;
                    IReadOnlyList<CardSlot> enemySlots = pending.OpponentSlots;

                    if (!isEndgameBoss && defenderPlayer != null && humanSeat >= 0 && defenderPlayer.Id == humanSeat)
                    {
                        leftPlayer = defenderPlayer;
                        rightPlayer = movingPlayer;
                        countdownOpponentName = $"玩家 {movingPlayer.Id + 1}";
                        enemyLevel = movingPlayer.Level;
                        enemyMaxHealth = BattleConfig.GetMaxHealth(movingPlayer.Level);
                        isBoss = false;
                        enemySlots = movingPlayer.BattleSlots;
                    }

                    hud.ShowCombatCountdown(
                        leftPlayer,
                        rightPlayer,
                        countdownOpponentName,
                        enemyLevel,
                        enemyMaxHealth,
                        isBoss,
                        enemySlots,
                        () =>
                        {
                            localCountdownDone = true;
                            onlineDefenderCountdownActive = false;
                        },
                        isEndgameBoss,
                        allowSkip,
                        isEndgameBoss,
                        onLocalSkipped,
                        waitForOpponentOnSkip: isPvpOnline,
                        holdOpenAtZero: isPvpOnline);
                }
                else
                {
                    localCountdownDone = true;
                    onlineDefenderCountdownActive = false;
                }

                bool hostTakeoverReadySent = false;
                if (canLocalResolve)
                {
                    if (localIsAttacker)
                    {
                        // 等本地倒计时结束，或玩家提前点击 Skip。
                        while (!localCountdownDone && !localSkipped)
                        {
                            yield return null;
                        }

                        if (localSkipped || remoteWalkCompensation > 0f)
                        {
                            float readyDeadline = isEndgameBoss
                                ? float.PositiveInfinity
                                : prepDeadline + remoteWalkCompensation;
                            float nextReadyRetryAt = Time.unscaledTime + 3f;
                            while (match.CurrentPendingCombat != null &&
                                   !match.CurrentPendingCombat.AllReady)
                            {
                                if (Time.unscaledTime >= readyDeadline)
                                {
                                    break;
                                }

                                // 若 Ready 包因瞬断丢失，定期补发一次，避免终局战无限期僵死。
                                if (localSkipped &&
                                    localReadyId >= 0 &&
                                    Time.unscaledTime >= nextReadyRetryAt &&
                                    !match.CurrentPendingCombat.ReadyPlayerIds.Contains(localReadyId))
                                {
                                    nextReadyRetryAt = Time.unscaledTime + 3f;
                                    commandBus.RequestCommand(new CombatPrepReadyCommand(localReadyId));
                                }

                                yield return null;
                            }
                        }

                        awaitingLocalCommandCommit = true;
                        commandBus.RequestCommand(new ResolvePendingCombatCommand(playerId));
                    }
                    else
                    {
                        // CPU 发起方也由房主代发：等双方 Ready，7 秒（含远程走格补偿）后兜底开战。
                        float deadline = isEndgameBoss
                            ? float.PositiveInfinity
                            : prepDeadline + remoteWalkCompensation;
                        while (match.CurrentPendingCombat != null &&
                               !match.CurrentPendingCombat.AllReady)
                        {
                            if (Time.unscaledTime >= deadline)
                            {
                                break;
                            }

                            yield return null;
                        }

                        BeginCpuCommandInFlight(playerId);
                        commandBus.RequestCommand(new ResolvePendingCombatCommand(playerId));
                    }
                }
                else if (localIsDefender)
                {
                    // 防守方不主动结算，但必须等本地倒计时/跳过结束，避免面板被提前开战打断。
                    while (!localCountdownDone && !localSkipped)
                    {
                        if (match.CurrentPendingCombat == null || match.CurrentPendingCombat.AllReady)
                        {
                            onlineDefenderCountdownActive = false;
                            break;
                        }

                        // 发起者掉线后房主接管：终局无限准备直接放行；普通 PvP 仍保留存活人类防守方的 7s 准备期。
                        if (hostTakeoverNeeded &&
                            commandBus.IsHost &&
                            IsCpuSeat(movingPlayer))
                        {
                            if (!hostTakeoverReadySent)
                            {
                                hostTakeoverReadySent = true;
                                commandBus.RequestCommand(new CombatPrepReadyCommand(movingPlayer.Id));
                            }

                            if (isEndgameBoss || Time.unscaledTime >= prepDeadline)
                            {
                                onlineDefenderCountdownActive = false;
                                break;
                            }
                        }

                        yield return null;
                    }

                    onlineDefenderCountdownActive = false;
                }

                bool hostTakeoverResolveRequested = false;
                float resolveWaitDeadline =
                    isEndgameBoss && !canLocalResolve
                        ? float.PositiveInfinity
                        : Time.unscaledTime + (combatIndex > 0 ? 60f : 45f);
                while (!onlinePendingCombatCompleted)
                {
                    // 远程发起者在准备期掉线：房主接管后补发 Ready，并在终局无限准备或常规到期/双端 Ready 后结算。
                    if (hostTakeoverNeeded &&
                        !hostTakeoverResolveRequested &&
                        commandBus.IsHost &&
                        IsCpuSeat(movingPlayer) &&
                        match.State.Phase == MatchPhase.AwaitCombatPrep)
                    {
                        if (!hostTakeoverReadySent)
                        {
                            hostTakeoverReadySent = true;
                            commandBus.RequestCommand(new CombatPrepReadyCommand(movingPlayer.Id));
                        }

                        bool canTakeoverResolve =
                            isEndgameBoss ||
                            match.CurrentPendingCombat == null ||
                            match.CurrentPendingCombat.AllReady ||
                            Time.unscaledTime >= prepDeadline;
                        if (canTakeoverResolve)
                        {
                            onlineDefenderCountdownActive = false;
                            hostTakeoverResolveRequested = true;
                            BeginCpuCommandInFlight(playerId);
                            commandBus.RequestCommand(new ResolvePendingCombatCommand(playerId));
                        }
                    }

                    if (!commandBus.IsHost &&
                        !float.IsPositiveInfinity(resolveWaitDeadline) &&
                        Time.unscaledTime >= resolveWaitDeadline)
                    {
                        Debug.LogWarning(
                            "[Online] Combat resolution wait timed out; requesting snapshot.");
                        commandBus.RequestSnapshotSync();
                        onlineDefenderCountdownActive = false;
                        onlineCombatLoopRunning = false;
                        yield break;
                    }

                    yield return null;
                }

                onlineDefenderCountdownActive = false;
                List<DeferredCombatSlice> combatSlices = onlinePendingCombatSlices;
                onlinePendingCombatSlices = null;
                if (combatSlices != null && combatSlices.Count > 0)
                {
                    for (int idx = 0; idx < combatSlices.Count; idx++)
                    {
                        DeferredCombatSlice slice = combatSlices[idx];
                        CombatResolvedEvent combat = slice.Combat;
                        yield return PlayCombat(combat, movingPlayer, countdownAlreadyHandled: true);
                        ReleaseDeferredCombatSlice(combatSlices, idx);
                        hud?.RefreshCardBand(HumanPlayer);
                        UpdateHudStatus();
                        ReportCombat(combat, movingPlayer);
                        combat.Result?.ReleasePlaybackData();
                        while (hud != null && hud.IsCombatResultVisible)
                        {
                            yield return null;
                        }
                    }
                }
                else
                {
                    hud?.HideCombatCountdown();
                }

                PlayerTeleportedEvent postCombatTeleport = onlinePendingCombatTeleport;
                onlinePendingCombatTeleport = null;
                if (postCombatTeleport != null)
                {
                    yield return PlayPostCombatWarpTransition(postCombatTeleport, movingPlayer);
                }

                ResetDeferredEventPump();
                combatIndex++;
            }

            onlineDefenderCountdownActive = false;
            onlineCombatLoopRunning = false;
        }

        private OnlineVictorySummary BuildOnlineVictorySummary()
        {
            int triggerId = lastEndgameTriggerPlayerId >= 0
                ? lastEndgameTriggerPlayerId
                : (match.State.EndgameTriggerPlayerId >= 0
                    ? match.State.EndgameTriggerPlayerId
                    : match.State.WinnerPlayerId);
            if (triggerId < 0)
            {
                triggerId = 0;
            }

            LobbySeat triggerSeat = LobbyState.Get(triggerId);
            CharacterSpec triggerChar = CharacterCatalog.Get(triggerSeat.CharacterId);
            OnlineVictorySummary summary = new OnlineVictorySummary
            {
                ElapsedSeconds = matchElapsedSeconds,
                RoundNumber = match.State.RoundNumber,
                TriggerPlayerId = triggerId,
                TriggerDisplayName = triggerSeat.OccupantLabel,
                TriggerCharacterName = triggerChar.DisplayName,
                EndgameDamageDealt = lastEndgameDamageDealt ?? 0
            };

            for (int index = 0; index < match.State.Players.Count; index++)
            {
                MatchPlayerState p = match.State.Players[index];
                LobbySeat seat = LobbyState.Get(p.Id);
                PlayerMatchStatistics stats = matchStats != null ? matchStats[p.Id] : null;
                summary.Rows.Add(new OnlinePlayerVictoryRow
                {
                    PlayerId = p.Id,
                    DisplayName = seat.OccupantLabel,
                    CharacterId = LobbyState.GetCharacterId(p.Id),
                    IsCpu = seat.Kind == LobbySeatKind.Cpu,
                    IsTriggerPlayer = p.Id == triggerId,
                    Level = p.Level,
                    FinalWins = p.Wins,
                    CurrentShards = p.Shards,
                    ShardsGained = stats != null ? stats.ShardsGained : p.Shards,
                    BattlesWon = stats != null ? stats.BattlesWon : 0,
                    BattlesFought = stats != null ? stats.BattlesFought : 0,
                    CardsBought = stats != null ? stats.CardsBought : 0,
                    CardsSold = stats != null ? stats.CardsSold : 0
                });
            }

            return summary;
        }

        private void BeginCpuCommandInFlight(int playerId)
        {
            cpuActionInFlight = true;
            inFlightCpuCommandPlayerId = playerId;
        }

        private void ClearCpuCommandInFlight()
        {
            cpuActionInFlight = false;
            inFlightCpuCommandPlayerId = -1;
        }

        private bool HasQueuedMoveCommand(int playerId)
        {
            if (!isOnlineMatch || commandBus == null)
            {
                return false;
            }

            if (commandBus is SteamCommandBus steamBus)
            {
                return steamBus.HasPendingMoveCommand(playerId);
            }

            return commandBus.TryPeekNextCommitted(out CommittedCommand next) &&
                   next.Command is MoveCommand moveCmd &&
                   moveCmd.PlayerId == playerId;
        }

        private bool HasQueuedPrimaryCommand(int playerId = -1)
        {
            if (!isOnlineMatch || commandBus == null)
            {
                return false;
            }

            if (commandBus is SteamCommandBus steamBus)
            {
                return steamBus.HasPendingPrimaryCommand(playerId);
            }

            if (!commandBus.TryPeekNextCommitted(out CommittedCommand next) ||
                next.Command == null ||
                CommandSerializer.IsFreeCardCommand(next.Command))
            {
                return false;
            }

            if (playerId < 0)
            {
                return true;
            }

            return CommandSerializer.TryGetPlayerId(next.Command, out int nextPid) &&
                   nextPid == playerId;
        }

        private void LaunchMovePlan(int playerId, int steps, CpuDecision plan = null)
        {
            if (activeMovePlanCoroutine != null)
            {
                StopCoroutine(activeMovePlanCoroutine);
                activeMovePlanCoroutine = null;
                activeMovePlanPlayerId = -1;
            }

            activeMovePlanPlayerId = playerId;
            activeMovePlanCoroutine = StartCoroutine(RunTrackedMovePlan(playerId, steps, plan));
        }

        private IEnumerator RunTrackedMovePlan(int playerId, int steps, CpuDecision plan)
        {
            yield return PlanAndSubmitMove(playerId, steps, plan);
            if (activeMovePlanPlayerId == playerId)
            {
                activeMovePlanCoroutine = null;
                activeMovePlanPlayerId = -1;
            }
        }

        private void TryHostSelfSyncFromAuthoritativeMatch()
        {
            if (onlineSelfSyncInFlight || !(commandBus is SteamCommandBus steamBus) || !steamBus.IsHost)
            {
                return;
            }

            MatchSnapshot authSnapshot = steamBus.ExportHostAuthoritativeSnapshot();
            if (authSnapshot == null)
            {
                return;
            }

            onlineSelfSyncInFlight = true;
            try
            {
                Debug.LogWarning("[Online] Host render kernel drifted; self-syncing from authoritative match.");
                OnSnapshotSyncReceived(authSnapshot);
            }
            finally
            {
                onlineSelfSyncInFlight = false;
            }
        }

        private void OnCommandRejected(CommandRejection rejection)
        {
            if (handlingCommandRejection)
            {
                Debug.LogWarning("[Online] Ignored reentrant OnCommandRejected: " + rejection.Reason);
                return;
            }

            handlingCommandRejection = true;
            try
            {
                HandleCommandRejectedCore(rejection);
            }
            finally
            {
                handlingCommandRejection = false;
            }
        }

        private void HandleCommandRejectedCore(CommandRejection rejection)
        {
            string reason = rejection.Reason;
            hud?.RefreshCardBand(HumanPlayer);
            if (!string.IsNullOrEmpty(reason))
            {
                UpdateHudStatus("操作被拒绝：" + reason);
            }

            // 自由卡槽拖拽/换位/卖牌、战前 Ready、回合屏障确认或被禁用的调试命令
            // 均不持有主流程提交锁或移动锁；被拒时仅刷新卡槽并提示，绝不能误清全局锁。
            if (rejection.IsNonBlocking)
            {
                if (commandBus != null &&
                    commandBus.IsHost &&
                    rejection.Category == RejectedCommandCategory.FreeCard &&
                    rejection.PlayerId >= 0 &&
                    (inFlightCpuCommandPlayerId < 0
                        ? (match != null &&
                           rejection.PlayerId < match.State.Players.Count &&
                           IsCpuSeat(match.State.Players[rejection.PlayerId]))
                        : rejection.PlayerId == inFlightCpuCommandPlayerId))
                {
                    ClearCpuCommandInFlight();
                }

                return;
            }

            bool isUnknownPlayer = rejection.PlayerId < 0 ||
                                   match == null ||
                                   rejection.PlayerId >= match.State.Players.Count;
            bool affectsLocalHuman = isUnknownPlayer ||
                                     IsLocalHumanSeat(match.State.Players[rejection.PlayerId]);
            bool affectsHostCpu = commandBus != null &&
                                  commandBus.IsHost &&
                                  (isUnknownPlayer ||
                                   (inFlightCpuCommandPlayerId < 0
                                       ? IsCpuSeat(match.State.Players[rejection.PlayerId])
                                       : rejection.PlayerId == inFlightCpuCommandPlayerId));

            bool wasAwaitingCommit = affectsLocalHuman && awaitingLocalCommandCommit;
            bool wasCpuActionInFlight = affectsHostCpu && cpuActionInFlight;
            if (affectsLocalHuman)
            {
                awaitingLocalCommandCommit = false;
            }

            if (affectsHostCpu)
            {
                ClearCpuCommandInFlight();
            }

            bool affectsMovement =
                rejection.Category == RejectedCommandCategory.Unknown ||
                CommandSerializer.IsMovementCommandKind(rejection.CommandKind);
            if (affectsMovement)
            {
                if (isUnknownPlayer || localPreAnimatedMovePlayerId == rejection.PlayerId)
                {
                    localPreAnimatedMovePlayerId = -1;
                }

                if (isUnknownPlayer ||
                    (match != null &&
                     match.State.CurrentPlayer != null &&
                     match.State.CurrentPlayer.Id == rejection.PlayerId))
                {
                    isMoving = false;
                }
            }

            ActivateCurrentPlayer();

            // 被拒的是一条“已经把面板关掉、等提交”的主流程命令时，客户端用房主快照重新对齐；
            // 房主本地则直接重开当前等待面板，Move 这类没有面板的阶段重新进入移动。
            if (isOnlineMatch && wasAwaitingCommit && commandBus != null && !commandBus.IsHost)
            {
                commandBus.RequestSnapshotSync();
                return;
            }

            if (!HasQueuedPrimaryCommand())
            {
                ResolveDeferredCorePhase();
            }

            if ((wasAwaitingCommit || wasCpuActionInFlight) &&
                affectsMovement &&
                match != null &&
                match.State.Phase == MatchPhase.AwaitMove &&
                !isMoving &&
                !awaitingLocalCommandCommit &&
                !HasQueuedMoveCommand(match.State.CurrentPlayer.Id) &&
                (IsHumanSeat(match.State.CurrentPlayer) ||
                 (commandBus != null && commandBus.IsHost && IsCpuSeat(match.State.CurrentPlayer))))
            {
                automaticTurn = !IsHumanSeat(match.State.CurrentPlayer);
                LaunchMovePlan(
                    match.State.CurrentPlayer.Id,
                    match.State.LastRoll);
            }
        }

        private void OnSnapshotSyncReceived(MatchSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            // 客机开场首包快照若与本地 seq=0 初始状态完全一致，仅放行总线同步态而不打断开场动画。
            if (playingOpeningAnimation &&
                match != null &&
                !match.IsFinished &&
                match.State.TurnNumber == 1 &&
                snapshot.TurnNumber == 1 &&
                !snapshot.HasPendingCombat &&
                !snapshot.HasEvent &&
                !snapshot.HasShop &&
                commandBus is SteamCommandBus openingBus &&
                openingBus.CurrentSeq == 0)
            {
                MatchController probe = MatchController.RestoreFromSnapshot(graph, snapshot);
                if (probe.ComputeStateHash() == match.ComputeStateHash())
                {
                    return;
                }
            }

            StopAllCoroutines();
            activeMovePlanCoroutine = null;
            activeMovePlanPlayerId = -1;
            bool interruptedOpening = playingOpeningAnimation || activeOpeningState != null;
            AbortAndRestoreOpeningAnimation();
            onlineCombatLoopRunning = false;
            onlineDefenderCountdownActive = false;
            homeUpgradePromptRunning = false;

            if (match != null)
            {
                match.TurnInitialStateReady -= OnTurnInitialStateReady;
            }

            matchFinishedSubscription?.Dispose();
            matchStats?.Dispose();

            match = MatchController.RestoreFromSnapshot(graph, snapshot);
            match.TurnInitialStateReady += OnTurnInitialStateReady;
            matchFinishedSubscription = match.Events.Subscribe<MatchFinishedEvent>(0, OnMatchFinishedEvent);
            matchStats = MatchStatistics.Attach(match);
            matchStats.RestoreFromSnapshot(snapshot);
            lastEndgameDamageDealt = matchStats.LastEndgameDamageDealt;

            isMoving = false;
            onlinePresentationRunning = false;
            isPlayingCombatPlayback = false;
            teleportTransitionRunning = false;
            playingOpeningAnimation = false;
            automaticTurn = false;
            awaitingLocalCommandCommit = false;
            awaitingLocalCommitStartedAt = -1f;
            cpuActionInFlight = false;
            inFlightCpuCommandPlayerId = -1;
            awaitingFork = false;
            awaitingNormaChoice = false;
            awaitingRewardChoice = false;
            awaitingShop = false;
            awaitingEvent = false;
            awaitingEventTarget = false;
            awaitingEncounterAcceptance = false;
            onlineAwaitingCombatResolution = false;
            onlinePendingCombatCompleted = false;
            onlinePendingCombatSlices = null;
            onlinePendingCombatTeleport = null;
            pendingOnlineCountdownDefenderId = -1;
            localPreAnimatedMovePlayerId = -1;
            deferVictoryOverlay = false;
            if (!match.IsFinished)
            {
                victoryShown = false;
                hud?.HideVictory();
            }

            observedTurnNumber = match.State.TurnNumber;
            observedCurrentSeat = match.State.CurrentPlayer.Id;
            // 房主可能正持有上一回合的表现锁；恢复后补一次确认，避免白等 30 秒超时。
            pendingPresentationAckTurn = match.State.TurnNumber > 1
                ? match.State.TurnNumber - 1
                : -1;
            lastPresentationAckTurn = -1;

            // 恢复快照时旧表现已被丢弃，直接确认上一回合，避免房主的表现锁空等。
            if (pendingPresentationAckTurn >= 0 &&
                commandBus != null &&
                commandBus.LocalSeat >= 0)
            {
                int ackTurn = pendingPresentationAckTurn;
                commandBus.RequestCommand(new TurnPresentationCompleteCommand(
                    commandBus.LocalSeat,
                    ackTurn));
                pendingPresentationAckTurn = -1;
                lastPresentationAckTurn = ackTurn;
            }

            hud?.ClearDeferredWinDeltas();
            ResetDeferredEventPump();
            cameraController?.ExitForkZoom();
            hud?.CancelCardBandDrag();
            hud?.StopFallbackCombatPlayback();
            hud?.HideCombatResult();
            hud?.HideEvent();
            hud?.HideShop();
            hud?.HideRewardChoices();
            hud?.HideNormaChoice();
            hud?.HideForkChoices();
            hud?.HideHomeStopPrompt();
            hud?.HideCombatCountdown();
            hud?.HideWarpFadeImmediate();
            hud?.HideEncounter();
            hud?.ExitCombatCornerMode();
            SynchronizeTokensFromCore(true);
            if (interruptedOpening && centerIndicator != null && match != null)
            {
                centerIndicator.Reveal(
                    match.State.RoundNumber,
                    match.State.MonsterPhase,
                    match.State.IsEndgameActive);
            }
            hud?.RefreshCardBand(HumanPlayer);
            ActivateCurrentPlayer();
            ResumeOnlineStateAfterSnapshot();
            UpdateHudStatus("已从房主同步最新对局状态");
        }

        /// <summary>
        /// 快照恢复后按等待阶段重新进入本地表现：
        /// 移动重新规划、战斗重新进入准备循环，其余等待面板交给 ResolveDeferredCorePhase。
        /// </summary>
        private void ResumeOnlineStateAfterSnapshot()
        {
            if (match == null)
            {
                return;
            }

            MatchPlayerState current = match.State.CurrentPlayer;
            if (match.State.Phase == MatchPhase.AwaitMove &&
                !isMoving &&
                !awaitingLocalCommandCommit &&
                !HasQueuedMoveCommand(current.Id) &&
                (IsHumanSeat(current) ||
                 (commandBus != null && commandBus.IsHost && IsCpuSeat(current))))
            {
                automaticTurn = !IsHumanSeat(current);
                LaunchMovePlan(current.Id, match.State.LastRoll);
                return;
            }

            if (match.State.Phase == MatchPhase.AwaitCombatPrep &&
                match.CurrentPendingCombat != null &&
                !onlineCombatLoopRunning)
            {
                int attackerId = match.CurrentPendingCombat.AttackerId;
                MatchPlayerState attacker = match.State.Players[attackerId];
                StartCoroutine(ResumeOnlineCombatAfterSnapshot(attackerId, attacker));
                return;
            }

            ResolveDeferredCorePhase();
        }

        private IEnumerator ResumeOnlineCombatAfterSnapshot(
            int attackerId,
            MatchPlayerState attacker)
        {
            onlinePresentationRunning = true;
            isMoving = true;
            deferVictoryOverlay = true;
            yield return ResolvePendingCombatOnlineLoop(attackerId, attacker, -1);
            deferVictoryOverlay = false;
            onlinePresentationRunning = false;
            isMoving = false;
            TickOnlineTurnPresentation();
            if (!HasQueuedPrimaryCommand())
            {
                ResolveDeferredCorePhase();
            }

            ActivateCurrentPlayer();
            UpdateHudStatus();
        }

        private void OnOnlineHostLeft()
        {
            // 正常完赛后房主先退回主菜单，不再向仍在查看胜利结算的客机弹出断线阻断窗。
            if (!isOnlineMatch || onlineHostDisconnected || victoryShown || (match != null && match.IsFinished))
            {
                return;
            }

            onlineHostDisconnected = true;
            StopAllCoroutines();
            activeMovePlanCoroutine = null;
            activeMovePlanPlayerId = -1;
            AbortAndRestoreOpeningAnimation();
            isMoving = false;
            teleportTransitionRunning = false;
            isPlayingCombatPlayback = false;
            onlinePresentationRunning = false;
            onlineCombatLoopRunning = false;
            onlineDefenderCountdownActive = false;
            homeUpgradePromptRunning = false;
            onlineAwaitingCombatResolution = false;
            awaitingLocalCommandCommit = false;
            awaitingLocalCommitStartedAt = -1f;
            cpuActionInFlight = false;
            inFlightCpuCommandPlayerId = -1;
            Time.timeScale = 1f;
            if (ProjectArtOfAll.AVG.AvgStoryPlayer.IsAnyPlaying)
            {
                ProjectArtOfAll.AVG.AvgStoryPlayer.ActiveInstance?.ForceCloseImmediate();
            }

            if (commandBus != null)
            {
                commandBus.CommandRejected -= OnCommandRejected;
                commandBus.SnapshotSyncReceived -= OnSnapshotSyncReceived;
                commandBus.Dispose();
                commandBus = null;
            }

            UpdateHudStatus("房主已断开连接");
            if (hud != null)
            {
                hud.ShowHostDisconnectedModal(ExitOnlineMatchToMenu);
            }
            else
            {
                ExitOnlineMatchToMenu();
            }
        }

        private void ExitOnlineMatchToMenu()
        {
            Time.timeScale = 1f;
            GameSession.BackToMenu();
        }

        private void OnOnlineSeatDisconnected(int seatIndex)
        {
            if (!isOnlineMatch || commandBus == null || !commandBus.IsHost || match == null)
            {
                return;
            }

            if (!cpuBrains.ContainsKey(seatIndex))
            {
                CpuPersonality basePersonality = LobbyState.PersonalityFor(seatIndex);
                CpuPersonality personality = isOnlineMatch
                    ? basePersonality
                    : CpuPersonality.Create(
                        basePersonality.Archetype,
                        (CpuDifficulty)GameSettings.CpuDifficultyLevel);
                cpuBrains[seatIndex] = new CpuBrain(
                    seatIndex,
                    personality,
                    MatchSeed.Derive(activeSeed, 0x43505500UL + (ulong)seatIndex));
            }

            UpdateHudStatus($"P{seatIndex + 1} 已掉线，房主临时托管为 CPU");

            // 若掉线玩家正处于战前准备阶段（无论是 PvP 防守方还是进攻方），房主立即补发 Ready 防止卡死 7s。
            if (match.State.Phase == MatchPhase.AwaitCombatPrep &&
                match.CurrentPendingCombat != null &&
                (match.CurrentPendingCombat.DefenderPlayerId == seatIndex ||
                 match.CurrentPendingCombat.AttackerId == seatIndex))
            {
                commandBus.RequestCommand(new CombatPrepReadyCommand(seatIndex));
            }

            bool busy = playingOpeningAnimation ||
                        onlinePresentationRunning ||
                        isMoving ||
                        isPlayingCombatPlayback ||
                        teleportTransitionRunning ||
                        cpuActionInFlight ||
                        onlineCombatLoopRunning;

            if (match.State.CurrentPlayer.Id == seatIndex)
            {
                switch (match.State.Phase)
                {
                    case MatchPhase.AwaitRoll:
                        if (!busy)
                        {
                            ActivateCurrentPlayer();
                        }
                        break;
                    case MatchPhase.AwaitMove:
                        if (!busy &&
                            !awaitingLocalCommandCommit &&
                            !HasQueuedMoveCommand(seatIndex))
                        {
                            automaticTurn = true;
                            LaunchMovePlan(
                                seatIndex,
                                match.State.LastRoll);
                        }
                        break;
                    case MatchPhase.AwaitCombatPrep:
                        // 若远端走格/传送动画尚在进行中，由 PresentCommittedMoveRoutine 结束时自然接管战斗准备，避免并发两条战斗协程。
                        if (match.CurrentPendingCombat != null &&
                            !onlineCombatLoopRunning &&
                            !onlinePresentationRunning &&
                            !isMoving &&
                            !isPlayingCombatPlayback &&
                            !teleportTransitionRunning &&
                            !playingOpeningAnimation)
                        {
                            int attackerId = match.CurrentPendingCombat.AttackerId;
                            StartCoroutine(ResumeOnlineCombatAfterSnapshot(
                                attackerId,
                                match.State.Players[attackerId]));
                        }
                        break;
                    default:
                        if (!busy && !HasQueuedPrimaryCommand(seatIndex))
                        {
                            ResolveDeferredCorePhase();
                        }
                        break;
                }
            }
        }

        private void OnOnlineSeatReconnected(int seatIndex, Steamworks.CSteamID memberId)
        {
            if (!isOnlineMatch || commandBus == null || !commandBus.IsHost)
            {
                return;
            }

            cpuBrains.Remove(seatIndex);
            if (activeMovePlanPlayerId == seatIndex && activeMovePlanCoroutine != null)
            {
                StopCoroutine(activeMovePlanCoroutine);
                activeMovePlanCoroutine = null;
                activeMovePlanPlayerId = -1;
                isMoving = false;
                automaticTurn = false;
                cameraController?.SetPlayerMoving(false);
            }

            if (inFlightCpuCommandPlayerId == seatIndex)
            {
                ClearCpuCommandInFlight();
            }

            SynchronizeTokensFromCore(true);
            UpdateHudStatus($"P{seatIndex + 1} 已重连，交回控制权");
            ActivateCurrentPlayer();
        }
    }
}
