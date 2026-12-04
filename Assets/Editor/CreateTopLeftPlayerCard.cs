using System;
using ProjectArtOfAll.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectArtOfAll.Editor
{
    [InitializeOnLoad]
    public static class CreateTopLeftPlayerCard
    {
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string CardName = "TopLeftPlayerCard";
        private const string PortraitPath = "Assets/Resources/Standees/RedHood/red_hood_portrait.png";
        private const string AstronautPortraitPath = "Assets/Resources/Standees/AstronautGirl/astronaut_girl_portrait.png";

        static CreateTopLeftPlayerCard()
        {
            EditorApplication.delayCall += EnsureInLoadedMap2;
        }

        private static GameObject FindGameplayHud(Scene scene)
        {
            foreach (BoardHudController controller in Object.FindObjectsOfType<BoardHudController>(true))
            {
                if (controller.gameObject.scene == scene)
                {
                    return controller.gameObject;
                }
            }

            return null;
        }

        private static Sprite LoadOrImportPortraitSprite(string assetPath)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static void EnsureInLoadedMap2()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            GameObject hud = FindGameplayHud(scene);
            if (hud == null)
            {
                return;
            }

            CardBandSceneView cardBand = hud.GetComponentInChildren<CardBandSceneView>(true);
            RectTransform tabRect = cardBand != null ? cardBand.transform.Find("Handle/DrawerHandleTab") as RectTransform : null;
            Transform cornerPanels = hud.transform.Find("BakedOverlays/PlayerCornerPanels");
            bool cornerExists = cornerPanels != null;
            Transform cardBandShadow = hud.transform.Find("CardBandShadow");
            bool shadowWrongOrder = cardBand != null && cardBandShadow != null &&
                cardBandShadow.GetSiblingIndex() >= cardBand.transform.GetSiblingIndex();
            RectTransform pauseRect = hud.transform.Find("GlobalPauseButton") as RectTransform;
            RectTransform iconToggleRect = hud.transform.Find("TileIconToggleButton") as RectTransform;
            bool pauseMissing = pauseRect == null || pauseRect.sizeDelta.x < 70f || iconToggleRect == null || iconToggleRect.anchoredPosition.x > -110f;
            Transform triTf = tabRect != null ? tabRect.Find("TriangleIcon") : null;
            bool triMissing = tabRect != null && (triTf == null || triTf.GetSiblingIndex() != tabRect.childCount - 1);
            RectTransform bandRect = cardBand != null ? cardBand.GetComponent<RectTransform>() : null;
            RectTransform handleRect = cardBand != null ? cardBand.transform.Find("Handle") as RectTransform : null;
            UnityEngine.UI.RectMask2D bandMask = cardBand != null ? cardBand.GetComponent<UnityEngine.UI.RectMask2D>() : null;
            bool handleTooNarrow = handleRect != null && (handleRect.offsetMin.x > -1f || handleRect.offsetMax.x < 1f);
            bool cardBandNeedsStyle = cardBand != null && (cardBand.transform.Find("LeftAccentStrip") != null || cardBandShadow == null || shadowWrongOrder || tabRect == null || tabRect.sizeDelta.x < 50f || tabRect.sizeDelta.y < 20f || triMissing || handleTooNarrow || cardBand.transform.Find("SellZoneLeft") == null || cardBand.transform.Find("Battle/LockedWingLeft") == null || (bandRect != null && Mathf.Abs(bandRect.anchoredPosition.y) > 0.5f) || (bandMask != null && bandMask.padding.x > -1f));

            Transform existing = hud.transform.Find(CardName);
            if (existing == null)
            {
                CreateInMap2();
                return;
            }

            PauseOverlayView pauseOverlay = hud.GetComponentInChildren<PauseOverlayView>(true);
            bool pauseNeedsStyle = pauseOverlay != null && (pauseOverlay.transform.Find("Panel/HeaderBar") == null || pauseOverlay.transform.Find("Panel/LeftYellowStrip") != null);

            Transform diceTf = hud.transform.Find("DicePanel");
            bool diceNeedsStyle = diceTf != null && (diceTf.Find("HeaderBar") == null || diceTf.Find("DeveloperRollControls") != null);

            var view = existing.GetComponent<TopLeftPlayerCardView>();
            if (view == null || !view.HasPortraitSprite || view.CardRevision < 7 || cardBandNeedsStyle || cornerExists || pauseMissing || pauseNeedsStyle || diceNeedsStyle)
            {
                CreateInMap2();
            }
        }

        [MenuItem("Tools/Project Art of All/Create TopLeft Player Card In Map2")]
        public static void CreateInMap2()
        {
            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened)
            {
                scene = EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Additive);
            }

            try
            {
                GameObject hud = FindGameplayHud(scene);
                if (hud == null)
                {
                    throw new InvalidOperationException("GameplayHUD (BoardHudController) not found in Map2.");
                }

                Transform existing = hud.transform.Find(CardName);
                if (existing != null)
                {
                    Object.DestroyImmediate(existing.gameObject);
                }

                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Sprite redHoodPortrait = LoadOrImportPortraitSprite(PortraitPath);
                Sprite astronautPortrait = LoadOrImportPortraitSprite(AstronautPortraitPath);
                TopLeftPlayerCardView view = TopLeftPlayerCardView.Create(
                    hud.GetComponent<RectTransform>(),
                    font,
                    redHoodPortrait,
                    astronautPortrait);

                Transform eventFeed = hud.transform.Find("BakedOverlays/BoardEventFeed");
                if (eventFeed is RectTransform feedRect)
                {
                    feedRect.anchoredPosition = new Vector2(16f, -256f);
                }

                CardBandSceneView cardBand = hud.GetComponentInChildren<CardBandSceneView>(true);
                if (cardBand != null)
                {
                    cardBand.ApplyArknightsStyle();
                    cardBand.SyncContinuousShadow();
                }

                Transform cornerPanels = hud.transform.Find("BakedOverlays/PlayerCornerPanels");
                if (cornerPanels != null)
                {
                    Object.DestroyImmediate(cornerPanels.gameObject);
                }

                Transform existingPause = hud.transform.Find("GlobalPauseButton");
                if (existingPause != null)
                {
                    Object.DestroyImmediate(existingPause.gameObject);
                }
                Transform existingIconToggle = hud.transform.Find("TileIconToggleButton");
                if (existingIconToggle != null)
                {
                    Object.DestroyImmediate(existingIconToggle.gameObject);
                }
                RectTransform hudRect = hud.GetComponent<RectTransform>();
                BoardHudController.CreateGlobalPauseButton(hudRect);
                BoardHudController.CreateTileIconToggleButton(hudRect);

                PauseOverlayView pauseOverlay = hud.GetComponentInChildren<PauseOverlayView>(true);
                if (pauseOverlay != null)
                {
                    pauseOverlay.ApplyArknightsStyle();
                }

                BoardHudController hudCtrl = hud.GetComponent<BoardHudController>();
                if (hudCtrl != null)
                {
                    hudCtrl.ApplyDicePanelArknightsStyle();
                }

                Selection.activeGameObject = view.gameObject;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[UI] Created white/black TopLeftPlayerCard with RedHood portrait in Map2.");
            }
            finally
            {
                if (opened && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
    }
}
