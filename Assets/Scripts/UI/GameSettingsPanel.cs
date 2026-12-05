using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 通用设置面板：主菜单与游戏内暂停菜单共用同一份（同名、同布局、同 <see cref="GameSettings"/>）。
    /// 对齐 Map2 白底、2px 墨黑描边、黑色顶栏、浅阴影与战术黄高亮规范。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private const float PanelWidth = 580f;
        private const float PanelHeight = 566f;
        private const float HeaderHeight = 40f;

        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PanelWhite = AvgUiTheme.PureWhite;
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color InkBlack = AvgUiTheme.InkBlack;
        private static readonly Color BodyInk = AvgUiTheme.BodyInk;
        private static readonly Color MutedText = AvgUiTheme.MutedGray;
        private static readonly Color DividerGray = AvgUiTheme.DividerGray;
        private static readonly Color TacticalYellow = AvgUiTheme.TacticalYellow;
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);

        [SerializeField] private Font font;
        [SerializeField] private ResolutionDropdownControl resolutionDropdown;
        [SerializeField] private DisplayModeControl displayModeControl;
        [SerializeField] private Button followButton;
        [SerializeField] private Text followLabel;
        [SerializeField] private Button autoButton;
        [SerializeField] private Text autoLabel;
        [SerializeField] private Button difficultyButton;
        [SerializeField] private Text difficultyLabel;
        [SerializeField] private Button developerButton;
        [SerializeField] private Text developerLabel;
        [SerializeField] private Button resetButton;
        [SerializeField] private Button backButton;
        private System.Action onCloseCallback;

        public bool IsOpen => gameObject.activeSelf;

        /// <summary>在给定画布下建一个隐藏的设置面板；<paramref name="onClose"/> 在点「返回」时回调。</summary>
        public static GameSettingsPanel Create(
            Transform parent,
            Font font,
            System.Action onClose = null)
        {
            GameObject rootObject = new GameObject(
                "GameSettingsPanel",
                typeof(RectTransform),
                typeof(Image));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image scrim = rootObject.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            rootObject.SetActive(false);
            GameSettingsPanel panel = rootObject.AddComponent<GameSettingsPanel>();
            panel.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            panel.Build(onClose);
            return panel;
        }

        private void Build(System.Action onClose)
        {
            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            Image scrim = GetComponent<Image>();
            if (scrim != null)
            {
                scrim.color = ScrimColor;
                scrim.raycastTarget = true;
            }

            GameObject panelObject = new GameObject("Panel", typeof(RectTransform));
            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.SetParent(transform, false);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            AvgUiTheme.ApplyWhiteCardStyle(panelObject, PanelWhite, raycastTarget: true);
            Shadow panelShadow = panelObject.GetComponent<Shadow>();
            if (panelShadow != null)
            {
                panelShadow.effectDistance = new Vector2(8f, -10f);
            }

            // 顶部工业风黑色标头条（对齐 Map2 弹窗规范）
            GameObject headerBar = BoardHudOverlayFactory.CreateBar(
                panelRect,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -HeaderHeight),
                Vector2.zero,
                InkBlack);

            Font timesFont = DynamicFontGuard.GetSerifFont();
            Text headerTag = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderTag",
                "SYSTEM // SETTINGS",
                timesFont != null ? timesFont : font,
                14,
                FontStyle.Bold,
                new Vector2(20f, 0f),
                new Vector2(320f, HeaderHeight),
                TextAnchor.MiddleLeft);
            headerTag.color = PanelWhite;

            Text headerBadge = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderBadge",
                "CONFIG",
                timesFont != null ? timesFont : font,
                12,
                FontStyle.Bold,
                new Vector2(PanelWidth - 140f, 0f),
                new Vector2(120f, HeaderHeight),
                TextAnchor.MiddleRight);
            headerBadge.color = TacticalYellow;

            // 左侧 6px 战术黄强调竖条
            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, -HeaderHeight),
                TacticalYellow);

            // 标题与副标题
            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "TitleSwatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(28f, -84f),
                new Vector2(34f, -58f),
                TacticalYellow);

            Label(panelRect, "Title", "设置", 44f, 54f, PanelWidth - 88f, 34f,
                26, FontStyle.Bold, TextAnchor.MiddleLeft).color = InkBlack;

            Label(panelRect, "Hint", "表现选项与本地开发工具",
                44f, 88f, PanelWidth - 88f, 22f,
                13, FontStyle.Normal, TextAnchor.MiddleLeft).color = MutedText;

            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "TopDivider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(28f, -118f),
                new Vector2(-28f, -117f),
                DividerGray);

            // 开关行与分辨率 / 显示模式
            resolutionDropdown = ResolutionDropdownControl.Create(
                panelRect,
                font,
                28f,
                PanelWidth - 56f,
                130f,
                42f,
                208f,
                8f);

            displayModeControl = DisplayModeControl.Create(
                panelRect,
                font,
                28f,
                PanelWidth - 56f,
                180f,
                42f,
                208f,
                8f);

            followButton = MakeToggle(panelRect, "镜头跟随", 230f, () =>
                GameSettings.CameraFollow = !GameSettings.CameraFollow);
            followLabel = followButton.GetComponentInChildren<Text>();

            autoButton = MakeToggle(panelRect, "性能优化(实验性)", 280f, () =>
                GameSettings.AutoQuality = !GameSettings.AutoQuality);
            autoLabel = autoButton.GetComponentInChildren<Text>();

            // CPU 难度：只改 AI 的决策参数，四档人格式权重照旧按座位分配。
            difficultyButton = MakeToggle(panelRect, "CPU 难度", 330f, () =>
                GameSettings.CpuDifficultyLevel = (GameSettings.CpuDifficultyLevel + 1) % 3);
            difficultyLabel = difficultyButton.GetComponentInChildren<Text>();

#if UNITY_EDITOR
            developerButton = MakeToggle(
                panelRect,
                "开发者模式",
                380f,
                () => GameSettings.DeveloperMode = !GameSettings.DeveloperMode,
                "Button_DeveloperMode");
            developerLabel = developerButton.GetComponentInChildren<Text>();
#endif

            BoardHudOverlayFactory.CreateBar(
                panelRect,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(28f, -442f),
                new Vector2(-28f, -441f),
                DividerGray);

            resetButton = MakeActionButton(
                panelRect,
                "恢复默认",
                28f,
                458f,
                238f,
                46f,
                SoftPanelGray,
                InkBlack,
                () =>
                {
                    GameSettings.ResetToDefaults();
                    RefreshControls();
                });

            backButton = MakeActionButton(
                panelRect,
                "返回",
                PanelWidth - 28f - 238f,
                458f,
                238f,
                46f,
                InkBlack,
                TacticalYellow,
                () =>
                {
                    Hide();
                    onClose?.Invoke();
                });
            onCloseCallback = onClose;

            Label(panelRect, "Footer",
                "设置会保存到 PlayerPrefs，下次启动沿用",
                28f, 522f, PanelWidth - 56f, 22f,
                12, FontStyle.Normal, TextAnchor.MiddleCenter).color = MutedText;

            RefreshControls();
        }

        private void RebuildHierarchyForMap2Style()
        {
            for (int index = transform.childCount - 1; index >= 0; index--)
            {
                GameObject child = transform.GetChild(index).gameObject;
                child.SetActive(false);
                if (Application.isPlaying)
                {
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }

            resolutionDropdown = null;
            displayModeControl = null;
            followButton = null;
            followLabel = null;
            autoButton = null;
            autoLabel = null;
            difficultyButton = null;
            difficultyLabel = null;
            developerButton = null;
            developerLabel = null;
            resetButton = null;
            backButton = null;

            Build(onCloseCallback);
        }

        public void Bind()
        {
            Transform panel = transform.Find("Panel");
            if (panel == null ||
                panel.Find("HeaderBar") == null ||
                panel.Find("CardScaleLabel") != null ||
                panel.Find("ResolutionLabel") == null ||
                panel.Find("DisplayModeLabel") == null)
            {
                RebuildHierarchyForMap2Style();
                panel = transform.Find("Panel");
            }

            if (resolutionDropdown == null && panel != null)
            {
                resolutionDropdown = panel.GetComponentInChildren<ResolutionDropdownControl>(true);
            }

            if (displayModeControl == null && panel != null)
            {
                displayModeControl = panel.GetComponentInChildren<DisplayModeControl>(true);
            }

            EnsureDeveloperToggle();

            BindToggle(followButton, () =>
                GameSettings.CameraFollow = !GameSettings.CameraFollow);
            BindToggle(autoButton, () =>
                GameSettings.AutoQuality = !GameSettings.AutoQuality);
            BindToggle(difficultyButton, () =>
                GameSettings.CpuDifficultyLevel = (GameSettings.CpuDifficultyLevel + 1) % 3);
            BindToggle(developerButton, () =>
                GameSettings.DeveloperMode = !GameSettings.DeveloperMode);

            if (resetButton != null)
            {
                resetButton.onClick.RemoveAllListeners();
                resetButton.onClick.AddListener(() =>
                {
                    GameSettings.ResetToDefaults();
                    RefreshControls();
                });
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveAllListeners();
                backButton.onClick.AddListener(() =>
                {
                    Hide();
                    onCloseCallback?.Invoke();
                });
            }

            RefreshControls();
            GameSettings.Changed -= OnSettingsChanged;
            GameSettings.Changed += OnSettingsChanged;
        }

        private void EnsureDeveloperToggle()
        {
            Transform panel = transform.Find("Panel");
            if (panel == null)
            {
                return;
            }

#if !UNITY_EDITOR
            Transform bakedLabel = panel.Find("DeveloperModeLabel");
            if (bakedLabel != null)
            {
                bakedLabel.gameObject.SetActive(false);
            }

            Transform bakedButton = panel.Find("Button_DeveloperMode");
            if (bakedButton != null)
            {
                bakedButton.gameObject.SetActive(false);
            }

            return;
#else
            if (developerButton != null && developerLabel != null)
            {
                return;
            }

            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            Transform label = panel.Find("DeveloperModeLabel");
            Transform button = panel.Find("Button_DeveloperMode");
            if (label == null || button == null)
            {
                developerButton = MakeToggle(
                    panel,
                    "开发者模式",
                    380f,
                    () => GameSettings.DeveloperMode = !GameSettings.DeveloperMode,
                    "Button_DeveloperMode");
                developerLabel = developerButton.GetComponentInChildren<Text>();
                return;
            }

            developerButton = button.GetComponent<Button>();
            developerLabel = developerButton != null
                ? developerButton.GetComponentInChildren<Text>()
                : label.GetComponent<Text>();
#endif
        }

        private static void BindToggle(Button button, System.Action action)
        {
            if (button == null)
            {
                return;
            }

            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action?.Invoke());
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
        }

        private void OnSettingsChanged(string _)
        {
            RefreshControls();
        }

        /// <summary>把控件状态同步回当前设置值（恢复默认、外部改动后调用）。</summary>
        public void RefreshControls()
        {
            GameSettings.EnsureLoaded();

            if (resolutionDropdown != null)
            {
                resolutionDropdown.Refresh();
            }

            if (displayModeControl != null)
            {
                displayModeControl.Refresh();
            }

            if (followLabel != null)
            {
                followLabel.text = GameSettings.CameraFollow ? "开" : "关";
                ApplyToggleStyle(followButton, GameSettings.CameraFollow);
            }

            if (autoLabel != null)
            {
                autoLabel.text = GameSettings.AutoQuality ? "开" : "关";
                ApplyToggleStyle(autoButton, GameSettings.AutoQuality);
            }

            if (difficultyLabel != null)
            {
                difficultyLabel.text = GameSettings.CpuDifficultyLabel;
                ApplyToggleStyle(difficultyButton, true);
            }

            if (developerLabel != null)
            {
                developerLabel.text = GameSettings.DeveloperMode ? "开" : "关";
                ApplyToggleStyle(developerButton, GameSettings.DeveloperMode);
            }
        }

        private static void ApplyToggleStyle(Button button, bool highlighted)
        {
            if (button == null)
            {
                return;
            }

            Color baseColor = highlighted ? TacticalYellow : SoftPanelGray;
            Color hoverColor = highlighted ? TacticalYellowHover : HoverGray;
            Image bg = button.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = baseColor;
            }

            ColorBlock colors = button.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = hoverColor;
            colors.selectedColor = hoverColor;
            colors.pressedColor = TacticalYellow;
            colors.fadeDuration = 0.07f;
            button.colors = colors;
        }

        public void Show()
        {
            Bind();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            if (resolutionDropdown != null)
            {
                resolutionDropdown.CloseImmediate();
            }

            gameObject.SetActive(false);
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Hide();
            }
            else
            {
                Show();
            }
        }

        private Text Label(
            Transform parent,
            string name,
            string content,
            float x,
            float y,
            float width,
            float height,
            int fontSize,
            FontStyle style,
            TextAnchor alignment)
        {
            return BoardHudOverlayFactory.CreateText(
                parent, name, content, font, fontSize, style,
                new Vector2(x, -y), new Vector2(width, height), alignment);
        }

        /// <summary>一行 Map2 风格「灰底卡片 + 标签 + 描边开关按钮」，返回按钮本身。</summary>
        private Button MakeToggle(
            Transform parent,
            string label,
            float y,
            System.Action onClick,
            string objectName = null)
        {
            const float rowHeight = 42f;
            GameObject rowBg = BoardHudOverlayFactory.CreateBar(
                parent,
                "Row_" + label,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(28f, -(y + rowHeight)),
                new Vector2(-28f, -y),
                SoftPanelGray);
            Outline rowOutline = rowBg.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            rowOutline.effectColor = DividerGray;
            rowOutline.effectDistance = new Vector2(1f, -1f);

            string labelObjectName = string.IsNullOrEmpty(objectName)
                ? label + "Label"
                : objectName.Replace("Button_", string.Empty) + "Label";
            Label(parent, labelObjectName, label, 44f, y, 260f, rowHeight,
                16, FontStyle.Bold, TextAnchor.MiddleLeft).color = InkBlack;

            return MakeActionButton(
                parent,
                "开",
                PanelWidth - 36f - 132f,
                y + 5f,
                132f,
                32f,
                TacticalYellow,
                InkBlack,
                onClick,
                objectName);
        }

        private Button MakeActionButton(
            Transform parent,
            string label,
            float x,
            float y,
            float width,
            float height,
            Color bgColor,
            Color textColor,
            System.Action onClick,
            string objectName = null)
        {
            GameObject buttonObject = BoardHudOverlayFactory.CreateBar(
                parent,
                string.IsNullOrEmpty(objectName) ? "Button_" + label : objectName,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -(y + height)), new Vector2(x + width, -y),
                bgColor);
            Image image = buttonObject.GetComponent<Image>();
            image.raycastTarget = true;

            Outline outline = buttonObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = buttonObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = bgColor;
            colors.highlightedColor = bgColor == TacticalYellow
                ? TacticalYellowHover
                : (bgColor == InkBlack ? new Color(0.16f, 0.18f, 0.22f, 1f) : HoverGray);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = bgColor == InkBlack ? InkBlack : TacticalYellow;
            colors.fadeDuration = 0.07f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick?.Invoke());

            Text text = BoardHudOverlayFactory.CreateText(
                buttonObject.transform, "Label", label, font, 15, FontStyle.Bold,
                Vector2.zero, new Vector2(width, height), TextAnchor.MiddleCenter);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            text.color = textColor;
            return button;
        }
    }
}
