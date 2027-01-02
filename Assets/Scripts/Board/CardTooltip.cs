using System.Collections.Generic;
using System.Text;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 点击卡牌的详情面板（与地块介绍统一的明快白底墨黑框样式，淡入出现）。
    /// 版式对齐卡牌本体：色块标记 + 中文名 + 尺寸角标 + 卡牌简介/属性 + 细分隔线 +
    /// 逐条效果（前面一枚色条）+ 关键词释义，关键词按白底高对比度上色。
    /// 高度按内容自适应，靠近屏幕边缘时自动翻向内侧。
    /// </summary>
    public sealed class CardTooltipView : MonoBehaviour
    {
        // 卡牌介绍整体缩放：字体、行高、内边距、面板宽高、阴影都乘这个系数。
        private const float UiScale = 1.25f;
        private const float PanelWidth = 390f * UiScale;
        private const float PaddingX = 14f * UiScale;
        private const float PaddingTop = 12f * UiScale;
        private const float PaddingBottom = 12f * UiScale;
        private const float TitleHeight = 24f * UiScale;
        private const float SwatchSize = 10f * UiScale;
        private const float SwatchGap = 8f * UiScale;
        private const float BadgeWidth = 56f * UiScale;
        private const float EdgeMargin = 12f * UiScale;
        private const float CursorOffsetX = 16f * UiScale;
        private const float CursorOffsetY = 16f * UiScale;
        private const float MinPanelHeight = 92f * UiScale;
        private const float FadeInDuration = 0.20f;
        private const float FadeOutDuration = 0.12f;
        private const float EnterRiseOffsetY = 14f * UiScale;
        private const float EnterStartScale = 0.96f;
        private const float AnchorCardGapY = 40f * UiScale;

        private static int FontSize(int size)
        {
            return Mathf.RoundToInt(size * UiScale);
        }

        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color IntroColor = new Color(0.45f, 0.48f, 0.54f, 1f);
        private static readonly Color MetaColor = new Color(0.32f, 0.35f, 0.42f, 1f);
        private static readonly Color BodyColor = new Color(0.24f, 0.27f, 0.32f, 1f);
        private static readonly Color NoteColor = new Color(0.42f, 0.45f, 0.50f, 1f);
        private static readonly Color DividerColor = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color DropShadowColor = new Color(0f, 0f, 0f, 0.35f);

        [SerializeField] private RectTransform root;
        [SerializeField] private Font font;
        [SerializeField] private CanvasGroup canvasGroup;
        private readonly List<GameObject> generated = new List<GameObject>();
        private float cursorY;
        private float contentWidth;
        private float fadeTimer;
        private bool isFadingIn;
        private bool isFadingOut;
        private Vector2 settledAnchoredPos;
        private int shownAtFrame = -1;
        private GameObject anchorObject;
        private bool hasAnchorObject;

        public static CardTooltipView Create(RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject(
                "CardTooltip",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow),
                typeof(CanvasGroup));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(PanelWidth, MinPanelHeight);

            CardTooltipView view = rootObject.AddComponent<CardTooltipView>();
            view.root = rect;
            view.font = font;
            view.EnsureStyle();
            rootObject.SetActive(false);
            return view;
        }

        private void Awake()
        {
            EnsureStyle();
        }

        private void EnsureStyle()
        {
            if (root == null)
            {
                root = GetComponent<RectTransform>();
            }

            if (root != null)
            {
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.zero;
                root.pivot = Vector2.zero;
            }

            Image background = GetComponent<Image>();
            if (background != null)
            {
                background.color = Color.white;
                background.raycastTarget = true;
            }

            Outline frame = GetComponent<Outline>();
            if (frame == null)
            {
                frame = gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }

            frame.effectColor = InkBlack;
            frame.effectDistance = new Vector2(2f * UiScale, -2f * UiScale);

            Shadow dropShadow = GetComponent<Shadow>();
            if (dropShadow == null)
            {
                dropShadow = gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }

            dropShadow.effectColor = DropShadowColor;
            dropShadow.effectDistance = new Vector2(5f * UiScale, -6f * UiScale);

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            canvasGroup.blocksRaycasts = gameObject.activeSelf && !isFadingOut;
            canvasGroup.interactable = false;
        }

        public void Show(
            CardDefinition card,
            Vector2 screenPosition,
            RectTransform canvas,
            Camera screenCamera = null,
            int? currentValue = null,
            GameObject anchor = null,
            int? ownedTotalValue = null,
            CardText.CardModifierContext? modifiers = null,
            RectTransform anchorRect = null)
        {
            if (card == null || canvas == null)
            {
                return;
            }

            EnsureStyle();
            anchorObject = anchor;
            hasAnchorObject = anchor != null;
            shownAtFrame = Time.frameCount;
            isFadingOut = false;

            if (transform.parent != canvas)
            {
                transform.SetParent(canvas, false);
            }

            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            ClearGenerated();

            contentWidth = PanelWidth - PaddingX * 2f;
            cursorY = PaddingTop;
            CardText.CardModifierContext context = modifiers ??
                CardText.CardModifierContext.ForDefinition(card);

            Color tierColor = CardArtLibrary.ResolveFrameColor(card, CardRowRenderer.FrameColor(card.SlotSize));
            Color accentColor = card.HasTag(CardTag.LegendaryWeapon)
                ? BodyColor
                : Color.Lerp(tierColor, InkBlack, 0.28f);

            AddSwatch(tierColor);
            string titleText = string.IsNullOrEmpty(card.DisplayName)
                ? string.Empty
                : card.DisplayName.Replace("\r", string.Empty).Replace("\n", string.Empty);
            AddText("Title", titleText, FontSize(17), InkBlack, FontStyle.Bold, 2f * UiScale,
                contentWidth - SwatchSize - SwatchGap - BadgeWidth,
                SwatchSize + SwatchGap, TextAnchor.MiddleLeft, 24f * UiScale);
            AddBadge(card.SlotSize.ToString() + "c", accentColor);

            string intro = CardPresentationRuntime.Catalog != null
                ? CardPresentationRuntime.Catalog.ResolveIntro(card)
                : CardDesignText.Intro(card);
            if (!string.IsNullOrEmpty(intro))
            {
                AddText("Intro", intro, FontSize(11), IntroColor, FontStyle.Normal, 3f * UiScale,
                    contentWidth, 0f, TextAnchor.UpperLeft, 15f * UiScale);
            }

            string meta = string.Concat(
                CardText.Meta(card),
                " · 价值 ",
                (currentValue ?? card.Value).ToString());
            AddText("Meta", meta, FontSize(12), MetaColor, FontStyle.Normal, 6f * UiScale,
                contentWidth, 0f, TextAnchor.UpperLeft, 16f * UiScale);

            List<string> bodyRows = new List<string>();
            IReadOnlyList<string> designLines = CardDesignText.Lines(card);
            if (designLines.Count > 0)
            {
                // 设计稿原文逐行照抄：不缩写、不改口径（斜杠前的数值是基础版、斜杠后是升级版）；
                // 当前生效的骰值修正由 CardText.FormatDynamicLine 追加在骰子表达式后面。
                foreach (string line in designLines)
                {
                    if (!string.IsNullOrEmpty(line))
                    {
                        bodyRows.Add(CardText.FormatDynamicLine(card, line, ownedTotalValue, context));
                    }
                }
            }
            else
            {
                // 事件专属牌等没有设计稿原文的牌：按效果数据拼出正文（仅被动/光环行附带生效条件）。
                if (card.ActiveEffects != null)
                {
                    foreach (CardEffect effect in card.ActiveEffects)
                    {
                        string text = CardText.Effect(effect);
                        if (!string.IsNullOrEmpty(text))
                        {
                            bodyRows.Add(CardText.AppendDiceModifiers(
                                string.Concat("主动 · ", text), context));
                        }
                    }
                }

                if (card.Auras != null)
                {
                    foreach (AuraDefinition aura in card.Auras)
                    {
                        bodyRows.Add(CardText.AppendDiceModifiers(
                            string.Concat("光环 · ", CardText.Aura(aura)), context));
                    }
                }

                if (card.Passives != null)
                {
                    foreach (PassiveDefinition passive in card.Passives)
                    {
                        if (passive.Trigger == PassiveTrigger.CardSold)
                        {
                            continue;
                        }

                        bodyRows.Add(CardText.AppendDiceModifiers(
                            string.Concat("被动 · ", CardText.Passive(passive)), context));
                    }
                }

                bodyRows.Add(CardText.AppendDiceModifiers(CardText.BoardNote(card), context));
            }

            bodyRows.RemoveAll(string.IsNullOrEmpty);

            AddDivider(2f * UiScale);
            if (bodyRows.Count > 0)
            {
                foreach (string row in bodyRows)
                {
                    string colored = CardTooltipText.Colorize(row);
                    bool skipFallbackActive =
                        designLines.Count == 0 &&
                        row.StartsWith("主动 · ", System.StringComparison.Ordinal);
                    string hint = skipFallbackActive
                        ? string.Empty
                        : CardText.ActivationSuffix(card, row, bold: true);
                    AddBulletRow(string.Concat(colored, hint), accentColor);
                }
            }
            else
            {
                AddText("Plain", "这张牌没有触发效果。", FontSize(13), BodyColor, FontStyle.Normal, 0f,
                    contentWidth, 0f, TextAnchor.UpperLeft, 18f * UiScale);
            }

            // 设计稿正文里已经用括号解释过的词条不再重复解释。
            List<string> glossary = new List<string>();
            foreach (string line in CardTooltipText.Glossary(card))
            {
                if (!ExplainedInBody(bodyRows, line))
                {
                    glossary.Add(line);
                }
            }

            if (glossary.Count > 4)
            {
                // 规格书 UI-6.2.1：词条解释最多 4 条（设计稿的括注不再进正文，词条区负责解释）。
                glossary = glossary.GetRange(0, 4);
            }

            if (glossary.Count > 0)
            {
                AddDivider(6f * UiScale);
                foreach (string line in glossary)
                {
                    AddText("Note", CardTooltipText.Colorize(line), FontSize(11), NoteColor, FontStyle.Normal, 3f * UiScale,
                        contentWidth, 0f, TextAnchor.UpperLeft, 15f * UiScale);
                }
            }

            float height = Mathf.Max(cursorY + PaddingBottom, MinPanelHeight);
            root.sizeDelta = new Vector2(PanelWidth, height);
            if (anchorRect != null)
            {
                PlaceAboveAnchor(anchorRect, canvas, height);
            }
            else
            {
                PlaceAt(screenPosition, canvas, height, screenCamera);
            }

            settledAnchoredPos = root.anchoredPosition;
            fadeTimer = 0f;
            isFadingIn = true;
            isFadingOut = false;
            if (Application.isPlaying)
            {
                root.anchoredPosition = settledAnchoredPos - new Vector2(0f, EnterRiseOffsetY);
                root.localScale = Vector3.one * EnterStartScale;
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 0f;
                    canvasGroup.blocksRaycasts = true;
                }
            }
            else
            {
                root.localScale = Vector3.one;
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 1f;
                    canvasGroup.blocksRaycasts = true;
                }

                isFadingIn = false;
            }
        }

        public void Hide()
        {
            isFadingIn = false;
            isFadingOut = false;
            fadeTimer = 0f;
            anchorObject = null;
            hasAnchorObject = false;
            if (root != null)
            {
                root.localScale = Vector3.one;
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
            }

            gameObject.SetActive(false);
        }

        public void HideAnimated()
        {
            if (!gameObject.activeSelf || !Application.isPlaying || canvasGroup == null)
            {
                Hide();
                return;
            }

            isFadingIn = false;
            isFadingOut = true;
            fadeTimer = 0f;
            anchorObject = null;
            hasAnchorObject = false;
            canvasGroup.blocksRaycasts = false;
        }

        private void Update()
        {
            if (canvasGroup == null)
            {
                return;
            }

            if (isFadingIn)
            {
                fadeTimer += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(fadeTimer / FadeInDuration);
                float inv = 1f - progress;
                float eased = 1f - inv * inv * inv;
                canvasGroup.alpha = eased;
                if (root != null)
                {
                    root.anchoredPosition = Vector2.Lerp(
                        settledAnchoredPos - new Vector2(0f, EnterRiseOffsetY),
                        settledAnchoredPos,
                        eased);
                    float s = Mathf.Lerp(EnterStartScale, 1f, eased);
                    root.localScale = new Vector3(s, s, 1f);
                }

                if (progress >= 1f)
                {
                    canvasGroup.alpha = 1f;
                    if (root != null)
                    {
                        root.anchoredPosition = settledAnchoredPos;
                        root.localScale = Vector3.one;
                    }

                    isFadingIn = false;
                }

                return;
            }

            if (isFadingOut)
            {
                fadeTimer += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(fadeTimer / FadeOutDuration);
                float eased = progress * progress;
                canvasGroup.alpha = Mathf.Lerp(1f, 0f, eased);
                if (root != null)
                {
                    root.anchoredPosition = Vector2.Lerp(
                        settledAnchoredPos,
                        settledAnchoredPos - new Vector2(0f, EnterRiseOffsetY * 0.55f),
                        eased);
                    float s = Mathf.Lerp(1f, EnterStartScale, eased);
                    root.localScale = new Vector3(s, s, 1f);
                }

                if (progress >= 1f)
                {
                    Hide();
                }
            }
        }

        private void LateUpdate()
        {
            if (!gameObject.activeSelf || isFadingOut)
            {
                return;
            }

            if (hasAnchorObject && (anchorObject == null || !anchorObject.activeInHierarchy))
            {
                CardTooltipHost.Hide();
                return;
            }

            if (Time.frameCount > shownAtFrame &&
                (Input.GetMouseButtonUp(0) ||
                 Input.GetMouseButtonUp(1) ||
                 Input.GetKeyDown(KeyCode.Escape)))
            {
                CardTooltipHost.HideAnimated();
            }
        }

        /// <summary>面板已经弹出、指针还在同一张牌上挪动时，只挪位置不重建内容。</summary>
        public void Follow(Vector2 screenPosition, RectTransform canvas, Camera screenCamera = null)
        {
            if (!gameObject.activeSelf)
            {
                return;
            }

            if (canvas != null && transform.parent != canvas)
            {
                transform.SetParent(canvas, false);
            }

            // 商店/结算这类浮层会在显示时提到最前；tooltip 跟着指针时要重新压回它们上面。
            if (transform.parent != null
                && transform.GetSiblingIndex() != transform.parent.childCount - 1)
            {
                transform.SetAsLastSibling();
            }

            PlaceAt(screenPosition, canvas, root.sizeDelta.y, screenCamera);
        }

        public bool IsShown => gameObject.activeSelf && !isFadingOut;

        private void OnDisable()
        {
            ClearGenerated();
        }

        private void OnDestroy()
        {
            CardTooltipHost.Release(this);
        }

        private void PlaceAboveAnchor(
            RectTransform anchorRect,
            RectTransform canvas,
            float height)
        {
            Vector3[] corners = new Vector3[4];
            anchorRect.GetWorldCorners(corners);
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < 4; i++)
            {
                Vector3 local = canvas.InverseTransformPoint(corners[i]);
                Vector2 pt = new Vector2(local.x, local.y) - canvas.rect.min;
                if (pt.x < minX) minX = pt.x;
                if (pt.x > maxX) maxX = pt.x;
                if (pt.y < minY) minY = pt.y;
                if (pt.y > maxY) maxY = pt.y;
            }

            Vector2 canvasSize = canvas.rect.size;
            float centerX = (minX + maxX) * 0.5f;
            float targetX = centerX - PanelWidth * 0.5f;
            // 优先落在浮起卡牌正上方，留出卡牌浮起与 3D 飘动的空间
            float targetY = maxY + AnchorCardGapY;
            if (targetY + height > canvasSize.y - EdgeMargin)
            {
                // 若顶部空间不足则翻到侧方避免压住卡面
                float rightX = maxX + CursorOffsetX;
                float leftX = minX - PanelWidth - CursorOffsetX;
                targetX = rightX + PanelWidth <= canvasSize.x - EdgeMargin ? rightX : leftX;
                targetY = Mathf.Clamp(
                    (minY + maxY - height) * 0.5f,
                    EdgeMargin,
                    Mathf.Max(EdgeMargin, canvasSize.y - height - EdgeMargin));
            }

            root.anchoredPosition = new Vector2(
                Mathf.Clamp(targetX, EdgeMargin, Mathf.Max(EdgeMargin, canvasSize.x - PanelWidth - EdgeMargin)),
                Mathf.Clamp(targetY, EdgeMargin, Mathf.Max(EdgeMargin, canvasSize.y - height - EdgeMargin)));
        }

        private void PlaceAt(
            Vector2 screenPosition,
            RectTransform canvas,
            float height,
            Camera screenCamera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvas, screenPosition, screenCamera, out Vector2 local))
            {
                return;
            }

            // 本地坐标是相对 canvas 轴心的，先换算成左下角原点的坐标系再夹取。
            Vector2 canvasSize = canvas.rect.size;
            Vector2 point = local - canvas.rect.min;

            float targetX = point.x + CursorOffsetX;
            if (targetX + PanelWidth > canvasSize.x - EdgeMargin)
            {
                targetX = point.x - PanelWidth - CursorOffsetX;
            }

            float targetY = point.y + CursorOffsetY;
            if (targetY + height > canvasSize.y - EdgeMargin)
            {
                targetY = point.y - height - CursorOffsetY;
            }

            root.anchoredPosition = new Vector2(
                Mathf.Clamp(targetX, EdgeMargin, Mathf.Max(EdgeMargin, canvasSize.x - PanelWidth - EdgeMargin)),
                Mathf.Clamp(targetY, EdgeMargin, Mathf.Max(EdgeMargin, canvasSize.y - height - EdgeMargin)));
        }

        private void AddSwatch(Color swatchColor)
        {
            GameObject swatch = BoardHudOverlayFactory.CreateBar(
                transform,
                "CardSwatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(PaddingX, -(PaddingTop + (TitleHeight - SwatchSize) * 0.5f + SwatchSize)),
                new Vector2(PaddingX + SwatchSize, -(PaddingTop + (TitleHeight - SwatchSize) * 0.5f)),
                swatchColor);
            if (swatchColor.r > 0.9f && swatchColor.g > 0.9f && swatchColor.b > 0.9f)
            {
                Outline swatchOutline = swatch.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                swatchOutline.effectColor = InkBlack;
                swatchOutline.effectDistance = new Vector2(1f * UiScale, -1f * UiScale);
            }

            generated.Add(swatch);
        }

        private void AddBadge(string content, Color badgeColor)
        {
            Text badge = BoardHudOverlayFactory.CreateText(
                transform,
                "Badge",
                content,
                font,
                FontSize(14),
                FontStyle.Bold,
                new Vector2(-PaddingX, -PaddingTop),
                new Vector2(BadgeWidth, TitleHeight),
                TextAnchor.MiddleRight);
            badge.rectTransform.anchorMin = new Vector2(1f, 1f);
            badge.rectTransform.anchorMax = new Vector2(1f, 1f);
            badge.rectTransform.pivot = new Vector2(1f, 1f);
            badge.rectTransform.anchoredPosition = new Vector2(-PaddingX, -PaddingTop);
            badge.color = badgeColor;
            badge.raycastTarget = false;
            generated.Add(badge.gameObject);
        }

        private void AddBulletRow(string content, Color barColor)
        {
            if (string.IsNullOrEmpty(content))
            {
                return;
            }

            float top = cursorY;
            Text text = AddText("Row", content, FontSize(13), BodyColor, FontStyle.Normal, 5f * UiScale,
                contentWidth - 11f * UiScale, 11f * UiScale, TextAnchor.UpperLeft, 18f * UiScale);
            if (text == null)
            {
                return;
            }

            float barTop = top + 3f * UiScale;
            float barBottom = Mathf.Max(barTop + 12f * UiScale, cursorY - 7f * UiScale);
            generated.Add(BoardHudOverlayFactory.CreateBar(
                transform,
                "Bullet",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(PaddingX, -barBottom),
                new Vector2(PaddingX + 3f * UiScale, -barTop),
                barColor));
        }

        /// <summary>正文里已经用括号解释过这个关键词时，末尾的词条表不再重复。</summary>
        private static bool ExplainedInBody(List<string> bodyRows, string glossaryLine)
        {
            int colon = glossaryLine.IndexOf('：');
            string keyword = colon > 0 ? glossaryLine.Substring(0, colon) : glossaryLine;
            if (keyword.Length == 0)
            {
                return false;
            }

            foreach (string row in bodyRows)
            {
                int paren = row.IndexOf('（');
                if (paren >= 0 && row.IndexOf(keyword, paren) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private Text AddText(
            string name,
            string content,
            int size,
            Color color,
            FontStyle style,
            float gap,
            float width,
            float indent,
            TextAnchor alignment,
            float minLineHeight)
        {
            if (string.IsNullOrEmpty(content))
            {
                return null;
            }

            float textWidth = Mathf.Max(60f * UiScale, width);
            Text text = BoardHudOverlayFactory.CreateText(
                transform,
                name,
                content,
                font,
                size,
                style,
                new Vector2(PaddingX + indent, -cursorY),
                new Vector2(textWidth, minLineHeight),
                alignment);
            text.supportRichText = true;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.18f;

            float height = Mathf.Max(minLineHeight, text.preferredHeight);
            text.rectTransform.sizeDelta = new Vector2(textWidth, height);
            text.rectTransform.anchoredPosition = new Vector2(PaddingX + indent, -cursorY);
            generated.Add(text.gameObject);

            cursorY += height + gap;
            return text;
        }

        private void AddDivider(float topGap)
        {
            cursorY += topGap;
            generated.Add(BoardHudOverlayFactory.CreateBar(
                transform,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(PaddingX, -(cursorY + 1f * UiScale)),
                new Vector2(PaddingX + contentWidth, -cursorY),
                DividerColor));
            cursorY += 9f * UiScale;
        }

        private void ClearGenerated()
        {
            for (int index = 0; index < generated.Count; index++)
            {
                if (generated[index] != null)
                {
                    Destroy(generated[index]);
                }
            }

            generated.Clear();
        }
    }

    /// <summary>
    /// 工具提示的文案层：英文名、关键词上色、关键词释义。全部从 <see cref="CardDefinition"/> 推导，
    /// 卡牌数据加一张不需要改这里。
    /// </summary>
    internal static class CardTooltipText
    {
        /// <summary>把关键字包上颜色与粗体；配色与匹配顺序都在内核 <see cref="CardKeywords"/> 里。</summary>
        public static string Colorize(string text)
        {
            string colored = CardKeywords.Colorize(text);
            if (string.IsNullOrEmpty(colored))
            {
                return string.Empty;
            }

            // CardKeywords 面向深色底板配色，白底介绍卡需替换为高对比度深色字色。
            return colored
                .Replace(CardKeywords.DamageColor, "#C93B2B")
                .Replace(CardKeywords.ShieldColor, "#A86C00")
                .Replace(CardKeywords.PoisonColor, "#2B7A30")
                .Replace(CardKeywords.BurnColor, "#C65314")
                .Replace(CardKeywords.HealColor, "#1E7D45")
                .Replace(CardKeywords.RegenerationColor, "#157F58")
                .Replace(CardKeywords.CooldownColor, "#156E96")
                .Replace(CardKeywords.SlowColor, "#2E5BB0")
                .Replace(CardKeywords.MultiplyColor, "#783EA3")
                .Replace(CardKeywords.DiceColor, "#147568")
                .Replace(CardKeywords.MutedColor, "#5B606A")
                .Replace(CardKeywords.MascotColor, "#A66A00")
                .Replace(CardKeywords.DiseaseColor, "#4F7723");
        }

        public static List<string> Glossary(CardDefinition card)
        {
            return new List<string>(CardText.Glossary(card));
        }
    }

    /// <summary>每块画布上只留一个工具提示实例：点击卡牌淡入弹出，再点或点别处收起。</summary>
    public static class CardTooltipHost
    {
        private static CardTooltipView view;
        private static RectTransform hostedCanvas;
        private static CardDefinition visibleCard;
        private static int? visibleValue;
        private static int? visibleOwnedTotalValue;
        private static CardText.CardModifierContext? visibleModifiers;
        private static GameObject visibleAnchor;
        private static bool sceneHookInstalled;

        public static event System.Action Hidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode()
        {
            sceneHookInstalled = false;
            Clear();
        }

        public static void Register(CardTooltipView bakedView)
        {
            EnsureSceneHook();
            view = bakedView;
            // 记的是根画布，不是 view 的直接父节点：所有调用点都传 CanvasRect(...) 的根画布，
            // 两边口径必须一致，否则会被下面那条"换了画布就重建"的逻辑误判成换了画布。
            hostedCanvas = bakedView != null
                ? CanvasRect(bakedView.transform)
                : null;
            visibleCard = null;
            visibleValue = null;
            visibleOwnedTotalValue = null;
            visibleModifiers = null;
            visibleAnchor = null;
        }

        /// <summary>
        /// 场景卸载时 Unity 会销毁组合 UI，但静态字段仍能暂时留住已销毁的托管包装。
        /// 由实例 OnDestroy 主动回传，避免重复加载棋盘后保留上一场的工具提示和字体引用。
        /// </summary>
        public static void Release(CardTooltipView source)
        {
            if (ReferenceEquals(view, source) || view == source)
            {
                Clear();
            }
        }

        public static bool IsShownAny => view != null && view.IsShown;

        public static bool IsAnchor(GameObject anchor)
        {
            return anchor != null &&
                view != null &&
                view.IsShown &&
                ReferenceEquals(visibleAnchor, anchor);
        }

        /// <summary>点击卡牌切换详情显示：同一张牌再次点击收起，否则淡入显示。</summary>
        public static void Toggle(
            RectTransform canvas,
            Font font,
            CardDefinition card,
            Vector2 screenPosition,
            Camera screenCamera = null,
            int? currentValue = null,
            GameObject anchor = null,
            int? ownedTotalValue = null,
            CardText.CardModifierContext? modifiers = null,
            RectTransform anchorRect = null)
        {
            if (canvas == null || card == null)
            {
                return;
            }

            if (view != null &&
                view.IsShown &&
                hostedCanvas == canvas &&
                visibleCard == card &&
                visibleValue == currentValue &&
                visibleOwnedTotalValue == ownedTotalValue &&
                visibleModifiers.Equals(modifiers) &&
                (anchor == null || ReferenceEquals(visibleAnchor, anchor)))
            {
                HideAnimated();
                return;
            }

            Show(
                canvas,
                font,
                card,
                screenPosition,
                screenCamera,
                currentValue,
                anchor,
                ownedTotalValue,
                modifiers,
                anchorRect);
        }

        public static void Show(
            RectTransform canvas,
            Font font,
            CardDefinition card,
            Vector2 screenPosition,
            Camera screenCamera = null,
            int? currentValue = null,
            GameObject anchor = null,
            int? ownedTotalValue = null,
            CardText.CardModifierContext? modifiers = null,
            RectTransform anchorRect = null)
        {
            if (canvas == null || card == null)
            {
                return;
            }

            EnsureSceneHook();
            if (view != null && hostedCanvas != canvas)
            {
                Object.Destroy(view.gameObject);
                view = null;
                visibleCard = null;
                visibleValue = null;
                visibleOwnedTotalValue = null;
                visibleModifiers = null;
                visibleAnchor = null;
            }

            if (view == null)
            {
                view = canvas.GetComponentInChildren<CardTooltipView>(true);
                hostedCanvas = canvas;
                if (view == null)
                {
                    // 场景里没烤进 tooltip（或刚被上面那条逻辑销毁了）：就地建一个。
                    view = CardTooltipView.Create(canvas, font);
                    hostedCanvas = canvas;
                }
            }

            visibleCard = card;
            visibleValue = currentValue;
            visibleOwnedTotalValue = ownedTotalValue;
            visibleModifiers = modifiers;
            visibleAnchor = anchor;
            view.Show(
                card,
                screenPosition,
                canvas,
                screenCamera,
                currentValue,
                anchor,
                ownedTotalValue,
                modifiers,
                anchorRect);
        }

        public static void Hide()
        {
            bool wasVisible = visibleCard != null || (view != null && view.IsShown);
            visibleCard = null;
            visibleValue = null;
            visibleOwnedTotalValue = null;
            visibleModifiers = null;
            visibleAnchor = null;

            if (view != null)
            {
                view.Hide();
            }

            CardHoverLift.ReleaseAll();
            if (wasVisible)
            {
                Hidden?.Invoke();
            }
        }

        public static void HideAnimated()
        {
            bool wasVisible = visibleCard != null || (view != null && view.IsShown);
            visibleCard = null;
            visibleValue = null;
            visibleOwnedTotalValue = null;
            visibleModifiers = null;
            visibleAnchor = null;

            if (view != null)
            {
                view.HideAnimated();
            }

            CardHoverLift.ReleaseAll();
            if (wasVisible)
            {
                Hidden?.Invoke();
            }
        }

        private static void EnsureSceneHook()
        {
            if (sceneHookInstalled)
            {
                return;
            }

            sceneHookInstalled = true;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            Clear();
        }

        private static void Clear()
        {
            view = null;
            hostedCanvas = null;
            visibleCard = null;
            visibleValue = null;
            visibleOwnedTotalValue = null;
            visibleModifiers = null;
            visibleAnchor = null;
            Hidden = null;
            CardHoverLift.ReleaseAll();
        }

        /// <summary>把任意层级里的控件换算到它所在画布的根 RectTransform，tooltip 一律挂在这上面。</summary>
        public static RectTransform CanvasRect(Transform from)
        {
            if (from == null)
            {
                return null;
            }

            Canvas canvas = from.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                Canvas root = canvas.rootCanvas;
                return (RectTransform)(root != null ? root.transform : canvas.transform);
            }

            return from as RectTransform;
        }
    }

    /// <summary>
    /// 悬停时把牌面放大一点：支点在左上角，这里补上位移让底边钉在原处、只往上升，
    /// 于是卡片不会掉出栏位下沿，也不会被屏幕裁掉。
    /// </summary>
    public static class CardHoverLift
    {
        private const float HoverScale = 1.16f;

        private static readonly List<Lifted> Active = new List<Lifted>();

        public static void Apply(RectTransform rect)
        {
            if (rect == null || Find(rect) != null)
            {
                return;
            }

            // 滚动区里套着 RectMask2D，放大会被裁掉一半，那里只出详情、不放大。
            if (rect.GetComponentInParent<RectMask2D>() != null)
            {
                return;
            }

            Lifted state = new Lifted
            {
                Rect = rect,
                Scale = rect.localScale,
                Position = rect.anchoredPosition,
                SiblingIndex = rect.GetSiblingIndex(),
                Parent = rect.parent,
                ParentSiblingIndex = rect.parent != null ? rect.parent.GetSiblingIndex() : 0
            };

            float width = rect.rect.width;
            float height = rect.rect.height;
            bool anchoredTopLeft = rect.pivot.x <= 0.01f && rect.pivot.y >= 0.99f;

            rect.localScale = new Vector3(
                state.Scale.x * HoverScale,
                state.Scale.y * HoverScale,
                state.Scale.z);

            if (anchoredTopLeft)
            {
                rect.anchoredPosition = state.Position + new Vector2(
                    -(HoverScale - 1f) * width * 0.5f,
                    (HoverScale - 1f) * height);
            }

            // 抬起来的那张要压住同排邻居，连它所在的那一行一起提到最前，别被上/下一排盖住。
            if (state.Parent != null)
            {
                state.Parent.SetAsLastSibling();
            }

            rect.SetAsLastSibling();
            Active.Add(state);
        }

        public static void Release(RectTransform rect)
        {
            Lifted state = Find(rect);
            if (state != null)
            {
                Restore(state);
            }
        }

        public static void ReleaseAll()
        {
            for (int index = Active.Count - 1; index >= 0; index--)
            {
                Restore(Active[index]);
            }
        }

        private static void Restore(Lifted state)
        {
            Active.Remove(state);

            if (state.Rect == null)
            {
                return;
            }

            state.Rect.localScale = state.Scale;
            state.Rect.anchoredPosition = state.Position;

            if (state.Parent != null)
            {
                state.Parent.SetSiblingIndex(state.ParentSiblingIndex);
            }

            state.Rect.SetSiblingIndex(state.SiblingIndex);
        }

        private static Lifted Find(RectTransform rect)
        {
            for (int index = 0; index < Active.Count; index++)
            {
                if (Active[index].Rect == rect)
                {
                    return Active[index];
                }
            }

            return null;
        }

        private sealed class Lifted
        {
            public RectTransform Rect;
            public Vector3 Scale;
            public Vector2 Position;
            public int SiblingIndex;
            public Transform Parent;
            public int ParentSiblingIndex;
        }
    }

    /// <summary>给任意卡牌挂上「悬停微抬 + 点击淡入看详情」：商店、奖励、图鉴、战斗回放都用它。</summary>
    public class CardHoverTarget : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerClickHandler
    {
        private CardDefinition card;
        private int? ownedTotalValue;
        private CardText.CardModifierContext? modifiers;
        [SerializeField] private RectTransform canvas;
        [SerializeField] private Font font;
        [SerializeField] private bool liftCard = true;
        private bool hovering;

        public void Bind(
            CardDefinition definition,
            RectTransform tooltipCanvas,
            Font tooltipFont,
            bool lift = true,
            int? cardOwnedTotalValue = null,
            CardText.CardModifierContext? modifierContext = null)
        {
            card = definition;
            ownedTotalValue = cardOwnedTotalValue;
            modifiers = modifierContext;
            canvas = tooltipCanvas;
            font = tooltipFont;
            liftCard = lift;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (card == null)
            {
                return;
            }

            hovering = true;
            if (liftCard)
            {
                CardHoverLift.Apply(transform as RectTransform);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovering = false;
            CardHoverLift.Release(transform as RectTransform);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (card == null || eventData == null || eventData.dragging)
            {
                return;
            }

            bool hasButton = GetComponent<Button>() != null;
            PointerEventData.InputButton expectedButton = hasButton
                ? PointerEventData.InputButton.Right
                : PointerEventData.InputButton.Left;
            if (eventData.button != expectedButton)
            {
                return;
            }

            CardTooltipHost.Toggle(
                canvas,
                font,
                card,
                eventData.position,
                eventData.pressEventCamera,
                null,
                gameObject,
                ownedTotalValue,
                modifiers);
        }

        private void OnDisable()
        {
            if (hovering)
            {
                hovering = false;
                CardHoverLift.Release(transform as RectTransform);
            }

            if (CardTooltipHost.IsAnchor(gameObject))
            {
                CardTooltipHost.Hide();
            }
        }
    }
}
