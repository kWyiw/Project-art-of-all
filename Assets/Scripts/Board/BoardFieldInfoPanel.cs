using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 场地信息卡（§2.1）：常驻左上角，显示地图名、当前轮次/手数、本局全场规则。
    /// 场地事件层还没接进来，这里先把"每 N 轮全员发牌"这类固定规则摆出来，
    /// 后续 <c>MatchState</c> 有了事件列表，直接往 <see cref="eventLine"/> 上叠。
    /// </summary>
    public sealed class BoardFieldInfoPanel : MonoBehaviour
    {
        private const float PanelWidth = 360f;
        private const float PanelHeight = 158f;
        private const float Margin = 16f;
        private const float Top = 222f;

        private static readonly Color PanelColor = new Color(0.04f, 0.07f, 0.08f, 0.78f);
        private static readonly Color BrassColor = new Color(0.94f, 0.74f, 0.32f, 1f);
        private static readonly Color TextColor = new Color(0.90f, 0.91f, 0.87f, 1f);
        private static readonly Color MutedColor = new Color(0.66f, 0.68f, 0.66f, 1f);

        [SerializeField] private Text titleLabel;
        [SerializeField] private Text turnLabel;
        [SerializeField] private Text ruleLabel;
        [SerializeField] private Text normaLabel;
        [SerializeField] private Text hintLabel;

        public static BoardFieldInfoPanel Create(RectTransform parent, Font font)
        {
            GameObject panelObject = BoardHudOverlayFactory.CreateBar(
                parent,
                "BoardFieldInfoPanel",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(Margin, -Top - PanelHeight),
                new Vector2(Margin + PanelWidth, -Top),
                PanelColor);

            BoardFieldInfoPanel panel = panelObject.AddComponent<BoardFieldInfoPanel>();
            panel.Build(font);
            return panel;
        }

        private void Build(Font font)
        {
            titleLabel = BoardHudOverlayFactory.CreateText(
                transform, "Title", "场地 · —", font, 16, FontStyle.Bold,
                new Vector2(12f, -8f), new Vector2(PanelWidth - 24f, 22f), TextAnchor.UpperLeft);
            titleLabel.color = BrassColor;

            turnLabel = BoardHudOverlayFactory.CreateText(
                transform, "Turn", "第 1 轮 · 第 1 回合", font, 13, FontStyle.Normal,
                new Vector2(12f, -32f), new Vector2(PanelWidth - 24f, 20f), TextAnchor.UpperLeft);
            turnLabel.color = TextColor;

            ruleLabel = BoardHudOverlayFactory.CreateText(
                transform, "Rules", string.Empty, font, 12, FontStyle.Normal,
                new Vector2(12f, -56f), new Vector2(PanelWidth - 24f, 62f), TextAnchor.UpperLeft);
            ruleLabel.color = MutedColor;
            ruleLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            ruleLabel.lineSpacing = 1.14f;

            normaLabel = BoardHudOverlayFactory.CreateText(
                transform, "Norma", "你的目标：—", font, 12, FontStyle.Normal,
                new Vector2(12f, -120f), new Vector2(PanelWidth - 24f, 18f), TextAnchor.UpperLeft);
            normaLabel.color = TextColor;

            hintLabel = BoardHudOverlayFactory.CreateText(
                transform, "Hint", "鼠标悬停地块查看效果", font, 11, FontStyle.Normal,
                new Vector2(12f, -138f), new Vector2(PanelWidth - 24f, 16f), TextAnchor.UpperLeft);
            hintLabel.color = MutedColor;
        }

        /// <summary>每次状态刷新都调；只改文本，不重建对象。</summary>
        public void Refresh(MatchState state, string mapName, int humanPlayerId, int? humanWinsOverride = null)
        {
            if (state == null)
            {
                return;
            }

            if (titleLabel != null)
            {
                titleLabel.text = "场地 · " + (string.IsNullOrEmpty(mapName) ? "未知地图" : mapName);
            }

            if (turnLabel != null)
            {
                turnLabel.text = state.IsEndgameActive
                    ? "第 ?? 轮 · 第 ?? 回合"
                    : ("第 " + state.RoundNumber + " 轮 · 第 " + state.TurnNumber + " 回合");
            }

            if (ruleLabel != null)
            {
                ruleLabel.text = state.IsEndgameActive
                    ? "怪物阶段：?\n全棋盘已异变为「?」地块\n6 级玩家踏入「?」将直面「???」（40 秒限时战斗）"
                    : "怪物阶段：" + MonsterPhaseLabel(state.MonsterPhase) + "\n" +
                      "每 " + MatchController.GlobalGrantInterval + " 轮：全员各得 " +
                      MatchController.GlobalShardGrant + " 碎片\n" +
                      "任意玩家到 4 级：进入后期，所有怪物恒为首领";
            }

            if (normaLabel != null)
            {
                MatchPlayerState human = state.Players.FirstOrDefault(
                    player => player.Id == humanPlayerId);
                if (human == null)
                {
                    normaLabel.text = "你的目标：—";
                }
                else
                {
                    if (human.Level >= 6)
                    {
                        normaLabel.text = "升级条件：已满级";
                    }
                    else
                    {
                        int target = NormaRules.GetThreshold(human.Level, human.Norma);
                        int wins = humanWinsOverride ?? human.Wins;
                        int current = human.Norma == NormaType.Shard
                            ? human.Shards
                            : wins;
                        normaLabel.text = string.Concat(
                            "升级条件：",
                            human.Norma == NormaType.Shard ? "碎片 " : "胜场 ",
                            current.ToString(),
                            "/",
                            target.ToString(),
                            "（Lv.",
                            human.Level.ToString(),
                            " → Lv.",
                            (human.Level + 1).ToString(),
                            "）");
                    }
                }
            }
        }

        private static string MonsterPhaseLabel(MonsterPhase phase)
        {
            switch (phase)
            {
                case MonsterPhase.Mid:
                    return "② 中期";
                case MonsterPhase.Late:
                    return "③ 后期";
                default:
                    return "① 早期";
            }
        }
    }

    /// <summary>
    /// 地块悬停说明（§2.1）：用相机射线精确命中棋盘 3D 地块（兼容带碰撞体与动态棋盘），
    /// 并按右上角按钮的白底黑框阴影风格展示当前地块信息。
    /// </summary>
    public class BoardTileTooltip : MonoBehaviour
    {
        private const float MaxWidth = 320f;
        private const float PaddingX = 14f;
        private const float PaddingTop = 12f;
        private const float TitleHeight = 24f;
        private const float SwatchSize = 10f;
        private const float SwatchGap = 8f;
        private const float DividerGap = 6f;
        private const float BodyTopGap = 8f;
        private const float PaddingBottom = 12f;
        private const int TitleSize = 17;
        private const int BodySize = 13;
        private const float CursorOffsetX = 18f;
        private const float CursorOffsetY = -18f;
        private const float TileAnchorGapY = 26f;
        private const float EdgeMargin = 12f;
        private const float RaycastMaxDistance = 1000f;
        private const float TopNormalThreshold = 0.9f;
        private const float HoverDwellDelay = 0.38f;
        private const float SwitchTileDelay = 0.14f;
        private const float FadeInDuration = 0.18f;
        private const float FadeOutDuration = 0.12f;
        private const float EnterRiseOffsetY = 12f;
        private const float EnterStartScale = 0.96f;

        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color BodyColor = new Color(0.24f, 0.27f, 0.32f, 1f);
        private static readonly Color DividerColor = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color DropShadowColor = new Color(0f, 0f, 0f, 0.35f);

        [SerializeField] private RectTransform root;
        [SerializeField] private RectTransform canvasRect;
        [SerializeField] private Text titleLabel;
        [SerializeField] private Text bodyLabel;
        [SerializeField] private CanvasGroup group;
        private BoardGameplayController gameplay;
        private static readonly RaycastHit[] RaycastBuffer = new RaycastHit[64];
        private static readonly string[] HomePlayerTitles =
        {
            "家 · P1",
            "家 · P2",
            "家 · P3",
            "家 · P4"
        };

        private readonly Dictionary<Collider, BoardTileView> tileByCollider =
            new Dictionary<Collider, BoardTileView>(64);
        private BoardGameplayController cachedTileSource;
        private int cachedTileCount = -1;
        private BoardTileView lastShownTile;
        private BoardTileView hoverCandidateTile;
        private float hoverDwellTimer;
        private bool lastIsEndgame;
        private bool lastBossEncounter;
        private Vector2 anchoredBasePosition;
        private float fadeProgress;
        private bool targetVisible;

        private Image tileSwatch;
        private Canvas parentCanvas;
        private bool styleApplied;
        private bool visible;

        public static BoardTileTooltip Create(RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject(
                "BoardTileTooltip",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow),
                typeof(CanvasGroup));
            rootObject.transform.SetParent(parent, false);

            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(MaxWidth, 84f);

            BoardTileTooltip tooltip =
                rootObject.AddComponent<BoardTileTooltipSceneView>();
            tooltip.root = rect;
            tooltip.canvasRect = parent;
            tooltip.group = rootObject.GetComponent<CanvasGroup>();
            tooltip.group.alpha = 0f;
            tooltip.group.blocksRaycasts = false;
            tooltip.group.interactable = false;
            tooltip.Build(font);
            tooltip.ApplyArknightsStyle();
            return tooltip;
        }

        private void Awake()
        {
            ApplyArknightsStyle();
        }

        private void Build(Font font)
        {
            titleLabel = BoardHudOverlayFactory.CreateText(
                transform, "Title", "地块", font, TitleSize, FontStyle.Bold,
                new Vector2(PaddingX + SwatchSize + SwatchGap, -PaddingTop),
                new Vector2(MaxWidth - PaddingX * 2f - SwatchSize - SwatchGap, TitleHeight),
                TextAnchor.MiddleLeft);

            bodyLabel = BoardHudOverlayFactory.CreateText(
                transform, "Body", string.Empty, font, BodySize, FontStyle.Normal,
                new Vector2(PaddingX, -(PaddingTop + TitleHeight + DividerGap + BodyTopGap)),
                new Vector2(MaxWidth - PaddingX * 2f, 40f), TextAnchor.UpperLeft);
        }

        public void Bind(BoardGameplayController controller)
        {
            gameplay = controller;
            cachedTileSource = null;
            cachedTileCount = -1;
            tileByCollider.Clear();
            ApplyArknightsStyle();
        }

        public void ApplyArknightsStyle()
        {
            if (root == null)
            {
                root = GetComponent<RectTransform>();
            }

            if (root == null)
            {
                return;
            }

            if (canvasRect == null && transform.parent is RectTransform parentRect)
            {
                canvasRect = parentRect;
            }

            parentCanvas = canvasRect != null
                ? canvasRect.GetComponentInParent<Canvas>()
                : GetComponentInParent<Canvas>();

            Image bg = GetComponent<Image>();
            if (bg != null)
            {
                bg.color = Color.white;
                bg.raycastTarget = false;
            }

            Outline border = GetComponent<Outline>();
            if (border == null)
            {
                border = gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }

            border.effectColor = InkBlack;
            border.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }

            shadow.effectColor = DropShadowColor;
            shadow.effectDistance = new Vector2(5f, -6f);

            Transform headerTransform = transform.Find("HeaderBar");
            if (headerTransform != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(headerTransform.gameObject);
                }
                else
                {
                    DestroyImmediate(headerTransform.gameObject);
                }
            }

            Transform swatchTransform = transform.Find("TileSwatch");
            if (swatchTransform == null)
            {
                GameObject swatchObj = new GameObject(
                    "TileSwatch",
                    typeof(RectTransform),
                    typeof(Image));
                swatchObj.transform.SetParent(transform, false);
                swatchTransform = swatchObj.transform;
            }

            RectTransform swatchRect = swatchTransform as RectTransform;
            if (swatchRect != null)
            {
                swatchRect.anchorMin = new Vector2(0f, 1f);
                swatchRect.anchorMax = new Vector2(0f, 1f);
                swatchRect.pivot = new Vector2(0f, 1f);
                swatchRect.anchoredPosition = new Vector2(
                    PaddingX,
                    -(PaddingTop + (TitleHeight - SwatchSize) * 0.5f));
                swatchRect.sizeDelta = new Vector2(SwatchSize, SwatchSize);
            }

            tileSwatch = swatchTransform.GetComponent<Image>();
            if (tileSwatch != null)
            {
                tileSwatch.raycastTarget = false;
            }

            Transform dividerTransform = transform.Find("Divider");
            if (dividerTransform == null)
            {
                GameObject divider = BoardHudOverlayFactory.CreateBar(
                    transform,
                    "Divider",
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(PaddingX, -(PaddingTop + TitleHeight + DividerGap + 1f)),
                    new Vector2(-PaddingX, -(PaddingTop + TitleHeight + DividerGap)),
                    DividerColor);
                dividerTransform = divider.transform;
            }
            else if (dividerTransform is RectTransform dividerRect)
            {
                dividerRect.anchoredPosition = Vector2.zero;
                dividerRect.offsetMin = new Vector2(
                    PaddingX,
                    -(PaddingTop + TitleHeight + DividerGap + 1f));
                dividerRect.offsetMax = new Vector2(
                    -PaddingX,
                    -(PaddingTop + TitleHeight + DividerGap));
            }

            if (titleLabel != null)
            {
                titleLabel.color = InkBlack;
                titleLabel.fontSize = TitleSize;
                titleLabel.fontStyle = FontStyle.Bold;
                titleLabel.alignment = TextAnchor.MiddleLeft;
                titleLabel.raycastTarget = false;
                RectTransform titleRect = titleLabel.rectTransform;
                titleRect.anchorMin = new Vector2(0f, 1f);
                titleRect.anchorMax = new Vector2(1f, 1f);
                titleRect.pivot = new Vector2(0f, 1f);
                titleRect.anchoredPosition = new Vector2(
                    PaddingX + SwatchSize + SwatchGap,
                    -PaddingTop);
                titleRect.sizeDelta = new Vector2(
                    -(PaddingX * 2f + SwatchSize + SwatchGap),
                    TitleHeight);
            }

            if (bodyLabel != null)
            {
                bodyLabel.color = BodyColor;
                bodyLabel.fontSize = BodySize;
                bodyLabel.fontStyle = FontStyle.Normal;
                bodyLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
                bodyLabel.verticalOverflow = VerticalWrapMode.Overflow;
                bodyLabel.lineSpacing = 1.18f;
                bodyLabel.alignment = TextAnchor.UpperLeft;
                bodyLabel.raycastTarget = false;
                RectTransform bodyRect = bodyLabel.rectTransform;
                bodyRect.anchorMin = new Vector2(0f, 1f);
                bodyRect.anchorMax = new Vector2(0f, 1f);
                bodyRect.pivot = new Vector2(0f, 1f);
                bodyRect.anchoredPosition = new Vector2(
                    PaddingX,
                    -(PaddingTop + TitleHeight + DividerGap + BodyTopGap));
                bodyRect.sizeDelta = new Vector2(MaxWidth - PaddingX * 2f, 40f);
            }

            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0f, 1f);
            if (!styleApplied)
            {
                root.sizeDelta = new Vector2(MaxWidth, 84f);
                styleApplied = true;
            }
        }

        private void Update()
        {
            if (gameplay == null)
            {
                HideImmediate();
                return;
            }

            if (CardTooltipHost.IsShownAny || gameplay.IsCardBandDragging)
            {
                // 正在查看卡牌详情或拖拽卡牌时互斥隐藏地块说明，避免两张介绍卡同屏重叠抢焦。
                HideImmediate();
                return;
            }

            if (Input.GetMouseButton(0) || Input.GetMouseButton(1))
            {
                hoverCandidateTile = null;
                hoverDwellTimer = 0f;
                BeginHide();
                TickFadeAnimation(Time.unscaledDeltaTime, Camera.main);
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                // 指针在 HUD 面板/卡槽带上时不出地块说明，否则会跟面板叠在一起。
                hoverCandidateTile = null;
                hoverDwellTimer = 0f;
                BeginHide();
                TickFadeAnimation(Time.unscaledDeltaTime, Camera.main);
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                HideImmediate();
                return;
            }

            if (!TryFindTileAt(camera, out BoardTileView tile))
            {
                hoverCandidateTile = null;
                hoverDwellTimer = 0f;
                BeginHide();
                TickFadeAnimation(Time.unscaledDeltaTime, camera);
                return;
            }

            // 驻留延迟判定：冷启动需在同一地块停留 HoverDwellDelay 才弹出，快速划过棋盘零闪烁；
            // 已显示状态下切到相邻地块使用较短 SwitchTileDelay 顺滑过渡。
            if (tile != hoverCandidateTile)
            {
                hoverCandidateTile = tile;
                hoverDwellTimer = 0f;
            }
            else if (tile != lastShownTile || !targetVisible)
            {
                hoverDwellTimer += Time.unscaledDeltaTime;
            }

            if (tile == lastShownTile && targetVisible)
            {
                Show(tile, camera);
            }
            else
            {
                float requiredDelay = (targetVisible || fadeProgress > 0.25f)
                    ? SwitchTileDelay
                    : HoverDwellDelay;
                if (hoverDwellTimer >= requiredDelay)
                {
                    Show(tile, camera);
                }
            }

            TickFadeAnimation(Time.unscaledDeltaTime, camera);
        }

        private void EnsureTileColliderCache()
        {
            if (gameplay == null)
            {
                return;
            }

            IReadOnlyCollection<BoardTileView> tiles = gameplay.Tiles;
            int count = tiles != null ? tiles.Count : 0;
            if (cachedTileSource == gameplay &&
                cachedTileCount == count &&
                tileByCollider.Count > 0)
            {
                return;
            }

            tileByCollider.Clear();
            cachedTileSource = gameplay;
            cachedTileCount = count;
            if (tiles == null)
            {
                return;
            }

            foreach (BoardTileView candidate in tiles)
            {
                if (candidate == null)
                {
                    continue;
                }

                Collider collider = candidate.GetComponent<Collider>();
                if (collider != null)
                {
                    tileByCollider[collider] = candidate;
                }
            }
        }

        /// <summary>检测视线最先命中的地块表面；仅当命中顶面且未被立绘遮挡时才显示介绍，悬停侧面不触发且不穿透。</summary>
        private bool TryFindTileAt(Camera camera, out BoardTileView tile)
        {
            tile = null;
            EnsureTileColliderCache();
            if (tileByCollider.Count == 0)
            {
                return false;
            }

            Ray ray = camera.ScreenPointToRay(Input.mousePosition);
            int hitCount = Physics.RaycastNonAlloc(ray, RaycastBuffer, RaycastMaxDistance);
            if (hitCount <= 0)
            {
                return false;
            }

            float closestTileDistance = float.MaxValue;
            float closestStandeeDistance = float.MaxValue;
            bool closestOnTopFace = false;

            for (int index = 0; index < hitCount; index++)
            {
                RaycastHit hit = RaycastBuffer[index];
                Collider hitCollider = hit.collider;
                if (hitCollider == null)
                {
                    continue;
                }

                if (tileByCollider.TryGetValue(hitCollider, out BoardTileView candidate))
                {
                    if (candidate != null &&
                        candidate.gameObject.activeInHierarchy &&
                        hit.distance < closestTileDistance)
                    {
                        closestTileDistance = hit.distance;
                        tile = candidate;
                        closestOnTopFace = Vector3.Dot(hit.normal, candidate.transform.up) > TopNormalThreshold;
                    }
                }
                else if (hit.distance < closestStandeeDistance &&
                         hitCollider.GetComponentInParent<BoardPlayerToken>() != null)
                {
                    closestStandeeDistance = hit.distance;
                }
            }

            if (tile == null || !closestOnTopFace || closestStandeeDistance < closestTileDistance)
            {
                tile = null;
                return false;
            }

            return true;
        }

        private void Show(BoardTileView tile, Camera worldCamera)
        {
            if (root == null || titleLabel == null)
            {
                return;
            }

            if (!styleApplied)
            {
                ApplyArknightsStyle();
            }

            bool isEndgame = gameplay.IsEndgameActive;
            bool bossEncounter =
                !isEndgame &&
                gameplay.CurrentMonsterPhase == MonsterPhase.Late &&
                MatchState.IsMonsterTile(tile.TileType);
            bool tileSwitched = tile != lastShownTile;
            bool contentChanged =
                !visible ||
                !targetVisible ||
                tileSwitched ||
                isEndgame != lastIsEndgame ||
                bossEncounter != lastBossEncounter;

            if (contentChanged)
            {
                string title = isEndgame
                    ? "?"
                    : TitleOf(
                        tile.TileType,
                        tile.OwnerPlayerId,
                        bossEncounter);
                string body = isEndgame
                    ? "终局异变地块：踩上后将与「???」作战，最大战斗时长 40 秒。"
                    : BodyOf(tile.TileType, bossEncounter);
                bool textChanged = false;
                if (titleLabel.text != title)
                {
                    titleLabel.text = title;
                    textChanged = true;
                }

                if (bodyLabel != null && bodyLabel.text != body)
                {
                    bodyLabel.text = body;
                    textChanged = true;
                }

                if (tileSwatch != null)
                {
                    Color targetColor = isEndgame
                        ? Color.white
                        : SwatchColorOf(tile.TileType, bossEncounter);
                    if (tileSwatch.color != targetColor)
                    {
                        tileSwatch.color = targetColor;
                    }
                }

                if (textChanged || !visible)
                {
                    ResizeToFit();
                }

                if (!targetVisible)
                {
                    fadeProgress = Mathf.Min(fadeProgress, 0.15f);
                }
                else if (tileSwitched)
                {
                    fadeProgress = 0.25f;
                }

                visible = true;
                targetVisible = true;
                root.SetAsLastSibling();
                lastShownTile = tile;
                lastIsEndgame = isEndgame;
                lastBossEncounter = bossEncounter;
            }

            UpdateAnchoredBasePosition(tile, worldCamera);
        }

        private void ResizeToFit()
        {
            if (root == null)
            {
                return;
            }

            float bodyWidth = MaxWidth - PaddingX * 2f;
            float bodyHeight = 20f;
            if (bodyLabel != null)
            {
                bodyLabel.rectTransform.sizeDelta = new Vector2(bodyWidth, 40f);
                bodyHeight = Mathf.Max(20f, bodyLabel.preferredHeight);
                bodyLabel.rectTransform.sizeDelta = new Vector2(bodyWidth, bodyHeight);
            }

            float totalHeight =
                PaddingTop +
                TitleHeight +
                DividerGap +
                BodyTopGap +
                bodyHeight +
                PaddingBottom;
            root.sizeDelta = new Vector2(MaxWidth, totalHeight);
        }

        private void UpdateAnchoredBasePosition(BoardTileView tile, Camera worldCamera)
        {
            if (canvasRect == null || root == null || tile == null)
            {
                return;
            }

            if (parentCanvas == null)
            {
                parentCanvas = canvasRect.GetComponentInParent<Canvas>();
            }

            Camera uiCamera = parentCanvas != null &&
                parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? parentCanvas.worldCamera
                : null;

            Vector3 topWorld = tile.transform.position + Vector3.up * 0.28f;
            Vector3 bottomWorld = tile.transform.position;
            Collider tileCollider = tile.GetComponentInChildren<Collider>();
            if (tileCollider != null)
            {
                Bounds b = tileCollider.bounds;
                topWorld = new Vector3(b.center.x, b.max.y, b.center.z);
                bottomWorld = new Vector3(b.center.x, b.min.y, b.center.z);
            }

            Vector2 topScreen = worldCamera != null
                ? (Vector2)worldCamera.WorldToScreenPoint(topWorld)
                : (Vector2)Input.mousePosition;
            Vector2 bottomScreen = worldCamera != null
                ? (Vector2)worldCamera.WorldToScreenPoint(bottomWorld)
                : topScreen;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect, topScreen, uiCamera, out Vector2 topLocal))
            {
                return;
            }

            Vector2 canvasSize = canvasRect.rect.size;
            Vector2 topPoint = topLocal - canvasRect.rect.min;
            Vector2 bottomPoint = topPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect, bottomScreen, uiCamera, out Vector2 bottomLocal))
            {
                bottomPoint = bottomLocal - canvasRect.rect.min;
            }

            float width = root.rect.width > 1f ? root.rect.width : MaxWidth;
            float height = root.rect.height > 1f ? root.rect.height : 84f;

            // 锚定在地块水平居中正上方；若顶部空间不足则自动翻到地块下方（root.pivot = (0,1)）
            float x = topPoint.x - width * 0.5f;
            float y = topPoint.y + TileAnchorGapY + height;
            if (y > canvasSize.y - EdgeMargin)
            {
                y = bottomPoint.y - TileAnchorGapY;
            }

            x = Mathf.Clamp(x, EdgeMargin, Mathf.Max(EdgeMargin, canvasSize.x - width - EdgeMargin));
            y = Mathf.Clamp(y, height + EdgeMargin, Mathf.Max(height + EdgeMargin, canvasSize.y - EdgeMargin));
            anchoredBasePosition = new Vector2(x, y);
        }

        private void TickFadeAnimation(float dt, Camera worldCamera)
        {
            if (root == null || group == null)
            {
                return;
            }

            float safeDt = Mathf.Min(Mathf.Max(0f, dt), 0.05f);
            if (targetVisible)
            {
                if (lastShownTile != null && worldCamera != null)
                {
                    UpdateAnchoredBasePosition(lastShownTile, worldCamera);
                }

                fadeProgress = Mathf.Clamp01(fadeProgress + safeDt / FadeInDuration);
                float inv = 1f - fadeProgress;
                float eased = 1f - inv * inv * inv;
                group.alpha = eased;
                float rise = (1f - eased) * EnterRiseOffsetY;
                root.anchoredPosition = anchoredBasePosition - new Vector2(0f, rise);
                float s = Mathf.Lerp(EnterStartScale, 1f, eased);
                root.localScale = new Vector3(s, s, 1f);
            }
            else if (fadeProgress > 0f)
            {
                fadeProgress = Mathf.Max(0f, fadeProgress - safeDt / FadeOutDuration);
                float eased = fadeProgress * fadeProgress;
                group.alpha = eased;
                float drop = (1f - eased) * (EnterRiseOffsetY * 0.55f);
                root.anchoredPosition = anchoredBasePosition - new Vector2(0f, drop);
                float s = Mathf.Lerp(EnterStartScale, 1f, eased);
                root.localScale = new Vector3(s, s, 1f);
                if (fadeProgress <= 0.001f)
                {
                    fadeProgress = 0f;
                    group.alpha = 0f;
                    root.localScale = Vector3.one;
                    visible = false;
                    lastShownTile = null;
                }
            }
        }

        private static Color SwatchColorOf(TileType type, bool bossEncounter)
        {
            if (bossEncounter && MatchState.IsMonsterTile(type))
            {
                return new Color(0.82f, 0.11f, 0.08f, 1f);
            }

            switch (type)
            {
                case TileType.Home:
                    return new Color(0.90f, 0.44f, 0.43f, 1f);
                case TileType.Reward:
                    return new Color(0.96f, 0.70f, 0.16f, 1f);
                case TileType.Shop:
                    return new Color(0.48f, 0.28f, 0.68f, 1f);
                case TileType.Monster:
                case TileType.Boss:
                    return new Color(0.56f, 0.15f, 0.13f, 1f);
                case TileType.Warp:
                    return new Color(0.18f, 0.28f, 0.70f, 1f);
                case TileType.Event:
                    return new Color(0.16f, 0.58f, 0.65f, 1f);
                default:
                    return new Color(0.06f, 0.46f, 0.43f, 1f);
            }
        }

        private void BeginHide()
        {
            targetVisible = false;
        }

        private void HideImmediate()
        {
            hoverCandidateTile = null;
            hoverDwellTimer = 0f;
            targetVisible = false;
            fadeProgress = 0f;
            if (root != null)
            {
                root.localScale = Vector3.one;
            }

            if (group != null)
            {
                group.alpha = 0f;
            }

            visible = false;
            lastShownTile = null;
        }

        public static string TitleOf(
            TileType type,
            int ownerPlayerId,
            bool bossEncounter = false)
        {
            if (bossEncounter && MatchState.IsMonsterTile(type))
            {
                return "首领";
            }

            switch (type)
            {
                case TileType.Home:
                    if (ownerPlayerId >= 0 && ownerPlayerId < HomePlayerTitles.Length)
                    {
                        return HomePlayerTitles[ownerPlayerId];
                    }

                    return ownerPlayerId >= 0
                        ? "家 · P" + (ownerPlayerId + 1)
                        : "家";
                case TileType.Reward:
                    return "奖励";
                case TileType.Shop:
                    return "商店";
                case TileType.Monster:
                case TileType.Boss:
                    return "怪物";
                case TileType.Warp:
                    return "传送";
                case TileType.Event:
                    return "事件";
                case TileType.Neutral:
                    return "空地";
                default:
                    return "地块";
            }
        }

        public static string BodyOf(TileType type, bool bossEncounter = false)
        {
            if (bossEncounter && MatchState.IsMonsterTile(type))
            {
                return "阶段③首领：胜利获得 10 碎片与 3 胜场；碎片池不消耗。";
            }

            switch (type)
            {
                case TileType.Home:
                    return "抵达此处可以升级";
                case TileType.Reward:
                    return "随机珍宝二选一";
                case TileType.Shop:
                    return "买买买";
                case TileType.Monster:
                case TileType.Boss:
                    return "战斗！赢了有奖励，输了没惩罚";
                case TileType.Warp:
                    return "落点在随机其他的传送地块";
                case TileType.Event:
                    return "“随机惊喜”";
                case TileType.Neutral:
                    return "无事发生。";
                default:
                    return "无事发生。";
            }
        }
    }

    /// <summary>
    /// 回合横幅（§2.1）：轮次变化时在中上位置弹出一次并淡出。
    /// </summary>
    public class BoardRoundBanner : MonoBehaviour
    {
        private const float HoldSeconds = 1.1f;
        private const float FadeSeconds = 0.7f;
        private const float BannerWidth = 520f;
        private const float BannerHeight = 86f;

        private static readonly Color CardBgColor = Color.white;
        private static readonly Color BorderGray = new Color(0.45f, 0.49f, 0.54f, 1f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.25f);
        private static readonly Color TitleColor = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color SubColor = new Color(0.38f, 0.42f, 0.48f, 1f);

        [SerializeField] private Text titleLabel;
        [SerializeField] private Text subLabel;
        [SerializeField] private CanvasGroup group;
        private float shownAt = -1f;

        public static BoardRoundBanner Create(RectTransform parent, Font font)
        {
            GameObject rootObject = new GameObject(
                "BoardRoundBanner",
                typeof(RectTransform),
                typeof(CanvasGroup));
            rootObject.transform.SetParent(parent, false);

            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -66f);
            rect.sizeDelta = new Vector2(BannerWidth, BannerHeight);

            BoardRoundBanner banner =
                rootObject.AddComponent<BoardRoundBannerSceneView>();
            banner.group = rootObject.GetComponent<CanvasGroup>();
            banner.group.alpha = 0f;
            banner.group.blocksRaycasts = false;
            banner.group.interactable = false;
            banner.Build(font);
            return banner;
        }

        private void Awake()
        {
            EnsureChrome();
        }

        private void Build(Font font)
        {
            titleLabel = BoardHudOverlayFactory.CreateText(
                transform, "Title", string.Empty, font, 40, FontStyle.Bold,
                new Vector2(0f, -6f), new Vector2(BannerWidth, 44f), TextAnchor.MiddleCenter);

            subLabel = BoardHudOverlayFactory.CreateText(
                transform, "Sub", string.Empty, font, 14, FontStyle.Normal,
                new Vector2(0f, -52f), new Vector2(BannerWidth, 24f), TextAnchor.MiddleCenter);

            EnsureChrome();
        }

        private void EnsureChrome()
        {
            if (transform is RectTransform rect)
            {
                rect.sizeDelta = new Vector2(BannerWidth, BannerHeight);
            }

            Image bg = GetComponent<Image>();
            if (bg == null)
            {
                bg = gameObject.AddComponent<Image>();
            }

            bg.color = CardBgColor;
            bg.raycastTarget = false;

            Outline outline = GetComponent<Outline>();
            if (outline == null)
            {
                outline = gameObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            }

            outline.effectColor = BorderGray;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow dropShadow = null;
            Shadow[] shadows = GetComponents<Shadow>();
            for (int i = 0; i < shadows.Length; i++)
            {
                if (shadows[i] != null && !(shadows[i] is Outline))
                {
                    dropShadow = shadows[i];
                    break;
                }
            }

            if (dropShadow == null)
            {
                dropShadow = gameObject.AddComponent<ProjectArtOfAll.UI.PixelShadow>();
            }

            dropShadow.effectColor = ShadowColor;
            dropShadow.effectDistance = new Vector2(4f, -5f);

            if (titleLabel != null)
            {
                titleLabel.color = TitleColor;
                titleLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
                titleLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
                titleLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
                titleLabel.rectTransform.anchoredPosition = new Vector2(0f, -6f);
                titleLabel.rectTransform.sizeDelta = new Vector2(0f, 44f);
            }

            if (subLabel != null)
            {
                subLabel.color = SubColor;
                subLabel.rectTransform.anchorMin = new Vector2(0f, 1f);
                subLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
                subLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
                subLabel.rectTransform.anchoredPosition = new Vector2(0f, -52f);
                subLabel.rectTransform.sizeDelta = new Vector2(0f, 24f);
            }
        }

        public void Show(int round, string subtitle)
        {
            if (titleLabel == null)
            {
                return;
            }

            EnsureChrome();
            titleLabel.text = "第 " + round + " 轮";
            if (subLabel != null)
            {
                subLabel.text = subtitle ?? string.Empty;
            }

            shownAt = Time.unscaledTime;
            if (group != null)
            {
                group.alpha = 1f;
            }
        }

        private void Update()
        {
            if (group == null || shownAt < 0f)
            {
                return;
            }

            float elapsed = Time.unscaledTime - shownAt;
            if (elapsed <= HoldSeconds)
            {
                group.alpha = 1f;
                return;
            }

            float fade = (elapsed - HoldSeconds) / FadeSeconds;
            group.alpha = Mathf.Clamp01(1f - fade);
            if (fade >= 1f)
            {
                shownAt = -1f;
                group.alpha = 0f;
            }
        }
    }
}
