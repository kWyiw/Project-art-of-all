using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectArtOfAll.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Adds and validates the neutral centre plate in both gameplay map scenes.
    /// </summary>
    public static class BoardCenterDiscBaker
    {
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string ResultPath = "_tmp/map-center-disc.result.txt";
        private const string Map2PreviewPath = "_tmp/map2-center-disc.png";

        [MenuItem("Tools/Project Art of All/Apply Map2 Center Disc")]
        public static void ApplyFromMenu()
        {
            ApplyMap2FromCommandLine();
        }

        public static void ApplyFromCommandLine()
        {
            ApplyMap2FromCommandLine();
        }

        public static void ApplyMap2FromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before baking the Map2 centre disc.");
            }

            List<DiscResult> results = new List<DiscResult>
            {
                ApplyToScene(Map2Path)
            };
            WriteResult(results);
        }

        [MenuItem("Tools/Project Art of All/Stretch Map2 Tiles To Center Disc")]
        public static void StretchMap2TilesFromMenu()
        {
            StretchMap2TilesFromCommandLine();
        }

        public static void StretchMap2TilesFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before stretching the Map2 tiles.");
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    Map2Path,
                    OpenSceneMode.Additive);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    controller = roots[rootIndex]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "Map2 board controller is missing.");
                }

                Transform disc = controller.transform.Find(BoardCenterDisc.ObjectName);
                Renderer discRenderer = disc != null
                    ? disc.GetComponent<Renderer>()
                    : null;
                if (discRenderer == null)
                {
                    throw new InvalidOperationException(
                        "Map2 centre disc is missing.");
                }

                float targetHeight = discRenderer.bounds.size.y;
                BoardTileView[] tiles =
                    controller.GetComponentsInChildren<BoardTileView>(true);
                for (int index = 0; index < tiles.Length; index++)
                {
                    BoardTileView tile = tiles[index];
                    Vector3 scale = tile.transform.localScale;
                    float parentScaleY = tile.transform.parent != null
                        ? Mathf.Abs(tile.transform.parent.lossyScale.y)
                        : 1f;
                    scale.y = targetHeight / Mathf.Max(0.0001f, parentScaleY);
                    tile.transform.localScale = scale;
                    Vector3 position = tile.transform.position;
                    position.y = discRenderer.bounds.center.y;
                    tile.transform.position = position;
                }

                BoardPlayerToken[] tokens =
                    controller.GetComponentsInChildren<BoardPlayerToken>(true);
                for (int tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
                {
                    BoardPlayerToken token = tokens[tokenIndex];
                    BoardTileView tile = null;
                    for (int tileIndex = 0; tileIndex < tiles.Length; tileIndex++)
                    {
                        if (tiles[tileIndex].Row == token.CurrentRow &&
                            tiles[tileIndex].Column == token.CurrentColumn)
                        {
                            tile = tiles[tileIndex];
                            break;
                        }
                    }

                    if (tile == null)
                    {
                        continue;
                    }

                    Vector3 position = token.transform.position;
                    position.y = tile.transform.position.y +
                                 targetHeight * 0.5f +
                                 token.transform.lossyScale.y * 0.5f +
                                 0.01f;
                    token.transform.position = position;
                }

                for (int index = 0; index < tiles.Length; index++)
                {
                    Renderer tileRenderer =
                        tiles[index].GetComponent<Renderer>();
                    if (Mathf.Abs(tiles[index].transform.lossyScale.y -
                                  targetHeight) > 0.001f ||
                        tileRenderer == null ||
                        Mathf.Abs(tileRenderer.bounds.max.y -
                                  discRenderer.bounds.max.y) > 0.001f)
                    {
                        throw new InvalidOperationException(
                            "A Map2 tile top did not align with the centre disc.");
                    }
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save the stretched Map2 tiles.");
                }

                string result = string.Format(
                    "PASS\nAssets/Scenes/Map2.unity: tiles={0}, height={1:F3}, top={2:F3}",
                    tiles.Length,
                    targetHeight,
                    discRenderer.bounds.max.y);
                File.WriteAllText(
                    "_tmp/map2-tile-stretch.result.txt",
                    result);
                Debug.Log("[MapArt] " +
                          result.Replace(System.Environment.NewLine, " | "));
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Extend Map2 Tile Pillars Down 3x")]
        public static void ExtendMap2TilePillarsDownFromMenu()
        {
            ExtendMap2TilePillarsDownFromCommandLine();
        }

        public static void ExtendMap2TilePillarsDownFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before extending the Map2 tile pillars.");
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    Map2Path,
                    OpenSceneMode.Additive);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    controller = roots[rootIndex]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "Map2 board controller is missing.");
                }

                BoardTileView[] tiles =
                    controller.GetComponentsInChildren<BoardTileView>(true);
                for (int index = 0; index < tiles.Length; index++)
                {
                    BoardTileView tile = tiles[index];
                    Renderer renderer = tile.GetComponent<Renderer>();
                    float currentHeight = tile.transform.lossyScale.y;
                    float top = renderer != null
                        ? renderer.bounds.max.y
                        : tile.transform.position.y + currentHeight * 0.5f;
                    float targetHeight = currentHeight * 3f;
                    Vector3 scale = tile.transform.localScale;
                    float parentScaleY = tile.transform.parent != null
                        ? Mathf.Abs(tile.transform.parent.lossyScale.y)
                        : 1f;
                    scale.y = targetHeight /
                              Mathf.Max(0.0001f, parentScaleY);
                    tile.transform.localScale = scale;
                    Vector3 position = tile.transform.position;
                    position.y = top - targetHeight * 0.5f;
                    tile.transform.position = position;
                }

                BoardPlayerToken[] tokens =
                    controller.GetComponentsInChildren<BoardPlayerToken>(true);
                for (int tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
                {
                    BoardPlayerToken token = tokens[tokenIndex];
                    BoardTileView tile = null;
                    for (int tileIndex = 0; tileIndex < tiles.Length; tileIndex++)
                    {
                        if (tiles[tileIndex].Row == token.CurrentRow &&
                            tiles[tileIndex].Column == token.CurrentColumn)
                        {
                            tile = tiles[tileIndex];
                            break;
                        }
                    }

                    if (tile == null)
                    {
                        continue;
                    }

                    Vector3 position = token.transform.position;
                    position.y = tile.transform.position.y +
                                 tile.transform.lossyScale.y * 0.5f +
                                 token.transform.lossyScale.y * 0.5f +
                                 0.01f;
                    token.transform.position = position;
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save the extended Map2 tile pillars.");
                }

                string result = string.Format(
                    "PASS\nAssets/Scenes/Map2.unity: tiles={0}, height={1:F3}",
                    tiles.Length,
                    tiles[0].transform.lossyScale.y);
                File.WriteAllText(
                    "_tmp/map2-tile-extension.result.txt",
                    result);
                Debug.Log("[MapArt] " +
                          result.Replace(System.Environment.NewLine, " | "));
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Create Map2 Center Ring")]
        public static void CreateMap2CenterRingFromMenu()
        {
            CreateMap2CenterRingFromCommandLine();
        }

        public static void CreateMap2CenterRingFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before creating the Map2 centre ring.");
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    Map2Path,
                    OpenSceneMode.Additive);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    controller = roots[rootIndex]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "Map2 board controller is missing.");
                }

                Transform ring = controller.transform.Find(
                    BoardCenterRing.ObjectName);
                bool created = ring == null;
                if (created)
                {
                    ring = new GameObject(BoardCenterRing.ObjectName).transform;
                    ring.SetParent(controller.transform, false);
                    ring.gameObject.AddComponent<BoardCenterRing>();
                }

                BoardCenterRing centerRing =
                    ring.GetComponent<BoardCenterRing>();
                if (centerRing == null)
                {
                    centerRing = ring.gameObject.AddComponent<BoardCenterRing>();
                }

                Material material = Resources.Load<Material>(
                    BoardCenterRing.MaterialResourcePath);
                if (created)
                {
                    centerRing.Configure(
                        newInnerDiameter: 6.5f,
                        newOuterDiameter: 8.9f,
                        newHeight: 0.24f,
                        material: material);
                }
                else
                {
                    centerRing.Rebuild();
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save the Map2 centre ring.");
                }

                string result = string.Format(
                    "PASS\nAssets/Scenes/Map2.unity: ring inner={0:F2}, outer={1:F2}, height={2:F2}",
                    centerRing.InnerDiameter,
                    centerRing.OuterDiameter,
                    centerRing.Height);
                File.WriteAllText(
                    "_tmp/map2-center-ring.result.txt",
                    result);
                Debug.Log("[MapArt] " +
                          result.Replace(System.Environment.NewLine, " | "));
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Create Map2 Center Shadow Mask")]
        public static void CreateMap2CenterShadowFromMenu()
        {
            CreateMap2CenterShadowFromCommandLine();
        }

        public static void CreateMap2CenterShadowFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before creating the Map2 centre shadow.");
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    Map2Path,
                    OpenSceneMode.Additive);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    controller = roots[rootIndex]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "Map2 board controller is missing.");
                }

                Transform ring = controller.transform.Find(
                    BoardCenterRing.ObjectName);
                BoardCenterRing centerRing = ring != null
                    ? ring.GetComponent<BoardCenterRing>()
                    : null;
                if (centerRing == null)
                {
                    throw new InvalidOperationException(
                        "Map2 centre ring is missing.");
                }

                centerRing.BakeCurrentTransformSize();
                Transform disc = controller.transform.Find(
                    BoardCenterDisc.ObjectName);
                Renderer discRenderer = disc != null
                    ? disc.GetComponent<Renderer>()
                    : null;
                Transform shadow = controller.transform.Find(
                    BoardCenterShadowMask.ObjectName);
                bool created = shadow == null;
                if (created)
                {
                    shadow = new GameObject(
                        BoardCenterShadowMask.ObjectName).transform;
                    shadow.SetParent(controller.transform, false);
                    shadow.gameObject.AddComponent<BoardCenterShadowMask>();
                }

                BoardCenterShadowMask shadowMask =
                    shadow.GetComponent<BoardCenterShadowMask>();
                if (shadowMask == null)
                {
                    shadowMask =
                        shadow.gameObject.AddComponent<BoardCenterShadowMask>();
                }

                Material material = Resources.Load<Material>(
                    BoardCenterShadowMask.MaterialResourcePath);
                float shadowOuterDiameter = discRenderer != null
                    ? Mathf.Max(
                        discRenderer.bounds.extents.x,
                        discRenderer.bounds.extents.z) * 2f + 0.1f
                    : 6.7f;
                float shadowInnerDiameter = Mathf.Max(
                    0.001f,
                    shadowOuterDiameter - 0.5f);
                float shadowHeight = discRenderer != null
                    ? discRenderer.bounds.size.y
                    : 8f;
                shadowMask.Configure(
                    newInnerDiameter: shadowInnerDiameter,
                    newOuterDiameter: shadowOuterDiameter,
                    newHeight: shadowHeight,
                    newTopAlpha: 0.04f,
                    newBottomAlpha: 0.72f,
                    material: material);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save the Map2 centre shadow.");
                }

                string result = string.Format(
                    "PASS\nAssets/Scenes/Map2.unity: ring inner={0:F2}, outer={1:F2}, height={2:F2}; shadow inner={3:F2}, outer={4:F2}, height={5:F2}, alpha={6:F2}->{7:F2}",
                    centerRing.InnerDiameter,
                    centerRing.OuterDiameter,
                    centerRing.Height,
                    shadowMask.InnerDiameter,
                    shadowMask.OuterDiameter,
                    shadowMask.ShadowHeight,
                    shadowMask.TopAlpha,
                    shadowMask.BottomAlpha);
                File.WriteAllText(
                    "_tmp/map2-center-shadow.result.txt",
                    result);
                Debug.Log("[MapArt] " +
                          result.Replace(System.Environment.NewLine, " | "));
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Create Map2 Center Ground")]
        public static void CreateMap2CenterGroundFromMenu()
        {
            CreateMap2CenterGroundFromCommandLine();
        }

        public static void CreateMap2CenterGroundFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(
                    "Exit Play Mode before creating the Map2 centre ground.");
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(
                    Map2Path,
                    OpenSceneMode.Additive);
            }

            try
            {
                BoardGameplayController controller = null;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    controller = roots[rootIndex]
                        .GetComponentInChildren<BoardGameplayController>(true);
                    if (controller != null)
                    {
                        break;
                    }
                }

                if (controller == null)
                {
                    throw new InvalidOperationException(
                        "Map2 board controller is missing.");
                }

                Transform shadow = controller.transform.Find(
                    BoardCenterShadowMask.ObjectName);
                Renderer shadowRenderer = shadow != null
                    ? shadow.GetComponent<Renderer>()
                    : null;
                BoardCenterShadowMask shadowMask = shadow != null
                    ? shadow.GetComponent<BoardCenterShadowMask>()
                    : null;
                if (shadowRenderer == null || shadowMask == null)
                {
                    throw new InvalidOperationException(
                        "Map2 shadow cylinder is missing.");
                }

                Transform ground = controller.transform.Find(
                    BoardCenterGround.ObjectName);
                bool created = ground == null;
                if (created)
                {
                    GameObject groundObject =
                        GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    groundObject.name = BoardCenterGround.ObjectName;
                    ground = groundObject.transform;
                    ground.SetParent(controller.transform, false);
                }

                BoardCenterGround centerGround =
                    ground.GetComponent<BoardCenterGround>();
                if (centerGround == null)
                {
                    centerGround = ground.gameObject.AddComponent<BoardCenterGround>();
                }

                Material material = Resources.Load<Material>(
                    BoardCenterGround.MaterialResourcePath);
                if (created)
                {
                    centerGround.SetInitialTransformSize(
                        worldDiameter: shadowMask.OuterDiameter + 2f,
                        worldThickness: 0.1f,
                        material: material);
                }
                else
                {
                    centerGround.PrepareTransformScaleEditing();
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException(
                        "Could not save the Map2 centre ground.");
                }

                string result = string.Format(
                    "PASS\nAssets/Scenes/Map2.unity: ground diameter={0:F2}, thickness={1:F2}, material={2}",
                    centerGround.WorldDiameter,
                    centerGround.WorldThickness,
                    material != null
                        ? material.name
                        : "<missing>");
                File.WriteAllText(
                    "_tmp/map2-center-ground.result.txt",
                    result);
                Debug.Log("[MapArt] " +
                          result.Replace(System.Environment.NewLine, " | "));
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Preview Map2 Center Disc")]
        public static void RenderPreviews()
        {
            RenderScenePreview(Map2Path, Map2PreviewPath);
            Debug.Log("[MapArt] Wrote centre-disc previews.");
        }

        private static void WriteResult(List<DiscResult> results)
        {
            StringBuilder output = new StringBuilder();
            output.AppendLine("PASS");
            for (int index = 0; index < results.Count; index++)
            {
                output.AppendLine(string.Format(
                    "{0}: radius={1:F3}, height={2:F3}, material={3}",
                    results[index].ScenePath,
                    results[index].Radius,
                    results[index].Height,
                    results[index].MaterialName));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath) ?? "_tmp");
            File.WriteAllText(ResultPath, output.ToString());
            Debug.Log("[MapArt] " +
                      output.ToString().Replace(System.Environment.NewLine, " | "));
        }

        private static DiscResult ApplyToScene(string scenePath)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool originallyLoaded = scene.IsValid() && scene.isLoaded;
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
                    "Save or close the modified scene before baking it: " +
                    scenePath);
            }

            try
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    DiscResult result = EnsureAndValidate(scene, scenePath);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (EditorSceneManager.SaveScene(scene))
                    {
                        return result;
                    }

                    if (attempt > 0)
                    {
                        break;
                    }

                    // The editor can retain an exclusive handle on a scene that is
                    // already open in Scene view. Reopening releases that handle;
                    // the disc is recreated from the generated data afterwards.
                    bool wasActive = SceneManager.GetActiveScene() == scene;
                    if (!EditorSceneManager.CloseScene(scene, true))
                    {
                        throw new InvalidOperationException(
                            "Could not reopen the locked scene: " + scenePath);
                    }

                    scene = EditorSceneManager.OpenScene(
                        scenePath,
                        wasActive ? OpenSceneMode.Single : OpenSceneMode.Additive);
                    openedForEdit = !originallyLoaded;
                }

                throw new InvalidOperationException(
                    "Could not save the centre disc: " + scenePath);
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static DiscResult EnsureAndValidate(
            Scene scene,
            string scenePath)
        {
            BoardGameplayController controller = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                controller = roots[rootIndex]
                    .GetComponentInChildren<BoardGameplayController>(true);
                if (controller != null)
                {
                    break;
                }
            }

            if (controller == null)
            {
                throw new InvalidOperationException(
                    "Board controller is missing: " + scenePath);
            }

            BoardTileView[] tiles =
                controller.GetComponentsInChildren<BoardTileView>(true);
            GameObject disc = BoardCenterDisc.Ensure(
                controller.transform,
                tiles,
                replaceExistingTransform: true);
            if (disc == null)
            {
                throw new InvalidOperationException(
                    "Could not create the centre disc: " + scenePath);
            }

            MeshRenderer renderer = disc.GetComponent<MeshRenderer>();
            Collider collider = disc.GetComponent<Collider>();
            Vector3 scale = disc.transform.lossyScale;
            float height = scale.y * 2f;
            float radius = scale.x * 0.5f;
            string materialName = renderer != null &&
                                  renderer.sharedMaterial != null
                ? renderer.sharedMaterial.name
                : "<missing>";
            if (renderer == null ||
                renderer.sharedMaterial == null ||
                renderer.sharedMaterial.name != "BoardCenterDisc" ||
                collider != null ||
                Mathf.Abs(height - BoardMapBuilder.TileHeight) > 0.001f ||
                Mathf.Abs(scale.x - scale.z) > 0.001f ||
                radius <= BoardCenterDisc.MinimumRadius)
            {
                throw new InvalidOperationException(string.Format(
                    "{0}: centre disc validation failed (radius={1:F3}, height={2:F3}, material={3}).",
                    scenePath,
                    radius,
                    height,
                    materialName));
            }

            return new DiscResult(scenePath, radius, height, materialName);
        }

        private static void RenderScenePreview(string scenePath, string outputPath)
        {
            Scene scene = EditorSceneManager.OpenScene(
                scenePath,
                OpenSceneMode.Single);
            Camera camera = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                Camera candidate =
                    roots[rootIndex].GetComponentInChildren<Camera>(true);
                if (candidate != null && candidate.CompareTag("MainCamera"))
                {
                    camera = candidate;
                    break;
                }
            }

            if (camera == null)
            {
                throw new InvalidOperationException(
                    "Map preview is missing its main camera: " + scenePath);
            }

            Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            for (int index = 0; index < canvases.Length; index++)
            {
                if (canvases[index].gameObject.scene == scene)
                {
                    canvases[index].gameObject.SetActive(false);
                }
            }

            const int width = 1600;
            const int height = 900;
            RenderTexture target = new RenderTexture(width, height, 24);
            Texture2D texture = new Texture2D(
                width,
                height,
                TextureFormat.RGB24,
                false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                RenderTexture.active = target;
                camera.Render();
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply(false, false);
                File.WriteAllBytes(outputPath, texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(texture);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private sealed class DiscResult
        {
            public DiscResult(
                string scenePath,
                float radius,
                float height,
                string materialName)
            {
                ScenePath = scenePath;
                Radius = radius;
                Height = height;
                MaterialName = materialName;
            }

            public string ScenePath { get; }
            public float Radius { get; }
            public float Height { get; }
            public string MaterialName { get; }
        }
    }
}
