using System;
using System.Collections.Generic;
using System.IO;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.EditorTools
{
    /// <summary>
    /// Configures map2new.unity with the Minimalist Gallery outer stage and full optical VFX suite,
    /// while restoring Map2.unity and shared URP baseline assets to their original pre-update state.
    /// </summary>
    public static class ApplyMap2GalleryOuterStage
    {
        private const string Map2OriginalPath = "Assets/Scenes/Map2.unity";
        private const string Map2NewPath = "Assets/Scenes/map2new.unity";
        private const string Map1LegacyPath = "Assets/Scenes/Map1.unity";
        private const string MatFolder = "Assets/Resources/GalleryStage";
        private const string UrpAssetPath = "Assets/Settings/URP_PipelineAsset.asset";
        private const string OriginalVolumeProfilePath = "Assets/Settings/URP_GlobalVolumeProfile.asset";
        private const string Map2NewVolumeProfilePath = "Assets/Settings/URP_Map2NewVolumeProfile.asset";

        [MenuItem("Tools/URP/Apply Map2New Gallery Stage & VFX")]
        public static void ApplyMap2NewFromMenu()
        {
            ApplyMap2NewInternal(capturePreviews: false);
        }

        [MenuItem("Tools/URP/Restore Map2 To Original")]
        public static void RestoreMap2FromMenu()
        {
            RestoreOriginalMap2Internal(capturePreview: false);
        }

        public static void SetupMap2NewAndRestoreMap2FromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[GalleryOuterStage] Please exit Play Mode first.");
                return;
            }

            RestoreOriginalSharedSettings();
            RestoreOriginalMap2Internal(capturePreview: true);
            ApplyMap2NewInternal(capturePreviews: true);
            SyncBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[GalleryOuterStage] Completed: map2new configured with full gallery stage + 4 VFX modules; Map2 restored to original; Build Settings updated.");
        }

        private static void RestoreOriginalSharedSettings()
        {
            // Restore URP_PipelineAsset.asset m_RequireOpaqueTexture back to original (true)
            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urpAsset != null)
            {
                SerializedObject urpSo = new SerializedObject(urpAsset);
                SerializedProperty opaqueProp = urpSo.FindProperty("m_RequireOpaqueTexture");
                if (opaqueProp != null)
                {
                    opaqueProp.boolValue = true;
                    urpSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(urpAsset);
                }
            }

            // Restore URP_GlobalVolumeProfile.asset back to its exact pre-edit values
            VolumeProfile origProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(OriginalVolumeProfilePath);
            if (origProfile != null)
            {
                Tonemapping tonemapping = EnsureVolumeComponent<Tonemapping>(origProfile);
                tonemapping.active = false;
                tonemapping.mode.Override(TonemappingMode.None);

                ColorAdjustments colorAdj = EnsureVolumeComponent<ColorAdjustments>(origProfile);
                colorAdj.active = true;
                colorAdj.postExposure.Override(0f);
                colorAdj.contrast.Override(6f);
                colorAdj.saturation.Override(6f);

                Bloom bloom = EnsureVolumeComponent<Bloom>(origProfile);
                bloom.active = true;
                bloom.threshold.Override(1.15f);
                bloom.intensity.Override(0.12f);
                bloom.scatter.Override(0.55f);

                Vignette vignette = EnsureVolumeComponent<Vignette>(origProfile);
                vignette.active = false;
                vignette.intensity.Override(0f);
                vignette.smoothness.Override(0.2f);
                vignette.color.Override(Color.black);

                EditorUtility.SetDirty(origProfile);
            }
        }

        private static void RestoreOriginalMap2Internal(bool capturePreview)
        {
            Scene scene = EditorSceneManager.OpenScene(Map2OriginalPath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("Failed to open Assets/Scenes/Map2.unity");
            }

            // Remove any newly added root objects
            RemoveRootIfPresent(scene, "Global Volume");
            RemoveRootIfPresent(scene, "GalleryReflectionProbe");

            // Restore original RenderSettings (Default-Skybox + original ambient values)
            Material defaultSkybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.skybox = defaultSkybox;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientSkyColor = new Color(0.45f, 0.50f, 0.58f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.33f, 0.38f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.17f, 0.20f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1.0f;

            // Restore original Directional Light
            Light dirLight = FindDirectionalLight(scene);
            if (dirLight != null)
            {
                dirLight.color = new Color(0.99615175f, 1f, 0.96361184f, 1f);
                dirLight.intensity = 1.12f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.74f;
                dirLight.shadowBias = 0.025f;
                dirLight.shadowNormalBias = 0.25f;
                RenderSettings.sun = dirLight;
            }

            // Restore original Main Camera clip planes
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.nearClipPlane = 0.3f;
                mainCam.farClipPlane = 1000f;
            }

            // Restore MapSceneBootstrap to SweetRingId
            MapSceneBootstrap bootstrap = FindComponentInScene<MapSceneBootstrap>(scene);
            if (bootstrap != null)
            {
                bootstrap.Configure(MapCatalog.SweetRingId);
                EditorUtility.SetDirty(bootstrap);
            }

            // Restore BoardCenterRing & plant to original BoardCenterRing.mat, segments=256, topBevel=0, CastShadows=On
            Material origRingMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/BoardCenterRing.mat");
            GameObject boardGrid = FindRootObject(scene, "Board_GridLayout");
            if (boardGrid != null)
            {
                RemoveChildIfPresent(boardGrid.transform, BoardGalleryOuterStage.ObjectName);
                RemoveChildIfPresent(boardGrid.transform, BoardTurnHighlightRig.ObjectName);
                RemoveChildIfPresent(boardGrid.transform, BoardWarpEffects.ObjectName);
                RemoveChildIfPresent(boardGrid.transform, BoardGalleryAtmosphereVfx.ObjectName);

                Transform discTr = boardGrid.transform.Find(BoardCenterDisc.ObjectName);
                if (discTr != null)
                {
                    RemoveChildIfPresent(discTr, BoardCenterPhaseRing.ObjectName);
                }

                Transform innerRingTr = boardGrid.transform.Find("BoardCenterRing");
                if (innerRingTr != null)
                {
                    BoardCenterRing ring = innerRingTr.GetComponent<BoardCenterRing>();
                    if (ring != null)
                    {
                        SerializedObject rso = new SerializedObject(ring);
                        SetFloat(rso, "topBevel", 0f);
                        SetInt(rso, "segments", 256);
                        SetObject(rso, "ringMaterial", origRingMat);
                        rso.ApplyModifiedPropertiesWithoutUndo();
                        ring.Rebuild();
                    }

                    MeshRenderer mr = innerRingTr.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.On;
                        mr.receiveShadows = true;
                    }
                }

                Transform plantTr = boardGrid.transform.Find("plant");
                if (plantTr != null)
                {
                    BoardCenterRing outerDeck = plantTr.GetComponent<BoardCenterRing>();
                    if (outerDeck != null)
                    {
                        SerializedObject pso = new SerializedObject(outerDeck);
                        SetFloat(pso, "topBevel", 0f);
                        SetInt(pso, "segments", 256);
                        SetObject(pso, "ringMaterial", origRingMat);
                        pso.ApplyModifiedPropertiesWithoutUndo();
                        outerDeck.Rebuild();
                    }

                    MeshRenderer mr = plantTr.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.On;
                        mr.receiveShadows = true;
                    }
                }
            }

            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (capturePreview && mainCam != null)
            {
                CaptureCameraPreview(mainCam, "_tmp/map2-restored-check.png", mainCam.orthographicSize, 1920, 1080);
            }

            Debug.Log("[GalleryOuterStage] Restored Assets/Scenes/Map2.unity to its original pre-edit state.");
        }

        private static void ApplyMap2NewInternal(bool capturePreviews)
        {
            EnsureFolder(MatFolder);

            Shader stageShader = Shader.Find("ProjectArtOfAll/GalleryStageSurface");
            Shader skyShader = Shader.Find("ProjectArtOfAll/GalleryStudioSkybox");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");

            if (stageShader == null || skyShader == null || urpLit == null || urpUnlit == null)
            {
                throw new InvalidOperationException(
                    $"Missing required shaders: stage={stageShader != null}, sky={skyShader != null}, lit={urpLit != null}, unlit={urpUnlit != null}");
            }

            // 1. Studio Skybox Material
            Material skyMat = EnsureMaterial($"{MatFolder}/MAT_GallerySkybox.mat", skyShader);
            skyMat.SetColor("_ZenithColor", new Color(0.94f, 0.96f, 0.99f, 1f));
            skyMat.SetColor("_HorizonColor", new Color(0.82f, 0.85f, 0.90f, 1f));
            skyMat.SetColor("_NadirColor", new Color(0.42f, 0.46f, 0.53f, 1f));
            skyMat.SetColor("_SoftboxColor", new Color(1.14f, 1.12f, 1.07f, 1f));
            skyMat.SetVector("_SoftboxDir", new Vector4(0.28f, 0.88f, -0.38f, 0f));
            skyMat.SetFloat("_SoftboxSharpness", 6.0f);
            skyMat.SetFloat("_SoftboxStrength", 0.42f);
            skyMat.SetFloat("_Exposure", 1.0f);
            EditorUtility.SetDirty(skyMat);

            // 2. Inner Ring Material (Honed Warm-White Marble + Precision 72-Tick Watch Dial Engraving)
            Material innerRingMat = EnsureMaterial($"{MatFolder}/MAT_GalleryInnerRing.mat", stageShader);
            innerRingMat.SetColor("_BaseColor", new Color(0.90f, 0.895f, 0.88f, 1f));
            innerRingMat.SetColor("_ShadowTint", new Color(0.74f, 0.78f, 0.85f, 1f));
            innerRingMat.SetFloat("_Smoothness", 0.68f);
            innerRingMat.SetFloat("_SpecStrength", 0.62f);
            innerRingMat.SetFloat("_EnvReflectionStrength", 0.52f);
            innerRingMat.SetFloat("_RimStrength", 0.10f);
            innerRingMat.SetFloat("_GrainScale", 1.6f);
            innerRingMat.SetFloat("_GrainStrength", 0.024f);
            innerRingMat.SetFloat("_GrainNormalStrength", 0.05f);
            innerRingMat.SetVector("_RingCenter", new Vector4(0.81f, 0.81f, 0f, 0f));
            innerRingMat.SetFloat("_InnerRadius", 25.0f);
            innerRingMat.SetFloat("_OuterRadius", 32.5f);
            innerRingMat.SetFloat("_EnableDial", 1.0f);
            innerRingMat.SetColor("_GrooveColor", new Color(0.30f, 0.33f, 0.39f, 1f));
            innerRingMat.SetFloat("_GrooveStrength", 0.86f);
            innerRingMat.SetFloat("_ConcentricR1", 26.25f);
            innerRingMat.SetFloat("_ConcentricR2", 31.25f);
            innerRingMat.SetFloat("_ConcentricWidth", 0.095f);
            innerRingMat.SetFloat("_TickInnerR", 26.45f);
            innerRingMat.SetFloat("_TickOuterR", 27.65f);
            innerRingMat.SetFloat("_MajorTickOuterR", 28.85f);
            innerRingMat.SetFloat("_TickCount", 72.0f);
            innerRingMat.SetFloat("_MajorTickStep", 6.0f);
            innerRingMat.SetFloat("_CardinalSpan", 1.0f);
            innerRingMat.SetColor("_EdgeTrimColor", new Color(0.60f, 0.63f, 0.68f, 1f));
            innerRingMat.SetFloat("_EdgeTrimWidth", 0.32f);
            innerRingMat.SetFloat("_EdgeTrimStrength", 0.50f);
            innerRingMat.SetFloat("_EnableCourtyardGrid", 0.0f);
            innerRingMat.SetFloat("_ContactAOStrength", 0.0f);
            innerRingMat.SetFloat("_WallTopY", 1.50f);
            innerRingMat.SetFloat("_WallFadeHeight", 9.5f);
            innerRingMat.SetColor("_WallBottomColor", new Color(0.46f, 0.50f, 0.57f, 1f));
            innerRingMat.SetFloat("_WallGrooveStep", 2.1f);
            innerRingMat.SetFloat("_WallGrooveStrength", 0.18f);
            EditorUtility.SetDirty(innerRingMat);

            // 3. Sunken Outer Deck Material (Cool Matte Limestone Courtyard + Concentric/Radial Expansion Joints)
            Material outerDeckMat = EnsureMaterial($"{MatFolder}/MAT_GalleryOuterDeck.mat", stageShader);
            outerDeckMat.SetColor("_BaseColor", new Color(0.77f, 0.795f, 0.835f, 1f));
            outerDeckMat.SetColor("_ShadowTint", new Color(0.64f, 0.69f, 0.78f, 1f));
            outerDeckMat.SetFloat("_Smoothness", 0.20f);
            outerDeckMat.SetFloat("_SpecStrength", 0.22f);
            outerDeckMat.SetFloat("_EnvReflectionStrength", 0.16f);
            outerDeckMat.SetFloat("_RimStrength", 0.06f);
            outerDeckMat.SetFloat("_GrainScale", 0.85f);
            outerDeckMat.SetFloat("_GrainStrength", 0.032f);
            outerDeckMat.SetFloat("_GrainNormalStrength", 0.08f);
            outerDeckMat.SetVector("_RingCenter", new Vector4(0.81f, 0.81f, 0f, 0f));
            outerDeckMat.SetFloat("_InnerRadius", 32.5f);
            outerDeckMat.SetFloat("_OuterRadius", 100.0f);
            outerDeckMat.SetFloat("_EnableDial", 0.0f);
            outerDeckMat.SetFloat("_EdgeTrimStrength", 0.0f);
            outerDeckMat.SetFloat("_EnableCourtyardGrid", 1.0f);
            outerDeckMat.SetFloat("_GridStartR", 41.2f);
            outerDeckMat.SetFloat("_GridRingStep", 9.5f);
            outerDeckMat.SetFloat("_GridRadialCount", 16.0f);
            outerDeckMat.SetFloat("_GridLineWidth", 0.09f);
            outerDeckMat.SetColor("_GridLineColor", new Color(0.55f, 0.59f, 0.66f, 1f));
            outerDeckMat.SetFloat("_GridLineStrength", 0.62f);
            outerDeckMat.SetFloat("_GridFadeEndR", 94.0f);
            outerDeckMat.SetFloat("_ContactAOInnerR", 40.9f);
            outerDeckMat.SetFloat("_ContactAOWidth", 6.2f);
            outerDeckMat.SetFloat("_ContactAOStrength", 0.26f);
            outerDeckMat.SetFloat("_WallTopY", -6.90f);
            outerDeckMat.SetFloat("_WallFadeHeight", 12.0f);
            outerDeckMat.SetColor("_WallBottomColor", new Color(0.45f, 0.48f, 0.54f, 1f));
            outerDeckMat.SetFloat("_WallGrooveStrength", 0.0f);
            EditorUtility.SetDirty(outerDeckMat);

            // 4. Stepped Plinth Materials
            Material upperPlinthMat = EnsureMaterial($"{MatFolder}/MAT_GalleryPlinthUpper.mat", stageShader);
            ConfigurePlinthMaterial(upperPlinthMat, new Color(0.85f, 0.86f, 0.88f, 1f), 0.44f, -1.65f, 32.5f, 36.4f);

            Material lowerPlinthMat = EnsureMaterial($"{MatFolder}/MAT_GalleryPlinthLower.mat", stageShader);
            ConfigurePlinthMaterial(lowerPlinthMat, new Color(0.81f, 0.825f, 0.855f, 1f), 0.32f, -4.40f, 36.4f, 41.2f);

            // 5. Monolith / Arc Bench Architectural Stone Material
            Material monolithMat = EnsureMaterial($"{MatFolder}/MAT_GalleryMonolith.mat", stageShader);
            monolithMat.SetColor("_BaseColor", new Color(0.86f, 0.87f, 0.89f, 1f));
            monolithMat.SetColor("_ShadowTint", new Color(0.66f, 0.71f, 0.79f, 1f));
            monolithMat.SetFloat("_Smoothness", 0.34f);
            monolithMat.SetFloat("_SpecStrength", 0.32f);
            monolithMat.SetFloat("_EnvReflectionStrength", 0.24f);
            monolithMat.SetFloat("_RimStrength", 0.08f);
            monolithMat.SetFloat("_GrainScale", 1.35f);
            monolithMat.SetFloat("_GrainStrength", 0.028f);
            monolithMat.SetFloat("_GrainNormalStrength", 0.06f);
            monolithMat.SetVector("_RingCenter", new Vector4(0.81f, 0.81f, 0f, 0f));
            monolithMat.SetFloat("_EnableDial", 0.0f);
            monolithMat.SetFloat("_EdgeTrimStrength", 0.0f);
            monolithMat.SetFloat("_EnableCourtyardGrid", 0.0f);
            monolithMat.SetFloat("_ContactAOStrength", 0.0f);
            monolithMat.SetFloat("_WallTopY", 1.2f);
            monolithMat.SetFloat("_WallFadeHeight", 9.0f);
            monolithMat.SetColor("_WallBottomColor", new Color(0.68f, 0.71f, 0.77f, 1f));
            monolithMat.SetFloat("_WallGrooveStep", 1.8f);
            monolithMat.SetFloat("_WallGrooveStrength", 0.14f);
            EditorUtility.SetDirty(monolithMat);

            // 6. Brushed Anodized Titanium Trim Material
            Material titaniumMat = EnsureMaterial($"{MatFolder}/MAT_GalleryTitaniumTrim.mat", urpLit);
            titaniumMat.SetColor("_BaseColor", new Color(0.32f, 0.35f, 0.40f, 1f));
            titaniumMat.SetFloat("_Metallic", 0.72f);
            titaniumMat.SetFloat("_Smoothness", 0.58f);
            titaniumMat.SetFloat("_EnvironmentReflections", 1f);
            titaniumMat.SetFloat("_SpecularHighlights", 1f);
            EditorUtility.SetDirty(titaniumMat);

            // 7. Recessed Cove Light Materials
            Material coveLightMat = EnsureMaterial($"{MatFolder}/MAT_GalleryCoveLight.mat", urpUnlit);
            coveLightMat.SetColor("_BaseColor", new Color(1.85f, 2.08f, 2.38f, 1f));
            EditorUtility.SetDirty(coveLightMat);

            Material accentLightMat = EnsureMaterial($"{MatFolder}/MAT_GalleryAccentLight.mat", urpUnlit);
            accentLightMat.SetColor("_BaseColor", new Color(2.25f, 1.98f, 1.52f, 1f));
            EditorUtility.SetDirty(accentLightMat);

            // 8. Dedicated Volume Profile for map2new
            VolumeProfile map2NewVolumeProfile = ConfigureMap2NewVolumeProfile(Map2NewVolumeProfilePath);

            // 9. Open map2new.unity
            Scene scene = EditorSceneManager.OpenScene(Map2NewPath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException("Failed to open Assets/Scenes/map2new.unity");
            }

            // Configure MapSceneBootstrap -> SweetRingNewId
            MapSceneBootstrap bootstrap = FindComponentInScene<MapSceneBootstrap>(scene);
            if (bootstrap != null)
            {
                bootstrap.Configure(MapCatalog.SweetRingNewId);
                EditorUtility.SetDirty(bootstrap);
            }

            // Skybox & Trilight Ambient
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.67f, 0.76f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.48f, 0.51f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.23f, 0.22f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.85f;

            // Directional Light
            Light dirLight = FindDirectionalLight(scene);
            if (dirLight != null)
            {
                dirLight.color = new Color(1.0f, 0.975f, 0.94f, 1f);
                dirLight.intensity = 1.15f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.68f;
                dirLight.shadowBias = 0.025f;
                dirLight.shadowNormalBias = 0.25f;
                RenderSettings.sun = dirLight;
            }

            // Camera
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.nearClipPlane = 0.3f;
                mainCam.farClipPlane = 280f;
                UniversalAdditionalCameraData camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null)
                {
                    camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }
                camData.renderPostProcessing = true;
            }

            EnsureGlobalVolume(scene, map2NewVolumeProfile);
            EnsureGalleryReflectionProbe(scene);

            // Configure BoardCenterRing, plant, GalleryOuterStage & all 4 optical VFX modules
            GameObject boardGrid = FindRootObject(scene, "Board_GridLayout");
            if (boardGrid != null)
            {
                Transform innerRingTr = boardGrid.transform.Find("BoardCenterRing");
                if (innerRingTr != null)
                {
                    BoardCenterRing ring = innerRingTr.GetComponent<BoardCenterRing>();
                    if (ring != null)
                    {
                        SerializedObject rso = new SerializedObject(ring);
                        SetFloat(rso, "topBevel", 0.24f);
                        SetInt(rso, "segments", 192);
                        SetObject(rso, "ringMaterial", innerRingMat);
                        rso.ApplyModifiedPropertiesWithoutUndo();
                        ring.Rebuild();
                    }

                    MeshRenderer mr = innerRingTr.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.On;
                        mr.receiveShadows = true;
                    }
                }

                Transform plantTr = boardGrid.transform.Find("plant");
                if (plantTr != null)
                {
                    BoardCenterRing outerDeck = plantTr.GetComponent<BoardCenterRing>();
                    if (outerDeck != null)
                    {
                        SerializedObject pso = new SerializedObject(outerDeck);
                        SetFloat(pso, "topBevel", 0f);
                        SetInt(pso, "segments", 128);
                        SetObject(pso, "ringMaterial", outerDeckMat);
                        pso.ApplyModifiedPropertiesWithoutUndo();
                        outerDeck.Rebuild();
                    }

                    MeshRenderer mr = plantTr.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        mr.receiveShadows = true;
                    }
                }

                // 1) Outer Gallery Architecture
                BoardGalleryOuterStage stage = EnsureChildComponent<BoardGalleryOuterStage>(
                    boardGrid.transform,
                    BoardGalleryOuterStage.ObjectName);
                stage.ConfigureMaterials(
                    upperPlinthMat,
                    lowerPlinthMat,
                    titaniumMat,
                    coveLightMat,
                    monolithMat,
                    accentLightMat);
                EditorUtility.SetDirty(stage);

                // 2) Center Black Pillar Phase Light Ring (child of BoardCenterDisc so it drops with opening animation)
                Transform discTr = boardGrid.transform.Find(BoardCenterDisc.ObjectName);
                if (discTr != null)
                {
                    BoardCenterPhaseRing phaseRing = EnsureChildComponent<BoardCenterPhaseRing>(
                        discTr,
                        BoardCenterPhaseRing.ObjectName);
                    EditorUtility.SetDirty(phaseRing);
                }

                // 3) Current-Turn Standee Dual Orbit + Acrylic Spotlight Rig
                BoardTurnHighlightRig turnRig = EnsureChildComponent<BoardTurnHighlightRig>(
                    boardGrid.transform,
                    BoardTurnHighlightRig.ObjectName);
                EditorUtility.SetDirty(turnRig);

                // 4) Warp Tile Precision Lens Rings + Teleport Light Column Controller
                BoardWarpEffects warpFx = EnsureChildComponent<BoardWarpEffects>(
                    boardGrid.transform,
                    BoardWarpEffects.ObjectName);
                warpFx.RebuildIdleRings();
                EditorUtility.SetDirty(warpFx);

                // 5) Gallery Air Motes & Pit Rising Dust Particles
                BoardGalleryAtmosphereVfx atmoFx = EnsureChildComponent<BoardGalleryAtmosphereVfx>(
                    boardGrid.transform,
                    BoardGalleryAtmosphereVfx.ObjectName);
                atmoFx.Rebuild();
                EditorUtility.SetDirty(atmoFx);
            }

            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (capturePreviews && mainCam != null)
            {
                CaptureCameraPreview(mainCam, "_tmp/map2new-overview.png", mainCam.orthographicSize, 1920, 1080);

                // Capture closeup with temporary Fork Highlight reticle sample (cleaned up right after capture!)
                BoardForkHighlight tempFork = null;
                if (boardGrid != null)
                {
                    tempFork = BoardForkHighlight.Create(boardGrid.transform);
                    BoardTileView[] tiles = boardGrid.GetComponentsInChildren<BoardTileView>(true);
                    List<BoardTileView> sampleTiles = new List<BoardTileView>();
                    for (int i = 0; i < tiles.Length && sampleTiles.Count < 2; i++)
                    {
                        if (tiles[i] != null && (tiles[i].TileType == TileType.Shop || tiles[i].TileType == TileType.Reward))
                        {
                            sampleTiles.Add(tiles[i]);
                        }
                    }

                    if (sampleTiles.Count > 0)
                    {
                        tempFork.Show(
                            sampleTiles,
                            new[] { new Color(0.99f, 0.82f, 0.40f), new Color(0.52f, 0.84f, 0.97f) });
                    }
                }

                try
                {
                    CaptureCameraPreview(mainCam, "_tmp/map2new-closeup-vfx.png", 11.5f, 1920, 1080);
                }
                finally
                {
                    if (tempFork != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempFork.gameObject);
                    }
                }
            }

            Debug.Log("[GalleryOuterStage] Applied gallery stage + 4 optical VFX modules to Assets/Scenes/map2new.unity.");
        }

        private static void SyncBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            // Remove deleted Map1.unity if present
            scenes.RemoveAll(s => string.Equals(s.path, Map1LegacyPath, StringComparison.OrdinalIgnoreCase));

            bool hasMap2New = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (string.Equals(scenes[i].path, Map2NewPath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes[i].enabled = true;
                    hasMap2New = true;
                    break;
                }
            }

            if (!hasMap2New && File.Exists(Map2NewPath))
            {
                int map2Index = scenes.FindIndex(s => string.Equals(s.path, Map2OriginalPath, StringComparison.OrdinalIgnoreCase));
                EditorBuildSettingsScene newEntry = new EditorBuildSettingsScene(Map2NewPath, true);
                if (map2Index >= 0)
                {
                    scenes.Insert(map2Index + 1, newEntry);
                }
                else
                {
                    scenes.Add(newEntry);
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void ConfigurePlinthMaterial(
            Material mat,
            Color baseColor,
            float smoothness,
            float wallTopY,
            float innerR,
            float outerR)
        {
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_ShadowTint", new Color(0.69f, 0.74f, 0.82f, 1f));
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SpecStrength", 0.36f);
            mat.SetFloat("_EnvReflectionStrength", 0.28f);
            mat.SetFloat("_RimStrength", 0.08f);
            mat.SetFloat("_GrainScale", 1.25f);
            mat.SetFloat("_GrainStrength", 0.026f);
            mat.SetFloat("_GrainNormalStrength", 0.055f);
            mat.SetVector("_RingCenter", new Vector4(0.81f, 0.81f, 0f, 0f));
            mat.SetFloat("_InnerRadius", innerR);
            mat.SetFloat("_OuterRadius", outerR);
            mat.SetFloat("_EnableDial", 0.0f);
            mat.SetFloat("_EdgeTrimStrength", 0.0f);
            mat.SetFloat("_EnableCourtyardGrid", 0.0f);
            mat.SetFloat("_ContactAOInnerR", innerR);
            mat.SetFloat("_ContactAOWidth", 1.4f);
            mat.SetFloat("_ContactAOStrength", 0.16f);
            mat.SetFloat("_WallTopY", wallTopY);
            mat.SetFloat("_WallFadeHeight", 4.5f);
            mat.SetColor("_WallBottomColor", new Color(0.58f, 0.62f, 0.69f, 1f));
            mat.SetFloat("_WallGrooveStep", 1.4f);
            mat.SetFloat("_WallGrooveStrength", 0.12f);
            EditorUtility.SetDirty(mat);
        }

        private static VolumeProfile ConfigureMap2NewVolumeProfile(string profilePath)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            for (int i = profile.components.Count - 1; i >= 0; i--)
            {
                if (profile.components[i] == null)
                {
                    profile.components.RemoveAt(i);
                }
            }

            Tonemapping tonemapping = EnsureVolumeComponent<Tonemapping>(profile);
            tonemapping.active = true;
            tonemapping.mode.Override(TonemappingMode.Neutral);

            ColorAdjustments colorAdj = EnsureVolumeComponent<ColorAdjustments>(profile);
            colorAdj.active = true;
            colorAdj.postExposure.Override(0.05f);
            colorAdj.contrast.Override(7f);
            colorAdj.saturation.Override(5f);

            Bloom bloom = EnsureVolumeComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.24f);
            bloom.scatter.Override(0.62f);

            Vignette vignette = EnsureVolumeComponent<Vignette>(profile);
            vignette.active = true;
            vignette.color.Override(new Color(0.08f, 0.10f, 0.14f, 1f));
            vignette.intensity.Override(0.14f);
            vignette.smoothness.Override(0.45f);
            vignette.rounded.Override(false);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T EnsureVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing) && existing != null)
            {
                return existing;
            }

            T component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(component);
            return component;
        }

        private static T EnsureChildComponent<T>(Transform parent, string childName) where T : Component
        {
            Transform child = parent.Find(childName);
            GameObject go;
            if (child == null)
            {
                go = new GameObject(childName);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }
            else
            {
                go = child.gameObject;
            }

            T comp = go.GetComponent<T>();
            if (comp == null)
            {
                comp = go.AddComponent<T>();
            }

            return comp;
        }

        private static void EnsureGlobalVolume(Scene scene, VolumeProfile profile)
        {
            if (profile == null) return;

            GameObject volGo = FindRootObject(scene, "Global Volume");
            if (volGo == null)
            {
                volGo = new GameObject("Global Volume");
                SceneManager.MoveGameObjectToScene(volGo, scene);
            }

            Volume volume = volGo.GetComponent<Volume>();
            if (volume == null)
            {
                volume = volGo.AddComponent<Volume>();
            }

            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
        }

        private static void EnsureGalleryReflectionProbe(Scene scene)
        {
            GameObject probeGo = FindRootObject(scene, "GalleryReflectionProbe");
            if (probeGo == null)
            {
                probeGo = new GameObject("GalleryReflectionProbe");
                SceneManager.MoveGameObjectToScene(probeGo, scene);
            }

            probeGo.transform.position = new Vector3(0.81f, 8.0f, 0.81f);
            ReflectionProbe probe = probeGo.GetComponent<ReflectionProbe>();
            if (probe == null)
            {
                probe = probeGo.AddComponent<ReflectionProbe>();
            }

            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256;
            probe.hdr = true;
            probe.intensity = 0.85f;
            probe.size = new Vector3(180f, 80f, 180f);
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.cullingMask = ~0;
        }

        private static void CaptureCameraPreview(
            Camera cam,
            string outputPath,
            float orthoSize,
            int width,
            int height)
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
                cam.Render();

                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
                Debug.Log($"[GalleryOuterStage] Saved preview: {outputPath}");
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

        private static void RemoveRootIfPresent(Scene scene, string name)
        {
            GameObject go = FindRootObject(scene, name);
            if (go != null)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void RemoveChildIfPresent(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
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

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;

            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, leaf);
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

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }

            return null;
        }

        private static Light FindDirectionalLight(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Light[] lights = root.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        return lights[i];
                    }
                }
            }

            return null;
        }

        private static void SetFloat(SerializedObject so, string propName, float val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.floatValue = val;
        }

        private static void SetInt(SerializedObject so, string propName, int val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.intValue = val;
        }

        private static void SetObject(SerializedObject so, string propName, UnityEngine.Object val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.objectReferenceValue = val;
        }
    }
}
