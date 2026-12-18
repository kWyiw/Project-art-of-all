using ProjectArtOfAll.Core.Board;
using UnityEngine;

namespace ProjectArtOfAll.Board
{
    public sealed class BoardTileView : MonoBehaviour
    {
        [SerializeField] private int row;
        [SerializeField] private int column;
        [SerializeField] private TileType tileType;
        [SerializeField] private int ownerPlayerId = -1;
        private MeshRenderer meshRenderer;
        private MaterialPropertyBlock propertyBlock;
        private Color baseColor = Color.white;
        private bool bossPresentation;
        private bool capturedBaseColor;

        private bool endgamePresentation;
        private bool endgameTransitionComplete;
        private float endgameElapsed;
        private Color endgameStartColor = Color.white;
        private Transform originalIconTransform;
        private Vector3 originalIconRestPos;
        private Vector3 originalIconRestScale;
        private bool originalIconInitiallyActive;
        private Transform questionIconTransform;
        private TextMesh questionIconMesh;
        private Vector3 questionRestPos;
        private Vector3 questionRestScale;

        private const float TileWhiteFadeDuration = 0.80f;
        private const float IconSinkDuration = 0.42f;
        private const float QuestionEmergeDelay = 0.34f;
        private const float QuestionEmergeDuration = 0.52f;
        private static readonly Color QuestionInkColor = new Color(0.06f, 0.07f, 0.09f, 1f);

        public int Row => row;
        public int Column => column;
        public TileType TileType => tileType;
        public int OwnerPlayerId => ownerPlayerId;

        private void Awake()
        {
            EnsureRenderer();
            if (!endgamePresentation)
            {
                enabled = false;
            }
        }

        public void Configure(
            int rowIndex,
            int columnIndex,
            TileType type,
            int ownerId = -1)
        {
            row = rowIndex;
            column = columnIndex;
            tileType = type;
            ownerPlayerId = ownerId;
        }

        /// <summary>
        /// Boss is a phase presentation, not a separate runtime tile type. The shared
        /// material stays untouched; each renderer receives a phase tint via a property block.
        /// </summary>
        public void SetBossPresentation(bool boss)
        {
            if (endgamePresentation)
            {
                return;
            }

            EnsureRenderer();
            if (meshRenderer == null || bossPresentation == boss)
            {
                return;
            }

            CaptureBaseColor();

            bossPresentation = boss;
            if (!boss)
            {
                meshRenderer.SetPropertyBlock(null);
                return;
            }

            if (propertyBlock == null)
            {
                propertyBlock = new MaterialPropertyBlock();
            }

            Color tint = ComputeBossTint(baseColor);
            propertyBlock.SetColor("_Color", tint);
            propertyBlock.SetColor("_BaseColor", tint);
            meshRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>
        /// 6 级终局触发：地块渐变染色为纯白，原有图标下沉隐藏，随后黑色「?」上浮显现。
        /// </summary>
        public void SetEndgamePresentation(bool active, float delaySeconds = 0f)
        {
            if (!active || endgamePresentation)
            {
                return;
            }

            EnsureRenderer();
            CaptureBaseColor();
            endgameStartColor = bossPresentation ? ComputeBossTint(baseColor) : baseColor;
            endgamePresentation = true;
            endgameTransitionComplete = false;
            endgameElapsed = -Mathf.Max(0f, delaySeconds);

            originalIconTransform = transform.Find(BoardTileIconVisual.TileIconObjectName);
            if (originalIconTransform != null)
            {
                originalIconRestPos = originalIconTransform.localPosition;
                originalIconRestScale = originalIconTransform.localScale;
                originalIconInitiallyActive = originalIconTransform.gameObject.activeSelf;
            }

            questionIconTransform = BoardTileIconVisual.EnsureEndgameQuestionIcon(
                this,
                out questionIconMesh);
            if (questionIconTransform != null)
            {
                questionRestPos = questionIconTransform.localPosition;
                questionRestScale = questionIconTransform.localScale;
                questionIconTransform.gameObject.SetActive(false);
            }

            enabled = true;
        }

        private void Update()
        {
            if (!endgamePresentation || endgameTransitionComplete)
            {
                return;
            }

            endgameElapsed += Time.unscaledDeltaTime;
            if (endgameElapsed < 0f)
            {
                return;
            }

            float absY = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
            float colorT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(endgameElapsed / TileWhiteFadeDuration));
            if (meshRenderer != null)
            {
                if (propertyBlock == null)
                {
                    propertyBlock = new MaterialPropertyBlock();
                }

                Color currentTint = Color.Lerp(endgameStartColor, Color.white, colorT);
                propertyBlock.SetColor("_Color", currentTint);
                propertyBlock.SetColor("_BaseColor", currentTint);
                meshRenderer.SetPropertyBlock(propertyBlock);
            }

            float sinkT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(endgameElapsed / IconSinkDuration));
            if (originalIconTransform != null && originalIconInitiallyActive)
            {
                if (sinkT >= 1f)
                {
                    if (originalIconTransform.gameObject.activeSelf)
                    {
                        originalIconTransform.gameObject.SetActive(false);
                    }
                }
                else
                {
                    Vector3 sunkenPos = originalIconRestPos;
                    sunkenPos.y = Mathf.Lerp(originalIconRestPos.y, 0.5f - 0.025f / absY, sinkT);
                    originalIconTransform.localPosition = sunkenPos;
                    originalIconTransform.localScale = Vector3.Lerp(
                        originalIconRestScale,
                        originalIconRestScale * 0.55f,
                        sinkT);
                }
            }

            float emergeLinear = Mathf.Clamp01((endgameElapsed - QuestionEmergeDelay) / QuestionEmergeDuration);
            if (questionIconTransform != null && emergeLinear > 0f)
            {
                if (!questionIconTransform.gameObject.activeSelf)
                {
                    questionIconTransform.gameObject.SetActive(true);
                }

                float inv = 1f - emergeLinear;
                float easeOut = 1f - inv * inv * inv;
                Vector3 qPos = questionRestPos;
                qPos.y = Mathf.Lerp(0.5f - 0.012f / absY, questionRestPos.y, easeOut);
                questionIconTransform.localPosition = qPos;
                questionIconTransform.localScale = Vector3.Lerp(
                    questionRestScale * 0.68f,
                    questionRestScale,
                    easeOut);

                if (questionIconMesh != null)
                {
                    Color ink = QuestionInkColor;
                    ink.a = Mathf.SmoothStep(0f, 1f, emergeLinear);
                    questionIconMesh.color = ink;
                }
            }

            if (endgameElapsed >= Mathf.Max(TileWhiteFadeDuration, QuestionEmergeDelay + QuestionEmergeDuration))
            {
                endgameTransitionComplete = true;
                enabled = false;
            }
        }

        private void CaptureBaseColor()
        {
            if (capturedBaseColor || meshRenderer == null)
            {
                return;
            }

            baseColor = meshRenderer.sharedMaterial != null
                ? meshRenderer.sharedMaterial.color
                : Color.white;
            capturedBaseColor = true;
        }

        private static Color ComputeBossTint(Color origin)
        {
            return new Color(
                Mathf.Min(1f, origin.r * 1.25f + 0.12f),
                origin.g * 0.70f,
                origin.b * 0.58f,
                origin.a);
        }

        private void EnsureRenderer()
        {
            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
            }
        }
    }
}
