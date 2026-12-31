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

        // --- 石阶落地弹性压沉与微倾回弹（精确解析欠阻尼二阶弹簧，帧率无关、零 GC） ---
        private const float BounceSpringStiffness = 460f;
        private const float BounceSpringDamping = 16.5f;
        private const float BouncePressImpulse = 4.05f;      // 强度 1.0 下沉约 0.114m / 回弹 +0.031m；末步 1.35 下沉约 0.154m（贴合 15cm 白色包边）
        private const float BounceMaxDepression = 0.156f;
        private const float BounceMaxOvershoot = 0.052f;
        private const float TiltSpringStiffness = 390f;
        private const float TiltSpringDamping = 17.5f;
        private const float TiltImpulseDegrees = 74f;        // 过路微倾约 2.2°，末步落定约 2.9°（斜切倒角高光变化清晰可读）
        private const float TiltMaxDegrees = 3.5f;

        private bool restPoseCaptured;
        private Vector3 restLocalPosition;
        private Quaternion restLocalRotation = Quaternion.identity;

        private bool bounceActive;
        private float bounceOffsetY;
        private float bounceVelocityY;
        private Vector2 tiltAnglesDeg;       // x = pitch(绕X), y = roll(绕Z)
        private Vector2 tiltVelocitiesDeg;
        private Transform bounceRider;
        private float appliedRiderOffsetY;

        public int Row => row;
        public int Column => column;
        public TileType TileType => tileType;
        public int OwnerPlayerId => ownerPlayerId;
        public float CurrentBounceOffsetY => bounceOffsetY;
        public bool IsBounceRider(Transform rider) => rider != null && bounceRider == rider;

        /// <summary>
        /// 地块静止状态下的世界顶面 Y 坐标（不受当前弹簧压沉/回弹位移污染，支持父节点移动）。
        /// </summary>
        public float RestTopWorldY
        {
            get
            {
                float restWorldY = transform.position.y - LocalYToWorldY(bounceOffsetY);
                return restWorldY + Mathf.Abs(transform.lossyScale.y) * 0.5f;
            }
        }

        private void Awake()
        {
            EnsureRenderer();
            CaptureRestPoseIfNeeded();
            if (!endgamePresentation && !bounceActive)
            {
                enabled = false;
            }
        }

        /// <summary>
        /// 在编辑器或脚本改变地块静止位置后重新锁存静止姿态。
        /// </summary>
        public void RefreshRestPose()
        {
            DetachBounceRider(bounceRider);
            bounceActive = false;
            bounceOffsetY = 0f;
            bounceVelocityY = 0f;
            tiltAnglesDeg = Vector2.zero;
            tiltVelocitiesDeg = Vector2.zero;
            restLocalPosition = transform.localPosition;
            restLocalRotation = transform.localRotation;
            restPoseCaptured = true;
            if (!endgamePresentation)
            {
                enabled = false;
            }
        }

        /// <summary>
        /// 立即中止当前弹性压沉并还原到静止姿态（例如开场动画被中断时）。
        /// </summary>
        public void ResetBounceImmediate()
        {
            DetachBounceRider(bounceRider);
            if (restPoseCaptured && bounceActive)
            {
                transform.localPosition = restLocalPosition;
                transform.localRotation = restLocalRotation;
            }

            bounceActive = false;
            bounceOffsetY = 0f;
            bounceVelocityY = 0f;
            tiltAnglesDeg = Vector2.zero;
            tiltVelocitiesDeg = Vector2.zero;
            if (!endgamePresentation || endgameTransitionComplete)
            {
                enabled = false;
            }
        }

        /// <summary>
        /// 角色落在此石阶上时触发弹性压沉、来向微倾与欠阻尼回弹。
        /// 若传入 rider，角色立牌会随石阶顶面同步沉降与弹起，直到起跳解绑。
        /// </summary>
        public void TriggerLandingBounce(
            Vector3 incomingMoveDir,
            float intensity = 1f,
            Transform rider = null)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            CaptureRestPoseIfNeeded();
            float clampedIntensity = Mathf.Clamp(intensity, 0.15f, 2.0f);

            // 向下施加压沉冲量（保留部分已有弹跳惯性，连续踏步更有层次）
            bounceVelocityY = Mathf.Min(bounceVelocityY, 0f) - BouncePressImpulse * clampedIntensity;

            // 按来向施加极细腻的石阶受压前倾角速度
            Vector3 flatDir = new Vector3(incomingMoveDir.x, 0f, incomingMoveDir.z);
            if (flatDir.sqrMagnitude > 0.0001f)
            {
                flatDir.Normalize();
                // 绕 X 轴正旋使 +Z 下沉；绕 Z 轴负旋使 +X 下沉
                tiltVelocitiesDeg.x += flatDir.z * TiltImpulseDegrees * clampedIntensity;
                tiltVelocitiesDeg.y -= flatDir.x * TiltImpulseDegrees * clampedIntensity;
            }

            if (rider != null)
            {
                AttachBounceRider(rider);
            }

            bounceActive = true;
            enabled = true;
        }

        public void AttachBounceRider(Transform rider)
        {
            if (rider == null)
            {
                return;
            }

            if (bounceRider == rider)
            {
                return;
            }

            // 换绑前先把旧 rider 从偏移态还原，避免遗留偏移
            DetachBounceRider(bounceRider);
            bounceRider = rider;
            appliedRiderOffsetY = 0f;
            float worldBounceY = LocalYToWorldY(bounceOffsetY);
            if (Mathf.Abs(worldBounceY) > 0.0001f)
            {
                Vector3 pos = bounceRider.position;
                pos.y += worldBounceY;
                bounceRider.position = pos;
                appliedRiderOffsetY = worldBounceY;
            }
        }

        public void DetachBounceRider(Transform rider)
        {
            if (bounceRider == null || (rider != null && bounceRider != rider))
            {
                return;
            }

            if (Mathf.Abs(appliedRiderOffsetY) > 0.0001f)
            {
                Vector3 pos = bounceRider.position;
                pos.y -= appliedRiderOffsetY;
                bounceRider.position = pos;
            }

            bounceRider = null;
            appliedRiderOffsetY = 0f;
        }

        private void CaptureRestPoseIfNeeded()
        {
            if (restPoseCaptured)
            {
                return;
            }

            restLocalPosition = transform.localPosition;
            restLocalRotation = transform.localRotation;
            restPoseCaptured = true;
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
            if (bounceActive)
            {
                TickLandingBounce(Mathf.Min(Time.deltaTime, 0.05f));
            }

            if (endgamePresentation && !endgameTransitionComplete)
            {
                TickEndgamePresentation();
            }

            if (!bounceActive && (!endgamePresentation || endgameTransitionComplete))
            {
                enabled = false;
            }
        }

        private void TickLandingBounce(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            // 精确解析步进欠阻尼二阶弹簧（垂向压沉与回弹），在 30/60/144fps 下曲线完全一致
            StepUnderdampedSpring(
                ref bounceOffsetY,
                ref bounceVelocityY,
                BounceSpringStiffness,
                BounceSpringDamping,
                dt);

            if (bounceOffsetY < -BounceMaxDepression)
            {
                bounceOffsetY = -BounceMaxDepression;
                if (bounceVelocityY < 0f)
                {
                    bounceVelocityY = 0f;
                }
            }
            else if (bounceOffsetY > BounceMaxOvershoot)
            {
                bounceOffsetY = BounceMaxOvershoot;
                if (bounceVelocityY > 0f)
                {
                    bounceVelocityY = 0f;
                }
            }

            // 精确解析步进欠阻尼二阶弹簧（石阶受压微倾回平）
            float tiltX = tiltAnglesDeg.x;
            float tiltVelX = tiltVelocitiesDeg.x;
            StepUnderdampedSpring(ref tiltX, ref tiltVelX, TiltSpringStiffness, TiltSpringDamping, dt);
            tiltAnglesDeg.x = Mathf.Clamp(tiltX, -TiltMaxDegrees, TiltMaxDegrees);
            tiltVelocitiesDeg.x = tiltVelX;

            float tiltZ = tiltAnglesDeg.y;
            float tiltVelZ = tiltVelocitiesDeg.y;
            StepUnderdampedSpring(ref tiltZ, ref tiltVelZ, TiltSpringStiffness, TiltSpringDamping, dt);
            tiltAnglesDeg.y = Mathf.Clamp(tiltZ, -TiltMaxDegrees, TiltMaxDegrees);
            tiltVelocitiesDeg.y = tiltVelZ;

            bool settled =
                Mathf.Abs(bounceOffsetY) < 0.0008f &&
                Mathf.Abs(bounceVelocityY) < 0.01f &&
                tiltAnglesDeg.sqrMagnitude < 0.0009f &&
                tiltVelocitiesDeg.sqrMagnitude < 0.04f;

            if (settled)
            {
                bounceOffsetY = 0f;
                bounceVelocityY = 0f;
                tiltAnglesDeg = Vector2.zero;
                tiltVelocitiesDeg = Vector2.zero;
                bounceActive = false;
            }

            // 将本地坐标与微倾应用到石阶本体（TileIcon 作为子物体自动同步跟随）
            Vector3 pos = restLocalPosition;
            pos.y += bounceOffsetY;
            transform.localPosition = pos;
            transform.localRotation = restLocalRotation * Quaternion.Euler(tiltAnglesDeg.x, 0f, tiltAnglesDeg.y);

            // 同步微调停驻立牌的垂直位置（差量叠加，绝不覆盖立牌水平挤让或外部动画）
            if (bounceRider != null)
            {
                float worldBounceY = LocalYToWorldY(bounceOffsetY);
                float deltaY = worldBounceY - appliedRiderOffsetY;
                if (Mathf.Abs(deltaY) > 0.00001f)
                {
                    Vector3 riderPos = bounceRider.position;
                    riderPos.y += deltaY;
                    bounceRider.position = riderPos;
                    appliedRiderOffsetY = worldBounceY;
                }

                if (!bounceActive)
                {
                    bounceRider = null;
                    appliedRiderOffsetY = 0f;
                }
            }
        }

        private static void StepUnderdampedSpring(
            ref float x,
            ref float v,
            float stiffness,
            float damping,
            float dt)
        {
            float gamma = damping * 0.5f;
            float omegaD = Mathf.Sqrt(Mathf.Max(0.0001f, stiffness - gamma * gamma));
            float decay = Mathf.Exp(-gamma * dt);
            float angle = omegaD * dt;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);

            float nextX = decay * (x * cos + ((v + gamma * x) / omegaD) * sin);
            float nextV = decay * (v * cos - ((gamma * v + stiffness * x) / omegaD) * sin);
            x = nextX;
            v = nextV;
        }

        private float LocalYToWorldY(float localDeltaY)
        {
            if (Mathf.Abs(localDeltaY) <= 0.000001f)
            {
                return 0f;
            }

            return transform.parent != null
                ? transform.parent.TransformVector(new Vector3(0f, localDeltaY, 0f)).y
                : localDeltaY;
        }

        private void TickEndgamePresentation()
        {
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
