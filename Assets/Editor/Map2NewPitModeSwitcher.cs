using System;
using System.IO;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectArtOfAll.EditorTools
{
    public enum Map2NewPitMode
    {
        BlackMist = 0,
        MeadowGrass = 1
    }

    /// <summary>
    /// Switches map2new's inner pit between Black Mist Abyss and Alpine Meadow Grass
    /// (seamless tangent-space normal-mapped turf + 3D curved grass blade tufts),
    /// and provides a tabbed Switcher Window under Tools.
    /// </summary>
    public static class Map2NewPitModeSwitcher
    {
        private const string Map2NewScenePath = "Assets/Scenes/map2new.unity";
        private const string MeadowFolder = "Assets/Resources/GalleryStage/Meadow";
        private const string TurfAlbedoTexPath = MeadowFolder + "/TEX_AlpineMeadow_Albedo.png";
        private const string TurfNormalTexPath = MeadowFolder + "/TEX_AlpineMeadow_Normal.png";
        private const string TurfMatPath = MeadowFolder + "/MAT_EndfieldMeadowTurf.mat";
        private const string GrassMatPath = MeadowFolder + "/MAT_EndfieldMeadowGrass.mat";
        private const string Map2NewVolumeProfilePath = "Assets/Settings/URP_Map2NewVolumeProfile.asset";

        public static void SwitchToMeadowGrass()
        {
            ApplyPitMode(Map2NewPitMode.MeadowGrass, regenerateTextures: false);
        }

        public static void SwitchToBlackMist()
        {
            ApplyPitMode(Map2NewPitMode.BlackMist, regenerateTextures: false);
        }

        public static Map2NewPitMode DetectCurrentPitMode()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid())
            {
                return Map2NewPitMode.BlackMist;
            }

            GameObject boardGrid = FindRootObject(active, "Board_GridLayout");
            if (boardGrid == null)
            {
                return Map2NewPitMode.BlackMist;
            }

            Transform meadowTr = boardGrid.transform.Find(BoardCenterMeadow.ObjectName);
            if (meadowTr != null && meadowTr.gameObject.activeSelf)
            {
                return Map2NewPitMode.MeadowGrass;
            }

            return Map2NewPitMode.BlackMist;
        }

        public static void ApplyPitMode(Map2NewPitMode mode, bool regenerateTextures)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Map2New PitMode] Please exit Play Mode before switching pit mode.");
                return;
            }

            Material turfMat = null;
            Material grassMat = null;
            if (mode == Map2NewPitMode.MeadowGrass)
            {
                EnsureMeadowAssets(regenerateTextures, out turfMat, out grassMat);
            }

            Scene activeScene = SceneManager.GetActiveScene();
            Scene scene = string.Equals(activeScene.path, Map2NewScenePath, StringComparison.OrdinalIgnoreCase)
                ? activeScene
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

            // 1. Toggle BoardCenterShadowMask (the black pit mist gradient)
            Transform shadowMaskTr = boardGrid.transform.Find(BoardCenterShadowMask.ObjectName);
            if (shadowMaskTr != null)
            {
                shadowMaskTr.gameObject.SetActive(mode == Map2NewPitMode.BlackMist);
                EditorUtility.SetDirty(shadowMaskTr.gameObject);
            }

            // 2. Toggle / build BoardCenterMeadow (normal-mapped turf + 3D grass blades)
            Transform meadowTr = boardGrid.transform.Find(BoardCenterMeadow.ObjectName);
            if (mode == Map2NewPitMode.MeadowGrass)
            {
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
                EditorUtility.SetDirty(meadowGo);
                EditorUtility.SetDirty(meadow);
            }
            else if (meadowTr != null)
            {
                meadowTr.gameObject.SetActive(false);
                EditorUtility.SetDirty(meadowTr.gameObject);
            }

            // 3. Adjust EndfieldLightingVolume pit mist intensity so grass stays crisp & vibrant
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Map2NewVolumeProfilePath);
            if (profile != null && profile.TryGet(out EndfieldLightingVolume endfieldVol) && endfieldVol != null)
            {
                if (mode == Map2NewPitMode.MeadowGrass)
                {
                    // Keep just a whisper of alpine valley air near the deepest seams without washing out the grass
                    endfieldVol.pitMistIntensity.Override(0.06f);
                    endfieldVol.pitMistTopY.Override(-2.2f);
                    endfieldVol.pitMistBottomY.Override(-8.5f);
                }
                else
                {
                    endfieldVol.pitMistIntensity.Override(0.64f);
                    endfieldVol.pitMistTopY.Override(-0.45f);
                    endfieldVol.pitMistBottomY.Override(-8.5f);
                }

                EditorUtility.SetDirty(endfieldVol);
                EditorUtility.SetDirty(profile);
            }

            // 4. Refresh Reflection Probe so surrounding titanium/marble reflects the meadow or abyss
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

            Debug.Log(mode == Map2NewPitMode.MeadowGrass
                ? "[Map2New PitMode] Switched inner pit to Endfield Meadow Grass (normal-mapped turf + 3D curved grass blades)."
                : "[Map2New PitMode] Switched inner pit back to Black Mist Abyss.");
        }

        public static void EnsureMeadowAssets(bool forceRegenerateTextures, out Material turfMat, out Material grassMat)
        {
            EnsureFolder(MeadowFolder);

            if (forceRegenerateTextures || !File.Exists(TurfAlbedoTexPath) || !File.Exists(TurfNormalTexPath))
            {
                GenerateSeamlessMeadowTextures(512, TurfAlbedoTexPath, TurfNormalTexPath);
                AssetDatabase.ImportAsset(TurfAlbedoTexPath, ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(TurfNormalTexPath, ImportAssetOptions.ForceUpdate);
                ConfigureTextureImporters(TurfAlbedoTexPath, TurfNormalTexPath);
            }
            else
            {
                ConfigureTextureImporters(TurfAlbedoTexPath, TurfNormalTexPath);
            }

            Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TurfAlbedoTexPath);
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TurfNormalTexPath);

            Shader turfShader = Shader.Find("ProjectArtOfAll/EndfieldMeadowTurf");
            Shader grassShader = Shader.Find("ProjectArtOfAll/EndfieldMeadowGrass");
            if (turfShader == null || grassShader == null)
            {
                throw new InvalidOperationException(
                    $"Missing meadow shaders: turf={turfShader != null}, grass={grassShader != null}");
            }

            turfMat = EnsureMaterial(TurfMatPath, turfShader);
            turfMat.SetTexture("_MainTex", albedoTex);
            turfMat.SetTexture("_BumpMap", normalTex);
            turfMat.SetColor("_BaseColor", new Color(0.29f, 0.42f, 0.27f, 1f));
            turfMat.SetColor("_DryPatchColor", new Color(0.43f, 0.50f, 0.34f, 1f));
            turfMat.SetColor("_DeepMossColor", new Color(0.15f, 0.24f, 0.18f, 1f));
            turfMat.SetColor("_ShadowTint", new Color(0.48f, 0.56f, 0.66f, 1f));
            turfMat.SetFloat("_BumpScale", 1.35f);
            turfMat.SetFloat("_DetailBumpScale", 0.55f);
            turfMat.SetFloat("_DetailTiling", 3.1f);
            turfMat.SetFloat("_Smoothness", 0.14f);
            turfMat.SetFloat("_SpecStrength", 0.10f);
            turfMat.SetFloat("_RimStrength", 0.05f);
            turfMat.SetVector("_StageCenterXZ", new Vector4(0.81f, 0.81f, 0f, 0f));
            turfMat.SetFloat("_PitRadius", 25.0f);
            turfMat.SetFloat("_WallAOStrength", 0.22f);
            turfMat.SetFloat("_WallAOWidth", 2.6f);
            turfMat.SetFloat("_WallCreviceStrength", 0.20f);
            turfMat.SetFloat("_WallCreviceWidth", 0.65f);
            turfMat.SetFloat("_MacroPatchScale", 0.095f);
            EditorUtility.SetDirty(turfMat);

            grassMat = EnsureMaterial(GrassMatPath, grassShader);
            grassMat.SetColor("_RootColor", new Color(0.13f, 0.23f, 0.16f, 1f));
            grassMat.SetColor("_MidColor", new Color(0.29f, 0.46f, 0.27f, 1f));
            grassMat.SetColor("_TipColor", new Color(0.53f, 0.65f, 0.38f, 1f));
            grassMat.SetColor("_DryTipColor", new Color(0.60f, 0.62f, 0.42f, 1f));
            grassMat.SetColor("_ShadowTint", new Color(0.46f, 0.54f, 0.65f, 1f));
            grassMat.SetFloat("_TranslucencyStrength", 0.30f);
            grassMat.SetFloat("_SpecStrength", 0.12f);
            grassMat.SetFloat("_SpecPower", 44.0f);
            grassMat.SetFloat("_WindSpeed", 1.45f);
            grassMat.SetFloat("_WindStrength", 0.20f);
            grassMat.SetFloat("_WindFrequency", 0.20f);
            grassMat.SetVector("_WindDirection", new Vector4(0.85f, 0.52f, 0f, 0f));
            grassMat.SetVector("_StageCenterXZ", new Vector4(0.81f, 0.81f, 0f, 0f));
            grassMat.SetFloat("_PitRadius", 25.0f);
            grassMat.SetFloat("_CenterDiscRadius", 3.25f);
            grassMat.SetFloat("_WallWindClearance", 0.09f);
            EditorUtility.SetDirty(grassMat);
        }

        private static void GenerateSeamlessMeadowTextures(int size, string albedoPath, string normalPath)
        {
            float[] height = new float[size * size];
            float[] fiber = new float[size * size];

            // 1. Multi-octave periodic turf & soil clump base height
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float h = 0f;
                    h += PeriodicValueNoise(u, v, 8, 11) * 0.42f;
                    h += PeriodicValueNoise(u, v, 16, 29) * 0.28f;
                    h += PeriodicValueNoise(u, v, 32, 53) * 0.18f;
                    h += PeriodicValueNoise(u, v, 64, 97) * 0.12f;
                    height[y * size + x] = h;
                }
            }

            // 2. Stamp 900 seamless interwoven grass-blade bed strokes onto height + fiber map
            System.Random rng = new System.Random(77412);
            for (int s = 0; s < 900; s++)
            {
                float sx = (float)rng.NextDouble() * size;
                float sy = (float)rng.NextDouble() * size;
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float len = Mathf.Lerp(10f, 28f, (float)rng.NextDouble());
                float wid = Mathf.Lerp(1.6f, 3.4f, (float)rng.NextDouble());
                float amp = Mathf.Lerp(0.10f, 0.24f, (float)rng.NextDouble());

                float dx = Mathf.Cos(ang);
                float dy = Mathf.Sin(ang);
                float px = -dy;
                float py = dx;

                int steps = Mathf.CeilToInt(len * 1.4f);
                for (int k = 0; k <= steps; k++)
                {
                    float t = (float)k / steps;
                    float arch = Mathf.Sin(t * Mathf.PI);
                    float cx = sx + dx * (t * len) + px * (arch * 2.2f);
                    float cy = sy + dy * (t * len) + py * (arch * 2.2f);
                    float halfW = wid * (1f - t * 0.65f);
                    int rInt = Mathf.CeilToInt(halfW);

                    for (int oy = -rInt; oy <= rInt; oy++)
                    {
                        for (int ox = -rInt; ox <= rInt; ox++)
                        {
                            float dist = Mathf.Sqrt(ox * ox + oy * oy);
                            if (dist > halfW) continue;
                            float w = (1f - dist / halfW) * (0.4f + 0.6f * arch);
                            int ix = ((Mathf.FloorToInt(cx) + ox) % size + size) % size;
                            int iy = ((Mathf.FloorToInt(cy) + oy) % size + size) % size;
                            int idx = iy * size + ix;
                            height[idx] = Mathf.Clamp01(height[idx] + amp * w * 0.45f);
                            fiber[idx] = Mathf.Clamp01(fiber[idx] + w * 0.55f);
                        }
                    }
                }
            }

            // 3. Write Albedo/Roughness texture (neutral grayscale-tinted turf detail + roughness in alpha)
            Texture2D albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] albedoPixels = new Color32[size * size];

            // 4. Write Tangent-Space Normal Map from central differences (seamless wrap!)
            Texture2D normalTex = new Texture2D(size, size, TextureFormat.RGB24, false);
            Color32[] normalPixels = new Color32[size * size];

            const float normalStrength = 5.2f;
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    int idx = y * size + x;

                    float hL = height[y * size + xm];
                    float hR = height[y * size + xp];
                    float hD = height[ym * size + x];
                    float hU = height[yp * size + x];

                    float dX = (hR - hL) * normalStrength;
                    float dY = (hU - hD) * normalStrength;
                    Vector3 n = new Vector3(-dX, -dY, 1f).normalized;

                    normalPixels[idx] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);

                    float hVal = height[idx];
                    float fVal = fiber[idx];
                    float luma = Mathf.Clamp01(0.32f + hVal * 0.48f + fVal * 0.24f);
                    float r = Mathf.Clamp01(luma * (0.94f + fVal * 0.08f));
                    float g = Mathf.Clamp01(luma * (1.02f + fVal * 0.06f));
                    float b = Mathf.Clamp01(luma * (0.86f + hVal * 0.06f));
                    float smoothnessHint = Mathf.Clamp01(0.25f + fVal * 0.65f);

                    albedoPixels[idx] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        (byte)Mathf.RoundToInt(smoothnessHint * 255f));
                }
            }

            albedoTex.SetPixels32(albedoPixels);
            albedoTex.Apply();
            File.WriteAllBytes(albedoPath, albedoTex.EncodeToPNG());

            normalTex.SetPixels32(normalPixels);
            normalTex.Apply();
            File.WriteAllBytes(normalPath, normalTex.EncodeToPNG());

            UnityEngine.Object.DestroyImmediate(albedoTex);
            UnityEngine.Object.DestroyImmediate(normalTex);
        }

        private static void ConfigureTextureImporters(string albedoPath, string normalPath)
        {
            if (AssetImporter.GetAtPath(albedoPath) is TextureImporter albedoImporter)
            {
                bool changed = false;
                if (albedoImporter.textureType != TextureImporterType.Default) { albedoImporter.textureType = TextureImporterType.Default; changed = true; }
                if (albedoImporter.wrapMode != TextureWrapMode.Repeat) { albedoImporter.wrapMode = TextureWrapMode.Repeat; changed = true; }
                if (!albedoImporter.mipmapEnabled) { albedoImporter.mipmapEnabled = true; changed = true; }
                if (albedoImporter.anisoLevel != 8) { albedoImporter.anisoLevel = 8; changed = true; }
                if (changed) albedoImporter.SaveAndReimport();
            }

            if (AssetImporter.GetAtPath(normalPath) is TextureImporter normalImporter)
            {
                bool changed = false;
                if (normalImporter.textureType != TextureImporterType.NormalMap) { normalImporter.textureType = TextureImporterType.NormalMap; changed = true; }
                if (normalImporter.wrapMode != TextureWrapMode.Repeat) { normalImporter.wrapMode = TextureWrapMode.Repeat; changed = true; }
                if (!normalImporter.mipmapEnabled) { normalImporter.mipmapEnabled = true; changed = true; }
                if (normalImporter.anisoLevel != 8) { normalImporter.anisoLevel = 8; changed = true; }
                if (changed) normalImporter.SaveAndReimport();
            }
        }

        private static float PeriodicValueNoise(float u, float v, int period, int seed)
        {
            float fx = u * period;
            float fy = v * period;
            int x0 = Mathf.FloorToInt(fx) % period;
            int y0 = Mathf.FloorToInt(fy) % period;
            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;

            float tx = fx - Mathf.Floor(fx);
            float ty = fy - Mathf.Floor(fy);
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);

            float c00 = HashInt(x0, y0, seed);
            float c10 = HashInt(x1, y0, seed);
            float c01 = HashInt(x0, y1, seed);
            float c11 = HashInt(x1, y1, seed);

            return Mathf.Lerp(Mathf.Lerp(c00, c10, tx), Mathf.Lerp(c01, c11, tx), ty);
        }

        private static float HashInt(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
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
    }

    /// <summary>
    /// Tabbed Unity EditorWindow under Tools for switching map2new's inner pit (Black Mist / Meadow Grass),
    /// tuning normal-mapped turf &amp; 3D grass blades live, and switching lighting presets.
    /// </summary>
    public sealed class Map2NewPitModeWindow : EditorWindow
    {
        private static readonly string[] PitTabs =
        {
            "黑雾深渊",
            "终末地草地（法线地皮 + 3D草叶）"
        };

        private static readonly string[] BoardStyleTabs =
        {
            "原版彩色",
            "方案A：白石战术",
            "方案B：黑曜石展台",
            "方案C：草坪石阶"
        };

        public static void OpenWindow()
        {
            Map2NewPitModeWindow win = GetWindow<Map2NewPitModeWindow>("Map2New 场景切换");
            win.minSize = new Vector2(380f, 360f);
            win.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Map2New 圆环内腔切换", EditorStyles.boldLabel);

            Map2NewPitMode currentMode = Map2NewPitModeSwitcher.DetectCurrentPitMode();
            int selectedTab = GUILayout.Toolbar((int)currentMode, PitTabs, GUILayout.Height(30f));
            if (selectedTab != (int)currentMode)
            {
                Map2NewPitModeSwitcher.ApplyPitMode((Map2NewPitMode)selectedTab, regenerateTextures: false);
                currentMode = (Map2NewPitMode)selectedTab;
            }

            EditorGUILayout.Space(8f);
            if (currentMode == Map2NewPitMode.MeadowGrass)
            {
                DrawMeadowControls();
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "当前为【黑雾深渊】模式（BoardCenterShadowMask + 深坑冰川雾）。\n点击上方「终末地草地」选项卡可立即切换为法线草皮与 3D 草叶建模。",
                    MessageType.Info);
            }

            EditorGUILayout.Space(12f);
            DrawVolumetricAndMoteControls();

            EditorGUILayout.Space(12f);
            EditorGUILayout.LabelField("Map2New 棋盘底台与图标风格", EditorStyles.boldLabel);
            Map2NewBoardStyle currentBoardStyle = ApplyMap2TacticalBoardStyle.DetectCurrentBoardStyle();
            int selectedBoardTab = GUILayout.Toolbar((int)currentBoardStyle, BoardStyleTabs, GUILayout.Height(28f));
            if (selectedBoardTab != (int)currentBoardStyle)
            {
                ApplyMap2TacticalBoardStyle.ApplyStyle((Map2NewBoardStyle)selectedBoardTab, regenerateIcons: false, capturePreviews: false);
                Repaint();
            }

            if (GUILayout.Button("重新应用当前棋盘方案（同步高度 / 外墙 / 草坪）", GUILayout.Height(24f)))
            {
                ApplyMap2TacticalBoardStyle.ApplyStyle(currentBoardStyle, regenerateIcons: false, capturePreviews: false);
                Repaint();
            }

            EditorGUILayout.Space(12f);
            EditorGUILayout.LabelField("Map2New 光影预设", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("终末地晴朗日光（方案A）", GUILayout.Height(26f)))
                {
                    ApplyMap2EndfieldDaylight.ApplyFromMenu();
                    // Re-sync pit mist intensity with the active pit mode
                    if (Map2NewPitModeSwitcher.DetectCurrentPitMode() == Map2NewPitMode.MeadowGrass)
                    {
                        Map2NewPitModeSwitcher.ApplyPitMode(Map2NewPitMode.MeadowGrass, regenerateTextures: false);
                    }
                }

                if (GUILayout.Button("美术馆展台原版", GUILayout.Height(26f)))
                {
                    ApplyMap2GalleryOuterStage.ApplyMap2NewFromMenu();
                }
            }
        }

        private static void DrawMeadowControls()
        {
            BoardCenterMeadow meadow = UnityEngine.Object.FindObjectOfType<BoardCenterMeadow>();
            if (meadow == null)
            {
                if (GUILayout.Button("创建并应用草地（法线地皮 + 3D草叶）", GUILayout.Height(28f)))
                {
                    Map2NewPitModeSwitcher.ApplyPitMode(Map2NewPitMode.MeadowGrass, regenerateTextures: false);
                }

                return;
            }

            EditorGUILayout.LabelField("草地与法线微调（实时）", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            int blades = EditorGUILayout.IntSlider("3D 草叶数量", meadow.TargetBladeCount, 3000, 26000);
            float maxHeight = EditorGUILayout.Slider("草叶最大高度", meadow.MaxBladeHeight, 0.22f, 2.0f);
            float elevationY = EditorGUILayout.Slider("草地基准高度 Y", meadow.BaseElevationY, -6.5f, 0.55f);
            float seamAO = EditorGUILayout.Slider("交界处接触 AO 强度", meadow.SeamAOStrength, 0f, 1f);
            bool showBaseboard = EditorGUILayout.Toggle("圆环内壁白色踢脚线", meadow.EnableRingBaseboard);
            float baseboardW = meadow.BaseboardWidth;
            float baseboardH = meadow.BaseboardHeightAboveRim;
            if (showBaseboard)
            {
                baseboardW = EditorGUILayout.Slider("  踢脚线宽度", meadow.BaseboardWidth, 0.20f, 4.5f);
                baseboardH = EditorGUILayout.Slider("  踢脚线高于草地", meadow.BaseboardHeightAboveRim, 0.015f, 0.6f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(meadow, "Adjust Meadow Parameters");
                meadow.TargetBladeCount = blades;
                meadow.MaxBladeHeight = maxHeight;
                meadow.BaseElevationY = elevationY;
                meadow.SeamAOStrength = seamAO;
                meadow.EnableRingBaseboard = showBaseboard;
                meadow.BaseboardWidth = baseboardW;
                meadow.BaseboardHeightAboveRim = baseboardH;
                meadow.Rebuild();
                EditorUtility.SetDirty(meadow);
            }

            Material turfMat = meadow.TurfMaterial;
            if (turfMat != null && turfMat.HasProperty("_BumpScale"))
            {
                EditorGUI.BeginChangeCheck();
                float bumpScale = EditorGUILayout.Slider("地皮法线强度", turfMat.GetFloat("_BumpScale"), 0f, 2.5f);
                if (EditorGUI.EndChangeCheck())
                {
                    turfMat.SetFloat("_BumpScale", bumpScale);
                    EditorUtility.SetDirty(turfMat);
                }
            }

            Material grassMat = meadow.GrassMaterial;
            if (grassMat != null && grassMat.HasProperty("_WindStrength"))
            {
                EditorGUI.BeginChangeCheck();
                float windStr = EditorGUILayout.Slider("草叶风摆幅度", grassMat.GetFloat("_WindStrength"), 0f, 0.5f);
                float windSpd = EditorGUILayout.Slider("草叶风速", grassMat.GetFloat("_WindSpeed"), 0f, 3.5f);
                if (EditorGUI.EndChangeCheck())
                {
                    grassMat.SetFloat("_WindStrength", windStr);
                    grassMat.SetFloat("_WindSpeed", windSpd);
                    EditorUtility.SetDirty(grassMat);
                }
            }

            EditorGUILayout.Space(6f);
            BoardCenterRing centerRing = UnityEngine.Object.FindObjectOfType<BoardCenterRing>();
            if (centerRing != null)
            {
                EditorGUI.BeginChangeCheck();
                bool showArches = EditorGUILayout.Toggle("Home 背后圆环拱门", centerRing.EnableHomeArchways);
                float archW = centerRing.ArchwayWidth;
                float archH = centerRing.ArchwayTotalHeight;
                if (showArches)
                {
                    archW = EditorGUILayout.Slider("  拱门宽度", centerRing.ArchwayWidth, 1.4f, 7.0f);
                    archH = EditorGUILayout.Slider("  拱门总高", centerRing.ArchwayTotalHeight, 1.8f, 5.2f);
                }
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(centerRing, "Adjust Home Archways");
                    centerRing.EnableHomeArchways = showArches;
                    centerRing.ArchwayWidth = archW;
                    centerRing.ArchwayTotalHeight = archH;
                    centerRing.Rebuild();
                    EditorUtility.SetDirty(centerRing);
                    SceneView.RepaintAll();
                }
            }

            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("重建 3D 草地网格", GUILayout.Height(24f)))
                {
                    meadow.Rebuild();
                    SceneView.RepaintAll();
                }

                if (GUILayout.Button("重新生成法线贴图", GUILayout.Height(24f)))
                {
                    Map2NewPitModeSwitcher.ApplyPitMode(Map2NewPitMode.MeadowGrass, regenerateTextures: true);
                }
            }
        }

        private static void DrawVolumetricAndMoteControls()
        {
            EditorGUILayout.LabelField("氛围体积光束 & 受光浮尘（实时）", EditorStyles.boldLabel);

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/URP_Map2NewVolumeProfile.asset");
            if (profile != null && profile.TryGet(out EndfieldLightingVolume endfieldVol) && endfieldVol != null)
            {
                EditorGUI.BeginChangeCheck();
                float shaftIntensity = EditorGUILayout.Slider("2.1 体积光束强度", endfieldVol.volumetricShaftIntensity.value, 0f, 1.5f);
                float shaftBreaks = EditorGUILayout.Slider("光束云隙对比", endfieldVol.volumetricShaftBreakStrength.value, 0f, 1f);
                float boardProtect = EditorGUILayout.Slider("棋格中心避让", endfieldVol.volumetricShaftBoardProtect.value, 0f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(endfieldVol, "Adjust Volumetric Shafts");
                    endfieldVol.volumetricShaftIntensity.Override(shaftIntensity);
                    endfieldVol.volumetricShaftBreakStrength.Override(shaftBreaks);
                    endfieldVol.volumetricShaftBoardProtect.Override(boardProtect);
                    EditorUtility.SetDirty(endfieldVol);
                    EditorUtility.SetDirty(profile);
                    SceneView.RepaintAll();
                }
            }

            BoardGalleryAtmosphereVfx atmoVfx = UnityEngine.Object.FindObjectOfType<BoardGalleryAtmosphereVfx>();
            if (atmoVfx != null)
            {
                EditorGUI.BeginChangeCheck();
                bool useLit = EditorGUILayout.Toggle("2.2 受光阴影浮尘", atmoVfx.UseLitMoteShader);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(atmoVfx, "Toggle Lit Motes");
                    atmoVfx.UseLitMoteShader = useLit;
                    atmoVfx.Rebuild();
                    EditorUtility.SetDirty(atmoVfx);
                    SceneView.RepaintAll();
                }

                if (atmoVfx.UseLitMoteShader)
                {
                    EditorGUI.BeginChangeCheck();
                    float sunlit = EditorGUILayout.Slider("浮尘受光亮度", atmoVfx.SunlitBoost, 0.5f, 6f);
                    float sparkle = EditorGUILayout.Slider("浮尘微闪强度", atmoVfx.SparkleStrength, 0f, 6f);
                    float shadowAlpha = EditorGUILayout.Slider("阴影区透明度", atmoVfx.ShadowAlphaScale, 0.05f, 1f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(atmoVfx, "Adjust Lit Motes");
                        atmoVfx.SunlitBoost = sunlit;
                        atmoVfx.SparkleStrength = sparkle;
                        atmoVfx.ShadowAlphaScale = shadowAlpha;
                        atmoVfx.UpdateMaterialProperties();
                        EditorUtility.SetDirty(atmoVfx);
                        SceneView.RepaintAll();
                    }
                }
            }
        }
    }
}
