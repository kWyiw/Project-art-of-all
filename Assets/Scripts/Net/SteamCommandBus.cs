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
            public string expectedHash = "0";
            public string commandJson = string.Empty;
            public string snapshotJson = string.Empty;
            public string reason = string.Empty;
        }

        private readonly SteamLobbyService lobbyService;
        private readonly Queue<CommittedCommand> committedQueue = new Queue<CommittedCommand>();
        private readonly IntPtr[] receiveBuffer = new IntPtr[MaxMessagesPerTick];
        private readonly MatchController hostAuthMatch;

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
                lobbyService.SeatReconnectedInMatch += OnSeatReconnected;
                lobbyService.SeatDisconnectedInMatch += OnSeatDisconnected;
            }
        }

        public bool IsOnline => true;
        public bool IsHost { get; }
        public int LocalSeat { get; }

        public event Action<string> CommandRejected;
        public event Action<MatchSnapshot> SnapshotSyncReceived;

        public void RequestCommand(IMatchCommand command)
        {
            if (disposed || command == null)
            {
                return;
            }

            if (!CommandSerializer.IsNetworkAllowed(command))
            {
                CommandRejected?.Invoke("联机模式下禁止使用调试命令。");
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
                CommandRejected?.Invoke("未连接到房主。");
                return;
            }

            NetPacket packet = new NetPacket
            {
                kind = PacketCmdRequest,
                commandJson = CommandSerializer.Serialize(command)
            };
            if (!SendPacket(hostId, packet))
            {
                CommandRejected?.Invoke("命令发送失败，正在尝试重新同步。");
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
                                reason = "命令数据解析失败，请重新同步。"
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

                    if (CommandSerializer.TryDeserialize(packet.commandJson, out IMatchCommand committedCmd))
                    {
                        ulong expectedHash = 0UL;
                        ulong.TryParse(
                            packet.expectedHash,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out expectedHash);
                        seq = Math.Max(seq, packet.seq);
                        committedQueue.Enqueue(
                            new CommittedCommand(
                                packet.seq,
                                committedCmd,
                                expectedHash,
                                hasAuthoritativeHash: true));
                    }

                    break;
                case PacketSnapshotSync:
                    snapshotSyncPending = false;
                    if (!string.IsNullOrEmpty(packet.snapshotJson))
                    {
                        MatchSnapshot snapshot = JsonUtility.FromJson<MatchSnapshot>(packet.snapshotJson);
                        if (snapshot != null)
                        {
                            seq = packet.seq;
                            committedQueue.Clear();
                            SnapshotSyncReceived?.Invoke(snapshot);
                        }
                    }

                    break;
                case PacketCmdReject:
                    CommandRejected?.Invoke(packet.reason);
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
                string rejectMsg = "无权操作目标席位。";
                if (isLocalSender)
                {
                    CommandRejected?.Invoke(rejectMsg);
                }
                else
                {
                    SendPacket(sender, new NetPacket { kind = PacketCmdReject, reason = rejectMsg });
                }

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

                if (isLocalSender)
                {
                    CommandRejected?.Invoke(ex.Message);
                }
                else
                {
                    SendPacket(sender, new NetPacket { kind = PacketCmdReject, reason = ex.Message });
                }

                return;
            }

            if (hostAuthMatch.State.TurnNumber > turnBefore &&
                hostAuthMatch.State.Phase != MatchPhase.Finished)
            {
                BeginTurnPresentationLock(activeSeatBefore, turnBefore);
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

        private void SendSnapshotToMember(CSteamID target)
        {
            if (!IsHost || hostAuthMatch == null || !target.IsValid())
            {
                return;
            }

            MatchSnapshot snapshot = hostAuthMatch.ExportSnapshot();
            NetPacket packet = new NetPacket
            {
                kind = PacketSnapshotSync,
                seq = seq,
                snapshotJson = JsonUtility.ToJson(snapshot)
            };
            SendPacket(target, packet);
        }

        private static bool SendPacket(CSteamID target, NetPacket packet)
        {
            if (!SteamManager.IsInitialized || !target.IsValid() || packet == null)
            {
                return false;
            }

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
            if (IsHost && lobbyService != null)
            {
                lobbyService.SeatReconnectedInMatch -= OnSeatReconnected;
                lobbyService.SeatDisconnectedInMatch -= OnSeatDisconnected;
            }

            committedQueue.Clear();
            heldHostRequests.Clear();
            presentationLocked = false;
            presentationPlayerId = -1;
            presentationTurnNumber = -1;
            presentationExpectedAckSeats.Clear();
            presentationAckSeats.Clear();
        }
    }
}
