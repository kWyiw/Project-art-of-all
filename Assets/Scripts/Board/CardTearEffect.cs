using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 共享撕裂裂纹几何拓扑：预裂纹折线与撕开后的 4 块多边形碎片严格共用同一组顶点，
    /// 保证“悬停出现裂纹 → 松手沿裂纹撕开 → 碎片吸入指定撕毁栏”无缝衔接。
    /// 坐标系为归一化卡面坐标 u ∈ [0, 1]（左→右），v ∈ [0, 1]（下→上）。
    /// </summary>
    internal static class CardTearPattern
    {
        public static readonly Vector2 Junction = new Vector2(0.52f, 0.54f);

        // 主裂纹 A（左沿 → 中心交点 → 右沿）
        public static readonly Vector2[] CrackALeft =
        {
            new Vector2(0f, 0.58f),
            new Vector2(0.26f, 0.50f),
            Junction
        };

        public static readonly Vector2[] CrackARight =
        {
            new Vector2(1f, 0.36f),
            new Vector2(0.76f, 0.44f),
            Junction
        };

        // 交叉裂纹 B（上沿 → 中心交点 → 下沿）
        public static readonly Vector2[] CrackBTop =
        {
            new Vector2(0.44f, 1f),
            new Vector2(0.48f, 0.76f),
            Junction
        };

        public static readonly Vector2[] CrackBBottom =
        {
            new Vector2(0.64f, 0f),
            new Vector2(0.57f, 0.28f),
            Junction
        };

        // 分支细微裂纹（仅在预裂纹接近完整时浮现，增强撕裂张力）
        public static readonly Vector2[] MicroBranch1 =
        {
            new Vector2(0.26f, 0.50f),
            new Vector2(0.32f, 0.67f)
        };

        public static readonly Vector2[] MicroBranch2 =
        {
            new Vector2(0.76f, 0.44f),
            new Vector2(0.71f, 0.27f)
        };

        // 按顺时针顺序定义的 4 块严密无缝拼接碎片多边形
        public static readonly Vector2[][] ShardPolygons =
        {
            // 0: 左上片
            new[]
            {
                new Vector2(0f, 1f),
                new Vector2(0.44f, 1f),
                new Vector2(0.48f, 0.76f),
                Junction,
                new Vector2(0.26f, 0.50f),
                new Vector2(0f, 0.58f)
            },
            // 1: 右上片
            new[]
            {
                new Vector2(0.44f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0.36f),
                new Vector2(0.76f, 0.44f),
                Junction,
                new Vector2(0.48f, 0.76f)
            },
            // 2: 左下片
            new[]
            {
                new Vector2(0f, 0.58f),
                new Vector2(0.26f, 0.50f),
                Junction,
                new Vector2(0.57f, 0.28f),
                new Vector2(0.64f, 0f),
                new Vector2(0f, 0f)
            },
            // 3: 右下片
            new[]
            {
                Junction,
                new Vector2(0.76f, 0.44f),
                new Vector2(1f, 0.36f),
                new Vector2(1f, 0f),
                new Vector2(0.64f, 0f),
                new Vector2(0.57f, 0.28f)
            }
        };

        // 每块多边形上属于“撕裂内部裂口”的边索引（边 i 连接 poly[i] -> poly[(i+1)%n]）
        public static readonly int[][] ShardTearEdges =
        {
            new[] { 1, 2, 3, 4 },
            new[] { 2, 3, 4, 5 },
            new[] { 0, 1, 2, 3 },
            new[] { 0, 1, 4, 5 }
        };

        public static Vector2 ComputeCentroid(Vector2[] poly)
        {
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < poly.Length; i++)
            {
                sum += poly[i];
            }

            return poly.Length > 0 ? sum / poly.Length : new Vector2(0.5f, 0.5f);
        }
    }

    /// <summary>
    /// 拖动可撕毁卡牌进入撕毁区时，叠在卡面上的程序化裂纹预览（从边缘沿折线向中心蔓延，
    /// 随卡面一起受 CardPerspectiveEffect 3D 透视变换）。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CardCrackPreviewGraphic : MaskableGraphic
    {
        private static readonly Color CrackDarkColor = new Color(0.08f, 0.05f, 0.06f, 0.94f);
        private static readonly Color CrackGlowColor = new Color(1.00f, 0.34f, 0.28f, 0.92f);
        private static readonly Color CrackHighlightColor = new Color(1.00f, 0.94f, 0.88f, 0.88f);

        private float crackProgress;
        private float pulsePhase;

        public void SetCrackState(float progress, float pulse)
        {
            float clamped = Mathf.Clamp01(progress);
            bool active = clamped > 0.004f;
            if (!active && crackProgress <= 0.004f)
            {
                if (enabled)
                {
                    enabled = false;
                }

                return;
            }

            if (Mathf.Abs(clamped - crackProgress) < 0.002f &&
                Mathf.Abs(pulse - pulsePhase) < 0.04f)
            {
                return;
            }

            crackProgress = clamped;
            pulsePhase = pulse;
            if (enabled != active)
            {
                enabled = active;
            }

            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (crackProgress <= 0.004f)
            {
                return;
            }

            Rect r = rectTransform.rect;
            if (r.width <= 1f || r.height <= 1f)
            {
                return;
            }

            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(crackProgress * 1.4f));
            float pulse = 0.85f + 0.15f * Mathf.Sin(pulsePhase * 12f);
            float outerW = Mathf.Lerp(2.4f, 4.4f, crackProgress);
            float innerW = Mathf.Lerp(1.0f, 2.0f, crackProgress);

            Color dark = new Color(CrackDarkColor.r, CrackDarkColor.g, CrackDarkColor.b, CrackDarkColor.a * alpha);
            Color core = Color.Lerp(CrackGlowColor, CrackHighlightColor, 0.35f * pulse);
            core.a = CrackGlowColor.a * alpha * pulse;

            // 先绘暗墨裂口，再绘中心撕裂亮缝
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackALeft, crackProgress, outerW, dark);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackARight, crackProgress, outerW, dark);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackBTop, crackProgress, outerW * 0.92f, dark);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackBBottom, crackProgress, outerW * 0.92f, dark);

            DrawGrowingPolyline(vh, r, CardTearPattern.CrackALeft, crackProgress, innerW, core);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackARight, crackProgress, innerW, core);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackBTop, crackProgress, innerW * 0.9f, core);
            DrawGrowingPolyline(vh, r, CardTearPattern.CrackBBottom, crackProgress, innerW * 0.9f, core);

            if (crackProgress > 0.45f)
            {
                float branchT = Mathf.Clamp01((crackProgress - 0.45f) / 0.55f);
                DrawGrowingPolyline(vh, r, CardTearPattern.MicroBranch1, branchT, outerW * 0.65f, dark);
                DrawGrowingPolyline(vh, r, CardTearPattern.MicroBranch2, branchT, outerW * 0.65f, dark);
                DrawGrowingPolyline(vh, r, CardTearPattern.MicroBranch1, branchT, innerW * 0.55f, core);
                DrawGrowingPolyline(vh, r, CardTearPattern.MicroBranch2, branchT, innerW * 0.55f, core);
            }
        }

        private static void DrawGrowingPolyline(
            VertexHelper vh,
            Rect rect,
            Vector2[] uvPoints,
            float progress,
            float baseWidth,
            Color lineColor)
        {
            if (uvPoints == null || uvPoints.Length < 2 || progress <= 0.001f)
            {
                return;
            }

            int segCount = uvPoints.Length - 1;
            float scaled = progress * segCount;
            for (int seg = 0; seg < segCount; seg++)
            {
                float segT = Mathf.Clamp01(scaled - seg);
                if (segT <= 0.001f)
                {
                    break;
                }

                Vector2 p0 = UvToLocal(rect, uvPoints[seg]);
                Vector2 p1Full = UvToLocal(rect, uvPoints[seg + 1]);
                Vector2 p1 = Vector2.Lerp(p0, p1Full, segT);

                float w0 = baseWidth * Mathf.Lerp(1.0f, 0.55f, (float)seg / segCount);
                float w1 = baseWidth * Mathf.Lerp(1.0f, 0.22f, (seg + segT) / segCount);
                AddTaperedSegment(vh, p0, p1, w0, w1, lineColor);
            }
        }

        private static Vector2 UvToLocal(Rect r, Vector2 uv)
        {
            return new Vector2(
                r.xMin + uv.x * r.width,
                r.yMin + uv.y * r.height);
        }

        private static void AddTaperedSegment(
            VertexHelper vh,
            Vector2 a,
            Vector2 b,
            float widthA,
            float widthB,
            Color col)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.25f)
            {
                return;
            }

            Vector2 perp = new Vector2(-dir.y / len, dir.x / len);
            Vector2 ha = perp * (widthA * 0.5f);
            Vector2 hb = perp * (widthB * 0.5f);

            int start = vh.currentVertCount;
            Color32 c32 = col;
            vh.AddVert(a - ha, c32, Vector2.zero);
            vh.AddVert(a + ha, c32, Vector2.zero);
            vh.AddVert(b + hb, c32, Vector2.zero);
            vh.AddVert(b - hb, c32, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    /// <summary>撕裂快照：保存被撕毁卡牌释放瞬间的视觉与位姿信息。</summary>
    public struct CardTearSnapshot
    {
        public Vector3 CenterWorld;
        public float Width;
        public float Height;
        public float Scale;
        public Sprite ArtSprite;
        public Color ArtTint;
        public Color PlateColor;
        public Color FrameColor;
    }

    /// <summary>沿裂纹多边形裁切出的单块卡牌碎片 Graphic（精确映射原卡图 UV + 撕纸白边）。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CardTearShardGraphic : MaskableGraphic
    {
        private Texture textureRef;
        private Rect spriteUvRect = new Rect(0f, 0f, 1f, 1f);
        private Vector2[] polyUv;
        private int[] tearEdgeIndices;
        private Vector2 centroidUv;
        private float cardWidth;
        private float cardHeight;
        private Color tearEdgeColor = new Color(0.98f, 0.94f, 0.88f, 0.95f);

        public override Texture mainTexture => textureRef != null ? textureRef : s_WhiteTexture;

        public void Configure(
            Texture tex,
            Rect uvRect,
            Color tint,
            Vector2[] polygonUv,
            int[] tearEdges,
            Vector2 centroid,
            float width,
            float height)
        {
            textureRef = tex;
            spriteUvRect = uvRect;
            color = tint;
            polyUv = polygonUv;
            tearEdgeIndices = tearEdges;
            centroidUv = centroid;
            cardWidth = Mathf.Max(1f, width);
            cardHeight = Mathf.Max(1f, height);
            raycastTarget = false;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (polyUv == null || polyUv.Length < 3)
            {
                return;
            }

            Color32 mainCol = color;
            Vector2 centerPos = Vector2.zero;
            Vector2 centerTexUv = MapSpriteUv(centroidUv);

            int centerIdx = vh.currentVertCount;
            vh.AddVert(centerPos, mainCol, centerTexUv);

            int count = polyUv.Length;
            for (int i = 0; i < count; i++)
            {
                Vector2 localPos = new Vector2(
                    (polyUv[i].x - centroidUv.x) * cardWidth,
                    (polyUv[i].y - centroidUv.y) * cardHeight);
                vh.AddVert(localPos, mainCol, MapSpriteUv(polyUv[i]));
            }

            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                vh.AddTriangle(centerIdx, centerIdx + 1 + i, centerIdx + 1 + next);
            }

            // 沿内部裂口边缘追加一道锐利纸张撕边（在撕开瞬间极有“沿裂纹撕碎”的质感）
            if (tearEdgeIndices != null && tearEdgeIndices.Length > 0)
            {
                Color32 edgeCol = new Color(
                    tearEdgeColor.r,
                    tearEdgeColor.g,
                    tearEdgeColor.b,
                    tearEdgeColor.a * color.a);
                for (int e = 0; e < tearEdgeIndices.Length; e++)
                {
                    int idx = tearEdgeIndices[e];
                    if (idx < 0 || idx >= count)
                    {
                        continue;
                    }

                    int nextIdx = (idx + 1) % count;
                    Vector2 a = new Vector2(
                        (polyUv[idx].x - centroidUv.x) * cardWidth,
                        (polyUv[idx].y - centroidUv.y) * cardHeight);
                    Vector2 b = new Vector2(
                        (polyUv[nextIdx].x - centroidUv.x) * cardWidth,
                        (polyUv[nextIdx].y - centroidUv.y) * cardHeight);

                    Vector2 dir = b - a;
                    float len = dir.magnitude;
                    if (len < 0.5f)
                    {
                        continue;
                    }

                    // 往碎片内部偏移 2.4px 形成锯齿纸边
                    Vector2 mid = (a + b) * 0.5f;
                    Vector2 inward = (-mid).normalized;
                    Vector2 perp = new Vector2(-dir.y / len, dir.x / len);
                    if (Vector2.Dot(perp, inward) < 0f)
                    {
                        perp = -perp;
                    }

                    Vector2 off = perp * 2.4f;
                    int s = vh.currentVertCount;
                    vh.AddVert(a, edgeCol, Vector2.zero);
                    vh.AddVert(b, edgeCol, Vector2.zero);
                    vh.AddVert(b + off, edgeCol, Vector2.zero);
                    vh.AddVert(a + off, edgeCol, Vector2.zero);
                    vh.AddTriangle(s, s + 1, s + 2);
                    vh.AddTriangle(s, s + 2, s + 3);
                }
            }
        }

        private Vector2 MapSpriteUv(Vector2 uv)
        {
            return new Vector2(
                spriteUvRect.x + uv.x * spriteUvRect.width,
                spriteUvRect.y + uv.y * spriteUvRect.height);
        }
    }

    /// <summary>
    /// 播放完整撕毁特效：沿裂纹撕裂弹开 → 弧线旋涡吸纳进指定的左/右撕毁栏 → 撕毁栏脉冲与 +G 跳字 → 回调刷新 G 数值。
    /// </summary>
    public sealed class CardTearPlayback : MonoBehaviour
    {
        private const float SplitDuration = 0.19f;
        private const float SuctionDuration = 0.28f;
        private const float InPlaceCrackFlashDuration = 0.085f;
        private const float InPlaceScatterDuration = 0.42f;
        private const float ShardStagger = 0.025f;
        private const float ZonePulseDuration = 0.18f;
        private const float PopTextDuration = 0.55f;

        private struct ShardRuntime
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector3 StartLocalPos;
            public Vector3 SplitLocalPos;
            public Vector3 CurveCtrlOffset;
            public Vector2 ScatterVelocity;
            public float BaseScale;
            public float SplitAngleDeg;
            public float SuctionSpinDeg;
            public float Delay;
        }

        private RectTransform playbackRoot;
        private RectTransform targetZoneRect;
        private ShardRuntime[] shards;
        private CardCrackPreviewGraphic inPlaceCrackGraphic;
        private bool inPlaceShredMode;
        private Text refundPopText;
        private RectTransform refundPopRect;
        private Vector2 refundPopStartPos;
        private Action onAbsorbedCallback;
        private bool absorbedInvoked;
        private float elapsed;
        private float absorbTriggerTime;
        private float zonePulseElapsed = -1f;
        private float totalLifetime;

        public static CardTearSnapshot CaptureFromRect(RectTransform cardRect)
        {
            if (cardRect == null)
            {
                return default;
            }

            Image artImg = cardRect.Find("Art")?.GetComponent<Image>();
            Image plateImg = cardRect.GetComponent<Image>();
            Rect r = cardRect.rect;
            Vector3 centerWorld = cardRect.TransformPoint(new Vector3(r.center.x, r.center.y, 0f));
            return new CardTearSnapshot
            {
                CenterWorld = centerWorld,
                Width = Mathf.Max(40f, r.width),
                Height = Mathf.Max(50f, r.height),
                Scale = Mathf.Max(0.5f, cardRect.localScale.x),
                ArtSprite = artImg != null ? artImg.sprite : null,
                ArtTint = artImg != null ? artImg.color : Color.white,
                PlateColor = plateImg != null ? plateImg.color : Color.white,
                FrameColor = Color.white
            };
        }

        /// <summary>
        /// 原地撕碎动画（用于非拖入撕毁栏的删牌效果，如粉碎机/日内瓦自由港/战斗内自删）：
        /// 卡面瞬间闪现裂纹 → 沿裂纹裂成 4 块碎片向四周崩散下坠并淡出。
        /// </summary>
        public static CardTearPlayback SpawnInPlaceShred(
            RectTransform overlayLayer,
            in CardTearSnapshot snapshot,
            Font font = null,
            int bonusShards = 0)
        {
            if (overlayLayer == null)
            {
                return null;
            }

            GameObject rootObj = new GameObject("CardInPlaceShredPlayback", typeof(RectTransform));
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.SetParent(overlayLayer, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.SetAsLastSibling();

            CardTearPlayback playback = rootObj.AddComponent<CardTearPlayback>();
            playback.inPlaceShredMode = true;
            playback.Initialize(rootRect, snapshot, null, font, bonusShards, null);
            return playback;
        }

        public static CardTearPlayback Spawn(
            RectTransform floatingLayer,
            in CardTearSnapshot snapshot,
            RectTransform targetSellZone,
            Font font,
            int refundShards,
            Action onAbsorbed)
        {
            if (floatingLayer == null)
            {
                onAbsorbed?.Invoke();
                return null;
            }

            GameObject rootObj = new GameObject("CardTearPlayback", typeof(RectTransform));
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.SetParent(floatingLayer, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.SetAsLastSibling();

            CardTearPlayback playback = rootObj.AddComponent<CardTearPlayback>();
            playback.Initialize(rootRect, snapshot, targetSellZone, font, refundShards, onAbsorbed);
            return playback;
        }

        private void Initialize(
            RectTransform rootRect,
            in CardTearSnapshot snapshot,
            RectTransform targetSellZone,
            Font font,
            int refundShards,
            Action onAbsorbed)
        {
            playbackRoot = rootRect;
            targetZoneRect = targetSellZone;
            onAbsorbedCallback = onAbsorbed;

            Texture artTex = null;
            Rect uvRect = new Rect(0f, 0f, 1f, 1f);
            Color shardTint = snapshot.PlateColor;
            if (snapshot.ArtSprite != null && snapshot.ArtSprite.texture != null)
            {
                artTex = snapshot.ArtSprite.texture;
                Rect tr = snapshot.ArtSprite.textureRect;
                uvRect = new Rect(
                    tr.x / Mathf.Max(1f, artTex.width),
                    tr.y / Mathf.Max(1f, artTex.height),
                    tr.width / Mathf.Max(1f, artTex.width),
                    tr.height / Mathf.Max(1f, artTex.height));
                shardTint = snapshot.ArtTint.a > 0.01f ? snapshot.ArtTint : Color.white;
            }

            Vector3 cardCenterLocal = playbackRoot.InverseTransformPoint(snapshot.CenterWorld);
            float scale = Mathf.Max(0.5f, snapshot.Scale);
            int count = CardTearPattern.ShardPolygons.Length;
            shards = new ShardRuntime[count];

            float[] spinDir = { -1f, 1f, 1f, -1f };
            for (int i = 0; i < count; i++)
            {
                Vector2[] poly = CardTearPattern.ShardPolygons[i];
                Vector2 centroid = CardTearPattern.ComputeCentroid(poly);
                Vector2 offsetFromCenter = new Vector2(
                    (centroid.x - 0.5f) * snapshot.Width * scale,
                    (centroid.y - 0.5f) * snapshot.Height * scale);
                Vector3 startLocal = cardCenterLocal + new Vector3(offsetFromCenter.x, offsetFromCenter.y, 0f);

                // 沿碎片质心背离裂纹交点的方向爆裂撕开
                Vector2 outDir = (centroid - CardTearPattern.Junction);
                if (outDir.sqrMagnitude < 0.0001f)
                {
                    outDir = new Vector2(i % 2 == 0 ? -1f : 1f, i < 2 ? 1f : -1f);
                }
                outDir.Normalize();

                float kickDist = (inPlaceShredMode ? 48f : 36f) + (i % 2) * 12f;
                Vector3 splitLocal = startLocal + new Vector3(outDir.x * kickDist, outDir.y * kickDist, 0f);
                Vector2 perp = new Vector2(-outDir.y, outDir.x) * (spinDir[i] * 54f);
                Vector2 scatterVel = new Vector2(
                    outDir.x * (140f + (i % 2) * 40f),
                    outDir.y * (110f + (i < 2 ? 45f : -10f)) + 30f);

                GameObject shardObj = new GameObject(
                    "TearShard_" + i,
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(CanvasGroup),
                    typeof(CardTearShardGraphic));
                RectTransform shardRect = shardObj.GetComponent<RectTransform>();
                shardRect.SetParent(playbackRoot, false);
                shardRect.anchorMin = new Vector2(0.5f, 0.5f);
                shardRect.anchorMax = new Vector2(0.5f, 0.5f);
                shardRect.pivot = new Vector2(0.5f, 0.5f);
                shardRect.sizeDelta = new Vector2(snapshot.Width, snapshot.Height);
                shardRect.localPosition = startLocal;
                shardRect.localScale = Vector3.one * scale;

                CardTearShardGraphic graphic = shardObj.GetComponent<CardTearShardGraphic>();
                graphic.Configure(
                    artTex,
                    uvRect,
                    shardTint,
                    poly,
                    CardTearPattern.ShardTearEdges[i],
                    centroid,
                    snapshot.Width,
                    snapshot.Height);

                shards[i] = new ShardRuntime
                {
                    Rect = shardRect,
                    Group = shardObj.GetComponent<CanvasGroup>(),
                    StartLocalPos = startLocal,
                    SplitLocalPos = splitLocal,
                    CurveCtrlOffset = new Vector3(perp.x, perp.y, 0f),
                    ScatterVelocity = scatterVel,
                    BaseScale = scale,
                    SplitAngleDeg = spinDir[i] * (20f + i * 3.5f),
                    SuctionSpinDeg = spinDir[i] * (190f + i * 28f),
                    Delay = i * ShardStagger
                };
            }

            if (inPlaceShredMode)
            {
                GameObject crackObj = new GameObject(
                    "InPlaceCrackFlash",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(CardCrackPreviewGraphic));
                RectTransform crackRect = crackObj.GetComponent<RectTransform>();
                crackRect.SetParent(playbackRoot, false);
                crackRect.anchorMin = new Vector2(0.5f, 0.5f);
                crackRect.anchorMax = new Vector2(0.5f, 0.5f);
                crackRect.pivot = new Vector2(0.5f, 0.5f);
                crackRect.sizeDelta = new Vector2(snapshot.Width, snapshot.Height);
                crackRect.localPosition = cardCenterLocal;
                crackRect.localScale = Vector3.one * scale;
                inPlaceCrackGraphic = crackObj.GetComponent<CardCrackPreviewGraphic>();
                inPlaceCrackGraphic.raycastTarget = false;
                inPlaceCrackGraphic.SetCrackState(0.05f, 0f);
            }

            // 预创建 +N G 轻跳字，在碎片被吸进指定撕毁栏的瞬间弹出
            if (font != null && refundShards > 0)
            {
                GameObject popObj = new GameObject("TearRefundPop", typeof(RectTransform), typeof(Text), typeof(Outline));
                refundPopRect = popObj.GetComponent<RectTransform>();
                refundPopRect.SetParent(playbackRoot, false);
                refundPopRect.anchorMin = new Vector2(0.5f, 0.5f);
                refundPopRect.anchorMax = new Vector2(0.5f, 0.5f);
                refundPopRect.pivot = new Vector2(0.5f, 0.5f);
                refundPopRect.sizeDelta = new Vector2(120f, 34f);

                refundPopText = popObj.GetComponent<Text>();
                refundPopText.font = font;
                refundPopText.fontSize = 22;
                refundPopText.fontStyle = FontStyle.Bold;
                refundPopText.alignment = TextAnchor.MiddleCenter;
                refundPopText.text = string.Concat("+", refundShards.ToString(), " G");
                refundPopText.color = new Color(0.97f, 0.78f, 0.06f, 0f);
                refundPopText.raycastTarget = false;

                Outline outline = popObj.GetComponent<Outline>();
                outline.effectColor = new Color(0.07f, 0.08f, 0.10f, 0.95f);
                outline.effectDistance = new Vector2(1.6f, -1.6f);
                popObj.SetActive(false);
            }

            if (inPlaceShredMode)
            {
                absorbTriggerTime = InPlaceCrackFlashDuration;
                totalLifetime = InPlaceCrackFlashDuration + InPlaceScatterDuration + 0.08f;
                if (refundPopRect != null && refundPopText != null)
                {
                    refundPopStartPos = new Vector2(cardCenterLocal.x, cardCenterLocal.y + 12f);
                    refundPopRect.localPosition = new Vector3(refundPopStartPos.x, refundPopStartPos.y, 0f);
                    refundPopRect.gameObject.SetActive(true);
                    totalLifetime = Mathf.Max(totalLifetime, InPlaceCrackFlashDuration + PopTextDuration + 0.05f);
                }
            }
            else
            {
                absorbTriggerTime = SplitDuration + SuctionDuration + (count - 1) * ShardStagger * 0.55f;
                totalLifetime = absorbTriggerTime + PopTextDuration + 0.05f;
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            if (inPlaceShredMode)
            {
                UpdateInPlaceShred(dt);
                return;
            }

            Vector3 targetLocal = ComputeTargetZoneCenterLocal();

            for (int i = 0; i < shards.Length; i++)
            {
                ShardRuntime s = shards[i];
                if (s.Rect == null)
                {
                    continue;
                }

                if (elapsed <= SplitDuration)
                {
                    float t = Mathf.Clamp01(elapsed / SplitDuration);
                    float inv = 1f - t;
                    float eased = 1f - inv * inv * inv;
                    s.Rect.localPosition = Vector3.Lerp(s.StartLocalPos, s.SplitLocalPos, eased);
                    float popScale = s.BaseScale * (1f + 0.06f * Mathf.Sin(t * Mathf.PI));
                    s.Rect.localScale = Vector3.one * popScale;
                    s.Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, s.SplitAngleDeg, eased));
                    if (s.Group != null)
                    {
                        s.Group.alpha = 1f;
                    }
                }
                else
                {
                    float sucTime = elapsed - SplitDuration - s.Delay;
                    if (sucTime <= 0f)
                    {
                        continue;
                    }

                    float t = Mathf.Clamp01(sucTime / SuctionDuration);
                    // 加速吸入感（Quadratic Ease-In 叠加平滑旋涡弧线）
                    float easeIn = t * t * (0.4f + 0.6f * t);
                    Vector3 ctrl = (s.SplitLocalPos + targetLocal) * 0.5f + s.CurveCtrlOffset;
                    Vector3 p01 = Vector3.Lerp(s.SplitLocalPos, ctrl, easeIn);
                    Vector3 p12 = Vector3.Lerp(ctrl, targetLocal, easeIn);
                    s.Rect.localPosition = Vector3.Lerp(p01, p12, easeIn);

                    float sc = Mathf.Lerp(s.BaseScale, 0.08f, easeIn);
                    s.Rect.localScale = Vector3.one * sc;
                    s.Rect.localRotation = Quaternion.Euler(
                        0f,
                        0f,
                        s.SplitAngleDeg + s.SuctionSpinDeg * easeIn);

                    if (s.Group != null)
                    {
                        s.Group.alpha = t < 0.72f
                            ? 1f
                            : Mathf.Clamp01(1f - (t - 0.72f) / 0.28f);
                    }

                    if (t >= 1f && s.Rect.gameObject.activeSelf)
                    {
                        s.Rect.gameObject.SetActive(false);
                    }
                }
            }

            if (!absorbedInvoked && elapsed >= absorbTriggerTime)
            {
                TriggerAbsorbed(targetLocal);
            }

            if (zonePulseElapsed >= 0f)
            {
                zonePulseElapsed += dt;
                float pt = Mathf.Clamp01(zonePulseElapsed / ZonePulseDuration);
                if (targetZoneRect != null)
                {
                    float bump = 1f + 0.075f * Mathf.Sin(pt * Mathf.PI);
                    targetZoneRect.localScale = new Vector3(bump, bump, 1f);
                    if (pt >= 1f)
                    {
                        targetZoneRect.localScale = Vector3.one;
                        zonePulseElapsed = -1f;
                    }
                }
                else
                {
                    zonePulseElapsed = -1f;
                }
            }

            if (absorbedInvoked && refundPopRect != null && refundPopText != null)
            {
                float popT = Mathf.Clamp01((elapsed - absorbTriggerTime) / PopTextDuration);
                float rise = (1f - (1f - popT) * (1f - popT)) * 46f;
                refundPopRect.localPosition = new Vector3(refundPopStartPos.x, refundPopStartPos.y + rise, 0f);
                float popAlpha = popT < 0.2f
                    ? popT / 0.2f
                    : (popT > 0.65f ? 1f - (popT - 0.65f) / 0.35f : 1f);
                Color c = refundPopText.color;
                c.a = Mathf.Clamp01(popAlpha);
                refundPopText.color = c;
            }

            if (elapsed >= totalLifetime)
            {
                Destroy(gameObject);
            }
        }

        private void UpdateInPlaceShred(float dt)
        {
            if (elapsed <= InPlaceCrackFlashDuration)
            {
                float ct = Mathf.Clamp01(elapsed / InPlaceCrackFlashDuration);
                inPlaceCrackGraphic?.SetCrackState(ct, elapsed * 4f);
                return;
            }

            if (inPlaceCrackGraphic != null && inPlaceCrackGraphic.gameObject.activeSelf)
            {
                inPlaceCrackGraphic.gameObject.SetActive(false);
            }

            if (!absorbedInvoked)
            {
                absorbedInvoked = true;
            }

            float scatterT = Mathf.Clamp01((elapsed - InPlaceCrackFlashDuration) / InPlaceScatterDuration);
            float tSec = Mathf.Max(0f, elapsed - InPlaceCrackFlashDuration);
            for (int i = 0; i < shards.Length; i++)
            {
                ShardRuntime s = shards[i];
                if (s.Rect == null)
                {
                    continue;
                }

                // 沿裂纹法线向外撕裂弹散 + 轻重力下坠旋转淡出
                float gravityY = -260f * tSec * tSec;
                float drag = 1f - 0.35f * scatterT;
                Vector3 pos = s.StartLocalPos + new Vector3(
                    s.ScatterVelocity.x * tSec * drag,
                    s.ScatterVelocity.y * tSec * drag + gravityY,
                    0f);
                s.Rect.localPosition = pos;

                float sc = s.BaseScale * Mathf.Lerp(1.04f, 0.68f, scatterT);
                s.Rect.localScale = Vector3.one * sc;
                s.Rect.localRotation = Quaternion.Euler(0f, 0f, s.SplitAngleDeg * 2.4f * scatterT);
                if (s.Group != null)
                {
                    s.Group.alpha = scatterT < 0.35f
                        ? 1f
                        : Mathf.Clamp01(1f - (scatterT - 0.35f) / 0.65f);
                }
            }

            if (refundPopRect != null && refundPopText != null)
            {
                float popT = Mathf.Clamp01((elapsed - InPlaceCrackFlashDuration) / PopTextDuration);
                float rise = (1f - (1f - popT) * (1f - popT)) * 44f;
                refundPopRect.localPosition = new Vector3(refundPopStartPos.x, refundPopStartPos.y + rise, 0f);
                float popAlpha = popT < 0.2f
                    ? popT / 0.2f
                    : (popT > 0.65f ? 1f - (popT - 0.65f) / 0.35f : 1f);
                Color c = refundPopText.color;
                c.a = Mathf.Clamp01(popAlpha);
                refundPopText.color = c;
            }

            if (elapsed >= totalLifetime)
            {
                Destroy(gameObject);
            }
        }

        private void TriggerAbsorbed(Vector3 targetLocal)
        {
            absorbedInvoked = true;
            zonePulseElapsed = 0f;

            if (refundPopRect != null && refundPopText != null)
            {
                refundPopStartPos = new Vector2(targetLocal.x, targetLocal.y + 12f);
                refundPopRect.localPosition = new Vector3(refundPopStartPos.x, refundPopStartPos.y, 0f);
                refundPopRect.gameObject.SetActive(true);
            }

            Action cb = onAbsorbedCallback;
            onAbsorbedCallback = null;
            cb?.Invoke();
        }

        private Vector3 ComputeTargetZoneCenterLocal()
        {
            if (targetZoneRect == null || playbackRoot == null)
            {
                return Vector3.zero;
            }

            Vector3 zoneCenterWorld = targetZoneRect.TransformPoint(targetZoneRect.rect.center);
            return playbackRoot.InverseTransformPoint(zoneCenterWorld);
        }

        private void OnDestroy()
        {
            if (targetZoneRect != null)
            {
                targetZoneRect.localScale = Vector3.one;
            }

            if (!absorbedInvoked)
            {
                absorbedInvoked = true;
                Action cb = onAbsorbedCallback;
                onAbsorbedCallback = null;
                cb?.Invoke();
            }
        }
    }
}
