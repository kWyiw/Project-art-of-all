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
        [SerializeField, Range(0.10f, 2.0f)] private float minBladeHeight = 0.56f;
        [SerializeField, Range(0.20f, 2.5f)] private float maxBladeHeight = 1.22f;
        [SerializeField, Range(0.05f, 0.35f)] private float minBladeWidth = 0.13f;
        [SerializeField, Range(0.08f, 0.45f)] private float maxBladeWidth = 0.23f;
        [SerializeField, Range(0.04f, 1.5f)] private float pedestalClearanceMargin = 0.92f;
        [SerializeField] private bool grassCastShadows = false;
        [SerializeField] private int randomSeed = 202604;

        [Header("Wall Anti-Clip & Edge Blending")]
        [SerializeField, Range(0.02f, 0.5f)] private float wallClearance = 0.07f;
        [SerializeField, Range(0.04f, 0.8f)] private float rootWallMargin = 0.16f;
        [SerializeField, Range(0.35f, 3.0f)] private float wallTaperWidth = 1.75f;
        [SerializeField, Range(0.20f, 1.0f)] private float edgeMinHeightScale = 0.34f;

        [Header("Seam Contact Ambient Occlusion")]
        [SerializeField, Range(0f, 1f)] private float seamAOStrength = 0.28f;
        [SerializeField, Range(0.4f, 4.5f)] private float wallContactAOHeight = 1.25f;

        [Header("Inner Ring White Baseboard")]
        [SerializeField] private bool enableRingBaseboard = true;
        [SerializeField, Range(0.20f, 4.5f)] private float baseboardWidth = 2.15f;
        [SerializeField, Range(0.015f, 0.6f)] private float baseboardHeightAboveRim = 0.06f;
        [SerializeField, Range(0f, 0.06f)] private float baseboardBevel = 0.018f;
        [SerializeField] private Color baseboardColor = new Color(0.935f, 0.938f, 0.942f, 1f);
        [SerializeField] private Material baseboardMaterial;

        [Header("Materials")]
        [SerializeField] private Material turfMaterial;
        [SerializeField] private Material grassMaterial;

        private static readonly int StageCenterXZId = Shader.PropertyToID("_StageCenterXZ");
        private static readonly int PitRadiusId = Shader.PropertyToID("_PitRadius");
        private static readonly int CenterDiscRadiusId = Shader.PropertyToID("_CenterDiscRadius");
        private static readonly int WallWindClearanceId = Shader.PropertyToID("_WallWindClearance");
        private static readonly int WallAOStrengthId = Shader.PropertyToID("_WallAOStrength");
        private static readonly int WallCreviceStrengthId = Shader.PropertyToID("_WallCreviceStrength");
        private static readonly int MeadowContactEnabledId = Shader.PropertyToID("_MeadowContactEnabled");
        private static readonly int MeadowContactParamsId = Shader.PropertyToID("_MeadowContactParams");
        private static readonly int MeadowContactCenterXZId = Shader.PropertyToID("_MeadowContactCenterXZ");

        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private GameObject generatedRoot;

        private sealed class MeadowObstacles
        {
            public Vector2 RingCenterXZ;
            public float RingWallRadius;      // Physical BoardCenterRing inner wall radius (e.g. 25.0)
            public float RingInnerRadius;     // Effective grass inner boundary (inset by baseboardWidth when enabled)
            public float TurfOuterRadius;
            public int RingSegments;
            public bool HasCenterDisc;
            public Vector2 DiscCenterXZ;
            public float DiscRadius;
            public float PedestalRootClearance;
            public readonly List<Rect> PedestalWallRects = new List<Rect>(64);

            public float ComputePedestalAndDiscDistance(float wx, float wz)
            {
                float minDist = float.MaxValue;
                if (HasCenterDisc)
                {
                    float ddx = wx - DiscCenterXZ.x;
                    float ddz = wz - DiscCenterXZ.y;
                    minDist = Mathf.Sqrt(ddx * ddx + ddz * ddz) - DiscRadius;
                }

                for (int i = 0; i < PedestalWallRects.Count; i++)
                {
                    float d = SignedDistanceOutsideRect(wx, wz, PedestalWallRects[i], out _);
                    if (d < minDist)
                    {
                        minDist = d;
                    }
                }

                return minDist;
            }

            public float EvaluateNearestWall(float wx, float wz, out Vector2 awayDir, out bool isPedestal)
            {
                // 1. Outer circular ring wall (interior safe region)
                float rdx = wx - RingCenterXZ.x;
                float rdz = wz - RingCenterXZ.y;
                float r = Mathf.Sqrt(rdx * rdx + rdz * rdz);
                float dRing = RingInnerRadius - r;
                Vector2 awayRing = r > 1e-4f ? new Vector2(-rdx / r, -rdz / r) : Vector2.up;

                float minDist = dRing;
                Vector2 primaryAway = awayRing;
                isPedestal = false;

                // 2. Center circular disc pillar (exterior safe region)
                float dDisc = float.MaxValue;
                Vector2 awayDisc = Vector2.right;
                if (HasCenterDisc)
                {
                    float ddx = wx - DiscCenterXZ.x;
                    float ddz = wz - DiscCenterXZ.y;
                    float rd = Mathf.Sqrt(ddx * ddx + ddz * ddz);
                    dDisc = rd - DiscRadius;
                    awayDisc = rd > 1e-4f ? new Vector2(ddx / rd, ddz / rd) : Vector2.right;
                    if (dDisc < minDist)
                    {
                        minDist = dDisc;
                        primaryAway = awayDisc;
                    }
                }

                // 3. Chessboard outer border physical walls
                for (int i = 0; i < PedestalWallRects.Count; i++)
                {
                    float dRect = SignedDistanceOutsideRect(wx, wz, PedestalWallRects[i], out Vector2 awayRect);
                    if (dRect < minDist)
                    {
                        minDist = dRect;
                        primaryAway = awayRect;
                        isPedestal = true;
                    }
                }

                // Blend orthogonal/nearby walls in tight concave corners so blades fan along the safe bisector
                const float cornerBlendMargin = 0.16f;
                Vector2 blended = primaryAway;
                float threshold = minDist + cornerBlendMargin;

                if (dRing <= threshold && dRing != minDist)
                {
                    blended += awayRing * (1f - (dRing - minDist) / cornerBlendMargin);
                }

                if (HasCenterDisc && dDisc <= threshold && dDisc != minDist)
                {
                    blended += awayDisc * (1f - (dDisc - minDist) / cornerBlendMargin);
                }

                for (int i = 0; i < PedestalWallRects.Count; i++)
                {
                    float dRect = SignedDistanceOutsideRect(wx, wz, PedestalWallRects[i], out Vector2 awayRect);
                    if (dRect <= threshold && Vector2.Dot(awayRect, primaryAway) < 0.85f)
                    {
                        blended += awayRect * (1f - Mathf.Max(0f, dRect - minDist) / cornerBlendMargin);
                    }
                }

                awayDir = blended.sqrMagnitude > 1e-5f ? blended.normalized : primaryAway;
                return minDist;
            }

            public bool IsSafeXZ(float wx, float wz, float minClearance)
            {
                float rdx = wx - RingCenterXZ.x;
                float rdz = wz - RingCenterXZ.y;
                float maxR = Mathf.Max(0.5f, RingInnerRadius - minClearance);
                if (rdx * rdx + rdz * rdz > maxR * maxR)
                {
                    return false;
                }

                if (HasCenterDisc)
                {
                    float ddx = wx - DiscCenterXZ.x;
                    float ddz = wz - DiscCenterXZ.y;
                    float minR = DiscRadius + minClearance;
                    if (ddx * ddx + ddz * ddz < minR * minR)
                    {
                        return false;
                    }
                }

                for (int i = 0; i < PedestalWallRects.Count; i++)
                {
                    Rect r = PedestalWallRects[i];
                    if (wx > r.xMin - minClearance && wx < r.xMax + minClearance &&
                        wz > r.yMin - minClearance && wz < r.yMax + minClearance)
                    {
                        return false;
                    }
                }

                return true;
            }

            public Vector3 ClampVertexXZ(Vector3 vertex, Vector3 safeRootPos, float minClearance)
            {
                if (IsSafeXZ(vertex.x, vertex.z, minClearance))
                {
                    return vertex;
                }

                // Binary search along safeRootPos -> vertex so concave corners and overlapping rects never oscillate
                float lo = 0f;
                float hi = 1f;
                for (int iter = 0; iter < 7; iter++)
                {
                    float mid = (lo + hi) * 0.5f;
                    float mx = Mathf.Lerp(safeRootPos.x, vertex.x, mid);
                    float mz = Mathf.Lerp(safeRootPos.z, vertex.z, mid);
                    if (IsSafeXZ(mx, mz, minClearance))
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                vertex.x = Mathf.Lerp(safeRootPos.x, vertex.x, lo);
                vertex.z = Mathf.Lerp(safeRootPos.z, vertex.z, lo);
                return vertex;
            }

            private static float SignedDistanceOutsideRect(float wx, float wz, Rect r, out Vector2 awayDir)
            {
                float cx = Mathf.Clamp(wx, r.xMin, r.xMax);
                float cz = Mathf.Clamp(wz, r.yMin, r.yMax);
                float dx = wx - cx;
                float dz = wz - cz;
                float distSq = dx * dx + dz * dz;
                if (distSq > 1e-8f)
                {
                    float d = Mathf.Sqrt(distSq);
                    awayDir = new Vector2(dx / d, dz / d);
                    return d;
                }

                float toLeft = wx - r.xMin;
                float toRight = r.xMax - wx;
                float toBottom = wz - r.yMin;
                float toTop = r.yMax - wz;

                float minPen = toLeft;
                awayDir = Vector2.left;
                if (toRight < minPen) { minPen = toRight; awayDir = Vector2.right; }
                if (toBottom < minPen) { minPen = toBottom; awayDir = Vector2.down; }
                if (toTop < minPen) { minPen = toTop; awayDir = Vector2.up; }
                return -minPen;
            }
        }

        public int TargetBladeCount
        {
            get => targetBladeCount;
            set => targetBladeCount = Mathf.Clamp(value, 1000, 28000);
        }

        public float MinBladeHeight
        {
            get => minBladeHeight;
            set => minBladeHeight = Mathf.Clamp(value, 0.12f, 2.0f);
        }

        public float MaxBladeHeight
        {
            get => maxBladeHeight;
            set => maxBladeHeight = Mathf.Clamp(value, 0.22f, 2.5f);
        }

        public float BaseElevationY
        {
            get => baseElevationY;
            set => baseElevationY = value;
        }

        public float MoundAmplitude
        {
            get => moundAmplitude;
            set => moundAmplitude = Mathf.Clamp(value, 0f, 1.2f);
        }

        public float RimLift
        {
            get => rimLift;
            set => rimLift = Mathf.Clamp(value, 0f, 1.2f);
        }

        public float SeamAOStrength
        {
            get => seamAOStrength;
            set => seamAOStrength = Mathf.Clamp01(value);
        }

        public bool EnableRingBaseboard
        {
            get => enableRingBaseboard;
            set => enableRingBaseboard = value;
        }

        public float BaseboardWidth
        {
            get => baseboardWidth;
            set => baseboardWidth = Mathf.Clamp(value, 0.20f, 4.5f);
        }

        public float BaseboardHeightAboveRim
        {
            get => baseboardHeightAboveRim;
            set => baseboardHeightAboveRim = Mathf.Clamp(value, 0.015f, 0.6f);
        }

        /// <summary>
        /// 切换为「深坑草坪石阶」预设：保持原深坑草地基准高度（Y = -4.55）不动，
        /// 适配收紧后的 0.26m 白色包边与 4 个 1×1 内庭草井，让浓密草叶直抵包边外侧 8cm。
        /// </summary>
        public void ApplySteppingStoneLawnPreset()
        {
            baseElevationY = -4.55f;
            moundAmplitude = 0.14f;
            rimLift = 0.24f;
            targetBladeCount = 22000;
            minBladeHeight = 0.26f;
            maxBladeHeight = 0.56f;
            minBladeWidth = 0.11f;
            maxBladeWidth = 0.19f;
            pedestalClearanceMargin = 0.34f;
            wallClearance = 0.04f;
            rootWallMargin = 0.08f;
            wallTaperWidth = 0.75f;
            edgeMinHeightScale = 0.45f;
            seamAOStrength = 0.36f;
            wallContactAOHeight = 0.65f;
            enableRingBaseboard = true;
            Rebuild();
        }

        /// <summary>
        /// 恢复深坑草地默认参数（用于切回方案 A / B / 原版高台柱体风格）。
        /// </summary>
        public void ApplyDeepPitMeadowPreset()
        {
            baseElevationY = -4.55f;
            moundAmplitude = 0.38f;
            rimLift = 0.32f;
            targetBladeCount = 14000;
            minBladeHeight = 0.56f;
            maxBladeHeight = 1.22f;
            minBladeWidth = 0.13f;
            maxBladeWidth = 0.23f;
            pedestalClearanceMargin = 0.92f;
            wallClearance = 0.07f;
            rootWallMargin = 0.16f;
            wallTaperWidth = 1.75f;
            edgeMinHeightScale = 0.34f;
            seamAOStrength = 0.28f;
            wallContactAOHeight = 1.25f;
            enableRingBaseboard = true;
            Rebuild();
        }

        public float ArchwayFloorWorldY =>
            baseElevationY + rimLift + (enableRingBaseboard ? baseboardHeightAboveRim : 0f);

        public Material TurfMaterial => turfMaterial;
        public Material GrassMaterial => grassMaterial;

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            ClearWallContactAOGlobals();
            CleanupGenerated();
        }

        private void OnDestroy()
        {
            ClearWallContactAOGlobals();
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
            MeadowObstacles obstacles = CollectObstacles();

            generatedRoot = new GameObject(GeneratedRootName)
            {
                hideFlags = HideFlags.DontSave
            };
            generatedRoot.transform.SetParent(transform, false);
            generatedRoot.transform.position = Vector3.zero;
            generatedRoot.transform.rotation = Quaternion.identity;
            generatedRoot.transform.localScale = Vector3.one;

            BuildTurfGround(generatedRoot.transform, obstacles);
            BuildGrassQuadrants(generatedRoot.transform, obstacles);
            if (enableRingBaseboard)
            {
                BuildRingBaseboard(generatedRoot.transform, obstacles);
            }

            ApplyWallContactAOGlobals(obstacles);

            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardCenterRing centerRing = searchRoot.GetComponentInChildren<BoardCenterRing>(false);
            if (centerRing != null)
            {
                centerRing.SyncArchwayFloorY(ArchwayFloorWorldY);
            }
        }

        private void ApplyWallContactAOGlobals(MeadowObstacles obstacles)
        {
            Shader.SetGlobalFloat(MeadowContactEnabledId, seamAOStrength > 0.001f ? 1f : 0f);
            // Reference the actual stone apron surface when baseboard is active so wall AO fades softly upward from the stone floor
            float contactBaseY = enableRingBaseboard
                ? baseElevationY + baseboardHeightAboveRim
                : baseElevationY;
            Shader.SetGlobalVector(
                MeadowContactParamsId,
                new Vector4(contactBaseY, moundAmplitude, rimLift, obstacles.RingWallRadius));
            Shader.SetGlobalVector(
                MeadowContactCenterXZId,
                new Vector4(obstacles.RingCenterXZ.x, obstacles.RingCenterXZ.y, seamAOStrength, wallContactAOHeight));
        }

        private static void ClearWallContactAOGlobals()
        {
            Shader.SetGlobalFloat(MeadowContactEnabledId, 0f);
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

        private MeadowObstacles CollectObstacles()
        {
            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            float fallbackWallR = Mathf.Max(1f, pitRadius - 0.08f);
            MeadowObstacles obstacles = new MeadowObstacles
            {
                RingCenterXZ = new Vector2(meadowCenterXZ.x, meadowCenterXZ.z),
                RingWallRadius = fallbackWallR,
                RingInnerRadius = fallbackWallR,
                RingSegments = 192
            };

            // 1. Sync exact inner wall radius and center with sibling BoardCenterRing
            BoardCenterRing centerRing = searchRoot.GetComponentInChildren<BoardCenterRing>(true);
            if (centerRing != null)
            {
                Vector3 ringScale = centerRing.transform.lossyScale;
                float horizScale = Mathf.Max(Mathf.Abs(ringScale.x), Mathf.Abs(ringScale.z));
                float innerRadius = centerRing.InnerDiameter * 0.5f * Mathf.Max(0.001f, horizScale);
                if (innerRadius > 1f)
                {
                    obstacles.RingCenterXZ = new Vector2(
                        centerRing.transform.position.x,
                        centerRing.transform.position.z);
                    obstacles.RingWallRadius = innerRadius;
                }
            }

            // Inset grass boundary by the inner white baseboard width so blades never clip into the skirting trim
            float trimInset = enableRingBaseboard ? Mathf.Clamp(baseboardWidth, 0.10f, 4.8f) : 0f;
            obstacles.RingInnerRadius = Mathf.Max(2f, obstacles.RingWallRadius - trimInset);

            // Keep turf ground tucked cleanly beneath the baseboard & ring wall so zero gap ever appears
            obstacles.TurfOuterRadius = Mathf.Max(pitRadius, obstacles.RingWallRadius + 0.08f);

            // 2. Sync exact circular center pillar (BoardCenterDisc)
            Transform discTr = searchRoot.Find(BoardCenterDisc.ObjectName);
            if (discTr != null && discTr.gameObject.activeInHierarchy)
            {
                Vector3 discScale = discTr.lossyScale;
                float discRad = Mathf.Max(Mathf.Abs(discScale.x), Mathf.Abs(discScale.z)) * 0.5f;
                if (discRad > 0.25f)
                {
                    obstacles.HasCenterDisc = true;
                    obstacles.DiscCenterXZ = new Vector2(discTr.position.x, discTr.position.z);
                    obstacles.DiscRadius = discRad;
                }
            }
            else
            {
                obstacles.HasCenterDisc = true;
                obstacles.DiscCenterXZ = obstacles.RingCenterXZ;
                obstacles.DiscRadius = 3.25f;
            }

            // 3. Sync exact physical outer border walls (BoardOuterBorder + actual BoardTileView footprint)
            float physicalBorderWidth = 0f;
            BoardOuterBorder outerBorder = searchRoot.GetComponentInChildren<BoardOuterBorder>(true);
            if (outerBorder != null && outerBorder.gameObject.activeInHierarchy)
            {
                physicalBorderWidth = Mathf.Max(0f, outerBorder.BorderWidth);
            }

            // PedestalWallRects already include physicalBorderWidth; keep root clearance tightly
            // anchored to rootWallMargin when a compact border preset is active, while preserving
            // legacy margin subtraction when pedestalClearanceMargin exceeds physicalBorderWidth.
            float marginBeyondBorder = physicalBorderWidth > 0.001f
                ? Mathf.Max(0f, pedestalClearanceMargin - physicalBorderWidth)
                : pedestalClearanceMargin;
            obstacles.PedestalRootClearance = Mathf.Max(rootWallMargin, marginBeyondBorder);

            BoardTileView[] tiles = searchRoot.GetComponentsInChildren<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null)
                {
                    continue;
                }

                Vector3 p = tiles[i].transform.position;
                Vector3 lossy = tiles[i].transform.lossyScale;
                float halfX = Mathf.Max(0.25f, Mathf.Abs(lossy.x) * 0.5f) + physicalBorderWidth;
                float halfZ = Mathf.Max(0.25f, Mathf.Abs(lossy.z) * 0.5f) + physicalBorderWidth;
                obstacles.PedestalWallRects.Add(new Rect(
                    p.x - halfX,
                    p.z - halfZ,
                    halfX * 2f,
                    halfZ * 2f));
            }

            return obstacles;
        }

        private float EvaluateTerrainY(float wx, float wz, Vector2 centerXZ, float innerWallRadius)
        {
            float dx = wx - centerXZ.x;
            float dz = wz - centerXZ.y;
            float r = Mathf.Sqrt(dx * dx + dz * dz);
            float rNorm = Mathf.Clamp01(r / Mathf.Max(innerWallRadius, 1f));

            // Organic rolling alpine meadow mounds, leveled smoothly as terrain reaches the stone patio apron
            // so an ultra-flat low-profile threshold slab sits cleanly without mounds poking through
            float rimFlatMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.96f, rNorm)) * 0.96f;
            float n1 = Mathf.Sin(wx * 0.21f + 0.6f) * Mathf.Cos(wz * 0.19f - 0.4f);
            float n2 = Mathf.Sin((wx + wz) * 0.34f + 1.3f) * 0.45f;
            float n3 = Mathf.Cos((wx - wz) * 0.48f - 0.9f) * 0.22f;
            float mound = (n1 * 0.58f + n2 * 0.28f + n3 * 0.14f) * moundAmplitude * rimFlatMask;

            // Gentle upward bank near the circular inner wall so the meadow hugs the architecture naturally
            float bank = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1.0f, rNorm)) * rimLift;
            return baseElevationY + mound + bank;
        }

        private Vector3 EvaluateTerrainNormal(float wx, float wz, Vector2 centerXZ, float innerWallRadius, out Vector4 tangent)
        {
            const float eps = 0.18f;
            float hL = EvaluateTerrainY(wx - eps, wz, centerXZ, innerWallRadius);
            float hR = EvaluateTerrainY(wx + eps, wz, centerXZ, innerWallRadius);
            float hD = EvaluateTerrainY(wx, wz - eps, centerXZ, innerWallRadius);
            float hU = EvaluateTerrainY(wx, wz + eps, centerXZ, innerWallRadius);

            float dhdx = (hR - hL) / (2f * eps);
            float dhdz = (hU - hD) / (2f * eps);

            Vector3 n = new Vector3(-dhdx, 1f, -dhdz).normalized;
            Vector3 t = new Vector3(1f, dhdx, 0f).normalized;
            // +V is +Z; cross(N=(0,1,0), T=(1,0,0)) = (0,0,-1), so w = -1 yields B = +Z
            tangent = new Vector4(t.x, t.y, t.z, -1f);
            return n;
        }

        private void BuildTurfGround(Transform parent, MeadowObstacles obstacles)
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
            float cx = obstacles.RingCenterXZ.x;
            float cz = obstacles.RingCenterXZ.y;
            float innerWallRadius = obstacles.RingInnerRadius;
            float outerRadius = obstacles.TurfOuterRadius;

            verts[0] = new Vector3(cx, EvaluateTerrainY(cx, cz, obstacles.RingCenterXZ, innerWallRadius), cz);
            normals[0] = EvaluateTerrainNormal(cx, cz, obstacles.RingCenterXZ, innerWallRadius, out tangents[0]);
            uvs[0] = new Vector2(cx * turfUvScale, cz * turfUvScale);
            colors[0] = new Color(0.5f, 1f, 1f, 1f);

            int idx = 1;
            for (int rIdx = 1; rIdx <= rings; rIdx++)
            {
                float rFrac = (float)rIdx / rings;
                float radius = rFrac * outerRadius;
                for (int s = 0; s <= segs; s++)
                {
                    float ang = (float)s / segs * Mathf.PI * 2f;
                    float wx = cx + Mathf.Cos(ang) * radius;
                    float wz = cz + Mathf.Sin(ang) * radius;
                    float wy = EvaluateTerrainY(wx, wz, obstacles.RingCenterXZ, innerWallRadius);

                    verts[idx] = new Vector3(wx, wy, wz);
                    normals[idx] = EvaluateTerrainNormal(wx, wz, obstacles.RingCenterXZ, innerWallRadius, out tangents[idx]);
                    uvs[idx] = new Vector2(wx * turfUvScale, wz * turfUvScale);

                    float distToPedestal = Mathf.Max(0f, obstacles.ComputePedestalAndDiscDistance(wx, wz));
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

            MaterialPropertyBlock turfProps = new MaterialPropertyBlock();
            turfProps.SetVector(StageCenterXZId, new Vector4(cx, cz, 0f, 0f));
            turfProps.SetFloat(PitRadiusId, innerWallRadius);
            // Low-profile flat stone apron casts only a very subtle soft edge shade on the turf
            float turfBroadStrength = enableRingBaseboard
                ? Mathf.Clamp01(seamAOStrength * 0.42f)
                : Mathf.Clamp01(seamAOStrength * 0.72f);
            float turfCreviceStrength = enableRingBaseboard
                ? Mathf.Clamp01(seamAOStrength * 0.36f)
                : Mathf.Clamp01(seamAOStrength * 0.65f);
            turfProps.SetFloat(WallAOStrengthId, turfBroadStrength);
            turfProps.SetFloat(WallCreviceStrengthId, turfCreviceStrength);

            CreateMeshObject(
                parent,
                "MeadowTurfGround",
                turfMesh,
                turfMaterial,
                ShadowCastingMode.Off,
                true,
                turfProps);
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
                Color bladeData,
                MeadowObstacles obstacles,
                float vertexWallClearance)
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

                    Vector3 vL = obstacles.ClampVertexXZ(center - right * halfW, rootPos, vertexWallClearance);
                    Vector3 vR = obstacles.ClampVertexXZ(center + right * halfW, rootPos, vertexWallClearance);

                    Verts.Add(vL);
                    Normals.Add(nL);
                    Uvs.Add(new Vector2(-1f, t));
                    Colors.Add(bladeData);

                    Verts.Add(vR);
                    Normals.Add(nR);
                    Uvs.Add(new Vector2(1f, t));
                    Colors.Add(bladeData);
                }

                // Pointed tip vertex
                Vector3 tipPos = rootPos + forward * leanDist + Vector3.up * (height * 0.90f);
                tipPos = obstacles.ClampVertexXZ(tipPos, rootPos, vertexWallClearance);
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

        private void BuildGrassQuadrants(Transform parent, MeadowObstacles obstacles)
        {
            GrassMeshBuilder[] quads =
            {
                new GrassMeshBuilder(),
                new GrassMeshBuilder(),
                new GrassMeshBuilder(),
                new GrassMeshBuilder()
            };

            System.Random rng = new System.Random(randomSeed);
            float cx = obstacles.RingCenterXZ.x;
            float cz = obstacles.RingCenterXZ.y;
            float innerWallRadius = obstacles.RingInnerRadius;
            float safeRootMargin = Mathf.Max(rootWallMargin, wallClearance + 0.04f);
            float safePedestalMargin = Mathf.Max(obstacles.PedestalRootClearance, safeRootMargin);
            float maxGrassR = Mathf.Max(2f, innerWallRadius - safeRootMargin);
            float taperSpan = Mathf.Max(0.35f, wallTaperWidth - safeRootMargin);

            // Group blades into lush organic tufts (4..6 blades per tuft) so the meadow has natural rhythm
            int bladesPlaced = 0;
            int maxAttempts = targetBladeCount * 5;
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

                float tuftWallDist = obstacles.EvaluateNearestWall(tx, tz, out _, out bool tuftNearPedestal);
                float tuftMinMargin = tuftNearPedestal ? safePedestalMargin : safeRootMargin;
                if (tuftWallDist < tuftMinMargin)
                {
                    continue;
                }

                // Slightly denser tufts along perimeter seams so edge tapering never leaves a bald ring
                bool nearEdge = tuftWallDist < wallTaperWidth + 0.45f;
                int tuftBlades = rng.Next(4, nearEdge ? 7 : 6);
                float tuftDryVar = (float)rng.NextDouble();
                float tuftPhase = (float)rng.NextDouble();

                int qIdx = (tx >= cx ? 1 : 0) + (tz >= cz ? 2 : 0);
                GrassMeshBuilder builder = quads[qIdx];

                for (int b = 0; b < tuftBlades && bladesPlaced < targetBladeCount; b++)
                {
                    float offsetAng = ((float)b / tuftBlades) * Mathf.PI * 2f + ((float)rng.NextDouble() - 0.5f) * 0.7f;
                    float offsetDist = (float)rng.NextDouble() * 0.22f;
                    float bx = tx + Mathf.Cos(offsetAng) * offsetDist;
                    float bz = tz + Mathf.Sin(offsetAng) * offsetDist;

                    float bladeWallDist = obstacles.EvaluateNearestWall(bx, bz, out Vector2 awayDir, out bool bladeNearPedestal);
                    float minBladeMargin = bladeNearPedestal ? safePedestalMargin : safeRootMargin;
                    if (bladeWallDist < minBladeMargin)
                    {
                        continue;
                    }

                    // Smooth edge taper near ANY wall (ring, center disc, or board pedestal),
                    // with a subtle lush framing band just inside the safe margin (1.4m..3.0m from wall)
                    float edgeT = Mathf.Clamp01((bladeWallDist - minBladeMargin) / taperSpan);
                    float smoothEdgeT = Mathf.SmoothStep(0f, 1f, edgeT);
                    float framingBoost = 1f + 0.10f * Mathf.Sin(Mathf.Clamp01((bladeWallDist - wallTaperWidth * 0.75f) / 1.8f) * Mathf.PI);
                    float edgeHeightScale = Mathf.Lerp(edgeMinHeightScale, 1f, smoothEdgeT) * framingBoost;

                    float by = EvaluateTerrainY(bx, bz, obstacles.RingCenterXZ, innerWallRadius) - 0.04f;
                    float height = Mathf.Lerp(minBladeHeight, maxBladeHeight, (float)rng.NextDouble()) * edgeHeightScale;
                    float width = Mathf.Lerp(minBladeWidth, maxBladeWidth, (float)rng.NextDouble()) * Mathf.Lerp(0.82f, 1f, smoothEdgeT);

                    // Natural lean in open meadow; crisper, slightly more upright lean near vertical walls
                    float leanRatio = Mathf.Lerp(0.32f, 0.68f, (float)rng.NextDouble()) * Mathf.Lerp(0.58f, 1f, smoothEdgeT);
                    float lean = height * leanRatio;

                    // Steer blade arch direction inward/tangentially near walls so blades never poke into the wall
                    float naturalYaw = offsetAng + ((float)rng.NextDouble() - 0.5f) * 0.55f;
                    float bladeYaw = naturalYaw;
                    if (edgeT < 1f)
                    {
                        float awayYaw = Mathf.Atan2(-awayDir.x, awayDir.y);
                        float delta = Mathf.DeltaAngle(awayYaw * Mathf.Rad2Deg, naturalYaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                        float maxAllowedAngle = Mathf.Lerp(62f * Mathf.Deg2Rad, Mathf.PI, smoothEdgeT);
                        bladeYaw = awayYaw + (delta / Mathf.PI) * maxAllowedAngle;
                    }

                    // Soft wall-proximity grounding AO + per-blade wind shelter mask stored in vertex color
                    float broadAO = Mathf.Lerp(0.80f, 1.0f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bladeWallDist / 2.2f)));
                    float creviceMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((bladeWallDist - minBladeMargin) / 0.9f));
                    float creviceFactor = (!bladeNearPedestal && enableRingBaseboard) ? 0.18f : 0.32f;
                    float creviceAO = 1f - creviceMask * (seamAOStrength * creviceFactor);
                    float rootAO = Mathf.Clamp01(broadAO * creviceAO);
                    float windMask = Mathf.SmoothStep(
                        0f,
                        1f,
                        Mathf.InverseLerp(minBladeMargin + 0.06f, wallTaperWidth + 0.30f, bladeWallDist));

                    float dryVal = Mathf.Clamp01(tuftDryVar * 0.75f + (float)rng.NextDouble() * 0.25f);
                    float phase = Mathf.Repeat(tuftPhase + (float)rng.NextDouble() * 0.14f, 1f);

                    builder.AddCurvedBlade(
                        new Vector3(bx, by, bz),
                        bladeYaw,
                        height,
                        width,
                        lean,
                        new Color(dryVal, phase, rootAO, windMask),
                        obstacles,
                        wallClearance);
                    bladesPlaced++;
                }
            }

            MaterialPropertyBlock grassProps = new MaterialPropertyBlock();
            grassProps.SetVector(StageCenterXZId, new Vector4(cx, cz, 0f, 0f));
            grassProps.SetFloat(PitRadiusId, innerWallRadius);
            bool discConcentric = obstacles.HasCenterDisc &&
                Vector2.Distance(obstacles.DiscCenterXZ, obstacles.RingCenterXZ) <= 0.15f;
            grassProps.SetFloat(CenterDiscRadiusId, discConcentric ? obstacles.DiscRadius : 0f);
            grassProps.SetFloat(WallWindClearanceId, wallClearance);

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
                    true,
                    grassProps);
            }
        }

        private void BuildRingBaseboard(Transform parent, MeadowObstacles obstacles)
        {
            float innerR = obstacles.RingInnerRadius;
            // Meet BoardCenterRing's inner wall exactly at RingWallRadius so it never overlaps/z-fights the archway threshold floor
            float outerR = obstacles.RingWallRadius;
            float width = Mathf.Max(0.04f, outerR - innerR);

            float topY = baseElevationY + rimLift + baseboardHeightAboveRim;
            float bottomY = baseElevationY + rimLift - 0.32f;
            float height = Mathf.Max(0.12f, topY - bottomY);
            float b = Mathf.Clamp(baseboardBevel, 0f, Mathf.Min(width * 0.15f, baseboardHeightAboveRim * 0.45f));

            // Cross-section profile around the circular skirting trim:
            // Crisp flat white top + 45-degree inner chamfer catching sunlight + vertical inner face grounded into turf
            var profile = new List<(float r0, float y0, float r1, float y1, Vector2 n)>(5);
            if (b > 0.002f)
            {
                Vector2 nInBevel = new Vector2(-1f, 1f).normalized;
                profile.Add((innerR + b, topY, outerR, topY, new Vector2(0f, 1f)));
                profile.Add((outerR, topY, outerR, bottomY, new Vector2(1f, 0f)));
                profile.Add((outerR, bottomY, innerR, bottomY, new Vector2(0f, -1f)));
                profile.Add((innerR, bottomY, innerR, topY - b, new Vector2(-1f, 0f)));
                profile.Add((innerR, topY - b, innerR + b, topY, nInBevel));
            }
            else
            {
                profile.Add((innerR, topY, outerR, topY, new Vector2(0f, 1f)));
                profile.Add((outerR, topY, outerR, bottomY, new Vector2(1f, 0f)));
                profile.Add((outerR, bottomY, innerR, bottomY, new Vector2(0f, -1f)));
                profile.Add((innerR, bottomY, innerR, topY, new Vector2(-1f, 0f)));
            }

            int segs = Mathf.Max(48, obstacles.RingSegments);
            int stripCount = profile.Count;
            int vertsPerStrip = (segs + 1) * 2;
            Vector3[] verts = new Vector3[stripCount * vertsPerStrip];
            Vector3[] norms = new Vector3[stripCount * vertsPerStrip];
            Vector2[] uvs = new Vector2[stripCount * vertsPerStrip];
            int[] tris = new int[stripCount * segs * 6];

            float cx = obstacles.RingCenterXZ.x;
            float cz = obstacles.RingCenterXZ.y;

            int t = 0;
            for (int s = 0; s < stripCount; s++)
            {
                var seg = profile[s];
                int baseV = s * vertsPerStrip;
                for (int i = 0; i <= segs; i++)
                {
                    float u = (float)i / segs;
                    float ang = Mathf.PI * 2f * u;
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);

                    Vector3 normal = new Vector3(cos * seg.n.x, seg.n.y, sin * seg.n.x).normalized;
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;

                    verts[v0] = new Vector3(cx + cos * seg.r0, seg.y0, cz + sin * seg.r0);
                    verts[v1] = new Vector3(cx + cos * seg.r1, seg.y1, cz + sin * seg.r1);
                    norms[v0] = normal;
                    norms[v1] = normal;
                    uvs[v0] = new Vector2(u, 0f);
                    uvs[v1] = new Vector2(u, 1f);
                }

                for (int i = 0; i < segs; i++)
                {
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;

                    tris[t++] = v0;
                    tris[t++] = v2;
                    tris[t++] = v3;
                    tris[t++] = v0;
                    tris[t++] = v3;
                    tris[t++] = v1;
                }
            }

            Mesh baseboardMesh = new Mesh
            {
                name = "MeadowRingBaseboard_Mesh",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.DontSave
            };
            baseboardMesh.vertices = verts;
            baseboardMesh.normals = norms;
            baseboardMesh.uv = uvs;
            baseboardMesh.triangles = tris;
            baseboardMesh.RecalculateBounds();
            ownedMeshes.Add(baseboardMesh);

            Material mat = ResolveBaseboardMaterial(topY, obstacles);
            CreateMeshObject(
                parent,
                "MeadowRingBaseboard",
                baseboardMesh,
                mat,
                ShadowCastingMode.On,
                true);
        }

        private Material ResolveBaseboardMaterial(float topY, MeadowObstacles obstacles)
        {
            if (baseboardMaterial != null)
            {
                return baseboardMaterial;
            }

            // Clone BoardCenterRing's active material so color, roughness, reflections, and stone grain match 1:1
            // while stripping all dial engravings, trim bands, and slab grid lines
            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardCenterRing centerRing = searchRoot.GetComponentInChildren<BoardCenterRing>(true);
            Material sourceRingMat = centerRing != null ? centerRing.RingMaterial : null;
            if (sourceRingMat == null)
            {
                sourceRingMat = Resources.Load<Material>("GalleryStage/MAT_GalleryInnerRing");
            }

            if (sourceRingMat != null)
            {
                Material mat = new Material(sourceRingMat)
                {
                    name = "MAT_MeadowRingBaseboard_Runtime",
                    hideFlags = HideFlags.DontSave
                };
                mat.SetVector("_RingCenter", new Vector4(obstacles.RingCenterXZ.x, obstacles.RingCenterXZ.y, 0f, 0f));
                mat.SetFloat("_InnerRadius", obstacles.RingInnerRadius);
                mat.SetFloat("_OuterRadius", obstacles.RingWallRadius);
                mat.SetFloat("_EnableDial", 0f);
                mat.SetFloat("_EdgeTrimStrength", 0f);
                mat.SetFloat("_EnableCourtyardGrid", 0f);
                mat.SetFloat("_ContactAOStrength", 0f);
                mat.SetFloat("_WallTopY", topY);
                mat.SetFloat("_WallFadeHeight", 2.8f);
                mat.SetFloat("_WallGrooveStrength", 0f);
                ownedMaterials.Add(mat);
                return mat;
            }

            Shader galleryShader = Shader.Find("ProjectArtOfAll/GalleryStageSurface");
            if (galleryShader != null)
            {
                Material mat = new Material(galleryShader)
                {
                    name = "MAT_MeadowRingBaseboard_Runtime",
                    hideFlags = HideFlags.DontSave
                };
                mat.SetColor("_BaseColor", baseboardColor);
                mat.SetColor("_ShadowTint", new Color(0.62f, 0.67f, 0.75f, 1f));
                mat.SetFloat("_Smoothness", 0.72f);
                mat.SetFloat("_SpecStrength", 0.76f);
                mat.SetFloat("_EnvReflectionStrength", 0.62f);
                mat.SetFloat("_RimStrength", 0.12f);
                mat.SetFloat("_GrainScale", 1.7f);
                mat.SetFloat("_GrainStrength", 0.024f);
                mat.SetFloat("_GrainNormalStrength", 0.055f);
                mat.SetFloat("_FrostSparkleStrength", 0.12f);
                mat.SetVector("_RingCenter", new Vector4(obstacles.RingCenterXZ.x, obstacles.RingCenterXZ.y, 0f, 0f));
                mat.SetFloat("_InnerRadius", obstacles.RingInnerRadius);
                mat.SetFloat("_OuterRadius", obstacles.RingWallRadius);
                mat.SetFloat("_EnableDial", 0f);
                mat.SetFloat("_EdgeTrimStrength", 0f);
                mat.SetFloat("_EnableCourtyardGrid", 0f);
                mat.SetFloat("_ContactAOStrength", 0f);
                mat.SetFloat("_WallTopY", topY);
                mat.SetFloat("_WallFadeHeight", 2.8f);
                mat.SetColor("_WallBottomColor", new Color(0.44f, 0.48f, 0.55f, 1f));
                mat.SetFloat("_WallGrooveStrength", 0f);
                ownedMaterials.Add(mat);
                return mat;
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material fallback = new Material(litShader)
            {
                name = "MAT_MeadowRingBaseboard_Fallback",
                hideFlags = HideFlags.DontSave,
                color = baseboardColor
            };
            ownedMaterials.Add(fallback);
            return fallback;
        }

        private static void CreateMeshObject(
            Transform parent,
            string name,
            Mesh mesh,
            Material material,
            ShadowCastingMode castShadows,
            bool receiveShadows,
            MaterialPropertyBlock propertyBlock = null)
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
            if (propertyBlock != null)
            {
                mr.SetPropertyBlock(propertyBlock);
            }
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

            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] == null) continue;
                if (Application.isPlaying)
                {
                    Destroy(ownedMaterials[i]);
                }
                else
                {
                    DestroyImmediate(ownedMaterials[i]);
                }
            }

            ownedMaterials.Clear();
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
