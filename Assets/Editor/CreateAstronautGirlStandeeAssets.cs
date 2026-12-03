using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectArtOfAll.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Imports the 3 color variants of AstronautGirl acrylic standee FBXs,
    /// creates their materials and prefabs, and bakes them into Map2 for 2P/3P/4P.
    /// </summary>
    public static class CreateAstronautGirlStandeeAssets
    {
        private const string Folder = "Assets/Resources/Standees/AstronautGirl";
        private const string TexturePath = Folder + "/astronaut_girl_illustration.png";
        private const string PrintMaterialPath = Folder + "/MAT_Astronaut_Print.mat";
        private const string AcrylicMaterialPath = Folder + "/MAT_Astronaut_Acrylic.mat";
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string VisualObjectName = "AstronautGirlStandee";
        private const string ResultPath = "_tmp/astronaut-standee-bake.result.txt";

        private struct VariantSpec
        {
            public string ColorName;
            public int PlayerId;
            public Color BaseTopColor;
            public Color BaseEdgeColor;
        }

        private static readonly VariantSpec[] Variants =
        {
            new VariantSpec
            {
                ColorName = "yellow",
                PlayerId = 1, // 2P
                BaseTopColor = new Color(0.62f, 0.50f, 0.12f, 0.52f),
                BaseEdgeColor = new Color(0.38f, 0.28f, 0.035f, 0.88f),
            },
            new VariantSpec
            {
                ColorName = "purple",
                PlayerId = 2, // 3P
                BaseTopColor = new Color(0.38f, 0.22f, 0.56f, 0.52f),
                BaseEdgeColor = new Color(0.18f, 0.075f, 0.32f, 0.88f),
            },
            new VariantSpec
            {
                ColorName = "green",
                PlayerId = 3, // 4P
                BaseTopColor = new Color(0.16f, 0.52f, 0.28f, 0.52f),
                BaseEdgeColor = new Color(0.05f, 0.28f, 0.12f, 0.88f),
            },
        };

        [MenuItem("Tools/Project Art of All/Build & Bake AstronautGirl Standees Into Map2")]
        public static void BuildAndBakeFromMenu()
        {
            BuildAndBake();
        }

        public static void BuildAndBakeFromCommandLine()
        {
            BuildAndBake();
        }

        private static void BuildAndBake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Exit Play Mode before rebuilding.");
            }

            ConfigureTextureImporter();
            Texture2D illustration = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (illustration == null)
            {
                throw new InvalidOperationException("Illustration texture missing: " + TexturePath);
            }

            Material print = CreateOrUpdatePrintMaterial(illustration);
            Material acrylic = CreateOrUpdateTransparentMaterial(
                AcrylicMaterialPath,
                "MAT_Astronaut_Acrylic",
                new Color(0.94f, 0.97f, 0.98f, 0.12f),
                0.94f);

            var prefabPathsByPlayer = new Dictionary<int, string>();
            for (int i = 0; i < Variants.Length; i++)
            {
                VariantSpec spec = Variants[i];
                string fbxPath = $"{Folder}/astronaut_girl_acrylic_standee_{spec.ColorName}.fbx";
                ConfigureModelImporter(fbxPath);
                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (modelAsset == null)
                {
                    throw new InvalidOperationException("FBX missing: " + fbxPath);
                }

                string suffix = char.ToUpper(spec.ColorName[0]) + spec.ColorName.Substring(1);
                Material baseTop = CreateOrUpdateTransparentMaterial(
                    $"{Folder}/MAT_Astronaut_BaseTop_{suffix}.mat",
                    $"MAT_Astronaut_BaseTop_{suffix}",
                    spec.BaseTopColor,
                    0.90f);
                Material baseEdge = CreateOrUpdateTransparentMaterial(
                    $"{Folder}/MAT_Astronaut_BaseEdge_{suffix}.mat",
                    $"MAT_Astronaut_BaseEdge_{suffix}",
                    spec.BaseEdgeColor,
                    0.84f);

                string prefabPath = $"{Folder}/PF_AstronautGirlStandee_{suffix}.prefab";
                BuildPrefab(modelAsset, prefabPath, print, acrylic, baseTop, baseEdge);
                prefabPathsByPlayer[spec.PlayerId] = prefabPath;
            }

            AssetDatabase.SaveAssets();
            BakeIntoMap2(prefabPathsByPlayer);
        }

        private static void BakeIntoMap2(Dictionary<int, string> prefabPathsByPlayer)
        {
            if (!EditorSceneManager.SaveOpenScenes())
            {
                throw new InvalidOperationException("Save or close modified scenes first.");
            }

            Scene previousScene = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Additive);
            }

            var output = new StringBuilder();
            output.AppendLine("PASS");
            try
            {
                Camera camera = FindSceneCamera(scene);
                foreach (var kv in prefabPathsByPlayer)
                {
                    int playerId = kv.Key;
                    string prefabPath = kv.Value;
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    BoardPlayerToken token = FindPlayerToken(scene, playerId);
                    BoardTileView tile = FindTile(scene, token.CurrentRow, token.CurrentColumn);
                    Renderer tileRenderer = tile.GetComponent<Renderer>();
                    Renderer blockRenderer = token.GetComponent<Renderer>();
                    if (tileRenderer == null || blockRenderer == null)
                    {
                        throw new InvalidOperationException("Missing tile or block renderer for player " + (playerId + 1));
                    }

                    RemoveExistingStandee(token.transform);
                    blockRenderer.enabled = false;

                    GameObject anchor = new GameObject(VisualObjectName);
                    anchor.transform.SetParent(token.transform, false);
                    Vector3 parentScale = token.transform.lossyScale;
                    anchor.transform.localScale = new Vector3(
                        SafeInverse(parentScale.x),
                        SafeInverse(parentScale.y),
                        SafeInverse(parentScale.z));

                    GameObject standee = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                    standee.transform.SetParent(anchor.transform, false);
                    standee.name = "AstronautGirlStandee_Model";

                    Bounds authoredBounds = CalculateBounds(standee);
                    float uniformScale = BoardStandeeVisual.GameplayHeight / authoredBounds.size.y;
                    standee.transform.localScale = standee.transform.localScale * uniformScale;

                    if (camera != null)
                    {
                        Vector3 direction = camera.transform.position - anchor.transform.position;
                        direction.y = 0f;
                        if (direction.sqrMagnitude > 0.0001f)
                        {
                            anchor.transform.rotation = Quaternion.LookRotation(direction.normalized);
                        }
                    }

                    Bounds bounds = CalculateBounds(standee);
                    standee.transform.position += Vector3.up * (tileRenderer.bounds.max.y - bounds.min.y);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(standee);

                    Bounds finalBounds = CalculateBounds(standee);
                    output.AppendLine(
                        $"P{playerId + 1}: token={token.name} prefab={prefabPath} tile_top={tileRenderer.bounds.max.y:F4} standee_bottom={finalBounds.min.y:F4}");
                }

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new InvalidOperationException("Failed to save " + Map2Path);
                }
            }
            finally
            {
                if (openedForEdit && scene.IsValid() && scene.isLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
                if (previousScene.IsValid() && previousScene.isLoaded && SceneManager.GetActiveScene() != previousScene)
                {
                    SceneManager.SetActiveScene(previousScene);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath) ?? "_tmp");
            File.WriteAllText(ResultPath, output.ToString());
            Debug.Log("[Standee] Baked 2P/3P/4P AstronautGirl standees into Map2.");
        }

        private static void ConfigureModelImporter(string fbxPath)
        {
            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("No ModelImporter for " + fbxPath);
            }

            importer.globalScale = 1f;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }

        private static void ConfigureTextureImporter()
        {
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(TexturePath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("No TextureImporter for " + TexturePath);
            }

            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 4096;
            importer.mipmapEnabled = true;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }

        private static Material CreateOrUpdatePrintMaterial(Texture2D illustration)
        {
            Shader shader = Shader.Find("Standard");
            Material material = LoadOrCreateMaterial(PrintMaterialPath, shader, "MAT_Astronaut_Print");
            material.shader = shader;
            material.mainTexture = illustration;
            material.SetTexture("_MainTex", illustration);
            material.SetColor("_Color", new Color(0.82f, 0.82f, 0.82f, 1f));
            material.SetFloat("_Mode", 1f);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZWrite", 1);
            material.SetFloat("_Cutoff", 0.1f);
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = 2450;
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", 0.02f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateOrUpdateTransparentMaterial(
            string path,
            string materialName,
            Color color,
            float smoothness)
        {
            Shader shader = Shader.Find("Standard");
            Material material = LoadOrCreateMaterial(path, shader, materialName);
            material.shader = shader;
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Mode", 3f);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_Color", color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader, string materialName)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = materialName };
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static void BuildPrefab(
            GameObject modelAsset,
            string prefabPath,
            Material print,
            Material acrylic,
            Material baseTop,
            Material baseEdge)
        {
            GameObject instance = Object.Instantiate(modelAsset);
            try
            {
                instance.name = VisualObjectName;
                Renderer printRenderer = FindRenderer(instance, "Illustration_Plane");
                Renderer acrylicRenderer = FindRenderer(instance, "Acrylic_Panel");
                Renderer baseRenderer = FindRenderer(instance, "Round_Base");
                if (printRenderer == null || acrylicRenderer == null || baseRenderer == null)
                {
                    throw new InvalidOperationException("FBX missing required child renderers.");
                }

                printRenderer.sharedMaterial = print;
                printRenderer.shadowCastingMode = ShadowCastingMode.Off;
                printRenderer.receiveShadows = false;

                acrylicRenderer.sharedMaterial = acrylic;
                acrylicRenderer.shadowCastingMode = ShadowCastingMode.Off;
                acrylicRenderer.receiveShadows = false;

                baseRenderer.sharedMaterials = new[] { baseTop, baseEdge };
                baseRenderer.shadowCastingMode = ShadowCastingMode.On;
                baseRenderer.receiveShadows = true;

                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static Renderer FindRenderer(GameObject root, string objectName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, objectName, StringComparison.OrdinalIgnoreCase))
                {
                    return t.GetComponent<Renderer>();
                }
            }
            return null;
        }

        private static BoardPlayerToken FindPlayerToken(Scene scene, int playerId)
        {
            foreach (BoardPlayerToken token in Object.FindObjectsOfType<BoardPlayerToken>(true))
            {
                if (token.gameObject.scene == scene && token.PlayerId == playerId)
                {
                    return token;
                }
            }
            throw new InvalidOperationException($"No player {playerId + 1} token in {scene.path}");
        }

        private static BoardTileView FindTile(Scene scene, int row, int column)
        {
            foreach (BoardTileView tile in Object.FindObjectsOfType<BoardTileView>(true))
            {
                if (tile.gameObject.scene == scene && tile.Row == row && tile.Column == column)
                {
                    return tile;
                }
            }
            throw new InvalidOperationException($"No tile at R{row + 1} C{column + 1}");
        }

        private static Camera FindSceneCamera(Scene scene)
        {
            foreach (Camera camera in Object.FindObjectsOfType<Camera>(true))
            {
                if (camera.gameObject.scene == scene && camera.CompareTag("MainCamera"))
                {
                    return camera;
                }
            }
            return null;
        }

        private static void RemoveExistingStandee(Transform token)
        {
            for (int i = token.childCount - 1; i >= 0; i--)
            {
                Transform child = token.GetChild(i);
                if (child.name == VisualObjectName || child.name == "RedHoodStandee")
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }
        }

        private static Bounds CalculateBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
        }

        private static float SafeInverse(float value)
        {
            return Mathf.Abs(value) > 0.0001f ? 1f / value : 1f;
        }
    }
}
