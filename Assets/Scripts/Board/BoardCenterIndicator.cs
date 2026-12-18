using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 黑色圆柱上表面的世界空间指示器：
    /// 1) 贴合在圆柱水平顶面上（不悬浮于空中），绕世界 Y 轴旋转使文本基线始终与摄像机水平对齐；
    /// 2) 居中落于圆形顶面内，上方显示「阶段 ①/②/③」，下方显示「第 x 轮」（RoundNumber）；
    /// 3) 开场圆柱落地后整行向上浮现；后续更新时固定前后文字不动，仅让阶段数字与轮数各自在局部裁剪窗口内下沉、换字并上浮。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardCenterIndicator : MonoBehaviour
    {
        public const string ObjectName = "BoardCenterIndicator";

        private const float CanvasWidth = 360f;
        private const float CanvasHeight = 300f;
        private const float DefaultRadius = 3.25f;
        private const float WidthToRadiusRatio = 1.44f;
        private const float SurfaceClearanceWorld = 0.02f;

        private const float RevealDuration = 0.42f;
        private const float SinkDuration = 0.17f;
        private const float FloatUpDuration = 0.28f;
        private const float RevealTravelY = 72f;
        private const float UpdateTravelY = 72f;
        private const float RevealStaggerDelay = 0.08f;

        private const int PhaseFontSize = 56;
        private const int RoundFontSize = 52;
        private const float PhaseMaskCenterY = 56f;
        private const float PhaseMaskHeight = 78f;
        private const float PhaseSpaceGap = 14f;
        private const float RoundMaskCenterY = -56f;
        private const float RoundMaskHeight = 76f;
        private const float RoundSpaceGap = 12f;
        private const float ClipHorizontalPadding = 12f;

        private static readonly Color StaticTextColor = new Color(0.97f, 0.96f, 0.92f, 1f);
        private static readonly Color EarlyPhaseColor = new Color(0.76f, 0.90f, 0.98f, 1f);
        private static readonly Color MidPhaseColor = new Color(0.97f, 0.78f, 0.24f, 1f);
        private static readonly Color LatePhaseColor = new Color(0.96f, 0.40f, 0.34f, 1f);
        private static readonly Color OutlineColor = new Color(0.05f, 0.06f, 0.08f, 0.94f);

        private enum AnimPhase
        {
            Hidden = 0,
            Idle = 1,
            Emerging = 2,
            Sinking = 3
        }

        private sealed class IndicatorRow
        {
            public RectTransform RowInner;
            public RectTransform PrefixRect;
            public Text PrefixLabel;
            public RectTransform NumberClipRect;
            public RectTransform NumberRect;
            public Text NumberLabel;
            public RectTransform SuffixRect;
            public Text SuffixLabel;

            public float MaskHeight;
            public float SegmentGap;

            public AnimPhase RowPhase;
            public float RowElapsed;
            public float RowDelay;

            public AnimPhase NumberPhase;
            public float NumberElapsed;
            public float NumberDuration;
            public Color NumberColor;
            public Font PendingNumberFont;
            public FontStyle PendingNumberStyle;
            public string PendingNumberText;
            public Color PendingNumberColor;
            public bool HasPendingSwap;

            public void SetImmediateHidden()
            {
                RowPhase = AnimPhase.Hidden;
                RowElapsed = 0f;
                RowDelay = 0f;
                NumberPhase = AnimPhase.Idle;
                NumberElapsed = 0f;
                HasPendingSwap = false;

                ApplyRowRevealPose(-RevealTravelY, 0f);
                if (NumberRect != null)
                {
                    NumberRect.anchoredPosition = Vector2.zero;
                }
            }

            public void StartReveal(
                string numberText,
                Color numberColor,
                float delay,
                Font numberFont = null,
                FontStyle numberStyle = FontStyle.Bold)
            {
                HasPendingSwap = false;
                NumberColor = numberColor;
                if (NumberLabel != null)
                {
                    if (numberFont != null)
                    {
                        NumberLabel.font = numberFont;
                    }

                    NumberLabel.fontStyle = numberStyle;
                    NumberLabel.text = numberText;
                }

                LayoutRow();

                RowPhase = AnimPhase.Emerging;
                RowElapsed = 0f;
                RowDelay = delay;
                NumberPhase = AnimPhase.Idle;
                NumberElapsed = 0f;

                if (NumberRect != null)
                {
                    NumberRect.anchoredPosition = Vector2.zero;
                }

                ApplyRowRevealPose(-RevealTravelY, 0f);
            }

            public void TransitionNumber(
                string newNumberText,
                Color newNumberColor,
                Font newNumberFont = null,
                FontStyle newNumberStyle = FontStyle.Bold)
            {
                if (RowPhase == AnimPhase.Hidden)
                {
                    NumberColor = newNumberColor;
                    if (NumberLabel != null)
                    {
                        if (newNumberFont != null)
                        {
                            NumberLabel.font = newNumberFont;
                        }

                        NumberLabel.fontStyle = newNumberStyle;
                        NumberLabel.text = newNumberText;
                    }

                    LayoutRow();
                    return;
                }

                PendingNumberText = newNumberText;
                PendingNumberColor = newNumberColor;
                PendingNumberFont = newNumberFont;
                PendingNumberStyle = newNumberStyle;
                HasPendingSwap = true;

                if (NumberPhase == AnimPhase.Sinking)
                {
                    return;
                }

                NumberPhase = AnimPhase.Sinking;
                NumberElapsed = 0f;
                NumberDuration = SinkDuration;
            }

            public void Tick(float dt)
            {
                TickRowReveal(dt);
                TickNumber(dt);
            }

            private void TickRowReveal(float dt)
            {
                if (RowPhase != AnimPhase.Emerging)
                {
                    return;
                }

                float stepDt = dt;
                if (RowDelay > 0f)
                {
                    RowDelay -= stepDt;
                    if (RowDelay > 0f)
                    {
                        return;
                    }

                    stepDt = -RowDelay;
                    RowDelay = 0f;
                }

                RowElapsed += stepDt;
                float t = RevealDuration > 0.0001f ? Mathf.Clamp01(RowElapsed / RevealDuration) : 1f;
                float inv = 1f - t;
                float easedOut = 1f - inv * inv * inv;
                ApplyRowRevealPose(Mathf.Lerp(-RevealTravelY, 0f, easedOut), easedOut);

                if (t >= 1f)
                {
                    ApplyRowRevealPose(0f, 1f);
                    RowPhase = AnimPhase.Idle;
                }
            }

            private void TickNumber(float dt)
            {
                if (NumberPhase == AnimPhase.Idle || NumberPhase == AnimPhase.Hidden)
                {
                    return;
                }

                NumberElapsed += dt;
                float t = NumberDuration > 0.0001f ? Mathf.Clamp01(NumberElapsed / NumberDuration) : 1f;

                if (NumberPhase == AnimPhase.Sinking)
                {
                    float easedIn = t * t * t;
                    ApplyNumberPose(-UpdateTravelY * easedIn, 1f - easedIn);
                    if (t >= 1f)
                    {
                        if (HasPendingSwap)
                        {
                            HasPendingSwap = false;
                            NumberColor = PendingNumberColor;
                            if (NumberLabel != null)
                            {
                                if (PendingNumberFont != null)
                                {
                                    NumberLabel.font = PendingNumberFont;
                                }

                                NumberLabel.fontStyle = PendingNumberStyle;
                                NumberLabel.text = PendingNumberText;
                            }

                            LayoutRow();
                        }

                        NumberPhase = AnimPhase.Emerging;
                        NumberElapsed = 0f;
                        NumberDuration = FloatUpDuration;
                        ApplyNumberPose(-UpdateTravelY, 0f);
                    }

                    return;
                }

                // Emerging
                float inv = 1f - t;
                float easedOut = 1f - inv * inv * inv;
                ApplyNumberPose(Mathf.Lerp(-UpdateTravelY, 0f, easedOut), easedOut);
                if (t >= 1f)
                {
                    ApplyNumberPose(0f, 1f);
                    NumberPhase = AnimPhase.Idle;
                }
            }

            public void LayoutRow()
            {
                float prefixWidth = PrefixLabel != null ? Mathf.Max(0f, PrefixLabel.preferredWidth) : 0f;
                float numberWidth = NumberLabel != null ? Mathf.Max(0f, NumberLabel.preferredWidth) : 0f;
                float suffixWidth = SuffixLabel != null ? Mathf.Max(0f, SuffixLabel.preferredWidth) : 0f;

                float totalWidth = prefixWidth + SegmentGap + numberWidth;
                if (SuffixLabel != null)
                {
                    totalWidth += SegmentGap + suffixWidth;
                }

                float cursorX = -totalWidth * 0.5f;

                if (PrefixRect != null)
                {
                    PrefixRect.sizeDelta = new Vector2(prefixWidth + 4f, MaskHeight);
                    PrefixRect.anchoredPosition = new Vector2(cursorX + prefixWidth * 0.5f, 0f);
                }

                cursorX += prefixWidth + SegmentGap;

                float clipWidth = numberWidth + ClipHorizontalPadding;
                if (NumberClipRect != null)
                {
                    NumberClipRect.sizeDelta = new Vector2(clipWidth, MaskHeight);
                    NumberClipRect.anchoredPosition = new Vector2(cursorX + numberWidth * 0.5f, 0f);
                }

                if (NumberRect != null)
                {
                    NumberRect.sizeDelta = new Vector2(clipWidth, MaskHeight);
                    Vector2 pos = NumberRect.anchoredPosition;
                    NumberRect.anchoredPosition = new Vector2(0f, pos.y);
                }

                if (SuffixRect != null && SuffixLabel != null)
                {
                    cursorX += numberWidth + SegmentGap;
                    SuffixRect.sizeDelta = new Vector2(suffixWidth + 4f, MaskHeight);
                    SuffixRect.anchoredPosition = new Vector2(cursorX + suffixWidth * 0.5f, 0f);
                }
            }

            private void ApplyRowRevealPose(float offsetY, float alpha)
            {
                float clampedAlpha = Mathf.Clamp01(alpha);
                if (RowInner != null)
                {
                    RowInner.anchoredPosition = new Vector2(0f, offsetY);
                }

                SetLabelAlpha(PrefixLabel, StaticTextColor, clampedAlpha);
                SetLabelAlpha(SuffixLabel, StaticTextColor, clampedAlpha);

                if (NumberPhase == AnimPhase.Idle)
                {
                    SetLabelAlpha(NumberLabel, NumberColor, clampedAlpha);
                }
            }

            private void ApplyNumberPose(float offsetY, float alpha)
            {
                if (NumberRect != null)
                {
                    NumberRect.anchoredPosition = new Vector2(0f, offsetY);
                }

                float rowAlpha = RowPhase == AnimPhase.Hidden
                    ? 0f
                    : (RowPhase == AnimPhase.Emerging && RevealDuration > 0.0001f
                        ? Mathf.Clamp01(RowElapsed / RevealDuration)
                        : 1f);
                SetLabelAlpha(NumberLabel, NumberColor, Mathf.Clamp01(alpha) * rowAlpha);
            }

            private static void SetLabelAlpha(Text label, Color baseColor, float alpha)
            {
                if (label == null)
                {
                    return;
                }

                Color c = baseColor;
                c.a = baseColor.a * alpha;
                label.color = c;
            }
        }

        private Camera targetCamera;
        private Vector3 anchorWorld;
        private float worldScale;
        private Canvas worldCanvas;
        private Font uiFont;
        private Font serifFont;
        private IndicatorRow phaseRow;
        private IndicatorRow roundRow;

        private const string EndgamePhaseSymbol = "?";
        private const string EndgameRoundSymbol = "??";

        private bool hasRevealed;
        private bool displayedEndgame;
        private int displayedRound = 1;
        private MonsterPhase displayedPhase = MonsterPhase.Early;

        public static BoardCenterIndicator Create(
            Transform parent,
            Vector3 discTopWorld,
            float discRadius,
            Camera camera)
        {
            Transform existing = parent != null ? parent.Find(ObjectName) : null;
            if (existing != null)
            {
                Destroy(existing.gameObject);
            }

            GameObject rootObj = new GameObject(
                ObjectName,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler));
            if (parent != null)
            {
                rootObj.transform.SetParent(parent, false);
            }

            BoardCenterIndicator indicator = rootObj.AddComponent<BoardCenterIndicator>();
            indicator.Initialize(discTopWorld, discRadius, camera);
            return indicator;
        }

        private void Initialize(Vector3 discTopWorld, float discRadius, Camera camera)
        {
            targetCamera = camera;
            anchorWorld = discTopWorld;
            float radius = discRadius > 0.1f ? discRadius : DefaultRadius;
            float worldWidth = radius * WidthToRadiusRatio;
            worldScale = worldWidth / CanvasWidth;

            worldCanvas = GetComponent<Canvas>();
            worldCanvas.renderMode = RenderMode.WorldSpace;
            worldCanvas.worldCamera = camera;
            worldCanvas.sortingOrder = 0;

            CanvasScaler scaler = GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 2f;

            RectTransform rootRect = GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.localScale = Vector3.one * worldScale;

            uiFont = DynamicFontGuard.GetUiFont();
            serifFont = DynamicFontGuard.GetSerifFont();
            if (uiFont != null)
            {
                uiFont.RequestCharactersInTexture("阶段①②③", PhaseFontSize, FontStyle.Bold);
                uiFont.RequestCharactersInTexture("第轮0123456789", RoundFontSize, FontStyle.Bold);
            }

            if (serifFont != null)
            {
                serifFont.RequestCharactersInTexture("?", PhaseFontSize, FontStyle.Normal);
                serifFont.RequestCharactersInTexture("?", RoundFontSize, FontStyle.Normal);
            }

            phaseRow = CreateRow(
                rootRect,
                "PhaseRow",
                PhaseMaskCenterY,
                PhaseMaskHeight,
                PhaseFontSize,
                PhaseSpaceGap,
                "阶段",
                "①",
                null,
                EarlyPhaseColor,
                uiFont);
            roundRow = CreateRow(
                rootRect,
                "RoundRow",
                RoundMaskCenterY,
                RoundMaskHeight,
                RoundFontSize,
                RoundSpaceGap,
                "第",
                "1",
                "轮",
                StaticTextColor,
                uiFont);

            phaseRow.SetImmediateHidden();
            roundRow.SetImmediateHidden();
            SyncTransformToCamera();
        }

        private static IndicatorRow CreateRow(
            RectTransform parent,
            string rowName,
            float maskCenterY,
            float maskHeight,
            int fontSize,
            float segmentGap,
            string prefixText,
            string initialNumberText,
            string suffixText,
            Color initialNumberColor,
            Font font)
        {
            GameObject rowMaskObj = new GameObject(rowName + "Mask", typeof(RectTransform), typeof(RectMask2D));
            RectTransform rowMaskRect = rowMaskObj.GetComponent<RectTransform>();
            rowMaskRect.SetParent(parent, false);
            rowMaskRect.anchorMin = new Vector2(0.5f, 0.5f);
            rowMaskRect.anchorMax = new Vector2(0.5f, 0.5f);
            rowMaskRect.pivot = new Vector2(0.5f, 0.5f);
            rowMaskRect.anchoredPosition = new Vector2(0f, maskCenterY);
            rowMaskRect.sizeDelta = new Vector2(CanvasWidth - 16f, maskHeight);

            GameObject innerObj = new GameObject(rowName + "Inner", typeof(RectTransform));
            RectTransform innerRect = innerObj.GetComponent<RectTransform>();
            innerRect.SetParent(rowMaskRect, false);
            innerRect.anchorMin = new Vector2(0.5f, 0.5f);
            innerRect.anchorMax = new Vector2(0.5f, 0.5f);
            innerRect.pivot = new Vector2(0.5f, 0.5f);
            innerRect.anchoredPosition = Vector2.zero;
            innerRect.sizeDelta = new Vector2(CanvasWidth - 16f, maskHeight);

            CreateLabel(
                innerRect,
                "Prefix",
                prefixText,
                fontSize,
                StaticTextColor,
                font,
                out RectTransform prefixRect,
                out Text prefixLabel);

            GameObject numberClipObj = new GameObject("NumberMask", typeof(RectTransform), typeof(RectMask2D));
            RectTransform numberClipRect = numberClipObj.GetComponent<RectTransform>();
            numberClipRect.SetParent(innerRect, false);
            numberClipRect.anchorMin = new Vector2(0.5f, 0.5f);
            numberClipRect.anchorMax = new Vector2(0.5f, 0.5f);
            numberClipRect.pivot = new Vector2(0.5f, 0.5f);
            numberClipRect.anchoredPosition = Vector2.zero;
            numberClipRect.sizeDelta = new Vector2(fontSize + ClipHorizontalPadding, maskHeight);

            CreateLabel(
                numberClipRect,
                "Number",
                initialNumberText,
                fontSize,
                initialNumberColor,
                font,
                out RectTransform numberRect,
                out Text numberLabel);

            RectTransform suffixRect = null;
            Text suffixLabel = null;
            if (!string.IsNullOrEmpty(suffixText))
            {
                CreateLabel(
                    innerRect,
                    "Suffix",
                    suffixText,
                    fontSize,
                    StaticTextColor,
                    font,
                    out suffixRect,
                    out suffixLabel);
            }

            IndicatorRow row = new IndicatorRow
            {
                RowInner = innerRect,
                PrefixRect = prefixRect,
                PrefixLabel = prefixLabel,
                NumberClipRect = numberClipRect,
                NumberRect = numberRect,
                NumberLabel = numberLabel,
                SuffixRect = suffixRect,
                SuffixLabel = suffixLabel,
                MaskHeight = maskHeight,
                SegmentGap = segmentGap,
                NumberColor = initialNumberColor,
                RowPhase = AnimPhase.Hidden,
                NumberPhase = AnimPhase.Idle
            };
            row.LayoutRow();
            return row;
        }

        private static void CreateLabel(
            RectTransform parent,
            string objectName,
            string initialText,
            int fontSize,
            Color initialColor,
            Font font,
            out RectTransform rect,
            out Text label)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;

            label = go.GetComponent<Text>();
            label.text = initialText;
            label.font = font;
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.color = initialColor;

            Outline outline = go.AddComponent<PixelOutline>();
            outline.effectColor = OutlineColor;
            outline.effectDistance = new Vector2(2f, -2f);
        }

        public void Reveal(int roundNumber, MonsterPhase phase, bool isEndgameActive = false)
        {
            displayedRound = Mathf.Max(1, roundNumber);
            displayedPhase = phase;
            displayedEndgame = isEndgameActive;
            hasRevealed = true;

            Font targetFont = isEndgameActive ? (serifFont ?? uiFont) : uiFont;
            FontStyle targetStyle = isEndgameActive ? FontStyle.Normal : FontStyle.Bold;
            phaseRow?.StartReveal(
                isEndgameActive ? EndgamePhaseSymbol : PhaseSymbol(displayedPhase),
                isEndgameActive ? StaticTextColor : PhaseColor(displayedPhase),
                0f,
                targetFont,
                targetStyle);
            roundRow?.StartReveal(
                isEndgameActive ? EndgameRoundSymbol : displayedRound.ToString(),
                StaticTextColor,
                RevealStaggerDelay,
                targetFont,
                targetStyle);
        }

        public void SetState(int roundNumber, MonsterPhase phase, bool isEndgameActive = false)
        {
            int nextRound = Mathf.Max(1, roundNumber);
            if (!hasRevealed)
            {
                displayedRound = nextRound;
                displayedPhase = phase;
                displayedEndgame = isEndgameActive;
                return;
            }

            if (isEndgameActive)
            {
                if (!displayedEndgame)
                {
                    displayedEndgame = true;
                    displayedPhase = phase;
                    displayedRound = nextRound;
                    Font questionFont = serifFont != null ? serifFont : uiFont;
                    phaseRow?.TransitionNumber(EndgamePhaseSymbol, StaticTextColor, questionFont, FontStyle.Normal);
                    roundRow?.TransitionNumber(EndgameRoundSymbol, StaticTextColor, questionFont, FontStyle.Normal);
                }

                return;
            }

            if (displayedEndgame || phase != displayedPhase)
            {
                displayedPhase = phase;
                phaseRow?.TransitionNumber(
                    PhaseSymbol(displayedPhase),
                    PhaseColor(displayedPhase),
                    uiFont,
                    FontStyle.Bold);
            }

            if (displayedEndgame || nextRound != displayedRound)
            {
                displayedRound = nextRound;
                roundRow?.TransitionNumber(
                    displayedRound.ToString(),
                    StaticTextColor,
                    uiFont,
                    FontStyle.Bold);
            }

            displayedEndgame = false;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            phaseRow?.Tick(dt);
            roundRow?.Tick(dt);
        }

        private void LateUpdate()
        {
            SyncTransformToCamera();
        }

        private Camera cachedFallbackCamera;
        private Vector3 lastSyncedCameraForward;
        private Vector3 lastSyncedAnchorWorld;
        private bool hasSyncedTransform;

        private void SyncTransformToCamera()
        {
            Camera cam = targetCamera;
            if (cam == null)
            {
                if (cachedFallbackCamera == null || !cachedFallbackCamera.isActiveAndEnabled)
                {
                    cachedFallbackCamera = Camera.main;
                }

                cam = cachedFallbackCamera;
            }

            if (cam == null)
            {
                return;
            }

            if (worldCanvas != null && worldCanvas.worldCamera != cam)
            {
                worldCanvas.worldCamera = cam;
            }

            Vector3 camForward = cam.transform.forward;
            if (hasSyncedTransform &&
                (camForward - lastSyncedCameraForward).sqrMagnitude <= 0.000001f &&
                (anchorWorld - lastSyncedAnchorWorld).sqrMagnitude <= 0.000001f)
            {
                return;
            }

            lastSyncedCameraForward = camForward;
            lastSyncedAnchorWorld = anchorWorld;
            hasSyncedTransform = true;

            Vector3 flatForward = Vector3.ProjectOnPlane(camForward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.ProjectOnPlane(cam.transform.up, Vector3.up);
            }

            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.forward;
            }
            else
            {
                flatForward.Normalize();
            }

            // 平躺贴合在圆柱上表面（局部 -Z 朝世界 +Y），绕 Y 轴朝向使局部 +X 与摄像机水平轴平行。
            transform.rotation = Quaternion.LookRotation(Vector3.down, flatForward);
            transform.position = anchorWorld + Vector3.up * SurfaceClearanceWorld;
        }

        private static string PhaseSymbol(MonsterPhase phase)
        {
            switch (phase)
            {
                case MonsterPhase.Mid:
                    return "②";
                case MonsterPhase.Late:
                    return "③";
                default:
                    return "①";
            }
        }

        private static Color PhaseColor(MonsterPhase phase)
        {
            switch (phase)
            {
                case MonsterPhase.Mid:
                    return MidPhaseColor;
                case MonsterPhase.Late:
                    return LatePhaseColor;
                default:
                    return EarlyPhaseColor;
            }
        }
    }
}
