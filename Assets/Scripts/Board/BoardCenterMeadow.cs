using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Procedural alpine meadow filling the inner pit of BoardCenterRing in map2new:
    /// 1) Undulating circular turf terrain mesh with exact tangents for tangent-space normal mapping;
    /// 2) High-density 3D curved multi-segment grass blade tufts split into 4 quadrant meshes
    ///    (automatically excluding every BoardTileView + BoardOuterBorder footprint so zero blades clip).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardCenterMeadow : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterMeadow";
        private const string GeneratedRootName = "_GeneratedCenterMeadow";

        [Header("Pit Geometry")]
        [SerializeField] private Vector3 meadowCenterXZ = new Vector3(0.81f, 0f, 0.81f);
        [SerializeField, Min(1f)] private float pitRadius = 25.08f;
        [SerializeField] private float baseElevationY = -4.55f;
        [SerializeField, Range(0f, 1.2f)] private float moundAmplitude = 0.38f;
        [SerializeField, Range(0f, 1.2f)] private float rimLift = 0.32f;
        [SerializeField, Range(16, 64)] private int turfRadialRings = 30;
        [SerializeField, Range(32, 160)] private int turfAngularSegments = 96;
        [SerializeField, Min(0.05f)] private float turfUvScale = 0.22f;

        [Header("3D Grass Modeling")]
        [SerializeField, Range(1000, 28000)] private int targetBladeCount = 14000;
        [SerializeField, Range(0.25f, 2.0f)] private float minBladeHeight = 0.56f;
        [SerializeField, Range(0.4f, 2.5f)] private float maxBladeHeight = 1.22f;
        [SerializeField, Range(0.05f, 0.35f)] private float minBladeWidth = 0.13f;
        [SerializeField, Range(0.08f, 0.45f)] private float maxBladeWidth = 0.23f;
        [SerializeField, Range(0.1f, 1.5f)] private float pedestalClearanceMargin = 0.92f;
        [SerializeField] private bool grassCastShadows = false;
        [SerializeField] private int randomSeed = 202604;

        [Header("Materials")]
        [SerializeField] private Material turfMaterial;
        [SerializeField] private Material grassMaterial;

        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private GameObject generatedRoot;

        public int TargetBladeCount
        {
            get => targetBladeCount;
            set => targetBladeCount = Mathf.Clamp(value, 1000, 28000);
        }

        public float MaxBladeHeight
        {
            get => maxBladeHeight;
            set => maxBladeHeight = Mathf.Clamp(value, 0.4f, 2.5f);
        }

        public float BaseElevationY
        {
            get => baseElevationY;
            set => baseElevationY = value;
        }

        public Material TurfMaterial => turfMaterial;
        public Material GrassMaterial => grassMaterial;

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            CleanupGenerated();
        }

        private void OnDestroy()
        {
            CleanupGenerated();
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                return;
            }

            ScheduleRebuild();
        }

        public void ConfigureMaterials(Material turfMat, Material grassMat)
        {
            turfMaterial = turfMat;
            grassMaterial = grassMat;
            Rebuild();
        }

        [ContextMenu("Rebuild Center Meadow")]
        public void Rebuild()
        {
            CleanupGenerated();
            if (!isActiveAndEnabled)
            {
                return;
            }

            ResolveDefaultMaterials();
            List<Rect> exclusionRects = CollectBoardExclusionRects();

            generatedRoot = new GameObject(GeneratedRootName)
            {
                hideFlags = HideFlags.DontSave
            };
            generatedRoot.transform.SetParent(transform, false);
            generatedRoot.transform.position = Vector3.zero;
            generatedRoot.transform.rotation = Quaternion.identity;
            generatedRoot.transform.localScale = Vector3.one;

            BuildTurfGround(generatedRoot.transform, exclusionRects);
            BuildGrassQuadrants(generatedRoot.transform, exclusionRects);
        }

        private void ResolveDefaultMaterials()
        {
            if (turfMaterial == null)
            {
                turfMaterial = Resources.Load<Material>("GalleryStage/Meadow/MAT_EndfieldMeadowTurf");
            }

            if (grassMaterial == null)
            {
                grassMaterial = Resources.Load<Material>("GalleryStage/Meadow/MAT_EndfieldMeadowGrass");
            }
        }

        private List<Rect> CollectBoardExclusionRects()
        {
            List<Rect> rects = new List<Rect>(64);
            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardTileView[] tiles = searchRoot.GetComponentsInChildren<BoardTileView>(true);

            // BoardOuterBorder extends borderWidth (~0.75) beyond tile footprint (~2.8125 / 2 = 1.41)
            float halfExtent = BoardMapBuilder.TileFootprint * 0.5f + pedestalClearanceMargin;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null)
                {
                    continue;
                }

                Vector3 p = tiles[i].transform.position;
                rects.Add(new Rect(
                    p.x - halfExtent,
                    p.z - halfExtent,
                    halfExtent * 2f,
                    halfExtent * 2f));
            }

            // Center disc pillar footprint (radius ~3.8 + margin)
            float centerHalf = 3.85f + pedestalClearanceMargin;
            rects.Add(new Rect(
                meadowCenterXZ.x - centerHalf,
                meadowCenterXZ.z - centerHalf,
                centerHalf * 2f,
                centerHalf * 2f));

            return rects;
        }

        private float EvaluateTerrainY(float wx, float wz)
        {
            float dx = wx - meadowCenterXZ.x;
            float dz = wz - meadowCenterXZ.z;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            float rNorm = Mathf.Clamp01(r / Mathf.Max(pitRadius, 1f));

            // Organic rolling alpine meadow mounds
            float n1 = Mathf.Sin(wx * 0.21f + 0.6f) * Mathf.Cos(wz * 0.19f - 0.4f);
            float n2 = Mathf.Sin((wx + wz) * 0.34f + 1.3f) * 0.45f;
            float n3 = Mathf.Cos((wx - wz) * 0.48f - 0.9f) * 0.22f;
            float mound = (n1 * 0.58f + n2 * 0.28f + n3 * 0.14f) * moundAmplitude;

            // Gentle upward bank near the circular inner wall so the meadow hugs the architecture naturally
            float bank = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1.0f, rNorm)) * rimLift;
            return baseElevationY + mound + bank;
        }

        private Vector3 EvaluateTerrainNormal(float wx, float wz, out Vector4 tangent)
        {
            const float eps = 0.18f;
            float hL = EvaluateTerrainY(wx - eps, wz);
            float hR = EvaluateTerrainY(wx + eps, wz);
            float hD = EvaluateTerrainY(wx, wz - eps);
            float hU = EvaluateTerrainY(wx, wz + eps);

            float dhdx = (hR - hL) / (2f * eps);
            float dhdz = (hU - hD) / (2f * eps);

            Vector3 n = new Vector3(-dhdx, 1f, -dhdz).normalized;
            Vector3 t = new Vector3(1f, dhdx, 0f).normalized;
            // +V is +Z; cross(N=(0,1,0), T=(1,0,0)) = (0,0,-1), so w = -1 yields B = +Z
            tangent = new Vector4(t.x, t.y, t.z, -1f);
            return n;
        }

        private float ComputeDistanceOutsideExclusions(float wx, float wz, List<Rect> exclusions)
        {
            float minDist = float.MaxValue;
            for (int i = 0; i < exclusions.Count; i++)
            {
                Rect r = exclusions[i];
                float dx = Mathf.Max(r.xMin - wx, 0f, wx - r.xMax);
                float dz = Mathf.Max(r.yMin - wz, 0f, wz - r.yMax);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < minDist)
                {
                    minDist = d;
                    if (minDist <= 0f)
                    {
                        return 0f;
                    }
                }
            }

            return minDist;
        }

        private void BuildTurfGround(Transform parent, List<Rect> exclusions)
        {
            int rings = Mathf.Max(8, turfRadialRings);
            int segs = Mathf.Max(24, turfAngularSegments);
            int vertCount = 1 + rings * (segs + 1);

            Vector3[] verts = new Vector3[vertCount];
            Vector3[] normals = new Vector3[vertCount];
            Vector4[] tangents = new Vector4[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            List<int> tris = new List<int>(rings * segs * 6);

            // Center vertex
            float cx = meadowCenterXZ.x;
            float cz = meadowCenterXZ.z;
            verts[0] = new Vector3(cx, EvaluateTerrainY(cx, cz), cz);
            normals[0] = EvaluateTerrainNormal(cx, cz, out tangents[0]);
            uvs[0] = new Vector2(cx * turfUvScale, cz * turfUvScale);
            colors[0] = new Color(0.5f, 1f, 1f, 1f);

            int idx = 1;
            for (int rIdx = 1; rIdx <= rings; rIdx++)
            {
                float rFrac = (float)rIdx / rings;
                float radius = rFrac * pitRadius;
                for (int s = 0; s <= segs; s++)
                {
                    float ang = (float)s / segs * Mathf.PI * 2f;
                    float wx = cx + Mathf.Cos(ang) * radius;
                    float wz = cz + Mathf.Sin(ang) * radius;
                    float wy = EvaluateTerrainY(wx, wz);

                    verts[idx] = new Vector3(wx, wy, wz);
                    normals[idx] = EvaluateTerrainNormal(wx, wz, out tangents[idx]);
                    uvs[idx] = new Vector2(wx * turfUvScale, wz * turfUvScale);

                    float distToPedestal = ComputeDistanceOutsideExclusions(wx, wz, exclusions);
                    float pedestalAO = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(distToPedestal / 2.2f));
                    colors[idx] = new Color(pedestalAO, 1f, 1f, 1f);
                    idx++;
                }
            }

            // Inner cap triangles (ring 1)
            int ringStride = segs + 1;
            for (int s = 0; s < segs; s++)
            {
                int v1 = 1 + s;
                int v2 = 1 + s + 1;
                tris.Add(0);
                tris.Add(v2);
                tris.Add(v1);
            }

            // Outer concentric rings
            for (int rIdx = 1; rIdx < rings; rIdx++)
            {
                int rowA = 1 + (rIdx - 1) * ringStride;
                int rowB = 1 + rIdx * ringStride;
                for (int s = 0; s < segs; s++)
                {
                    int a0 = rowA + s;
                    int a1 = rowA + s + 1;
                    int b0 = rowB + s;
                    int b1 = rowB + s + 1;

                    tris.Add(a0);
                    tris.Add(a1);
                    tris.Add(b1);

                    tris.Add(a0);
                    tris.Add(b1);
                    tris.Add(b0);
                }
            }

            Mesh turfMesh = new Mesh
            {
                name = "EndfieldMeadowTurf_Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.DontSave
            };
            turfMesh.vertices = verts;
            turfMesh.normals = normals;
            turfMesh.tangents = tangents;
            turfMesh.uv = uvs;
            turfMesh.colors = colors;
            turfMesh.SetTriangles(tris, 0);
            turfMesh.RecalculateBounds();
            ownedMeshes.Add(turfMesh);

            CreateMeshObject(
                parent,
                "MeadowTurfGround",
                turfMesh,
                turfMaterial,
                ShadowCastingMode.Off,
                true);
        }

        private sealed class GrassMeshBuilder
        {
            public readonly List<Vector3> Verts = new List<Vector3>(32768);
            public readonly List<Vector3> Normals = new List<Vector3>(32768);
            public readonly List<Vector2> Uvs = new List<Vector2>(32768);
            public readonly List<Color> Colors = new List<Color>(32768);
            public readonly List<int> Tris = new List<int>(65536);

            public void AddCurvedBlade(
                Vector3 rootPos,
                float yawRad,
                float height,
                float baseWidth,
                float leanDist,
                Color bladeData)
            {
                int baseIndex = Verts.Count;
                float cosY = Mathf.Cos(yawRad);
                float sinY = Mathf.Sin(yawRad);

                // Right vector across blade width, Forward vector along outward arch direction
                Vector3 right = new Vector3(cosY, 0f, sinY);
                Vector3 forward = new Vector3(-sinY, 0f, cosY);

                // 3-segment curved blade: 4 height rows (7 verts: 2 + 2 + 2 + 1 pointed tip)
                float[] tRows = { 0f, 0.34f, 0.70f, 1.0f };
                float[] wRows = { 0.50f, 0.42f, 0.24f, 0.0f };

                for (int r = 0; r < 3; r++)
                {
                    float t = tRows[r];
                    float halfW = baseWidth * wRows[r];
                    float bend = t * t * leanDist;
                    float y = height * (t - 0.10f * t * t * t);

                    Vector3 center = rootPos + forward * bend + Vector3.up * y;
                    // Tangent along blade spine -> normal faces slightly up and back for crisp sunlight catching
                    Vector3 spineDir = (forward * (2f * t * leanDist) + Vector3.up * height).normalized;
                    Vector3 baseNormal = Vector3.Cross(right, spineDir).normalized;

                    // Subtle V-crease normal tilt left/right so 3D blade catches directional highlights
                    Vector3 nL = (baseNormal - right * 0.28f).normalized;
                    Vector3 nR = (baseNormal + right * 0.28f).normalized;

                    Verts.Add(center - right * halfW);
                    Normals.Add(nL);
                    Uvs.Add(new Vector2(-1f, t));
                    Colors.Add(bladeData);

                    Verts.Add(center + right * halfW);
                    Normals.Add(nR);
                    Uvs.Add(new Vector2(1f, t));
                    Colors.Add(bladeData);
                }

                // Pointed tip vertex
                Vector3 tipPos = rootPos + forward * leanDist + Vector3.up * (height * 0.90f);
                Vector3 tipNormal = (Vector3.up * 0.75f - forward * 0.65f).normalized;
                Verts.Add(tipPos);
                Normals.Add(tipNormal);
                Uvs.Add(new Vector2(0f, 1f));
                Colors.Add(bladeData);

                // Segment 0 quad (0,1 -> 2,3)
                Tris.Add(baseIndex + 0); Tris.Add(baseIndex + 2); Tris.Add(baseIndex + 1);
                Tris.Add(baseIndex + 1); Tris.Add(baseIndex + 2); Tris.Add(baseIndex + 3);

                // Segment 1 quad (2,3 -> 4,5)
                Tris.Add(baseIndex + 2); Tris.Add(baseIndex + 4); Tris.Add(baseIndex + 3);
                Tris.Add(baseIndex + 3); Tris.Add(baseIndex + 4); Tris.Add(baseIndex + 5);

                // Segment 2 pointed tip triangle (4,5 -> 6)
                Tris.Add(baseIndex + 4); Tris.Add(baseIndex + 6); Tris.Add(baseIndex + 5);
            }

            public Mesh BuildMesh(string meshName)
            {
                Mesh mesh = new Mesh
                {
                    name = meshName,
                    indexFormat = IndexFormat.UInt32,
                    hideFlags = HideFlags.DontSave
                };
                mesh.SetVertices(Verts);
                mesh.SetNormals(Normals);
                mesh.SetUVs(0, Uvs);
                mesh.SetColors(Colors);
                mesh.SetTriangles(Tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private void BuildGrassQuadrants(Transform parent, List<Rect> exclusions)
        {
            GrassMeshBuilder[] quads =
            {
                new GrassMeshBuilder(),
                new GrassMeshBuilder(),
                new GrassMeshBuilder(),
                new GrassMeshBuilder()
            };

            System.Random rng = new System.Random(randomSeed);
            float maxGrassR = Mathf.Max(2f, pitRadius - 0.35f);
            float cx = meadowCenterXZ.x;
            float cz = meadowCenterXZ.z;

            // Group blades into lush organic tufts (4..6 blades per tuft) so the meadow has natural rhythm
            int bladesPlaced = 0;
            int maxAttempts = targetBladeCount * 4;
            int attempts = 0;

            while (bladesPlaced < targetBladeCount && attempts < maxAttempts)
            {
                attempts++;
                // Uniform disk sampling
                float u = (float)rng.NextDouble();
                float v = (float)rng.NextDouble();
                float r = Mathf.Sqrt(u) * maxGrassR;
                float theta = v * Mathf.PI * 2f;

                float tx = cx + Mathf.Cos(theta) * r;
                float tz = cz + Mathf.Sin(theta) * r;

                float distOutside = ComputeDistanceOutsideExclusions(tx, tz, exclusions);
                if (distOutside <= 0.05f)
                {
                    continue;
                }

                // Slightly denser/taller framing tufts hugging the inner ring wall and board pedestal skirt
                bool nearEdge = distOutside < 1.8f || (maxGrassR - r) < 2.2f;
                int tuftBlades = rng.Next(4, nearEdge ? 7 : 6);
                float tuftDryVar = (float)rng.NextDouble();
                float tuftPhase = (float)rng.NextDouble();
                float edgeHeightBoost = nearEdge ? 1.18f : 1.0f;

                int qIdx = (tx >= cx ? 1 : 0) + (tz >= cz ? 2 : 0);
                GrassMeshBuilder builder = quads[qIdx];

                float wallDist = Mathf.Max(0f, pitRadius - r);
                float rootAO = Mathf.Lerp(0.68f, 1.0f, Mathf.Clamp01(Mathf.Min(wallDist, distOutside) / 2.2f));

                for (int b = 0; b < tuftBlades && bladesPlaced < targetBladeCount; b++)
                {
                    float offsetAng = ((float)b / tuftBlades) * Mathf.PI * 2f + ((float)rng.NextDouble() - 0.5f) * 0.7f;
                    float offsetDist = (float)rng.NextDouble() * 0.24f;
                    float bx = tx + Mathf.Cos(offsetAng) * offsetDist;
                    float bz = tz + Mathf.Sin(offsetAng) * offsetDist;

                    if (ComputeDistanceOutsideExclusions(bx, bz, exclusions) <= 0.02f)
                    {
                        continue;
                    }

                    float bDx = bx - cx;
                    float bDz = bz - cz;
                    if (bDx * bDx + bDz * bDz > maxGrassR * maxGrassR)
                    {
                        continue;
                    }

                    float by = EvaluateTerrainY(bx, bz) - 0.04f;
                    float height = Mathf.Lerp(minBladeHeight, maxBladeHeight, (float)rng.NextDouble()) * edgeHeightBoost;
                    float width = Mathf.Lerp(minBladeWidth, maxBladeWidth, (float)rng.NextDouble());
                    float lean = height * Mathf.Lerp(0.32f, 0.68f, (float)rng.NextDouble());

                    // Blades in a tuft fan gracefully outward from the tuft center
                    float bladeYaw = offsetAng + ((float)rng.NextDouble() - 0.5f) * 0.55f;
                    float dryVal = Mathf.Clamp01(tuftDryVar * 0.75f + (float)rng.NextDouble() * 0.25f);
                    float phase = Mathf.Repeat(tuftPhase + (float)rng.NextDouble() * 0.14f, 1f);

                    builder.AddCurvedBlade(
                        new Vector3(bx, by, bz),
                        bladeYaw,
                        height,
                        width,
                        lean,
                        new Color(dryVal, phase, rootAO, 1f));
                    bladesPlaced++;
                }
            }

            ShadowCastingMode shadowMode = grassCastShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            for (int q = 0; q < quads.Length; q++)
            {
                if (quads[q].Verts.Count == 0)
                {
                    continue;
                }

                Mesh grassMesh = quads[q].BuildMesh($"EndfieldMeadowGrass_Q{q}_Mesh");
                ownedMeshes.Add(grassMesh);
                CreateMeshObject(
                    parent,
                    $"MeadowGrass_Q{q}",
                    grassMesh,
                    grassMaterial,
                    shadowMode,
                    true);
            }
        }

        private static void CreateMeshObject(
            Transform parent,
            string name,
            Mesh mesh,
            Material material,
            ShadowCastingMode castShadows,
            bool receiveShadows)
        {
            GameObject go = new GameObject(name)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = castShadows;
            mr.receiveShadows = receiveShadows;
        }

        private void CleanupGenerated()
        {
            if (generatedRoot != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(generatedRoot);
                }
                else
                {
                    DestroyImmediate(generatedRoot);
                }

                generatedRoot = null;
            }

            Transform stale = transform.Find(GeneratedRootName);
            if (stale != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(stale.gameObject);
                }
                else
                {
                    DestroyImmediate(stale.gameObject);
                }
            }

            for (int i = 0; i < ownedMeshes.Count; i++)
            {
                if (ownedMeshes[i] == null) continue;
                if (Application.isPlaying)
                {
                    Destroy(ownedMeshes[i]);
                }
                else
                {
                    DestroyImmediate(ownedMeshes[i]);
                }
            }

            ownedMeshes.Clear();
        }

        private void ScheduleRebuild()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= DelayedRebuild;
            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

#if UNITY_EDITOR
        private void DelayedRebuild()
        {
            if (this == null || Application.isPlaying)
            {
                return;
            }

            Rebuild();
        }
#endif
    }
}
