using ProjectArtOfAll.Board;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 通用「显示模式」设置行：提供「窗口化」「全屏」两个并排选项，供主菜单设置与局内设置共用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DisplayModeControl : MonoBehaviour
    {
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);

        [SerializeField] private Button windowedButton;
        [SerializeField] private Text windowedLabel;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private Text fullscreenLabel;

        private void Awake()
        {
            Bind();
        }

        public void Bind()
        {
            if (windowedButton == null)
            {
                windowedButton = GetComponent<Button>();
            }

            if (windowedLabel == null && windowedButton != null)
            {
                windowedLabel = windowedButton.GetComponentInChildren<Text>(true);
            }

            Transform panelParent = transform.parent;
            if (fullscreenButton == null && panelParent != null)
            {
                Transform fsTf = panelParent.Find("Button_Fullscreen");
                if (fsTf != null)
                {
                    fullscreenButton = fsTf.GetComponent<Button>();
                }
            }

            if (fullscreenLabel == null && fullscreenButton != null)
            {
                fullscreenLabel = fullscreenButton.GetComponentInChildren<Text>(true);
            }

            if (windowedButton != null)
            {
                windowedButton.onClick.RemoveAllListeners();
                windowedButton.onClick.AddListener(() => SetFullscreen(false));
            }

            if (fullscreenButton != null)
            {
                fullscreenButton.onClick.RemoveAllListeners();
                fullscreenButton.onClick.AddListener(() => SetFullscreen(true));
            }

            Refresh();
        }

        public static DisplayModeControl Create(
            Transform panelParent,
            Font font,
            float rowLeft,
            float rowWidth,
            float y,
            float rowHeight = 42f,
            float totalButtonsWidth = 208f,
            float rightInset = 8f)
        {
            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            GameObject rowBg = BoardHudOverlayFactory.CreateBar(
                panelParent,
                "Row_显示模式",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(rowLeft, -(y + rowHeight)),
                new Vector2(rowLeft + rowWidth, -y),
                SoftPanelGray);
            Outline rowOutline = rowBg.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            rowOutline.effectColor = DividerGray;
            rowOutline.effectDistance = new Vector2(1f, -1f);

            Text title = BoardHudOverlayFactory.CreateText(
                panelParent,
                "DisplayModeLabel",
                "显示模式",
                font,
                16,
                FontStyle.Bold,
                new Vector2(rowLeft + 16f, -y),
                new Vector2(Mathf.Max(120f, rowWidth - totalButtonsWidth - rightInset - 28f), rowHeight),
                TextAnchor.MiddleLeft);
            title.color = InkBlack;

            const float gap = 8f;
            float singleWidth = (totalButtonsWidth - gap) * 0.5f;
            float leftButtonX = rowLeft + rowWidth - rightInset - totalButtonsWidth;
            float rightButtonX = leftButtonX + singleWidth + gap;
            float buttonY = y + 5f;
            float buttonHeight = rowHeight - 10f;

            Button windowedBtn = ResolutionDropdownControl.CreateStyledButton(
                panelParent,
                "Button_Windowed",
                "窗口化",
                font,
                14,
                FontStyle.Bold,
                leftButtonX,
                buttonY,
                singleWidth,
                buttonHeight,
                SoftPanelGray,
                HoverGray,
                InkBlack,
                addOutline: true);

            Button fullscreenBtn = ResolutionDropdownControl.CreateStyledButton(
                panelParent,
                "Button_Fullscreen",
                "全屏",
                font,
                14,
                FontStyle.Bold,
                rightButtonX,
                buttonY,
                singleWidth,
                buttonHeight,
                SoftPanelGray,
                HoverGray,
                InkBlack,
                addOutline: true);

            DisplayModeControl control = windowedBtn.gameObject.AddComponent<DisplayModeControl>();
            control.windowedButton = windowedBtn;
            control.windowedLabel = windowedBtn.GetComponentInChildren<Text>(true);
            control.fullscreenButton = fullscreenBtn;
            control.fullscreenLabel = fullscreenBtn.GetComponentInChildren<Text>(true);

            windowedBtn.onClick.RemoveAllListeners();
            windowedBtn.onClick.AddListener(() => control.SetFullscreen(false));

            fullscreenBtn.onClick.RemoveAllListeners();
            fullscreenBtn.onClick.AddListener(() => control.SetFullscreen(true));

            control.Refresh();
            return control;
        }

        public void Refresh()
        {
            GameSettings.EnsureLoaded();
            bool isFullscreen = GameSettings.IsFullscreen;
            ApplyOptionVisual(windowedButton, windowedLabel, !isFullscreen);
            ApplyOptionVisual(fullscreenButton, fullscreenLabel, isFullscreen);
        }

        private void SetFullscreen(bool fullscreen)
        {
            GameSettings.IsFullscreen = fullscreen;
            Refresh();
        }

        private static void ApplyOptionVisual(Button button, Text label, bool selected)
        {
            if (button != null)
            {
                Color baseColor = selected ? TacticalYellow : SoftPanelGray;
                Color hoverColor = selected ? TacticalYellowHover : HoverGray;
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
                button.colors = colors;
            }

            if (label != null)
            {
                label.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            }
        }
    }
}
