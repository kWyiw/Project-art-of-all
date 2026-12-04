using System;
using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 负责在游戏启动与编辑器修改时，把 <see cref="EventTextCatalog"/> 的事件文本覆写同步到 <see cref="MatchEventCatalog"/>。
    /// </summary>
    public static class EventTextRuntime
    {
        private static EventTextCatalog cachedCatalog;
        private static bool loadAttempted;

        public static event Action Changed;

        public static EventTextCatalog Catalog
        {
            get
            {
                if (!loadAttempted)
                {
                    ReloadAndApply(notify: false);
                }

                return cachedCatalog;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeBeforeSceneLoad()
        {
            ReloadAndApply(notify: false);
        }

        public static void ReloadAndApply(bool notify = true)
        {
            loadAttempted = true;
            cachedCatalog = Resources.Load<EventTextCatalog>(EventTextCatalog.ResourcesPath);
            ApplyCatalog(cachedCatalog, notify);
        }

        public static void ApplyCatalog(EventTextCatalog catalog, bool notify = true)
        {
            loadAttempted = true;
            cachedCatalog = catalog;
            if (catalog != null)
            {
                catalog.RebuildLookup();
                MatchEventCatalog.ApplyTextOverrides(catalog.BuildOverrideDictionary());
            }
            else
            {
                MatchEventCatalog.ResetTexts();
            }

            if (notify)
            {
                Changed?.Invoke();
            }
        }
    }
}
