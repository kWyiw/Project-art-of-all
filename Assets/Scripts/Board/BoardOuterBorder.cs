using System.Collections.Generic;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Builds a continuous extruded perimeter border mesh around all board tiles.
    /// On the cross-shaped Map2 (SweetRing) board this produces a continuous cross-shaped
    /// grey frame whose width and height can be edited directly in the Inspector.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BoardOuterBorder : MonoBehaviour
    {
        public const string ObjectName = "BoardOuterBorder";
        public const string MaterialResourcePath = "BoardOuterBorder";
        private const string MeshName = "BoardOuterBorder_Generated";

        [Header("Dimensions")]
        [SerializeField] private bool solid = false;
        [SerializeField, Min(0.01f)] private float borderWidth = 0.75f;
        [SerializeField, Min(0.01f)] private float borderHeight = 23.8f;
        [SerializeField, Min(0.01f)] private float cellPitch = BoardMapBuilder.GridCellSize;
        [SerializeField, Min(0.01f)] private float tileFootprint = BoardMapBuilder.TileFootprint;

        [Header("Material")]
        [SerializeField] private Material borderMaterial;

        [Header("Gallery Architectural Trim (Optional, Map2New Only)")]
        [SerializeField] private bool enableGalleryTrim = false;
        [SerializeField] private Material titaniumTrimMaterial;
        [SerializeField] private Material coveLightMaterial;
        [SerializeField, Min(0.01f)] private float capTrimWidth = 0.20f;
        [SerializeField, Min(0.01f)] private float capTrimHeight = 0.055f;
        [SerializeField, Min(0.01f)] private float coveLightHeight = 0.068f;
        [SerializeField] private float coveLightDropFromTop = 0.24f;

        private const string TrimRootName = "_GalleryBorderTrim";
        private Mesh generatedMesh;
        private GameObject trimRoot;
        private Mesh capTrimMesh;
        private Mesh revealChannelMesh;
        private Mesh coveLightMesh;

        public bool IsSolid => solid;
        public float BorderWidth => borderWidth;
        public float BorderHeight => borderHeight;
        public float TileFootprint => tileFootprint;
        public float CapTrimWidth => capTrimWidth;
        public bool EnableGalleryTrim => enableGalleryTrim;

        private readonly struct GridEdge
        {
            public GridEdge(int startGx, int startGy, int endGx, int endGy, int outNx, int outNz)
            {
                StartGx = startGx;
                StartGy = startGy;
                EndGx = endGx;
                EndGy = endGy;
                OutNx = outNx;
                OutNz = outNz;
            }

            public int StartGx { get; }
            public int StartGy { get; }
            public int EndGx { get; }
            public int EndGy { get; }
            public int OutNx { get; }
            public int OutNz { get; }
        }

        private void OnEnable()
        {
            Rebuild();
        }

        private void Start()
        {
            if (Application.isPlaying && generatedMesh == null)
            {
                Rebuild();
            }
        }

        private void OnDisable()
        {
            CleanupGalleryTrim();
        }

        private void OnDestroy()
        {
            CleanupGalleryTrim();
            if (generatedMesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(generatedMesh);
                }
                else
                {
                    DestroyImmediate(generatedMesh);
                }

                generatedMesh = null;
            }
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                return;
            }

            ScheduleRebuild();
        }

        public static BoardOuterBorder Ensure(
            Transform parent,
            IReadOnlyCollection<BoardTileView> tiles)
        {
            if (parent == null || tiles == null || tiles.Count == 0)
            {
                return null;
            }

            Transform existing = parent.Find(ObjectName);
            if (existing != null)
            {
                BoardOuterBorder existingBorder = existing.GetComponent<BoardOuterBorder>();
                if (existingBorder != null)
                {
                    // 方案 C（草坪石阶）等模式会显式禁用外墙，运行时尊重其关闭状态，不强行复活
                    if (!existing.gameObject.activeSelf)
                    {
                        return existingBorder;
                    }

                    existingBorder.Rebuild();
                    return existingBorder;
                }
            }

            if (!TryComputeBounds(tiles, out Bounds bounds))
            {
                return null;
            }

            GameObject borderObject = existing != null
                ? existing.gameObject
                : new GameObject(ObjectName);
            borderObject.transform.SetParent(parent, false);
            Vector3 localCenter = parent.InverseTransformPoint(bounds.center);
            Vector3 localBottom = parent.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
            borderObject.transform.localPosition = new Vector3(localCenter.x, localBottom.y, localCenter.z);
            borderObject.transform.localRotation = Quaternion.identity;
            borderObject.transform.localScale = Vector3.one;

            BoardOuterBorder border = borderObject.GetComponent<BoardOuterBorder>();
            if (border == null)
            {
                border = borderObject.AddComponent<BoardOuterBorder>();
            }

            float rawHeight = Mathf.Max(0.05f, bounds.max.y - bounds.min.y);
            float height = rawHeight >= 1f ? rawHeight - 0.2f : rawHeight * 0.6f;
            Material mat = Resources.Load<Material>(MaterialResourcePath);
            border.Configure(0.75f, height, mat);
            return border;
        }

        public void Configure(
            float newWidth,
            float newHeight,
            Material material = null)
        {
            borderWidth = Mathf.Max(0.01f, newWidth);
            borderHeight = Mathf.Max(0.01f, newHeight);
            if (material != null)
            {
                borderMaterial = material;
            }

            Rebuild();
        }

        public void ConfigureDimensions(
            float newTileFootprint,
            float newBorderWidth,
            float newCapTrimWidth)
        {
            float pitch = Mathf.Max(0.01f, cellPitch);
            tileFootprint = Mathf.Clamp(newTileFootprint, 0.01f, pitch);
            borderWidth = Mathf.Max(0.01f, newBorderWidth);
            capTrimWidth = Mathf.Clamp(newCapTrimWidth, 0.01f, borderWidth);
            Rebuild();
        }

        public void ConfigureGalleryTrim(
            bool enabled,
            Material mainPlinthMaterial,
            Material titaniumMaterial,
            Material coveMaterial,
            float? customCoveLightDropFromTop = null)
        {
            enableGalleryTrim = enabled;
            if (mainPlinthMaterial != null)
            {
                borderMaterial = mainPlinthMaterial;
            }

            titaniumTrimMaterial = titaniumMaterial;
            coveLightMaterial = coveMaterial;
            if (customCoveLightDropFromTop.HasValue)
            {
                coveLightDropFromTop = Mathf.Max(0.02f, customCoveLightDropFromTop.Value);
            }

            Rebuild();
        }

        [ContextMenu("Rebuild Border")]
        public void Rebuild()
        {
            MeshFilter meshFilter = GetComponent<MeshFilter>();
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (meshFilter == null || meshRenderer == null)
            {
                return;
            }

            BoardTileView[] tiles = ResolveSourceTiles();
            if (tiles == null || tiles.Length == 0)
            {
                return;
            }

            if (generatedMesh == null)
            {
                generatedMesh = new Mesh
                {
                    name = MeshName,
                    hideFlags = HideFlags.DontSave
                };
            }

            if (BuildMesh(generatedMesh, tiles))
            {
                meshFilter.sharedMesh = generatedMesh;
            }

            RebuildGalleryTrim(tiles);

            if (Application.isPlaying)
            {
                if (!gameObject.activeSelf)
                {
                    return;
                }

                meshRenderer.enabled = true;
                meshRenderer.forceRenderingOff = false;
                meshRenderer.allowOcclusionWhenDynamic = true;
            }

            if (borderMaterial == null)
            {
                borderMaterial = Resources.Load<Material>(MaterialResourcePath);
            }

            if (borderMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard");
                if (shader != null)
                {
                    borderMaterial = new Material(shader)
                    {
                        name = "BoardOuterBorderRuntime",
                        color = new Color(0.42f, 0.44f, 0.47f, 1f)
                    };
                }
            }

            if (borderMaterial != null)
            {
                meshRenderer.sharedMaterial = borderMaterial;
            }

            meshRenderer.receiveShadows = true;
            Collider existingCollider = GetComponent<Collider>();
            if (existingCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(existingCollider);
                }
                else
                {
                    DestroyImmediate(existingCollider);
                }
            }
        }

        private BoardTileView[] ResolveSourceTiles()
        {
            if (transform.parent != null)
            {
                BoardTileView[] siblings = transform.parent.GetComponentsInChildren<BoardTileView>(true);
                if (siblings != null && siblings.Length > 0)
                {
                    return siblings;
                }
            }

            BoardTileView[] allTiles = FindObjectsOfType<BoardTileView>(true);
            List<BoardTileView> sceneTiles = new List<BoardTileView>(allTiles.Length);
            for (int index = 0; index < allTiles.Length; index++)
            {
                BoardTileView tile = allTiles[index];
                if (tile != null && tile.gameObject.scene == gameObject.scene)
                {
                    sceneTiles.Add(tile);
                }
            }

            return sceneTiles.ToArray();
        }

        private bool BuildMesh(Mesh mesh, BoardTileView[] tiles)
        {
            int minRow = int.MaxValue;
            int maxRow = int.MinValue;
            int minCol = int.MaxValue;
            int maxCol = int.MinValue;
            float sumOriginX = 0f;
            float sumOriginZ = 0f;
            int validCount = 0;
            float pitch = Mathf.Max(0.01f, cellPitch);
            float halfFootprint = Mathf.Clamp(tileFootprint * 0.5f, 0.005f, pitch * 0.5f);

            for (int index = 0; index < tiles.Length; index++)
            {
                BoardTileView tile = tiles[index];
                if (tile == null)
                {
                    continue;
                }

                minRow = Mathf.Min(minRow, tile.Row);
                maxRow = Mathf.Max(maxRow, tile.Row);
                minCol = Mathf.Min(minCol, tile.Column);
                maxCol = Mathf.Max(maxCol, tile.Column);

                Vector3 localPos = transform.InverseTransformPoint(tile.transform.position);
                sumOriginX += localPos.x - tile.Column * pitch;
                sumOriginZ += localPos.z + tile.Row * pitch;
                validCount++;
            }

            if (validCount == 0)
            {
                return false;
            }

            float originX = sumOriginX / validCount;
            float originZ = sumOriginZ / validCount;

            int gridRows = maxRow - minRow + 3;
            int gridCols = maxCol - minCol + 3;
            bool[,] occupied = new bool[gridRows, gridCols];
            for (int index = 0; index < tiles.Length; index++)
            {
                BoardTileView tile = tiles[index];
                if (tile == null)
                {
                    continue;
                }

                occupied[tile.Row - minRow + 1, tile.Column - minCol + 1] = true;
            }

            bool[,] exterior = FloodFillExterior(occupied, gridRows, gridCols);
            List<GridEdge> rawEdges = ExtractBoundaryEdges(exterior, gridRows, gridCols);
            List<GridEdge> loop = OrderAndMergeContour(rawEdges);
            if (loop.Count < 4)
            {
                return false;
            }

            int count = loop.Count;
            Vector2[] inner = new Vector2[count];
            Vector2[] outer = new Vector2[count];
            float width = Mathf.Max(0.01f, borderWidth);

            for (int index = 0; index < count; index++)
            {
                GridEdge prev = loop[(index - 1 + count) % count];
                GridEdge next = loop[index];
                int gx = next.StartGx;
                int gy = next.StartGy;

                int nx = prev.OutNx != 0 ? prev.OutNx : next.OutNx;
                int nz = prev.OutNz != 0 ? prev.OutNz : next.OutNz;

                float vx = originX + (minCol + gx - 1) * pitch + (nx > 0 ? -pitch + halfFootprint : -halfFootprint);
                float vz = originZ - (minRow + gy - 1) * pitch + (nz > 0 ? halfFootprint : pitch - halfFootprint);

                inner[index] = new Vector2(vx, vz);
                outer[index] = new Vector2(vx + nx * width, vz + nz * width);
            }

            float bottomY = 0f;
            float topY = Mathf.Max(0.01f, borderHeight);

            if (solid)
            {
                BuildSolidMesh(mesh, outer, bottomY, topY);
                return true;
            }

            BuildDirectPerTileBorderMesh(
                mesh,
                occupied,
                gridRows,
                gridCols,
                minRow,
                minCol,
                originX,
                originZ,
                pitch,
                halfFootprint,
                width,
                bottomY,
                topY);
            return true;
        }

        private static void BuildDirectPerTileBorderMesh(
            Mesh mesh,
            bool[,] occupied,
            int gridRows,
            int gridCols,
            int minRow,
            int minCol,
            float originX,
            float originZ,
            float pitch,
            float halfFootprint,
            float width,
            float bottomY,
            float topY)
        {
            float halfPitch = pitch * 0.5f;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int gr = 1; gr < gridRows - 1; gr++)
            {
                for (int gc = 1; gc < gridCols - 1; gc++)
                {
                    if (!occupied[gr, gc])
                    {
                        continue;
                    }

                    float cx = originX + (minCol + gc - 1) * pitch;
                    float cz = originZ - (minRow + gr - 1) * pitch;

                    // North edge (+Z)
                    if (!occupied[gr - 1, gc])
                    {
                        float leftExt = !occupied[gr, gc - 1]
                            ? halfFootprint + width
                            : (occupied[gr - 1, gc - 1] ? pitch - halfFootprint : halfPitch);
                        float rightExt = !occupied[gr, gc + 1]
                            ? halfFootprint + width
                            : (occupied[gr - 1, gc + 1] ? pitch - halfFootprint : halfPitch);
                        if (rightExt > -leftExt + 0.001f)
                        {
                            AddBox(
                                verts,
                                tris,
                                cx - leftExt,
                                cx + rightExt,
                                bottomY,
                                topY,
                                cz + halfFootprint,
                                cz + halfFootprint + width);
                        }
                    }

                    // South edge (-Z)
                    if (!occupied[gr + 1, gc])
                    {
                        float leftExt = !occupied[gr, gc - 1]
                            ? halfFootprint + width
                            : (occupied[gr + 1, gc - 1] ? pitch - halfFootprint : halfPitch);
                        float rightExt = !occupied[gr, gc + 1]
                            ? halfFootprint + width
                            : (occupied[gr + 1, gc + 1] ? pitch - halfFootprint : halfPitch);
                        if (rightExt > -leftExt + 0.001f)
                        {
                            AddBox(
                                verts,
                                tris,
                                cx - leftExt,
                                cx + rightExt,
                                bottomY,
                                topY,
                                cz - halfFootprint - width,
                                cz - halfFootprint);
                        }
                    }

                    // East edge (+X)
                    if (!occupied[gr, gc + 1])
                    {
                        float bottomExt = !occupied[gr + 1, gc]
                            ? halfFootprint
                            : (occupied[gr + 1, gc + 1] ? pitch - halfFootprint - width : halfPitch);
                        float topExt = !occupied[gr - 1, gc]
                            ? halfFootprint
                            : (occupied[gr - 1, gc + 1] ? pitch - halfFootprint - width : halfPitch);
                        if (topExt > -bottomExt + 0.001f)
                        {
                            AddBox(
                                verts,
                                tris,
                                cx + halfFootprint,
                                cx + halfFootprint + width,
                                bottomY,
                                topY,
                                cz - bottomExt,
                                cz + topExt);
                        }
                    }

                    // West edge (-X)
                    if (!occupied[gr, gc - 1])
                    {
                        float bottomExt = !occupied[gr + 1, gc]
                            ? halfFootprint
                            : (occupied[gr + 1, gc - 1] ? pitch - halfFootprint - width : halfPitch);
                        float topExt = !occupied[gr - 1, gc]
                            ? halfFootprint
                            : (occupied[gr - 1, gc - 1] ? pitch - halfFootprint - width : halfPitch);
                        if (topExt > -bottomExt + 0.001f)
                        {
                            AddBox(
                                verts,
                                tris,
                                cx - halfFootprint - width,
                                cx - halfFootprint,
                                bottomY,
                                topY,
                                cz - bottomExt,
                                cz + topExt);
                        }
                    }
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private static void AddBox(
            List<Vector3> verts,
            List<int> tris,
            float minX,
            float maxX,
            float minY,
            float maxY,
            float minZ,
            float maxZ)
        {
            Vector3 p000 = new Vector3(minX, minY, minZ);
            Vector3 p100 = new Vector3(maxX, minY, minZ);
            Vector3 p101 = new Vector3(maxX, minY, maxZ);
            Vector3 p001 = new Vector3(minX, minY, maxZ);

            Vector3 p010 = new Vector3(minX, maxY, minZ);
            Vector3 p110 = new Vector3(maxX, maxY, minZ);
            Vector3 p111 = new Vector3(maxX, maxY, maxZ);
            Vector3 p011 = new Vector3(minX, maxY, maxZ);

            // Top (+Y)
            AddBoxQuad(verts, tris, p011, p111, p110, p010);
            // Bottom (-Y)
            AddBoxQuad(verts, tris, p000, p100, p101, p001);
            // North (+Z)
            AddBoxQuad(verts, tris, p101, p111, p011, p001);
            // South (-Z)
            AddBoxQuad(verts, tris, p000, p010, p110, p100);
            // East (+X)
            AddBoxQuad(verts, tris, p100, p110, p111, p101);
            // West (-X)
            AddBoxQuad(verts, tris, p001, p011, p010, p000);
        }

        private static void AddBoxQuad(
            List<Vector3> verts,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d)
        {
            int v = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            verts.Add(d);
            tris.Add(v);
            tris.Add(v + 1);
            tris.Add(v + 2);
            tris.Add(v);
            tris.Add(v + 2);
            tris.Add(v + 3);
        }

        private static void BuildSolidMesh(
            Mesh mesh,
            Vector2[] polygon,
            float bottomY,
            float topY)
        {
            List<Vector2> poly = new List<Vector2>(polygon);
            if (SignedArea2D(poly) > 0f)
            {
                poly.Reverse();
            }

            List<int> capTris = TriangulateClockwise(poly);
            int capTriCount = capTris.Count / 3;
            int wallCount = poly.Count;

            Vector3[] vertices = new Vector3[capTriCount * 6 + wallCount * 4];
            int[] triangles = new int[capTriCount * 6 + wallCount * 6];
            int vertex = 0;
            int triangle = 0;

            // Top solid cap (+Y)
            for (int index = 0; index < capTris.Count; index += 3)
            {
                Vector2 a = poly[capTris[index]];
                Vector2 b = poly[capTris[index + 1]];
                Vector2 c = poly[capTris[index + 2]];
                AddTriangle(
                    vertices,
                    triangles,
                    ref vertex,
                    ref triangle,
                    new Vector3(a.x, topY, a.y),
                    new Vector3(b.x, topY, b.y),
                    new Vector3(c.x, topY, c.y));
            }

            // Bottom solid cap (-Y)
            for (int index = 0; index < capTris.Count; index += 3)
            {
                Vector2 a = poly[capTris[index]];
                Vector2 b = poly[capTris[index + 1]];
                Vector2 c = poly[capTris[index + 2]];
                AddTriangle(
                    vertices,
                    triangles,
                    ref vertex,
                    ref triangle,
                    new Vector3(a.x, bottomY, a.y),
                    new Vector3(c.x, bottomY, c.y),
                    new Vector3(b.x, bottomY, b.y));
            }

            // Outer side walls
            for (int index = 0; index < wallCount; index++)
            {
                int next = (index + 1) % wallCount;
                Vector3 b0Bot = new Vector3(poly[index].x, bottomY, poly[index].y);
                Vector3 b1Bot = new Vector3(poly[next].x, bottomY, poly[next].y);
                Vector3 b0Top = new Vector3(poly[index].x, topY, poly[index].y);
                Vector3 b1Top = new Vector3(poly[next].x, topY, poly[next].y);
                AddQuad(vertices, triangles, ref vertex, ref triangle, b1Bot, b1Top, b0Top, b0Bot);
            }

            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private static List<int> TriangulateClockwise(List<Vector2> poly)
        {
            List<int> result = new List<int>(Mathf.Max(0, (poly.Count - 2) * 3));
            if (poly.Count < 3)
            {
                return result;
            }

            List<int> remaining = new List<int>(poly.Count);
            for (int index = 0; index < poly.Count; index++)
            {
                remaining.Add(index);
            }

            int guard = poly.Count * poly.Count;
            while (remaining.Count > 2 && guard-- > 0)
            {
                bool clipped = false;
                int count = remaining.Count;
                for (int i = 0; i < count; i++)
                {
                    int prevIdx = remaining[(i - 1 + count) % count];
                    int currIdx = remaining[i];
                    int nextIdx = remaining[(i + 1) % count];

                    Vector2 a = poly[prevIdx];
                    Vector2 b = poly[currIdx];
                    Vector2 c = poly[nextIdx];

                    if (Cross2D(b - a, c - a) >= -1e-6f)
                    {
                        continue;
                    }

                    bool containsPoint = false;
                    for (int j = 0; j < count; j++)
                    {
                        int pIdx = remaining[j];
                        if (pIdx == prevIdx || pIdx == currIdx || pIdx == nextIdx)
                        {
                            continue;
                        }

                        if (PointInClockwiseTriangle(poly[pIdx], a, b, c))
                        {
                            containsPoint = true;
                            break;
                        }
                    }

                    if (containsPoint)
                    {
                        continue;
                    }

                    result.Add(prevIdx);
                    result.Add(currIdx);
                    result.Add(nextIdx);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }

                if (!clipped)
                {
                    break;
                }
            }

            return result;
        }

        private static float SignedArea2D(List<Vector2> poly)
        {
            float area = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Count];
                area += a.x * b.y - b.x * a.y;
            }

            return area;
        }

        private static float Cross2D(Vector2 u, Vector2 v)
        {
            return u.x * v.y - u.y * v.x;
        }

        private static bool PointInClockwiseTriangle(
            Vector2 p,
            Vector2 a,
            Vector2 b,
            Vector2 c)
        {
            return Cross2D(b - a, p - a) <= 1e-6f &&
                   Cross2D(c - b, p - b) <= 1e-6f &&
                   Cross2D(a - c, p - c) <= 1e-6f;
        }

        private static void AddTriangle(
            Vector3[] vertices,
            int[] triangles,
            ref int vertex,
            ref int triangle,
            Vector3 a,
            Vector3 b,
            Vector3 c)
        {
            vertices[vertex] = a;
            vertices[vertex + 1] = b;
            vertices[vertex + 2] = c;
            triangles[triangle++] = vertex;
            triangles[triangle++] = vertex + 1;
            triangles[triangle++] = vertex + 2;
            vertex += 3;
        }

        private static bool[,] FloodFillExterior(bool[,] occupied, int rows, int cols)
        {
            bool[,] exterior = new bool[rows, cols];
            Queue<(int Row, int Col)> queue = new Queue<(int, int)>();
            exterior[0, 0] = true;
            queue.Enqueue((0, 0));

            while (queue.Count > 0)
            {
                var (r, c) = queue.Dequeue();
                TryEnqueue(r - 1, c);
                TryEnqueue(r + 1, c);
                TryEnqueue(r, c - 1);
                TryEnqueue(r, c + 1);
            }

            return exterior;

            void TryEnqueue(int nr, int nc)
            {
                if (nr < 0 || nr >= rows || nc < 0 || nc >= cols)
                {
                    return;
                }

                if (exterior[nr, nc] || occupied[nr, nc])
                {
                    return;
                }

                exterior[nr, nc] = true;
                queue.Enqueue((nr, nc));
            }
        }

        private static List<GridEdge> ExtractBoundaryEdges(bool[,] exterior, int rows, int cols)
        {
            List<GridEdge> edges = new List<GridEdge>();
            for (int gr = 0; gr < rows; gr++)
            {
                for (int gc = 0; gc < cols; gc++)
                {
                    if (exterior[gr, gc])
                    {
                        continue;
                    }

                    // North edge (+Z outward)
                    if (gr == 0 || exterior[gr - 1, gc])
                    {
                        edges.Add(new GridEdge(gc, gr, gc + 1, gr, 0, 1));
                    }

                    // East edge (+X outward)
                    if (gc + 1 >= cols || exterior[gr, gc + 1])
                    {
                        edges.Add(new GridEdge(gc + 1, gr, gc + 1, gr + 1, 1, 0));
                    }

                    // South edge (-Z outward)
                    if (gr + 1 >= rows || exterior[gr + 1, gc])
                    {
                        edges.Add(new GridEdge(gc + 1, gr + 1, gc, gr + 1, 0, -1));
                    }

                    // West edge (-X outward)
                    if (gc == 0 || exterior[gr, gc - 1])
                    {
                        edges.Add(new GridEdge(gc, gr + 1, gc, gr, -1, 0));
                    }
                }
            }

            return edges;
        }

        private static List<GridEdge> OrderAndMergeContour(List<GridEdge> rawEdges)
        {
            List<GridEdge> merged = new List<GridEdge>();
            if (rawEdges.Count == 0)
            {
                return merged;
            }

            int startIndex = 0;
            for (int index = 1; index < rawEdges.Count; index++)
            {
                GridEdge candidate = rawEdges[index];
                GridEdge best = rawEdges[startIndex];
                if (candidate.StartGy < best.StartGy ||
                    (candidate.StartGy == best.StartGy && candidate.StartGx < best.StartGx))
                {
                    startIndex = index;
                }
            }

            Dictionary<(int X, int Y), List<int>> outgoing = new Dictionary<(int, int), List<int>>();
            for (int index = 0; index < rawEdges.Count; index++)
            {
                var key = (rawEdges[index].StartGx, rawEdges[index].StartGy);
                if (!outgoing.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>(2);
                    outgoing[key] = list;
                }

                list.Add(index);
            }

            bool[] used = new bool[rawEdges.Count];
            List<GridEdge> ordered = new List<GridEdge>(rawEdges.Count);
            int currentIndex = startIndex;

            for (int step = 0; step < rawEdges.Count; step++)
            {
                used[currentIndex] = true;
                GridEdge current = rawEdges[currentIndex];
                ordered.Add(current);

                var endKey = (current.EndGx, current.EndGy);
                if (!outgoing.TryGetValue(endKey, out List<int> candidates))
                {
                    break;
                }

                int nextIndex = -1;
                for (int c = 0; c < candidates.Count; c++)
                {
                    int candidateIndex = candidates[c];
                    if (!used[candidateIndex])
                    {
                        nextIndex = candidateIndex;
                        break;
                    }
                }

                if (nextIndex < 0)
                {
                    break;
                }

                currentIndex = nextIndex;
            }

            for (int index = 0; index < ordered.Count; index++)
            {
                GridEdge edge = ordered[index];
                if (merged.Count > 0)
                {
                    GridEdge last = merged[merged.Count - 1];
                    if (last.OutNx == edge.OutNx && last.OutNz == edge.OutNz &&
                        last.EndGx == edge.StartGx && last.EndGy == edge.StartGy)
                    {
                        merged[merged.Count - 1] = new GridEdge(
                            last.StartGx,
                            last.StartGy,
                            edge.EndGx,
                            edge.EndGy,
                            last.OutNx,
                            last.OutNz);
                        continue;
                    }
                }

                merged.Add(edge);
            }

            if (merged.Count > 1)
            {
                GridEdge first = merged[0];
                GridEdge last = merged[merged.Count - 1];
                if (last.OutNx == first.OutNx && last.OutNz == first.OutNz &&
                    last.EndGx == first.StartGx && last.EndGy == first.StartGy)
                {
                    merged[0] = new GridEdge(
                        last.StartGx,
                        last.StartGy,
                        first.EndGx,
                        first.EndGy,
                        first.OutNx,
                        first.OutNz);
                    merged.RemoveAt(merged.Count - 1);
                }
            }

            return merged;
        }

        private static bool TryComputeBounds(
            IReadOnlyCollection<BoardTileView> tiles,
            out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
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

            return hasBounds;
        }

        private static void AddQuad(
            Vector3[] vertices,
            int[] triangles,
            ref int vertex,
            ref int triangle,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d)
        {
            int start = vertex;
            vertices[vertex++] = a;
            vertices[vertex++] = b;
            vertices[vertex++] = c;
            vertices[vertex++] = d;

            triangles[triangle++] = start;
            triangles[triangle++] = start + 1;
            triangles[triangle++] = start + 2;

            triangles[triangle++] = start;
            triangles[triangle++] = start + 2;
            triangles[triangle++] = start + 3;
        }

        private void RebuildGalleryTrim(BoardTileView[] tiles)
        {
            CleanupGalleryTrim();
            if (!enableGalleryTrim || tiles == null || tiles.Length == 0 || !isActiveAndEnabled)
            {
                return;
            }

            if (titaniumTrimMaterial == null)
            {
                titaniumTrimMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryTitaniumTrim");
            }

            if (coveLightMaterial == null)
            {
                coveLightMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryAccentLight");
            }

            if (titaniumTrimMaterial == null && coveLightMaterial == null)
            {
                return;
            }

            int minRow = int.MaxValue, maxRow = int.MinValue;
            int minCol = int.MaxValue, maxCol = int.MinValue;
            float sumOriginX = 0f, sumOriginZ = 0f;
            int validCount = 0;
            float pitch = Mathf.Max(0.01f, cellPitch);
            float halfFootprint = Mathf.Clamp(tileFootprint * 0.5f, 0.005f, pitch * 0.5f);

            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView t = tiles[i];
                if (t == null) continue;
                minRow = Mathf.Min(minRow, t.Row);
                maxRow = Mathf.Max(maxRow, t.Row);
                minCol = Mathf.Min(minCol, t.Column);
                maxCol = Mathf.Max(maxCol, t.Column);
                Vector3 lp = transform.InverseTransformPoint(t.transform.position);
                sumOriginX += lp.x - t.Column * pitch;
                sumOriginZ += lp.z + t.Row * pitch;
                validCount++;
            }

            if (validCount == 0)
            {
                return;
            }

            float originX = sumOriginX / validCount;
            float originZ = sumOriginZ / validCount;
            int gridRows = maxRow - minRow + 3;
            int gridCols = maxCol - minCol + 3;
            bool[,] occupied = new bool[gridRows, gridCols];
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null)
                {
                    occupied[tiles[i].Row - minRow + 1, tiles[i].Column - minCol + 1] = true;
                }
            }

            float topY = Mathf.Max(0.01f, borderHeight);
            float width = Mathf.Max(0.01f, borderWidth);

            trimRoot = new GameObject(TrimRootName)
            {
                hideFlags = HideFlags.DontSave
            };
            trimRoot.transform.SetParent(transform, false);
            trimRoot.transform.localPosition = Vector3.zero;
            trimRoot.transform.localRotation = Quaternion.identity;
            trimRoot.transform.localScale = Vector3.one;

            // 1) Crisp brushed titanium top outer coping trim flush along the plinth lip
            if (titaniumTrimMaterial != null)
            {
                capTrimMesh = new Mesh { name = "BoardOuterBorder_TitaniumCap", hideFlags = HideFlags.DontSave };
                BuildOuterRimBandMesh(
                    capTrimMesh, occupied, gridRows, gridCols, minRow, minCol,
                    originX, originZ, pitch, halfFootprint,
                    innerOffset: Mathf.Max(0.01f, width - capTrimWidth),
                    outerOffset: width + 0.025f,
                    bottomY: topY - 0.01f,
                    topY: topY + capTrimHeight);
                CreateTrimPart(trimRoot.transform, "TitaniumCapTrim", capTrimMesh, titaniumTrimMaterial, UnityEngine.Rendering.ShadowCastingMode.On, true);

                // 2) Dark titanium shadow-reveal channel tucked right below the coping lip
                float revealCenterY = topY - coveLightDropFromTop;
                revealChannelMesh = new Mesh { name = "BoardOuterBorder_RevealChannel", hideFlags = HideFlags.DontSave };
                BuildOuterRimBandMesh(
                    revealChannelMesh, occupied, gridRows, gridCols, minRow, minCol,
                    originX, originZ, pitch, halfFootprint,
                    innerOffset: width - 0.02f,
                    outerOffset: width + 0.032f,
                    bottomY: revealCenterY - coveLightHeight * 1.15f,
                    topY: revealCenterY + coveLightHeight * 1.15f);
                CreateTrimPart(trimRoot.transform, "ShadowRevealChannel", revealChannelMesh, titaniumTrimMaterial, UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }

            // 3) Subtle recessed Endfield amber/ice cove light strip along the outer plinth rim
            if (coveLightMaterial != null)
            {
                float coveCenterY = topY - coveLightDropFromTop;
                coveLightMesh = new Mesh { name = "BoardOuterBorder_CoveLight", hideFlags = HideFlags.DontSave };
                BuildOuterRimBandMesh(
                    coveLightMesh, occupied, gridRows, gridCols, minRow, minCol,
                    originX, originZ, pitch, halfFootprint,
                    innerOffset: width - 0.01f,
                    outerOffset: width + 0.044f,
                    bottomY: coveCenterY - coveLightHeight * 0.5f,
                    topY: coveCenterY + coveLightHeight * 0.5f);
                CreateTrimPart(trimRoot.transform, "RecessedCoveLight", coveLightMesh, coveLightMaterial, UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
        }

        private static void BuildOuterRimBandMesh(
            Mesh mesh,
            bool[,] occupied,
            int gridRows,
            int gridCols,
            int minRow,
            int minCol,
            float originX,
            float originZ,
            float pitch,
            float halfFootprint,
            float innerOffset,
            float outerOffset,
            float bottomY,
            float topY)
        {
            float halfPitch = pitch * 0.5f;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();

            for (int gr = 1; gr < gridRows - 1; gr++)
            {
                for (int gc = 1; gc < gridCols - 1; gc++)
                {
                    if (!occupied[gr, gc]) continue;
                    float cx = originX + (minCol + gc - 1) * pitch;
                    float cz = originZ - (minRow + gr - 1) * pitch;

                    // North (+Z)
                    if (!occupied[gr - 1, gc])
                    {
                        float leftExt = !occupied[gr, gc - 1]
                            ? halfFootprint + outerOffset
                            : (occupied[gr - 1, gc - 1] ? pitch - halfFootprint - innerOffset : halfPitch);
                        float rightExt = !occupied[gr, gc + 1]
                            ? halfFootprint + outerOffset
                            : (occupied[gr - 1, gc + 1] ? pitch - halfFootprint - innerOffset : halfPitch);
                        if (rightExt > -leftExt + 0.001f)
                        {
                            AddBox(verts, tris, cx - leftExt, cx + rightExt, bottomY, topY,
                                cz + halfFootprint + innerOffset, cz + halfFootprint + outerOffset);
                        }
                    }

                    // South (-Z)
                    if (!occupied[gr + 1, gc])
                    {
                        float leftExt = !occupied[gr, gc - 1]
                            ? halfFootprint + outerOffset
                            : (occupied[gr + 1, gc - 1] ? pitch - halfFootprint - innerOffset : halfPitch);
                        float rightExt = !occupied[gr, gc + 1]
                            ? halfFootprint + outerOffset
                            : (occupied[gr + 1, gc + 1] ? pitch - halfFootprint - innerOffset : halfPitch);
                        if (rightExt > -leftExt + 0.001f)
                        {
                            AddBox(verts, tris, cx - leftExt, cx + rightExt, bottomY, topY,
                                cz - halfFootprint - outerOffset, cz - halfFootprint - innerOffset);
                        }
                    }

                    // East (+X)
                    if (!occupied[gr, gc + 1])
                    {
                        float bottomExt = !occupied[gr + 1, gc]
                            ? halfFootprint + innerOffset
                            : (occupied[gr + 1, gc + 1] ? pitch - halfFootprint - outerOffset : halfPitch);
                        float topExt = !occupied[gr - 1, gc]
                            ? halfFootprint + innerOffset
                            : (occupied[gr - 1, gc + 1] ? pitch - halfFootprint - outerOffset : halfPitch);
                        if (topExt > -bottomExt + 0.001f)
                        {
                            AddBox(verts, tris, cx + halfFootprint + innerOffset, cx + halfFootprint + outerOffset,
                                bottomY, topY, cz - bottomExt, cz + topExt);
                        }
                    }

                    // West (-X)
                    if (!occupied[gr, gc - 1])
                    {
                        float bottomExt = !occupied[gr + 1, gc]
                            ? halfFootprint + innerOffset
                            : (occupied[gr + 1, gc - 1] ? pitch - halfFootprint - outerOffset : halfPitch);
                        float topExt = !occupied[gr - 1, gc]
                            ? halfFootprint + innerOffset
                            : (occupied[gr - 1, gc - 1] ? pitch - halfFootprint - outerOffset : halfPitch);
                        if (topExt > -bottomExt + 0.001f)
                        {
                            AddBox(verts, tris, cx - halfFootprint - outerOffset, cx - halfFootprint - innerOffset,
                                bottomY, topY, cz - bottomExt, cz + topExt);
                        }
                    }
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private static void CreateTrimPart(
            Transform parent,
            string partName,
            Mesh mesh,
            Material material,
            UnityEngine.Rendering.ShadowCastingMode shadows,
            bool receiveShadows)
        {
            GameObject go = new GameObject(partName) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = receiveShadows;
        }

        private void CleanupGalleryTrim()
        {
            if (trimRoot != null)
            {
                DestroySafeObj(trimRoot);
                trimRoot = null;
            }

            Transform orphan = transform.Find(TrimRootName);
            if (orphan != null)
            {
                DestroySafeObj(orphan.gameObject);
            }

            DestroySafeObj(capTrimMesh);
            DestroySafeObj(revealChannelMesh);
            DestroySafeObj(coveLightMesh);
            capTrimMesh = null;
            revealChannelMesh = null;
            coveLightMesh = null;
        }

        private static void DestroySafeObj(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void ScheduleRebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this != null)
                    {
                        Rebuild();
                    }
                };
                return;
            }
#endif
            Rebuild();
        }
    }
}
