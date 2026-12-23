using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectArtOfAll.Flow
{
    public enum BoardMapKind
    {
        /// <summary>The original 68-tile board baked into the match scene.</summary>
        Classic = 0,

        /// <summary>map2 board: a diamond ring with a small loop on every side, 36 tiles.</summary>
        SweetRing = 1,

        /// <summary>Additional data-driven / custom baked boards added in future updates.</summary>
        Custom = 2
    }

    /// <summary>One selectable board. Maps are data, so adding a board never touches the kernel.</summary>
    public sealed class BoardMapInfo
    {
        public BoardMapInfo(
            string id,
            string sceneName,
            string displayName,
            string subtitle,
            string description,
            BoardMapKind kind,
            int tileCount,
            bool useCenterVisuals = false,
            bool playOpeningAnimation = false)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            SceneName = sceneName ?? throw new ArgumentNullException(nameof(sceneName));
            DisplayName = displayName ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            Description = description ?? string.Empty;
            Kind = kind;
            TileCount = tileCount;
            UseCenterVisuals = useCenterVisuals;
            PlayOpeningAnimation = playOpeningAnimation;
        }

        public string Id { get; }

        /// <summary>场景名。每张地图的实体内容只保留在自己的场景里。</summary>
        public string SceneName { get; }

        public string DisplayName { get; }

        public string Subtitle { get; }

        public string Description { get; }

        public BoardMapKind Kind { get; }

        public int TileCount { get; }

        /// <summary>是否在开局时生成/刷新棋盘中心圆盘与外围边框。</summary>
        public bool UseCenterVisuals { get; }

        /// <summary>是否在进场时播放棋盘升起与立绘落位开场演出。</summary>
        public bool PlayOpeningAnimation { get; }

        /// <summary>True when the board's topology also needs its code-side definition.</summary>
        public bool IsGenerated => Kind != BoardMapKind.Classic;
    }

    /// <summary>The board list shown by the map-select page, plus the current choice.</summary>
    public static class MapCatalog
    {
        public const string ClassicId = "classic";
        public const string SweetRingId = "sweet-ring";
        public const string SweetRingNewId = "sweet-ring-new";

        private static readonly List<BoardMapInfo> Maps = new List<BoardMapInfo>
        {
            new BoardMapInfo(
                SweetRingId,
                "Map2",
                "map2",
                "手绘方格环带 · 36 格",
                "照着草图逐格复刻：11 × 9 的方格上摆出一圈环带，四个角各有一个家，左右两条侧环由三格拐角接回主环，紫色传送门随机互传。",
                BoardMapKind.SweetRing,
                36,
                useCenterVisuals: true,
                playOpeningAnimation: true),
            new BoardMapInfo(
                SweetRingNewId,
                "map2new",
                "map2 · 展台新版",
                "极简美术馆展台 · 36 格",
                "map2的极简美术馆展台视觉升级版：包含精密表盘白环、下沉建筑阶梯、展厅分缝外坪与动态光效。",
                BoardMapKind.SweetRing,
                36,
                useCenterVisuals: true,
                playOpeningAnimation: true)
        };

        private static string selectedId = SweetRingNewId;

        public static IReadOnlyList<BoardMapInfo> All => Maps;

        /// <summary>Registers a new map entry (or replaces an existing entry with the same id).</summary>
        public static void Register(BoardMapInfo map)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            for (int index = 0; index < Maps.Count; index++)
            {
                if (string.Equals(Maps[index].Id, map.Id, StringComparison.Ordinal))
                {
                    Maps[index] = map;
                    return;
                }
            }

            Maps.Add(map);
        }

        /// <summary>Id of the board the next match uses. Unknown ids fall back to the default board.</summary>
        public static string SelectedId
        {
            get => selectedId;
            set => selectedId = Get(value) != null ? value : DefaultMapId;
        }

        public static string DefaultMapId =>
            Get(SweetRingNewId) != null ? SweetRingNewId : Maps[0].Id;

        public static BoardMapInfo Selected => Get(selectedId) ?? Get(SweetRingNewId) ?? Maps[0];

        public static BoardMapInfo Get(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int index = 0; index < Maps.Count; index++)
            {
                if (string.Equals(Maps[index].Id, id, StringComparison.Ordinal))
                {
                    return Maps[index];
                }
            }

            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            selectedId = SweetRingNewId;
        }

        public static void Reset()
        {
            selectedId = SweetRingNewId;
        }
    }
}
