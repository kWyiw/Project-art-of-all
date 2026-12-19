using System.Collections;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Board;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Precision optical lens rings on all Warp tiles plus crisp vertical light columns
    /// triggered when a player teleports between paired warp gates.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardWarpEffects : MonoBehaviour
    {
        public const string ObjectName = "BoardWarpEffects";
        private const string IdleRingName = "_WarpLensRing";
        private const string BeamObjName = "_WarpBeamFx";

        [Header("Idle Lens Ring")]
        [SerializeField] private float ringScaleRatio = 1.05f;
        [SerializeField] private float surfaceLiftWorld = 0.026f;
        [SerializeField, ColorUsage(true, true)] private Color primaryColor = new Color(0.65f, 1.35f, 2.45f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color secondaryColor = new Color(1.68f, 0.85f, 2.55f, 1f);

        [Header("Teleport Light Column")]
        [SerializeField] private float beamRadius = 1.05f;
        [SerializeField] private float beamHeight = 11.5f;
        [SerializeField, Min(0.15f)] private float beamDuration = 0.65f;
        [SerializeField, ColorUsage(true, true)] private Color beamColor = new Color(1.10f, 1.45f, 2.35f, 1f);

        private Material lensMaterial;
        private Mesh quadMesh;
        private Mesh cylinderMesh;
        private readonly List<GameObject> spawnedIdleRings = new List<GameObject>();
        private readonly List<GameObject> activeBeams = new List<GameObject>();
        private readonly List<Material> activeBeamMaterials = new List<Material>();

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int RingWidthId = Shader.PropertyToID("_RingWidth");
        private static readonly int DashCountId = Shader.PropertyToID("_DashCount");
        private static readonly int RotateSpeedId = Shader.PropertyToID("_RotateSpeed");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");

        private void OnEnable()
        {
            RebuildIdleRings();
        }

        private void OnDisable()
        {
            CleanupAll();
        }

        private void OnDestroy()
        {
            CleanupAll();
        }

        [ContextMenu("Rebuild Warp Rings")]
        public void RebuildIdleRings()
        {
            CleanupAll();
            Shader ringShader = Shader.Find("ProjectArtOfAll/GalleryRingFx");
            if (ringShader == null)
            {
                return;
            }

            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardTileView[] tiles = searchRoot.GetComponentsInChildren<BoardTileView>(true);
            if (tiles == null || tiles.Length == 0)
            {
                return;
            }

            quadMesh = BuildFlatQuadMesh("WarpLensQuad");
            lensMaterial = new Material(ringShader)
            {
                name = "MAT_WarpLensRing_Runtime",
                hideFlags = HideFlags.DontSave
            };
            lensMaterial.SetFloat(ModeId, 2f);
            lensMaterial.SetFloat(OpacityId, 0.98f);
            lensMaterial.SetFloat(InnerRadiusId, 0.395f);
            lensMaterial.SetFloat(OuterRadiusId, 0.472f);
            lensMaterial.SetFloat(RingWidthId, 0.028f);
            lensMaterial.SetFloat(DashCountId, 16f);
            lensMaterial.SetFloat(RotateSpeedId, 0.28f);
            lensMaterial.SetFloat(PulseSpeedId, 2.0f);
            lensMaterial.SetColor(ColorId, primaryColor);
            lensMaterial.SetColor(SecondaryColorId, secondaryColor);

            for (int i = 0; i < tiles.Length; i++)
            {
                BoardTileView tile = tiles[i];
                if (tile == null || tile.TileType != TileType.Warp)
                {
                    continue;
                }

                AttachIdleRingToTile(tile);
            }
        }

        public void PlayWarpBurst(BoardTileView fromTile, BoardTileView toTile)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (fromTile != null)
            {
                StartCoroutine(PlayBeamRoutine(fromTile));
            }

            if (toTile != null && toTile != fromTile)
            {
                StartCoroutine(PlayBeamRoutine(toTile));
            }
        }

        private void AttachIdleRingToTile(BoardTileView tile)
        {
            Transform existing = tile.transform.Find(IdleRingName);
            if (existing != null)
            {
                DestroySafe(existing.gameObject);
            }

            Vector3 tileScale = tile.transform.lossyScale;
            float sx = Mathf.Max(0.001f, Mathf.Abs(tileScale.x));
            float sy = Mathf.Max(0.001f, Mathf.Abs(tileScale.y));
            float sz = Mathf.Max(0.001f, Mathf.Abs(tileScale.z));
            float worldDiam = Mathf.Min(sx, sz) * ringScaleRatio;

            GameObject go = new GameObject(IdleRingName)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(tile.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.5f + surfaceLiftWorld / sy, 0f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(worldDiam / sx, 1f / sy, worldDiam / sz);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = lensMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.allowOcclusionWhenDynamic = true;

            spawnedIdleRings.Add(go);
        }

        private IEnumerator PlayBeamRoutine(BoardTileView tile)
        {
            Shader beamShader = Shader.Find("ProjectArtOfAll/GalleryBeamFx");
            if (beamShader == null || tile == null)
            {
                yield break;
            }

            if (cylinderMesh == null)
            {
                cylinderMesh = BuildOpenCylinderMesh("WarpBeamCylinder", 32);
            }

            Material mat = new Material(beamShader)
            {
                name = "MAT_WarpBeam_Runtime",
                hideFlags = HideFlags.DontSave
            };
            mat.SetColor(ColorId, beamColor);
            mat.SetFloat(OpacityId, 0f);
            activeBeamMaterials.Add(mat);

            Renderer tileRenderer = tile.GetComponent<Renderer>();
            Vector3 basePos = tileRenderer != null
                ? new Vector3(tileRenderer.bounds.center.x, tileRenderer.bounds.max.y + 0.02f, tileRenderer.bounds.center.z)
                : tile.transform.position;

            GameObject beamGo = new GameObject(BeamObjName)
            {
                hideFlags = HideFlags.DontSave
            };
            beamGo.transform.SetParent(transform, false);
            beamGo.transform.position = basePos;
            beamGo.transform.rotation = Quaternion.identity;

            MeshFilter mf = beamGo.AddComponent<MeshFilter>();
            mf.sharedMesh = cylinderMesh;

            MeshRenderer mr = beamGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            activeBeams.Add(beamGo);

            float elapsed = 0f;
            while (elapsed < beamDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / beamDuration);
                float env = Mathf.Sin(t * Mathf.PI);
                float radScale = Mathf.Lerp(beamRadius * 0.45f, beamRadius * 1.15f, env);
                float hScale = Mathf.Lerp(beamHeight * 0.4f, beamHeight, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2.2f)));

                if (beamGo != null)
                {
                    beamGo.transform.localScale = new Vector3(radScale, hScale, radScale);
                }

                if (mat != null)
                {
                    mat.SetFloat(OpacityId, env * 1.15f);
                }

                yield return null;
            }

            activeBeams.Remove(beamGo);
            activeBeamMaterials.Remove(mat);
            DestroySafe(beamGo);
            DestroySafe(mat);
        }

        private void CleanupAll()
        {
            for (int i = 0; i < spawnedIdleRings.Count; i++)
            {
                DestroySafe(spawnedIdleRings[i]);
            }
            spawnedIdleRings.Clear();

            // Clean orphaned rings if domain reload happened
            Transform searchRoot = transform.parent != null ? transform.parent : transform;
            BoardTileView[] tiles = searchRoot.GetComponentsInChildren<BoardTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null) continue;
                Transform orphan = tiles[i].transform.Find(IdleRingName);
                if (orphan != null) DestroySafe(orphan.gameObject);
            }

            for (int i = 0; i < activeBeams.Count; i++) DestroySafe(activeBeams[i]);
            activeBeams.Clear();

            for (int i = 0; i < activeBeamMaterials.Count; i++) DestroySafe(activeBeamMaterials[i]);
            activeBeamMaterials.Clear();

            DestroySafe(lensMaterial);
            DestroySafe(quadMesh);
            DestroySafe(cylinderMesh);
            lensMaterial = null;
            quadMesh = null;
            cylinderMesh = null;
        }

        private static Mesh BuildFlatQuadMesh(string meshName)
        {
            Mesh m = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
            m.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
            };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildOpenCylinderMesh(string meshName, int segs)
        {
            Vector3[] v = new Vector3[(segs + 1) * 2];
            Vector3[] n = new Vector3[(segs + 1) * 2];
            Vector2[] uv = new Vector2[(segs + 1) * 2];
            int[] t = new int[segs * 6];

            for (int i = 0; i <= segs; i++)
            {
                float u = (float)i / segs;
                float a = u * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                Vector3 norm = new Vector3(c, 0f, s);

                int vi = i * 2;
                v[vi] = new Vector3(c, 0f, s);
                v[vi + 1] = new Vector3(c, 1f, s);
                n[vi] = norm;
                n[vi + 1] = norm;
                uv[vi] = new Vector2(u, 0f);
                uv[vi + 1] = new Vector2(u, 1f);
            }

            int ti = 0;
            for (int i = 0; i < segs; i++)
            {
                int v0 = i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;
                t[ti++] = v0; t[ti++] = v1; t[ti++] = v3;
                t[ti++] = v0; t[ti++] = v3; t[ti++] = v2;
            }

            Mesh m = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
            m.vertices = v;
            m.normals = n;
            m.uv = uv;
            m.triangles = t;
            m.RecalculateBounds();
            return m;
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
