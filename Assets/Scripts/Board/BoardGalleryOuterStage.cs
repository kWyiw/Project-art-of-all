using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Minimalist gallery &amp; precision tabletop exhibition stage details for Map2's outer perimeter:
    /// - 2-tier architectural stepped plinths bridging BoardCenterRing down to the sunken outer deck
    /// - Recessed gallery cove light strips along the inner pit rim and outer overhang
    /// - Flush anodized titanium rim trims &amp; 4 cardinal axis alignment plaques
    /// - Perimeter minimalist gallery monolith clusters &amp; low curved architectural benches
    /// All generated child meshes are non-persistent (HideFlags.DontSave) and cleanly rebuilt/disposed.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardGalleryOuterStage : MonoBehaviour
    {
        public const string ObjectName = "GalleryOuterStage";
        private const string GeneratedRootName = "_GeneratedGalleryStage";

        [Header("Geometry Alignment")]
        [SerializeField] private Vector3 stageCenterXZ = new Vector3(0.81f, 0f, 0.81f);
        [SerializeField] private float innerRingInnerRadius = 25.0f;
        [SerializeField] private float innerRingOuterRadius = 32.5f;
        [SerializeField] private float innerRingTopY = 1.50f;
        [SerializeField] private float outerDeckTopY = -6.90f;
        [SerializeField, Range(48, 256)] private int ringSegments = 144;

        [Header("Stepped Plinths")]
        [SerializeField] private bool enableSteppedPlinths = true;
        [SerializeField] private float upperPlinthOuterRadius = 36.4f;
        [SerializeField] private float upperPlinthTopY = -1.65f;
        [SerializeField] private float lowerPlinthOuterRadius = 41.2f;
        [SerializeField] private float lowerPlinthTopY = -4.40f;

        [Header("Recessed Cove Lights & Rim Trims")]
        [SerializeField] private bool enableCoveLights = true;
        [SerializeField] private bool enableTitaniumTrims = true;
        [SerializeField] private bool enableCardinalMarkers = true;

        [Header("Perimeter Gallery Architecture")]
        [SerializeField] private bool enablePerimeterMonoliths = true;
        [SerializeField] private float arcBenchRadius = 49.5f;
        [SerializeField] private float monolithRingRadius = 54.0f;

        [Header("Materials")]
        [SerializeField] private Material upperPlinthMaterial;
        [SerializeField] private Material lowerPlinthMaterial;
        [SerializeField] private Material titaniumTrimMaterial;
        [SerializeField] private Material coveLightMaterial;
        [SerializeField] private Material monolithMaterial;
        [SerializeField] private Material accentLightMaterial;

        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private GameObject generatedRoot;

        private static readonly Color[] CardinalAccentColors =
        {
            new Color(1.08f, 0.72f, 0.70f, 1f), // Red seat (muted gallery rose)
            new Color(1.18f, 1.05f, 0.68f, 1f), // Yellow seat (muted champagne gold)
            new Color(0.70f, 0.88f, 1.16f, 1f), // Blue seat (muted ice blue)
            new Color(0.72f, 1.04f, 0.82f, 1f), // Green seat (muted sage)
        };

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

        public void ConfigureMaterials(
            Material upperPlinth,
            Material lowerPlinth,
            Material titaniumTrim,
            Material coveLight,
            Material monolith,
            Material accentLight)
        {
            upperPlinthMaterial = upperPlinth;
            lowerPlinthMaterial = lowerPlinth;
            titaniumTrimMaterial = titaniumTrim;
            coveLightMaterial = coveLight;
            monolithMaterial = monolith;
            accentLightMaterial = accentLight;
            Rebuild();
        }

        [ContextMenu("Rebuild Gallery Outer Stage")]
        public void Rebuild()
        {
            CleanupGenerated();
            if (!isActiveAndEnabled)
            {
                return;
            }

            ResolveDefaultMaterials();

            generatedRoot = new GameObject(GeneratedRootName)
            {
                hideFlags = HideFlags.DontSave
            };
            generatedRoot.transform.SetParent(transform, false);
            generatedRoot.transform.position = new Vector3(stageCenterXZ.x, 0f, stageCenterXZ.z);
            generatedRoot.transform.rotation = Quaternion.identity;
            generatedRoot.transform.localScale = Vector3.one;

            if (enableSteppedPlinths)
            {
                BuildSteppedPlinths(generatedRoot.transform);
            }

            if (enableCoveLights)
            {
                BuildCoveLights(generatedRoot.transform);
            }

            if (enableTitaniumTrims)
            {
                BuildTitaniumTrims(generatedRoot.transform);
            }

            if (enableCardinalMarkers)
            {
                BuildCardinalMarkers(generatedRoot.transform);
            }

            if (enablePerimeterMonoliths)
            {
                BuildPerimeterArchitecture(generatedRoot.transform);
            }
        }

        private void ResolveDefaultMaterials()
        {
            if (upperPlinthMaterial == null)
            {
                upperPlinthMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryPlinthUpper");
            }

            if (lowerPlinthMaterial == null)
            {
                lowerPlinthMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryPlinthLower");
            }

            if (titaniumTrimMaterial == null)
            {
                titaniumTrimMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryTitaniumTrim");
            }

            if (coveLightMaterial == null)
            {
                coveLightMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryCoveLight");
            }

            if (monolithMaterial == null)
            {
                monolithMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryMonolith");
            }

            if (accentLightMaterial == null)
            {
                accentLightMaterial = Resources.Load<Material>("GalleryStage/MAT_GalleryAccentLight");
            }
        }

        private void BuildSteppedPlinths(Transform parent)
        {
            float baseBottom = outerDeckTopY - 0.35f;

            // Step 1: Upper architectural plinth ring
            float upperH = Mathf.Max(0.2f, upperPlinthTopY - baseBottom);
            float upperCenterY = baseBottom + upperH * 0.5f;
            Mesh upperMesh = CreateBeveledAnnulusMesh(
                "GalleryPlinth_Upper_Mesh",
                innerRingOuterRadius - 0.12f,
                upperPlinthOuterRadius,
                upperH,
                0.15f,
                ringSegments);
            CreateMeshPart(
                parent,
                "StepPlinth_Upper",
                new Vector3(0f, upperCenterY, 0f),
                Quaternion.identity,
                upperMesh,
                upperPlinthMaterial,
                ShadowCastingMode.On,
                true);

            // Step 2: Lower architectural plinth ring
            float lowerH = Mathf.Max(0.2f, lowerPlinthTopY - baseBottom);
            float lowerCenterY = baseBottom + lowerH * 0.5f;
            Mesh lowerMesh = CreateBeveledAnnulusMesh(
                "GalleryPlinth_Lower_Mesh",
                upperPlinthOuterRadius - 0.12f,
                lowerPlinthOuterRadius,
                lowerH,
                0.12f,
                ringSegments);
            CreateMeshPart(
                parent,
                "StepPlinth_Lower",
                new Vector3(0f, lowerCenterY, 0f),
                Quaternion.identity,
                lowerMesh,
                lowerPlinthMaterial,
                ShadowCastingMode.On,
                true);

            // Subtle anodized titanium reveal skirt at plinth step seams + outer courtyard floor accent ring
            if (titaniumTrimMaterial != null)
            {
                Mesh upperSkirt = CreateBeveledAnnulusMesh(
                    "PlinthSeam_Upper_Mesh",
                    upperPlinthOuterRadius - 0.18f,
                    upperPlinthOuterRadius + 0.04f,
                    0.06f,
                    0.0f,
                    ringSegments);
                CreateMeshPart(
                    parent,
                    "PlinthSeam_Upper",
                    new Vector3(0f, upperPlinthTopY - 0.02f, 0f),
                    Quaternion.identity,
                    upperSkirt,
                    titaniumTrimMaterial,
                    ShadowCastingMode.Off,
                    true);

                Mesh lowerSkirt = CreateBeveledAnnulusMesh(
                    "PlinthSeam_Lower_Mesh",
                    lowerPlinthOuterRadius - 0.16f,
                    lowerPlinthOuterRadius + 0.04f,
                    0.06f,
                    0.0f,
                    ringSegments);
                CreateMeshPart(
                    parent,
                    "PlinthSeam_Lower",
                    new Vector3(0f, lowerPlinthTopY - 0.02f, 0f),
                    Quaternion.identity,
                    lowerSkirt,
                    titaniumTrimMaterial,
                    ShadowCastingMode.Off,
                    true);

                // Flush titanium courtyard framing ring linking the stepped plinth to the outer floor
                Mesh courtyardRing = CreateBeveledAnnulusMesh(
                    "CourtyardInlayRing_Mesh",
                    lowerPlinthOuterRadius + 3.6f,
                    lowerPlinthOuterRadius + 3.82f,
                    0.03f,
                    0.0f,
                    ringSegments);
                CreateMeshPart(
                    parent,
                    "CourtyardInlayRing",
                    new Vector3(0f, outerDeckTopY + 0.015f, 0f),
                    Quaternion.identity,
                    courtyardRing,
                    titaniumTrimMaterial,
                    ShadowCastingMode.Off,
                    true);
            }
        }

        private void BuildCoveLights(Transform parent)
        {
            if (coveLightMaterial == null)
            {
                return;
            }

            // Dark anodized shadow-reveal channel behind the inner pit cove light so the glow reads sharply
            if (titaniumTrimMaterial != null)
            {
                Mesh pitRevealChannel = CreateBeveledAnnulusMesh(
                    "InnerPitRevealChannel_Mesh",
                    innerRingInnerRadius - 0.08f,
                    innerRingInnerRadius + 0.06f,
                    0.46f,
                    0.0f,
                    ringSegments);
                CreateMeshPart(
                    parent,
                    "InnerPitRevealChannel",
                    new Vector3(0f, innerRingTopY - 0.42f, 0f),
                    Quaternion.identity,
                    pitRevealChannel,
                    titaniumTrimMaterial,
                    ShadowCastingMode.Off,
                    false);
            }

            // Inner pit recessed gallery cove light ring (cool-white architectural indirect light)
            Mesh innerCove = CreateBeveledAnnulusMesh(
                "InnerPitCoveLight_Mesh",
                innerRingInnerRadius - 0.20f,
                innerRingInnerRadius - 0.03f,
                0.18f,
                0.0f,
                ringSegments);
            CreateMeshPart(
                parent,
                "InnerPitCoveLight",
                new Vector3(0f, innerRingTopY - 0.44f, 0f),
                Quaternion.identity,
                innerCove,
                coveLightMaterial,
                ShadowCastingMode.Off,
                false);

            Material stepLightMat = accentLightMaterial != null ? accentLightMaterial : coveLightMaterial;

            // Upper plinth crease warm-champagne cove light strip
            Mesh upperCove = CreateBeveledAnnulusMesh(
                "OuterPlinthCoveLight_Upper_Mesh",
                innerRingOuterRadius - 0.02f,
                innerRingOuterRadius + 0.18f,
                0.12f,
                0.0f,
                ringSegments);
            CreateMeshPart(
                parent,
                "OuterPlinthCoveLight_Upper",
                new Vector3(0f, upperPlinthTopY + 0.07f, 0f),
                Quaternion.identity,
                upperCove,
                stepLightMat,
                ShadowCastingMode.Off,
                false);

            // Lower plinth crease warm-champagne cove light strip
            Mesh lowerCove = CreateBeveledAnnulusMesh(
                "OuterPlinthCoveLight_Lower_Mesh",
                upperPlinthOuterRadius - 0.02f,
                upperPlinthOuterRadius + 0.16f,
                0.10f,
                0.0f,
                ringSegments);
            CreateMeshPart(
                parent,
                "OuterPlinthCoveLight_Lower",
                new Vector3(0f, lowerPlinthTopY + 0.06f, 0f),
                Quaternion.identity,
                lowerCove,
                stepLightMat,
                ShadowCastingMode.Off,
                false);
        }

        private void BuildTitaniumTrims(Transform parent)
        {
            if (titaniumTrimMaterial == null)
            {
                return;
            }

            // Flush inner edge precision metallic trim inlay
            Mesh innerTrim = CreateBeveledAnnulusMesh(
                "TitaniumTrim_Inner_Mesh",
                innerRingInnerRadius + 0.24f,
                innerRingInnerRadius + 0.42f,
                0.025f,
                0.0f,
                ringSegments);
            CreateMeshPart(
                parent,
                "TitaniumTrim_Inner",
                new Vector3(0f, innerRingTopY + 0.006f, 0f),
                Quaternion.identity,
                innerTrim,
                titaniumTrimMaterial,
                ShadowCastingMode.Off,
                true);

            // Flush outer edge precision metallic trim inlay
            Mesh outerTrim = CreateBeveledAnnulusMesh(
                "TitaniumTrim_Outer_Mesh",
                innerRingOuterRadius - 0.44f,
                innerRingOuterRadius - 0.24f,
                0.025f,
                0.0f,
                ringSegments);
            CreateMeshPart(
                parent,
                "TitaniumTrim_Outer",
                new Vector3(0f, innerRingTopY + 0.006f, 0f),
                Quaternion.identity,
                outerTrim,
                titaniumTrimMaterial,
                ShadowCastingMode.Off,
                true);
        }

        private void BuildCardinalMarkers(Transform parent)
        {
            float midR = (innerRingInnerRadius + innerRingOuterRadius) * 0.5f;
            float y = innerRingTopY + 0.015f;
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");

            Mesh plaqueMesh = CreateBoxMesh("CardinalPlaque_Mesh", new Vector3(1.55f, 0.04f, 0.44f));
            Mesh pipMesh = CreateBoxMesh("CardinalPip_Mesh", new Vector3(0.72f, 0.048f, 0.12f));

            // 4 cardinal gallery plaques aligned cleanly with board axes (0, 90, 180, 270 deg)
            float[] anglesDeg = { 90f, 0f, 270f, 180f };
            for (int i = 0; i < 4; i++)
            {
                float rad = anglesDeg[i] * Mathf.Deg2Rad;
                Vector3 radialDir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                Quaternion rot = Quaternion.LookRotation(new Vector3(-radialDir.z, 0f, radialDir.x), Vector3.up);

                Vector3 pos = radialDir * (midR + 0.35f) + Vector3.up * y;
                CreateMeshPart(
                    parent,
                    $"CardinalPlaque_{i}",
                    pos,
                    rot,
                    plaqueMesh,
                    titaniumTrimMaterial,
                    ShadowCastingMode.Off,
                    true);

                if (unlitShader != null)
                {
                    Material pipMat = new Material(unlitShader)
                    {
                        name = $"CardinalAccent_{i}",
                        hideFlags = HideFlags.DontSave
                    };
                    pipMat.SetColor("_BaseColor", CardinalAccentColors[i]);
                    ownedMaterials.Add(pipMat);

                    Vector3 pipPos = radialDir * (midR + 0.35f) + Vector3.up * (y + 0.006f);
                    CreateMeshPart(
                        parent,
                        $"CardinalPip_{i}",
                        pipPos,
                        rot,
                        pipMesh,
                        pipMat,
                        ShadowCastingMode.Off,
                        false);
                }
            }
        }

        private void BuildPerimeterArchitecture(Transform parent)
        {
            if (monolithMaterial == null)
            {
                return;
            }

            // 4 symmetrical museum pavilion clusters placed along the 4 diagonal flanks.
            // Uses low horizontal museum arc-walls + mounted titanium base plinths + slender dual-material
            // architectural fins so silhouettes look intentional, never raw floating blocks, and never clip the top frame.
            float[] clusterAngles = { 45f, 135f, 225f, 315f };
            float[] heightMultipliers = { 0.88f, 0.72f, 0.86f, 0.48f };

            // Low architectural curved gallery bench + mounted titanium base & cove strip
            Mesh arcBaseMesh = CreateArcSegmentMesh(
                "GalleryArcBase_Mesh",
                arcBenchRadius - 0.82f,
                arcBenchRadius + 0.82f,
                0.24f,
                28f,
                22);
            Mesh arcBenchMesh = CreateArcSegmentMesh(
                "GalleryArcBench_Mesh",
                arcBenchRadius - 0.68f,
                arcBenchRadius + 0.68f,
                1.35f,
                26f,
                22);
            Mesh arcTopTrimMesh = CreateArcSegmentMesh(
                "GalleryArcTrim_Mesh",
                arcBenchRadius - 0.70f,
                arcBenchRadius - 0.52f,
                0.07f,
                26f,
                22);
            Mesh arcGlowMesh = CreateArcSegmentMesh(
                "GalleryArcGlow_Mesh",
                arcBenchRadius - 0.74f,
                arcBenchRadius - 0.64f,
                0.10f,
                24f,
                20);

            // Secondary outer low architectural arc-screen (creates layered museum pavilion depth)
            Mesh outerArcBaseMesh = CreateArcSegmentMesh(
                "GalleryOuterArcBase_Mesh",
                monolithRingRadius + 3.2f,
                monolithRingRadius + 4.4f,
                0.22f,
                18f,
                16);
            Mesh outerArcWallMesh = CreateArcSegmentMesh(
                "GalleryOuterArcWall_Mesh",
                monolithRingRadius + 3.35f,
                monolithRingRadius + 4.25f,
                2.55f,
                17f,
                16);
            Mesh outerArcCapMesh = CreateArcSegmentMesh(
                "GalleryOuterArcCap_Mesh",
                monolithRingRadius + 3.32f,
                monolithRingRadius + 4.28f,
                0.10f,
                17f,
                16);

            for (int c = 0; c < clusterAngles.Length; c++)
            {
                float centerDeg = clusterAngles[c];
                float hScale = heightMultipliers[c];
                Quaternion clusterRot = Quaternion.Euler(0f, -centerDeg, 0f);

                // 1) Low curved architectural bench with grounded titanium base & recessed inner glow
                if (titaniumTrimMaterial != null)
                {
                    CreateMeshPart(
                        parent,
                        $"ArcBenchBase_{c}",
                        new Vector3(0f, outerDeckTopY + 0.12f, 0f),
                        clusterRot,
                        arcBaseMesh,
                        titaniumTrimMaterial,
                        ShadowCastingMode.On,
                        true);
                }

                CreateMeshPart(
                    parent,
                    $"ArcBench_{c}",
                    new Vector3(0f, outerDeckTopY + 0.24f + 0.675f, 0f),
                    clusterRot,
                    arcBenchMesh,
                    monolithMaterial,
                    ShadowCastingMode.On,
                    true);

                if (titaniumTrimMaterial != null)
                {
                    CreateMeshPart(
                        parent,
                        $"ArcBenchTrim_{c}",
                        new Vector3(0f, outerDeckTopY + 1.61f, 0f),
                        clusterRot,
                        arcTopTrimMesh,
                        titaniumTrimMaterial,
                        ShadowCastingMode.Off,
                        true);
                }

                if (accentLightMaterial != null)
                {
                    CreateMeshPart(
                        parent,
                        $"ArcBenchGlow_{c}",
                        new Vector3(0f, outerDeckTopY + 0.30f, 0f),
                        clusterRot,
                        arcGlowMesh,
                        accentLightMaterial,
                        ShadowCastingMode.Off,
                        false);
                }

                // 2) Outer low pavilion curved wall (gives strong architectural horizontal rhythm)
                if (titaniumTrimMaterial != null)
                {
                    CreateMeshPart(
                        parent,
                        $"OuterArcBase_{c}",
                        new Vector3(0f, outerDeckTopY + 0.11f, 0f),
                        clusterRot,
                        outerArcBaseMesh,
                        titaniumTrimMaterial,
                        ShadowCastingMode.On,
                        true);
                }

                float wallH = 2.55f * hScale;
                GameObject outerWall = CreateMeshPart(
                    parent,
                    $"OuterArcWall_{c}",
                    new Vector3(0f, outerDeckTopY + 0.22f + wallH * 0.5f, 0f),
                    clusterRot,
                    outerArcWallMesh,
                    monolithMaterial,
                    ShadowCastingMode.On,
                    true);
                outerWall.transform.localScale = new Vector3(1f, hScale, 1f);

                if (titaniumTrimMaterial != null)
                {
                    CreateMeshPart(
                        parent,
                        $"OuterArcCap_{c}",
                        new Vector3(0f, outerDeckTopY + 0.22f + wallH + 0.05f, 0f),
                        clusterRot,
                        outerArcCapMesh,
                        titaniumTrimMaterial,
                        ShadowCastingMode.Off,
                        true);
                }

                // 3) Paired slender museum gallery fins flanking the curved pavilion wall (mounted on titanium plinths)
                float[] finAngles = { -11.5f, 11.5f };
                float[] finHeights = { 4.2f * hScale, 3.1f * hScale };
                for (int m = 0; m < 2; m++)
                {
                    float aRad = (centerDeg + finAngles[m]) * Mathf.Deg2Rad;
                    float r = monolithRingRadius + 2.2f;
                    Vector3 radialDir = new Vector3(Mathf.Cos(aRad), 0f, Mathf.Sin(aRad));
                    Quaternion rot = Quaternion.LookRotation(new Vector3(-radialDir.z, 0f, radialDir.x), Vector3.up);

                    float fh = finHeights[m];
                    Vector3 finSize = new Vector3(0.75f, fh, 2.35f);

                    // Mounted dark titanium base foot
                    if (titaniumTrimMaterial != null)
                    {
                        Mesh baseFoot = CreateBoxMesh($"FinBase_{c}_{m}_Mesh", new Vector3(finSize.x + 0.36f, 0.26f, finSize.z + 0.36f));
                        CreateMeshPart(
                            parent,
                            $"FinBase_{c}_{m}",
                            radialDir * r + Vector3.up * (outerDeckTopY + 0.13f),
                            rot,
                            baseFoot,
                            titaniumTrimMaterial,
                            ShadowCastingMode.On,
                            true);
                    }

                    // Main honed stone vertical fin
                    Mesh finMesh = CreateBoxMesh($"Fin_{c}_{m}_Mesh", finSize);
                    CreateMeshPart(
                        parent,
                        $"Fin_{c}_{m}",
                        radialDir * r + Vector3.up * (outerDeckTopY + 0.26f + fh * 0.5f),
                        rot,
                        finMesh,
                        monolithMaterial,
                        ShadowCastingMode.On,
                        true);

                    // Top dark titanium cap + warm recessed light reveal
                    if (titaniumTrimMaterial != null)
                    {
                        Mesh capMesh = CreateBoxMesh($"FinCap_{c}_{m}_Mesh", new Vector3(finSize.x + 0.08f, 0.14f, finSize.z + 0.08f));
                        CreateMeshPart(
                            parent,
                            $"FinCap_{c}_{m}",
                            radialDir * r + Vector3.up * (outerDeckTopY + 0.26f + fh + 0.07f),
                            rot,
                            capMesh,
                            titaniumTrimMaterial,
                            ShadowCastingMode.Off,
                            true);
                    }

                    if (accentLightMaterial != null)
                    {
                        Mesh slitMesh = CreateBoxMesh($"FinSlit_{c}_{m}_Mesh", new Vector3(finSize.x + 0.06f, 0.11f, finSize.z + 0.06f));
                        CreateMeshPart(
                            parent,
                            $"FinLightSlit_{c}_{m}",
                            radialDir * r + Vector3.up * (outerDeckTopY + 0.26f + fh - 0.18f),
                            rot,
                            slitMesh,
                            accentLightMaterial,
                            ShadowCastingMode.Off,
                            false);
                    }
                }
            }
        }

        private GameObject CreateMeshPart(
            Transform parent,
            string name,
            Vector3 localPosition,
            Quaternion localRotation,
            Mesh mesh,
            Material material,
            ShadowCastingMode shadowCasting,
            bool receiveShadows)
        {
            GameObject go = new GameObject(name)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = shadowCasting;
            mr.receiveShadows = receiveShadows;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            mr.allowOcclusionWhenDynamic = true;
            return go;
        }

        private Mesh CreateBeveledAnnulusMesh(
            string meshName,
            float innerRadius,
            float outerRadius,
            float height,
            float bevel,
            int segs)
        {
            int count = Mathf.Max(16, segs);
            float halfH = Mathf.Max(0.005f, height * 0.5f);
            float radialWidth = Mathf.Max(0.01f, outerRadius - innerRadius);
            float b = Mathf.Clamp(bevel, 0f, Mathf.Min(radialWidth * 0.35f, height * 0.4f));

            // Profile points (radius, y) around the cross section; duplicate corners for crisp face normals
            var profile = new List<(float r0, float y0, float r1, float y1, Vector2 n)>();
            if (b > 0.001f)
            {
                Vector2 nInBevel = new Vector2(-1f, 1f).normalized;
                Vector2 nOutBevel = new Vector2(1f, 1f).normalized;
                profile.Add((innerRadius + b, halfH, outerRadius - b, halfH, new Vector2(0f, 1f)));
                profile.Add((outerRadius - b, halfH, outerRadius, halfH - b, nOutBevel));
                profile.Add((outerRadius, halfH - b, outerRadius, -halfH, new Vector2(1f, 0f)));
                profile.Add((outerRadius, -halfH, innerRadius, -halfH, new Vector2(0f, -1f)));
                profile.Add((innerRadius, -halfH, innerRadius, halfH - b, new Vector2(-1f, 0f)));
                profile.Add((innerRadius, halfH - b, innerRadius + b, halfH, nInBevel));
            }
            else
            {
                profile.Add((innerRadius, halfH, outerRadius, halfH, new Vector2(0f, 1f)));
                profile.Add((outerRadius, halfH, outerRadius, -halfH, new Vector2(1f, 0f)));
                profile.Add((outerRadius, -halfH, innerRadius, -halfH, new Vector2(0f, -1f)));
                profile.Add((innerRadius, -halfH, innerRadius, halfH, new Vector2(-1f, 0f)));
            }

            int stripCount = profile.Count;
            int vertsPerStrip = (count + 1) * 2;
            Vector3[] vertices = new Vector3[stripCount * vertsPerStrip];
            Vector3[] normals = new Vector3[stripCount * vertsPerStrip];
            Vector2[] uvs = new Vector2[stripCount * vertsPerStrip];
            int[] triangles = new int[stripCount * count * 6];

            int t = 0;
            for (int s = 0; s < stripCount; s++)
            {
                var seg = profile[s];
                int baseV = s * vertsPerStrip;
                for (int i = 0; i <= count; i++)
                {
                    float u = (float)i / count;
                    float ang = Mathf.PI * 2f * u;
                    float cos = Mathf.Cos(ang);
                    float sin = Mathf.Sin(ang);

                    Vector3 normal = new Vector3(cos * seg.n.x, seg.n.y, sin * seg.n.x).normalized;
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;

                    vertices[v0] = new Vector3(cos * seg.r0, seg.y0, sin * seg.r0);
                    vertices[v1] = new Vector3(cos * seg.r1, seg.y1, sin * seg.r1);
                    normals[v0] = normal;
                    normals[v1] = normal;
                    uvs[v0] = new Vector2(u, 0f);
                    uvs[v1] = new Vector2(u, 1f);
                }

                for (int i = 0; i < count; i++)
                {
                    int v0 = baseV + i * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;

                    triangles[t++] = v0;
                    triangles[t++] = v2;
                    triangles[t++] = v3;
                    triangles[t++] = v0;
                    triangles[t++] = v3;
                    triangles[t++] = v1;
                }
            }

            Mesh mesh = new Mesh
            {
                name = meshName,
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);
            return mesh;
        }

        private Mesh CreateArcSegmentMesh(
            string meshName,
            float innerRadius,
            float outerRadius,
            float height,
            float spanDegrees,
            int segs)
        {
            int count = Mathf.Max(4, segs);
            float halfH = height * 0.5f;
            float halfSpanRad = spanDegrees * 0.5f * Mathf.Deg2Rad;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nA, Vector3 nB, Vector3 nC, Vector3 nD)
            {
                int start = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(nA); norms.Add(nB); norms.Add(nC); norms.Add(nD);
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            for (int i = 0; i < count; i++)
            {
                float a0 = Mathf.Lerp(-halfSpanRad, halfSpanRad, (float)i / count);
                float a1 = Mathf.Lerp(-halfSpanRad, halfSpanRad, (float)(i + 1) / count);
                Vector3 r0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 r1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));

                Vector3 inTop0 = r0 * innerRadius + Vector3.up * halfH;
                Vector3 inTop1 = r1 * innerRadius + Vector3.up * halfH;
                Vector3 outTop0 = r0 * outerRadius + Vector3.up * halfH;
                Vector3 outTop1 = r1 * outerRadius + Vector3.up * halfH;

                Vector3 inBot0 = r0 * innerRadius - Vector3.up * halfH;
                Vector3 inBot1 = r1 * innerRadius - Vector3.up * halfH;
                Vector3 outBot0 = r0 * outerRadius - Vector3.up * halfH;
                Vector3 outBot1 = r1 * outerRadius - Vector3.up * halfH;

                // Top
                AddQuad(outTop0, inTop0, inTop1, outTop1, Vector3.up, Vector3.up, Vector3.up, Vector3.up);
                // Bottom
                AddQuad(inBot0, outBot0, outBot1, inBot1, Vector3.down, Vector3.down, Vector3.down, Vector3.down);
                // Outer
                AddQuad(outBot0, outTop0, outTop1, outBot1, r0, r0, r1, r1);
                // Inner
                AddQuad(inBot1, inTop1, inTop0, inBot0, -r1, -r1, -r0, -r0);

                // Start cap
                if (i == 0)
                {
                    Vector3 capN = new Vector3(r0.z, 0f, -r0.x);
                    AddQuad(inBot0, inTop0, outTop0, outBot0, capN, capN, capN, capN);
                }

                // End cap
                if (i == count - 1)
                {
                    Vector3 capN = new Vector3(-r1.z, 0f, r1.x);
                    AddQuad(outBot1, outTop1, inTop1, inBot1, capN, capN, capN, capN);
                }
            }

            Mesh mesh = new Mesh
            {
                name = meshName,
                hideFlags = HideFlags.DontSave
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);
            return mesh;
        }

        private Mesh CreateBoxMesh(string meshName, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3[] v =
            {
                // Top (+Y)
                new Vector3(-h.x,  h.y, -h.z), new Vector3(-h.x,  h.y,  h.z), new Vector3( h.x,  h.y,  h.z), new Vector3( h.x,  h.y, -h.z),
                // Bottom (-Y)
                new Vector3(-h.x, -h.y,  h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3( h.x, -h.y, -h.z), new Vector3( h.x, -h.y,  h.z),
                // +X
                new Vector3( h.x, -h.y, -h.z), new Vector3( h.x,  h.y, -h.z), new Vector3( h.x,  h.y,  h.z), new Vector3( h.x, -h.y,  h.z),
                // -X
                new Vector3(-h.x, -h.y,  h.z), new Vector3(-h.x,  h.y,  h.z), new Vector3(-h.x,  h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                // +Z
                new Vector3( h.x, -h.y,  h.z), new Vector3( h.x,  h.y,  h.z), new Vector3(-h.x,  h.y,  h.z), new Vector3(-h.x, -h.y,  h.z),
                // -Z
                new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x,  h.y, -h.z), new Vector3( h.x,  h.y, -h.z), new Vector3( h.x, -h.y, -h.z),
            };
            Vector3[] n =
            {
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector3.down, Vector3.down, Vector3.down, Vector3.down,
                Vector3.right, Vector3.right, Vector3.right, Vector3.right,
                Vector3.left, Vector3.left, Vector3.left, Vector3.left,
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
            };
            int[] t = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int vi = f * 4;
                int ti = f * 6;
                t[ti] = vi; t[ti + 1] = vi + 1; t[ti + 2] = vi + 2;
                t[ti + 3] = vi; t[ti + 4] = vi + 2; t[ti + 5] = vi + 3;
            }

            Mesh mesh = new Mesh
            {
                name = meshName,
                hideFlags = HideFlags.DontSave
            };
            mesh.vertices = v;
            mesh.normals = n;
            mesh.triangles = t;
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);
            return mesh;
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

            // Also clean any orphaned generated root if domain reload occurred
            Transform orphan = transform.Find(GeneratedRootName);
            while (orphan != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(orphan.gameObject);
                    break;
                }

                DestroyImmediate(orphan.gameObject);
                orphan = transform.Find(GeneratedRootName);
            }

            for (int i = 0; i < ownedMeshes.Count; i++)
            {
                if (ownedMeshes[i] != null)
                {
                    if (Application.isPlaying) Destroy(ownedMeshes[i]);
                    else DestroyImmediate(ownedMeshes[i]);
                }
            }
            ownedMeshes.Clear();

            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] != null)
                {
                    if (Application.isPlaying) Destroy(ownedMaterials[i]);
                    else DestroyImmediate(ownedMaterials[i]);
                }
            }
            ownedMaterials.Clear();
        }

        private void ScheduleRebuild()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this != null && isActiveAndEnabled)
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
