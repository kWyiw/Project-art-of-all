using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Steamworks;
using UnityEngine;

namespace ProjectArtOfAll.Net
{
    /// <summary>
    /// 全局 Steamworks 生命周期单例：负责初始化、回调泵以及 P2P 会话鉴权。
    /// 未启动 Steam 客户端时安全降级，不影响单机模式运行。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamManager : MonoBehaviour
    {
        private const string SteamAppIdFileName = "steam_appid.txt";
        private const string SteamAppIdEnvVar = "SteamAppId";
        private const string SteamGameIdEnvVar = "SteamGameId";

        private static SteamManager instance;
        private static bool initialized;
        private static string lastInitFailureReason = string.Empty;

        private Callback<SteamNetworkingMessagesSessionRequest_t> sessionRequestCallback;

        public static SteamManager Instance => instance;
        public static bool IsInitialized => initialized;
        public static string LastInitFailureReason => lastInitFailureReason;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            initialized = false;
            lastInitFailureReason = string.Empty;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInitialized();
            SteamLobbyService.EnsureInstance();
        }

        public static bool EnsureInitialized()
        {
            if (initialized)
            {
                return true;
            }

            if (instance != null)
            {
                instance.TryInitializeSteam();
                return initialized;
            }

            GameObject go = new GameObject("SteamManager");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SteamManager>();
            return initialized;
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
            TryInitializeSteam();
        }

        private void TryInitializeSteam()
        {
            if (initialized)
            {
                return;
            }

            try
            {
                if (!Packsize.Test())
                {
                    lastInitFailureReason = "Steamworks.NET Packsize 校验失败，请检查目标平台是否为 64 位。";
                    Debug.LogWarning("[Steam] Packsize test failed; Steam features disabled.");
                    return;
                }

                if (!DllCheck.Test())
                {
                    lastInitFailureReason = "未正确加载原生 steam_api64.dll，无法连接 Steam。";
                    Debug.LogWarning("[Steam] DllCheck failed; Steam features disabled.");
                    return;
                }

                bool hasAppIdContext = TryEnsureSteamAppIdEnvironment();
                initialized = SteamAPI.Init();
                if (!initialized)
                {
                    if (!hasAppIdContext)
                    {
                        lastInitFailureReason = BuildMissingAppIdMessage();
                        Debug.LogWarning("[Steam] SteamAPI.Init() returned false and steam_appid.txt was not found.");
                    }
                    else
                    {
                        lastInitFailureReason = "未检测到 Steam 客户端，无法连接联机服务（请先启动并登录 Steam 后重试）。";
                        Debug.LogWarning("[Steam] SteamAPI.Init() returned false (Steam client not running or different privilege level?). Running in offline fallback.");
                    }

                    return;
                }

                lastInitFailureReason = string.Empty;
                if (sessionRequestCallback == null)
                {
                    sessionRequestCallback = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
                }

                Debug.Log("[Steam] Initialized successfully. User=" + SteamUser.GetSteamID().m_SteamID);
            }
            catch (Exception ex)
            {
                initialized = false;
                lastInitFailureReason = "Steam 初始化异常：" + ex.Message;
                Debug.LogWarning("[Steam] Initialization failed; falling back to offline mode: " + ex.Message);
            }
        }

        private static bool TryEnsureSteamAppIdEnvironment()
        {
            if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable(SteamAppIdEnvVar)))
            {
                return true;
            }

            List<string> candidates = CollectSteamAppIdCandidatePaths();
            for (int index = 0; index < candidates.Count; index++)
            {
                string candidatePath = candidates[index];
                if (TryReadValidAppId(candidatePath, out string appId))
                {
                    System.Environment.SetEnvironmentVariable(SteamAppIdEnvVar, appId);
                    if (string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable(SteamGameIdEnvVar)))
                    {
                        System.Environment.SetEnvironmentVariable(SteamGameIdEnvVar, appId);
                    }

                    Debug.Log("[Steam] Loaded SteamAppId=" + appId + " from " + candidatePath);
                    return true;
                }
            }

            return false;
        }

        private static List<string> CollectSteamAppIdCandidatePaths()
        {
            List<string> candidates = new List<string>(5);
            string dataPath = Application.dataPath;

#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(dataPath))
            {
                AddDistinctCandidatePath(
                    candidates,
                    Path.GetFullPath(Path.Combine(dataPath, "..", SteamAppIdFileName)));
            }
#else
            // 优先从游戏数据目录（Windows/Linux 为 *_Data/，macOS 为 .app/Contents/）读取 steam_appid.txt。
            if (!string.IsNullOrEmpty(dataPath))
            {
                AddDistinctCandidatePath(candidates, Path.Combine(dataPath, SteamAppIdFileName));

                // 兼容旧版或手动放置在构建根目录的 steam_appid.txt。
                DirectoryInfo parent = Directory.GetParent(dataPath);
                if (parent != null)
                {
                    AddDistinctCandidatePath(candidates, Path.Combine(parent.FullName, SteamAppIdFileName));
#if UNITY_STANDALONE_OSX
                    if (parent.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && parent.Parent != null)
                    {
                        AddDistinctCandidatePath(candidates, Path.Combine(parent.Parent.FullName, SteamAppIdFileName));
                    }
#endif
                }
            }
#endif

            if (!string.IsNullOrEmpty(AppDomain.CurrentDomain.BaseDirectory))
            {
                AddDistinctCandidatePath(
                    candidates,
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SteamAppIdFileName));
            }

            AddDistinctCandidatePath(candidates, SteamAppIdFileName);
            return candidates;
        }

        private static void AddDistinctCandidatePath(List<string> candidates, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            for (int index = 0; index < candidates.Count; index++)
            {
                if (string.Equals(candidates[index], path, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            candidates.Add(path);
        }

        private static bool TryReadValidAppId(string path, out string appId)
        {
            appId = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    return false;
                }

                string raw = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return false;
                }

                string trimmed = raw.Trim('\uFEFF', ' ', '\t', '\r', '\n');
                if (!uint.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsed) ||
                    parsed == 0)
                {
                    return false;
                }

                appId = parsed.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string BuildMissingAppIdMessage()
        {
#if UNITY_EDITOR
            return "未检测到 steam_appid.txt（请确认项目根目录存在内容为 480 的 steam_appid.txt）。";
#else
            return "未检测到 steam_appid.txt（请确认游戏数据目录（*_Data）下存在内容为 480 的 steam_appid.txt）。";
#endif
        }

        private void Update()
        {
            if (!initialized)
            {
                return;
            }

            SteamAPI.RunCallbacks();
        }

        private void OnDestroy()
        {
            if (instance != this)
            {
                return;
            }

            sessionRequestCallback?.Dispose();
            sessionRequestCallback = null;
            ShutdownSteam();
            instance = null;
        }

        private void OnApplicationQuit()
        {
            ShutdownSteam();
        }

        private static void ShutdownSteam()
        {
            if (!initialized)
            {
                return;
            }

            initialized = false;
            try
            {
                SteamAPI.Shutdown();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Steam] Shutdown warning: " + ex.Message);
            }
        }

        private static void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t request)
        {
            CSteamID sender = request.m_identityRemote.GetSteamID();
            if (!sender.IsValid())
            {
                return;
            }

            SteamLobbyService lobby = SteamLobbyService.InstanceOrNull;
            if (lobby != null && lobby.IsMemberInCurrentLobby(sender))
            {
                SteamNetworkingMessages.AcceptSessionWithUser(ref request.m_identityRemote);
                Debug.Log("[SteamNet] Accepted P2P session from " + sender.m_SteamID);
            }
            else
            {
                Debug.LogWarning("[SteamNet] Rejected P2P session from non-lobby member " + sender.m_SteamID);
            }
        }
    }
}
