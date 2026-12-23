using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 编辑器启动与域重载时自动载入 CardPresentationCatalog，确保卡名覆写立刻生效于图鉴、实验室与运行预览。
    /// </summary>
    [InitializeOnLoad]
    internal static class CardPresentationEditorBootstrap
    {
        static CardPresentationEditorBootstrap()
        {
            EditorApplication.delayCall += SyncFromAsset;
        }

        internal static void SyncFromAsset()
        {
            CardPresentationCatalog catalog =
                AssetDatabase.LoadAssetAtPath<CardPresentationCatalog>(CardPresentationCatalog.AssetPath);
            if (catalog != null)
            {
                CardPresentationRuntime.ApplyCatalog(catalog, notify: false);
            }
        }
    }

    [CustomEditor(typeof(CardPresentationCatalog))]
    public sealed class CardPresentationCatalogInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("卡牌名称与卡面配置资产", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("推荐使用可视化工具编辑卡名、立绘、遮罩、边框色与词条覆层。", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(4f);
            if (GUILayout.Button("打开卡牌名称与卡面编辑器", GUILayout.Height(30f)))
            {
                CardPresentationEditorWindow.Open();
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);
            DrawDefaultInspector();
        }
    }

    /// <summary>
    /// Unity 可视化工具：随时修改全库卡牌名称、卡面立绘、遮罩/边框样式与多词条叠加覆层，并支持批量改表与 JSON 导入导出。
    /// </summary>
    public sealed class CardPresentationEditorWindow : EditorWindow
    {
        private enum EditorTab
        {
            SingleCard = 0,
            BulkTable = 1,
            TagOverlays = 2,
            JsonSync = 3
        }

        private enum StatusFilter
        {
            All = 0,
            MissingArt = 1,
            RenamedOnly = 2,
            PlaceholdersOnly = 3
        }

        [Serializable]
        private sealed class JsonExportBundle
        {
            public List<JsonCardRecord> cards = new List<JsonCardRecord>();
        }

        [Serializable]
        private sealed class JsonCardRecord
        {
            public string id;
            public string defaultName;
            public string displayName;
            public string upgradedDisplayName;
            public string intro;
            public string artNote;
            public string spriteAssetPath;
            public string upgradedSpriteAssetPath;
        }

        private const string CardArtFolder = "Assets/Art/Cards";
        private const string TagOverlayFolder = "Assets/Art/TagOverlays";

        [SerializeField] private EditorTab activeTab = EditorTab.SingleCard;
        [SerializeField] private string selectedCardId = string.Empty;
        [SerializeField] private string searchQuery = string.Empty;
        [SerializeField] private int sizeFilter;
        [SerializeField] private int tagFilterIndex;
        [SerializeField] private StatusFilter statusFilter = StatusFilter.All;
        [SerializeField] private bool previewInBattle = true;
        [SerializeField] private bool previewTagOverlays = true;

        private CardPresentationCatalog catalog;
        private Vector2 leftScroll;
        private Vector2 centerScroll;
        private Vector2 previewScroll;
        private Vector2 bulkScroll;
        private Vector2 tagScroll;
        private Vector2 jsonScroll;
        private bool showUpgradeSection = true;
        private string jsonBuffer = string.Empty;
        private string statusMessage = string.Empty;
        private MessageType statusType = MessageType.None;

        private static readonly Color BagPlate = new Color(0.92f, 0.94f, 0.96f, 1f);
        private static readonly Color BattlePlate = new Color(0.98f, 0.97f, 0.93f, 1f);
        private static readonly Color DarkInk = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color MutedInk = new Color(0.38f, 0.42f, 0.48f, 1f);

        [MenuItem("Tools/Project Art of All/卡牌名称与卡面编辑器", false, 10)]
        public static void Open()
        {
            CardPresentationEditorWindow window = GetWindow<CardPresentationEditorWindow>("卡牌名称与卡面编辑器");
            window.minSize = new Vector2(1060f, 680f);
            window.Show();
        }

        private void OnEnable()
        {
            EnsureCatalogLoaded(createIfMissing: true);
        }

        private void OnFocus()
        {
            if (catalog == null)
            {
                EnsureCatalogLoaded(createIfMissing: false);
            }
        }

        private void EnsureCatalogLoaded(bool createIfMissing)
        {
            catalog = AssetDatabase.LoadAssetAtPath<CardPresentationCatalog>(CardPresentationCatalog.AssetPath);
            if (catalog == null && createIfMissing)
            {
                EnsureFolder("Assets/Resources");
                EnsureFolder("Assets/Resources/CardPresentation");
                catalog = CreateInstance<CardPresentationCatalog>();
                catalog.EnsureDefaultsForDatabase(CardDatabase.Instance);
                AssetDatabase.CreateAsset(catalog, CardPresentationCatalog.AssetPath);
                AssetDatabase.SaveAssets();
                SetStatus("已创建配置资产：" + CardPresentationCatalog.AssetPath, MessageType.Info);
            }

            if (catalog != null)
            {
                catalog.EnsureDefaultsForDatabase(CardDatabase.Instance);
                CardPresentationRuntime.ApplyCatalog(catalog, notify: false);
            }

            if (string.IsNullOrEmpty(selectedCardId) && CardDatabase.Instance.All.Count > 0)
            {
                selectedCardId = CardDatabase.Instance.All[0].Id;
            }
        }

        private void OnGUI()
        {
            if (catalog == null)
            {
                EditorGUILayout.HelpBox("未找到 CardPresentationCatalog 资产。", MessageType.Warning);
                if (GUILayout.Button("立即初始化配置资产", GUILayout.Height(30f)))
                {
                    EnsureCatalogLoaded(createIfMissing: true);
                }

                return;
            }

            DrawTopToolbar();
            DrawStatusBar();

            switch (activeTab)
            {
                case EditorTab.SingleCard:
                    DrawSingleCardTab();
                    break;
                case EditorTab.BulkTable:
                    DrawBulkTableTab();
                    break;
                case EditorTab.TagOverlays:
                    DrawTagOverlaysTab();
                    break;
                case EditorTab.JsonSync:
                    DrawJsonSyncTab();
                    break;
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            activeTab = (EditorTab)GUILayout.Toolbar(
                (int)activeTab,
                new[] { "单卡编辑", "批量改名与配图表", "词条视觉覆层 (Tag)", "JSON 导入 / 导出" },
                EditorStyles.toolbarButton,
                GUILayout.Width(470f));

            GUILayout.FlexibleSpace();

            IReadOnlyList<CardDefinition> baseCards = CardDatabase.Instance.All;
            int renamedCount = 0;
            int artCount = 0;
            for (int i = 0; i < baseCards.Count; i++)
            {
                CardDefinition c = baseCards[i];
                if (!string.Equals(c.DisplayName, c.DefaultDisplayName, StringComparison.Ordinal))
                {
                    renamedCount++;
                }

                if (catalog.TryGetEntry(c.Id, out CardPresentationCatalog.CardPresentationEntry entry) &&
                    entry != null &&
                    entry.artSprite != null)
                {
                    artCount++;
                }
            }

            GUILayout.Label(
                $"共 {baseCards.Count} 张基础牌 · 已改名 {renamedCount} · 已配卡图 {artCount}",
                EditorStyles.miniLabel);
            GUILayout.Space(8f);

            if (GUILayout.Button("自动匹配 Art/Cards 同名图", EditorStyles.toolbarButton))
            {
                AutoBindFolderSprites();
            }

            if (GUILayout.Button("保存并同步全游戏", EditorStyles.toolbarButton))
            {
                SaveAndApply(showNotice: true);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawStatusBar()
        {
            if (string.IsNullOrEmpty(statusMessage))
            {
                return;
            }

            EditorGUILayout.HelpBox(statusMessage, statusType);
        }

        private void DrawFilterStrip()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("搜索", GUILayout.Width(34f));
            searchQuery = EditorGUILayout.TextField(searchQuery, GUILayout.MinWidth(140f));
            if (GUILayout.Button("×", GUILayout.Width(22f)))
            {
                searchQuery = string.Empty;
                GUI.FocusControl(null);
            }

            GUILayout.Space(6f);
            sizeFilter = EditorGUILayout.IntPopup(
                sizeFilter,
                new[] { "全部尺寸", "1c", "2c", "3c" },
                new[] { 0, 1, 2, 3 },
                GUILayout.Width(82f));

            string[] tagOptions = BuildTagFilterLabels();
            tagFilterIndex = EditorGUILayout.Popup(tagFilterIndex, tagOptions, GUILayout.Width(96f));

            statusFilter = (StatusFilter)EditorGUILayout.EnumPopup(statusFilter, GUILayout.Width(116f));
            EditorGUILayout.EndHorizontal();
        }

        private void DrawSingleCardTab()
        {
            EditorGUILayout.BeginHorizontal();

            // ── 左栏：卡牌列表 ─────────────────────────────────────────────────
            EditorGUILayout.BeginVertical(GUILayout.Width(290f));
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawCompactFilterColumn();
            EditorGUILayout.EndVertical();

            List<CardDefinition> filtered = GetFilteredCards();
            leftScroll = EditorGUILayout.BeginScrollView(leftScroll, EditorStyles.helpBox);
            for (int i = 0; i < filtered.Count; i++)
            {
                CardDefinition card = filtered[i];
                bool selected = string.Equals(card.Id, selectedCardId, StringComparison.Ordinal);
                catalog.TryGetEntry(card.Id, out CardPresentationCatalog.CardPresentationEntry entry);
                bool hasArt = entry != null && entry.artSprite != null;
                bool renamed = !string.Equals(card.DisplayName, card.DefaultDisplayName, StringComparison.Ordinal);

                GUIStyle rowStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    alignment = TextAnchor.MiddleLeft,
                    richText = true,
                    fixedHeight = 36f
                };

                Color prevBg = GUI.backgroundColor;
                if (selected)
                {
                    GUI.backgroundColor = new Color(0.55f, 0.78f, 0.96f, 1f);
                }
                else if (renamed || hasArt)
                {
                    GUI.backgroundColor = new Color(0.88f, 0.95f, 0.88f, 1f);
                }

                string artBadge = hasArt ? "<color=#2E7D32>[图]</color>" : "<color=#888888>[缺]</color>";
                string renameBadge = renamed ? "<color=#1565C0>*</color>" : string.Empty;
                string label = $"{artBadge} [{card.SlotSize}c] <b>{card.DisplayName}</b>{renameBadge}\n<size=10>{card.Id} · {CardText.TagList(card.Tags)}</size>";
                if (GUILayout.Button(label, rowStyle))
                {
                    selectedCardId = card.Id;
                    GUI.FocusControl(null);
                }

                GUI.backgroundColor = prevBg;
            }

            if (filtered.Count == 0)
            {
                EditorGUILayout.LabelField("没有符合筛选条件的卡牌。", EditorStyles.centeredGreyMiniLabel);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            // ── 中栏：编辑表单 ─────────────────────────────────────────────────
            CardDefinition current = GetSelectedCard(filtered);
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            centerScroll = EditorGUILayout.BeginScrollView(centerScroll);
            if (current != null)
            {
                DrawCardInspector(current);
            }
            else
            {
                EditorGUILayout.HelpBox("请在左侧选择一张卡牌。", MessageType.Info);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            // ── 右栏：实时卡面预览 ─────────────────────────────────────────────
            EditorGUILayout.BeginVertical(GUILayout.Width(336f));
            previewScroll = EditorGUILayout.BeginScrollView(previewScroll, EditorStyles.helpBox);
            if (current != null)
            {
                DrawCardPreviewColumn(current);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();
        }

        private void DrawCompactFilterColumn()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("搜索", GUILayout.Width(32f));
            searchQuery = EditorGUILayout.TextField(searchQuery);
            if (GUILayout.Button("×", GUILayout.Width(22f)))
            {
                searchQuery = string.Empty;
                GUI.FocusControl(null);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            sizeFilter = EditorGUILayout.IntPopup(
                sizeFilter,
                new[] { "全部尺寸", "1c", "2c", "3c" },
                new[] { 0, 1, 2, 3 });
            tagFilterIndex = EditorGUILayout.Popup(tagFilterIndex, BuildTagFilterLabels());
            EditorGUILayout.EndHorizontal();

            statusFilter = (StatusFilter)EditorGUILayout.EnumPopup("筛选状态", statusFilter);
        }

        private void DrawCardInspector(CardDefinition card)
        {
            CardPresentationCatalog.CardPresentationEntry entry = catalog.GetOrCreateEntry(card.Id);
            bool changed = false;

            // 1. 基本信息与机制参考
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"{card.DisplayName}  ({card.Id})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("默认原名", card.DefaultDisplayName);
            EditorGUILayout.LabelField("卡面属性", $"{CardText.Meta(card)} · 基础价值 {card.Value}g");
            EditorGUILayout.LabelField("当前效果参考：", EditorStyles.miniBoldLabel);
            EditorGUILayout.HelpBox(CardText.Description(card), MessageType.None);
            EditorGUILayout.EndVertical();

            GUILayout.Space(6f);

            // 2. 卡牌名称编辑
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("卡牌名称", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            EditorGUILayout.BeginHorizontal();
            string editedName = EditorGUILayout.TextField("基础版名称", entry.displayName ?? string.Empty);
            if (GUILayout.Button("填入原名", GUILayout.Width(68f)))
            {
                Undo.RecordObject(catalog, "Fill Default Card Name");
                editedName = card.DefaultDisplayName;
                changed = true;
            }

            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                Undo.RecordObject(catalog, "Clear Card Name Override");
                editedName = string.Empty;
                changed = true;
            }

            EditorGUILayout.EndHorizontal();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Card Name");
                entry.displayName = editedName;
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(entry.displayName))
            {
                EditorGUILayout.LabelField("当前未覆写，游戏内显示默认名：" + card.DefaultDisplayName, EditorStyles.miniLabel);
            }

            if (card.CanUpgrade)
            {
                EditorGUI.BeginChangeCheck();
                string editedUpgradedName = EditorGUILayout.TextField(
                    new GUIContent("升级版 (+) 名称", "留空时自动跟随基础版名称变成「基础名+」"),
                    entry.upgradedDisplayName ?? string.Empty);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(catalog, "Edit Upgraded Card Name");
                    entry.upgradedDisplayName = editedUpgradedName;
                    changed = true;
                }

                string effectiveBase = string.IsNullOrWhiteSpace(entry.displayName)
                    ? card.DefaultDisplayName
                    : entry.displayName.Trim();
                string effectiveUpgraded = string.IsNullOrWhiteSpace(entry.upgradedDisplayName)
                    ? effectiveBase + "+"
                    : entry.upgradedDisplayName.Trim();
                EditorGUILayout.LabelField("升级版实际显示：" + effectiveUpgraded, EditorStyles.miniLabel);
            }

            GUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("卡牌简介（显示在卡详情页标题下方）", EditorStyles.miniBoldLabel);
            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                Undo.RecordObject(catalog, "Clear Card Intro");
                entry.intro = string.Empty;
                changed = true;
            }

            EditorGUILayout.EndHorizontal();
            EditorGUI.BeginChangeCheck();
            string editedIntro = EditorGUILayout.TextArea(entry.intro ?? string.Empty, GUILayout.MinHeight(44f));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Card Intro");
                entry.intro = editedIntro;
                changed = true;
            }

            GUILayout.Space(4f);
            EditorGUILayout.LabelField("艺术史 / 美术设计备注（仅编辑参考，不影响游戏内文本）", EditorStyles.miniLabel);
            EditorGUI.BeginChangeCheck();
            string editedNote = EditorGUILayout.TextArea(entry.artNote ?? string.Empty, GUILayout.MinHeight(46f));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Card Art Note");
                entry.artNote = editedNote;
                changed = true;
            }

            EditorGUILayout.EndVertical();

            GUILayout.Space(6f);

            // 3. 基础版卡面设置
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("基础版卡面", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            Sprite nextSprite = (Sprite)EditorGUILayout.ObjectField(
                "卡面立绘 (Sprite)",
                entry.artSprite,
                typeof(Sprite),
                false);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Assign Card Art");
                entry.artSprite = nextSprite;
                changed = true;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("从本地选择图片并导入...", GUILayout.Height(24f)))
            {
                Sprite imported = ImportLocalImageForCard(card.Id, isUpgraded: false);
                if (imported != null)
                {
                    Undo.RecordObject(catalog, "Import Local Card Art");
                    entry.artSprite = imported;
                    changed = true;
                }
            }

            if (GUILayout.Button("清除卡图（退回占位图）", GUILayout.Width(150f), GUILayout.Height(24f)))
            {
                Undo.RecordObject(catalog, "Clear Card Art");
                entry.artSprite = null;
                changed = true;
            }

            EditorGUILayout.EndHorizontal();

            EditorGUI.BeginChangeCheck();
            Color nextTint = EditorGUILayout.ColorField("图像色调 (Tint)", entry.artTint);
            bool nextPreserveAspect = EditorGUILayout.Toggle("保持纵横比 (Preserve Aspect)", entry.preserveAspect);
            bool nextOverrideScrim = EditorGUILayout.Toggle("自定义暗角遮罩透明度", entry.overrideScrimAlpha);
            float nextScrimAlpha = entry.scrimAlpha;
            if (nextOverrideScrim)
            {
                nextScrimAlpha = EditorGUILayout.Slider("遮罩透明度 (Scrim Alpha)", entry.scrimAlpha, 0f, 1f);
            }

            bool nextOverrideFrame = EditorGUILayout.Toggle("自定义边框颜色", entry.overrideFrameColor);
            Color nextFrameColor = entry.frameColor;
            if (nextOverrideFrame)
            {
                nextFrameColor = EditorGUILayout.ColorField("边框颜色", entry.frameColor);
            }

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Card Visual Settings");
                entry.artTint = nextTint;
                entry.preserveAspect = nextPreserveAspect;
                entry.overrideScrimAlpha = nextOverrideScrim;
                entry.scrimAlpha = nextScrimAlpha;
                entry.overrideFrameColor = nextOverrideFrame;
                entry.frameColor = nextFrameColor;
                changed = true;
            }

            EditorGUILayout.EndVertical();

            // 4. 升级版卡面设置
            if (card.CanUpgrade)
            {
                GUILayout.Space(6f);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                showUpgradeSection = EditorGUILayout.Foldout(showUpgradeSection, "升级版 (+) 独立卡面（选填，留空则沿用基础版）", true);
                if (showUpgradeSection)
                {
                    EditorGUI.BeginChangeCheck();
                    Sprite nextUpgradedSprite = (Sprite)EditorGUILayout.ObjectField(
                        "升级版立绘 (Sprite)",
                        entry.upgradedArtSprite,
                        typeof(Sprite),
                        false);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(catalog, "Assign Upgraded Card Art");
                        entry.upgradedArtSprite = nextUpgradedSprite;
                        changed = true;
                    }

                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("导入升级版图片...", GUILayout.Height(22f)))
                    {
                        Sprite imported = ImportLocalImageForCard(card.Id, isUpgraded: true);
                        if (imported != null)
                        {
                            Undo.RecordObject(catalog, "Import Upgraded Card Art");
                            entry.upgradedArtSprite = imported;
                            changed = true;
                        }
                    }

                    if (GUILayout.Button("清除升级图", GUILayout.Width(100f), GUILayout.Height(22f)))
                    {
                        Undo.RecordObject(catalog, "Clear Upgraded Card Art");
                        entry.upgradedArtSprite = null;
                        changed = true;
                    }

                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndVertical();
            }

            GUILayout.Space(8f);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("重置本卡全部修改", GUILayout.Height(26f)))
            {
                Undo.RecordObject(catalog, "Reset Card Presentation");
                entry.displayName = string.Empty;
                entry.upgradedDisplayName = string.Empty;
                entry.intro = string.Empty;
                entry.artSprite = null;
                entry.upgradedArtSprite = null;
                entry.artTint = Color.white;
                entry.preserveAspect = false;
                entry.overrideScrimAlpha = false;
                entry.scrimAlpha = CardPresentationCatalog.DefaultScrimAlpha;
                entry.overrideFrameColor = false;
                entry.frameColor = CardRowRenderer.FrameColor(card.SlotSize);
                changed = true;
            }

            if (GUILayout.Button("保存资产", GUILayout.Width(110f), GUILayout.Height(26f)))
            {
                SaveAndApply(showNotice: true);
            }

            EditorGUILayout.EndHorizontal();

            if (changed)
            {
                EditorUtility.SetDirty(catalog);
                CardPresentationRuntime.ApplyCatalog(catalog, notify: true);
                Repaint();
            }
        }

        private void DrawCardPreviewColumn(CardDefinition card)
        {
            EditorGUILayout.LabelField("实时卡面预览", EditorStyles.boldLabel);
            previewInBattle = EditorGUILayout.ToggleLeft("使用战斗栏底色（取消则显示背包栏底色）", previewInBattle);
            previewTagOverlays = EditorGUILayout.ToggleLeft("显示词条视觉覆层（Tag Overlays）", previewTagOverlays);
            GUILayout.Space(6f);

            DrawSingleCardPreviewBox("基础版预览", card);

            if (card.CanUpgrade && card.Upgraded != null)
            {
                GUILayout.Space(12f);
                DrawSingleCardPreviewBox("升级版 (+) 预览", card.Upgraded);
            }
        }

        private void DrawSingleCardPreviewBox(string caption, CardDefinition card)
        {
            EditorGUILayout.LabelField(caption, EditorStyles.miniBoldLabel);

            float rawWidth = CardRowRenderer.BaseSlotWidth * card.SlotSize
                + CardRowRenderer.BaseSlotGap * (card.SlotSize - 1);
            float rawHeight = CardRowRenderer.BaseCardHeight;
            float scale = Mathf.Min(296f / rawWidth, 210f / rawHeight);
            float drawW = rawWidth * scale;
            float drawH = rawHeight * scale;

            Rect boxRect = GUILayoutUtility.GetRect(310f, drawH + 14f, GUILayout.ExpandWidth(false));
            Rect cardRect = new Rect(
                boxRect.x + (boxRect.width - drawW) * 0.5f,
                boxRect.y + 6f,
                drawW,
                drawH);

            Color plateColor = previewInBattle ? BattlePlate : BagPlate;
            EditorGUI.DrawRect(cardRect, plateColor);

            catalog.TryGetEntry(card.BaseId, out CardPresentationCatalog.CardPresentationEntry entry);
            Sprite artSprite = null;
            if (entry != null)
            {
                artSprite = card.IsUpgraded && entry.upgradedArtSprite != null
                    ? entry.upgradedArtSprite
                    : entry.artSprite;
            }

            if (artSprite == null)
            {
                artSprite = CardArtLibrary.For(card.SlotSize);
            }

            float inset = 2f * scale;
            Rect artRect = new Rect(
                cardRect.x + inset,
                cardRect.y + inset,
                cardRect.width - inset * 2f,
                cardRect.height - inset * 2f);

            if (artSprite != null)
            {
                Color tint = entry != null ? entry.artTint : Color.white;
                bool preserve = entry != null && entry.preserveAspect;
                DrawSpriteInRect(artRect, artSprite, tint, preserve);
            }

            if (previewTagOverlays)
            {
                CardTag[] ordered = CardPresentationCatalog.OrderedTags;
                for (int i = 0; i < ordered.Length; i++)
                {
                    CardTag tag = ordered[i];
                    if (!card.HasTag(tag))
                    {
                        continue;
                    }

                    if (catalog.TryGetTagOverlay(tag, out CardPresentationCatalog.TagOverlayEntry overlay) &&
                        overlay != null &&
                        overlay.enabled &&
                        overlay.overlaySprite != null)
                    {
                        DrawSpriteInRect(artRect, overlay.overlaySprite, overlay.tint, preserveAspect: false);
                    }
                }
            }

            float scrimAlpha = entry != null && entry.overrideScrimAlpha
                ? Mathf.Clamp01(entry.scrimAlpha)
                : CardArtLibrary.PlateAlpha;
            EditorGUI.DrawRect(artRect, new Color(plateColor.r, plateColor.g, plateColor.b, scrimAlpha));

            Color frameColor = entry != null && entry.overrideFrameColor
                ? entry.frameColor
                : CardRowRenderer.FrameColor(card.SlotSize);
            DrawPreviewBorder(cardRect, frameColor, Mathf.Max(2f, 2.2f * scale), 13f * scale);

            GUIStyle nameStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = Mathf.RoundToInt(15f * Mathf.Min(scale, 1.5f)),
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            nameStyle.normal.textColor = DarkInk;

            GUIStyle metaStyle = new GUIStyle(EditorStyles.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11.5f * Mathf.Min(scale, 1.5f))),
                wordWrap = true
            };
            metaStyle.normal.textColor = previewInBattle ? DarkInk : MutedInk;

            float pad = 10f * Mathf.Min(scale, 1.4f);
            Rect nameRect = new Rect(cardRect.x + pad, cardRect.y + 8f * scale, cardRect.width - pad * 2f, 26f * scale);
            GUI.Label(nameRect, card.DisplayName, nameStyle);

            Rect metaRect = new Rect(
                cardRect.x + pad,
                cardRect.y + 8f * scale + nameStyle.fontSize + 6f,
                cardRect.width - pad * 2f,
                56f * scale);
            GUI.Label(metaRect, CardText.FaceMeta(card), metaStyle);
        }

        private void DrawBulkTableTab()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            DrawFilterStrip();
            EditorGUILayout.EndVertical();

            List<CardDefinition> filtered = GetFilteredCards();

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("ID", EditorStyles.miniBoldLabel, GUILayout.Width(120f));
            GUILayout.Label("尺寸 & 词条", EditorStyles.miniBoldLabel, GUILayout.Width(135f));
            GUILayout.Label("默认原名", EditorStyles.miniBoldLabel, GUILayout.Width(100f));
            GUILayout.Label("自定义名称（留空=原名）", EditorStyles.miniBoldLabel, GUILayout.Width(140f));
            GUILayout.Label("升级名（选填）", EditorStyles.miniBoldLabel, GUILayout.Width(105f));
            GUILayout.Label("卡牌简介", EditorStyles.miniBoldLabel, GUILayout.Width(180f));
            GUILayout.Label("卡面 Sprite", EditorStyles.miniBoldLabel, GUILayout.Width(135f));
            GUILayout.Label("美术备注", EditorStyles.miniBoldLabel, GUILayout.ExpandWidth(true));
            GUILayout.Label("操作", EditorStyles.miniBoldLabel, GUILayout.Width(54f));
            EditorGUILayout.EndHorizontal();

            bool anyChanged = false;
            bulkScroll = EditorGUILayout.BeginScrollView(bulkScroll);
            for (int i = 0; i < filtered.Count; i++)
            {
                CardDefinition card = filtered[i];
                CardPresentationCatalog.CardPresentationEntry entry = catalog.GetOrCreateEntry(card.Id);

                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                EditorGUILayout.SelectableLabel(card.Id, EditorStyles.miniLabel, GUILayout.Width(120f), GUILayout.Height(18f));
                GUILayout.Label($"{card.SlotSize}c · {CardText.TagList(card.Tags)}", EditorStyles.miniLabel, GUILayout.Width(135f));
                GUILayout.Label(card.DefaultDisplayName, EditorStyles.miniLabel, GUILayout.Width(100f));

                EditorGUI.BeginChangeCheck();
                string nextName = EditorGUILayout.TextField(entry.displayName ?? string.Empty, GUILayout.Width(140f));
                string nextUpName = entry.upgradedDisplayName ?? string.Empty;
                if (card.CanUpgrade)
                {
                    nextUpName = EditorGUILayout.TextField(nextUpName, GUILayout.Width(105f));
                }
                else
                {
                    GUILayout.Label("—", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(105f));
                }

                string nextIntro = EditorGUILayout.TextField(entry.intro ?? string.Empty, GUILayout.Width(180f));
                Sprite nextSprite = (Sprite)EditorGUILayout.ObjectField(
                    entry.artSprite,
                    typeof(Sprite),
                    false,
                    GUILayout.Width(135f));
                string nextNote = EditorGUILayout.TextField(entry.artNote ?? string.Empty, GUILayout.ExpandWidth(true));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(catalog, "Bulk Edit Card Presentation");
                    entry.displayName = nextName;
                    if (card.CanUpgrade)
                    {
                        entry.upgradedDisplayName = nextUpName;
                    }

                    entry.intro = nextIntro;
                    entry.artSprite = nextSprite;
                    entry.artNote = nextNote;
                    anyChanged = true;
                }

                if (GUILayout.Button("详情", GUILayout.Width(48f)))
                {
                    selectedCardId = card.Id;
                    activeTab = EditorTab.SingleCard;
                    GUI.FocusControl(null);
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            if (anyChanged)
            {
                EditorUtility.SetDirty(catalog);
                CardPresentationRuntime.ApplyCatalog(catalog, notify: true);
            }
        }

        private void DrawTagOverlaysTab()
        {
            EditorGUILayout.HelpBox(
                "多词条（Tag）视觉覆层：卡面底层先绘制单卡主立绘，再按下面启用的词条自动叠加覆层贴图（位于暗角遮罩之下，不会挡住名称与冷却进度）。",
                MessageType.Info);

            bool anyChanged = false;
            tagScroll = EditorGUILayout.BeginScrollView(tagScroll);
            CardTag[] tags = CardPresentationCatalog.OrderedTags;
            for (int i = 0; i < tags.Length; i++)
            {
                CardTag tag = tags[i];
                CardPresentationCatalog.TagOverlayEntry overlay = catalog.GetOrCreateTagOverlay(tag);

                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                GUILayout.Label($"{CardText.TagName(tag)} ({tag})", EditorStyles.boldLabel, GUILayout.Width(140f));

                EditorGUI.BeginChangeCheck();
                bool nextEnabled = EditorGUILayout.ToggleLeft("启用", overlay.enabled, GUILayout.Width(56f));
                Sprite nextSprite = (Sprite)EditorGUILayout.ObjectField(
                    overlay.overlaySprite,
                    typeof(Sprite),
                    false,
                    GUILayout.Width(210f));
                Color nextTint = EditorGUILayout.ColorField(overlay.tint, GUILayout.Width(120f));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(catalog, "Edit Tag Overlay");
                    overlay.enabled = nextEnabled;
                    overlay.overlaySprite = nextSprite;
                    overlay.tint = nextTint;
                    anyChanged = true;
                }

                if (GUILayout.Button("导入覆层图...", GUILayout.Width(100f)))
                {
                    Sprite imported = ImportLocalImage(
                        TagOverlayFolder,
                        "tag_" + tag.ToString().ToLowerInvariant());
                    if (imported != null)
                    {
                        Undo.RecordObject(catalog, "Import Tag Overlay");
                        overlay.overlaySprite = imported;
                        overlay.enabled = true;
                        anyChanged = true;
                    }
                }

                if (GUILayout.Button("清除", GUILayout.Width(50f)))
                {
                    Undo.RecordObject(catalog, "Clear Tag Overlay");
                    overlay.overlaySprite = null;
                    anyChanged = true;
                }

                Rect miniPreview = GUILayoutUtility.GetRect(32f, 32f, GUILayout.Width(32f), GUILayout.Height(32f));
                EditorGUI.DrawRect(miniPreview, new Color(0.16f, 0.18f, 0.22f, 1f));
                if (overlay.overlaySprite != null && overlay.enabled)
                {
                    DrawSpriteInRect(miniPreview, overlay.overlaySprite, overlay.tint, preserveAspect: true);
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            if (anyChanged)
            {
                EditorUtility.SetDirty(catalog);
                CardPresentationRuntime.ApplyCatalog(catalog, notify: true);
            }
        }

        private void DrawJsonSyncTab()
        {
            EditorGUILayout.HelpBox(
                "可将全库卡名、备注与图片路径导出为 JSON（方便在外部表格或批量脚本中编辑），再一键导入回 Catalog。",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("生成当前配置 JSON", GUILayout.Height(26f)))
            {
                jsonBuffer = BuildJsonExport();
                GUI.FocusControl(null);
                SetStatus("已生成全部基础牌的配置 JSON。", MessageType.Info);
            }

            if (GUILayout.Button("导出 JSON 到文件...", GUILayout.Height(26f)))
            {
                string path = EditorUtility.SaveFilePanel("导出卡牌名称与卡面配置", "", "card_presentation.json", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    jsonBuffer = BuildJsonExport();
                    File.WriteAllText(path, jsonBuffer);
                    SetStatus("已导出 JSON：" + path, MessageType.Info);
                }
            }

            if (GUILayout.Button("从 JSON 文件读取...", GUILayout.Height(26f)))
            {
                string path = EditorUtility.OpenFilePanel("读取卡牌配置 JSON", "", "json");
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    jsonBuffer = File.ReadAllText(path);
                    GUI.FocusControl(null);
                    SetStatus("已读取文件，点击「应用文本区 JSON」生效。", MessageType.Info);
                }
            }

            if (GUILayout.Button("应用文本区 JSON", GUILayout.Height(26f)))
            {
                ApplyJsonImport(jsonBuffer);
            }

            EditorGUILayout.EndHorizontal();

            GUILayout.Space(6f);
            jsonScroll = EditorGUILayout.BeginScrollView(jsonScroll, EditorStyles.helpBox);
            jsonBuffer = EditorGUILayout.TextArea(jsonBuffer, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        private string BuildJsonExport()
        {
            JsonExportBundle bundle = new JsonExportBundle();
            IReadOnlyList<CardDefinition> cards = CardDatabase.Instance.All;
            for (int i = 0; i < cards.Count; i++)
            {
                CardDefinition card = cards[i];
                catalog.TryGetEntry(card.Id, out CardPresentationCatalog.CardPresentationEntry entry);
                bundle.cards.Add(new JsonCardRecord
                {
                    id = card.Id,
                    defaultName = card.DefaultDisplayName,
                    displayName = entry != null ? (entry.displayName ?? string.Empty) : string.Empty,
                    upgradedDisplayName = entry != null ? (entry.upgradedDisplayName ?? string.Empty) : string.Empty,
                    intro = entry != null ? (entry.intro ?? string.Empty) : string.Empty,
                    artNote = entry != null ? (entry.artNote ?? string.Empty) : string.Empty,
                    spriteAssetPath = entry != null && entry.artSprite != null
                        ? AssetDatabase.GetAssetPath(entry.artSprite)
                        : string.Empty,
                    upgradedSpriteAssetPath = entry != null && entry.upgradedArtSprite != null
                        ? AssetDatabase.GetAssetPath(entry.upgradedArtSprite)
                        : string.Empty
                });
            }

            return SerializeJsonBundle(bundle);
        }

        private void ApplyJsonImport(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                SetStatus("JSON 文本为空，未执行导入。", MessageType.Warning);
                return;
            }

            JsonExportBundle bundle;
            try
            {
                bundle = ParseJsonBundle(json);
            }
            catch (Exception ex)
            {
                SetStatus("JSON 解析失败：" + ex.Message, MessageType.Error);
                return;
            }

            if (bundle == null || bundle.cards == null)
            {
                SetStatus("JSON 中没有有效的 cards 数组。", MessageType.Warning);
                return;
            }

            Undo.RecordObject(catalog, "Import Card Presentation JSON");
            int updated = 0;
            for (int i = 0; i < bundle.cards.Count; i++)
            {
                JsonCardRecord rec = bundle.cards[i];
                if (rec == null || string.IsNullOrEmpty(rec.id) || !CardDatabase.Instance.TryGet(rec.id, out CardDefinition def))
                {
                    continue;
                }

                CardPresentationCatalog.CardPresentationEntry entry = catalog.GetOrCreateEntry(def.BaseId);
                string nextName = rec.displayName ?? string.Empty;
                entry.displayName = string.Equals(nextName.Trim(), def.DefaultDisplayName, StringComparison.Ordinal)
                    ? string.Empty
                    : nextName.Trim();
                entry.upgradedDisplayName = rec.upgradedDisplayName != null ? rec.upgradedDisplayName.Trim() : string.Empty;
                entry.intro = rec.intro != null ? rec.intro.Trim() : string.Empty;
                entry.artNote = rec.artNote ?? string.Empty;

                if (!string.IsNullOrEmpty(rec.spriteAssetPath))
                {
                    Sprite loaded = AssetDatabase.LoadAssetAtPath<Sprite>(rec.spriteAssetPath);
                    if (loaded != null)
                    {
                        entry.artSprite = loaded;
                    }
                }

                if (!string.IsNullOrEmpty(rec.upgradedSpriteAssetPath))
                {
                    Sprite loadedUp = AssetDatabase.LoadAssetAtPath<Sprite>(rec.upgradedSpriteAssetPath);
                    if (loadedUp != null)
                    {
                        entry.upgradedArtSprite = loadedUp;
                    }
                }

                updated++;
            }

            SaveAndApply(showNotice: false);
            SetStatus($"已成功导入并更新 {updated} 张卡牌配置。", MessageType.Info);
        }

        private void AutoBindFolderSprites()
        {
            EnsureFolder("Assets/Art");
            EnsureFolder(CardArtFolder);

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { CardArtFolder });
            Dictionary<string, Sprite> byFileName = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                string fileName = Path.GetFileNameWithoutExtension(path);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null && !string.IsNullOrEmpty(fileName) && !byFileName.ContainsKey(fileName))
                {
                    byFileName[fileName] = sprite;
                }
            }

            Undo.RecordObject(catalog, "Auto Bind Card Sprites");
            int boundCount = 0;
            IReadOnlyList<CardDefinition> cards = CardDatabase.Instance.All;
            for (int i = 0; i < cards.Count; i++)
            {
                CardDefinition card = cards[i];
                CardPresentationCatalog.CardPresentationEntry entry = catalog.GetOrCreateEntry(card.Id);
                if (byFileName.TryGetValue(card.Id, out Sprite baseSprite) && baseSprite != null)
                {
                    entry.artSprite = baseSprite;
                    boundCount++;
                }

                if (byFileName.TryGetValue(card.Id + "+", out Sprite upSprite) ||
                    byFileName.TryGetValue(card.Id + "_plus", out upSprite))
                {
                    entry.upgradedArtSprite = upSprite;
                }
            }

            SaveAndApply(showNotice: false);
            SetStatus($"已扫描 {CardArtFolder}，匹配绑定 {boundCount} 张卡图。", MessageType.Info);
        }

        private Sprite ImportLocalImageForCard(string cardId, bool isUpgraded)
        {
            string fileName = isUpgraded ? cardId + "_plus" : cardId;
            return ImportLocalImage(CardArtFolder, fileName);
        }

        private Sprite ImportLocalImage(string targetUnityFolder, string targetBaseName)
        {
            string sourcePath = EditorUtility.OpenFilePanel(
                "选择卡面图片",
                "",
                "png,jpg,jpeg,webp,tga");
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                return null;
            }

            EnsureFolder("Assets/Art");
            EnsureFolder(targetUnityFolder);

            string ext = Path.GetExtension(sourcePath);
            if (string.IsNullOrEmpty(ext))
            {
                ext = ".png";
            }

            string assetPath = targetUnityFolder + "/" + targetBaseName + ext.ToLowerInvariant();
            string fullDestPath = Path.GetFullPath(assetPath);
            if (!string.Equals(Path.GetFullPath(sourcePath), fullDestPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourcePath, fullDestPath, overwrite: true);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    changed = true;
                }

                if (importer.spriteImportMode != SpriteImportMode.Single)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                }
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite != null)
            {
                SetStatus("已导入卡面图片：" + assetPath, MessageType.Info);
            }
            else
            {
                SetStatus("图片导入成功但未能读取为 Sprite：" + assetPath, MessageType.Warning);
            }

            return sprite;
        }

        private void SaveAndApply(bool showNotice)
        {
            if (catalog == null)
            {
                return;
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            CardPresentationRuntime.ApplyCatalog(catalog, notify: true);
            if (showNotice)
            {
                SetStatus("已保存 CardPresentationCatalog 并同步所有卡牌名称与卡面。", MessageType.Info);
            }
        }

        private List<CardDefinition> GetFilteredCards()
        {
            IReadOnlyList<CardDefinition> all = CardDatabase.Instance.All;
            List<CardDefinition> result = new List<CardDefinition>(all.Count);
            CardTag selectedTag = tagFilterIndex <= 0
                ? CardTag.None
                : CardPresentationCatalog.OrderedTags[tagFilterIndex - 1];
            string query = (searchQuery ?? string.Empty).Trim();

            for (int i = 0; i < all.Count; i++)
            {
                CardDefinition card = all[i];
                if (sizeFilter > 0 && card.SlotSize != sizeFilter)
                {
                    continue;
                }

                if (selectedTag != CardTag.None && !card.HasTag(selectedTag))
                {
                    continue;
                }

                catalog.TryGetEntry(card.Id, out CardPresentationCatalog.CardPresentationEntry entry);
                bool hasArt = entry != null && entry.artSprite != null;
                bool renamed = !string.Equals(card.DisplayName, card.DefaultDisplayName, StringComparison.Ordinal);

                if (statusFilter == StatusFilter.MissingArt && hasArt)
                {
                    continue;
                }

                if (statusFilter == StatusFilter.RenamedOnly && !renamed)
                {
                    continue;
                }

                if (statusFilter == StatusFilter.PlaceholdersOnly &&
                    !card.Id.StartsWith("placeholder_", StringComparison.OrdinalIgnoreCase) &&
                    !card.DefaultDisplayName.Contains("占位符"))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(query))
                {
                    bool hit =
                        card.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        card.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        card.DefaultDisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (entry != null && !string.IsNullOrEmpty(entry.intro) &&
                         entry.intro.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (entry != null && !string.IsNullOrEmpty(entry.artNote) &&
                         entry.artNote.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit)
                    {
                        continue;
                    }
                }

                result.Add(card);
            }

            return result;
        }

        private CardDefinition GetSelectedCard(List<CardDefinition> filtered)
        {
            if (!string.IsNullOrEmpty(selectedCardId) &&
                CardDatabase.Instance.TryGet(selectedCardId, out CardDefinition found) &&
                !found.IsUpgraded)
            {
                return found;
            }

            return filtered.Count > 0 ? filtered[0] : null;
        }

        private string[] BuildTagFilterLabels()
        {
            CardTag[] tags = CardPresentationCatalog.OrderedTags;
            string[] labels = new string[tags.Length + 1];
            labels[0] = "全部词条";
            for (int i = 0; i < tags.Length; i++)
            {
                labels[i + 1] = CardText.TagName(tags[i]);
            }

            return labels;
        }

        private void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
        }

        private static void EnsureFolder(string unityFolderPath)
        {
            if (AssetDatabase.IsValidFolder(unityFolderPath))
            {
                return;
            }

            int slash = unityFolderPath.LastIndexOf('/');
            if (slash <= 0)
            {
                return;
            }

            string parent = unityFolderPath.Substring(0, slash);
            string child = unityFolderPath.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, child);
        }

        private static void DrawSpriteInRect(Rect targetRect, Sprite sprite, Color tint, bool preserveAspect)
        {
            if (sprite == null || sprite.texture == null)
            {
                return;
            }

            Texture2D tex = sprite.texture;
            Rect texRect = sprite.textureRect;
            if (tex.width <= 0 || tex.height <= 0 || texRect.width <= 0f || texRect.height <= 0f)
            {
                return;
            }

            Rect drawRect = targetRect;
            if (preserveAspect)
            {
                float spriteAspect = texRect.width / texRect.height;
                float targetAspect = targetRect.width / Mathf.Max(1f, targetRect.height);
                if (spriteAspect > targetAspect)
                {
                    float h = targetRect.width / spriteAspect;
                    drawRect = new Rect(targetRect.x, targetRect.y + (targetRect.height - h) * 0.5f, targetRect.width, h);
                }
                else
                {
                    float w = targetRect.height * spriteAspect;
                    drawRect = new Rect(targetRect.x + (targetRect.width - w) * 0.5f, targetRect.y, w, targetRect.height);
                }
            }

            Rect uv = new Rect(
                texRect.x / tex.width,
                texRect.y / tex.height,
                texRect.width / tex.width,
                texRect.height / tex.height);

            Color prev = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(drawRect, tex, uv, alphaBlend: true);
            GUI.color = prev;
        }

        private static void DrawPreviewBorder(Rect rect, Color color, float thickness, float tick)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);

            float leg = thickness * 1.7f;
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, tick, leg), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, leg, tick), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - tick, rect.y, tick, leg), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - leg, rect.y, leg, tick), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - leg, tick, leg), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - tick, leg, tick), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - tick, rect.yMax - leg, tick, leg), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - leg, rect.yMax - tick, leg, tick), color);
        }

        private static string SerializeJsonBundle(JsonExportBundle bundle)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.AppendLine("{");
            sb.AppendLine("  \"cards\": [");
            for (int i = 0; i < bundle.cards.Count; i++)
            {
                JsonCardRecord r = bundle.cards[i];
                sb.AppendLine("    {");
                AppendJsonField(sb, "id", r.id, trailingComma: true);
                AppendJsonField(sb, "defaultName", r.defaultName, trailingComma: true);
                AppendJsonField(sb, "displayName", r.displayName, trailingComma: true);
                AppendJsonField(sb, "upgradedDisplayName", r.upgradedDisplayName, trailingComma: true);
                AppendJsonField(sb, "intro", r.intro, trailingComma: true);
                AppendJsonField(sb, "artNote", r.artNote, trailingComma: true);
                AppendJsonField(sb, "spriteAssetPath", r.spriteAssetPath, trailingComma: true);
                AppendJsonField(sb, "upgradedSpriteAssetPath", r.upgradedSpriteAssetPath, trailingComma: false);
                sb.Append(i + 1 < bundle.cards.Count ? "    }," : "    }");
                sb.AppendLine();
            }

            sb.AppendLine("  ]");
            sb.Append("}");
            return sb.ToString();
        }

        private static void AppendJsonField(StringBuilder sb, string key, string value, bool trailingComma)
        {
            sb.Append("      \"");
            sb.Append(key);
            sb.Append("\": \"");
            AppendJsonEscaped(sb, value ?? string.Empty);
            sb.Append(trailingComma ? "\"," : "\"");
            sb.AppendLine();
        }

        private static void AppendJsonEscaped(StringBuilder sb, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                switch (ch)
                {
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (ch < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(((int)ch).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(ch);
                        }

                        break;
                }
            }
        }

        private static JsonExportBundle ParseJsonBundle(string json)
        {
            JsonExportBundle bundle = new JsonExportBundle();
            int index = 0;
            SkipWs(json, ref index);
            ExpectChar(json, ref index, '{');
            while (index < json.Length)
            {
                SkipWs(json, ref index);
                if (PeekChar(json, index) == '}')
                {
                    index++;
                    break;
                }

                string key = ReadJsonString(json, ref index);
                SkipWs(json, ref index);
                ExpectChar(json, ref index, ':');
                SkipWs(json, ref index);

                if (string.Equals(key, "cards", StringComparison.Ordinal))
                {
                    ExpectChar(json, ref index, '[');
                    while (index < json.Length)
                    {
                        SkipWs(json, ref index);
                        if (PeekChar(json, index) == ']')
                        {
                            index++;
                            break;
                        }

                        bundle.cards.Add(ReadCardRecord(json, ref index));
                        SkipWs(json, ref index);
                        if (PeekChar(json, index) == ',')
                        {
                            index++;
                        }
                    }
                }
                else
                {
                    SkipJsonValue(json, ref index);
                }

                SkipWs(json, ref index);
                if (PeekChar(json, index) == ',')
                {
                    index++;
                }
            }

            return bundle;
        }

        private static JsonCardRecord ReadCardRecord(string json, ref int index)
        {
            JsonCardRecord record = new JsonCardRecord();
            ExpectChar(json, ref index, '{');
            while (index < json.Length)
            {
                SkipWs(json, ref index);
                if (PeekChar(json, index) == '}')
                {
                    index++;
                    break;
                }

                string field = ReadJsonString(json, ref index);
                SkipWs(json, ref index);
                ExpectChar(json, ref index, ':');
                SkipWs(json, ref index);

                string value = PeekChar(json, index) == '"'
                    ? ReadJsonString(json, ref index)
                    : SkipJsonScalar(json, ref index);

                switch (field)
                {
                    case "id":
                        record.id = value;
                        break;
                    case "defaultName":
                        record.defaultName = value;
                        break;
                    case "displayName":
                        record.displayName = value;
                        break;
                    case "upgradedDisplayName":
                        record.upgradedDisplayName = value;
                        break;
                    case "intro":
                        record.intro = value;
                        break;
                    case "artNote":
                        record.artNote = value;
                        break;
                    case "spriteAssetPath":
                        record.spriteAssetPath = value;
                        break;
                    case "upgradedSpriteAssetPath":
                        record.upgradedSpriteAssetPath = value;
                        break;
                }

                SkipWs(json, ref index);
                if (PeekChar(json, index) == ',')
                {
                    index++;
                }
            }

            return record;
        }

        private static string ReadJsonString(string json, ref int index)
        {
            ExpectChar(json, ref index, '"');
            StringBuilder sb = new StringBuilder();
            while (index < json.Length)
            {
                char ch = json[index++];
                if (ch == '"')
                {
                    return sb.ToString();
                }

                if (ch != '\\')
                {
                    sb.Append(ch);
                    continue;
                }

                if (index >= json.Length)
                {
                    break;
                }

                char esc = json[index++];
                switch (esc)
                {
                    case '"':
                    case '\\':
                    case '/':
                        sb.Append(esc);
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case 't':
                        sb.Append('\t');
                        break;
                    case 'b':
                        sb.Append('\b');
                        break;
                    case 'f':
                        sb.Append('\f');
                        break;
                    case 'u':
                        if (index + 4 <= json.Length)
                        {
                            string hex = json.Substring(index, 4);
                            if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int code))
                            {
                                sb.Append((char)code);
                            }

                            index += 4;
                        }

                        break;
                    default:
                        sb.Append(esc);
                        break;
                }
            }

            throw new FormatException("Unterminated JSON string.");
        }

        private static string SkipJsonScalar(string json, ref int index)
        {
            int start = index;
            while (index < json.Length)
            {
                char ch = json[index];
                if (ch == ',' || ch == '}' || ch == ']' || char.IsWhiteSpace(ch))
                {
                    break;
                }

                index++;
            }

            string token = json.Substring(start, index - start);
            return string.Equals(token, "null", StringComparison.Ordinal) ? string.Empty : token;
        }

        private static void SkipJsonValue(string json, ref int index)
        {
            SkipWs(json, ref index);
            char ch = PeekChar(json, index);
            if (ch == '"')
            {
                ReadJsonString(json, ref index);
            }
            else if (ch == '{')
            {
                int depth = 0;
                while (index < json.Length)
                {
                    char c = json[index++];
                    if (c == '"')
                    {
                        index--;
                        ReadJsonString(json, ref index);
                    }
                    else if (c == '{')
                    {
                        depth++;
                    }
                    else if (c == '}' && --depth == 0)
                    {
                        break;
                    }
                }
            }
            else if (ch == '[')
            {
                int depth = 0;
                while (index < json.Length)
                {
                    char c = json[index++];
                    if (c == '"')
                    {
                        index--;
                        ReadJsonString(json, ref index);
                    }
                    else if (c == '[')
                    {
                        depth++;
                    }
                    else if (c == ']' && --depth == 0)
                    {
                        break;
                    }
                }
            }
            else
            {
                SkipJsonScalar(json, ref index);
            }
        }

        private static void SkipWs(string json, ref int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }
        }

        private static char PeekChar(string json, int index)
        {
            return index >= 0 && index < json.Length ? json[index] : '\0';
        }

        private static void ExpectChar(string json, ref int index, char expected)
        {
            if (index >= json.Length || json[index] != expected)
            {
                throw new FormatException($"Expected '{expected}' at index {index}.");
            }

            index++;
        }
    }
}
