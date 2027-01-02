using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// Editor-authored shell for the persistent card band. Card cell contents remain
    /// data-driven at runtime, but every stable panel, row, label and drop zone is a
    /// real serialized scene component.
    /// </summary>
    public sealed class CardBandSceneView : MonoBehaviour
    {
        [SerializeField] private RectTransform bandRoot;
        [SerializeField] private RectTransform bagRow;
        [SerializeField] private RectTransform battleRow;
        [SerializeField] private RectTransform sellZone;
        [SerializeField] private Image sellImage;
        [SerializeField] private Text sellLabel;
        [SerializeField] private RectTransform sellZoneLeft;
        [SerializeField] private Image sellImageLeft;
        [SerializeField] private Text sellLabelLeft;
        [SerializeField] private Text bagLabel;
        [SerializeField] private Text battleLabel;
        [SerializeField] private Text battleCapacityLabel;
        [SerializeField] private Text handleLabel;
        [SerializeField] private Font font;

        internal RectTransform BandRoot => bandRoot;
        internal RectTransform BagRow => bagRow;
        internal RectTransform BattleRow => battleRow;
        internal RectTransform SellZone => sellZone;
        internal Image SellImage => sellImage;
        internal Text SellLabel => sellLabel;
        internal RectTransform SellZoneLeft => sellZoneLeft;
        internal Image SellImageLeft => sellImageLeft;
        internal Text SellLabelLeft => sellLabelLeft;
        internal Text BagLabel => bagLabel;
        internal Text BattleLabel => battleLabel;
        internal Text BattleCapacityLabel => battleCapacityLabel;
        internal Text HandleLabel => handleLabel;
        internal Font Font => font;

        public CardBandController CreateController(BoardGameplayController gameplay)
        {
            return CardBandController.Bind(gameplay, this);
        }

        public static CardBandSceneView Create(RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject(
                "CardBand",
                typeof(RectTransform),
                typeof(Image));
            RectTransform root = rootObject.GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.sizeDelta = new Vector2(1180f, CardBandController.BaseBandHeight);
            root.anchoredPosition = new Vector2(0f, 0f);

            Image background = rootObject.GetComponent<Image>();
            background.color = new Color(0.03f, 0.05f, 0.06f, 0.94f);
            background.raycastTarget = true;

            GameObject handleObject = BoardHudOverlayFactory.CreateBar(
                root,
                "Handle",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -30f),
                Vector2.zero,
                new Color(0.06f, 0.09f, 0.10f, 0.99f));
            Text handleLabel = BoardHudOverlayFactory.CreateText(
                handleObject.transform,
                "Label",
                "▾ 卡槽",
                font,
                16,
                FontStyle.Bold,
                new Vector2(18f, -2f),
                new Vector2(220f, 26f),
                TextAnchor.MiddleLeft);
            handleLabel.color = new Color(0.92f, 0.69f, 0.27f, 1f);
            handleObject.GetComponent<Image>().raycastTarget = true;
            handleObject.AddComponent<Button>().transition = Selectable.Transition.None;

            Text bagLabel = CreateRowLabel(root, "预备栏", font, false);
            Text battleLabel = CreateRowLabel(root, "装配栏", font, true);
            Text battleCapacityLabel = CreateRowCaption(root, font);
            RectTransform bagRow = CreateRow(root, "Bag");
            RectTransform battleRow = CreateRow(root, "Battle");

            const float Top = 42f;
            const float CardHeight = CardBandController.BaseCardHeight;
            const float LabelColumn = 64f;
            const float Reserve = 136f;
            float battleTop = Top + CardHeight + 8f;
            bagLabel.rectTransform.anchoredPosition = new Vector2(14f, -(Top + 8f));
            bagRow.anchoredPosition = new Vector2(LabelColumn, -(Top + 2f));
            bagRow.sizeDelta = new Vector2(-Reserve - LabelColumn, CardHeight);
            battleLabel.rectTransform.anchoredPosition =
                new Vector2(14f, -battleTop - 4f);
            battleCapacityLabel.rectTransform.anchoredPosition =
                new Vector2(14f, -battleTop - 22f);
            battleRow.anchoredPosition = new Vector2(LabelColumn, -battleTop);
            battleRow.sizeDelta = new Vector2(-Reserve - LabelColumn, CardHeight);

            GameObject sellObject = BoardHudOverlayFactory.CreateBar(
                root,
                "SellZone",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-104f, -114f),
                new Vector2(-24f, -34f),
                new Color(0.20f, 0.16f, 0.10f, 0.96f));
            RectTransform sellZone = sellObject.GetComponent<RectTransform>();
            Image sellImage = sellObject.GetComponent<Image>();
            Text sellLabel = BoardHudOverlayFactory.CreateText(
                sellObject.transform,
                "Label",
                "出售",
                font,
                15,
                FontStyle.Bold,
                new Vector2(0f, -26f),
                new Vector2(80f, 22f),
                TextAnchor.MiddleCenter);
            sellLabel.color = new Color(0.66f, 0.68f, 0.66f, 1f);

            CardBandSceneView view = rootObject.AddComponent<CardBandSceneView>();
            view.bandRoot = root;
            view.bagRow = bagRow;
            view.battleRow = battleRow;
            view.sellZone = sellZone;
            view.sellImage = sellImage;
            view.sellLabel = sellLabel;
            view.bagLabel = bagLabel;
            view.battleLabel = battleLabel;
            view.battleCapacityLabel = battleCapacityLabel;
            view.handleLabel = handleLabel;
            view.font = font;
            view.ApplyArknightsStyle();
            return view;
        }

        public void ApplyArknightsStyle()
        {
            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color sellBg = new Color(0.88f, 0.76f, 0.76f, 1f);

            if (bandRoot != null)
            {
                bandRoot.anchoredPosition = new Vector2(bandRoot.anchoredPosition.x, 0f);
                bandRoot.sizeDelta = new Vector2(bandRoot.sizeDelta.x, CardBandController.BaseBandHeight);
                Image bg = bandRoot.GetComponent<Image>();
                if (bg != null)
                {
                    bg.color = Color.white;
                    bg.raycastTarget = true;
                }

                RectMask2D mask = bandRoot.GetComponent<RectMask2D>();
                if (mask == null)
                {
                    mask = bandRoot.gameObject.AddComponent<RectMask2D>();
                }
                mask.padding = new Vector4(-4f, -4f, -4f, -36f);

                Outline border = bandRoot.GetComponent<Outline>();
                if (border == null)
                {
                    border = bandRoot.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                border.effectColor = inkBlack;
                border.effectDistance = new Vector2(2f, -2f);

                Shadow drop = bandRoot.GetComponent<Shadow>();
                if (drop != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(drop);
                    }
                    else
                    {
                        DestroyImmediate(drop);
                    }
                }

                SyncContinuousShadow();

                Transform leftStrip = bandRoot.Find("LeftAccentStrip");
                if (leftStrip != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(leftStrip.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(leftStrip.gameObject);
                    }
                }
            }

            if (handleLabel != null && bandRoot != null)
            {
                handleLabel.color = Color.white;
                Transform handleTf = bandRoot.Find("Handle");
                if (handleTf != null)
                {
                    RectTransform handleRect = handleTf as RectTransform;
                    if (handleRect != null)
                    {
                        handleRect.offsetMin = new Vector2(-2f, -22f);
                        handleRect.offsetMax = new Vector2(2f, 0f);
                    }

                    Image handleBg = handleTf.GetComponent<Image>();
                    if (handleBg != null)
                    {
                        handleBg.color = inkBlack;
                    }

                    // 顶部居中突出把手块（与敌方手牌区把手比例一致：52x22）
                    Transform tabTf = handleTf.Find("DrawerHandleTab");
                    if (tabTf == null)
                    {
                        GameObject tabObj = new GameObject("DrawerHandleTab", typeof(RectTransform), typeof(Image), typeof(Button));
                        tabObj.transform.SetParent(handleTf, false);
                        RectTransform tabRect = tabObj.GetComponent<RectTransform>();
                        tabRect.anchorMin = new Vector2(0.5f, 1f);
                        tabRect.anchorMax = new Vector2(0.5f, 1f);
                        tabRect.pivot = new Vector2(0.5f, 0f);
                        tabRect.anchoredPosition = new Vector2(0f, 0f);
                        tabRect.sizeDelta = new Vector2(52f, 22f);
                        Image tabImg = tabObj.GetComponent<Image>();
                        tabImg.color = inkBlack;
                        tabImg.raycastTarget = true;
                        tabObj.GetComponent<Button>().transition = Selectable.Transition.None;

                        GameObject gripObj = new GameObject("GripAccent", typeof(RectTransform), typeof(Image));
                        gripObj.transform.SetParent(tabRect, false);
                        RectTransform gripRect = gripObj.GetComponent<RectTransform>();
                        gripRect.anchorMin = new Vector2(0f, 1f);
                        gripRect.anchorMax = new Vector2(1f, 1f);
                        gripRect.pivot = new Vector2(0.5f, 1f);
                        gripRect.anchoredPosition = Vector2.zero;
                        gripRect.sizeDelta = new Vector2(0f, 3f);
                        Image gripImg = gripObj.GetComponent<Image>();
                        gripImg.color = tacticalYellow;
                        gripImg.raycastTarget = false;

                        tabTf = tabObj.transform;
                    }
                    else
                    {
                        RectTransform tabRect = tabTf as RectTransform;
                        if (tabRect != null)
                        {
                            tabRect.anchorMin = new Vector2(0.5f, 1f);
                            tabRect.anchorMax = new Vector2(0.5f, 1f);
                            tabRect.pivot = new Vector2(0.5f, 0f);
                            tabRect.anchoredPosition = new Vector2(0f, 0f);
                            tabRect.sizeDelta = new Vector2(52f, 22f);
                        }
                        if (tabTf.GetComponent<Button>() == null)
                        {
                            tabTf.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
                        }
                    }

                    // 隐藏旧文字标签，改用矢量 TriangleGraphic 显示居中白色上下三角
                    handleLabel.transform.SetParent(tabTf, false);
                    handleLabel.enabled = false;
                    Transform triTf = tabTf.Find("TriangleIcon");
                    TriangleGraphic tri;
                    if (triTf == null)
                    {
                        GameObject triObj = new GameObject("TriangleIcon", typeof(RectTransform), typeof(TriangleGraphic));
                        triObj.transform.SetParent(tabTf, false);
                        RectTransform triRect = triObj.GetComponent<RectTransform>();
                        triRect.anchorMin = new Vector2(0.5f, 0.5f);
                        triRect.anchorMax = new Vector2(0.5f, 0.5f);
                        triRect.pivot = new Vector2(0.5f, 0.5f);
                        triRect.anchoredPosition = new Vector2(0f, -1f);
                        triRect.sizeDelta = new Vector2(18f, 10f);
                        tri = triObj.GetComponent<TriangleGraphic>();
                        triTf = triObj.transform;
                    }
                    else
                    {
                        tri = triTf.GetComponent<TriangleGraphic>();
                        if (tri == null)
                        {
                            tri = triTf.gameObject.AddComponent<TriangleGraphic>();
                        }
                        if (triTf is RectTransform triRect)
                        {
                            triRect.anchorMin = new Vector2(0.5f, 0.5f);
                            triRect.anchorMax = new Vector2(0.5f, 0.5f);
                            triRect.pivot = new Vector2(0.5f, 0.5f);
                            triRect.anchoredPosition = new Vector2(0f, -1f);
                            triRect.sizeDelta = new Vector2(18f, 10f);
                        }
                    }

                    triTf.SetAsLastSibling();
                    if (tri != null)
                    {
                        tri.enabled = true;
                        tri.color = Color.white;
                        tri.raycastTarget = false;
                        tri.maskable = false;
                        bool isUp = handleLabel.text.Contains("▸") || handleLabel.text.Contains("▴");
                        tri.SetPointUp(isUp);
                        tri.SetAllDirty();
                    }
                }
            }

            if (bagLabel != null)
            {
                bagLabel.gameObject.SetActive(false);
            }

            if (battleLabel != null)
            {
                battleLabel.gameObject.SetActive(false);
            }

            if (battleCapacityLabel != null)
            {
                battleCapacityLabel.gameObject.SetActive(false);
            }

            if (sellZone != null)
            {
                if (sellImage != null)
                {
                    sellImage.color = sellBg;
                }

                Outline sellBorder = sellZone.GetComponent<Outline>();
                if (sellBorder == null)
                {
                    sellBorder = sellZone.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
                }
                sellBorder.effectColor = inkBlack;
                sellBorder.effectDistance = new Vector2(2f, -2f);
            }

            if (sellLabel != null)
            {
                sellLabel.color = inkBlack;
                sellLabel.text = "撕毁";
            }

            EnsureLeftSellZone(inkBlack, sellBg);

            if (!Application.isPlaying)
            {
                ApplySwappedEditModeLayout();
                BuildContinuousPreviewTracks();
            }

            Transform handleTop = bandRoot != null ? bandRoot.Find("Handle") : null;
            if (handleTop != null)
            {
                handleTop.SetAsLastSibling();
            }
        }

        internal void EnsureLeftSellZone(Color borderColor, Color bgColor)
        {
            if (bandRoot == null)
            {
                return;
            }

            if (sellZoneLeft == null)
            {
                Transform existingLeft = bandRoot.Find("SellZoneLeft");
                if (existingLeft != null)
                {
                    sellZoneLeft = existingLeft as RectTransform;
                    sellImageLeft = existingLeft.GetComponent<Image>();
                    sellLabelLeft = existingLeft.Find("Label")?.GetComponent<Text>();
                }
            }

            if (sellZoneLeft == null)
            {
                GameObject leftObj = BoardHudOverlayFactory.CreateBar(
                    bandRoot,
                    "SellZoneLeft",
                    new Vector2(0f, 0f),
                    new Vector2(0f, 1f),
                    new Vector2(14f, 10f),
                    new Vector2(94f, -40f),
                    bgColor);
                sellZoneLeft = leftObj.GetComponent<RectTransform>();
                sellImageLeft = leftObj.GetComponent<Image>();
                Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();
                sellLabelLeft = BoardHudOverlayFactory.CreateText(
                    leftObj.transform,
                    "Label",
                    "撕毁",
                    useFont,
                    15,
                    FontStyle.Bold,
                    Vector2.zero,
                    new Vector2(80f, 22f),
                    TextAnchor.MiddleCenter);
                sellLabelLeft.rectTransform.anchorMin = Vector2.zero;
                sellLabelLeft.rectTransform.anchorMax = Vector2.one;
                sellLabelLeft.rectTransform.offsetMin = Vector2.zero;
                sellLabelLeft.rectTransform.offsetMax = Vector2.zero;
            }

            if (sellImageLeft != null)
            {
                sellImageLeft.color = bgColor;
            }

            Outline leftBorder = sellZoneLeft.GetComponent<Outline>();
            if (leftBorder == null)
            {
                leftBorder = sellZoneLeft.gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }
            leftBorder.effectColor = borderColor;
            leftBorder.effectDistance = new Vector2(2f, -2f);

            if (sellLabelLeft != null)
            {
                sellLabelLeft.color = borderColor;
                sellLabelLeft.text = "撕毁";
            }
        }

        private void ApplySwappedEditModeLayout()
        {
            const float handleH = 22f;
            float bandW = bandRoot != null && bandRoot.sizeDelta.x > 1f
                ? bandRoot.sizeDelta.x
                : 1180f;
            float bandH = bandRoot != null && bandRoot.sizeDelta.y > 1f
                ? bandRoot.sizeDelta.y
                : CardBandController.BaseBandHeight;
            float sellWidth = Mathf.Round(bandW * (88f / 1180f));
            float rowHeight = (bandH - handleH) * 0.5f;
            float battleTop = handleH;
            float bagTop = battleTop + rowHeight;

            if (battleRow != null)
            {
                battleRow.anchoredPosition = new Vector2(sellWidth, -battleTop);
                battleRow.sizeDelta = new Vector2(-sellWidth * 2f, rowHeight);
            }

            if (bagRow != null)
            {
                bagRow.anchoredPosition = new Vector2(sellWidth, -bagTop);
                bagRow.sizeDelta = new Vector2(-sellWidth * 2f, rowHeight);
            }

            if (sellZoneLeft != null)
            {
                sellZoneLeft.anchorMin = new Vector2(0f, 0f);
                sellZoneLeft.anchorMax = new Vector2(0f, 1f);
                sellZoneLeft.pivot = new Vector2(0f, 0f);
                sellZoneLeft.offsetMin = new Vector2(0f, 0f);
                sellZoneLeft.offsetMax = new Vector2(sellWidth, -handleH);
            }
            if (sellZone != null)
            {
                sellZone.anchorMin = new Vector2(1f, 0f);
                sellZone.anchorMax = new Vector2(1f, 1f);
                sellZone.pivot = new Vector2(1f, 0f);
                sellZone.offsetMin = new Vector2(-sellWidth, 0f);
                sellZone.offsetMax = new Vector2(0f, -handleH);
            }
            if (sellLabel != null)
            {
                sellLabel.rectTransform.anchorMin = Vector2.zero;
                sellLabel.rectTransform.anchorMax = Vector2.one;
                sellLabel.rectTransform.offsetMin = Vector2.zero;
                sellLabel.rectTransform.offsetMax = Vector2.zero;
            }
        }

        public void SyncContinuousShadow()
        {
            if (bandRoot == null || bandRoot.parent == null)
            {
                return;
            }

            Transform parent = bandRoot.parent;
            Transform shadowTf = parent.Find("CardBandShadow");
            RectTransform shadowRect;
            if (shadowTf == null)
            {
                GameObject shadowObj = new GameObject("CardBandShadow", typeof(RectTransform), typeof(Image));
                shadowObj.transform.SetParent(parent, false);
                Image outerImg = shadowObj.GetComponent<Image>();
                outerImg.color = new Color(0f, 0f, 0f, 0.22f);
                outerImg.raycastTarget = false;

                GameObject innerObj = new GameObject("InnerShadow", typeof(RectTransform), typeof(Image));
                innerObj.transform.SetParent(shadowObj.transform, false);
                RectTransform innerRect = innerObj.GetComponent<RectTransform>();
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(5f, 0f);
                innerRect.offsetMax = new Vector2(-5f, -4f);
                Image innerImg = innerObj.GetComponent<Image>();
                innerImg.color = new Color(0f, 0f, 0f, 0.24f);
                innerImg.raycastTarget = false;

                shadowRect = shadowObj.GetComponent<RectTransform>();
            }
            else
            {
                shadowRect = shadowTf as RectTransform;
            }

            if (shadowRect == null)
            {
                return;
            }

            int bandIndex = bandRoot.GetSiblingIndex();
            if (shadowRect.GetSiblingIndex() > bandIndex)
            {
                shadowRect.SetSiblingIndex(bandIndex);
            }
            else if (shadowRect.GetSiblingIndex() < bandIndex - 1)
            {
                shadowRect.SetSiblingIndex(Mathf.Max(0, bandIndex - 1));
            }

            shadowRect.anchorMin = bandRoot.anchorMin;
            shadowRect.anchorMax = bandRoot.anchorMax;
            shadowRect.pivot = bandRoot.pivot;
            if (bandRoot.anchorMin.x == 0f && bandRoot.anchorMax.x == 1f)
            {
                shadowRect.offsetMin = new Vector2(bandRoot.offsetMin.x - 10f, bandRoot.offsetMin.y);
                shadowRect.offsetMax = new Vector2(bandRoot.offsetMax.x + 14f, bandRoot.offsetMax.y + 4f);
            }
            else
            {
                shadowRect.anchoredPosition = new Vector2(bandRoot.anchoredPosition.x + 2f, bandRoot.anchoredPosition.y);
                shadowRect.sizeDelta = new Vector2(bandRoot.sizeDelta.x + 24f, bandRoot.sizeDelta.y + 4f);
            }
        }

        private void BuildContinuousPreviewTracks()
        {
            ClearChildren(bagRow);
            ClearChildren(battleRow);

            const float handleH = 22f;
            float bandW = bandRoot != null && bandRoot.sizeDelta.x > 1f ? bandRoot.sizeDelta.x : 1180f;
            float bandH = bandRoot != null && bandRoot.sizeDelta.y > 1f ? bandRoot.sizeDelta.y : CardBandController.BaseBandHeight;
            float sellWidth = Mathf.Round(bandW * (88f / 1180f));
            float rowW = Mathf.Max(100f, bandW - sellWidth * 2f);
            float rowH = (bandH - handleH) * 0.5f;
            float gap = 0f;
            float cellW = rowW / 10f;

            if (bagRow != null)
            {
                BuildContinuousTrack(bagRow, 10, cellW, gap, rowH, false, 0f);
            }

            if (battleRow != null)
            {
                BuildCenteredBattleTrackWithLockedWings(
                    battleRow, 4, 10, cellW, gap, rowH, 0f);
            }
        }

        private static void ClearChildren(RectTransform parent)
        {
            if (parent == null)
            {
                return;
            }

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (Application.isPlaying)
                {
                    Destroy(child.gameObject);
                }
                else
                {
                    DestroyImmediate(child.gameObject);
                }
            }
        }

        internal static void BuildCenteredBattleTrackWithLockedWings(
            RectTransform battleRow,
            int unlockedCount,
            int totalCapacity,
            float cellWidth,
            float gap,
            float cellHeight,
            float baseX = 0f)
        {
            BuildCenteredBattleTrackWithLockedWings(
                battleRow,
                unlockedCount,
                totalCapacity,
                cellWidth,
                gap,
                cellHeight,
                baseX,
                out _,
                out _,
                out _);
        }

        internal static void BuildCenteredBattleTrackWithLockedWings(
            RectTransform battleRow,
            int unlockedCount,
            int totalCapacity,
            float cellWidth,
            float gap,
            float cellHeight,
            float baseX,
            out GameObject trackObj,
            out GameObject leftWingObj,
            out GameObject rightWingObj)
        {
            unlockedCount = Mathf.Clamp(unlockedCount, 1, totalCapacity);
            int lockedTotal = totalCapacity - unlockedCount;
            int leftLocked = lockedTotal / 2;
            int rightLocked = lockedTotal - leftLocked;

            float step = cellWidth + gap;
            float totalWidth = totalCapacity * cellWidth + Mathf.Max(0, totalCapacity - 1) * gap;
            float unlockedX = baseX + leftLocked * step;
            float unlockedWidth = unlockedCount * cellWidth + Mathf.Max(0, unlockedCount - 1) * gap;

            leftWingObj = null;
            if (leftLocked > 0)
            {
                float leftWidth = unlockedX - baseX;
                leftWingObj = BuildLockedWingExact(battleRow, "LockedWingLeft", baseX, leftWidth, cellHeight);
            }

            trackObj = BuildContinuousTrack(battleRow, unlockedCount, cellWidth, gap, cellHeight, true, unlockedX);

            rightWingObj = null;
            if (rightLocked > 0)
            {
                float rightX = unlockedX + unlockedWidth;
                float rightWidth = (baseX + totalWidth) - rightX;
                rightWingObj = BuildLockedWingExact(battleRow, "LockedWingRight", rightX, rightWidth, cellHeight);
            }
        }

        private static Texture2D cachedStripeTex;

        private static Texture2D GetDiagonalStripeTexture()
        {
            if (cachedStripeTex != null)
            {
                return cachedStripeTex;
            }

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            Color32 lightGrey = new Color32(222, 225, 230, 255);
            Color32 darkGrey = new Color32(194, 198, 205, 255);
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int diag = (x + y) % 16;
                    pixels[y * size + x] = diag < 7 ? darkGrey : lightGrey;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            cachedStripeTex = tex;
            return cachedStripeTex;
        }

        internal static GameObject BuildLockedWingExact(
            RectTransform parent,
            string name,
            float x,
            float width,
            float cellHeight)
        {
            GameObject wing = new GameObject(name, typeof(RectTransform), typeof(RawImage), typeof(ProjectArtOfAll.UI.PixelOutline));
            RectTransform rect = wing.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, cellHeight);
            rect.anchoredPosition = new Vector2(x, 0f);

            RawImage raw = wing.GetComponent<RawImage>();
            raw.texture = GetDiagonalStripeTexture();
            raw.color = Color.white;
            raw.uvRect = new Rect(0f, 0f, width / 28f, cellHeight / 28f);
            raw.raycastTarget = false;

            Outline border = wing.GetComponent<Outline>();
            border.effectColor = new Color(0.10f, 0.12f, 0.15f, 0.50f);
            border.effectDistance = new Vector2(1.5f, -1.5f);

            wing.AddComponent<LockedStripeScroller>();
            return wing;
        }

        internal static GameObject BuildContinuousTrack(
            RectTransform row,
            int cellCount,
            float cellWidth,
            float gap,
            float cellHeight,
            bool inBattle,
            float x = 16f)
        {
            float totalWidth = cellCount * cellWidth + Mathf.Max(0, cellCount - 1) * gap;
            GameObject track = new GameObject("SlotTrack", typeof(RectTransform), typeof(Image), typeof(ProjectArtOfAll.UI.PixelOutline));
            RectTransform rect = track.GetComponent<RectTransform>();
            rect.SetParent(row, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(totalWidth, cellHeight);
            rect.anchoredPosition = new Vector2(x, 0f);

            Image image = track.GetComponent<Image>();
            image.color = inBattle
                ? new Color(0.98f, 0.97f, 0.93f, 1f)
                : new Color(0.93f, 0.94f, 0.96f, 1f);
            image.raycastTarget = false;

            Outline border = track.GetComponent<Outline>();
            border.effectColor = new Color(0.10f, 0.12f, 0.15f, 0.78f);
            border.effectDistance = new Vector2(1.5f, -1.5f);

            // 顶部细色条区分战斗区与背包区
            GameObject topBar = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            topBar.transform.SetParent(rect, false);
            RectTransform topRect = topBar.GetComponent<RectTransform>();
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = Vector2.zero;
            topRect.sizeDelta = new Vector2(0f, 3f);
            Image topImg = topBar.GetComponent<Image>();
            topImg.color = inBattle
                ? new Color(0.97f, 0.78f, 0.06f, 0.92f)
                : new Color(0.00f, 0.66f, 0.98f, 0.78f);
            topImg.raycastTarget = false;

            // 弱性显示的竖向槽宽分割线
            Color dividerColor = new Color(0.10f, 0.12f, 0.15f, 0.18f);
            for (int index = 0; index < cellCount - 1; index++)
            {
                float dividerX = (index + 1) * (cellWidth + gap) - gap * 0.5f;
                GameObject divider = new GameObject("SlotDivider_" + index, typeof(RectTransform), typeof(Image));
                divider.transform.SetParent(rect, false);
                RectTransform divRect = divider.GetComponent<RectTransform>();
                divRect.anchorMin = new Vector2(0f, 0.5f);
                divRect.anchorMax = new Vector2(0f, 0.5f);
                divRect.pivot = new Vector2(0.5f, 0.5f);
                divRect.anchoredPosition = new Vector2(dividerX, -1f);
                divRect.sizeDelta = new Vector2(1.2f, cellHeight * 0.74f);
                Image divImg = divider.GetComponent<Image>();
                divImg.color = dividerColor;
                divImg.raycastTarget = false;
            }

            return track;
        }

        private static RectTransform CreateRow(RectTransform parent, string name)
        {
            GameObject rowObject = new GameObject(name, typeof(RectTransform));
            RectTransform row = rowObject.GetComponent<RectTransform>();
            row.SetParent(parent, false);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0f, 1f);
            row.sizeDelta = new Vector2(0f, CardBandController.BaseCardHeight);
            return row;
        }

        private static Text CreateRowLabel(
            RectTransform parent,
            string label,
            Font font,
            bool battle)
        {
            Text text = BoardHudOverlayFactory.CreateText(
                parent,
                "Label" + label,
                label,
                font,
                15,
                FontStyle.Bold,
                new Vector2(14f, 0f),
                new Vector2(56f, 24f),
                TextAnchor.UpperLeft);
            text.color = battle
                ? new Color(0.92f, 0.69f, 0.27f, 1f)
                : new Color(0.66f, 0.68f, 0.66f, 1f);
            return text;
        }

        private static Text CreateRowCaption(RectTransform parent, Font font)
        {
            Text caption = BoardHudOverlayFactory.CreateText(
                parent,
                "Caption",
                "能力",
                font,
                12,
                FontStyle.Normal,
                new Vector2(14f, 0f),
                new Vector2(56f, 20f),
                TextAnchor.UpperLeft);
            caption.color = new Color(0.66f, 0.68f, 0.66f, 1f);
            return caption;
        }
    }
}
