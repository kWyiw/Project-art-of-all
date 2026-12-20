using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.EditorTools
{
    public static class UrpLookDevRunner
    {
        [MenuItem("Tools/URP/Apply Acrylic & Lighting")]
        public static void ApplyLookDev()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[URP LookDev] Please exit Play Mode first, then run Tools -> URP -> Apply Acrylic & Lighting.");
                return;
            }
            ApplyAcrylicShader("Assets/Resources/Standees/AstronautGirl/MAT_Astronaut_Acrylic.mat");
            ApplyAcrylicShader("Assets/Resources/Standees/RedHood/MAT_Standee_Acrylic.mat");
            BrightenStandeePrintMaterials();

            ApplySnowGroundMaterial("Assets/Resources/BoardCenterGround.mat");
            RestoreTilePedestalMaterial("Assets/Resources/BoardOuterBorder.mat");
            ApplyCleanWhiteMarbleMaterial("Assets/Resources/BoardCenterRing.mat", 0.76f);

            ConfigureRenderer("Assets/Settings/URP_Renderer.asset");
            VolumeProfile volumeProfile = EnsureGlobalVolumeProfile("Assets/Settings/URP_GlobalVolumeProfile.asset");

            if (System.IO.File.Exists("Assets/Scenes/Map1.unity"))
            {
                ConfigureSceneLighting(
                    "Assets/Scenes/Map1.unity",
                    new Color(1.0f, 0.97f, 0.92f, 1.0f),
                    1.12f,
                    new Vector3(46f, 10f, 0f),
                    0.72f,
                    volumeProfile);
            }

            ConfigureSceneLighting(
                "Assets/Scenes/Map2.unity",
                new Color(0.97f, 0.98f, 1.0f, 1.0f),
                1.12f,
                new Vector3(46f, 10f, 0f),
                0.74f,
                volumeProfile);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[URP LookDev] Applied snow ground, smooth white marble ring, Skybox camera clear, Neutral tonemapping, and cross-lighting.");
        }

        private static void ApplySnowGroundMaterial(string matPath)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader snowShader = Shader.Find("ProjectArtOfAll/SnowGround");
            if (mat == null || snowShader == null)
            {
                Debug.LogWarning($"[URP LookDev] Missing material or SnowGround shader for {matPath}");
                return;
            }

            mat.shader = snowShader;
            mat.SetColor("_BaseColor", new Color(0.86f, 0.89f, 0.93f, 1f));
            mat.SetColor("_ShadowTint", new Color(0.55f, 0.65f, 0.80f, 1f));
            mat.SetColor("_RimColor", new Color(0.84f, 0.91f, 1.0f, 1f));
            mat.SetFloat("_RimPower", 3.5f);
            mat.SetFloat("_RimStrength", 0.16f);
            mat.SetFloat("_SparkleDensity", 85f);
            mat.SetFloat("_SparkleStrength", 0.40f);
            EditorUtility.SetDirty(mat);
        }

        private static void RestoreTilePedestalMaterial(string matPath)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null || urpLit == null)
            {
                return;
            }

            mat.shader = urpLit;
            mat.SetTexture("_BaseMap", null);
            mat.SetColor("_BaseColor", new Color(0.42f, 0.44f, 0.47f, 1f));
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.22f);
            mat.SetFloat("_ClearCoatMask", 0f);
            mat.SetFloat("_ClearCoatSmoothness", 0f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            EditorUtility.SetDirty(mat);
        }

        private static void ApplyCleanWhiteMarbleMaterial(string matPath, float smoothness)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null || urpLit == null)
            {
                return;
            }

            mat.shader = urpLit;
            mat.SetTexture("_BaseMap", null);
            mat.SetColor("_BaseColor", new Color(0.84f, 0.84f, 0.83f, 1f));
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_ClearCoatMask", 0.55f);
            mat.SetFloat("_ClearCoatSmoothness", 0.85f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            EditorUtility.SetDirty(mat);
        }

        private static void BrightenStandeePrintMaterials()
        {
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Resources/Standees" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("_Print.mat", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || !mat.HasProperty("_BaseMap"))
                {
                    continue;
                }

                Texture baseMap = mat.GetTexture("_BaseMap");
                if (baseMap != null)
                {
                    mat.SetTexture("_EmissionMap", baseMap);
                    mat.SetColor("_EmissionColor", new Color(0.62f, 0.62f, 0.62f, 1f));
                    mat.EnableKeyword("_EMISSION");
                    EditorUtility.SetDirty(mat);
                }
            }
        }

        private static void ApplyAcrylicShader(string matPath)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader acrylicShader = Shader.Find("ProjectArtOfAll/AcrylicStandee");
            if (mat == null || acrylicShader == null)
            {
                Debug.LogWarning($"[URP LookDev] Missing material or shader for {matPath}");
                return;
            }

            mat.shader = acrylicShader;
            mat.SetColor("_BaseColor", new Color(0.90f, 0.96f, 1.0f, 1.0f));
            mat.SetColor("_EdgeColor", new Color(0.86f, 0.95f, 1.0f, 1.0f));
            mat.SetFloat("_BaseAlpha", 0.035f);
            mat.SetFloat("_EdgeAlpha", 0.48f);
            mat.SetFloat("_FresnelPower", 2.8f);
            mat.SetFloat("_Shininess", 96f);
            mat.SetFloat("_SpecularStrength", 1.05f);
            mat.SetFloat("_Translucency", 0.55f);
            mat.SetFloat("_Cull", 2f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureRenderer(string rendererPath)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                Debug.LogWarning($"[URP LookDev] RendererData not found at {rendererPath}");
                return;
            }

            PostProcessData ppData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if (ppData != null && rendererData.postProcessData != ppData)
            {
                rendererData.postProcessData = ppData;
            }

            EnsureSsaoFeature(rendererData);
            RemoveVolumetricFogFeature(rendererData);
            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);
        }

        private static Type FindTypeByName(string typeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }

                if (types == null) continue;
                foreach (var t in types)
                {
                    if (t != null && string.Equals(t.Name, typeName, StringComparison.Ordinal))
                    {
                        return t;
                    }
                }
            }
            return null;
        }

        private static void RemoveVolumetricFogFeature(UniversalRendererData rendererData)
        {
            Type fogFeatureType = FindTypeByName("VolumetricFogRendererFeature");
            if (fogFeatureType == null)
            {
                return;
            }

            for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
            {
                ScriptableRendererFeature feature = rendererData.rendererFeatures[i];
                if (feature != null && feature.GetType() == fogFeatureType)
                {
                    rendererData.rendererFeatures.RemoveAt(i);
                    UnityEngine.Object.DestroyImmediate(feature, true);
                }
            }
        }

        private static void EnsureSsaoFeature(UniversalRendererData rendererData)
        {
            Type ssaoType = Type.GetType(
                "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion, Unity.RenderPipelines.Universal.Runtime");
            if (ssaoType == null)
            {
                return;
            }

            ScriptableRendererFeature ssaoFeature = null;
            foreach (ScriptableRendererFeature feature in rendererData.rendererFeatures)
            {
                if (feature != null && feature.GetType() == ssaoType)
                {
                    ssaoFeature = feature;
                    break;
                }
            }

            if (ssaoFeature == null)
            {
                ssaoFeature = ScriptableObject.CreateInstance(ssaoType) as ScriptableRendererFeature;
                if (ssaoFeature == null)
                {
                    return;
                }

                ssaoFeature.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssaoFeature, rendererData);
                rendererData.rendererFeatures.Add(ssaoFeature);
            }

            ssaoFeature.SetActive(true);

            SerializedObject so = new SerializedObject(ssaoFeature);
            SerializedProperty settingsProp = so.FindProperty("m_Settings");
            if (settingsProp != null)
            {
                SetFloatIfPresent(settingsProp, "Intensity", 0.95f);
                SetFloatIfPresent(settingsProp, "Radius", 0.55f);
                SetFloatIfPresent(settingsProp, "DirectLightingStrength", 0.5f);
                SetFloatIfPresent(settingsProp, "Falloff", 100f);
                SetBoolIfPresent(settingsProp, "Downsample", false);
                SetBoolIfPresent(settingsProp, "AfterOpaque", false);
                SetIntIfPresent(settingsProp, "Source", 1);
                SetIntIfPresent(settingsProp, "NormalSamples", 2);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(ssaoFeature);
        }

        private static VolumeProfile EnsureGlobalVolumeProfile(string profilePath)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            // 清理历史上因未调用 AddObjectToAsset 退化而成的空引用条目。
            for (int i = profile.components.Count - 1; i >= 0; i--)
            {
                if (profile.components[i] == null)
                {
                    profile.components.RemoveAt(i);
                }
            }

            Tonemapping tonemapping = EnsureVolumeComponent<Tonemapping>(profile);
            tonemapping.active = false;
            tonemapping.mode.Override(TonemappingMode.None);

            ColorAdjustments colorAdj = EnsureVolumeComponent<ColorAdjustments>(profile);
            colorAdj.active = true;
            colorAdj.contrast.Override(6f);
            colorAdj.saturation.Override(6f);

            Bloom bloom = EnsureVolumeComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.12f);
            bloom.scatter.Override(0.55f);

            Vignette vignette = EnsureVolumeComponent<Vignette>(profile);
            vignette.active = false;

            RemoveVolumetricFogVolume(profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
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

        private static void RemoveVolumetricFogVolume(VolumeProfile profile)
        {
            Type fogVolType = FindTypeByName("VolumetricFogVolumeComponent");
            if (fogVolType == null)
            {
                return;
            }

            for (int i = profile.components.Count - 1; i >= 0; i--)
            {
                VolumeComponent c = profile.components[i];
                if (c != null && c.GetType() == fogVolType)
                {
                    profile.components.RemoveAt(i);
                    UnityEngine.Object.DestroyImmediate(c, true);
                }
            }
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

        private static void ConfigureSceneLighting(
            string scenePath,
            Color keyColor,
            float keyIntensity,
            Vector3 keyEuler,
            float shadowStrength,
            VolumeProfile volumeProfile)
        {
            string activeScenePath = SceneManager.GetActiveScene().path;
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[URP LookDev] Failed to open scene {scenePath}");
                return;
            }

            RemoveObjectIfPresent(scene, "StandeeRimLight");
            RemoveObjectIfPresent(scene, "BoardFillLight");

            Light keyLight = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Light[] lights = root.GetComponentsInChildren<Light>(true);
                foreach (Light l in lights)
                {
                    if (l.type == LightType.Directional && l.gameObject.name == "Directional Light")
                    {
                        keyLight = l;
                        break;
                    }
                }
                if (keyLight != null) break;
            }

            if (keyLight == null)
            {
                GameObject go = new GameObject("Directional Light");
                SceneManager.MoveGameObjectToScene(go, scene);
                keyLight = go.AddComponent<Light>();
                keyLight.type = LightType.Directional;
            }

            keyLight.color = keyColor;
            keyLight.intensity = keyIntensity;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = shadowStrength;
            keyLight.shadowBias = 0.025f;
            keyLight.shadowNormalBias = 0.25f;
            keyLight.transform.rotation = Quaternion.Euler(keyEuler);

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                UniversalAdditionalCameraData camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null)
                {
                    camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }
                camData.renderPostProcessing = true;
            }

            EnsureGlobalVolume(scene, volumeProfile);

            var borders = UnityEngine.Object.FindObjectsOfType<ProjectArtOfAll.Board.BoardOuterBorder>(true);
            foreach (var b in borders)
            {
                if (b != null && b.gameObject.scene == scene)
                {
                    SerializedObject bso = new SerializedObject(b);
                    SerializedProperty solidProp = bso.FindProperty("solid");
                    if (solidProp != null)
                    {
                        solidProp.boolValue = false;
                        bso.ApplyModifiedPropertiesWithoutUndo();
                    }
                    b.Rebuild();
                    MeshFilter mf = b.GetComponent<MeshFilter>();
                    int vCount = mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0;
                    Debug.Log($"[URP LookDev] Rebuilt BoardOuterBorder in {scene.name}: solid={b.IsSolid}, vertices={vCount}");
                }
            }

            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.0f;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (!string.IsNullOrEmpty(activeScenePath) && activeScenePath != scenePath)
            {
                EditorSceneManager.OpenScene(activeScenePath, OpenSceneMode.Single);
            }
        }

        private static void EnsureGlobalVolume(Scene scene, VolumeProfile profile)
        {
            if (profile == null) return;

            GameObject volObj = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Global Volume")
                {
                    volObj = root;
                    break;
                }
            }

            if (volObj == null)
            {
                volObj = new GameObject("Global Volume");
                SceneManager.MoveGameObjectToScene(volObj, scene);
            }

            Volume volume = volObj.GetComponent<Volume>();
            if (volume == null)
            {
                volume = volObj.AddComponent<Volume>();
            }
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
        }

        private static void RemoveObjectIfPresent(Scene scene, string objectName)
        {
            List<GameObject> toDestroy = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == objectName)
                {
                    toDestroy.Add(root);
                }
            }

            foreach (GameObject go in toDestroy)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
