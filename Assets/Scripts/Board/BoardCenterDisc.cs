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
        public const int CylinderSegments = 256;

        private static Mesh cachedCylinderMesh;

        /// <summary>
        /// 返回与 Unity 内置 Cylinder 同尺寸（半径 0.5、高度 2.0）的高面数平滑圆柱网格，
        /// 消除中心圆盘 / 地面圆柱的 20 边锯齿。
        /// </summary>
        public static Mesh GetHighResCylinderMesh()
        {
            if (cachedCylinderMesh != null)
            {
                return cachedCylinderMesh;
            }

            int count = CylinderSegments;
            const float radius = 0.5f;
            const float halfHeight = 1f;

            int sideVerts = (count + 1) * 2;
            int capVerts = (count + 1) + 1; // 中心 + 环边
            int totalVerts = sideVerts + capVerts * 2;

            Vector3[] vertices = new Vector3[totalVerts];
            Vector3[] normals = new Vector3[totalVerts];
            Vector2[] uvs = new Vector2[totalVerts];
            int[] triangles = new int[count * 12];

            // 侧面：平滑径向法线
            int sideStart = 0;
            for (int i = 0; i <= count; i++)
            {
                float u = (float)i / count;
                float angle = Mathf.PI * 2f * u;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                Vector3 normal = new Vector3(cos, 0f, sin);

                int topIdx = sideStart + i * 2;
                int botIdx = topIdx + 1;
                vertices[topIdx] = new Vector3(cos * radius, halfHeight, sin * radius);
                vertices[botIdx] = new Vector3(cos * radius, -halfHeight, sin * radius);
                normals[topIdx] = normal;
                normals[botIdx] = normal;
                uvs[topIdx] = new Vector2(u, 1f);
                uvs[botIdx] = new Vector2(u, 0f);
            }

            int tri = 0;
            for (int i = 0; i < count; i++)
            {
                int topCurr = sideStart + i * 2;
                int botCurr = topCurr + 1;
                int topNext = topCurr + 2;
                int botNext = botCurr + 2;

                triangles[tri++] = botCurr;
                triangles[tri++] = topCurr;
                triangles[tri++] = topNext;

                triangles[tri++] = botCurr;
                triangles[tri++] = topNext;
                triangles[tri++] = botNext;
            }

            // 顶面：独立 (0, 1, 0) 法线保持锐利圆边
            int topCenterIdx = sideVerts;
            vertices[topCenterIdx] = new Vector3(0f, halfHeight, 0f);
            normals[topCenterIdx] = Vector3.up;
            uvs[topCenterIdx] = new Vector2(0.5f, 0.5f);
            int topRingStart = topCenterIdx + 1;
            for (int i = 0; i <= count; i++)
            {
                float angle = Mathf.PI * 2f * i / count;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int idx = topRingStart + i;
                vertices[idx] = new Vector3(cos * radius, halfHeight, sin * radius);
                normals[idx] = Vector3.up;
                uvs[idx] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);
            }

            for (int i = 0; i < count; i++)
            {
                triangles[tri++] = topCenterIdx;
                triangles[tri++] = topRingStart + i + 1;
                triangles[tri++] = topRingStart + i;
            }

            // 底面：独立 (0, -1, 0) 法线
            int botCenterIdx = topRingStart + count + 1;
            vertices[botCenterIdx] = new Vector3(0f, -halfHeight, 0f);
            normals[botCenterIdx] = Vector3.down;
            uvs[botCenterIdx] = new Vector2(0.5f, 0.5f);
            int botRingStart = botCenterIdx + 1;
            for (int i = 0; i <= count; i++)
            {
                float angle = Mathf.PI * 2f * i / count;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int idx = botRingStart + i;
                vertices[idx] = new Vector3(cos * radius, -halfHeight, sin * radius);
                normals[idx] = Vector3.down;
                uvs[idx] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);
            }

            for (int i = 0; i < count; i++)
            {
                triangles[tri++] = botCenterIdx;
                triangles[tri++] = botRingStart + i;
                triangles[tri++] = botRingStart + i + 1;
            }

            Mesh mesh = new Mesh
            {
                name = "BoardCenterCylinder_HighRes",
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            cachedCylinderMesh = mesh;
            return mesh;
        }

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

            MeshFilter meshFilter = disc.GetComponent<MeshFilter>();
            if (meshFilter != null)
            {
                meshFilter.sharedMesh = GetHighResCylinderMesh();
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
