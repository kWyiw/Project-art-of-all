using System;
using System.IO;
using System.Text;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Bakes all 4 default character standees (from <see cref="CharacterCatalog.DefaultForSeat"/>)
    /// into Map2 with a unified rotation matching P1's standee angle.
    /// </summary>
    public static class BakeMap2Standees
    {
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string ResultPath = "_tmp/map2-standees-bake.result.txt";

        private static readonly string[] KnownStandeeNames =
        {
            "RedHoodStandee",
            "AstronautGirlStandee",
            "AstronautGirlStandee_Purple",
            "AstronautGirlStandee_Green",
            "StasisStandee",
            "JackdwhStandee"
        };

        [MenuItem("Tools/Project Art of All/Bake Map2 Standees (Unified P1 Angle)")]
        public static void BakeFromMenu()
        {
            Bake();
        }

        public static void BakeFromCommandLine()
        {
            Bake();
        }

        private static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Exit Play Mode before baking Map2 standees.");
            }

            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                throw new InvalidOperationException("Close Prefab Mode before baking Map2 standees.");
            }

            Scene previousScene = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(Map2Path);
            bool openedForEdit = !scene.IsValid() || !scene.isLoaded;
            if (openedForEdit)
            {
                scene = EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Additive);
            }

            StringBuilder output = new StringBuilder();
            output.AppendLine("PASS");
            try
            {
                Camera camera = FindSceneCamera(scene);
                BoardPlayerToken p1Token = FindPlayerToken(scene, 0);
                Quaternion unifiedRotation = ResolveP1Rotation(p1Token, camera);

                for (int playerId = 0; playerId < LobbyState.SeatCount; playerId++)
                {
                    CharacterSpec spec = CharacterCatalog.DefaultForSeat(playerId);
                    string prefabPath = "Assets/Resources/" + spec.StandeePrefabPath + ".prefab";
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null)
                    {
                        throw new InvalidOperationException("Missing standee prefab: " + prefabPath);
                    }

                    BoardPlayerToken token = FindPlayerToken(scene, playerId);
                    BoardTileView tile = FindTile(scene, token.CurrentRow, token.CurrentColumn);
                    Renderer tileRenderer = tile.GetComponent<Renderer>();
                    Renderer blockRenderer = token.GetComponent<Renderer>();
                    if (tileRenderer == null || blockRenderer == null)
                    {
                        throw new InvalidOperationException(
                            "Missing tile or block renderer for player " + (playerId + 1));
                    }

                    RemoveExistingStandees(token.transform);
                    blockRenderer.enabled = false;

                    GameObject anchor = new GameObject(spec.VisualObjectName);
                    anchor.transform.SetParent(token.transform, false);
                    Vector3 parentScale = token.transform.lossyScale;
                    anchor.transform.localScale = new Vector3(
                        SafeInverse(parentScale.x),
                        SafeInverse(parentScale.y),
                        SafeInverse(parentScale.z));

                    GameObject standee = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                    if (standee == null)
                    {
                        throw new InvalidOperationException("Failed to instantiate prefab: " + prefabPath);
                    }

                    standee.transform.SetParent(anchor.transform, false);
                    standee.name = spec.ModelObjectName;

                    Bounds authoredBounds = CalculateBounds(standee);
                    if (authoredBounds.size.y <= 0.0001f)
                    {
                        throw new InvalidOperationException("Invalid render bounds for " + prefabPath);
                    }

                    float uniformScale = BoardStandeeVisual.GameplayHeight / authoredBounds.size.y;
                    standee.transform.localScale *= uniformScale;

                    anchor.transform.rotation = unifiedRotation;

                    Bounds bounds = CalculateBounds(standee);
                    standee.transform.position += Vector3.up * (tileRenderer.bounds.max.y - bounds.min.y);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(standee);

                    Bounds finalBounds = CalculateBounds(standee);
                    output.AppendLine(
                        $"P{playerId + 1} ({spec.DisplayName}): token={token.name} prefab={prefabPath} " +
                        $"yaw={anchor.transform.eulerAngles.y:F2} tile_top={tileRenderer.bounds.max.y:F4} " +
                        $"standee_bottom={finalBounds.min.y:F4}");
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

                if (previousScene.IsValid() && previousScene.isLoaded &&
                    SceneManager.GetActiveScene() != previousScene)
                {
                    SceneManager.SetActiveScene(previousScene);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath) ?? "_tmp");
            File.WriteAllText(ResultPath, output.ToString(), Encoding.UTF8);
            Debug.Log("[Standee] Baked all 4 default standees into Map2 with unified P1 angle.\n" + output);
        }

        private static Quaternion ResolveP1Rotation(BoardPlayerToken p1Token, Camera camera)
        {
            Transform existingP1 = p1Token.transform.Find("RedHoodStandee");
            if (existingP1 != null)
            {
                return existingP1.rotation;
            }

            if (camera != null)
            {
                Vector3 direction = camera.transform.position - p1Token.transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    return Quaternion.LookRotation(direction.normalized);
                }
            }

            return Quaternion.identity;
        }

        private static void RemoveExistingStandees(Transform tokenTransform)
        {
            for (int i = 0; i < KnownStandeeNames.Length; i++)
            {
                Transform existing = tokenTransform.Find(KnownStandeeNames[i]);
                while (existing != null)
                {
                    Object.DestroyImmediate(existing.gameObject);
                    existing = tokenTransform.Find(KnownStandeeNames[i]);
                }
            }
        }

        private static BoardPlayerToken FindPlayerToken(Scene scene, int playerId)
        {
            BoardPlayerToken[] tokens = Object.FindObjectsOfType<BoardPlayerToken>(true);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i] != null &&
                    tokens[i].gameObject.scene == scene &&
                    tokens[i].PlayerId == playerId)
                {
                    return tokens[i];
                }
            }

            throw new InvalidOperationException("Could not find BoardPlayerToken for player " + (playerId + 1));
        }

        private static BoardTileView FindTile(Scene scene, int row, int column)
        {
            BoardTileView[] tiles = Object.FindObjectsOfType<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null &&
                    tiles[i].gameObject.scene == scene &&
                    tiles[i].Row == row &&
                    tiles[i].Column == column)
                {
                    return tiles[i];
                }
            }

            throw new InvalidOperationException($"Could not find tile R{row + 1}C{column + 1} in Map2.");
        }

        private static Camera FindSceneCamera(Scene scene)
        {
            Camera[] cameras = Object.FindObjectsOfType<Camera>(true);
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null && cameras[i].gameObject.scene == scene)
                {
                    return cameras[i];
                }
            }

            return null;
        }

        private static Bounds CalculateBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(root.transform.position, Vector3.zero);
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            return bounds;
        }

        private static float SafeInverse(float value)
        {
            return Mathf.Abs(value) > 0.0001f ? 1f / value : 1f;
        }
    }
}
