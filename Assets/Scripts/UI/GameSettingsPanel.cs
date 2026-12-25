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
#if !UNITY_EDITOR
        private int rightClickCount;
        private bool developerUnlocked;
        private DeveloperModeUnlockPrompt unlockPrompt;
#endif

        public bool IsOpen => gameObject.activeSelf;

        /// <summary>若当前打开了子弹窗（如开发者密码验证窗），优先关闭并返回 true。</summary>
        public bool TryCloseSubModal()
        {
#if !UNITY_EDITOR
            if (unlockPrompt != null && unlockPrompt.IsOpen)
            {
                unlockPrompt.Hide();
                return true;
            }
#endif
            return false;
        }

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

            if (panel != null)
            {
                Transform footer = panel.Find("Footer");
                if (footer != null)
                {
                    footer.gameObject.SetActive(false);
                }

                if (resolutionDropdown == null)
                {
                    resolutionDropdown = panel.GetComponentInChildren<ResolutionDropdownControl>(true);
                }

                if (displayModeControl == null)
                {
                    displayModeControl = panel.GetComponentInChildren<DisplayModeControl>(true);
                }
            }

            if (resolutionDropdown != null)
            {
                resolutionDropdown.Bind();
            }

            if (displayModeControl != null)
            {
                displayModeControl.Bind();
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

            if (ProjectArtOfAll.Flow.GameSession.IsOnlineMatch)
            {
                SetDeveloperRowActive(panel, false);
                return;
            }

#if !UNITY_EDITOR
            if (!developerUnlocked && !GameSettings.DeveloperMode)
            {
                SetDeveloperRowActive(panel, false);
                return;
            }

            developerUnlocked = true;
#endif
            if (developerButton == null || developerLabel == null)
            {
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
                }
                else
                {
                    developerButton = button.GetComponent<Button>();
                    developerLabel = developerButton != null
                        ? developerButton.GetComponentInChildren<Text>()
                        : label.GetComponent<Text>();
                }
            }

            SetDeveloperRowActive(panel, true);
            BindToggle(developerButton, () =>
                GameSettings.DeveloperMode = !GameSettings.DeveloperMode);
        }

        private static void SetDeveloperRowActive(Transform panel, bool active)
        {
            if (panel == null)
            {
                return;
            }

            foreach (string childName in new[] { "Row_开发者模式", "DeveloperModeLabel", "Button_DeveloperMode" })
            {
                Transform tf = panel.Find(childName);
                if (tf != null)
                {
                    tf.gameObject.SetActive(active);
                }
            }
        }

#if !UNITY_EDITOR
        private void Update()
        {
            if (!IsOpen || developerUnlocked || GameSettings.DeveloperMode || ProjectArtOfAll.Flow.GameSession.IsOnlineMatch)
            {
                return;
            }

            if (unlockPrompt != null && unlockPrompt.IsOpen)
            {
                return;
            }

            if (Input.GetMouseButtonDown(1))
            {
                rightClickCount++;
                if (rightClickCount >= 3)
                {
                    rightClickCount = 0;
                    ShowDeveloperUnlockPrompt();
                }
            }
        }

        private void ShowDeveloperUnlockPrompt()
        {
            if (unlockPrompt == null)
            {
                if (font == null)
                {
                    font = BoardHudOverlayFactory.CreateFont();
                }

                unlockPrompt = DeveloperModeUnlockPrompt.Create(transform, font, () =>
                {
                    developerUnlocked = true;
                    GameSettings.DeveloperMode = true;
                    EnsureDeveloperToggle();
                    RefreshControls();
                });
            }

            unlockPrompt.Show();
        }
#endif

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

            Transform panel = transform.Find("Panel");
            if (panel != null)
            {
                bool online = ProjectArtOfAll.Flow.GameSession.IsOnlineMatch;
                SetNamedRowActive(panel, !online, "Row_CPU 难度", "CPU 难度Label", "Button_CPU 难度");
                if (difficultyButton != null)
                {
                    difficultyButton.gameObject.SetActive(!online);
                }

                if (online)
                {
                    SetDeveloperRowActive(panel, false);
                }

                Text hint = panel.Find("Hint")?.GetComponent<Text>();
                if (hint != null)
                {
                    hint.text = online ? "联机模式仅保留画面与镜头设置" : "表现选项与本地开发工具";
                }

                if (panel is RectTransform panelRect)
                {
                    float targetHeight = online ? 444f : PanelHeight;
                    panelRect.sizeDelta = new Vector2(PanelWidth, targetHeight);
                }

                float dividerY = online ? 344f : 442f;
                float actionY = online ? 360f : 458f;
                SetTopAnchoredBarY(panel.Find("Divider"), dividerY, 1f);
                SetTopAnchoredBarY(panel.Find("Button_恢复默认"), actionY, 46f);
                SetTopAnchoredBarY(panel.Find("Button_返回"), actionY, 46f);
            }
        }

        private static void SetTopAnchoredBarY(Transform tf, float y, float height)
        {
            if (!(tf is RectTransform rect))
            {
                return;
            }

            Vector2 min = rect.offsetMin;
            Vector2 max = rect.offsetMax;
            min.y = -(y + height);
            max.y = -y;
            rect.offsetMin = min;
            rect.offsetMax = max;
        }

        private static void SetNamedRowActive(Transform panel, bool active, params string[] names)
        {
            if (panel == null || names == null)
            {
                return;
            }

            for (int index = 0; index < names.Length; index++)
            {
                Transform tf = panel.Find(names[index]);
                if (tf != null)
                {
                    tf.gameObject.SetActive(active);
                }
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
#if !UNITY_EDITOR
            rightClickCount = 0;
#endif
            Bind();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
#if !UNITY_EDITOR
            rightClickCount = 0;
            if (unlockPrompt != null)
            {
                unlockPrompt.Hide();
            }
#endif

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

    /// <summary>
    /// 发包端开发者模式解锁弹窗：在设置界面连续右键三次后弹出，输入密码 183906 即可解锁开发者模式。
    /// </summary>
    public sealed class DeveloperModeUnlockPrompt : MonoBehaviour
    {
        public const string ExpectedPassword = "183906";

        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.65f);
        private static readonly Color PanelWhite = AvgUiTheme.PureWhite;
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color InkBlack = AvgUiTheme.InkBlack;
        private static readonly Color TacticalYellow = AvgUiTheme.TacticalYellow;
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
        private static readonly Color ErrorCrimson = new Color(0.80f, 0.18f, 0.16f, 1f);

        private InputField passwordInput;
        private Text errorText;
        private System.Action onUnlocked;

        public bool IsOpen => gameObject.activeSelf;

        public static DeveloperModeUnlockPrompt Create(Transform parent, Font font, System.Action onUnlocked)
        {
            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            GameObject root = new GameObject("DeveloperModeUnlockPrompt", typeof(RectTransform), typeof(Image));
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.SetParent(parent, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            Image scrim = root.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            GameObject card = new GameObject("ModalCard", typeof(RectTransform));
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.SetParent(rootRect, false);
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.sizeDelta = new Vector2(360f, 224f);
            AvgUiTheme.ApplyWhiteCardStyle(card, PanelWhite, raycastTarget: true);

            GameObject header = BoardHudOverlayFactory.CreateBar(
                cardRect,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -36f),
                Vector2.zero,
                InkBlack);

            Text headerTitle = BoardHudOverlayFactory.CreateText(
                header.transform,
                "Title",
                "开发者模式验证",
                font,
                14,
                FontStyle.Bold,
                new Vector2(16f, 0f),
                new Vector2(240f, 36f),
                TextAnchor.MiddleLeft);
            headerTitle.color = PanelWhite;

            Text promptLabel = BoardHudOverlayFactory.CreateText(
                cardRect,
                "Prompt",
                "请输入开发者模式密码：",
                font,
                14,
                FontStyle.Bold,
                new Vector2(24f, -52f),
                new Vector2(312f, 24f),
                TextAnchor.MiddleLeft);
            promptLabel.color = InkBlack;

            GameObject inputObj = BoardHudOverlayFactory.CreateBar(
                cardRect,
                "PasswordInput",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -124f),
                new Vector2(-24f, -84f),
                SoftPanelGray);
            Image inputBg = inputObj.GetComponent<Image>();
            inputBg.raycastTarget = true;
            Outline inputOutline = inputObj.AddComponent<PixelOutline>();
            inputOutline.effectColor = InkBlack;
            inputOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Text inputText = BoardHudOverlayFactory.CreateText(
                inputObj.transform,
                "Text",
                string.Empty,
                font,
                16,
                FontStyle.Bold,
                Vector2.zero,
                Vector2.zero,
                TextAnchor.MiddleLeft);
            inputText.color = InkBlack;
            inputText.supportRichText = false;
            StretchWithPadding(inputText.rectTransform, 12f, 4f);

            Text placeholderText = BoardHudOverlayFactory.CreateText(
                inputObj.transform,
                "Placeholder",
                "输入密码",
                font,
                14,
                FontStyle.Normal,
                Vector2.zero,
                Vector2.zero,
                TextAnchor.MiddleLeft);
            placeholderText.color = AvgUiTheme.MutedGray;
            StretchWithPadding(placeholderText.rectTransform, 12f, 4f);

            InputField input = inputObj.AddComponent<InputField>();
            input.targetGraphic = inputBg;
            input.textComponent = inputText;
            input.placeholder = placeholderText;
            input.contentType = InputField.ContentType.Password;
            input.characterLimit = 16;

            Text err = BoardHudOverlayFactory.CreateText(
                cardRect,
                "Error",
                string.Empty,
                font,
                12,
                FontStyle.Bold,
                new Vector2(24f, -130f),
                new Vector2(312f, 20f),
                TextAnchor.MiddleLeft);
            err.color = ErrorCrimson;

            DeveloperModeUnlockPrompt prompt = root.AddComponent<DeveloperModeUnlockPrompt>();
            prompt.passwordInput = input;
            prompt.errorText = err;
            prompt.onUnlocked = onUnlocked;

            Button cancelBtn = ResolutionDropdownControl.CreateStyledButton(
                cardRect,
                "Button_Cancel",
                "取消",
                font,
                14,
                FontStyle.Bold,
                24f,
                160f,
                148f,
                38f,
                SoftPanelGray,
                HoverGray,
                InkBlack,
                addOutline: true);
            cancelBtn.onClick.AddListener(prompt.Hide);

            Button confirmBtn = ResolutionDropdownControl.CreateStyledButton(
                cardRect,
                "Button_Confirm",
                "确认",
                font,
                14,
                FontStyle.Bold,
                188f,
                160f,
                148f,
                38f,
                TacticalYellow,
                TacticalYellowHover,
                InkBlack,
                addOutline: true);
            confirmBtn.onClick.AddListener(prompt.Submit);

            root.SetActive(false);
            return prompt;
        }

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (errorText != null)
            {
                errorText.text = string.Empty;
            }

            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
                passwordInput.Select();
                passwordInput.ActivateInputField();
            }
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                Submit();
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                Hide();
            }
        }

        private void Submit()
        {
            string entered = passwordInput != null ? passwordInput.text.Trim() : string.Empty;
            if (entered == ExpectedPassword)
            {
                Hide();
                onUnlocked?.Invoke();
                return;
            }

            if (errorText != null)
            {
                errorText.text = "密码错误，请重试";
            }

            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
                passwordInput.Select();
                passwordInput.ActivateInputField();
            }
        }

        private static void StretchWithPadding(RectTransform rect, float padX, float padY)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(padX, padY);
            rect.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
