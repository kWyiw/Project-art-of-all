using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Highlights the active turn player's acrylic standee with:
    /// 1) A razor-sharp dual precision rotating orbit ring flush beneath the standee base;
    /// 2) A subtle shadowless URP Point Light that catches AcrylicStandee's _ADDITIONAL_LIGHTS rim &amp; translucency.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardTurnHighlightRig : MonoBehaviour
    {
        public const string ObjectName = "TurnHighlightRig";
        private const string OrbitChildName = "_TurnOrbitQuad";
        private const string LightChildName = "_StandeeAccentLight";

        [Header("Orbit Dimensions")]
        [SerializeField] private bool enableOrbitRing = false;
        [SerializeField] private float orbitDiameter = 2.92f;
        [SerializeField] private float surfaceLift = 0.034f;
        [SerializeField] private float defaultTileTopY = 0.63f;

        [Header("Follow & Blend")]
        [SerializeField, Min(0.01f)] private float followSmoothTime = 0.08f;
        [SerializeField, Min(0.5f)] private float colorBlendSpeed = 7.0f;
        [SerializeField, Min(0.5f)] private float fadeSpeed = 6.5f;

        [Header("Acrylic Standee Spotlight")]
        [SerializeField] private bool enableStandeeLight = true;
        [SerializeField] private Vector3 lightOffset = new Vector3(-0.95f, 2.75f, 0.95f);
        [SerializeField, Min(0.1f)] private float lightRange = 7.8f;
        [SerializeField, Min(0f)] private float lightIntensity = 1.75f;

        [Header("Refined Gallery Player HDR Colors")]
        [SerializeField, ColorUsage(true, true)]
        private Color[] seatColors =
        {
            new Color(2.15f, 0.46f, 0.42f, 1f), // P1 Red (crisp crimson coral)
            new Color(2.10f, 1.60f, 0.35f, 1f), // P2 Yellow (rich champagne gold)
            new Color(0.55f, 1.38f, 2.25f, 1f), // P3 Blue (luminous cobalt ice)
            new Color(0.48f, 1.85f, 0.92f, 1f), // P4 Green (crisp gallery emerald)
        };

        private Material orbitMaterial;
        private Mesh quadMesh;
        private GameObject orbitObj;
        private Light accentLight;

        private Transform targetToken;
        private int targetSeat;
        private bool desiredVisible = true;
        private float currentAlpha = 1f;
        private Color currentColor;
        private Color targetColor;
        private Vector3 currentPos;
        private Vector3 posVelocity;
        private bool hasPos;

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
            targetColor = ResolveSeatColor(targetSeat);
            currentColor = targetColor;
            RebuildVisuals();

            if (!Application.isPlaying)
            {
                TryAttachEditModePreviewToken();
            }
        }

        private void OnDisable()
        {
            CleanupVisuals();
        }

        private void OnDestroy()
        {
            CleanupVisuals();
        }

        public void SetActiveToken(BoardPlayerToken token, int seatIndex, bool visible = true)
        {
            targetToken = token != null ? token.transform : null;
            targetSeat = seatIndex;
            targetColor = ResolveSeatColor(seatIndex);
            desiredVisible = visible && targetToken != null;

            if (targetToken != null && !hasPos)
            {
                currentPos = ComputeAnchorPosition(targetToken);
                hasPos = true;
                ApplyTransforms();
            }
        }

        public void SetVisible(bool visible)
        {
            desiredVisible = visible && targetToken != null;
        }

        private void LateUpdate()
        {
            if (enableOrbitRing && (orbitObj == null || orbitMaterial == null))
            {
                RebuildVisuals();
            }
            else if (!enableOrbitRing && orbitObj != null)
            {
                CleanupOrbitVisuals();
            }

            if (orbitObj == null && accentLight == null)
            {
                return;
            }

            if (!Application.isPlaying && targetToken == null)
            {
                TryAttachEditModePreviewToken();
            }

            float dt = Application.isPlaying ? Time.unscaledDeltaTime : 0.016f;

            if (targetToken != null)
            {
                Vector3 goal = ComputeAnchorPosition(targetToken);
                if (!hasPos || !Application.isPlaying)
                {
                    currentPos = goal;
                    posVelocity = Vector3.zero;
                    hasPos = true;
                }
                else
                {
                    currentPos = Vector3.SmoothDamp(
                        currentPos,
                        goal,
                        ref posVelocity,
                        followSmoothTime,
                        Mathf.Infinity,
                        dt);
                }
            }

            float goalAlpha = desiredVisible ? 1f : 0f;
            currentAlpha = Application.isPlaying
                ? Mathf.MoveTowards(currentAlpha, goalAlpha, fadeSpeed * dt)
                : goalAlpha;

            currentColor = Application.isPlaying
                ? Color.Lerp(currentColor, targetColor, 1f - Mathf.Exp(-colorBlendSpeed * dt))
                : targetColor;

            ApplyTransforms();

            bool show = currentAlpha > 0.005f;
            if (orbitObj != null)
            {
                bool showOrbit = enableOrbitRing && show;
                if (orbitObj.activeSelf != showOrbit)
                {
                    orbitObj.SetActive(showOrbit);
                }

                if (showOrbit && orbitMaterial != null)
                {
                    Color secondary = Color.Lerp(currentColor, new Color(1.45f, 1.48f, 1.55f, 1f), 0.35f);
                    orbitMaterial.SetColor(ColorId, currentColor);
                    orbitMaterial.SetColor(SecondaryColorId, secondary);
                    orbitMaterial.SetFloat(OpacityId, currentAlpha);
                }
            }

            if (accentLight != null)
            {
                bool showLight = enableStandeeLight && show;
                accentLight.enabled = showLight;
                if (showLight)
                {
                    // Soft desaturated light tint so the acrylic rim gleams cleanly without oversaturating prints
                    Color lightCol = Color.Lerp(Color.white, NormalizeColor(currentColor), 0.32f);
                    accentLight.color = lightCol;
                    accentLight.range = lightRange;
                    accentLight.intensity = lightIntensity * currentAlpha;
                }
            }
        }

        private void ApplyTransforms()
        {
            if (orbitObj != null)
            {
                orbitObj.transform.position = currentPos;
                orbitObj.transform.rotation = Quaternion.identity;
                orbitObj.transform.localScale = new Vector3(orbitDiameter, 1f, orbitDiameter);
            }

            if (accentLight != null)
            {
                accentLight.transform.position = currentPos + lightOffset;
            }
        }

        private Vector3 ComputeAnchorPosition(Transform tokenTransform)
        {
            Vector3 p = tokenTransform.position;
            float baseY = defaultTileTopY;
            BoardTileView[] tiles = transform.parent != null
                ? transform.parent.GetComponentsInChildren<BoardTileView>(false)
                : null;
            if (tiles != null && tiles.Length > 0)
            {
                Renderer r = tiles[0].GetComponent<Renderer>();
                if (r != null)
                {
                    baseY = r.bounds.max.y;
                }
            }

            return new Vector3(p.x, baseY + surfaceLift, p.z);
        }

        private void TryAttachEditModePreviewToken()
        {
            if (transform.parent == null)
            {
                return;
            }

            Transform tokens = transform.parent.Find("PlayerTokens");
            if (tokens == null)
            {
                return;
            }

            Transform p1 = tokens.Find("Player_1_Red");
            if (p1 == null && tokens.childCount > 0)
            {
                p1 = tokens.GetChild(0);
            }

            if (p1 != null)
            {
                targetToken = p1;
                targetSeat = 0;
                targetColor = ResolveSeatColor(0);
                currentColor = targetColor;
                desiredVisible = true;
                currentAlpha = 1f;
                currentPos = ComputeAnchorPosition(p1);
                hasPos = true;
                ApplyTransforms();

                if (orbitMaterial != null)
                {
                    Color secondary = Color.Lerp(currentColor, new Color(1.45f, 1.48f, 1.55f, 1f), 0.35f);
                    orbitMaterial.SetColor(ColorId, currentColor);
                    orbitMaterial.SetColor(SecondaryColorId, secondary);
                    orbitMaterial.SetFloat(OpacityId, 1f);
                }

                if (accentLight != null)
                {
                    accentLight.enabled = enableStandeeLight;
                    accentLight.color = Color.Lerp(Color.white, NormalizeColor(currentColor), 0.32f);
                    accentLight.range = lightRange;
                    accentLight.intensity = lightIntensity;
                }
            }
        }

        private void RebuildVisuals()
        {
            CleanupVisuals();

            if (enableOrbitRing)
            {
                Shader fxShader = Shader.Find("ProjectArtOfAll/GalleryRingFx");
                if (fxShader != null)
                {
                    quadMesh = BuildFlatQuadMesh("TurnOrbitQuad");
                    orbitMaterial = new Material(fxShader)
                    {
                        name = "MAT_TurnOrbit_Runtime",
                        hideFlags = HideFlags.DontSave
                    };
                    orbitMaterial.SetFloat(ModeId, 1f);
                    orbitMaterial.SetFloat(OpacityId, 1f);
                    orbitMaterial.SetFloat(InnerRadiusId, 0.36f);
                    orbitMaterial.SetFloat(OuterRadiusId, 0.47f);
                    orbitMaterial.SetFloat(RingWidthId, 0.032f);
                    orbitMaterial.SetFloat(DashCountId, 12f);
                    orbitMaterial.SetFloat(RotateSpeedId, 0.32f);
                    orbitMaterial.SetFloat(PulseSpeedId, 2.2f);
                    orbitMaterial.SetColor(ColorId, currentColor);
                    orbitMaterial.SetColor(SecondaryColorId, currentColor * 1.15f);

                    orbitObj = new GameObject(OrbitChildName)
                    {
                        hideFlags = HideFlags.DontSave
                    };
                    orbitObj.transform.SetParent(transform, false);
                    MeshFilter mf = orbitObj.AddComponent<MeshFilter>();
                    mf.sharedMesh = quadMesh;
                    MeshRenderer mr = orbitObj.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = orbitMaterial;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.allowOcclusionWhenDynamic = true;
                }
            }

            GameObject lightGo = new GameObject(LightChildName)
            {
                hideFlags = HideFlags.DontSave
            };
            lightGo.transform.SetParent(transform, false);
            accentLight = lightGo.AddComponent<Light>();
            accentLight.type = LightType.Point;
            accentLight.shadows = LightShadows.None;
            accentLight.range = lightRange;
            accentLight.intensity = lightIntensity;
            accentLight.color = Color.white;
        }

        private void CleanupOrbitVisuals()
        {
            DestroySafe(orbitObj);
            orbitObj = null;

            Transform o1 = transform.Find(OrbitChildName);
            if (o1 != null) DestroySafe(o1.gameObject);

            DestroySafe(orbitMaterial);
            DestroySafe(quadMesh);
            orbitMaterial = null;
            quadMesh = null;
        }

        private Color ResolveSeatColor(int seatIndex)
        {
            if (seatColors == null || seatColors.Length == 0)
            {
                return Color.white;
            }

            int idx = ((seatIndex % seatColors.Length) + seatColors.Length) % seatColors.Length;
            return seatColors[idx];
        }

        private static Color NormalizeColor(Color hdr)
        {
            float m = Mathf.Max(1f, Mathf.Max(hdr.r, Mathf.Max(hdr.g, hdr.b)));
            return new Color(hdr.r / m, hdr.g / m, hdr.b / m, 1f);
        }

        private void CleanupVisuals()
        {
            DestroySafe(orbitObj);
            if (accentLight != null) DestroySafe(accentLight.gameObject);
            orbitObj = null;
            accentLight = null;

            Transform o1 = transform.Find(OrbitChildName);
            if (o1 != null) DestroySafe(o1.gameObject);
            Transform o2 = transform.Find(LightChildName);
            if (o2 != null) DestroySafe(o2.gameObject);

            DestroySafe(orbitMaterial);
            DestroySafe(quadMesh);
            orbitMaterial = null;
            quadMesh = null;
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

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
