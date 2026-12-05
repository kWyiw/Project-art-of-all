using ProjectArtOfAll.Board;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.AVG
{
    /// <summary>
    /// 运行期与编辑器共用的 AVG 播放器 UI 构建工厂：
    /// 既可用于烘焙独立场景 avg player.unity，也可在 Map2 等对局场景中动态生成覆盖层实例。
    /// </summary>
    public static class AvgStoryPlayerFactory
    {
        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;
        public const int OverlaySortingOrder = 1500;
        public const int StandaloneSortingOrder = 10;

        public static AvgStoryPlayer CreateOverlayPlayer(Transform parent = null)
        {
            GameObject root = new GameObject("AvgPlayerOverlay");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            AvgStoryPlayer player = BuildPlayerHierarchy(
                root,
                story: null,
                sortingOrder: OverlaySortingOrder,
                playOnStart: false,
                completionMode: AvgCompletionMode.HideOverlay,
                hideBackdropWhenNoCg: true,
                hideCanvasWhenInactive: true);
            return player;
        }

        public static AvgStoryPlayer BuildPlayerHierarchy(
            GameObject playerRoot,
            AvgStorySequence story,
            int sortingOrder,
            bool playOnStart,
            AvgCompletionMode completionMode,
            bool hideBackdropWhenNoCg,
            bool hideCanvasWhenInactive)
        {
            Font font = AvgUiTheme.GetFont();

            AvgStoryPlayer player = playerRoot.GetComponent<AvgStoryPlayer>();
            if (player == null)
            {
                player = playerRoot.AddComponent<AvgStoryPlayer>();
            }

            AudioSource[] audioSources = playerRoot.GetComponents<AudioSource>();
            AudioSource bgmSource = audioSources.Length > 0
                ? audioSources[0]
                : playerRoot.AddComponent<AudioSource>();
            bgmSource.playOnAwake = false;
            bgmSource.loop = true;
            bgmSource.spatialBlend = 0f;

            AudioSource sfxSource = audioSources.Length > 1
                ? audioSources[1]
                : playerRoot.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;

            GameObject canvasObject = new GameObject(
                "AvgStoryCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(CanvasGroup));
            canvasObject.transform.SetParent(playerRoot.transform, false);

            CanvasGroup overlayGroup = canvasObject.GetComponent<CanvasGroup>();
            overlayGroup.alpha = 1f;
            overlayGroup.blocksRaycasts = true;
            overlayGroup.interactable = true;

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();

            // 1. 舞台底色与背景 CG 双层
            RectTransform stageRoot = CreateRect("StageRoot", canvasRect);
            Stretch(stageRoot);

            UnityEngine.UI.Image backdrop = CreateImage(
                stageRoot,
                "StageBackdrop",
                AvgUiTheme.StageBackdrop,
                raycastTarget: false);
            Stretch(backdrop.rectTransform);

            RectTransform bgStage = CreateRect("BackgroundStage", stageRoot);
            Stretch(bgStage);

            AvgStageSlotView bgBack = CreateStageSlot(
                bgStage,
                "BackgroundBack",
                Vector2.zero,
                Vector2.one,
                new Vector2(0.5f, 0.5f),
                AspectRatioFitter.AspectMode.EnvelopeParent);
            AvgStageSlotView bgFront = CreateStageSlot(
                bgStage,
                "BackgroundFront",
                Vector2.zero,
                Vector2.one,
                new Vector2(0.5f, 0.5f),
                AspectRatioFitter.AspectMode.EnvelopeParent);

            UnityEngine.UI.Image stageTint = CreateImage(
                stageRoot,
                "StageAtmosphereScrim",
                new Color(0.02f, 0.03f, 0.045f, hideBackdropWhenNoCg ? 0.14f : 0f),
                raycastTarget: false);
            Stretch(stageTint.rectTransform);

            if (hideBackdropWhenNoCg)
            {
                backdrop.gameObject.SetActive(false);
            }

            // 2. 角色立绘三槽位舞台
            RectTransform characterStage = CreateRect("CharacterStage", stageRoot);
            Stretch(characterStage);
            characterStage.gameObject.AddComponent<RectMask2D>();

            AvgStageSlotView leftSlot = CreateStageSlot(
                characterStage,
                "LeftCharacterSlot",
                new Vector2(0.03f, 0.08f),
                new Vector2(0.43f, 0.96f),
                new Vector2(0.5f, 0f),
                AspectRatioFitter.AspectMode.FitInParent);
            AvgStageSlotView centerSlot = CreateStageSlot(
                characterStage,
                "CenterCharacterSlot",
                new Vector2(0.30f, 0.08f),
                new Vector2(0.70f, 0.96f),
                new Vector2(0.5f, 0f),
                AspectRatioFitter.AspectMode.FitInParent);
            AvgStageSlotView rightSlot = CreateStageSlot(
                characterStage,
                "RightCharacterSlot",
                new Vector2(0.57f, 0.08f),
                new Vector2(0.97f, 0.96f),
                new Vector2(0.5f, 0f),
                AspectRatioFitter.AspectMode.FitInParent);

            // 2.5 舞台四向黑色过渡层（严格位于背景/角色舞台之上、UI 交互与文本框之下）
            AvgCurtainTransitionView curtainTransition = AvgCurtainTransitionView.BuildUnderCanvas(
                canvasRect,
                stageRoot.GetSiblingIndex() + 1);

            // 3. 全屏推进点击热区
            RectTransform hitAreaRect = CreateRect("AdvanceHitArea", canvasRect);
            Stretch(hitAreaRect);
            UnityEngine.UI.Image hitImage = hitAreaRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            hitImage.color = new Color(0f, 0f, 0f, 0f);
            hitImage.raycastTarget = true;
            UnityEngine.UI.Button advanceHitArea =
                hitAreaRect.gameObject.AddComponent<UnityEngine.UI.Button>();
            advanceHitArea.targetGraphic = hitImage;
            advanceHitArea.transition = Selectable.Transition.None;
            advanceHitArea.navigation = new Navigation { mode = Navigation.Mode.None };

            // 4. 屏幕下方文本框（Map2 白底浅阴影规范）
            BuildDialogueBox(
                canvasRect,
                font,
                out RectTransform dialogueBoxRect,
                out UnityEngine.UI.Image dialogueLeftAccent,
                out GameObject namePlateRoot,
                out UnityEngine.UI.Image namePlateAccent,
                out UnityEngine.UI.Text nameText,
                out UnityEngine.UI.Text dialogueText,
                out RectTransform continueIndicator,
                out UnityEngine.UI.Text hintText);

            // 5. 右上角功能栏（72×72 正方形白底浅阴影按钮）
            BuildControlBar(
                canvasRect,
                font,
                out UnityEngine.UI.Button logButton,
                out UnityEngine.UI.Button fastForwardButton,
                out UnityEngine.UI.Image fastForwardBackground,
                out UnityEngine.UI.Text fastForwardLabel,
                out UnityEngine.UI.Button skipButton);

            // 6. 文本 Log 弹窗
            AvgStoryLogView logView = BuildLogOverlay(canvasRect, font);

            // 7. 进场黑幕渐隐层
            RectTransform fadeRect = CreateRect("IntroFadeOverlay", canvasRect);
            Stretch(fadeRect);
            UnityEngine.UI.Image fadeImage = fadeRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            fadeImage.color = Color.black;
            fadeImage.raycastTarget = false;
            CanvasGroup introFadeGroup = fadeRect.gameObject.AddComponent<CanvasGroup>();
            introFadeGroup.alpha = 0f;
            introFadeGroup.blocksRaycasts = false;
            fadeRect.gameObject.SetActive(false);

            player.ConfigureComponents(
                story,
                playOnStart,
                completionMode,
                hideBackdropWhenNoCg,
                hideCanvasWhenInactive,
                canvasObject,
                backdrop.gameObject,
                stageTint.gameObject,
                introFadeGroup,
                bgBack,
                bgFront,
                new[] { leftSlot, centerSlot, rightSlot },
                dialogueBoxRect,
                dialogueLeftAccent,
                namePlateRoot,
                namePlateAccent,
                nameText,
                dialogueText,
                continueIndicator,
                hintText,
                advanceHitArea,
                logButton,
                fastForwardButton,
                fastForwardBackground,
                fastForwardLabel,
                skipButton,
                logView,
                bgmSource,
                sfxSource,
                curtainTransition);

            if (hideCanvasWhenInactive)
            {
                canvasObject.SetActive(false);
            }

            return player;
        }

        private static AvgStageSlotView CreateStageSlot(
            RectTransform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 motionPivot,
            AspectRatioFitter.AspectMode aspectMode)
        {
            RectTransform slotRoot = CreateRect(name, parent);
            slotRoot.anchorMin = anchorMin;
            slotRoot.anchorMax = anchorMax;
            slotRoot.pivot = motionPivot;
            slotRoot.offsetMin = Vector2.zero;
            slotRoot.offsetMax = Vector2.zero;

            RectTransform motionRect = CreateRect("Motion", slotRoot);
            motionRect.anchorMin = Vector2.zero;
            motionRect.anchorMax = Vector2.one;
            motionRect.pivot = motionPivot;
            motionRect.offsetMin = Vector2.zero;
            motionRect.offsetMax = Vector2.zero;
            CanvasGroup group = motionRect.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            RectTransform imageRect = CreateRect("Graphic", motionRect);
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.pivot = motionPivot;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;

            RawImage rawImage = imageRect.gameObject.AddComponent<RawImage>();
            rawImage.raycastTarget = false;
            rawImage.enabled = false;

            AspectRatioFitter fitter = imageRect.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = aspectMode;
            fitter.aspectRatio = 1f;

            AvgStageSlotView view = slotRoot.gameObject.AddComponent<AvgStageSlotView>();
            view.Bind(motionRect, group, rawImage, fitter);
            return view;
        }

        private static void BuildDialogueBox(
            RectTransform canvasRect,
            Font font,
            out RectTransform dialogueBoxRect,
            out UnityEngine.UI.Image dialogueLeftAccent,
            out GameObject namePlateRoot,
            out UnityEngine.UI.Image namePlateAccent,
            out UnityEngine.UI.Text nameText,
            out UnityEngine.UI.Text dialogueText,
            out RectTransform continueIndicator,
            out UnityEngine.UI.Text hintText)
        {
            const float boxWidth = 1640f;
            const float boxHeight = 236f;

            dialogueBoxRect = CreateRect("DialogueBox", canvasRect);
            dialogueBoxRect.anchorMin = new Vector2(0.5f, 0f);
            dialogueBoxRect.anchorMax = new Vector2(0.5f, 0f);
            dialogueBoxRect.pivot = new Vector2(0.5f, 0f);
            dialogueBoxRect.anchoredPosition = new Vector2(0f, 28f);
            dialogueBoxRect.sizeDelta = new Vector2(boxWidth, boxHeight);

            AvgUiTheme.ApplyWhiteCardStyle(
                dialogueBoxRect.gameObject,
                AvgUiTheme.PureWhite,
                raycastTarget: false);

            dialogueLeftAccent = CreateImage(
                dialogueBoxRect,
                "LeftAccentStrip",
                AvgUiTheme.CyanBaseColor,
                raycastTarget: false);
            dialogueLeftAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            dialogueLeftAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            dialogueLeftAccent.rectTransform.offsetMin = Vector2.zero;
            dialogueLeftAccent.rectTransform.offsetMax = new Vector2(6f, 0f);

            RectTransform plateRect = CreateRect("NamePlate", dialogueBoxRect);
            plateRect.anchorMin = new Vector2(0f, 1f);
            plateRect.anchorMax = new Vector2(0f, 1f);
            plateRect.pivot = new Vector2(0f, 0f);
            plateRect.anchoredPosition = new Vector2(0f, 10f);
            plateRect.sizeDelta = new Vector2(280f, 44f);

            AvgUiTheme.ApplyWhiteCardStyle(
                plateRect.gameObject,
                AvgUiTheme.PureWhite,
                raycastTarget: false);

            namePlateAccent = CreateImage(
                plateRect,
                "AccentBar",
                AvgUiTheme.TacticalYellow,
                raycastTarget: false);
            namePlateAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            namePlateAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            namePlateAccent.rectTransform.offsetMin = Vector2.zero;
            namePlateAccent.rectTransform.offsetMax = new Vector2(6f, 0f);

            nameText = CreateText(
                plateRect,
                "NameText",
                string.Empty,
                font,
                22,
                FontStyle.Bold,
                AvgUiTheme.InkBlack,
                TextAnchor.MiddleLeft);
            Stretch(nameText.rectTransform);
            nameText.rectTransform.offsetMin = new Vector2(22f, 0f);
            nameText.rectTransform.offsetMax = new Vector2(-16f, 0f);
            namePlateRoot = plateRect.gameObject;

            dialogueText = CreateText(
                dialogueBoxRect,
                "DialogueText",
                string.Empty,
                font,
                27,
                FontStyle.Normal,
                AvgUiTheme.InkBlack,
                TextAnchor.UpperLeft);
            Stretch(dialogueText.rectTransform);
            dialogueText.rectTransform.offsetMin = new Vector2(44f, 48f);
            dialogueText.rectTransform.offsetMax = new Vector2(-44f, -26f);
            dialogueText.lineSpacing = 1.32f;
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialogueText.verticalOverflow = VerticalWrapMode.Overflow;
            dialogueText.supportRichText = true;

            CreateBorderLine(dialogueBoxRect, "FooterDivider",
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(36f, 40f), new Vector2(-36f, 41f),
                AvgUiTheme.DividerGray);

            hintText = CreateText(
                dialogueBoxRect,
                "HintText",
                "左键 / Space 继续   ·   按住 Ctrl 快进   ·   L 历史记录",
                font,
                15,
                FontStyle.Normal,
                AvgUiTheme.MutedGray,
                TextAnchor.MiddleLeft);
            hintText.rectTransform.anchorMin = new Vector2(0f, 0f);
            hintText.rectTransform.anchorMax = new Vector2(0f, 0f);
            hintText.rectTransform.pivot = new Vector2(0f, 0f);
            hintText.rectTransform.anchoredPosition = new Vector2(44f, 10f);
            hintText.rectTransform.sizeDelta = new Vector2(760f, 24f);

            continueIndicator = CreateRect("ContinueIndicator", dialogueBoxRect);
            continueIndicator.anchorMin = new Vector2(1f, 0f);
            continueIndicator.anchorMax = new Vector2(1f, 0f);
            continueIndicator.pivot = new Vector2(1f, 0f);
            continueIndicator.anchoredPosition = new Vector2(-40f, 12f);
            continueIndicator.sizeDelta = new Vector2(28f, 18f);
            UnityEngine.UI.Image badgeBg = continueIndicator.gameObject.AddComponent<UnityEngine.UI.Image>();
            badgeBg.color = AvgUiTheme.TacticalYellow;
            badgeBg.raycastTarget = false;
            Outline badgeOutline = continueIndicator.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            badgeOutline.effectColor = AvgUiTheme.InkBlack;
            badgeOutline.effectDistance = new Vector2(1.5f, -1.5f);

            RectTransform triRect = CreateRect("Triangle", continueIndicator);
            triRect.anchorMin = new Vector2(0.5f, 0.5f);
            triRect.anchorMax = new Vector2(0.5f, 0.5f);
            triRect.pivot = new Vector2(0.5f, 0.5f);
            triRect.anchoredPosition = Vector2.zero;
            triRect.sizeDelta = new Vector2(12f, 8f);
            triRect.gameObject.AddComponent<CanvasRenderer>();
            TriangleGraphic triangle = triRect.gameObject.AddComponent<TriangleGraphic>();
            triangle.color = AvgUiTheme.InkBlack;
            triangle.SetPointUp(false);
            triangle.raycastTarget = false;
        }

        private static void BuildControlBar(
            RectTransform canvasRect,
            Font font,
            out UnityEngine.UI.Button logButton,
            out UnityEngine.UI.Button fastForwardButton,
            out UnityEngine.UI.Image fastForwardBackground,
            out UnityEngine.UI.Text fastForwardLabel,
            out UnityEngine.UI.Button skipButton)
        {
            const float buttonSize = 72f;
            const float buttonGap = 20f;
            const float barWidth = buttonSize * 3f + buttonGap * 2f;

            RectTransform bar = CreateRect("TopRightControls", canvasRect);
            bar.anchorMin = new Vector2(1f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 1f);
            bar.anchoredPosition = new Vector2(-20f, -20f);
            bar.sizeDelta = new Vector2(barWidth, buttonSize);

            HorizontalLayoutGroup layout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = buttonGap;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            logButton = CreateControlButton(
                bar,
                "LogButton",
                "Log",
                buttonSize,
                buttonSize,
                18,
                font,
                AvgUiTheme.PureWhite,
                AvgUiTheme.InkBlack,
                out _,
                out _);
            fastForwardButton = CreateControlButton(
                bar,
                "FastForwardButton",
                string.Empty,
                buttonSize,
                buttonSize,
                26,
                font,
                AvgUiTheme.PureWhite,
                AvgUiTheme.InkBlack,
                out fastForwardBackground,
                out fastForwardLabel);
            if (fastForwardLabel != null)
            {
                fastForwardLabel.gameObject.SetActive(false);
            }

            CreateFastForwardVectorIcon(fastForwardButton.transform);

            skipButton = CreateControlButton(
                bar,
                "SkipButton",
                "Skip",
                buttonSize,
                buttonSize,
                18,
                font,
                AvgUiTheme.PureWhite,
                AvgUiTheme.InkBlack,
                out _,
                out _);
        }

        private static UnityEngine.UI.Button CreateControlButton(
            RectTransform parent,
            string name,
            string labelText,
            float width,
            float height,
            int fontSize,
            Font font,
            Color backgroundColor,
            Color textColor,
            out UnityEngine.UI.Image bgImage,
            out UnityEngine.UI.Text label)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(width, height);

            LayoutElement element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = height;

            if (Mathf.Approximately(width, height))
            {
                AvgUiTheme.ApplyMap2CornerButtonStyle(rect.gameObject, backgroundColor);
            }
            else
            {
                AvgUiTheme.ApplyWhiteCardStyle(rect.gameObject, backgroundColor, raycastTarget: true);
            }

            bgImage = rect.GetComponent<UnityEngine.UI.Image>();

            UnityEngine.UI.Button button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = bgImage;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 0.94f, 0.96f, 1f);
            colors.pressedColor = new Color(0.84f, 0.86f, 0.89f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            label = CreateText(
                rect,
                "Label",
                labelText,
                font,
                fontSize,
                FontStyle.Bold,
                textColor,
                TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            return button;
        }

        private static void CreateFastForwardVectorIcon(Transform buttonTransform)
        {
            RectTransform iconRect = CreateRect("FastForwardIcon", buttonTransform);
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(36f, 28f);

            const float triangleHeight = 28f;
            const float triangleDepth = 18f;
            for (int index = 0; index < 2; index++)
            {
                float offsetX = index == 0 ? -triangleDepth * 0.5f : triangleDepth * 0.5f;
                RectTransform triRect = CreateRect("Tri_" + index, iconRect);
                triRect.anchorMin = new Vector2(0.5f, 0.5f);
                triRect.anchorMax = new Vector2(0.5f, 0.5f);
                triRect.pivot = new Vector2(0.5f, 0.5f);
                triRect.anchoredPosition = new Vector2(offsetX, 0f);
                triRect.sizeDelta = new Vector2(triangleHeight, triangleDepth);
                triRect.localRotation = Quaternion.Euler(0f, 0f, -90f);
                triRect.gameObject.AddComponent<CanvasRenderer>();
                TriangleGraphic tri = triRect.gameObject.AddComponent<TriangleGraphic>();
                tri.color = AvgUiTheme.InkBlack;
                tri.SetPointUp(true);
                tri.raycastTarget = false;
            }
        }

        private static AvgStoryLogView BuildLogOverlay(RectTransform canvasRect, Font font)
        {
            RectTransform overlay = CreateRect("LogOverlay", canvasRect);
            Stretch(overlay);

            UnityEngine.UI.Image scrim = overlay.gameObject.AddComponent<UnityEngine.UI.Image>();
            scrim.color = AvgUiTheme.LogScrim;
            scrim.raycastTarget = true;
            UnityEngine.UI.Button backdropClose = overlay.gameObject.AddComponent<UnityEngine.UI.Button>();
            backdropClose.targetGraphic = scrim;
            backdropClose.transition = Selectable.Transition.None;
            backdropClose.navigation = new Navigation { mode = Navigation.Mode.None };

            const float panelWidth = 1280f;
            const float panelHeight = 780f;

            RectTransform panel = CreateRect("LogPanel", overlay);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(panelWidth, panelHeight);

            AvgUiTheme.ApplyWhiteCardStyle(panel.gameObject, AvgUiTheme.PureWhite, raycastTarget: true);

            UnityEngine.UI.Image leftStrip = CreateImage(
                panel,
                "LeftAccentStrip",
                AvgUiTheme.CyanBaseColor,
                raycastTarget: false);
            leftStrip.rectTransform.anchorMin = new Vector2(0f, 0f);
            leftStrip.rectTransform.anchorMax = new Vector2(0f, 1f);
            leftStrip.rectTransform.offsetMin = Vector2.zero;
            leftStrip.rectTransform.offsetMax = new Vector2(6f, 0f);

            UnityEngine.UI.Image titleSwatch = CreateImage(
                panel,
                "TitleSwatch",
                AvgUiTheme.TacticalYellow,
                raycastTarget: false);
            titleSwatch.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleSwatch.rectTransform.anchorMax = new Vector2(0f, 1f);
            titleSwatch.rectTransform.pivot = new Vector2(0f, 1f);
            titleSwatch.rectTransform.anchoredPosition = new Vector2(36f, -35f);
            titleSwatch.rectTransform.sizeDelta = new Vector2(12f, 12f);

            UnityEngine.UI.Text title = CreateText(
                panel,
                "Title",
                "剧情文本记录 · LOG",
                font,
                26,
                FontStyle.Bold,
                AvgUiTheme.InkBlack,
                TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(0f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(58f, -24f);
            title.rectTransform.sizeDelta = new Vector2(480f, 34f);

            UnityEngine.UI.Text subtitle = CreateText(
                panel,
                "Subtitle",
                "滚轮或拖动查看已播放对白 · 按 L 或点击关闭返回剧情",
                font,
                15,
                FontStyle.Normal,
                AvgUiTheme.BodyInk,
                TextAnchor.MiddleLeft);
            subtitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitle.rectTransform.anchorMax = new Vector2(0f, 1f);
            subtitle.rectTransform.pivot = new Vector2(0f, 1f);
            subtitle.rectTransform.anchoredPosition = new Vector2(36f, -62f);
            subtitle.rectTransform.sizeDelta = new Vector2(720f, 22f);

            UnityEngine.UI.Button closeButton = CreateControlButton(
                panel,
                "CloseButton",
                "关闭",
                132f,
                48f,
                18,
                font,
                AvgUiTheme.PureWhite,
                AvgUiTheme.InkBlack,
                out _,
                out _);
            RectTransform closeRect = closeButton.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(1f, 1f);
            closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-32f, -26f);

            CreateBorderLine(panel, "HeaderDivider",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(28f, -98f), new Vector2(-28f, -97f),
                AvgUiTheme.DividerGray);

            RectTransform scrollRectTransform = CreateRect("LogScrollView", panel);
            scrollRectTransform.anchorMin = new Vector2(0f, 0f);
            scrollRectTransform.anchorMax = new Vector2(1f, 1f);
            scrollRectTransform.offsetMin = new Vector2(32f, 26f);
            scrollRectTransform.offsetMax = new Vector2(-32f, -110f);

            ScrollRect scrollRect = scrollRectTransform.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.inertia = true;
            scrollRect.decelerationRate = 0.135f;
            scrollRect.scrollSensitivity = 36f;

            RectTransform viewport = CreateRect("Viewport", scrollRectTransform);
            viewport.anchorMin = new Vector2(0f, 0f);
            viewport.anchorMax = new Vector2(1f, 1f);
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(-18f, 0f);

            UnityEngine.UI.Image viewportImage = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0.001f);
            viewportImage.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(4, 4, 4, 12);
            contentLayout.spacing = 10f;
            contentLayout.childAlignment = TextAnchor.UpperLeft;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UnityEngine.UI.Text emptyText = CreateText(
                content,
                "EmptyHint",
                "暂无已记录的对话文本。",
                font,
                20,
                FontStyle.Normal,
                AvgUiTheme.MutedGray,
                TextAnchor.MiddleCenter);
            emptyText.rectTransform.sizeDelta = new Vector2(0f, 80f);

            RectTransform scrollbarRect = CreateRect("Scrollbar", scrollRectTransform);
            scrollbarRect.anchorMin = new Vector2(1f, 0f);
            scrollbarRect.anchorMax = new Vector2(1f, 1f);
            scrollbarRect.pivot = new Vector2(1f, 0.5f);
            scrollbarRect.anchoredPosition = Vector2.zero;
            scrollbarRect.sizeDelta = new Vector2(10f, 0f);

            UnityEngine.UI.Image trackImage = scrollbarRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            trackImage.color = AvgUiTheme.TrackGray;

            RectTransform slidingArea = CreateRect("SlidingArea", scrollbarRect);
            Stretch(slidingArea);

            RectTransform handleRect = CreateRect("Handle", slidingArea);
            Stretch(handleRect);
            UnityEngine.UI.Image handleImage = handleRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            handleImage.color = AvgUiTheme.InkBlack;

            Scrollbar scrollbar = scrollbarRect.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handleRect;

            scrollRect.viewport = viewport;
            scrollRect.content = content;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scrollRect.verticalScrollbarSpacing = 8f;

            AvgStoryLogView logView = overlay.gameObject.AddComponent<AvgStoryLogView>();
            logView.Bind(
                overlay.gameObject,
                scrollRect,
                content,
                emptyText.gameObject,
                closeButton,
                backdropClose,
                font,
                null);
            return logView;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static UnityEngine.UI.Image CreateImage(
            Transform parent,
            string name,
            Color color,
            bool raycastTarget)
        {
            RectTransform rect = CreateRect(name, parent);
            UnityEngine.UI.Image image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private static void CreateBorderLine(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            Color color)
        {
            UnityEngine.UI.Image line = CreateImage(parent, name, color, raycastTarget: false);
            line.rectTransform.anchorMin = anchorMin;
            line.rectTransform.anchorMax = anchorMax;
            line.rectTransform.offsetMin = offsetMin;
            line.rectTransform.offsetMax = offsetMax;
        }

        private static UnityEngine.UI.Text CreateText(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            RectTransform rect = CreateRect(name, parent);
            UnityEngine.UI.Text text = rect.gameObject.AddComponent<UnityEngine.UI.Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.text = content;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }
    }
}
