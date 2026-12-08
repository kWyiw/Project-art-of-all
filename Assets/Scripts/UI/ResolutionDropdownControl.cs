using ProjectArtOfAll.Board;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 通用「分辨率」设置行与向下展开的四档 16:9 下拉选单，供主菜单设置与局内设置共用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResolutionDropdownControl : MonoBehaviour
    {
        private const float ExpandDuration = 0.1f;
        private const float OptionHeight = 34f;
        private const float ListPaddingY = 4f;
        private const float ListPaddingX = 4f;

        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);

        [SerializeField] private Button triggerButton;
        [SerializeField] private Text triggerLabel;
        [SerializeField] private GameObject blockerObject;
        [SerializeField] private RectTransform listRect;
        [SerializeField] private Button[] optionButtons;
        [SerializeField] private Text[] optionLabels;

        private bool isExpanded;
        private bool isAnimating;
        private float animElapsed;

        public bool IsExpanded => isExpanded;

        private void Awake()
        {
            Bind();
        }

        public void Bind()
        {
            if (triggerButton == null)
            {
                triggerButton = GetComponent<Button>();
            }

            if (triggerLabel == null && triggerButton != null)
            {
                triggerLabel = triggerButton.GetComponentInChildren<Text>(true);
            }

            Transform panelParent = transform.parent;
            if (panelParent != null)
            {
                if (blockerObject == null)
                {
                    Transform blockerTf = panelParent.Find("ResolutionDropdownBlocker");
                    if (blockerTf != null)
                    {
                        blockerObject = blockerTf.gameObject;
                    }
                }

                if (listRect == null)
                {
                    Transform listTf = panelParent.Find("ResolutionDropdownList");
                    if (listTf != null)
                    {
                        listRect = listTf as RectTransform;
                    }
                }
            }

            if (blockerObject != null)
            {
                Button blockerButton = blockerObject.GetComponent<Button>();
                if (blockerButton != null)
                {
                    blockerButton.onClick.RemoveAllListeners();
                    blockerButton.onClick.AddListener(Close);
                }
            }

            ResolutionPreset[] presets = GameSettings.ResolutionPresets;
            if (listRect != null)
            {
                if (optionButtons == null || optionButtons.Length != presets.Length)
                {
                    optionButtons = new Button[presets.Length];
                    optionLabels = new Text[presets.Length];
                }

                for (int index = 0; index < presets.Length; index++)
                {
                    int presetIndex = index;
                    if (optionButtons[index] == null)
                    {
                        Transform optionTf = listRect.Find("Option_" + presets[index].Name);
                        if (optionTf != null)
                        {
                            optionButtons[index] = optionTf.GetComponent<Button>();
                        }
                    }

                    Button optionButton = optionButtons[index];
                    if (optionButton != null)
                    {
                        if (optionLabels[index] == null)
                        {
                            optionLabels[index] = optionButton.GetComponentInChildren<Text>(true);
                        }

                        optionButton.onClick.RemoveAllListeners();
                        optionButton.onClick.AddListener(() => SelectPreset(presetIndex));
                    }
                }
            }

            if (triggerButton != null)
            {
                triggerButton.onClick.RemoveAllListeners();
                triggerButton.onClick.AddListener(Toggle);
            }

            Refresh();
        }

        public static ResolutionDropdownControl Create(
            Transform panelParent,
            Font font,
            float rowLeft,
            float rowWidth,
            float y,
            float rowHeight = 42f,
            float buttonWidth = 208f,
            float rightInset = 8f)
        {
            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            GameObject rowBg = BoardHudOverlayFactory.CreateBar(
                panelParent,
                "Row_分辨率",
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
                "ResolutionLabel",
                "分辨率",
                font,
                16,
                FontStyle.Bold,
                new Vector2(rowLeft + 16f, -y),
                new Vector2(Mathf.Max(120f, rowWidth - buttonWidth - rightInset - 28f), rowHeight),
                TextAnchor.MiddleLeft);
            title.color = InkBlack;

            float buttonX = rowLeft + rowWidth - rightInset - buttonWidth;
            float buttonY = y + 5f;
            float buttonHeight = rowHeight - 10f;

            Button trigger = CreateStyledButton(
                panelParent,
                "Button_Resolution",
                string.Empty,
                font,
                14,
                FontStyle.Bold,
                buttonX,
                buttonY,
                buttonWidth,
                buttonHeight,
                TacticalYellow,
                TacticalYellowHover,
                InkBlack,
                addOutline: true);

            ResolutionDropdownControl control = trigger.gameObject.AddComponent<ResolutionDropdownControl>();
            control.triggerButton = trigger;
            control.triggerLabel = trigger.GetComponentInChildren<Text>(true);
            control.BuildDropdownList(panelParent, font, buttonX, buttonY + buttonHeight + 2f, buttonWidth);

            trigger.onClick.RemoveAllListeners();
            trigger.onClick.AddListener(control.Toggle);

            control.Refresh();
            return control;
        }

        private void BuildDropdownList(
            Transform panelParent,
            Font font,
            float x,
            float topY,
            float width)
        {
            blockerObject = new GameObject(
                "ResolutionDropdownBlocker",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button));
            RectTransform blockerRect = blockerObject.GetComponent<RectTransform>();
            blockerRect.SetParent(panelParent, false);
            blockerRect.anchorMin = new Vector2(0.5f, 0.5f);
            blockerRect.anchorMax = new Vector2(0.5f, 0.5f);
            blockerRect.pivot = new Vector2(0.5f, 0.5f);
            blockerRect.anchoredPosition = Vector2.zero;
            blockerRect.sizeDelta = new Vector2(4000f, 4000f);

            Image blockerImage = blockerObject.GetComponent<Image>();
            blockerImage.color = new Color(0f, 0f, 0f, 0f);
            blockerImage.raycastTarget = true;

            Button blockerButton = blockerObject.GetComponent<Button>();
            blockerButton.transition = Selectable.Transition.None;
            blockerButton.onClick.AddListener(Close);
            blockerObject.SetActive(false);

            ResolutionPreset[] presets = GameSettings.ResolutionPresets;
            float listHeight = presets.Length * OptionHeight + ListPaddingY * 2f;

            GameObject listObject = BoardHudOverlayFactory.CreateBar(
                panelParent,
                "ResolutionDropdownList",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                Vector2.zero,
                Vector2.zero,
                PureWhite);
            listRect = listObject.GetComponent<RectTransform>();
            listRect.pivot = new Vector2(0.5f, 1f);
            listRect.anchoredPosition = new Vector2(x + width * 0.5f, -topY);
            listRect.sizeDelta = new Vector2(width, listHeight);

            Image listImage = listObject.GetComponent<Image>();
            listImage.raycastTarget = true;

            Outline listOutline = listObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            listOutline.effectColor = InkBlack;
            listOutline.effectDistance = new Vector2(2f, -2f);

            Shadow listShadow = listObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            listShadow.effectColor = new Color(0f, 0f, 0f, 0.28f);
            listShadow.effectDistance = new Vector2(4f, -6f);

            optionButtons = new Button[presets.Length];
            optionLabels = new Text[presets.Length];
            for (int index = 0; index < presets.Length; index++)
            {
                int presetIndex = index;
                float optionY = ListPaddingY + index * OptionHeight;
                Button optionButton = CreateStyledButton(
                    listRect,
                    "Option_" + presets[index].Name,
                    presets[index].DisplayLabel,
                    font,
                    14,
                    FontStyle.Bold,
                    ListPaddingX,
                    optionY,
                    width - ListPaddingX * 2f,
                    OptionHeight - 2f,
                    SoftPanelGray,
                    HoverGray,
                    InkBlack,
                    addOutline: false);
                optionButton.onClick.AddListener(() => SelectPreset(presetIndex));
                optionButtons[index] = optionButton;
                optionLabels[index] = optionButton.GetComponentInChildren<Text>(true);
            }

            listObject.SetActive(false);
        }

        private void Update()
        {
            if (!isAnimating || listRect == null)
            {
                return;
            }

            animElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(animElapsed / ExpandDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            listRect.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, eased), 1f);
            if (t >= 1f)
            {
                listRect.localScale = Vector3.one;
                isAnimating = false;
            }
        }

        private void OnDisable()
        {
            CloseImmediate();
        }

        public void Toggle()
        {
            if (isExpanded)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            if (isExpanded || listRect == null)
            {
                return;
            }

            isExpanded = true;
            if (blockerObject != null)
            {
                blockerObject.SetActive(true);
                blockerObject.transform.SetAsLastSibling();
            }

            listRect.gameObject.SetActive(true);
            listRect.SetAsLastSibling();
            listRect.localScale = new Vector3(1f, 0.15f, 1f);
            animElapsed = 0f;
            isAnimating = true;
            Refresh();
        }

        public void Close()
        {
            CloseImmediate();
            Refresh();
        }

        public void CloseImmediate()
        {
            isExpanded = false;
            isAnimating = false;
            if (listRect != null)
            {
                listRect.localScale = Vector3.one;
                listRect.gameObject.SetActive(false);
            }

            if (blockerObject != null)
            {
                blockerObject.SetActive(false);
            }
        }

        public void Refresh()
        {
            GameSettings.EnsureLoaded();
            int currentIndex = GameSettings.ResolutionPresetIndex;
            ResolutionPreset current = GameSettings.CurrentResolutionPreset;

            if (triggerLabel != null)
            {
                string arrow = isExpanded ? "  ▲" : "  ▼";
                triggerLabel.text = string.Concat(current.DisplayLabel, arrow);
            }

            if (optionButtons == null)
            {
                return;
            }

            for (int index = 0; index < optionButtons.Length; index++)
            {
                bool selected = index == currentIndex;
                Button btn = optionButtons[index];
                if (btn != null)
                {
                    Color baseColor = selected ? TacticalYellow : SoftPanelGray;
                    Color hoverColor = selected ? TacticalYellowHover : HoverGray;
                    Image bg = btn.GetComponent<Image>();
                    if (bg != null)
                    {
                        bg.color = baseColor;
                    }

                    ColorBlock colors = btn.colors;
                    colors.normalColor = baseColor;
                    colors.highlightedColor = hoverColor;
                    colors.selectedColor = hoverColor;
                    colors.pressedColor = TacticalYellow;
                    btn.colors = colors;
                }

                if (optionLabels != null && optionLabels[index] != null)
                {
                    optionLabels[index].fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
                    optionLabels[index].text = GameSettings.ResolutionPresets[index].DisplayLabel;
                }
            }
        }

        private void SelectPreset(int presetIndex)
        {
            GameSettings.ResolutionPresetIndex = presetIndex;
            CloseImmediate();
            Refresh();
        }

        internal static Button CreateStyledButton(
            Transform parent,
            string objectName,
            string label,
            Font font,
            int fontSize,
            FontStyle style,
            float x,
            float y,
            float width,
            float height,
            Color bgColor,
            Color hoverColor,
            Color textColor,
            bool addOutline)
        {
            GameObject buttonObject = BoardHudOverlayFactory.CreateBar(
                parent,
                objectName,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(x, -(y + height)),
                new Vector2(x + width, -y),
                bgColor);
            Image image = buttonObject.GetComponent<Image>();
            image.raycastTarget = true;

            if (addOutline)
            {
                Outline outline = buttonObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                outline.effectColor = InkBlack;
                outline.effectDistance = new Vector2(2f, -2f);
            }

            Button button = buttonObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = bgColor;
            colors.highlightedColor = hoverColor;
            colors.selectedColor = hoverColor;
            colors.pressedColor = TacticalYellow;
            colors.fadeDuration = 0.07f;
            button.colors = colors;

            Text text = BoardHudOverlayFactory.CreateText(
                buttonObject.transform,
                "Label",
                label,
                font,
                fontSize,
                style,
                Vector2.zero,
                new Vector2(width, height),
                TextAnchor.MiddleCenter);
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
