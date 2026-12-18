using System.Collections.Generic;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Builds the neutral circular plate in the empty centre of both board layouts.
    /// </summary>
    public static class BoardCenterDisc
    {
        public const string ObjectName = "BoardCenterDisc";
        public const string MaterialResourcePath = "BoardCenterDisc";
        public const float EdgeGap = 0.14f;
        public const float RadiusFill = 0.94f;
        public const float MinimumRadius = 1f;

        public static readonly Color BaseColor =
            new Color(0.38f, 0.33f, 0.29f, 1f);

        /// <summary>
        /// Ensures the centre plate exists and is renderable. Existing scene
        /// transforms are preserved so designers can position the plate freely.
        /// Set <paramref name="replaceExistingTransform"/> only when a tool
        /// explicitly needs to regenerate its placement.
        /// </summary>
        public static GameObject Ensure(
            Transform parent,
            IReadOnlyCollection<BoardTileView> tiles,
            bool replaceExistingTransform = false)
        {
            if (parent == null || tiles == null || tiles.Count == 0)
            {
                return null;
            }

            Transform existing = parent.Find(ObjectName);
            if (existing != null && !replaceExistingTransform)
            {
                return RefreshExisting(existing.gameObject);
            }

            bool hasBounds = false;
            Bounds bounds = default;
            foreach (BoardTileView tile in tiles)
            {
                if (tile == null)
                {
                    continue;
                }

                Renderer renderer = tile.GetComponent<Renderer>();
                Bounds tileBounds = renderer != null
                    ? renderer.bounds
                    : new Bounds(tile.transform.position, tile.transform.lossyScale);
                if (!hasBounds)
                {
                    bounds = tileBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(tileBounds);
                }
            }

            if (!hasBounds)
            {
                return null;
            }

            float minimumClearance = float.MaxValue;
            Vector3 centre = bounds.center;
            foreach (BoardTileView tile in tiles)
            {
                if (tile == null)
                {
                    continue;
                }

                Renderer renderer = tile.GetComponent<Renderer>();
                Bounds tileBounds = renderer != null
                    ? renderer.bounds
                    : new Bounds(tile.transform.position, tile.transform.lossyScale);
                float dx = Mathf.Max(
                    tileBounds.min.x - centre.x,
                    centre.x - tileBounds.max.x,
                    0f);
                float dz = Mathf.Max(
                    tileBounds.min.z - centre.z,
                    centre.z - tileBounds.max.z,
                    0f);
                minimumClearance = Mathf.Min(
                    minimumClearance,
                    Mathf.Sqrt(dx * dx + dz * dz));
            }

            float radius = Mathf.Max(
                MinimumRadius,
                (minimumClearance - EdgeGap) * RadiusFill);
            float discHeight = BoardMapBuilder.TileHeight;
            centre.y = bounds.max.y - discHeight * 0.5f;

            GameObject disc = existing != null
                ? existing.gameObject
                : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = ObjectName;
            disc.transform.SetParent(parent, true);
            disc.transform.position = centre;
            disc.transform.rotation = Quaternion.identity;

            Vector3 parentScale = parent.lossyScale;
            disc.transform.localScale = new Vector3(
                radius * 2f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                discHeight * 0.5f /
                Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                radius * 2f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));

            return RefreshExisting(disc);
        }

        private static GameObject RefreshExisting(GameObject disc)
        {
            Collider collider = disc.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(collider);
                }
                else
                {
                    Object.DestroyImmediate(collider);
                }
            }

            MeshRenderer rendererComponent = disc.GetComponent<MeshRenderer>();
            if (rendererComponent != null)
            {
                Material material = Resources.Load<Material>(MaterialResourcePath);
                if (material == null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                        ?? Shader.Find("Standard");
                    if (shader != null)
                    {
                        material = new Material(shader)
                        {
                            name = "BoardCenterDiscRuntime",
                            color = BaseColor
                        };
                    }
                }

                if (material != null)
                {
                    rendererComponent.sharedMaterial = material;
                }

                rendererComponent.enabled = true;
                rendererComponent.forceRenderingOff = false;
                rendererComponent.allowOcclusionWhenDynamic = true;
                rendererComponent.receiveShadows = true;
            }

            return disc;
        }
    }
}
