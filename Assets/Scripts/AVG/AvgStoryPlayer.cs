using System;
using System.Collections;
using System.Collections.Generic;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectArtOfAll.AVG
{
    public enum AvgCompletionMode
    {
        Auto = 0,
        LoadTargetScene = 1,
        HideOverlay = 2
    }

    /// <summary>
    /// 平面 AVG 播放器核心控制器：
    /// 支持背景 CG 交叉淡入与线性运镜、多槽位立绘展示与线性位移动画、
    /// 屏幕下方文本框逐字显示、文本 Log 回看、按住/切换快进（Fast-Forward）与直接跳过（Skip）。
    /// 既可作为独立过渡场景（avg player.unity）运行，也可在 Map2 等对局场景内作为覆盖层启用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvgStoryPlayer : MonoBehaviour
    {
        private const string FallbackStoryResourcePath = "AVG/story0";
        private const float IntroFadeSeconds = 0.45f;
        private const float ExitFadeSeconds = 0.35f;
        private const float OverlayFadeSeconds = 0.28f;

        [Header("剧本资源与模式")]
        [SerializeField] private AvgStorySequence storySequence;
        [SerializeField] private bool playOnStart = true;
        [SerializeField] private AvgCompletionMode completionMode = AvgCompletionMode.Auto;
        [SerializeField] private bool hideBackdropWhenNoCg;
        [SerializeField] private bool hideCanvasWhenInactive;

        [Header("舞台与背景 CG")]
        [SerializeField] private GameObject canvasRoot;
        [SerializeField] private GameObject stageBackdropObject;
        [SerializeField] private GameObject stageAtmosphereScrimObject;
        [SerializeField] private AvgCurtainTransitionView curtainTransition;
        [SerializeField] private CanvasGroup introFadeGroup;
        [SerializeField] private AvgStageSlotView backgroundBack;
        [SerializeField] private AvgStageSlotView backgroundFront;

        [Header("角色立绘槽位（顺序：Left, Center, Right）")]
        [SerializeField] private AvgStageSlotView[] characterSlots = new AvgStageSlotView[3];

        [Header("下方文本框")]
        [SerializeField] private RectTransform dialogueBoxRect;
        [SerializeField] private UnityEngine.UI.Image dialogueLeftAccent;
        [SerializeField] private GameObject namePlateRoot;
        [SerializeField] private UnityEngine.UI.Image namePlateAccent;
        [SerializeField] private UnityEngine.UI.Text nameText;
        [SerializeField] private UnityEngine.UI.Text dialogueText;
        [SerializeField] private RectTransform continueIndicator;
        [SerializeField] private UnityEngine.UI.Text hintText;

        [Header("交互与控制按钮")]
        [SerializeField] private UnityEngine.UI.Button advanceHitArea;
        [SerializeField] private UnityEngine.UI.Button logButton;
        [SerializeField] private UnityEngine.UI.Button fastForwardButton;
        [SerializeField] private UnityEngine.UI.Image fastForwardBackground;
        [SerializeField] private UnityEngine.UI.Text fastForwardLabel;
        [SerializeField] private UnityEngine.UI.Button skipButton;
        [SerializeField] private AvgStoryLogView logView;

        [Header("音频")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;

        private readonly List<AvgLogEntry> logEntries = new List<AvgLogEntry>();
        private readonly string[] slotSpeakerNames = new string[3];

        private int currentStepIndex = -1;
        private string fullDialogue = string.Empty;
        private int totalVisibleChars;
        private float revealedCharsFloat;
        private bool isTyping;
        private float lineCompletedElapsed;
        private bool fastForwardToggled;
        private bool isTransitioningOut;
        private bool isPlaying;
        private bool introFadeActive;
        private float introFadeElapsed;
        private CanvasGroup overlayCanvasGroup;
        private Coroutine overlayFadeCoroutine;
        private Vector2 continueBasePos;
        private bool continueBasePosCached;
        private Action oneShotFinishedCallback;

        public static AvgStoryPlayer ActiveInstance { get; private set; }
        public static bool IsAnyPlaying =>
            ActiveInstance != null && ActiveInstance.IsOverlayActive;

        public event Action StoryFinished;

        public AvgStorySequence StorySequence => storySequence;
        public RectTransform DialogueBoxRect => dialogueBoxRect;
        public UnityEngine.UI.Text HintText => hintText;
        public int CurrentStepIndex => currentStepIndex;
        public int TotalSteps => storySequence != null && storySequence.Steps != null
            ? storySequence.Steps.Count
            : 0;
        public bool IsTyping => isTyping;
        public bool IsOverlayActive =>
            (canvasRoot == null || canvasRoot.activeInHierarchy) &&
            (isPlaying || isTransitioningOut || IsLogOpen);
        public bool IsFinished => isTransitioningOut || (!isPlaying && currentStepIndex >= TotalSteps);
        public bool IsLogOpen => logView != null && logView.IsOpen;
        public bool IsFastForwardActive =>
            fastForwardToggled || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        public IReadOnlyList<AvgLogEntry> LogEntries => logEntries;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveInstance = null;
        }

        public static AvgStoryPlayer GetOrCreateInScene()
        {
            AvgStoryPlayer existing = FindObjectOfType<AvgStoryPlayer>(true);
            if (existing != null)
            {
                return existing;
            }

            return AvgStoryPlayerFactory.CreateOverlayPlayer();
        }

        public static AvgStoryPlayer PlayInCurrentScene(
            AvgStorySequence sequence,
            Action onFinished = null)
        {
            AvgStoryPlayer player = GetOrCreateInScene();
            if (player == null)
            {
                return null;
            }

            // 若上一轮淡出尚未结束时重入播放，先释放前一次回调，避免调用方协程永久挂起。
            Action previousCallback = player.oneShotFinishedCallback;
            player.oneShotFinishedCallback = null;
            previousCallback?.Invoke();

            player.oneShotFinishedCallback = onFinished;
            player.PlaySequence(sequence);
            return player;
        }

        public void ConfigureComponents(
            AvgStorySequence sequence,
            bool startOnAwakePlay,
            AvgCompletionMode mode,
            bool hideBackdropNoCg,
            bool hideCanvasInactive,
            GameObject canvasObject,
            GameObject backdropObject,
            GameObject atmosphereScrimObject,
            CanvasGroup fadeGroup,
            AvgStageSlotView bgBackSlot,
            AvgStageSlotView bgFrontSlot,
            AvgStageSlotView[] charSlots,
            RectTransform dlgBoxRect,
            UnityEngine.UI.Image dlgLeftAccent,
            GameObject plateRoot,
            UnityEngine.UI.Image plateAccent,
            UnityEngine.UI.Text speakerNameText,
            UnityEngine.UI.Text dlgText,
            RectTransform continueRect,
            UnityEngine.UI.Text hint,
            UnityEngine.UI.Button hitArea,
            UnityEngine.UI.Button logBtn,
            UnityEngine.UI.Button ffBtn,
            UnityEngine.UI.Image ffBg,
            UnityEngine.UI.Text ffLabel,
            UnityEngine.UI.Button skipBtn,
            AvgStoryLogView logOverlayView,
            AudioSource bgm,
            AudioSource sfx,
            AvgCurtainTransitionView curtain = null)
        {
            storySequence = sequence;
            playOnStart = startOnAwakePlay;
            completionMode = mode;
            hideBackdropWhenNoCg = hideBackdropNoCg;
            hideCanvasWhenInactive = hideCanvasInactive;
            canvasRoot = canvasObject;
            stageBackdropObject = backdropObject;
            stageAtmosphereScrimObject = atmosphereScrimObject;
            introFadeGroup = fadeGroup;
            backgroundBack = bgBackSlot;
            backgroundFront = bgFrontSlot;
            characterSlots = charSlots ?? new AvgStageSlotView[3];
            dialogueBoxRect = dlgBoxRect;
            dialogueLeftAccent = dlgLeftAccent;
            namePlateRoot = plateRoot;
            namePlateAccent = plateAccent;
            nameText = speakerNameText;
            dialogueText = dlgText;
            continueIndicator = continueRect;
            hintText = hint;
            advanceHitArea = hitArea;
            logButton = logBtn;
            fastForwardButton = ffBtn;
            fastForwardBackground = ffBg;
            fastForwardLabel = ffLabel;
            skipButton = skipBtn;
            logView = logOverlayView;
            bgmSource = bgm;
            sfxSource = sfx;
            curtainTransition = curtain;
        }

        private void Awake()
        {
            ResolveSceneReferencesIfNeeded();
            EnsureMap2WhiteStyle();
            WireUiCallbacks();
            if (continueIndicator != null)
            {
                continueBasePos = continueIndicator.anchoredPosition;
                continueBasePosCached = true;
            }

            if (hideCanvasWhenInactive && !playOnStart && canvasRoot != null)
            {
                canvasRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        private void Start()
        {
            if (!playOnStart)
            {
                return;
            }

            if (storySequence == null)
            {
                storySequence = Resources.Load<AvgStorySequence>(FallbackStoryResourcePath);
            }

            PlaySequence(storySequence);
        }

        private void Update()
        {
            if (introFadeActive && introFadeGroup != null)
            {
                introFadeElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(introFadeElapsed / IntroFadeSeconds);
                introFadeGroup.alpha = 1f - t;
                if (t >= 1f)
                {
                    introFadeGroup.alpha = 0f;
                    introFadeGroup.blocksRaycasts = false;
                    introFadeGroup.gameObject.SetActive(false);
                    introFadeActive = false;
                }
            }

            if (isTransitioningOut || !isPlaying || storySequence == null)
            {
                return;
            }

            if (GlobalSettingsOverlay.IsOpen || SceneTransitionOverlay.IsActive)
            {
                return;
            }

            HandleHotkeys();

            if (IsLogOpen)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            bool fastForward = IsFastForwardActive;
            float motionMultiplier = fastForward
                ? Mathf.Max(1f, storySequence.FastForwardMotionScale)
                : 1f;

            TickStageSlots(dt, motionMultiplier);
            TickTypewriterAndAutoAdvance(dt, fastForward);
            TickContinueIndicator();
        }

        public void PlaySequence(AvgStorySequence sequence)
        {
            ResolveSceneReferencesIfNeeded();
            if (overlayFadeCoroutine != null)
            {
                StopCoroutine(overlayFadeCoroutine);
                overlayFadeCoroutine = null;
            }

            if (canvasRoot != null && !canvasRoot.activeSelf)
            {
                canvasRoot.SetActive(true);
            }

            if (overlayCanvasGroup != null)
            {
                overlayCanvasGroup.blocksRaycasts = true;
                overlayCanvasGroup.interactable = true;
            }

            ActiveInstance = this;
            storySequence = sequence;
            logEntries.Clear();
            currentStepIndex = -1;
            isTransitioningOut = false;
            fastForwardToggled = false;
            UpdateFastForwardVisual();

            if (backgroundBack != null)
            {
                backgroundBack.SetImmediateHidden();
            }

            if (backgroundFront != null)
            {
                backgroundFront.SetImmediateHidden();
            }

            if (curtainTransition != null)
            {
                curtainTransition.ResetImmediate();
            }

            UpdateStageBackdropVisibility(hasBackgroundCg: false);

            for (int index = 0; index < characterSlots.Length; index++)
            {
                slotSpeakerNames[index] = string.Empty;
                if (characterSlots[index] != null)
                {
                    characterSlots[index].SetImmediateHidden();
                }
            }

            if (introFadeGroup != null)
            {
                if (ShouldLoadTargetSceneOnComplete())
                {
                    if (overlayCanvasGroup != null)
                    {
                        overlayCanvasGroup.alpha = 1f;
                    }

                    introFadeGroup.gameObject.SetActive(true);
                    introFadeGroup.alpha = 1f;
                    introFadeGroup.blocksRaycasts = false;
                    introFadeActive = true;
                    introFadeElapsed = 0f;
                }
                else
                {
                    CompleteIntroFadeImmediate();
                    if (overlayCanvasGroup != null)
                    {
                        overlayCanvasGroup.alpha = 0f;
                        overlayFadeCoroutine = StartCoroutine(
                            FadeOverlayGroup(0f, 1f, OverlayFadeSeconds, deactivateOnComplete: false));
                    }
                }
            }
            else if (!ShouldLoadTargetSceneOnComplete() && overlayCanvasGroup != null)
            {
                overlayCanvasGroup.alpha = 0f;
                overlayFadeCoroutine = StartCoroutine(
                    FadeOverlayGroup(0f, 1f, OverlayFadeSeconds, deactivateOnComplete: false));
            }

            if (storySequence == null || storySequence.Steps == null || storySequence.Steps.Count == 0)
            {
                Debug.LogWarning("[AVG] StorySequence is empty; completing immediately.");
                isPlaying = false;
                FinishAndTransition();
                return;
            }

            StartBgmIfConfigured();
            isPlaying = true;
            ShowStep(0);
        }

        /// <summary>
        /// 点击画面或按推进键时调用：打字/动画未完成则先补全当前句，否则切到下一句或结束转场。
        /// </summary>
        public void AdvanceOrComplete()
        {
            if (isTransitioningOut || !isPlaying || IsLogOpen || SceneTransitionOverlay.IsActive)
            {
                return;
            }

            if (isTyping || HasRunningAnimations())
            {
                CompleteCurrentPresentation();
                return;
            }

            AdvanceToNextStep();
        }

        public void ToggleFastForward()
        {
            SetFastForward(!fastForwardToggled);
        }

        public void SetFastForward(bool enabled)
        {
            fastForwardToggled = enabled;
            UpdateFastForwardVisual();
        }

        public void OpenLog()
        {
            if (logView == null || isTransitioningOut)
            {
                return;
            }

            fastForwardToggled = false;
            UpdateFastForwardVisual();
            logView.Show(logEntries);
        }

        public void CloseLog()
        {
            if (logView != null)
            {
                logView.Hide();
            }
        }

        /// <summary>
        /// 强制立即收起 AVG 叠层（例如联机房主断线时），不触发结束回调以免驱动已中止的局内流程。
        /// </summary>
        public void ForceCloseImmediate()
        {
            StopAllCoroutines();
            overlayFadeCoroutine = null;
            oneShotFinishedCallback = null;
            isPlaying = false;
            isTransitioningOut = false;
            isTyping = false;
            fastForwardToggled = false;
            introFadeActive = false;
            if (logView != null)
            {
                logView.Hide();
            }

            if (introFadeGroup != null)
            {
                introFadeGroup.gameObject.SetActive(false);
            }

            FinalizeOverlayHidden();
        }

        public void ToggleLog()
        {
            if (SceneTransitionOverlay.IsActive)
            {
                return;
            }

            if (IsLogOpen)
            {
                CloseLog();
            }
            else
            {
                OpenLog();
            }
        }

        /// <summary>跳过整段 AVG 剧情，直接进入目标场景（默认 Map2）。</summary>
        public void SkipStory()
        {
            if (isTransitioningOut || SceneTransitionOverlay.IsActive)
            {
                return;
            }

            CloseLog();
            FinishAndTransition();
        }

        public void CompleteIntroFadeImmediate()
        {
            introFadeActive = false;
            introFadeElapsed = IntroFadeSeconds;
            if (introFadeGroup != null)
            {
                introFadeGroup.alpha = 0f;
                introFadeGroup.blocksRaycasts = false;
                introFadeGroup.gameObject.SetActive(false);
            }
        }

        private void EnsureMap2WhiteStyle()
        {
            if (dialogueBoxRect != null)
            {
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "DropShadow");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "Background");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "TopRule");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "BottomRule");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "LeftRule");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "RightRule");
                AvgUiTheme.DestroyChildIfPresent(dialogueBoxRect, "HeaderBar");
                AvgUiTheme.ApplyWhiteCardStyle(
                    dialogueBoxRect.gameObject,
                    AvgUiTheme.PureWhite,
                    raycastTarget: false);

                if (dialogueLeftAccent == null)
                {
                    Transform existingStrip = dialogueBoxRect.Find("LeftAccentStrip");
                    if (existingStrip != null)
                    {
                        dialogueLeftAccent = existingStrip.GetComponent<UnityEngine.UI.Image>();
                    }
                    else
                    {
                        GameObject stripObj = new GameObject(
                            "LeftAccentStrip",
                            typeof(RectTransform),
                            typeof(UnityEngine.UI.Image));
                        stripObj.transform.SetParent(dialogueBoxRect, false);
                        RectTransform stripRect = stripObj.GetComponent<RectTransform>();
                        stripRect.anchorMin = new Vector2(0f, 0f);
                        stripRect.anchorMax = new Vector2(0f, 1f);
                        stripRect.offsetMin = Vector2.zero;
                        stripRect.offsetMax = new Vector2(6f, 0f);
                        dialogueLeftAccent = stripObj.GetComponent<UnityEngine.UI.Image>();
                        dialogueLeftAccent.raycastTarget = false;
                    }
                }
                else
                {
                    dialogueLeftAccent.rectTransform.offsetMax = new Vector2(6f, 0f);
                }
            }

            if (namePlateRoot != null)
            {
                AvgUiTheme.DestroyChildIfPresent(namePlateRoot.transform, "PlateTopRule");
                AvgUiTheme.ApplyWhiteCardStyle(
                    namePlateRoot,
                    AvgUiTheme.PureWhite,
                    raycastTarget: false);

                if (namePlateRoot.transform is RectTransform plateRect)
                {
                    plateRect.anchorMin = new Vector2(0f, 1f);
                    plateRect.anchorMax = new Vector2(0f, 1f);
                    plateRect.pivot = new Vector2(0f, 0f);
                    plateRect.anchoredPosition = new Vector2(0f, 10f);
                    plateRect.sizeDelta = new Vector2(280f, 44f);
                }
            }

            if (nameText != null)
            {
                nameText.color = AvgUiTheme.InkBlack;
            }

            if (dialogueText != null)
            {
                dialogueText.color = AvgUiTheme.InkBlack;
                dialogueText.rectTransform.offsetMin = new Vector2(44f, 48f);
                dialogueText.rectTransform.offsetMax = new Vector2(-44f, -26f);
            }

            if (hintText != null)
            {
                hintText.color = AvgUiTheme.MutedGray;
            }

            if (continueIndicator != null)
            {
                ProjectArtOfAll.Board.TriangleGraphic directTri =
                    continueIndicator.GetComponent<ProjectArtOfAll.Board.TriangleGraphic>();
                if (directTri != null)
                {
                    directTri.color = AvgUiTheme.InkBlack;
                }
            }

            ApplySquareControlButtonStyle(logButton, "Log", 18);
            ApplySquareControlButtonStyle(fastForwardButton, string.Empty, 26);
            EnsureFastForwardVectorIcon(fastForwardButton);
            ApplySquareControlButtonStyle(skipButton, "Skip", 18);

            if (logButton != null && logButton.transform.parent is RectTransform controlsBar)
            {
                controlsBar.anchoredPosition = new Vector2(-20f, -20f);
                controlsBar.sizeDelta = new Vector2(256f, 72f);
                HorizontalLayoutGroup layout = controlsBar.GetComponent<HorizontalLayoutGroup>();
                if (layout != null)
                {
                    layout.spacing = 20f;
                    layout.childControlWidth = false;
                    layout.childControlHeight = true;
                    layout.childForceExpandWidth = false;
                    layout.childForceExpandHeight = true;
                }
            }

            UpdateFastForwardVisual();

            if (logView != null)
            {
                logView.ApplyMap2WhiteStyle();
            }
        }

        private static void ApplySquareControlButtonStyle(
            UnityEngine.UI.Button button,
            string labelText,
            int fontSize)
        {
            if (button == null)
            {
                return;
            }

            AvgUiTheme.DestroyChildIfPresent(button.transform, "TopAccent");
            AvgUiTheme.ApplyMap2CornerButtonStyle(
                button.gameObject,
                AvgUiTheme.PureWhite);

            RectTransform rect = button.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.sizeDelta = new Vector2(72f, 72f);
            }

            LayoutElement element = button.GetComponent<LayoutElement>();
            if (element != null)
            {
                element.preferredWidth = 72f;
                element.preferredHeight = 72f;
            }

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 0.94f, 0.96f, 1f);
            colors.pressedColor = new Color(0.84f, 0.86f, 0.89f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            UnityEngine.UI.Text label = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (label != null)
            {
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
                label.color = AvgUiTheme.InkBlack;
                label.text = labelText;
                label.fontSize = fontSize;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleCenter;
                label.gameObject.SetActive(!string.IsNullOrEmpty(labelText));
            }
        }

        private static void EnsureFastForwardVectorIcon(UnityEngine.UI.Button button)
        {
            if (button == null)
            {
                return;
            }

            Transform existing = button.transform.Find("FastForwardIcon");
            if (existing == null)
            {
                GameObject iconRoot = new GameObject("FastForwardIcon", typeof(RectTransform));
                iconRoot.transform.SetParent(button.transform, false);
                existing = iconRoot.transform;
            }

            RectTransform iconRect = existing as RectTransform;
            if (iconRect != null)
            {
                iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = Vector2.zero;
                iconRect.sizeDelta = new Vector2(36f, 28f);
            }

            const float triangleHeight = 28f;
            const float triangleDepth = 18f;
            EnsureRightTriangle(existing, "Tri_0", -triangleDepth * 0.5f, triangleHeight, triangleDepth);
            EnsureRightTriangle(existing, "Tri_1", triangleDepth * 0.5f, triangleHeight, triangleDepth);
        }

        private static void EnsureRightTriangle(
            Transform parent,
            string name,
            float offsetX,
            float visualHeight,
            float visualWidth)
        {
            Transform child = parent.Find(name);
            GameObject triObj;
            if (child == null)
            {
                triObj = new GameObject(
                    name,
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(ProjectArtOfAll.Board.TriangleGraphic));
                triObj.transform.SetParent(parent, false);
            }
            else
            {
                triObj = child.gameObject;
            }

            RectTransform rect = triObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(offsetX, 0f);
            rect.sizeDelta = new Vector2(visualHeight, visualWidth);
            rect.localRotation = Quaternion.Euler(0f, 0f, -90f);

            ProjectArtOfAll.Board.TriangleGraphic tri =
                triObj.GetComponent<ProjectArtOfAll.Board.TriangleGraphic>();
            if (tri != null)
            {
                tri.color = AvgUiTheme.InkBlack;
                tri.SetPointUp(true);
                tri.raycastTarget = false;
            }
        }

        private void WireUiCallbacks()
        {
            if (advanceHitArea != null)
            {
                advanceHitArea.onClick.RemoveAllListeners();
                advanceHitArea.onClick.AddListener(AdvanceOrComplete);
            }

            if (logButton != null)
            {
                logButton.onClick.RemoveAllListeners();
                logButton.onClick.AddListener(ToggleLog);
            }

            if (fastForwardButton != null)
            {
                fastForwardButton.onClick.RemoveAllListeners();
                fastForwardButton.onClick.AddListener(ToggleFastForward);
            }

            if (skipButton != null)
            {
                skipButton.onClick.RemoveAllListeners();
                skipButton.onClick.AddListener(SkipStory);
            }

            if (logView != null)
            {
                logView.InitializeRuntime(AvgUiTheme.GetFont(), null);
            }
        }

        private void HandleHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && IsLogOpen)
            {
                CloseLog();
                return;
            }

            if (Input.GetKeyDown(KeyCode.L))
            {
                ToggleLog();
                return;
            }

            if (IsLogOpen)
            {
                return;
            }

            if (Input.mouseScrollDelta.y > 0.1f)
            {
                OpenLog();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                AdvanceOrComplete();
            }
        }

        private void TickStageSlots(float dt, float motionMultiplier)
        {
            if (backgroundBack != null)
            {
                backgroundBack.Tick(dt, motionMultiplier);
            }

            if (backgroundFront != null)
            {
                backgroundFront.Tick(dt, motionMultiplier);
            }

            for (int index = 0; index < characterSlots.Length; index++)
            {
                if (characterSlots[index] != null)
                {
                    characterSlots[index].Tick(dt, motionMultiplier);
                }
            }

            if (curtainTransition != null)
            {
                curtainTransition.Tick(dt, motionMultiplier);
            }
        }

        private void TickTypewriterAndAutoAdvance(float dt, bool fastForward)
        {
            UpdateFastForwardVisual();

            if (isTyping)
            {
                float cps = fastForward
                    ? storySequence.FastForwardCharsPerSecond
                    : storySequence.TypewriterCharsPerSecond;
                revealedCharsFloat += dt * Mathf.Max(1f, cps);

                int targetChars = Mathf.Min(totalVisibleChars, Mathf.FloorToInt(revealedCharsFloat));
                ApplyVisibleCharacterCount(targetChars);
                if (targetChars >= totalVisibleChars)
                {
                    isTyping = false;
                    lineCompletedElapsed = 0f;
                    SetContinueIndicatorVisible(true);
                }

                return;
            }

            lineCompletedElapsed += dt;
            if (fastForward)
            {
                if (lineCompletedElapsed >= storySequence.FastForwardLineHoldSeconds)
                {
                    AdvanceToNextStep();
                }

                return;
            }

            AvgStoryStep step = GetCurrentStep();
            if (step != null && step.autoAdvanceDelay >= 0f && lineCompletedElapsed >= step.autoAdvanceDelay)
            {
                AdvanceToNextStep();
            }
        }

        private void TickContinueIndicator()
        {
            if (continueIndicator == null || !continueIndicator.gameObject.activeSelf || !continueBasePosCached)
            {
                return;
            }

            float bob = Mathf.Sin(Time.unscaledTime * 5f) * 4f;
            continueIndicator.anchoredPosition = continueBasePos + new Vector2(0f, bob);
        }

        private AvgStoryStep GetCurrentStep()
        {
            if (storySequence == null ||
                storySequence.Steps == null ||
                currentStepIndex < 0 ||
                currentStepIndex >= storySequence.Steps.Count)
            {
                return null;
            }

            return storySequence.Steps[currentStepIndex];
        }

        private void ShowStep(int stepIndex)
        {
            if (storySequence == null || storySequence.Steps == null || stepIndex >= storySequence.Steps.Count)
            {
                FinishAndTransition();
                return;
            }

            currentStepIndex = stepIndex;
            AvgStoryStep step = storySequence.Steps[stepIndex];

            bool deferVisuals = curtainTransition != null &&
                                step.blackCurtain.action == AvgCurtainAction.WipeThrough &&
                                step.blackCurtain.deferVisualsUntilCovered;

            if (curtainTransition != null)
            {
                curtainTransition.Play(
                    step.blackCurtain,
                    deferVisuals
                        ? () =>
                        {
                            ApplyBackgroundDirective(step);
                            ApplyCharacterDirectives(step);
                        }
                        : null);
            }

            if (!deferVisuals)
            {
                ApplyBackgroundDirective(step);
                ApplyCharacterDirectives(step);
            }

            ApplySpeakerAndDialogue(step);
            PlayStepSfx(step);

            logEntries.Add(new AvgLogEntry(step.speakerName, step.speakerColor, step.dialogue));
        }

        private void ApplyBackgroundDirective(AvgStoryStep step)
        {
            if (backgroundFront == null)
            {
                return;
            }

            if (step.backgroundAction == AvgBackgroundAction.Clear)
            {
                if (backgroundBack != null)
                {
                    backgroundBack.SetImmediateHidden();
                }

                backgroundFront.Hide(step.backgroundMotion);
                UpdateStageBackdropVisibility(hasBackgroundCg: false);
                return;
            }

            if (step.backgroundAction == AvgBackgroundAction.Keep ||
                step.backgroundAction == AvgBackgroundAction.SwapVariant)
            {
                if (step.backgroundAction == AvgBackgroundAction.SwapVariant)
                {
                    UpdateStageBackdropVisibility(
                        hasBackgroundCg: step.backgroundTexture != null || backgroundFront.IsVisible);
                    Color swapTint = step.backgroundTint.a > 0.01f
                        ? step.backgroundTint
                        : backgroundFront.CurrentTint;
                    backgroundFront.SwapVariant(
                        step.backgroundTexture,
                        swapTint,
                        flipX: false,
                        step.backgroundVariantFadeDuration);
                }

                if (step.cgRegionZoom.enabled &&
                    backgroundFront.IsVisible &&
                    backgroundFront.CurrentTexture != null)
                {
                    AvgLinearMotion zoomMotion = AvgStageSlotView.BuildRegionZoomMotion(
                        backgroundFront.CurrentTexture,
                        GetBackgroundStageSize(),
                        step.cgRegionZoom,
                        hasPreviousView: true,
                        backgroundFront.CurrentOffset,
                        backgroundFront.CurrentScale);
                    Color keepTint = step.backgroundTint.a > 0.01f
                        ? step.backgroundTint
                        : backgroundFront.CurrentTint;
                    backgroundFront.MoveTo(
                        Vector2.zero,
                        Vector2.one,
                        keepTint,
                        flipX: false,
                        zoomMotion);
                }

                return;
            }

            if (step.backgroundAction != AvgBackgroundAction.Show)
            {
                return;
            }

            UpdateStageBackdropVisibility(hasBackgroundCg: step.backgroundTexture != null);

            Color tint = step.backgroundTint.a > 0.01f ? step.backgroundTint : Color.white;
            bool sameVisibleCg = backgroundFront.IsVisible &&
                                 backgroundFront.CurrentTexture == step.backgroundTexture &&
                                 step.backgroundTexture != null;

            if (step.cgRegionZoom.enabled)
            {
                AvgLinearMotion zoomMotion = AvgStageSlotView.BuildRegionZoomMotion(
                    step.backgroundTexture,
                    GetBackgroundStageSize(),
                    step.cgRegionZoom,
                    hasPreviousView: sameVisibleCg,
                    backgroundFront.CurrentOffset,
                    backgroundFront.CurrentScale);

                if (sameVisibleCg && step.cgRegionZoom.continueFromCurrent)
                {
                    backgroundFront.MoveTo(
                        Vector2.zero,
                        Vector2.one,
                        tint,
                        flipX: false,
                        zoomMotion);
                    return;
                }

                if (backgroundBack != null && backgroundFront.IsVisible && backgroundFront.CurrentTexture != null)
                {
                    backgroundBack.Show(
                        backgroundFront.CurrentTexture,
                        Color.white,
                        false,
                        Vector2.zero,
                        Vector2.one,
                        new AvgLinearMotion { enabled = false, alphaTo = 1f });
                }

                backgroundFront.Show(
                    step.backgroundTexture,
                    tint,
                    false,
                    Vector2.zero,
                    Vector2.one,
                    zoomMotion);
                return;
            }

            if (backgroundBack != null && backgroundFront.IsVisible && backgroundFront.CurrentTexture != null)
            {
                backgroundBack.Show(
                    backgroundFront.CurrentTexture,
                    Color.white,
                    false,
                    Vector2.zero,
                    Vector2.one,
                    new AvgLinearMotion { enabled = false, alphaTo = 1f });
            }

            backgroundFront.Show(
                step.backgroundTexture,
                tint,
                false,
                Vector2.zero,
                Vector2.one,
                step.backgroundMotion);
        }

        private Vector2 GetBackgroundStageSize()
        {
            if (backgroundFront != null && backgroundFront.transform.parent is RectTransform stageRect)
            {
                Vector2 size = stageRect.rect.size;
                if (size.x > 10f && size.y > 10f)
                {
                    return size;
                }
            }

            return new Vector2(AvgStoryPlayerFactory.ReferenceWidth, AvgStoryPlayerFactory.ReferenceHeight);
        }

        private void ResolveSceneReferencesIfNeeded()
        {
            if (canvasRoot == null)
            {
                Canvas canvas = GetComponentInChildren<Canvas>(true);
                if (canvas != null)
                {
                    canvasRoot = canvas.gameObject;
                }
            }

            if (canvasRoot != null)
            {
                overlayCanvasGroup = canvasRoot.GetComponent<CanvasGroup>();
                if (overlayCanvasGroup == null && !ShouldLoadTargetSceneOnComplete())
                {
                    overlayCanvasGroup = canvasRoot.AddComponent<CanvasGroup>();
                }

                if (stageBackdropObject == null)
                {
                    Transform backdrop = canvasRoot.transform.Find("StageRoot/StageBackdrop");
                    if (backdrop != null)
                    {
                        stageBackdropObject = backdrop.gameObject;
                    }
                }

                if (stageAtmosphereScrimObject == null)
                {
                    Transform scrim = canvasRoot.transform.Find("StageRoot/StageAtmosphereScrim");
                    if (scrim != null)
                    {
                        stageAtmosphereScrimObject = scrim.gameObject;
                    }
                }

                if (curtainTransition == null)
                {
                    Transform existingCurtain = canvasRoot.transform.Find("StageCurtainOverlay");
                    if (existingCurtain != null)
                    {
                        curtainTransition = existingCurtain.GetComponent<AvgCurtainTransitionView>();
                    }
                    else
                    {
                        Transform stageRoot = canvasRoot.transform.Find("StageRoot");
                        int insertIdx = stageRoot != null ? stageRoot.GetSiblingIndex() + 1 : 1;
                        curtainTransition = AvgCurtainTransitionView.BuildUnderCanvas(
                            canvasRoot.transform,
                            insertIdx);
                    }
                }
            }
        }

        private void UpdateStageBackdropVisibility(bool hasBackgroundCg)
        {
            if (stageBackdropObject != null)
            {
                bool showBackdrop = !hideBackdropWhenNoCg || hasBackgroundCg;
                stageBackdropObject.SetActive(showBackdrop);
            }

            if (stageAtmosphereScrimObject != null)
            {
                UnityEngine.UI.Image scrim = stageAtmosphereScrimObject.GetComponent<UnityEngine.UI.Image>();
                if (scrim != null)
                {
                    float alpha = !hasBackgroundCg && hideBackdropWhenNoCg ? 0.14f : 0f;
                    scrim.color = new Color(0.02f, 0.03f, 0.045f, alpha);
                }
            }
        }

        private void ApplyCharacterDirectives(AvgStoryStep step)
        {
            int activeSpeakerSlot = -1;

            if (step.characterDirectives != null)
            {
                for (int index = 0; index < step.characterDirectives.Count; index++)
                {
                    AvgCharacterDirective directive = step.characterDirectives[index];
                    int slotIndex = (int)directive.slot;
                    if (slotIndex < 0 || slotIndex >= characterSlots.Length)
                    {
                        continue;
                    }

                    AvgStageSlotView slotView = characterSlots[slotIndex];
                    if (slotView == null)
                    {
                        continue;
                    }

                    Color tint = directive.tint.a > 0.01f ? directive.tint : Color.white;
                    switch (directive.action)
                    {
                        case AvgCharacterAction.Keep:
                            if (slotView.IsVisible && directive.motion.enabled)
                            {
                                AvgLinearMotion keepMotion = directive.motion;
                                keepMotion.alphaFrom = 1f;
                                keepMotion.alphaTo = 1f;
                                slotView.MoveTo(
                                    directive.baseOffset,
                                    directive.baseScale,
                                    tint,
                                    directive.flipX,
                                    keepMotion);
                            }

                            if (slotView.IsVisible &&
                                !string.IsNullOrEmpty(step.speakerName) &&
                                string.Equals(slotSpeakerNames[slotIndex], step.speakerName, StringComparison.Ordinal))
                            {
                                activeSpeakerSlot = slotIndex;
                            }

                            break;

                        case AvgCharacterAction.Show:
                            Texture targetTex = directive.portraitTexture != null
                                ? directive.portraitTexture
                                : (slotView.IsVisible ? slotView.CurrentTexture : null);

                            if (slotView.IsVisible &&
                                targetTex != null &&
                                slotView.CurrentTexture == targetTex &&
                                !directive.forceReloadMotion)
                            {
                                // 自动继承当前已显示的同一立绘：不重新加载也不重新淡入
                                AvgLinearMotion inheritMotion = directive.motion;
                                if (inheritMotion.enabled && inheritMotion.alphaFrom < 0.99f)
                                {
                                    inheritMotion.enabled = false;
                                }

                                inheritMotion.alphaFrom = 1f;
                                inheritMotion.alphaTo = 1f;
                                slotView.MoveTo(
                                    directive.baseOffset,
                                    directive.baseScale,
                                    tint,
                                    directive.flipX,
                                    inheritMotion);
                            }
                            else
                            {
                                slotView.Show(
                                    targetTex,
                                    tint,
                                    directive.flipX,
                                    directive.baseOffset,
                                    directive.baseScale,
                                    directive.motion);
                            }

                            if (!string.IsNullOrEmpty(step.speakerName))
                            {
                                slotSpeakerNames[slotIndex] = step.speakerName;
                                activeSpeakerSlot = slotIndex;
                            }

                            break;

                        case AvgCharacterAction.Move:
                            slotView.MoveTo(
                                directive.baseOffset,
                                directive.baseScale,
                                tint,
                                directive.flipX,
                                directive.motion);
                            if (!string.IsNullOrEmpty(step.speakerName))
                            {
                                slotSpeakerNames[slotIndex] = step.speakerName;
                                activeSpeakerSlot = slotIndex;
                            }

                            break;

                        case AvgCharacterAction.SwapVariant:
                            slotView.SwapVariant(
                                directive.portraitTexture,
                                tint,
                                directive.flipX,
                                directive.variantFadeDuration);
                            if (slotView.IsVisible &&
                                directive.motion.enabled &&
                                ((directive.motion.offsetFrom - directive.motion.offsetTo).sqrMagnitude > 0.01f ||
                                 (directive.motion.scaleFrom - directive.motion.scaleTo).sqrMagnitude > 0.0001f))
                            {
                                AvgLinearMotion variantMotion = directive.motion;
                                variantMotion.alphaFrom = 1f;
                                variantMotion.alphaTo = 1f;
                                slotView.MoveTo(
                                    directive.baseOffset,
                                    directive.baseScale,
                                    tint,
                                    directive.flipX,
                                    variantMotion);
                            }

                            if (!string.IsNullOrEmpty(step.speakerName))
                            {
                                slotSpeakerNames[slotIndex] = step.speakerName;
                                activeSpeakerSlot = slotIndex;
                            }

                            break;

                        case AvgCharacterAction.Hide:
                            slotSpeakerNames[slotIndex] = string.Empty;
                            slotView.Hide(directive.motion);
                            break;
                    }
                }
            }

            UpdateSpeakerFocusDimming(step.speakerName, activeSpeakerSlot);
        }

        private void UpdateSpeakerFocusDimming(string speakerName, int explicitSpeakerSlot)
        {
            if (storySequence == null || !storySequence.DimInactiveSpeakers)
            {
                for (int index = 0; index < characterSlots.Length; index++)
                {
                    characterSlots[index]?.SetBrightness(1f);
                }

                return;
            }

            if (string.IsNullOrEmpty(speakerName))
            {
                for (int index = 0; index < characterSlots.Length; index++)
                {
                    characterSlots[index]?.SetBrightness(0.88f);
                }

                return;
            }

            if (explicitSpeakerSlot < 0)
            {
                for (int index = 0; index < slotSpeakerNames.Length; index++)
                {
                    if (string.Equals(slotSpeakerNames[index], speakerName, StringComparison.Ordinal))
                    {
                        explicitSpeakerSlot = index;
                        break;
                    }
                }
            }

            float dim = storySequence.InactiveSpeakerBrightness;
            for (int index = 0; index < characterSlots.Length; index++)
            {
                AvgStageSlotView slotView = characterSlots[index];
                if (slotView == null)
                {
                    continue;
                }

                bool isSpeaker = explicitSpeakerSlot < 0 || index == explicitSpeakerSlot;
                slotView.SetBrightness(isSpeaker ? 1f : dim);
            }
        }

        private void ApplySpeakerAndDialogue(AvgStoryStep step)
        {
            bool hasSpeaker = !string.IsNullOrEmpty(step.speakerName);
            Color accent = hasSpeaker && step.speakerColor.a > 0.05f
                ? step.speakerColor
                : AvgUiTheme.TacticalYellow;

            if (namePlateRoot != null)
            {
                namePlateRoot.SetActive(hasSpeaker);
            }

            if (hasSpeaker)
            {
                if (nameText != null)
                {
                    nameText.text = step.speakerName;
                }

                if (namePlateAccent != null)
                {
                    namePlateAccent.color = accent;
                }
            }

            if (dialogueLeftAccent != null)
            {
                dialogueLeftAccent.color = hasSpeaker ? accent : AvgUiTheme.CyanBaseColor;
            }

            fullDialogue = step.dialogue ?? string.Empty;
            totalVisibleChars = AvgTypewriterUtility.CountVisibleCharacters(fullDialogue);
            revealedCharsFloat = 0f;
            lineCompletedElapsed = 0f;

            if (totalVisibleChars <= 0)
            {
                isTyping = false;
                if (dialogueText != null)
                {
                    dialogueText.text = string.Empty;
                }

                SetContinueIndicatorVisible(true);
            }
            else
            {
                isTyping = true;
                ApplyVisibleCharacterCount(0);
                SetContinueIndicatorVisible(false);
            }
        }

        private void ApplyVisibleCharacterCount(int visibleCount)
        {
            if (dialogueText == null)
            {
                return;
            }

            dialogueText.text = AvgTypewriterUtility.SliceVisibleCharacters(
                fullDialogue,
                visibleCount);
        }

        private void CompleteCurrentPresentation()
        {
            isTyping = false;
            revealedCharsFloat = totalVisibleChars;
            lineCompletedElapsed = 0f;

            if (dialogueText != null)
            {
                dialogueText.text = fullDialogue;
            }

            backgroundFront?.CompleteMotion();
            backgroundBack?.CompleteMotion();
            for (int index = 0; index < characterSlots.Length; index++)
            {
                characterSlots[index]?.CompleteMotion();
            }

            curtainTransition?.CompleteAnimation();

            SetContinueIndicatorVisible(true);
        }

        private bool HasRunningAnimations()
        {
            if (curtainTransition != null && curtainTransition.IsAnimating)
            {
                return true;
            }

            if (backgroundFront != null && backgroundFront.IsAnimating)
            {
                return true;
            }

            for (int index = 0; index < characterSlots.Length; index++)
            {
                if (characterSlots[index] != null && characterSlots[index].IsAnimating)
                {
                    return true;
                }
            }

            return false;
        }

        private void AdvanceToNextStep()
        {
            int nextIndex = currentStepIndex + 1;
            if (nextIndex >= TotalSteps)
            {
                FinishAndTransition();
                return;
            }

            ShowStep(nextIndex);
        }

        private void SetContinueIndicatorVisible(bool visible)
        {
            if (continueIndicator != null)
            {
                continueIndicator.gameObject.SetActive(visible);
            }
        }

        private void UpdateFastForwardVisual()
        {
            bool active = IsFastForwardActive;
            if (fastForwardBackground != null)
            {
                fastForwardBackground.color = active
                    ? AvgUiTheme.TacticalYellow
                    : AvgUiTheme.PureWhite;
            }

            if (fastForwardLabel != null)
            {
                fastForwardLabel.color = AvgUiTheme.InkBlack;
                fastForwardLabel.text = string.Empty;
                fastForwardLabel.gameObject.SetActive(false);
            }
        }

        private void StartBgmIfConfigured()
        {
            if (bgmSource == null || storySequence == null || storySequence.BgmClip == null)
            {
                return;
            }

            bgmSource.clip = storySequence.BgmClip;
            bgmSource.volume = storySequence.BgmVolume;
            bgmSource.loop = true;
            bgmSource.spatialBlend = 0f;
            bgmSource.Play();
        }

        private void PlayStepSfx(AvgStoryStep step)
        {
            if (sfxSource == null || step == null || step.voiceOrSfxClip == null)
            {
                return;
            }

            sfxSource.PlayOneShot(step.voiceOrSfxClip);
        }

        private bool ShouldLoadTargetSceneOnComplete()
        {
            if (completionMode == AvgCompletionMode.HideOverlay)
            {
                return false;
            }

            string targetScene = storySequence != null && !string.IsNullOrEmpty(storySequence.TargetSceneName)
                ? storySequence.TargetSceneName
                : GameSession.Map2NewSceneName;

            if (completionMode == AvgCompletionMode.LoadTargetScene)
            {
                return !string.IsNullOrEmpty(targetScene);
            }

            if (string.IsNullOrEmpty(targetScene))
            {
                return false;
            }

            string activeSceneName = gameObject.scene.IsValid() ? gameObject.scene.name : string.Empty;
            return !string.Equals(targetScene, activeSceneName, StringComparison.OrdinalIgnoreCase);
        }

        private void FinishAndTransition()
        {
            if (isTransitioningOut)
            {
                return;
            }

            isTransitioningOut = true;
            isPlaying = false;

            if (!ShouldLoadTargetSceneOnComplete())
            {
                CompleteInSceneOverlay();
                return;
            }

            InvokeFinishedCallbacks();

            string targetScene = storySequence != null && !string.IsNullOrEmpty(storySequence.TargetSceneName)
                ? storySequence.TargetSceneName
                : GameSession.Map2NewSceneName;
            string targetMapId = storySequence != null
                ? storySequence.TargetMapId
                : MapCatalog.SweetRingNewId;
            bool useOverlay = storySequence == null || storySequence.UseSceneTransitionOverlay;

            Action prepareSession = () =>
            {
                if (!string.IsNullOrEmpty(targetMapId) && MapCatalog.Get(targetMapId) != null)
                {
                    GameSession.SelectedMapId = targetMapId;
                }
            };

            if (!Application.CanStreamedLevelBeLoaded(targetScene))
            {
                string fallbackScene = GameSession.ResolveLoadableMapSceneName(targetMapId);
                if (!string.IsNullOrEmpty(fallbackScene) &&
                    Application.CanStreamedLevelBeLoaded(fallbackScene))
                {
                    Debug.LogWarning(string.Concat(
                        "[AVG] Target scene '",
                        targetScene,
                        "' is not loadable; falling back to '",
                        fallbackScene,
                        "'."));
                    targetScene = fallbackScene;
                }
                else
                {
                    Debug.LogError(string.Concat(
                        "[AVG] Target scene '",
                        targetScene,
                        "' is missing from Build Settings."));
                    isTransitioningOut = false;
                    if (ActiveInstance == this)
                    {
                        ActiveInstance = null;
                    }

                    CompleteInSceneOverlay();
                    return;
                }
            }

            if (useOverlay && SceneTransitionOverlay.Play(targetScene, prepareSession))
            {
                if (bgmSource != null && bgmSource.isPlaying)
                {
                    StartCoroutine(FadeOutBgm(SceneTransitionOverlay.SlideDuration));
                }

                return;
            }

            StartCoroutine(FadeOutAndLoad(targetScene, prepareSession));
        }

        private void CompleteInSceneOverlay()
        {
            CloseLog();
            if (bgmSource != null && bgmSource.isPlaying)
            {
                StartCoroutine(FadeOutBgm(OverlayFadeSeconds));
            }

            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }

            if (overlayCanvasGroup != null && gameObject.activeInHierarchy)
            {
                overlayCanvasGroup.blocksRaycasts = false;
                overlayCanvasGroup.interactable = false;
                if (overlayFadeCoroutine != null)
                {
                    StopCoroutine(overlayFadeCoroutine);
                }

                overlayFadeCoroutine = StartCoroutine(FadeOutOverlayAndFinalize());
                return;
            }

            FinalizeOverlayHidden();
        }

        private IEnumerator FadeOutOverlayAndFinalize()
        {
            yield return FadeOverlayGroup(
                overlayCanvasGroup != null ? overlayCanvasGroup.alpha : 1f,
                0f,
                OverlayFadeSeconds,
                deactivateOnComplete: true);
            FinalizeOverlayHidden();
        }

        private IEnumerator FadeOverlayGroup(
            float fromAlpha,
            float toAlpha,
            float duration,
            bool deactivateOnComplete)
        {
            if (overlayCanvasGroup == null)
            {
                yield break;
            }

            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.01f, duration);
            overlayCanvasGroup.alpha = fromAlpha;
            while (elapsed < safeDuration && overlayCanvasGroup != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / safeDuration);
                overlayCanvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, t);
                yield return null;
            }

            if (overlayCanvasGroup != null)
            {
                overlayCanvasGroup.alpha = toAlpha;
            }

            if (deactivateOnComplete && canvasRoot != null)
            {
                canvasRoot.SetActive(false);
            }

            overlayFadeCoroutine = null;
        }

        private void FinalizeOverlayHidden()
        {
            if (bgmSource != null && bgmSource.isPlaying)
            {
                bgmSource.Stop();
            }

            if (backgroundBack != null)
            {
                backgroundBack.SetImmediateHidden();
            }

            if (backgroundFront != null)
            {
                backgroundFront.SetImmediateHidden();
            }

            for (int index = 0; index < characterSlots.Length; index++)
            {
                slotSpeakerNames[index] = string.Empty;
                characterSlots[index]?.SetImmediateHidden();
            }

            curtainTransition?.ResetImmediate();

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
            }

            isTransitioningOut = false;
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }

            InvokeFinishedCallbacks();
        }

        private void InvokeFinishedCallbacks()
        {
            Action oneShot = oneShotFinishedCallback;
            oneShotFinishedCallback = null;
            oneShot?.Invoke();
            StoryFinished?.Invoke();
        }

        private IEnumerator FadeOutBgm(float duration)
        {
            if (bgmSource == null || !bgmSource.isPlaying)
            {
                yield break;
            }

            float startVolume = bgmSource.volume;
            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.05f, duration);
            while (elapsed < safeDuration && bgmSource != null)
            {
                elapsed += Time.unscaledDeltaTime;
                bgmSource.volume = Mathf.Lerp(
                    startVolume,
                    0f,
                    Mathf.Clamp01(elapsed / safeDuration));
                yield return null;
            }

            if (bgmSource != null)
            {
                bgmSource.volume = 0f;
                bgmSource.Stop();
            }
        }

        private IEnumerator FadeOutAndLoad(string targetScene, Action prepareSession)
        {
            if (introFadeGroup != null)
            {
                introFadeGroup.gameObject.SetActive(true);
                introFadeGroup.blocksRaycasts = true;
                float elapsed = 0f;
                while (elapsed < ExitFadeSeconds)
                {
                    elapsed += Time.unscaledDeltaTime;
                    introFadeGroup.alpha = Mathf.Clamp01(elapsed / ExitFadeSeconds);
                    if (bgmSource != null && bgmSource.isPlaying && storySequence != null)
                    {
                        bgmSource.volume = Mathf.Lerp(
                            storySequence.BgmVolume,
                            0f,
                            Mathf.Clamp01(elapsed / ExitFadeSeconds));
                    }

                    yield return null;
                }

                introFadeGroup.alpha = 1f;
            }

            prepareSession?.Invoke();
            SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
        }
    }
}
