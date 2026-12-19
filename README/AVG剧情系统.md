# AVG 剧情系统（Alpha 0.0.7）

> **管辖**：AVG 剧情播放器的双托管模式（独立场景 vs 局内叠层）、`AvgStorySequence` 脚本数据结构、播放状态机与交互控制、舞台槽位/CG 局部缩放/四向羽化黑幕/对话日志实现、编辑器工具与烘焙校验、与主菜单/棋盘局内的衔接契约。
> **不管**：棋盘回合与战斗玩法（02–05）、非剧情常规 HUD 样式（06）、联机命令协议（07）、立牌 3D 渲染管线（08）。
> **规则前缀**：`AVG-*`
> **实现**：`Assets/Scripts/AVG/*`（`AvgStoryPlayer`、`AvgStorySequence`、`AvgStoryPlayerFactory`、`AvgStageSlotView`、`AvgCurtainTransitionView`、`AvgStoryLogView`、`AvgTypewriterUtility`）、`Assets/Editor/AvgStoryEditorWindow.cs`、`Assets/Editor/BakeStoryTransitionScene.cs`、`Assets/Scenes/avg player.unity`、`Assets/Resources/AVG/*`。

---

## 0. AVG 系统铁律

**AVG-001　同一套播放器同时支持「独立过场场景」与「局内叠层」两种托管模式。**
禁止为开场剧情和局内插播剧情分别维护两套 UI 或两套数据结构；差异仅由 `AvgCompletionMode`、`playOnStart`、`hideBackdropWhenNoCg`、`hideCanvasWhenInactive` 与 `sortingOrder` 驱动。

**AVG-002　播放期间独占交互，自动让位棋盘 HUD 与相机。**
`AvgStoryPlayer.IsAnyPlaying` 为真时，棋盘层自动暂停回合逻辑、禁用相机拖拽/缩放、平滑隐藏 Map2 HUD，并由剧情系统优先响应 `Esc`（仅用于关闭剧情记录，不弹暂停菜单）。

**AVG-003　视觉沿用 Map2 纸白设计语言，数据资产放 `Resources/AVG/`。**
对话框、名牌、右上按钮与剧情记录弹窗统一由 `AvgUiTheme`（纸白 + 2px `PixelOutline` + `PixelShadow` + `DynamicFontGuard`）生成，脚本资产以 `AvgStorySequence`（`ScriptableObject`）存储。

**AVG-004　代码与现行脚本资产是事实来源。**
新增剧情步骤、立绘差分、CG 缩放或黑幕转场优先使用 `AvgStoryEditorWindow` 与 `AvgStorySequence` 现有指令，不手改场景大块 YAML。

---

## 1. 双托管模式与全局状态

| 模式 | 宿体 / 入口 | SortingOrder | `playOnStart` | `completionMode` | 结束行为 |
|---|---|---:|---|---|---|
| **独立场景** | `Assets/Scenes/avg player.unity`（`StoryTransitionController`） | `10` | `true` | `LoadTargetScene` | 设置 `GameSession.SelectedMapId = targetMapId`，经 `SceneTransitionOverlay.Play`（淡出 BGM `0.44s`）加载 `targetSceneName`（默认 `Map2`）；无转场组件时回退 `FadeOutAndLoad`（`0.35s`） |
| **局内叠层** | `AvgStoryPlayer.PlayInCurrentScene(sequence, onFinished)` / `GetOrCreateInScene()`（动态经 `AvgStoryPlayerFactory.CreateOverlayPlayer()` 构建，或预烘焙 `AvgPlayerOverlay.prefab`） | `1500` | `false` | `HideOverlay` | 无 CG 时隐藏不透明底幕（保留 `0.14` α 氛围暗幕透出 3D 棋盘）；播完 `0.28s` 淡出隐藏、重置槽位与 BGM，触发一次性回调与 `StoryFinished` 事件 |

- 静态状态：`AvgStoryPlayer.ActiveInstance` 与 `AvgStoryPlayer.IsAnyPlaying`（在 `SubsystemRegistration` 自动复位）。
- 独立场景开场先播 `IntroFadeOverlay` 黑屏淡入（`0.45s`）；未配置序列时自动回退加载 `Resources/AVG/story0`。

---

## 2. 脚本数据结构（`AvgStorySequence`）

资产创建菜单：`Assets → Create → Project Art of All → AVG Story Sequence`。

### 2.1 序列级参数

- **目标流程**：`targetSceneName`（默认 `"Map2"`）、`targetMapId`（默认 `"sweet-ring"`）、`useSceneTransitionOverlay`（默认 `true`）。
- **音画与播放**：`bgmClip`、`bgmVolume`（`0.55`）、`typewriterCharsPerSecond`（`34`）、`fastForwardCharsPerSecond`（`240`）、`fastForwardLineHoldSeconds`（`0.12`）、`fastForwardMotionScale`（`4.0`）、`dimInactiveSpeakers`（`true`）、`inactiveSpeakerBrightness`（`0.58`）。
- **步骤列表**：`List<AvgStoryStep> steps`。

### 2.2 单步指令（`AvgStoryStep`）与核心类型

| 组件 / 结构体 | 枚举 / 关键字段 | 说明 |
|---|---|---|
| 文本与配音 | `speakerName`、`speakerColor`、`dialogue`、`voiceOrSfxClip`、`autoAdvanceDelay` | `autoAdvanceDelay < 0` 等玩家输入；`>= 0` 在打字完成后延时自动推进 |
| 背景指令 | `backgroundAction`（`Keep / Show / Clear / SwapVariant`）、`backgroundTexture`、`backgroundTint`、`backgroundVariantFadeDuration`（`0.20s`）、`backgroundMotion` | `Show` 时旧 CG 自动保留到 `BackgroundBack` 做交叉叠化；`SwapVariant` 不打断当前运镜 |
| CG 局部缩放（`AvgCgRegionZoom`） | `enabled`、`continueFromCurrent`、`startRegion`、`endRegion`、`duration`（`2.8s`）、`ease`、`allowViewportEdgeGap` | 区域宽高下限 `0.1`，缩放夹在 `[1, 8]`；默认自动限制偏移防止露边 |
| 四向黑幕（`AvgBlackCurtainTransition`） | `action`（`Keep / SlideIn / SlideOut / WipeThrough`）、`direction` / `exitDirection`（`Left / Right / Top / Bottom`）、`duration`（`0.45s`）、`holdDuration`（`0.12s`）、`featherWidth`（`180`）、`deferVisualsUntilCovered` | `WipeThrough` 开启 `deferVisualsUntilCovered` 时，等黑幕完全遮盖瞬间再切换 CG 与立绘 |
| 立绘指令列表（`AvgCharacterDirective`） | `slot`（`Left / Center / Right`）、`action`（`Keep / Show / Hide / Move / SwapVariant`）、`portraitTexture`、`tint`、`flipX`、`forceReloadMotion`、`variantFadeDuration`（`0.16s`）、`baseOffset`、`baseScale`、`motion` | 同一可见贴图再次 `Show` 默认不重播入场动效（除非 `forceReloadMotion = true`） |
| 线性动效（`AvgLinearMotion`） | `enabled`、`duration`、`offsetFrom/To`、`scaleFrom/To`、`alphaFrom/To`、`ease`（`Linear / EaseOutCubic / EaseInOutSine`） | 通用位移/缩放/透明度补间 |

---

## 3. 播放控制、舞台与核心子模块

### 3.1 输入与状态机（`AvgStoryPlayer`）

- 当 `GlobalSettingsOverlay.IsOpen`、`SceneTransitionOverlay.IsActive` 或剧情日志打开时，自动暂停播放输入与计时。
- **推进 / 瞬间播完**：点击全屏 `AdvanceHitArea`、或按 `Space / Enter / KeypadEnter`；若当前仍在打字或动效/黑幕未播完，第一次按先 `CompleteCurrentPresentation()` 立刻定格，第二次按才推进到下一步或结束。
- **快进（Fast-Forward）**：点击右上快进键（双右向 `TriangleGraphic` 矢量图标，激活变战术黄）或按住 `LeftControl / RightControl`；打字加速至 `240 字/秒`、运镜加速 `4x`、句末停留 `0.12s` 自动下一句。
- **剧情记录（Log）**：点击右上 `LogButton`、按 `L` 或鼠标滚轮上滑（`mouseScrollDelta.y > 0.1`）打开 `AvgStoryLogView`（同时自动关闭快进开关）。
- **跳过（Skip）**：点击右上 `SkipButton` 立即关日志并走 `FinishAndTransition()`。

### 3.2 富文本打字机（`AvgTypewriterUtility`）

- `CountVisibleCharacters` 忽略 `<...>` 富文本标签；`SliceVisibleCharacters` 维护标签栈，在任意截断位置自动补齐闭合标签（`</tag>`），防止逐字输出时泄露裸标签源码。
- 句末续行三角徽标（28×18 战术黄底 + 下向 `TriangleGraphic`）以 `Sin(unscaledTime * 5) * 4px` 上下律动。

### 3.3 舞台槽位、说话人聚焦与黑幕层级

- **画布层级（`AvgStoryPlayerFactory`，1920×1080）**：
  1. `StageRoot`：`StageBackdrop` → `BackgroundStage`（`BackgroundBack` + `BackgroundFront`）→ `StageAtmosphereScrim` → `CharacterStage`（`RectMask2D` 内 3 个底对齐 `FitInParent` 槽位：左 `x 0.03–0.43`、中 `0.30–0.70`、右 `0.57–0.97`，`y 0.08–0.96`）；
  2. `StageCurtainOverlay`（`AvgCurtainTransitionView`，位于 `StageRoot` 正上方、严格在对话框与按钮下方，复用 `SceneTransitionOverlay` 的羽化纹理）；
  3. `AdvanceHitArea`（全屏推进热区）；
  4. `DialogueBox`（1640×236 底中 `y=28`、名牌 280×44、正文 27 号字与操作提示）；
  5. `TopRightControls`（3 个 72×72 Map2 右上角按钮，间距 20，偏移 `(-20,-20)`）；
  6. `LogOverlay`（`AvgStoryLogView`，1280×780 Map2 白卡滚动弹窗，每条带 5px 说话人色条，打开自动滚到底部）；
  7. `IntroFadeOverlay`（独立场景入场黑幕）。
- **说话人聚焦压暗**：`dimInactiveSpeakers = true` 时，当前说话槽位保持 `1.0` 亮度、非说话槽位以 `4.5/s` 平滑压暗至 `0.58`；无名旁白时全体微压暗至 `0.88`。

---

## 4. 编辑器工具与烘焙校验

### 4.1 可视化剧情编辑器（`AvgStoryEditorWindow`）

- 菜单：`Tools/Project Art of All/AVG Story Editor`（或在 `AvgStorySequence` Inspector 顶部点击打开；`Ctrl+S` 保存；支持一键新建 `Assets/Resources/AVG/story*.asset`）。
- **双页签**：
  1. `StepByStep`（逐幕编辑）：左侧 310px 步骤列表（增/复制/上移/下移/删）+ 右侧详情，内置**跨步舞台状态模拟**（实时显示各槽位继承/入场/变更/退场状态与 CG 来源步）、同目录差分贴图快选、**鼠标拖拽交互式 CG 缩放取景器**（与运行时共用 `AvgStageSlotView.EvaluateRegionFrame` 算法）及四向黑幕/立绘预设。
  2. `BatchScript`（批量剧本）：按行编写 `角色名：台词` / `旁白：台词`，回写时自动保留同索引步骤上已调好的 CG、缩放、立绘与音效配置。

### 4.2 场景烘焙与离线预览（`BakeStoryTransitionScene`）

| 菜单（`Tools/Project Art of All/`） | 用途 |
|---|---|
| `Bake Avg Player Scene` | 确保 `story0.asset`、烘焙 `Assets/Scenes/avg player.unity`、刷新 `AvgPlayerOverlay.prefab`、维护 `EditorBuildSettings`（并移除旧 `StoryTransition.unity`） |
| `Create Avg Player Overlay Prefab` | 单独生成/更新 `Assets/Resources/AVG/AvgPlayerOverlay.prefab` |
| `Add Avg Player To Map2` | 将叠层播放器预制体挂入 `Map2.unity`（`playOnStart = false`, `HideOverlay`） |
| `Validate & Preview Avg Player`（批处理 `BakeAndVerifyBatch`） | 烘焙校验并离线渲染 4 张 1920×1080 预览图：`_tmp/avg-step1-cg-narration.png`、`_tmp/avg-step2-two-standees.png`、`_tmp/avg-step3-log-open.png`、`_tmp/avg-step4-fastforward.png` |

---

## 5. 与游戏主流程的衔接现状

- **主菜单 → 开场剧情 → Map2**：点击开始菜单「新游戏」触发 `LeftMenuColumn.BeginAvgStoryTransition()` 加载 `avg player` 场景，播放现行 11 步序幕资产 `Assets/Resources/AVG/story0.asset`（配图 `Assets/Resources/AVG/st0-cg1.png`，说话人「容器」与旁白），播完或跳过后转入 `Map2`（`sweet-ring`）。
- **Map2 局内联动**：`BoardGameplayController`（等待开场演出及阻塞回合更新）、`BoardHudController`（平滑收放 HUD 与 Esc 优先关日志）与 `BoardCameraController`（屏蔽拖拽缩放）均已接入 `AvgStoryPlayer.IsAnyPlaying`。
- **当前资产状态备注**：`Map2.unity` 当前未预烘焙 `AvgPlayerOverlay` 节点，`Assets/Resources/AVG/AvgPlayerOverlay.prefab` 也尚未常驻磁盘；局内调用 `AvgStoryPlayer.PlayInCurrentScene()` 时会走 `AvgStoryPlayerFactory.CreateOverlayPlayer()` 动态创建。

---

## 6. 验收

- 修改 AVG 运行时或编辑器脚本：跑 `UICompileCheck` + `EditorCompileCheck`（0 警告 0 错误）及真实 Unity 批处理编译。
- 修改剧情布局或演出逻辑：运行 `BakeStoryTransitionScene.BakeAndVerifyBatch` 并核对 `_tmp/avg-step{1..4}-*.png` 4 张离线渲染图。
- 端到端链路验证（Play Mode）：`StartMenu` → 点击「新游戏」→ `avg player` 正常播放 `story0`（推进/快进/日志/跳过/黑幕/CG 缩放）→ 平滑转场进入 `Map2` 且开局棋盘升起与 HUD 正常。
