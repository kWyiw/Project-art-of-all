using System;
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

                initialized = SteamAPI.Init();
                if (!initialized)
                {
                    if (!HasSteamAppIdContext())
                    {
                        lastInitFailureReason = "未检测到 steam_appid.txt（请确认程序根目录存在内容为 480 的 steam_appid.txt）。";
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

        private static bool HasSteamAppIdContext()
        {
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("SteamAppId")))
            {
                return true;
            }

            try
            {
                if (File.Exists("steam_appid.txt"))
                {
                    return true;
                }

                string baseDirPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "steam_appid.txt");
                return File.Exists(baseDirPath);
            }
            catch
            {
                return false;
            }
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
