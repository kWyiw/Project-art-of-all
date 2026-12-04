using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.AVG
{
    public readonly struct AvgLogEntry
    {
        public AvgLogEntry(string speaker, Color speakerColor, string dialogue)
        {
            Speaker = speaker ?? string.Empty;
            SpeakerColor = speakerColor;
            Dialogue = dialogue ?? string.Empty;
        }

        public string Speaker { get; }
        public Color SpeakerColor { get; }
        public string Dialogue { get; }
    }

    /// <summary>
    /// 文本 Log 弹窗：使用 ScrollRect + RectMask2D Viewport + VerticalLayoutGroup/ContentSizeFitter Content。
    /// 视觉与 Map2 战术信息面板保持一致（纯白底 + 锐黑描边 + 左侧角色色条）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvgStoryLogView : MonoBehaviour
    {
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private GameObject emptyHint;
        [SerializeField] private UnityEngine.UI.Button closeButton;
        [SerializeField] private UnityEngine.UI.Button backdropCloseButton;

        private readonly List<GameObject> spawnedRows = new List<GameObject>();
        private Font uiFont;
        private System.Action onClosed;

        public UnityEngine.UI.Button CloseButton => closeButton;
        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public void Bind(
            GameObject overlay,
            ScrollRect scroll,
            RectTransform content,
            GameObject emptyObject,
            UnityEngine.UI.Button close,
            UnityEngine.UI.Button backdropClose,
            Font font,
            System.Action closeCallback)
        {
            overlayRoot = overlay;
            scrollRect = scroll;
            contentRoot = content;
            emptyHint = emptyObject;
            closeButton = close;
            backdropCloseButton = backdropClose;
            uiFont = font;
            onClosed = closeCallback;

            WireButtons();
            if (overlayRoot != null)
            {
                overlayRoot.SetActive(false);
            }
        }

        public void InitializeRuntime(Font font, System.Action closeCallback)
        {
            uiFont = font;
            onClosed = closeCallback;
            WireButtons();
            ApplyMap2WhiteStyle();
        }

        public void ApplyMap2WhiteStyle()
        {
            if (overlayRoot == null)
            {
                return;
            }

            UnityEngine.UI.Image scrim = overlayRoot.GetComponent<UnityEngine.UI.Image>();
            if (scrim != null)
            {
                scrim.color = AvgUiTheme.LogScrim;
            }

            Transform panel = overlayRoot.transform.Find("LogPanel");
            if (panel != null)
            {
                AvgUiTheme.ApplyWhiteCardStyle(panel.gameObject, AvgUiTheme.PureWhite, raycastTarget: true);
                AvgUiTheme.DestroyChildIfPresent(panel, "TopAccent");
                AvgUiTheme.DestroyChildIfPresent(panel, "HeaderBar");

                Transform titleTransform = panel.Find("Title");
                if (titleTransform != null &&
                    titleTransform.GetComponent<UnityEngine.UI.Text>() is UnityEngine.UI.Text titleText)
                {
                    titleText.color = AvgUiTheme.InkBlack;
                }

                Transform subtitleTransform = panel.Find("Subtitle");
                if (subtitleTransform != null &&
                    subtitleTransform.GetComponent<UnityEngine.UI.Text>() is UnityEngine.UI.Text subtitleText)
                {
                    subtitleText.color = AvgUiTheme.BodyInk;
                }

                Transform scrollTransform = panel.Find("LogScrollView");
                Transform handleTransform = scrollTransform != null
                    ? scrollTransform.Find("Scrollbar/SlidingArea/Handle")
                    : null;
                if (handleTransform != null &&
                    handleTransform.GetComponent<UnityEngine.UI.Image>() is UnityEngine.UI.Image handleImg)
                {
                    handleImg.color = AvgUiTheme.InkBlack;
                }

                Transform trackTransform = scrollTransform != null
                    ? scrollTransform.Find("Scrollbar")
                    : null;
                if (trackTransform != null &&
                    trackTransform.GetComponent<UnityEngine.UI.Image>() is UnityEngine.UI.Image trackImg)
                {
                    trackImg.color = AvgUiTheme.TrackGray;
                }
            }

            if (closeButton != null)
            {
                AvgUiTheme.ApplyWhiteCardStyle(closeButton.gameObject, AvgUiTheme.PureWhite, raycastTarget: true);
                AvgUiTheme.DestroyChildIfPresent(closeButton.transform, "TopAccent");
                UnityEngine.UI.Text closeLabel = closeButton.GetComponentInChildren<UnityEngine.UI.Text>(true);
                if (closeLabel != null)
                {
                    closeLabel.color = AvgUiTheme.InkBlack;
                }
            }
        }

        private void WireButtons()
        {
            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(Hide);
            }

            if (backdropCloseButton != null)
            {
                backdropCloseButton.onClick.RemoveAllListeners();
                backdropCloseButton.onClick.AddListener(Hide);
            }
        }

        public void Show(IReadOnlyList<AvgLogEntry> entries)
        {
            if (overlayRoot == null)
            {
                return;
            }

            RebuildRows(entries);
            overlayRoot.SetActive(true);
            overlayRoot.transform.SetAsLastSibling();

            Canvas.ForceUpdateCanvases();
            if (contentRoot != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
            }

            if (scrollRect != null)
            {
                scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        public void Hide()
        {
            if (overlayRoot == null || !overlayRoot.activeSelf)
            {
                return;
            }

            overlayRoot.SetActive(false);
            onClosed?.Invoke();
        }

        private void RebuildRows(IReadOnlyList<AvgLogEntry> entries)
        {
            ClearRows();
            if (contentRoot == null)
            {
                return;
            }

            bool hasEntries = entries != null && entries.Count > 0;
            if (emptyHint != null)
            {
                emptyHint.SetActive(!hasEntries);
            }

            if (!hasEntries)
            {
                return;
            }

            if (uiFont == null)
            {
                uiFont = AvgUiTheme.GetFont();
            }

            for (int index = 0; index < entries.Count; index++)
            {
                GameObject row = CreateRow(entries[index], index);
                spawnedRows.Add(row);
            }
        }

        private void ClearRows()
        {
            for (int index = 0; index < spawnedRows.Count; index++)
            {
                if (spawnedRows[index] != null)
                {
                    DestroyRowObject(spawnedRows[index]);
                }
            }

            spawnedRows.Clear();

            if (contentRoot == null)
            {
                return;
            }

            for (int index = contentRoot.childCount - 1; index >= 0; index--)
            {
                Transform child = contentRoot.GetChild(index);
                if (emptyHint != null && child.gameObject == emptyHint)
                {
                    continue;
                }

                DestroyRowObject(child.gameObject);
            }
        }

        private static void DestroyRowObject(GameObject target)
        {
            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }

        private GameObject CreateRow(AvgLogEntry entry, int index)
        {
            GameObject rowObject = new GameObject(
                "LogRow_" + index,
                typeof(RectTransform),
                typeof(UnityEngine.UI.Image),
                typeof(VerticalLayoutGroup));
            RectTransform rowRect = rowObject.GetComponent<RectTransform>();
            rowRect.SetParent(contentRoot, false);

            UnityEngine.UI.Image background = rowObject.GetComponent<UnityEngine.UI.Image>();
            background.color = index % 2 == 0
                ? AvgUiTheme.PureWhite
                : AvgUiTheme.BackdropGray;
            background.raycastTarget = false;

            VerticalLayoutGroup layout = rowObject.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 24, 14, 14);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Color stripColor = !string.IsNullOrEmpty(entry.Speaker) && entry.SpeakerColor.a > 0.05f
                ? entry.SpeakerColor
                : AvgUiTheme.DividerGray;

            GameObject stripObject = new GameObject(
                "AccentStrip",
                typeof(RectTransform),
                typeof(UnityEngine.UI.Image),
                typeof(LayoutElement));
            stripObject.transform.SetParent(rowRect, false);
            RectTransform stripRect = stripObject.GetComponent<RectTransform>();
            stripRect.anchorMin = new Vector2(0f, 0f);
            stripRect.anchorMax = new Vector2(0f, 1f);
            stripRect.pivot = new Vector2(0f, 0.5f);
            stripRect.offsetMin = Vector2.zero;
            stripRect.offsetMax = new Vector2(5f, 0f);
            stripObject.GetComponent<LayoutElement>().ignoreLayout = true;
            UnityEngine.UI.Image stripImage = stripObject.GetComponent<UnityEngine.UI.Image>();
            stripImage.color = stripColor;
            stripImage.raycastTarget = false;

            if (!string.IsNullOrEmpty(entry.Speaker))
            {
                GameObject speakerObject = new GameObject(
                    "Speaker",
                    typeof(RectTransform),
                    typeof(UnityEngine.UI.Text));
                speakerObject.transform.SetParent(rowRect, false);

                UnityEngine.UI.Text speakerText = speakerObject.GetComponent<UnityEngine.UI.Text>();
                speakerText.font = uiFont;
                speakerText.fontSize = 19;
                speakerText.fontStyle = FontStyle.Bold;
                speakerText.color = entry.SpeakerColor.a > 0.05f
                    ? Color.Lerp(entry.SpeakerColor, AvgUiTheme.InkBlack, 0.22f)
                    : AvgUiTheme.InkBlack;
                speakerText.text = entry.Speaker;
                speakerText.alignment = TextAnchor.MiddleLeft;
                speakerText.horizontalOverflow = HorizontalWrapMode.Wrap;
                speakerText.verticalOverflow = VerticalWrapMode.Overflow;
                speakerText.supportRichText = true;
                speakerText.raycastTarget = false;
            }

            GameObject bodyObject = new GameObject(
                "Dialogue",
                typeof(RectTransform),
                typeof(UnityEngine.UI.Text));
            bodyObject.transform.SetParent(rowRect, false);

            UnityEngine.UI.Text bodyText = bodyObject.GetComponent<UnityEngine.UI.Text>();
            bodyText.font = uiFont;
            bodyText.fontSize = 22;
            bodyText.fontStyle = FontStyle.Normal;
            bodyText.color = AvgUiTheme.InkBlack;
            bodyText.text = entry.Dialogue;
            bodyText.lineSpacing = 1.28f;
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.supportRichText = true;
            bodyText.raycastTarget = false;

            return rowObject;
        }
    }

    /// <summary>
    /// AVG 场景视觉色板与字体缓存：与 Map2 棋盘层 HUD（纯白底板 + 2px 锐黑描边 + 战术黄/青点缀）保持一致。
    /// </summary>
    public static class AvgUiTheme
    {
        public static readonly Color StageBackdrop = new Color(0.055f, 0.062f, 0.078f, 1f);
        public static readonly Color PureWhite = Color.white;
        public static readonly Color SoftPlateWhite = new Color(0.98f, 0.98f, 0.97f, 0.97f);
        public static readonly Color BackdropGray = new Color(0.93f, 0.94f, 0.96f, 1f);
        public static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        public static readonly Color TrackGray = new Color(0.88f, 0.90f, 0.92f, 1f);
        public static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        public static readonly Color BodyInk = new Color(0.24f, 0.27f, 0.32f, 1f);
        public static readonly Color MutedGray = new Color(0.45f, 0.49f, 0.54f, 1f);
        public static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        public static readonly Color RhodesCyan = new Color(0.00f, 0.66f, 0.98f, 1f);
        public static readonly Color CyanBaseColor = new Color(0.18f, 0.56f, 0.62f, 1f);
        public static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        public static readonly Color DropShadowColor = new Color(0f, 0f, 0f, 0.35f);
        public static readonly Color LogScrim = new Color(0.04f, 0.05f, 0.07f, 0.72f);

        public static void ApplyWhiteCardStyle(
            GameObject target,
            Color backgroundColor,
            bool raycastTarget)
        {
            if (target == null)
            {
                return;
            }

            UnityEngine.UI.Image bg = target.GetComponent<UnityEngine.UI.Image>();
            if (bg == null)
            {
                bg = target.AddComponent<UnityEngine.UI.Image>();
            }

            bg.color = backgroundColor;
            bg.raycastTarget = raycastTarget;

            Outline outline = target.GetComponent<Outline>();
            if (outline == null)
            {
                outline = target.AddComponent<Outline>();
            }

            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow dropShadow = null;
            Shadow[] shadows = target.GetComponents<Shadow>();
            for (int index = 0; index < shadows.Length; index++)
            {
                if (shadows[index] != null && shadows[index].GetType() == typeof(Shadow))
                {
                    dropShadow = shadows[index];
                    break;
                }
            }

            if (dropShadow == null)
            {
                dropShadow = target.AddComponent<Shadow>();
            }

            dropShadow.effectColor = DropShadowColor;
            dropShadow.effectDistance = new Vector2(5f, -6f);
        }

        /// <summary>
        /// 完全对齐 Map2 右上角按钮（BoardHudController.CreateTopRightCornerButton）的
        /// 72×72 白底叠角外框与浅阴影效果。
        /// </summary>
        public static void ApplyMap2CornerButtonStyle(
            GameObject target,
            Color backgroundColor)
        {
            if (target == null)
            {
                return;
            }

            UnityEngine.UI.Image bg = target.GetComponent<UnityEngine.UI.Image>();
            if (bg == null)
            {
                bg = target.AddComponent<UnityEngine.UI.Image>();
            }

            bg.color = backgroundColor;
            bg.raycastTarget = true;

            Outline outline = target.GetComponent<Outline>();
            if (outline == null)
            {
                outline = target.AddComponent<Outline>();
            }

            outline.effectColor = DropShadowColor;
            outline.effectDistance = new Vector2(5f, -6f);

            Shadow dropShadow = null;
            Shadow[] shadows = target.GetComponents<Shadow>();
            for (int index = 0; index < shadows.Length; index++)
            {
                if (shadows[index] != null && shadows[index].GetType() == typeof(Shadow))
                {
                    dropShadow = shadows[index];
                    break;
                }
            }

            if (dropShadow == null)
            {
                dropShadow = target.AddComponent<Shadow>();
            }

            dropShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
            dropShadow.effectDistance = new Vector2(1f, -1f);
        }

        public static void DestroyChildIfPresent(Transform parent, string childName)
        {
            if (parent == null)
            {
                return;
            }

            Transform child = parent.Find(childName);
            if (child == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(child.gameObject);
            }
            else
            {
                Object.DestroyImmediate(child.gameObject);
            }
        }

        private static Font cachedFont;
        private static Font cachedTitleFont;

        public static Font GetFont()
        {
            if (cachedFont != null)
            {
                return cachedFont;
            }

            cachedFont = Font.CreateDynamicFontFromOSFont(
                new[]
                {
                    "Microsoft YaHei UI",
                    "Microsoft YaHei",
                    "PingFang SC",
                    "Noto Sans CJK SC",
                    "Arial"
                },
                24);

            if (cachedFont == null)
            {
                cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            if (cachedFont != null)
            {
                cachedFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }

            return cachedFont;
        }

        public static Font GetHeaderFont()
        {
            if (cachedTitleFont != null)
            {
                return cachedTitleFont;
            }

            cachedTitleFont = Font.CreateDynamicFontFromOSFont(
                new[]
                {
                    "Times New Roman",
                    "Times",
                    "Liberation Serif",
                    "Arial"
                },
                32);

            if (cachedTitleFont == null)
            {
                cachedTitleFont = GetFont();
            }

            if (cachedTitleFont != null)
            {
                cachedTitleFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }

            return cachedTitleFont;
        }
    }
}
