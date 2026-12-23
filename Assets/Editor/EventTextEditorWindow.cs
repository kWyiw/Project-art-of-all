using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 编辑器启动与域重载时自动载入 EventTextCatalog，使事件文案覆写即时生效。
    /// </summary>
    [InitializeOnLoad]
    internal static class EventTextEditorBootstrap
    {
        static EventTextEditorBootstrap()
        {
            EditorApplication.delayCall += SyncFromAsset;
        }

        internal static void SyncFromAsset()
        {
            EventTextCatalog catalog =
                AssetDatabase.LoadAssetAtPath<EventTextCatalog>(EventTextCatalog.AssetPath);
            if (catalog != null)
            {
                EventTextRuntime.ApplyCatalog(catalog, notify: false);
            }
        }
    }

    [CustomEditor(typeof(EventTextCatalog))]
    public sealed class EventTextCatalogInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("事件文本配置资产", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("推荐使用可视化工具修改事件标题、描述与各选项文案。", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(4f);
            if (GUILayout.Button("打开事件文本编辑器", GUILayout.Height(30f)))
            {
                EventTextEditorWindow.Open();
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);
            DrawDefaultInspector();
        }
    }

    /// <summary>
    /// Unity 可视化事件文本编辑器：专门用于修改全部事件的标题、正文描述及各选项的名称与描述文本。
    /// </summary>
    public sealed class EventTextEditorWindow : EditorWindow
    {
        private enum EditorTab
        {
            EditEvents = 0,
            JsonSync = 1
        }

        private sealed class JsonOptionRecord
        {
            public string defaultLabel = string.Empty;
            public string label = string.Empty;
            public string defaultDescription = string.Empty;
            public string description = string.Empty;
        }

        private sealed class JsonEventRecord
        {
            public string id = string.Empty;
            public string defaultTitle = string.Empty;
            public string title = string.Empty;
            public string defaultDescription = string.Empty;
            public string description = string.Empty;
            public List<JsonOptionRecord> options = new List<JsonOptionRecord>();
        }

        [SerializeField] private EditorTab activeTab = EditorTab.EditEvents;
        [SerializeField] private string selectedEventId = string.Empty;
        [SerializeField] private string searchQuery = string.Empty;
        [SerializeField] private int stageFilter;

        private EventTextCatalog catalog;
        private Vector2 listScroll;
        private Vector2 detailScroll;
        private Vector2 jsonScroll;
        private string jsonBuffer = string.Empty;
        private string statusMessage = string.Empty;
        private MessageType statusType = MessageType.None;

        [MenuItem("Tools/Project Art of All/事件文本编辑器", false, 11)]
        public static void Open()
        {
            EventTextEditorWindow window = GetWindow<EventTextEditorWindow>("事件文本编辑器");
            window.minSize = new Vector2(920f, 600f);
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
            catalog = AssetDatabase.LoadAssetAtPath<EventTextCatalog>(EventTextCatalog.AssetPath);
            if (catalog == null && createIfMissing)
            {
                EnsureFolder("Assets/Resources");
                EnsureFolder("Assets/Resources/EventText");
                catalog = CreateInstance<EventTextCatalog>();
                catalog.EnsureDefaultsForCatalog();
                AssetDatabase.CreateAsset(catalog, EventTextCatalog.AssetPath);
                AssetDatabase.SaveAssets();
                SetStatus("已创建事件文本配置资产：" + EventTextCatalog.AssetPath, MessageType.Info);
            }

            if (catalog != null)
            {
                catalog.EnsureDefaultsForCatalog();
                EventTextRuntime.ApplyCatalog(catalog, notify: false);
            }

            if (string.IsNullOrEmpty(selectedEventId) && MatchEventCatalog.All.Count > 0)
            {
                selectedEventId = MatchEventCatalog.All[0].Id;
            }
        }

        private void OnGUI()
        {
            if (catalog == null)
            {
                EditorGUILayout.HelpBox("未找到 EventTextCatalog 资产。", MessageType.Warning);
                if (GUILayout.Button("立即初始化配置资产", GUILayout.Height(30f)))
                {
                    EnsureCatalogLoaded(createIfMissing: true);
                }

                return;
            }

            DrawTopToolbar();
            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }

            if (activeTab == EditorTab.EditEvents)
            {
                DrawEventsTab();
            }
            else
            {
                DrawJsonSyncTab();
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            activeTab = (EditorTab)GUILayout.Toolbar(
                (int)activeTab,
                new[] { "事件文本编辑", "JSON 批量导入 / 导出" },
                EditorStyles.toolbarButton,
                GUILayout.Width(280f));

            GUILayout.FlexibleSpace();

            IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
            int modifiedCount = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (IsEventModified(all[i]))
                {
                    modifiedCount++;
                }
            }

            GUILayout.Label($"共 {all.Count} 个事件 · 已修改 {modifiedCount} 个", EditorStyles.miniLabel);
            GUILayout.Space(8f);

            if (GUILayout.Button("全部恢复默认文本", EditorStyles.toolbarButton))
            {
                if (EditorUtility.DisplayDialog(
                    "恢复全部默认事件文本",
                    "确定要清空所有自定义事件标题、描述与选项文本，恢复为代码默认文案吗？",
                    "确定恢复",
                    "取消"))
                {
                    ResetAllEvents();
                }
            }

            if (GUILayout.Button("保存并同步", EditorStyles.toolbarButton))
            {
                SaveAndApply(showNotice: true);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawEventsTab()
        {
            EditorGUILayout.BeginHorizontal();

            // ── 左栏：事件列表 ─────────────────────────────────────────────────
            EditorGUILayout.BeginVertical(GUILayout.Width(280f));
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("搜索", GUILayout.Width(32f));
            searchQuery = EditorGUILayout.TextField(searchQuery);
            if (GUILayout.Button("×", GUILayout.Width(22f)))
            {
                searchQuery = string.Empty;
                GUI.FocusControl(null);
            }

            EditorGUILayout.EndHorizontal();

            stageFilter = EditorGUILayout.IntPopup(
                "阶段筛选",
                stageFilter,
                new[] { "全部阶段", "阶段 ①", "阶段 ②", "阶段 ③" },
                new[] { 0, 1, 2, 3 });
            EditorGUILayout.EndVertical();

            List<MatchEventDefinition> filtered = GetFilteredEvents();
            listScroll = EditorGUILayout.BeginScrollView(listScroll, EditorStyles.helpBox);
            for (int i = 0; i < filtered.Count; i++)
            {
                MatchEventDefinition ev = filtered[i];
                bool selected = string.Equals(ev.Id, selectedEventId, StringComparison.Ordinal);
                bool modified = IsEventModified(ev);

                GUIStyle rowStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    alignment = TextAnchor.MiddleLeft,
                    richText = true,
                    fixedHeight = 38f
                };

                Color prevBg = GUI.backgroundColor;
                if (selected)
                {
                    GUI.backgroundColor = new Color(0.55f, 0.78f, 0.96f, 1f);
                }
                else if (modified)
                {
                    GUI.backgroundColor = new Color(0.88f, 0.95f, 0.88f, 1f);
                }

                string badge = modified ? "<color=#1565C0>[已改]</color>" : "<color=#777777>[默认]</color>";
                string stage = EventCatalogMetadata.StageLabel(ev);
                string label = $"{badge} <b>{ev.Title}</b>\n<size=10>{ev.Id} · {stage} · {ev.Options.Count} 个选项</size>";
                if (GUILayout.Button(label, rowStyle))
                {
                    selectedEventId = ev.Id;
                    GUI.FocusControl(null);
                }

                GUI.backgroundColor = prevBg;
            }

            if (filtered.Count == 0)
            {
                EditorGUILayout.LabelField("没有匹配的事件。", EditorStyles.centeredGreyMiniLabel);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            // ── 右栏：事件文本编辑区 ─────────────────────────────────────────────
            MatchEventDefinition current = GetSelectedEvent(filtered);
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (current != null)
            {
                DrawEventEditor(current);
            }
            else
            {
                EditorGUILayout.HelpBox("请在左侧选择一个事件。", MessageType.Info);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();
        }

        private void DrawEventEditor(MatchEventDefinition ev)
        {
            EventTextCatalog.EventTextEntry entry = catalog.GetOrCreateEntry(ev);
            bool changed = false;

            // 事件基础信息
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"{ev.Title}  ({ev.Id})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("默认标题", ev.DefaultTitle);
            EditorGUILayout.LabelField("出现阶段", EventCatalogMetadata.StageLabel(ev));
            IReadOnlyList<CardDefinition> linkedCards = EventCatalogMetadata.LinkedCardsOf(ev);
            if (linkedCards.Count > 0)
            {
                string[] names = new string[linkedCards.Count];
                for (int i = 0; i < linkedCards.Count; i++)
                {
                    names[i] = linkedCards[i].DisplayName;
                }

                EditorGUILayout.LabelField("关联限定牌", string.Join("、", names));
            }

            EditorGUILayout.EndVertical();

            GUILayout.Space(6f);

            // 事件主标题与描述
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("事件主文本（留空则自动使用默认文案）", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            string nextTitle = EditorGUILayout.TextField("事件标题", entry.title ?? string.Empty);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Event Title");
                entry.title = nextTitle;
                changed = true;
            }

            if (GUILayout.Button("填入原文", GUILayout.Width(68f)))
            {
                Undo.RecordObject(catalog, "Fill Default Event Title");
                entry.title = ev.DefaultTitle;
                changed = true;
            }

            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                Undo.RecordObject(catalog, "Clear Event Title");
                entry.title = string.Empty;
                changed = true;
            }

            EditorGUILayout.EndHorizontal();
            if (string.IsNullOrWhiteSpace(entry.title))
            {
                EditorGUILayout.LabelField("当前生效默认标题：" + ev.DefaultTitle, EditorStyles.miniLabel);
            }

            GUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("事件描述", EditorStyles.miniBoldLabel);
            if (GUILayout.Button("填入原描述", GUILayout.Width(78f)))
            {
                Undo.RecordObject(catalog, "Fill Default Event Description");
                entry.description = ev.DefaultDescription;
                changed = true;
            }

            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                Undo.RecordObject(catalog, "Clear Event Description");
                entry.description = string.Empty;
                changed = true;
            }

            EditorGUILayout.EndHorizontal();

            EditorGUI.BeginChangeCheck();
            string nextDesc = EditorGUILayout.TextArea(entry.description ?? string.Empty, GUILayout.MinHeight(54f));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(catalog, "Edit Event Description");
                entry.description = nextDesc;
                changed = true;
            }

            if (string.IsNullOrEmpty(entry.description))
            {
                EditorGUILayout.HelpBox("当前生效默认描述：" + ev.DefaultDescription, MessageType.None);
            }

            EditorGUILayout.EndVertical();

            GUILayout.Space(8f);

            // 各个选项文本
            for (int i = 0; i < ev.Options.Count; i++)
            {
                MatchEventOption opt = ev.Options[i];
                EventTextCatalog.EventOptionTextEntry optEntry = entry.options[i];

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"选项 {i + 1}：{opt.Label}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    "机制参考",
                    $"消耗：{EventCatalogMetadata.FormatOptionCost(opt)}  ·  效果：{EventCatalogMetadata.FormatOptionEffect(opt)}",
                    EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                string nextOptLabel = EditorGUILayout.TextField("选项名称", optEntry.label ?? string.Empty);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(catalog, "Edit Event Option Label");
                    optEntry.label = nextOptLabel;
                    changed = true;
                }

                if (GUILayout.Button("填入原文", GUILayout.Width(68f)))
                {
                    Undo.RecordObject(catalog, "Fill Default Option Label");
                    optEntry.label = opt.DefaultLabel;
                    changed = true;
                }

                if (GUILayout.Button("清空", GUILayout.Width(48f)))
                {
                    Undo.RecordObject(catalog, "Clear Option Label");
                    optEntry.label = string.Empty;
                    changed = true;
                }

                EditorGUILayout.EndHorizontal();
                if (string.IsNullOrWhiteSpace(optEntry.label))
                {
                    EditorGUILayout.LabelField("当前生效默认选项名：" + opt.DefaultLabel, EditorStyles.miniLabel);
                }

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("选项描述", EditorStyles.miniBoldLabel);
                if (GUILayout.Button("填入原描述", GUILayout.Width(78f)))
                {
                    Undo.RecordObject(catalog, "Fill Default Option Description");
                    optEntry.description = opt.DefaultDescription;
                    changed = true;
                }

                if (GUILayout.Button("清空", GUILayout.Width(48f)))
                {
                    Undo.RecordObject(catalog, "Clear Option Description");
                    optEntry.description = string.Empty;
                    changed = true;
                }

                EditorGUILayout.EndHorizontal();

                EditorGUI.BeginChangeCheck();
                string nextOptDesc = EditorGUILayout.TextArea(optEntry.description ?? string.Empty, GUILayout.MinHeight(42f));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(catalog, "Edit Event Option Description");
                    optEntry.description = nextOptDesc;
                    changed = true;
                }

                if (string.IsNullOrEmpty(optEntry.description))
                {
                    EditorGUILayout.LabelField("当前生效默认选项描述：" + opt.DefaultDescription, EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUILayout.EndVertical();
                GUILayout.Space(6f);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("恢复本事件默认文本", GUILayout.Height(26f)))
            {
                Undo.RecordObject(catalog, "Reset Single Event Text");
                entry.title = string.Empty;
                entry.description = string.Empty;
                for (int i = 0; i < entry.options.Count; i++)
                {
                    entry.options[i].label = string.Empty;
                    entry.options[i].description = string.Empty;
                }

                changed = true;
                GUI.FocusControl(null);
            }

            if (GUILayout.Button("保存资产", GUILayout.Width(120f), GUILayout.Height(26f)))
            {
                SaveAndApply(showNotice: true);
            }

            EditorGUILayout.EndHorizontal();

            if (changed)
            {
                EditorUtility.SetDirty(catalog);
                EventTextRuntime.ApplyCatalog(catalog, notify: true);
                Repaint();
            }
        }

        private void DrawJsonSyncTab()
        {
            EditorGUILayout.HelpBox(
                "可导出全部事件与选项文本为 JSON（方便批量编辑文案），修改后再粘贴或导入文件应用。",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("生成当前文本 JSON", GUILayout.Height(26f)))
            {
                jsonBuffer = BuildJsonExport();
                GUI.FocusControl(null);
                SetStatus("已生成全部事件文本 JSON。", MessageType.Info);
            }

            if (GUILayout.Button("导出 JSON 文件...", GUILayout.Height(26f)))
            {
                string path = EditorUtility.SaveFilePanel("导出事件文本配置", "", "event_texts.json", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    jsonBuffer = BuildJsonExport();
                    File.WriteAllText(path, jsonBuffer, Encoding.UTF8);
                    SetStatus("已导出到：" + path, MessageType.Info);
                }
            }

            if (GUILayout.Button("从 JSON 文件读取...", GUILayout.Height(26f)))
            {
                string path = EditorUtility.OpenFilePanel("读取事件文本 JSON", "", "json");
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    jsonBuffer = File.ReadAllText(path, Encoding.UTF8);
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
            IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
            List<JsonEventRecord> list = new List<JsonEventRecord>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                MatchEventDefinition ev = all[i];
                catalog.TryGetEntry(ev.Id, out EventTextCatalog.EventTextEntry entry);
                JsonEventRecord record = new JsonEventRecord
                {
                    id = ev.Id,
                    defaultTitle = ev.DefaultTitle,
                    title = entry != null ? (entry.title ?? string.Empty) : string.Empty,
                    defaultDescription = ev.DefaultDescription,
                    description = entry != null ? (entry.description ?? string.Empty) : string.Empty
                };

                for (int j = 0; j < ev.Options.Count; j++)
                {
                    MatchEventOption opt = ev.Options[j];
                    EventTextCatalog.EventOptionTextEntry optEntry =
                        entry != null && entry.options != null && j < entry.options.Count
                            ? entry.options[j]
                            : null;
                    record.options.Add(new JsonOptionRecord
                    {
                        defaultLabel = opt.DefaultLabel,
                        label = optEntry != null ? (optEntry.label ?? string.Empty) : string.Empty,
                        defaultDescription = opt.DefaultDescription,
                        description = optEntry != null ? (optEntry.description ?? string.Empty) : string.Empty
                    });
                }

                list.Add(record);
            }

            return SerializeJson(list);
        }

        private void ApplyJsonImport(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                SetStatus("JSON 文本为空，未执行导入。", MessageType.Warning);
                return;
            }

            List<JsonEventRecord> records;
            try
            {
                records = ParseJson(json);
            }
            catch (Exception ex)
            {
                SetStatus("JSON 解析失败：" + ex.Message, MessageType.Error);
                return;
            }

            IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
            Dictionary<string, MatchEventDefinition> byId =
                new Dictionary<string, MatchEventDefinition>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                byId[all[i].Id] = all[i];
            }

            Undo.RecordObject(catalog, "Import Event Text JSON");
            int updated = 0;
            for (int i = 0; i < records.Count; i++)
            {
                JsonEventRecord rec = records[i];
                if (rec == null || string.IsNullOrEmpty(rec.id) || !byId.TryGetValue(rec.id, out MatchEventDefinition def))
                {
                    continue;
                }

                EventTextCatalog.EventTextEntry entry = catalog.GetOrCreateEntry(def);
                string nextTitle = (rec.title ?? string.Empty).Trim();
                entry.title = string.Equals(nextTitle, def.DefaultTitle, StringComparison.Ordinal)
                    ? string.Empty
                    : nextTitle;

                string nextDesc = rec.description ?? string.Empty;
                entry.description = string.Equals(nextDesc, def.DefaultDescription, StringComparison.Ordinal)
                    ? string.Empty
                    : nextDesc;

                if (rec.options != null)
                {
                    int optCount = Math.Min(def.Options.Count, rec.options.Count);
                    for (int j = 0; j < optCount; j++)
                    {
                        JsonOptionRecord optRec = rec.options[j];
                        if (optRec == null)
                        {
                            continue;
                        }

                        MatchEventOption optDef = def.Options[j];
                        EventTextCatalog.EventOptionTextEntry optEntry = entry.options[j];
                        string nextLabel = (optRec.label ?? string.Empty).Trim();
                        optEntry.label = string.Equals(nextLabel, optDef.DefaultLabel, StringComparison.Ordinal)
                            ? string.Empty
                            : nextLabel;

                        string nextOptDesc = optRec.description ?? string.Empty;
                        optEntry.description = string.Equals(nextOptDesc, optDef.DefaultDescription, StringComparison.Ordinal)
                            ? string.Empty
                            : nextOptDesc;
                    }
                }

                updated++;
            }

            SaveAndApply(showNotice: false);
            SetStatus($"已成功导入并更新 {updated} 个事件的文本配置。", MessageType.Info);
        }

        private void ResetAllEvents()
        {
            Undo.RecordObject(catalog, "Reset All Event Texts");
            for (int i = 0; i < catalog.Events.Count; i++)
            {
                EventTextCatalog.EventTextEntry entry = catalog.Events[i];
                if (entry == null)
                {
                    continue;
                }

                entry.title = string.Empty;
                entry.description = string.Empty;
                if (entry.options != null)
                {
                    for (int j = 0; j < entry.options.Count; j++)
                    {
                        entry.options[j].label = string.Empty;
                        entry.options[j].description = string.Empty;
                    }
                }
            }

            GUI.FocusControl(null);
            SaveAndApply(showNotice: false);
            SetStatus("已恢复全部事件为默认文本。", MessageType.Info);
        }

        private void SaveAndApply(bool showNotice)
        {
            if (catalog == null)
            {
                return;
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            EventTextRuntime.ApplyCatalog(catalog, notify: true);
            if (showNotice)
            {
                SetStatus("已保存 EventTextCatalog 并同步全部事件文案。", MessageType.Info);
            }
        }

        private bool IsEventModified(MatchEventDefinition ev)
        {
            if (ev == null)
            {
                return false;
            }

            if (!string.Equals(ev.Title, ev.DefaultTitle, StringComparison.Ordinal) ||
                !string.Equals(ev.Description, ev.DefaultDescription, StringComparison.Ordinal))
            {
                return true;
            }

            for (int i = 0; i < ev.Options.Count; i++)
            {
                MatchEventOption opt = ev.Options[i];
                if (!string.Equals(opt.Label, opt.DefaultLabel, StringComparison.Ordinal) ||
                    !string.Equals(opt.Description, opt.DefaultDescription, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private List<MatchEventDefinition> GetFilteredEvents()
        {
            IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
            List<MatchEventDefinition> result = new List<MatchEventDefinition>(all.Count);
            string query = (searchQuery ?? string.Empty).Trim();

            for (int i = 0; i < all.Count; i++)
            {
                MatchEventDefinition ev = all[i];
                if (stageFilter > 0)
                {
                    EventStageFlags stages = EventCatalogMetadata.StagesOf(ev);
                    bool matchStage =
                        (stageFilter == 1 && (stages & EventStageFlags.Stage1) != 0) ||
                        (stageFilter == 2 && (stages & EventStageFlags.Stage2) != 0) ||
                        (stageFilter == 3 && (stages & EventStageFlags.Stage3) != 0);
                    if (!matchStage)
                    {
                        continue;
                    }
                }

                if (!string.IsNullOrEmpty(query))
                {
                    bool hit =
                        ev.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ev.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ev.DefaultTitle.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ev.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit)
                    {
                        for (int j = 0; j < ev.Options.Count; j++)
                        {
                            MatchEventOption opt = ev.Options[j];
                            if (opt.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                opt.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                hit = true;
                                break;
                            }
                        }
                    }

                    if (!hit)
                    {
                        continue;
                    }
                }

                result.Add(ev);
            }

            return result;
        }

        private MatchEventDefinition GetSelectedEvent(List<MatchEventDefinition> filtered)
        {
            if (!string.IsNullOrEmpty(selectedEventId))
            {
                IReadOnlyList<MatchEventDefinition> all = MatchEventCatalog.All;
                for (int i = 0; i < all.Count; i++)
                {
                    if (string.Equals(all[i].Id, selectedEventId, StringComparison.Ordinal))
                    {
                        return all[i];
                    }
                }
            }

            return filtered.Count > 0 ? filtered[0] : null;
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

        // ── 无外部依赖的纯 C# JSON 读写 ────────────────────────────────────────

        private static string SerializeJson(List<JsonEventRecord> events)
        {
            StringBuilder sb = new StringBuilder(2048);
            sb.AppendLine("{");
            sb.AppendLine("  \"events\": [");
            for (int i = 0; i < events.Count; i++)
            {
                JsonEventRecord ev = events[i];
                sb.AppendLine("    {");
                AppendField(sb, "      ", "id", ev.id, true);
                AppendField(sb, "      ", "defaultTitle", ev.defaultTitle, true);
                AppendField(sb, "      ", "title", ev.title, true);
                AppendField(sb, "      ", "defaultDescription", ev.defaultDescription, true);
                AppendField(sb, "      ", "description", ev.description, true);
                sb.AppendLine("      \"options\": [");
                for (int j = 0; j < ev.options.Count; j++)
                {
                    JsonOptionRecord opt = ev.options[j];
                    sb.AppendLine("        {");
                    AppendField(sb, "          ", "defaultLabel", opt.defaultLabel, true);
                    AppendField(sb, "          ", "label", opt.label, true);
                    AppendField(sb, "          ", "defaultDescription", opt.defaultDescription, true);
                    AppendField(sb, "          ", "description", opt.description, false);
                    sb.Append(j + 1 < ev.options.Count ? "        }," : "        }");
                    sb.AppendLine();
                }

                sb.AppendLine("      ]");
                sb.Append(i + 1 < events.Count ? "    }," : "    }");
                sb.AppendLine();
            }

            sb.AppendLine("  ]");
            sb.Append("}");
            return sb.ToString();
        }

        private static void AppendField(StringBuilder sb, string indent, string key, string value, bool comma)
        {
            sb.Append(indent);
            sb.Append('"');
            sb.Append(key);
            sb.Append("\": \"");
            AppendEscaped(sb, value ?? string.Empty);
            sb.Append(comma ? "\"," : "\"");
            sb.AppendLine();
        }

        private static void AppendEscaped(StringBuilder sb, string text)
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

        private static List<JsonEventRecord> ParseJson(string json)
        {
            List<JsonEventRecord> list = new List<JsonEventRecord>();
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

                string key = ReadString(json, ref index);
                SkipWs(json, ref index);
                ExpectChar(json, ref index, ':');
                SkipWs(json, ref index);

                if (string.Equals(key, "events", StringComparison.Ordinal))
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

                        list.Add(ReadEventRecord(json, ref index));
                        SkipWs(json, ref index);
                        if (PeekChar(json, index) == ',')
                        {
                            index++;
                        }
                    }
                }
                else
                {
                    SkipValue(json, ref index);
                }

                SkipWs(json, ref index);
                if (PeekChar(json, index) == ',')
                {
                    index++;
                }
            }

            return list;
        }

        private static JsonEventRecord ReadEventRecord(string json, ref int index)
        {
            JsonEventRecord record = new JsonEventRecord();
            ExpectChar(json, ref index, '{');
            while (index < json.Length)
            {
                SkipWs(json, ref index);
                if (PeekChar(json, index) == '}')
                {
                    index++;
                    break;
                }

                string field = ReadString(json, ref index);
                SkipWs(json, ref index);
                ExpectChar(json, ref index, ':');
                SkipWs(json, ref index);

                if (string.Equals(field, "options", StringComparison.Ordinal))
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

                        record.options.Add(ReadOptionRecord(json, ref index));
                        SkipWs(json, ref index);
                        if (PeekChar(json, index) == ',')
                        {
                            index++;
                        }
                    }
                }
                else
                {
                    string value = PeekChar(json, index) == '"'
                        ? ReadString(json, ref index)
                        : SkipScalar(json, ref index);
                    switch (field)
                    {
                        case "id":
                            record.id = value;
                            break;
                        case "defaultTitle":
                            record.defaultTitle = value;
                            break;
                        case "title":
                            record.title = value;
                            break;
                        case "defaultDescription":
                            record.defaultDescription = value;
                            break;
                        case "description":
                            record.description = value;
                            break;
                    }
                }

                SkipWs(json, ref index);
                if (PeekChar(json, index) == ',')
                {
                    index++;
                }
            }

            return record;
        }

        private static JsonOptionRecord ReadOptionRecord(string json, ref int index)
        {
            JsonOptionRecord record = new JsonOptionRecord();
            ExpectChar(json, ref index, '{');
            while (index < json.Length)
            {
                SkipWs(json, ref index);
                if (PeekChar(json, index) == '}')
                {
                    index++;
                    break;
                }

                string field = ReadString(json, ref index);
                SkipWs(json, ref index);
                ExpectChar(json, ref index, ':');
                SkipWs(json, ref index);

                string value = PeekChar(json, index) == '"'
                    ? ReadString(json, ref index)
                    : SkipScalar(json, ref index);
                switch (field)
                {
                    case "defaultLabel":
                        record.defaultLabel = value;
                        break;
                    case "label":
                        record.label = value;
                        break;
                    case "defaultDescription":
                        record.defaultDescription = value;
                        break;
                    case "description":
                        record.description = value;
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

        private static string ReadString(string json, ref int index)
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

        private static string SkipScalar(string json, ref int index)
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

        private static void SkipValue(string json, ref int index)
        {
            SkipWs(json, ref index);
            char ch = PeekChar(json, index);
            if (ch == '"')
            {
                ReadString(json, ref index);
            }
            else if (ch == '{' || ch == '[')
            {
                char open = ch;
                char close = ch == '{' ? '}' : ']';
                int depth = 0;
                while (index < json.Length)
                {
                    char c = json[index++];
                    if (c == '"')
                    {
                        index--;
                        ReadString(json, ref index);
                    }
                    else if (c == open)
                    {
                        depth++;
                    }
                    else if (c == close && --depth == 0)
                    {
                        break;
                    }
                }
            }
            else
            {
                SkipScalar(json, ref index);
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
