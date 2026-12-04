using System;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.AVG
{
    /// <summary>
    /// 舞台黑色四向过渡层控制器：
    /// 挂载于 StageRoot 之上、所有 UI 层（DialogueBox / ControlBar / Log）之下。
    /// 支持从上/下/左/右四个方向滑入遮蔽、滑出揭开、单步扫屏转场，以及跨步保持遮蔽状态。
    /// 可与背景 CG / 角色立绘动画叠加并行播放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvgCurtainTransitionView : MonoBehaviour
    {
        private const float FeatherOverlapPx = 2f;

        [SerializeField] private RectTransform containerRect;
        [SerializeField] private RectTransform curtainBody;
        [SerializeField] private RawImage leftFeather;
        [SerializeField] private RawImage rightFeather;
        [SerializeField] private RawImage topFeather;
        [SerializeField] private RawImage bottomFeather;

        private enum MotionPhase
        {
            Idle = 0,
            SingleSlide = 1,
            WipeIn = 2,
            WipeHold = 3,
            WipeOut = 4
        }

        private MotionPhase phase;
        private float phaseElapsed;
        private float slideDuration;
        private float holdDuration;
        private AvgEaseType easeType;
        private Vector2 startPos;
        private Vector2 endPos;
        private Vector2 wipeExitTarget;
        private bool endVisible;
        private bool isCovered;
        private bool midpointTriggered;
        private Action onWipeCoveredCallback;

        public bool IsAnimating => phase != MotionPhase.Idle;
        public bool IsCovered => isCovered;

        public void Bind(
            RectTransform rootRect,
            RectTransform bodyRect,
            RawImage left,
            RawImage right,
            RawImage top,
            RawImage bottom)
        {
            containerRect = rootRect;
            curtainBody = bodyRect;
            leftFeather = left;
            rightFeather = right;
            topFeather = top;
            bottomFeather = bottom;
        }

        public static AvgCurtainTransitionView BuildUnderCanvas(Transform canvasTransform, int siblingIndex)
        {
            if (canvasTransform == null)
            {
                return null;
            }

            GameObject overlayObj = new GameObject(
                "StageCurtainOverlay",
                typeof(RectTransform),
                typeof(RectMask2D));
            RectTransform overlayRect = overlayObj.GetComponent<RectTransform>();
            overlayRect.SetParent(canvasTransform, false);
            overlayRect.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, canvasTransform.childCount));
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            GameObject bodyObj = new GameObject(
                "CurtainBody",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            RectTransform bodyRect = bodyObj.GetComponent<RectTransform>();
            bodyRect.SetParent(overlayRect, false);
            bodyRect.anchorMin = new Vector2(0.5f, 0.5f);
            bodyRect.anchorMax = new Vector2(0.5f, 0.5f);
            bodyRect.pivot = new Vector2(0.5f, 0.5f);
            bodyRect.anchoredPosition = Vector2.zero;
            bodyRect.sizeDelta = new Vector2(
                AvgStoryPlayerFactory.ReferenceWidth,
                AvgStoryPlayerFactory.ReferenceHeight);

            Image bodyImg = bodyObj.GetComponent<Image>();
            bodyImg.color = Color.black;
            bodyImg.raycastTarget = false;

            Texture2D horizTex = SceneTransitionOverlay.GetOrCreateFeatherTexture(vertical: false);
            Texture2D vertTex = SceneTransitionOverlay.GetOrCreateFeatherTexture(vertical: true);

            RawImage left = CreateEdge(bodyRect, "LeftFeather", horizTex, AvgCurtainDirection.Left);
            RawImage right = CreateEdge(bodyRect, "RightFeather", horizTex, AvgCurtainDirection.Right);
            RawImage top = CreateEdge(bodyRect, "TopFeather", vertTex, AvgCurtainDirection.Top);
            RawImage bottom = CreateEdge(bodyRect, "BottomFeather", vertTex, AvgCurtainDirection.Bottom);

            AvgCurtainTransitionView view = overlayObj.AddComponent<AvgCurtainTransitionView>();
            view.Bind(overlayRect, bodyRect, left, right, top, bottom);
            view.ResetImmediate();
            return view;
        }

        private static RawImage CreateEdge(
            RectTransform parent,
            string edgeName,
            Texture2D texture,
            AvgCurtainDirection side)
        {
            GameObject edgeObj = new GameObject(
                edgeName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(RawImage));
            RectTransform rect = edgeObj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            RawImage raw = edgeObj.GetComponent<RawImage>();
            raw.texture = texture;
            raw.color = Color.white;
            raw.raycastTarget = false;

            switch (side)
            {
                case AvgCurtainDirection.Left:
                    rect.anchorMin = new Vector2(0f, 0f);
                    rect.anchorMax = new Vector2(0f, 1f);
                    rect.pivot = new Vector2(1f, 0.5f);
                    rect.anchoredPosition = new Vector2(FeatherOverlapPx, 0f);
                    rect.sizeDelta = new Vector2(SceneTransitionOverlay.FeatherWidth + FeatherOverlapPx, 0f);
                    raw.uvRect = new Rect(0f, 0f, 1f, 1f);
                    break;

                case AvgCurtainDirection.Right:
                    rect.anchorMin = new Vector2(1f, 0f);
                    rect.anchorMax = new Vector2(1f, 1f);
                    rect.pivot = new Vector2(0f, 0.5f);
                    rect.anchoredPosition = new Vector2(-FeatherOverlapPx, 0f);
                    rect.sizeDelta = new Vector2(SceneTransitionOverlay.FeatherWidth + FeatherOverlapPx, 0f);
                    raw.uvRect = new Rect(1f, 0f, -1f, 1f);
                    break;

                case AvgCurtainDirection.Top:
                    rect.anchorMin = new Vector2(0f, 1f);
                    rect.anchorMax = new Vector2(1f, 1f);
                    rect.pivot = new Vector2(0.5f, 0f);
                    rect.anchoredPosition = new Vector2(0f, -FeatherOverlapPx);
                    rect.sizeDelta = new Vector2(0f, SceneTransitionOverlay.FeatherWidth + FeatherOverlapPx);
                    raw.uvRect = new Rect(0f, 1f, 1f, -1f);
                    break;

                case AvgCurtainDirection.Bottom:
                    rect.anchorMin = new Vector2(0f, 0f);
                    rect.anchorMax = new Vector2(1f, 0f);
                    rect.pivot = new Vector2(0.5f, 1f);
                    rect.anchoredPosition = new Vector2(0f, FeatherOverlapPx);
                    rect.sizeDelta = new Vector2(0f, SceneTransitionOverlay.FeatherWidth + FeatherOverlapPx);
                    raw.uvRect = new Rect(0f, 0f, 1f, 1f);
                    break;
            }

            return raw;
        }

        public void ResetImmediate()
        {
            phase = MotionPhase.Idle;
            phaseElapsed = 0f;
            isCovered = false;
            onWipeCoveredCallback = null;
            midpointTriggered = false;
            if (curtainBody != null)
            {
                curtainBody.anchoredPosition = Vector2.zero;
                curtainBody.gameObject.SetActive(false);
            }
        }

        public void Play(AvgBlackCurtainTransition transition, Action onCoveredMidpoint = null)
        {
            if (curtainBody == null)
            {
                onCoveredMidpoint?.Invoke();
                return;
            }

            if (transition.action == AvgCurtainAction.Keep)
            {
                return;
            }

            Vector2 size = ResolveContainerSize();
            curtainBody.sizeDelta = size;
            float feather = Mathf.Max(0f, transition.featherWidth);
            ApplyFeatherSize(feather);

            slideDuration = transition.duration > 0.001f ? transition.duration : 0.45f;
            holdDuration = Mathf.Max(0f, transition.holdDuration);
            easeType = transition.ease;
            phaseElapsed = 0f;

            switch (transition.action)
            {
                case AvgCurtainAction.SlideIn:
                    curtainBody.gameObject.SetActive(true);
                    startPos = OffscreenOffset(transition.direction, size, feather);
                    endPos = Vector2.zero;
                    curtainBody.anchoredPosition = startPos;
                    phase = MotionPhase.SingleSlide;
                    endVisible = true;
                    isCovered = true;
                    onWipeCoveredCallback = null;
                    break;

                case AvgCurtainAction.SlideOut:
                    curtainBody.gameObject.SetActive(true);
                    startPos = Vector2.zero;
                    endPos = OffscreenOffset(transition.direction, size, feather);
                    curtainBody.anchoredPosition = startPos;
                    phase = MotionPhase.SingleSlide;
                    endVisible = false;
                    isCovered = false;
                    onWipeCoveredCallback = null;
                    break;

                case AvgCurtainAction.WipeThrough:
                    curtainBody.gameObject.SetActive(true);
                    startPos = OffscreenOffset(transition.direction, size, feather);
                    endPos = Vector2.zero;
                    wipeExitTarget = OffscreenOffset(transition.exitDirection, size, feather);
                    curtainBody.anchoredPosition = startPos;
                    phase = MotionPhase.WipeIn;
                    endVisible = false;
                    isCovered = false;
                    midpointTriggered = false;
                    onWipeCoveredCallback = onCoveredMidpoint;
                    break;
            }
        }

        public void Tick(float deltaTime, float motionSpeedMultiplier)
        {
            if (phase == MotionPhase.Idle || curtainBody == null)
            {
                return;
            }

            float dt = deltaTime * Mathf.Max(1f, motionSpeedMultiplier);
            phaseElapsed += dt;

            switch (phase)
            {
                case MotionPhase.SingleSlide:
                {
                    float t = Mathf.Clamp01(phaseElapsed / Mathf.Max(0.001f, slideDuration));
                    float eased = EvaluateEase(t);
                    curtainBody.anchoredPosition = Vector2.LerpUnclamped(startPos, endPos, eased);
                    if (t >= 1f)
                    {
                        curtainBody.anchoredPosition = endPos;
                        curtainBody.gameObject.SetActive(endVisible);
                        phase = MotionPhase.Idle;
                    }

                    break;
                }

                case MotionPhase.WipeIn:
                {
                    float t = Mathf.Clamp01(phaseElapsed / Mathf.Max(0.001f, slideDuration));
                    float eased = EvaluateEase(t);
                    curtainBody.anchoredPosition = Vector2.LerpUnclamped(startPos, Vector2.zero, eased);
                    if (t >= 1f)
                    {
                        curtainBody.anchoredPosition = Vector2.zero;
                        TriggerMidpointOnce();
                        if (holdDuration > 0.001f)
                        {
                            phase = MotionPhase.WipeHold;
                            phaseElapsed = 0f;
                        }
                        else
                        {
                            phase = MotionPhase.WipeOut;
                            phaseElapsed = 0f;
                        }
                    }

                    break;
                }

                case MotionPhase.WipeHold:
                {
                    if (phaseElapsed >= holdDuration)
                    {
                        phase = MotionPhase.WipeOut;
                        phaseElapsed = 0f;
                    }

                    break;
                }

                case MotionPhase.WipeOut:
                {
                    float t = Mathf.Clamp01(phaseElapsed / Mathf.Max(0.001f, slideDuration));
                    float eased = EvaluateEase(t);
                    curtainBody.anchoredPosition = Vector2.LerpUnclamped(Vector2.zero, wipeExitTarget, eased);
                    if (t >= 1f)
                    {
                        curtainBody.anchoredPosition = wipeExitTarget;
                        curtainBody.gameObject.SetActive(false);
                        phase = MotionPhase.Idle;
                    }

                    break;
                }
            }
        }

        public void CompleteAnimation()
        {
            if (phase == MotionPhase.Idle)
            {
                return;
            }

            if (phase == MotionPhase.WipeIn || phase == MotionPhase.WipeHold)
            {
                TriggerMidpointOnce();
            }

            if (curtainBody != null)
            {
                Vector2 finalPos = phase == MotionPhase.SingleSlide ? endPos : wipeExitTarget;
                curtainBody.anchoredPosition = finalPos;
                curtainBody.gameObject.SetActive(endVisible);
            }

            phase = MotionPhase.Idle;
            phaseElapsed = 0f;
        }

        private void TriggerMidpointOnce()
        {
            if (midpointTriggered)
            {
                return;
            }

            midpointTriggered = true;
            Action callback = onWipeCoveredCallback;
            onWipeCoveredCallback = null;
            callback?.Invoke();
        }

        private float EvaluateEase(float t)
        {
            float clamped = Mathf.Clamp01(t);
            switch (easeType)
            {
                case AvgEaseType.EaseOutCubic:
                    float inv = 1f - clamped;
                    return 1f - inv * inv * inv;
                case AvgEaseType.EaseInOutSine:
                    return 0.5f - 0.5f * Mathf.Cos(clamped * Mathf.PI);
                default:
                    return clamped;
            }
        }

        private Vector2 ResolveContainerSize()
        {
            if (containerRect != null)
            {
                Canvas.ForceUpdateCanvases();
                Vector2 rectSize = containerRect.rect.size;
                if (rectSize.x > 10f && rectSize.y > 10f)
                {
                    return new Vector2(
                        Mathf.Max(AvgStoryPlayerFactory.ReferenceWidth, rectSize.x),
                        Mathf.Max(AvgStoryPlayerFactory.ReferenceHeight, rectSize.y));
                }
            }

            return new Vector2(
                AvgStoryPlayerFactory.ReferenceWidth,
                AvgStoryPlayerFactory.ReferenceHeight);
        }

        private void ApplyFeatherSize(float featherWidth)
        {
            bool show = featherWidth > 1f;
            ConfigureFeatherRect(leftFeather, show, isHorizontal: true, featherWidth);
            ConfigureFeatherRect(rightFeather, show, isHorizontal: true, featherWidth);
            ConfigureFeatherRect(topFeather, show, isHorizontal: false, featherWidth);
            ConfigureFeatherRect(bottomFeather, show, isHorizontal: false, featherWidth);
        }

        private static void ConfigureFeatherRect(
            RawImage raw,
            bool active,
            bool isHorizontal,
            float featherWidth)
        {
            if (raw == null)
            {
                return;
            }

            raw.gameObject.SetActive(active);
            if (!active)
            {
                return;
            }

            RectTransform rect = raw.rectTransform;
            rect.sizeDelta = isHorizontal
                ? new Vector2(featherWidth + FeatherOverlapPx, 0f)
                : new Vector2(0f, featherWidth + FeatherOverlapPx);
        }

        private static Vector2 OffscreenOffset(
            AvgCurtainDirection dir,
            Vector2 containerSize,
            float featherWidth)
        {
            float xDist = containerSize.x + featherWidth;
            float yDist = containerSize.y + featherWidth;
            switch (dir)
            {
                case AvgCurtainDirection.Left:
                    return new Vector2(-xDist, 0f);
                case AvgCurtainDirection.Right:
                    return new Vector2(xDist, 0f);
                case AvgCurtainDirection.Top:
                    return new Vector2(0f, yDist);
                default:
                    return new Vector2(0f, -yDist);
            }
        }
    }
}
