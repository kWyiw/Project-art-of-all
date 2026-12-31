using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Map2 右下角 D6 骰子 HUD（正式实装 · 方案 B 实时真 3D 投影立方体 + 窄战术底座）：
    /// - 底层铺设宽大透明防穿透护盾（274×276），封死右下角边距与抛起上方热区，彻底阻止聚焦后方 3D 地图浮标；
    /// - 上半舞台使用纯 uGUI 实时 3D 透视投影立方体（6 面真实标准 D6 拓扑，对面之和为 7，法线平滑 Map2 着色 + 2px 锐黑描边）；
    /// - 动效：待掷固定轻浮 → 悬停平滑加速 3D 多轴自转 → 点击抛起多轴狂转并砸回底座弹性过冲定格 → 精准落于目标点数面。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DicePanelSchemeBView : MonoBehaviour, IDicePanelView
    {
        // --- 尺寸与布局常量（以面板左下角 (0, 0) 为基准，视觉尺寸 220 x 188） ---
        public const float PanelWidth = 220f;
        public const float PanelHeight = 188f;
        public const float DefaultOffsetX = -24f;
        public const float DefaultOffsetY = 24f;

        // 宽大防穿透遮罩扩展（向左扩 30px 距 88px 撕毁区仍留 8px 缓冲；向右/下贴死屏幕边缘 24px；向上罩住抛起峰值与徽章）
        private const float ShieldExpandLeft = 30f;
        private const float ShieldExpandBottom = 24f;
        private const float ShieldExpandRight = 24f;
        private const float ShieldExpandTop = 64f;

        // 舒适交互热区（略宽于可视轮廓，不抢边角留白防误触）
        private const float HitExpandLeft = 10f;
        private const float HitExpandBottom = 8f;
        private const float HitExpandRight = 10f;
        private const float HitExpandTop = 22f;

        private const float PedestalHeight = 42f;
        private const float PedestalSlant = 18f;
        private const float CubePivotBaseX = 110f;
        private const float CubePivotBaseY = 114f;
        private const float CubeCanvasSize = 156f;

        // 动画时长与参数
        private const float RollDuration = 0.52f;
        private const float RollImpactT = 0.74f;
        private const float RollPeakLift = 38f;
        private const float HoverMaxSpinSpeed = 320f;
        private const float ModifierPulseDuration = 0.36f;

        // 经典三面立体展示基准角（匹配原 92×92 正面 + (+22,+18) 薄斜切黄金比例）：+X 俯看顶面(13°)，-Y 露出右侧面(-15°)
        private static readonly Quaternion ShowcaseBiasRotation = Quaternion.Euler(13f, -15f, 0f);
        private static readonly Quaternion ReadyRestRotation = Quaternion.Euler(13f, -15f, -3f);

        // --- Map2 权威调色板 ---
        private static readonly Color InkBlack = new Color(0.071f, 0.078f, 0.102f, 1f);        // #12141A
        private static readonly Color PaperWhite = Color.white;                                 // #FFFFFF
        private static readonly Color TacticalYellow = new Color(0.969f, 0.780f, 0.059f, 1f);   // #F7C70F
        private static readonly Color YellowHoverTop = new Color(1.000f, 0.910f, 0.459f, 1f);   // #FFE875
        private static readonly Color YellowPressFace = new Color(1.000f, 0.973f, 0.863f, 1f);  // #FFF8DC
        private static readonly Color YellowPressTop = new Color(0.898f, 0.710f, 0.039f, 1f);   // #E5B50A
        private static readonly Color BrassRight = new Color(0.851f, 0.631f, 0.086f, 1f);       // #D9A116
        private static readonly Color BrassHoverRight = new Color(0.922f, 0.690f, 0.271f, 1f);  // #EBB045
        private static readonly Color BrassPressRight = new Color(0.722f, 0.525f, 0.043f, 1f);  // #B8860B
        private static readonly Color RhodesCyan = new Color(0.000f, 0.659f, 0.980f, 1f);       // #00A8FA
        private static readonly Color SuccessGreen = new Color(0.122f, 0.561f, 0.278f, 1f);     // #1F8F47
        private static readonly Color DangerRed = new Color(0.839f, 0.220f, 0.200f, 1f);        // #D63833
        private static readonly Color DangerRedLight = new Color(1.000f, 0.420f, 0.400f, 1f);   // #FF6B66
        private static readonly Color WarningAmber = new Color(0.761f, 0.490f, 0.020f, 1f);     // #C27D05

        private static readonly Color ResolvedTopBevel = new Color(0.933f, 0.953f, 0.980f, 1f); // #EEF3FA
        private static readonly Color ResolvedRightBevel = new Color(0.776f, 0.808f, 0.859f, 1f); // #C6CEDB

        private static readonly Color StandbyFront = new Color(0.902f, 0.910f, 0.929f, 1f);     // #E6E8ED
        private static readonly Color StandbyTop = new Color(0.863f, 0.875f, 0.902f, 1f);       // #DCDFE6
        private static readonly Color StandbyRight = new Color(0.741f, 0.765f, 0.808f, 1f);     // #BDC3CE
        private static readonly Color StandbyOutline = new Color(0.294f, 0.322f, 0.376f, 1f);   // #4B5260
        private static readonly Color StandbyMutedInk = new Color(0.420f, 0.459f, 0.522f, 1f);  // #6B7585
        private static readonly Color StandbyGray = new Color(0.549f, 0.580f, 0.620f, 1f);      // #8C949E
        private static readonly Color StandbyTextLight = new Color(0.643f, 0.675f, 0.722f, 1f); // #A4ACB8
        private static readonly Color StandbyPedestalBg = new Color(0.137f, 0.153f, 0.188f, 1f);// #232730

        private static readonly Color DebugFront = new Color(0.118f, 0.133f, 0.169f, 1f);       // #1E222B
        private static readonly Color KeycapBevelYellow = new Color(0.722f, 0.565f, 0.024f, 1f);// #B89006
        private static readonly Color KeycapDarkBg = new Color(0.169f, 0.188f, 0.231f, 1f);     // #2B303B
        private static readonly Color KeycapDarkBevel = new Color(0.086f, 0.098f, 0.125f, 1f);  // #161920
        private static readonly Color PedestalShadowColor = new Color(0f, 0f, 0f, 0.36f);

        private static Texture2D cachedStandbyStripeTexture;

        // --- 绑定引用 ---
        private RectTransform rootRect;
        private Button interactableButton;
        private RectTransform pedestalRootRect;

        private DiceGroundShadowGraphic groundShadow;
        private RectTransform cubePivot;
        private FacetedD6CubeGraphic cubeGraphic;
        private Text frontFaceText;

        private RectTransform readoutChipRect;
        private Image readoutChipAccent;
        private Text readoutChipText;

        private RectTransform modifierBadgeRect;
        private Image modifierBadgeBg;
        private Image modifierAccentBar;
        private RectTransform modifierDiamondRect;
        private Image modifierDiamondImg;
        private Text modifierBadgeText;

        private TrapezoidGraphic pedestalBody;
        private GameObject pedestalStripeClip;
        private RawImage pedestalLockedStripe;
        private TrapezoidGraphic pedestalTopAccent;
        private Image pedestalLeftTick;
        private Text pedestalLabel;
        private RectTransform pedestalLabelRect;

        private GameObject keycapRoot;
        private Image keycapBevelImg;
        private Image keycapFaceImg;
        private Text keycapText;

        // --- 运行时状态 ---
        private DicePanelVisualState currentState = DicePanelVisualState.Ready;
        private DicePanelVisualState stateBeforeDebug = DicePanelVisualState.Ready;
        private bool isInteractable = true;
        private bool isPointerHovered;
        private bool isPointerPressed;
        private bool previewLocked;

        private int activeModifier;
        private int resolvedValue;
        private int resolvedModifier;
        private string resolvedActorLabel;
        private bool hasResolvedValue;

        private int standbyValue;
        private int standbyModifier;
        private string standbyStatusLabel;

        private string debugBuffer = string.Empty;
        private string debugHintText = string.Empty;

        // --- 实时 3D 动效状态（零 GC 分配） ---
        private float bobPhase;
        private float hoverSpinSpeed;
        private float hoverAxisTime;
        private bool isShowingSpinningPips;

        private Quaternion currentCubeRot = ReadyRestRotation;
        private Quaternion rollTargetRot = ShowcaseBiasRotation;
        private Quaternion rollStartOffset = Quaternion.identity;
        private Vector3 rollSpinAxis = new Vector3(0.55f, 0.72f, 0.42f).normalized;
        private float rollElapsed;
        private bool rollImpactTriggered;
        private int rollSequenceCounter;

        private int pendingResultValue = 1;
        private int pendingAppliedModifier;
        private string pendingActorLabel;

        private float modifierPulseElapsed = ModifierPulseDuration;
        private float chipPopElapsed = 1f;
        private const float ChipPopDuration = 0.24f;

        private float animOffsetY;
        private float animScaleX = 1f;
        private float animScaleY = 1f;
        private float animShadowLift;
        private float pedestalShakeY;

        public RectTransform RootRect => rootRect != null ? rootRect : (RectTransform)transform;
        public Button InteractableButton => interactableButton;
        public GameObject RootObject => gameObject;
        public bool IsRollingAnimationActive =>
            !previewLocked &&
            currentState == DicePanelVisualState.Rolling &&
            gameObject.activeInHierarchy;

        public static DicePanelSchemeBView Create(RectTransform parent, Font bodyFont)
        {
            Font uiFont = bodyFont != null ? bodyFont : DynamicFontGuard.GetUiFont();
            Font serifFont = DynamicFontGuard.GetSerifFont();
            if (serifFont == null)
            {
                serifFont = uiFont;
            }

            // 1. 根节点（保持 220×188 布局口径，兼容 CardBandController / 战斗隐藏 / AVG 滑出）
            GameObject rootObj = new GameObject("DicePanelSchemeB", typeof(RectTransform));
            RectTransform root = rootObj.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(1f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(1f, 0f);
            root.anchoredPosition = new Vector2(DefaultOffsetX, DefaultOffsetY);
            root.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            DicePanelSchemeBView view = rootObj.AddComponent<DicePanelSchemeBView>();
            view.rootRect = root;

            // 2. 最底层宽大防穿透遮罩（独立兄弟节点，彻底阻断后方 3D 棋盘地块浮标/立牌聚焦，不误触按钮）
            view.BuildRaycastShield(root);

            // 3. 底部窄战术底座（42px 高，镜像斜切 RightSlant=18）
            view.BuildPedestal(root, uiFont);

            // 4. 底座表面投影层（与骰块解耦，按离地高度压缩/柔和）
            view.BuildGroundShadow(root);

            // 5. 上部实时真 3D 投影 D6 骰块舞台
            view.BuildCubeStage(root, serifFont);

            // 6. 独立修正徽章（浮动于骰块左上角）
            view.BuildModifierBadge(root, serifFont);

            // 7. 顶层舒适交互热区（Button + 指针事件转发器 + 右键调试）
            view.BuildHitArea(root);

            view.ResetToReady(0);
            view.SnapPoseImmediate();
            return view;
        }

        private void BuildRaycastShield(RectTransform root)
        {
            GameObject shieldObj = new GameObject(
                "RaycastShield",
                typeof(RectTransform),
                typeof(Image));
            RectTransform shieldRect = shieldObj.GetComponent<RectTransform>();
            shieldRect.SetParent(root, false);
            shieldRect.anchorMin = Vector2.zero;
            shieldRect.anchorMax = Vector2.one;
            shieldRect.offsetMin = new Vector2(-ShieldExpandLeft, -ShieldExpandBottom);
            shieldRect.offsetMax = new Vector2(ShieldExpandRight, ShieldExpandTop);

            Image shieldImg = shieldObj.GetComponent<Image>();
            shieldImg.color = new Color(0f, 0f, 0f, 0f);
            shieldImg.raycastTarget = true;
        }

        private void BuildHitArea(RectTransform root)
        {
            GameObject hitObj = new GameObject(
                "DiceHitArea",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button));
            RectTransform hitRect = hitObj.GetComponent<RectTransform>();
            hitRect.SetParent(root, false);
            hitRect.anchorMin = Vector2.zero;
            hitRect.anchorMax = Vector2.one;
            hitRect.offsetMin = new Vector2(-HitExpandLeft, -HitExpandBottom);
            hitRect.offsetMax = new Vector2(HitExpandRight, HitExpandTop);

            Image hitImg = hitObj.GetComponent<Image>();
            hitImg.color = new Color(1f, 1f, 1f, 0f);
            hitImg.raycastTarget = true;

            Button button = hitObj.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hitImg;
            interactableButton = button;

            DiceHitAreaRelay relay = hitObj.AddComponent<DiceHitAreaRelay>();
            relay.Bind(this);
        }

        private void BuildPedestal(RectTransform root, Font uiFont)
        {
            GameObject pedestalObj = new GameObject("PedestalRoot", typeof(RectTransform));
            pedestalRootRect = pedestalObj.GetComponent<RectTransform>();
            pedestalRootRect.SetParent(root, false);
            SetBottomLeftBox(pedestalRootRect, 0f, 0f, PanelWidth, PedestalHeight);

            TrapezoidGraphic shadow = CreatePedestalTrapezoid(
                pedestalRootRect,
                "PedestalShadow",
                PedestalShadowColor,
                new Vector2(5f, -5f),
                new Vector2(5f, -5f));
            shadow.raycastTarget = false;

            TrapezoidGraphic outline = CreatePedestalTrapezoid(
                pedestalRootRect,
                "PedestalOutline",
                InkBlack,
                new Vector2(-2f, -2f),
                new Vector2(2f, 2f));
            outline.raycastTarget = false;

            pedestalBody = CreatePedestalTrapezoid(
                pedestalRootRect,
                "PedestalBody",
                InkBlack,
                Vector2.zero,
                Vector2.zero);
            pedestalBody.raycastTarget = false;

            GameObject stripeClipObj = new GameObject(
                "PedestalStripeClip",
                typeof(RectTransform),
                typeof(TrapezoidGraphic),
                typeof(Mask));
            RectTransform stripeClipRect = stripeClipObj.GetComponent<RectTransform>();
            stripeClipRect.SetParent(pedestalRootRect, false);
            Stretch(stripeClipRect);
            TrapezoidGraphic clipTrap = stripeClipObj.GetComponent<TrapezoidGraphic>();
            clipTrap.color = PaperWhite;
            clipTrap.MirrorHorizontal = true;
            clipTrap.RightSlant = PedestalSlant;
            clipTrap.BottomLeftLift = 0f;
            clipTrap.raycastTarget = false;

            Mask mask = stripeClipObj.GetComponent<Mask>();
            mask.showMaskGraphic = false;

            GameObject stripeObj = new GameObject(
                "PedestalLockedStripe",
                typeof(RectTransform),
                typeof(RawImage));
            RectTransform stripeRect = stripeObj.GetComponent<RectTransform>();
            stripeRect.SetParent(stripeClipRect, false);
            Stretch(stripeRect);
            pedestalLockedStripe = stripeObj.GetComponent<RawImage>();
            pedestalLockedStripe.texture = GetStandbyStripeTexture();
            pedestalLockedStripe.color = new Color(1f, 1f, 1f, 0.22f);
            pedestalLockedStripe.uvRect = new Rect(0f, 0f, PanelWidth / 28f, PedestalHeight / 28f);
            pedestalLockedStripe.raycastTarget = false;
            stripeObj.AddComponent<LockedStripeScroller>();

            pedestalStripeClip = stripeClipObj;
            pedestalStripeClip.SetActive(false);

            GameObject topAccentObj = new GameObject("PedestalTopAccent", typeof(RectTransform), typeof(TrapezoidGraphic));
            RectTransform topAccentRect = topAccentObj.GetComponent<RectTransform>();
            topAccentRect.SetParent(pedestalRootRect, false);
            SetBottomLeftBox(topAccentRect, 0f, PedestalHeight - 3f, PanelWidth, 3f);
            pedestalTopAccent = topAccentObj.GetComponent<TrapezoidGraphic>();
            pedestalTopAccent.color = TacticalYellow;
            pedestalTopAccent.MirrorHorizontal = true;
            pedestalTopAccent.RightSlant = PedestalSlant * (3f / PedestalHeight);
            pedestalTopAccent.BottomLeftLift = 0f;
            pedestalTopAccent.raycastTarget = false;

            GameObject tickObj = new GameObject("PedestalLeftTick", typeof(RectTransform), typeof(Image));
            RectTransform tickRect = tickObj.GetComponent<RectTransform>();
            tickRect.SetParent(pedestalRootRect, false);
            SetBottomLeftBox(tickRect, 18f, 12f, 4f, 16f);
            pedestalLeftTick = tickObj.GetComponent<Image>();
            pedestalLeftTick.color = TacticalYellow;
            pedestalLeftTick.raycastTarget = false;

            pedestalLabel = CreateText(
                pedestalRootRect,
                "PedestalLabel",
                "ROLL D6",
                uiFont,
                15,
                FontStyle.Bold,
                PaperWhite,
                TextAnchor.MiddleLeft);
            pedestalLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            pedestalLabelRect = pedestalLabel.rectTransform;
            SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 122f, 34f);

            keycapRoot = new GameObject("KeycapBadge", typeof(RectTransform));
            RectTransform keycapRect = keycapRoot.GetComponent<RectTransform>();
            keycapRect.SetParent(pedestalRootRect, false);
            SetBottomLeftBox(keycapRect, 154f, 9f, 58f, 22f);

            GameObject bevelObj = new GameObject("KeycapBevel", typeof(RectTransform), typeof(Image));
            RectTransform bevelRect = bevelObj.GetComponent<RectTransform>();
            bevelRect.SetParent(keycapRect, false);
            Stretch(bevelRect);
            keycapBevelImg = bevelObj.GetComponent<Image>();
            keycapBevelImg.color = KeycapBevelYellow;
            keycapBevelImg.raycastTarget = false;

            GameObject faceObj = new GameObject("KeycapFace", typeof(RectTransform), typeof(Image));
            RectTransform faceRect = faceObj.GetComponent<RectTransform>();
            faceRect.SetParent(keycapRect, false);
            SetBottomLeftBox(faceRect, 0f, 2f, 58f, 20f);
            keycapFaceImg = faceObj.GetComponent<Image>();
            keycapFaceImg.color = TacticalYellow;
            keycapFaceImg.raycastTarget = false;

            keycapText = CreateText(
                keycapRect,
                "KeycapText",
                "SPACE",
                uiFont,
                11,
                FontStyle.Bold,
                InkBlack,
                TextAnchor.MiddleCenter);
            SetBottomLeftBox(keycapText.rectTransform, 0f, 2f, 58f, 20f);
        }

        private void BuildGroundShadow(RectTransform root)
        {
            GameObject shadowObj = new GameObject(
                "CubeGroundShadow",
                typeof(RectTransform),
                typeof(DiceGroundShadowGraphic));
            RectTransform shadowRect = shadowObj.GetComponent<RectTransform>();
            shadowRect.SetParent(root, false);
            shadowRect.anchorMin = Vector2.zero;
            shadowRect.anchorMax = Vector2.zero;
            shadowRect.pivot = new Vector2(0.5f, 0.5f);
            shadowRect.anchoredPosition = new Vector2(110f, 48f);
            shadowRect.sizeDelta = new Vector2(148f, 28f);

            groundShadow = shadowObj.GetComponent<DiceGroundShadowGraphic>();
            groundShadow.raycastTarget = false;
            groundShadow.SetLift(0f);
        }

        private void BuildCubeStage(RectTransform root, Font serifFont)
        {
            GameObject pivotObj = new GameObject("CubePivot", typeof(RectTransform));
            cubePivot = pivotObj.GetComponent<RectTransform>();
            cubePivot.SetParent(root, false);
            cubePivot.anchorMin = Vector2.zero;
            cubePivot.anchorMax = Vector2.zero;
            cubePivot.pivot = new Vector2(0.5f, 0.5f);
            cubePivot.anchoredPosition = new Vector2(CubePivotBaseX, CubePivotBaseY);
            cubePivot.sizeDelta = new Vector2(CubeCanvasSize, CubeCanvasSize);

            // 实时真 3D 透视投影 D6 立方体
            GameObject cubeObj = new GameObject(
                "FacetedD6Cube",
                typeof(RectTransform),
                typeof(FacetedD6CubeGraphic));
            RectTransform cubeRect = cubeObj.GetComponent<RectTransform>();
            cubeRect.SetParent(cubePivot, false);
            Stretch(cubeRect);
            cubeGraphic = cubeObj.GetComponent<FacetedD6CubeGraphic>();
            cubeGraphic.raycastTarget = false;

            // 正面衬线文字层（静止 Ready 显示 "D6"，DebugInput 显示 "24_"，>6 显示大数字）
            frontFaceText = CreateText(
                cubePivot,
                "FrontFaceText",
                "D6",
                serifFont,
                36,
                FontStyle.Bold,
                InkBlack,
                TextAnchor.MiddleCenter);
            frontFaceText.horizontalOverflow = HorizontalWrapMode.Overflow;
            frontFaceText.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform frontTextRect = frontFaceText.rectTransform;
            frontTextRect.anchorMin = new Vector2(0.5f, 0.5f);
            frontTextRect.anchorMax = new Vector2(0.5f, 0.5f);
            frontTextRect.pivot = new Vector2(0.5f, 0.5f);
            frontTextRect.anchoredPosition = new Vector2(-11f, -6f);
            frontTextRect.sizeDelta = new Vector2(84f, 84f);

            // Resolved 态右上角浮动数字芯片（挂在 root 上，落定时弹入）
            GameObject chipObj = new GameObject("ReadoutChip", typeof(RectTransform));
            readoutChipRect = chipObj.GetComponent<RectTransform>();
            readoutChipRect.SetParent(root, false);
            readoutChipRect.anchorMin = Vector2.zero;
            readoutChipRect.anchorMax = Vector2.zero;
            readoutChipRect.pivot = new Vector2(0.5f, 0.5f);
            readoutChipRect.anchoredPosition = new Vector2(166f, 162f);
            readoutChipRect.sizeDelta = new Vector2(34f, 32f);

            GameObject chipShadowObj = new GameObject("ChipShadow", typeof(RectTransform), typeof(Image));
            RectTransform chipShadowRect = chipShadowObj.GetComponent<RectTransform>();
            chipShadowRect.SetParent(readoutChipRect, false);
            chipShadowRect.anchorMin = Vector2.zero;
            chipShadowRect.anchorMax = Vector2.one;
            chipShadowRect.offsetMin = new Vector2(3f, -3f);
            chipShadowRect.offsetMax = new Vector2(3f, -3f);
            Image chipShadowImg = chipShadowObj.GetComponent<Image>();
            chipShadowImg.color = new Color(0f, 0f, 0f, 0.30f);
            chipShadowImg.raycastTarget = false;

            GameObject chipInnerObj = new GameObject("ChipBody", typeof(RectTransform), typeof(Image));
            RectTransform chipInnerRect = chipInnerObj.GetComponent<RectTransform>();
            chipInnerRect.SetParent(readoutChipRect, false);
            Stretch(chipInnerRect);
            Image chipBodyImg = chipInnerObj.GetComponent<Image>();
            chipBodyImg.color = InkBlack;
            chipBodyImg.raycastTarget = false;

            GameObject chipAccentObj = new GameObject("ChipTopAccent", typeof(RectTransform), typeof(Image));
            RectTransform chipAccentRect = chipAccentObj.GetComponent<RectTransform>();
            chipAccentRect.SetParent(readoutChipRect, false);
            chipAccentRect.anchorMin = new Vector2(0f, 1f);
            chipAccentRect.anchorMax = new Vector2(1f, 1f);
            chipAccentRect.pivot = new Vector2(0.5f, 1f);
            chipAccentRect.anchoredPosition = Vector2.zero;
            chipAccentRect.sizeDelta = new Vector2(0f, 3f);
            readoutChipAccent = chipAccentObj.GetComponent<Image>();
            readoutChipAccent.color = RhodesCyan;
            readoutChipAccent.raycastTarget = false;

            readoutChipText = CreateText(
                readoutChipRect,
                "ChipDigit",
                "6",
                serifFont,
                20,
                FontStyle.Bold,
                PaperWhite,
                TextAnchor.MiddleCenter);
            readoutChipText.rectTransform.anchorMin = Vector2.zero;
            readoutChipText.rectTransform.anchorMax = Vector2.one;
            readoutChipText.rectTransform.offsetMin = new Vector2(0f, 0f);
            readoutChipText.rectTransform.offsetMax = new Vector2(0f, -2f);

            readoutChipRect.gameObject.SetActive(false);
        }

        private void BuildModifierBadge(RectTransform root, Font serifFont)
        {
            GameObject badgeObj = new GameObject("ModifierBadge", typeof(RectTransform));
            modifierBadgeRect = badgeObj.GetComponent<RectTransform>();
            modifierBadgeRect.SetParent(root, false);
            modifierBadgeRect.anchorMin = Vector2.zero;
            modifierBadgeRect.anchorMax = Vector2.zero;
            modifierBadgeRect.pivot = new Vector2(0.5f, 0.5f);
            modifierBadgeRect.anchoredPosition = new Vector2(32f, 162f);
            modifierBadgeRect.sizeDelta = new Vector2(54f, 28f);

            GameObject badgeShadowObj = new GameObject("ModifierShadow", typeof(RectTransform), typeof(Image));
            RectTransform badgeShadowRect = badgeShadowObj.GetComponent<RectTransform>();
            badgeShadowRect.SetParent(modifierBadgeRect, false);
            badgeShadowRect.anchorMin = Vector2.zero;
            badgeShadowRect.anchorMax = Vector2.one;
            badgeShadowRect.offsetMin = new Vector2(3f, -3f);
            badgeShadowRect.offsetMax = new Vector2(3f, -3f);
            Image badgeShadowImg = badgeShadowObj.GetComponent<Image>();
            badgeShadowImg.color = new Color(0f, 0f, 0f, 0.30f);
            badgeShadowImg.raycastTarget = false;

            GameObject badgeBodyObj = new GameObject("ModifierBody", typeof(RectTransform), typeof(Image));
            RectTransform badgeBodyRect = badgeBodyObj.GetComponent<RectTransform>();
            badgeBodyRect.SetParent(modifierBadgeRect, false);
            Stretch(badgeBodyRect);
            modifierBadgeBg = badgeBodyObj.GetComponent<Image>();
            modifierBadgeBg.color = InkBlack;
            modifierBadgeBg.raycastTarget = false;

            GameObject barObj = new GameObject("ModifierAccentBar", typeof(RectTransform), typeof(Image));
            RectTransform barRect = barObj.GetComponent<RectTransform>();
            barRect.SetParent(modifierBadgeRect, false);
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(0f, 1f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.anchoredPosition = Vector2.zero;
            barRect.sizeDelta = new Vector2(4f, 0f);
            modifierAccentBar = barObj.GetComponent<Image>();
            modifierAccentBar.color = SuccessGreen;
            modifierAccentBar.raycastTarget = false;

            GameObject diamondObj = new GameObject("ModifierDiamond", typeof(RectTransform), typeof(Image));
            modifierDiamondRect = diamondObj.GetComponent<RectTransform>();
            modifierDiamondRect.SetParent(modifierBadgeRect, false);
            modifierDiamondRect.anchorMin = new Vector2(0f, 0.5f);
            modifierDiamondRect.anchorMax = new Vector2(0f, 0.5f);
            modifierDiamondRect.pivot = new Vector2(0.5f, 0.5f);
            modifierDiamondRect.anchoredPosition = Vector2.zero;
            modifierDiamondRect.sizeDelta = new Vector2(8f, 8f);
            modifierDiamondRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            modifierDiamondImg = diamondObj.GetComponent<Image>();
            modifierDiamondImg.color = TacticalYellow;
            modifierDiamondImg.raycastTarget = false;

            modifierBadgeText = CreateText(
                modifierBadgeRect,
                "ModifierText",
                "+1",
                serifFont,
                18,
                FontStyle.Bold,
                TacticalYellow,
                TextAnchor.MiddleCenter);
            modifierBadgeText.rectTransform.anchorMin = Vector2.zero;
            modifierBadgeText.rectTransform.anchorMax = Vector2.one;
            modifierBadgeText.rectTransform.offsetMin = new Vector2(6f, 0f);
            modifierBadgeText.rectTransform.offsetMax = new Vector2(-2f, 0f);

            modifierBadgeRect.gameObject.SetActive(false);
        }

        // --- IDicePanelView 实现 ---

        public void SetInteractable(bool interactable)
        {
            isInteractable = interactable;
            if (interactableButton != null)
            {
                interactableButton.interactable = interactable;
            }

            if (!interactable)
            {
                isPointerHovered = false;
                isPointerPressed = false;
            }

            if (currentState == DicePanelVisualState.Ready)
            {
                ApplyVisualState();
            }
        }

        public void SetModifier(int modifier)
        {
            activeModifier = Mathf.Max(0, modifier);
            if (currentState == DicePanelVisualState.Ready)
            {
                RefreshModifierBadge(activeModifier, dimmed: false);
            }
        }

        public void SetResult(
            int displayValue,
            int appliedModifier,
            bool animateRoll = true,
            string actorLabel = null)
        {
            previewLocked = false;
            pendingResultValue = displayValue;
            pendingAppliedModifier = Mathf.Max(0, appliedModifier);
            pendingActorLabel = actorLabel;

            if (animateRoll && Application.isPlaying && gameObject.activeInHierarchy)
            {
                currentState = DicePanelVisualState.Rolling;
                rollElapsed = 0f;
                rollImpactTriggered = false;
                hoverSpinSpeed = 0f;
                isPointerPressed = false;

                int clampedFace = (displayValue >= 1 && displayValue <= 6) ? displayValue : 6;
                rollTargetRot = FacetedD6CubeGraphic.GetTargetShowcaseRotation(clampedFace);
                // 无缝衔接当前 3D 朝向，零跳帧起飞
                rollStartOffset = Quaternion.Inverse(rollTargetRot) * currentCubeRot;
                rollSpinAxis = PickTumbleAxis(++rollSequenceCounter);

                ApplyVisualState();
                return;
            }

            CommitResolvedResult(playImpactJuice: false);
            SnapPoseImmediate();
        }

        public void ResetToReady(int activeModifier)
        {
            previewLocked = false;
            this.activeModifier = Mathf.Max(0, activeModifier);
            currentState = DicePanelVisualState.Ready;
            hasResolvedValue = false;
            resolvedValue = 0;
            resolvedModifier = 0;
            resolvedActorLabel = null;
            bobPhase = 0f;
            isPointerPressed = false;
            hoverSpinSpeed = 0f;
            isShowingSpinningPips = false;
            pedestalShakeY = 0f;
            modifierPulseElapsed = ModifierPulseDuration;
            chipPopElapsed = ChipPopDuration;
            ApplyVisualState();
        }

        public void SetStandby(string statusLabel = null)
        {
            previewLocked = false;
            standbyStatusLabel = statusLabel;
            standbyValue = hasResolvedValue ? resolvedValue : 0;
            standbyModifier = 0;
            currentState = DicePanelVisualState.Standby;
            isPointerHovered = false;
            isPointerPressed = false;
            hoverSpinSpeed = 0f;
            isShowingSpinningPips = false;
            pedestalShakeY = 0f;
            modifierPulseElapsed = ModifierPulseDuration;
            chipPopElapsed = ChipPopDuration;
            ApplyVisualState();
        }

        public void SetDebugInput(string buffer, string hintText)
        {
            previewLocked = false;
            if (currentState != DicePanelVisualState.DebugInput)
            {
                stateBeforeDebug = currentState;
            }

            debugBuffer = buffer ?? string.Empty;
            debugHintText = hintText;
            currentState = DicePanelVisualState.DebugInput;
            isPointerPressed = false;
            hoverSpinSpeed = 0f;
            isShowingSpinningPips = false;
            ApplyVisualState();
        }

        public void CancelDebugInput()
        {
            if (currentState != DicePanelVisualState.DebugInput)
            {
                return;
            }

            previewLocked = false;
            debugBuffer = string.Empty;
            debugHintText = string.Empty;

            if (stateBeforeDebug == DicePanelVisualState.Standby)
            {
                currentState = DicePanelVisualState.Standby;
                ApplyVisualState();
            }
            else if (stateBeforeDebug == DicePanelVisualState.Resolved && hasResolvedValue)
            {
                currentState = DicePanelVisualState.Resolved;
                ApplyVisualState();
            }
            else
            {
                ResetToReady(activeModifier);
            }
        }

        public void SetPreviewSnapshot(
            DicePanelVisualState state,
            int value,
            int modifier,
            string statusLabel = null)
        {
            previewLocked = true;
            isPointerHovered = false;
            isPointerPressed = false;
            hoverSpinSpeed = 0f;
            isShowingSpinningPips = false;
            pedestalShakeY = 0f;
            modifierPulseElapsed = ModifierPulseDuration;
            chipPopElapsed = ChipPopDuration;
            bobPhase = 0f;

            int clampedMod = Mathf.Max(0, modifier);
            currentState = state;

            switch (state)
            {
                case DicePanelVisualState.Ready:
                    activeModifier = clampedMod;
                    resolvedActorLabel = statusLabel;
                    isInteractable = true;
                    break;
                case DicePanelVisualState.Rolling:
                    pendingResultValue = (value >= 1 && value <= 6) ? value : 4;
                    pendingAppliedModifier = clampedMod;
                    pendingActorLabel = statusLabel;
                    rollElapsed = RollDuration * 0.36f;
                    isInteractable = false;
                    break;
                case DicePanelVisualState.Resolved:
                    resolvedValue = value;
                    resolvedModifier = clampedMod;
                    resolvedActorLabel = statusLabel;
                    hasResolvedValue = true;
                    isInteractable = false;
                    break;
                case DicePanelVisualState.Standby:
                    standbyValue = value;
                    standbyModifier = clampedMod;
                    standbyStatusLabel = statusLabel;
                    isInteractable = false;
                    break;
                case DicePanelVisualState.DebugInput:
                    debugBuffer = value > 0 ? value.ToString() : string.Empty;
                    debugHintText = statusLabel;
                    isInteractable = true;
                    break;
            }

            if (interactableButton != null)
            {
                interactableButton.interactable = isInteractable;
            }

            ApplyVisualState();

            if (pedestalLockedStripe != null)
            {
                pedestalLockedStripe.uvRect = new Rect(0f, 0f, PanelWidth / 28f, PedestalHeight / 28f);
            }

            SnapPoseImmediate();
        }

        /// <summary>供离线预览脚本定格“悬停 3D 旋转态”。</summary>
        public void SetHoverSpinPreviewSnapshot(int modifier = 1)
        {
            SetPreviewSnapshot(DicePanelVisualState.Ready, 0, modifier, null);
            isPointerHovered = true;
            isShowingSpinningPips = true;
            currentCubeRot = Quaternion.Euler(34f, -128f, 22f);
            animOffsetY = 6f;
            animScaleX = 1.05f;
            animScaleY = 1.05f;
            animShadowLift = 0.65f;
            ApplyCubePaletteAndFace();
            ApplyCubeTransform();
        }

        // --- HitArea 指针回调 ---

        internal void HandlePointerEnter()
        {
            if (!isInteractable || currentState != DicePanelVisualState.Ready)
            {
                return;
            }

            isPointerHovered = true;
            ApplyCubePaletteAndFace();
        }

        internal void HandlePointerExit()
        {
            bool wasActive = isPointerHovered || isPointerPressed;
            isPointerHovered = false;
            isPointerPressed = false;
            if (wasActive && currentState == DicePanelVisualState.Ready)
            {
                ApplyCubePaletteAndFace();
            }
        }

        internal void HandlePointerDown(PointerEventData eventData)
        {
            if (!isInteractable || currentState != DicePanelVisualState.Ready)
            {
                return;
            }

            if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            isPointerPressed = true;
            ApplyCubePaletteAndFace();
        }

        internal void HandlePointerUp()
        {
            if (!isPointerPressed)
            {
                return;
            }

            isPointerPressed = false;
            if (currentState == DicePanelVisualState.Ready)
            {
                ApplyCubePaletteAndFace();
            }
        }

        // --- 每帧零分配真 3D 动效驱动 ---

        private void Update()
        {
            if (previewLocked || cubePivot == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (dt > 0.05f)
            {
                dt = 0.05f;
            }

            switch (currentState)
            {
                case DicePanelVisualState.Ready:
                    TickReadyMotion(dt);
                    break;
                case DicePanelVisualState.Rolling:
                    TickRollingMotion(dt);
                    break;
                case DicePanelVisualState.Resolved:
                    TickResolvedMotion(dt);
                    break;
                case DicePanelVisualState.Standby:
                    TickStandbyMotion(dt);
                    break;
                case DicePanelVisualState.DebugInput:
                    TickDebugMotion(dt);
                    break;
            }

            TickModifierPulse(dt);
            TickChipPop(dt);
        }

        private void TickReadyMotion(float dt)
        {
            bobPhase += dt * 2.6f;
            if (bobPhase > 62.831853f)
            {
                bobPhase -= 62.831853f;
            }

            float targetY;
            float targetSx;
            float targetSy;
            float targetLift;

            if (isInteractable && isPointerPressed)
            {
                // 按下蓄力：下压贴近底座、微微压扁、旋转紧绷减速
                hoverSpinSpeed = Mathf.Lerp(hoverSpinSpeed, 35f, 1f - Mathf.Exp(-14f * dt));
                hoverAxisTime += dt * 0.8f;
                if (hoverSpinSpeed > 1f)
                {
                    Vector3 axis = GetHoverSpinAxis(hoverAxisTime);
                    currentCubeRot = Quaternion.AngleAxis(hoverSpinSpeed * dt, axis) * currentCubeRot;
                }

                targetY = -6f;
                targetSx = 1.05f;
                targetSy = 0.91f;
                targetLift = -1f;
            }
            else if (isInteractable && isPointerHovered)
            {
                // 悬停加速 3D 旋转：角速度平滑拉升，六面真实点数流转展示
                hoverSpinSpeed = Mathf.Lerp(hoverSpinSpeed, HoverMaxSpinSpeed, 1f - Mathf.Exp(-4.8f * dt));
                hoverAxisTime += dt * 1.15f;
                Vector3 axis = GetHoverSpinAxis(hoverAxisTime);
                currentCubeRot = Quaternion.AngleAxis(hoverSpinSpeed * dt, axis) * currentCubeRot;

                float hoverBob = Mathf.Sin(bobPhase * 1.25f) * 1.8f;
                targetY = 6f + hoverBob;
                targetSx = 1.05f;
                targetSy = 1.05f;
                targetLift = 0.65f;
            }
            else
            {
                // 固定轻浮：温和上下悬浮 + 极轻呼吸倾摆；离开悬停后丝滑减速回正
                hoverSpinSpeed = Mathf.Lerp(hoverSpinSpeed, 0f, 1f - Mathf.Exp(-9.5f * dt));
                if (hoverSpinSpeed > 4f)
                {
                    Vector3 axis = GetHoverSpinAxis(hoverAxisTime);
                    currentCubeRot = Quaternion.AngleAxis(hoverSpinSpeed * dt, axis) * currentCubeRot;
                }

                float sway = isInteractable ? Mathf.Sin(bobPhase * 0.7f) * 1.1f : 0f;
                Quaternion restRot = Quaternion.Euler(13f + sway * 0.5f, -15f + sway * 0.7f, -3f + sway * 0.4f);
                float alignRate = hoverSpinSpeed > 25f ? 5.5f : 11f;
                currentCubeRot = Quaternion.Slerp(currentCubeRot, restRot, 1f - Mathf.Exp(-alignRate * dt));

                float bob = isInteractable ? Mathf.Sin(bobPhase) * 3.5f : 0f;
                targetY = bob;
                targetSx = 1f;
                targetSy = 1f;
                targetLift = bob * 0.14f;
            }

            // 旋转时自然切换为 6 面全点阵，回正至静止角后恢复 D6 徽记
            float angleFromRest = Quaternion.Angle(currentCubeRot, ReadyRestRotation);
            bool shouldShowPips = isPointerHovered || hoverSpinSpeed > 20f || angleFromRest > 6.5f;
            if (shouldShowPips != isShowingSpinningPips)
            {
                isShowingSpinningPips = shouldShowPips;
                ApplyCubePaletteAndFace();
            }

            float k = 1f - Mathf.Exp(-15f * dt);
            animOffsetY = Mathf.Lerp(animOffsetY, targetY, k);
            animScaleX = Mathf.Lerp(animScaleX, targetSx, k);
            animScaleY = Mathf.Lerp(animScaleY, targetSy, k);
            animShadowLift = Mathf.Lerp(animShadowLift, targetLift, k);
            pedestalShakeY = Mathf.Lerp(pedestalShakeY, 0f, k);

            ApplyCubeTransform();
        }

        private void TickRollingMotion(float dt)
        {
            rollElapsed += dt;
            if (rollElapsed >= RollDuration)
            {
                currentCubeRot = rollTargetRot;
                pedestalShakeY = 0f;
                CommitResolvedResult(playImpactJuice: !rollImpactTriggered);
                return;
            }

            float t = Mathf.Clamp01(rollElapsed / RollDuration);

            // 1. 3D 空间两整圈多轴狂转 + 触底弹性过冲刹停至目标点数面
            float blendStart = SmoothStep01(0f, 0.22f, t);
            float remainingAngle;
            if (t < RollImpactT)
            {
                float u = t / RollImpactT;
                float invU = 1f - u;
                float easeOut = 1f - invU * invU * invU;
                remainingAngle = 720f * (1f - easeOut) + 14f * invU;

                // 非对称高抛曲线：快速抛起，后段重力加速砸回底座
                float arc = 4f * u * (1f - u);
                animOffsetY = Mathf.Pow(Mathf.Max(0f, arc), 0.85f) * RollPeakLift;

                // 空中微拉伸感
                float stretch = Mathf.Sin(u * Mathf.PI) * 0.055f;
                animScaleX = 1f - stretch * 0.7f;
                animScaleY = 1f + stretch;
                animShadowLift = Mathf.Clamp01(animOffsetY / RollPeakLift) * 1.15f;
                pedestalShakeY = 0f;
            }
            else
            {
                float v = (t - RollImpactT) / (1f - RollImpactT);

                if (!rollImpactTriggered)
                {
                    rollImpactTriggered = true;
                    // 砸回底座瞬间提前弹出数字芯片与修正角标脉冲，增强打击同步感
                    resolvedValue = pendingResultValue;
                    resolvedModifier = pendingAppliedModifier;
                    resolvedActorLabel = pendingActorLabel;
                    hasResolvedValue = true;
                    chipPopElapsed = 0f;
                    modifierPulseElapsed = resolvedModifier > 0 ? 0f : ModifierPulseDuration;
                    ApplyReadoutChip();
                    ApplyPedestalVisualsForImpact();
                }

                // 触底过冲弹簧回正：+14° -> -6° -> 0°
                remainingAngle = Mathf.Exp(-5.5f * v) * Mathf.Cos(v * Mathf.PI * 1.85f) * 14f;

                // 触底瞬压后二次小弹跳 (+7px -> 0)
                float impactBounce = Mathf.Sin(v * Mathf.PI) * Mathf.Exp(-2.2f * v) * 8.5f;
                float initialPress = -3.2f * Mathf.Exp(-14f * v);
                animOffsetY = initialPress + impactBounce;

                // 触底挤压形变 (1.13, 0.86) 阻尼回弹至 (1, 1)
                float squash = Mathf.Exp(-6.5f * v) * Mathf.Cos(v * Mathf.PI * 2.2f);
                animScaleX = 1f + 0.13f * squash;
                animScaleY = 1f - 0.14f * squash;
                animShadowLift = Mathf.Clamp(animOffsetY * 0.12f, -0.9f, 0.5f);

                // 底座微震
                pedestalShakeY = -3.2f * Mathf.Exp(-9f * v) * Mathf.Cos(v * Mathf.PI * 2.5f);
            }

            Quaternion startBlend = Quaternion.Slerp(rollStartOffset, Quaternion.identity, blendStart);
            currentCubeRot = rollTargetRot * Quaternion.AngleAxis(remainingAngle, rollSpinAxis) * startBlend;

            // 空中略带高光暖色，触底后瞬间过渡回冷静纸白
            if (cubeGraphic != null)
            {
                float settleColorT = t < RollImpactT
                    ? 0f
                    : SmoothStep01(RollImpactT, RollImpactT + 0.12f, t);
                Color fCol = Color.Lerp(YellowPressFace, PaperWhite, settleColorT);
                Color tCol = Color.Lerp(YellowHoverTop, ResolvedTopBevel, settleColorT);
                Color rCol = Color.Lerp(BrassHoverRight, ResolvedRightBevel, settleColorT);
                bool isSix = pendingResultValue == 6;
                float rimW = isSix ? 2.5f : Mathf.Lerp(2.5f, 0f, settleColorT);
                Color rimCol = isSix ? TacticalYellow : Color.Lerp(TacticalYellow, RhodesCyan, settleColorT);

                cubeGraphic.SetPalette(fCol, tCol, rCol, InkBlack, rimCol, rimW);
            }

            ApplyCubeTransform();
        }

        private void TickResolvedMotion(float dt)
        {
            float k = 1f - Mathf.Exp(-18f * dt);
            int targetFace = (resolvedValue >= 1 && resolvedValue <= 6) ? resolvedValue : 1;
            Quaternion targetRot = FacetedD6CubeGraphic.GetTargetShowcaseRotation(targetFace);
            currentCubeRot = Quaternion.Slerp(currentCubeRot, targetRot, k);
            animOffsetY = Mathf.Lerp(animOffsetY, 0f, k);
            animScaleX = Mathf.Lerp(animScaleX, 1f, k);
            animScaleY = Mathf.Lerp(animScaleY, 1f, k);
            animShadowLift = Mathf.Lerp(animShadowLift, 0f, k);
            pedestalShakeY = Mathf.Lerp(pedestalShakeY, 0f, k);
            ApplyCubeTransform();
        }

        private void TickStandbyMotion(float dt)
        {
            float k = 1f - Mathf.Exp(-14f * dt);
            int face = (standbyValue >= 1 && standbyValue <= 6) ? standbyValue : 1;
            Quaternion targetRot = FacetedD6CubeGraphic.GetTargetShowcaseRotation(face);
            currentCubeRot = Quaternion.Slerp(currentCubeRot, targetRot, k);
            animOffsetY = Mathf.Lerp(animOffsetY, -6f, k);
            animScaleX = Mathf.Lerp(animScaleX, 0.96f, k);
            animScaleY = Mathf.Lerp(animScaleY, 0.96f, k);
            animShadowLift = Mathf.Lerp(animShadowLift, -0.9f, k);
            pedestalShakeY = Mathf.Lerp(pedestalShakeY, 0f, k);
            ApplyCubeTransform();
        }

        private void TickDebugMotion(float dt)
        {
            float k = 1f - Mathf.Exp(-16f * dt);
            currentCubeRot = Quaternion.Slerp(currentCubeRot, ShowcaseBiasRotation, k);
            animOffsetY = Mathf.Lerp(animOffsetY, 0f, k);
            animScaleX = Mathf.Lerp(animScaleX, 1f, k);
            animScaleY = Mathf.Lerp(animScaleY, 1f, k);
            animShadowLift = Mathf.Lerp(animShadowLift, 0f, k);
            pedestalShakeY = Mathf.Lerp(pedestalShakeY, 0f, k);
            ApplyCubeTransform();
        }

        private void TickModifierPulse(float dt)
        {
            if (modifierBadgeRect == null || !modifierBadgeRect.gameObject.activeSelf)
            {
                return;
            }

            if (modifierPulseElapsed >= ModifierPulseDuration)
            {
                modifierBadgeRect.localScale = Vector3.one;
                return;
            }

            modifierPulseElapsed = Mathf.Min(ModifierPulseDuration, modifierPulseElapsed + dt);
            float t = modifierPulseElapsed / ModifierPulseDuration;
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.22f;
            modifierBadgeRect.localScale = new Vector3(scale, scale, 1f);
        }

        private void TickChipPop(float dt)
        {
            if (readoutChipRect == null || !readoutChipRect.gameObject.activeSelf)
            {
                return;
            }

            if (chipPopElapsed >= ChipPopDuration)
            {
                readoutChipRect.localScale = Vector3.one;
                return;
            }

            chipPopElapsed = Mathf.Min(ChipPopDuration, chipPopElapsed + dt);
            float t = chipPopElapsed / ChipPopDuration;
            float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.24f;
            readoutChipRect.localScale = new Vector3(scale, scale, 1f);
        }

        private void CommitResolvedResult(bool playImpactJuice)
        {
            resolvedValue = pendingResultValue;
            resolvedModifier = pendingAppliedModifier;
            resolvedActorLabel = pendingActorLabel;
            hasResolvedValue = true;
            currentState = DicePanelVisualState.Resolved;

            if (playImpactJuice)
            {
                chipPopElapsed = 0f;
                modifierPulseElapsed = resolvedModifier > 0 ? 0f : ModifierPulseDuration;
            }
            else
            {
                chipPopElapsed = ChipPopDuration;
                modifierPulseElapsed = ModifierPulseDuration;
            }

            ApplyVisualState();
        }

        private void SnapPoseImmediate()
        {
            pedestalShakeY = 0f;
            switch (currentState)
            {
                case DicePanelVisualState.Ready:
                    currentCubeRot = ReadyRestRotation;
                    animOffsetY = 0f;
                    animScaleX = 1f;
                    animScaleY = 1f;
                    animShadowLift = 0f;
                    break;
                case DicePanelVisualState.Rolling:
                    currentCubeRot = Quaternion.Euler(46f, -138f, 28f);
                    animOffsetY = 24f;
                    animScaleX = 0.96f;
                    animScaleY = 1.05f;
                    animShadowLift = 0.85f;
                    break;
                case DicePanelVisualState.Resolved:
                {
                    int face = (resolvedValue >= 1 && resolvedValue <= 6) ? resolvedValue : 1;
                    currentCubeRot = FacetedD6CubeGraphic.GetTargetShowcaseRotation(face);
                    animOffsetY = 0f;
                    animScaleX = 1f;
                    animScaleY = 1f;
                    animShadowLift = 0f;
                    break;
                }
                case DicePanelVisualState.DebugInput:
                    currentCubeRot = ShowcaseBiasRotation;
                    animOffsetY = 0f;
                    animScaleX = 1f;
                    animScaleY = 1f;
                    animShadowLift = 0f;
                    break;
                case DicePanelVisualState.Standby:
                {
                    int face = (standbyValue >= 1 && standbyValue <= 6) ? standbyValue : 1;
                    currentCubeRot = FacetedD6CubeGraphic.GetTargetShowcaseRotation(face);
                    animOffsetY = -6f;
                    animScaleX = 0.96f;
                    animScaleY = 0.96f;
                    animShadowLift = -0.9f;
                    break;
                }
            }

            if (modifierBadgeRect != null)
            {
                modifierBadgeRect.localScale = Vector3.one;
            }

            if (readoutChipRect != null)
            {
                readoutChipRect.localScale = Vector3.one;
            }

            ApplyCubeTransform();
        }

        private void ApplyCubeTransform()
        {
            if (cubePivot != null)
            {
                cubePivot.anchoredPosition = new Vector2(CubePivotBaseX, CubePivotBaseY + animOffsetY);
                cubePivot.localRotation = Quaternion.identity;
                cubePivot.localScale = new Vector3(animScaleX, animScaleY, 1f);
            }

            if (cubeGraphic != null)
            {
                cubeGraphic.SetRotation(currentCubeRot);
            }

            if (frontFaceText != null && frontFaceText.gameObject.activeSelf && cubeGraphic != null)
            {
                Vector2 center2D = cubeGraphic.ComputePrimaryFaceCenterOffset(out float faceRollDeg);
                frontFaceText.rectTransform.anchoredPosition = center2D + new Vector2(0f, currentState == DicePanelVisualState.Ready ? 4f : 0f);
                frontFaceText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, faceRollDeg);
            }

            if (groundShadow != null)
            {
                groundShadow.SetLift(animShadowLift);
            }

            if (pedestalRootRect != null)
            {
                pedestalRootRect.anchoredPosition = new Vector2(0f, pedestalShakeY);
            }
        }

        // --- 视觉状态同步 ---

        private void ApplyVisualState()
        {
            ApplyCubePaletteAndFace();
            ApplyReadoutChip();
            ApplyPedestalVisuals();

            switch (currentState)
            {
                case DicePanelVisualState.Ready:
                    RefreshModifierBadge(activeModifier, dimmed: false);
                    break;
                case DicePanelVisualState.Rolling:
                    RefreshModifierBadge(pendingAppliedModifier > 0 ? pendingAppliedModifier : activeModifier, dimmed: false);
                    break;
                case DicePanelVisualState.Resolved:
                    RefreshModifierBadge(resolvedModifier, dimmed: false);
                    break;
                case DicePanelVisualState.Standby:
                    RefreshModifierBadge(standbyModifier, dimmed: true);
                    break;
                case DicePanelVisualState.DebugInput:
                    RefreshModifierBadge(0, dimmed: false);
                    break;
            }
        }

        private void ApplyCubePaletteAndFace()
        {
            if (cubeGraphic == null || frontFaceText == null)
            {
                return;
            }

            switch (currentState)
            {
                case DicePanelVisualState.Ready:
                {
                    Color frontCol = (isInteractable && isPointerPressed) ? YellowPressFace : PaperWhite;
                    Color topCol = (isInteractable && isPointerPressed)
                        ? YellowPressTop
                        : (isInteractable && isPointerHovered ? YellowHoverTop : TacticalYellow);
                    Color rightCol = (isInteractable && isPointerPressed)
                        ? BrassPressRight
                        : (isInteractable && isPointerHovered ? BrassHoverRight : BrassRight);
                    float rimWidth = (isInteractable && isPointerHovered) ? 3.5f : 3f;

                    cubeGraphic.SetPalette(frontCol, topCol, rightCol, InkBlack, TacticalYellow, rimWidth);

                    if (isShowingSpinningPips)
                    {
                        // 悬停 3D 加速旋转时：六面全部显示高清晰真实 1-6 点数
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.AllSixPips,
                            InkBlack,
                            DangerRed,
                            TacticalYellow,
                            new Color(0.071f, 0.078f, 0.102f, 0.72f),
                            highlightAllFaces: true);
                        frontFaceText.gameObject.SetActive(false);
                    }
                    else
                    {
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.ReadyEmblem,
                            InkBlack,
                            DangerRed,
                            TacticalYellow,
                            new Color(0.071f, 0.078f, 0.102f, 0.24f),
                            highlightAllFaces: false);
                        frontFaceText.gameObject.SetActive(true);
                        frontFaceText.text = "D6";
                        frontFaceText.fontSize = 36;
                        frontFaceText.color = InkBlack;
                    }
                    break;
                }

                case DicePanelVisualState.Rolling:
                {
                    cubeGraphic.SetPalette(YellowPressFace, YellowHoverTop, BrassHoverRight, InkBlack, TacticalYellow, 2.5f);
                    cubeGraphic.SetFaceContent(
                        FacetedD6CubeGraphic.FaceMode.AllSixPips,
                        InkBlack,
                        DangerRed,
                        TacticalYellow,
                        new Color(0.071f, 0.078f, 0.102f, 0.78f),
                        highlightAllFaces: true);
                    frontFaceText.gameObject.SetActive(false);
                    break;
                }

                case DicePanelVisualState.Resolved:
                {
                    bool isPipValue = resolvedValue >= 1 && resolvedValue <= 6;
                    Color rimColor = resolvedValue == 6 ? TacticalYellow : RhodesCyan;
                    float rimWidth = resolvedValue == 6 ? 2.5f : 0f;

                    cubeGraphic.SetPalette(
                        PaperWhite,
                        ResolvedTopBevel,
                        ResolvedRightBevel,
                        InkBlack,
                        rimColor,
                        rimWidth);

                    if (isPipValue)
                    {
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.AllSixPips,
                            InkBlack,
                            DangerRed,
                            TacticalYellow,
                            new Color(0.071f, 0.078f, 0.102f, 0.26f),
                            highlightAllFaces: false);
                        frontFaceText.gameObject.SetActive(false);
                    }
                    else
                    {
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.BlankFramed,
                            InkBlack,
                            DangerRed,
                            RhodesCyan,
                            new Color(0.071f, 0.078f, 0.102f, 0.22f),
                            highlightAllFaces: false);
                        frontFaceText.gameObject.SetActive(true);
                        frontFaceText.text = resolvedValue > 0 ? resolvedValue.ToString() : "—";
                        frontFaceText.fontSize = resolvedValue >= 10 ? 34 : 38;
                        frontFaceText.color = InkBlack;
                    }
                    break;
                }

                case DicePanelVisualState.Standby:
                {
                    cubeGraphic.SetPalette(
                        StandbyFront,
                        StandbyTop,
                        StandbyRight,
                        StandbyOutline,
                        StandbyGray,
                        0f);

                    if (standbyValue >= 1 && standbyValue <= 6)
                    {
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.AllSixPips,
                            StandbyMutedInk,
                            StandbyMutedInk,
                            StandbyGray,
                            new Color(0.294f, 0.322f, 0.376f, 0.20f),
                            highlightAllFaces: false);
                        frontFaceText.gameObject.SetActive(false);
                    }
                    else
                    {
                        cubeGraphic.SetFaceContent(
                            FacetedD6CubeGraphic.FaceMode.BlankFramed,
                            StandbyMutedInk,
                            StandbyMutedInk,
                            StandbyGray,
                            new Color(0.294f, 0.322f, 0.376f, 0.18f),
                            highlightAllFaces: false);
                        frontFaceText.gameObject.SetActive(true);
                        frontFaceText.text = standbyValue > 6 ? standbyValue.ToString() : "D6";
                        frontFaceText.fontSize = 34;
                        frontFaceText.color = StandbyGray;
                    }
                    break;
                }

                case DicePanelVisualState.DebugInput:
                {
                    cubeGraphic.SetPalette(
                        DebugFront,
                        TacticalYellow,
                        WarningAmber,
                        InkBlack,
                        TacticalYellow,
                        3f);
                    cubeGraphic.SetFaceContent(
                        FacetedD6CubeGraphic.FaceMode.BlankFramed,
                        TacticalYellow,
                        DangerRed,
                        TacticalYellow,
                        new Color(0.071f, 0.078f, 0.102f, 0.25f),
                        highlightAllFaces: false);

                    frontFaceText.gameObject.SetActive(true);
                    string display = string.IsNullOrEmpty(debugBuffer) ? "_" : string.Concat(debugBuffer, "_");
                    frontFaceText.text = display;
                    frontFaceText.fontSize = display.Length >= 3 ? 32 : 38;
                    frontFaceText.color = TacticalYellow;
                    break;
                }
            }
        }

        private void ApplyReadoutChip()
        {
            if (readoutChipRect == null)
            {
                return;
            }

            bool show = (currentState == DicePanelVisualState.Resolved ||
                         (currentState == DicePanelVisualState.Rolling && rollImpactTriggered)) &&
                        resolvedValue > 0;
            readoutChipRect.gameObject.SetActive(show);
            if (!show)
            {
                return;
            }

            string digit = resolvedValue.ToString();
            readoutChipText.text = digit;
            readoutChipText.fontSize = digit.Length >= 2 ? 16 : 20;
            readoutChipRect.sizeDelta = new Vector2(digit.Length >= 2 ? 42f : 34f, 32f);

            if (resolvedValue == 1)
            {
                readoutChipAccent.color = DangerRed;
                readoutChipText.color = DangerRedLight;
            }
            else if (resolvedValue == 6)
            {
                readoutChipAccent.color = TacticalYellow;
                readoutChipText.color = TacticalYellow;
            }
            else
            {
                readoutChipAccent.color = RhodesCyan;
                readoutChipText.color = PaperWhite;
            }
        }

        private void ApplyPedestalVisualsForImpact()
        {
            if (pedestalBody == null || pedestalLabel == null)
            {
                return;
            }

            pedestalTopAccent.color = RhodesCyan;
            pedestalLeftTick.color = RhodesCyan;
            pedestalLabel.color = PaperWhite;
            pedestalLabel.fontSize = 15;
            pedestalLabel.text = BuildResolvedPedestalText(resolvedValue, resolvedModifier, resolvedActorLabel);
            SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 184f, 34f);
            keycapRoot.SetActive(false);
        }

        private void RefreshModifierBadge(int modifier, bool dimmed)
        {
            if (modifierBadgeRect == null)
            {
                return;
            }

            bool show = modifier > 0;
            modifierBadgeRect.gameObject.SetActive(show);
            if (!show)
            {
                return;
            }

            modifierBadgeText.text = string.Concat("+", modifier.ToString());
            if (dimmed)
            {
                modifierBadgeBg.color = StandbyPedestalBg;
                modifierAccentBar.color = StandbyGray;
                modifierDiamondImg.color = StandbyGray;
                modifierBadgeText.color = StandbyTextLight;
            }
            else
            {
                modifierBadgeBg.color = InkBlack;
                modifierAccentBar.color = SuccessGreen;
                modifierDiamondImg.color = TacticalYellow;
                modifierBadgeText.color = TacticalYellow;
            }
        }

        private void ApplyPedestalVisuals()
        {
            if (pedestalBody == null || pedestalLabel == null)
            {
                return;
            }

            bool isStandby = currentState == DicePanelVisualState.Standby;
            pedestalBody.color = isStandby ? StandbyPedestalBg : InkBlack;
            if (pedestalStripeClip != null)
            {
                pedestalStripeClip.SetActive(isStandby);
            }

            switch (currentState)
            {
                case DicePanelVisualState.Ready:
                {
                    pedestalTopAccent.color = TacticalYellow;
                    pedestalLeftTick.color = TacticalYellow;
                    pedestalLabel.color = isInteractable ? PaperWhite : StandbyTextLight;
                    pedestalLabel.fontSize = 15;
                    pedestalLabel.text = string.IsNullOrWhiteSpace(resolvedActorLabel)
                        ? "ROLL D6"
                        : resolvedActorLabel.Trim();
                    SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 122f, 34f);

                    keycapRoot.SetActive(true);
                    if (isInteractable)
                    {
                        keycapBevelImg.color = KeycapBevelYellow;
                        keycapFaceImg.color = TacticalYellow;
                        keycapText.color = InkBlack;
                    }
                    else
                    {
                        keycapBevelImg.color = KeycapDarkBevel;
                        keycapFaceImg.color = KeycapDarkBg;
                        keycapText.color = StandbyGray;
                    }
                    keycapText.text = "SPACE";
                    break;
                }

                case DicePanelVisualState.Rolling:
                {
                    pedestalTopAccent.color = TacticalYellow;
                    pedestalLeftTick.color = TacticalYellow;
                    pedestalLabel.color = TacticalYellow;
                    pedestalLabel.fontSize = 15;
                    pedestalLabel.text = string.IsNullOrWhiteSpace(pendingActorLabel)
                        ? "ROLLING..."
                        : pendingActorLabel.Trim();
                    SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 122f, 34f);

                    keycapRoot.SetActive(true);
                    keycapBevelImg.color = KeycapDarkBevel;
                    keycapFaceImg.color = KeycapDarkBg;
                    keycapText.color = TacticalYellow;
                    keycapText.text = "...";
                    break;
                }

                case DicePanelVisualState.Resolved:
                {
                    pedestalTopAccent.color = RhodesCyan;
                    pedestalLeftTick.color = RhodesCyan;
                    pedestalLabel.color = PaperWhite;
                    pedestalLabel.fontSize = 15;
                    pedestalLabel.text = BuildResolvedPedestalText(resolvedValue, resolvedModifier, resolvedActorLabel);
                    SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 184f, 34f);

                    keycapRoot.SetActive(false);
                    break;
                }

                case DicePanelVisualState.Standby:
                {
                    pedestalTopAccent.color = StandbyGray;
                    pedestalLeftTick.color = StandbyGray;
                    pedestalLabel.color = StandbyTextLight;
                    pedestalLabel.fontSize = 14;
                    pedestalLabel.text = string.IsNullOrWhiteSpace(standbyStatusLabel)
                        ? "STANDBY"
                        : standbyStatusLabel.Trim();
                    SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 122f, 34f);

                    keycapRoot.SetActive(true);
                    keycapBevelImg.color = KeycapDarkBevel;
                    keycapFaceImg.color = KeycapDarkBg;
                    keycapText.color = StandbyGray;
                    keycapText.text = "WAIT";
                    break;
                }

                case DicePanelVisualState.DebugInput:
                {
                    pedestalTopAccent.color = TacticalYellow;
                    pedestalLeftTick.color = TacticalYellow;
                    pedestalLabel.color = TacticalYellow;
                    pedestalLabel.fontSize = 14;
                    pedestalLabel.text = string.IsNullOrWhiteSpace(debugHintText)
                        ? "输入1-99 回车"
                        : debugHintText.Trim();
                    SetBottomLeftBox(pedestalLabelRect, 28f, 3f, 184f, 34f);

                    keycapRoot.SetActive(false);
                    break;
                }
            }
        }

        private static string BuildResolvedPedestalText(int value, int modifier, string actorLabel)
        {
            if (!string.IsNullOrWhiteSpace(actorLabel))
            {
                return actorLabel.Trim();
            }

            if (modifier > 0)
            {
                int total = value + modifier;
                return string.Concat(value.ToString(), "+", modifier.ToString(), " → ", total.ToString(), " 步");
            }

            return string.Concat("前进 ", value.ToString(), " 步");
        }

        private static Vector3 GetHoverSpinAxis(float t)
        {
            // 轻微进动的 3D 斜轴，确保悬停旋转能自然流转展示全部 6 个骰面
            float x = 0.42f + Mathf.Sin(t * 0.9f) * 0.16f;
            float y = 1.00f;
            float z = 0.24f + Mathf.Cos(t * 0.7f) * 0.14f;
            return new Vector3(x, y, z).normalized;
        }

        private static Vector3 PickTumbleAxis(int seed)
        {
            switch (seed % 4)
            {
                case 0: return new Vector3(0.64f, 0.72f, 0.28f).normalized;
                case 1: return new Vector3(-0.58f, 0.76f, 0.30f).normalized;
                case 2: return new Vector3(0.72f, -0.60f, 0.35f).normalized;
                default: return new Vector3(-0.62f, -0.68f, 0.39f).normalized;
            }
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            if (edge1 <= edge0)
            {
                return x >= edge1 ? 1f : 0f;
            }

            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        // --- 工具构建方法 ---

        private static TrapezoidGraphic CreatePedestalTrapezoid(
            Transform parent,
            string name,
            Color color,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TrapezoidGraphic));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            TrapezoidGraphic trap = go.GetComponent<TrapezoidGraphic>();
            trap.color = color;
            trap.MirrorHorizontal = true;
            trap.RightSlant = PedestalSlant;
            trap.BottomLeftLift = 0f;
            return trap;
        }

        private static Text CreateText(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text label = go.GetComponent<Text>();
            label.font = font;
            label.text = content;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        private static void SetBottomLeftBox(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Texture2D GetStandbyStripeTexture()
        {
            if (cachedStandbyStripeTexture != null)
            {
                return cachedStandbyStripeTexture;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "DicePanelSchemeB_StandbyStripe",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color32 stripeLight = new Color32(235, 240, 248, 255);
            Color32 stripeDark = new Color32(45, 50, 62, 0);
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int diag = (x + y) % 16;
                    pixels[y * size + x] = diag < 6 ? stripeLight : stripeDark;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            cachedStandbyStripeTexture = tex;
            return cachedStandbyStripeTexture;
        }
    }

    /// <summary>
    /// 交互热区指针转发器：将 HitArea 的悬停/按下事件转发给 DicePanelSchemeBView，
    /// 与底层 RaycastShield 隔离，防止大遮罩边缘误触发悬停旋转。
    /// </summary>
    internal sealed class DiceHitAreaRelay : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler
    {
        private DicePanelSchemeBView owner;

        public void Bind(DicePanelSchemeBView view)
        {
            owner = view;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            owner?.HandlePointerEnter();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            owner?.HandlePointerExit();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            owner?.HandlePointerDown(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            owner?.HandlePointerUp();
        }
    }

    /// <summary>
    /// 底座顶面的双层锐利平行四边形投影（外柔内实），随骰块浮起/高抛/按下实时压缩与淡化。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class DiceGroundShadowGraphic : MaskableGraphic
    {
        private float liftNormalized;

        public void SetLift(float lift)
        {
            float clamped = Mathf.Clamp(lift, -1f, 1.3f);
            if (Mathf.Approximately(liftNormalized, clamped))
            {
                return;
            }

            liftNormalized = clamped;
            SetVerticesDirty();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            SetVerticesDirty();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            float t = Mathf.InverseLerp(-1f, 1.25f, liftNormalized);
            float widthFactor = Mathf.Lerp(1.08f, 0.64f, t);
            float heightFactor = Mathf.Lerp(1.12f, 0.64f, t);
            float alphaFactor = Mathf.Lerp(1.18f, 0.34f, t);

            Vector2 center = rect.center;
            float outerHalfW = 56f * widthFactor;
            float outerHalfH = 7.5f * heightFactor;
            float outerSlant = 14f * widthFactor;

            float innerHalfW = 44f * widthFactor;
            float innerHalfH = 4.5f * heightFactor;
            float innerSlant = 10f * widthFactor;

            Color32 outerCol = new Color(0.071f, 0.078f, 0.102f, Mathf.Clamp01(0.20f * alphaFactor));
            Color32 innerCol = new Color(0.071f, 0.078f, 0.102f, Mathf.Clamp01(0.42f * alphaFactor));

            EmitSlantedShadow(vh, center, outerHalfW, outerHalfH, outerSlant, outerCol);
            EmitSlantedShadow(vh, center, innerHalfW, innerHalfH, innerSlant, innerCol);
        }

        private static void EmitSlantedShadow(
            VertexHelper vh,
            Vector2 center,
            float halfW,
            float halfH,
            float slant,
            Color32 col)
        {
            int start = vh.currentVertCount;
            Vector2 bl = new Vector2(center.x - halfW - slant * 0.35f, center.y - halfH);
            Vector2 tl = new Vector2(center.x - halfW + slant * 0.65f, center.y + halfH);
            Vector2 tr = new Vector2(center.x + halfW + slant * 0.65f, center.y + halfH);
            Vector2 br = new Vector2(center.x + halfW - slant * 0.35f, center.y - halfH);

            vh.AddVert(bl, col, Vector2.zero);
            vh.AddVert(tl, col, Vector2.zero);
            vh.AddVert(tr, col, Vector2.zero);
            vh.AddVert(br, col, Vector2.zero);

            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    /// <summary>
    /// 纯 uGUI 实时真 3D 透视投影 D6 立方体图元：
    /// 6 个标准 D6 骰面（对面之和恒为 7）做真实四元数 3D 空间旋转、透视背面剔除、深度排序、
    /// Map2 法线切面着色、全六面 3D 透视投影几何点阵与 2.4px 锐黑结构描边。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class FacetedD6CubeGraphic : MaskableGraphic
    {
        internal enum FaceMode
        {
            ReadyEmblem = 0,
            AllSixPips = 1,
            BlankFramed = 2,
        }

        private readonly struct CubeFaceDef
        {
            public readonly int Value;
            public readonly Vector3 Normal;
            public readonly Vector3 Right;
            public readonly Vector3 Up;

            public CubeFaceDef(int value, Vector3 normal, Vector3 right, Vector3 up)
            {
                Value = value;
                Normal = normal;
                Right = right;
                Up = up;
            }
        }

        private struct VisibleFaceEntry
        {
            public int FaceIndex;
            public Vector3 Center3D;
            public Vector3 Normal3D;
            public Vector3 Right3D;
            public Vector3 Up3D;
            public float DepthZ;
        }

        private const float RefCanvas = 156f;
        private const float CubeHalf = 44f;
        private const float CameraDist = 720f;
        private static readonly Quaternion ShowcaseBias = Quaternion.Euler(13f, -15f, 0f);

        // 标准 D6 拓扑（1 对 6、2 对 5、3 对 4，朝向 +Z 为观察方向）
        private static readonly CubeFaceDef[] Faces =
        {
            new CubeFaceDef(1, new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f)),
            new CubeFaceDef(6, new Vector3(0f, 0f, -1f), new Vector3(-1f, 0f, 0f), new Vector3(0f, 1f, 0f)),
            new CubeFaceDef(2, new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, -1f)),
            new CubeFaceDef(5, new Vector3(0f, -1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f)),
            new CubeFaceDef(3, new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f)),
            new CubeFaceDef(4, new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 0f)),
        };

        // 零 GC 复用缓存
        private readonly VisibleFaceEntry[] visibleFaces = new VisibleFaceEntry[6];

        private Quaternion cubeRotation = ShowcaseBias;
        private FaceMode faceMode = FaceMode.ReadyEmblem;
        private bool highlightAllFaces;

        private Color frontColor = Color.white;
        private Color topColor = new Color(0.969f, 0.780f, 0.059f, 1f);
        private Color rightColor = new Color(0.851f, 0.631f, 0.086f, 1f);
        private Color outlineColor = new Color(0.071f, 0.078f, 0.102f, 1f);
        private Color innerRimColor = new Color(0.969f, 0.780f, 0.059f, 1f);
        private float innerRimThickness = 3f;

        private Color pipColor = new Color(0.071f, 0.078f, 0.102f, 1f);
        private Color pipOneColor = new Color(0.839f, 0.220f, 0.200f, 1f);
        private Color accentColor = new Color(0.969f, 0.780f, 0.059f, 1f);
        private Color sidePipColor = new Color(0.071f, 0.078f, 0.102f, 0.24f);

        public static Quaternion GetTargetShowcaseRotation(int value)
        {
            return ShowcaseBias * GetFaceToFrontRotation(value);
        }

        private static Quaternion GetFaceToFrontRotation(int value)
        {
            switch (value)
            {
                case 1: return Quaternion.identity;
                case 6: return Quaternion.Euler(0f, 180f, 0f);
                case 2: return Quaternion.Euler(90f, 0f, 0f);
                case 5: return Quaternion.Euler(-90f, 0f, 0f);
                case 3: return Quaternion.Euler(0f, -90f, 0f);
                case 4: return Quaternion.Euler(0f, 90f, 0f);
                default: return Quaternion.identity;
            }
        }

        public void SetRotation(Quaternion rotation)
        {
            if (Mathf.Abs(Quaternion.Dot(cubeRotation, rotation)) > 0.9999995f)
            {
                return;
            }

            cubeRotation = rotation;
            SetVerticesDirty();
        }

        public void SetPalette(
            Color front,
            Color top,
            Color right,
            Color outline,
            Color rim,
            float rimWidth)
        {
            if (frontColor == front &&
                topColor == top &&
                rightColor == right &&
                outlineColor == outline &&
                innerRimColor == rim &&
                Mathf.Approximately(innerRimThickness, rimWidth))
            {
                return;
            }

            frontColor = front;
            topColor = top;
            rightColor = right;
            outlineColor = outline;
            innerRimColor = rim;
            innerRimThickness = Mathf.Max(0f, rimWidth);
            SetVerticesDirty();
        }

        public void SetFaceContent(
            FaceMode mode,
            Color primaryPip,
            Color onePip,
            Color accent,
            Color sidePip,
            bool highlightAllFaces)
        {
            if (faceMode == mode &&
                pipColor == primaryPip &&
                pipOneColor == onePip &&
                accentColor == accent &&
                sidePipColor == sidePip &&
                this.highlightAllFaces == highlightAllFaces)
            {
                return;
            }

            faceMode = mode;
            pipColor = primaryPip;
            pipOneColor = onePip;
            accentColor = accent;
            sidePipColor = sidePip;
            this.highlightAllFaces = highlightAllFaces;
            SetVerticesDirty();
        }

        /// <summary>返回当前最朝向镜头的主面中心 2D 偏移与屏幕面内倾角，供 D6 / 调试数字精准贴合。</summary>
        public Vector2 ComputePrimaryFaceCenterOffset(out float rollAngleDeg)
        {
            Rect rect = GetPixelAdjustedRect();
            float s = (rect.width > 0f && rect.height > 0f)
                ? Mathf.Min(rect.width, rect.height) / RefCanvas
                : 1f;

            float bestZ = -10f;
            int bestIndex = 0;
            Vector3 bestCenter = Vector3.zero;
            for (int i = 0; i < Faces.Length; i++)
            {
                Vector3 n = cubeRotation * Faces[i].Normal;
                if (n.z > bestZ)
                {
                    bestZ = n.z;
                    bestIndex = i;
                    bestCenter = n * CubeHalf;
                }
            }

            Vector3 right3 = cubeRotation * Faces[bestIndex].Right;
            Vector2 pCenter = ProjectPoint(bestCenter, Vector2.zero, s);
            Vector2 pRight = ProjectPoint(bestCenter + right3 * (CubeHalf * 0.5f), Vector2.zero, s);
            Vector2 screenRight = pRight - pCenter;
            rollAngleDeg = screenRight.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(screenRight.y, screenRight.x) * Mathf.Rad2Deg
                : 0f;
            return pCenter;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            SetVerticesDirty();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            float s = Mathf.Min(rect.width, rect.height) / RefCanvas;
            Vector2 origin = rect.center;
            Vector3 camPos = new Vector3(0f, 0f, CameraDist);

            // 1. 透视背面剔除
            int visibleCount = 0;
            int primaryVisibleIdx = -1;
            float maxNormalZ = -2f;

            for (int i = 0; i < Faces.Length; i++)
            {
                CubeFaceDef def = Faces[i];
                Vector3 n3 = cubeRotation * def.Normal;
                Vector3 c3 = n3 * CubeHalf;
                Vector3 toCam = camPos - c3;

                if (Vector3.Dot(n3, toCam) <= 0.001f)
                {
                    continue;
                }

                VisibleFaceEntry entry = new VisibleFaceEntry
                {
                    FaceIndex = i,
                    Center3D = c3,
                    Normal3D = n3,
                    Right3D = cubeRotation * def.Right,
                    Up3D = cubeRotation * def.Up,
                    DepthZ = c3.z,
                };
                visibleFaces[visibleCount] = entry;

                if (n3.z > maxNormalZ)
                {
                    maxNormalZ = n3.z;
                    primaryVisibleIdx = visibleCount;
                }

                visibleCount++;
            }

            if (visibleCount == 0)
            {
                return;
            }

            int primaryFaceId = primaryVisibleIdx >= 0 ? visibleFaces[primaryVisibleIdx].FaceIndex : -1;

            // 2. 画家排序（按 3D 中心深度由远到近插入排序）
            for (int i = 1; i < visibleCount; i++)
            {
                VisibleFaceEntry key = visibleFaces[i];
                int j = i - 1;
                while (j >= 0 && visibleFaces[j].DepthZ > key.DepthZ)
                {
                    visibleFaces[j + 1] = visibleFaces[j];
                    j--;
                }

                visibleFaces[j + 1] = key;
            }

            // 3. 逐面绘制：面底色 + 顶面折光带 + 内强调框 + 3D 透视内容 + 锐黑轮廓边
            float strokeW = 2.7f * s;
            Color32 ink = outlineColor;

            for (int i = 0; i < visibleCount; i++)
            {
                VisibleFaceEntry face = visibleFaces[i];
                int faceValue = Faces[face.FaceIndex].Value;
                bool isPrimaryFace = face.FaceIndex == primaryFaceId;

                Vector3 vBL3 = face.Center3D - face.Right3D * CubeHalf - face.Up3D * CubeHalf;
                Vector3 vBR3 = face.Center3D + face.Right3D * CubeHalf - face.Up3D * CubeHalf;
                Vector3 vTR3 = face.Center3D + face.Right3D * CubeHalf + face.Up3D * CubeHalf;
                Vector3 vTL3 = face.Center3D - face.Right3D * CubeHalf + face.Up3D * CubeHalf;

                Vector2 pBL = ProjectPoint(vBL3, origin, s);
                Vector2 pBR = ProjectPoint(vBR3, origin, s);
                Vector2 pTR = ProjectPoint(vTR3, origin, s);
                Vector2 pTL = ProjectPoint(vTL3, origin, s);

                // 3a. 法线平滑 Map2 切面着色
                Color faceCol = EvaluateFaceShadeColor(face.Normal3D);
                AddQuad(vh, pBL, pTL, pTR, pBR, faceCol);

                // 3b. 受光顶面微弱高光折光条，保留方案 B 雕塑切面质感
                if (face.Normal3D.y > 0.55f)
                {
                    float specAlpha = Mathf.InverseLerp(0.55f, 0.95f, face.Normal3D.y) * 0.34f;
                    Color32 specCol = new Color(1f, 1f, 1f, specAlpha);
                    Vector2 sp0 = ProjectPoint(FacePoint3D(face, -0.96f, -0.78f), origin, s);
                    Vector2 sp1 = ProjectPoint(FacePoint3D(face, -0.96f, -0.58f), origin, s);
                    Vector2 sp2 = ProjectPoint(FacePoint3D(face, 0.96f, -0.58f), origin, s);
                    Vector2 sp3 = ProjectPoint(FacePoint3D(face, 0.96f, -0.78f), origin, s);
                    AddQuad(vh, sp0, sp1, sp2, sp3, specCol);
                }

                // 3c. 主正面内强调框（Ready / DebugInput / 6 点）
                if (isPrimaryFace && innerRimThickness > 0.05f && face.Normal3D.z > 0.62f)
                {
                    EmitFaceInnerRim(vh, face, origin, s, innerRimThickness * s, innerRimColor);
                }

                // 3d. 面内 3D 透视内容
                EmitFaceSurfaceContent(vh, face, faceValue, isPrimaryFace, origin, s);

                // 3e. 锐黑四边描边 + 顶点密封方帽
                AddLine(vh, pBL, pBR, strokeW, ink);
                AddLine(vh, pBR, pTR, strokeW, ink);
                AddLine(vh, pTR, pTL, strokeW, ink);
                AddLine(vh, pTL, pBL, strokeW, ink);

                float capHalf = strokeW * 0.5f;
                AddChamferedSquare2D(vh, pBL, capHalf, 0.2f, ink);
                AddChamferedSquare2D(vh, pBR, capHalf, 0.2f, ink);
                AddChamferedSquare2D(vh, pTR, capHalf, 0.2f, ink);
                AddChamferedSquare2D(vh, pTL, capHalf, 0.2f, ink);
            }
        }

        private Color EvaluateFaceShadeColor(Vector3 n)
        {
            // 锐化三面纯度：静止经典视角下保证纯白正面 / 明黄顶面 / 琥珀右面泾渭分明，
            // 3D 旋转经过斜角时仍保持平滑过渡无跳色。
            float wFront = ShadeRamp(Mathf.Clamp01(n.z), 0.34f, 0.88f);
            float wTop = ShadeRamp(Mathf.Clamp01(n.y), 0.34f, 0.88f) * 1.05f;
            float sideAxis = Mathf.Clamp01(Mathf.Abs(n.x) + Mathf.Clamp01(-n.y) * 0.85f);
            float wSide = ShadeRamp(sideAxis, 0.34f, 0.88f) * 1.05f;

            float sum = wFront + wTop + wSide;
            if (sum <= 0.0001f)
            {
                return frontColor;
            }

            return (frontColor * wFront + topColor * wTop + rightColor * wSide) / sum;
        }

        private static float ShadeRamp(float value, float edge0, float edge1)
        {
            float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private void EmitFaceSurfaceContent(
            VertexHelper vh,
            VisibleFaceEntry face,
            int faceValue,
            bool isPrimaryFace,
            Vector2 origin,
            float s)
        {
            if (isPrimaryFace && faceMode == FaceMode.ReadyEmblem)
            {
                // 四角短卡尺 + 底部三颗 3D 透视微型菱形
                Color32 ink = pipColor;
                EmitFaceCornerBrackets3D(vh, face, origin, s, 0.74f, 0.20f, 2.1f * s, ink);

                const float pipV = -0.58f;
                const float stepU = 0.24f;
                const float miniR = 0.072f;
                AddFaceDiamond3D(vh, face, origin, s, -stepU, pipV, miniR, ink);
                AddFaceDiamond3D(vh, face, origin, s, 0f, pipV, miniR * 1.16f, pipOneColor);
                AddFaceDiamond3D(vh, face, origin, s, stepU, pipV, miniR, ink);
                return;
            }

            if (isPrimaryFace && faceMode == FaceMode.BlankFramed)
            {
                Color32 tickCol = new Color(accentColor.r, accentColor.g, accentColor.b, 0.85f);
                EmitFaceCornerBrackets3D(vh, face, origin, s, 0.74f, 0.18f, 2.0f * s, tickCol);
                return;
            }

            // 真实 3D 透视 1-6 点数（翻滚/悬停旋转时所有可见面高对比显示；静态落定时斜切邻面自然降淡）
            float facingT = Mathf.InverseLerp(0.18f, 0.72f, face.Normal3D.z);
            float pipAlphaScale = highlightAllFaces
                ? Mathf.Lerp(0.68f, 1.0f, facingT)
                : (isPrimaryFace ? 1.0f : Mathf.Lerp(0.28f, 0.50f, facingT));

            Color resolvedMain = isPrimaryFace || highlightAllFaces
                ? new Color(pipColor.r, pipColor.g, pipColor.b, pipColor.a * pipAlphaScale)
                : sidePipColor;
            Color resolvedOne = isPrimaryFace || highlightAllFaces
                ? new Color(pipOneColor.r, pipOneColor.g, pipOneColor.b, pipOneColor.a * pipAlphaScale)
                : sidePipColor;
            Color resolvedOutline = new Color(outlineColor.r, outlineColor.g, outlineColor.b, outlineColor.a * pipAlphaScale);
            Color resolvedAccent = new Color(accentColor.r, accentColor.g, accentColor.b, accentColor.a * pipAlphaScale);

            const float sp = 0.54f;

            switch (faceValue)
            {
                case 1:
                {
                    if (isPrimaryFace || highlightAllFaces)
                    {
                        AddFaceChamferedRing3D(vh, face, origin, s, 0f, 0f, 0.43f, 0.48f, 0.30f, resolvedOutline);
                    }

                    AddFaceChamferedPip3D(vh, face, origin, s, 0f, 0f, 0.35f, 0.30f, resolvedOne);

                    if (isPrimaryFace || highlightAllFaces)
                    {
                        Color32 glint = new Color(1f, 1f, 1f, 0.44f * pipAlphaScale);
                        AddFaceChamferedPip3D(vh, face, origin, s, -0.11f, 0.11f, 0.06f, 0.25f, glint);
                    }
                    break;
                }
                case 2:
                {
                    const float r = 0.205f;
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, -sp, r, 0.28f, resolvedMain);
                    break;
                }
                case 3:
                {
                    const float r = 0.195f;
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, 0f, 0f, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, -sp, r, 0.28f, resolvedMain);
                    break;
                }
                case 4:
                {
                    const float r = 0.195f;
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, -sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, -sp, r, 0.28f, resolvedMain);
                    break;
                }
                case 5:
                {
                    const float r = 0.185f;
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, 0f, 0f, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, -sp, -sp, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, sp, -sp, r, 0.28f, resolvedMain);
                    break;
                }
                case 6:
                {
                    if (isPrimaryFace || highlightAllFaces)
                    {
                        EmitFaceCornerBrackets3D(vh, face, origin, s, 0.80f, 0.20f, 2.3f * s, resolvedAccent);
                    }

                    const float colU = 0.49f;
                    const float rowV = 0.56f;
                    const float r = 0.178f;
                    AddFaceChamferedPip3D(vh, face, origin, s, -colU, rowV, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, colU, rowV, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, -colU, 0f, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, colU, 0f, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, -colU, -rowV, r, 0.28f, resolvedMain);
                    AddFaceChamferedPip3D(vh, face, origin, s, colU, -rowV, r, 0.28f, resolvedMain);
                    break;
                }
            }
        }

        private static Vector3 FacePoint3D(VisibleFaceEntry face, float u, float v)
        {
            return face.Center3D + face.Right3D * (u * CubeHalf) + face.Up3D * (v * CubeHalf);
        }

        private static Vector2 ProjectPoint(Vector3 p3, Vector2 origin, float scale)
        {
            float denom = Mathf.Max(40f, CameraDist - p3.z);
            float persp = CameraDist / denom;
            return new Vector2(origin.x + p3.x * persp * scale, origin.y + p3.y * persp * scale);
        }

        private static void EmitFaceInnerRim(
            VertexHelper vh,
            VisibleFaceEntry face,
            Vector2 origin,
            float s,
            float width,
            Color32 col)
        {
            const float k = 0.87f;
            Vector2 r0 = ProjectPoint(FacePoint3D(face, -k, -k), origin, s);
            Vector2 r1 = ProjectPoint(FacePoint3D(face, k, -k), origin, s);
            Vector2 r2 = ProjectPoint(FacePoint3D(face, k, k), origin, s);
            Vector2 r3 = ProjectPoint(FacePoint3D(face, -k, k), origin, s);

            AddLine(vh, r0, r1, width, col);
            AddLine(vh, r1, r2, width, col);
            AddLine(vh, r2, r3, width, col);
            AddLine(vh, r3, r0, width, col);
        }

        private static void EmitFaceCornerBrackets3D(
            VertexHelper vh,
            VisibleFaceEntry face,
            Vector2 origin,
            float s,
            float k,
            float arm,
            float thick,
            Color32 col)
        {
            // 左上
            Vector2 tl = ProjectPoint(FacePoint3D(face, -k, k), origin, s);
            AddLine(vh, tl, ProjectPoint(FacePoint3D(face, -k + arm, k), origin, s), thick, col);
            AddLine(vh, tl, ProjectPoint(FacePoint3D(face, -k, k - arm), origin, s), thick, col);
            // 右上
            Vector2 tr = ProjectPoint(FacePoint3D(face, k, k), origin, s);
            AddLine(vh, tr, ProjectPoint(FacePoint3D(face, k - arm, k), origin, s), thick, col);
            AddLine(vh, tr, ProjectPoint(FacePoint3D(face, k, k - arm), origin, s), thick, col);
            // 左下
            Vector2 bl = ProjectPoint(FacePoint3D(face, -k, -k), origin, s);
            AddLine(vh, bl, ProjectPoint(FacePoint3D(face, -k + arm, -k), origin, s), thick, col);
            AddLine(vh, bl, ProjectPoint(FacePoint3D(face, -k, -k + arm), origin, s), thick, col);
            // 右下
            Vector2 br = ProjectPoint(FacePoint3D(face, k, -k), origin, s);
            AddLine(vh, br, ProjectPoint(FacePoint3D(face, k - arm, -k), origin, s), thick, col);
            AddLine(vh, br, ProjectPoint(FacePoint3D(face, k, -k + arm), origin, s), thick, col);
        }

        private static void AddFaceDiamond3D(
            VertexHelper vh,
            VisibleFaceEntry face,
            Vector2 origin,
            float s,
            float u,
            float v,
            float r,
            Color32 col)
        {
            Vector2 pT = ProjectPoint(FacePoint3D(face, u, v + r), origin, s);
            Vector2 pR = ProjectPoint(FacePoint3D(face, u + r, v), origin, s);
            Vector2 pB = ProjectPoint(FacePoint3D(face, u, v - r), origin, s);
            Vector2 pL = ProjectPoint(FacePoint3D(face, u - r, v), origin, s);
            AddQuad(vh, pT, pR, pB, pL, col);
        }

        private static void AddFaceChamferedPip3D(
            VertexHelper vh,
            VisibleFaceEntry face,
            Vector2 origin,
            float s,
            float u,
            float v,
            float halfSize,
            float chamferRatio,
            Color32 col)
        {
            if (col.a == 0)
            {
                return;
            }

            float h = halfSize;
            float k = halfSize * (1f - chamferRatio);
            int centerIdx = vh.currentVertCount;
            vh.AddVert(ProjectPoint(FacePoint3D(face, u, v), origin, s), col, Vector2.zero);

            vh.AddVert(ProjectPoint(FacePoint3D(face, u - k, v + h), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + k, v + h), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + h, v + k), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + h, v - k), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + k, v - h), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - k, v - h), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - h, v - k), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - h, v + k), origin, s), col, Vector2.zero);

            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) % 8;
                vh.AddTriangle(centerIdx, centerIdx + 1 + i, centerIdx + 1 + next);
            }
        }

        private static void AddFaceChamferedRing3D(
            VertexHelper vh,
            VisibleFaceEntry face,
            Vector2 origin,
            float s,
            float u,
            float v,
            float innerHalf,
            float outerHalf,
            float chamferRatio,
            Color32 col)
        {
            if (col.a == 0)
            {
                return;
            }

            float ih = innerHalf;
            float ik = innerHalf * (1f - chamferRatio);
            float oh = outerHalf;
            float ok = outerHalf * (1f - chamferRatio);
            int baseIdx = vh.currentVertCount;

            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ik, v + ih), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ik, v + ih), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ih, v + ik), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ih, v - ik), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ik, v - ih), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ik, v - ih), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ih, v - ik), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ih, v + ik), origin, s), col, Vector2.zero);

            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ok, v + oh), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ok, v + oh), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + oh, v + ok), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + oh, v - ok), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u + ok, v - oh), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - ok, v - oh), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - oh, v - ok), origin, s), col, Vector2.zero);
            vh.AddVert(ProjectPoint(FacePoint3D(face, u - oh, v + ok), origin, s), col, Vector2.zero);

            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) % 8;
                int inA = baseIdx + i;
                int inB = baseIdx + next;
                int outA = baseIdx + 8 + i;
                int outB = baseIdx + 8 + next;

                vh.AddTriangle(inA, outA, outB);
                vh.AddTriangle(inA, outB, inB);
            }
        }

        private static void AddQuad(
            VertexHelper vh,
            Vector2 a,
            Vector2 b,
            Vector2 c,
            Vector2 d,
            Color32 col)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, col, Vector2.zero);
            vh.AddVert(b, col, Vector2.zero);
            vh.AddVert(c, col, Vector2.zero);
            vh.AddVert(d, col, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        private static void AddLine(
            VertexHelper vh,
            Vector2 a,
            Vector2 b,
            float thickness,
            Color32 col)
        {
            Vector2 delta = b - a;
            float len = delta.magnitude;
            if (len < 0.0001f || thickness <= 0f)
            {
                return;
            }

            Vector2 normal = new Vector2(-delta.y / len, delta.x / len) * (thickness * 0.5f);
            AddQuad(vh, a - normal, a + normal, b + normal, b - normal, col);
        }

        private static void AddChamferedSquare2D(
            VertexHelper vh,
            Vector2 center,
            float halfSize,
            float chamferRatio,
            Color32 col)
        {
            float h = halfSize;
            float k = halfSize * (1f - chamferRatio);
            int centerIdx = vh.currentVertCount;
            vh.AddVert(center, col, Vector2.zero);

            vh.AddVert(new Vector2(center.x - k, center.y + h), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x + k, center.y + h), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x + h, center.y + k), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x + h, center.y - k), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x + k, center.y - h), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x - k, center.y - h), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x - h, center.y - k), col, Vector2.zero);
            vh.AddVert(new Vector2(center.x - h, center.y + k), col, Vector2.zero);

            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) % 8;
                vh.AddTriangle(centerIdx, centerIdx + 1 + i, centerIdx + 1 + next);
            }
        }
    }
}
