using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 跨场景黑幕：两侧带平滑模糊羽化边缘，从右侧滑入，完全覆盖后定格一秒，再加载目标场景并从左侧滑出。
    /// 自己挂在 DontDestroyOnLoad 的独立画布上，因此切场景时动画不会中断。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SceneTransitionOverlay : MonoBehaviour
    {
        public const float SlideDuration = 0.44f;
        public const float HoldDuration = 1f;
        public const float FeatherWidth = 180f;

        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float FeatherOverlapPx = 2f;

        private static SceneTransitionOverlay active;
        private static Texture2D sharedFeatherTexture;
        private static Texture2D sharedVerticalFeatherTexture;

        private RectTransform mask;
        private Image raycastBlocker;
        private float coverWidth = ReferenceWidth;
        private string targetSceneName;
        private string redirectSceneName;
        private bool activationStarted;
        private bool sceneActivated;

        public static bool IsActive => active != null;

        /// <summary>
        /// 若当前正在切往其他场景（或已切完正在滑出黑幕），强制改道到 <paramref name="sceneName"/>；
        /// 否则直接发起正常黑幕切场。用于联机重连或受邀开局打断其他过场。
        /// </summary>
        public static void RedirectOrLoad(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName) ||
                !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                return;
            }

            if (active == null)
            {
                if (!Play(sceneName, null))
                {
                    SceneManager.LoadScene(sceneName);
                }

                return;
            }

            if (active.sceneActivated)
            {
                // 目标场景已激活且处于黑幕滑出阶段，说明旧场景（如离线棋盘）已启动；
                // 销毁旧滑出遮罩并重新加载目标场景。
                SceneTransitionOverlay previous = active;
                active = null;
                previous.StopAllCoroutines();
                Destroy(previous.gameObject);
                if (!Play(sceneName, null))
                {
                    SceneManager.LoadScene(sceneName);
                }

                return;
            }

            if (active.activationStarted ||
                !string.Equals(active.targetSceneName, sceneName, StringComparison.Ordinal) ||
                !string.IsNullOrEmpty(active.redirectSceneName))
            {
                active.redirectSceneName = sceneName;
            }
        }

        public static bool Play(string sceneName, Action beforeLoad)
        {
            if (active != null ||
                string.IsNullOrEmpty(sceneName) ||
                !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                return false;
            }

            GameObject root = new GameObject(
                "SceneTransitionOverlay",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);

            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = 32000;

            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution =
                new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode =
                CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            SceneTransitionOverlay overlay =
                root.AddComponent<SceneTransitionOverlay>();
            active = overlay;
            overlay.targetSceneName = sceneName;
            overlay.EnsureMask();
            overlay.StartCoroutine(overlay.Run(sceneName, beforeLoad));
            return active == overlay;
        }

        private void Awake()
        {
            EnsureMask();
        }

        private void OnDestroy()
        {
            if (active == this)
            {
                active = null;
            }
        }

        public static RectTransform CreateFeatheredBlackMask(
            RectTransform parent,
            string objectName,
            float coreWidth,
            float featherWidth = FeatherWidth)
        {
            float safeWidth = Mathf.Max(ReferenceWidth, coreWidth);
            float safeFeather = Mathf.Max(0f, featherWidth);

            GameObject maskObject = new GameObject(
                string.IsNullOrEmpty(objectName) ? "Mask" : objectName,
                typeof(RectTransform));
            RectTransform maskRect = maskObject.GetComponent<RectTransform>();
            maskRect.SetParent(parent, false);
            maskRect.anchorMin = new Vector2(0.5f, 0f);
            maskRect.anchorMax = new Vector2(0.5f, 1f);
            maskRect.pivot = new Vector2(0.5f, 0.5f);
            maskRect.anchoredPosition = new Vector2(safeWidth + safeFeather, 0f);
            maskRect.sizeDelta = new Vector2(safeWidth, 0f);

            Image core = maskObject.AddComponent<Image>();
            core.color = Color.black;
            core.raycastTarget = true;

            if (safeFeather > 1f)
            {
                Texture2D featherTex = GetOrCreateFeatherTexture();
                CreateFeatherEdge(
                    maskRect,
                    "LeftFeather",
                    featherTex,
                    isLeftEdge: true,
                    safeFeather);
                CreateFeatherEdge(
                    maskRect,
                    "RightFeather",
                    featherTex,
                    isLeftEdge: false,
                    safeFeather);
            }

            return maskRect;
        }

        private static void CreateFeatherEdge(
            RectTransform parent,
            string edgeName,
            Texture2D featherTex,
            bool isLeftEdge,
            float featherWidth)
        {
            GameObject edgeObject = new GameObject(
                edgeName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(RawImage));
            RectTransform edgeRect = edgeObject.GetComponent<RectTransform>();
            edgeRect.SetParent(parent, false);

            if (isLeftEdge)
            {
                edgeRect.anchorMin = new Vector2(0f, 0f);
                edgeRect.anchorMax = new Vector2(0f, 1f);
                edgeRect.pivot = new Vector2(1f, 0.5f);
                edgeRect.anchoredPosition = new Vector2(FeatherOverlapPx, 0f);
            }
            else
            {
                edgeRect.anchorMin = new Vector2(1f, 0f);
                edgeRect.anchorMax = new Vector2(1f, 1f);
                edgeRect.pivot = new Vector2(0f, 0.5f);
                edgeRect.anchoredPosition = new Vector2(-FeatherOverlapPx, 0f);
            }

            edgeRect.sizeDelta = new Vector2(featherWidth + FeatherOverlapPx, 0f);

            RawImage raw = edgeObject.GetComponent<RawImage>();
            raw.texture = featherTex;
            raw.color = Color.white;
            raw.raycastTarget = false;
            raw.uvRect = isLeftEdge
                ? new Rect(0f, 0f, 1f, 1f)
                : new Rect(1f, 0f, -1f, 1f);
        }

        public static Texture2D GetOrCreateFeatherTexture(bool vertical = false)
        {
            if (vertical && sharedVerticalFeatherTexture != null)
            {
                return sharedVerticalFeatherTexture;
            }

            if (!vertical && sharedFeatherTexture != null)
            {
                return sharedFeatherTexture;
            }

            const int Samples = 128;
            Texture2D tex = vertical
                ? new Texture2D(1, Samples, TextureFormat.RGBA32, mipChain: false)
                : new Texture2D(Samples, 1, TextureFormat.RGBA32, mipChain: false);
            tex.name = vertical ? "TransitionFeatherGradientV" : "TransitionFeatherGradientH";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            Color32[] pixels = new Color32[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float alpha;
                if (i <= 1)
                {
                    alpha = 0f;
                }
                else if (i >= Samples - 2)
                {
                    alpha = 1f;
                }
                else
                {
                    // 五次 smoothstep 曲线，保证透明端与纯黑端导数都为 0，消除明显分界线
                    float t = (i - 1f) / (Samples - 3f);
                    alpha = t * t * t * (t * (t * 6f - 15f) + 10f);
                }

                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                pixels[i] = new Color32(0, 0, 0, a);
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            if (vertical)
            {
                sharedVerticalFeatherTexture = tex;
                return sharedVerticalFeatherTexture;
            }

            sharedFeatherTexture = tex;
            return sharedFeatherTexture;
        }

        private void EnsureMask()
        {
            if (mask != null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            RectTransform canvasRect = transform as RectTransform;
            if (raycastBlocker == null && canvasRect != null)
            {
                GameObject blockerObj = new GameObject(
                    "RaycastBlocker",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image));
                RectTransform blockerRect = blockerObj.GetComponent<RectTransform>();
                blockerRect.SetParent(canvasRect, false);
                blockerRect.anchorMin = Vector2.zero;
                blockerRect.anchorMax = Vector2.one;
                blockerRect.offsetMin = Vector2.zero;
                blockerRect.offsetMax = Vector2.zero;
                raycastBlocker = blockerObj.GetComponent<Image>();
                raycastBlocker.color = Color.clear;
                raycastBlocker.raycastTarget = true;
            }

            float actualWidth = canvasRect != null ? canvasRect.rect.width : ReferenceWidth;
            coverWidth = Mathf.Max(ReferenceWidth, actualWidth);
            mask = CreateFeatheredBlackMask(canvasRect, "Mask", coverWidth, FeatherWidth);
        }

        private IEnumerator Run(string sceneName, Action beforeLoad)
        {
            EnsureMask();
            float offscreenOffset = coverWidth + FeatherWidth;

            try
            {
                beforeLoad?.Invoke();
            }
            catch (Exception exception)
            {
                Debug.LogError("[SceneTransition] beforeLoad failed: " + exception.Message);
                active = null;
                Destroy(gameObject);
                yield break;
            }

            AsyncOperation loading = SceneManager.LoadSceneAsync(
                sceneName,
                LoadSceneMode.Single);
            if (loading == null)
            {
                Debug.LogError("[SceneTransition] Failed to load scene: " + sceneName);
                active = null;
                Destroy(gameObject);
                yield break;
            }

            loading.allowSceneActivation = false;

            yield return Slide(offscreenOffset, 0f, stopOnRedirect: true);
            if (string.IsNullOrEmpty(redirectSceneName))
            {
                float holdElapsed = 0f;
                while (holdElapsed < HoldDuration && string.IsNullOrEmpty(redirectSceneName))
                {
                    holdElapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            else if (mask != null)
            {
                mask.anchoredPosition = Vector2.zero;
            }

            while (loading.progress < 0.9f)
            {
                yield return null;
            }

            activationStarted = true;
            loading.allowSceneActivation = true;
            while (!loading.isDone)
            {
                yield return null;
            }

            while (!string.IsNullOrEmpty(redirectSceneName))
            {
                string nextScene = redirectSceneName;
                redirectSceneName = null;
                targetSceneName = nextScene;
                if (mask != null)
                {
                    mask.anchoredPosition = Vector2.zero;
                }

                AsyncOperation redirectLoad = SceneManager.LoadSceneAsync(
                    nextScene,
                    LoadSceneMode.Single);
                if (redirectLoad == null)
                {
                    SceneManager.LoadScene(nextScene);
                    break;
                }

                while (!redirectLoad.isDone)
                {
                    yield return null;
                }
            }

            sceneActivated = true;
            if (raycastBlocker != null)
            {
                raycastBlocker.raycastTarget = false;
            }

            yield return null;
            yield return Slide(0f, -offscreenOffset, stopOnRedirect: false);

            active = null;
            Destroy(gameObject);
        }

        private IEnumerator Slide(float fromX, float toX, bool stopOnRedirect)
        {
            float elapsed = 0f;
            while (elapsed < SlideDuration)
            {
                if (stopOnRedirect && !string.IsNullOrEmpty(redirectSceneName))
                {
                    mask.anchoredPosition = Vector2.zero;
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / SlideDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                mask.anchoredPosition = new Vector2(
                    Mathf.Lerp(fromX, toX, eased),
                    0f);
                yield return null;
            }

            mask.anchoredPosition = new Vector2(toX, 0f);
        }
    }
}
