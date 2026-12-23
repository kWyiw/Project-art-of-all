using System;
using System.Collections.Generic;
using System.IO;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 创建示例 AVG 剧本资产、烘焙独立过渡场景 Assets/Scenes/avg player.unity、
    /// 生成可嵌入 Map2 的 AvgPlayerOverlay 预制体与场景集成菜单，并提供离线预览校验。
    /// </summary>
    public static class BakeStoryTransitionScene
    {
        public const string LegacyScenePath = "Assets/Scenes/StoryTransition.unity";
        public const string ScenePath = "Assets/Scenes/avg player.unity";
        public const string Map2ScenePath = "Assets/Scenes/Map2.unity";
        public const string Map2NewScenePath = "Assets/Scenes/map2new.unity";
        public const string LegacyStoryAssetPath =
            "Assets/Resources/AVG/SampleStartToMap2Story.asset";
        public const string Story0AssetPath =
            "Assets/Resources/AVG/story0.asset";
        public const string Story0CgResourcePath = "AVG/st0-cg1";
        public const string OverlayPrefabPath =
            "Assets/Resources/AVG/AvgPlayerOverlay.prefab";

        private const float ReferenceWidth = AvgStoryPlayerFactory.ReferenceWidth;
        private const float ReferenceHeight = AvgStoryPlayerFactory.ReferenceHeight;

        public static void BakeFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            AvgStorySequence story = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
            if (story == null)
            {
                story = CreateOrUpdateStory0Asset();
            }

            BuildAndSaveScene(story);
            CreateOrUpdateOverlayPrefab(story);
            EnsureSceneInBuildSettings(ScenePath);
            ValidateSceneAndBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AVG] avg player scene, overlay prefab and story0 baked successfully.");
        }

        public static void CreateOverlayPrefabFromMenu()
        {
            AvgStorySequence story = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
            if (story == null)
            {
                story = CreateOrUpdateStory0Asset();
            }

            CreateOrUpdateOverlayPrefab(story);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AVG] Overlay prefab updated at " + OverlayPrefabPath);
        }

        public static void AddOverlayToMap2FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            AvgStorySequence story = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
            if (story == null)
            {
                story = CreateOrUpdateStory0Asset();
            }

            GameObject prefab = CreateOrUpdateOverlayPrefab(story);
            Scene map2 = EditorSceneManager.OpenScene(Map2ScenePath, OpenSceneMode.Single);
            if (!map2.IsValid())
            {
                throw new InvalidOperationException("Could not open " + Map2ScenePath);
            }

            AvgStoryPlayer existing = Object.FindObjectOfType<AvgStoryPlayer>(true);
            if (existing == null)
            {
                GameObject instance = PrefabUtility.InstantiatePrefab(prefab, map2) as GameObject;
                if (instance != null)
                {
                    instance.name = "AvgPlayerOverlay";
                    Selection.activeGameObject = instance;
                }
            }
            else
            {
                Selection.activeGameObject = existing.gameObject;
            }

            EditorSceneManager.MarkSceneDirty(map2);
            EditorSceneManager.SaveScene(map2);
            AssetDatabase.SaveAssets();
            Debug.Log("[AVG] Map2 now contains AvgPlayerOverlay (playOnStart=false, HideOverlay mode).");
        }

        public static void ValidateAndPreviewFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            BakeAndVerifyBatch();
        }

        public static void BakeAndVerifyBatch()
        {
            AvgStorySequence story = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
            if (story == null)
            {
                story = CreateOrUpdateStory0Asset();
            }

            BuildAndSaveScene(story);
            CreateOrUpdateOverlayPrefab(story);
            EnsureSceneInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            ValidateSceneAndBuildSettings();
            RenderAndVerifyStates(story);
            Debug.Log("[AVG] BakeAndVerifyBatch completed cleanly.");
        }

        public static AvgStorySequence CreateOrUpdateStory0Asset()
        {
            EnsureAssetDirectory("Assets/Resources");
            EnsureAssetDirectory("Assets/Resources/AVG");

            Texture cgTexture = Resources.Load<Texture>(Story0CgResourcePath);
            if (cgTexture == null)
            {
                cgTexture = Resources.Load<Texture>("StartMenu/StartMenuBackground");
            }

            Texture redHoodTexture =
                Resources.Load<Texture>("Standees/RedHood/red_hood_illustration");
            Texture astronautTexture =
                Resources.Load<Texture>("Standees/AstronautGirl/astronaut_girl_illustration");
            AudioClip bgm = Resources.Load<AudioClip>("StartMenu/StartMenuBgm");

            AvgStorySequence asset = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
            if (asset == null)
            {
                AvgStorySequence legacyAsset =
                    AssetDatabase.LoadAssetAtPath<AvgStorySequence>(LegacyStoryAssetPath);
                if (legacyAsset != null)
                {
                    AssetDatabase.RenameAsset(LegacyStoryAssetPath, "story0");
                    asset = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(Story0AssetPath);
                }
            }

            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AvgStorySequence>();
                AssetDatabase.CreateAsset(asset, Story0AssetPath);
            }

            asset.name = "story0";

            Color redHoodColor = AvgUiTheme.CombatCrimson;
            Color astronautColor = AvgUiTheme.RhodesCyan;
            Color accentYellow = AvgUiTheme.TacticalYellow;

            List<AvgStoryStep> steps = new List<AvgStoryStep>
            {
                new AvgStoryStep
                {
                    speakerName = string.Empty,
                    speakerColor = accentYellow,
                    dialogue = "某时、某地",
                    backgroundAction = AvgBackgroundAction.Show,
                    backgroundTexture = cgTexture,
                    backgroundTint = Color.white,
                    backgroundMotion = new AvgLinearMotion
                    {
                        enabled = false,
                        duration = 0f,
                        offsetFrom = Vector2.zero,
                        offsetTo = Vector2.zero,
                        scaleFrom = Vector2.one,
                        scaleTo = Vector2.one,
                        alphaFrom = 1f,
                        alphaTo = 1f,
                        ease = AvgEaseType.Linear
                    },
                    characterDirectives = new List<AvgCharacterDirective>()
                },
                new AvgStoryStep
                {
                    speakerName = "小红帽",
                    speakerColor = redHoodColor,
                    dialogue = "……这里的格子和刚才大厅里看到的图纸不太一样。空气里全是烤糖霜的味道。",
                    backgroundAction = AvgBackgroundAction.Keep,
                    characterDirectives = new List<AvgCharacterDirective>
                    {
                        new AvgCharacterDirective
                        {
                            slot = AvgCharacterSlot.Left,
                            action = AvgCharacterAction.Show,
                            portraitTexture = redHoodTexture,
                            tint = Color.white,
                            flipX = false,
                            baseOffset = Vector2.zero,
                            baseScale = Vector2.one,
                            motion = AvgLinearMotion.FadeInSlide(
                                new Vector2(-120f, 0f),
                                0.38f,
                                AvgEaseType.EaseOutCubic)
                        }
                    }
                },
                new AvgStoryStep
                {
                    speakerName = "宇航员少女",
                    speakerColor = astronautColor,
                    dialogue = "读数显示我们已经切入第二维度了，前方就是<color=#006CB8><b>「map2」</b></color>的环状棋盘。",
                    backgroundAction = AvgBackgroundAction.Keep,
                    characterDirectives = new List<AvgCharacterDirective>
                    {
                        new AvgCharacterDirective
                        {
                            slot = AvgCharacterSlot.Right,
                            action = AvgCharacterAction.Show,
                            portraitTexture = astronautTexture,
                            tint = Color.white,
                            flipX = true,
                            baseOffset = Vector2.zero,
                            baseScale = Vector2.one,
                            motion = AvgLinearMotion.FadeInSlide(
                                new Vector2(120f, 0f),
                                0.38f,
                                AvgEaseType.EaseOutCubic)
                        }
                    }
                },
                new AvgStoryStep
                {
                    speakerName = "小红帽",
                    speakerColor = redHoodColor,
                    dialogue = "两侧的拐角环线接回主环，紫色的传送门彼此相对……走错一步就会被绕远吧。",
                    backgroundAction = AvgBackgroundAction.Keep,
                    characterDirectives = new List<AvgCharacterDirective>
                    {
                        new AvgCharacterDirective
                        {
                            slot = AvgCharacterSlot.Left,
                            action = AvgCharacterAction.Move,
                            portraitTexture = redHoodTexture,
                            tint = Color.white,
                            flipX = false,
                            baseOffset = new Vector2(36f, 0f),
                            baseScale = new Vector2(1.03f, 1.03f),
                            motion = AvgLinearMotion.LinearMove(
                                new Vector2(-36f, 0f),
                                Vector2.zero,
                                new Vector2(0.97f, 0.97f),
                                Vector2.one,
                                0.32f,
                                AvgEaseType.Linear)
                        }
                    }
                },
                new AvgStoryStep
                {
                    speakerName = "宇航员少女",
                    speakerColor = astronautColor,
                    dialogue = "所以更要算准星标和步数。准备好了吗？我们要正式踏上map2的棋盘了。",
                    backgroundAction = AvgBackgroundAction.Keep,
                    characterDirectives = new List<AvgCharacterDirective>()
                },
                new AvgStoryStep
                {
                    speakerName = string.Empty,
                    speakerColor = accentYellow,
                    dialogue = "环廊尽头的传送阵亮起微光——下一刻，棋盘将在脚下展开。",
                    backgroundAction = AvgBackgroundAction.Keep,
                    characterDirectives = new List<AvgCharacterDirective>
                    {
                        new AvgCharacterDirective
                        {
                            slot = AvgCharacterSlot.Left,
                            action = AvgCharacterAction.Hide,
                            motion = AvgLinearMotion.FadeOutSlide(
                                new Vector2(-80f, 0f),
                                0.3f,
                                AvgEaseType.Linear)
                        },
                        new AvgCharacterDirective
                        {
                            slot = AvgCharacterSlot.Right,
                            action = AvgCharacterAction.Hide,
                            motion = AvgLinearMotion.FadeOutSlide(
                                new Vector2(80f, 0f),
                                0.3f,
                                AvgEaseType.Linear)
                        }
                    }
                }
            };

            asset.ConfigureEditor(
                GameSession.Map2NewSceneName,
                MapCatalog.SweetRingNewId,
                true,
                bgm,
                0.5f,
                steps);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static GameObject CreateOrUpdateOverlayPrefab(AvgStorySequence story)
        {
            EnsureAssetDirectory("Assets/Resources");
            EnsureAssetDirectory("Assets/Resources/AVG");

            GameObject tempRoot = new GameObject("AvgPlayerOverlay");
            try
            {
                AvgStoryPlayerFactory.BuildPlayerHierarchy(
                    tempRoot,
                    story,
                    sortingOrder: AvgStoryPlayerFactory.OverlaySortingOrder,
                    playOnStart: false,
                    completionMode: AvgCompletionMode.HideOverlay,
                    hideBackdropWhenNoCg: true,
                    hideCanvasWhenInactive: true);
                return PrefabUtility.SaveAsPrefabAsset(tempRoot, OverlayPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(tempRoot);
            }
        }

        private static void BuildAndSaveScene(AvgStorySequence story)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);

            BuildSceneRoot(story, createSceneCameraAndEventSystem: true);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException("Failed to save scene: " + ScenePath);
            }
        }

        private static AvgStoryPlayer BuildSceneRoot(
            AvgStorySequence story,
            bool createSceneCameraAndEventSystem)
        {
            if (createSceneCameraAndEventSystem)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                cameraObject.transform.position = new Vector3(0f, 0f, -10f);
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = AvgUiTheme.StageBackdrop;
                camera.orthographic = true;
                cameraObject.AddComponent<AudioListener>();

                GameObject eventSystemObject = new GameObject(
                    "EventSystem",
                    typeof(EventSystem),
                    typeof(StandaloneInputModule));
                eventSystemObject.transform.SetParent(null, false);
            }

            GameObject playerRoot = new GameObject("StoryTransitionController");
            return AvgStoryPlayerFactory.BuildPlayerHierarchy(
                playerRoot,
                story,
                sortingOrder: AvgStoryPlayerFactory.StandaloneSortingOrder,
                playOnStart: true,
                completionMode: AvgCompletionMode.LoadTargetScene,
                hideBackdropWhenNoCg: false,
                hideCanvasWhenInactive: false);
        }

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            List<EditorBuildSettingsScene> updated =
                new List<EditorBuildSettingsScene>(existing.Length + 1);
            bool foundTarget = false;
            bool changed = false;

            for (int index = 0; index < existing.Length; index++)
            {
                EditorBuildSettingsScene entry = existing[index];
                if (string.Equals(entry.path, LegacyScenePath, StringComparison.OrdinalIgnoreCase))
                {
                    changed = true;
                    continue;
                }

                if (string.Equals(entry.path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    foundTarget = true;
                    if (!entry.enabled)
                    {
                        entry.enabled = true;
                        changed = true;
                    }
                }

                updated.Add(entry);
            }

            if (!foundTarget)
            {
                updated.Add(new EditorBuildSettingsScene(scenePath, true));
                changed = true;
            }

            if (changed)
            {
                EditorBuildSettings.scenes = updated.ToArray();
            }
        }

        private static void ValidateSceneAndBuildSettings()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("Could not open " + ScenePath);
            }

            AvgStoryPlayer player = Object.FindObjectOfType<AvgStoryPlayer>();
            if (player == null)
            {
                throw new InvalidOperationException("Missing AvgStoryPlayer in " + ScenePath);
            }

            if (Object.FindObjectsOfType<EventSystem>().Length != 1)
            {
                throw new InvalidOperationException("avg player must have exactly one EventSystem.");
            }

            if (Object.FindObjectOfType<StandaloneInputModule>() == null)
            {
                throw new InvalidOperationException("Missing StandaloneInputModule for activeInputHandler=0.");
            }

            Canvas canvas = Object.FindObjectOfType<Canvas>();
            if (canvas == null || canvas.GetComponent<GraphicRaycaster>() == null)
            {
                throw new InvalidOperationException("Missing Canvas or GraphicRaycaster.");
            }

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null || scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
            {
                throw new InvalidOperationException("CanvasScaler must be ScaleWithScreenSize.");
            }

            if (player.StorySequence == null || player.StorySequence.Steps == null || player.StorySequence.Steps.Count < 4)
            {
                throw new InvalidOperationException("Sample AvgStorySequence missing or incomplete.");
            }

            bool hasTransitionScene = false;
            bool hasTargetBoardScene = false;
            EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
            for (int index = 0; index < buildScenes.Length; index++)
            {
                if (!buildScenes[index].enabled)
                {
                    continue;
                }

                if (string.Equals(buildScenes[index].path, ScenePath, StringComparison.OrdinalIgnoreCase))
                {
                    hasTransitionScene = true;
                }

                if (string.Equals(buildScenes[index].path, Map2NewScenePath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(buildScenes[index].path, Map2ScenePath, StringComparison.OrdinalIgnoreCase))
                {
                    hasTargetBoardScene = true;
                }
            }

            if (!hasTransitionScene || !hasTargetBoardScene)
            {
                throw new InvalidOperationException("EditorBuildSettings missing avg player or map2new/Map2.");
            }
        }

        private static void RenderAndVerifyStates(AvgStorySequence story)
        {
            GameObject cameraObject = new GameObject("AvgPreviewCamera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = AvgUiTheme.StageBackdrop;
            camera.orthographic = true;
            camera.orthographicSize = ReferenceHeight / 200f;
            camera.cullingMask = -1;
            camera.transform.position = new Vector3(0f, 0f, -10f);

            RenderTexture target = new RenderTexture((int)ReferenceWidth, (int)ReferenceHeight, 24);
            target.Create();
            camera.targetTexture = target;

            AvgStoryPlayer player = BuildSceneRoot(story, createSceneCameraAndEventSystem: false);
            GameObject root = player.gameObject;
            Canvas canvas = root.GetComponentInChildren<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            try
            {
                SerializedObject so = new SerializedObject(player);
                AvgStageSlotView bgFront =
                    so.FindProperty("backgroundFront").objectReferenceValue as AvgStageSlotView;
                AvgStageSlotView leftSlot =
                    so.FindProperty("characterSlots").GetArrayElementAtIndex(0).objectReferenceValue as AvgStageSlotView;
                AvgStageSlotView rightSlot =
                    so.FindProperty("characterSlots").GetArrayElementAtIndex(2).objectReferenceValue as AvgStageSlotView;
                RectTransform dialogueBox =
                    so.FindProperty("dialogueBoxRect").objectReferenceValue as RectTransform;
                UnityEngine.UI.Text dialogueText =
                    so.FindProperty("dialogueText").objectReferenceValue as UnityEngine.UI.Text;

                player.PlaySequence(story);
                player.CompleteIntroFadeImmediate();
                player.AdvanceOrComplete();
                Canvas.ForceUpdateCanvases();
                VerifyNonZeroRects(canvas.transform);
                RenderToFile(camera, target, "_tmp/avg-step1-cg-narration.png");

                player.AdvanceOrComplete();
                player.AdvanceOrComplete();
                player.AdvanceOrComplete();
                player.AdvanceOrComplete();
                Canvas.ForceUpdateCanvases();
                if (!leftSlot.IsVisible || !rightSlot.IsVisible || !bgFront.IsVisible)
                {
                    throw new InvalidOperationException("Stage slots failed to display in Step 2.");
                }

                if (string.IsNullOrEmpty(dialogueText.text))
                {
                    throw new InvalidOperationException("Dialogue text empty in Step 2.");
                }

                RenderToFile(camera, target, "_tmp/avg-step2-two-standees.png");

                player.OpenLog();
                Canvas.ForceUpdateCanvases();
                if (!player.IsLogOpen || player.LogEntries.Count < 3)
                {
                    throw new InvalidOperationException("Log failed to open or record entries.");
                }

                RenderToFile(camera, target, "_tmp/avg-step3-log-open.png");

                player.CloseLog();
                player.AdvanceOrComplete();
                player.SetFastForward(true);
                player.AdvanceOrComplete();
                Canvas.ForceUpdateCanvases();
                RenderToFile(camera, target, "_tmp/avg-step4-fastforward.png");

                Debug.Log(string.Concat(
                    "[AVG-Verify] dialogueBox=", dialogueBox.rect.size,
                    " leftSlot=", leftSlot.GetComponent<RectTransform>().rect.size,
                    " rightSlot=", rightSlot.GetComponent<RectTransform>().rect.size,
                    " logCount=", player.LogEntries.Count));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(cameraObject);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        private static void VerifyNonZeroRects(Transform root)
        {
            string[] names =
            {
                "DialogueBox",
                "BackgroundStage",
                "CharacterStage",
                "LeftCharacterSlot",
                "RightCharacterSlot",
                "TopRightControls",
                "LogButton",
                "FastForwardButton",
                "SkipButton"
            };

            for (int index = 0; index < names.Length; index++)
            {
                Transform target = FindChildRecursive(root, names[index]);
                if (target == null)
                {
                    throw new InvalidOperationException("Missing UI object: " + names[index]);
                }

                RectTransform rect = target as RectTransform;
                if (rect == null || rect.rect.width <= 1f || rect.rect.height <= 1f)
                {
                    throw new InvalidOperationException(
                        "Invalid RectTransform size on " + names[index]);
                }
            }
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name)
            {
                return parent;
            }

            for (int index = 0; index < parent.childCount; index++)
            {
                Transform found = FindChildRecursive(parent.GetChild(index), name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static void RenderToFile(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D texture = new Texture2D(
                (int)ReferenceWidth,
                (int)ReferenceHeight,
                TextureFormat.RGB24,
                false);
            texture.ReadPixels(new Rect(0f, 0f, ReferenceWidth, ReferenceHeight), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void EnsureAssetDirectory(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(assetFolder)?.Replace('\\', '/');
            string folderName = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureAssetDirectory(parent);
            }

            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
