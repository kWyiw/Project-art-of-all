using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 点击 2P/3P/4P 立牌时，在点击位置以合理缩放显示信息栏：
    /// 从左侧平滑滑入；再次点击同一立牌则向左滑出收回。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StandeeClickPopupController : MonoBehaviour
    {
        private const float PopupScale = 0.82f;
        private const float ClickOffsetX = 84f;
        private const float SlideOffsetX = 64f;
        private const float AnimDuration = 0.18f;
        private const float PulseSpeed = 4.5f;

        private RectTransform hudRect;
        private TopLeftPlayerCardView cardView;
        private RectTransform cardRect;
        private CanvasGroup canvasGroup;
        private BoardHudController hudController;

        private int activePlayerId = -1;
        private bool isOpen;
        private bool isAnimating;
        private bool animatingIn;
        private float animTime;
        private Vector2 targetPos;

        private Renderer focusedBaseRenderer;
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
            TickAnimation();
            TickBasePulse();
        }

        private void OnDisable()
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
            BoardPlayerToken hitToken = null;
            for (int i = 0; i < hits.Length; i++)
            {
                BoardPlayerToken token = hits[i].collider.GetComponentInParent<BoardPlayerToken>();
                if (token != null && token.PlayerId >= 1 && token.PlayerId <= 3)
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

        private MatchPlayerState ResolvePlayerState(int playerId)
        {
            if (hudController == null)
            {
                return null;
            }

            BoardGameplayController gameplay = FindObjectOfType<BoardGameplayController>();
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
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.localScale = Vector3.one * PopupScale;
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

            activePlayerId = player.Id;
            cardView.Refresh(player);

            Camera uiCam = null;
            Canvas canvas = hudRect.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                uiCam = canvas.worldCamera;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                hudRect,
                screenPos,
                uiCam,
                out Vector2 localPoint);

            Vector2 scaledSize = cardRect.sizeDelta * PopupScale;
            Rect bounds = hudRect.rect;
            float minX = bounds.xMin + 12f;
            float maxX = bounds.xMax - scaledSize.x - 16f;
            float minY = bounds.yMin + scaledSize.y + 16f;
            float maxY = bounds.yMax - 12f;

            float desiredX = localPoint.x + ClickOffsetX;
            if (desiredX > maxX)
            {
                desiredX = localPoint.x - ClickOffsetX - scaledSize.x;
            }

            targetPos = new Vector2(
                Mathf.Clamp(desiredX, minX, Mathf.Max(minX, maxX)),
                Mathf.Clamp(localPoint.y + scaledSize.y * 0.45f, Mathf.Min(minY, maxY), maxY));

            cardView.gameObject.SetActive(true);
            cardRect.SetAsLastSibling();
            cardRect.anchoredPosition = targetPos + new Vector2(-SlideOffsetX, 0f);
            canvasGroup.alpha = 0f;

            isOpen = true;
            isAnimating = true;
            animatingIn = true;
            animTime = 0f;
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

            Material[] mats = baseRenderer.materials;
            if (mats == null || mats.Length == 0)
            {
                return;
            }

            focusedBaseRenderer = baseRenderer;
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

            switch (playerId)
            {
                case 1:
                    focusedGlowColor = new Color(1.0f, 0.82f, 0.20f, 1f);
                    break;
                case 2:
                    focusedGlowColor = new Color(0.68f, 0.42f, 1.0f, 1f);
                    break;
                case 3:
                    focusedGlowColor = new Color(0.28f, 0.88f, 0.50f, 1f);
                    break;
                default:
                    focusedGlowColor = new Color(0.30f, 0.82f, 0.90f, 1f);
                    break;
            }
        }

        private void ClearFocusedBase()
        {
            if (focusedBaseRenderer == null)
            {
                return;
            }

            Material[] mats = focusedBaseRenderer.materials;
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

            focusedBaseRenderer = null;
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

            Material[] mats = focusedBaseRenderer.materials;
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

            Vector2 hiddenPos = targetPos + new Vector2(-SlideOffsetX, 0f);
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
                }
            }
        }
    }
}
