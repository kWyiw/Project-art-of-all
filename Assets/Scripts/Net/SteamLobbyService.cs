using System;
using System.Collections.Generic;
using System.Globalization;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.UI;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.Net
{
    /// <summary>
    /// Steam Lobby 服务：管理 4 人好友房创建/加入/邀请、房主席位与选角唯一仲裁、
    /// 顺位切换（1P~4P）、准备状态以及统一种子开局同步。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamLobbyService : MonoBehaviour
    {
        public const string KeyMap = "map";
        public const string KeySeats = "seats";
        public const string KeyStart = "start";
        public const string MemberKeyReady = "ready";
        public const string MemberKeyChar = "char";
        public const string MemberKeySeat = "seat";
        public const string MemberKeyReq = "req";
        public const string MemberKeyReqSeat = "req_seat";
        public const string MemberKeyReqChar = "req_char";

        [Serializable]
        private sealed class LobbySeatWire
        {
            public int seatIndex;
            public string steamId = "0";
            public int kind;
            public string characterId = string.Empty;
            public int archetype;
            public int difficulty;
            public bool ready;
            public string displayName = string.Empty;
        }

        [Serializable]
        private sealed class LobbySeatsWire
        {
            public int revision;
            public List<LobbySeatWire> seats = new List<LobbySeatWire>();
        }

        [Serializable]
        private sealed class MatchStartWire
        {
            public string seed = "0";
            public int startingPlayer;
            public string map = MapCatalog.SweetRingNewId;
            public string hostSteamId = "0";
        }

        private static SteamLobbyService instance;

        private Callback<GameLobbyJoinRequested_t> joinRequestedCallback;
        private Callback<LobbyEnter_t> lobbyEnterCallback;
        private Callback<LobbyDataUpdate_t> lobbyDataUpdateCallback;
        private Callback<LobbyChatUpdate_t> lobbyChatUpdateCallback;
        private CallResult<LobbyCreated_t> lobbyCreatedCallResult;

        private readonly LobbySeatWire[] hostSeats = new LobbySeatWire[LobbyState.SeatCount];
        private readonly Dictionary<ulong, string> handledSeatNonces = new Dictionary<ulong, string>();
        private readonly Dictionary<ulong, string> handledCharNonces = new Dictionary<ulong, string>();
        private readonly Dictionary<int, ulong> disconnectedMatchSeats = new Dictionary<int, ulong>();

        private enum PendingLobbyOperation
        {
            None = 0,
            Creating = 1,
            Joining = 2
        }

        private bool coldStartChecked;
        private int localSeatRequestNonce;
        private int localCharRequestNonce;
        private int hostSeatsRevision;
        private string pendingGuestCharRequest = string.Empty;
        private string lastAppliedSeatsJson = string.Empty;
        private PendingLobbyOperation pendingLobbyOp;
        private CSteamID pendingJoinLobbyId;
        private ulong matchHostSteamId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        public static SteamLobbyService Instance => EnsureInstance();
        public static SteamLobbyService InstanceOrNull => instance;

        public CSteamID CurrentLobbyId { get; private set; }
        public bool IsInLobby { get; private set; }
        public bool IsHost { get; private set; }
        public bool IsCreatingOrJoining { get; private set; }
        public bool IsMatchInProgress { get; private set; }
        public bool IsMatchFinished { get; private set; }
        public bool MatchStartTriggered { get; private set; }
        public bool HasHostLeftInMatch { get; private set; }
        public bool HasPendingOpenOverlay { get; set; }
        public string StatusMessage { get; private set; } = string.Empty;

        public void MarkMatchFinished()
        {
            if (!IsMatchInProgress && IsMatchFinished)
            {
                return;
            }

            IsMatchInProgress = false;
            IsMatchFinished = true;
        }

        public bool IsOnlineLobbyActive => IsInLobby && CurrentLobbyId.IsValid();

        public event Action LobbyStateUpdated;
        public event Action<string> NoticeRaised;
        public event Action JoinedOrCreatedLobby;
        public event Action LeftLobbyEvent;
        public event Action<ulong, int, string> MatchStartRequested;
        public event Action<int> SeatDisconnectedInMatch;
        public event Action<int, CSteamID> SeatReconnectedInMatch;
        public event Action HostLeftInMatch;

        public static SteamLobbyService EnsureInstance()
        {
            if (instance != null)
            {
                return instance;
            }

            GameObject go = new GameObject("SteamLobbyService");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SteamLobbyService>();
            return instance;
        }

        public static void LeaveActiveLobbyIfAny()
        {
            if (instance != null && (instance.IsInLobby || instance.IsCreatingOrJoining))
            {
                instance.LeaveLobby();
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            InitHostSeatsArray();
            RegisterCallbacks();
            CheckColdStartConnectLobby();
        }

        private void OnDestroy()
        {
            if (instance != this)
            {
                return;
            }

            joinRequestedCallback?.Dispose();
            lobbyEnterCallback?.Dispose();
            lobbyDataUpdateCallback?.Dispose();
            lobbyChatUpdateCallback?.Dispose();
            lobbyCreatedCallResult?.Dispose();
            instance = null;
        }

        private void RegisterCallbacks()
        {
            if (!SteamManager.EnsureInitialized())
            {
                return;
            }

            joinRequestedCallback = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            lobbyEnterCallback = Callback<LobbyEnter_t>.Create(OnLobbyEnter);
            lobbyDataUpdateCallback = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdate);
            lobbyChatUpdateCallback = Callback<LobbyChatUpdate_t>.Create(OnLobbyChatUpdate);
            lobbyCreatedCallResult = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
        }

        private void CheckColdStartConnectLobby()
        {
            if (coldStartChecked)
            {
                return;
            }

            coldStartChecked = true;
            string[] args = System.Environment.GetCommandLineArgs();
            for (int index = 0; index < args.Length; index++)
            {
                string arg = args[index];
                if (string.Equals(arg, "+connect_lobby", StringComparison.OrdinalIgnoreCase) &&
                    index + 1 < args.Length &&
                    ulong.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) &&
                    lobbyId != 0UL)
                {
                    JoinLobby(new CSteamID(lobbyId));
                    return;
                }

                const string Prefix = "+connect_lobby=";
                if (arg.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
                    ulong.TryParse(arg.Substring(Prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong inlineId) &&
                    inlineId != 0UL)
                {
                    JoinLobby(new CSteamID(inlineId));
                    return;
                }
            }
        }

        public void CreateFriendsLobby()
        {
            if (IsInLobby || IsCreatingOrJoining)
            {
                LeaveLobby();
            }

            if (!SteamManager.EnsureInitialized())
            {
                StatusMessage = string.IsNullOrEmpty(SteamManager.LastInitFailureReason)
                    ? "未检测到 Steam 客户端，无法创建联机房间（请启动 Steam 后重试）。"
                    : SteamManager.LastInitFailureReason;
                LobbyState.Reset();
                LobbyStateUpdated?.Invoke();
                NoticeRaised?.Invoke(StatusMessage);
                return;
            }

            if (joinRequestedCallback == null)
            {
                RegisterCallbacks();
            }

            lobbyCreatedCallResult?.Cancel();
            pendingLobbyOp = PendingLobbyOperation.Creating;
            pendingJoinLobbyId = CSteamID.Nil;
            IsCreatingOrJoining = true;
            IsMatchInProgress = false;
            IsMatchFinished = false;
            MatchStartTriggered = false;
            HasHostLeftInMatch = false;
            matchHostSteamId = 0UL;
            StatusMessage = "正在创建 Steam 好友房间…";
            LobbyStateUpdated?.Invoke();

            SteamAPICall_t handle = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, LobbyState.SeatCount);
            lobbyCreatedCallResult.Set(handle);
        }

        public void JoinLobby(CSteamID lobbyId)
        {
            if (!lobbyId.IsValid())
            {
                return;
            }

            if (!SteamManager.EnsureInitialized())
            {
                StatusMessage = string.IsNullOrEmpty(SteamManager.LastInitFailureReason)
                    ? "未检测到 Steam 客户端，无法加入联机房间。"
                    : SteamManager.LastInitFailureReason;
                NoticeRaised?.Invoke(StatusMessage);
                return;
            }

            if (joinRequestedCallback == null)
            {
                RegisterCallbacks();
            }

            if (IsInLobby && CurrentLobbyId == lobbyId)
            {
                if (IsMatchInProgress || MatchStartTriggered)
                {
                    string targetMapId = GameSession.SelectedMapId;
                    if (!GameSession.IsOnlineMatch && SteamManager.IsInitialized)
                    {
                        string startJson = SteamMatchmaking.GetLobbyData(lobbyId, KeyStart);
                        if (!string.IsNullOrEmpty(startJson))
                        {
                            MatchStartWire startWire = JsonUtility.FromJson<MatchStartWire>(startJson);
                            if (startWire != null &&
                                ulong.TryParse(startWire.seed, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
                            {
                                targetMapId = string.IsNullOrEmpty(startWire.map)
                                    ? MapCatalog.SweetRingNewId
                                    : startWire.map;
                                GameSession.PrepareOnlineMatch(seed, startWire.startingPlayer, targetMapId);
                            }
                        }
                    }

                    string targetScene = GameSession.ResolveLoadableMapSceneName(targetMapId);
                    Scene active = SceneManager.GetActiveScene();
                    if (!active.IsValid() ||
                        !string.Equals(active.name, targetScene, StringComparison.Ordinal) ||
                        !GameSession.IsOnlineMatch)
                    {
                        LoadOnlineMatchSceneDirect(targetMapId);
                    }
                }
                else
                {
                    OpenWaitingRoomOnStartMenu();
                }

                return;
            }

            if (IsInLobby || IsCreatingOrJoining)
            {
                LeaveLobby();
            }

            lobbyCreatedCallResult?.Cancel();
            pendingLobbyOp = PendingLobbyOperation.Joining;
            pendingJoinLobbyId = lobbyId;
            IsCreatingOrJoining = true;
            IsMatchInProgress = false;
            IsMatchFinished = false;
            MatchStartTriggered = false;
            HasHostLeftInMatch = false;
            matchHostSteamId = 0UL;
            HasPendingOpenOverlay = true;
            StatusMessage = "正在加入好友房间…";
            SteamMatchmaking.JoinLobby(lobbyId);
            LobbyStateUpdated?.Invoke();
        }

        public void OpenInviteDialog()
        {
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive)
            {
                NoticeRaised?.Invoke("当前未连接到 Steam 房间。");
                return;
            }

            SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobbyId);
        }

        /// <summary>
        /// 不依赖 Steam Overlay，直接向指定好友发送当前房间邀请。
        /// </summary>
        public bool InviteSteamFriend(CSteamID friendId)
        {
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive || !friendId.IsValid())
            {
                NoticeRaised?.Invoke("当前未连接到 Steam 房间，无法邀请好友。");
                return false;
            }

            string displayName = SteamFriends.GetFriendPersonaName(friendId);
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = friendId.m_SteamID.ToString(CultureInfo.InvariantCulture);
            }

            if (IsMemberInCurrentLobby(friendId))
            {
                NoticeRaised?.Invoke(displayName + " 已经在当前房间中。");
                return false;
            }

            bool invited = SteamMatchmaking.InviteUserToLobby(CurrentLobbyId, friendId);
            StatusMessage = invited
                ? "已向 " + displayName + " 发送好友房邀请。"
                : "邀请 " + displayName + " 失败；请确认对方在线并允许游戏邀请。";
            NoticeRaised?.Invoke(StatusMessage);
            Debug.Log("[SteamLobby] " + StatusMessage);
            return invited;
        }

        public void LeaveLobby()
        {
            lobbyCreatedCallResult?.Cancel();
            if (SteamManager.IsInitialized && CurrentLobbyId.IsValid())
            {
                try
                {
                    SteamMatchmaking.LeaveLobby(CurrentLobbyId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SteamLobby] LeaveLobby error: " + ex.Message);
                }
            }

            CurrentLobbyId = CSteamID.Nil;
            IsInLobby = false;
            IsHost = false;
            IsCreatingOrJoining = false;
            pendingLobbyOp = PendingLobbyOperation.None;
            pendingJoinLobbyId = CSteamID.Nil;
            IsMatchInProgress = false;
            IsMatchFinished = false;
            MatchStartTriggered = false;
            HasHostLeftInMatch = false;
            HasPendingOpenOverlay = false;
            matchHostSteamId = 0UL;
            pendingGuestCharRequest = string.Empty;
            lastAppliedSeatsJson = string.Empty;
            StatusMessage = string.Empty;
            handledSeatNonces.Clear();
            handledCharNonces.Clear();
            disconnectedMatchSeats.Clear();
            InitHostSeatsArray();
            GameSession.ClearOnlineMatchContext();
            LobbyState.Reset();
            LeftLobbyEvent?.Invoke();
            LobbyStateUpdated?.Invoke();
        }

        public bool IsMemberInCurrentLobby(CSteamID steamId)
        {
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive || !steamId.IsValid())
            {
                return false;
            }

            int count = SteamMatchmaking.GetNumLobbyMembers(CurrentLobbyId);
            for (int index = 0; index < count; index++)
            {
                if (SteamMatchmaking.GetLobbyMemberByIndex(CurrentLobbyId, index) == steamId)
                {
                    return true;
                }
            }

            return false;
        }

        public List<CSteamID> GetRemoteLobbyMembers()
        {
            List<CSteamID> members = new List<CSteamID>();
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive)
            {
                return members;
            }

            CSteamID localId = SteamUser.GetSteamID();
            int count = SteamMatchmaking.GetNumLobbyMembers(CurrentLobbyId);
            for (int index = 0; index < count; index++)
            {
                CSteamID member = SteamMatchmaking.GetLobbyMemberByIndex(CurrentLobbyId, index);
                if (member.IsValid() && member != localId)
                {
                    members.Add(member);
                }
            }

            return members;
        }

        public CSteamID GetHostSteamId()
        {
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive)
            {
                return CSteamID.Nil;
            }

            return SteamMatchmaking.GetLobbyOwner(CurrentLobbyId);
        }

        public int GetSeatForSteamId(CSteamID steamId)
        {
            if (!steamId.IsValid())
            {
                return -1;
            }

            IReadOnlyList<LobbySeat> seats = LobbyState.Seats;
            for (int index = 0; index < seats.Count; index++)
            {
                if (seats[index].IsHuman && seats[index].SteamId == steamId.m_SteamID)
                {
                    return index;
                }
            }

            return -1;
        }

        // ------------------------------------------------------------------ 操作接口（房主 / 客机）

        public bool HostAddCpu(CpuArchetype archetype, CpuDifficulty difficulty)
        {
            if (!IsOnlineLobbyActive || !IsHost)
            {
                return false;
            }

            int emptyIndex = FindFirstEmptyHostSeat();
            if (emptyIndex < 0)
            {
                NoticeRaised?.Invoke("房间已满 4 席，无法继续添加人机。");
                return false;
            }

            LobbySeatWire seat = hostSeats[emptyIndex];
            seat.kind = (int)LobbySeatKind.Cpu;
            seat.steamId = "0";
            seat.displayName = string.Empty;
            seat.archetype = (int)archetype;
            seat.difficulty = (int)difficulty;
            seat.ready = true;
            seat.characterId = PickFirstAvailableHostCharacter(excludeSeat: emptyIndex);
            PushHostSeatsToLobby();
            return true;
        }

        public bool HostRemoveCpu(int seatIndex)
        {
            if (!IsOnlineLobbyActive || !IsHost || seatIndex < 0 || seatIndex >= LobbyState.SeatCount)
            {
                return false;
            }

            if (hostSeats[seatIndex].kind != (int)LobbySeatKind.Cpu)
            {
                return false;
            }

            ResetHostSeatToEmpty(seatIndex);
            PushHostSeatsToLobby();
            return true;
        }

        public void RequestCycleSeat(int seatIndex, int delta)
        {
            if (!IsOnlineLobbyActive || seatIndex < 0 || seatIndex >= LobbyState.SeatCount)
            {
                return;
            }

            if (IsHost)
            {
                HostCycleSeat(seatIndex, delta);
                return;
            }

            if (seatIndex != LobbyState.LocalHumanSeat)
            {
                return;
            }

            int targetSeat = FindNextSeatForGuest(seatIndex, delta);
            if (targetSeat < 0 || targetSeat == seatIndex)
            {
                NoticeRaised?.Invoke("当前没有可切换的空余 P 位。");
                return;
            }

            localSeatRequestNonce++;
            SteamMatchmaking.SetLobbyMemberData(
                CurrentLobbyId,
                MemberKeySeat,
                targetSeat.ToString(CultureInfo.InvariantCulture));
            SteamMatchmaking.SetLobbyMemberData(
                CurrentLobbyId,
                MemberKeyReqSeat,
                localSeatRequestNonce.ToString(CultureInfo.InvariantCulture));
        }

        public void RequestCharacter(int seatIndex, string characterId)
        {
            if (CharacterCatalog.Find(characterId) == null)
            {
                return;
            }

            if (!IsOnlineLobbyActive)
            {
                if (!LobbyState.TrySetCharacter(seatIndex, characterId))
                {
                    NoticeRaised?.Invoke("该角色已被选择");
                }

                return;
            }

            if (IsHost)
            {
                HostSetCharacter(seatIndex, characterId);
                return;
            }

            if (seatIndex != LobbyState.LocalHumanSeat)
            {
                return;
            }

            if (LobbyState.IsCharacterTaken(characterId, excludeSeat: seatIndex))
            {
                NoticeRaised?.Invoke("该角色已被选择");
                LobbyStateUpdated?.Invoke();
                return;
            }

            pendingGuestCharRequest = characterId;
            localCharRequestNonce++;
            SteamMatchmaking.SetLobbyMemberData(CurrentLobbyId, MemberKeyChar, characterId);
            SteamMatchmaking.SetLobbyMemberData(
                CurrentLobbyId,
                MemberKeyReqChar,
                localCharRequestNonce.ToString(CultureInfo.InvariantCulture));
        }

        public void RequestToggleReady()
        {
            if (!IsOnlineLobbyActive || IsHost)
            {
                return;
            }

            int localSeat = LobbyState.LocalHumanSeat;
            if (localSeat < 0 || localSeat >= LobbyState.SeatCount)
            {
                return;
            }

            LobbySeat seat = LobbyState.Get(localSeat);
            if (seat == null || seat.Kind != LobbySeatKind.LocalHuman)
            {
                return;
            }

            bool nextReady = !seat.Ready;
            SteamMatchmaking.SetLobbyMemberData(CurrentLobbyId, MemberKeyReady, nextReady ? "1" : "0");
        }

        public bool HostStartMatch()
        {
            if (!IsOnlineLobbyActive || !IsHost || MatchStartTriggered)
            {
                return false;
            }

            ApplyHostSeatsToLocalLobbyState();
            if (!LobbyState.CanStart)
            {
                NoticeRaised?.Invoke("需要满 4 席且所有非房主真人均已预备，才能开始游戏。");
                return false;
            }

            ulong seed = MatchSeed.Create();
            int startingPlayer = FindFirstSeatForMatchStart();
            string mapId = MapCatalog.SweetRingNewId;
            ulong localHostId = SteamManager.IsInitialized ? SteamUser.GetSteamID().m_SteamID : 0UL;

            MatchStartWire payload = new MatchStartWire
            {
                seed = seed.ToString(CultureInfo.InvariantCulture),
                startingPlayer = startingPlayer,
                map = mapId,
                hostSteamId = localHostId.ToString(CultureInfo.InvariantCulture)
            };

            SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyMap, mapId);
            SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyStart, JsonUtility.ToJson(payload));

            TriggerOnlineMatchStart(seed, startingPlayer, mapId, localHostId);
            return true;
        }

        // ------------------------------------------------------------------ 房主仲裁内部逻辑

        private void HostCycleSeat(int seatIndex, int delta)
        {
            LobbySeatWire src = hostSeats[seatIndex];
            if (src.kind == (int)LobbySeatKind.Empty || src.kind == (int)LobbySeatKind.RemoteHuman)
            {
                return;
            }

            int step = delta >= 0 ? 1 : -1;
            int target = -1;
            for (int offset = 1; offset < LobbyState.SeatCount; offset++)
            {
                int candidate = ((seatIndex + step * offset) % LobbyState.SeatCount + LobbyState.SeatCount) % LobbyState.SeatCount;
                LobbySeatWire dst = hostSeats[candidate];
                if (dst.kind == (int)LobbySeatKind.Empty || dst.kind == (int)LobbySeatKind.Cpu)
                {
                    target = candidate;
                    break;
                }
            }

            if (target < 0 || target == seatIndex)
            {
                NoticeRaised?.Invoke("没有可交换的空位或人机 P 位。");
                return;
            }

            SwapHostSeats(seatIndex, target);
            PushHostSeatsToLobby();
        }

        private void HostSetCharacter(int seatIndex, string characterId)
        {
            if (seatIndex < 0 || seatIndex >= LobbyState.SeatCount)
            {
                return;
            }

            LobbySeatWire seat = hostSeats[seatIndex];
            if (seat.kind == (int)LobbySeatKind.Empty || seat.kind == (int)LobbySeatKind.RemoteHuman)
            {
                return;
            }

            if (string.Equals(seat.characterId, characterId, StringComparison.Ordinal))
            {
                return;
            }

            if (IsHostCharacterTaken(characterId, excludeSeat: seatIndex))
            {
                NoticeRaised?.Invoke("该角色已被选择");
                LobbyStateUpdated?.Invoke();
                return;
            }

            seat.characterId = characterId;
            PushHostSeatsToLobby();
        }

        private int FindNextSeatForGuest(int currentSeat, int delta)
        {
            int step = delta >= 0 ? 1 : -1;
            for (int offset = 1; offset < LobbyState.SeatCount; offset++)
            {
                int candidate = ((currentSeat + step * offset) % LobbyState.SeatCount + LobbyState.SeatCount) % LobbyState.SeatCount;
                if (LobbyState.Get(candidate).IsEmpty)
                {
                    return candidate;
                }
            }

            return -1;
        }

        private void SwapHostSeats(int aIndex, int bIndex)
        {
            LobbySeatWire a = hostSeats[aIndex];
            LobbySeatWire b = hostSeats[bIndex];
            hostSeats[aIndex] = b;
            hostSeats[bIndex] = a;
            hostSeats[aIndex].seatIndex = aIndex;
            hostSeats[bIndex].seatIndex = bIndex;
        }

        private int FindFirstEmptyHostSeat()
        {
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                if (hostSeats[index].kind == (int)LobbySeatKind.Empty)
                {
                    return index;
                }
            }

            return -1;
        }

        private int FindLastCpuHostSeat()
        {
            for (int index = LobbyState.SeatCount - 1; index >= 0; index--)
            {
                if (hostSeats[index].kind == (int)LobbySeatKind.Cpu)
                {
                    return index;
                }
            }

            return -1;
        }

        private int FindSeatBySteamId(ulong steamId)
        {
            string key = steamId.ToString(CultureInfo.InvariantCulture);
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                if (hostSeats[index].kind == (int)LobbySeatKind.LocalHuman ||
                    hostSeats[index].kind == (int)LobbySeatKind.RemoteHuman)
                {
                    if (string.Equals(hostSeats[index].steamId, key, StringComparison.Ordinal))
                    {
                        return index;
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// 查找指定 SteamId 归属的席位（包含断线托管期间 kind 暂改为 Cpu 但仍保留原 steamId 的席位）。
        /// </summary>
        private int FindSeatBySteamIdIncludingManagedCpu(ulong steamId)
        {
            if (steamId == 0UL)
            {
                return -1;
            }

            string key = steamId.ToString(CultureInfo.InvariantCulture);
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                LobbySeatWire wire = hostSeats[index];
                if (wire == null || wire.kind == (int)LobbySeatKind.Empty)
                {
                    continue;
                }

                if (string.Equals(wire.steamId, key, StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return -1;
        }

        private int FindFirstSeatForMatchStart()
        {
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                if (hostSeats[index].kind != (int)LobbySeatKind.Empty)
                {
                    return index;
                }
            }

            return 0;
        }

        private bool IsHostCharacterTaken(string characterId, int excludeSeat)
        {
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                if (index == excludeSeat || hostSeats[index].kind == (int)LobbySeatKind.Empty)
                {
                    continue;
                }

                if (string.Equals(hostSeats[index].characterId, characterId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private string PickFirstAvailableHostCharacter(int excludeSeat)
        {
            IReadOnlyList<CharacterSpec> all = CharacterCatalog.All;
            for (int index = 0; index < all.Count; index++)
            {
                if (!IsHostCharacterTaken(all[index].Id, excludeSeat))
                {
                    return all[index].Id;
                }
            }

            return all[0].Id;
        }

        private void InitHostSeatsArray()
        {
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                hostSeats[index] = new LobbySeatWire
                {
                    seatIndex = index,
                    steamId = "0",
                    kind = (int)LobbySeatKind.Empty,
                    characterId = CharacterCatalog.DefaultForSeat(index).Id,
                    archetype = index % 4,
                    difficulty = (int)GameSettings.CpuDifficultyTier,
                    ready = false,
                    displayName = string.Empty
                };
            }
        }

        private void ResetHostSeatToEmpty(int index)
        {
            hostSeats[index] = new LobbySeatWire
            {
                seatIndex = index,
                steamId = "0",
                kind = (int)LobbySeatKind.Empty,
                characterId = CharacterCatalog.DefaultForSeat(index).Id,
                archetype = index % 4,
                difficulty = (int)GameSettings.CpuDifficultyTier,
                ready = false,
                displayName = string.Empty
            };
        }

        private void PushHostSeatsToLobby()
        {
            ApplyHostSeatsToLocalLobbyState();
            if (!SteamManager.IsInitialized || !IsOnlineLobbyActive || !IsHost)
            {
                return;
            }

            LobbySeatsWire wrapper = new LobbySeatsWire
            {
                revision = ++hostSeatsRevision
            };
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                hostSeats[index].seatIndex = index;
                wrapper.seats.Add(hostSeats[index]);
            }

            string json = JsonUtility.ToJson(wrapper);
            lastAppliedSeatsJson = json;
            SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeySeats, json);
            LobbyStateUpdated?.Invoke();
        }

        private void ApplyHostSeatsToLocalLobbyState()
        {
            ulong localId = SteamManager.IsInitialized ? SteamUser.GetSteamID().m_SteamID : 0UL;
            ApplyWireSeatsToLobbyState(hostSeats, localId);
        }

        private static void ApplyWireSeatsToLobbyState(IReadOnlyList<LobbySeatWire> wireSeats, ulong localSteamId)
        {
            if (wireSeats == null || wireSeats.Count != LobbyState.SeatCount)
            {
                return;
            }

            LobbySeatSnapshot[] snapshots = new LobbySeatSnapshot[LobbyState.SeatCount];
            int localSeatIndex = -1;
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                LobbySeatWire wire = wireSeats[index];
                ulong parsedId = 0UL;
                if (wire != null && !string.IsNullOrEmpty(wire.steamId))
                {
                    ulong.TryParse(wire.steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedId);
                }

                LobbySeatKind kind = LobbySeatKind.Empty;
                if (wire != null)
                {
                    if (wire.kind == (int)LobbySeatKind.Cpu)
                    {
                        // 断线托管期间房主仍保留原玩家的 steamId；重连端在房主回写 RemoteHuman 之前
                        // 就必须识别出自己的真实席位，防止 LocalHumanSeat 兜底落为房主席位 0。
                        if (localSteamId != 0UL && parsedId == localSteamId)
                        {
                            kind = LobbySeatKind.LocalHuman;
                            localSeatIndex = index;
                        }
                        else
                        {
                            kind = LobbySeatKind.Cpu;
                        }
                    }
                    else if (wire.kind != (int)LobbySeatKind.Empty)
                    {
                        kind = LobbySeatKind.RemoteHuman;
                        if (localSteamId != 0UL && parsedId == localSteamId)
                        {
                            localSeatIndex = index;
                        }
                    }
                }

                snapshots[index] = new LobbySeatSnapshot
                {
                    SeatIndex = index,
                    Kind = kind,
                    SteamId = parsedId,
                    DisplayName = wire != null ? wire.displayName : string.Empty,
                    CharacterId = wire != null ? wire.characterId : CharacterCatalog.DefaultForSeat(index).Id,
                    Archetype = wire != null && Enum.IsDefined(typeof(CpuArchetype), wire.archetype)
                        ? (CpuArchetype)wire.archetype
                        : (CpuArchetype)(index % 4),
                    Difficulty = wire != null && Enum.IsDefined(typeof(CpuDifficulty), wire.difficulty)
                        ? (CpuDifficulty)wire.difficulty
                        : CpuDifficulty.Normal,
                    Ready = wire != null && wire.ready
                };
            }

            LobbyState.ApplyRemoteLobbySnapshot(localSeatIndex, snapshots);
        }

        // ------------------------------------------------------------------ Steam 回调

        private void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t callback)
        {
            Debug.Log("[SteamLobby] Join requested for lobby " + callback.m_steamIDLobby.m_SteamID);
            JoinLobby(callback.m_steamIDLobby);
        }

        private void OnLobbyCreated(LobbyCreated_t callback, bool ioFailure)
        {
            if (pendingLobbyOp != PendingLobbyOperation.Creating)
            {
                if (!ioFailure && callback.m_eResult == EResult.k_EResultOK && SteamManager.IsInitialized)
                {
                    CSteamID staleLobbyId = new CSteamID(callback.m_ulSteamIDLobby);
                    if (staleLobbyId.IsValid() && (!IsInLobby || staleLobbyId != CurrentLobbyId))
                    {
                        SteamMatchmaking.LeaveLobby(staleLobbyId);
                    }
                }

                return;
            }

            pendingLobbyOp = PendingLobbyOperation.None;
            IsCreatingOrJoining = false;
            if (ioFailure || callback.m_eResult != EResult.k_EResultOK)
            {
                StatusMessage = $"创建房间失败：{(ioFailure ? "网络 IO 错误" : callback.m_eResult.ToString())}";
                NoticeRaised?.Invoke(StatusMessage);
                LobbyStateUpdated?.Invoke();
                return;
            }

            CurrentLobbyId = new CSteamID(callback.m_ulSteamIDLobby);
            IsInLobby = true;
            IsHost = true;
            IsMatchInProgress = false;
            IsMatchFinished = false;
            MatchStartTriggered = false;
            StatusMessage = "好友房间已创建，可添加人机或邀请 Steam 好友。";

            CSteamID localId = SteamUser.GetSteamID();
            InitHostSeatsArray();
            hostSeats[0].kind = (int)LobbySeatKind.LocalHuman;
            hostSeats[0].steamId = localId.m_SteamID.ToString(CultureInfo.InvariantCulture);
            hostSeats[0].displayName = SteamFriends.GetPersonaName() ?? "房主";
            hostSeats[0].characterId = CharacterCatalog.RedHoodId;
            hostSeats[0].ready = true;

            SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyMap, MapCatalog.SweetRingNewId);
            SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyStart, string.Empty);
            PushHostSeatsToLobby();

            JoinedOrCreatedLobby?.Invoke();
        }

        private void OnLobbyEnter(LobbyEnter_t callback)
        {
            CSteamID lobbyId = new CSteamID(callback.m_ulSteamIDLobby);
            bool succeeded = (EChatRoomEnterResponse)callback.m_EChatRoomEnterResponse ==
                             EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
            bool isExpectedJoin = pendingLobbyOp == PendingLobbyOperation.Joining &&
                                  lobbyId == pendingJoinLobbyId;
            bool isAlreadyActiveLobby = IsInLobby && lobbyId == CurrentLobbyId;
            bool isPendingOwnCreate = pendingLobbyOp == PendingLobbyOperation.Creating &&
                                      succeeded &&
                                      SteamManager.IsInitialized &&
                                      lobbyId.IsValid() &&
                                      SteamMatchmaking.GetLobbyOwner(lobbyId) == SteamUser.GetSteamID();

            if (!isExpectedJoin && !isAlreadyActiveLobby && !isPendingOwnCreate)
            {
                // 忽略来自已取消的 CreateLobby / JoinLobby 的滞后 LobbyEnter_t，并立即退房防止僵尸大厅。
                if (succeeded && SteamManager.IsInitialized && lobbyId.IsValid())
                {
                    SteamMatchmaking.LeaveLobby(lobbyId);
                }

                return;
            }

            if (isPendingOwnCreate)
            {
                // Steam 在 OnLobbyCreated 之前先派发了本机自建房的 LobbyEnter_t；
                // 不退房，等待随后的 OnLobbyCreated 完成房主初始化。
                return;
            }

            if (isExpectedJoin)
            {
                pendingLobbyOp = PendingLobbyOperation.None;
                pendingJoinLobbyId = CSteamID.Nil;
            }

            if (!succeeded)
            {
                IsCreatingOrJoining = false;
                StatusMessage = "加入房间失败（响应码 " + callback.m_EChatRoomEnterResponse + "）。";
                NoticeRaised?.Invoke(StatusMessage);
                LobbyStateUpdated?.Invoke();
                return;
            }

            CurrentLobbyId = lobbyId;
            IsInLobby = true;
            IsCreatingOrJoining = false;

            CSteamID localId = SteamUser.GetSteamID();
            CSteamID ownerId = SteamMatchmaking.GetLobbyOwner(lobbyId);
            IsHost = ownerId == localId;

            if (!IsHost)
            {
                StatusMessage = "已加入房主房间，请选择 P 位、角色并点击预备。";
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeyReady, "0");
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeyChar, string.Empty);
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeySeat, string.Empty);
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeyReq, "0");
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeyReqSeat, "0");
                SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberKeyReqChar, "0");
                ApplyLobbyDataFromSteam(lobbyId);
                if (!IsInLobby)
                {
                    // ApplyLobbyDataFromSteam 可能因局中陌生人拦截主动退房，必须中止后续切场景与打开房间界面。
                    return;
                }

                if (!MatchStartTriggered)
                {
                    OpenWaitingRoomOnStartMenu();
                    JoinedOrCreatedLobby?.Invoke();
                }
            }
            else if (isExpectedJoin)
            {
                // 若该大厅已经开局且原房主已离开，拒绝让迟到的客机以“新房主”身份启动孤儿对局。
                string existingStartJson = SteamMatchmaking.GetLobbyData(lobbyId, KeyStart);
                if (!string.IsNullOrEmpty(existingStartJson))
                {
                    MatchStartWire existingStart = JsonUtility.FromJson<MatchStartWire>(existingStartJson);
                    ulong originalHostId = 0UL;
                    if (existingStart != null && !string.IsNullOrEmpty(existingStart.hostSteamId))
                    {
                        ulong.TryParse(existingStart.hostSteamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out originalHostId);
                    }

                    if (originalHostId != 0UL && originalHostId != localId.m_SteamID)
                    {
                        LeaveLobby();
                        StatusMessage = "房主已断开连接，无法加入该对局。";
                        NoticeRaised?.Invoke(StatusMessage);
                        return;
                    }
                }

                // 旧房主在客机 JoinLobby 在途时退房，导致本机进房瞬间已成为新房主：
                // 先拉取房间元数据并接管席位，避免变成空房主或漏开等待界面。
                ApplyLobbyDataFromSteam(lobbyId);
                if (!IsInLobby)
                {
                    return;
                }

                if (!MatchStartTriggered && !IsMatchInProgress && !IsMatchFinished)
                {
                    MigrateLobbyHostSeatsToLocal();
                    StatusMessage = "原房主已离开，你已接管房主权限。";
                    NoticeRaised?.Invoke(StatusMessage);
                    OpenWaitingRoomOnStartMenu();
                    JoinedOrCreatedLobby?.Invoke();
                }
            }

            LobbyStateUpdated?.Invoke();
        }

        private void OnLobbyChatUpdate(LobbyChatUpdate_t callback)
        {
            if (!IsInLobby || callback.m_ulSteamIDLobby != CurrentLobbyId.m_SteamID)
            {
                return;
            }

            CSteamID userChanged = new CSteamID(callback.m_ulSteamIDUserChanged);
            EChatMemberStateChange change = (EChatMemberStateChange)callback.m_rgfChatMemberStateChange;

            if (IsHost)
            {
                CSteamID localId = SteamUser.GetSteamID();
                if (userChanged == localId)
                {
                    return;
                }

                if ((change & EChatMemberStateChange.k_EChatMemberStateChangeEntered) != 0)
                {
                    HandleHostMemberEntered(userChanged);
                }

                if ((change & (EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                               EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                               EChatMemberStateChange.k_EChatMemberStateChangeKicked |
                               EChatMemberStateChange.k_EChatMemberStateChangeBanned)) != 0)
                {
                    HandleHostMemberLeft(userChanged);
                }
            }
            else
            {
                bool userLeft = (change & (EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                                           EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                                           EChatMemberStateChange.k_EChatMemberStateChangeKicked |
                                           EChatMemberStateChange.k_EChatMemberStateChangeBanned)) != 0;
                CSteamID currentOwner = SteamMatchmaking.GetLobbyOwner(CurrentLobbyId);
                CSteamID localId = SteamUser.GetSteamID();

                if (IsMatchFinished)
                {
                    return;
                }

                if (IsMatchInProgress)
                {
                    bool hostLeft =
                        (matchHostSteamId != 0UL &&
                         ((userLeft && userChanged.m_SteamID == matchHostSteamId) ||
                          (currentOwner.IsValid() && currentOwner.m_SteamID != matchHostSteamId))) ||
                        currentOwner == localId;

                    if (hostLeft && !HasHostLeftInMatch)
                    {
                        HasHostLeftInMatch = true;
                        StatusMessage = "房主已断开连接";
                        NoticeRaised?.Invoke(StatusMessage);
                        HostLeftInMatch?.Invoke();
                        LobbyStateUpdated?.Invoke();
                    }
                }
                else if (currentOwner == localId)
                {
                    IsHost = true;
                    MigrateLobbyHostSeatsToLocal();
                    StatusMessage = "原房主已离开，你已接管房主权限。";
                    NoticeRaised?.Invoke(StatusMessage);
                    LobbyStateUpdated?.Invoke();
                }
            }
        }

        private void MigrateLobbyHostSeatsToLocal()
        {
            handledSeatNonces.Clear();
            handledCharNonces.Clear();
            // 迁移接管房主时先记录当前所有成员已有的 req_seat / req_char 序号，
            // 避免客机后续仅点「预备」时被新房主重放历史换座或选角请求。
            if (SteamManager.IsInitialized && CurrentLobbyId.IsValid())
            {
                int memberCount = SteamMatchmaking.GetNumLobbyMembers(CurrentLobbyId);
                for (int memberIndex = 0; memberIndex < memberCount; memberIndex++)
                {
                    CSteamID memberId = SteamMatchmaking.GetLobbyMemberByIndex(CurrentLobbyId, memberIndex);
                    if (!memberId.IsValid())
                    {
                        continue;
                    }

                    string seatNonceStr = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyReqSeat) ?? string.Empty;
                    if (!string.IsNullOrEmpty(seatNonceStr) && !string.Equals(seatNonceStr, "0", StringComparison.Ordinal))
                    {
                        handledSeatNonces[memberId.m_SteamID] = seatNonceStr;
                    }

                    string charNonceStr = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyReqChar) ?? string.Empty;
                    if (!string.IsNullOrEmpty(charNonceStr) && !string.Equals(charNonceStr, "0", StringComparison.Ordinal))
                    {
                        handledCharNonces[memberId.m_SteamID] = charNonceStr;
                    }
                }
            }

            ulong localId = SteamManager.IsInitialized ? SteamUser.GetSteamID().m_SteamID : 0UL;
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                LobbySeatWire seat = hostSeats[index];
                if (seat == null)
                {
                    ResetHostSeatToEmpty(index);
                    continue;
                }

                if (seat.kind == (int)LobbySeatKind.RemoteHuman)
                {
                    if (!ulong.TryParse(seat.steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong sid))
                    {
                        ResetHostSeatToEmpty(index);
                        continue;
                    }

                    if (sid == localId)
                    {
                        seat.kind = (int)LobbySeatKind.LocalHuman;
                        seat.ready = true;
                    }
                    else if (!IsMemberInCurrentLobby(new CSteamID(sid)))
                    {
                        ResetHostSeatToEmpty(index);
                    }
                }
                else if (seat.kind == (int)LobbySeatKind.LocalHuman)
                {
                    if (ulong.TryParse(seat.steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong sid) &&
                        sid != 0UL &&
                        sid != localId)
                    {
                        if (!IsMemberInCurrentLobby(new CSteamID(sid)))
                        {
                            ResetHostSeatToEmpty(index);
                        }
                        else
                        {
                            seat.kind = (int)LobbySeatKind.RemoteHuman;
                        }
                    }
                }
            }

            if (localId != 0UL && FindSeatBySteamId(localId) < 0)
            {
                int slot = FindFirstEmptyHostSeat();
                if (slot < 0)
                {
                    slot = FindLastCpuHostSeat();
                }

                if (slot < 0)
                {
                    slot = 0;
                }

                LobbySeatWire seat = hostSeats[slot];
                seat.kind = (int)LobbySeatKind.LocalHuman;
                seat.steamId = localId.ToString(CultureInfo.InvariantCulture);
                seat.displayName = SteamFriends.GetFriendPersonaName(new CSteamID(localId)) ?? "房主";
                seat.ready = true;
                if (string.IsNullOrEmpty(seat.characterId) ||
                    IsHostCharacterTaken(seat.characterId, excludeSeat: slot))
                {
                    seat.characterId = PickFirstAvailableHostCharacter(excludeSeat: slot);
                }
            }

            // 将仍在房间内但尚未写入 hostSeats 的在房成员自动落位并分配唯一角色，避免出现无席位幽灵。
            if (SteamManager.IsInitialized && CurrentLobbyId.IsValid())
            {
                int memberCount = SteamMatchmaking.GetNumLobbyMembers(CurrentLobbyId);
                for (int memberIndex = 0; memberIndex < memberCount; memberIndex++)
                {
                    CSteamID memberId = SteamMatchmaking.GetLobbyMemberByIndex(CurrentLobbyId, memberIndex);
                    if (!memberId.IsValid() || memberId.m_SteamID == localId)
                    {
                        continue;
                    }

                    if (FindSeatBySteamId(memberId.m_SteamID) >= 0)
                    {
                        continue;
                    }

                    int slot = FindFirstEmptyHostSeat();
                    if (slot < 0)
                    {
                        slot = FindLastCpuHostSeat();
                    }

                    if (slot < 0)
                    {
                        break;
                    }

                    LobbySeatWire seat = hostSeats[slot];
                    seat.kind = (int)LobbySeatKind.RemoteHuman;
                    seat.steamId = memberId.m_SteamID.ToString(CultureInfo.InvariantCulture);
                    seat.displayName = SteamFriends.GetFriendPersonaName(memberId) ?? ("玩家 " + (slot + 1));
                    seat.ready = false;
                    seat.characterId = PickFirstAvailableHostCharacter(excludeSeat: slot);
                }
            }

            // 迁移后兜底去重角色冲突（保留较低席位角色）。
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                LobbySeatWire seat = hostSeats[index];
                if (seat == null || seat.kind == (int)LobbySeatKind.Empty)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(seat.characterId) ||
                    IsHostCharacterTaken(seat.characterId, excludeSeat: index))
                {
                    seat.characterId = PickFirstAvailableHostCharacter(excludeSeat: index);
                }
            }

            // 清空等待房可能残留的旧开局标记，防止后续新成员进房误触发开局。
            if (!IsMatchInProgress && !MatchStartTriggered && SteamManager.IsInitialized && CurrentLobbyId.IsValid())
            {
                SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyStart, string.Empty);
            }

            PushHostSeatsToLobby();
        }

        private void HandleHostMemberEntered(CSteamID memberId)
        {
            if (IsMatchFinished)
            {
                return;
            }

            if (IsMatchInProgress)
            {
                foreach (KeyValuePair<int, ulong> pair in disconnectedMatchSeats)
                {
                    if (pair.Value == memberId.m_SteamID)
                    {
                        int seatIdx = pair.Key;
                        disconnectedMatchSeats.Remove(seatIdx);
                        hostSeats[seatIdx].kind = (int)LobbySeatKind.RemoteHuman;
                        hostSeats[seatIdx].steamId = memberId.m_SteamID.ToString(CultureInfo.InvariantCulture);
                        hostSeats[seatIdx].displayName = SteamFriends.GetFriendPersonaName(memberId) ?? ("玩家 " + (seatIdx + 1));
                        PushHostSeatsToLobby();
                        SeatReconnectedInMatch?.Invoke(seatIdx, memberId);
                        return;
                    }
                }

                // 局中拒绝非断线席位的新成员顶替正在运行的 CPU 席位。
                return;
            }

            if (FindSeatBySteamId(memberId.m_SteamID) >= 0)
            {
                return;
            }

            int targetSeat = FindFirstEmptyHostSeat();
            if (targetSeat < 0)
            {
                targetSeat = FindLastCpuHostSeat();
            }

            if (targetSeat < 0)
            {
                return;
            }

            LobbySeatWire seat = hostSeats[targetSeat];
            seat.kind = (int)LobbySeatKind.RemoteHuman;
            seat.steamId = memberId.m_SteamID.ToString(CultureInfo.InvariantCulture);
            seat.displayName = SteamFriends.GetFriendPersonaName(memberId) ?? ("玩家 " + (targetSeat + 1));
            seat.ready = false;
            seat.characterId = PickFirstAvailableHostCharacter(excludeSeat: targetSeat);
            PushHostSeatsToLobby();
        }

        private void HandleHostMemberLeft(CSteamID memberId)
        {
            if (IsMatchFinished)
            {
                return;
            }

            int seatIdx = FindSeatBySteamId(memberId.m_SteamID);
            if (seatIdx < 0)
            {
                return;
            }

            handledSeatNonces.Remove(memberId.m_SteamID);
            handledCharNonces.Remove(memberId.m_SteamID);

            if (IsMatchInProgress)
            {
                disconnectedMatchSeats[seatIdx] = memberId.m_SteamID;
                hostSeats[seatIdx].kind = (int)LobbySeatKind.Cpu;
                hostSeats[seatIdx].displayName = (hostSeats[seatIdx].displayName ?? string.Empty) + " (托管)";
                PushHostSeatsToLobby();
                SeatDisconnectedInMatch?.Invoke(seatIdx);
                return;
            }

            ResetHostSeatToEmpty(seatIdx);
            PushHostSeatsToLobby();
        }

        private void OnLobbyDataUpdate(LobbyDataUpdate_t callback)
        {
            if (!IsInLobby || callback.m_ulSteamIDLobby != CurrentLobbyId.m_SteamID || callback.m_bSuccess == 0)
            {
                return;
            }

            if (callback.m_ulSteamIDMember == CurrentLobbyId.m_SteamID)
            {
                if (!IsHost)
                {
                    ApplyLobbyDataFromSteam(CurrentLobbyId);
                }

                return;
            }

            if (IsHost)
            {
                CSteamID memberId = new CSteamID(callback.m_ulSteamIDMember);
                if (memberId != SteamUser.GetSteamID())
                {
                    ProcessRemoteMemberDataUpdate(memberId);
                }
            }
        }

        private void ProcessRemoteMemberDataUpdate(CSteamID memberId)
        {
            if (IsMatchInProgress || IsMatchFinished)
            {
                return;
            }

            int seatIdx = FindSeatBySteamId(memberId.m_SteamID);
            if (seatIdx < 0)
            {
                return;
            }

            bool dirty = false;
            string reqSeatNonce = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyReqSeat) ?? string.Empty;
            string reqCharNonce = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyReqChar) ?? string.Empty;
            string reqSeatStr = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeySeat) ?? string.Empty;
            string reqChar = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyChar) ?? string.Empty;
            string reqReadyStr = SteamMatchmaking.GetLobbyMemberData(CurrentLobbyId, memberId, MemberKeyReady) ?? string.Empty;

            if (!string.IsNullOrEmpty(reqSeatNonce) &&
                reqSeatNonce != "0" &&
                (!handledSeatNonces.TryGetValue(memberId.m_SteamID, out string lastSeatNonce) || lastSeatNonce != reqSeatNonce))
            {
                handledSeatNonces[memberId.m_SteamID] = reqSeatNonce;
                if (int.TryParse(reqSeatStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetSeat) &&
                    targetSeat >= 0 &&
                    targetSeat < LobbyState.SeatCount &&
                    targetSeat != seatIdx &&
                    hostSeats[targetSeat].kind == (int)LobbySeatKind.Empty)
                {
                    SwapHostSeats(seatIdx, targetSeat);
                    seatIdx = targetSeat;
                    dirty = true;
                }
            }

            if (!string.IsNullOrEmpty(reqCharNonce) &&
                reqCharNonce != "0" &&
                (!handledCharNonces.TryGetValue(memberId.m_SteamID, out string lastCharNonce) || lastCharNonce != reqCharNonce))
            {
                handledCharNonces[memberId.m_SteamID] = reqCharNonce;
                if (!string.IsNullOrEmpty(reqChar) &&
                    CharacterCatalog.Find(reqChar) != null &&
                    !string.Equals(hostSeats[seatIdx].characterId, reqChar, StringComparison.Ordinal))
                {
                    if (!IsHostCharacterTaken(reqChar, excludeSeat: seatIdx))
                    {
                        hostSeats[seatIdx].characterId = reqChar;
                        dirty = true;
                    }
                    else
                    {
                        // 并发选角冲突：保持原角色并刷新一次房间数据以触发客机回退提示。
                        dirty = true;
                    }
                }
            }

            bool wantReady = string.Equals(reqReadyStr, "1", StringComparison.Ordinal);
            if (hostSeats[seatIdx].ready != wantReady)
            {
                hostSeats[seatIdx].ready = wantReady;
                dirty = true;
            }

            if (dirty)
            {
                PushHostSeatsToLobby();
            }
        }

        private void ApplyLobbyDataFromSteam(CSteamID lobbyId)
        {
            string seatsJson = SteamMatchmaking.GetLobbyData(lobbyId, KeySeats);
            if (!string.IsNullOrEmpty(seatsJson) && seatsJson != lastAppliedSeatsJson)
            {
                lastAppliedSeatsJson = seatsJson;
                LobbySeatsWire parsed = JsonUtility.FromJson<LobbySeatsWire>(seatsJson);
                if (parsed != null && parsed.seats != null && parsed.seats.Count == LobbyState.SeatCount)
                {
                    for (int index = 0; index < LobbyState.SeatCount; index++)
                    {
                        hostSeats[index] = parsed.seats[index];
                    }

                    ulong localId = SteamUser.GetSteamID().m_SteamID;
                    ApplyWireSeatsToLobbyState(hostSeats, localId);

                    if (!string.IsNullOrEmpty(pendingGuestCharRequest))
                    {
                        int localSeat = LobbyState.LocalHumanSeat;
                        string actualChar = LobbyState.GetCharacterId(localSeat);
                        if (!string.Equals(actualChar, pendingGuestCharRequest, StringComparison.Ordinal) &&
                            LobbyState.IsCharacterTaken(pendingGuestCharRequest, excludeSeat: localSeat))
                        {
                            NoticeRaised?.Invoke("该角色已被选择");
                        }

                        pendingGuestCharRequest = string.Empty;
                    }

                    LobbyStateUpdated?.Invoke();
                }
            }

            string startJson = SteamMatchmaking.GetLobbyData(lobbyId, KeyStart);
            if (!string.IsNullOrEmpty(startJson) && !MatchStartTriggered)
            {
                if (!IsHost)
                {
                    ulong localId = SteamUser.GetSteamID().m_SteamID;
                    int resolvedLocalSeat = FindSeatBySteamIdIncludingManagedCpu(localId);
                    if (resolvedLocalSeat < 0)
                    {
                        // 局中受邀的非本局成员（无归属席位）不可落位为 0 号房主进入棋盘。
                        if (!string.IsNullOrEmpty(seatsJson))
                        {
                            LeaveLobby();
                            StatusMessage = "该对局已经开始，无法中途加入。";
                            NoticeRaised?.Invoke(StatusMessage);
                        }

                        return;
                    }
                }

                MatchStartWire startWire = JsonUtility.FromJson<MatchStartWire>(startJson);
                if (startWire != null &&
                    ulong.TryParse(startWire.seed, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed))
                {
                    ulong wireHostId = 0UL;
                    if (!string.IsNullOrEmpty(startWire.hostSteamId))
                    {
                        ulong.TryParse(startWire.hostSteamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out wireHostId);
                    }

                    TriggerOnlineMatchStart(seed, startWire.startingPlayer, startWire.map, wireHostId);
                }
            }
        }

        private void TriggerOnlineMatchStart(ulong seed, int startingPlayer, string mapId, ulong hostSteamId = 0UL)
        {
            if (MatchStartTriggered)
            {
                return;
            }

            MatchStartTriggered = true;
            IsMatchInProgress = true;
            IsMatchFinished = false;
            HasHostLeftInMatch = false;
            HasPendingOpenOverlay = false;
            matchHostSteamId = hostSteamId != 0UL
                ? hostSteamId
                : (SteamManager.IsInitialized && CurrentLobbyId.IsValid()
                    ? SteamMatchmaking.GetLobbyOwner(CurrentLobbyId).m_SteamID
                    : 0UL);
            string resolvedMapId = string.IsNullOrEmpty(mapId) ? MapCatalog.SweetRingNewId : mapId;
            GameSession.PrepareOnlineMatch(seed, startingPlayer, resolvedMapId);

            Action<ulong, int, string> handler = MatchStartRequested;
            if (handler != null)
            {
                handler.Invoke(seed, startingPlayer, resolvedMapId);
                return;
            }

            // 非主菜单场景（AVG 过场、离线棋盘）或冷启动早于 LeftMenuColumn 订阅时重连已开局房间，
            // 直接兜底切入联机棋盘场景，避免客户端滞留旧场景导致房主永久死锁。
            LoadOnlineMatchSceneDirect(resolvedMapId);
        }

        private static void LoadOnlineMatchSceneDirect(string mapId)
        {
            Time.timeScale = 1f;
            string targetScene = GameSession.ResolveLoadableMapSceneName(mapId);
            if (SceneTransitionOverlay.IsActive)
            {
                SceneTransitionOverlay.RedirectOrLoad(targetScene);
                return;
            }

            if (!SceneTransitionOverlay.Play(targetScene, null))
            {
                SceneManager.LoadScene(targetScene);
            }
        }

        private void OpenWaitingRoomOnStartMenu()
        {
            HasPendingOpenOverlay = true;
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || !string.Equals(active.name, GameSession.MenuSceneName, StringComparison.Ordinal))
            {
                if (SceneTransitionOverlay.IsActive)
                {
                    SceneTransitionOverlay.RedirectOrLoad(GameSession.MenuSceneName);
                    return;
                }

                SceneManager.LoadScene(GameSession.MenuSceneName);
            }
        }
    }
}
