using System.Collections.Generic;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.Flow
{
    /// <summary>开局模式：在准备房间门口选择，随后跨场景读取。</summary>
    public enum GameMode
    {
        /// <summary>正常模式：准备房间里凑齐四个座位（1 名真人 + 若干 CPU / 远程玩家）。</summary>
        Normal = 0,

        /// <summary>无 CPU 测试模式：四个座位都由同一个玩家手动操作，用来排查 AI 与验证规则。</summary>
        NoCpuTest = 1
    }

    /// <summary>
    /// 一局的会话上下文：在准备房间门口选择模式后写在这里，选地图页与对局场景依次读取。
    /// 只存"这一局怎么开"，不存任何对局状态（对局状态只在内核里）。
    /// </summary>
    public static class GameSession
    {
        public const string Map1SceneName = "Map1";
        public const string Map2SceneName = "Map2";
        public const string Map2NewSceneName = "map2new";

        /// <summary>主页面场景名（Build Settings 第 0 个）。</summary>
        public const string MenuSceneName = "StartMenu";

        /// <summary>准备房间场景名（Build Settings 里叫 "ready room"）。</summary>
        public const string LobbySceneName = "ready room";

        /// <summary>开场 AVG 剧情过渡场景名（story0 / st0）。</summary>
        public const string AvgStorySceneName = "avg player";

        /// <summary>当前模式，默认正常模式。</summary>
        public static GameMode Mode { get; private set; } = GameMode.Normal;

        /// <summary>是否已经在准备房间门口选择了开局模式。</summary>
        public static bool ModeSelected { get; private set; }

        /// <summary>当前是否处于 Steam 好友联机对局模式。</summary>
        public static bool IsOnlineMatch { get; private set; }

        /// <summary>联机模式对局根种子（全员一致）。</summary>
        public static ulong OnlineMatchSeed { get; private set; }

        /// <summary>联机模式先手座位号（0~3）。</summary>
        public static int OnlineStartingPlayer { get; private set; }

        /// <summary>
        /// 真人席位。正常模式由准备房间决定；
        /// 无 CPU 测试模式返回 -1，表示"轮到谁就是谁，四个座位都手动"。
        /// </summary>
        public static int HumanSeat => Mode == GameMode.NoCpuTest
            ? -1
            : LobbyState.LocalHumanSeat;

        /// <summary>选地图页写入、对局场景读取的棋盘 id。</summary>
        public static string SelectedMapId
        {
            get => MapCatalog.SelectedId;
            set => MapCatalog.SelectedId = value;
        }

        /// <summary>当前选择对应的可加载实体地图场景（若旧场景未纳入构建则自动回退到 map2new）。</summary>
        public static string SelectedMapSceneName => ResolveLoadableMapSceneName(SelectedMapId);

        /// <summary>
        /// 解析指定地图 id 对应的可加载场景名：
        /// 若目标场景未打包进 Build Settings（例如仅打 map2new 时读取旧版 sweet-ring 存档或联机参数），
        /// 自动回退至已打包的 map2new 场景。
        /// </summary>
        public static string ResolveLoadableMapSceneName(string mapId)
        {
            BoardMapInfo map = MapCatalog.Get(mapId) ?? MapCatalog.Selected;
            string preferredScene = map != null ? map.SceneName : Map2NewSceneName;
            if (!string.IsNullOrEmpty(preferredScene) &&
                Application.CanStreamedLevelBeLoaded(preferredScene))
            {
                return preferredScene;
            }

            if (Application.CanStreamedLevelBeLoaded(Map2NewSceneName))
            {
                return Map2NewSceneName;
            }

            if (Application.CanStreamedLevelBeLoaded(Map2SceneName))
            {
                return Map2SceneName;
            }

            return !string.IsNullOrEmpty(preferredScene) ? preferredScene : Map2NewSceneName;
        }

        /// <summary>
        /// 主页面「开始游戏」：先准备全新的大厅会话，再由过渡层加载 ready room。
        /// </summary>
        public static void PrepareLobby()
        {
            GameSaveSystem.ClearPendingLoad();
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = GameMode.Normal;
            ModeSelected = false;
            LobbyState.Reset();
        }

        /// <summary>联机开局前由大厅服务写入统一参数，固定进入 map2new。</summary>
        public static void PrepareOnlineMatch(ulong seed, int startingPlayer, string mapId)
        {
            GameSaveSystem.ClearPendingLoad();
            IsOnlineMatch = true;
            OnlineMatchSeed = seed;
            OnlineStartingPlayer = ((startingPlayer % 4) + 4) % 4;
            Mode = GameMode.Normal;
            ModeSelected = true;
            SelectedMapId = string.IsNullOrEmpty(mapId) ? MapCatalog.SweetRingNewId : mapId;
        }

        /// <summary>离开或取消联机房间时清掉联机会话标记，避免后续单机误落入联机态。</summary>
        public static void ClearOnlineMatchContext()
        {
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
        }

        /// <summary>从存档恢复会话上下文（模式、地图与席位），用于主页面「继续游戏」。</summary>
        public static void RestoreForResume(
            GameMode mode,
            string mapId,
            IReadOnlyList<LobbySeatSaveData> seats)
        {
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = mode;
            ModeSelected = true;
            if (!string.IsNullOrEmpty(mapId) && MapCatalog.Get(mapId) != null)
            {
                SelectedMapId = mapId;
            }

            LobbyState.Reset();
            if (seats != null && seats.Count > 0)
            {
                LobbyState.RestoreSeats(seats);
            }
        }

        /// <summary>
        /// 直接加载准备房间；用于无过渡或过渡失败时的兜底。
        /// </summary>
        public static void EnterLobby()
        {
            PrepareLobby();
            if (Application.CanStreamedLevelBeLoaded(LobbySceneName))
            {
                SceneManager.LoadScene(LobbySceneName);
                return;
            }

            // 实验性 ready room 未纳入 Build Settings 时直接降级到已选棋盘，防止打包版黑屏。
            StartMatch();
        }

        /// <summary>
        /// 直接加载开场 AVG 剧情场景（st0）；用于主菜单点击「开始游戏」无过渡或兜底。
        /// </summary>
        public static void EnterAvgStory()
        {
            PrepareLobby();
            SceneManager.LoadScene(AvgStorySceneName);
        }

        /// <summary>在准备房间门口选择模式，不切换场景。</summary>
        public static void SelectMode(GameMode mode)
        {
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = mode;
            ModeSelected = true;
            if (mode == GameMode.Normal)
            {
                LobbyState.Reset();
            }
        }

        /// <summary>
        /// 兼容旧的“先选模式再进房间”入口。
        /// </summary>
        public static void ChooseMode(GameMode mode)
        {
            SelectMode(mode);
            if (Application.CanStreamedLevelBeLoaded(LobbySceneName))
            {
                SceneManager.LoadScene(LobbySceneName);
                return;
            }

            StartMatch();
        }

        /// <summary>选地图页点「开始对局」：用当前选中的棋盘直接加载对应对局场景。</summary>
        public static void StartMatch()
        {
            if (SceneTransitionOverlay.IsActive)
            {
                return;
            }

            string targetScene = SelectedMapSceneName;
            if (!SceneTransitionOverlay.Play(targetScene, null))
            {
                SceneManager.LoadScene(targetScene);
            }
        }

        /// <summary>局内暂停菜单的「回主页面」：清掉本局模式，回到主页面。</summary>
        public static void BackToMenu()
        {
            GameSaveSystem.ClearPendingLoad();
            ProjectArtOfAll.Net.SteamLobbyService.LeaveActiveLobbyIfAny();
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = GameMode.Normal;
            ModeSelected = false;
            LobbyState.Reset();
            MapCatalog.Reset();
            SceneManager.LoadScene(MenuSceneName);
        }

        /// <summary>模式的中文名，HUD 与日志共用。</summary>
        public static string ModeLabel(GameMode mode)
        {
            return mode == GameMode.NoCpuTest ? "无CPU测试模式" : "正常模式";
        }

        public static string CurrentModeLabel => ModeLabel(Mode);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = GameMode.Normal;
            ModeSelected = false;
        }

        /// <summary>编辑器里直接开对局场景时也能有确定行为：默认正常模式。</summary>
        public static void Reset()
        {
            GameSaveSystem.ClearPendingLoad();
            IsOnlineMatch = false;
            OnlineMatchSeed = 0;
            OnlineStartingPlayer = 0;
            Mode = GameMode.Normal;
            ModeSelected = false;
            LobbyState.Reset();
            MapCatalog.Reset();
        }
    }
}
