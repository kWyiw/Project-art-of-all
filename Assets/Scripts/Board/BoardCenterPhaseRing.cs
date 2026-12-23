using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Precision luminous phase ring mounted flush on top of BoardCenterDisc.
    /// Syncs color with MonsterPhase / Endgame, runs a subtle scanner arc while idle,
    /// and plays a 360-degree sweep + expanding ripple wave on reveal, round change, or phase shift.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardCenterPhaseRing : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterPhaseRing";
        private const string RingQuadName = "_PhaseRingQuad";
        private const string RippleQuadName = "_PhaseRippleQuad";

        [Header("Placement")]
        [SerializeField] private float surfaceLiftWorld = 0.010f;
        [SerializeField] private float ringDiameterScale = 0.992f;
        [SerializeField] private float rippleDiameterScale = 2.35f;

        [Header("Timing")]
        [SerializeField, Min(0.1f)] private float sweepDuration = 0.72f;
        [SerializeField, Min(0.1f)] private float rippleDuration = 0.85f;
        [SerializeField, Min(0.5f)] private float colorLerpSpeed = 5.5f;

        [Header("HDR Phase Colors")]
        [SerializeField, ColorUsage(true, true)] private Color earlyColor = new Color(0.92f, 1.42f, 1.88f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color midColor = new Color(1.85f, 1.40f, 0.42f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color lateColor = new Color(1.90f, 0.56f, 0.46f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color endgameColor = new Color(1.75f, 1.82f, 1.95f, 1f);

        private Material ringMaterial;
        private Material rippleMaterial;
        private Mesh quadMesh;
        private GameObject ringObj;
        private GameObject rippleObj;

        private Color currentColor;
        private Color targetColor;
        private float sweepElapsed = 99f;
        private float rippleElapsed = 99f;
        private MonsterPhase displayedPhase = MonsterPhase.Early;
        private bool displayedEndgame;
        private int displayedRound = -1;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int ClipRadiusId = Shader.PropertyToID("_ClipRadius");
        private static readonly int RingWidthId = Shader.PropertyToID("_RingWidth");
        private static readonly int RotateSpeedId = Shader.PropertyToID("_RotateSpeed");
        private static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        private static readonly int SweepProgressId = Shader.PropertyToID("_SweepProgress");
        private static readonly int SweepStrengthId = Shader.PropertyToID("_SweepStrength");

        private void OnEnable()
        {
            targetColor = ResolveColor(displayedPhase, displayedEndgame);
            currentColor = targetColor;
            RebuildVisuals();
        }

        private void OnDisable()
        {
            CleanupVisuals();
        }

        private void OnDestroy()
        {
            CleanupVisuals();
        }

        public void SetState(int roundNumber, MonsterPhase phase, bool isEndgameActive, bool forcePulse = false)
        {
            bool changed = forcePulse ||
                           phase != displayedPhase ||
                           isEndgameActive != displayedEndgame ||
                           (displayedRound >= 0 && roundNumber != displayedRound);

            displayedRound = roundNumber;
            displayedPhase = phase;
            displayedEndgame = isEndgameActive;
            targetColor = ResolveColor(phase, isEndgameActive);

            if (changed)
            {
                TriggerSweepAndRipple();
            }
        }

        public void TriggerSweepAndRipple()
        {
            sweepElapsed = 0f;
            rippleElapsed = 0f;
            if (rippleObj != null)
            {
                rippleObj.SetActive(true);
            }
        }

        private void LateUpdate()
        {
            SyncLocalPlacement();

            if (ringMaterial == null)
            {
                return;
            }

            float dt = Application.isPlaying ? Time.unscaledDeltaTime : 0.016f;
            currentColor = Application.isPlaying
                ? Color.Lerp(currentColor, targetColor, 1f - Mathf.Exp(-colorLerpSpeed * dt))
                : targetColor;

            Color secondary = currentColor * 1.25f;
            secondary.a = 1f;
            ringMaterial.SetColor(ColorId, currentColor);
            ringMaterial.SetColor(SecondaryColorId, secondary);

            if (sweepElapsed < sweepDuration)
            {
                sweepElapsed += dt;
                float t = Mathf.Clamp01(sweepElapsed / sweepDuration);
                float strength = Mathf.Sin(t * Mathf.PI) * 1.45f;
                ringMaterial.SetFloat(SweepProgressId, t);
                ringMaterial.SetFloat(SweepStrengthId, strength);
            }
            else
            {
                ringMaterial.SetFloat(SweepStrengthId, 0f);
            }

            if (rippleMaterial != null && rippleObj != null)
            {
                if (rippleElapsed < rippleDuration)
                {
                    rippleElapsed += dt;
                    float t = Mathf.Clamp01(rippleElapsed / rippleDuration);
                    float eased = 1f - (1f - t) * (1f - t);
                    rippleMaterial.SetColor(ColorId, currentColor);
                    rippleMaterial.SetColor(SecondaryColorId, secondary);
                    rippleMaterial.SetFloat(SweepProgressId, eased);
                    if (!rippleObj.activeSelf) rippleObj.SetActive(true);
                }
                else if (rippleObj.activeSelf)
                {
                    rippleObj.SetActive(false);
                }
            }
        }

        private void RebuildVisuals()
        {
            CleanupVisuals();
            Shader fxShader = Shader.Find("ProjectArtOfAll/GalleryRingFx");
            if (fxShader == null)
            {
                return;
            }

            quadMesh = BuildFlatQuadMesh("PhaseRingFlatQuad");

            ringMaterial = new Material(fxShader)
            {
                name = "MAT_CenterPhaseRing_Runtime",
                hideFlags = HideFlags.DontSave
            };
            ringMaterial.SetFloat(ModeId, 0f);
            ringMaterial.SetFloat(OpacityId, 1.0f);
            ApplyConcentricRingRadii();
            ringMaterial.SetFloat(RingWidthId, 0.017f);
            ringMaterial.SetFloat(RotateSpeedId, 0.45f);
            ringMaterial.SetFloat(PulseSpeedId, 1.75f);
            ringMaterial.SetColor(ColorId, currentColor);
            ringMaterial.SetColor(SecondaryColorId, currentColor * 1.25f);

            rippleMaterial = new Material(fxShader)
            {
                name = "MAT_CenterPhaseRipple_Runtime",
                hideFlags = HideFlags.DontSave
            };
            rippleMaterial.SetFloat(ModeId, 3f);
            rippleMaterial.SetFloat(OpacityId, 0.85f);
            rippleMaterial.SetFloat(InnerRadiusId, 0.19f);
            rippleMaterial.SetFloat(OuterRadiusId, 0.49f);
            rippleMaterial.SetFloat(RingWidthId, 0.014f);
            rippleMaterial.SetColor(ColorId, currentColor);
            rippleMaterial.SetColor(SecondaryColorId, currentColor * 1.3f);

            ringObj = CreateQuadChild(RingQuadName, ringMaterial);
            rippleObj = CreateQuadChild(RippleQuadName, rippleMaterial);
            rippleObj.SetActive(false);

            SyncLocalPlacement();
        }

        private void ApplyConcentricRingRadii()
        {
            if (ringMaterial == null)
            {
                return;
            }

            // Keep both rings and circular glow strictly concentric inside the cylinder's exact top rim
            // even if a scene instance has an older serialized ringDiameterScale > 1.0.
            float effectiveScale = Mathf.Clamp(ringDiameterScale, 0.5f, 0.992f);
            float rimUv = Mathf.Min(0.494f, 0.494f / Mathf.Max(effectiveScale, 0.01f));
            ringMaterial.SetFloat(ClipRadiusId, rimUv);
            ringMaterial.SetFloat(OuterRadiusId, rimUv * 0.958f);
            ringMaterial.SetFloat(InnerRadiusId, rimUv * 0.878f);
        }

        private void SyncLocalPlacement()
        {
            if (ringObj == null)
            {
                return;
            }

            Transform disc = transform.parent;
            if (disc == null)
            {
                return;
            }

            Vector3 parentScale = disc.lossyScale;
            float sx = Mathf.Max(0.001f, Mathf.Abs(parentScale.x));
            float sy = Mathf.Max(0.001f, Mathf.Abs(parentScale.y));
            float sz = Mathf.Max(0.001f, Mathf.Abs(parentScale.z));

            // Keep flush on top of BoardCenterDisc to avoid 27-degree camera parallax overhang
            float effectiveLift = Mathf.Clamp(surfaceLiftWorld, 0.004f, 0.012f);
            transform.localPosition = new Vector3(0f, 1f + effectiveLift / sy, 0f);
            transform.localRotation = Quaternion.identity;
            transform.localScale = new Vector3(1f / sx, 1f / sy, 1f / sz);

            float worldDiam = Mathf.Max(sx, sz);
            float effectiveScale = Mathf.Clamp(ringDiameterScale, 0.5f, 0.992f);
            float mainDiam = worldDiam * effectiveScale;
            ringObj.transform.localPosition = Vector3.zero;
            ringObj.transform.localScale = new Vector3(mainDiam, 1f, mainDiam);
            ApplyConcentricRingRadii();

            if (rippleObj != null)
            {
                float ripDiam = worldDiam * rippleDiameterScale;
                rippleObj.transform.localPosition = new Vector3(0f, -0.004f, 0f);
                rippleObj.transform.localScale = new Vector3(ripDiam, 1f, ripDiam);
            }
        }

        private GameObject CreateQuadChild(string childName, Material mat)
        {
            GameObject go = new GameObject(childName)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.allowOcclusionWhenDynamic = true;
            return go;
        }

        private Color ResolveColor(MonsterPhase phase, bool isEndgame)
        {
            if (isEndgame) return endgameColor;
            switch (phase)
            {
                case MonsterPhase.Mid: return midColor;
                case MonsterPhase.Late: return lateColor;
                default: return earlyColor;
            }
        }

        private void CleanupVisuals()
        {
            DestroySafe(ringObj);
            DestroySafe(rippleObj);
            ringObj = null;
            rippleObj = null;

            Transform orphanRing = transform.Find(RingQuadName);
            if (orphanRing != null) DestroySafe(orphanRing.gameObject);
            Transform orphanRipple = transform.Find(RippleQuadName);
            if (orphanRipple != null) DestroySafe(orphanRipple.gameObject);

            DestroySafe(ringMaterial);
            DestroySafe(rippleMaterial);
            DestroySafe(quadMesh);
            ringMaterial = null;
            rippleMaterial = null;
            quadMesh = null;
        }

        private static Mesh BuildFlatQuadMesh(string meshName)
        {
            Mesh m = new Mesh
            {
                name = meshName,
                hideFlags = HideFlags.DontSave
            };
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

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
