using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 点击任意其他玩家的立牌时，在角色立牌旁实时锚定显示信息栏：
    /// 位置与缩放随立牌世界包围盒和镜头缩放动态同步，从立牌侧平滑滑入/收回。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class StandeeClickPopupController : MonoBehaviour
    {
        private const float DefaultPopupScale = 0.66f;
        private const float MinAnchoredScale = 0.18f;
        private const float MaxAnchoredScale = 1.70f;
        private const float CardToStandeeHeightRatio = 0.90f;
        private const float HorizontalGapRatio = 0.14f;
        private const float TopPaddingRatio = 0.05f;
        private const float SlideOffsetX = 48f;
        private const float AnimDuration = 0.18f;
        private const float PulseSpeed = 4.5f;

        private RectTransform hudRect;
        private TopLeftPlayerCardView cardView;
        private RectTransform cardRect;
        private CanvasGroup canvasGroup;
        private BoardHudController hudController;

        private int activePlayerId = -1;
        private BoardPlayerToken activeToken;
        private readonly List<Renderer> standeeRenderers = new List<Renderer>(4);
        private Renderer panelRenderer;
        private bool isOpen;
        private bool isAnimating;
        private bool animatingIn;
        private float animTime;
        private Vector2 targetPos;
        private float targetScale = DefaultPopupScale;
        private bool anchoredOnLeft;

        private Renderer focusedBaseRenderer;
        private Material[] originalSharedMaterials;
        private Material[] focusedMaterials;
        private Color[] originalBaseColors;
        private Color[] originalBaseEmissions;
        private bool[] originalEmissionEnabled;
        private Color focusedGlowColor;
        private float pulseElapsed;

        public void Initialize(BoardHudController hud, RectTransform parentHud)
        {
            hudController = hud;
            hudRect = parentHud;
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            HandleStandeeClick();
            TickBasePulse();
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (isOpen || isAnimating)
            {
                UpdateAnchoredPlacement();
            }

            TickAnimation();
        }

        private void OnDisable()
        {
            ClearFocusedBase();
        }

        private void OnDestroy()
        {
            ClearFocusedBase();
        }

        public void RefreshIfOpen(MatchState state)
        {
            if (!isOpen || state == null || cardView == null || activePlayerId < 0)
            {
                return;
            }

            foreach (MatchPlayerState player in state.Players)
            {
                if (player.Id == activePlayerId)
                {
                    cardView.Refresh(player);
                    break;
                }
            }
        }

        private void HandleStandeeClick()
        {
            if (!Input.GetMouseButtonDown(0))
            {
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit[] hits = Physics.RaycastAll(ray, 200f);
            if (hits == null || hits.Length == 0)
            {
                return;
            }

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            BoardGameplayController gameplay = ResolveGameplayController();
            if (gameplay != null && gameplay.IsAwaitingEventTarget)
            {
                return;
            }

            int localPlayerId = gameplay != null && gameplay.HumanPlayer != null
                ? gameplay.HumanPlayer.Id
                : -1;
            BoardPlayerToken hitToken = null;
            for (int i = 0; i < hits.Length; i++)
            {
                BoardPlayerToken token = hits[i].collider.GetComponentInParent<BoardPlayerToken>();
                if (token != null &&
                    token.PlayerId >= 0 &&
                    token.PlayerId < LobbyState.SeatCount &&
                    token.PlayerId != localPlayerId)
                {
                    hitToken = token;
                    break;
                }
            }

            if (hitToken == null)
            {
                return;
            }

            if (isOpen && activePlayerId == hitToken.PlayerId)
            {
                ClosePopup();
                return;
            }

            MatchPlayerState player = ResolvePlayerState(hitToken.PlayerId);
            if (player == null)
            {
                return;
            }

            OpenPopupAt(player, hitToken, Input.mousePosition);
        }

        private BoardGameplayController cachedGameplay;
        private Canvas cachedHudCanvas;

        private BoardGameplayController ResolveGameplayController()
        {
            if (cachedGameplay == null)
            {
                cachedGameplay = FindObjectOfType<BoardGameplayController>();
            }

            return cachedGameplay;
        }

        private MatchPlayerState ResolvePlayerState(int playerId)
        {
            if (hudController == null)
            {
                return null;
            }

            BoardGameplayController gameplay = ResolveGameplayController();
            if (gameplay == null)
            {
                return null;
            }

            var state = hudController.CurrentCachedState;
            if (state == null)
            {
                return null;
            }

            foreach (MatchPlayerState p in state.Players)
            {
                if (p.Id == playerId)
                {
                    return p;
                }
            }

            return null;
        }

        private void EnsureCardCreated()
        {
            if (cardView != null || hudRect == null)
            {
                return;
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite redHood = Resources.Load<Sprite>("Standees/RedHood/red_hood_portrait");
            Sprite astro = Resources.Load<Sprite>("Standees/AstronautGirl/astronaut_girl_portrait");
            cardView = TopLeftPlayerCardView.Create(hudRect, font, redHood, astro);
            cardView.gameObject.name = "StandeeClickPopup";
            cardRect = cardView.GetComponent<RectTransform>();
            Vector2 anchor = hudRect.pivot;
            cardRect.anchorMin = anchor;
            cardRect.anchorMax = anchor;
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.localScale = Vector3.one * DefaultPopupScale;
            cardRect.SetAsLastSibling();

            canvasGroup = cardView.gameObject.AddComponent<CanvasGroup>();
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;
            cardView.gameObject.SetActive(false);
        }

        private void OpenPopupAt(MatchPlayerState player, BoardPlayerToken token, Vector2 screenPos)
        {
            EnsureCardCreated();
            if (cardView == null || cardRect == null || hudRect == null)
            {
                return;
            }

            SetFocusedBase(token, player.Id);
            CacheStandeeRenderers(token);

            activePlayerId = player.Id;
            activeToken = token;
            cardView.Refresh(player);

            if (!TryComputeAnchoredPlacement(out targetPos, out targetScale, out anchoredOnLeft))
            {
                FallbackPlacement(screenPos, out targetPos, out targetScale);
                anchoredOnLeft = false;
            }

            cardRect.localScale = Vector3.one * targetScale;
            cardView.gameObject.SetActive(true);
            cardRect.SetAsLastSibling();
            cardRect.anchoredPosition = ComputeHiddenPosition(targetPos, targetScale, anchoredOnLeft);
            canvasGroup.alpha = 0f;

            isOpen = true;
            isAnimating = true;
            animatingIn = true;
            animTime = 0f;
        }

        private void UpdateAnchoredPlacement()
        {
            if (cardRect == null || activeToken == null)
            {
                return;
            }

            if (TryComputeAnchoredPlacement(out Vector2 nextPos, out float nextScale, out bool nextLeft))
            {
                targetPos = nextPos;
                targetScale = nextScale;
                anchoredOnLeft = nextLeft;
            }

            cardRect.localScale = Vector3.one * targetScale;
            if (!isAnimating)
            {
                cardRect.anchoredPosition = targetPos;
            }
        }

        private void CacheStandeeRenderers(BoardPlayerToken token)
        {
            standeeRenderers.Clear();
            panelRenderer = null;
            if (token == null)
            {
                return;
            }

            Transform standeeRoot = token.transform.Find("AstronautGirlStandee_Purple")
                ?? token.transform.Find("AstronautGirlStandee_Green")
                ?? token.transform.Find("AstronautGirlStandee")
                ?? token.transform.Find("RedHoodStandee")
                ?? token.transform.Find("StasisStandee")
                ?? token.transform.Find("JackdwhStandee")
                ?? token.transform;

            Renderer[] renderers = standeeRoot.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                standeeRenderers.Add(r);
                if (string.Equals(r.gameObject.name, "Acrylic_Panel", System.StringComparison.OrdinalIgnoreCase))
                {
                    panelRenderer = r;
                }
            }
        }

        private bool TryComputeAnchoredPlacement(out Vector2 pos, out float scale, out bool placeLeft)
        {
            pos = targetPos;
            scale = targetScale;
            placeLeft = anchoredOnLeft;

            if (activeToken == null || hudRect == null || cardRect == null)
            {
                return false;
            }

            Camera worldCam = Camera.main;
            if (worldCam == null)
            {
                return false;
            }

            if (standeeRenderers.Count == 0)
            {
                CacheStandeeRenderers(activeToken);
                if (standeeRenderers.Count == 0)
                {
                    return false;
                }
            }

            Camera uiCam = null;
            if (cachedHudCanvas == null && hudRect != null)
            {
                cachedHudCanvas = hudRect.GetComponentInParent<Canvas>();
            }

            if (cachedHudCanvas != null && cachedHudCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                uiCam = cachedHudCanvas.worldCamera;
            }

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            bool anyPoint = false;

            for (int i = 0; i < standeeRenderers.Count; i++)
            {
                Renderer r = standeeRenderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (ProjectBoundsToHud(r.bounds, worldCam, uiCam, out float rMinX, out float rMaxX, out float rMinY, out float rMaxY))
                {
                    minX = Mathf.Min(minX, rMinX);
                    maxX = Mathf.Max(maxX, rMaxX);
                    minY = Mathf.Min(minY, rMinY);
                    maxY = Mathf.Max(maxY, rMaxY);
                    anyPoint = true;
                }
            }

            if (!anyPoint)
            {
                return false;
            }

            float panelMinX = minX;
            float panelMaxX = maxX;
            if (panelRenderer != null &&
                panelRenderer.enabled &&
                ProjectBoundsToHud(panelRenderer.bounds, worldCam, uiCam, out float pMinX, out float pMaxX, out _, out _))
            {
                panelMinX = pMinX;
                panelMaxX = pMaxX;
            }

            float standeeHeight = Mathf.Max(1f, maxY - minY);
            float rawScale = (standeeHeight * CardToStandeeHeightRatio) / Mathf.Max(1f, cardRect.sizeDelta.y);
            scale = Mathf.Clamp(rawScale, MinAnchoredScale, MaxAnchoredScale);

            Vector2 scaledSize = cardRect.sizeDelta * scale;
            float gap = standeeHeight * HorizontalGapRatio;
            float rightX = panelMaxX + gap;
            float leftX = panelMinX - gap - scaledSize.x;
            float desiredY = maxY + standeeHeight * TopPaddingRatio;

            Rect bounds = hudRect.rect;
            bool standeeOnScreen =
                maxX >= bounds.xMin &&
                minX <= bounds.xMax &&
                maxY >= bounds.yMin &&
                minY <= bounds.yMax;

            placeLeft = false;
            float desiredX = rightX;
            if (standeeOnScreen && rightX + scaledSize.x > bounds.xMax - 12f && leftX >= bounds.xMin + 12f)
            {
                desiredX = leftX;
                placeLeft = true;
            }

            if (standeeOnScreen)
            {
                float minYBound = bounds.yMin + scaledSize.y + 12f;
                float maxYBound = bounds.yMax - 12f;
                if (minYBound <= maxYBound)
                {
                    desiredY = Mathf.Clamp(desiredY, minYBound, maxYBound);
                }
            }

            pos = new Vector2(desiredX, desiredY);
            return true;
        }

        private bool ProjectBoundsToHud(
            Bounds bounds,
            Camera worldCam,
            Camera uiCam,
            out float minX,
            out float maxX,
            out float minY,
            out float maxY)
        {
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            bool anyProjected = false;

            Vector3 bMin = bounds.min;
            Vector3 bMax = bounds.max;
            for (int x = 0; x < 2; x++)
            {
                for (int y = 0; y < 2; y++)
                {
                    for (int z = 0; z < 2; z++)
                    {
                        Vector3 worldCorner = new Vector3(
                            x == 0 ? bMin.x : bMax.x,
                            y == 0 ? bMin.y : bMax.y,
                            z == 0 ? bMin.z : bMax.z);
                        Vector3 screenCorner = worldCam.WorldToScreenPoint(worldCorner);
                        if (screenCorner.z <= 0f)
                        {
                            continue;
                        }

                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            hudRect,
                            screenCorner,
                            uiCam,
                            out Vector2 localCorner))
                        {
                            minX = Mathf.Min(minX, localCorner.x);
                            maxX = Mathf.Max(maxX, localCorner.x);
                            minY = Mathf.Min(minY, localCorner.y);
                            maxY = Mathf.Max(maxY, localCorner.y);
                            anyProjected = true;
                        }
                    }
                }
            }

            return anyProjected;
        }

        private void FallbackPlacement(Vector2 screenPos, out Vector2 pos, out float scale)
        {
            scale = DefaultPopupScale;
            Camera uiCam = null;
            if (cachedHudCanvas == null && hudRect != null)
            {
                cachedHudCanvas = hudRect.GetComponentInParent<Canvas>();
            }

            if (cachedHudCanvas != null && cachedHudCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                uiCam = cachedHudCanvas.worldCamera;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                hudRect,
                screenPos,
                uiCam,
                out Vector2 localPoint);

            Vector2 scaledSize = cardRect.sizeDelta * scale;
            Rect bounds = hudRect.rect;
            float minX = bounds.xMin + 12f;
            float maxX = bounds.xMax - scaledSize.x - 16f;
            float minY = bounds.yMin + scaledSize.y + 16f;
            float maxY = bounds.yMax - 12f;

            float desiredX = localPoint.x + 84f;
            if (desiredX > maxX)
            {
                desiredX = localPoint.x - 84f - scaledSize.x;
            }

            pos = new Vector2(
                Mathf.Clamp(desiredX, minX, Mathf.Max(minX, maxX)),
                Mathf.Clamp(localPoint.y + scaledSize.y * 0.45f, Mathf.Min(minY, maxY), maxY));
        }

        private static Vector2 ComputeHiddenPosition(Vector2 pos, float scale, bool onLeft)
        {
            float dir = onLeft ? 1f : -1f;
            return pos + new Vector2(dir * SlideOffsetX * scale, 0f);
        }

        public void ClosePopup()
        {
            if (!isOpen || cardView == null)
            {
                return;
            }

            ClearFocusedBase();
            isOpen = false;
            isAnimating = true;
            animatingIn = false;
            animTime = 0f;
        }

        private void SetFocusedBase(BoardPlayerToken token, int playerId)
        {
            ClearFocusedBase();
            if (token == null)
            {
                return;
            }

            Renderer baseRenderer = FindRoundBaseRenderer(token.transform);
            if (baseRenderer == null)
            {
                return;
            }

            originalSharedMaterials = baseRenderer.sharedMaterials;
            Material[] mats = baseRenderer.materials;
            if (mats == null || mats.Length == 0)
            {
                originalSharedMaterials = null;
                return;
            }

            focusedBaseRenderer = baseRenderer;
            focusedMaterials = mats;
            pulseElapsed = 0f;
            originalBaseColors = new Color[mats.Length];
            originalBaseEmissions = new Color[mats.Length];
            originalEmissionEnabled = new bool[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                Material mat = mats[i];
                if (mat == null)
                {
                    continue;
                }

                originalBaseColors[i] = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                originalBaseEmissions[i] = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
                originalEmissionEnabled[i] = mat.IsKeywordEnabled("_EMISSION");
                mat.EnableKeyword("_EMISSION");
            }

            focusedGlowColor = CharacterCatalog.Get(LobbyState.GetCharacterId(playerId)).GlowColor;
        }

        private void ClearFocusedBase()
        {
            if (focusedBaseRenderer == null)
            {
                focusedMaterials = null;
                originalSharedMaterials = null;
                return;
            }

            Material[] mats = focusedMaterials;
            if (mats != null && originalBaseColors != null)
            {
                int count = Mathf.Min(mats.Length, originalBaseColors.Length);
                for (int i = 0; i < count; i++)
                {
                    Material mat = mats[i];
                    if (mat == null)
                    {
                        continue;
                    }

                    if (mat.HasProperty("_Color"))
                    {
                        mat.SetColor("_Color", originalBaseColors[i]);
                    }

                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.SetColor("_EmissionColor", originalBaseEmissions[i]);
                    }

                    if (!originalEmissionEnabled[i])
                    {
                        mat.DisableKeyword("_EMISSION");
                    }
                }
            }

            if (originalSharedMaterials != null)
            {
                focusedBaseRenderer.sharedMaterials = originalSharedMaterials;
            }

            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat != null &&
                        (originalSharedMaterials == null ||
                         System.Array.IndexOf(originalSharedMaterials, mat) < 0))
                    {
                        Destroy(mat);
                    }
                }
            }

            focusedBaseRenderer = null;
            focusedMaterials = null;
            originalSharedMaterials = null;
            originalBaseColors = null;
            originalBaseEmissions = null;
            originalEmissionEnabled = null;
        }

        private void TickBasePulse()
        {
            if (focusedBaseRenderer == null || !isOpen)
            {
                return;
            }

            Material[] mats = focusedMaterials;
            if (mats == null || originalBaseColors == null)
            {
                return;
            }

            pulseElapsed += Time.unscaledDeltaTime;
            float pulse = 0.5f * (1f - Mathf.Cos(pulseElapsed * PulseSpeed));
            float emissionIntensity = 0.5f * pulse;
            int count = Mathf.Min(mats.Length, originalBaseColors.Length);
            for (int i = 0; i < count; i++)
            {
                Material mat = mats[i];
                if (mat == null)
                {
                    continue;
                }

                if (mat.HasProperty("_Color"))
                {
                    Color c = originalBaseColors[i];
                    c.a = Mathf.Lerp(c.a, Mathf.Min(1f, c.a + 0.12f), pulse);
                    mat.SetColor("_Color", c);
                }

                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.SetColor("_EmissionColor", focusedGlowColor * emissionIntensity);
                }
            }
        }

        private static Renderer FindRoundBaseRenderer(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, "Round_Base", System.StringComparison.OrdinalIgnoreCase))
                {
                    return t.GetComponent<Renderer>();
                }
            }

            return null;
        }

        private void TickAnimation()
        {
            if (!isAnimating || cardRect == null || canvasGroup == null)
            {
                return;
            }

            animTime += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(animTime / AnimDuration);
            float eased = Mathf.SmoothStep(0f, 1f, t);

            Vector2 hiddenPos = ComputeHiddenPosition(targetPos, targetScale, anchoredOnLeft);
            if (animatingIn)
            {
                cardRect.anchoredPosition = Vector2.Lerp(hiddenPos, targetPos, eased);
                canvasGroup.alpha = eased;
            }
            else
            {
                cardRect.anchoredPosition = Vector2.Lerp(targetPos, hiddenPos, eased);
                canvasGroup.alpha = 1f - eased;
            }

            if (t >= 1f)
            {
                isAnimating = false;
                if (!animatingIn && cardView != null)
                {
                    cardView.gameObject.SetActive(false);
                    activePlayerId = -1;
                    activeToken = null;
                    standeeRenderers.Clear();
                    panelRenderer = null;
                }
            }
        }
    }
}
