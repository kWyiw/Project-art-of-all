using System;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 获取卡牌时的飞行动画：
    /// 从商店/奖励/事件/图鉴等交互点起飞，沿带 3D 透视倾角的弧线飞入目标位置——
    /// 装配栏展开时精准落入对应槽位并触发落地微弹与高光；
    /// 装配栏收起时自动飞入底部抽屉把手（DrawerHandleTab）并触发把手弹性脉冲反馈。
    /// </summary>
    public sealed class CardAcquireFlight : MonoBehaviour
    {
        private const float PopDuration = 0.12f;
        private const float FlightDuration = 0.34f;
        private const float TotalFlightTime = PopDuration + FlightDuration;
        private const float HandlePulseDuration = 0.22f;

        private RectTransform flightRoot;
        private RectTransform cardRect;
        private CanvasGroup cardGroup;
        private CardPerspectiveRig perspectiveRig;
        private RectTransform shadowRect;
        private Image shadowImage;

        private Vector3 startWorld;
        private Vector3 launchPeakWorld;
        private Vector3 arcControlOffsetWorld;
        private Func<bool> isCollapsedProvider;
        private Func<Vector3> slotCenterProvider;
        private Func<RectTransform> handleTargetProvider;
        private Action<bool> onArrivedCallback;

        private float delayRemaining;
        private float elapsed;
        private bool arrived;
        private float handlePulseElapsed = -1f;
        private RectTransform pulsingHandleRect;
        private Image pulsingGripImage;
        private Color originalGripColor;
        private bool hasOriginalGripColor;
        private float cardWidth;
        private float cardHeight;

        public static CardAcquireFlight Spawn(
            RectTransform overlayLayer,
            CardDefinition card,
            Font font,
            Color plateColor,
            float width,
            float height,
            float faceScale,
            Vector3 startWorldPos,
            float staggerDelay,
            Func<bool> isCollapsed,
            Func<Vector3> slotCenter,
            Func<RectTransform> handleTarget,
            Action<bool> onArrived)
        {
            if (overlayLayer == null || card == null)
            {
                onArrived?.Invoke(isCollapsed != null && isCollapsed());
                return null;
            }

            GameObject rootObj = new GameObject("CardAcquireFlight_" + card.Id, typeof(RectTransform));
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.SetParent(overlayLayer, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.SetAsLastSibling();

            CardAcquireFlight flight = rootObj.AddComponent<CardAcquireFlight>();
            flight.Initialize(
                rootRect,
                card,
                font,
                plateColor,
                width,
                height,
                faceScale,
                startWorldPos,
                staggerDelay,
                isCollapsed,
                slotCenter,
                handleTarget,
                onArrived);
            return flight;
        }

        private void Initialize(
            RectTransform rootRect,
            CardDefinition card,
            Font font,
            Color plateColor,
            float width,
            float height,
            float faceScale,
            Vector3 startWorldPos,
            float staggerDelay,
            Func<bool> isCollapsed,
            Func<Vector3> slotCenter,
            Func<RectTransform> handleTarget,
            Action<bool> onArrived)
        {
            flightRoot = rootRect;
            startWorld = startWorldPos;
            delayRemaining = Mathf.Max(0f, staggerDelay);
            isCollapsedProvider = isCollapsed;
            slotCenterProvider = slotCenter;
            handleTargetProvider = handleTarget;
            onArrivedCallback = onArrived;
            cardWidth = Mathf.Max(40f, width);
            cardHeight = Mathf.Max(50f, height);

            // 1. 悬浮软投影（放于飞行卡面正后方）
            GameObject shadowObj = new GameObject("FlightShadow", typeof(RectTransform), typeof(Image));
            shadowRect = shadowObj.GetComponent<RectTransform>();
            shadowRect.SetParent(flightRoot, false);
            shadowRect.anchorMin = new Vector2(0.5f, 0.5f);
            shadowRect.anchorMax = new Vector2(0.5f, 0.5f);
            shadowRect.pivot = new Vector2(0.5f, 0.5f);
            shadowRect.sizeDelta = new Vector2(cardWidth + 10f, cardHeight + 10f);
            shadowImage = shadowObj.GetComponent<Image>();
            shadowImage.color = new Color(0f, 0f, 0f, 0f);
            shadowImage.raycastTarget = false;

            // 2. 复用统一卡面构建飞行卡（去槽位色遮罩以呈现完整清晰卡图）
            CardFaceOptions opts = CardFaceOptions.DefaultDragGhost(
                "AcquireCardVisual",
                cardWidth,
                cardHeight,
                plateColor,
                new Color(0.07f, 0.08f, 0.10f, 1f),
                alpha: 1f);
            opts.Scale = faceScale > 0f ? faceScale : 1f;
            CardFaceParts face = CardFaceBuilder.Build(flightRoot, card, font, opts);
            cardRect = face.Rect;
            cardGroup = face.Group;
            if (cardGroup != null)
            {
                cardGroup.alpha = 0f;
                cardGroup.blocksRaycasts = false;
                cardGroup.interactable = false;
            }

            Transform scrim = cardRect.Find("ArtScrim");
            if (scrim != null)
            {
                Image scrimImg = scrim.GetComponent<Image>();
                if (scrimImg != null)
                {
                    scrimImg.enabled = false;
                }
            }

            perspectiveRig = cardRect.gameObject.AddComponent<CardPerspectiveRig>();
            perspectiveRig.Initialize(cardRect, null);

            // 起飞瞬间轻抬蓄力，随后沿流线型弧线一路加速扎入目标槽位/拉手
            Vector3 upOffset = flightRoot.TransformVector(new Vector3(0f, 42f, 0f));
            launchPeakWorld = startWorld + upOffset;

            Vector3 previewDest = ResolveTargetWorld(out _);
            Vector3 deltaLocal = flightRoot.InverseTransformVector(previewDest - startWorld);
            float sideSign = deltaLocal.x >= 0f ? -1f : 1f;
            float sideArc = Mathf.Clamp(Mathf.Abs(deltaLocal.x) * 0.10f, 18f, 56f) * sideSign;
            arcControlOffsetWorld = flightRoot.TransformVector(new Vector3(sideArc, 58f, 0f));

            cardRect.position = startWorld;
            cardRect.localScale = Vector3.one * 0.55f;
            shadowRect.position = startWorld;
            shadowRect.localScale = Vector3.one * 0.55f;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (handlePulseElapsed >= 0f)
            {
                TickHandlePulse(dt);
                return;
            }

            if (arrived)
            {
                Destroy(gameObject);
                return;
            }

            if (delayRemaining > 0f)
            {
                delayRemaining -= dt;
                return;
            }

            elapsed += dt;
            Vector3 destWorld = ResolveTargetWorld(out bool toHandle);

            if (elapsed <= PopDuration)
            {
                float t = Mathf.Clamp01(elapsed / PopDuration);
                float inv = 1f - t;
                float eased = 1f - inv * inv * inv;
                Vector3 pos = Vector3.Lerp(startWorld, launchPeakWorld, eased);
                float scale = Mathf.Lerp(0.55f, 1.14f, eased);
                Vector3 angles = new Vector3(
                    Mathf.Lerp(-16f, -8f, eased),
                    Mathf.Lerp(10f, 4f, eased),
                    Mathf.Lerp(-6f, 0f, eased));

                ApplyPose(pos, scale, angles, eased, 0.34f * eased);
                return;
            }

            float flyT = Mathf.Clamp01((elapsed - PopDuration) / FlightDuration);
            // 起飞后持续加速的非线性曲线（EaseIn 二/三次混合），速度一路递增扎入槽位/拉手
            float moveT = flyT * flyT * (0.35f + 0.65f * flyT);
            Vector3 ctrlWorld = (launchPeakWorld + destWorld) * 0.5f + arcControlOffsetWorld;
            Vector3 p01 = Vector3.Lerp(launchPeakWorld, ctrlWorld, moveT);
            Vector3 p12 = Vector3.Lerp(ctrlWorld, destWorld, moveT);
            Vector3 curPos = Vector3.Lerp(p01, p12, moveT);

            // 倾角随速度增强，临近触地最后瞬间收正衔接落地微弹
            Vector3 tangentLocal = flightRoot.InverseTransformVector(p12 - p01);
            float speedFactor = Mathf.Clamp01(flyT * 1.4f);
            float landStraighten = 1f - Mathf.SmoothStep(0.82f, 1f, flyT);
            float tiltWeight = speedFactor * landStraighten;
            float yaw = Mathf.Clamp(tangentLocal.x * 0.030f, -15f, 15f) * tiltWeight;
            float pitch = Mathf.Clamp(-tangentLocal.y * 0.022f, -14f, 14f) * tiltWeight;
            float roll = Mathf.Clamp(-tangentLocal.x * 0.014f, -9f, 9f) * tiltWeight;

            float targetScale;
            float alpha;
            float shadowAlpha;
            if (toHandle)
            {
                // 飞向关闭态把手：加速俯冲并收束缩小钻入把手
                float shrinkT = flyT * flyT;
                targetScale = Mathf.Lerp(1.14f, 0.24f, shrinkT);
                alpha = flyT < 0.82f ? 1f : Mathf.Clamp01(1f - (flyT - 0.82f) / 0.18f);
                shadowAlpha = 0.30f * (1f - moveT);
                pitch += 14f * shrinkT;
            }
            else
            {
                targetScale = Mathf.Lerp(1.14f, 1.0f, moveT);
                alpha = 1f;
                shadowAlpha = 0.32f * (1f - moveT * 0.85f);
            }

            ApplyPose(curPos, targetScale, new Vector3(pitch, yaw, roll), alpha, shadowAlpha);

            if (flyT >= 1f)
            {
                CompleteFlight(toHandle);
            }
        }

        private void ApplyPose(Vector3 worldPos, float scale, Vector3 angles, float alpha, float shadowAlpha)
        {
            if (cardRect != null)
            {
                cardRect.position = worldPos;
                cardRect.localScale = new Vector3(scale, scale, 1f);
            }

            if (cardGroup != null)
            {
                cardGroup.alpha = alpha;
            }

            perspectiveRig?.SetAngles(angles);

            if (shadowRect != null && shadowImage != null)
            {
                Vector3 shadowOff = flightRoot.TransformVector(new Vector3(8f, -14f, 0f));
                shadowRect.position = worldPos + shadowOff;
                shadowRect.localScale = new Vector3(scale * 0.96f, scale * 0.96f, 1f);
                Color sc = shadowImage.color;
                sc.a = shadowAlpha;
                shadowImage.color = sc;
            }
        }

        private void CompleteFlight(bool toHandle)
        {
            arrived = true;
            if (cardRect != null)
            {
                cardRect.gameObject.SetActive(false);
            }

            if (shadowRect != null)
            {
                shadowRect.gameObject.SetActive(false);
            }

            Action<bool> cb = onArrivedCallback;
            onArrivedCallback = null;
            cb?.Invoke(toHandle);

            if (toHandle)
            {
                pulsingHandleRect = handleTargetProvider != null ? handleTargetProvider() : null;
                if (pulsingHandleRect != null)
                {
                    Transform grip = pulsingHandleRect.Find("GripAccent");
                    pulsingGripImage = grip != null ? grip.GetComponent<Image>() : null;
                    if (pulsingGripImage != null)
                    {
                        originalGripColor = pulsingGripImage.color;
                        hasOriginalGripColor = true;
                    }

                    handlePulseElapsed = 0f;
                    return;
                }
            }

            Destroy(gameObject);
        }

        private void TickHandlePulse(float dt)
        {
            handlePulseElapsed += dt;
            float t = Mathf.Clamp01(handlePulseElapsed / HandlePulseDuration);
            float bump = 1f + 0.24f * Mathf.Sin(t * Mathf.PI);
            if (pulsingHandleRect != null)
            {
                pulsingHandleRect.localScale = new Vector3(bump, bump, 1f);
            }

            if (pulsingGripImage != null && hasOriginalGripColor)
            {
                pulsingGripImage.color = Color.Lerp(Color.white, originalGripColor, t);
            }

            if (t >= 1f)
            {
                ResetHandlePulseVisual();
                Destroy(gameObject);
            }
        }

        private Vector3 ResolveTargetWorld(out bool toHandle)
        {
            toHandle = isCollapsedProvider != null && isCollapsedProvider();
            if (toHandle)
            {
                RectTransform handleRect = handleTargetProvider != null ? handleTargetProvider() : null;
                if (handleRect != null)
                {
                    return handleRect.TransformPoint(handleRect.rect.center);
                }
            }

            return slotCenterProvider != null ? slotCenterProvider() : startWorld;
        }

        private void ResetHandlePulseVisual()
        {
            if (pulsingHandleRect != null)
            {
                pulsingHandleRect.localScale = Vector3.one;
                pulsingHandleRect = null;
            }

            if (pulsingGripImage != null && hasOriginalGripColor)
            {
                pulsingGripImage.color = originalGripColor;
                pulsingGripImage = null;
                hasOriginalGripColor = false;
            }
        }

        public void CancelWithoutCallback()
        {
            ResetHandlePulseVisual();
            arrived = true;
            onArrivedCallback = null;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            ResetHandlePulseVisual();
            if (!arrived)
            {
                arrived = true;
                Action<bool> cb = onArrivedCallback;
                onArrivedCallback = null;
                cb?.Invoke(isCollapsedProvider != null && isCollapsedProvider());
            }
        }
    }
}
