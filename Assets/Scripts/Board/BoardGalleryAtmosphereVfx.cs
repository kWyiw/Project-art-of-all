using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Minimalist gallery air motes:
    /// 1) PitRisingMotes — quiet luminous dust drifting slowly upward out of the deep pit;
    /// 2) StageAmbientDust — ultra-fine suspended air particles above the marble ring &amp; board.
    /// Generates its own soft radial bokeh texture procedurally (zero external texture dependency)
    /// and gently adapts color &amp; drift speed across MonsterPhase / Endgame.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class BoardGalleryAtmosphereVfx : MonoBehaviour
    {
        public const string ObjectName = "GalleryAtmosphereVfx";
        private const string PitMotesName = "_PitRisingMotes";
        private const string StageDustName = "_StageAmbientDust";

        [Header("Stage Center")]
        [SerializeField] private Vector3 stageCenterXZ = new Vector3(0.81f, 0f, 0.81f);

        [Header("Pit Rising Motes")]
        [SerializeField] private bool enablePitMotes = true;
        [SerializeField, Range(8, 140)] private int pitMaxParticles = 84;
        [SerializeField] private float pitEmissionRate = 9.0f;
        [SerializeField] private float pitRingRadius = 18.5f;
        [SerializeField] private float pitStartY = -5.6f;

        [Header("Stage Suspended Dust")]
        [SerializeField] private bool enableStageDust = true;
        [SerializeField, Range(8, 100)] private int stageMaxParticles = 62;
        [SerializeField] private float stageEmissionRate = 6.2f;
        [SerializeField] private float stageRadius = 34.5f;
        [SerializeField] private float stageBaseY = 3.4f;

        [Header("Lit Shadow-Responsive Motes (2.2)")]
        [SerializeField] private bool useLitMoteShader = true;
        [SerializeField, Range(0.5f, 6.0f)] private float sunlitBoost = 2.6f;
        [SerializeField, Range(0.0f, 6.0f)] private float sparkleStrength = 2.8f;
        [SerializeField, Range(0.0f, 1.0f)] private float shadowFloor = 0.22f;
        [SerializeField, Range(0.05f, 1.0f)] private float shadowAlphaScale = 0.28f;
        [SerializeField, Range(0.0f, 4.0f)] private float additionalLightBoost = 1.65f;
        [SerializeField, Range(0.0f, 1.0f)] private float shaftAlignStrength = 0.72f;
        [SerializeField, Range(0.05f, 3.0f)] private float softParticleRange = 0.85f;

        [Header("Phase Palette")]
        [SerializeField] private Color earlyMoteColor = new Color(0.90f, 0.96f, 1.00f, 0.82f);
        [SerializeField] private Color midMoteColor = new Color(0.86f, 0.94f, 1.00f, 0.84f);
        [SerializeField] private Color lateMoteColor = new Color(0.76f, 0.68f, 0.62f, 0.88f);
        [SerializeField] private Color endgameMoteColor = new Color(0.98f, 0.99f, 1.00f, 0.90f);

        public bool UseLitMoteShader
        {
            get => useLitMoteShader;
            set => useLitMoteShader = value;
        }

        public float SunlitBoost
        {
            get => sunlitBoost;
            set => sunlitBoost = Mathf.Clamp(value, 0.5f, 6.0f);
        }

        public float SparkleStrength
        {
            get => sparkleStrength;
            set => sparkleStrength = Mathf.Clamp(value, 0.0f, 6.0f);
        }

        public float ShadowAlphaScale
        {
            get => shadowAlphaScale;
            set => shadowAlphaScale = Mathf.Clamp(value, 0.05f, 1.0f);
        }

        public void ApplyLitAtmospherePreset()
        {
            enablePitMotes = true;
            pitMaxParticles = 72;
            pitEmissionRate = 7.5f;
            pitRingRadius = 18.0f;
            pitStartY = -5.6f;

            enableStageDust = true;
            stageMaxParticles = 46;
            stageEmissionRate = 4.8f;
            stageRadius = 33.5f;
            stageBaseY = 2.8f;

            useLitMoteShader = true;
            sunlitBoost = 1.65f;
            sparkleStrength = 1.75f;
            shadowFloor = 0.12f;
            shadowAlphaScale = 0.14f;
            additionalLightBoost = 0.95f;
            shaftAlignStrength = 0.84f;
            softParticleRange = 0.85f;
        }

        public void UpdateMaterialProperties()
        {
            if (particleMaterial == null)
            {
                return;
            }

            if (particleMaterial.HasProperty("_SunlitBoost"))
            {
                particleMaterial.SetFloat("_SunlitBoost", sunlitBoost);
                particleMaterial.SetFloat("_SparkleStrength", sparkleStrength);
                particleMaterial.SetFloat("_ShadowFloor", shadowFloor);
                particleMaterial.SetFloat("_ShadowAlphaScale", shadowAlphaScale);
                particleMaterial.SetFloat("_AdditionalLightBoost", additionalLightBoost);
                particleMaterial.SetFloat("_ShaftAlignStrength", shaftAlignStrength);
                particleMaterial.SetFloat("_SoftParticleRange", softParticleRange);
            }
        }

        private ParticleSystem pitSystem;
        private ParticleSystem stageSystem;
        private Texture2D softDotTexture;
        private Material particleMaterial;
        private MonsterPhase currentPhase = MonsterPhase.Early;
        private bool currentEndgame;

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            Cleanup();
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        public void SetPhase(MonsterPhase phase, bool isEndgameActive)
        {
            currentPhase = phase;
            currentEndgame = isEndgameActive;
            ApplyPhaseTint();
        }

        [ContextMenu("Rebuild Atmosphere Motes")]
        public void Rebuild()
        {
            Cleanup();
            if (!isActiveAndEnabled)
            {
                return;
            }

            softDotTexture = BuildSoftRadialTexture(64);
            Shader litShader = useLitMoteShader ? Shader.Find("ProjectArtOfAll/EndfieldLitMotes") : null;
            Shader particleShader = litShader
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            if (particleShader == null)
            {
                return;
            }

            particleMaterial = new Material(particleShader)
            {
                name = litShader != null ? "MAT_GalleryLitMotes_Runtime" : "MAT_GalleryAirMotes_Runtime",
                hideFlags = HideFlags.DontSave
            };
            if (particleMaterial.HasProperty("_BaseMap"))
            {
                particleMaterial.SetTexture("_BaseMap", softDotTexture);
            }
            particleMaterial.mainTexture = softDotTexture;

            if (litShader != null)
            {
                particleMaterial.SetColor("_BaseColor", Color.white);
                UpdateMaterialProperties();
            }
            else
            {
                if (particleMaterial.HasProperty("_Surface"))
                {
                    particleMaterial.SetFloat("_Surface", 1f); // Transparent
                }
                if (particleMaterial.HasProperty("_Blend"))
                {
                    particleMaterial.SetFloat("_Blend", 0f); // Alpha
                }
                particleMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                particleMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                particleMaterial.SetInt("_ZWrite", 0);
                particleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            particleMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 12;

            if (enablePitMotes)
            {
                pitSystem = CreatePitMoteSystem();
            }

            if (enableStageDust)
            {
                stageSystem = CreateStageDustSystem();
            }

            ApplyPhaseTint();

            // Pre-simulate cleanly so motes are immediately present in both frame 1 & static lookdev renders
            if (pitSystem != null)
            {
                pitSystem.Simulate(6f, true, true, true);
                pitSystem.Play(true);
            }

            if (stageSystem != null)
            {
                stageSystem.Simulate(6f, true, true, true);
                stageSystem.Play(true);
            }
        }

        private ParticleSystem CreatePitMoteSystem()
        {
            GameObject go = new GameObject(PitMotesName)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(stageCenterXZ.x, pitStartY, stageCenterXZ.z);
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = pitMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8.0f, 12.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startColor = earlyMoteColor;
            main.gravityModifier = 0f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = pitEmissionRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Donut;
            shape.radius = pitRingRadius;
            shape.donutRadius = 6.8f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            colOverLife.color = BuildSmoothFadeGradient();

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.22f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.12f;

            ConfigureParticleRenderer(go);
            return ps;
        }

        private ParticleSystem CreateStageDustSystem()
        {
            GameObject go = new GameObject(StageDustName)
            {
                hideFlags = HideFlags.DontSave
            };
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(stageCenterXZ.x, stageBaseY, stageCenterXZ.z);
            go.transform.rotation = Quaternion.identity;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = stageMaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(9.0f, 14.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
            main.startColor = earlyMoteColor;
            main.gravityModifier = 0f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = stageEmissionRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(stageRadius * 1.95f, 6.2f, stageRadius * 1.95f);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            colOverLife.color = BuildSmoothFadeGradient();

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.14f;
            noise.frequency = 0.18f;
            noise.scrollSpeed = 0.08f;

            ConfigureParticleRenderer(go);
            return ps;
        }

        private void ConfigureParticleRenderer(GameObject go)
        {
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = particleMaterial;
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sortingFudge = 1f;
            }
        }

        private void ApplyPhaseTint()
        {
            Color tint = ResolvePhaseColor(currentPhase, currentEndgame);
            float simSpeed = currentEndgame ? 0.35f : (currentPhase == MonsterPhase.Late ? 1.22f : 1.0f);

            if (pitSystem != null)
            {
                var main = pitSystem.main;
                main.startColor = tint;
                main.simulationSpeed = simSpeed;
            }

            if (stageSystem != null)
            {
                var main = stageSystem.main;
                Color softTint = tint;
                softTint.a *= 0.78f;
                main.startColor = softTint;
                main.simulationSpeed = simSpeed;
            }
        }

        private Color ResolvePhaseColor(MonsterPhase phase, bool isEndgame)
        {
            if (isEndgame) return endgameMoteColor;
            switch (phase)
            {
                case MonsterPhase.Mid: return midMoteColor;
                case MonsterPhase.Late: return lateMoteColor;
                default: return earlyMoteColor;
            }
        }

        private static ParticleSystem.MinMaxGradient BuildSmoothFadeGradient()
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.22f),
                    new GradientAlphaKey(1f, 0.76f),
                    new GradientAlphaKey(0f, 1f),
                });
            return new ParticleSystem.MinMaxGradient(g);
        }

        private static Texture2D BuildSoftRadialTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "GalleryMoteSoftDot",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color32[] pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float dy = (y * inv - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x * inv - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Clamp01(1f - r);
                    float a = Mathf.Pow(core, 5.0f) * 0.82f + Mathf.Pow(core, 2.6f) * 0.18f;
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void Cleanup()
        {
            if (pitSystem != null) DestroySafe(pitSystem.gameObject);
            if (stageSystem != null) DestroySafe(stageSystem.gameObject);
            pitSystem = null;
            stageSystem = null;

            Transform o1 = transform.Find(PitMotesName);
            if (o1 != null) DestroySafe(o1.gameObject);
            Transform o2 = transform.Find(StageDustName);
            if (o2 != null) DestroySafe(o2.gameObject);

            DestroySafe(particleMaterial);
            DestroySafe(softDotTexture);
            particleMaterial = null;
            softDotTexture = null;
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
