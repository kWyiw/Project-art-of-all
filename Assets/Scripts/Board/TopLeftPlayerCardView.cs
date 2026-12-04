using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 左上角明日方舟风格斜切干员信息卡：
    /// 纯白底 + 2px 锐黑描边 + 战术黄/蓝点缀 + 干员头像框 + LV/G/P 数值与进度条。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TopLeftPlayerCardView : MonoBehaviour
    {
        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color RhodesCyan = new Color(0.00f, 0.66f, 0.98f, 1f);
        private static readonly Color PortraitBackdrop = new Color(0.93f, 0.94f, 0.96f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color MutedGray = new Color(0.45f, 0.49f, 0.54f, 1f);
        private static readonly Color TrackGray = new Color(0.88f, 0.90f, 0.92f, 1f);

        private static readonly Color CyanBaseColor = new Color(0.18f, 0.56f, 0.62f, 1f);
        private static readonly Color YellowBaseColor = new Color(0.92f, 0.74f, 0.14f, 1f);
        private static readonly Color PurpleBaseColor = new Color(0.56f, 0.34f, 0.82f, 1f);
        private static readonly Color GreenBaseColor = new Color(0.22f, 0.70f, 0.40f, 1f);

        [SerializeField] private Image portraitImage;
        [SerializeField] private Text portraitLabel;
        [SerializeField] private Image leftStripImage;
        [SerializeField] private Text seatBadgeText;
        [SerializeField] private Text footerTagText;
        [SerializeField] private Sprite redHoodPortrait;
        [SerializeField] private Sprite astronautGirlPortrait;
        [SerializeField] private int cardRevision;
        [SerializeField] private Text levelValueText;
        [SerializeField] private Text currencyValueText;
        [SerializeField] private Text progressValueText;
        [SerializeField] private RectTransform progressFillRect;

        public bool HasPortraitSprite =>
            portraitImage != null && portraitImage.sprite != null && astronautGirlPortrait != null;

        public int CardRevision => cardRevision;

        public static TopLeftPlayerCardView Create(
            RectTransform parent,
            Font font,
            Sprite redHoodSprite = null,
            Sprite astronautGirlSprite = null)
        {
            GameObject rootObj = new GameObject("TopLeftPlayerCard", typeof(RectTransform));
            RectTransform root = rootObj.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = new Vector2(0f, 0f);
            root.sizeDelta = new Vector2(292f, 240f);

            const float rightSlant = 44f;
            const float bottomLift = 14f;
            const float headerHeight = 36f;

            // 0. 加重右下底部阴影（双层柔和斜切阴影）
            TrapezoidGraphic shadowOuter = CreateTrapezoid(
                root, "DropShadowOuter", new Color(0f, 0f, 0f, 0.22f), rightSlant, bottomLift,
                new Vector2(8f, -24f), new Vector2(16f, -6f));
            shadowOuter.raycastTarget = false;

            TrapezoidGraphic shadowInner = CreateTrapezoid(
                root, "DropShadow", new Color(0f, 0f, 0f, 0.42f), rightSlant, bottomLift,
                new Vector2(4f, -14f), new Vector2(10f, -4f));
            shadowInner.raycastTarget = false;

            // 1. 外部 2px 锐黑描边
            TrapezoidGraphic borderTrap = CreateTrapezoid(
                root, "AccentBorder", InkBlack, rightSlant, bottomLift,
                new Vector2(-2f, -2f), new Vector2(2.5f, 2f));
            borderTrap.raycastTarget = false;

            // 2. 纯白主体底板（开启射线阻挡，防止穿透点击下方 3D 物体）
            TrapezoidGraphic bodyTrap = CreateTrapezoid(
                root, "Body", PureWhite, rightSlant, bottomLift,
                Vector2.zero, Vector2.zero);
            bodyTrap.raycastTarget = true;

            // 3. 顶部加宽 1.5 倍的黑色战术信息栏（36px）
            GameObject headerBar = CreateRectBar(root, "HeaderBar", InkBlack, 0f, 0f, 292f, headerHeight);
            headerBar.GetComponent<Image>().raycastTarget = true;
            Font timesFont = Font.CreateDynamicFontFromOSFont("Times New Roman", 54);
            Text headerTag = CreateSharpLabel(
                headerBar.transform, "HeaderTag", "OPERATOR",
                timesFont != null ? timesFont : font, 18, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(headerTag.rectTransform, 14f, 0f, 180f, headerHeight);

            Text statusDot = CreateSharpLabel(
                headerBar.transform, "StatusTag", "ACTIVE",
                font, 11, FontStyle.Bold, TacticalYellow, TextAnchor.MiddleRight);
            SetBox(statusDot.rectTransform, 188f, 0f, 82f, headerHeight);

            // 4. 左侧角色底座色竖条装饰（默认 1P 青色）
            GameObject leftStripObj = CreateRectBar(root, "LeftYellowStrip", CyanBaseColor, 0f, -headerHeight, 6f, 190f);
            Image leftStripImg = leftStripObj.GetComponent<Image>();

            // 5. 干员头像框（2px 黑边 + 浅灰战术底 + 头像）
            GameObject frameObj = new GameObject("PortraitFrame", typeof(RectTransform), typeof(Image), typeof(Outline));
            RectTransform frameRect = frameObj.GetComponent<RectTransform>();
            frameRect.SetParent(root, false);
            SetBox(frameRect, 18f, -50f, 114f, 114f);
            Image frameImg = frameObj.GetComponent<Image>();
            frameImg.color = PortraitBackdrop;
            frameImg.raycastTarget = false;
            Outline frameOutline = frameObj.GetComponent<Outline>();
            frameOutline.effectColor = InkBlack;
            frameOutline.effectDistance = new Vector2(2f, -2f);

            GameObject portraitObj = new GameObject("PortraitImage", typeof(RectTransform), typeof(Image));
            portraitObj.transform.SetParent(frameObj.transform, false);
            Image portraitImg = portraitObj.GetComponent<Image>();
            portraitImg.sprite = redHoodSprite;
            portraitImg.preserveAspect = true;
            portraitImg.color = Color.white;
            portraitImg.raycastTarget = false;
            portraitImg.enabled = redHoodSprite != null;
            Stretch(portraitImg.rectTransform);

            Text chText = CreateLabel(frameObj.transform, "ChLabel", "Ch", font, 24, FontStyle.Bold, InkBlack, TextAnchor.MiddleCenter);
            Stretch(chText.rectTransform);
            chText.gameObject.SetActive(redHoodSprite == null);

            // 头像右下角黑色角标（P1）
            GameObject badgeObj = CreateRectBar(frameObj.transform, "SeatBadge", InkBlack, 82f, -92f, 32f, 22f);
            Text badgeText = CreateLabel(badgeObj.transform, "Text", "P1", font, 12, FontStyle.Bold, TacticalYellow, TextAnchor.MiddleCenter);
            Stretch(badgeText.rectTransform);

            // 6. 右侧信息区（右移至 x = 148）
            // 6a. 等级行：黑底白字 LV 标签 + 大号数字
            GameObject lvTagBg = CreateRectBar(root, "LvTag", InkBlack, 148f, -54f, 34f, 22f);
            Text lvTagText = CreateLabel(lvTagBg.transform, "Text", "LV", font, 12, FontStyle.Bold, PureWhite, TextAnchor.MiddleCenter);
            Stretch(lvTagText.rectTransform);

            Text lvVal = CreateOutlinedLabel(root, "LevelValue", "03", timesFont != null ? timesFont : font, 30, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(lvVal.rectTransform, 188f, -48f, 84f, 34f);

            // 分割线
            CreateRectBar(root, "Divider1", DividerGray, 148f, -88f, 114f, 1.5f);

            // 6b. 货币/碎片行（G）
            CreateRectBar(root, "CurrencyDot", TacticalYellow, 148f, -103f, 8f, 8f);
            Text cTag = CreateOutlinedLabel(root, "CurrencyTag", "G", timesFont != null ? timesFont : font, 20, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(cTag.rectTransform, 162f, -94f, 24f, 26f);
            Text cVal = CreateOutlinedLabel(root, "CurrencyValue", "55", timesFont != null ? timesFont : font, 22, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(cVal.rectTransform, 188f, -94f, 84f, 26f);

            // 6c. 胜场进度行（P）+ 明日方舟蓝进度条
            CreateRectBar(root, "ProgressDot", RhodesCyan, 148f, -136f, 8f, 8f);
            Text pTag = CreateOutlinedLabel(root, "ProgressTag", "P", timesFont != null ? timesFont : font, 20, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(pTag.rectTransform, 162f, -127f, 24f, 26f);
            Text pVal = CreateOutlinedLabel(root, "ProgressValue", "0/1", timesFont != null ? timesFont : font, 22, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            pVal.horizontalOverflow = HorizontalWrapMode.Overflow;
            SetBox(pVal.rectTransform, 188f, -127f, 84f, 26f);

            // 进度条底槽 + 蓝色填充
            GameObject trackObj = CreateRectBar(root, "ProgressTrack", TrackGray, 148f, -160f, 106f, 6f);
            GameObject fillObj = new GameObject("ProgressFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(trackObj.transform, false);
            Image fillImg = fillObj.GetComponent<Image>();
            fillImg.color = RhodesCyan;
            fillImg.raycastTarget = false;
            RectTransform fillRect = fillImg.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            // 7. 左下角编号标签（放大字号）
            Text footerTag = CreateOutlinedLabel(root, "FooterTag", "IEx-A//Red", font, 15, FontStyle.Bold, PureWhite, TextAnchor.MiddleLeft);
            SetBox(footerTag.rectTransform, 18f, -174f, 160f, 24f);

            TopLeftPlayerCardView view = rootObj.AddComponent<TopLeftPlayerCardView>();
            view.portraitImage = portraitImg;
            view.portraitLabel = chText;
            view.leftStripImage = leftStripImg;
            view.seatBadgeText = badgeText;
            view.footerTagText = footerTag;
            view.redHoodPortrait = redHoodSprite;
            view.astronautGirlPortrait = astronautGirlSprite;
            view.cardRevision = 7;
            view.levelValueText = lvVal;
            view.currencyValueText = cVal;
            view.progressValueText = pVal;
            view.progressFillRect = fillRect;
            return view;
        }

        public void Refresh(MatchPlayerState player)
        {
            if (player == null)
            {
                return;
            }

            ApplyCharacterTheme(player.Id);

            if (levelValueText != null)
            {
                levelValueText.text = player.Level.ToString("D2");
            }

            if (currencyValueText != null)
            {
                currencyValueText.text = player.Shards.ToString();
            }

            int wins = player.Wins;
            int target = player.Level >= 6
                ? NormaRules.GetThreshold(5, NormaType.Wins)
                : Mathf.Max(1, NormaRules.GetThreshold(player.Level, NormaType.Wins));

            if (progressValueText != null)
            {
                progressValueText.horizontalOverflow = HorizontalWrapMode.Overflow;
                progressValueText.text = string.Concat(
                    wins.ToString(),
                    "/",
                    target.ToString());
            }

            SetProgressRatio(player.Level >= 6
                ? 1f
                : Mathf.Clamp01((float)wins / target));
        }

        private void ApplyCharacterTheme(int playerId)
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

            if (leftStripImage != null)
            {
                leftStripImage.color = stripColor;
            }

            if (seatBadgeText != null)
            {
                seatBadgeText.text = seatLabel;
            }

            if (footerTagText != null)
            {
                footerTagText.text = footerLabel;
            }

            if (targetPortrait != null)
            {
                SetPortrait(targetPortrait);
            }
        }

        public void SetPortrait(Sprite sprite)
        {
            if (portraitImage != null)
            {
                portraitImage.sprite = sprite;
                portraitImage.enabled = sprite != null;
            }

            if (portraitLabel != null)
            {
                portraitLabel.gameObject.SetActive(sprite == null);
            }
        }

        private void SetProgressRatio(float ratio)
        {
            if (progressFillRect != null)
            {
                progressFillRect.anchorMax = new Vector2(ratio, 1f);
            }
        }

        private static TrapezoidGraphic CreateTrapezoid(
            Transform parent,
            string name,
            Color color,
            float rightSlant,
            float bottomLeftLift,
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
            trap.RightSlant = rightSlant;
            trap.BottomLeftLift = bottomLeftLift;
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
            const int oversample = 3;
            Text label = CreateLabel(parent, name, text, font, size * oversample, style, color, alignment);
            label.rectTransform.localScale = Vector3.one / oversample;
            StartMenuTextEffect fx = label.gameObject.AddComponent<StartMenuTextEffect>();
            fx.Configure(
                color,
                color,
                new Color(0.10f, 0.10f, 0.10f, 1f),
                1.9f * oversample,
                new Color(0f, 0f, 0f, 0.48f),
                new Vector2(3f * oversample, -3.5f * oversample),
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
            const int oversample = 3;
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
