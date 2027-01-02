using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 装配栏单张卡牌的全生命周期动效控制器：
    /// 1. 选中浮起 + 3D 空间悬浮飘动 + 鼠标视差微倾 + 动态投影；
    /// 2. 未选中其余卡牌的暗色遮罩淡入淡出；
    /// 3. 拖拽起拖浮起 + 悬浮平面高速跟随与速度驱动 3D 惯性倾角；
    /// 4. 拖拽影响其他卡牌时的实时让位/跨行预览位移；
    /// 5. Refresh 后的 UID 快照 FLIP 平滑落位；
    /// 6. 无法移动时先飞回原位、抵达后闪两次红色遮罩的拒绝对话反馈。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CardBandCardMotion : MonoBehaviour
    {
        public enum MotionState
        {
            Resting = 0,
            SelectedFloat = 1,
            Dragging = 2,
            PreviewDisplaced = 3,
            Settling = 4,
            FlyBack = 5
        }

        private const float SelectLiftHeight = 26f;
        private const float SelectScale = 1.17f;
        private const float SelectBobAmpY = 3.6f;
        private const float SelectBobFreq = 2.5f;
        private const float SelectTiltWavePitch = 3.8f;
        private const float SelectTiltWaveYaw = 4.6f;
        private const float SelectCursorPitchMax = 9.5f;
        private const float SelectCursorYawMax = 11.5f;

        private const float DragScale = 1.14f;
        private const float DragSellScale = 1.05f;
        private const float DragLiftHeight = 14f;
        private const float DragMaxPitch = 13.5f;
        private const float DragMaxYaw = 15.5f;
        private const float DragMaxRoll = 10.5f;

        private const float PreviewLiftHeight = 9f;
        private const float PreviewScale = 1.04f;
        private const float PreviewCrossRowScale = 1.06f;

        private const float SettleDuration = 0.20f;
        private const float FlyBackDuration = 0.22f;
        private const float FlyBackArcHeight = 18f;

        private const float FlashPulseDuration = 0.115f;
        private const float FlashPulseGap = 0.045f;
        private const float FlashTotalDuration = FlashPulseDuration * 2f + FlashPulseGap;
        private const float FlashPeakAlpha = 0.60f;
        private const float FlashShakeAmpX = 5.5f;

        private static readonly Color DimOverlayColor = new Color(0.04f, 0.05f, 0.07f, 1f);
        private static readonly Color RejectRedColor = new Color(0.90f, 0.18f, 0.16f, 1f);
        private static readonly Color AcquireGoldColor = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color AcquireWhiteColor = new Color(1.00f, 0.99f, 0.94f, 1f);
        private static readonly string[] RowBackgroundSiblingNames =
        {
            "SlotTrack",
            "LockedWingLeft",
            "LockedWingRight",
            "BattleExpandAnimOverlay"
        };
        private const float AcquireLandPopDuration = 0.24f;

        private RectTransform rect;
        private RectTransform homeRow;
        private RectTransform floatingLayer;
        private CardPerspectiveRig perspectiveRig;

        private RectTransform shadowRoot;
        private Image shadowOuterImage;
        private Image shadowInnerImage;
        private Image dimOverlayImage;
        private Image rejectFlashImage;
        private Image artScrimImage;
        private Color artScrimBaseColor;
        private float artScrimBaseAlpha;
        private float currentScrimAlpha;
        private CardCrackPreviewGraphic crackPreviewGraphic;
        private float targetCrackProgress;
        private float currentCrackProgress;

        private int cardUid;
        private bool inBattle;
        private Vector2 homeAnchoredPos;
        private int homeSiblingIndex;
        private float cardWidth = 100f;
        private float cardHeight = 135f;

        private MotionState state = MotionState.Resting;
        private float stateTime;
        private float floatPhaseSeed;

        // 视觉状态（中心锚定插值，统一驱动位置、缩放、3D 倾角与投影）
        private Vector3 currentVisualCenterWorld;
        private bool hasVisualCenter;
        private float currentScale = 1f;
        private float currentElevation;
        private Vector3 currentAngles;

        // 暗色遮罩与红闪状态（红闪独立于主状态，确保落地归队后仍可在原位稳定闪烁两次）
        private float targetDimAlpha;
        private float currentDimAlpha;
        private float rejectFlashElapsed = -1f;
        private float rejectShakeOffsetX;
        private float acquirePopElapsed = -1f;
        private Color acquirePopFlashColor = AcquireWhiteColor;
        private bool acquireHidden;

        // 拖拽状态
        private Vector3 dragTargetCenterWorld;
        private Vector3 dragLastCenterWorld;
        private Vector2 dragSmoothedVelocity;
        private bool dragOverSellZone;

        // 预览位移状态
        private bool previewActive;
        private bool previewCrossRow;
        private RectTransform previewTargetRow;
        private Vector2 previewTargetAnchoredPos;
        private bool previewReturning;

        // FLIP 落位状态
        private Vector3 settleStartCenterWorld;
        private float settleStartScale;
        private Vector3 settleStartAngles;
        private float settleElapsed;
        private float settleDuration = SettleDuration;

        // 回飞状态
        private Vector3 flyBackStartCenterWorld;
        private float flyBackStartScale;
        private Vector3 flyBackStartAngles;
        private float flyBackElapsed;
        private bool flyBackFlashRedOnLand;
        private Action<CardBandCardMotion> onFlyBackLanded;

        // 选中退出平滑落回
        private bool deselectReturning;

        public int CardUid => cardUid;
        public bool InBattle => inBattle;
        public MotionState State => state;
        public bool IsFloating =>
            state == MotionState.SelectedFloat ||
            state == MotionState.Dragging ||
            state == MotionState.FlyBack ||
            state == MotionState.PreviewDisplaced ||
            state == MotionState.Settling ||
            deselectReturning;
        public bool IsFlyingBack => state == MotionState.FlyBack;
        public bool IsRejectFlashing => rejectFlashElapsed >= 0f;
        public RectTransform Rect => rect;

        public void Initialize(
            int uid,
            bool battle,
            RectTransform row,
            RectTransform floatLayer,
            Vector2 anchoredPos,
            float width,
            float height)
        {
            rect = transform as RectTransform;
            cardUid = uid;
            inBattle = battle;
            homeRow = row;
            floatingLayer = floatLayer;
            homeAnchoredPos = anchoredPos;
            cardWidth = Mathf.Max(1f, width);
            cardHeight = Mathf.Max(1f, height);
            homeSiblingIndex = rect != null ? rect.GetSiblingIndex() : 0;
            floatPhaseSeed = ((uid * 37) % 100) * 0.0628f;

            EnsureVisualHelpers();
            currentScale = 1f;
            currentElevation = 0f;
            currentAngles = Vector3.zero;
            currentVisualCenterWorld = ComputeHomeCenterWorld();
            hasVisualCenter = true;
            UpdateShadowVisual(0f, Vector3.zero);
        }

        public void UpdateHomeAnchor(
            RectTransform row,
            RectTransform floatLayer,
            Vector2 anchoredPos,
            float width,
            float height)
        {
            homeRow = row;
            floatingLayer = floatLayer;
            homeAnchoredPos = anchoredPos;
            cardWidth = Mathf.Max(1f, width);
            cardHeight = Mathf.Max(1f, height);
            if (state == MotionState.Resting && !deselectReturning && rect != null)
            {
                rect.anchoredPosition = homeAnchoredPos + new Vector2(rejectShakeOffsetX, 0f);
                currentVisualCenterWorld = ComputeHomeCenterWorld();
            }
        }

        public void CaptureVisualSnapshot(out Vector3 centerWorld, out float visualScale, out Vector3 visualAngles)
        {
            centerWorld = GetCurrentCenterWorld();
            visualScale = currentScale;
            visualAngles = currentAngles;
        }

        public Vector3 GetCurrentCenterWorld()
        {
            if (hasVisualCenter && state != MotionState.Resting && !previewReturning)
            {
                return currentVisualCenterWorld;
            }

            if (rect == null)
            {
                return Vector3.zero;
            }

            Vector3 localCenter = new Vector3(
                cardWidth * 0.5f,
                -cardHeight * 0.5f,
                0f);
            return rect.TransformPoint(localCenter);
        }

        public Vector3 ComputeHomeCenterWorld()
        {
            if (homeRow == null)
            {
                return GetCurrentCenterWorld();
            }

            Vector3 localCenter = new Vector3(
                homeAnchoredPos.x + cardWidth * 0.5f,
                homeAnchoredPos.y - cardHeight * 0.5f,
                0f);
            return homeRow.TransformPoint(localCenter);
        }

        public void SetDimmed(bool dimmed, float alpha = 0.45f)
        {
            targetDimAlpha = dimmed ? Mathf.Clamp01(alpha) : 0f;
            if (dimOverlayImage != null && targetDimAlpha > 0.001f && !dimOverlayImage.gameObject.activeSelf)
            {
                dimOverlayImage.gameObject.SetActive(true);
            }
        }

        public void ClearDimImmediate()
        {
            targetDimAlpha = 0f;
            currentDimAlpha = 0f;
            if (dimOverlayImage != null)
            {
                Color c = dimOverlayImage.color;
                c.a = 0f;
                dimOverlayImage.color = c;
                dimOverlayImage.gameObject.SetActive(false);
            }
        }

        public void EnterSelected()
        {
            if (rect == null || state == MotionState.Dragging || state == MotionState.FlyBack)
            {
                return;
            }

            StopRejectFlashImmediate();
            previewActive = false;
            previewReturning = false;
            deselectReturning = false;

            currentVisualCenterWorld = GetCurrentCenterWorld();
            hasVisualCenter = true;
            PromoteToFloatingLayer(topmost: true);

            state = MotionState.SelectedFloat;
            stateTime = 0f;
            SetDimmed(false);
        }

        public void ExitSelected(bool immediate = false)
        {
            if (state != MotionState.SelectedFloat && !deselectReturning)
            {
                return;
            }

            if (immediate)
            {
                SnapToHomeImmediate();
                return;
            }

            state = MotionState.Resting;
            deselectReturning = true;
            stateTime = 0f;
        }

        public void BeginDragMotion(Vector3 initialTargetCenterWorld)
        {
            if (rect == null)
            {
                return;
            }

            StopRejectFlashImmediate();
            ClearDimImmediate();
            previewActive = false;
            previewReturning = false;
            deselectReturning = false;

            currentVisualCenterWorld = GetCurrentCenterWorld();
            hasVisualCenter = true;
            dragTargetCenterWorld = initialTargetCenterWorld;
            dragLastCenterWorld = currentVisualCenterWorld;
            dragSmoothedVelocity = Vector2.zero;
            dragOverSellZone = false;

            PromoteToFloatingLayer(topmost: true);
            state = MotionState.Dragging;
            stateTime = 0f;
        }

        public void UpdateDragTarget(Vector3 targetCenterWorld, bool overSellZone, bool showTearCrack = false)
        {
            dragTargetCenterWorld = targetCenterWorld;
            dragOverSellZone = overSellZone;
            targetCrackProgress = (overSellZone && showTearCrack) ? 1f : 0f;
        }

        public void ClearTearCrackImmediate()
        {
            targetCrackProgress = 0f;
            currentCrackProgress = 0f;
            crackPreviewGraphic?.SetCrackState(0f, 0f);
        }

        public CardTearSnapshot CaptureTearSnapshot()
        {
            Image artImg = rect != null ? rect.Find("Art")?.GetComponent<Image>() : null;
            Image plateImg = rect != null ? rect.GetComponent<Image>() : null;
            return new CardTearSnapshot
            {
                CenterWorld = GetCurrentCenterWorld(),
                Width = cardWidth,
                Height = cardHeight,
                Scale = currentScale,
                ArtSprite = artImg != null ? artImg.sprite : null,
                ArtTint = artImg != null ? artImg.color : Color.white,
                PlateColor = plateImg != null ? plateImg.color : Color.white,
                FrameColor = Color.white
            };
        }

        public void SetPreviewDisplacement(RectTransform targetRow, Vector2 targetAnchoredPos, bool crossRow)
        {
            if (rect == null ||
                state == MotionState.Dragging ||
                state == MotionState.FlyBack ||
                state == MotionState.SelectedFloat)
            {
                return;
            }

            if (!previewActive)
            {
                currentVisualCenterWorld = GetCurrentCenterWorld();
                hasVisualCenter = true;
            }

            previewActive = true;
            previewReturning = false;
            previewCrossRow = crossRow;
            previewTargetRow = targetRow != null ? targetRow : homeRow;
            previewTargetAnchoredPos = targetAnchoredPos;
            state = MotionState.PreviewDisplaced;

            // 所有参与预览位移的卡牌都提升到悬浮层底层（高于顶部黑条 Handle、低于当前拖拽卡），防止被黑条裁盖
            PromoteToFloatingLayer(topmost: false);
        }

        public void ClearPreviewDisplacement(bool immediate = false)
        {
            if (state != MotionState.PreviewDisplaced && !previewActive && !previewReturning)
            {
                return;
            }

            previewActive = false;
            if (immediate)
            {
                previewReturning = false;
                previewCrossRow = false;
                SnapToHomeImmediate();
                return;
            }

            previewReturning = true;
        }

        public void StartFlipSettle(
            Vector3 fromCenterWorld,
            float fromScale,
            Vector3 fromAngles,
            bool crossRow,
            float duration = SettleDuration)
        {
            if (rect == null)
            {
                return;
            }

            Vector3 targetCenterWorld = ComputeHomeCenterWorld();
            if ((fromCenterWorld - targetCenterWorld).sqrMagnitude < 2f &&
                Mathf.Abs(fromScale - 1f) < 0.01f &&
                fromAngles.sqrMagnitude < 0.1f)
            {
                SnapToHomeImmediate();
                return;
            }

            previewActive = false;
            previewReturning = false;
            deselectReturning = false;

            settleStartCenterWorld = fromCenterWorld;
            settleStartScale = Mathf.Clamp(fromScale, 0.85f, 1.35f);
            settleStartAngles = fromAngles;
            settleElapsed = 0f;
            settleDuration = Mathf.Max(0.08f, duration);

            currentVisualCenterWorld = fromCenterWorld;
            currentScale = settleStartScale;
            currentAngles = fromAngles;
            hasVisualCenter = true;

            PromoteToFloatingLayer(topmost: false);

            state = MotionState.Settling;
            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);
        }

        public void StartFlyBackToHome(bool flashRedOnLand, Action<CardBandCardMotion> onLanded)
        {
            if (rect == null)
            {
                onLanded?.Invoke(this);
                return;
            }

            previewActive = false;
            previewReturning = false;
            deselectReturning = false;
            StopRejectFlashImmediate();

            flyBackStartCenterWorld = GetCurrentCenterWorld();
            flyBackStartScale = currentScale;
            flyBackStartAngles = currentAngles;
            flyBackElapsed = 0f;
            flyBackFlashRedOnLand = flashRedOnLand;
            onFlyBackLanded = onLanded;

            PromoteToFloatingLayer(topmost: true);
            state = MotionState.FlyBack;
            stateTime = 0f;
        }

        public void SetAcquireHidden(bool hidden)
        {
            acquireHidden = hidden;
            CanvasGroup group = GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.alpha = hidden ? 0f : 1f;
                group.blocksRaycasts = !hidden;
            }
        }

        public void PlayAcquireLandPop(bool isUpgrade)
        {
            SetAcquireHidden(false);
            EnsureVisualHelpers();
            acquirePopElapsed = 0f;
            acquirePopFlashColor = isUpgrade ? AcquireGoldColor : AcquireWhiteColor;
            if (rejectFlashImage != null)
            {
                rejectFlashImage.gameObject.SetActive(true);
                rejectFlashImage.transform.SetAsLastSibling();
            }
        }

        public void TriggerRejectRedFlash()
        {
            EnsureVisualHelpers();
            rejectFlashElapsed = 0f;
            rejectShakeOffsetX = 0f;
            if (rejectFlashImage != null)
            {
                rejectFlashImage.gameObject.SetActive(true);
                rejectFlashImage.transform.SetAsLastSibling();
            }
        }

        public void StopRejectFlashImmediate()
        {
            rejectFlashElapsed = -1f;
            rejectShakeOffsetX = 0f;
            if (rejectFlashImage != null)
            {
                Color c = rejectFlashImage.color;
                c.a = 0f;
                rejectFlashImage.color = c;
                rejectFlashImage.gameObject.SetActive(false);
            }
        }

        public void SnapToHomeImmediate()
        {
            previewActive = false;
            previewReturning = false;
            previewCrossRow = false;
            deselectReturning = false;
            onFlyBackLanded = null;
            state = MotionState.Resting;
            stateTime = 0f;
            currentScale = 1f;
            currentElevation = 0f;
            currentAngles = Vector3.zero;
            perspectiveRig?.ClearImmediate();
            UpdateShadowVisual(0f, Vector3.zero);
            ReturnToHomeRow();
            RestoreArtScrimImmediate();
            ClearTearCrackImmediate();
            currentVisualCenterWorld = ComputeHomeCenterWorld();
            hasVisualCenter = true;
        }

        public void Tick(float dt, Vector2 pointerScreenPos, Camera uiCamera)
        {
            if (rect == null || dt <= 0f)
            {
                return;
            }

            float safeDt = Mathf.Min(dt, 0.05f);
            stateTime += safeDt;

            TickDimOverlay(safeDt);
            TickRejectFlash(safeDt);
            TickAcquireLandPop(safeDt);
            TickArtScrim(safeDt);
            TickTearCrack(safeDt);

            switch (state)
            {
                case MotionState.SelectedFloat:
                    TickSelectedFloat(safeDt, pointerScreenPos, uiCamera);
                    break;
                case MotionState.Dragging:
                    TickDragging(safeDt);
                    break;
                case MotionState.PreviewDisplaced:
                    TickPreviewDisplaced(safeDt);
                    break;
                case MotionState.Settling:
                    TickSettling(safeDt);
                    break;
                case MotionState.FlyBack:
                    TickFlyBack(safeDt);
                    break;
                case MotionState.Resting:
                    if (deselectReturning)
                    {
                        TickDeselectReturn(safeDt);
                    }
                    else if (Mathf.Abs(rejectShakeOffsetX) > 0.01f || rejectFlashElapsed >= 0f)
                    {
                        rect.anchoredPosition = homeAnchoredPos + new Vector2(rejectShakeOffsetX, 0f);
                    }
                    break;
            }
        }

        private void TickSelectedFloat(float dt, Vector2 pointerScreenPos, Camera uiCamera)
        {
            float factor = 1f - Mathf.Exp(-16f * dt);

            float waveT = stateTime * SelectBobFreq + floatPhaseSeed;
            float bobY = Mathf.Sin(waveT) * SelectBobAmpY + Mathf.Sin(waveT * 1.73f) * (SelectBobAmpY * 0.35f);

            // 鼠标视差 3D 倾斜：光标在卡面附近时叠加自然 3D 跟随，远离则回落到周期微摆
            float cursorPitch = 0f;
            float cursorYaw = 0f;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rect,
                    pointerScreenPos,
                    uiCamera,
                    out Vector2 localPointer))
            {
                float nx = (localPointer.x - cardWidth * 0.5f) / Mathf.Max(1f, cardWidth * 0.5f);
                float ny = (localPointer.y + cardHeight * 0.5f) / Mathf.Max(1f, cardHeight * 0.5f);
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float influence = Mathf.Clamp01(1.85f - dist * 0.65f);
                cursorYaw = Mathf.Clamp(-nx, -1f, 1f) * SelectCursorYawMax * influence;
                cursorPitch = Mathf.Clamp(ny, -1f, 1f) * SelectCursorPitchMax * influence;
            }

            float wavePitch = Mathf.Sin(waveT * 0.85f + 0.6f) * SelectTiltWavePitch;
            float waveYaw = Mathf.Cos(waveT * 0.72f) * SelectTiltWaveYaw;
            float waveRoll = Mathf.Sin(waveT * 0.55f) * 1.6f;

            Vector3 targetAngles = new Vector3(
                Mathf.Clamp(wavePitch + cursorPitch, -14f, 14f),
                Mathf.Clamp(waveYaw + cursorYaw, -15f, 15f),
                waveRoll);

            float targetElev = SelectLiftHeight + bobY;
            Vector3 homeWorld = ComputeHomeCenterWorld();
            Vector3 upWorld = homeRow != null ? homeRow.TransformVector(new Vector3(0f, targetElev, 0f)) : new Vector3(0f, targetElev, 0f);
            Vector3 targetCenter = homeWorld + upWorld;

            currentVisualCenterWorld = Vector3.Lerp(currentVisualCenterWorld, targetCenter, factor);
            currentScale = Mathf.Lerp(currentScale, SelectScale, factor);
            currentElevation = Mathf.Lerp(currentElevation, targetElev, factor);
            currentAngles = Vector3.Lerp(currentAngles, targetAngles, 1f - Mathf.Exp(-11f * dt));

            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);
        }

        private void TickDeselectReturn(float dt)
        {
            float factor = 1f - Mathf.Exp(-18f * dt);
            Vector3 homeWorld = ComputeHomeCenterWorld();

            currentVisualCenterWorld = Vector3.Lerp(currentVisualCenterWorld, homeWorld, factor);
            currentScale = Mathf.Lerp(currentScale, 1f, factor);
            currentElevation = Mathf.Lerp(currentElevation, 0f, factor);
            currentAngles = Vector3.Lerp(currentAngles, Vector3.zero, factor);

            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);

            if ((currentVisualCenterWorld - homeWorld).sqrMagnitude < 0.8f &&
                Mathf.Abs(currentScale - 1f) < 0.004f &&
                currentAngles.sqrMagnitude < 0.08f)
            {
                SnapToHomeImmediate();
            }
        }

        private void TickDragging(float dt)
        {
            // 高响应阻尼跟随，保持跟手的同时产出平滑速度以驱动 3D 悬浮惯性
            float followFactor = 1f - Mathf.Exp(-28f * dt);
            float scaleFactor = 1f - Mathf.Exp(-16f * dt);

            float targetScale = dragOverSellZone ? DragSellScale : DragScale;
            float breath = Mathf.Sin(stateTime * 3.1f + floatPhaseSeed);
            float targetElev = DragLiftHeight + breath * 1.8f;

            Vector3 liftVec = floatingLayer != null
                ? floatingLayer.TransformVector(new Vector3(0f, 8f + breath * 1.6f, 0f))
                : new Vector3(0f, 8f + breath * 1.6f, 0f);
            Vector3 desiredWorld = dragTargetCenterWorld + liftVec;

            currentVisualCenterWorld = Vector3.Lerp(currentVisualCenterWorld, desiredWorld, followFactor);
            currentScale = Mathf.Lerp(currentScale, targetScale, scaleFactor);
            currentElevation = Mathf.Lerp(currentElevation, targetElev, scaleFactor);

            // 计算画布本地空间速度驱动 3D 平面倾角
            Vector3 deltaWorld = currentVisualCenterWorld - dragLastCenterWorld;
            dragLastCenterWorld = currentVisualCenterWorld;
            Vector3 deltaLocal = floatingLayer != null
                ? floatingLayer.InverseTransformVector(deltaWorld)
                : deltaWorld;
            Vector2 instantVel = new Vector2(deltaLocal.x, deltaLocal.y) / Mathf.Max(0.001f, dt);
            dragSmoothedVelocity = Vector2.Lerp(dragSmoothedVelocity, instantVel, 1f - Mathf.Exp(-14f * dt));

            // 静止时保留轻微悬浮呼吸感，高速移动时受空气阻力向运动反方向仰/倾
            float idlePitch = Mathf.Sin(stateTime * 2.3f + floatPhaseSeed) * 2.2f;
            float idleYaw = Mathf.Cos(stateTime * 1.9f + floatPhaseSeed) * 2.6f;

            float velPitch = Mathf.Clamp(-dragSmoothedVelocity.y * 0.011f, -DragMaxPitch, DragMaxPitch);
            float velYaw = Mathf.Clamp(dragSmoothedVelocity.x * 0.012f, -DragMaxYaw, DragMaxYaw);
            float velRoll = Mathf.Clamp(-dragSmoothedVelocity.x * 0.0065f, -DragMaxRoll, DragMaxRoll);
            if (dragOverSellZone)
            {
                velRoll += Mathf.Sin(stateTime * 14f) * 2.8f;
            }

            Vector3 targetAngles = new Vector3(
                Mathf.Clamp(velPitch + idlePitch, -DragMaxPitch, DragMaxPitch),
                Mathf.Clamp(velYaw + idleYaw, -DragMaxYaw, DragMaxYaw),
                Mathf.Clamp(velRoll, -DragMaxRoll, DragMaxRoll));

            currentAngles = Vector3.Lerp(currentAngles, targetAngles, 1f - Mathf.Exp(-13f * dt));
            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);
        }

        private void TickPreviewDisplaced(float dt)
        {
            float factor = 1f - Mathf.Exp(-15f * dt);
            Vector3 targetCenter;
            float targetScale;
            float targetElev;

            if (previewReturning)
            {
                targetCenter = ComputeHomeCenterWorld();
                targetScale = 1f;
                targetElev = 0f;
            }
            else
            {
                RectTransform targetRow = previewTargetRow != null ? previewTargetRow : homeRow;
                Vector3 localCenter = new Vector3(
                    previewTargetAnchoredPos.x + cardWidth * 0.5f,
                    previewTargetAnchoredPos.y - cardHeight * 0.5f,
                    0f);
                Vector3 baseTargetWorld = targetRow != null
                    ? targetRow.TransformPoint(localCenter)
                    : ComputeHomeCenterWorld();
                Vector3 liftVec = targetRow != null
                    ? targetRow.TransformVector(new Vector3(0f, PreviewLiftHeight, 0f))
                    : new Vector3(0f, PreviewLiftHeight, 0f);
                targetCenter = baseTargetWorld + liftVec;
                targetScale = previewCrossRow ? PreviewCrossRowScale : PreviewScale;
                targetElev = PreviewLiftHeight;
            }

            Vector3 prevCenter = currentVisualCenterWorld;
            currentVisualCenterWorld = Vector3.Lerp(currentVisualCenterWorld, targetCenter, factor);
            currentScale = Mathf.Lerp(currentScale, targetScale, factor);
            currentElevation = Mathf.Lerp(currentElevation, targetElev, factor);

            Vector3 delta = currentVisualCenterWorld - prevCenter;
            Vector3 localDelta = homeRow != null ? homeRow.InverseTransformVector(delta) : delta;
            Vector2 moveVel = new Vector2(localDelta.x, localDelta.y) / Mathf.Max(0.001f, dt);
            Vector3 targetAngles = new Vector3(
                Mathf.Clamp(-moveVel.y * 0.006f, -7f, 7f),
                Mathf.Clamp(moveVel.x * 0.007f, -9f, 9f),
                Mathf.Clamp(-moveVel.x * 0.0035f, -5f, 5f));
            currentAngles = Vector3.Lerp(currentAngles, targetAngles, 1f - Mathf.Exp(-14f * dt));

            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);

            if (previewReturning &&
                (currentVisualCenterWorld - targetCenter).sqrMagnitude < 0.8f &&
                Mathf.Abs(currentScale - 1f) < 0.005f)
            {
                previewReturning = false;
                previewCrossRow = false;
                SnapToHomeImmediate();
            }
        }

        private void TickSettling(float dt)
        {
            settleElapsed += dt;
            float t = Mathf.Clamp01(settleElapsed / settleDuration);
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;

            Vector3 homeWorld = ComputeHomeCenterWorld();
            currentVisualCenterWorld = Vector3.Lerp(settleStartCenterWorld, homeWorld, eased);
            currentScale = Mathf.Lerp(settleStartScale, 1f, eased);
            currentAngles = Vector3.Lerp(settleStartAngles, Vector3.zero, eased);
            currentElevation = Mathf.Lerp(8f, 0f, eased);

            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);

            if (t >= 1f)
            {
                SnapToHomeImmediate();
            }
        }

        private void TickFlyBack(float dt)
        {
            flyBackElapsed += dt;
            float t = Mathf.Clamp01(flyBackElapsed / FlyBackDuration);
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;

            Vector3 homeWorld = ComputeHomeCenterWorld();
            Vector3 linearPos = Vector3.Lerp(flyBackStartCenterWorld, homeWorld, eased);
            float arc = Mathf.Sin(t * Mathf.PI) * FlyBackArcHeight;
            Vector3 arcVec = homeRow != null
                ? homeRow.TransformVector(new Vector3(0f, arc, 0f))
                : new Vector3(0f, arc, 0f);

            currentVisualCenterWorld = linearPos + arcVec;
            currentScale = Mathf.Lerp(flyBackStartScale, 1f, eased);
            currentAngles = Vector3.Lerp(flyBackStartAngles, Vector3.zero, eased);
            currentElevation = Mathf.Lerp(DragLiftHeight, 0f, eased);

            ApplyCenterWorldPose(currentVisualCenterWorld, currentScale, currentAngles, currentElevation);

            if (t >= 1f)
            {
                bool shouldFlash = flyBackFlashRedOnLand;
                Action<CardBandCardMotion> callback = onFlyBackLanded;
                onFlyBackLanded = null;
                SnapToHomeImmediate();
                if (shouldFlash)
                {
                    TriggerRejectRedFlash();
                }

                callback?.Invoke(this);
            }
        }

        private void TickDimOverlay(float dt)
        {
            if (dimOverlayImage == null)
            {
                return;
            }

            if (Mathf.Approximately(currentDimAlpha, targetDimAlpha))
            {
                return;
            }

            float factor = 1f - Mathf.Exp(-16f * dt);
            currentDimAlpha = Mathf.Lerp(currentDimAlpha, targetDimAlpha, factor);
            if (Mathf.Abs(currentDimAlpha - targetDimAlpha) < 0.004f)
            {
                currentDimAlpha = targetDimAlpha;
            }

            Color c = DimOverlayColor;
            c.a = currentDimAlpha;
            dimOverlayImage.color = c;
            if (currentDimAlpha <= 0.001f && dimOverlayImage.gameObject.activeSelf)
            {
                dimOverlayImage.gameObject.SetActive(false);
            }
            else if (currentDimAlpha > 0.001f && !dimOverlayImage.gameObject.activeSelf)
            {
                dimOverlayImage.gameObject.SetActive(true);
            }
        }

        private void TickRejectFlash(float dt)
        {
            if (rejectFlashElapsed < 0f)
            {
                return;
            }

            rejectFlashElapsed += dt;
            if (rejectFlashElapsed >= FlashTotalDuration)
            {
                StopRejectFlashImmediate();
                if (state == MotionState.Resting && !deselectReturning && rect != null)
                {
                    rect.anchoredPosition = homeAnchoredPos;
                }

                return;
            }

            float alpha = 0f;
            if (rejectFlashElapsed < FlashPulseDuration)
            {
                float p = rejectFlashElapsed / FlashPulseDuration;
                alpha = Mathf.Sin(p * Mathf.PI) * FlashPeakAlpha;
            }
            else if (rejectFlashElapsed >= FlashPulseDuration + FlashPulseGap)
            {
                float p = (rejectFlashElapsed - (FlashPulseDuration + FlashPulseGap)) / FlashPulseDuration;
                alpha = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI) * FlashPeakAlpha;
            }

            if (rejectFlashImage != null)
            {
                if (!rejectFlashImage.gameObject.activeSelf)
                {
                    rejectFlashImage.gameObject.SetActive(true);
                }

                Color c = RejectRedColor;
                c.a = alpha;
                rejectFlashImage.color = c;
            }

            float decay = 1f - Mathf.Clamp01(rejectFlashElapsed / FlashTotalDuration);
            rejectShakeOffsetX = Mathf.Sin(rejectFlashElapsed * 52f) * FlashShakeAmpX * decay;
        }

        private void TickAcquireLandPop(float dt)
        {
            if (acquirePopElapsed < 0f)
            {
                return;
            }

            acquirePopElapsed += dt;
            float t = Mathf.Clamp01(acquirePopElapsed / AcquireLandPopDuration);
            float pop = 1f + 0.10f * Mathf.Sin(t * Mathf.PI);

            if (state == MotionState.Resting && !deselectReturning && rect != null)
            {
                rect.localScale = new Vector3(pop, pop, 1f);
                float dx = -(pop - 1f) * cardWidth * 0.5f;
                float dy = (pop - 1f) * cardHeight * 0.5f;
                rect.anchoredPosition = homeAnchoredPos + new Vector2(dx + rejectShakeOffsetX, dy);
            }

            if (rejectFlashImage != null && rejectFlashElapsed < 0f)
            {
                float flashAlpha = (1f - t) * (1f - t) * 0.55f;
                Color c = acquirePopFlashColor;
                c.a = flashAlpha;
                rejectFlashImage.color = c;
            }

            if (t >= 1f)
            {
                acquirePopElapsed = -1f;
                if (state == MotionState.Resting && !deselectReturning && rect != null)
                {
                    rect.localScale = Vector3.one;
                    rect.anchoredPosition = homeAnchoredPos + new Vector2(rejectShakeOffsetX, 0f);
                }

                if (rejectFlashImage != null && rejectFlashElapsed < 0f)
                {
                    Color c = rejectFlashImage.color;
                    c.a = 0f;
                    rejectFlashImage.color = c;
                    rejectFlashImage.gameObject.SetActive(false);
                }
            }
        }

        private void TickArtScrim(float dt)
        {
            if (artScrimImage == null || artScrimBaseAlpha <= 0.001f)
            {
                return;
            }

            float targetAlpha = (IsFloating || currentElevation > 0.6f) ? 0f : artScrimBaseAlpha;
            if (Mathf.Approximately(currentScrimAlpha, targetAlpha))
            {
                return;
            }

            float factor = 1f - Mathf.Exp(-18f * dt);
            currentScrimAlpha = Mathf.Lerp(currentScrimAlpha, targetAlpha, factor);
            if (Mathf.Abs(currentScrimAlpha - targetAlpha) < 0.004f)
            {
                currentScrimAlpha = targetAlpha;
            }

            Color c = artScrimBaseColor;
            c.a = currentScrimAlpha;
            artScrimImage.color = c;
            bool shouldShow = currentScrimAlpha > 0.003f;
            if (artScrimImage.enabled != shouldShow)
            {
                artScrimImage.enabled = shouldShow;
            }
        }

        private void TickTearCrack(float dt)
        {
            if (crackPreviewGraphic == null)
            {
                return;
            }

            if (state != MotionState.Dragging)
            {
                targetCrackProgress = 0f;
            }

            if (currentCrackProgress <= 0.002f && targetCrackProgress <= 0.002f)
            {
                crackPreviewGraphic.SetCrackState(0f, 0f);
                return;
            }

            float speed = targetCrackProgress > currentCrackProgress ? 5.2f : 8.5f;
            currentCrackProgress = Mathf.MoveTowards(currentCrackProgress, targetCrackProgress, speed * dt);
            crackPreviewGraphic.SetCrackState(currentCrackProgress, stateTime);
        }

        private void RestoreArtScrimImmediate()
        {
            if (artScrimImage == null)
            {
                return;
            }

            currentScrimAlpha = artScrimBaseAlpha;
            Color c = artScrimBaseColor;
            c.a = artScrimBaseAlpha;
            artScrimImage.color = c;
            artScrimImage.enabled = artScrimBaseAlpha > 0.003f;
        }

        private void ApplyCenterWorldPose(
            Vector3 centerWorld,
            float visualScale,
            Vector3 angles,
            float elevation)
        {
            if (rect == null)
            {
                return;
            }

            rect.localScale = new Vector3(visualScale, visualScale, 1f);
            rect.localRotation = Quaternion.identity;

            Transform parent = rect.parent;
            if (parent != null)
            {
                Vector3 centerInParent = parent.InverseTransformPoint(centerWorld);
                // 卡面 pivot 在左上角 (0,1)，按缩放反推左上角坐标以保证始终围绕卡面中心缩放
                float scaledHalfW = cardWidth * visualScale * 0.5f;
                float scaledHalfH = cardHeight * visualScale * 0.5f;
                Vector3 topLeftInParent = new Vector3(
                    centerInParent.x - scaledHalfW + rejectShakeOffsetX,
                    centerInParent.y + scaledHalfH,
                    0f);
                rect.position = parent.TransformPoint(topLeftInParent);
            }

            perspectiveRig?.SetAngles(angles);
            UpdateShadowVisual(elevation, angles);
        }

        private void PromoteToFloatingLayer(bool topmost)
        {
            if (rect == null || floatingLayer == null)
            {
                return;
            }

            if (rect.parent != floatingLayer)
            {
                rect.SetParent(floatingLayer, true);
            }

            if (topmost)
            {
                rect.SetAsLastSibling();
            }
            else
            {
                rect.SetAsFirstSibling();
            }
        }

        private void ReturnToHomeRow()
        {
            if (rect == null || homeRow == null)
            {
                return;
            }

            if (rect.parent != homeRow)
            {
                rect.SetParent(homeRow, false);
            }

            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.sizeDelta = new Vector2(cardWidth, cardHeight);
            rect.anchoredPosition = homeAnchoredPos + new Vector2(rejectShakeOffsetX, 0f);

            int maxIndex = Mathf.Max(0, homeRow.childCount - 1);
            int minSlotIndex = 0;
            for (int i = 0; i < RowBackgroundSiblingNames.Length; i++)
            {
                Transform bg = homeRow.Find(RowBackgroundSiblingNames[i]);
                if (bg != null)
                {
                    minSlotIndex = Mathf.Max(minSlotIndex, bg.GetSiblingIndex() + 1);
                }
            }

            rect.SetSiblingIndex(Mathf.Clamp(homeSiblingIndex, minSlotIndex, maxIndex));
        }

        private void OnDisable()
        {
            if (shadowRoot != null)
            {
                shadowRoot.gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (shadowRoot != null)
            {
                Destroy(shadowRoot.gameObject);
                shadowRoot = null;
            }
        }

        private void EnsureVisualHelpers()
        {
            if (rect == null)
            {
                return;
            }

            // 0. 缓存卡面上的卡槽颜色遮罩 ArtScrim（浮动时隐藏，回归卡槽时显示）
            if (artScrimImage == null)
            {
                Transform scrimTf = rect.Find("ArtScrim");
                if (scrimTf != null)
                {
                    artScrimImage = scrimTf.GetComponent<Image>();
                    if (artScrimImage != null)
                    {
                        artScrimBaseColor = artScrimImage.color;
                        artScrimBaseAlpha = artScrimBaseColor.a;
                        currentScrimAlpha = artScrimBaseAlpha;
                    }
                }
            }

            // 1. 悬浮投影（作为同级兄弟节点挂在卡牌正后方，避免盖在父节点 PlateImage 之上）
            if (shadowRoot == null)
            {
                Transform shadowParent = floatingLayer != null ? (Transform)floatingLayer : rect.parent;
                GameObject shadowObj = new GameObject(
                    "CardFloatingShadow_" + cardUid,
                    typeof(RectTransform));
                shadowRoot = shadowObj.GetComponent<RectTransform>();
                shadowRoot.SetParent(shadowParent, false);
                shadowRoot.anchorMin = new Vector2(0f, 1f);
                shadowRoot.anchorMax = new Vector2(0f, 1f);
                shadowRoot.pivot = new Vector2(0f, 1f);
                shadowRoot.sizeDelta = new Vector2(cardWidth, cardHeight);

                GameObject outerObj = new GameObject("Outer", typeof(RectTransform), typeof(Image));
                RectTransform outerRect = outerObj.GetComponent<RectTransform>();
                outerRect.SetParent(shadowRoot, false);
                outerRect.anchorMin = Vector2.zero;
                outerRect.anchorMax = Vector2.one;
                outerRect.offsetMin = new Vector2(-6f, -6f);
                outerRect.offsetMax = new Vector2(6f, 6f);
                shadowOuterImage = outerObj.GetComponent<Image>();
                shadowOuterImage.color = new Color(0f, 0f, 0f, 0f);
                shadowOuterImage.raycastTarget = false;

                GameObject innerObj = new GameObject("Inner", typeof(RectTransform), typeof(Image));
                RectTransform innerRect = innerObj.GetComponent<RectTransform>();
                innerRect.SetParent(shadowRoot, false);
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = Vector2.zero;
                innerRect.offsetMax = Vector2.zero;
                shadowInnerImage = innerObj.GetComponent<Image>();
                shadowInnerImage.color = new Color(0f, 0f, 0f, 0f);
                shadowInnerImage.raycastTarget = false;

                shadowRoot.gameObject.SetActive(false);
            }

            // 2. 选中时其余卡牌暗色遮罩
            Transform existingDim = rect.Find("SelectionDimOverlay");
            if (existingDim == null)
            {
                GameObject dimObj = new GameObject("SelectionDimOverlay", typeof(RectTransform), typeof(Image));
                RectTransform dimRect = dimObj.GetComponent<RectTransform>();
                dimRect.SetParent(rect, false);
                dimRect.anchorMin = Vector2.zero;
                dimRect.anchorMax = Vector2.one;
                dimRect.offsetMin = Vector2.zero;
                dimRect.offsetMax = Vector2.zero;
                dimOverlayImage = dimObj.GetComponent<Image>();
                dimOverlayImage.color = new Color(DimOverlayColor.r, DimOverlayColor.g, DimOverlayColor.b, 0f);
                dimOverlayImage.raycastTarget = false;
                dimObj.SetActive(false);
            }
            else
            {
                dimOverlayImage = existingDim.GetComponent<Image>();
            }

            // 3. 拖拽无法实现时的红色闪烁遮罩
            Transform existingRed = rect.Find("RejectFlashOverlay");
            if (existingRed == null)
            {
                GameObject redObj = new GameObject("RejectFlashOverlay", typeof(RectTransform), typeof(Image));
                RectTransform redRect = redObj.GetComponent<RectTransform>();
                redRect.SetParent(rect, false);
                redRect.anchorMin = Vector2.zero;
                redRect.anchorMax = Vector2.one;
                redRect.offsetMin = Vector2.zero;
                redRect.offsetMax = Vector2.zero;
                rejectFlashImage = redObj.GetComponent<Image>();
                rejectFlashImage.color = new Color(RejectRedColor.r, RejectRedColor.g, RejectRedColor.b, 0f);
                rejectFlashImage.raycastTarget = false;
                redObj.SetActive(false);
            }
            else
            {
                rejectFlashImage = existingRed.GetComponent<Image>();
            }

            // 4. 拖入撕毁区时的预裂纹层（置于卡面顶层并随卡面一起 3D 透视变换）
            Transform existingCrack = rect.Find("TearCrackPreview");
            if (existingCrack == null)
            {
                GameObject crackObj = new GameObject(
                    "TearCrackPreview",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(CardCrackPreviewGraphic));
                RectTransform crackRect = crackObj.GetComponent<RectTransform>();
                crackRect.SetParent(rect, false);
                crackRect.anchorMin = Vector2.zero;
                crackRect.anchorMax = Vector2.one;
                crackRect.offsetMin = Vector2.zero;
                crackRect.offsetMax = Vector2.zero;
                crackPreviewGraphic = crackObj.GetComponent<CardCrackPreviewGraphic>();
                crackPreviewGraphic.raycastTarget = false;
                crackPreviewGraphic.enabled = false;
            }
            else
            {
                crackPreviewGraphic = existingCrack.GetComponent<CardCrackPreviewGraphic>();
            }

            if (dimOverlayImage != null)
            {
                dimOverlayImage.transform.SetAsLastSibling();
            }

            if (rejectFlashImage != null)
            {
                rejectFlashImage.transform.SetAsLastSibling();
            }

            if (crackPreviewGraphic != null)
            {
                crackPreviewGraphic.transform.SetAsLastSibling();
            }

            perspectiveRig = GetComponent<CardPerspectiveRig>();
            if (perspectiveRig == null)
            {
                perspectiveRig = gameObject.AddComponent<CardPerspectiveRig>();
            }

            perspectiveRig.Initialize(rect, null);
        }

        private void UpdateShadowVisual(float elevation, Vector3 angles)
        {
            if (shadowRoot == null || rect == null)
            {
                return;
            }

            float intensity = Mathf.Clamp01(elevation / 22f);
            if (intensity <= 0.01f)
            {
                if (shadowRoot.gameObject.activeSelf)
                {
                    shadowRoot.gameObject.SetActive(false);
                }

                return;
            }

            Transform targetParent = rect.parent;
            if (targetParent != null && shadowRoot.parent != targetParent)
            {
                shadowRoot.SetParent(targetParent, false);
            }

            if (!shadowRoot.gameObject.activeSelf)
            {
                shadowRoot.gameObject.SetActive(true);
            }

            int cardIdx = rect.GetSiblingIndex();
            int shadowIdx = shadowRoot.GetSiblingIndex();
            if (shadowIdx > cardIdx)
            {
                shadowRoot.SetSiblingIndex(cardIdx);
            }
            else if (shadowIdx < cardIdx - 1)
            {
                shadowRoot.SetSiblingIndex(Mathf.Max(0, cardIdx - 1));
            }

            // 高度越高投影越远，倾角越大投影向背光侧微微偏移
            float offsetX = 6f + intensity * 8f - angles.y * 0.48f;
            float offsetY = -(7f + intensity * 14f) - angles.x * 0.36f;

            shadowRoot.anchorMin = rect.anchorMin;
            shadowRoot.anchorMax = rect.anchorMax;
            shadowRoot.pivot = rect.pivot;
            shadowRoot.sizeDelta = new Vector2(cardWidth, cardHeight);
            shadowRoot.localScale = rect.localScale * (0.98f + 0.03f * intensity);
            shadowRoot.localRotation = Quaternion.identity;

            Vector3 worldOffset = targetParent != null
                ? targetParent.TransformVector(new Vector3(offsetX, offsetY, 0f))
                : new Vector3(offsetX, offsetY, 0f);
            shadowRoot.position = rect.position + worldOffset;

            if (shadowOuterImage != null)
            {
                shadowOuterImage.color = new Color(0f, 0f, 0f, 0.17f * intensity);
            }

            if (shadowInnerImage != null)
            {
                shadowInnerImage.color = new Color(0f, 0f, 0f, 0.27f * intensity);
            }
        }
    }
}
