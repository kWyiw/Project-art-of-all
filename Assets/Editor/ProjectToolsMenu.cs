using ProjectArtOfAll.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 统一的 Unity 编辑器 Tools 菜单入口。
    /// 将原先分散在 39 个脚本中的 60 个零碎菜单精简合并为常用的一键工作流。
    /// </summary>
    public static class ProjectToolsMenu
    {
        // ── 烘焙工作流 ───────────────────────────────────────────────

        [MenuItem("Tools/Project Art of All/烘焙/一键烘焙全部 UI (主菜单 + 局内 HUD)", false, 100)]
        public static void RebakeAllUi()
        {
            BakeStartMenuUI.RebakeBatch();
            BakeGameplayUI.RebakeAll();
            Debug.Log("[Tools] 已完成全部 UI（主菜单 + 局内 HUD）烘焙。");
        }

        [MenuItem("Tools/Project Art of All/烘焙/一键烘焙 Map2 地图元素 (圆盘 + 图标 + 立牌 + 镜头)", false, 101)]
        public static void BakeMap2All()
        {
            BoardCenterDiscBaker.ApplyFromMenu();
            BakeHomeTileIconsScenes.BakeFromMenu();
            BakeMap2Standees.BakeFromMenu();
            MapDimensionSceneBuilder.ReframeMapCameras();
            Debug.Log("[Tools] 已完成 Map2 中心圆盘、地块图标、角色立牌与镜头烘焙。");
        }

        [MenuItem("Tools/Project Art of All/烘焙/一键烘焙 AVG 过渡场景与覆层", false, 102)]
        public static void BakeAvgAll()
        {
            BakeStoryTransitionScene.BakeFromMenu();
            BakeStoryTransitionScene.CreateOverlayPrefabFromMenu();
            BakeStoryTransitionScene.AddOverlayToMap2FromMenu();
            Debug.Log("[Tools] 已完成 AVG 过渡场景与覆层预制体烘焙。");
        }

        [MenuItem("Tools/Project Art of All/烘焙/重建全部角色立牌资源 (小红帽 + 宇航员 + Jackdwh)", false, 103)]
        public static void RebuildAllStandeeAssets()
        {
            CreateRedHoodStandeeAssets.BuildFromMenu();
            CreateAstronautGirlStandeeAssets.BuildAndBakeFromMenu();
            CreateJackdwhStandeeAssets.RebuildPrefab();
            Debug.Log("[Tools] 已完成全部角色立牌资源重建。");
        }

        // ── 视觉与 URP 外观 ──────────────────────────────────────────

        [MenuItem("Tools/Project Art of All/视觉/打开 Map2New 切换面板（黑雾 / 草地 / 光影）", false, 194)]
        public static void OpenMap2NewSwitcherWindow()
        {
            Map2NewPitModeWindow.OpenWindow();
        }

        [MenuItem("Tools/Project Art of All/视觉/圆环内腔切换：终末地草地（法线地皮 + 3D草叶）", false, 195)]
        public static void SwitchMap2NewPitToMeadowGrass()
        {
            Map2NewPitModeSwitcher.SwitchToMeadowGrass();
        }

        [MenuItem("Tools/Project Art of All/视觉/圆环内腔切换：黑雾深渊", false, 196)]
        public static void SwitchMap2NewPitToBlackMist()
        {
            Map2NewPitModeSwitcher.SwitchToBlackMist();
        }

        [MenuItem("Tools/Project Art of All/视觉/棋盘地台切换：方案A（终末地白石战术）", false, 197)]
        public static void ApplyMap2NewTacticalBoardA()
        {
            ApplyMap2TacticalBoardStyle.ApplyFromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/棋盘地台切换：方案B（美术馆黑曜石精密）", false, 198)]
        public static void ApplyMap2NewTacticalBoardB()
        {
            ApplyMap2TacticalBoardStyle.ApplySchemeBFromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/棋盘地台切换：恢复原版彩色方块", false, 199)]
        public static void RestoreMap2NewLegacyBoard()
        {
            ApplyMap2TacticalBoardStyle.RestoreLegacyCandyTilesFromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/应用 Map2New 终末地光影（方案A：谷地雪原晴朗日光）", false, 200)]
        public static void ApplyMap2NewEndfieldPlanA()
        {
            ApplyMap2EndfieldDaylight.ApplyFromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/应用 Map2New 美术馆展台与特效", false, 201)]
        public static void ApplyMap2NewGalleryStage()
        {
            ApplyMap2GalleryOuterStage.ApplyMap2NewFromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/恢复 Map2 为原始外观", false, 202)]
        public static void RestoreMap2Original()
        {
            ApplyMap2GalleryOuterStage.RestoreMap2FromMenu();
        }

        [MenuItem("Tools/Project Art of All/视觉/应用亚克力立牌材质与光照", false, 203)]
        public static void ApplyAcrylicAndLighting()
        {
            UrpLookDevRunner.ApplyLookDev();
        }

        // ── 校验与打包 ───────────────────────────────────────────────

        [MenuItem("Tools/Project Art of All/构建与校验/一键校验全部场景与 UI", false, 300)]
        public static void ValidateAllScenesAndUi()
        {
            BakeStartMenuUI.ValidateBatch();
            BakeGameplayUI.ValidateAll();
            MapDimensionSceneBuilder.ValidateAll();
            Debug.Log("[Tools] 已完成主菜单 UI、局内 UI 与地图场景校验。");
        }

        [MenuItem("Tools/Project Art of All/构建与校验/构建 macOS 客户端", false, 301)]
        public static void BuildMacOsPlayer()
        {
            BuildMacPlayer.BuildFromMenu();
        }

        // ── 存档调试与排查 ───────────────────────────────────────────

        [MenuItem("Tools/Project Art of All/存档/打开 Editor 存档目录 (save/)", false, 400)]
        public static void OpenEditorSaveDirectory()
        {
            SaveFileEditorTools.OpenEditorSaveDirectory();
        }

        [MenuItem("Tools/Project Art of All/存档/打开打包版存档目录 (persistentDataPath/save)", false, 401)]
        public static void OpenReleaseSaveDirectory()
        {
            SaveFileEditorTools.OpenReleaseSaveDirectory();
        }

        [MenuItem("Tools/Project Art of All/存档/校验当前 Editor 存档 (save.json)", false, 402)]
        public static void ValidateEditorSave()
        {
            SaveFileEditorTools.ValidateEditorSave();
        }

        [MenuItem("Tools/Project Art of All/存档/解密并校验打包版存档 (.dat -> JSON)", false, 403)]
        public static void DecryptAndInspectReleaseSave()
        {
            SaveFileEditorTools.DecryptAndInspectReleaseSave();
        }
    }
}
