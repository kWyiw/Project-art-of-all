using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 倒计时结束后在手牌区上方（我方）或下方（敌方）展开的战斗血条条带：
    /// 左侧为生命/护盾进度条，右侧显示「血量 / 血上限」，并支持伤害/治疗/护盾跳字。
    /// </summary>
    public sealed class CombatHealthBarStrip : MonoBehaviour
    {
        public const float StripHeight = 42f;
        private const float BarLeft = 18f;
        private const float BarRightMargin = 188f; // 右侧留给 HP / MaxHP 数字
        private const float BarHeight = 20f;
        private const float ShieldHeight = 5f;
        private const float PopupDuration = 0.72f;
        private const int MaxActivePopups = 12;
        private const int MaxPooledPopups = 16;

        private sealed class PopupItem
        {
            public GameObject GameObject;
            public RectTransform Rect;
            public Text Label;
            public Transform Host;
            public Vector2 StartPos;
            public float DeltaY;
            public Color BaseColor;
            public float Elapsed;
        }

        private readonly List<PopupItem> activePopups = new List<PopupItem>(MaxActivePopups);
        private readonly Stack<PopupItem> popupPool = new Stack<PopupItem>(MaxPooledPopups);

        private static readonly Color PlateBg = new Color(0.08f, 0.09f, 0.11f, 0.96f);
        private static readonly Color TrackBg = new Color(0.18f, 0.10f, 0.11f, 1f);
        private static readonly Color HealthFillColor = new Color(0.84f, 0.24f, 0.22f, 1f);
        private static readonly Color ShieldFillColor = new Color(0.32f, 0.74f, 0.96f, 0.96f);
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color PureWhite = Color.white;
        private static readonly Color MutedInk = new Color(0.76f, 0.80f, 0.84f, 1f);

        private RectTransform rootRect;
        private RectTransform healthFillRect;
        private RectTransform shieldFillRect;
        private Text hpLabel;
        private Text shieldLabel;
        private Font font;

        private int maxHealth = 100;
        private int health = 100;
        private int shield;
        private bool unknownHealthMode;

        public RectTransform Rect => rootRect;

        public static CombatHealthBarStrip Create(Transform parent, Font font, string name = "CombatHealthBar")
        {
            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();

            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 0f);

            Image bg = go.GetComponent<Image>();
            bg.color = PlateBg;
            bg.raycastTarget = false;

            // 血条底槽（自适应宽，右边缘留出 188px 给血量/血上限与护盾）
            GameObject trackObj = new GameObject("Track", typeof(RectTransform), typeof(Image), typeof(ProjectArtOfAll.UI.PixelOutline));
            trackObj.transform.SetParent(rect, false);
            RectTransform trackRect = trackObj.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0f, 0.5f);
            trackRect.anchorMax = new Vector2(1f, 0.5f);
            trackRect.pivot = new Vector2(0.5f, 0.5f);
            trackRect.offsetMin = new Vector2(BarLeft, -BarHeight * 0.5f);
            trackRect.offsetMax = new Vector2(-BarRightMargin, BarHeight * 0.5f);
            trackObj.GetComponent<Image>().color = TrackBg;
            trackObj.GetComponent<Image>().raycastTarget = false;
            Outline trackOutline = trackObj.GetComponent<Outline>();
            trackOutline.effectColor = InkBlack;
            trackOutline.effectDistance = new Vector2(1.5f, -1.5f);

            // 红色生命填充
            GameObject hpObj = new GameObject("HealthFill", typeof(RectTransform), typeof(Image));
            hpObj.transform.SetParent(trackRect, false);
            RectTransform hpRect = hpObj.GetComponent<RectTransform>();
            hpRect.anchorMin = Vector2.zero;
            hpRect.anchorMax = Vector2.one;
            hpRect.offsetMin = Vector2.zero;
            hpRect.offsetMax = Vector2.zero;
            Image hpImg = hpObj.GetComponent<Image>();
            hpImg.color = HealthFillColor;
            hpImg.raycastTarget = false;

            // 蓝色护盾覆盖条（贴在血条底沿）
            GameObject shObj = new GameObject("ShieldFill", typeof(RectTransform), typeof(Image));
            shObj.transform.SetParent(trackRect, false);
            RectTransform shRect = shObj.GetComponent<RectTransform>();
            shRect.anchorMin = new Vector2(0f, 0f);
            shRect.anchorMax = new Vector2(0f, 0f);
            shRect.pivot = new Vector2(0f, 0f);
            shRect.offsetMin = Vector2.zero;
            shRect.offsetMax = new Vector2(0f, ShieldHeight);
            Image shImg = shObj.GetComponent<Image>();
            shImg.color = ShieldFillColor;
            shImg.raycastTarget = false;

            // 右侧 血量 / 血上限
            GameObject hpTextObj = new GameObject("HpLabel", typeof(RectTransform), typeof(Text));
            hpTextObj.transform.SetParent(rect, false);
            RectTransform hpTextRect = hpTextObj.GetComponent<RectTransform>();
            hpTextRect.anchorMin = new Vector2(1f, 0.5f);
            hpTextRect.anchorMax = new Vector2(1f, 0.5f);
            hpTextRect.pivot = new Vector2(1f, 0.5f);
            hpTextRect.anchoredPosition = new Vector2(-18f, 0f);
            hpTextRect.sizeDelta = new Vector2(156f, StripHeight);

            Text hpTxt = hpTextObj.GetComponent<Text>();
            hpTxt.font = useFont;
            hpTxt.fontSize = 20;
            hpTxt.fontStyle = FontStyle.Bold;
            hpTxt.color = PureWhite;
            hpTxt.alignment = TextAnchor.MiddleRight;
            hpTxt.raycastTarget = false;
            hpTxt.text = "100 / 100";

            // 护盾数值提示（仅护盾 > 0 时显示）
            GameObject shTextObj = new GameObject("ShieldLabel", typeof(RectTransform), typeof(Text));
            shTextObj.transform.SetParent(rect, false);
            RectTransform shTextRect = shTextObj.GetComponent<RectTransform>();
            shTextRect.anchorMin = new Vector2(1f, 0.5f);
            shTextRect.anchorMax = new Vector2(1f, 0.5f);
            shTextRect.pivot = new Vector2(1f, 0.5f);
            shTextRect.anchoredPosition = new Vector2(-128f, 0f);
            shTextRect.sizeDelta = new Vector2(64f, StripHeight);

            Text shTxt = shTextObj.GetComponent<Text>();
            shTxt.font = useFont;
            shTxt.fontSize = 14;
            shTxt.fontStyle = FontStyle.Bold;
            shTxt.color = ShieldFillColor;
            shTxt.alignment = TextAnchor.MiddleRight;
            shTxt.raycastTarget = false;
            shTxt.text = string.Empty;
            shTxt.gameObject.SetActive(false);

            CombatHealthBarStrip strip = go.AddComponent<CombatHealthBarStrip>();
            strip.rootRect = rect;
            strip.healthFillRect = hpRect;
            strip.shieldFillRect = shRect;
            strip.hpLabel = hpTxt;
            strip.shieldLabel = shTxt;
            strip.font = useFont;
            go.SetActive(false);
            return strip;
        }

        public void SetUnknownHealthMode(bool unknown)
        {
            unknownHealthMode = unknown;
            SetValues(health, maxHealth, shield);
        }

        private bool hasAppliedValues;
        private bool lastUnknownHealthMode;

        public void SetValues(int currentHealth, int maxHp, int currentShield)
        {
            int clampedMax = Mathf.Max(1, maxHp);
            int clampedHealth = Mathf.Clamp(currentHealth, 0, clampedMax);
            int clampedShield = Mathf.Max(0, currentShield);
            if (hasAppliedValues &&
                clampedHealth == health &&
                clampedMax == maxHealth &&
                clampedShield == shield &&
                unknownHealthMode == lastUnknownHealthMode)
            {
                return;
            }

            maxHealth = clampedMax;
            health = clampedHealth;
            shield = clampedShield;
            hasAppliedValues = true;
            lastUnknownHealthMode = unknownHealthMode;

            float hpRatio = unknownHealthMode
                ? 1f
                : Mathf.Clamp01(health / (float)maxHealth);
            if (healthFillRect != null)
            {
                healthFillRect.anchorMax = new Vector2(hpRatio, 1f);
            }

            float shieldRatio = unknownHealthMode
                ? 0f
                : Mathf.Clamp01(shield / (float)maxHealth);
            if (shieldFillRect != null)
            {
                shieldFillRect.anchorMax = new Vector2(shieldRatio, 0f);
                shieldFillRect.offsetMax = new Vector2(0f, ShieldHeight);
            }

            if (hpLabel != null)
            {
                if (unknownHealthMode)
                {
                    Font serif = ProjectArtOfAll.UI.DynamicFontGuard.GetSerifFont();
                    if (serif != null)
                    {
                        hpLabel.font = serif;
                    }

                    hpLabel.fontStyle = FontStyle.Normal;
                    hpLabel.text = "???/???";
                    hpLabel.color = PureWhite;
                }
                else
                {
                    if (font != null)
                    {
                        hpLabel.font = font;
                    }

                    hpLabel.fontStyle = FontStyle.Bold;
                    hpLabel.text = string.Concat(health.ToString(), " / ", maxHealth.ToString());
                    hpLabel.color = health <= maxHealth * 0.25f ? new Color(1f, 0.56f, 0.52f, 1f) : PureWhite;
                }
            }

            if (shieldLabel != null)
            {
                bool showShield = !unknownHealthMode && shield > 0;
                shieldLabel.gameObject.SetActive(showShield);
                if (showShield)
                {
                    shieldLabel.text = string.Concat("+", shield.ToString());
                }
            }
        }

        public void SetRevealedHeight(float height)
        {
            if (rootRect == null)
            {
                return;
            }

            bool visible = height > 0.5f;
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }

            rootRect.sizeDelta = new Vector2(0f, Mathf.Max(0f, height));
        }

        public void ClearPopups()
        {
            for (int index = activePopups.Count - 1; index >= 0; index--)
            {
                RecyclePopupAt(index);
            }
        }

        private void OnDisable()
        {
            ClearPopups();
        }

        private void OnDestroy()
        {
            for (int index = 0; index < activePopups.Count; index++)
            {
                if (activePopups[index].GameObject != null)
                {
                    Destroy(activePopups[index].GameObject);
                }
            }

            activePopups.Clear();
            while (popupPool.Count > 0)
            {
                PopupItem pooled = popupPool.Pop();
                if (pooled.GameObject != null)
                {
                    Destroy(pooled.GameObject);
                }
            }
        }

        private void Update()
        {
            if (activePopups.Count == 0)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            for (int index = activePopups.Count - 1; index >= 0; index--)
            {
                PopupItem item = activePopups[index];
                if (item.GameObject == null || item.Rect == null || item.Label == null)
                {
                    activePopups.RemoveAt(index);
                    continue;
                }

                item.Elapsed += dt;
                if (item.Elapsed >= PopupDuration)
                {
                    RecyclePopupAt(index);
                    continue;
                }

                float t = Mathf.Clamp01(item.Elapsed / PopupDuration);
                item.Rect.anchoredPosition = item.StartPos + new Vector2(0f, item.DeltaY * t);
                Color color = item.BaseColor;
                color.a = item.BaseColor.a * (1f - t * t);
                item.Label.color = color;
            }
        }

        public void SpawnPopup(string text, Color color, bool floatUp, int rowOffset = 0)
        {
            if (!gameObject.activeInHierarchy || string.IsNullOrEmpty(text))
            {
                return;
            }

            if (activePopups.Count >= MaxActivePopups)
            {
                RecyclePopupAt(0);
            }

            Transform host = transform.parent != null ? transform.parent : transform;
            PopupItem item = AcquirePopup(host);
            RectTransform rect = item.Rect;
            rect.anchorMin = new Vector2(1f, floatUp ? 1f : 0f);
            rect.anchorMax = new Vector2(1f, floatUp ? 1f : 0f);
            rect.pivot = new Vector2(1f, 0.5f);
            float baseY = (floatUp ? -36f : 36f) + rowOffset * 34f;
            Vector2 startPos = new Vector2(-24f, baseY);
            rect.anchoredPosition = startPos;
            rect.sizeDelta = new Vector2(180f, 36f);

            Text label = item.Label;
            label.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            label.text = text;
            label.fontSize = 24;
            label.fontStyle = FontStyle.Bold;
            label.color = color;
            label.alignment = TextAnchor.MiddleRight;
            label.raycastTarget = false;

            item.StartPos = startPos;
            item.DeltaY = floatUp ? 36f : -36f;
            item.BaseColor = color;
            item.Elapsed = 0f;
            item.GameObject.transform.SetAsLastSibling();
            item.GameObject.SetActive(true);
            activePopups.Add(item);
        }

        private PopupItem AcquirePopup(Transform host)
        {
            while (popupPool.Count > 0)
            {
                PopupItem pooled = popupPool.Pop();
                if (pooled.GameObject == null || pooled.Rect == null || pooled.Label == null)
                {
                    continue;
                }

                if (pooled.Host != host)
                {
                    pooled.GameObject.transform.SetParent(host, false);
                    pooled.Host = host;
                }

                return pooled;
            }

            GameObject go = new GameObject("CombatDeltaPopup", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(host, false);
            Outline outline = go.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            return new PopupItem
            {
                GameObject = go,
                Rect = go.GetComponent<RectTransform>(),
                Label = go.GetComponent<Text>(),
                Host = host
            };
        }

        private void RecyclePopupAt(int activeIndex)
        {
            PopupItem item = activePopups[activeIndex];
            activePopups.RemoveAt(activeIndex);
            if (item.GameObject == null)
            {
                return;
            }

            if (popupPool.Count >= MaxPooledPopups)
            {
                Destroy(item.GameObject);
                return;
            }

            item.GameObject.SetActive(false);
            popupPool.Push(item);
        }
    }

    /// <summary>
    /// 战斗期间单张卡牌的运行时冷却遮罩与 CD 结束「上移并放大」施放动画状态。
    /// 我方卡槽带与敌方顶部卡槽带共用。
    /// </summary>
    public sealed class CombatCardRuntime
    {
        private const float CastUpDuration = 0.13f;
        private const float CastDownDuration = 0.27f;
        private const float CastLiftPixels = 24f;
        private const float CastPeakScale = 1.14f;

        private static readonly Color CooldownShadeColor = new Color(0.02f, 0.03f, 0.05f, 0.62f);
        private static readonly Color NormalPlateColor = new Color(0.98f, 0.97f, 0.93f, 1f);
        private static readonly Color CastFlashColor = new Color(1.0f, 0.92f, 0.62f, 1f);
        private static readonly Color DeadPlateColor = new Color(0.26f, 0.26f, 0.28f, 0.9f);

        public int CardUid;
        public string CardId;
        public string CardName;
        public RectTransform Rect;
        public Vector2 BasePosition;
        public Vector2 BaseSize;
        public int BaseSiblingIndex;
        public Image PlateImage;
        public CanvasGroup Group;
        public RectTransform ShadeRect;
        public int CooldownTicks;
        public int AnchorTick;
        public bool Destroyed;
        public float CastAnimElapsed = -1f;

        public static RectTransform AttachCooldownShade(Transform widget)
        {
            GameObject shade = BoardHudOverlayFactory.CreateBar(
                widget,
                "CooldownShade",
                new Vector2(0f, 0f),
                new Vector2(1f, 1f),
                Vector2.zero,
                Vector2.zero,
                CooldownShadeColor);

            int artTop = 0;
            for (int child = 0; child < widget.childCount; child++)
            {
                string childName = widget.GetChild(child).name;
                if (childName == "Art" || childName == "ArtScrim")
                {
                    artTop = Mathf.Max(artTop, child + 1);
                }
            }

            shade.transform.SetSiblingIndex(artTop);
            RectTransform shadeRect = (RectTransform)shade.transform;
            shadeRect.anchorMin = Vector2.zero;
            shadeRect.anchorMax = Vector2.one;
            shadeRect.offsetMin = Vector2.zero;
            shadeRect.offsetMax = Vector2.zero;
            shade.SetActive(false);
            return shadeRect;
        }

        public void TriggerCast(int castTick)
        {
            AnchorTick = castTick;
            CastAnimElapsed = 0f;
            if (Rect != null)
            {
                Rect.SetAsLastSibling();
            }
        }

        public void TickVisual(int currentTick, float dt, float popDirectionY)
        {
            if (Rect == null)
            {
                return;
            }

            if (Destroyed)
            {
                if (Group != null)
                {
                    Group.alpha = 0.34f;
                }

                if (PlateImage != null)
                {
                    PlateImage.color = DeadPlateColor;
                }

                if (ShadeRect != null)
                {
                    ShadeRect.gameObject.SetActive(false);
                }

                ResetTransform();
                return;
            }

            if (Group != null)
            {
                Group.alpha = 1f;
            }

            // 1. 现有的灰色上下冷却遮罩（从下往上逐渐走完）
            if (ShadeRect != null)
            {
                if (CooldownTicks <= 0)
                {
                    ShadeRect.gameObject.SetActive(false);
                }
                else
                {
                    float ratio = Mathf.Clamp01((currentTick - AnchorTick) / (float)CooldownTicks);
                    bool dim = ratio < 0.999f;
                    ShadeRect.gameObject.SetActive(dim);
                    if (dim)
                    {
                        ShadeRect.anchorMin = new Vector2(0f, ratio);
                        ShadeRect.anchorMax = new Vector2(1f, 1f);
                        ShadeRect.offsetMin = Vector2.zero;
                        ShadeRect.offsetMax = Vector2.zero;
                    }
                }
            }

            // 2. CD 结束时上移（向场地方向）并放大动画
            if (CastAnimElapsed >= 0f)
            {
                CastAnimElapsed += dt;
                float k;
                if (CastAnimElapsed < CastUpDuration)
                {
                    k = EaseOutCubic(CastAnimElapsed / CastUpDuration);
                }
                else if (CastAnimElapsed < CastUpDuration + CastDownDuration)
                {
                    k = 1f - EaseInOutQuad((CastAnimElapsed - CastUpDuration) / CastDownDuration);
                }
                else
                {
                    CastAnimElapsed = -1f;
                    ResetTransform();
                    if (PlateImage != null)
                    {
                        PlateImage.color = NormalPlateColor;
                    }

                    return;
                }

                float s = Mathf.Lerp(1f, CastPeakScale, k);
                Rect.localScale = new Vector3(s, s, 1f);

                // Pivot 在左上 (0, 1)，补偿缩放中心偏移以保持对称放大
                float centerOffsetX = -BaseSize.x * (s - 1f) * 0.5f;
                float centerOffsetY = BaseSize.y * (s - 1f) * 0.5f;
                Rect.anchoredPosition = BasePosition + new Vector2(
                    centerOffsetX,
                    centerOffsetY + popDirectionY * CastLiftPixels * k);

                if (PlateImage != null)
                {
                    PlateImage.color = Color.Lerp(NormalPlateColor, CastFlashColor, k * 0.65f);
                }
            }
            else if (PlateImage != null)
            {
                PlateImage.color = NormalPlateColor;
            }
        }

        public void ResetTransform()
        {
            if (Rect == null)
            {
                return;
            }

            Rect.localScale = Vector3.one;
            Rect.anchoredPosition = BasePosition;
            if (BaseSiblingIndex >= 0 && Rect.parent != null && BaseSiblingIndex < Rect.parent.childCount)
            {
                Rect.SetSiblingIndex(BaseSiblingIndex);
            }
        }

        public static void TickList(List<CombatCardRuntime> list, int currentTick, float dt, float popDirectionY)
        {
            if (list == null)
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                list[i]?.TickVisual(currentTick, dt, popDirectionY);
            }
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static float EaseInOutQuad(float t)
        {
            float x = Mathf.Clamp01(t);
            return x < 0.5f ? 2f * x * x : 1f - Mathf.Pow(-2f * x + 2f, 2f) * 0.5f;
        }
    }
}
