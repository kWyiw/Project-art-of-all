using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 右上角敌人信息栏：与左上角 <see cref="TopLeftPlayerCardView"/> 水平镜像。
    /// 战斗触发时从屏幕右侧边缘滑入，退出或战斗结束时向右滑出收起。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TopRightEnemyCardView : MonoBehaviour
    {
        private const float CardWidth = 292f;
        private const float CardHeight = 240f;
        private const float OffscreenX = 330f;
        private const float SlideDuration = 0.30f;

        private const string RedHoodPortraitPath = "Standees/RedHood/red_hood_portrait";
        private const string AstronautPortraitPath = "Standees/AstronautGirl/astronaut_girl_portrait";

        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color RhodesCyan = new Color(0.00f, 0.66f, 0.98f, 1f);
        private static readonly Color CombatCrimson = new Color(0.84f, 0.22f, 0.20f, 1f);
        private static readonly Color PortraitBackdrop = new Color(0.93f, 0.94f, 0.96f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color TrackGray = new Color(0.88f, 0.90f, 0.92f, 1f);

        private static readonly Color CyanBaseColor = new Color(0.18f, 0.56f, 0.62f, 1f);
        private static readonly Color YellowBaseColor = new Color(0.92f, 0.74f, 0.14f, 1f);
        private static readonly Color PurpleBaseColor = new Color(0.56f, 0.34f, 0.82f, 1f);
        private static readonly Color GreenBaseColor = new Color(0.22f, 0.70f, 0.40f, 1f);

        private RectTransform rootRect;
        private Image portraitImage;
        private Text portraitLabel;
        private Image rightStripImage;
        private Text headerTagText;
        private Text statusTagText;
        private Text seatBadgeText;
        private Text footerTagText;
        private Text lvTagText;
        private Text levelValueText;
        private Image currencyDotImage;
        private Text currencyTagText;
        private Text currencyValueText;
        private Image progressDotImage;
        private Text progressTagText;
        private Text progressValueText;
        private RectTransform progressFillRect;
        private Image progressFillImage;
        private Sprite redHoodPortrait;
        private Sprite astronautGirlPortrait;

        private bool isShowing;
        private float slideT;

        public static TopRightEnemyCardView Create(RectTransform parent, Font font)
        {
            Font baseFont = font != null ? font : BoardHudOverlayFactory.CreateFont();
            Sprite redHood = Resources.Load<Sprite>(RedHoodPortraitPath);
            Sprite astro = Resources.Load<Sprite>(AstronautPortraitPath);

            GameObject rootObj = new GameObject("TopRightEnemyCard", typeof(RectTransform));
            RectTransform root = rootObj.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(1f, 1f);
            root.anchorMax = new Vector2(1f, 1f);
            root.pivot = new Vector2(1f, 1f);
            root.anchoredPosition = new Vector2(OffscreenX, 0f);
            root.sizeDelta = new Vector2(CardWidth, CardHeight);

            const float leftSlant = 44f;
            const float bottomRightLift = 14f;
            const float headerHeight = 36f;

            // 0. 左下底部镜像斜切阴影
            TrapezoidGraphic shadowOuter = CreateMirroredTrapezoid(
                root, "DropShadowOuter", new Color(0f, 0f, 0f, 0.22f), leftSlant, bottomRightLift,
                new Vector2(-16f, -24f), new Vector2(-8f, -6f));
            shadowOuter.raycastTarget = false;

            TrapezoidGraphic shadowInner = CreateMirroredTrapezoid(
                root, "DropShadow", new Color(0f, 0f, 0f, 0.42f), leftSlant, bottomRightLift,
                new Vector2(-10f, -14f), new Vector2(-4f, -4f));
            shadowInner.raycastTarget = false;

            // 1. 外部 2px 锐黑描边
            TrapezoidGraphic borderTrap = CreateMirroredTrapezoid(
                root, "AccentBorder", InkBlack, leftSlant, bottomRightLift,
                new Vector2(-2.5f, -2f), new Vector2(2f, 2f));
            borderTrap.raycastTarget = false;

            // 2. 纯白主体底板
            TrapezoidGraphic bodyTrap = CreateMirroredTrapezoid(
                root, "Body", PureWhite, leftSlant, bottomRightLift,
                Vector2.zero, Vector2.zero);
            bodyTrap.raycastTarget = true;

            // 3. 顶部黑色战术信息栏（镜像：状态标签在左，主标签在右）
            GameObject headerBar = CreateRectBar(root, "HeaderBar", InkBlack, 0f, 0f, CardWidth, headerHeight);
            headerBar.GetComponent<Image>().raycastTarget = true;
            Font timesFont = DynamicFontGuard.GetSerifFont();
            Font numFont = timesFont != null ? timesFont : baseFont;

            Text statusDot = CreateSharpLabel(
                headerBar.transform, "StatusTag", "TARGET",
                baseFont, 11, FontStyle.Bold, CombatCrimson, TextAnchor.MiddleLeft);
            SetBox(statusDot.rectTransform, 22f, 0f, 82f, headerHeight);

            Text headerTag = CreateSharpLabel(
                headerBar.transform, "HeaderTag", "OPPONENT",
                numFont, 18, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(headerTag.rectTransform, 98f, 0f, 180f, headerHeight);

            // 4. 右侧角色底座色竖条装饰（镜像自左侧竖条）
            GameObject rightStripObj = CreateRectBar(
                root, "RightAccentStrip", YellowBaseColor, CardWidth - 6f, -headerHeight, 6f, 190f);
            Image rightStripImg = rightStripObj.GetComponent<Image>();

            // 5. 镜像干员头像框（右侧 x = 160..274）
            GameObject frameObj = new GameObject("PortraitFrame", typeof(RectTransform), typeof(Image), typeof(ProjectArtOfAll.UI.PixelOutline));
            RectTransform frameRect = frameObj.GetComponent<RectTransform>();
            frameRect.SetParent(root, false);
            SetBox(frameRect, 160f, -50f, 114f, 114f);
            Image frameImg = frameObj.GetComponent<Image>();
            frameImg.color = PortraitBackdrop;
            frameImg.raycastTarget = false;
            Outline frameOutline = frameObj.GetComponent<Outline>();
            frameOutline.effectColor = InkBlack;
            frameOutline.effectDistance = new Vector2(2f, -2f);

            GameObject portraitObj = new GameObject("PortraitImage", typeof(RectTransform), typeof(Image));
            portraitObj.transform.SetParent(frameObj.transform, false);
            Image portraitImg = portraitObj.GetComponent<Image>();
            portraitImg.sprite = astro;
            portraitImg.preserveAspect = true;
            portraitImg.color = Color.white;
            portraitImg.raycastTarget = false;
            portraitImg.enabled = astro != null;
            Stretch(portraitImg.rectTransform);

            Text chText = CreateLabel(frameObj.transform, "ChLabel", "?", baseFont, 28, FontStyle.Bold, InkBlack, TextAnchor.MiddleCenter);
            Stretch(chText.rectTransform);
            chText.gameObject.SetActive(false);

            // 头像左下角黑色角标（镜像自右下角角标）
            GameObject badgeObj = CreateRectBar(frameObj.transform, "SeatBadge", InkBlack, 0f, -92f, 36f, 22f);
            Text badgeText = CreateLabel(badgeObj.transform, "Text", "P2", baseFont, 12, FontStyle.Bold, TacticalYellow, TextAnchor.MiddleCenter);
            Stretch(badgeText.rectTransform);

            // 6. 左侧镜像信息区（x = 30..144，数值右对齐贴近头像框，避开左下斜切）
            // 6a. 等级行：[03] [LV]
            Text lvVal = CreateOutlinedLabel(root, "LevelValue", "01", numFont, 30, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(lvVal.rectTransform, 26f, -48f, 78f, 34f);

            GameObject lvTagBg = CreateRectBar(root, "LvTag", InkBlack, 110f, -54f, 34f, 22f);
            Text lvTagTxt = CreateLabel(lvTagBg.transform, "Text", "LV", baseFont, 12, FontStyle.Bold, PureWhite, TextAnchor.MiddleCenter);
            Stretch(lvTagTxt.rectTransform);

            // 分割线
            CreateRectBar(root, "Divider1", DividerGray, 30f, -88f, 114f, 1.5f);

            // 6b. 货币/碎片行（G）或野怪 HP：[55] [G] [■]
            Text cVal = CreateOutlinedLabel(root, "CurrencyValue", "0", numFont, 22, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(cVal.rectTransform, 20f, -94f, 74f, 26f);
            Text cTag = CreateOutlinedLabel(root, "CurrencyTag", "G", numFont, 18, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(cTag.rectTransform, 96f, -94f, 36f, 26f);
            GameObject cDotObj = CreateRectBar(root, "CurrencyDot", TacticalYellow, 136f, -103f, 8f, 8f);

            // 6c. 胜场进度行（P）+ 镜像从右向左填充进度条：[0/1] [P] [■]
            Text pVal = CreateOutlinedLabel(root, "ProgressValue", "0/1", numFont, 22, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            pVal.horizontalOverflow = HorizontalWrapMode.Overflow;
            SetBox(pVal.rectTransform, 32f, -127f, 76f, 26f);
            Text pTag = CreateOutlinedLabel(root, "ProgressTag", "P", numFont, 20, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(pTag.rectTransform, 110f, -127f, 22f, 26f);
            GameObject pDotObj = CreateRectBar(root, "ProgressDot", RhodesCyan, 136f, -136f, 8f, 8f);

            GameObject trackObj = CreateRectBar(root, "ProgressTrack", TrackGray, 38f, -160f, 106f, 6f);
            GameObject fillObj = new GameObject("ProgressFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(trackObj.transform, false);
            Image fillImg = fillObj.GetComponent<Image>();
            fillImg.color = RhodesCyan;
            fillImg.raycastTarget = false;
            RectTransform fillRect = fillImg.rectTransform;
            fillRect.anchorMin = new Vector2(1f, 0f);
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            // 7. 右下角编号标签（镜像自左下角编号标签）
            Text footerTag = CreateOutlinedLabel(root, "FooterTag", "IEx-A//Astro", baseFont, 15, FontStyle.Bold, PureWhite, TextAnchor.MiddleRight);
            SetBox(footerTag.rectTransform, 114f, -174f, 160f, 24f);

            TopRightEnemyCardView view = rootObj.AddComponent<TopRightEnemyCardView>();
            view.rootRect = root;
            view.portraitImage = portraitImg;
            view.portraitLabel = chText;
            view.rightStripImage = rightStripImg;
            view.headerTagText = headerTag;
            view.statusTagText = statusDot;
            view.seatBadgeText = badgeText;
            view.footerTagText = footerTag;
            view.lvTagText = lvTagTxt;
            view.levelValueText = lvVal;
            view.currencyDotImage = cDotObj.GetComponent<Image>();
            view.currencyTagText = cTag;
            view.currencyValueText = cVal;
            view.progressDotImage = pDotObj.GetComponent<Image>();
            view.progressTagText = pTag;
            view.progressValueText = pVal;
            view.progressFillRect = fillRect;
            view.progressFillImage = fillImg;
            view.redHoodPortrait = redHood;
            view.astronautGirlPortrait = astro;

            rootObj.SetActive(false);
            return view;
        }

        public void ShowPlayer(MatchPlayerState player)
        {
            if (player == null)
            {
                return;
            }

            ApplyPlayerTheme(player.Id);

            if (headerTagText != null)
            {
                headerTagText.text = "OPPONENT";
            }

            if (statusTagText != null)
            {
                statusTagText.text = "PVP";
                statusTagText.color = TacticalYellow;
            }

            if (lvTagText != null)
            {
                lvTagText.text = "LV";
            }

            if (levelValueText != null)
            {
                levelValueText.text = player.Level.ToString("D2");
            }

            if (currencyTagText != null)
            {
                currencyTagText.text = "G";
            }

            if (currencyValueText != null)
            {
                currencyValueText.text = player.Shards.ToString();
            }

            if (currencyDotImage != null)
            {
                currencyDotImage.color = TacticalYellow;
            }

            int wins = player.Wins;
            int target = player.Level >= 6
                ? NormaRules.GetThreshold(5, NormaType.Wins)
                : Mathf.Max(1, NormaRules.GetThreshold(player.Level, NormaType.Wins));

            if (progressTagText != null)
            {
                progressTagText.text = "P";
            }

            if (progressValueText != null)
            {
                progressValueText.text = string.Concat(wins.ToString(), "/", target.ToString());
            }

            if (progressDotImage != null)
            {
                progressDotImage.color = RhodesCyan;
            }

            if (progressFillImage != null)
            {
                progressFillImage.color = RhodesCyan;
            }

            SetProgressRatio(player.Level >= 6 ? 1f : Mathf.Clamp01((float)wins / target));
            SlideIn();
        }

        public void ShowMonster(
            string displayName,
            int level,
            int maxHealth,
            bool isBoss,
            bool isUnknownHealth = false)
        {
            if (rightStripImage != null)
            {
                rightStripImage.color = CombatCrimson;
            }

            if (headerTagText != null)
            {
                headerTagText.text = isUnknownHealth
                    ? "ANOMALY"
                    : (isBoss ? "BOSS" : "HOSTILE");
            }

            if (statusTagText != null)
            {
                statusTagText.text = isUnknownHealth
                    ? "???"
                    : (isBoss ? "ALERT" : "WILD");
                statusTagText.color = CombatCrimson;
            }

            if (seatBadgeText != null)
            {
                seatBadgeText.text = isUnknownHealth
                    ? "???"
                    : (isBoss ? "BOSS" : "WILD");
            }

            if (footerTagText != null)
            {
                footerTagText.text = isUnknownHealth
                    ? "???"
                    : (string.IsNullOrEmpty(displayName)
                        ? "IEx-E//Wild"
                        : displayName);
            }

            SetPortrait(null, placeholderLabel: string.Empty);

            if (lvTagText != null)
            {
                lvTagText.text = "LV";
            }

            if (levelValueText != null)
            {
                levelValueText.text = isUnknownHealth
                    ? "??"
                    : Mathf.Max(1, level).ToString("D2");
            }

            if (currencyTagText != null)
            {
                currencyTagText.text = "HP";
            }

            if (currencyValueText != null)
            {
                currencyValueText.text = isUnknownHealth
                    ? "???"
                    : Mathf.Max(0, maxHealth).ToString();
            }

            if (currencyDotImage != null)
            {
                currencyDotImage.color = CombatCrimson;
            }

            if (progressTagText != null)
            {
                progressTagText.text = string.Empty;
            }

            if (progressValueText != null)
            {
                progressValueText.text = isUnknownHealth
                    ? "???"
                    : (isBoss ? "首领" : "野怪");
            }

            if (progressDotImage != null)
            {
                progressDotImage.color = CombatCrimson;
            }

            if (progressFillImage != null)
            {
                progressFillImage.color = CombatCrimson;
            }

            SetProgressRatio(1f);
            SlideIn();
        }

        public void SlideOut()
        {
            isShowing = false;
        }

        public void HideImmediate()
        {
            isShowing = false;
            slideT = 0f;
            if (rootRect != null)
            {
                rootRect.anchoredPosition = new Vector2(OffscreenX, 0f);
            }

            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void SlideIn()
        {
            if (!gameObject.activeSelf)
            {
                slideT = 0f;
                if (rootRect != null)
                {
                    rootRect.anchoredPosition = new Vector2(OffscreenX, 0f);
                }

                gameObject.SetActive(true);
            }

            isShowing = true;
        }

        private void Update()
        {
            if (!Application.isPlaying || rootRect == null)
            {
                return;
            }

            float target = isShowing ? 1f : 0f;
            if (Mathf.Approximately(slideT, target))
            {
                if (!isShowing && gameObject.activeSelf)
                {
                    gameObject.SetActive(false);
                }

                return;
            }

            float step = Time.deltaTime / SlideDuration;
            slideT = isShowing
                ? Mathf.Min(1f, slideT + step)
                : Mathf.Max(0f, slideT - step);

            float eased = EaseOutCubic(slideT);
            rootRect.anchoredPosition = new Vector2(Mathf.Lerp(OffscreenX, 0f, eased), 0f);

            if (!isShowing && slideT <= 0f)
            {
                gameObject.SetActive(false);
            }
        }

        private void ApplyPlayerTheme(int playerId)
        {
            Color stripColor;
            Sprite targetPortrait;
            string seatLabel;
            string footerLabel;

            switch (playerId)
            {
                case 1:
                    stripColor = YellowBaseColor;
                    targetPortrait = astronautGirlPortrait != null ? astronautGirlPortrait : redHoodPortrait;
                    seatLabel = "P2";
                    footerLabel = "IEx-A//Astro";
                    break;
                case 2:
                    stripColor = PurpleBaseColor;
                    targetPortrait = astronautGirlPortrait != null ? astronautGirlPortrait : redHoodPortrait;
                    seatLabel = "P3";
                    footerLabel = "IEx-A//Astro";
                    break;
                case 3:
                    stripColor = GreenBaseColor;
                    targetPortrait = astronautGirlPortrait != null ? astronautGirlPortrait : redHoodPortrait;
                    seatLabel = "P4";
                    footerLabel = "IEx-A//Astro";
                    break;
                default:
                    stripColor = CyanBaseColor;
                    targetPortrait = redHoodPortrait;
                    seatLabel = "P1";
                    footerLabel = "IEx-A//Red";
                    break;
            }

            if (rightStripImage != null)
            {
                rightStripImage.color = stripColor;
            }

            if (seatBadgeText != null)
            {
                seatBadgeText.text = seatLabel;
            }

            if (footerTagText != null)
            {
                footerTagText.text = footerLabel;
            }

            SetPortrait(targetPortrait, "Ch");
        }

        private void SetPortrait(Sprite sprite, string placeholderLabel)
        {
            if (portraitImage != null)
            {
                portraitImage.sprite = sprite;
                portraitImage.enabled = sprite != null;
            }

            if (portraitLabel != null)
            {
                bool showPlaceholder = sprite == null && !string.IsNullOrEmpty(placeholderLabel);
                portraitLabel.text = placeholderLabel ?? string.Empty;
                portraitLabel.gameObject.SetActive(showPlaceholder);
            }
        }

        private void SetProgressRatio(float ratio)
        {
            if (progressFillRect != null)
            {
                progressFillRect.anchorMin = new Vector2(1f - Mathf.Clamp01(ratio), 0f);
                progressFillRect.anchorMax = Vector2.one;
            }
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static TrapezoidGraphic CreateMirroredTrapezoid(
            Transform parent,
            string name,
            Color color,
            float leftSlant,
            float bottomRightLift,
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
            trap.RightSlant = leftSlant;
            trap.BottomLeftLift = bottomRightLift;
            trap.MirrorHorizontal = true;
            return trap;
        }

        private static GameObject CreateRectBar(
            Transform parent,
            string name,
            Color color,
            float x,
            float y,
            float w,
            float h)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            SetBox(img.rectTransform, x, y, w, h);
            return go;
        }

        private static Text CreateOutlinedLabel(
            Transform parent,
            string name,
            string text,
            Font font,
            int size,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            const int oversample = 1;
            Text label = CreateLabel(parent, name, text, font, size * oversample, style, color, alignment);
            label.rectTransform.localScale = Vector3.one / oversample;
            StartMenuTextEffect fx = label.gameObject.AddComponent<StartMenuTextEffect>();
            fx.Configure(
                color,
                color,
                new Color(0.10f, 0.10f, 0.10f, 1f),
                1.9f * oversample,
                new Color(0f, 0f, 0f, 0.48f),
                new Vector2(-3f * oversample, -3.5f * oversample),
                1.5f * oversample);
            fx.SetSmoothOutline(true);
            return label;
        }

        private static Text CreateSharpLabel(
            Transform parent,
            string name,
            string text,
            Font font,
            int size,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            const int oversample = 1;
            Text label = CreateLabel(parent, name, text, font, size * oversample, style, color, alignment);
            label.rectTransform.localScale = Vector3.one / oversample;
            return label;
        }

        private static Text CreateLabel(
            Transform parent,
            string name,
            string text,
            Font font,
            int size,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text label = go.GetComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = style;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        private static void SetBox(RectTransform rect, float x, float y, float w, float h)
        {
            float scale = rect.localScale.x > 0f ? 1f / rect.localScale.x : 1f;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w * scale, h * scale);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
