using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.AVG
{
    /// <summary>
    /// 管理单个平面舞台槽位（背景 CG 层或角色立绘槽位）。
    /// 负责保持纹理纵横比、水平镜像、说话人焦点亮度过渡与简单线性位移动画。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvgStageSlotView : MonoBehaviour
    {
        [SerializeField] private RectTransform motionRect;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RawImage rawImage;
        [SerializeField] private AspectRatioFitter aspectFitter;

        private Vector2 basePosition;
        private Vector2 baseScale = Vector2.one;
        private Color baseTint = Color.white;
        private float currentBrightness = 1f;
        private float targetBrightness = 1f;
        private bool isVisible;
        private bool hideOnMotionEnd;

        private bool motionActive;
        private float motionElapsed;
        private AvgLinearMotion activeMotion;

        private RawImage crossfadePrevImage;
        private AspectRatioFitter crossfadePrevFitter;
        private Color crossfadePrevTint = Color.white;
        private bool crossfadeActive;
        private float crossfadeElapsed;
        private float crossfadeDuration;
        private float frontVariantAlpha = 1f;

        public bool IsVisible => isVisible;
        public bool IsAnimating => motionActive || crossfadeActive;
        public Texture CurrentTexture => rawImage != null ? rawImage.texture : null;
        public float CurrentAlpha => canvasGroup != null ? canvasGroup.alpha : 0f;
        public Color CurrentTint => baseTint;
        public bool CurrentFlipX => rawImage != null && rawImage.uvRect.width < 0f;
        public Vector2 CurrentBaseOffset => basePosition;
        public Vector2 CurrentBaseScale => baseScale;
        public Vector2 CurrentOffset => motionRect != null ? motionRect.anchoredPosition : Vector2.zero;
        public Vector2 CurrentScale => motionRect != null
            ? new Vector2(motionRect.localScale.x, motionRect.localScale.y)
            : Vector2.one;

        /// <summary>
        /// 按给定归一化区域 [0..1] 与画布尺寸，计算保持画面不露边的聚焦偏移与放大倍率。
        /// 运行期动画与编辑器预览共用此几何算法。
        /// </summary>
        public static void EvaluateRegionFrame(
            Texture texture,
            Vector2 stageSize,
            Rect normalizedRegion,
            bool clampToViewportBounds,
            out Vector2 offset,
            out Vector2 scale,
            out Vector2 imageSize)
        {
            float stageW = Mathf.Max(1f, stageSize.x);
            float stageH = Mathf.Max(1f, stageSize.y);
            float imgAspect = texture != null && texture.height > 0
                ? texture.width / (float)texture.height
                : stageW / stageH;
            float stageAspect = stageW / stageH;

            float imgW;
            float imgH;
            if (imgAspect >= stageAspect)
            {
                imgH = stageH;
                imgW = stageH * imgAspect;
            }
            else
            {
                imgW = stageW;
                imgH = stageW / Mathf.Max(0.0001f, imgAspect);
            }

            imageSize = new Vector2(imgW, imgH);
            Rect safe = AvgCgRegionZoom.SanitizeRegion(normalizedRegion);
            float scaleX = stageW / Mathf.Max(1f, safe.width * imgW);
            float scaleY = stageH / Mathf.Max(1f, safe.height * imgH);
            float targetScale = Mathf.Clamp(Mathf.Min(scaleX, scaleY), 1f, 8f);

            float cx = safe.x + safe.width * 0.5f;
            float cy = safe.y + safe.height * 0.5f;
            float offsetX = -(cx - 0.5f) * imgW * targetScale;
            float offsetY = -(cy - 0.5f) * imgH * targetScale;

            if (clampToViewportBounds)
            {
                float maxX = Mathf.Max(0f, (imgW * targetScale - stageW) * 0.5f);
                float maxY = Mathf.Max(0f, (imgH * targetScale - stageH) * 0.5f);
                offsetX = Mathf.Clamp(offsetX, -maxX, maxX);
                offsetY = Mathf.Clamp(offsetY, -maxY, maxY);
            }

            offset = new Vector2(offsetX, offsetY);
            scale = new Vector2(targetScale, targetScale);
        }

        public static AvgLinearMotion BuildRegionZoomMotion(
            Texture texture,
            Vector2 stageSize,
            AvgCgRegionZoom zoom,
            bool hasPreviousView,
            Vector2 previousOffset,
            Vector2 previousScale)
        {
            Vector2 fromOffset;
            Vector2 fromScale;
            if (zoom.continueFromCurrent && hasPreviousView)
            {
                fromOffset = previousOffset;
                fromScale = SanitizeScale(previousScale);
            }
            else
            {
                EvaluateRegionFrame(
                    texture,
                    stageSize,
                    AvgCgRegionZoom.SanitizeRegion(zoom.startRegion, fallbackToCenterBox: false),
                    !zoom.allowViewportEdgeGap,
                    out fromOffset,
                    out fromScale,
                    out _);
            }

            EvaluateRegionFrame(
                texture,
                stageSize,
                AvgCgRegionZoom.SanitizeRegion(zoom.endRegion, fallbackToCenterBox: true),
                !zoom.allowViewportEdgeGap,
                out Vector2 toOffset,
                out Vector2 toScale,
                out _);

            return AvgLinearMotion.LinearMove(
                fromOffset,
                toOffset,
                fromScale,
                toScale,
                zoom.duration,
                zoom.ease);
        }

        public void Bind(
            RectTransform motionTarget,
            CanvasGroup group,
            RawImage image,
            AspectRatioFitter fitter)
        {
            motionRect = motionTarget;
            canvasGroup = group;
            rawImage = image;
            aspectFitter = fitter;
        }

        public void SetImmediateHidden()
        {
            motionActive = false;
            hideOnMotionEnd = false;
            isVisible = false;
            currentBrightness = 1f;
            targetBrightness = 1f;
            StopCrossfadeImmediate();
            if (rawImage != null)
            {
                rawImage.texture = null;
                rawImage.enabled = false;
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }

            if (motionRect != null)
            {
                motionRect.anchoredPosition = Vector2.zero;
                motionRect.localScale = Vector3.one;
            }
        }

        public void ApplyTexture(Texture texture, Color tint, bool flipX)
        {
            if (rawImage == null)
            {
                return;
            }

            baseTint = tint;
            if (texture == null)
            {
                rawImage.texture = null;
                rawImage.enabled = false;
                return;
            }

            rawImage.texture = texture;
            rawImage.enabled = true;
            rawImage.uvRect = flipX
                ? new Rect(1f, 0f, -1f, 1f)
                : new Rect(0f, 0f, 1f, 1f);

            if (aspectFitter != null && texture.height > 0)
            {
                aspectFitter.aspectRatio = texture.width / (float)texture.height;
            }

            ApplyTintColor();
        }

        public void Show(
            Texture texture,
            Color tint,
            bool flipX,
            Vector2 offset,
            Vector2 scale,
            AvgLinearMotion motion)
        {
            StopCrossfadeImmediate();
            basePosition = offset;
            baseScale = SanitizeScale(scale);
            isVisible = texture != null;
            hideOnMotionEnd = false;
            ApplyTexture(texture, tint, flipX);

            if (!isVisible)
            {
                SetImmediateHidden();
                return;
            }

            StartMotion(motion, defaultAlpha: 1f);
        }

        /// <summary>
        /// 差分切换：在保持当前位置、缩放、可见性的前提下平滑替换立绘/CG 纹理，不中断正在进行的位移或缩放。
        /// </summary>
        public void SwapVariant(
            Texture newTexture,
            Color tint,
            bool flipX,
            float fadeDuration)
        {
            if (newTexture == null)
            {
                return;
            }

            if (!isVisible || CurrentTexture == null)
            {
                Show(
                    newTexture,
                    tint,
                    flipX,
                    basePosition,
                    baseScale,
                    new AvgLinearMotion
                    {
                        enabled = fadeDuration > 0.01f,
                        duration = Mathf.Max(0.01f, fadeDuration),
                        offsetFrom = Vector2.zero,
                        offsetTo = Vector2.zero,
                        scaleFrom = Vector2.one,
                        scaleTo = Vector2.one,
                        alphaFrom = 0f,
                        alphaTo = 1f,
                        ease = AvgEaseType.Linear
                    });
                return;
            }

            if (CurrentTexture == newTexture &&
                CurrentFlipX == flipX &&
                fadeDuration <= 0.01f)
            {
                baseTint = tint;
                ApplyTintColor();
                return;
            }

            if (fadeDuration <= 0.01f || motionRect == null || rawImage == null)
            {
                StopCrossfadeImmediate();
                ApplyTexture(newTexture, tint, flipX);
                return;
            }

            EnsureCrossfadeBackdrop();
            if (crossfadePrevImage != null)
            {
                crossfadePrevImage.texture = CurrentTexture;
                crossfadePrevImage.uvRect = CurrentFlipX
                    ? new Rect(1f, 0f, -1f, 1f)
                    : new Rect(0f, 0f, 1f, 1f);
                crossfadePrevImage.enabled = true;
                crossfadePrevTint = baseTint;
                if (crossfadePrevFitter != null && CurrentTexture.height > 0)
                {
                    crossfadePrevFitter.aspectRatio =
                        CurrentTexture.width / (float)CurrentTexture.height;
                }
            }

            frontVariantAlpha = 0f;
            crossfadeDuration = Mathf.Max(0.01f, fadeDuration);
            crossfadeElapsed = 0f;
            crossfadeActive = true;
            ApplyTexture(newTexture, tint, flipX);
        }

        public void MoveTo(
            Vector2 offset,
            Vector2 scale,
            Color tint,
            bool flipX,
            AvgLinearMotion motion)
        {
            if (!isVisible)
            {
                return;
            }

            basePosition = offset;
            baseScale = SanitizeScale(scale);
            baseTint = tint;
            if (rawImage != null)
            {
                rawImage.uvRect = flipX
                    ? new Rect(1f, 0f, -1f, 1f)
                    : new Rect(0f, 0f, 1f, 1f);
            }

            ApplyTintColor();
            hideOnMotionEnd = false;
            StartMotion(motion, defaultAlpha: 1f);
        }

        public void Hide(AvgLinearMotion motion)
        {
            if (!isVisible && CurrentAlpha <= 0.001f)
            {
                SetImmediateHidden();
                return;
            }

            isVisible = false;
            hideOnMotionEnd = true;
            if (!motion.enabled || motion.duration <= 0.001f)
            {
                SetImmediateHidden();
                return;
            }

            StartMotion(motion, defaultAlpha: 0f);
        }

        public void SetBrightness(float brightness, bool immediate = false)
        {
            targetBrightness = Mathf.Clamp(brightness, 0.1f, 1f);
            if (immediate)
            {
                currentBrightness = targetBrightness;
                ApplyTintColor();
            }
        }

        public void Tick(float deltaTime, float motionSpeedMultiplier)
        {
            if (!Mathf.Approximately(currentBrightness, targetBrightness))
            {
                currentBrightness = Mathf.MoveTowards(
                    currentBrightness,
                    targetBrightness,
                    deltaTime * 4.5f * Mathf.Max(1f, motionSpeedMultiplier));
                ApplyTintColor();
            }

            if (crossfadeActive)
            {
                crossfadeElapsed += deltaTime * Mathf.Max(1f, motionSpeedMultiplier);
                float fadeT = Mathf.Clamp01(crossfadeElapsed / Mathf.Max(0.001f, crossfadeDuration));
                frontVariantAlpha = fadeT;
                ApplyTintColor();
                if (fadeT >= 1f)
                {
                    StopCrossfadeImmediate();
                }
            }

            if (!motionActive)
            {
                return;
            }

            motionElapsed += deltaTime * Mathf.Max(1f, motionSpeedMultiplier);
            float duration = Mathf.Max(0.0001f, activeMotion.duration);
            if (motionElapsed >= duration)
            {
                CompleteMotion();
                return;
            }

            float eased = activeMotion.EvaluateProgress(motionElapsed / duration);
            ApplyMotionValues(eased);
        }

        public void CompleteMotion()
        {
            StopCrossfadeImmediate();

            if (motionActive)
            {
                motionActive = false;
                ApplyMotionValues(1f);
            }

            if (!Mathf.Approximately(currentBrightness, targetBrightness))
            {
                currentBrightness = targetBrightness;
                ApplyTintColor();
            }

            if (hideOnMotionEnd)
            {
                SetImmediateHidden();
            }
        }

        private void StartMotion(AvgLinearMotion motion, float defaultAlpha)
        {
            activeMotion = motion;
            if (!motion.enabled || motion.duration <= 0.001f)
            {
                motionActive = false;
                if (motionRect != null)
                {
                    motionRect.anchoredPosition = basePosition + motion.offsetTo;
                    Vector2 endScale = motion.scaleTo == Vector2.zero
                        ? baseScale
                        : Vector2.Scale(baseScale, motion.scaleTo);
                    motionRect.localScale = new Vector3(endScale.x, endScale.y, 1f);
                }

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = motion.enabled ? motion.alphaTo : defaultAlpha;
                }

                if (hideOnMotionEnd)
                {
                    SetImmediateHidden();
                }

                return;
            }

            motionActive = true;
            motionElapsed = 0f;
            ApplyMotionValues(0f);
        }

        private void ApplyMotionValues(float t)
        {
            if (motionRect != null)
            {
                Vector2 offset = Vector2.LerpUnclamped(
                    activeMotion.offsetFrom,
                    activeMotion.offsetTo,
                    t);
                Vector2 fromScale = SanitizeScale(activeMotion.scaleFrom);
                Vector2 toScale = SanitizeScale(activeMotion.scaleTo);
                Vector2 animScale = Vector2.LerpUnclamped(fromScale, toScale, t);
                Vector2 finalScale = Vector2.Scale(baseScale, animScale);

                motionRect.anchoredPosition = basePosition + offset;
                motionRect.localScale = new Vector3(finalScale.x, finalScale.y, 1f);
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = Mathf.Clamp01(
                    Mathf.LerpUnclamped(activeMotion.alphaFrom, activeMotion.alphaTo, t));
            }
        }

        private void EnsureCrossfadeBackdrop()
        {
            if (crossfadePrevImage != null || motionRect == null)
            {
                return;
            }

            GameObject backObj = new GameObject(
                "CrossfadePrevGraphic",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(RawImage),
                typeof(AspectRatioFitter));
            RectTransform rect = backObj.GetComponent<RectTransform>();
            rect.SetParent(motionRect, false);
            rect.SetSiblingIndex(0);
            if (rawImage != null)
            {
                RectTransform frontRect = rawImage.rectTransform;
                rect.anchorMin = frontRect.anchorMin;
                rect.anchorMax = frontRect.anchorMax;
                rect.pivot = frontRect.pivot;
                rect.offsetMin = frontRect.offsetMin;
                rect.offsetMax = frontRect.offsetMax;
            }
            else
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }

            crossfadePrevImage = backObj.GetComponent<RawImage>();
            crossfadePrevImage.raycastTarget = false;
            crossfadePrevImage.enabled = false;

            crossfadePrevFitter = backObj.GetComponent<AspectRatioFitter>();
            crossfadePrevFitter.aspectMode = aspectFitter != null
                ? aspectFitter.aspectMode
                : AspectRatioFitter.AspectMode.FitInParent;
            crossfadePrevFitter.aspectRatio = 1f;
        }

        private void StopCrossfadeImmediate()
        {
            crossfadeActive = false;
            frontVariantAlpha = 1f;
            if (crossfadePrevImage != null)
            {
                crossfadePrevImage.texture = null;
                crossfadePrevImage.enabled = false;
            }

            ApplyTintColor();
        }

        private void ApplyTintColor()
        {
            if (rawImage != null)
            {
                rawImage.color = new Color(
                    baseTint.r * currentBrightness,
                    baseTint.g * currentBrightness,
                    baseTint.b * currentBrightness,
                    baseTint.a * frontVariantAlpha);
            }

            if (crossfadePrevImage != null && crossfadePrevImage.enabled)
            {
                crossfadePrevImage.color = new Color(
                    crossfadePrevTint.r * currentBrightness,
                    crossfadePrevTint.g * currentBrightness,
                    crossfadePrevTint.b * currentBrightness,
                    crossfadePrevTint.a);
            }
        }

        private static Vector2 SanitizeScale(Vector2 scale)
        {
            return new Vector2(
                Mathf.Approximately(scale.x, 0f) ? 1f : scale.x,
                Mathf.Approximately(scale.y, 0f) ? 1f : scale.y);
        }
    }
}
