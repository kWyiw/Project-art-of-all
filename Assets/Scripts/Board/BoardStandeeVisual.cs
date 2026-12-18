using System.Collections.Generic;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Replaces player block meshes with authored acrylic standees resolved from
    /// <see cref="CharacterCatalog"/> while keeping BoardPlayerToken movement intact.
    /// </summary>
    public static class BoardStandeeVisual
    {
        public const float GameplayHeight = 3.375f;
        private static bool resourcesWarningLogged;

        public static void ApplyMainCharacter(
            IReadOnlyDictionary<int, BoardPlayerToken> tokensByPlayer,
            Camera boardCamera)
        {
            if (tokensByPlayer == null)
            {
                return;
            }

            Quaternion? unifiedRotation = ResolveUnifiedStandeeRotation(tokensByPlayer, boardCamera);
            BoardTileView[] cachedSceneTiles = null;

            for (int playerId = 0; playerId < LobbyState.SeatCount; playerId++)
            {
                if (!tokensByPlayer.TryGetValue(playerId, out BoardPlayerToken token) ||
                    token == null)
                {
                    continue;
                }

                bool isMap2 = string.Equals(
                    token.gameObject.scene.name,
                    "Map2",
                    System.StringComparison.OrdinalIgnoreCase);
                if (!isMap2 && playerId != 0)
                {
                    continue;
                }

                CharacterSpec spec = CharacterCatalog.Get(LobbyState.GetCharacterId(playerId));
                ApplyStandeeForPlayer(
                    tokensByPlayer,
                    boardCamera,
                    playerId,
                    spec.VisualObjectName,
                    spec.ModelObjectName,
                    spec.StandeePrefabPath,
                    unifiedRotation,
                    ref cachedSceneTiles);
            }
        }

        private static Quaternion? ResolveUnifiedStandeeRotation(
            IReadOnlyDictionary<int, BoardPlayerToken> tokensByPlayer,
            Camera boardCamera)
        {
            if (tokensByPlayer == null ||
                !tokensByPlayer.TryGetValue(0, out BoardPlayerToken p1Token) ||
                p1Token == null)
            {
                return null;
            }

            CharacterSpec p1Spec = CharacterCatalog.Get(LobbyState.GetCharacterId(0));
            Transform existingP1 = p1Token.transform.Find(p1Spec.VisualObjectName)
                ?? p1Token.transform.Find("RedHoodStandee");
            if (existingP1 != null)
            {
                return existingP1.rotation;
            }

            if (boardCamera != null)
            {
                Vector3 direction = boardCamera.transform.position - p1Token.transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    return Quaternion.LookRotation(direction.normalized);
                }
            }

            return null;
        }

        private static readonly Dictionary<Material, Material> AcrylicSharedMaterialCache =
            new Dictionary<Material, Material>();

        private static void ApplyStandeeForPlayer(
            IReadOnlyDictionary<int, BoardPlayerToken> tokensByPlayer,
            Camera boardCamera,
            int playerId,
            string visualObjectName,
            string modelObjectName,
            string prefabResourcePath,
            Quaternion? unifiedRotation,
            ref BoardTileView[] cachedSceneTiles)
        {
            if (!tokensByPlayer.TryGetValue(playerId, out BoardPlayerToken token) ||
                token == null)
            {
                return;
            }

            RemoveOtherStandees(token.transform, visualObjectName);

            Transform existing = token.transform.Find(visualObjectName);
            if (existing != null)
            {
                if (unifiedRotation.HasValue)
                {
                    existing.rotation = unifiedRotation.Value;
                }

                if (string.Equals(visualObjectName, "JackdwhStandee", System.StringComparison.Ordinal))
                {
                    EnsureJackdwhContourMeshes(existing.gameObject);
                }

                ConfigureMaterialPresentation(existing.gameObject);
                return;
            }

            GameObject prefab = Resources.Load<GameObject>(prefabResourcePath);
            if (prefab == null)
            {
                if (playerId == 0 && !resourcesWarningLogged)
                {
                    resourcesWarningLogged = true;
                    Debug.LogWarning(
                        "[Board] Standee prefab has not imported yet: " + prefabResourcePath);
                }

                return;
            }

            Renderer blockRenderer = token.GetComponent<Renderer>();
            float standingSurfaceY = ResolveStandingSurfaceY(token, blockRenderer, ref cachedSceneTiles);
            if (blockRenderer != null)
            {
                blockRenderer.enabled = false;
            }

            Transform anchor = new GameObject(visualObjectName).transform;
            anchor.SetParent(token.transform, false);
            Vector3 parentScale = token.transform.lossyScale;
            anchor.localScale = new Vector3(
                SafeInverse(parentScale.x),
                SafeInverse(parentScale.y),
                SafeInverse(parentScale.z));

            GameObject model = Object.Instantiate(prefab, anchor, false);
            model.name = modelObjectName;
            model.transform.localPosition = Vector3.zero;
            if (string.Equals(visualObjectName, "JackdwhStandee", System.StringComparison.Ordinal))
            {
                EnsureJackdwhContourMeshes(model);
            }
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length != 3)
            {
                Debug.LogError(
                    "[Board] Red-hood standee prefab has " +
                    renderers.Length.ToString() +
                    " renderers instead of three.");
                Object.Destroy(anchor.gameObject);
                if (blockRenderer != null)
                {
                    blockRenderer.enabled = true;
                }

                return;
            }

            ConfigureMaterialPresentation(model);
            Bounds bounds = CalculateBounds(model);
            if (bounds.size.y <= 0.0001f)
            {
                Debug.LogError("[Board] Red-hood standee has invalid render bounds.");
                Object.Destroy(anchor.gameObject);
                if (blockRenderer != null)
                {
                    blockRenderer.enabled = true;
                }

                return;
            }

            float uniformScale = GameplayHeight / bounds.size.y;
            model.transform.localScale *= uniformScale;
            bounds = CalculateBounds(model);

            if (unifiedRotation.HasValue)
            {
                anchor.rotation = unifiedRotation.Value;
                bounds = CalculateBounds(model);
            }
            else if (boardCamera != null)
            {
                Vector3 direction = boardCamera.transform.position - anchor.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    anchor.rotation = Quaternion.LookRotation(direction.normalized);
                    bounds = CalculateBounds(model);
                }
            }

            model.transform.position +=
                Vector3.up * (standingSurfaceY - bounds.min.y);
            Debug.Log("[Board] Replaced player 1 block with red-hood acrylic standee.");
        }

        private static void ConfigureMaterialPresentation(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null)
                {
                    continue;
                }

                bool acrylic = renderer.gameObject.name == "Acrylic_Panel";
                renderer.shadowCastingMode = acrylic
                    ? ShadowCastingMode.Off
                    : ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                renderer.allowOcclusionWhenDynamic = true;

                if (acrylic)
                {
                    Material shared = renderer.sharedMaterial;
                    if (shared != null)
                    {
                        if (!AcrylicSharedMaterialCache.TryGetValue(shared, out Material cachedMat) || cachedMat == null)
                        {
                            cachedMat = new Material(shared)
                            {
                                name = shared.name + "_AcrylicQueue",
                                renderQueue = (int)RenderQueue.Transparent - 1,
                                hideFlags = HideFlags.DontSave
                            };
                            AcrylicSharedMaterialCache[shared] = cachedMat;
                        }

                        renderer.sharedMaterial = cachedMat;
                    }
                }

                if (renderer.GetComponent<Collider>() == null)
                {
                    renderer.gameObject.AddComponent<BoxCollider>();
                }
            }
        }

        private static float ResolveStandingSurfaceY(
            BoardPlayerToken token,
            Renderer blockRenderer,
            ref BoardTileView[] cachedSceneTiles)
        {
            if (cachedSceneTiles == null)
            {
                cachedSceneTiles = Object.FindObjectsOfType<BoardTileView>();
            }

            for (int index = 0; index < cachedSceneTiles.Length; index++)
            {
                BoardTileView tile = cachedSceneTiles[index];
                if (tile == null ||
                    tile.gameObject.scene != token.gameObject.scene ||
                    tile.Row != token.CurrentRow ||
                    tile.Column != token.CurrentColumn)
                {
                    continue;
                }

                Renderer tileRenderer = tile.GetComponent<Renderer>();
                if (tileRenderer != null)
                {
                    return tileRenderer.bounds.max.y;
                }
            }

            if (blockRenderer != null)
            {
                return blockRenderer.bounds.min.y -
                    BoardMapBuilder.TileGroundSurfaceHeight;
            }

            return token.transform.position.y - token.transform.lossyScale.y * 0.5f;
        }

        private static float SafeInverse(float value)
        {
            return Mathf.Abs(value) > 0.0001f ? 1f / value : 1f;
        }

        private static Bounds CalculateBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = default;
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private static void RemoveOtherStandees(Transform tokenRoot, string keepName)
        {
            if (tokenRoot == null)
            {
                return;
            }

            string[] knownStandees =
            {
                "RedHoodStandee",
                "AstronautGirlStandee",
                "AstronautGirlStandee_Purple",
                "AstronautGirlStandee_Green",
                "StasisStandee",
                "JackdwhStandee"
            };
            for (int index = 0; index < knownStandees.Length; index++)
            {
                string name = knownStandees[index];
                if (string.Equals(name, keepName, System.StringComparison.Ordinal))
                {
                    continue;
                }

                Transform other = tokenRoot.Find(name);
                if (other != null)
                {
                    other.gameObject.SetActive(false);
                    Object.Destroy(other.gameObject);
                }
            }
        }

        private static void EnsureJackdwhContourMeshes(GameObject model)
        {
            if (model == null)
            {
                return;
            }

            Mesh[] meshes = Resources.LoadAll<Mesh>("Standees/Jackdwh/jackdwh_acrylic_standee");
            if (meshes == null || meshes.Length == 0)
            {
                return;
            }

            Mesh acrylicMesh = null;
            Mesh printMesh = null;
            for (int i = 0; i < meshes.Length; i++)
            {
                Mesh m = meshes[i];
                if (m == null)
                {
                    continue;
                }

                if (m.name.IndexOf("Acrylic_Panel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    acrylicMesh = m;
                }
                else if (m.name.IndexOf("Illustration_Plane", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    printMesh = m;
                }
            }

            if (acrylicMesh != null)
            {
                Transform acrylic = FindDescendantByName(model.transform, "Acrylic_Panel");
                MeshFilter mf = acrylic != null ? acrylic.GetComponent<MeshFilter>() : null;
                if (mf != null)
                {
                    mf.sharedMesh = acrylicMesh;
                }
            }

            if (printMesh != null)
            {
                Transform print = FindDescendantByName(model.transform, "Illustration_Plane");
                MeshFilter mf = print != null ? print.GetComponent<MeshFilter>() : null;
                if (mf != null)
                {
                    mf.sharedMesh = printMesh;
                }
            }
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null)
            {
                return null;
            }

            Transform direct = root.Find(targetName);
            if (direct != null)
            {
                return direct;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendantByName(root.GetChild(i), targetName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
