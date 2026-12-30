using System;
using System.Collections.Generic;
using System.IO;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.EditorTools
{
    /// <summary>
    /// Applies Plan A (Arknights: Endfield — Talos-II Crisp Alpine / Snow-Valley Daylight)
    /// exclusively to Assets/Scenes/map2new.unity and its dedicated GalleryStage/Map2New assets,
    /// without altering Map2.unity or other scenes.
    /// </summary>
    public static class ApplyMap2EndfieldDaylight
    {
        private const string Map2NewScenePath = "Assets/Scenes/map2new.unity";
        private const string MatFolder = "Assets/Resources/GalleryStage";
        private const string UrpAssetPath = "Assets/Settings/URP_PipelineAsset.asset";
        private const string UrpRendererPath = "Assets/Settings/URP_Renderer.asset";
        private const string Map2NewVolumeProfilePath = "Assets/Settings/URP_Map2NewVolumeProfile.asset";
        private const string AtmosphereShaderPath = "Assets/Resources/EndfieldAtmospherePass.shader";

        // Crisp raking alpine sunlight from upper-left: bright front-lit standees + dramatic diagonal shadows
        private static readonly Vector3 SunEuler = new Vector3(28f, 18f, 0f);

        public static void ApplyFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Endfield Plan A] Please exit Play Mode first.");
                return;
            }

            ApplyInternal(capturePreviews: false);
        }

        public static void ApplyAndCaptureFromCommandLine()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Endfield Plan A] Please exit Play Mode first.");
                return;
            }

            ApplyInternal(capturePreviews: true);
        }

        private static void ApplyInternal(bool capturePreviews)
        {
            EnsureUrpPipelineAndRenderer();
            ConfigureEndfieldMaterials();
            VolumeProfile profile = ConfigureEndfieldVolumeProfile(Map2NewVolumeProfilePath);

            Scene activeScene = SceneManager.GetActiveScene();
            Scene scene = string.Equals(activeScene.path, Map2NewScenePath, StringComparison.OrdinalIgnoreCase)
                ? activeScene
                : EditorSceneManager.OpenScene(Map2NewScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open {Map2NewScenePath}");
            }

            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GallerySkybox.mat");

            // 1. Talos-II Crisp Alpine Environment & Cool-Slate Sky Bounce
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.58f, 0.69f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.53f, 0.60f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.21f, 0.24f, 0.29f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.72f;
            RenderSettings.fog = false;

            // 2. Crisp Low-Angle Raking Alpine Sunlight (bright luminous daylight key vs clean cool-slate shadows)
            Light dirLight = FindDirectionalLight(scene);
            if (dirLight != null)
            {
                dirLight.transform.rotation = Quaternion.Euler(SunEuler);
                dirLight.color = new Color(1.0f, 0.988f, 0.968f, 1f);
                dirLight.intensity = 1.72f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.86f;
                dirLight.shadowBias = 0.014f;
                dirLight.shadowNormalBias = 0.14f;
                RenderSettings.sun = dirLight;
                EditorUtility.SetDirty(dirLight);
            }

            // 3. Camera Post-Processing & Depth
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
                camData.dithering = true;
                EditorUtility.SetDirty(mainCam);
                EditorUtility.SetDirty(camData);
            }

            // 4. Global Volume & Reflection Probe
            EnsureGlobalVolume(scene, profile);
            ReflectionProbe probe = EnsureGalleryReflectionProbe(scene);

            // 5. Refresh Board Outer Stage & Atmosphere VFX
            GameObject boardGrid = FindRootObject(scene, "Board_GridLayout");
            if (boardGrid != null)
            {
                // Preserve crisp meadow visibility if BoardCenterMeadow is currently active
                Transform meadowTr = boardGrid.transform.Find(BoardCenterMeadow.ObjectName);
                if (meadowTr != null && meadowTr.gameObject.activeSelf &&
                    profile != null && profile.TryGet(out EndfieldLightingVolume endfieldVol) && endfieldVol != null)
                {
                    endfieldVol.pitMistIntensity.Override(0.06f);
                    endfieldVol.pitMistTopY.Override(-2.2f);
                    EditorUtility.SetDirty(endfieldVol);
                    EditorUtility.SetDirty(profile);
                }

                BoardGalleryOuterStage stage = boardGrid.GetComponentInChildren<BoardGalleryOuterStage>(true);
                if (stage != null)
                {
                    stage.ConfigureMaterials(
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryPlinthUpper.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryPlinthLower.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryTitaniumTrim.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryCoveLight.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryMonolith.mat"),
                        AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/MAT_GalleryAccentLight.mat"));
                    EditorUtility.SetDirty(stage);
                }

                BoardGalleryAtmosphereVfx atmoVfx = boardGrid.GetComponentInChildren<BoardGalleryAtmosphereVfx>(true);
                if (atmoVfx != null)
                {
                    atmoVfx.ApplyLitAtmospherePreset();
                    atmoVfx.Rebuild();
                    EditorUtility.SetDirty(atmoVfx);
                }
            }

            DynamicGI.UpdateEnvironment();
            if (probe != null)
            {
                probe.RenderProbe();
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (capturePreviews && mainCam != null)
            {
                CaptureCameraPreview(mainCam, "_tmp/map2new-endfield-a-overview.png", mainCam.orthographicSize, 1920, 1080);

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
                            new[] { new Color(1.0f, 0.78f, 0.32f), new Color(0.45f, 0.86f, 1.0f) });
                    }
                }

                try
                {
                    CaptureCameraPreview(mainCam, "_tmp/map2new-endfield-a-closeup.png", 11.5f, 1920, 1080);
                }
                finally
                {
                    if (tempFork != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempFork.gameObject);
                    }
                }
            }

            Debug.Log("[Endfield Plan A] Applied Talos-II Crisp Alpine Daylight lighting, contact shadows, glacier pit mist, and ACES color grading to Assets/Scenes/map2new.unity.");
        }

        private static void EnsureUrpPipelineAndRenderer()
        {
            // 1. Ensure HDR Color Grading & crisp orthographic shadow settings on URP_PipelineAsset
            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urpAsset != null)
            {
                SerializedObject urpSo = new SerializedObject(urpAsset);
                bool urpDirty = false;
                SerializedProperty cgMode = urpSo.FindProperty("m_ColorGradingMode");
                if (cgMode != null && cgMode.intValue != (int)ColorGradingMode.HighDynamicRange)
                {
                    cgMode.intValue = (int)ColorGradingMode.HighDynamicRange;
                    urpDirty = true;
                }

                urpDirty |= SetFloatProperty(urpSo, "m_ShadowDistance", 64f);
                urpDirty |= SetFloatProperty(urpSo, "m_ShadowDepthBias", 0.12f);
                urpDirty |= SetFloatProperty(urpSo, "m_ShadowNormalBias", 0.22f);
                urpDirty |= SetIntProperty(urpSo, "m_SoftShadowQuality", 0);

                if (urpDirty)
                {
                    urpSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(urpAsset);
                }
            }

            // 2. Ensure EndfieldLightingFeature is attached on URP_Renderer.asset (Volume-gated -> 0 cost in other scenes)
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);
            if (rendererData == null)
            {
                throw new InvalidOperationException($"URP Renderer not found at {UrpRendererPath}");
            }

            EndfieldLightingFeature feature = null;
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                if (rendererData.rendererFeatures[i] is EndfieldLightingFeature existing)
                {
                    feature = existing;
                    break;
                }
            }

            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<EndfieldLightingFeature>();
                feature.name = nameof(EndfieldLightingFeature);
                AssetDatabase.AddObjectToAsset(feature, rendererData);
                rendererData.rendererFeatures.Add(feature);
            }

            feature.SetActive(true);

            Shader atmoShader = AssetDatabase.LoadAssetAtPath<Shader>(AtmosphereShaderPath)
                ?? Shader.Find("Hidden/ProjectArtOfAll/EndfieldAtmospherePass");
            if (atmoShader != null)
            {
                SerializedObject fso = new SerializedObject(feature);
                SerializedProperty shaderProp = fso.FindProperty("atmosphereShader");
                if (shaderProp != null)
                {
                    shaderProp.objectReferenceValue = atmoShader;
                    fso.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Tune SSAO for crisp full-res contact definition (Downsample=false, Gaussian blur)
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                ScriptableRendererFeature rf = rendererData.rendererFeatures[i];
                if (rf != null && rf.GetType().Name == "ScreenSpaceAmbientOcclusion")
                {
                    SerializedObject sso = new SerializedObject(rf);
                    SerializedProperty settings = sso.FindProperty("m_Settings");
                    if (settings != null)
                    {
                        SetBoolIfPresent(settings, "Downsample", false);
                        SetIntIfPresent(settings, "BlurQuality", 1); // Medium (Gaussian)
                        SetFloatIfPresent(settings, "Radius", 0.36f);
                        SetFloatIfPresent(settings, "Intensity", 0.85f);
                        SetFloatIfPresent(settings, "DirectLightingStrength", 0.25f);
                        sso.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(rf);
                    }
                }
            }

            EditorUtility.SetDirty(feature);
            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);
        }

        private static void ConfigureEndfieldMaterials()
        {
            Shader stageShader = Shader.Find("ProjectArtOfAll/GalleryStageSurface");
            Shader skyShader = Shader.Find("ProjectArtOfAll/GalleryStudioSkybox");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");

            if (stageShader == null || skyShader == null || urpLit == null || urpUnlit == null)
            {
                throw new InvalidOperationException("Missing required shaders for Endfield Plan A materials.");
            }

            // Align skybox solar highlight & scatter with the exact directional light vector (toward sun)
            Vector3 towardSun = -(Quaternion.Euler(SunEuler) * Vector3.forward);

            // 1. Talos-II Crisp Alpine Skybox (bright daylight mountain sky + sharp HDR sun)
            Material skyMat = EnsureMaterial($"{MatFolder}/MAT_GallerySkybox.mat", skyShader);
            skyMat.SetColor("_ZenithColor", new Color(0.46f, 0.60f, 0.78f, 1f));
            skyMat.SetColor("_HorizonColor", new Color(0.85f, 0.89f, 0.94f, 1f));
            skyMat.SetColor("_NadirColor", new Color(0.25f, 0.30f, 0.37f, 1f));
            skyMat.SetColor("_SoftboxColor", new Color(1.36f, 1.34f, 1.28f, 1f));
            skyMat.SetVector("_SoftboxDir", new Vector4(towardSun.x, towardSun.y, towardSun.z, 0f));
            skyMat.SetFloat("_SoftboxSharpness", 22.0f);
            skyMat.SetFloat("_SoftboxStrength", 0.44f);
            skyMat.SetColor("_HorizonGlowColor", new Color(0.92f, 0.95f, 0.98f, 1f));
            skyMat.SetFloat("_HorizonGlowStrength", 0.26f);
            skyMat.SetFloat("_SunDiskStrength", 1.75f);
            skyMat.SetFloat("_Exposure", 1.02f);
            EditorUtility.SetDirty(skyMat);

            // 2. Inner Ring: Crisp Honed Architectural White-Cool Marble + Cool-Slate Shadow Tint
            Material innerRingMat = EnsureMaterial($"{MatFolder}/MAT_GalleryInnerRing.mat", stageShader);
            innerRingMat.SetColor("_BaseColor", new Color(0.925f, 0.935f, 0.95f, 1f));
            innerRingMat.SetColor("_ShadowTint", new Color(0.56f, 0.62f, 0.72f, 1f));
            innerRingMat.SetFloat("_Smoothness", 0.46f);
            innerRingMat.SetFloat("_SpecStrength", 0.36f);
            innerRingMat.SetFloat("_EnvReflectionStrength", 0.30f);
            innerRingMat.SetFloat("_RimStrength", 0.04f);
            innerRingMat.SetFloat("_GrainScale", 1.7f);
            innerRingMat.SetFloat("_GrainStrength", 0.036f);
            innerRingMat.SetFloat("_GrainNormalStrength", 0.095f);
            innerRingMat.SetFloat("_FrostSparkleStrength", 0.06f);
            innerRingMat.SetFloat("_FrostSparkleDensity", 26.0f);
            innerRingMat.SetColor("_GrooveColor", new Color(0.22f, 0.25f, 0.30f, 1f));
            innerRingMat.SetFloat("_GrooveStrength", 0.90f);
            innerRingMat.SetColor("_EdgeTrimColor", new Color(0.48f, 0.51f, 0.56f, 1f));
            innerRingMat.SetFloat("_EdgeTrimStrength", 0.60f);
            innerRingMat.SetColor("_WallBottomColor", new Color(0.44f, 0.48f, 0.55f, 1f));
            innerRingMat.SetFloat("_WallGrooveStrength", 0.20f);
            EditorUtility.SetDirty(innerRingMat);

            // 3. Outer Courtyard Deck: Crisp Matte Cool Concrete/Limestone with Expansion Joints
            Material outerDeckMat = EnsureMaterial($"{MatFolder}/MAT_GalleryOuterDeck.mat", stageShader);
            outerDeckMat.SetColor("_BaseColor", new Color(0.80f, 0.82f, 0.85f, 1f));
            outerDeckMat.SetColor("_ShadowTint", new Color(0.52f, 0.58f, 0.68f, 1f));
            outerDeckMat.SetFloat("_Smoothness", 0.20f);
            outerDeckMat.SetFloat("_SpecStrength", 0.20f);
            outerDeckMat.SetFloat("_EnvReflectionStrength", 0.16f);
            outerDeckMat.SetFloat("_RimStrength", 0.03f);
            outerDeckMat.SetFloat("_GrainScale", 0.90f);
            outerDeckMat.SetFloat("_GrainStrength", 0.042f);
            outerDeckMat.SetFloat("_GrainNormalStrength", 0.11f);
            outerDeckMat.SetFloat("_FrostSparkleStrength", 0.08f);
            outerDeckMat.SetFloat("_FrostSparkleDensity", 14.0f);
            outerDeckMat.SetColor("_GridLineColor", new Color(0.46f, 0.50f, 0.56f, 1f));
            outerDeckMat.SetFloat("_GridLineStrength", 0.65f);
            outerDeckMat.SetFloat("_ContactAOStrength", 0.32f);
            outerDeckMat.SetColor("_WallBottomColor", new Color(0.40f, 0.44f, 0.50f, 1f));
            EditorUtility.SetDirty(outerDeckMat);

            // 4. Stepped Plinths: Layered Architectural Cool White-Gray Concrete
            Material upperPlinthMat = EnsureMaterial($"{MatFolder}/MAT_GalleryPlinthUpper.mat", stageShader);
            ApplyAlpinePlinthTuning(upperPlinthMat, new Color(0.885f, 0.898f, 0.915f, 1f), 0.34f, 0.06f);

            Material lowerPlinthMat = EnsureMaterial($"{MatFolder}/MAT_GalleryPlinthLower.mat", stageShader);
            ApplyAlpinePlinthTuning(lowerPlinthMat, new Color(0.835f, 0.852f, 0.875f, 1f), 0.28f, 0.06f);

            // 5. Perimeter Monoliths & Benches: Talos-II Industrial Cool Concrete
            Material monolithMat = EnsureMaterial($"{MatFolder}/MAT_GalleryMonolith.mat", stageShader);
            monolithMat.SetColor("_BaseColor", new Color(0.88f, 0.895f, 0.915f, 1f));
            monolithMat.SetColor("_ShadowTint", new Color(0.54f, 0.60f, 0.70f, 1f));
            monolithMat.SetFloat("_Smoothness", 0.30f);
            monolithMat.SetFloat("_SpecStrength", 0.26f);
            monolithMat.SetFloat("_EnvReflectionStrength", 0.22f);
            monolithMat.SetFloat("_RimStrength", 0.035f);
            monolithMat.SetFloat("_FrostSparkleStrength", 0.04f);
            monolithMat.SetColor("_WallBottomColor", new Color(0.54f, 0.58f, 0.64f, 1f));
            monolithMat.SetFloat("_WallGrooveStrength", 0.16f);
            EditorUtility.SetDirty(monolithMat);

            // 6. Brushed Gunmetal Anodized Titanium (Endfield dark industrial trim)
            Material titaniumMat = EnsureMaterial($"{MatFolder}/MAT_GalleryTitaniumTrim.mat", urpLit);
            titaniumMat.SetColor("_BaseColor", new Color(0.18f, 0.21f, 0.26f, 1f));
            titaniumMat.SetFloat("_Metallic", 0.82f);
            titaniumMat.SetFloat("_Smoothness", 0.54f);
            titaniumMat.SetFloat("_EnvironmentReflections", 1f);
            titaniumMat.SetFloat("_SpecularHighlights", 1f);
            EditorUtility.SetDirty(titaniumMat);

            // 7. Crisp Glacier Cyan-White Cove & Platinum-White Accent Lights
            Material coveLightMat = EnsureMaterial($"{MatFolder}/MAT_GalleryCoveLight.mat", urpUnlit);
            coveLightMat.SetColor("_BaseColor", new Color(1.55f, 1.98f, 2.38f, 1f));
            EditorUtility.SetDirty(coveLightMat);

            Material accentLightMat = EnsureMaterial($"{MatFolder}/MAT_GalleryAccentLight.mat", urpUnlit);
            accentLightMat.SetColor("_BaseColor", new Color(2.15f, 1.92f, 1.48f, 1f));
            EditorUtility.SetDirty(accentLightMat);
        }

        private static void ApplyAlpinePlinthTuning(Material mat, Color baseColor, float smoothness, float frostSparkle)
        {
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_ShadowTint", new Color(0.54f, 0.60f, 0.70f, 1f));
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SpecStrength", 0.28f);
            mat.SetFloat("_EnvReflectionStrength", 0.24f);
            mat.SetFloat("_RimStrength", 0.035f);
            mat.SetFloat("_GrainStrength", 0.038f);
            mat.SetFloat("_GrainNormalStrength", 0.10f);
            mat.SetFloat("_FrostSparkleStrength", frostSparkle);
            mat.SetFloat("_FrostSparkleDensity", 20.0f);
            mat.SetFloat("_ContactAOStrength", 0.22f);
            mat.SetColor("_WallBottomColor", new Color(0.48f, 0.53f, 0.60f, 1f));
            mat.SetFloat("_WallGrooveStrength", 0.15f);
            EditorUtility.SetDirty(mat);
        }

        private static VolumeProfile ConfigureEndfieldVolumeProfile(string profilePath)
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

            // 1. Filmic ACES Tonemapping (clean highlight roll-off + rich industrial depth)
            Tonemapping tonemapping = EnsureVolumeComponent<Tonemapping>(profile);
            tonemapping.active = true;
            tonemapping.mode.Override(TonemappingMode.ACES);

            // 1b. Crisp Neutral-Warm Sunlight White Balance
            WhiteBalance whiteBalance = EnsureVolumeComponent<WhiteBalance>(profile);
            whiteBalance.active = true;
            whiteBalance.temperature.Override(1.5f);
            whiteBalance.tint.Override(0f);

            // 2. Restrained High-Clarity Color Adjustments
            ColorAdjustments colorAdj = EnsureVolumeComponent<ColorAdjustments>(profile);
            colorAdj.active = true;
            colorAdj.postExposure.Override(0.08f);
            colorAdj.contrast.Override(14f);
            colorAdj.saturation.Override(-2f);
            colorAdj.colorFilter.Override(Color.white);
            colorAdj.hueShift.Override(0f);

            // 3. Crisp Sunlit Highlight / Cool-Slate Shadow Split Toning
            SplitToning splitToning = EnsureVolumeComponent<SplitToning>(profile);
            splitToning.active = true;
            splitToning.shadows.Override(new Color(0.45f, 0.50f, 0.57f, 1f));
            splitToning.highlights.Override(new Color(1.00f, 0.992f, 0.978f, 1f));
            splitToning.balance.Override(-24f);

            // 4. Clean Neutral-Warm Highlight / Cool-Slate Shadow Balance
            ShadowsMidtonesHighlights smh = EnsureVolumeComponent<ShadowsMidtonesHighlights>(profile);
            smh.active = true;
            smh.shadows.Override(new Vector4(0.98f, 1.00f, 1.03f, 0.00f));
            smh.midtones.Override(new Vector4(1.00f, 1.00f, 1.00f, 0.00f));
            smh.highlights.Override(new Vector4(1.01f, 1.005f, 0.995f, 0.01f));
            smh.shadowsStart.Override(0f);
            smh.shadowsEnd.Override(0.28f);
            smh.highlightsStart.Override(0.55f);
            smh.highlightsEnd.Override(1.0f);

            // 5. Crisp Tight Bloom (Half downscale + 5 iterations + high-quality filtering)
            Bloom bloom = EnsureVolumeComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(1.42f);
            bloom.intensity.Override(0.14f);
            bloom.scatter.Override(0.46f);
            bloom.downscale.Override(BloomDownscaleMode.Half);
            bloom.maxIterations.Override(5);
            bloom.highQualityFiltering.Override(true);

            // 6. Subtle Deep Slate-Navy Vignette
            Vignette vignette = EnsureVolumeComponent<Vignette>(profile);
            vignette.active = true;
            vignette.color.Override(new Color(0.06f, 0.08f, 0.11f, 1f));
            vignette.intensity.Override(0.10f);
            vignette.smoothness.Override(0.50f);
            vignette.rounded.Override(false);

            // 7. Endfield Plan A Contact Shadows + Glacier Mist + Crisp Alpine Aerial Scatter
            EndfieldLightingVolume endfield = EnsureVolumeComponent<EndfieldLightingVolume>(profile);
            endfield.active = true;
            endfield.enableEffect.Override(true);
            endfield.contactShadowIntensity.Override(0.54f);
            endfield.contactShadowLength.Override(0.72f);
            endfield.contactShadowThickness.Override(0.45f);
            endfield.contactShadowBias.Override(0.020f);
            endfield.contactShadowTint.Override(new Color(0.32f, 0.38f, 0.47f, 1f));

            endfield.pitMistIntensity.Override(0.64f);
            endfield.pitMistTopY.Override(-0.45f);
            endfield.pitMistBottomY.Override(-8.5f);
            endfield.pitMistUpperColor.Override(new Color(0.76f, 0.82f, 0.89f, 1f));
            endfield.pitMistDeepColor.Override(new Color(0.16f, 0.21f, 0.28f, 1f));

            endfield.radialHazeIntensity.Override(0.14f);
            endfield.radialHazeStartRadius.Override(36.0f);
            endfield.radialHazeEndRadius.Override(78.0f);
            endfield.stageCenterXZ.Override(new Vector2(0.81f, 0.81f));
            endfield.radialHazeColor.Override(new Color(0.80f, 0.85f, 0.91f, 1f));

            endfield.sunScatterIntensity.Override(0.06f);
            endfield.sunScatterColor.Override(new Color(1.10f, 1.08f, 1.03f, 1f));
            endfield.sunScatterPower.Override(3.8f);

            // 8. World-Space Shadow-Clipped Volumetric Sun Shafts (2.1)
            endfield.volumetricShaftIntensity.Override(0.28f);
            endfield.volumetricShaftColor.Override(new Color(1.16f, 1.14f, 1.08f, 1f));
            endfield.volumetricShaftMinY.Override(-7.2f);
            endfield.volumetricShaftMaxY.Override(5.2f);
            endfield.volumetricShaftBreakStrength.Override(0.94f);
            endfield.volumetricShaftBandScale.Override(0.038f);
            endfield.volumetricShaftPitBoost.Override(1.22f);
            endfield.volumetricShaftBoardProtect.Override(0.88f);
            endfield.volumetricShaftPointLightScatter.Override(0.24f);
            endfield.volumetricShaftDriftSpeed.Override(0.16f);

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
            EditorUtility.SetDirty(volume);
        }

        private static ReflectionProbe EnsureGalleryReflectionProbe(Scene scene)
        {
            GameObject probeGo = FindRootObject(scene, "GalleryReflectionProbe");
            if (probeGo == null)
            {
                probeGo = new GameObject("GalleryReflectionProbe");
                SceneManager.MoveGameObjectToScene(probeGo, scene);
            }

            probeGo.transform.position = new Vector3(0.81f, 9.0f, 0.81f);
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
            probe.intensity = 1.0f;
            probe.size = new Vector3(180f, 80f, 180f);
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.cullingMask = ~0;
            EditorUtility.SetDirty(probe);
            return probe;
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
                // Update VolumeManager stack cleanly for this camera before rendering in batchmode
                VolumeManager.instance.Update(cam.transform, 1);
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
                Debug.Log($"[Endfield Plan A] Saved preview: {outputPath}");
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

        private static bool SetFloatProperty(SerializedObject so, string name, float value)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p != null && p.propertyType == SerializedPropertyType.Float && !Mathf.Approximately(p.floatValue, value))
            {
                p.floatValue = value;
                return true;
            }
            return false;
        }

        private static bool SetIntProperty(SerializedObject so, string name, int value)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p != null &&
                (p.propertyType == SerializedPropertyType.Enum || p.propertyType == SerializedPropertyType.Integer) &&
                p.intValue != value)
            {
                p.intValue = value;
                return true;
            }
            return false;
        }

        private static void SetFloatIfPresent(SerializedProperty parent, string name, float value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null && p.propertyType == SerializedPropertyType.Float) p.floatValue = value;
        }

        private static void SetBoolIfPresent(SerializedProperty parent, string name, bool value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null && p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value;
        }

        private static void SetIntIfPresent(SerializedProperty parent, string name, int value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null && (p.propertyType == SerializedPropertyType.Enum || p.propertyType == SerializedPropertyType.Integer))
            {
                p.intValue = value;
            }
        }
    }
}
