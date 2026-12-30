using System.Collections.Generic;
using ProjectArtOfAll.Core.Board;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Rebuilds a solid white annular ring around the Map2 centre disc,
    /// with optional carved semicircular archways on the inner wall behind each Home tile.
    /// Inner diameter, outer diameter and height are editable in the Inspector.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BoardCenterRing : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterRing";
        public const string MaterialResourcePath = "BoardCenterRing";
        private const string MeshName = "BoardCenterRing_Generated";
        private const string ArchwaysRootName = "_GeneratedHomeArchways";
        private const int MinimumSegments = 12;

        [Header("Dimensions")]
        [SerializeField, Min(0.01f)] private float innerDiameter = 6.5f;
        [SerializeField, Min(0.02f)] private float outerDiameter = 8.9f;
        [SerializeField, Min(0.01f)] private float ringHeight = 0.24f;
        [SerializeField, Min(0f)] private float topBevel = 0f;
        [SerializeField, Range(MinimumSegments, 512)]
        private int segments = 192;

        [Header("Home Archways (Inner Wall)")]
        [SerializeField] private bool enableHomeArchways = true;
        [SerializeField] private bool enableArchwayFrame = false;
        [SerializeField, Range(1.4f, 7.0f)] private float archwayWidth = 3.6f;
        [SerializeField, Range(0.8f, 4.5f)] private float archwayJambHeight = 2.25f;
        [SerializeField, Range(0.6f, 3.2f)] private float archwayArchRise = 1.80f;
        [SerializeField, Range(0.8f, 6.0f)] private float archwayDepth = 3.4f;
        [SerializeField, Range(0.06f, 0.6f)] private float archwayFrameWidth = 0.24f;
        [SerializeField, Range(0.02f, 0.3f)] private float archwayFrameDepth = 0.09f;
        [SerializeField, Range(8, 48)] private int archwayCurveSegments = 24;
        [SerializeField] private float fallbackArchwayFloorWorldY = -4.17f;

        [Header("Material")]
        [SerializeField] private Material ringMaterial;

        private Mesh generatedMesh;
        private GameObject archwaysRoot;
        private Mesh archInteriorMesh;
        private Mesh archFrameMesh;
        private Material archInteriorMaterial;
        private float lastSyncedFloorWorldY = float.NaN;

        public float InnerDiameter => innerDiameter;
        public float OuterDiameter => outerDiameter;
        public float Height => ringHeight;
        public float TopBevel => topBevel;
        public Material RingMaterial => ringMaterial;

        public bool EnableHomeArchways
        {
            get => enableHomeArchways;
            set => enableHomeArchways = value;
        }

        public float ArchwayWidth
        {
            get => archwayWidth;
            set => archwayWidth = Mathf.Clamp(value, 1.4f, 7.0f);
        }

        public float ArchwayTotalHeight
        {
            get => archwayJambHeight + archwayArchRise;
            set
            {
                float total = Mathf.Clamp(value, 1.8f, 5.2f);
                float rise = Mathf.Clamp(archwayWidth * 0.5f, 0.6f, total * 0.55f);
                archwayArchRise = rise;
                archwayJambHeight = Mathf.Max(0.6f, total - rise);
            }
        }

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            CleanupArchways();
        }

        private void OnDestroy()
        {
            CleanupArchways();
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

        public void SyncArchwayFloorY(float floorWorldY)
        {
            if (!enableHomeArchways || !isActiveAndEnabled)
            {
                return;
            }

            if (!float.IsNaN(lastSyncedFloorWorldY) && Mathf.Abs(lastSyncedFloorWorldY - floorWorldY) < 0.002f)
            {
                return;
            }

            fallbackArchwayFloorWorldY = floorWorldY;
            Rebuild();
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                return;
            }

            ScheduleRebuild();
        }

        public void Configure(
            float newInnerDiameter,
            float newOuterDiameter,
            float newHeight,
            Material material = null)
        {
            innerDiameter = Mathf.Max(0.01f, newInnerDiameter);
            outerDiameter = Mathf.Max(
                innerDiameter + 0.02f,
                newOuterDiameter);
            ringHeight = Mathf.Max(0.01f, newHeight);
            if (material != null)
            {
                ringMaterial = material;
            }

            Rebuild();
        }

        [ContextMenu("Rebuild Ring")]
        public void Rebuild()
        {
            MeshFilter meshFilter = GetComponent<MeshFilter>();
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            if (meshFilter == null || meshRenderer == null)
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

            if (ringMaterial == null)
            {
                ringMaterial = Resources.Load<Material>(MaterialResourcePath);
            }

            if (ringMaterial != null)
            {
                meshRenderer.sharedMaterial = ringMaterial;
            }

            List<float> archAngles = CollectHomeArchAngles();
            float floorLocalY = ResolveArchwayFloorLocalY(out float floorWorldY);
            lastSyncedFloorWorldY = floorWorldY;

            BuildMesh(generatedMesh, archAngles, floorLocalY);
            meshFilter.sharedMesh = generatedMesh;
            RebuildHomeArchways(archAngles, floorLocalY);

            if (Application.isPlaying)
            {
                gameObject.SetActive(true);
                meshRenderer.enabled = true;
                meshRenderer.forceRenderingOff = false;
                meshRenderer.allowOcclusionWhenDynamic = true;
            }

            meshRenderer.receiveShadows = true;
            Collider collider = GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(collider);
                }
                else
                {
                    DestroyImmediate(collider);
                }
            }

        }

        [ContextMenu("Bake Current Transform Size")]
        public void BakeCurrentTransformSize()
        {
            Vector3 worldScale = transform.lossyScale;
            float horizontalScale = Mathf.Max(
                Mathf.Abs(worldScale.x),
                Mathf.Abs(worldScale.z));
            innerDiameter *= horizontalScale;
            outerDiameter *= horizontalScale;
            ringHeight *= Mathf.Abs(worldScale.y);
            transform.localScale = Vector3.one;
            Rebuild();
        }

        private bool ShouldCarveArchways(List<float> archAngles, float innerRadius, float outerRadius, float halfHeight, float bevel, float floorLocalY)
        {
            if (!enableHomeArchways || archAngles == null || archAngles.Count == 0)
            {
                return false;
            }

            if (innerRadius < 4f || (outerRadius - innerRadius) < 1.0f || ringHeight < 3.0f)
            {
                return false;
            }

            float innerWallTopY = halfHeight - bevel;
            return floorLocalY > -halfHeight + 0.2f && floorLocalY < innerWallTopY - 1.5f;
        }

        private List<float> CollectHomeArchAngles()
        {
            List<float> angles = new List<float>(4);
            if (!enableHomeArchways)
            {
                return angles;
            }

            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardTileView[] tiles = searchRoot.GetComponentsInChildren<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView tile = tiles[i];
                if (tile == null || tile.TileType != TileType.Home)
                {
                    continue;
                }

                Vector3 localPos = transform.InverseTransformPoint(tile.transform.position);
                if (localPos.x * localPos.x + localPos.z * localPos.z < 1f)
                {
                    continue;
                }

                float ang = Mathf.Atan2(localPos.z, localPos.x);
                if (ang < 0f)
                {
                    ang += Mathf.PI * 2f;
                }

                bool duplicate = false;
                for (int j = 0; j < angles.Count; j++)
                {
                    float diff = Mathf.Abs(Mathf.DeltaAngle(angles[j] * Mathf.Rad2Deg, ang * Mathf.Rad2Deg));
                    if (diff < 6f)
                    {
                        duplicate = true;
                        break;
                    }
                }

                if (!duplicate)
                {
                    angles.Add(ang);
                }
            }

            angles.Sort();
            return angles;
        }

        private float ResolveArchwayFloorLocalY(out float floorWorldY)
        {
            floorWorldY = fallbackArchwayFloorWorldY;
            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardCenterMeadow meadow = searchRoot.GetComponentInChildren<BoardCenterMeadow>(false);
            if (meadow != null && meadow.isActiveAndEnabled)
            {
                floorWorldY = meadow.ArchwayFloorWorldY;
            }

            Vector3 refWorld = new Vector3(transform.position.x, floorWorldY, transform.position.z);
            return transform.InverseTransformPoint(refWorld).y;
        }

        private void ComputeClampedArchMetrics(
            float innerRadius,
            float halfHeight,
            float bevel,
            float floorLocalY,
            out float halfW,
            out float springY,
            out float archRise,
            out float halfAng)
        {
            float innerWallTopY = halfHeight - bevel;
            float maxHeight = Mathf.Max(1.0f, innerWallTopY - floorLocalY - 0.35f);
            halfW = Mathf.Clamp(archwayWidth * 0.5f, 0.5f, innerRadius * 0.25f);
            archRise = Mathf.Clamp(archwayArchRise, 0.35f, maxHeight * 0.6f);
            float jamb = Mathf.Clamp(archwayJambHeight, 0.3f, Mathf.Max(0.3f, maxHeight - archRise));
            springY = floorLocalY + jamb;
            halfAng = Mathf.Asin(Mathf.Clamp(halfW / innerRadius, 0.01f, 0.45f));
        }

        private void BuildMesh(Mesh mesh, List<float> archAngles, float floorLocalY)
        {
            float innerRadius = Mathf.Max(0.005f, innerDiameter * 0.5f);
            float outerRadius = Mathf.Max(
                innerRadius + 0.01f,
                outerDiameter * 0.5f);
            int count = Mathf.Max(MinimumSegments, segments);
            float halfHeight = Mathf.Max(0.005f, ringHeight * 0.5f);
            float radialWidth = outerRadius - innerRadius;
            float b = Mathf.Clamp(
                topBevel,
                0f,
                Mathf.Min(radialWidth * 0.35f, ringHeight * 0.4f));

            bool carveArches = ShouldCarveArchways(archAngles, innerRadius, outerRadius, halfHeight, b, floorLocalY);

            var profile = new List<(float r0, float y0, float r1, float y1, Vector2 n, bool isInnerWall)>(6);
            if (b > 0.001f)
            {
                Vector2 nInBevel = new Vector2(-1f, 1f).normalized;
                Vector2 nOutBevel = new Vector2(1f, 1f).normalized;
                profile.Add((innerRadius + b, halfHeight, outerRadius - b, halfHeight, new Vector2(0f, 1f), false));
                profile.Add((outerRadius - b, halfHeight, outerRadius, halfHeight - b, nOutBevel, false));
                profile.Add((outerRadius, halfHeight - b, outerRadius, -halfHeight, new Vector2(1f, 0f), false));
                profile.Add((outerRadius, -halfHeight, innerRadius, -halfHeight, new Vector2(0f, -1f), false));
                profile.Add((innerRadius, -halfHeight, innerRadius, halfHeight - b, new Vector2(-1f, 0f), true));
                profile.Add((innerRadius, halfHeight - b, innerRadius + b, halfHeight, nInBevel, false));
            }
            else
            {
                profile.Add((innerRadius, halfHeight, outerRadius, halfHeight, new Vector2(0f, 1f), false));
                profile.Add((outerRadius, halfHeight, outerRadius, -halfHeight, new Vector2(1f, 0f), false));
                profile.Add((outerRadius, -halfHeight, innerRadius, -halfHeight, new Vector2(0f, -1f), false));
                profile.Add((innerRadius, -halfHeight, innerRadius, halfHeight, new Vector2(-1f, 0f), true));
            }

            List<Vector3> vertices = new List<Vector3>(profile.Count * (count + 1) * 2 + 1024);
            List<Vector3> normals = new List<Vector3>(vertices.Capacity);
            List<Vector2> uvs = new List<Vector2>(vertices.Capacity);
            List<int> triangles = new List<int>(profile.Count * count * 6 + 2048);

            for (int s = 0; s < profile.Count; s++)
            {
                var seg = profile[s];
                if (seg.isInnerWall && carveArches)
                {
                    AppendInnerWallWithArchCutouts(
                        vertices,
                        normals,
                        uvs,
                        triangles,
                        innerRadius,
                        seg.y0,
                        seg.y1,
                        count,
                        archAngles,
                        floorLocalY,
                        halfHeight,
                        b);
                    continue;
                }

                int baseV = vertices.Count;
                for (int i = 0; i <= count; i++)
                {
                    float u = (float)i / count;
                    float ang = Mathf.PI * 2f * u;
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);

                    Vector3 normal = new Vector3(cos * seg.n.x, seg.n.y, sin * seg.n.x).normalized;
                    vertices.Add(new Vector3(cos * seg.r0, seg.y0, sin * seg.r0));
                    vertices.Add(new Vector3(cos * seg.r1, seg.y1, sin * seg.r1));
                    normals.Add(normal);
                    normals.Add(normal);
                    uvs.Add(new Vector2(u, 0f));
                    uvs.Add(new Vector2(u, 1f));
                }

                for (int i = 0; i < count; i++)
                {
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;

                    triangles.Add(v0);
                    triangles.Add(v2);
                    triangles.Add(v3);
                    triangles.Add(v0);
                    triangles.Add(v3);
                    triangles.Add(v1);
                }
            }

            mesh.Clear();
            mesh.indexFormat = vertices.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        private void AppendInnerWallWithArchCutouts(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            float innerRadius,
            float wallBotY,
            float wallTopY,
            int ringSegs,
            List<float> archAngles,
            float floorLocalY,
            float halfHeight,
            float bevel)
        {
            ComputeClampedArchMetrics(
                innerRadius,
                halfHeight,
                bevel,
                floorLocalY,
                out float halfW,
                out float springY,
                out float archRise,
                out float halfAng);

            const float twoPi = Mathf.PI * 2f;
            float baseStep = twoPi / ringSegs;
            int curveSegs = Mathf.Max(8, archwayCurveSegments);

            // Walk around [0, 2PI] cleanly: solid wall spans between arches, carved spandrel + subfloor inside arches
            // Assumes arches don't wrap across 0/2PI (Home tiles are at 45/135/225/315 deg); handle wrap safely via offset
            float startOrigin = archAngles[0] - halfAng - 0.05f;

            void AddWallQuad(float ang0, float yBot0, float yTop0, float ang1, float yBot1, float yTop1)
            {
                if (Mathf.Abs(ang1 - ang0) < 1e-6f) return;
                if ((yTop0 - yBot0) < 1e-4f && (yTop1 - yBot1) < 1e-4f) return;

                float cos0 = Mathf.Cos(ang0);
                float sin0 = Mathf.Sin(ang0);
                float cos1 = Mathf.Cos(ang1);
                float sin1 = Mathf.Sin(ang1);

                Vector3 n0 = new Vector3(-cos0, 0f, -sin0);
                Vector3 n1 = new Vector3(-cos1, 0f, -sin1);

                int baseV = vertices.Count;
                float u0 = Mathf.Repeat(ang0 / twoPi, 1f);
                float u1 = Mathf.Repeat(ang1 / twoPi, 1f);

                vertices.Add(new Vector3(cos0 * innerRadius, yBot0, sin0 * innerRadius));
                vertices.Add(new Vector3(cos0 * innerRadius, yTop0, sin0 * innerRadius));
                vertices.Add(new Vector3(cos1 * innerRadius, yBot1, sin1 * innerRadius));
                vertices.Add(new Vector3(cos1 * innerRadius, yTop1, sin1 * innerRadius));

                normals.Add(n0);
                normals.Add(n0);
                normals.Add(n1);
                normals.Add(n1);

                uvs.Add(new Vector2(u0, 0f));
                uvs.Add(new Vector2(u0, 1f));
                uvs.Add(new Vector2(u1, 0f));
                uvs.Add(new Vector2(u1, 1f));

                triangles.Add(baseV + 0);
                triangles.Add(baseV + 2);
                triangles.Add(baseV + 3);
                triangles.Add(baseV + 0);
                triangles.Add(baseV + 3);
                triangles.Add(baseV + 1);
            }

            void AddSolidSpan(float aStart, float aEnd)
            {
                float span = aEnd - aStart;
                if (span <= 1e-5f) return;
                int steps = Mathf.Max(1, Mathf.CeilToInt(span / baseStep));
                for (int i = 0; i < steps; i++)
                {
                    float a0 = aStart + span * ((float)i / steps);
                    float a1 = aStart + span * ((float)(i + 1) / steps);
                    AddWallQuad(a0, wallBotY, wallTopY, a1, wallBotY, wallTopY);
                }
            }

            float cursor = startOrigin;
            for (int a = 0; a < archAngles.Count; a++)
            {
                float centerAng = archAngles[a];
                while (centerAng - halfAng < cursor - 1e-5f)
                {
                    centerAng += twoPi;
                }

                float archStart = centerAng - halfAng;
                AddSolidSpan(cursor, archStart);

                // Subdivide the semicircular arch opening with cosine spacing for crisp curve fidelity
                float prevAng = archStart;
                float prevArchY = springY;
                for (int k = 1; k <= curveSegs; k++)
                {
                    float phi = Mathf.PI * k / curveSegs;
                    float u = -Mathf.Cos(phi); // -1 .. +1
                    float delta = Mathf.Asin(Mathf.Clamp((u * halfW) / innerRadius, -0.45f, 0.45f));
                    float currAng = centerAng + delta;
                    float currArchY = springY + archRise * Mathf.Sin(phi);

                    // Upper spandrel above the arch curve
                    AddWallQuad(prevAng, prevArchY, wallTopY, currAng, currArchY, wallTopY);
                    // Lower sub-floor strip below the doorway sill
                    AddWallQuad(prevAng, wallBotY, floorLocalY, currAng, wallBotY, floorLocalY);

                    prevAng = currAng;
                    prevArchY = currArchY;
                }

                cursor = centerAng + halfAng;
            }

            AddSolidSpan(cursor, startOrigin + twoPi);
        }

        private void RebuildHomeArchways(List<float> archAngles, float floorLocalY)
        {
            CleanupArchways();
            if (!isActiveAndEnabled)
            {
                return;
            }

            float innerRadius = Mathf.Max(0.005f, innerDiameter * 0.5f);
            float outerRadius = Mathf.Max(innerRadius + 0.01f, outerDiameter * 0.5f);
            float halfHeight = Mathf.Max(0.005f, ringHeight * 0.5f);
            float radialWidth = outerRadius - innerRadius;
            float b = Mathf.Clamp(topBevel, 0f, Mathf.Min(radialWidth * 0.35f, ringHeight * 0.4f));

            if (!ShouldCarveArchways(archAngles, innerRadius, outerRadius, halfHeight, b, floorLocalY))
            {
                return;
            }

            ComputeClampedArchMetrics(
                innerRadius,
                halfHeight,
                b,
                floorLocalY,
                out float halfW,
                out float springY,
                out float archRise,
                out _);

            float safeDepth = Mathf.Clamp(archwayDepth, 0.6f, Mathf.Max(0.6f, radialWidth - 0.6f));
            int curveSegs = Mathf.Max(8, archwayCurveSegments);

            archwaysRoot = new GameObject(ArchwaysRootName)
            {
                hideFlags = HideFlags.DontSave
            };
            archwaysRoot.transform.SetParent(transform, false);
            archwaysRoot.transform.localPosition = Vector3.zero;
            archwaysRoot.transform.localRotation = Quaternion.identity;
            archwaysRoot.transform.localScale = Vector3.one;

            archInteriorMesh = BuildArchInteriorMesh(archAngles, innerRadius, floorLocalY, halfW, springY, archRise, safeDepth, curveSegs);
            archInteriorMaterial = CreateArchInteriorMaterial(innerRadius, outerRadius);
            CreateArchChild("HomeArchways_InteriorShadow", archInteriorMesh, archInteriorMaterial, ShadowCastingMode.Off, true);

            if (enableArchwayFrame)
            {
                archFrameMesh = BuildArchFrameMesh(archAngles, innerRadius, floorLocalY, halfW, springY, archRise, curveSegs);
                CreateArchChild("HomeArchways_StoneFrame", archFrameMesh, ringMaterial, ShadowCastingMode.On, true);
            }
        }

        private Mesh BuildArchInteriorMesh(
            List<float> archAngles,
            float innerRadius,
            float floorY,
            float halfW,
            float springY,
            float archRise,
            float depth,
            int curveSegs)
        {
            List<Vector3> verts = new List<Vector3>(2048);
            List<Vector3> norms = new List<Vector3>(2048);
            List<Vector2> uvs = new List<Vector2>(2048);
            List<int> tris = new List<int>(4096);

            // Build open-arch perimeter points:
            // left jamb UP -> arch ceiling L to R -> right jamb DOWN -> circularly subdivided floor R to L
            // Subdividing the floor matches the exact circular rim (r = innerRadius) of the baseboard so zero z-fighting occurs
            List<(float t, float y, bool isFloor)> loopPts = new List<(float, float, bool)>(curveSegs * 2 + 4);
            loopPts.Add((-halfW, floorY, false));
            for (int k = 0; k <= curveSegs; k++)
            {
                float phi = Mathf.PI * k / curveSegs;
                float u = -Mathf.Cos(phi);
                loopPts.Add((u * halfW, springY + archRise * Mathf.Sin(phi), false));
            }
            loopPts.Add((halfW, floorY, true));
            for (int k = 1; k < curveSegs; k++)
            {
                float frac = (float)k / curveSegs;
                float tFloor = Mathf.Lerp(halfW, -halfW, frac);
                loopPts.Add((tFloor, floorY, true));
            }

            float[] depthSteps = { 0f, 0.08f, 0.20f, 0.36f, 0.58f, 0.82f, 1.0f };
            float backRadial = innerRadius + depth;

            for (int a = 0; a < archAngles.Count; a++)
            {
                float ang = archAngles[a];
                Vector3 rDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 tDir = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));

                Vector3 EvalPoint(float tCoord, float yCoord, float dFrac)
                {
                    float rimRadial = Mathf.Sqrt(Mathf.Max(0.01f, innerRadius * innerRadius - tCoord * tCoord));
                    float rad = Mathf.Lerp(rimRadial, backRadial, dFrac);
                    return rDir * rad + tDir * tCoord + Vector3.up * yCoord;
                }

                // Extrude every perimeter segment along depthSteps
                for (int seg = 0; seg < loopPts.Count; seg++)
                {
                    var pA = loopPts[seg];
                    var pB = loopPts[(seg + 1) % loopPts.Count];
                    bool isFloor = pA.isFloor;

                    // Inward normal for segment pA -> pB: (+rDir) x (pB - pA)
                    Vector3 segVec = tDir * (pB.t - pA.t) + Vector3.up * (pB.y - pA.y);
                    Vector3 inwardN = Vector3.Cross(rDir, segVec).normalized;

                    for (int d = 0; d < depthSteps.Length - 1; d++)
                    {
                        float d0 = depthSteps[d];
                        float d1 = depthSteps[d + 1];

                        int baseV = verts.Count;
                        verts.Add(EvalPoint(pA.t, pA.y, d0)); // v0
                        verts.Add(EvalPoint(pB.t, pB.y, d0)); // v1
                        verts.Add(EvalPoint(pA.t, pA.y, d1)); // v2
                        verts.Add(EvalPoint(pB.t, pB.y, d1)); // v3

                        norms.Add(inwardN);
                        norms.Add(inwardN);
                        norms.Add(inwardN);
                        norms.Add(inwardN);

                        float floorFlag = isFloor ? 1f : 0f;
                        uvs.Add(new Vector2(d0, floorFlag));
                        uvs.Add(new Vector2(d0, floorFlag));
                        uvs.Add(new Vector2(d1, floorFlag));
                        uvs.Add(new Vector2(d1, floorFlag));

                        // Verified winding: (v0, v2, v3) and (v0, v3, v1) -> front normal = (+rDir) x (pB - pA)
                        tris.Add(baseV + 0);
                        tris.Add(baseV + 2);
                        tris.Add(baseV + 3);
                        tris.Add(baseV + 0);
                        tris.Add(baseV + 3);
                        tris.Add(baseV + 1);
                    }
                }

                // Pitch-black sealed back wall facing courtyard (-rDir)
                int backCenterIdx = verts.Count;
                float midY = floorY + (springY - floorY + archRise) * 0.45f;
                verts.Add(rDir * backRadial + Vector3.up * midY);
                norms.Add(-rDir);
                uvs.Add(new Vector2(1f, 0f));

                int backRingStart = verts.Count;
                for (int p = 0; p < loopPts.Count; p++)
                {
                    var pt = loopPts[p];
                    verts.Add(rDir * backRadial + tDir * pt.t + Vector3.up * pt.y);
                    norms.Add(-rDir);
                    uvs.Add(new Vector2(1f, 0f));
                }

                for (int p = 0; p < loopPts.Count; p++)
                {
                    int next = (p + 1) % loopPts.Count;
                    // Verified winding: (center, next, curr) faces -rDir toward the courtyard
                    tris.Add(backCenterIdx);
                    tris.Add(backRingStart + next);
                    tris.Add(backRingStart + p);
                }
            }

            Mesh mesh = new Mesh
            {
                name = "HomeArchways_Interior_Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.DontSave
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildArchFrameMesh(
            List<float> archAngles,
            float innerRadius,
            float floorY,
            float halfW,
            float springY,
            float archRise,
            int curveSegs)
        {
            List<Vector3> verts = new List<Vector3>(2048);
            List<Vector3> norms = new List<Vector3>(2048);
            List<Vector2> uvs = new List<Vector2>(2048);
            List<int> tris = new List<int>(4096);

            float fw = Mathf.Max(0.05f, archwayFrameWidth);
            float fd = Mathf.Max(0.02f, archwayFrameDepth);

            // Build open arch profile from left base -> up left jamb -> around semicircle -> down right jamb -> right base
            List<(float tIn, float yIn, float tOut, float yOut, Vector2 outDir)> framePts =
                new List<(float, float, float, float, Vector2)>(curveSegs + 4);

            framePts.Add((-halfW, floorY, -halfW - fw, floorY, new Vector2(-1f, 0f)));
            for (int k = 0; k <= curveSegs; k++)
            {
                float phi = Mathf.PI * k / curveSegs;
                float u = -Mathf.Cos(phi);
                float s = Mathf.Sin(phi);
                Vector2 nOut = new Vector2(u, s).normalized;
                float tIn = u * halfW;
                float yIn = springY + archRise * s;
                framePts.Add((tIn, yIn, tIn + nOut.x * fw, yIn + nOut.y * fw, nOut));
            }
            framePts.Add((halfW, floorY, halfW + fw, floorY, new Vector2(1f, 0f)));

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int baseV = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(Vector2.zero); uvs.Add(Vector2.right); uvs.Add(Vector2.one); uvs.Add(Vector2.up);
                tris.Add(baseV + 0); tris.Add(baseV + 1); tris.Add(baseV + 2);
                tris.Add(baseV + 0); tris.Add(baseV + 2); tris.Add(baseV + 3);
            }

            for (int a = 0; a < archAngles.Count; a++)
            {
                float ang = archAngles[a];
                Vector3 rDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 tDir = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));

                Vector3 CylPt(float tCoord, float yCoord, float radialOffset)
                {
                    float rimR = Mathf.Sqrt(Mathf.Max(0.01f, innerRadius * innerRadius - tCoord * tCoord));
                    return rDir * (rimR + radialOffset) + tDir * tCoord + Vector3.up * yCoord;
                }

                for (int i = 0; i < framePts.Count - 1; i++)
                {
                    var p0 = framePts[i];
                    var p1 = framePts[i + 1];

                    Vector3 inFront0 = CylPt(p0.tIn, p0.yIn, -fd);
                    Vector3 inFront1 = CylPt(p1.tIn, p1.yIn, -fd);
                    Vector3 outFront0 = CylPt(p0.tOut, p0.yOut, -fd);
                    Vector3 outFront1 = CylPt(p1.tOut, p1.yOut, -fd);

                    Vector3 inBack0 = CylPt(p0.tIn, p0.yIn, 0.01f);
                    Vector3 inBack1 = CylPt(p1.tIn, p1.yIn, 0.01f);
                    Vector3 outBack0 = CylPt(p0.tOut, p0.yOut, 0.05f);
                    Vector3 outBack1 = CylPt(p1.tOut, p1.yOut, 0.05f);

                    // 1. Front face of frame (facing courtyard -rDir)
                    // Check: (inFront1 - inFront0) along arch (+Y on left), (outFront0 - inFront0) = -T (-Z on left)
                    // (-Z) x (+Y) = +X; so (+Y) x (-Z) = -X = -rDir -> (inFront0, inFront1, outFront1, outFront0)
                    AddQuad(inFront0, inFront1, outFront1, outFront0, -rDir);

                    // 2. Outer edge of frame (facing outward along outDir)
                    Vector2 avgOut = (p0.outDir + p1.outDir).normalized;
                    Vector3 outN = (tDir * avgOut.x + Vector3.up * avgOut.y).normalized;
                    // On left jamb: outFront1 - outFront0 = +Y, outBack0 - outFront0 = +X -> (+Y) x (+X) = -Z = outN
                    AddQuad(outFront0, outFront1, outBack1, outBack0, outN);

                    // 3. Inner reveal lip of frame (facing inward toward doorway center: -outN)
                    // On left jamb: (+X) x (+Y) = +Z = -outN -> (inFront0, inBack0, inBack1, inFront1)
                    AddQuad(inFront0, inBack0, inBack1, inFront1, -outN);
                }
            }

            Mesh mesh = new Mesh
            {
                name = "HomeArchways_Frame_Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.DontSave
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private Material CreateArchInteriorMaterial(float innerRadius, float outerRadius)
        {
            // Clone BoardCenterRing's exact GalleryStageSurface material so entrance floor & walls match
            // the baseboard and ring inner wall 1:1, then smoothly fade into neutral black with depth (uv.x)
            Material sourceMat = ringMaterial != null
                ? ringMaterial
                : Resources.Load<Material>("GalleryStage/MAT_GalleryInnerRing");

            if (sourceMat != null && sourceMat.HasProperty("_EnableArchDepthFade"))
            {
                Material mat = new Material(sourceMat)
                {
                    name = "MAT_HomeArchwayShadow_Runtime",
                    hideFlags = HideFlags.DontSave
                };
                mat.SetVector("_RingCenter", new Vector4(transform.position.x, transform.position.z, 0f, 0f));
                mat.SetFloat("_InnerRadius", innerRadius);
                mat.SetFloat("_OuterRadius", outerRadius);
                mat.SetFloat("_EnableDial", 0f);
                mat.SetFloat("_EdgeTrimStrength", 0f);
                mat.SetFloat("_EnableCourtyardGrid", 0f);
                mat.SetFloat("_ContactAOStrength", 0f);
                mat.SetFloat("_WallGrooveStrength", 0f);
                mat.SetFloat("_EnableArchDepthFade", 1f);
                mat.SetFloat("_ArchFadeStart", 0.0f);
                mat.SetFloat("_ArchFadeEnd", 0.52f);
                mat.SetColor("_ArchDeepColor", new Color(0.012f, 0.012f, 0.014f, 1f));
                return mat;
            }

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material fallback = new Material(unlit)
            {
                name = "MAT_HomeArchwayShadow_Fallback",
                hideFlags = HideFlags.DontSave
            };
            fallback.SetColor("_BaseColor", new Color(0.012f, 0.012f, 0.014f, 1f));
            fallback.color = new Color(0.012f, 0.012f, 0.014f, 1f);
            return fallback;
        }

        private void CreateArchChild(
            string childName,
            Mesh mesh,
            Material material,
            ShadowCastingMode shadowCasting,
            bool receiveShadows)
        {
            if (archwaysRoot == null || mesh == null) return;

            GameObject go = new GameObject(childName)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(archwaysRoot.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = shadowCasting;
            mr.receiveShadows = receiveShadows;
        }

        private void CleanupArchways()
        {
            if (archwaysRoot != null)
            {
                if (Application.isPlaying) Destroy(archwaysRoot);
                else DestroyImmediate(archwaysRoot);
                archwaysRoot = null;
            }

            Transform stale = transform.Find(ArchwaysRootName);
            if (stale != null)
            {
                if (Application.isPlaying) Destroy(stale.gameObject);
                else DestroyImmediate(stale.gameObject);
            }

            if (archInteriorMesh != null)
            {
                if (Application.isPlaying) Destroy(archInteriorMesh);
                else DestroyImmediate(archInteriorMesh);
                archInteriorMesh = null;
            }

            if (archFrameMesh != null)
            {
                if (Application.isPlaying) Destroy(archFrameMesh);
                else DestroyImmediate(archFrameMesh);
                archFrameMesh = null;
            }

            if (archInteriorMaterial != null)
            {
                if (Application.isPlaying) Destroy(archInteriorMaterial);
                else DestroyImmediate(archInteriorMaterial);
                archInteriorMaterial = null;
            }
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
