using System;
using System.Collections.Generic;
using System.IO;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.EditorTools
{
    public enum Map2NewBoardStyle
    {
        Legacy = 0,
        SchemeA_WhiteStone = 1,
        SchemeB_Obsidian = 2,
        SchemeC_SteppingStone = 3
    }

    /// <summary>
    /// Tactical &amp; Museum Board Platform Styles applied exclusively to Assets/Scenes/map2new.unity:
    /// - Scheme A: Arknights: Endfield Tactical White-Stone Board Platform &amp; Etched Geometric Icons
    /// - Scheme B: Museum Obsidian Precision Tabletop (dark honed obsidian plates, cool titanium frames, luminous icons &amp; obsidian plinth)
    /// - Legacy: Original colored cubes &amp; flat white icons
    /// Leaves Map2.unity and legacy Assets/Materials/Tile_*.mat untouched.
    /// </summary>
    public static class ApplyMap2TacticalBoardStyle
    {
        private const string Map2NewScenePath = "Assets/Scenes/map2new.unity";
        private const string TilesRootFolder = "Assets/Resources/GalleryStage/Tiles";
        private const string SchemeBFolder = TilesRootFolder + "/SchemeB";
        private const string SchemeCFolder = TilesRootFolder + "/SteppingStone";
        private const string IconsFolder = TilesRootFolder + "/Icons";
        private const string BeveledMeshAssetPath = TilesRootFolder + "/GalleryBeveledTile.asset";
        private const string SteppingStoneMeshAssetPath = SchemeCFolder + "/GallerySteppingStoneTile.asset";
        private const string TileShaderName = "ProjectArtOfAll/GalleryBoardTile";
        private const string IconShaderName = "ProjectArtOfAll/GalleryTileIcon";
        private const string GalleryStageSurfaceShaderName = "ProjectArtOfAll/GalleryStageSurface";
        private const string Map2NewVolumeProfilePath = "Assets/Settings/URP_Map2NewVolumeProfile.asset";
        private const int IconResolution = 512;

        // Column (high platform) vs Stepping-Stone (rises from Y=-4.25 meadow start up to Y=+0.63 atop tight border)
        private const float ColumnTileTopWorldY = 0.63f;
        private const float ColumnTileFootprint = 2.8125f;
        private const float ColumnTileHeight = 24.0f;
        private const float ColumnCenterDiscLocalY = -24.1f;
        private const float ColumnOuterBorderLocalY = -25.8f;
        private const float ColumnBorderWidth = 0.75f;
        private const float ColumnCapTrimWidth = 0.20f;
        private const float ColumnBorderCoveDrop = 0.24f;

        private const float SteppingStoneTopWorldY = 0.63f;     // final raised top Y (matches gameplay camera & standees)
        private const float SteppingStoneBorderTopY = 0.48f;    // white border sits 15cm directly beneath stepping stones
        private const float SteppingStoneStartTopY = -4.25f;    // opening frame starts seated in Y=-4.55 pit meadow
        private const float SteppingStoneRiseDistance = SteppingStoneTopWorldY - SteppingStoneStartTopY; // 4.88m
        private const float SteppingStoneBorderWidth = 0.26f;   // razor-clean 7cm white lip + 19cm dark titanium cap trim
        private const float SteppingStoneCapTrimWidth = 0.19f;
        private const float SteppingStoneBorderCoveDrop = 0.14f;
        private const float SteppingStoneFootprint = 2.97f;     // 97.8% of 3.0375m pitch -> crisp 6.75cm straight stone joints
        private const float SteppingStoneHeight = 0.72f;        // bottom at Y=-0.09 (57cm buried inside border, never floats)

        // Scheme C (Warm Architectural Limestone Stepping Stones on Lawn) Palette
        private static readonly Color SteppingLimestonePlate = new Color(0.945f, 0.944f, 0.928f, 1f);
        private static readonly Color SteppingHomePlate = new Color(0.962f, 0.958f, 0.938f, 1f);
        private static readonly Color SteppingBasaltMonsterPlate = new Color(0.165f, 0.182f, 0.215f, 1f);
        private static readonly Color SteppingBasaltWarpPlate = new Color(0.145f, 0.182f, 0.242f, 1f);
        private static readonly Color SteppingMossChassisColor = new Color(0.42f, 0.44f, 0.43f, 1f);
        private static readonly Color SteppingShadowTint = new Color(0.50f, 0.56f, 0.52f, 1f);

        // Tactical Palette (aligned with TopLeftPlayerCardView & GalleryOuterStage)
        private static readonly Color WhiteStonePlate = new Color(0.93f, 0.942f, 0.958f, 1f);
        private static readonly Color DarkObsidianPlate = new Color(0.165f, 0.185f, 0.225f, 1f);
        private static readonly Color DarkWarpPlate = new Color(0.145f, 0.175f, 0.235f, 1f);

        private static readonly Color InkDark = new Color(0.105f, 0.125f, 0.160f, 1f);
        private static readonly Color InkLight = new Color(0.89f, 0.93f, 0.98f, 1f);

        private static readonly Color ShopAmber = new Color(0.95f, 0.72f, 0.16f, 1f);
        private static readonly Color RewardCyan = new Color(0.04f, 0.65f, 0.92f, 1f);
        private static readonly Color EventViolet = new Color(0.49f, 0.37f, 0.89f, 1f);
        private static readonly Color MonsterCrimson = new Color(0.92f, 0.28f, 0.25f, 1f);
        private static readonly Color WarpGlacier = new Color(0.18f, 0.80f, 1.00f, 1f);

        private static readonly Color[] HomeSeatColors =
        {
            new Color(0.87f, 0.27f, 0.26f, 1f), // P1 Red
            new Color(0.92f, 0.70f, 0.16f, 1f), // P2 Yellow
            new Color(0.14f, 0.58f, 0.92f, 1f), // P3 Blue
            new Color(0.16f, 0.69f, 0.44f, 1f), // P4 Green
        };

        // Scheme B (Museum Obsidian Precision Tabletop) Palette
        private static readonly Color SchemeBShopPlate = new Color(0.175f, 0.188f, 0.215f, 1f);
        private static readonly Color SchemeBRewardPlate = new Color(0.170f, 0.192f, 0.225f, 1f);
        private static readonly Color SchemeBEventPlate = new Color(0.180f, 0.182f, 0.225f, 1f);
        private static readonly Color SchemeBMonsterPlate = new Color(0.125f, 0.132f, 0.155f, 1f);
        private static readonly Color SchemeBWarpPlate = new Color(0.120f, 0.152f, 0.215f, 1f);
        private static readonly Color SchemeBHomePlate = new Color(0.215f, 0.230f, 0.262f, 1f);
        private static readonly Color SchemeBNeutralPlate = new Color(0.175f, 0.190f, 0.220f, 1f);
        private static readonly Color SchemeBChassisColor = new Color(0.11f, 0.125f, 0.155f, 1f);
        private static readonly Color SchemeBShadowTint = new Color(0.42f, 0.49f, 0.60f, 1f);
        private static readonly Color SchemeBIconPrimary = new Color(0.90f, 0.94f, 0.99f, 1f);
        private static readonly Color SchemeBIconPrimaryEmission = new Color(0.24f, 0.28f, 0.35f, 1f);

        private static readonly Color SchemeBShopAmber = new Color(0.98f, 0.74f, 0.20f, 1f);
        private static readonly Color SchemeBRewardCyan = new Color(0.10f, 0.74f, 0.98f, 1f);
        private static readonly Color SchemeBEventViolet = new Color(0.62f, 0.46f, 0.98f, 1f);
        private static readonly Color SchemeBMonsterCrimson = new Color(0.96f, 0.26f, 0.24f, 1f);
        private static readonly Color SchemeBWarpGlacier = new Color(0.22f, 0.84f, 1.00f, 1f);

        public static Map2NewBoardStyle DetectCurrentBoardStyle()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid())
            {
                return Map2NewBoardStyle.Legacy;
            }

            GameObject boardGrid = FindRootObject(active, "Board_GridLayout");
            if (boardGrid == null)
            {
                return Map2NewBoardStyle.Legacy;
            }

            BoardTileView[] tiles = boardGrid.GetComponentsInChildren<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView tile = tiles[i];
                if (tile == null) continue;

                MeshRenderer mr = tile.GetComponent<MeshRenderer>();
                if (mr == null || mr.sharedMaterial == null) continue;

                string matName = mr.sharedMaterial.name;
                if (matName.StartsWith("MAT_TileC_", StringComparison.Ordinal))
                {
                    return Map2NewBoardStyle.SchemeC_SteppingStone;
                }

                if (matName.StartsWith("MAT_TileB_", StringComparison.Ordinal))
                {
                    return Map2NewBoardStyle.SchemeB_Obsidian;
                }

                if (matName.StartsWith("MAT_Tile_", StringComparison.Ordinal) &&
                    mr.sharedMaterial.shader != null &&
                    string.Equals(mr.sharedMaterial.shader.name, TileShaderName, StringComparison.Ordinal))
                {
                    return Map2NewBoardStyle.SchemeA_WhiteStone;
                }
            }

            return Map2NewBoardStyle.Legacy;
        }

        public static void ApplyFromMenu()
        {
            ApplyStyle(Map2NewBoardStyle.SchemeA_WhiteStone, regenerateIcons: false, capturePreviews: false);
        }

        public static void ApplyAndCaptureFromCommandLine()
        {
            ApplyStyle(Map2NewBoardStyle.SchemeA_WhiteStone, regenerateIcons: true, capturePreviews: true);
        }

        public static void ApplySchemeBFromMenu()
        {
            ApplyStyle(Map2NewBoardStyle.SchemeB_Obsidian, regenerateIcons: false, capturePreviews: false);
        }

        public static void ApplySchemeBAndCaptureFromCommandLine()
        {
            ApplyStyle(Map2NewBoardStyle.SchemeB_Obsidian, regenerateIcons: false, capturePreviews: true);
        }

        [MenuItem("Tools/Project Art of All/Apply Map2New Stepping Stone Meadow")]
        public static void ApplySteppingStoneFromMenu()
        {
            ApplyStyle(Map2NewBoardStyle.SchemeC_SteppingStone, regenerateIcons: false, capturePreviews: false);
        }

        public static void RestoreLegacyCandyTilesFromMenu()
        {
            ApplyStyle(Map2NewBoardStyle.Legacy, regenerateIcons: false, capturePreviews: false);
        }

        public static void ApplyStyle(Map2NewBoardStyle style, bool regenerateIcons = false, bool capturePreviews = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[TacticalBoard] Please exit Play Mode first.");
                return;
            }

            if (style == Map2NewBoardStyle.Legacy)
            {
                RestoreLegacyCandyTilesInternal();
                return;
            }

            ApplyTacticalStyleInternal(style, regenerateIcons, capturePreviews);
        }

        private static void RestoreLegacyCandyTilesInternal()
        {
            Scene active = SceneManager.GetActiveScene();
            Scene scene = string.Equals(active.path, Map2NewScenePath, StringComparison.OrdinalIgnoreCase)
                ? active
                : EditorSceneManager.OpenScene(Map2NewScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open {Map2NewScenePath}");
            }

            GameObject boardGrid = FindRootObject(scene, "Board_GridLayout");
            if (boardGrid == null)
            {
                throw new InvalidOperationException("Board_GridLayout not found in map2new.unity.");
            }

            Mesh cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            BoardTileView[] tiles = boardGrid.GetComponentsInChildren<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView tile = tiles[i];
                if (tile == null) continue;

                MeshFilter mf = tile.GetComponent<MeshFilter>();
                if (mf != null && cubeMesh != null)
                {
                    mf.sharedMesh = cubeMesh;
                    EditorUtility.SetDirty(mf);
                }

                RestoreColumnTileTransform(tile);

                MeshRenderer mr = tile.GetComponent<MeshRenderer>();
                Material legacyMat = ResolveLegacyTileMaterial(tile);
                if (mr != null && legacyMat != null)
                {
                    mr.sharedMaterial = legacyMat;
                    EditorUtility.SetDirty(mr);
                }

                Transform iconTr = tile.transform.Find(BoardTileIconVisual.TileIconObjectName);
                if (iconTr != null && BoardTileIconVisual.TryGetIconSpec(tile, out string matName, out _, out float scaleRatio))
                {
                    Material legacyIconMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{matName}.mat");
                    if (legacyIconMat != null)
                    {
                        BoardTileIconVisual.ApplyTileIcon(tile, legacyIconMat, scaleRatio);
                    }
                }

                EditorUtility.SetDirty(tile.gameObject);
            }

            BoardOuterBorder border = boardGrid.GetComponentInChildren<BoardOuterBorder>(true);
            if (border != null)
            {
                border.gameObject.SetActive(true);
                RestoreOuterBorderElevation(border);
                border.ConfigureDimensions(ColumnTileFootprint, ColumnBorderWidth, ColumnCapTrimWidth);
                Material legacyBorderMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/BoardOuterBorder.mat");
                border.ConfigureGalleryTrim(false, legacyBorderMat, null, null, ColumnBorderCoveDrop);
                EditorUtility.SetDirty(border);
                EditorUtility.SetDirty(border.gameObject);
            }

            SyncCenterDiscAndStandeesElevation(boardGrid, isSteppingStone: false);
            ConfigureBoardOpeningIntro(boardGrid, useMeadowRiseIntro: false);
            RestoreMeadowDepthIfNeeded(boardGrid);

            GameObject probeGo = FindRootObject(scene, "GalleryReflectionProbe");
            if (probeGo != null)
            {
                ReflectionProbe probe = probeGo.GetComponent<ReflectionProbe>();
                if (probe != null)
                {
                    probe.RenderProbe();
                }
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            SceneView.RepaintAll();
            Debug.Log("[TacticalBoard] Restored legacy colored cubes & flat white icons on map2new.unity.");
        }

        private static void ApplyTacticalStyleInternal(Map2NewBoardStyle style, bool regenerateIcons, bool capturePreviews)
        {
            bool isSchemeB = style == Map2NewBoardStyle.SchemeB_Obsidian;
            bool isSchemeC = style == Map2NewBoardStyle.SchemeC_SteppingStone;
            string logTag = isSchemeC
                ? "SteppingStone C"
                : (isSchemeB ? "TacticalBoard B" : "TacticalBoard A");

            EnsureFolder(TilesRootFolder);
            EnsureFolder(IconsFolder);
            if (isSchemeB)
            {
                EnsureFolder(SchemeBFolder);
            }

            if (isSchemeC)
            {
                EnsureFolder(SchemeCFolder);
            }

            Mesh sharedTileMesh = isSchemeC ? EnsureSteppingStoneTileMesh() : EnsureBeveledTileMesh();
            Dictionary<string, Texture2D> iconTextures = EnsureTacticalIconTextures(regenerateIcons);
            Dictionary<string, Material> tileMaterials = isSchemeC
                ? EnsureSteppingStoneTileMaterials()
                : (isSchemeB ? EnsureSchemeBTileMaterials() : EnsureTacticalTileMaterials());
            Dictionary<string, Material> iconMaterials = isSchemeB
                ? EnsureSchemeBIconMaterials(iconTextures)
                : EnsureTacticalIconMaterials(iconTextures);

            Scene active = SceneManager.GetActiveScene();
            Scene scene = string.Equals(active.path, Map2NewScenePath, StringComparison.OrdinalIgnoreCase)
                ? active
                : EditorSceneManager.OpenScene(Map2NewScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open {Map2NewScenePath}");
            }

            GameObject boardGrid = FindRootObject(scene, "Board_GridLayout");
            if (boardGrid == null)
            {
                throw new InvalidOperationException("Board_GridLayout not found in map2new.unity.");
            }

            BoardTileView[] tiles = boardGrid.GetComponentsInChildren<BoardTileView>(true);
            int updatedCount = 0;

            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView tile = tiles[i];
                if (tile == null) continue;

                MeshFilter mf = tile.GetComponent<MeshFilter>();
                if (mf != null && sharedTileMesh != null)
                {
                    mf.sharedMesh = sharedTileMesh;
                    EditorUtility.SetDirty(mf);
                }

                if (isSchemeC)
                {
                    ApplySteppingStoneTileTransform(tile);
                }
                else
                {
                    RestoreColumnTileTransform(tile);
                }

                string tileKey = ResolveTileKey(tile);
                MeshRenderer mr = tile.GetComponent<MeshRenderer>();
                if (mr != null && tileMaterials.TryGetValue(tileKey, out Material tileMat) && tileMat != null)
                {
                    mr.sharedMaterial = tileMat;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;
                    EditorUtility.SetDirty(mr);
                }

                if (BoardTileIconVisual.TryGetIconSpec(tile, out _, out _, out float scaleRatio) &&
                    iconMaterials.TryGetValue(tileKey, out Material iconMat) &&
                    iconMat != null)
                {
                    BoardTileIconVisual.ApplyTileIcon(tile, iconMat, scaleRatio);
                    Transform iconTr = tile.transform.Find(BoardTileIconVisual.TileIconObjectName);
                    if (iconTr != null)
                    {
                        EditorUtility.SetDirty(iconTr.gameObject);
                    }
                }

                EditorUtility.SetDirty(tile.gameObject);
                updatedCount++;
            }

            // Border & Meadow coordination
            BoardOuterBorder border = boardGrid.GetComponentInChildren<BoardOuterBorder>(true);
            if (isSchemeC)
            {
                // Tight architectural border hugged right against the 2.97m square stepping stones:
                // 0.26m total width with 0.19m dark titanium cap trim leaves a crisp 7cm stone reveal lip.
                if (border != null)
                {
                    border.gameObject.SetActive(true);
                    Vector3 bPos = border.transform.localPosition;
                    bPos.y = SteppingStoneBorderTopY - border.BorderHeight;
                    border.transform.localPosition = bPos;
                    EditorUtility.SetDirty(border.transform);

                    border.ConfigureDimensions(SteppingStoneFootprint, SteppingStoneBorderWidth, SteppingStoneCapTrimWidth);
                    Material titaniumMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryTitaniumTrim.mat");
                    Material plinthMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryPlinthUpper.mat")
                        ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryPlinthLower.mat");
                    Material coveMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryAccentLight.mat");
                    border.ConfigureGalleryTrim(true, plinthMat, titaniumMat, coveMat, SteppingStoneBorderCoveDrop);
                    EditorUtility.SetDirty(border);
                    EditorUtility.SetDirty(border.gameObject);
                }

                Transform shadowMaskTr = boardGrid.transform.Find(BoardCenterShadowMask.ObjectName);
                if (shadowMaskTr != null)
                {
                    shadowMaskTr.gameObject.SetActive(false);
                    EditorUtility.SetDirty(shadowMaskTr.gameObject);
                }

                Map2NewPitModeSwitcher.EnsureMeadowAssets(false, out Material turfMat, out Material grassMat);
                Transform meadowTr = boardGrid.transform.Find(BoardCenterMeadow.ObjectName);
                GameObject meadowGo;
                if (meadowTr == null)
                {
                    meadowGo = new GameObject(BoardCenterMeadow.ObjectName);
                    meadowGo.transform.SetParent(boardGrid.transform, false);
                    meadowGo.transform.localPosition = Vector3.zero;
                    meadowGo.transform.localRotation = Quaternion.identity;
                    meadowGo.transform.localScale = Vector3.one;
                }
                else
                {
                    meadowGo = meadowTr.gameObject;
                    meadowGo.SetActive(true);
                }

                BoardCenterMeadow meadow = meadowGo.GetComponent<BoardCenterMeadow>();
                if (meadow == null)
                {
                    meadow = meadowGo.AddComponent<BoardCenterMeadow>();
                }

                meadow.ConfigureMaterials(turfMat, grassMat);
                meadow.ApplySteppingStoneLawnPreset();
                EditorUtility.SetDirty(meadow);
                EditorUtility.SetDirty(meadowGo);

                SyncCenterDiscAndStandeesElevation(boardGrid, isSteppingStone: true);
                ConfigureBoardOpeningIntro(boardGrid, useMeadowRiseIntro: true);

                VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Map2NewVolumeProfilePath);
                if (profile != null && profile.TryGet(out ProjectArtOfAll.Rendering.EndfieldLightingVolume endfieldVol) && endfieldVol != null)
                {
                    // 保持深坑底石阶与草地通透明亮，仅保留极轻山谷空气感
                    endfieldVol.pitMistIntensity.Override(0.04f);
                    endfieldVol.pitMistTopY.Override(-3.8f);
                    endfieldVol.pitMistBottomY.Override(-8.5f);
                    EditorUtility.SetDirty(endfieldVol);
                    EditorUtility.SetDirty(profile);
                }
            }
            else
            {
                if (border != null)
                {
                    border.gameObject.SetActive(true);
                    RestoreOuterBorderElevation(border);
                    border.ConfigureDimensions(ColumnTileFootprint, ColumnBorderWidth, ColumnCapTrimWidth);
                    Material titaniumMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryTitaniumTrim.mat");
                    if (isSchemeB)
                    {
                        Material obsidianPlinthMat = EnsureSchemeBBorderPlinthMaterial();
                        Material coveLightMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryCoveLight.mat")
                            ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryAccentLight.mat");
                        border.ConfigureGalleryTrim(true, obsidianPlinthMat, titaniumMat, coveLightMat, ColumnBorderCoveDrop);
                    }
                    else
                    {
                        Material plinthMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryPlinthUpper.mat")
                            ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryPlinthLower.mat");
                        Material coveMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/GalleryStage/MAT_GalleryAccentLight.mat");
                        border.ConfigureGalleryTrim(true, plinthMat, titaniumMat, coveMat, ColumnBorderCoveDrop);
                    }

                    EditorUtility.SetDirty(border);
                    EditorUtility.SetDirty(border.gameObject);
                }

                SyncCenterDiscAndStandeesElevation(boardGrid, isSteppingStone: false);
                ConfigureBoardOpeningIntro(boardGrid, useMeadowRiseIntro: false);
                RestoreMeadowDepthIfNeeded(boardGrid);
            }

            // Refresh Reflection Probe so surrounding titanium/marble reflects the active board finish
            GameObject probeGo = FindRootObject(scene, "GalleryReflectionProbe");
            if (probeGo != null)
            {
                ReflectionProbe probe = probeGo.GetComponent<ReflectionProbe>();
                if (probe != null)
                {
                    probe.RenderProbe();
                }
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            SceneView.RepaintAll();

            if (capturePreviews)
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    string prefix = isSchemeB ? "_tmp/map2new-tactical-b" : "_tmp/map2new-tactical-a";
                    CaptureCameraPreview(mainCam, $"{prefix}-overview.png", mainCam.orthographicSize, 1920, 1080, logTag);
                    CaptureCameraPreview(mainCam, $"{prefix}-closeup.png", 11.5f, 1920, 1080, logTag);
                }
            }

            Debug.Log(isSchemeC
                ? $"[{logTag}] Applied uniform square sculpted limestone stepping stones ({SteppingStoneFootprint:F2}m) & tight architectural BoardOuterBorder ({SteppingStoneBorderWidth:F2}m) to {updatedCount} tiles on map2new.unity."
                : (isSchemeB
                    ? $"[{logTag}] Applied Museum Obsidian Precision Tabletop to {updatedCount} tiles, luminous etched icons, and obsidian BoardOuterBorder on map2new.unity."
                    : $"[{logTag}] Upgraded {updatedCount} tiles, etched geometric icons, and architectural BoardOuterBorder on map2new.unity."));
        }

        private static void ApplySteppingStoneTileTransform(BoardTileView tile)
        {
            Transform tr = tile.transform;
            Vector3 pos = tr.localPosition;
            pos.y = SteppingStoneTopWorldY - SteppingStoneHeight * 0.5f;
            tr.localPosition = pos;
            tr.localRotation = Quaternion.identity;
            tr.localScale = new Vector3(SteppingStoneFootprint, SteppingStoneHeight, SteppingStoneFootprint);

            BoxCollider box = tile.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.center = Vector3.zero;
                box.size = Vector3.one;
                EditorUtility.SetDirty(box);
            }

            tile.RefreshRestPose();
            EditorUtility.SetDirty(tr);
        }

        private static void RestoreColumnTileTransform(BoardTileView tile)
        {
            Transform tr = tile.transform;
            Vector3 pos = tr.localPosition;
            pos.y = ColumnTileTopWorldY - ColumnTileHeight * 0.5f;
            tr.localPosition = pos;
            tr.localRotation = Quaternion.identity;
            tr.localScale = new Vector3(ColumnTileFootprint, ColumnTileHeight, ColumnTileFootprint);

            BoxCollider box = tile.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.center = Vector3.zero;
                box.size = Vector3.one;
                EditorUtility.SetDirty(box);
            }

            tile.RefreshRestPose();
            EditorUtility.SetDirty(tr);
        }

        private static void SyncCenterDiscAndStandeesElevation(GameObject boardGrid, bool isSteppingStone)
        {
            if (boardGrid == null)
            {
                return;
            }

            float targetTileTopY = isSteppingStone ? SteppingStoneTopWorldY : ColumnTileTopWorldY;

            // 1. 中心柱 BoardCenterDisc（保持 localScale 不变，子物体 BoardCenterPhaseRing 自动贴顶跟随）
            Transform discTr = boardGrid.transform.Find(BoardCenterDisc.ObjectName);
            if (discTr != null)
            {
                Vector3 discPos = discTr.localPosition;
                discPos.y = isSteppingStone
                    ? SteppingStoneTopWorldY - Mathf.Abs(discTr.localScale.y)
                    : ColumnCenterDiscLocalY;
                discTr.localPosition = discPos;
                EditorUtility.SetDirty(discTr);
            }

            // 2. 4 个场景角色立牌 BoardPlayerToken 同步落到新地块顶面
            BoardPlayerToken[] tokens = boardGrid.GetComponentsInChildren<BoardPlayerToken>(true);
            for (int i = 0; i < tokens.Length; i++)
            {
                BoardPlayerToken token = tokens[i];
                if (token == null)
                {
                    continue;
                }

                Transform tr = token.transform;
                Vector3 pos = tr.localPosition;
                pos.y = targetTileTopY + Mathf.Abs(tr.localScale.y) * 0.5f + 0.01f;
                tr.localPosition = pos;
                EditorUtility.SetDirty(tr);
            }

            // 3. 回合高亮环默认顶面高度同步
            BoardTurnHighlightRig rig = boardGrid.GetComponentInChildren<BoardTurnHighlightRig>(true);
            if (rig != null)
            {
                SerializedObject so = new SerializedObject(rig);
                SerializedProperty topProp = so.FindProperty("defaultTileTopY");
                if (topProp != null)
                {
                    topProp.floatValue = targetTileTopY;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(rig);
                }
            }
        }

        private static void ConfigureBoardOpeningIntro(GameObject boardGrid, bool useMeadowRiseIntro)
        {
            if (boardGrid == null)
            {
                return;
            }

            BoardGameplayController controller = boardGrid.GetComponent<BoardGameplayController>();
            if (controller == null)
            {
                return;
            }

            SerializedObject so = new SerializedObject(controller);
            SerializedProperty riseFlag = so.FindProperty("riseFromMeadowIntro");
            SerializedProperty riseDist = so.FindProperty("meadowIntroRiseDistance");
            if (riseFlag != null)
            {
                riseFlag.boolValue = useMeadowRiseIntro;
            }

            if (riseDist != null)
            {
                riseDist.floatValue = SteppingStoneRiseDistance;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(controller);
        }

        private static void RestoreOuterBorderElevation(BoardOuterBorder border)
        {
            if (border == null)
            {
                return;
            }

            Vector3 pos = border.transform.localPosition;
            pos.y = ColumnOuterBorderLocalY;
            border.transform.localPosition = pos;
            EditorUtility.SetDirty(border.transform);
        }

        private static void RestoreMeadowDepthIfNeeded(GameObject boardGrid)
        {
            if (boardGrid == null)
            {
                return;
            }

            BoardCenterMeadow meadow = boardGrid.GetComponentInChildren<BoardCenterMeadow>(true);
            if (meadow != null && (meadow.BaseElevationY > -1.0f || meadow.MaxBladeHeight < 0.55f))
            {
                meadow.ApplyDeepPitMeadowPreset();
                EditorUtility.SetDirty(meadow);
            }
        }

        // ── 1) Precision 45-deg Beveled Architectural Tile Mesh ──────────────────────

        private static Mesh EnsureSteppingStoneTileMesh()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(SteppingStoneMeshAssetPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "GallerySteppingStoneTile" };
                PopulateSteppingStoneTileMesh(mesh);
                AssetDatabase.CreateAsset(mesh, SteppingStoneMeshAssetPath);
            }
            else
            {
                PopulateSteppingStoneTileMesh(mesh);
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        /// <summary>
        /// Builds a refined 2-tier sculpted square architectural stepping-stone slab mesh
        /// with strict unit bounds [-0.5, +0.5] in XZ and Y, calibrated for scale (2.97 x 0.72 x 2.97):
        /// - Top flat tread [-0.478, +0.478] at yTop=+0.500 with true 45-deg ~6.5cm chamfer down to yRim=+0.410
        /// - Crisp 11.5cm upper stone slab overhang rim at +-0.500 from yRim=+0.410 to yLip=+0.250
        /// - Subtle recessed shadow-reveal step inward to +-0.482 from yLip=+0.250 to yStep=+0.220
        /// - Tapered stone footing down to +-0.495 at yBot=-0.500 so slabs stay grounded during bounce.
        /// Object-space normals are pre-scaled by (2.97, 0.72, 2.97) so inverse-transpose yields exact world normals.
        /// </summary>
        private static void PopulateSteppingStoneTileMesh(Mesh mesh)
        {
            const float bXZ = 0.022f;       // 0.022 * 2.97 = 0.0653m horizontal bevel
            const float bY = 0.090f;        // 0.090 * 0.72 = 0.0648m vertical bevel -> exact 45-deg world bevel
            const float o = 0.500f;         // upper stone slab outer rim
            const float i = o - bXZ;        // 0.478f flat top tread half-extent
            const float s = 0.482f;         // recessed shadow reveal step inner half-extent
            const float f = 0.495f;         // slightly flared lower footing (strictly within [-0.5, +0.5])

            const float yTop = 0.500f;
            const float yRim = yTop - bY;   // +0.410f
            const float yLip = 0.250f;      // 11.5cm vertical upper slab face
            const float yStep = 0.220f;     // recessed shadow-reveal step bottom
            const float yBot = -0.500f;

            List<Vector3> verts = new List<Vector3>(180);
            List<Vector3> norms = new List<Vector3>(180);
            List<Vector2> uvs = new List<Vector2>(180);
            List<int> tris = new List<int>(270);

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int v = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                tris.Add(v); tris.Add(v + 2); tris.Add(v + 3);
            }

            void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                int v = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
            }

            // Convert desired world-space unit normal into object-space normal for non-uniform scale (2.97, 0.72, 2.97)
            Vector3 WorldToObjectNormal(float wx, float wy, float wz)
            {
                return new Vector3(
                    wx * SteppingStoneFootprint,
                    wy * SteppingStoneHeight,
                    wz * SteppingStoneFootprint).normalized;
            }

            // 1) Top flat tread (+Y) with exact [bXZ..1-bXZ] planar UVs
            Vector3 tNW = new Vector3(-i, yTop,  i);
            Vector3 tNE = new Vector3( i, yTop,  i);
            Vector3 tSE = new Vector3( i, yTop, -i);
            Vector3 tSW = new Vector3(-i, yTop, -i);

            AddQuad(
                tSW, tNW, tNE, tSE,
                Vector3.up,
                new Vector2(bXZ, bXZ),
                new Vector2(bXZ, 1f - bXZ),
                new Vector2(1f - bXZ, 1f - bXZ),
                new Vector2(1f - bXZ, bXZ));

            // 2) Crisp 45-deg top chamfer bevels & mitered corner facets
            Vector3 rN_W = new Vector3(-i, yRim,  o);
            Vector3 rN_E = new Vector3( i, yRim,  o);
            Vector3 rS_W = new Vector3(-i, yRim, -o);
            Vector3 rS_E = new Vector3( i, yRim, -o);
            Vector3 rE_N = new Vector3( o, yRim,  i);
            Vector3 rE_S = new Vector3( o, yRim, -i);
            Vector3 rW_N = new Vector3(-o, yRim,  i);
            Vector3 rW_S = new Vector3(-o, yRim, -i);

            Vector3 cNW = new Vector3(-o, yRim,  o);
            Vector3 cNE = new Vector3( o, yRim,  o);
            Vector3 cSE = new Vector3( o, yRim, -o);
            Vector3 cSW = new Vector3(-o, yRim, -o);

            Vector3 nBN = WorldToObjectNormal(0f, 1f, 1f);
            Vector3 nBS = WorldToObjectNormal(0f, 1f, -1f);
            Vector3 nBE = WorldToObjectNormal(1f, 1f, 0f);
            Vector3 nBW = WorldToObjectNormal(-1f, 1f, 0f);

            AddQuad(tNW, rN_W, rN_E, tNE, nBN, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tSE, rS_E, rS_W, tSW, nBS, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tNE, rE_N, rE_S, tSE, nBE, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tSW, rW_S, rW_N, tNW, nBW, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            Vector3 nCNW = WorldToObjectNormal(-1f, 1.15f, 1f);
            Vector3 nCNE = WorldToObjectNormal(1f, 1.15f, 1f);
            Vector3 nCSE = WorldToObjectNormal(1f, 1.15f, -1f);
            Vector3 nCSW = WorldToObjectNormal(-1f, 1.15f, -1f);

            AddTri(tNW, rW_N, cNW, nCNW, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tNW, cNW, rN_W, nCNW, Vector2.zero, Vector2.one, Vector2.right);
            AddTri(tNE, rN_E, cNE, nCNE, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tNE, cNE, rE_N, nCNE, Vector2.zero, Vector2.one, Vector2.right);
            AddTri(tSE, rE_S, cSE, nCSE, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tSE, cSE, rS_E, nCSE, Vector2.zero, Vector2.one, Vector2.right);
            AddTri(tSW, rS_W, cSW, nCSW, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tSW, cSW, rW_S, nCSW, Vector2.zero, Vector2.one, Vector2.right);

            // 3) Upper stone slab vertical overhang rim (yRim -> yLip at +-0.500)
            Vector3 lNW = new Vector3(-o, yLip,  o);
            Vector3 lNE = new Vector3( o, yLip,  o);
            Vector3 lSE = new Vector3( o, yLip, -o);
            Vector3 lSW = new Vector3(-o, yLip, -o);

            AddQuad(cNW, lNW, lNE, cNE, Vector3.forward, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cSE, lSE, lSW, cSW, Vector3.back,    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cNE, lNE, lSE, cSE, Vector3.right,   Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cSW, lSW, lNW, cNW, Vector3.left,    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            // 4) Recessed shadow-reveal under-cut step (yLip +-0.500 -> yStep +-0.482)
            Vector3 sNW = new Vector3(-s, yStep,  s);
            Vector3 sNE = new Vector3( s, yStep,  s);
            Vector3 sSE = new Vector3( s, yStep, -s);
            Vector3 sSW = new Vector3(-s, yStep, -s);

            float stepRunW = (o - s) * SteppingStoneFootprint;
            float stepDropW = (yLip - yStep) * SteppingStoneHeight;
            Vector3 nStepN = WorldToObjectNormal(0f, -stepRunW,  stepDropW);
            Vector3 nStepS = WorldToObjectNormal(0f, -stepRunW, -stepDropW);
            Vector3 nStepE = WorldToObjectNormal( stepDropW, -stepRunW, 0f);
            Vector3 nStepW = WorldToObjectNormal(-stepDropW, -stepRunW, 0f);

            AddQuad(lNW, sNW, sNE, lNE, nStepN, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(lSE, sSE, sSW, lSW, nStepS, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(lNE, sNE, sSE, lSE, nStepE, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(lSW, sSW, sNW, lNW, nStepW, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            // 5) Lower stone footing with subtle outward flare (yStep +-0.482 -> yBot +-0.495)
            Vector3 bNW = new Vector3(-f, yBot,  f);
            Vector3 bNE = new Vector3( f, yBot,  f);
            Vector3 bSE = new Vector3( f, yBot, -f);
            Vector3 bSW = new Vector3(-f, yBot, -f);

            float footFlareW = (f - s) * SteppingStoneFootprint;
            float footDropW = (yStep - yBot) * SteppingStoneHeight;
            Vector3 nFootN = WorldToObjectNormal(0f, footFlareW,  footDropW);
            Vector3 nFootS = WorldToObjectNormal(0f, footFlareW, -footDropW);
            Vector3 nFootE = WorldToObjectNormal( footDropW, footFlareW, 0f);
            Vector3 nFootW = WorldToObjectNormal(-footDropW, footFlareW, 0f);

            AddQuad(sNW, bNW, bNE, sNE, nFootN, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(sSE, bSE, bSW, sSW, nFootS, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(sNE, bNE, bSE, sSE, nFootE, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(sSW, bSW, bNW, sNW, nFootW, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            // 6) Bottom cap (-Y)
            AddQuad(bSW, bSE, bNE, bNW, Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        private static Mesh EnsureBeveledTileMesh()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(BeveledMeshAssetPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "GalleryBeveledTile" };
                PopulateBeveledTileMesh(mesh);
                AssetDatabase.CreateAsset(mesh, BeveledMeshAssetPath);
            }
            else
            {
                PopulateBeveledTileMesh(mesh);
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        /// <summary>
        /// Builds a unit-bounds [-0.5, +0.5] column mesh with a true 45-deg ~7.3cm world chamfer
        /// calibrated for map2new's tile scale (2.8125 x 24 x 2.8125).
        /// Top Y remains exactly +0.5 so standees, orbit rings, and colliders need zero offset changes.
        /// </summary>
        private static void PopulateBeveledTileMesh(Mesh mesh)
        {
            const float bXZ = 0.026f;    // 0.026 * 2.8125 = 0.073m horizontal chamfer
            const float bY = 0.00305f;   // 0.00305 * 24.0 = 0.073m vertical chamfer -> exact 45-deg bevel!

            const float o = 0.5f;
            const float i = o - bXZ;
            const float yTop = 0.5f;
            const float yRim = 0.5f - bY;
            const float yBot = -0.5f;

            List<Vector3> verts = new List<Vector3>(120);
            List<Vector3> norms = new List<Vector3>(120);
            List<Vector2> uvs = new List<Vector2>(120);
            List<int> tris = new List<int>(180);

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int v = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                tris.Add(v); tris.Add(v + 2); tris.Add(v + 3);
            }

            void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                int v = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
            }

            // Top flat square (+Y) with exact [0..1] planar UVs (inset cleanly inside bevel)
            Vector3 tNW = new Vector3(-i, yTop,  i);
            Vector3 tNE = new Vector3( i, yTop,  i);
            Vector3 tSE = new Vector3( i, yTop, -i);
            Vector3 tSW = new Vector3(-i, yTop, -i);

            AddQuad(
                tSW, tNW, tNE, tSE,
                Vector3.up,
                new Vector2(bXZ, bXZ),
                new Vector2(bXZ, 1f - bXZ),
                new Vector2(1f - bXZ, 1f - bXZ),
                new Vector2(1f - bXZ, bXZ));

            // Rim points at yRim along outer edge
            Vector3 rN_W = new Vector3(-i, yRim,  o);
            Vector3 rN_E = new Vector3( i, yRim,  o);
            Vector3 rS_W = new Vector3(-i, yRim, -o);
            Vector3 rS_E = new Vector3( i, yRim, -o);
            Vector3 rE_N = new Vector3( o, yRim,  i);
            Vector3 rE_S = new Vector3( o, yRim, -i);
            Vector3 rW_N = new Vector3(-o, yRim,  i);
            Vector3 rW_S = new Vector3(-o, yRim, -i);

            // Outer corner points at yRim (sharp mitered 45-deg corners)
            Vector3 cNW = new Vector3(-o, yRim,  o);
            Vector3 cNE = new Vector3( o, yRim,  o);
            Vector3 cSE = new Vector3( o, yRim, -o);
            Vector3 cSW = new Vector3(-o, yRim, -o);

            // 4 Side Bevel Faces (exact 45-deg world normal)
            Vector3 nBN = new Vector3(0f, 1f, 1f).normalized;
            Vector3 nBS = new Vector3(0f, 1f, -1f).normalized;
            Vector3 nBE = new Vector3(1f, 1f, 0f).normalized;
            Vector3 nBW = new Vector3(-1f, 1f, 0f).normalized;

            AddQuad(tNW, rN_W, rN_E, tNE, nBN, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tSE, rS_E, rS_W, tSW, nBS, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tNE, rE_N, rE_S, tSE, nBE, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(tSW, rW_S, rW_N, tNW, nBW, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            // 4 Mitered Corner Bevel Facets (split cleanly into two triangles per corner meeting outer corner point)
            Vector3 nCNW = new Vector3(-1f, 1.15f, 1f).normalized;
            Vector3 nCNE = new Vector3(1f, 1.15f, 1f).normalized;
            Vector3 nCSE = new Vector3(1f, 1.15f, -1f).normalized;
            Vector3 nCSW = new Vector3(-1f, 1.15f, -1f).normalized;

            AddTri(tNW, rW_N, cNW, nCNW, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tNW, cNW, rN_W, nCNW, Vector2.zero, Vector2.one, Vector2.right);

            AddTri(tNE, rN_E, cNE, nCNE, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tNE, cNE, rE_N, nCNE, Vector2.zero, Vector2.one, Vector2.right);

            AddTri(tSE, rE_S, cSE, nCSE, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tSE, cSE, rS_E, nCSE, Vector2.zero, Vector2.one, Vector2.right);

            AddTri(tSW, rS_W, cSW, nCSW, Vector2.zero, Vector2.up, Vector2.one);
            AddTri(tSW, cSW, rW_S, nCSW, Vector2.zero, Vector2.one, Vector2.right);

            // 4 Full Vertical Side Walls (clockwise outward winding from yBot up to yRim)
            Vector3 bNW = new Vector3(-o, yBot,  o);
            Vector3 bNE = new Vector3( o, yBot,  o);
            Vector3 bSE = new Vector3( o, yBot, -o);
            Vector3 bSW = new Vector3(-o, yBot, -o);

            AddQuad(cNW, bNW, bNE, cNE, Vector3.forward, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cSE, bSE, bSW, cSW, Vector3.back,    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cNE, bNE, bSE, cSE, Vector3.right,   Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            AddQuad(cSW, bSW, bNW, cNW, Vector3.left,    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);

            // Bottom Cap (-Y)
            AddQuad(bSW, bSE, bNE, bNW, Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        // ── 2) Dual-Channel Supersampled 512px SDF Geometric Tactical Icons ──────────

        private static Dictionary<string, Texture2D> EnsureTacticalIconTextures(bool forceRegenerate)
        {
            string[] keys =
            {
                "Shop", "Reward", "Event", "Monster", "Warp",
                "Home_1", "Home_2", "Home_3", "Home_4"
            };

            List<string> toImport = new List<string>();
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                string pngPath = $"{IconsFolder}/TEX_Icon_{key}.png";
                if (forceRegenerate || !File.Exists(pngPath))
                {
                    GenerateIconPng(key, pngPath, IconResolution);
                    toImport.Add(pngPath);
                }
            }

            if (toImport.Count > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                for (int i = 0; i < toImport.Count; i++)
                {
                    ConfigureIconImporter(toImport[i]);
                }
            }

            Dictionary<string, Texture2D> result = new Dictionary<string, Texture2D>(keys.Length);
            for (int i = 0; i < keys.Length; i++)
            {
                string pngPath = $"{IconsFolder}/TEX_Icon_{keys[i]}.png";
                result[keys[i]] = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            }

            return result;
        }

        private static void ConfigureIconImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; } // Linear R/G/A masks!
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.maxTextureSize < IconResolution) { importer.maxTextureSize = IconResolution; dirty = true; }
            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static void GenerateIconPng(string key, string assetPath, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            Color32[] pixels = new Color32[size * size];

            const int ss = 3; // 3x3 supersampling for razor-sharp anti-aliased vector edges
            float aa = string.Equals(key, "Warp", StringComparison.Ordinal) ? 0.0065f : 0.008f;
            float invSize = 2f / size;
            float invSamples = 1f / (ss * ss);

            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    float accP = 0f;
                    float accA = 0f;

                    for (int sy = 0; sy < ss; sy++)
                    {
                        float y = ((py + (sy + 0.5f) / ss) * invSize) - 1f;
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float x = ((px + (sx + 0.5f) / ss) * invSize) - 1f;
                            EvaluateIconSdf(key, new Vector2(x, y), out float dPrimary, out float dAccent);
                            float covP = SmoothCoverage(dPrimary, aa);
                            float covA = SmoothCoverage(dAccent, aa);
                            accP += covP;
                            accA += covA;
                        }
                    }

                    float pMask = Mathf.Clamp01(accP * invSamples);
                    float aMask = Mathf.Clamp01(accA * invSamples);
                    // Accent wins cleanly over primary where they meet
                    float primaryClean = Mathf.Clamp01(pMask * (1f - aMask));
                    float alpha = Mathf.Clamp01(Mathf.Max(pMask, aMask));

                    pixels[py * size + px] = new Color32(
                        (byte)Mathf.RoundToInt(primaryClean * 255f),
                        (byte)Mathf.RoundToInt(aMask * 255f),
                        0,
                        (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void EvaluateIconSdf(string key, Vector2 p, out float dPrimary, out float dAccent)
        {
            dPrimary = 10f;
            dAccent = 10f;

            switch (key)
            {
                case "Shop":
                {
                    // Endfield Tactical Supply Cart + Inlaid Amber Currency Shard ("买买买"):
                    // Sharp mitered industrial chassis, 3 slanted amber cargo bars, and dark-bezel gold shard emblem
                    Vector2 q = p + new Vector2(0.015f, 0.025f);

                    // 1) Mitered push-handle grip (collinearly joins rear spine at outer corner (-0.460, 0.450))
                    float grip = SdConvexQuad(
                        q,
                        new Vector2(-0.675f, 0.365f),
                        new Vector2(-0.415f, 0.365f),
                        new Vector2(-0.385f, 0.450f),
                        new Vector2(-0.645f, 0.450f));

                    // 2) Slanted rear structural spine (slope dx/dy = -0.3582)
                    float spine = SdConvexQuad(
                        q,
                        new Vector2(-0.220f, -0.220f),
                        new Vector2(-0.126f, -0.220f),
                        new Vector2(-0.366f,  0.450f),
                        new Vector2(-0.460f,  0.450f));

                    // 3) Symmetric mitered basket frame (outer quad minus inner aperture for razor-sharp corners)
                    float basketOuter = SdConvexQuad(
                        q,
                        new Vector2(-0.220f, -0.220f),
                        new Vector2( 0.480f, -0.220f),
                        new Vector2( 0.654f,  0.265f),
                        new Vector2(-0.394f,  0.265f));
                    float basketInner = SdConvexQuad(
                        q,
                        new Vector2(-0.145f, -0.132f),
                        new Vector2( 0.415f, -0.132f),
                        new Vector2( 0.530f,  0.180f),
                        new Vector2(-0.260f,  0.180f));
                    float basketFrame = Mathf.Max(basketOuter, -basketInner);

                    // 4) Z-undercarriage strut & lower axle rail
                    float underDiag = SdConvexQuad(
                        q,
                        new Vector2(-0.305f, -0.378f),
                        new Vector2(-0.210f, -0.378f),
                        new Vector2(-0.126f, -0.220f),
                        new Vector2(-0.220f, -0.220f));
                    float underRail = SdConvexQuad(
                        q,
                        new Vector2(-0.305f, -0.378f),
                        new Vector2( 0.500f, -0.378f),
                        new Vector2( 0.530f, -0.295f),
                        new Vector2(-0.275f, -0.295f));

                    // 5) Twin mechanical wheels (solid dark tires; amber hubs punch cleanly via dAccent)
                    Vector2 wheelLCenter = new Vector2(-0.155f, -0.538f);
                    Vector2 wheelRCenter = new Vector2( 0.375f, -0.538f);
                    float wheelL = SdCircle(q, wheelLCenter, 0.120f);
                    float wheelR = SdCircle(q, wheelRCenter, 0.120f);

                    // 6) Solid dark diamond bezel hovering above basket mouth (zero white-fringe seam with shardCore)
                    Vector2 shardCenter = new Vector2(0.135f, 0.510f);
                    float shardBezel = SdDiamond(q - shardCenter, new Vector2(0.192f, 0.192f));

                    dPrimary = MinAll(grip, spine, basketFrame, underDiag, underRail, wheelL, wheelR, shardBezel);

                    // Accent (ShopAmber): 3 slanted supply/card cargo bars + inlaid currency shard + wheel hubs
                    float cargoEnv = basketInner + 0.040f;
                    float slot1 = Mathf.Abs((q.x - 0.020f) - (q.y * 0.22f)) - 0.028f;
                    float slot2 = Mathf.Abs((q.x - 0.250f) - (q.y * 0.22f)) - 0.028f;
                    float cargoBars = Mathf.Max(cargoEnv, Mathf.Max(-slot1, -slot2));

                    float shardCore = SdDiamond(q - shardCenter, new Vector2(0.122f, 0.122f));
                    float hubL = SdCircle(q, wheelLCenter, 0.050f);
                    float hubR = SdCircle(q, wheelRCenter, 0.050f);

                    dAccent = MinAll(cargoBars, shardCore, hubL, hubR);
                    break;
                }

                case "Reward":
                {
                    // Open Tactical Relic Coffer + Bursting 4-Pointed Astral Star ("随机珍宝二选一")
                    Vector2 ap = new Vector2(Mathf.Abs(p.x), p.y);

                    // 1) Lower grounded architectural treasure coffer hull (sharp trapezoid, y in [-0.58, -0.06])
                    float bodyTrap = SdTrapezoid(p - new Vector2(0f, -0.32f), 0.45f, 0.54f, 0.26f);
                    float bodyFrame = Mathf.Abs(bodyTrap) - 0.048f;

                    // Crisp center notch along the top rim for the inlaid cyan clasp gem
                    float claspNotch = SdChamferBox(p - new Vector2(0f, -0.07f), new Vector2(0.145f, 0.130f), 0.042f);
                    bodyFrame = Mathf.Max(bodyFrame, -claspNotch);

                    // Twin vertical chest armor bands + flush grounded bottom plinth inside the hull
                    float vStraps = Mathf.Max(SdBox(ap - new Vector2(0.24f, -0.32f), new Vector2(0.036f, 0.26f)), bodyTrap);
                    float baseLip = Mathf.Max(SdBox(p - new Vector2(0f, -0.53f), new Vector2(0.46f, 0.045f)), bodyTrap);

                    // 2) Hinged opened vault lid canopy flared cleanly above the chest rim (y in [+0.08, +0.48])
                    float lidTrap = SdTrapezoid(p - new Vector2(0f, 0.28f), 0.60f, 0.45f, 0.20f);
                    float lidFrame = Mathf.Abs(lidTrap) - 0.046f;
                    float lidUnderCut = SdBox(p - new Vector2(0f, 0.06f), new Vector2(0.49f, 0.095f));
                    float starHalo = SdStar4(p - new Vector2(0f, 0.38f), 0.45f, 0.34f);
                    float lidOpen = Mathf.Max(lidFrame, -Mathf.Min(lidUnderCut, starHalo));

                    dPrimary = MinAll(bodyFrame, vStraps, baseLip, lidOpen);

                    // 3) Luminous Cyan Accent Core (RewardCyan):
                    // Hero 4-pointed concave astral star soaring out of the opened coffer
                    float heroStar = SdStar4(p - new Vector2(0f, 0.38f), 0.36f, 0.31f);

                    // Twin outward-upward radiant loot beams bursting from the open chest mouth
                    Vector2 rayP = Rotate2D(ap - new Vector2(0.31f, 0.14f), 0.46f);
                    float lootRays = Mathf.Max(SdChamferBox(rayP, new Vector2(0.035f, 0.115f), 0.017f), -starHalo);

                    // Chamfered cyan clasp gem seated on the chest top rim (with crisp gap beneath star tip)
                    float rimClasp = SdChamferBox(p - new Vector2(0f, -0.11f), new Vector2(0.092f, 0.088f), 0.036f);

                    dAccent = MinAll(heroStar, lootRays, rimClasp);
                    break;
                }

                case "Event":
                {
                    // Tactical Diamond Signal Frame + Razor-Sharp Geometric '!' Pylon
                    float outerFrame = Mathf.Abs(SdDiamond(p, new Vector2(0.56f, 0.56f))) - 0.043f;
                    // Open left/right chevron brackets
                    float leftChevA = SdSegment(p, new Vector2(-0.57f, 0.17f), new Vector2(-0.70f, 0f)) - 0.030f;
                    float leftChevB = SdSegment(p, new Vector2(-0.70f, 0f), new Vector2(-0.57f, -0.17f)) - 0.030f;
                    float rightChevA = SdSegment(p, new Vector2(0.57f, 0.17f), new Vector2(0.70f, 0f)) - 0.030f;
                    float rightChevB = SdSegment(p, new Vector2(0.70f, 0f), new Vector2(0.57f, -0.17f)) - 0.030f;
                    dPrimary = MinAll(outerFrame, leftChevA, leftChevB, rightChevA, rightChevB);

                    // Crisp angular exclamation bar + diamond dot
                    float bar = SdChamferBox(p - new Vector2(0f, 0.10f), new Vector2(0.075f, 0.24f), 0.032f);
                    float dot = SdDiamond(p - new Vector2(0f, -0.27f), new Vector2(0.102f, 0.102f));
                    dAccent = Mathf.Min(bar, dot);
                    break;
                }

                case "Monster":
                {
                    // Crossed Tactical Dual-Blades + Angular Target Reticle (on dark gunmetal combat tile)
                    float blade1 = SdSegment(p, new Vector2(-0.42f, -0.42f), new Vector2(0.42f, 0.42f)) - 0.042f;
                    float blade2 = SdSegment(p, new Vector2(-0.42f, 0.42f), new Vector2(0.42f, -0.42f)) - 0.042f;
                    // Precision cross-guards near lower ends of blades
                    float guard1 = SdSegment(p, new Vector2(-0.34f, -0.16f), new Vector2(-0.16f, -0.34f)) - 0.026f;
                    float guard2 = SdSegment(p, new Vector2(0.34f, -0.16f), new Vector2(0.16f, -0.34f)) - 0.026f;

                    // Outer 4 directional reticle ticks
                    float tTop = SdSegment(p, new Vector2(0f, 0.46f), new Vector2(0f, 0.60f)) - 0.024f;
                    float tBot = SdSegment(p, new Vector2(0f, -0.46f), new Vector2(0f, -0.60f)) - 0.024f;
                    float tLft = SdSegment(p, new Vector2(-0.46f, 0f), new Vector2(-0.60f, 0f)) - 0.024f;
                    float tRgt = SdSegment(p, new Vector2(0.46f, 0f), new Vector2(0.60f, 0f)) - 0.024f;
                    dPrimary = MinAll(blade1, blade2, guard1, guard2, tTop, tBot, tLft, tRgt);

                    // Crimson central hazard diamond + sharp inner edge accent
                    float core = SdDiamond(p, new Vector2(0.17f, 0.17f));
                    float outerHazard = Mathf.Abs(SdDiamond(p, new Vector2(0.31f, 0.31f))) - 0.020f;
                    dAccent = Mathf.Min(core, outerHazard);
                    break;
                }

                case "Warp":
                {
                    // Endfield Architectural Dual-Anchor Phase Shift ("落点在随机其他的传送地块"):
                    // 100% straight/45-deg opposing transfer arrows + central cyan phase-rift diamond & anchor nodes
                    // Strictly inside safe zone (r <= 0.54) inside GalleryBoardTile's r=0.67..0.75 calibration ring
                    Vector2 q = p * 1.32f;
                    Vector2 mq = -q;

                    // 1) Upper arrow pointing RIGHT (+X) at y = +0.22
                    float shaftTop = SdConvexQuad(
                        q,
                        new Vector2(-0.31f, 0.175f),
                        new Vector2( 0.15f, 0.175f),
                        new Vector2( 0.15f, 0.265f),
                        new Vector2(-0.36f, 0.265f));
                    float headTop = SdTriangle(
                        q,
                        new Vector2(0.11f, 0.068f),
                        new Vector2(0.42f, 0.220f),
                        new Vector2(0.11f, 0.372f));
                    float notchTop = SdTriangle(
                        q,
                        new Vector2(0.07f, 0.145f),
                        new Vector2(0.20f, 0.220f),
                        new Vector2(0.07f, 0.295f));
                    float arrowTop = Mathf.Min(shaftTop, Mathf.Max(headTop, -notchTop));

                    // 2) Lower arrow pointing LEFT (-X) at y = -0.22 (exact 180-deg symmetry)
                    float shaftBot = SdConvexQuad(
                        mq,
                        new Vector2(-0.31f, 0.175f),
                        new Vector2( 0.15f, 0.175f),
                        new Vector2( 0.15f, 0.265f),
                        new Vector2(-0.36f, 0.265f));
                    float headBot = SdTriangle(
                        mq,
                        new Vector2(0.11f, 0.068f),
                        new Vector2(0.42f, 0.220f),
                        new Vector2(0.11f, 0.372f));
                    float notchBot = SdTriangle(
                        mq,
                        new Vector2(0.07f, 0.145f),
                        new Vector2(0.20f, 0.220f),
                        new Vector2(0.07f, 0.295f));
                    float arrowBot = Mathf.Min(shaftBot, Mathf.Max(headBot, -notchBot));

                    // 3) Crisp architectural framing caps top & bottom
                    float capTop = SdBox(q - new Vector2(0f,  0.44f), new Vector2(0.18f, 0.028f));
                    float capBot = SdBox(q - new Vector2(0f, -0.44f), new Vector2(0.18f, 0.028f));

                    dPrimary = MinAll(arrowTop, arrowBot, capTop, capBot);

                    // 4) Accent (WarpGlacier): Central glowing phase-rift diamond + rift bars + outer anchor diamonds
                    float centerRift = SdDiamond(q, new Vector2(0.118f, 0.118f));
                    float barL = SdBox(q - new Vector2(-0.245f, 0f), new Vector2(0.082f, 0.028f));
                    float barR = SdBox(q - new Vector2( 0.245f, 0f), new Vector2(0.082f, 0.028f));
                    float anchorL = SdDiamond(q - new Vector2(-0.485f,  0.220f), new Vector2(0.068f, 0.068f));
                    float anchorR = SdDiamond(q - new Vector2( 0.485f, -0.220f), new Vector2(0.068f, 0.068f));

                    dAccent = MinAll(centerRift, barL, barR, anchorL, anchorR);
                    break;
                }

                default:
                {
                    // Home_1 .. Home_4: Architectural Deployment Anchor Pad + Seat Index Bars (1..4)
                    int seat = 1;
                    if (key.Length > 0 && char.IsDigit(key[key.Length - 1]))
                    {
                        seat = Mathf.Clamp(key[key.Length - 1] - '0', 1, 4);
                    }

                    // Upper crisp architectural house chevron + base platform line
                    float roofL = SdSegment(p, new Vector2(-0.34f, 0.06f), new Vector2(0f, 0.38f)) - 0.038f;
                    float roofR = SdSegment(p, new Vector2(0f, 0.38f), new Vector2(0.34f, 0.06f)) - 0.038f;
                    float baseLine = SdSegment(p, new Vector2(-0.34f, -0.14f), new Vector2(0.34f, -0.14f)) - 0.028f;
                    float wallL = SdSegment(p, new Vector2(-0.24f, 0.12f), new Vector2(-0.24f, -0.14f)) - 0.026f;
                    float wallR = SdSegment(p, new Vector2(0.24f, 0.12f), new Vector2(0.24f, -0.14f)) - 0.026f;
                    dPrimary = MinAll(roofL, roofR, baseLine, wallL, wallR);

                    // Accent seat anchor diamond inside chevron + crisp segmented seat index pips (1..4) underneath
                    float anchorCore = SdDiamond(p - new Vector2(0f, 0.06f), new Vector2(0.105f, 0.105f));
                    float pips = 10f;
                    float spacing = 0.16f;
                    float startX = -0.5f * (seat - 1) * spacing;
                    for (int s = 0; s < seat; s++)
                    {
                        float cx = startX + s * spacing;
                        float bar = SdBox(p - new Vector2(cx, -0.34f), new Vector2(0.038f, 0.095f));
                        pips = Mathf.Min(pips, bar);
                    }

                    dAccent = Mathf.Min(anchorCore, pips);
                    break;
                }
            }
        }

        // ── 3) Scheme-A & Scheme-B Architectural Tile & Etched Icon Materials ────────

        private static Dictionary<string, Material> EnsureTacticalTileMaterials()
        {
            Shader tileShader = Shader.Find(TileShaderName);
            if (tileShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {TileShaderName}");
            }

            Dictionary<string, Material> map = new Dictionary<string, Material>();

            map["Shop"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Shop", tileShader,
                plateColor: WhiteStonePlate,
                accentColor: ShopAmber,
                accentGlow: new Color(0.28f, 0.20f, 0.04f, 1f),
                frameColor: new Color(0.16f, 0.19f, 0.24f, 1f),
                frameOpacity: 0.48f,
                cornerStyle: 0f,
                smoothness: 0.38f);

            map["Reward"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Reward", tileShader,
                plateColor: WhiteStonePlate,
                accentColor: RewardCyan,
                accentGlow: new Color(0.02f, 0.24f, 0.36f, 1f),
                frameColor: new Color(0.16f, 0.19f, 0.24f, 1f),
                frameOpacity: 0.48f,
                cornerStyle: 0f,
                smoothness: 0.38f);

            map["Event"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Event", tileShader,
                plateColor: WhiteStonePlate,
                accentColor: EventViolet,
                accentGlow: new Color(0.18f, 0.12f, 0.34f, 1f),
                frameColor: new Color(0.16f, 0.19f, 0.24f, 1f),
                frameOpacity: 0.48f,
                cornerStyle: 0f,
                smoothness: 0.38f);

            // Monster: inverted dark obsidian-gunmetal plate + Endfield crimson caution stripes
            map["Monster"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Monster", tileShader,
                plateColor: DarkObsidianPlate,
                accentColor: MonsterCrimson,
                accentGlow: new Color(1.15f, 0.24f, 0.20f, 1f),
                frameColor: new Color(0.46f, 0.50f, 0.58f, 1f),
                frameOpacity: 0.62f,
                cornerStyle: 1f,
                smoothness: 0.36f);

            // Warp: deep slate-navy plate + luminous glacier cyan calibration ring
            map["Warp"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Warp", tileShader,
                plateColor: DarkWarpPlate,
                accentColor: WarpGlacier,
                accentGlow: new Color(0.24f, 1.05f, 1.45f, 1f),
                frameColor: new Color(0.42f, 0.56f, 0.70f, 1f),
                frameOpacity: 0.60f,
                cornerStyle: 2f,
                smoothness: 0.38f);

            // Home 1..4: white architectural deployment pads with seat-colored double corner anchors
            for (int s = 0; s < 4; s++)
            {
                Color seatCol = HomeSeatColors[s];
                map[$"Home_{s + 1}"] = ConfigureTileMaterial(TilesRootFolder, $"MAT_Tile_Home_{s + 1}", tileShader,
                    plateColor: new Color(0.945f, 0.955f, 0.970f, 1f),
                    accentColor: seatCol,
                    accentGlow: new Color(seatCol.r * 0.28f, seatCol.g * 0.28f, seatCol.b * 0.28f, 1f),
                    frameColor: new Color(0.16f, 0.19f, 0.24f, 1f),
                    frameOpacity: 0.44f,
                    cornerStyle: 3f,
                    smoothness: 0.42f);
            }

            // Neutral fallback
            map["Neutral"] = ConfigureTileMaterial(TilesRootFolder, "MAT_Tile_Neutral", tileShader,
                plateColor: WhiteStonePlate,
                accentColor: new Color(0.54f, 0.58f, 0.64f, 1f),
                accentGlow: Color.black,
                frameColor: new Color(0.18f, 0.21f, 0.26f, 1f),
                frameOpacity: 0.42f,
                cornerStyle: 0f,
                smoothness: 0.36f);

            return map;
        }

        private static Dictionary<string, Material> EnsureSchemeBTileMaterials()
        {
            Shader tileShader = Shader.Find(TileShaderName);
            if (tileShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {TileShaderName}");
            }

            Dictionary<string, Material> map = new Dictionary<string, Material>();

            map["Shop"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Shop", tileShader,
                plateColor: SchemeBShopPlate,
                accentColor: SchemeBShopAmber,
                accentGlow: new Color(0.85f, 0.56f, 0.10f, 1f),
                frameColor: new Color(0.48f, 0.53f, 0.62f, 1f),
                frameOpacity: 0.62f,
                cornerStyle: 0f,
                smoothness: 0.38f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.22f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            map["Reward"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Reward", tileShader,
                plateColor: SchemeBRewardPlate,
                accentColor: SchemeBRewardCyan,
                accentGlow: new Color(0.08f, 0.68f, 1.05f, 1f),
                frameColor: new Color(0.46f, 0.55f, 0.66f, 1f),
                frameOpacity: 0.62f,
                cornerStyle: 0f,
                smoothness: 0.38f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.24f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            map["Event"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Event", tileShader,
                plateColor: SchemeBEventPlate,
                accentColor: SchemeBEventViolet,
                accentGlow: new Color(0.52f, 0.34f, 1.05f, 1f),
                frameColor: new Color(0.50f, 0.50f, 0.64f, 1f),
                frameOpacity: 0.62f,
                cornerStyle: 0f,
                smoothness: 0.38f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.24f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            map["Monster"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Monster", tileShader,
                plateColor: SchemeBMonsterPlate,
                accentColor: SchemeBMonsterCrimson,
                accentGlow: new Color(1.35f, 0.26f, 0.22f, 1f),
                frameColor: new Color(0.52f, 0.50f, 0.56f, 1f),
                frameOpacity: 0.66f,
                cornerStyle: 1f,
                smoothness: 0.36f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.28f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            map["Warp"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Warp", tileShader,
                plateColor: SchemeBWarpPlate,
                accentColor: SchemeBWarpGlacier,
                accentGlow: new Color(0.28f, 1.15f, 1.55f, 1f),
                frameColor: new Color(0.45f, 0.60f, 0.74f, 1f),
                frameOpacity: 0.66f,
                cornerStyle: 2f,
                smoothness: 0.40f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.30f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            for (int s = 0; s < 4; s++)
            {
                Color seatCol = HomeSeatColors[s];
                map[$"Home_{s + 1}"] = ConfigureTileMaterial(SchemeBFolder, $"MAT_TileB_Home_{s + 1}", tileShader,
                    plateColor: SchemeBHomePlate,
                    accentColor: seatCol,
                    accentGlow: new Color(seatCol.r * 0.72f, seatCol.g * 0.72f, seatCol.b * 0.72f, 1f),
                    frameColor: new Color(0.54f, 0.59f, 0.68f, 1f),
                    frameOpacity: 0.60f,
                    cornerStyle: 3f,
                    smoothness: 0.40f,
                    specStrength: 0.36f,
                    envReflectionStrength: 0.26f,
                    rimStrength: 0.05f,
                    sideAccentHeight: 0.068f,
                    chassisColor: SchemeBChassisColor,
                    chassisSmoothness: 0.44f,
                    shadowTint: SchemeBShadowTint,
                    frameGlowStrength: 0.28f,
                    bevelRimBoost: 0.12f,
                    darkPlateAmbientFloor: 0.05f);
            }

            map["Neutral"] = ConfigureTileMaterial(SchemeBFolder, "MAT_TileB_Neutral", tileShader,
                plateColor: SchemeBNeutralPlate,
                accentColor: new Color(0.68f, 0.74f, 0.82f, 1f),
                accentGlow: new Color(0.18f, 0.22f, 0.28f, 1f),
                frameColor: new Color(0.48f, 0.53f, 0.62f, 1f),
                frameOpacity: 0.56f,
                cornerStyle: 0f,
                smoothness: 0.38f,
                specStrength: 0.36f,
                envReflectionStrength: 0.26f,
                rimStrength: 0.05f,
                sideAccentHeight: 0.068f,
                chassisColor: SchemeBChassisColor,
                chassisSmoothness: 0.44f,
                shadowTint: SchemeBShadowTint,
                frameGlowStrength: 0.22f,
                bevelRimBoost: 0.12f,
                darkPlateAmbientFloor: 0.05f);

            return map;
        }

        private static Dictionary<string, Material> EnsureSteppingStoneTileMaterials()
        {
            Shader tileShader = Shader.Find(TileShaderName);
            if (tileShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {TileShaderName}");
            }

            Dictionary<string, Material> map = new Dictionary<string, Material>();

            Material ConfigureSteppingStone(
                string matName,
                Color plateColor,
                Color accentColor,
                Color accentGlow,
                Color frameColor,
                float frameOpacity,
                float cornerStyle,
                float smoothness)
            {
                Material mat = ConfigureTileMaterial(
                    SchemeCFolder,
                    matName,
                    tileShader,
                    plateColor: plateColor,
                    accentColor: accentColor,
                    accentGlow: accentGlow,
                    frameColor: frameColor,
                    frameOpacity: frameOpacity,
                    cornerStyle: cornerStyle,
                    smoothness: smoothness,
                    specStrength: 0.26f,
                    envReflectionStrength: 0.20f,
                    rimStrength: 0.05f,
                    sideAccentHeight: 0.042f,
                    chassisColor: SteppingMossChassisColor,
                    chassisSmoothness: 0.24f,
                    shadowTint: SteppingShadowTint,
                    frameGlowStrength: 0f,
                    bevelRimBoost: 0.08f,
                    darkPlateAmbientFloor: 0.03f);

                // Architectural honed limestone stepping-stone relief & overhanging slab cap parameters
                mat.SetFloat("_GrainScale", 2.8f);
                mat.SetFloat("_GrainStrength", 0.032f);
                mat.SetFloat("_GrainNormalStrength", 0.085f);
                mat.SetFloat("_TopSurfaceY", SteppingStoneTopWorldY);
                mat.SetFloat("_CapThickness", 0.22f);
                mat.SetFloat("_SeamThickness", 0.022f);
                mat.SetFloat("_ChassisWallBottomY", 0.16f);
                if (mat.HasProperty("_SteppingStoneBoost"))
                {
                    mat.SetFloat("_SteppingStoneBoost", 1.0f);
                }

                EditorUtility.SetDirty(mat);
                return mat;
            }

            map["Shop"] = ConfigureSteppingStone(
                "MAT_TileC_Shop",
                SteppingLimestonePlate,
                ShopAmber,
                new Color(0.10f, 0.06f, 0.01f, 1f),
                new Color(0.28f, 0.30f, 0.29f, 1f),
                0.42f,
                0f,
                0.34f);

            map["Reward"] = ConfigureSteppingStone(
                "MAT_TileC_Reward",
                SteppingLimestonePlate,
                RewardCyan,
                new Color(0.01f, 0.12f, 0.20f, 1f),
                new Color(0.28f, 0.30f, 0.29f, 1f),
                0.42f,
                0f,
                0.34f);

            map["Event"] = ConfigureSteppingStone(
                "MAT_TileC_Event",
                SteppingLimestonePlate,
                EventViolet,
                new Color(0.07f, 0.04f, 0.15f, 1f),
                new Color(0.28f, 0.30f, 0.29f, 1f),
                0.42f,
                0f,
                0.34f);

            map["Monster"] = ConfigureSteppingStone(
                "MAT_TileC_Monster",
                SteppingBasaltMonsterPlate,
                MonsterCrimson,
                new Color(0.85f, 0.18f, 0.15f, 1f),
                new Color(0.45f, 0.44f, 0.48f, 1f),
                0.56f,
                1f,
                0.34f);

            map["Warp"] = ConfigureSteppingStone(
                "MAT_TileC_Warp",
                SteppingBasaltWarpPlate,
                WarpGlacier,
                new Color(0.18f, 0.85f, 1.20f, 1f),
                new Color(0.42f, 0.56f, 0.68f, 1f),
                0.54f,
                2f,
                0.34f);

            for (int s = 0; s < 4; s++)
            {
                Color seatCol = HomeSeatColors[s];
                map[$"Home_{s + 1}"] = ConfigureSteppingStone(
                    $"MAT_TileC_Home_{s + 1}",
                    SteppingHomePlate,
                    seatCol,
                    new Color(seatCol.r * 0.14f, seatCol.g * 0.14f, seatCol.b * 0.14f, 1f),
                    new Color(0.30f, 0.32f, 0.30f, 1f),
                    0.40f,
                    3f,
                    0.34f);
            }

            map["Neutral"] = ConfigureSteppingStone(
                "MAT_TileC_Neutral",
                SteppingLimestonePlate,
                new Color(0.56f, 0.58f, 0.54f, 1f),
                Color.black,
                new Color(0.30f, 0.32f, 0.30f, 1f),
                0.34f,
                0f,
                0.34f);

            return map;
        }

        private static Material ConfigureTileMaterial(
            string folder,
            string matName,
            Shader shader,
            Color plateColor,
            Color accentColor,
            Color accentGlow,
            Color frameColor,
            float frameOpacity,
            float cornerStyle,
            float smoothness,
            float specStrength = 0.30f,
            float envReflectionStrength = 0.24f,
            float rimStrength = 0.04f,
            float sideAccentHeight = 0.062f,
            Color? chassisColor = null,
            float chassisSmoothness = 0.42f,
            Color? shadowTint = null,
            float frameGlowStrength = 0f,
            float bevelRimBoost = 0f,
            float darkPlateAmbientFloor = 0f)
        {
            string path = $"{folder}/{matName}.mat";
            Material mat = EnsureMaterial(path, shader);
            mat.SetColor("_BaseColor", plateColor);
            mat.SetColor("_ShadowTint", shadowTint ?? new Color(0.54f, 0.60f, 0.70f, 1f));
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SpecStrength", specStrength);
            mat.SetFloat("_EnvReflectionStrength", envReflectionStrength);
            mat.SetFloat("_RimStrength", rimStrength);
            mat.SetFloat("_GrainScale", 2.4f);
            mat.SetFloat("_GrainStrength", 0.032f);
            mat.SetFloat("_GrainNormalStrength", 0.085f);

            mat.SetColor("_AccentColor", accentColor);
            mat.SetColor("_AccentGlow", accentGlow);
            mat.SetColor("_FrameColor", frameColor);
            mat.SetFloat("_FrameOpacity", frameOpacity);
            mat.SetFloat("_CornerStyle", cornerStyle);
            mat.SetFloat("_AccentStrength", 1.0f);
            mat.SetFloat("_FrameGlowStrength", frameGlowStrength);
            mat.SetFloat("_BevelRimBoost", bevelRimBoost);
            mat.SetFloat("_DarkPlateAmbientFloor", darkPlateAmbientFloor);

            mat.SetFloat("_TopSurfaceY", 0.63f);
            mat.SetFloat("_CapThickness", 0.46f);
            mat.SetFloat("_SideAccentHeight", sideAccentHeight);
            mat.SetFloat("_SeamThickness", 0.075f);
            mat.SetColor("_ChassisColor", chassisColor ?? new Color(0.20f, 0.22f, 0.26f, 1f));
            mat.SetFloat("_ChassisSmoothness", chassisSmoothness);
            mat.SetFloat("_ChassisWallBottomY", -2.2f);
            if (mat.HasProperty("_SteppingStoneBoost"))
            {
                mat.SetFloat("_SteppingStoneBoost", 0f);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Dictionary<string, Material> EnsureTacticalIconMaterials(Dictionary<string, Texture2D> textures)
        {
            Shader iconShader = Shader.Find(IconShaderName);
            if (iconShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {IconShaderName}");
            }

            Dictionary<string, Material> map = new Dictionary<string, Material>();

            map["Shop"] = ConfigureIconMaterial(TilesRootFolder, "MAT_Icon_Shop", iconShader, textures["Shop"],
                InkDark, Color.black, ShopAmber, new Color(0.12f, 0.07f, 0.00f, 1f), 0.95f);

            map["Reward"] = ConfigureIconMaterial(TilesRootFolder, "MAT_Icon_Reward", iconShader, textures["Reward"],
                InkDark, Color.black, RewardCyan, new Color(0.015f, 0.18f, 0.28f, 1f), 0.95f);

            map["Event"] = ConfigureIconMaterial(TilesRootFolder, "MAT_Icon_Event", iconShader, textures["Event"],
                InkDark, Color.black, EventViolet, new Color(0.08f, 0.04f, 0.18f, 1f), 0.94f);

            map["Monster"] = ConfigureIconMaterial(TilesRootFolder, "MAT_Icon_Monster", iconShader, textures["Monster"],
                InkLight, Color.black, MonsterCrimson, new Color(0.85f, 0.18f, 0.14f, 1f), 0.96f);

            map["Warp"] = ConfigureIconMaterial(TilesRootFolder, "MAT_Icon_Warp", iconShader, textures["Warp"],
                InkLight, Color.black, WarpGlacier, new Color(0.20f, 0.95f, 1.35f, 1f), 0.96f);

            for (int s = 0; s < 4; s++)
            {
                string key = $"Home_{s + 1}";
                Color seatCol = HomeSeatColors[s];
                map[key] = ConfigureIconMaterial(TilesRootFolder, $"MAT_Icon_{key}", iconShader, textures[key],
                    InkDark, Color.black, seatCol, new Color(seatCol.r * 0.12f, seatCol.g * 0.12f, seatCol.b * 0.12f, 1f), 0.92f);
            }

            return map;
        }

        private static Dictionary<string, Material> EnsureSchemeBIconMaterials(Dictionary<string, Texture2D> textures)
        {
            Shader iconShader = Shader.Find(IconShaderName);
            if (iconShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {IconShaderName}");
            }

            Dictionary<string, Material> map = new Dictionary<string, Material>();

            map["Shop"] = ConfigureIconMaterial(SchemeBFolder, "MAT_IconB_Shop", iconShader, textures["Shop"],
                SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                SchemeBShopAmber, new Color(0.88f, 0.58f, 0.10f, 1f),
                0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);

            map["Reward"] = ConfigureIconMaterial(SchemeBFolder, "MAT_IconB_Reward", iconShader, textures["Reward"],
                SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                SchemeBRewardCyan, new Color(0.10f, 0.76f, 1.05f, 1f),
                0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);

            map["Event"] = ConfigureIconMaterial(SchemeBFolder, "MAT_IconB_Event", iconShader, textures["Event"],
                SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                SchemeBEventViolet, new Color(0.62f, 0.40f, 1.10f, 1f),
                0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);

            map["Monster"] = ConfigureIconMaterial(SchemeBFolder, "MAT_IconB_Monster", iconShader, textures["Monster"],
                SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                SchemeBMonsterCrimson, new Color(1.25f, 0.24f, 0.20f, 1f),
                0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);

            map["Warp"] = ConfigureIconMaterial(SchemeBFolder, "MAT_IconB_Warp", iconShader, textures["Warp"],
                SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                SchemeBWarpGlacier, new Color(0.26f, 1.05f, 1.35f, 1f),
                0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);

            for (int s = 0; s < 4; s++)
            {
                string key = $"Home_{s + 1}";
                Color seatCol = HomeSeatColors[s];
                map[key] = ConfigureIconMaterial(SchemeBFolder, $"MAT_IconB_{key}", iconShader, textures[key],
                    SchemeBIconPrimary, SchemeBIconPrimaryEmission,
                    seatCol, new Color(seatCol.r * 0.85f, seatCol.g * 0.85f, seatCol.b * 0.85f, 1f),
                    0.96f, metallicSheen: 0.22f, shadowTint: SchemeBShadowTint);
            }

            return map;
        }

        private static Material ConfigureIconMaterial(
            string folder,
            string matName,
            Shader shader,
            Texture2D tex,
            Color primary,
            Color primaryEmission,
            Color accent,
            Color accentEmission,
            float opacity,
            float metallicSheen = 0.16f,
            Color? shadowTint = null)
        {
            string path = $"{folder}/{matName}.mat";
            Material mat = EnsureMaterial(path, shader);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_PrimaryColor", primary);
            mat.SetColor("_PrimaryEmission", primaryEmission);
            mat.SetColor("_AccentColor", accent);
            mat.SetColor("_AccentEmission", accentEmission);
            mat.SetFloat("_Opacity", opacity);
            mat.SetFloat("_EtchDepth", 0.32f);
            mat.SetFloat("_MetallicSheen", metallicSheen);
            mat.SetColor("_ShadowTint", shadowTint ?? new Color(0.54f, 0.60f, 0.70f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material EnsureSchemeBBorderPlinthMaterial()
        {
            Shader stageShader = Shader.Find(GalleryStageSurfaceShaderName);
            if (stageShader == null)
            {
                throw new InvalidOperationException($"Missing shader: {GalleryStageSurfaceShaderName}");
            }

            Material mat = EnsureMaterial($"{SchemeBFolder}/MAT_Border_ObsidianB.mat", stageShader);
            mat.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.28f, 1f));
            mat.SetColor("_ShadowTint", new Color(0.30f, 0.38f, 0.48f, 1f));
            mat.SetFloat("_Smoothness", 0.28f);
            mat.SetFloat("_SpecStrength", 0.28f);
            mat.SetFloat("_EnvReflectionStrength", 0.20f);
            mat.SetFloat("_GrainScale", 1.1f);
            mat.SetFloat("_GrainStrength", 0.028f);
            mat.SetFloat("_WallTopY", -2.0f);
            mat.SetFloat("_WallFadeHeight", 4.5f);
            mat.SetColor("_WallBottomColor", new Color(0.10f, 0.12f, 0.16f, 1f));
            mat.SetFloat("_WallGrooveStep", 1.4f);
            mat.SetFloat("_WallGrooveStrength", 0.22f);
            mat.SetFloat("_EnableDial", 0f);
            mat.SetFloat("_EnableCourtyardGrid", 0f);
            mat.SetFloat("_ContactAOStrength", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ── 4) SDF Primitives & Helpers ──────────────────────────────────────────────

        private static float SmoothCoverage(float d, float aa)
        {
            return 1f - Mathf.Clamp01((d + aa) / (2f * aa));
        }

        private static float SdBox(Vector2 p, Vector2 b)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x) - b.x, Mathf.Abs(p.y) - b.y);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude
                 + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
        }

        private static float SdChamferBox(Vector2 p, Vector2 b, float chamfer)
        {
            Vector2 ap = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
            float boxD = SdBox(p, b);
            float diagD = (ap.x + ap.y - (b.x + b.y - chamfer)) * 0.70710678f;
            return Mathf.Max(boxD, diagD);
        }

        private static float SdDiamond(Vector2 p, Vector2 b)
        {
            Vector2 ap = new Vector2(Mathf.Abs(p.x) / Mathf.Max(b.x, 0.001f), Mathf.Abs(p.y) / Mathf.Max(b.y, 0.001f));
            float k = (ap.x + ap.y - 1f);
            float scale = Mathf.Min(b.x, b.y) * 0.70710678f;
            return k * scale;
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(Vector2.Dot(ba, ba), 1e-6f));
            return (pa - ba * h).magnitude;
        }

        private static float SdCircle(Vector2 p, Vector2 center, float radius)
        {
            return (p - center).magnitude - radius;
        }

        /// <summary>
        /// Exact signed distance to a triangle with vertices in counter-clockwise (CCW) order.
        /// Allocation-free for 512x512x9 supersampled SDF baking.
        /// </summary>
        private static float SdTriangle(Vector2 p, Vector2 v0, Vector2 v1, Vector2 v2)
        {
            float minDistSq = float.MaxValue;
            float maxOut = float.MinValue;
            AccumulateConvexEdge(p, v0, v1, ref minDistSq, ref maxOut);
            AccumulateConvexEdge(p, v1, v2, ref minDistSq, ref maxOut);
            AccumulateConvexEdge(p, v2, v0, ref minDistSq, ref maxOut);
            float dist = Mathf.Sqrt(minDistSq);
            return maxOut < 0f ? -dist : dist;
        }

        private static Vector2 Rotate2D(Vector2 p, float radians)
        {
            float c = Mathf.Cos(radians);
            float s = Mathf.Sin(radians);
            return new Vector2(p.x * c - p.y * s, p.x * s + p.y * c);
        }

        private static float SdTrapezoid(Vector2 p, float rBottom, float rTop, float halfHeight)
        {
            float qx = Mathf.Abs(p.x);
            float qy = p.y;
            Vector2 k1 = new Vector2(rTop, halfHeight);
            Vector2 k2 = new Vector2(rTop - rBottom, 2f * halfHeight);
            float cax = qx - Mathf.Min(qx, qy < 0f ? rBottom : rTop);
            float cay = Mathf.Abs(qy) - halfHeight;
            float denom = Mathf.Max(Vector2.Dot(k2, k2), 1e-6f);
            float t = Mathf.Clamp01(Vector2.Dot(k1 - new Vector2(qx, qy), k2) / denom);
            float cbx = qx - k1.x + k2.x * t;
            float cby = qy - k1.y + k2.y * t;
            float s = (cbx < 0f && cay < 0f) ? -1f : 1f;
            return s * Mathf.Sqrt(Mathf.Min(cax * cax + cay * cay, cbx * cbx + cby * cby));
        }

        private static float SdStar4(Vector2 p, float radius, float innerRatio)
        {
            float ax = Mathf.Abs(p.x);
            float ay = Mathf.Abs(p.y);
            Vector2 q = new Vector2(Mathf.Max(ax, ay), Mathf.Min(ax, ay));
            float c = radius * innerRatio * 0.70710678f;
            Vector2 ba = new Vector2(c - radius, c);
            Vector2 pa = new Vector2(q.x - radius, q.y);
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(Vector2.Dot(ba, ba), 1e-6f));
            float dist = (pa - ba * h).magnitude;
            float cross = ba.x * pa.y - ba.y * pa.x;
            return cross > 0f ? -dist : dist;
        }

        /// <summary>
        /// Exact signed distance to a convex quadrilateral with vertices in counter-clockwise (CCW) order.
        /// Allocation-free for 512x512x9 supersampled SDF baking.
        /// </summary>
        private static float SdConvexQuad(Vector2 p, Vector2 v0, Vector2 v1, Vector2 v2, Vector2 v3)
        {
            float minDistSq = float.MaxValue;
            float maxOut = float.MinValue;
            AccumulateConvexEdge(p, v0, v1, ref minDistSq, ref maxOut);
            AccumulateConvexEdge(p, v1, v2, ref minDistSq, ref maxOut);
            AccumulateConvexEdge(p, v2, v3, ref minDistSq, ref maxOut);
            AccumulateConvexEdge(p, v3, v0, ref minDistSq, ref maxOut);
            float dist = Mathf.Sqrt(minDistSq);
            return maxOut < 0f ? -dist : dist;
        }

        private static void AccumulateConvexEdge(Vector2 p, Vector2 a, Vector2 b, ref float minDistSq, ref float maxOut)
        {
            Vector2 e = b - a;
            Vector2 w = p - a;
            float eLenSq = Mathf.Max(Vector2.Dot(e, e), 1e-6f);
            float t = Mathf.Clamp01(Vector2.Dot(w, e) / eLenSq);
            Vector2 d = w - e * t;
            float distSq = Vector2.Dot(d, d);
            if (distSq < minDistSq) minDistSq = distSq;

            // Outward unit normal for CCW edge is (e.y, -e.x) / |e|
            float invLen = 1f / Mathf.Sqrt(eLenSq);
            float signedOut = (w.x * e.y - w.y * e.x) * invLen;
            if (signedOut > maxOut) maxOut = signedOut;
        }

        private static float MinAll(params float[] values)
        {
            float m = float.MaxValue;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] < m) m = values[i];
            }
            return m;
        }

        private static string ResolveTileKey(BoardTileView tile)
        {
            if (tile.TileType == TileType.Home && tile.OwnerPlayerId >= 0 && tile.OwnerPlayerId < 4)
            {
                return $"Home_{tile.OwnerPlayerId + 1}";
            }

            switch (tile.TileType)
            {
                case TileType.Shop: return "Shop";
                case TileType.Reward: return "Reward";
                case TileType.Event: return "Event";
                case TileType.Monster:
                case TileType.Boss: return "Monster";
                case TileType.Warp: return "Warp";
                default: return "Neutral";
            }
        }

        private static Material ResolveLegacyTileMaterial(BoardTileView tile)
        {
            switch (tile.TileType)
            {
                case TileType.Shop: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tile_Shop.mat");
                case TileType.Reward: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tile_Reward.mat");
                case TileType.Event: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tile_Event.mat");
                case TileType.Monster:
                case TileType.Boss: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tile_Monster.mat");
                case TileType.Warp: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Tile_Warp.mat");
                case TileType.Home: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/BoardTileLight.mat");
                default: return AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/BoardTileLight.mat");
            }
        }

        private static Material EnsureMaterial(string assetPath, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            return mat;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
            {
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }

        private static GameObject FindRootObject(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (string.Equals(root.name, name, StringComparison.Ordinal))
                {
                    return root;
                }
            }
            return null;
        }

        private static void CaptureCameraPreview(Camera cam, string outputPath, float orthoSize, int width, int height, string logTag)
        {
            float savedSize = cam.orthographicSize;
            RenderTexture savedTarget = cam.targetTexture;
            RenderTexture savedActive = RenderTexture.active;

            GameObject uiRoot = FindRootObject(cam.gameObject.scene, "GameplayUI");
            bool uiWasActive = uiRoot != null && uiRoot.activeSelf;
            if (uiRoot != null) uiRoot.SetActive(false);

            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);

            try
            {
                cam.orthographicSize = orthoSize;
                cam.targetTexture = rt;
                VolumeManager.instance.Update(cam.transform, 1);
                cam.Render();

                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
                Debug.Log($"[{logTag}] Saved preview: {outputPath}");
            }
            finally
            {
                cam.orthographicSize = savedSize;
                cam.targetTexture = savedTarget;
                RenderTexture.active = savedActive;
                if (uiRoot != null) uiRoot.SetActive(uiWasActive);
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }
    }
}
