using System;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 负责在游戏启动与编辑器热刷新时把 <see cref="CardPresentationCatalog"/> 的名称与卡面配置
    /// 同步到 <see cref="CardDatabase.Instance"/> 与全局 UI。
    /// </summary>
    public static class CardPresentationRuntime
    {
        private static CardPresentationCatalog cachedCatalog;
        private static bool loadedAttempted;

        public static event Action Changed;

        public static CardPresentationCatalog Catalog
        {
            get
            {
                if (!loadedAttempted)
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
            loadedAttempted = true;
            cachedCatalog = Resources.Load<CardPresentationCatalog>(CardPresentationCatalog.ResourcesPath);
            ApplyCatalog(cachedCatalog, notify);
        }

        public static void ApplyCatalog(CardPresentationCatalog catalog, bool notify = true)
        {
            loadedAttempted = true;
            cachedCatalog = catalog;
            if (catalog != null)
            {
                catalog.RebuildLookups();
                CardDatabase.Instance.ApplyDisplayNameOverrides(catalog.BuildNameOverrideDictionary());
            }
            else
            {
                CardDatabase.Instance.ResetDisplayNames();
            }

            if (notify)
            {
                NotifyChanged();
            }
        }

        public static void NotifyChanged()
        {
            Changed?.Invoke();
        }
    }
}
