using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectArtOfAll.AVG;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 在 AvgStorySequence Inspector 顶部提供一键进入可视化剧本编辑器的按钮。
    /// </summary>
    [CustomEditor(typeof(AvgStorySequence))]
    public sealed class AvgStorySequenceInspector : UnityEditor.Editor
    {
        private bool showRawInspector;

        public override void OnInspectorGUI()
        {
            AvgStorySequence sequence = target as AvgStorySequence;
            int stepCount = sequence != null && sequence.Steps != null ? sequence.Steps.Count : 0;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(
                sequence != null ? $"剧本：{sequence.name}（共 {stepCount} 句）" : "AVG 剧本",
                EditorStyles.boldLabel);
            GUILayout.Space(4f);
            if (GUILayout.Button("打开 AVG 剧本可视化编辑器（立绘继承 / 演出一览 / CG 区域放大）", GUILayout.Height(32f)))
            {
                AvgStoryEditorWindow.Open(sequence);
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);

            showRawInspector = EditorGUILayout.Foldout(showRawInspector, "原始序列化字段（展开查看）", true);
            if (showRawInspector)
            {
                DrawDefaultInspector();
            }
        }
    }

    /// <summary>
    /// 可视化 AVG 剧本编辑器：
    /// 1. 逐句对白编辑 + 跨步立绘自动继承与每步演出效果清单实时展示；
    /// 2. 背景 CG 鼠标拖拽框选区域，实时预览并配置线性放大运镜；
    /// 3. 批量文本快速改词与导入导出。
    /// </summary>
    public sealed class AvgStoryEditorWindow : EditorWindow
    {
        private enum EditorTab
        {
            StepByStep = 0,
            BatchScript = 1
        }

        private enum SlotOriginKind
        {
            Empty = 0,
            EnteredThisStep = 1,
            InheritedUntouched = 2,
            InheritedModified = 3,
            ExitedThisStep = 4
        }

        private struct SimulatedSlotState
        {
            public bool isVisible;
            public Texture portrait;
            public string speakerOwner;
            public int originStepIndex;
            public SlotOriginKind originKind;
            public bool flipX;
            public Color tint;
            public Vector2 baseOffset;
            public Vector2 baseScale;
            public float brightness;
            public bool isCurrentSpeaker;
            public List<string> effects;
        }

        private struct SimulatedStageState
        {
            public Texture activeCg;
            public int cgSourceStepIndex;
            public AvgBackgroundAction cgActionThisStep;
            public bool cgZoomEnabledThisStep;
            public bool curtainCovered;
            public AvgCurtainAction curtainActionThisStep;
            public AvgCurtainDirection curtainDirectionThisStep;
            public SimulatedSlotState[] slots;
        }

        private const string AvgFolder = "Assets/Resources/AVG";
        private const string RedHoodPortraitPath = "Standees/RedHood/red_hood_illustration";
        private const string AstronautPortraitPath = "Standees/AstronautGirl/astronaut_girl_illustration";

        [SerializeField] private AvgStorySequence currentStory;
        [SerializeField] private int selectedStepIndex;
        [SerializeField] private EditorTab activeTab = EditorTab.StepByStep;

        private SerializedObject serializedStory;
        private SerializedProperty stepsProp;

        private Vector2 listScroll;
        private Vector2 detailScroll;
        private Vector2 batchScroll;
        private bool showPlaybackSettings;
        private bool showAudioAndAdvance = true;
        private bool showStartRegionFields;
        private bool[] directiveMotionFoldouts = new bool[8];
        private string batchText = string.Empty;
        private string statusMessage = string.Empty;
        private MessageType statusType = MessageType.None;

        private bool isDraggingCgRegion;
        private int dragStepIndex = -1;
        private Vector2 dragStartUv;

        private AvgStorySequence[] availableStories = Array.Empty<AvgStorySequence>();
        private string[] availableStoryNames = Array.Empty<string>();
        private Texture[] availableCgTextures = Array.Empty<Texture>();
        private string[] availableCgNames = Array.Empty<string>();
        private Texture[] availablePortraitTextures = Array.Empty<Texture>();
        private string[] availablePortraitNames = Array.Empty<string>();

        private GUIStyle dialogueAreaStyle;
        private GUIStyle batchAreaStyle;
        private GUIStyle listRowStyle;
        private GUIStyle selectedRowStyle;
        private GUIStyle wrapRichLabelStyle;

        [MenuItem("Tools/Project Art of All/AVG 剧情编辑器", false, 12)]
        public static void ShowWindow()
        {
            AvgStorySequence target = Selection.activeObject as AvgStorySequence;
            if (target == null)
            {
                target = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(BakeStoryTransitionScene.Story0AssetPath);
            }

            Open(target);
        }

        public static void Open(AvgStorySequence story)
        {
            AvgStoryEditorWindow window = GetWindow<AvgStoryEditorWindow>("AVG 剧本编辑器");
            window.minSize = new Vector2(960f, 620f);
            if (story != null)
            {
                window.SetTargetStory(story);
            }

            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            RefreshResourceCatalog();
            if (currentStory == null)
            {
                currentStory = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(BakeStoryTransitionScene.Story0AssetPath);
                if (currentStory == null && availableStories.Length > 0)
                {
                    currentStory = availableStories[0];
                }
            }

            BindStoryObject();
            if (currentStory != null)
            {
                SyncBatchTextFromStory();
            }
        }

        private void OnProjectChange()
        {
            RefreshResourceCatalog();
            Repaint();
        }

        private void SetTargetStory(AvgStorySequence story)
        {
            currentStory = story;
            selectedStepIndex = 0;
            isDraggingCgRegion = false;
            BindStoryObject();
            SyncBatchTextFromStory();
            statusMessage = string.Empty;
        }

        private void BindStoryObject()
        {
            if (currentStory == null)
            {
                serializedStory = null;
                stepsProp = null;
                return;
            }

            serializedStory = new SerializedObject(currentStory);
            stepsProp = serializedStory.FindProperty("steps");
            if (stepsProp != null && stepsProp.arraySize > 0)
            {
                selectedStepIndex = Mathf.Clamp(selectedStepIndex, 0, stepsProp.arraySize - 1);
            }
            else
            {
                selectedStepIndex = 0;
            }
        }

        private void RefreshResourceCatalog()
        {
            string[] storyGuids = AssetDatabase.FindAssets("t:AvgStorySequence", new[] { "Assets" });
            List<AvgStorySequence> storyList = new List<AvgStorySequence>(storyGuids.Length);
            List<string> storyLabels = new List<string>(storyGuids.Length);
            for (int i = 0; i < storyGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(storyGuids[i]);
                AvgStorySequence asset = AssetDatabase.LoadAssetAtPath<AvgStorySequence>(path);
                if (asset != null)
                {
                    storyList.Add(asset);
                    storyLabels.Add(asset.name + "  (" + path + ")");
                }
            }

            availableStories = storyList.ToArray();
            availableStoryNames = storyLabels.ToArray();

            List<string> cgFolders = new List<string>();
            if (AssetDatabase.IsValidFolder("Assets/Resources/AVG"))
            {
                cgFolders.Add("Assets/Resources/AVG");
            }

            if (AssetDatabase.IsValidFolder("Assets/Resources/StartMenu"))
            {
                cgFolders.Add("Assets/Resources/StartMenu");
            }

            CollectTextures(cgFolders.ToArray(), out availableCgTextures, out availableCgNames);

            string[] portraitFolders = AssetDatabase.IsValidFolder("Assets/Resources/Standees")
                ? new[] { "Assets/Resources/Standees" }
                : Array.Empty<string>();
            CollectTextures(portraitFolders, out availablePortraitTextures, out availablePortraitNames);
        }

        private static void CollectTextures(
            string[] folders,
            out Texture[] textures,
            out string[] names)
        {
            List<Texture> texList = new List<Texture> { null };
            List<string> nameList = new List<string> { "（无 / 手动拖入）" };
            if (folders != null && folders.Length > 0)
            {
                string[] guids = AssetDatabase.FindAssets("t:Texture", folders);
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    Texture tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
                    if (tex != null)
                    {
                        texList.Add(tex);
                        nameList.Add(tex.name);
                    }
                }
            }

            textures = texList.ToArray();
            names = nameList.ToArray();
        }

        private void EnsureStyles()
        {
            if (dialogueAreaStyle == null)
            {
                dialogueAreaStyle = new GUIStyle(EditorStyles.textArea)
                {
                    wordWrap = true,
                    fontSize = 14,
                    padding = new RectOffset(8, 8, 8, 8)
                };
            }

            if (batchAreaStyle == null)
            {
                batchAreaStyle = new GUIStyle(EditorStyles.textArea)
                {
                    wordWrap = true,
                    fontSize = 13,
                    padding = new RectOffset(8, 8, 8, 8)
                };
            }

            if (listRowStyle == null)
            {
                listRowStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    margin = new RectOffset(2, 2, 2, 2),
                    padding = new RectOffset(8, 8, 6, 6)
                };
            }

            if (selectedRowStyle == null)
            {
                selectedRowStyle = new GUIStyle(listRowStyle);
                selectedRowStyle.normal.textColor = EditorGUIUtility.isProSkin ? Color.white : Color.black;
            }

            if (wrapRichLabelStyle == null)
            {
                wrapRichLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    wordWrap = true,
                    richText = true
                };
            }
        }

        private void OnGUI()
        {
            EnsureStyles();
            HandleShortcuts();

            DrawTopToolbar();

            if (currentStory == null || serializedStory == null || stepsProp == null)
            {
                EditorGUILayout.HelpBox(
                    "尚未选择 AVG 剧本资产，请在上方选择或点击「新建剧本」。",
                    MessageType.Info);
                return;
            }

            serializedStory.Update();

            if (showPlaybackSettings)
            {
                DrawPlaybackSettings();
            }

            DrawTabBar();

            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }

            if (activeTab == EditorTab.StepByStep)
            {
                DrawStepByStepBody();
            }
            else
            {
                DrawBatchScriptBody();
            }

            if (serializedStory.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(currentStory);
            }
        }

        private void HandleShortcuts()
        {
            Event evt = Event.current;
            if (evt != null &&
                evt.type == EventType.KeyDown &&
                (evt.control || evt.command) &&
                evt.keyCode == KeyCode.S)
            {
                SaveCurrentStory();
                evt.Use();
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            int currentIdx = Array.IndexOf(availableStories, currentStory);
            if (availableStories.Length > 0)
            {
                int picked = EditorGUILayout.Popup(
                    currentIdx,
                    availableStoryNames,
                    EditorStyles.toolbarPopup,
                    GUILayout.Width(280f));
                if (picked >= 0 && picked < availableStories.Length && availableStories[picked] != currentStory)
                {
                    SetTargetStory(availableStories[picked]);
                }
            }

            EditorGUI.BeginChangeCheck();
            AvgStorySequence dragged = EditorGUILayout.ObjectField(
                currentStory,
                typeof(AvgStorySequence),
                false,
                GUILayout.Width(200f)) as AvgStorySequence;
            if (EditorGUI.EndChangeCheck() && dragged != currentStory)
            {
                SetTargetStory(dragged);
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("全局配置", EditorStyles.toolbarButton, GUILayout.Width(68f)))
            {
                showPlaybackSettings = !showPlaybackSettings;
            }

            if (GUILayout.Button("刷新目录", EditorStyles.toolbarButton, GUILayout.Width(64f)))
            {
                RefreshResourceCatalog();
            }

            if (GUILayout.Button("新建剧本", EditorStyles.toolbarButton, GUILayout.Width(64f)))
            {
                CreateNewStoryAsset();
            }

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.75f, 0.95f, 0.78f, 1f);
            if (GUILayout.Button("保存 (Ctrl+S)", EditorStyles.toolbarButton, GUILayout.Width(96f)))
            {
                SaveCurrentStory();
            }

            GUI.backgroundColor = prevBg;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawPlaybackSettings()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("剧本整体播放与结束跳转设置", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("targetSceneName"),
                new GUIContent("播完目标场景"));
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("targetMapId"),
                new GUIContent("目标地图 ID"));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("useSceneTransitionOverlay"),
                new GUIContent("使用黑幕转场"));
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("bgmClip"),
                new GUIContent("背景音乐 BGM"));
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("bgmVolume"),
                new GUIContent("BGM 音量"));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("typewriterCharsPerSecond"),
                new GUIContent("打字速度(字/秒)"));
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("dimInactiveSpeakers"),
                new GUIContent("非说话立绘变暗"));
            EditorGUILayout.PropertyField(
                serializedStory.FindProperty("inactiveSpeakerBrightness"),
                new GUIContent("变暗亮度"));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawTabBar()
        {
            EditorGUILayout.BeginHorizontal();
            EditorTab next = (EditorTab)GUILayout.Toolbar(
                (int)activeTab,
                new[] { "逐句可视化编辑（含立绘继承与 CG 放大）", "批量文本快速改词 / 导入" },
                GUILayout.Height(26f));
            if (next != activeTab)
            {
                activeTab = next;
                isDraggingCgRegion = false;
                if (activeTab == EditorTab.BatchScript)
                {
                    SyncBatchTextFromStory();
                }

                GUI.FocusControl(null);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawStepByStepBody()
        {
            EditorGUILayout.BeginHorizontal();
            DrawStepListColumn();
            DrawStepDetailColumn();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawStepListColumn()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(310f));
            EditorGUILayout.LabelField(
                $"对白列表（共 {stepsProp.arraySize} 句）",
                EditorStyles.boldLabel);

            listScroll = EditorGUILayout.BeginScrollView(
                listScroll,
                EditorStyles.helpBox,
                GUILayout.ExpandHeight(true));

            List<SimulatedStageState> timeline = SimulateAllSteps();
            for (int i = 0; i < stepsProp.arraySize; i++)
            {
                SerializedProperty step = stepsProp.GetArrayElementAtIndex(i);
                string speaker = step.FindPropertyRelative("speakerName").stringValue;
                Color speakerColor = step.FindPropertyRelative("speakerColor").colorValue;
                string dialogue = step.FindPropertyRelative("dialogue").stringValue ?? string.Empty;
                SimulatedStageState state = timeline[i];

                string speakerTag = string.IsNullOrEmpty(speaker) ? "旁白" : speaker;
                string singleLine = dialogue.Replace("\r", " ").Replace("\n", " ");
                if (singleLine.Length > 18)
                {
                    singleLine = singleLine.Substring(0, 18) + "…";
                }

                StringBuilder badge = new StringBuilder();
                if (state.cgActionThisStep == AvgBackgroundAction.Show)
                {
                    badge.Append(state.cgZoomEnabledThisStep ? " [CG+放大]" : " [CG]");
                }
                else if (state.cgActionThisStep == AvgBackgroundAction.SwapVariant)
                {
                    badge.Append(state.cgZoomEnabledThisStep ? " [CG差分+放大]" : " [CG差分]");
                }
                else if (state.cgZoomEnabledThisStep)
                {
                    badge.Append(" [CG放大]");
                }
                else if (state.cgActionThisStep == AvgBackgroundAction.Clear)
                {
                    badge.Append(" [清CG]");
                }

                int visibleSlots = 0;
                for (int s = 0; s < 3; s++)
                {
                    if (state.slots[s].isVisible)
                    {
                        visibleSlots++;
                    }
                }

                int cmdCount = step.FindPropertyRelative("characterDirectives").arraySize;
                if (cmdCount > 0)
                {
                    badge.Append($" [改×{cmdCount}]");
                }
                else if (visibleSlots > 0)
                {
                    badge.Append($" [继×{visibleSlots}]");
                }

                if (state.curtainActionThisStep == AvgCurtainAction.SlideIn)
                {
                    badge.Append($" [黑幕{CurtainArrow(state.curtainDirectionThisStep)}滑入]");
                }
                else if (state.curtainActionThisStep == AvgCurtainAction.SlideOut)
                {
                    badge.Append($" [黑幕{CurtainArrow(state.curtainDirectionThisStep)}滑出]");
                }
                else if (state.curtainActionThisStep == AvgCurtainAction.WipeThrough)
                {
                    badge.Append(" [黑幕扫屏]");
                }
                else if (state.curtainCovered)
                {
                    badge.Append(" [黑幕遮蔽]");
                }

                bool isSelected = i == selectedStepIndex;
                Rect rowRect = EditorGUILayout.BeginHorizontal(
                    isSelected ? selectedRowStyle : listRowStyle,
                    GUILayout.Height(38f));

                if (isSelected)
                {
                    EditorGUI.DrawRect(
                        rowRect,
                        EditorGUIUtility.isProSkin
                            ? new Color(0.22f, 0.36f, 0.56f, 0.55f)
                            : new Color(0.24f, 0.52f, 0.88f, 0.25f));
                }

                Rect colorBar = new Rect(rowRect.x + 2f, rowRect.y + 3f, 4f, rowRect.height - 6f);
                EditorGUI.DrawRect(colorBar, speakerColor.a > 0.05f ? speakerColor : AvgUiTheme.TacticalYellow);

                GUILayout.Space(6f);
                string labelText = $"#{i + 1}  {speakerTag}{badge}\n{singleLine}";
                if (GUILayout.Button(labelText, EditorStyles.label, GUILayout.Height(32f)))
                {
                    selectedStepIndex = i;
                    isDraggingCgRegion = false;
                    GUI.FocusControl(null);
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 在后面插入", GUILayout.Height(26f)))
            {
                InsertNewStepAfterSelection();
            }

            if (GUILayout.Button("复制此句", GUILayout.Height(26f)))
            {
                DuplicateSelectedStep();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = selectedStepIndex > 0;
            if (GUILayout.Button("上移"))
            {
                MoveSelectedStep(-1);
            }

            GUI.enabled = stepsProp.arraySize > 0 && selectedStepIndex < stepsProp.arraySize - 1;
            if (GUILayout.Button("下移"))
            {
                MoveSelectedStep(1);
            }

            GUI.enabled = stepsProp.arraySize > 1;
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.72f, 0.72f, 1f);
            if (GUILayout.Button("删除此句"))
            {
                DeleteSelectedStep();
            }

            GUI.backgroundColor = prev;
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawStepDetailColumn()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

            if (stepsProp.arraySize == 0)
            {
                EditorGUILayout.HelpBox("当前剧本没有任何台词节点，请点击左下角「+ 在后面插入」。", MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            selectedStepIndex = Mathf.Clamp(selectedStepIndex, 0, stepsProp.arraySize - 1);
            SerializedProperty step = stepsProp.GetArrayElementAtIndex(selectedStepIndex);
            SerializedProperty speakerProp = step.FindPropertyRelative("speakerName");
            SerializedProperty colorProp = step.FindPropertyRelative("speakerColor");
            SerializedProperty dialogueProp = step.FindPropertyRelative("dialogue");
            SimulatedStageState currentState = SimulateStageUpTo(selectedStepIndex);

            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);

            // 1. 说话人与台词
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"第 #{selectedStepIndex + 1} 句 —— 说话人与台词", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("快捷角色：", GUILayout.Width(68f));
            if (GUILayout.Button("旁白", GUILayout.Height(22f)))
            {
                speakerProp.stringValue = string.Empty;
                colorProp.colorValue = AvgUiTheme.TacticalYellow;
                GUI.FocusControl(null);
            }

            if (GUILayout.Button("小红帽", GUILayout.Height(22f)))
            {
                speakerProp.stringValue = "小红帽";
                colorProp.colorValue = AvgUiTheme.CombatCrimson;
                GUI.FocusControl(null);
            }

            if (GUILayout.Button("宇航员少女", GUILayout.Height(22f)))
            {
                speakerProp.stringValue = "宇航员少女";
                colorProp.colorValue = AvgUiTheme.RhodesCyan;
                GUI.FocusControl(null);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(speakerProp, new GUIContent("说话人（留空=旁白）"));
            EditorGUILayout.PropertyField(colorProp, GUIContent.none, GUILayout.Width(90f));
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(4f);
            EditorGUILayout.LabelField("对白文本（支持 <b>、<color=#006CB8> 富文本，直接修改即生效）");
            dialogueProp.stringValue = EditorGUILayout.TextArea(
                dialogueProp.stringValue,
                dialogueAreaStyle,
                GUILayout.MinHeight(86f));

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("← 上一句", GUILayout.Width(90f)) && selectedStepIndex > 0)
            {
                selectedStepIndex--;
                isDraggingCgRegion = false;
                GUI.FocusControl(null);
            }

            if (GUILayout.Button("下一句 →", GUILayout.Width(90f)) &&
                selectedStepIndex < stepsProp.arraySize - 1)
            {
                selectedStepIndex++;
                isDraggingCgRegion = false;
                GUI.FocusControl(null);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("写完这句，追加下一句 +", GUILayout.Width(170f)))
            {
                InsertNewStepAfterSelection();
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            GUILayout.Space(4f);

            // 2. 当前舞台立绘状态与演出效果总览（继承可视化）
            DrawInheritedStageOverview(step, currentState);

            GUILayout.Space(4f);

            // 3. 背景 CG 与选中区域线性放大演出
            DrawBackgroundSection(step, currentState);

            GUILayout.Space(4f);

            // 3.5 舞台四向黑色过渡演出（背景与角色之上，UI之下）
            DrawBlackCurtainSection(step, currentState);

            GUILayout.Space(4f);

            // 4. 本句角色立绘指令明细
            DrawCharacterDirectivesSection(step, currentState);

            GUILayout.Space(4f);

            // 5. 音效与自动推进
            showAudioAndAdvance = EditorGUILayout.Foldout(showAudioAndAdvance, "音效与自动推进设置", true);
            if (showAudioAndAdvance)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.PropertyField(
                    step.FindPropertyRelative("voiceOrSfxClip"),
                    new GUIContent("音效 / 语音"));
                EditorGUILayout.PropertyField(
                    step.FindPropertyRelative("autoAdvanceDelay"),
                    new GUIContent("自动推进延时（<0 等待点击）"));
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawInheritedStageOverview(
            SerializedProperty step,
            SimulatedStageState state)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(
                "当前画面立绘状态与演出效果总览（跨句自动继承 · 无需每句重载）",
                EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            for (int s = 0; s < 3; s++)
            {
                SimulatedSlotState slot = state.slots[s];
                DrawSingleSlotOverviewCard(step, (AvgCharacterSlot)s, slot);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawSingleSlotOverviewCard(
            SerializedProperty step,
            AvgCharacterSlot slotEnum,
            SimulatedSlotState slot)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.MinHeight(124f));

            string slotTitle = SlotDisplayName(slotEnum);
            string originLabel;
            Color badgeColor;
            switch (slot.originKind)
            {
                case SlotOriginKind.EnteredThisStep:
                    originLabel = "▲ 本句新登场";
                    badgeColor = new Color(0.20f, 0.55f, 0.92f, 1f);
                    break;
                case SlotOriginKind.InheritedUntouched:
                    originLabel = $"● 继承自 #{slot.originStepIndex + 1}（无重载）";
                    badgeColor = new Color(0.16f, 0.64f, 0.44f, 1f);
                    break;
                case SlotOriginKind.InheritedModified:
                    originLabel = $"★ 继承 #{slot.originStepIndex + 1} + 本句改变";
                    badgeColor = new Color(0.86f, 0.58f, 0.08f, 1f);
                    break;
                case SlotOriginKind.ExitedThisStep:
                    originLabel = "▼ 本句已退场";
                    badgeColor = new Color(0.55f, 0.55f, 0.58f, 1f);
                    break;
                default:
                    originLabel = "○ 空槽位";
                    badgeColor = Color.gray;
                    break;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(slotTitle, EditorStyles.boldLabel, GUILayout.Width(52f));
            GUIStyle tagStyle = new GUIStyle(EditorStyles.miniBoldLabel);
            tagStyle.normal.textColor = badgeColor;
            EditorGUILayout.LabelField(originLabel, tagStyle);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (slot.portrait != null)
            {
                Rect thumbRect = GUILayoutUtility.GetRect(48f, 64f, GUILayout.Width(48f), GUILayout.Height(64f));
                EditorGUI.DrawPreviewTexture(thumbRect, slot.portrait, null, ScaleMode.ScaleToFit);
            }

            EditorGUILayout.BeginVertical();
            if (slot.effects != null && slot.effects.Count > 0)
            {
                for (int i = 0; i < slot.effects.Count; i++)
                {
                    EditorGUILayout.LabelField("• " + slot.effects[i], wrapRichLabelStyle);
                }
            }
            else
            {
                EditorGUILayout.LabelField("• 当前槽位无立绘", wrapRichLabelStyle);
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();
            EditorGUILayout.BeginHorizontal();
            if (slot.isVisible)
            {
                if (slot.originKind == SlotOriginKind.InheritedUntouched)
                {
                    if (GUILayout.Button("切换差分", EditorStyles.miniButtonLeft, GUILayout.Width(64f)))
                    {
                        AddDirectiveForSlot(
                            step,
                            slotEnum,
                            AvgCharacterAction.SwapVariant,
                            slot.portrait,
                            slot.flipX,
                            slot.baseOffset,
                            slot.baseScale,
                            new AvgLinearMotion
                            {
                                enabled = false,
                                scaleFrom = Vector2.one,
                                scaleTo = Vector2.one,
                                alphaFrom = 1f,
                                alphaTo = 1f
                            });
                    }

                    if (GUILayout.Button("+ 移动/缩放", EditorStyles.miniButtonMid))
                    {
                        AddDirectiveForSlot(
                            step,
                            slotEnum,
                            AvgCharacterAction.Move,
                            slot.portrait,
                            slot.flipX,
                            slot.baseOffset,
                            slot.baseScale,
                            AvgLinearMotion.LinearMove(
                                Vector2.zero,
                                Vector2.zero,
                                Vector2.one,
                                new Vector2(1.05f, 1.05f),
                                0.35f,
                                AvgEaseType.EaseOutCubic));
                    }
                }

                if (slot.originKind != SlotOriginKind.ExitedThisStep &&
                    GUILayout.Button("退场", EditorStyles.miniButtonRight, GUILayout.Width(46f)))
                {
                    Vector2 outOffset = slotEnum == AvgCharacterSlot.Right
                        ? new Vector2(80f, 0f)
                        : new Vector2(-80f, 0f);
                    AddDirectiveForSlot(
                        step,
                        slotEnum,
                        AvgCharacterAction.Hide,
                        null,
                        slot.flipX,
                        Vector2.zero,
                        Vector2.one,
                        AvgLinearMotion.FadeOutSlide(outOffset, 0.3f, AvgEaseType.Linear));
                }
            }
            else
            {
                if (GUILayout.Button("+ 小红帽", EditorStyles.miniButtonLeft))
                {
                    AddQuickShowDirective(step, slotEnum, "小红帽");
                }

                if (GUILayout.Button("+ 宇航员", EditorStyles.miniButtonRight))
                {
                    AddQuickShowDirective(step, slotEnum, "宇航员少女");
                }
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawBackgroundSection(
            SerializedProperty step,
            SimulatedStageState currentState)
        {
            SerializedProperty bgActionProp = step.FindPropertyRelative("backgroundAction");
            SerializedProperty bgTexProp = step.FindPropertyRelative("backgroundTexture");
            SerializedProperty bgTintProp = step.FindPropertyRelative("backgroundTint");
            SerializedProperty bgMotionProp = step.FindPropertyRelative("backgroundMotion");
            SerializedProperty zoomProp = step.FindPropertyRelative("cgRegionZoom");

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("背景 CG 与区域线性放大演出", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            Texture effectiveCg = currentState.activeCg;
            if (effectiveCg != null)
            {
                string cgSourceInfo = currentState.cgActionThisStep == AvgBackgroundAction.Show
                    ? $"本句展示：{effectiveCg.name}"
                    : currentState.cgActionThisStep == AvgBackgroundAction.SwapVariant
                        ? $"CG 差分切换：{effectiveCg.name}（保留取景）"
                        : $"继承自 #{currentState.cgSourceStepIndex + 1}：{effectiveCg.name}（无重载）";
                EditorGUILayout.LabelField(cgSourceInfo, EditorStyles.miniLabel, GUILayout.Width(240f));
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.PropertyField(bgActionProp, new GUIContent("背景动作"));

            AvgBackgroundAction action = (AvgBackgroundAction)bgActionProp.enumValueIndex;
            if (action == AvgBackgroundAction.Show || action == AvgBackgroundAction.SwapVariant)
            {
                if (action == AvgBackgroundAction.SwapVariant)
                {
                    DrawSameFolderVariantPicker(
                        "同目录 CG 差分",
                        bgTexProp.objectReferenceValue as Texture ?? effectiveCg,
                        bgTexProp);
                }

                if (availableCgTextures.Length > 1)
                {
                    int currentCgIdx = Array.IndexOf(availableCgTextures, bgTexProp.objectReferenceValue as Texture);
                    if (currentCgIdx < 0)
                    {
                        currentCgIdx = 0;
                    }

                    int picked = EditorGUILayout.Popup("快速选择 CG", currentCgIdx, availableCgNames);
                    if (picked != currentCgIdx && picked > 0)
                    {
                        bgTexProp.objectReferenceValue = availableCgTextures[picked];
                        effectiveCg = availableCgTextures[picked];
                    }
                }

                EditorGUILayout.PropertyField(bgTexProp, new GUIContent("CG 纹理"));
                EditorGUILayout.PropertyField(bgTintProp, new GUIContent("染色（白=原色）"));

                if (action == AvgBackgroundAction.SwapVariant)
                {
                    SerializedProperty cgFadeProp = step.FindPropertyRelative("backgroundVariantFadeDuration");
                    cgFadeProp.floatValue = Mathf.Max(
                        0f,
                        EditorGUILayout.FloatField("CG 差分交叉淡入时长(秒，0=瞬切)", cgFadeProp.floatValue));
                }
            }

            // 选中区域线性放大（对 Show 与 Keep 都开放！）
            if (action != AvgBackgroundAction.Clear)
            {
                SerializedProperty zoomEnabledProp = zoomProp.FindPropertyRelative("enabled");
                bool nextZoom = EditorGUILayout.ToggleLeft(
                    "启用「背景 CG 选中区域线性放大」演出效果（拖拽下方图片框选焦点区域）",
                    zoomEnabledProp.boolValue,
                    EditorStyles.boldLabel);
                if (nextZoom != zoomEnabledProp.boolValue)
                {
                    zoomEnabledProp.boolValue = nextZoom;
                    if (nextZoom)
                    {
                        EnsureValidZoomDefaults(zoomProp);
                    }
                }

                if (zoomEnabledProp.boolValue)
                {
                    DrawCgRegionZoomInspector(zoomProp, effectiveCg);
                }
                else if (action == AvgBackgroundAction.Show)
                {
                    SerializedProperty motionEnabled = bgMotionProp.FindPropertyRelative("enabled");
                    bool useMotion = EditorGUILayout.Toggle("启用自定义普通运镜/缩放", motionEnabled.boolValue);
                    if (useMotion != motionEnabled.boolValue)
                    {
                        motionEnabled.boolValue = useMotion;
                        if (!useMotion)
                        {
                            ResetMotionToStatic(bgMotionProp);
                        }
                    }

                    if (motionEnabled.boolValue)
                    {
                        DrawMotionFields(bgMotionProp);
                    }
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawCgRegionZoomInspector(SerializedProperty zoomProp, Texture effectiveCg)
        {
            SerializedProperty continueProp = zoomProp.FindPropertyRelative("continueFromCurrent");
            SerializedProperty startRectProp = zoomProp.FindPropertyRelative("startRegion");
            SerializedProperty endRectProp = zoomProp.FindPropertyRelative("endRegion");
            SerializedProperty durationProp = zoomProp.FindPropertyRelative("duration");
            SerializedProperty easeProp = zoomProp.FindPropertyRelative("ease");
            SerializedProperty allowGapProp = zoomProp.FindPropertyRelative("allowViewportEdgeGap");

            Rect safeEnd = AvgCgRegionZoom.SanitizeRegion(endRectProp.rectValue, fallbackToCenterBox: true);
            if (safeEnd != endRectProp.rectValue)
            {
                endRectProp.rectValue = safeEnd;
            }

            Rect safeStart = AvgCgRegionZoom.SanitizeRegion(startRectProp.rectValue, fallbackToCenterBox: false);
            if (safeStart != startRectProp.rectValue)
            {
                startRectProp.rectValue = safeStart;
            }

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (effectiveCg == null)
            {
                EditorGUILayout.HelpBox(
                    "当前步及其前面没有激活中的背景 CG，无法预览取景区域；请先在前面某一步使用 Show 加载 CG。",
                    MessageType.Warning);
            }
            else
            {
                DrawInteractiveCgRegionPicker(
                    effectiveCg,
                    continueProp.boolValue,
                    startRectProp,
                    endRectProp,
                    allowGapProp.boolValue);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("全图复位(1×)", EditorStyles.miniButtonLeft))
            {
                endRectProp.rectValue = new Rect(0f, 0f, 1f, 1f);
            }

            if (GUILayout.Button("中央特写(2×)", EditorStyles.miniButtonMid))
            {
                endRectProp.rectValue = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
            }

            if (GUILayout.Button("左半画廊", EditorStyles.miniButtonMid))
            {
                endRectProp.rectValue = new Rect(0.02f, 0.20f, 0.48f, 0.65f);
            }

            if (GUILayout.Button("右半画廊", EditorStyles.miniButtonMid))
            {
                endRectProp.rectValue = new Rect(0.50f, 0.20f, 0.48f, 0.65f);
            }

            if (GUILayout.Button("左上画框", EditorStyles.miniButtonMid))
            {
                endRectProp.rectValue = new Rect(0.06f, 0.45f, 0.34f, 0.48f);
            }

            if (GUILayout.Button("右上拱顶", EditorStyles.miniButtonRight))
            {
                endRectProp.rectValue = new Rect(0.56f, 0.45f, 0.36f, 0.48f);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(continueProp, new GUIContent("接续上一帧当前画面"));
            EditorGUILayout.PropertyField(allowGapProp, new GUIContent("允许边缘留白"));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            durationProp.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField("线性放大时长(秒)", durationProp.floatValue));
            EditorGUILayout.PropertyField(easeProp, new GUIContent("插值曲线(默认Linear)"));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.PropertyField(endRectProp, new GUIContent("目标区域 [0..1] (左下原点)"));

            if (!continueProp.boolValue)
            {
                showStartRegionFields = EditorGUILayout.Foldout(showStartRegionFields, "起始区域 [0..1]（关闭接续时使用）", true);
                if (showStartRegionFields)
                {
                    EditorGUILayout.PropertyField(startRectProp, new GUIContent("起始区域"));
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawInteractiveCgRegionPicker(
            Texture cgTexture,
            bool continueFromCurrent,
            SerializedProperty startRectProp,
            SerializedProperty endRectProp,
            bool allowViewportEdgeGap)
        {
            float texAspect = cgTexture.height > 0 ? cgTexture.width / (float)cgTexture.height : 16f / 9f;
            float previewWidth = 420f;
            float previewHeight = Mathf.Clamp(previewWidth / texAspect, 140f, 260f);

            Rect previewRect = GUILayoutUtility.GetRect(
                previewWidth,
                previewHeight,
                GUILayout.Width(previewWidth),
                GUILayout.Height(previewHeight));
            EditorGUI.DrawPreviewTexture(previewRect, cgTexture, null, ScaleMode.ScaleToFit);

            // 计算实际投影取景框
            Vector2 stageRef = new Vector2(AvgStoryPlayerFactory.ReferenceWidth, AvgStoryPlayerFactory.ReferenceHeight);
            AvgStageSlotView.EvaluateRegionFrame(
                cgTexture,
                stageRef,
                endRectProp.rectValue,
                !allowViewportEdgeGap,
                out Vector2 finalOffset,
                out Vector2 finalScale,
                out Vector2 imgSize);

            float visW = Mathf.Clamp01(stageRef.x / Mathf.Max(1f, imgSize.x * finalScale.x));
            float visH = Mathf.Clamp01(stageRef.y / Mathf.Max(1f, imgSize.y * finalScale.y));
            float visCx = 0.5f - finalOffset.x / Mathf.Max(1f, imgSize.x * finalScale.x);
            float visCy = 0.5f - finalOffset.y / Mathf.Max(1f, imgSize.y * finalScale.y);
            Rect actualViewportUv = new Rect(
                Mathf.Clamp01(visCx - visW * 0.5f),
                Mathf.Clamp01(visCy - visH * 0.5f),
                visW,
                visH);

            if (!continueFromCurrent)
            {
                Rect startGuiRect = UvRectToGuiRect(previewRect, startRectProp.rectValue);
                DrawOutlineBox(startGuiRect, new Color(1f, 1f, 1f, 0.75f), 1.5f);
            }

            // 青色框：限幅后的实际镜头取景范围
            Rect viewportGuiRect = UvRectToGuiRect(previewRect, actualViewportUv);
            EditorGUI.DrawRect(viewportGuiRect, new Color(0.0f, 0.72f, 1f, 0.14f));
            DrawOutlineBox(viewportGuiRect, AvgUiTheme.RhodesCyan, 2f);

            // 黄色框：用户拖拽框选的目标焦点区域
            Rect targetGuiRect = UvRectToGuiRect(previewRect, endRectProp.rectValue);
            DrawOutlineBox(targetGuiRect, AvgUiTheme.TacticalYellow, 2.5f);

            string overlayInfo = $"拖拽框选放大区域 | 目标倍率 {finalScale.x:F2}× | 青框=防露黑实际视野";
            EditorGUI.DropShadowLabel(
                new Rect(previewRect.x + 6f, previewRect.y + 4f, previewRect.width - 12f, 20f),
                overlayInfo);

            // 鼠标拖拽框选交互
            Event evt = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (evt.type == EventType.MouseDown && evt.button == 0 && previewRect.Contains(evt.mousePosition))
            {
                GUIUtility.hotControl = controlId;
                isDraggingCgRegion = true;
                dragStepIndex = selectedStepIndex;
                dragStartUv = GuiPosToUv(previewRect, evt.mousePosition);
                evt.Use();
            }
            else if (isDraggingCgRegion && dragStepIndex == selectedStepIndex && evt.type == EventType.MouseDrag)
            {
                Vector2 curUv = GuiPosToUv(previewRect, evt.mousePosition);
                endRectProp.rectValue = BuildClampedUvRect(dragStartUv, curUv);
                Repaint();
                evt.Use();
            }
            else if (isDraggingCgRegion && evt.type == EventType.MouseUp)
            {
                Vector2 endUv = GuiPosToUv(previewRect, evt.mousePosition);
                Rect dragged = BuildClampedUvRect(dragStartUv, endUv);
                if (dragged.width >= 0.08f && dragged.height >= 0.08f)
                {
                    endRectProp.rectValue = dragged;
                }

                isDraggingCgRegion = false;
                dragStepIndex = -1;
                if (GUIUtility.hotControl == controlId)
                {
                    GUIUtility.hotControl = 0;
                }

                Repaint();
                evt.Use();
            }
        }

        private void DrawCharacterDirectivesSection(
            SerializedProperty step,
            SimulatedStageState state)
        {
            SerializedProperty listProp = step.FindPropertyRelative("characterDirectives");
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                $"本句立绘操作与效果明细（{listProp.arraySize} 条）",
                EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ 添加立绘指令", GUILayout.Width(120f)))
            {
                AddDirectiveForSlot(
                    step,
                    AvgCharacterSlot.Left,
                    AvgCharacterAction.Show,
                    null,
                    false,
                    Vector2.zero,
                    Vector2.one,
                    AvgLinearMotion.FadeInSlide(new Vector2(-120f, 0f), 0.38f, AvgEaseType.EaseOutCubic));
            }

            EditorGUILayout.EndHorizontal();

            if (listProp.arraySize == 0)
            {
                EditorGUILayout.LabelField(
                    "本句无新增立绘指令 —— 屏幕上已有立绘会自动保持继承且不重载；上方卡片可直接为继承立绘叠加动画。",
                    wrapRichLabelStyle);
            }

            EnsureMotionFoldoutCapacity(listProp.arraySize);

            int removeIdx = -1;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                SerializedProperty dir = listProp.GetArrayElementAtIndex(i);
                AvgCharacterSlot slotEnum = (AvgCharacterSlot)dir.FindPropertyRelative("slot").enumValueIndex;
                SimulatedSlotState slotState = state.slots[(int)slotEnum];

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(dir.FindPropertyRelative("slot"), GUIContent.none, GUILayout.Width(80f));
                EditorGUILayout.PropertyField(dir.FindPropertyRelative("action"), GUIContent.none, GUILayout.Width(80f));

                if (GUILayout.Button("小红帽", GUILayout.Width(58f)))
                {
                    dir.FindPropertyRelative("portraitTexture").objectReferenceValue =
                        Resources.Load<Texture>(RedHoodPortraitPath);
                    dir.FindPropertyRelative("flipX").boolValue = false;
                }

                if (GUILayout.Button("宇航员", GUILayout.Width(58f)))
                {
                    dir.FindPropertyRelative("portraitTexture").objectReferenceValue =
                        Resources.Load<Texture>(AstronautPortraitPath);
                    dir.FindPropertyRelative("flipX").boolValue = true;
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("删除", GUILayout.Width(48f)))
                {
                    removeIdx = i;
                }

                EditorGUILayout.EndHorizontal();

                // 高亮展示该指令产生的全部效果清单
                string summary = DescribeDirectiveEffects(dir, slotState);
                EditorGUILayout.HelpBox(summary, MessageType.None);

                AvgCharacterAction charAction = (AvgCharacterAction)dir.FindPropertyRelative("action").enumValueIndex;
                if (charAction == AvgCharacterAction.Show ||
                    charAction == AvgCharacterAction.Keep ||
                    charAction == AvgCharacterAction.SwapVariant)
                {
                    SerializedProperty portraitProp = dir.FindPropertyRelative("portraitTexture");
                    if (charAction == AvgCharacterAction.Show || charAction == AvgCharacterAction.SwapVariant)
                    {
                        if (charAction == AvgCharacterAction.SwapVariant)
                        {
                            DrawSameFolderVariantPicker(
                                "同角色差分",
                                portraitProp.objectReferenceValue as Texture ?? slotState.portrait,
                                portraitProp);
                            SerializedProperty fadeProp = dir.FindPropertyRelative("variantFadeDuration");
                            fadeProp.floatValue = Mathf.Max(
                                0f,
                                EditorGUILayout.FloatField("差分交叉淡入时长(秒，0=瞬切)", fadeProp.floatValue));
                        }

                        if (availablePortraitTextures.Length > 1)
                        {
                            int cur = Array.IndexOf(availablePortraitTextures, portraitProp.objectReferenceValue as Texture);
                            if (cur < 0)
                            {
                                cur = 0;
                            }

                            int picked = EditorGUILayout.Popup("快速选择立绘", cur, availablePortraitNames);
                            if (picked != cur && picked > 0)
                            {
                                portraitProp.objectReferenceValue = availablePortraitTextures[picked];
                            }
                        }

                        EditorGUILayout.PropertyField(
                            portraitProp,
                            new GUIContent(charAction == AvgCharacterAction.SwapVariant
                                ? "目标差分纹理"
                                : "立绘纹理（留空则继承原图）"));

                        if (charAction == AvgCharacterAction.Show)
                        {
                            EditorGUILayout.PropertyField(
                                dir.FindPropertyRelative("forceReloadMotion"),
                                new GUIContent("同图时强制重播进场（默认关闭=自动继承不重载）"));
                        }
                    }
                }

                if (charAction != AvgCharacterAction.Hide)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PropertyField(dir.FindPropertyRelative("flipX"), new GUIContent("水平镜像"));
                    EditorGUILayout.PropertyField(dir.FindPropertyRelative("tint"), new GUIContent("染色（白=原色）"));
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PropertyField(dir.FindPropertyRelative("baseOffset"), new GUIContent("基准偏移"));
                    EditorGUILayout.PropertyField(dir.FindPropertyRelative("baseScale"), new GUIContent("基准缩放"));
                    EditorGUILayout.EndHorizontal();
                }

                SerializedProperty motionProp = dir.FindPropertyRelative("motion");
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("动画预设：", GUILayout.Width(64f));
                if (GUILayout.Button("左滑入"))
                {
                    ResetMotion(motionProp, new Vector2(-120f, 0f), 0.38f, 0f, 1f, AvgEaseType.EaseOutCubic);
                }

                if (GUILayout.Button("右滑入"))
                {
                    ResetMotion(motionProp, new Vector2(120f, 0f), 0.38f, 0f, 1f, AvgEaseType.EaseOutCubic);
                }

                if (GUILayout.Button("微放强调"))
                {
                    ResetMotionScale(motionProp, new Vector2(1f, 1f), new Vector2(1.06f, 1.06f), 0.32f, AvgEaseType.EaseOutCubic);
                }

                if (GUILayout.Button("左滑出"))
                {
                    ResetMotionTo(motionProp, new Vector2(-80f, 0f), 0.30f, 1f, 0f, AvgEaseType.Linear);
                }

                if (GUILayout.Button("右滑出"))
                {
                    ResetMotionTo(motionProp, new Vector2(80f, 0f), 0.30f, 1f, 0f, AvgEaseType.Linear);
                }

                if (GUILayout.Button("无动画"))
                {
                    motionProp.FindPropertyRelative("enabled").boolValue = false;
                }

                EditorGUILayout.EndHorizontal();

                directiveMotionFoldouts[i] = EditorGUILayout.Foldout(
                    directiveMotionFoldouts[i],
                    "展开编辑位移 / 缩放 / 透明度动画曲线",
                    true);
                if (directiveMotionFoldouts[i])
                {
                    EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("enabled"), new GUIContent("启用动画"));
                    if (motionProp.FindPropertyRelative("enabled").boolValue)
                    {
                        DrawMotionFields(motionProp);
                        EditorGUI.indentLevel++;
                        EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("alphaFrom"), new GUIContent("起始透明度"));
                        EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("alphaTo"), new GUIContent("结束透明度"));
                        EditorGUI.indentLevel--;
                    }
                }

                EditorGUILayout.EndVertical();
            }

            if (removeIdx >= 0)
            {
                listProp.DeleteArrayElementAtIndex(removeIdx);
            }

            EditorGUILayout.EndVertical();
        }

        private List<SimulatedStageState> SimulateAllSteps()
        {
            List<SimulatedStageState> results = new List<SimulatedStageState>(stepsProp.arraySize);
            SimulatedStageState running = new SimulatedStageState
            {
                activeCg = null,
                cgSourceStepIndex = -1,
                slots = new SimulatedSlotState[3]
            };

            for (int s = 0; s < 3; s++)
            {
                running.slots[s].tint = Color.white;
                running.slots[s].baseScale = Vector2.one;
                running.slots[s].brightness = 1f;
                running.slots[s].originStepIndex = -1;
                running.slots[s].effects = new List<string>();
            }

            bool dimInactive = serializedStory.FindProperty("dimInactiveSpeakers").boolValue;
            float inactiveBrightness = serializedStory.FindProperty("inactiveSpeakerBrightness").floatValue;

            for (int i = 0; i < stepsProp.arraySize; i++)
            {
                SerializedProperty step = stepsProp.GetArrayElementAtIndex(i);
                string speakerName = step.FindPropertyRelative("speakerName").stringValue;

                AvgBackgroundAction bgAction =
                    (AvgBackgroundAction)step.FindPropertyRelative("backgroundAction").enumValueIndex;
                Texture stepCg = step.FindPropertyRelative("backgroundTexture").objectReferenceValue as Texture;
                bool zoomEnabled = step.FindPropertyRelative("cgRegionZoom").FindPropertyRelative("enabled").boolValue;

                running.cgActionThisStep = bgAction;
                running.cgZoomEnabledThisStep = bgAction != AvgBackgroundAction.Clear && zoomEnabled;
                if (bgAction == AvgBackgroundAction.Clear)
                {
                    running.activeCg = null;
                    running.cgSourceStepIndex = -1;
                }
                else if (bgAction == AvgBackgroundAction.Show)
                {
                    running.activeCg = stepCg;
                    running.cgSourceStepIndex = i;
                }
                else if (bgAction == AvgBackgroundAction.SwapVariant)
                {
                    if (stepCg != null)
                    {
                        running.activeCg = stepCg;
                        running.cgSourceStepIndex = i;
                    }
                }

                SerializedProperty curtainProp = step.FindPropertyRelative("blackCurtain");
                AvgCurtainAction curtainAct =
                    (AvgCurtainAction)curtainProp.FindPropertyRelative("action").enumValueIndex;
                AvgCurtainDirection curtainDir =
                    (AvgCurtainDirection)curtainProp.FindPropertyRelative("direction").enumValueIndex;
                running.curtainActionThisStep = curtainAct;
                running.curtainDirectionThisStep = curtainDir;
                if (curtainAct == AvgCurtainAction.SlideIn)
                {
                    running.curtainCovered = true;
                }
                else if (curtainAct == AvgCurtainAction.SlideOut || curtainAct == AvgCurtainAction.WipeThrough)
                {
                    running.curtainCovered = false;
                }

                bool[] touched = new bool[3];
                int explicitSpeakerSlot = -1;
                SerializedProperty dirs = step.FindPropertyRelative("characterDirectives");

                for (int d = 0; d < dirs.arraySize; d++)
                {
                    SerializedProperty dir = dirs.GetArrayElementAtIndex(d);
                    int slotIdx = dir.FindPropertyRelative("slot").enumValueIndex;
                    if (slotIdx < 0 || slotIdx >= 3)
                    {
                        continue;
                    }

                    touched[slotIdx] = true;
                    SimulatedSlotState st = running.slots[slotIdx];
                    st.effects = new List<string>();

                    AvgCharacterAction act = (AvgCharacterAction)dir.FindPropertyRelative("action").enumValueIndex;
                    Texture tex = dir.FindPropertyRelative("portraitTexture").objectReferenceValue as Texture;
                    bool flipX = dir.FindPropertyRelative("flipX").boolValue;
                    Color tint = dir.FindPropertyRelative("tint").colorValue;
                    Vector2 baseOffset = dir.FindPropertyRelative("baseOffset").vector2Value;
                    Vector2 baseScale = dir.FindPropertyRelative("baseScale").vector2Value;
                    bool forceReload = dir.FindPropertyRelative("forceReloadMotion").boolValue;

                    if (act == AvgCharacterAction.Hide)
                    {
                        st.isVisible = false;
                        st.portrait = null;
                        st.speakerOwner = string.Empty;
                        st.originKind = SlotOriginKind.ExitedThisStep;
                        st.effects.Add("退场隐藏 (Hide)");
                        AppendMotionSummary(st.effects, dir.FindPropertyRelative("motion"));
                    }
                    else if (act == AvgCharacterAction.Keep)
                    {
                        if (st.isVisible)
                        {
                            st.flipX = flipX;
                            st.tint = tint;
                            st.baseOffset = baseOffset;
                            st.baseScale = baseScale;
                            st.originKind = SlotOriginKind.InheritedModified;
                            st.effects.Add($"保持原立绘不重载 ({(st.portrait != null ? st.portrait.name : "无")})");
                            AppendTransformSummary(st.effects, flipX, tint, baseOffset, baseScale);
                            AppendMotionSummary(st.effects, dir.FindPropertyRelative("motion"));
                            if (!string.IsNullOrEmpty(speakerName) &&
                                string.Equals(st.speakerOwner, speakerName, StringComparison.Ordinal))
                            {
                                explicitSpeakerSlot = slotIdx;
                            }
                        }
                        else
                        {
                            st.originKind = SlotOriginKind.Empty;
                            st.effects.Add("Keep（当前槽位无立绘）");
                        }
                    }
                    else if (act == AvgCharacterAction.Move)
                    {
                        if (st.isVisible)
                        {
                            st.flipX = flipX;
                            st.tint = tint;
                            st.baseOffset = baseOffset;
                            st.baseScale = baseScale;
                            st.originKind = SlotOriginKind.InheritedModified;
                            st.effects.Add($"保留立绘并执行移动/变焦 ({(st.portrait != null ? st.portrait.name : "无")})");
                            AppendTransformSummary(st.effects, flipX, tint, baseOffset, baseScale);
                            AppendMotionSummary(st.effects, dir.FindPropertyRelative("motion"));
                            if (!string.IsNullOrEmpty(speakerName))
                            {
                                st.speakerOwner = speakerName;
                                explicitSpeakerSlot = slotIdx;
                            }
                        }
                        else
                        {
                            st.originKind = SlotOriginKind.Empty;
                            st.effects.Add("Move（前序无立绘可移动）");
                        }
                    }
                    else if (act == AvgCharacterAction.SwapVariant)
                    {
                        Texture resolved = tex != null ? tex : (st.isVisible ? st.portrait : null);
                        float fadeSec = dir.FindPropertyRelative("variantFadeDuration").floatValue;
                        string prevName = st.portrait != null ? st.portrait.name : "无";
                        st.isVisible = resolved != null;
                        st.portrait = resolved;
                        st.flipX = flipX;
                        st.tint = tint;
                        st.baseOffset = baseOffset;
                        st.baseScale = baseScale;
                        st.originKind = st.isVisible ? SlotOriginKind.InheritedModified : SlotOriginKind.Empty;
                        st.effects.Add(st.isVisible
                            ? $"差分切换：{prevName} → {resolved.name} ({(fadeSec > 0.01f ? fadeSec.ToString("0.##") + "s淡入" : "瞬切")} · 保留位置/缩放)"
                            : "SwapVariant（未指定目标差分）");
                        AppendTransformSummary(st.effects, flipX, tint, baseOffset, baseScale);
                        AppendMotionSummary(st.effects, dir.FindPropertyRelative("motion"));
                        if (st.isVisible && !string.IsNullOrEmpty(speakerName))
                        {
                            st.speakerOwner = speakerName;
                            explicitSpeakerSlot = slotIdx;
                        }
                    }
                    else
                    {
                        Texture resolved = tex != null ? tex : (st.isVisible ? st.portrait : null);
                        bool inheritedSame = st.isVisible && resolved != null && st.portrait == resolved && !forceReload;
                        st.isVisible = resolved != null;
                        st.portrait = resolved;
                        st.flipX = flipX;
                        st.tint = tint;
                        st.baseOffset = baseOffset;
                        st.baseScale = baseScale;

                        if (inheritedSame)
                        {
                            st.originKind = SlotOriginKind.InheritedModified;
                            st.effects.Add($"同图自动继承不重载 ({resolved.name})");
                        }
                        else
                        {
                            st.originKind = st.isVisible ? SlotOriginKind.EnteredThisStep : SlotOriginKind.Empty;
                            st.originStepIndex = i;
                            st.effects.Add(st.isVisible ? $"新登场：{resolved.name}" : "Show（未指定贴图）");
                        }

                        AppendTransformSummary(st.effects, flipX, tint, baseOffset, baseScale);
                        AppendMotionSummary(st.effects, dir.FindPropertyRelative("motion"));
                        if (st.isVisible && !string.IsNullOrEmpty(speakerName))
                        {
                            st.speakerOwner = speakerName;
                            explicitSpeakerSlot = slotIdx;
                        }
                    }

                    running.slots[slotIdx] = st;
                }

                // 未被本步触及的槽位保持继承状态
                for (int s = 0; s < 3; s++)
                {
                    if (!touched[s])
                    {
                        SimulatedSlotState st = running.slots[s];
                        st.effects = new List<string>();
                        if (st.isVisible)
                        {
                            st.originKind = SlotOriginKind.InheritedUntouched;
                            st.effects.Add($"保留上步立绘不重载 ({(st.portrait != null ? st.portrait.name : "无")})");
                            AppendTransformSummary(st.effects, st.flipX, st.tint, st.baseOffset, st.baseScale);
                        }
                        else
                        {
                            st.originKind = SlotOriginKind.Empty;
                        }

                        running.slots[s] = st;
                    }
                }

                // 计算焦点亮度
                if (explicitSpeakerSlot < 0 && !string.IsNullOrEmpty(speakerName))
                {
                    for (int s = 0; s < 3; s++)
                    {
                        if (running.slots[s].isVisible &&
                            string.Equals(running.slots[s].speakerOwner, speakerName, StringComparison.Ordinal))
                        {
                            explicitSpeakerSlot = s;
                            break;
                        }
                    }
                }

                for (int s = 0; s < 3; s++)
                {
                    SimulatedSlotState st = running.slots[s];
                    if (st.isVisible)
                    {
                        if (!dimInactive)
                        {
                            st.brightness = 1f;
                        }
                        else if (string.IsNullOrEmpty(speakerName))
                        {
                            st.brightness = 0.88f;
                            st.effects.Add("旁白模式轻度压暗 (88%)");
                        }
                        else
                        {
                            bool isFocus = explicitSpeakerSlot < 0 || s == explicitSpeakerSlot;
                            st.brightness = isFocus ? 1f : inactiveBrightness;
                            st.isCurrentSpeaker = isFocus;
                            st.effects.Add(isFocus
                                ? "当前说话人高光 (100%)"
                                : $"非说话人变暗 ({Mathf.RoundToInt(inactiveBrightness * 100f)}%)");
                        }
                    }

                    running.slots[s] = st;
                }

                SimulatedStageState snapshot = new SimulatedStageState
                {
                    activeCg = running.activeCg,
                    cgSourceStepIndex = running.cgSourceStepIndex,
                    cgActionThisStep = running.cgActionThisStep,
                    cgZoomEnabledThisStep = running.cgZoomEnabledThisStep,
                    curtainCovered = running.curtainCovered,
                    curtainActionThisStep = running.curtainActionThisStep,
                    curtainDirectionThisStep = running.curtainDirectionThisStep,
                    slots = new SimulatedSlotState[3]
                };

                for (int s = 0; s < 3; s++)
                {
                    snapshot.slots[s] = running.slots[s];
                    snapshot.slots[s].effects = new List<string>(running.slots[s].effects);
                }

                results.Add(snapshot);
            }

            return results;
        }

        private SimulatedStageState SimulateStageUpTo(int stepIndex)
        {
            List<SimulatedStageState> all = SimulateAllSteps();
            if (all.Count == 0)
            {
                return new SimulatedStageState { slots = new SimulatedSlotState[3] };
            }

            return all[Mathf.Clamp(stepIndex, 0, all.Count - 1)];
        }

        private static string DescribeDirectiveEffects(
            SerializedProperty dir,
            SimulatedSlotState simulatedSlot)
        {
            List<string> parts = new List<string>();
            AvgCharacterAction act = (AvgCharacterAction)dir.FindPropertyRelative("action").enumValueIndex;
            Texture tex = dir.FindPropertyRelative("portraitTexture").objectReferenceValue as Texture;
            bool flipX = dir.FindPropertyRelative("flipX").boolValue;
            Color tint = dir.FindPropertyRelative("tint").colorValue;
            Vector2 offset = dir.FindPropertyRelative("baseOffset").vector2Value;
            Vector2 scale = dir.FindPropertyRelative("baseScale").vector2Value;
            bool forceReload = dir.FindPropertyRelative("forceReloadMotion").boolValue;

            if (act == AvgCharacterAction.Show)
            {
                if (simulatedSlot.originKind == SlotOriginKind.InheritedModified && !forceReload)
                {
                    parts.Add($"同立绘自动继承不重载 ({(tex != null ? tex.name : "延续前图")})");
                }
                else
                {
                    parts.Add($"出场 Show ({(tex != null ? tex.name : "继承原图")})");
                }
            }
            else if (act == AvgCharacterAction.Move)
            {
                parts.Add("继承立绘并移动/变焦 (Move)");
            }
            else if (act == AvgCharacterAction.Keep)
            {
                parts.Add("显式保持继承 (Keep)");
            }
            else if (act == AvgCharacterAction.SwapVariant)
            {
                float fadeSec = dir.FindPropertyRelative("variantFadeDuration").floatValue;
                string fadeDesc = fadeSec > 0.01f ? $"{fadeSec:0.##}s 交叉淡入" : "瞬切";
                parts.Add($"差分切换 ({(tex != null ? tex.name : "未选贴图")} · {fadeDesc} · 保留位置/缩放)");
            }
            else
            {
                parts.Add("退场隐藏 (Hide)");
            }

            if (act != AvgCharacterAction.Hide)
            {
                AppendTransformSummary(parts, flipX, tint, offset, scale);
            }

            AppendMotionSummary(parts, dir.FindPropertyRelative("motion"));
            return "效果清单：" + string.Join(" ｜ ", parts);
        }

        private static void AppendTransformSummary(
            List<string> list,
            bool flipX,
            Color tint,
            Vector2 baseOffset,
            Vector2 baseScale)
        {
            if (flipX)
            {
                list.Add("水平镜像");
            }

            if (baseOffset.sqrMagnitude > 0.01f)
            {
                list.Add($"偏移({baseOffset.x:0.#},{baseOffset.y:0.#})");
            }

            if (Mathf.Abs(baseScale.x - 1f) > 0.005f || Mathf.Abs(baseScale.y - 1f) > 0.005f)
            {
                list.Add($"缩放({baseScale.x:0.##},{baseScale.y:0.##})");
            }

            if (tint.a > 0.01f &&
                (Mathf.Abs(tint.r - 1f) > 0.02f || Mathf.Abs(tint.g - 1f) > 0.02f || Mathf.Abs(tint.b - 1f) > 0.02f))
            {
                list.Add("自定义染色");
            }
        }

        private static void AppendMotionSummary(List<string> list, SerializedProperty motionProp)
        {
            if (motionProp == null || !motionProp.FindPropertyRelative("enabled").boolValue)
            {
                return;
            }

            float dur = motionProp.FindPropertyRelative("duration").floatValue;
            Vector2 offFrom = motionProp.FindPropertyRelative("offsetFrom").vector2Value;
            Vector2 offTo = motionProp.FindPropertyRelative("offsetTo").vector2Value;
            Vector2 scFrom = motionProp.FindPropertyRelative("scaleFrom").vector2Value;
            Vector2 scTo = motionProp.FindPropertyRelative("scaleTo").vector2Value;
            float aFrom = motionProp.FindPropertyRelative("alphaFrom").floatValue;
            float aTo = motionProp.FindPropertyRelative("alphaTo").floatValue;
            AvgEaseType ease = (AvgEaseType)motionProp.FindPropertyRelative("ease").enumValueIndex;

            List<string> animParts = new List<string>();
            if ((offFrom - offTo).sqrMagnitude > 0.01f)
            {
                animParts.Add($"位移({offFrom.x:0},{offFrom.y:0})→({offTo.x:0},{offTo.y:0})");
            }

            if ((scFrom - scTo).sqrMagnitude > 0.0001f)
            {
                animParts.Add($"缩放{scFrom.x:0.##}→{scTo.x:0.##}");
            }

            if (Mathf.Abs(aFrom - aTo) > 0.01f)
            {
                animParts.Add($"透明{aFrom:0.#}→{aTo:0.#}");
            }

            string detail = animParts.Count > 0 ? string.Join(",", animParts) : "无变化";
            list.Add($"动画[{detail} {dur:0.##}s {ease}]");
        }

        private void DrawBlackCurtainSection(
            SerializedProperty step,
            SimulatedStageState currentState)
        {
            SerializedProperty curtainProp = step.FindPropertyRelative("blackCurtain");
            SerializedProperty actionProp = curtainProp.FindPropertyRelative("action");
            SerializedProperty dirProp = curtainProp.FindPropertyRelative("direction");
            SerializedProperty exitDirProp = curtainProp.FindPropertyRelative("exitDirection");
            SerializedProperty durationProp = curtainProp.FindPropertyRelative("duration");
            SerializedProperty holdProp = curtainProp.FindPropertyRelative("holdDuration");
            SerializedProperty featherProp = curtainProp.FindPropertyRelative("featherWidth");
            SerializedProperty easeProp = curtainProp.FindPropertyRelative("ease");
            SerializedProperty deferProp = curtainProp.FindPropertyRelative("deferVisualsUntilCovered");

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("舞台黑色四向过渡（背景/立绘之上 · 对话框与UI之下）", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            string statusTag = currentState.curtainCovered ? "● 黑幕遮蔽舞台中" : "○ 舞台未遮蔽";
            EditorGUILayout.LabelField(statusTag, EditorStyles.miniBoldLabel, GUILayout.Width(130f));
            EditorGUILayout.EndHorizontal();

            int prevAction = actionProp.enumValueIndex;
            int nextAction = GUILayout.Toolbar(
                prevAction,
                new[] { "保持不变 (Keep)", "滑入遮蔽 (SlideIn)", "滑出揭开 (SlideOut)", "扫屏转场 (WipeThrough)" },
                GUILayout.Height(24f));
            if (nextAction != prevAction)
            {
                actionProp.enumValueIndex = nextAction;
                if (nextAction != (int)AvgCurtainAction.Keep && durationProp.floatValue <= 0.001f)
                {
                    durationProp.floatValue = 0.45f;
                    holdProp.floatValue = 0.12f;
                    featherProp.floatValue = 180f;
                    easeProp.enumValueIndex = (int)AvgEaseType.EaseInOutSine;
                }
            }

            AvgCurtainAction act = (AvgCurtainAction)actionProp.enumValueIndex;
            if (act != AvgCurtainAction.Keep)
            {
                DrawCurtainDirectionButtons(
                    act == AvgCurtainAction.SlideOut ? "滑出方向：" : "进入方向：",
                    dirProp);

                if (act == AvgCurtainAction.WipeThrough)
                {
                    DrawCurtainDirectionButtons("退出方向：", exitDirProp);
                }

                EditorGUILayout.BeginHorizontal();
                durationProp.floatValue = Mathf.Max(0.05f, EditorGUILayout.FloatField("滑动时长(秒)", durationProp.floatValue));
                if (act == AvgCurtainAction.WipeThrough)
                {
                    holdProp.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField("中段停顿(秒)", holdProp.floatValue));
                }

                EditorGUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                featherProp.floatValue = Mathf.Max(0f, EditorGUILayout.FloatField("边缘羽化宽度(px)", featherProp.floatValue));
                EditorGUILayout.PropertyField(easeProp, new GUIContent("缓动曲线"));
                EditorGUILayout.EndHorizontal();

                if (act == AvgCurtainAction.WipeThrough)
                {
                    EditorGUILayout.PropertyField(
                        deferProp,
                        new GUIContent("仅在黑幕完全覆盖瞬间切换本步 CG 与立绘（不勾选则与场景动画叠加并行）"));
                }
                else
                {
                    EditorGUILayout.LabelField(
                        "提示：滑入/滑出均与本步 CG 运镜、角色立绘及对话框打字并行播放，可随时单独使用或叠加演出。",
                        wrapRichLabelStyle);
                }
            }

            EditorGUILayout.EndVertical();
        }

        private static void DrawCurtainDirectionButtons(string label, SerializedProperty dirProp)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, GUILayout.Width(68f));
            dirProp.enumValueIndex = GUILayout.Toolbar(
                dirProp.enumValueIndex,
                new[] { "← 左侧", "→ 右侧", "↑ 上方", "↓ 下方" },
                GUILayout.Height(22f));
            EditorGUILayout.EndHorizontal();
        }

        private static string CurtainArrow(AvgCurtainDirection dir)
        {
            switch (dir)
            {
                case AvgCurtainDirection.Left:
                    return "←";
                case AvgCurtainDirection.Right:
                    return "→";
                case AvgCurtainDirection.Top:
                    return "↑";
                default:
                    return "↓";
            }
        }

        private static void DrawSameFolderVariantPicker(
            string label,
            Texture referenceTexture,
            SerializedProperty targetProp)
        {
            if (referenceTexture == null)
            {
                return;
            }

            string assetPath = AssetDatabase.GetAssetPath(referenceTexture);
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            string folder = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture", new[] { folder });
            if (guids.Length <= 1)
            {
                EditorGUILayout.LabelField(
                    $"{label}：同目录 ({folder}) 目前仅有 1 张贴图，放入更多差分图后会自动显示在这里一键切换。",
                    EditorStyles.miniLabel);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label + "：", GUILayout.Width(86f));
            Texture current = targetProp.objectReferenceValue as Texture;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
                if (tex == null)
                {
                    continue;
                }

                bool selected = tex == current;
                Color prevBg = GUI.backgroundColor;
                if (selected)
                {
                    GUI.backgroundColor = new Color(0.75f, 0.92f, 1f, 1f);
                }

                if (GUILayout.Button(tex.name, EditorStyles.miniButton, GUILayout.MaxWidth(150f)))
                {
                    targetProp.objectReferenceValue = tex;
                }

                GUI.backgroundColor = prevBg;
            }

            EditorGUILayout.EndHorizontal();
        }

        private static string SlotDisplayName(AvgCharacterSlot slot)
        {
            switch (slot)
            {
                case AvgCharacterSlot.Left:
                    return "左侧位";
                case AvgCharacterSlot.Center:
                    return "中央位";
                default:
                    return "右侧位";
            }
        }

        private static void AddQuickShowDirective(
            SerializedProperty step,
            AvgCharacterSlot slot,
            string characterLabel)
        {
            bool isAstronaut = characterLabel.Contains("宇航员");
            Texture tex = Resources.Load<Texture>(isAstronaut ? AstronautPortraitPath : RedHoodPortraitPath);
            Vector2 slideFrom = slot == AvgCharacterSlot.Right
                ? new Vector2(120f, 0f)
                : (slot == AvgCharacterSlot.Left ? new Vector2(-120f, 0f) : new Vector2(0f, -60f));
            AddDirectiveForSlot(
                step,
                slot,
                AvgCharacterAction.Show,
                tex,
                flipX: isAstronaut,
                Vector2.zero,
                Vector2.one,
                AvgLinearMotion.FadeInSlide(slideFrom, 0.38f, AvgEaseType.EaseOutCubic));
        }

        private static void AddDirectiveForSlot(
            SerializedProperty step,
            AvgCharacterSlot slot,
            AvgCharacterAction action,
            Texture portrait,
            bool flipX,
            Vector2 baseOffset,
            Vector2 baseScale,
            AvgLinearMotion motion)
        {
            SerializedProperty listProp = step.FindPropertyRelative("characterDirectives");
            int idx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(idx);
            SerializedProperty item = listProp.GetArrayElementAtIndex(idx);
            item.FindPropertyRelative("slot").enumValueIndex = (int)slot;
            item.FindPropertyRelative("action").enumValueIndex = (int)action;
            item.FindPropertyRelative("portraitTexture").objectReferenceValue = portrait;
            item.FindPropertyRelative("tint").colorValue = Color.white;
            item.FindPropertyRelative("flipX").boolValue = flipX;
            item.FindPropertyRelative("forceReloadMotion").boolValue = false;
            item.FindPropertyRelative("variantFadeDuration").floatValue = 0.16f;
            item.FindPropertyRelative("baseOffset").vector2Value = baseOffset;
            item.FindPropertyRelative("baseScale").vector2Value = baseScale == Vector2.zero ? Vector2.one : baseScale;

            SerializedProperty motionProp = item.FindPropertyRelative("motion");
            motionProp.FindPropertyRelative("enabled").boolValue = motion.enabled;
            motionProp.FindPropertyRelative("duration").floatValue = motion.duration;
            motionProp.FindPropertyRelative("offsetFrom").vector2Value = motion.offsetFrom;
            motionProp.FindPropertyRelative("offsetTo").vector2Value = motion.offsetTo;
            motionProp.FindPropertyRelative("scaleFrom").vector2Value = motion.scaleFrom;
            motionProp.FindPropertyRelative("scaleTo").vector2Value = motion.scaleTo;
            motionProp.FindPropertyRelative("alphaFrom").floatValue = motion.alphaFrom;
            motionProp.FindPropertyRelative("alphaTo").floatValue = motion.alphaTo;
            motionProp.FindPropertyRelative("ease").enumValueIndex = (int)motion.ease;
        }

        private static void EnsureValidZoomDefaults(SerializedProperty zoomProp)
        {
            zoomProp.FindPropertyRelative("continueFromCurrent").boolValue = true;
            Rect startR = zoomProp.FindPropertyRelative("startRegion").rectValue;
            if (startR.width <= 0.01f || startR.height <= 0.01f)
            {
                zoomProp.FindPropertyRelative("startRegion").rectValue = new Rect(0f, 0f, 1f, 1f);
            }

            Rect endR = zoomProp.FindPropertyRelative("endRegion").rectValue;
            if (endR.width <= 0.01f || endR.height <= 0.01f)
            {
                zoomProp.FindPropertyRelative("endRegion").rectValue = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
            }

            SerializedProperty durProp = zoomProp.FindPropertyRelative("duration");
            if (durProp.floatValue <= 0.01f)
            {
                durProp.floatValue = 2.8f;
            }
        }

        private static Rect UvRectToGuiRect(Rect previewRect, Rect uvRect)
        {
            float x = previewRect.x + uvRect.x * previewRect.width;
            float w = uvRect.width * previewRect.width;
            float y = previewRect.y + (1f - (uvRect.y + uvRect.height)) * previewRect.height;
            float h = uvRect.height * previewRect.height;
            return new Rect(x, y, w, h);
        }

        private static Vector2 GuiPosToUv(Rect previewRect, Vector2 mousePos)
        {
            float u = Mathf.Clamp01((mousePos.x - previewRect.x) / Mathf.Max(1f, previewRect.width));
            float v = Mathf.Clamp01(1f - (mousePos.y - previewRect.y) / Mathf.Max(1f, previewRect.height));
            return new Vector2(u, v);
        }

        private static Rect BuildClampedUvRect(Vector2 a, Vector2 b)
        {
            float xMin = Mathf.Min(a.x, b.x);
            float yMin = Mathf.Min(a.y, b.y);
            float w = Mathf.Max(0.1f, Mathf.Abs(a.x - b.x));
            float h = Mathf.Max(0.1f, Mathf.Abs(a.y - b.y));
            xMin = Mathf.Clamp(xMin, 0f, 1f - w);
            yMin = Mathf.Clamp(yMin, 0f, 1f - h);
            return new Rect(xMin, yMin, w, h);
        }

        private static void DrawOutlineBox(Rect rect, Color color, float thickness)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        private static void DrawMotionFields(SerializedProperty motionProp)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("duration"), new GUIContent("动画时长"));
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("offsetFrom"), new GUIContent("起始偏移"));
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("offsetTo"), new GUIContent("结束偏移"));
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("scaleFrom"), new GUIContent("起始缩放"));
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("scaleTo"), new GUIContent("结束缩放"));
            EditorGUILayout.PropertyField(motionProp.FindPropertyRelative("ease"), new GUIContent("缓动类型"));
            EditorGUI.indentLevel--;
        }

        private void EnsureMotionFoldoutCapacity(int needed)
        {
            if (directiveMotionFoldouts == null || directiveMotionFoldouts.Length < needed)
            {
                bool[] next = new bool[Mathf.Max(8, needed)];
                if (directiveMotionFoldouts != null)
                {
                    Array.Copy(directiveMotionFoldouts, next, directiveMotionFoldouts.Length);
                }

                directiveMotionFoldouts = next;
            }
        }

        private void DrawBatchScriptBody()
        {
            EditorGUILayout.HelpBox(
                "每行对应一句台词：\n" +
                "• 直接写台词（或 `旁白：台词`）=> 旁白（无名称框）\n" +
                "• 写 `角色名：台词` => 自动填入角色名，并自动匹配「小红帽 / 宇航员少女」代表色\n" +
                "• 对白内需要换行请写 `\\n`；空行会被自动忽略\n" +
                "• 点击「应用文本到剧本」会保留每句已配置好的 CG、区域缩放、立绘与音效，新增行自动补入结尾，多余末尾步会裁掉。",
                MessageType.Info);

            batchScroll = EditorGUILayout.BeginScrollView(batchScroll, GUILayout.ExpandHeight(true));
            batchText = EditorGUILayout.TextArea(batchText, batchAreaStyle, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("从当前剧本重新读取", GUILayout.Height(30f), GUILayout.Width(170f)))
            {
                SyncBatchTextFromStory();
                SetStatus("已从当前剧本重新导出文本。", MessageType.Info);
            }

            GUILayout.FlexibleSpace();

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.75f, 0.95f, 0.78f, 1f);
            if (GUILayout.Button("应用文本到剧本并保存", GUILayout.Height(30f), GUILayout.Width(210f)))
            {
                ApplyBatchTextToStory();
            }

            GUI.backgroundColor = prevBg;
            EditorGUILayout.EndHorizontal();
        }

        private void SyncBatchTextFromStory()
        {
            if (stepsProp == null)
            {
                batchText = string.Empty;
                return;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < stepsProp.arraySize; i++)
            {
                SerializedProperty step = stepsProp.GetArrayElementAtIndex(i);
                string speaker = step.FindPropertyRelative("speakerName").stringValue;
                string dialogue = (step.FindPropertyRelative("dialogue").stringValue ?? string.Empty)
                    .Replace("\r\n", "\n")
                    .Replace("\n", "\\n");

                if (string.IsNullOrEmpty(speaker))
                {
                    sb.AppendLine(dialogue);
                }
                else
                {
                    sb.Append(speaker).Append("：").AppendLine(dialogue);
                }
            }

            batchText = sb.ToString();
        }

        private void ApplyBatchTextToStory()
        {
            string[] rawLines = (batchText ?? string.Empty)
                .Replace("\r\n", "\n")
                .Split('\n');

            List<(string speaker, Color color, string dialogue)> parsed =
                new List<(string, Color, string)>();
            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = rawLines[i].Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                ParseScriptLine(line, out string speaker, out Color color, out string dialogue);
                parsed.Add((speaker, color, dialogue));
            }

            if (parsed.Count == 0)
            {
                SetStatus("文本为空，未应用修改（至少需要 1 句台词）。", MessageType.Warning);
                return;
            }

            while (stepsProp.arraySize < parsed.Count)
            {
                int idx = stepsProp.arraySize;
                stepsProp.InsertArrayElementAtIndex(idx);
                InitializeBlankStep(stepsProp.GetArrayElementAtIndex(idx));
            }

            while (stepsProp.arraySize > parsed.Count)
            {
                stepsProp.DeleteArrayElementAtIndex(stepsProp.arraySize - 1);
            }

            for (int i = 0; i < parsed.Count; i++)
            {
                SerializedProperty step = stepsProp.GetArrayElementAtIndex(i);
                step.FindPropertyRelative("speakerName").stringValue = parsed[i].speaker;
                step.FindPropertyRelative("speakerColor").colorValue = parsed[i].color;
                step.FindPropertyRelative("dialogue").stringValue = parsed[i].dialogue;
            }

            selectedStepIndex = Mathf.Clamp(selectedStepIndex, 0, parsed.Count - 1);
            serializedStory.ApplyModifiedProperties();
            SaveCurrentStory();
            SetStatus($"已更新并保存 {parsed.Count} 句台词。", MessageType.Info);
        }

        private static void ParseScriptLine(
            string line,
            out string speaker,
            out Color color,
            out string dialogue)
        {
            int colonIdx = line.IndexOf('：');
            if (colonIdx < 0)
            {
                colonIdx = line.IndexOf(':');
            }

            if (colonIdx > 0 && colonIdx <= 16 && !line.Substring(0, colonIdx).Contains("<"))
            {
                string rawSpeaker = line.Substring(0, colonIdx).Trim();
                string rawDialogue = line.Substring(colonIdx + 1).TrimStart();
                dialogue = rawDialogue.Replace("\\n", "\n");

                if (rawSpeaker == "旁白" || rawSpeaker == "【旁白】")
                {
                    speaker = string.Empty;
                    color = AvgUiTheme.TacticalYellow;
                    return;
                }

                speaker = rawSpeaker;
                color = ResolveSpeakerColor(speaker);
                return;
            }

            speaker = string.Empty;
            color = AvgUiTheme.TacticalYellow;
            dialogue = line.Replace("\\n", "\n");
        }

        private static Color ResolveSpeakerColor(string speaker)
        {
            if (speaker.Contains("小红帽"))
            {
                return AvgUiTheme.CombatCrimson;
            }

            if (speaker.Contains("宇航员"))
            {
                return AvgUiTheme.RhodesCyan;
            }

            return AvgUiTheme.TacticalYellow;
        }

        private void InsertNewStepAfterSelection()
        {
            int insertAt = stepsProp.arraySize == 0
                ? 0
                : Mathf.Clamp(selectedStepIndex + 1, 0, stepsProp.arraySize);
            stepsProp.InsertArrayElementAtIndex(insertAt);
            SerializedProperty newStep = stepsProp.GetArrayElementAtIndex(insertAt);
            InitializeBlankStep(newStep);
            selectedStepIndex = insertAt;
            isDraggingCgRegion = false;
            GUI.FocusControl(null);
        }

        private void DuplicateSelectedStep()
        {
            if (stepsProp.arraySize == 0)
            {
                return;
            }

            int idx = Mathf.Clamp(selectedStepIndex, 0, stepsProp.arraySize - 1);
            stepsProp.InsertArrayElementAtIndex(idx);
            selectedStepIndex = idx + 1;
            isDraggingCgRegion = false;
            GUI.FocusControl(null);
        }

        private void MoveSelectedStep(int delta)
        {
            int target = selectedStepIndex + delta;
            if (target < 0 || target >= stepsProp.arraySize)
            {
                return;
            }

            stepsProp.MoveArrayElement(selectedStepIndex, target);
            selectedStepIndex = target;
            isDraggingCgRegion = false;
            GUI.FocusControl(null);
        }

        private void DeleteSelectedStep()
        {
            if (stepsProp.arraySize <= 1)
            {
                return;
            }

            stepsProp.DeleteArrayElementAtIndex(selectedStepIndex);
            selectedStepIndex = Mathf.Clamp(selectedStepIndex, 0, stepsProp.arraySize - 1);
            isDraggingCgRegion = false;
            GUI.FocusControl(null);
        }

        private static void InitializeBlankStep(SerializedProperty step)
        {
            step.FindPropertyRelative("speakerName").stringValue = string.Empty;
            step.FindPropertyRelative("speakerColor").colorValue = AvgUiTheme.TacticalYellow;
            step.FindPropertyRelative("dialogue").stringValue = string.Empty;
            step.FindPropertyRelative("backgroundAction").enumValueIndex = (int)AvgBackgroundAction.Keep;
            step.FindPropertyRelative("backgroundTexture").objectReferenceValue = null;
            step.FindPropertyRelative("backgroundTint").colorValue = Color.white;
            step.FindPropertyRelative("backgroundVariantFadeDuration").floatValue = 0.2f;
            ResetMotionToStatic(step.FindPropertyRelative("backgroundMotion"));

            SerializedProperty zoomProp = step.FindPropertyRelative("cgRegionZoom");
            zoomProp.FindPropertyRelative("enabled").boolValue = false;
            zoomProp.FindPropertyRelative("continueFromCurrent").boolValue = true;
            zoomProp.FindPropertyRelative("startRegion").rectValue = new Rect(0f, 0f, 1f, 1f);
            zoomProp.FindPropertyRelative("endRegion").rectValue = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
            zoomProp.FindPropertyRelative("duration").floatValue = 2.8f;
            zoomProp.FindPropertyRelative("ease").enumValueIndex = (int)AvgEaseType.Linear;
            zoomProp.FindPropertyRelative("allowViewportEdgeGap").boolValue = false;

            SerializedProperty curtainProp = step.FindPropertyRelative("blackCurtain");
            curtainProp.FindPropertyRelative("action").enumValueIndex = (int)AvgCurtainAction.Keep;
            curtainProp.FindPropertyRelative("direction").enumValueIndex = (int)AvgCurtainDirection.Left;
            curtainProp.FindPropertyRelative("exitDirection").enumValueIndex = (int)AvgCurtainDirection.Right;
            curtainProp.FindPropertyRelative("duration").floatValue = 0.45f;
            curtainProp.FindPropertyRelative("holdDuration").floatValue = 0.12f;
            curtainProp.FindPropertyRelative("featherWidth").floatValue = 180f;
            curtainProp.FindPropertyRelative("ease").enumValueIndex = (int)AvgEaseType.EaseInOutSine;
            curtainProp.FindPropertyRelative("deferVisualsUntilCovered").boolValue = false;

            step.FindPropertyRelative("characterDirectives").ClearArray();
            step.FindPropertyRelative("voiceOrSfxClip").objectReferenceValue = null;
            step.FindPropertyRelative("autoAdvanceDelay").floatValue = -1f;
        }

        private static void ResetMotionToStatic(SerializedProperty motionProp)
        {
            motionProp.FindPropertyRelative("enabled").boolValue = false;
            motionProp.FindPropertyRelative("duration").floatValue = 0f;
            motionProp.FindPropertyRelative("offsetFrom").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("offsetTo").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("scaleFrom").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("scaleTo").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("alphaFrom").floatValue = 1f;
            motionProp.FindPropertyRelative("alphaTo").floatValue = 1f;
            motionProp.FindPropertyRelative("ease").enumValueIndex = (int)AvgEaseType.Linear;
        }

        private static void ResetMotion(
            SerializedProperty motionProp,
            Vector2 fromOffset,
            float duration,
            float alphaFrom,
            float alphaTo,
            AvgEaseType ease)
        {
            motionProp.FindPropertyRelative("enabled").boolValue = true;
            motionProp.FindPropertyRelative("duration").floatValue = duration;
            motionProp.FindPropertyRelative("offsetFrom").vector2Value = fromOffset;
            motionProp.FindPropertyRelative("offsetTo").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("scaleFrom").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("scaleTo").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("alphaFrom").floatValue = alphaFrom;
            motionProp.FindPropertyRelative("alphaTo").floatValue = alphaTo;
            motionProp.FindPropertyRelative("ease").enumValueIndex = (int)ease;
        }

        private static void ResetMotionTo(
            SerializedProperty motionProp,
            Vector2 toOffset,
            float duration,
            float alphaFrom,
            float alphaTo,
            AvgEaseType ease)
        {
            motionProp.FindPropertyRelative("enabled").boolValue = true;
            motionProp.FindPropertyRelative("duration").floatValue = duration;
            motionProp.FindPropertyRelative("offsetFrom").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("offsetTo").vector2Value = toOffset;
            motionProp.FindPropertyRelative("scaleFrom").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("scaleTo").vector2Value = Vector2.one;
            motionProp.FindPropertyRelative("alphaFrom").floatValue = alphaFrom;
            motionProp.FindPropertyRelative("alphaTo").floatValue = alphaTo;
            motionProp.FindPropertyRelative("ease").enumValueIndex = (int)ease;
        }

        private static void ResetMotionScale(
            SerializedProperty motionProp,
            Vector2 scaleFrom,
            Vector2 scaleTo,
            float duration,
            AvgEaseType ease)
        {
            motionProp.FindPropertyRelative("enabled").boolValue = true;
            motionProp.FindPropertyRelative("duration").floatValue = duration;
            motionProp.FindPropertyRelative("offsetFrom").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("offsetTo").vector2Value = Vector2.zero;
            motionProp.FindPropertyRelative("scaleFrom").vector2Value = scaleFrom;
            motionProp.FindPropertyRelative("scaleTo").vector2Value = scaleTo;
            motionProp.FindPropertyRelative("alphaFrom").floatValue = 1f;
            motionProp.FindPropertyRelative("alphaTo").floatValue = 1f;
            motionProp.FindPropertyRelative("ease").enumValueIndex = (int)ease;
        }

        private void CreateNewStoryAsset()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            if (!AssetDatabase.IsValidFolder(AvgFolder))
            {
                AssetDatabase.CreateFolder("Assets/Resources", "AVG");
            }

            string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(AvgFolder, "story1.asset").Replace('\\', '/'));
            AvgStorySequence created = CreateInstance<AvgStorySequence>();
            created.ConfigureEditor(
                GameSession.Map2NewSceneName,
                MapCatalog.SweetRingNewId,
                useOverlay: true,
                bgm: Resources.Load<AudioClip>("StartMenu/StartMenuBgm"),
                volume: 0.5f,
                storySteps: new List<AvgStoryStep>
                {
                    new AvgStoryStep
                    {
                        speakerName = string.Empty,
                        speakerColor = AvgUiTheme.TacticalYellow,
                        dialogue = "新剧本第一句对白。",
                        backgroundAction = AvgBackgroundAction.Keep,
                        backgroundTint = Color.white,
                        backgroundMotion = new AvgLinearMotion { enabled = false, scaleFrom = Vector2.one, scaleTo = Vector2.one, alphaFrom = 1f, alphaTo = 1f },
                        cgRegionZoom = AvgCgRegionZoom.Default,
                        characterDirectives = new List<AvgCharacterDirective>()
                    }
                });

            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RefreshResourceCatalog();
            SetTargetStory(created);
            SetStatus("已新建剧本：" + path, MessageType.Info);
        }

        private void SaveCurrentStory()
        {
            if (currentStory == null)
            {
                return;
            }

            serializedStory?.ApplyModifiedProperties();
            EditorUtility.SetDirty(currentStory);
            AssetDatabase.SaveAssets();
            SetStatus($"已保存 {currentStory.name}（{currentStory.Steps?.Count ?? 0} 句）。", MessageType.Info);
        }

        private void SetStatus(string msg, MessageType type)
        {
            statusMessage = msg;
            statusType = type;
        }
    }
}
