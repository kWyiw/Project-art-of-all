using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.UI;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Builds the complete gameplay UI as serialized scene objects. The runtime HUD
    /// only binds callbacks and updates text/state; it never creates the stable panels.
    /// </summary>
    internal static class BakeGameplayUI
    {
        private const string Map1Path = "Assets/Scenes/Map1.unity";
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string RootName = "GameplayUI";
        private const string LegacyRootName = "M3BoardUI";
        private const string CanvasName = "HUDCanvas";
        private const string HudName = "GameplayHUD";
        private const string BakedRootName = "BakedOverlays";

        [MenuItem("Tools/Project Art of All/Rebake Gameplay UI")]
        public static void RebakeAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (System.IO.File.Exists(Map1Path))
            {
                BakeScene(Map1Path);
            }

            BakeScene(Map2Path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[GameplayUI] Gameplay UI rebuilt as scene components.");
        }

        [MenuItem("Tools/Project Art of All/Validate Gameplay UI")]
        public static void ValidateAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (System.IO.File.Exists(Map1Path))
            {
                ValidateScene(Map1Path);
            }

            ValidateScene(Map2Path);
            Debug.Log("[GameplayUI] Validation passed.");
        }

        [MenuItem("Tools/Project Art of All/Bake Settings Button To Map2")]
        public static void BakeSettingsButtonToMap2()
        {
            if (!Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Single);
            GameObject hud = GameObject.Find(HudName);
            BoardHudController controller = hud != null
                ? hud.GetComponent<BoardHudController>()
                : Object.FindObjectOfType<BoardHudController>();
            if (controller == null)
            {
                throw new System.InvalidOperationException(
                    Map2Path + " has no GameplayHUD.");
            }

            DestroyChild(controller.transform, "GlobalSettingsButton");
            Button settingsButton =
                BoardHudController.CreateGlobalSettingsButton((RectTransform)controller.transform);
            settingsButton.transform.SetAsLastSibling();
            UnityEventTools.AddPersistentListener(
                settingsButton.onClick,
                controller.TogglePause);
            BoardHudController.RelayoutTopRightButtons((RectTransform)controller.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[GameplayUI] Baked GlobalSettingsButton into Map2.unity.");
        }

        [MenuItem("Tools/Project Art of All/Probe Map2 Forks")]
        public static void ProbeMap2Forks()
        {
            Scene scene = EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Single);
            BoardGameplayController gameplay =
                Object.FindObjectOfType<BoardGameplayController>();
            Camera camera = Camera.main;
            if (gameplay == null || camera == null)
            {
                throw new System.InvalidOperationException(
                    "Map2 fork probe needs the gameplay controller and Main Camera.");
            }

            BoardTileView[] tiles = gameplay.GetComponentsInChildren<BoardTileView>(true);
            MapGraph graph = UnityMapGraphFactory.BuildFromDefinition(
                BoardMapLibrary.SweetRing);
            foreach (MapNode node in graph.Nodes.Where(item => item.OutEdges.Count >= 3))
            {
                Vector2Int cell = UnityMapGraphFactory.CellFromNodeId(node.Id);
                foreach (int entry in node.OutEdges)
                {
                    IReadOnlyList<int> choices = graph.LegalNextNodes(node.Id, entry);
                    if (choices.Count < 2)
                    {
                        continue;
                    }

                    foreach (int choice in choices)
                    {
                        Vector2Int targetCell =
                            UnityMapGraphFactory.CellFromNodeId(choice);
                        BoardTileView target = tiles.FirstOrDefault(tile =>
                            tile.Row == targetCell.x &&
                            tile.Column == targetCell.y);
                        Vector3 screen = target != null
                            ? camera.WorldToScreenPoint(target.transform.position)
                            : new Vector3(-1f, -1f, -1f);
                        Debug.Log(
                            string.Concat(
                                "[fork-probe] junction=",
                                cell.x,
                                ",",
                                cell.y,
                                " entry=",
                                entry,
                                " choice=",
                                targetCell.x,
                                ",",
                                targetCell.y,
                                " screen=",
                                screen));
                    }
                }
            }

            BoardHudController hud = Object.FindObjectOfType<BoardHudController>();
            BoardTileView[] allTiles =
                gameplay.GetComponentsInChildren<BoardTileView>(true);
            MapNode sampleNode = graph.Nodes.FirstOrDefault(node =>
                node.IsFork &&
                node.OutEdges.Any(entry =>
                    graph.LegalNextNodes(node.Id, entry).Count >= 2));
            if (sampleNode == null)
            {
                throw new System.InvalidOperationException(
                    "Map2 fork probe could not find a real straight-or-right entry.");
            }

            int sampleEntry = sampleNode.OutEdges.First(entry =>
                graph.LegalNextNodes(sampleNode.Id, entry).Count >= 2);
            IReadOnlyList<int> sampleChoices =
                graph.LegalNextNodes(sampleNode.Id, sampleEntry);
            List<BoardForkChoice> arrowChoices = new List<BoardForkChoice>();
            for (int index = 0; index < sampleChoices.Count; index++)
            {
                Vector2Int cell =
                    UnityMapGraphFactory.CellFromNodeId(sampleChoices[index]);
                BoardTileView tile = allTiles.First(item =>
                    item.Row == cell.x && item.Column == cell.y);
                arrowChoices.Add(new BoardForkChoice(
                    camera.WorldToScreenPoint(tile.transform.position + Vector3.up * 1.2f),
                    "↖",
                    Color.white));
            }

            if (hud == null || arrowChoices.Count < 2)
            {
                throw new System.InvalidOperationException(
                    "Map2 fork UI probe could not find the HUD or sample choices.");
            }

            hud.ShowForkChoices(arrowChoices, _ => { });
            Transform arrowLayer = hud.transform
                .GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(item => item.name == "ForkArrowLayer");
            int activeArrows = arrowLayer == null
                ? 0
                : arrowLayer.Cast<Transform>()
                    .Count(item => item.gameObject.activeSelf);
            Transform choicePanel = hud.transform
                .GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(item => item.name == "ForkChoicePanel");
            bool panelVisible = choicePanel != null &&
                choicePanel.gameObject.activeInHierarchy;
            hud.HideForkChoices();
            if (activeArrows < 2 || !panelVisible)
            {
                throw new System.InvalidOperationException(
                    "Map2 fork UI probe did not activate both direction controls.");
            }

            Debug.Log(
                "[fork-probe] ui-buttons=" + activeArrows.ToString() +
                " panel=1");

            Debug.Log("[fork-probe] complete");
        }

        private static void BakeScene(string scenePath)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject root = GameObject.Find(RootName) ?? GameObject.Find(LegacyRootName);
            if (root == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " has no gameplay UI root."));
            }

            root.name = RootName;
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);

            Transform canvasTransform = root.transform.Find(CanvasName);
            if (canvasTransform == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " has no HUDCanvas."));
            }

            Transform focusPanel = canvasTransform.Find("FocusPanel");
            if (focusPanel != null)
            {
                Object.DestroyImmediate(focusPanel.gameObject);
            }

            GameObject hud = GameObject.Find(HudName);
            BoardHudController controller = hud != null
                ? hud.GetComponent<BoardHudController>()
                : Object.FindObjectOfType<BoardHudController>();
            if (controller == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " has no GameplayHUD."));
            }

            DestroyChild(controller.transform, "CardDrawerRoot");
            DestroyChild(controller.transform, "DrawerHandle");
            DestroyChild(controller.transform, "CardDrawerScrim");
            DestroyChild(controller.transform, "PlayerEncounterOverlay");
            DestroyChild(controller.transform, BakedRootName);
            DestroyChild(controller.transform, "CardBandShadow");
            DestroyChild(controller.transform, "CardBand");
            DestroyChild(controller.transform, "GlobalSettingsButton");

            Font font = BoardHudOverlayFactory.CreateFont();
            GameObject baked = new GameObject(BakedRootName, typeof(RectTransform));
            RectTransform bakedRect = (RectTransform)baked.transform;
            bakedRect.SetParent(controller.transform, false);
            Stretch(bakedRect);

            BoardHudEncounterViews encounter =
                BoardHudOverlayFactory.CreateEncounterOverlay(bakedRect, font);
            encounter.Overlay.SetActive(false);
            BoardHudCardDrawerView cardView =
                BoardHudOverlayFactory.CreateCardDrawerView(bakedRect, font);
            BoardHomeStopView homeStop =
                BoardHudOverlayFactory.CreateHomeStopView(bakedRect, font);
            BoardNormaChoiceView normaChoice =
                BoardHudOverlayFactory.CreateNormaChoiceView(bakedRect, font);
            BoardHudRewardChoiceView reward =
                BoardHudOverlayFactory.CreateRewardChoiceView(bakedRect, font);
            BoardHudShopView shop =
                BoardHudOverlayFactory.CreateShopView(bakedRect, font);
            BoardHudEventView eventView =
                BoardHudOverlayFactory.CreateEventView(bakedRect, font);
            BoardHudCombatResultView combatResult =
                BoardHudOverlayFactory.CreateCombatResultView(bakedRect, font);
            OpponentDossierView dossier =
                OpponentDossierView.Create(bakedRect, font, null);
            BoardEventFeed eventFeed = BoardEventFeed.Create(bakedRect, font);
            BoardFieldInfoPanel fieldInfo = BoardFieldInfoPanel.Create(bakedRect, font);
            eventFeed.gameObject.SetActive(false);
            fieldInfo.gameObject.SetActive(false);
            Button testUiButton =
                BoardHudOverlayFactory.CreateDebugToggleButton(bakedRect, font);
            BoardTileTooltip tileTooltip = BoardTileTooltip.Create(bakedRect, font);
            BoardRoundBanner roundBanner = BoardRoundBanner.Create(bakedRect, font);
            PauseOverlayView pause = PauseOverlayView.Create(bakedRect, font, null);
            GameSettingsPanel settingsPanel = GameSettingsPanel.Create(bakedRect, font);
            settingsPanel.Bind();
            CombatPlaybackView combatPlayback = CombatPlaybackView.Create(bakedRect, font);
            CardTooltipView cardTooltip = CardTooltipView.Create(bakedRect, font);
            CardBandSceneView cardBand = CardBandSceneView.Create((RectTransform)controller.transform, font);
            cardBand.transform.SetAsFirstSibling();
            cardBand.SyncContinuousShadow();

            SerializedObject serialized = new SerializedObject(controller);
            SetDirect(serialized, "encounterOverlay", encounter.Overlay);
            SetDirect(serialized, "encounterPanel", encounter.Panel);
            SetDirect(serialized, "encounterTitle", encounter.Title);
            SetDirect(serialized, "encounterSubtitle", encounter.Subtitle);
            SetDirect(serialized, "encounterAttackerName", encounter.AttackerName);
            SetDirect(serialized, "encounterAttackerStats", encounter.AttackerStats);
            SetDirect(serialized, "encounterAttackerLoadout", encounter.AttackerLoadout);
            SetDirect(serialized, "encounterDefenderName", encounter.DefenderName);
            SetDirect(serialized, "encounterDefenderStats", encounter.DefenderStats);
            SetDirect(serialized, "encounterDefenderLoadout", encounter.DefenderLoadout);
            SetDirect(serialized, "encounterStakes", encounter.Stakes);
            SetDirect(serialized, "encounterAcceptButton", encounter.AcceptButton);
            SetDirect(serialized, "encounterAcceptLabel", encounter.AcceptLabel);
            SetDirect(serialized, "encounterIgnoreButton", encounter.IgnoreButton);
            SetDirect(serialized, "encounterIgnoreLabel", encounter.IgnoreLabel);
            SetDirect(serialized, "cornerPanels", null);
            SetDirect(serialized, "dossier", dossier);
            SetDirect(serialized, "eventFeed", eventFeed);
            SetDirect(serialized, "fieldInfo", fieldInfo);
            SetDirect(serialized, "testUiButton", testUiButton);
            SetDirect(serialized, "tileTooltip", tileTooltip);
            SetDirect(serialized, "roundBanner", roundBanner);
            SetDirect(serialized, "pauseOverlay", pause);
            SetDirect(serialized, "combatPlayback", combatPlayback);
            SetDirect(serialized, "cardTooltip", cardTooltip);
            SetDirect(serialized, "cardBandView", cardBand);

            SerializedObject pauseSerialized = new SerializedObject(pause);
            pauseSerialized.FindProperty("settingsPanel").objectReferenceValue = settingsPanel;
            pauseSerialized.ApplyModifiedPropertiesWithoutUndo();

            SetRelative(serialized, "cardView", "overlay", cardView.Overlay);
            SetRelative(serialized, "cardView", "panel", cardView.Panel);
            SetRelative(serialized, "cardView", "title", cardView.Title);
            SetRelative(serialized, "cardView", "content", cardView.Content);
            SetRelative(serialized, "cardView", "scroll", cardView.Scroll);
            SetRelative(serialized, "cardView", "empty", cardView.Empty);
            SetRelative(serialized, "cardView", "closeButton", cardView.CloseButton);
            SetRelative(serialized, "cardView", "closeLabel", cardView.CloseLabel);

            SetRelative(serialized, "homeStopView", "overlay", homeStop.Overlay);
            SetRelative(serialized, "homeStopView", "panel", homeStop.Panel);
            SetRelative(serialized, "homeStopView", "title", homeStop.Title);
            SetRelative(serialized, "homeStopView", "body", homeStop.Body);
            SetRelative(serialized, "homeStopView", "stopButton", homeStop.StopButton);
            SetRelative(serialized, "homeStopView", "stopLabel", homeStop.StopLabel);
            SetRelative(serialized, "homeStopView", "continueButton", homeStop.ContinueButton);
            SetRelative(serialized, "homeStopView", "continueLabel", homeStop.ContinueLabel);

            SetRelative(serialized, "normaChoiceView", "overlay", normaChoice.Overlay);
            SetRelative(serialized, "normaChoiceView", "panel", normaChoice.Panel);
            SetRelative(serialized, "normaChoiceView", "title", normaChoice.Title);
            SetRelative(serialized, "normaChoiceView", "body", normaChoice.Body);
            SetRelative(serialized, "normaChoiceView", "shardButton", normaChoice.ShardButton);
            SetRelative(serialized, "normaChoiceView", "shardLabel", normaChoice.ShardLabel);
            SetRelative(serialized, "normaChoiceView", "winsButton", normaChoice.WinsButton);
            SetRelative(serialized, "normaChoiceView", "winsLabel", normaChoice.WinsLabel);

            SetChoiceView(serialized, "rewardView", reward);
            SetEventView(serialized, eventView);
            SetShopView(serialized, shop);
            SetRelative(serialized, "combatResultView", "overlay", combatResult.Overlay);
            SetRelative(serialized, "combatResultView", "panel", combatResult.Panel);
            SetRelative(serialized, "combatResultView", "title", combatResult.Title);
            SetRelative(serialized, "combatResultView", "subtitle", combatResult.Subtitle);
            SetRelative(serialized, "combatResultView", "body", combatResult.Body);
            SetRelative(serialized, "combatResultView", "closeButton", combatResult.CloseButton);
            SetRelative(serialized, "combatResultView", "closeLabel", combatResult.CloseLabel);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            UnityEventTools.AddPersistentListener(
                testUiButton.onClick,
                controller.ToggleTestUi);

            Button settingsButton =
                BoardHudController.CreateGlobalSettingsButton((RectTransform)controller.transform);
            settingsButton.transform.SetAsLastSibling();
            UnityEventTools.AddPersistentListener(
                settingsButton.onClick,
                controller.TogglePause);
            BoardHudController.RelayoutTopRightButtons((RectTransform)controller.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void ValidateScene(string scenePath)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject root = GameObject.Find(RootName);
            if (root == null ||
                GameObject.Find(LegacyRootName) != null ||
                root.transform.Find("HUDCanvas/FocusPanel") != null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " still contains legacy UI roots."));
            }

            MonoBehaviour[] rootBehaviours = root.GetComponents<MonoBehaviour>();
            for (int index = 0; index < rootBehaviours.Length; index++)
            {
                if (rootBehaviours[index] != null &&
                    rootBehaviours[index].GetType().FullName ==
                    "ProjectArtOfAll.Board.BoardTileFocusController")
                {
                    throw new System.InvalidOperationException(
                        string.Concat(scenePath, " still has BoardTileFocusController."));
                }
            }

            BoardHudController controller = Object.FindObjectOfType<BoardHudController>();
            if (controller == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " has no baked GameplayHUD."));
            }

            if (controller.transform.Find("CardDrawerRoot") != null ||
                controller.transform.Find("DrawerHandle") != null ||
                controller.transform.Find(BakedRootName) == null ||
                controller.transform.Find("CardBand") == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " still contains duplicate drawer UI."));
            }

            SerializedObject serialized = new SerializedObject(controller);
            string[] directProperties =
            {
                "forkArrowLayer",
                "encounterOverlay",
                "encounterPanel",
                "encounterAcceptButton",
                "encounterIgnoreButton",
                "dossier",
                "eventFeed",
                "fieldInfo",
                "testUiButton",
                "tileTooltip",
                "roundBanner",
                "pauseOverlay",
                "combatPlayback",
                "cardTooltip",
                "cardBandView"
            };
            for (int index = 0; index < directProperties.Length; index++)
            {
                RequireObject(serialized, directProperties[index]);
            }

            RequireArray(serialized, "forkArrowButtons", 4);
            RequireArray(serialized, "forkArrowLabels", 4);

            string[] nestedOverlays =
            {
                "cardView",
                "homeStopView",
                "rewardView",
                "shopView",
                "eventView",
                "combatResultView"
            };
            for (int index = 0; index < nestedOverlays.Length; index++)
            {
                RequireRelative(serialized, nestedOverlays[index], "overlay");
            }

            // Older scenes predate this overlay. BoardHudController.EnsureNormaChoiceView
            // rebuilds it on demand, so validate it only when this scene has a baked copy.
            SerializedProperty normaChoice = serialized
                .FindProperty("normaChoiceView")
                ?.FindPropertyRelative("overlay");
            if (normaChoice != null && normaChoice.objectReferenceValue != null)
            {
                RequireRelative(serialized, "normaChoiceView", "overlay");
            }

            PauseOverlayView pause = serialized.FindProperty("pauseOverlay")
                .objectReferenceValue as PauseOverlayView;
            SerializedObject pauseSerialized = new SerializedObject(pause);
            RequireObject(pauseSerialized, "settingsPanel");

            if (Object.FindObjectsOfType<Text>(true).Length == 0 ||
                Object.FindObjectsOfType<Image>(true).Length == 0)
            {
                throw new System.InvalidOperationException(
                    string.Concat(scenePath, " has no serialized Text/Image UI."));
            }
        }

        private static void RequireObject(SerializedObject root, string propertyName)
        {
            SerializedProperty property = root.FindProperty(propertyName);
            if (property == null || property.objectReferenceValue == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat("Missing baked UI reference ", propertyName, "."));
            }
        }

        private static void RequireArray(
            SerializedObject root,
            string propertyName,
            int minimumLength)
        {
            SerializedProperty property = root.FindProperty(propertyName);
            if (property == null ||
                !property.isArray ||
                property.arraySize < minimumLength)
            {
                throw new System.InvalidOperationException(
                    string.Concat(
                        "Missing or incomplete baked UI array ",
                        propertyName,
                        "."));
            }

            for (int index = 0; index < minimumLength; index++)
            {
                if (property.GetArrayElementAtIndex(index).objectReferenceValue == null)
                {
                    throw new System.InvalidOperationException(
                        string.Concat(
                            "Missing baked UI array element ",
                            propertyName,
                            "[",
                            index,
                            "]."));
                }
            }
        }

        private static void RequireRelative(
            SerializedObject root,
            string propertyName,
            string childName)
        {
            SerializedProperty property =
                root.FindProperty(propertyName)?.FindPropertyRelative(childName);
            if (property == null || property.objectReferenceValue == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat(
                        "Missing baked UI reference ",
                        propertyName,
                        ".",
                        childName,
                        "."));
            }
        }

        private static void SetChoiceView(
            SerializedObject root,
            string propertyName,
            BoardHudRewardChoiceView view)
        {
            SetRelative(root, propertyName, "overlay", view.Overlay);
            SetRelative(root, propertyName, "title", view.Title);
            SetRelative(root, propertyName, "subtitle", view.Subtitle);
            SetRelativeArray(root, propertyName, "buttons", view.Buttons);
            SetRelativeArray(root, propertyName, "names", view.Names);
            SetRelativeArray(root, propertyName, "metas", view.Metas);
            SetRelativeArray(root, propertyName, "details", view.Details);
        }

        private static void SetEventView(
            SerializedObject root,
            BoardHudEventView view)
        {
            SetRelative(root, "eventView", "overlay", view.Overlay);
            SetRelative(root, "eventView", "title", view.Title);
            SetRelative(root, "eventView", "subtitle", view.Subtitle);
            SetRelativeArray(root, "eventView", "buttons", view.Buttons);
            SetRelativeArray(root, "eventView", "names", view.Names);
            SetRelativeArray(root, "eventView", "metas", view.Metas);
            SetRelativeArray(root, "eventView", "details", view.Details);
            SetRelativeArray(root, "eventView", "costs", view.Costs);
            SetRelative(root, "eventView", "leaveButton", view.LeaveButton);
            SetRelative(root, "eventView", "leaveLabel", view.LeaveLabel);
        }

        private static void SetShopView(
            SerializedObject root,
            BoardHudShopView view)
        {
            SetRelative(root, "shopView", "overlay", view.Overlay);
            SetRelative(root, "shopView", "title", view.Title);
            SetRelative(root, "shopView", "subtitle", view.Subtitle);
            SetRelativeArray(root, "shopView", "buttons", view.Buttons);
            SetRelativeArray(root, "shopView", "names", view.Names);
            SetRelativeArray(root, "shopView", "metas", view.Metas);
            SetRelativeArray(root, "shopView", "details", view.Details);
            SetRelativeArray(root, "shopView", "prices", view.Prices);
            SetRelative(root, "shopView", "rerollButton", view.RerollButton);
            SetRelative(root, "shopView", "rerollLabel", view.RerollLabel);
            SetRelative(root, "shopView", "leaveButton", view.LeaveButton);
            SetRelative(root, "shopView", "leaveLabel", view.LeaveLabel);
        }

        private static void SetDirect(
            SerializedObject root,
            string propertyName,
            Object value)
        {
            SerializedProperty property = root.FindProperty(propertyName);
            if (property == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat("Missing serialized property ", propertyName, "."));
            }

            property.objectReferenceValue = value;
        }

        private static void SetRelative(
            SerializedObject root,
            string propertyName,
            string childName,
            Object value)
        {
            SerializedProperty child =
                root.FindProperty(propertyName)?.FindPropertyRelative(childName);
            if (child == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat("Missing serialized property ", propertyName, ".", childName, "."));
            }

            child.objectReferenceValue = value;
        }

        private static void SetRelativeArray<T>(
            SerializedObject root,
            string propertyName,
            string childName,
            T[] values) where T : Object
        {
            SerializedProperty child =
                root.FindProperty(propertyName)?.FindPropertyRelative(childName);
            if (child == null)
            {
                throw new System.InvalidOperationException(
                    string.Concat("Missing serialized property ", propertyName, ".", childName, "."));
            }

            child.arraySize = values == null ? 0 : values.Length;
            for (int index = 0; index < child.arraySize; index++)
            {
                child.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
            }
        }

        private static void DestroyChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
