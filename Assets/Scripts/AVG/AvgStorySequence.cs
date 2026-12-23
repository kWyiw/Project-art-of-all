using System;
using System.Collections.Generic;
using ProjectArtOfAll.Flow;
using UnityEngine;

namespace ProjectArtOfAll.AVG
{
    public enum AvgCharacterSlot
    {
        Left = 0,
        Center = 1,
        Right = 2
    }

    public enum AvgBackgroundAction
    {
        Keep = 0,
        Show = 1,
        Clear = 2,
        SwapVariant = 3
    }

    public enum AvgCharacterAction
    {
        Keep = 0,
        Show = 1,
        Hide = 2,
        Move = 3,
        SwapVariant = 4
    }

    public enum AvgEaseType
    {
        Linear = 0,
        EaseOutCubic = 1,
        EaseInOutSine = 2
    }

    public enum AvgCurtainDirection
    {
        Left = 0,
        Right = 1,
        Top = 2,
        Bottom = 3
    }

    public enum AvgCurtainAction
    {
        Keep = 0,
        SlideIn = 1,
        SlideOut = 2,
        WipeThrough = 3
    }

    /// <summary>
    /// 舞台四向黑色过渡演出（位于背景和角色层之上、UI 层之下）。
    /// 支持单独遮蔽/揭开，或与 CG 运镜、角色动画叠加并行播放。
    /// </summary>
    [Serializable]
    public struct AvgBlackCurtainTransition
    {
        public AvgCurtainAction action;
        [Tooltip("SlideIn: 从该方向滑入覆盖；SlideOut: 向该方向滑出揭开；WipeThrough: 进入方向。")]
        public AvgCurtainDirection direction;
        [Tooltip("仅 WipeThrough 使用：遮蔽定格后向哪个方向滑出揭开。")]
        public AvgCurtainDirection exitDirection;
        [Min(0.01f)] public float duration;
        [Min(0f)] public float holdDuration;
        [Min(0f)] public float featherWidth;
        public AvgEaseType ease;
        [Tooltip("仅 WipeThrough 使用：勾选后在黑幕完全遮蔽瞬间再切换本步 CG 与立绘；不勾选则与场景动画叠加并行播放。")]
        public bool deferVisualsUntilCovered;

        public static AvgBlackCurtainTransition Default => new AvgBlackCurtainTransition
        {
            action = AvgCurtainAction.Keep,
            direction = AvgCurtainDirection.Left,
            exitDirection = AvgCurtainDirection.Right,
            duration = 0.45f,
            holdDuration = 0.12f,
            featherWidth = 180f,
            ease = AvgEaseType.EaseInOutSine,
            deferVisualsUntilCovered = false
        };
    }

    /// <summary>
    /// 平面立绘与背景 CG 共用的简单线性/缓动位移动画描述。
    /// 支持在指定时长内插值偏移、缩放与透明度。
    /// </summary>
    [Serializable]
    public struct AvgLinearMotion
    {
        public bool enabled;
        [Min(0f)] public float duration;
        public Vector2 offsetFrom;
        public Vector2 offsetTo;
        public Vector2 scaleFrom;
        public Vector2 scaleTo;
        [Range(0f, 1f)] public float alphaFrom;
        [Range(0f, 1f)] public float alphaTo;
        public AvgEaseType ease;

        public static AvgLinearMotion FadeInSlide(
            Vector2 fromOffset,
            float durationSeconds = 0.35f,
            AvgEaseType easeType = AvgEaseType.EaseOutCubic)
        {
            return new AvgLinearMotion
            {
                enabled = true,
                duration = Mathf.Max(0.01f, durationSeconds),
                offsetFrom = fromOffset,
                offsetTo = Vector2.zero,
                scaleFrom = Vector2.one,
                scaleTo = Vector2.one,
                alphaFrom = 0f,
                alphaTo = 1f,
                ease = easeType
            };
        }

        public static AvgLinearMotion FadeOutSlide(
            Vector2 toOffset,
            float durationSeconds = 0.3f,
            AvgEaseType easeType = AvgEaseType.Linear)
        {
            return new AvgLinearMotion
            {
                enabled = true,
                duration = Mathf.Max(0.01f, durationSeconds),
                offsetFrom = Vector2.zero,
                offsetTo = toOffset,
                scaleFrom = Vector2.one,
                scaleTo = Vector2.one,
                alphaFrom = 1f,
                alphaTo = 0f,
                ease = easeType
            };
        }

        public static AvgLinearMotion LinearMove(
            Vector2 fromOffset,
            Vector2 toOffset,
            Vector2 fromScale,
            Vector2 toScale,
            float durationSeconds = 0.4f,
            AvgEaseType easeType = AvgEaseType.Linear)
        {
            return new AvgLinearMotion
            {
                enabled = true,
                duration = Mathf.Max(0.01f, durationSeconds),
                offsetFrom = fromOffset,
                offsetTo = toOffset,
                scaleFrom = fromScale,
                scaleTo = toScale,
                alphaFrom = 1f,
                alphaTo = 1f,
                ease = easeType
            };
        }

        public float EvaluateProgress(float normalizedTime)
        {
            float t = Mathf.Clamp01(normalizedTime);
            switch (ease)
            {
                case AvgEaseType.EaseOutCubic:
                    float inv = 1f - t;
                    return 1f - inv * inv * inv;
                case AvgEaseType.EaseInOutSine:
                    return 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);
                default:
                    return t;
            }
        }
    }

    /// <summary>
    /// 背景 CG 选中区域线性放大描述（以归一化图片坐标 [0..1] 指定目标焦点矩形）。
    /// </summary>
    [Serializable]
    public struct AvgCgRegionZoom
    {
        public bool enabled;
        [Tooltip("启用后在背景保持(Keep)或同图切换时，从上一帧画面当前的位移与缩放线性过渡到目标区域。")]
        public bool continueFromCurrent;
        [Tooltip("归一化起始区域（左下角为原点 (0,0)，宽高 (1,1) 表示全图）。")]
        public Rect startRegion;
        [Tooltip("归一化目标放大区域（左下角为原点 (0,0)，宽高越小放大倍数越高）。")]
        public Rect endRegion;
        [Min(0f)] public float duration;
        public AvgEaseType ease;
        [Tooltip("默认自动限制偏移范围，避免放大边缘区域时露出黑边；勾选后允许超出。")]
        public bool allowViewportEdgeGap;

        public static AvgCgRegionZoom Default => new AvgCgRegionZoom
        {
            enabled = false,
            continueFromCurrent = true,
            startRegion = new Rect(0f, 0f, 1f, 1f),
            endRegion = new Rect(0.25f, 0.25f, 0.5f, 0.5f),
            duration = 2.8f,
            ease = AvgEaseType.Linear,
            allowViewportEdgeGap = false
        };

        public static Rect SanitizeRegion(Rect region, bool fallbackToCenterBox = false)
        {
            if (region.width <= 0.01f || region.height <= 0.01f)
            {
                return fallbackToCenterBox
                    ? new Rect(0.25f, 0.25f, 0.5f, 0.5f)
                    : new Rect(0f, 0f, 1f, 1f);
            }

            float w = Mathf.Clamp(region.width, 0.1f, 1f);
            float h = Mathf.Clamp(region.height, 0.1f, 1f);
            float x = Mathf.Clamp(region.x, 0f, 1f - w);
            float y = Mathf.Clamp(region.y, 0f, 1f - h);
            return new Rect(x, y, w, h);
        }
    }

    /// <summary>单步内针对指定角色立绘槽位的指令。</summary>
    [Serializable]
    public sealed class AvgCharacterDirective
    {
        public AvgCharacterSlot slot = AvgCharacterSlot.Left;
        public AvgCharacterAction action = AvgCharacterAction.Show;
        public Texture portraitTexture;
        public Color tint = Color.white;
        public bool flipX;
        [Tooltip("若同槽位已显示相同立绘，默认自动继承不重载也不重新淡入；勾选后会强制重播进场动画。")]
        public bool forceReloadMotion;
        [Tooltip("仅 SwapVariant（差分切换）使用：新旧立绘交叉淡入时长（秒，0 表示瞬切）。")]
        [Min(0f)] public float variantFadeDuration = 0.16f;
        public Vector2 baseOffset;
        public Vector2 baseScale = Vector2.one;
        public AvgLinearMotion motion = new AvgLinearMotion
        {
            enabled = true,
            duration = 0.35f,
            offsetFrom = new Vector2(-80f, 0f),
            offsetTo = Vector2.zero,
            scaleFrom = Vector2.one,
            scaleTo = Vector2.one,
            alphaFrom = 0f,
            alphaTo = 1f,
            ease = AvgEaseType.EaseOutCubic
        };
    }

    /// <summary>AVG 演出中的单条对白/演出节点。</summary>
    [Serializable]
    public sealed class AvgStoryStep
    {
        [Header("对话内容")]
        public string speakerName;
        public Color speakerColor = new Color(0.90f, 0.70f, 0.32f, 1f);
        [TextArea(2, 5)]
        public string dialogue;

        [Header("背景 CG")]
        public AvgBackgroundAction backgroundAction = AvgBackgroundAction.Keep;
        public Texture backgroundTexture;
        public Color backgroundTint = Color.white;
        [Tooltip("仅 SwapVariant（CG 差分切换）使用：交叉淡入时长（秒，0 表示瞬切）。")]
        [Min(0f)] public float backgroundVariantFadeDuration = 0.2f;
        public AvgLinearMotion backgroundMotion = new AvgLinearMotion
        {
            enabled = true,
            duration = 0.55f,
            offsetFrom = Vector2.zero,
            offsetTo = Vector2.zero,
            scaleFrom = Vector2.one,
            scaleTo = Vector2.one,
            alphaFrom = 0f,
            alphaTo = 1f,
            ease = AvgEaseType.Linear
        };
        public AvgCgRegionZoom cgRegionZoom = AvgCgRegionZoom.Default;

        [Header("舞台黑色四向过渡（背景/角色之上 · UI之下）")]
        public AvgBlackCurtainTransition blackCurtain = AvgBlackCurtainTransition.Default;

        [Header("角色立绘指令")]
        public List<AvgCharacterDirective> characterDirectives = new List<AvgCharacterDirective>();

        [Header("音效与自动推进")]
        public AudioClip voiceOrSfxClip;
        [Tooltip("小于 0 表示等待玩家点击/按键推进；>= 0 表示打字完成后延时自动推进。")]
        public float autoAdvanceDelay = -1f;
    }

    /// <summary>
    /// 平面 AVG 剧本资源：包含目标场景、打字速度、Bgm 与按顺序播放的演出节点列表。
    /// </summary>
    [CreateAssetMenu(
        menuName = "Project Art of All/AVG Story Sequence",
        fileName = "AvgStorySequence")]
    public sealed class AvgStorySequence : ScriptableObject
    {
        [Header("目标流转")]
        [SerializeField] private string targetSceneName = GameSession.Map2NewSceneName;
        [SerializeField] private string targetMapId = MapCatalog.SweetRingNewId;
        [SerializeField] private bool useSceneTransitionOverlay = true;

        [Header("音频与播放参数")]
        [SerializeField] private AudioClip bgmClip;
        [SerializeField, Range(0f, 1f)] private float bgmVolume = 0.55f;
        [SerializeField, Min(1f)] private float typewriterCharsPerSecond = 34f;
        [SerializeField, Min(1f)] private float fastForwardCharsPerSecond = 240f;
        [SerializeField, Min(0.02f)] private float fastForwardLineHoldSeconds = 0.12f;
        [SerializeField, Min(1f)] private float fastForwardMotionScale = 4f;
        [SerializeField] private bool dimInactiveSpeakers = true;
        [SerializeField, Range(0.2f, 1f)] private float inactiveSpeakerBrightness = 0.58f;

        [Header("演出节点")]
        [SerializeField] private List<AvgStoryStep> steps = new List<AvgStoryStep>();

        public string TargetSceneName => targetSceneName;
        public string TargetMapId => targetMapId;
        public bool UseSceneTransitionOverlay => useSceneTransitionOverlay;
        public AudioClip BgmClip => bgmClip;
        public float BgmVolume => bgmVolume;
        public float TypewriterCharsPerSecond => typewriterCharsPerSecond;
        public float FastForwardCharsPerSecond => fastForwardCharsPerSecond;
        public float FastForwardLineHoldSeconds => fastForwardLineHoldSeconds;
        public float FastForwardMotionScale => fastForwardMotionScale;
        public bool DimInactiveSpeakers => dimInactiveSpeakers;
        public float InactiveSpeakerBrightness => inactiveSpeakerBrightness;
        public IReadOnlyList<AvgStoryStep> Steps => steps;

#if UNITY_EDITOR
        public void ConfigureEditor(
            string targetScene,
            string mapId,
            bool useOverlay,
            AudioClip bgm,
            float volume,
            List<AvgStoryStep> storySteps)
        {
            targetSceneName = targetScene;
            targetMapId = mapId;
            useSceneTransitionOverlay = useOverlay;
            bgmClip = bgm;
            bgmVolume = Mathf.Clamp01(volume);
            steps = storySteps ?? new List<AvgStoryStep>();
        }
#endif
    }
}
