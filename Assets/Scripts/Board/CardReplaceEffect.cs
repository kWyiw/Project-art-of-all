using System;
using ProjectArtOfAll.Core.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 卡牌原位覆盖替换动画（方案 A：自下而上裁切覆写）：
    /// 1. 起手顿挫（0.06s）：旧卡静止在原位并轻微压暗，前沿光带在卡底边亮起；
    /// 2. 自下而上覆写（0.40s）：旧卡与新卡均原位静止，新卡外层 RectMask2D 从底边向上展开逐像素覆盖旧卡，
    ///    前沿伴随按语义配色的扫描切线与向下渐变拖尾（瘟疫/疾病卡为疫毒荧光绿，通用替换为战术黄白）；
    /// 3. 锁定定格（0.10s）：覆写到顶瞬间轻弹（1.04x -> 1.00x）并闪一道内边框高光完成交接。
    /// </summary>
    public sealed class CardReplaceEffect : MonoBehaviour
    {
        private const float AnticipationDuration = 0.06f;
        private const float WipeDuration = 0.40f;
        private const float SettleDuration = 0.10f;
        private const float TotalDuration = AnticipationDuration + WipeDuration + SettleDuration;

        // 通用替换（如外置脑等）：战术黄 / 纯白
        private static readonly Color DefaultCoreColor = new Color(1.00f, 0.97f, 0.84f, 0.98f);
        private static readonly Color DefaultTrailColor = new Color(0.97f, 0.78f, 0.06f, 0.54f);
        private static readonly Color DefaultFrameColor = new Color(0.98f, 0.84f, 0.24f, 0.92f);

        // 瘟疫表征 / 疾病类替换：疫毒青绿 / 荧光绿
        private static readonly Color DiseaseCoreColor = new Color(0.86f, 1.00f, 0.82f, 0.98f);
        private static readonly Color DiseaseTrailColor = new Color(0.24f, 0.92f, 0.42f, 0.56f);
        private static readonly Color DiseaseFrameColor = new Color(0.36f, 0.96f, 0.48f, 0.94f);

        private static Sprite cachedVerticalTrailSprite;

        private RectTransform rootRect;
        private RectTransform revealMaskRect;
        private Image oldDimImage;
        private RectTransform scanLineRect;
        private Image scanLineCoreImage;
        private Image scanTrailImage;
        private Image[] completionFrameEdges;

        private Color coreColor;
        private Color trailColor;
        private Color frameColor;

        private Func<Vector3> slotCenterProvider;
        private Action onCompletedCallback;
        private float cardHeight;
        private float delayRemaining;
        private float elapsed;
        private bool completed;

        public static CardReplaceEffect Spawn(
            RectTransform overlayLayer,
            CardDefinition oldDef,
            CardDefinition newDef,
            Font font,
            Color plateColor,
            Vector3 initialCenterWorld,
            float width,
            float height,
            float faceScale,
            Func<Vector3> liveSlotCenterProvider,
            Action onCompleted,
            float initialDelay = 0f)
        {
            if (overlayLayer == null || newDef == null)
            {
                onCompleted?.Invoke();
                return null;
            }

            float safeW = Mathf.Max(40f, width);
            float safeH = Mathf.Max(50f, height);

            GameObject rootObj = new GameObject("CardReplaceEffect_" + newDef.Id, typeof(RectTransform));
            RectTransform rect = rootObj.GetComponent<RectTransform>();
            rect.SetParent(overlayLayer, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(safeW, safeH);
            rect.localScale = Vector3.one;
            rect.position = initialCenterWorld;
            rect.SetAsLastSibling();

            CardReplaceEffect effect = rootObj.AddComponent<CardReplaceEffect>();
            effect.Initialize(
                rect,
                oldDef,
                newDef,
                font,
                plateColor,
                safeW,
                safeH,
                faceScale,
                liveSlotCenterProvider,
                onCompleted,
                initialDelay);
            return effect;
        }

        public void CancelWithoutCallback()
        {
            completed = true;
            onCompletedCallback = null;
            Destroy(gameObject);
        }

        private void Initialize(
            RectTransform containerRect,
            CardDefinition oldDef,
            CardDefinition newDef,
            Font font,
            Color plateColor,
            float width,
            float height,
            float faceScale,
            Func<Vector3> liveSlotCenterProvider,
            Action onCompleted,
            float initialDelay)
        {
            rootRect = containerRect;
            cardHeight = height;
            delayRemaining = Mathf.Max(0f, initialDelay);
            slotCenterProvider = liveSlotCenterProvider;
            onCompletedCallback = onCompleted;

            bool isDiseaseTheme = newDef != null &&
                (newDef.HasTag(CardTag.Disease) ||
                 string.Equals(newDef.BaseId, "id053", StringComparison.Ordinal));
            coreColor = isDiseaseTheme ? DiseaseCoreColor : DefaultCoreColor;
            trailColor = isDiseaseTheme ? DiseaseTrailColor : DefaultTrailColor;
            frameColor = isDiseaseTheme ? DiseaseFrameColor : DefaultFrameColor;

            float safeScale = faceScale > 0f ? faceScale : 1f;
            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);

            // 1. 旧卡面（全程原位静止，不滚动，附带一层待覆写暗化遮罩）
            if (oldDef != null)
            {
                CardFaceOptions oldOpts = CardFaceOptions.DefaultDragGhost(
                    "OldCardVisual",
                    width,
                    height,
                    plateColor,
                    inkBlack,
                    alpha: 1f);
                oldOpts.Scale = safeScale;
                CardFaceParts oldFace = CardFaceBuilder.Build(rootRect, oldDef, font, oldOpts);
                oldFace.Rect.anchoredPosition = Vector2.zero;

                GameObject dimObj = new GameObject("OldCardDim", typeof(RectTransform), typeof(Image));
                RectTransform dimRect = dimObj.GetComponent<RectTransform>();
                dimRect.SetParent(oldFace.Rect, false);
                dimRect.anchorMin = Vector2.zero;
                dimRect.anchorMax = Vector2.one;
                dimRect.offsetMin = Vector2.zero;
                dimRect.offsetMax = Vector2.zero;
                oldDimImage = dimObj.GetComponent<Image>();
                oldDimImage.color = new Color(0.05f, 0.06f, 0.08f, 0f);
                oldDimImage.raycastTarget = false;
            }

            // 2. 底边锚定的 RectMask2D 覆写窗口（高度从 0 展开到 height）
            GameObject maskObj = new GameObject("RevealMask", typeof(RectTransform), typeof(RectMask2D));
            revealMaskRect = maskObj.GetComponent<RectTransform>();
            revealMaskRect.SetParent(rootRect, false);
            revealMaskRect.anchorMin = new Vector2(0f, 0f);
            revealMaskRect.anchorMax = new Vector2(1f, 0f);
            revealMaskRect.pivot = new Vector2(0.5f, 0f);
            revealMaskRect.anchoredPosition = Vector2.zero;
            revealMaskRect.sizeDelta = new Vector2(0f, 0f);

            // 3. 新卡面（锚定于 RevealMask 底边、偏移 +height/2，随窗口增高始终像素级静止对齐旧卡）
            CardFaceOptions newOpts = CardFaceOptions.DefaultDragGhost(
                "NewCardVisual",
                width,
                height,
                plateColor,
                inkBlack,
                alpha: 1f);
            newOpts.Scale = safeScale;
            CardFaceParts newFace = CardFaceBuilder.Build(revealMaskRect, newDef, font, newOpts);
            newFace.Rect.anchorMin = new Vector2(0.5f, 0f);
            newFace.Rect.anchorMax = new Vector2(0.5f, 0f);
            newFace.Rect.pivot = new Vector2(0.5f, 0.5f);
            newFace.Rect.sizeDelta = new Vector2(width, height);
            newFace.Rect.anchoredPosition = new Vector2(0f, height * 0.5f);

            // 4. 窗口上沿向下渐隐的覆写光带（置于 RevealMask 内自动裁切，绝不溢出卡底）
            GameObject trailObj = new GameObject("OverwriteTrail", typeof(RectTransform), typeof(Image));
            RectTransform trailRect = trailObj.GetComponent<RectTransform>();
            trailRect.SetParent(revealMaskRect, false);
            trailRect.anchorMin = new Vector2(0f, 1f);
            trailRect.anchorMax = new Vector2(1f, 1f);
            trailRect.pivot = new Vector2(0.5f, 1f);
            trailRect.sizeDelta = new Vector2(0f, Mathf.Clamp(height * 0.24f, 22f, 44f));
            trailRect.anchoredPosition = Vector2.zero;
            scanTrailImage = trailObj.GetComponent<Image>();
            scanTrailImage.sprite = GetVerticalTrailSprite();
            scanTrailImage.type = Image.Type.Simple;
            scanTrailImage.color = new Color(trailColor.r, trailColor.g, trailColor.b, 0f);
            scanTrailImage.raycastTarget = false;

            // 5. 前沿锐利高光切线（置于 rootRect 顶层，紧贴覆写分界线）
            GameObject lineObj = new GameObject("OverwriteScanLine", typeof(RectTransform), typeof(Image));
            scanLineRect = lineObj.GetComponent<RectTransform>();
            scanLineRect.SetParent(rootRect, false);
            scanLineRect.anchorMin = new Vector2(0f, 0f);
            scanLineRect.anchorMax = new Vector2(1f, 0f);
            scanLineRect.pivot = new Vector2(0.5f, 0.5f);
            scanLineRect.sizeDelta = new Vector2(0f, 4f);
            scanLineRect.anchoredPosition = new Vector2(0f, 0f);
            scanLineCoreImage = lineObj.GetComponent<Image>();
            scanLineCoreImage.color = new Color(coreColor.r, coreColor.g, coreColor.b, 0f);
            scanLineCoreImage.raycastTarget = false;

            // 6. 覆写完成时的四边内高光细框
            completionFrameEdges = CreateCompletionFrame(rootRect, Mathf.Max(2.5f, 3.2f * safeScale));
        }

        private void Update()
        {
            if (completed)
            {
                Destroy(gameObject);
                return;
            }

            if (slotCenterProvider != null && rootRect != null)
            {
                rootRect.position = slotCenterProvider();
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (delayRemaining > 0f)
            {
                delayRemaining -= dt;
                return;
            }

            elapsed += dt;

            if (elapsed <= AnticipationDuration)
            {
                float aT = Mathf.Clamp01(elapsed / AnticipationDuration);
                SetOldDimAlpha(0.24f * aT);
                SetRevealHeight(0f);
                SetScanlineVisual(0f, aT);
                SetCompletionFrameAlpha(0f);
                if (rootRect != null)
                {
                    rootRect.localScale = Vector3.one;
                }

                return;
            }

            if (elapsed <= AnticipationDuration + WipeDuration)
            {
                float wT = Mathf.Clamp01((elapsed - AnticipationDuration) / WipeDuration);
                // 顺滑带力道的自下而上推进：前段干脆启动，中后段稳定收束至顶边
                float smooth = wT * wT * (3f - 2f * wT);
                float inv = 1f - wT;
                float outCubic = 1f - inv * inv * inv;
                float eased = Mathf.Lerp(smooth, outCubic, 0.35f);

                float revealH = cardHeight * eased;
                SetOldDimAlpha(Mathf.Lerp(0.24f, 0.34f, eased));
                SetRevealHeight(revealH);

                // 光带在中段最亮，逼近顶边最后 12% 顺滑收束
                float edgeFade = wT > 0.88f ? Mathf.Clamp01((1f - wT) / 0.12f) : 1f;
                SetScanlineVisual(revealH, edgeFade);
                SetCompletionFrameAlpha(0f);
                if (rootRect != null)
                {
                    rootRect.localScale = Vector3.one;
                }

                return;
            }

            float sT = Mathf.Clamp01((elapsed - AnticipationDuration - WipeDuration) / SettleDuration);
            SetRevealHeight(cardHeight);
            SetScanlineVisual(cardHeight, 0f);

            // 锁定瞬间微弹（1.045x -> 1.00x）+ 语义配色边框闪光淡出
            float popCurve = Mathf.Sin(sT * Mathf.PI);
            if (rootRect != null)
            {
                rootRect.localScale = Vector3.one * (1f + 0.045f * popCurve);
            }

            float frameFade = (1f - sT) * (1f - sT);
            SetCompletionFrameAlpha(frameColor.a * frameFade);

            if (elapsed >= TotalDuration)
            {
                if (rootRect != null)
                {
                    rootRect.localScale = Vector3.one;
                }

                Finish();
            }
        }

        private void SetOldDimAlpha(float alpha)
        {
            if (oldDimImage == null)
            {
                return;
            }

            Color c = oldDimImage.color;
            c.a = Mathf.Clamp01(alpha);
            oldDimImage.color = c;
        }

        private void SetRevealHeight(float height)
        {
            if (revealMaskRect != null)
            {
                revealMaskRect.sizeDelta = new Vector2(0f, Mathf.Clamp(height, 0f, cardHeight));
            }
        }

        private void SetScanlineVisual(float revealHeight, float strength)
        {
            float clampedStrength = Mathf.Clamp01(strength);
            if (scanLineRect != null)
            {
                scanLineRect.anchoredPosition = new Vector2(0f, Mathf.Clamp(revealHeight, 0f, cardHeight));
            }

            if (scanLineCoreImage != null)
            {
                Color c = coreColor;
                c.a = coreColor.a * clampedStrength;
                scanLineCoreImage.color = c;
            }

            if (scanTrailImage != null)
            {
                Color t = trailColor;
                t.a = trailColor.a * clampedStrength;
                scanTrailImage.color = t;
            }
        }

        private void SetCompletionFrameAlpha(float alpha)
        {
            if (completionFrameEdges == null)
            {
                return;
            }

            float a = Mathf.Clamp01(alpha);
            for (int i = 0; i < completionFrameEdges.Length; i++)
            {
                Image edge = completionFrameEdges[i];
                if (edge == null)
                {
                    continue;
                }

                Color c = frameColor;
                c.a = a;
                edge.color = c;
            }
        }

        private Image[] CreateCompletionFrame(RectTransform parent, float thickness)
        {
            Image[] edges = new Image[4];
            edges[0] = CreateEdge(parent, "FrameTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
            edges[1] = CreateEdge(parent, "FrameBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
            edges[2] = CreateEdge(parent, "FrameLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, thickness), new Vector2(thickness, -thickness));
            edges[3] = CreateEdge(parent, "FrameRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, thickness), new Vector2(0f, -thickness));
            return edges;
        }

        private Image CreateEdge(
            RectTransform parent,
            string edgeName,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            GameObject obj = new GameObject(edgeName, typeof(RectTransform), typeof(Image));
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Image img = obj.GetComponent<Image>();
            img.color = new Color(frameColor.r, frameColor.g, frameColor.b, 0f);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>生成 1×16 顶部最亮、向下柔和淡出的竖向渐变贴图，用于前沿覆写光带。</summary>
        private static Sprite GetVerticalTrailSprite()
        {
            if (cachedVerticalTrailSprite != null)
            {
                return cachedVerticalTrailSprite;
            }

            const int h = 16;
            Texture2D tex = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                name = "CardReplaceVerticalTrailTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            for (int y = 0; y < h; y++)
            {
                // y=0 为底边（完全透明），y=h-1 为顶边（紧贴扫线，最亮）
                float t = y / (float)(h - 1);
                float alpha = t * t;
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, alpha));
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            cachedVerticalTrailSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, 1f, h),
                new Vector2(0.5f, 0.5f),
                100f);
            cachedVerticalTrailSprite.name = "CardReplaceVerticalTrailSprite";
            return cachedVerticalTrailSprite;
        }

        private void Finish()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            Action cb = onCompletedCallback;
            onCompletedCallback = null;
            cb?.Invoke();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (!completed)
            {
                completed = true;
                Action cb = onCompletedCallback;
                onCompletedCallback = null;
                cb?.Invoke();
            }
        }
    }
}
