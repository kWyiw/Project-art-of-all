using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using Steamworks;
using UnityEngine;

namespace ProjectArtOfAll.Net
{
    /// <summary>
    /// 基于 SteamNetworkingMessages（可靠 P2P，走 Valve SDR 中继）的 Host 权威命令总线。
    /// 房主校验、定序并广播 CmdCommit + ComputeStateHash；客机如遇哈希不一致自动请求全量快照恢复。
    /// </summary>
    public sealed class SteamCommandBus : IMatchCommandBus
    {
        private const int Channel = 0;
        private const int MaxMessagesPerTick = 32;
        private const int PacketCmdRequest = 0;
        private const int PacketCmdCommit = 1;
        private const int PacketSnapshotRequest = 2;
        private const int PacketSnapshotSync = 3;
        private const int PacketCmdReject = 4;

        [Serializable]
        private sealed class NetPacket
        {
            public int kind;
            public int seq;
            public string matchSessionId = string.Empty;
            public string expectedHash = "0";
            public string commandJson = string.Empty;
            public string snapshotJson = string.Empty;
            public string reason = string.Empty;
            public int rejectedCategory;
            public int rejectedPlayerId = -1;
            public string rejectedCommandKind = string.Empty;
        }

        private readonly SteamLobbyService lobbyService;
        private readonly string matchSessionId;
        private readonly Queue<CommittedCommand> committedQueue = new Queue<CommittedCommand>();
        private readonly IntPtr[] receiveBuffer = new IntPtr[MaxMessagesPerTick];
        private readonly MatchController hostAuthMatch;
        private readonly MatchStatistics hostAuthStats;

        private int seq;
        private bool disposed;
        private bool snapshotSyncPending;
        private float nextSnapshotRetryAt;
        private bool presentationLocked;
        private int presentationTurnNumber = -1;
        private int presentationPlayerId = -1;
        private float presentationLockDeadline;
        private readonly HashSet<int> presentationExpectedAckSeats = new HashSet<int>();
        private readonly HashSet<int> presentationAckSeats = new HashSet<int>();
        private readonly HashSet<ulong> trackedPeerSteamIds = new HashSet<ulong>();
        private readonly Queue<HeldHostRequest> heldHostRequests =
            new Queue<HeldHostRequest>();

        private sealed class HeldHostRequest
        {
            public CSteamID Sender;
            public IMatchCommand Command;
            public bool IsLocalSender;
        }

        public SteamCommandBus(
            SteamLobbyService lobbyService,
            MapGraph graph,
            ulong seed,
            int startingPlayerId,
            IReadOnlyList<string> characterIds)
        {
            this.lobbyService = lobbyService ?? throw new ArgumentNullException(nameof(lobbyService));
            matchSessionId = string.Concat(
                lobbyService.CurrentLobbyId.m_SteamID.ToString(CultureInfo.InvariantCulture),
                ":",
                seed.ToString(CultureInfo.InvariantCulture));
            IsHost = lobbyService.IsHost;
            LocalSeat = LobbyState.LocalHumanSeat;

            if (IsHost)
            {
                hostAuthMatch = new MatchController(
                    graph,
                    seed,
                    startingPlayerId: startingPlayerId,
                    immediateEndgameBossOnFirstLevelSix: true,
                    characterIds: characterIds);
                hostAuthStats = MatchStatistics.Attach(hostAuthMatch);
                lobbyService.SeatReconnectedInMatch += OnSeatReconnected;
                lobbyService.SeatDisconnectedInMatch += OnSeatDisconnected;
                List<CSteamID> initialPeers = lobbyService.GetRemoteLobbyMembers();
                for (int index = 0; index < initialPeers.Count; index++)
                {
                    TrackPeer(initialPeers[index]);
                }
            }
            else
            {
                TrackPeer(lobbyService.GetHostSteamId());
            }
        }

        public bool IsOnline => true;
        public bool IsHost { get; }
        public int LocalSeat { get; }
        public int CurrentSeq => seq;

        public MatchSnapshot ExportHostAuthoritativeSnapshot()
        {
            if (!IsHost || hostAuthMatch == null)
            {
                return null;
            }

            return ExportSnapshotWithStats();
        }

        public bool HasPendingMoveCommand(int playerId)
        {
            foreach (CommittedCommand item in committedQueue)
            {
                if (item.Command is MoveCommand moveCmd && moveCmd.PlayerId == playerId)
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasPendingPrimaryCommand(int playerId = -1)
        {
            foreach (CommittedCommand item in committedQueue)
            {
                if (item.Command == null || CommandSerializer.IsFreeCardCommand(item.Command))
                {
                    continue;
                }

                if (playerId < 0)
                {
                    return true;
                }

                if (CommandSerializer.TryGetPlayerId(item.Command, out int pid) && pid == playerId)
                {
                    return true;
                }
            }

            return false;
        }

        public event Action<CommandRejection> CommandRejected;
        public event Action<MatchSnapshot> SnapshotSyncReceived;

        public void RequestCommand(IMatchCommand command)
        {
            if (disposed || command == null)
            {
                return;
            }

            if (!CommandSerializer.IsNetworkAllowed(command))
            {
                CommandRejected?.Invoke(BuildRejection(command, "联机模式下禁止使用调试命令。"));
                return;
            }

            if (IsHost)
            {
                CSteamID localId = SteamManager.IsInitialized
                    ? SteamUser.GetSteamID()
                    : CSteamID.Nil;
                ProcessHostCommandRequest(localId, command, isLocalSender: true);
                return;
            }

            CSteamID hostId = lobbyService.GetHostSteamId();
            if (!hostId.IsValid())
            {
                CommandRejected?.Invoke(BuildRejection(command, "未连接到房主。"));
                return;
            }

            NetPacket packet = new NetPacket
            {
                kind = PacketCmdRequest,
                commandJson = CommandSerializer.Serialize(command)
            };
            if (!SendPacket(hostId, packet))
            {
                CommandRejected?.Invoke(BuildRejection(command, "命令发送失败，正在尝试重新同步。"));
                RequestSnapshotSync();
            }
        }

        public bool TryPeekNextCommitted(out CommittedCommand committed)
        {
            if ((!IsHost && snapshotSyncPending) || committedQueue.Count == 0)
            {
                committed = default;
                return false;
            }

            committed = committedQueue.Peek();
            return true;
        }

        public bool TryDequeueCommitted(out CommittedCommand committed)
        {
            if ((!IsHost && snapshotSyncPending) || committedQueue.Count == 0)
            {
                committed = default;
                return false;
            }

            committed = committedQueue.Dequeue();
            return true;
        }

        public void RequestSnapshotSync()
        {
            if (disposed || IsHost)
            {
                return;
            }

            CSteamID hostId = lobbyService.GetHostSteamId();
            if (!hostId.IsValid())
            {
                return;
            }

            // 失步请求快照时立即丢弃旧的已提交命令队列，等待权威快照到达后再恢复消费。
            committedQueue.Clear();
            snapshotSyncPending = true;
            nextSnapshotRetryAt = Time.unscaledTime + 2.5f;
            SendPacket(hostId, new NetPacket { kind = PacketSnapshotRequest });
        }

        public void Tick()
        {
            TickPresentationLock();
            if (disposed || !SteamManager.IsInitialized)
            {
                return;
            }

            if (!IsHost && snapshotSyncPending && Time.unscaledTime >= nextSnapshotRetryAt)
            {
                CSteamID hostId = lobbyService.GetHostSteamId();
                if (hostId.IsValid())
                {
                    nextSnapshotRetryAt = Time.unscaledTime + 2.5f;
                    SendPacket(hostId, new NetPacket { kind = PacketSnapshotRequest });
                }
            }

            int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(
                Channel,
                receiveBuffer,
                MaxMessagesPerTick);
            for (int index = 0; index < count; index++)
            {
                IntPtr msgPtr = receiveBuffer[index];
                if (msgPtr == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    SteamNetworkingMessage_t msg = SteamNetworkingMessage_t.FromIntPtr(msgPtr);
                    CSteamID sender = msg.m_identityPeer.GetSteamID();
                    if (msg.m_cbSize <= 0 || msg.m_pData == IntPtr.Zero)
                    {
                        continue;
                    }

                    byte[] bytes = new byte[msg.m_cbSize];
                    Marshal.Copy(msg.m_pData, bytes, 0, msg.m_cbSize);
                    string json = Encoding.UTF8.GetString(bytes);
                    NetPacket packet = JsonUtility.FromJson<NetPacket>(json);
                    if (packet != null)
                    {
                        HandlePacket(sender, packet);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SteamBus] Failed to parse inbound packet: " + ex.Message);
                }
                finally
                {
                    SteamNetworkingMessage_t.Release(msgPtr);
                }
            }
        }

        private void HandlePacket(CSteamID sender, NetPacket packet)
        {
            // 丢弃上一局遗留在 Steam Channel 0 队列中的陈旧数据包，防止连开多局串包或回滚旧快照。
            if (!string.Equals(packet.matchSessionId, matchSessionId, StringComparison.Ordinal))
            {
                return;
            }

            TrackPeer(sender);

            if (IsHost)
            {
                if (!lobbyService.IsMemberInCurrentLobby(sender))
                {
                    return;
                }

                switch (packet.kind)
                {
                    case PacketCmdRequest:
                        if (CommandSerializer.TryDeserialize(packet.commandJson, out IMatchCommand cmd))
                        {
                            ProcessHostCommandRequest(sender, cmd, isLocalSender: false);
                        }
                        else
                        {
                            Debug.LogWarning("[SteamBus] Failed to deserialize client command JSON; rejecting.");
                            SendPacket(sender, new NetPacket
                            {
                                kind = PacketCmdReject,
                                reason = "命令数据解析失败，请重新同步。",
                                rejectedCategory = (int)RejectedCommandCategory.Unknown,
                                rejectedPlayerId = -1,
                                rejectedCommandKind = string.Empty
                            });
                        }

                        break;
                    case PacketSnapshotRequest:
                        SendSnapshotToMember(sender);
                        break;
                }

                return;
            }

            CSteamID hostId = lobbyService.GetHostSteamId();
            if (hostId.IsValid() && sender != hostId)
            {
                return;
            }

            switch (packet.kind)
            {
                case PacketCmdCommit:
                    if (snapshotSyncPending)
                    {
                        break;
                    }

                    if (packet.seq <= seq)
                    {
                        // 忽略重复或已应用过的旧序号提交包。
                        break;
                    }

                    if (packet.seq > seq + 1)
                    {
                        Debug.LogWarning(
                            $"[SteamBus] Command sequence gap detected: expected={seq + 1}, got={packet.seq}; requesting snapshot sync.");
                        RequestSnapshotSync();
                        break;
                    }

                    if (CommandSerializer.TryDeserialize(packet.commandJson, out IMatchCommand committedCmd))
                    {
                        ulong expectedHash = 0UL;
                        ulong.TryParse(
                            packet.expectedHash,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out expectedHash);
                        seq = packet.seq;
                        committedQueue.Enqueue(
                            new CommittedCommand(
                                packet.seq,
                                committedCmd,
                                expectedHash,
                                hasAuthoritativeHash: true));
                    }

                    break;
                case PacketSnapshotSync:
                    if (string.IsNullOrEmpty(packet.snapshotJson))
                    {
                        break;
                    }

                    if (!snapshotSyncPending && packet.seq <= seq)
                    {
                        // 非等待恢复状态下忽略旧序号或重复快照，避免无意义重建本地内核。
                        break;
                    }

                    MatchSnapshot snapshot = JsonUtility.FromJson<MatchSnapshot>(packet.snapshotJson);
                    if (snapshot == null)
                    {
                        break;
                    }

                    snapshotSyncPending = false;
                    seq = packet.seq;
                    committedQueue.Clear();
                    SnapshotSyncReceived?.Invoke(snapshot);
                    break;
                case PacketCmdReject:
                    RejectedCommandCategory category =
                        Enum.IsDefined(typeof(RejectedCommandCategory), packet.rejectedCategory)
                            ? (RejectedCommandCategory)packet.rejectedCategory
                            : RejectedCommandCategory.Unknown;
                    CommandRejected?.Invoke(new CommandRejection(
                        packet.reason,
                        category,
                        packet.rejectedPlayerId,
                        packet.rejectedCommandKind));
                    break;
            }
        }

        private void ProcessHostCommandRequest(CSteamID sender, IMatchCommand command, bool isLocalSender)
        {
            if (hostAuthMatch == null || !CommandSerializer.IsNetworkAllowed(command))
            {
                return;
            }

            if (!CommandSerializer.TryGetPlayerId(command, out int playerId) ||
                !ValidateSenderAuthority(sender, playerId, isLocalSender))
            {
                EmitCommandRejection(sender, isLocalSender, command, "无权操作目标席位。");
                return;
            }

            if (command is TurnPresentationCompleteCommand presentationComplete)
            {
                CompleteTurnPresentation(
                    presentationComplete.PlayerId,
                    presentationComplete.TurnNumber);
                return;
            }

            if (presentationLocked &&
                !CommandSerializer.IsFreeCardCommand(command) &&
                !(command is CombatPrepReadyCommand))
            {
                heldHostRequests.Enqueue(new HeldHostRequest
                {
                    Sender = sender,
                    Command = command,
                    IsLocalSender = isLocalSender
                });
                return;
            }

            int turnBefore = hostAuthMatch.State.TurnNumber;
            int activeSeatBefore = hostAuthMatch.State.CurrentPlayer.Id;

            try
            {
                hostAuthMatch.Submit(command);
            }
            catch (Exception ex)
            {
                // 战前准备期临界点晚到的 Ready 命令属于良性竞态，静默忽略以免客户端误清移动/提交锁。
                if (command is CombatPrepReadyCommand &&
                    hostAuthMatch.State.Phase != MatchPhase.AwaitCombatPrep)
                {
                    return;
                }

                EmitCommandRejection(sender, isLocalSender, command, ex.Message);

                return;
            }

            if (hostAuthMatch.State.TurnNumber > turnBefore &&
                hostAuthMatch.State.Phase != MatchPhase.Finished)
            {
                // 统一锁定新回合前一格 (TurnNumber - 1)，确保 SkipTurns 跳多回合时与各端确认序号完全一致。
                BeginTurnPresentationLock(activeSeatBefore, hostAuthMatch.State.TurnNumber - 1);
            }

            seq++;
            ulong hash = hostAuthMatch.ComputeStateHash();
            committedQueue.Enqueue(new CommittedCommand(seq, command, hash, hasAuthoritativeHash: true));

            NetPacket commitPacket = new NetPacket
            {
                kind = PacketCmdCommit,
                seq = seq,
                expectedHash = hash.ToString(CultureInfo.InvariantCulture),
                commandJson = CommandSerializer.Serialize(command)
            };

            List<CSteamID> peers = lobbyService.GetRemoteLobbyMembers();
            for (int index = 0; index < peers.Count; index++)
            {
                SendPacket(peers[index], commitPacket);
            }
        }

        private static CommandRejection BuildRejection(IMatchCommand command, string reason)
        {
            int playerId = CommandSerializer.TryGetPlayerId(command, out int resolvedId)
                ? resolvedId
                : -1;
            return new CommandRejection(
                reason,
                CommandSerializer.GetRejectionCategory(command),
                playerId,
                CommandSerializer.GetKindName(command));
        }

        private void EmitCommandRejection(
            CSteamID sender,
            bool isLocalSender,
            IMatchCommand command,
            string reason)
        {
            CommandRejection rejection = BuildRejection(command, reason);
            if (isLocalSender)
            {
                CommandRejected?.Invoke(rejection);
                return;
            }

            SendPacket(sender, new NetPacket
            {
                kind = PacketCmdReject,
                reason = rejection.Reason,
                rejectedCategory = (int)rejection.Category,
                rejectedPlayerId = rejection.PlayerId,
                rejectedCommandKind = rejection.CommandKind
            });
        }

        private void BeginTurnPresentationLock(int playerId, int turnNumber)
        {
            HashSet<int> expectedSeats = CollectPresentationAckSeats();
            if (expectedSeats.Count == 0)
            {
                return;
            }

            presentationLocked = true;
            presentationPlayerId = playerId;
            presentationTurnNumber = turnNumber;
            presentationLockDeadline = Time.unscaledTime + 30f;
            presentationExpectedAckSeats.Clear();
            presentationExpectedAckSeats.UnionWith(expectedSeats);
            presentationAckSeats.Clear();
        }

        /// <summary>
        /// 下一回合必须等所有在线真人把上一回合的表现播完。CPU 席位由房主本机代播，
        /// 因此只需要房主与各真人客户端各确认一次。
        /// </summary>
        private HashSet<int> CollectPresentationAckSeats()
        {
            HashSet<int> seats = new HashSet<int>();
            for (int seatId = 0; seatId < LobbyState.SeatCount; seatId++)
            {
                LobbySeat seat = LobbyState.Get(seatId);
                if (seat.Kind == LobbySeatKind.LocalHuman)
                {
                    seats.Add(seatId);
                    continue;
                }

                if (seat.Kind != LobbySeatKind.RemoteHuman || seat.SteamId == 0UL)
                {
                    continue;
                }

                if (lobbyService.IsMemberInCurrentLobby(new CSteamID(seat.SteamId)))
                {
                    seats.Add(seatId);
                }
            }

            return seats;
        }

        private void CompleteTurnPresentation(int playerId, int turnNumber)
        {
            if (!presentationLocked ||
                turnNumber != presentationTurnNumber)
            {
                return;
            }

            if (!presentationExpectedAckSeats.Contains(playerId))
            {
                return;
            }

            presentationAckSeats.Add(playerId);
            if (!presentationExpectedAckSeats.IsSubsetOf(presentationAckSeats))
            {
                return;
            }

            ReleasePresentationLock();
        }

        private void ReleasePresentationLock()
        {
            presentationLocked = false;
            presentationPlayerId = -1;
            presentationTurnNumber = -1;
            presentationExpectedAckSeats.Clear();
            presentationAckSeats.Clear();
            ReleaseHeldHostRequests();
        }

        private void TickPresentationLock()
        {
            if (!presentationLocked ||
                Time.unscaledTime < presentationLockDeadline)
            {
                return;
            }

            Debug.LogWarning(
                "[SteamBus] Turn presentation ack timeout; releasing next-turn commands. seat="
                + presentationPlayerId.ToString()
                + ", turn="
                + presentationTurnNumber.ToString()
                + ", acks="
                + presentationAckSeats.Count.ToString()
                + "/"
                + presentationExpectedAckSeats.Count.ToString());
            ReleasePresentationLock();
        }

        private void ReleaseHeldHostRequests()
        {
            while (!presentationLocked && heldHostRequests.Count > 0)
            {
                HeldHostRequest request = heldHostRequests.Dequeue();
                ProcessHostCommandRequest(
                    request.Sender,
                    request.Command,
                    request.IsLocalSender);
            }
        }

        private bool ValidateSenderAuthority(CSteamID sender, int playerId, bool isLocalSender)
        {
            if (playerId < 0 || playerId >= LobbyState.SeatCount)
            {
                return false;
            }

            LobbySeat seat = LobbyState.Get(playerId);
            if (isLocalSender)
            {
                return seat.Kind == LobbySeatKind.LocalHuman || seat.Kind == LobbySeatKind.Cpu;
            }

            return seat.Kind == LobbySeatKind.RemoteHuman &&
                   sender.IsValid() &&
                   seat.SteamId == sender.m_SteamID;
        }

        private void OnSeatReconnected(int seatIndex, CSteamID memberId)
        {
            SendSnapshotToMember(memberId);
        }

        private void OnSeatDisconnected(int seatIndex)
        {
            if (!presentationLocked || !presentationExpectedAckSeats.Remove(seatIndex))
            {
                return;
            }

            presentationAckSeats.Remove(seatIndex);
            if (presentationExpectedAckSeats.Count == 0 ||
                presentationExpectedAckSeats.IsSubsetOf(presentationAckSeats))
            {
                ReleasePresentationLock();
            }
        }

        private MatchSnapshot ExportSnapshotWithStats()
        {
            MatchSnapshot snapshot = hostAuthMatch.ExportSnapshot();
            hostAuthStats?.PopulateSnapshot(snapshot);
            return snapshot;
        }

        private void SendSnapshotToMember(CSteamID target)
        {
            if (!IsHost || hostAuthMatch == null || !target.IsValid())
            {
                return;
            }

            MatchSnapshot snapshot = ExportSnapshotWithStats();
            NetPacket packet = new NetPacket
            {
                kind = PacketSnapshotSync,
                seq = seq,
                snapshotJson = JsonUtility.ToJson(snapshot)
            };
            SendPacket(target, packet);
        }

        private bool SendPacket(CSteamID target, NetPacket packet)
        {
            if (!SteamManager.IsInitialized || !target.IsValid() || packet == null)
            {
                return false;
            }

            TrackPeer(target);
            packet.matchSessionId = matchSessionId;
            string json = JsonUtility.ToJson(packet);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length == 0)
            {
                return false;
            }

            SteamNetworkingIdentity identity = new SteamNetworkingIdentity();
            identity.SetSteamID(target);

            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
                int flags = Constants.k_nSteamNetworkingSend_Reliable |
                            Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession;
                EResult sendResult = SteamNetworkingMessages.SendMessageToUser(
                    ref identity,
                    ptr,
                    (uint)bytes.Length,
                    flags,
                    Channel);
                if (sendResult != EResult.k_EResultOK)
                {
                    Debug.LogWarning(
                        $"[SteamBus] SendMessageToUser failed (kind={packet.kind}, bytes={bytes.Length}): {sendResult}");
                    return false;
                }

                return true;
            }
            finally
            {
                handle.Free();
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            hostAuthStats?.Dispose();
            if (IsHost && lobbyService != null)
            {
                lobbyService.SeatReconnectedInMatch -= OnSeatReconnected;
                lobbyService.SeatDisconnectedInMatch -= OnSeatDisconnected;
            }

            if (SteamManager.IsInitialized)
            {
                DrainPendingChannelMessages();
                CloseTrackedPeerSessions();
            }

            committedQueue.Clear();
            heldHostRequests.Clear();
            presentationLocked = false;
            presentationPlayerId = -1;
            presentationTurnNumber = -1;
            presentationExpectedAckSeats.Clear();
            presentationAckSeats.Clear();
        }

        private void DrainPendingChannelMessages()
        {
            for (int pass = 0; pass < 8; pass++)
            {
                int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(
                    Channel,
                    receiveBuffer,
                    MaxMessagesPerTick);
                if (count <= 0)
                {
                    break;
                }

                for (int index = 0; index < count; index++)
                {
                    if (receiveBuffer[index] != IntPtr.Zero)
                    {
                        SteamNetworkingMessage_t.Release(receiveBuffer[index]);
                        receiveBuffer[index] = IntPtr.Zero;
                    }
                }
            }
        }

        private void TrackPeer(CSteamID peer)
        {
            if (!peer.IsValid())
            {
                return;
            }

            if (SteamManager.IsInitialized && peer == SteamUser.GetSteamID())
            {
                return;
            }

            trackedPeerSteamIds.Add(peer.m_SteamID);
        }

        private void CloseTrackedPeerSessions()
        {
            // BackToMenu 可能先离开大厅再触发 OnDestroy->Dispose，且房主掉线后 LobbyOwner 已迁移；
            // 因此以本局累计通信过的 trackedPeerSteamIds 为主，并合并当前仍在大厅的成员一起关闭。
            if (lobbyService != null)
            {
                if (IsHost)
                {
                    List<CSteamID> peers = lobbyService.GetRemoteLobbyMembers();
                    for (int index = 0; index < peers.Count; index++)
                    {
                        TrackPeer(peers[index]);
                    }
                }
                else
                {
                    TrackPeer(lobbyService.GetHostSteamId());
                }
            }

            foreach (ulong peerRawId in trackedPeerSteamIds)
            {
                ClosePeerSession(new CSteamID(peerRawId));
            }

            trackedPeerSteamIds.Clear();
        }

        private static void ClosePeerSession(CSteamID peer)
        {
            if (!peer.IsValid())
            {
                return;
            }

            SteamNetworkingIdentity identity = new SteamNetworkingIdentity();
            identity.SetSteamID(peer);
            SteamNetworkingMessages.CloseSessionWithUser(ref identity);
        }
    }
}
