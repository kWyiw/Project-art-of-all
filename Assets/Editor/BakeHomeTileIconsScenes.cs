using System;
using System.Collections.Generic;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Creates persistent tile icon materials and bakes Home (1P-4P), Shop, Warp, Reward, Event, and Monster icons into Map1 and Map2.
    /// </summary>
    public static class BakeHomeTileIconsScenes
    {
        private const string Map1Path = "Assets/Scenes/Map1.unity";
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string MaterialsFolder = "Assets/Materials";
        private const string ResourcesPrefix = "Assets/Resources/";
        private const int ExpectedHomeCount = 4;

        [MenuItem("Tools/Project Art of All/Bake Tile Icons Into Maps")]
        public static void BakeFromMenu()
        {
            BakeAll();
        }

        public static void BakeFromCommandLine()
        {
            BakeAll();
        }

        public static void BakeAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before baking tile icons into scenes.");
            }

            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                throw new InvalidOperationException(
                    "Close Prefab Mode before baking tile icons into scenes.");
            }

            if (!EditorSceneManager.SaveOpenScenes())
            {
                throw new InvalidOperationException(
                    "Save or close modified scenes before baking tile icons.");
            }

            Dictionary<string, Material> materials = new Dictionary<string, Material>();
            AssetDatabase.SaveAssets();

            Scene previousScene = SceneManager.GetActiveScene();
            int totalBaked = 0;
            try
            {
                if (System.IO.File.Exists(Map1Path))
                {
                    totalBaked += BakeScene(Map1Path, materials);
                }

                totalBaked += BakeScene(Map2Path, materials);
            }
            finally
            {
                if (previousScene.IsValid() &&
                    previousScene.isLoaded &&
                    SceneManager.GetActiveScene() != previousScene)
                {
                    SceneManager.SetActiveScene(previousScene);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log(string.Format(
                "[Board] Baked {0} tile icons into Map1 and Map2.",
                totalBaked));
        }

        public static int BakeController(BoardGameplayController controller)
        {
            if (controller == null)
            {
                return 0;
            }

            Dictionary<string, Material> materials = new Dictionary<string, Material>();
            BakeSummary summary = BakeControllerInternal(controller, materials);
            return summary.TotalCount;
        }

        private static int BakeScene(
            string scenePath,
            Dictionary<string, Material> materials)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    scenePath,
                    OpenSceneMode.Additive);
            }
            else if (scene.isDirty)
            {
                throw new InvalidOperationException(
                    "Save or close the modified scene before baking it: " + scenePath);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int index = 0; index < roots.Length; index++)
                {
                    controller = roots[index]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "BoardGameplayController not found in scene: " + scenePath);
                }

                BakeSummary summary = BakeControllerInternal(controller, materials);
                if (summary.HomeCount != ExpectedHomeCount ||
                    summary.ShopCount <= 0 ||
                    summary.WarpCount <= 0 ||
                    summary.RewardCount <= 0 ||
                    summary.EventCount <= 0 ||
                    summary.MonsterCount <= 0)
                {
                    throw new InvalidOperationException(string.Format(
                        "Unexpected baked tile icon counts in {0}: Home={1}, Shop={2}, Warp={3}, Reward={4}, Event={5}, Monster={6}.",
                        scenePath,
                        summary.HomeCount,
                        summary.ShopCount,
                        summary.WarpCount,
                        summary.RewardCount,
                        summary.EventCount,
                        summary.MonsterCount));
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save baked scene: " + scenePath);
                }

                return summary.TotalCount;
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static BakeSummary BakeControllerInternal(
            BoardGameplayController controller,
            Dictionary<string, Material> materials)
        {
            int homeCount = 0;
            int shopCount = 0;
            int warpCount = 0;
            int rewardCount = 0;
            int eventCount = 0;
            int monsterCount = 0;
            BoardTileView[] tiles =
                controller.GetComponentsInChildren<BoardTileView>(true);
            for (int index = 0; index < tiles.Length; index++)
            {
                BoardTileView tile = tiles[index];
                if (!BoardTileIconVisual.TryGetIconSpec(
                        tile,
                        out string materialName,
                        out string resourcePath,
                        out float scaleRatio))
                {
                    continue;
                }

                Material material = EnsurePersistentMaterial(
                    materials,
                    materialName,
                    resourcePath);
                BoardTileIconVisual.ApplyTileIcon(tile, material, scaleRatio);
                EditorUtility.SetDirty(tile.gameObject);

                switch (tile.TileType)
                {
                    case TileType.Home:
                        homeCount++;
                        break;
                    case TileType.Shop:
                        shopCount++;
                        break;
                    case TileType.Warp:
                        warpCount++;
                        break;
                    case TileType.Reward:
                        rewardCount++;
                        break;
                    case TileType.Event:
                        eventCount++;
                        break;
                    case TileType.Monster:
                    case TileType.Boss:
                        monsterCount++;
                        break;
                }
            }

            return new BakeSummary(
                homeCount,
                shopCount,
                warpCount,
                rewardCount,
                eventCount,
                monsterCount);
        }

        private static Material EnsurePersistentMaterial(
            Dictionary<string, Material> cache,
            string materialName,
            string resourcePath)
        {
            if (cache.TryGetValue(materialName, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader standardShader = Shader.Find("Standard");
            if (standardShader == null)
            {
                throw new InvalidOperationException("Standard shader not found.");
            }

            string texturePath = string.Format("{0}{1}.png", ResourcesPrefix, resourcePath);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null)
            {
                throw new InvalidOperationException(
                    "Tile icon texture is missing: " + texturePath);
            }

            string materialPath = string.Format("{0}/{1}.mat", MaterialsFolder, materialName);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(standardShader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else if (material.shader != standardShader)
            {
                material.shader = standardShader;
            }

            BoardTileIconVisual.ConfigureCutoutMaterial(material, texture);
            EditorUtility.SetDirty(material);
            cache[materialName] = material;
            return material;
        }

        private readonly struct BakeSummary
        {
            public BakeSummary(
                int homeCount,
                int shopCount,
                int warpCount,
                int rewardCount,
                int eventCount,
                int monsterCount)
            {
                HomeCount = homeCount;
                ShopCount = shopCount;
                WarpCount = warpCount;
                RewardCount = rewardCount;
                EventCount = eventCount;
                MonsterCount = monsterCount;
            }

            public int HomeCount { get; }

            public int ShopCount { get; }

            public int WarpCount { get; }

            public int RewardCount { get; }

            public int EventCount { get; }

            public int MonsterCount { get; }

            public int TotalCount =>
                HomeCount + ShopCount + WarpCount + RewardCount + EventCount + MonsterCount;
        }
    }
}
