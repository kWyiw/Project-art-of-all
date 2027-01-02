using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 在 ScreenSpaceOverlay 画布下为 uGUI 卡面提供真实 3D 透视倾斜（Pitch/Yaw/Roll），
    /// 避免仅改 RectTransform.localRotation 时出现纯正交压扁而缺少近大远小纵深感。
    /// 当欧拉角归零时自动短路，静止卡牌零顶点开销。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CardPerspectiveEffect : BaseMeshEffect
    {
        private RectTransform pivotSpace;
        private Vector3 eulerAngles;
        private float focalDistance = 820f;
        private bool hasTilt;

        public void Configure(RectTransform cardRoot, Vector3 angles, float focal)
        {
            pivotSpace = cardRoot;
            focalDistance = Mathf.Max(260f, focal);
            bool nextHasTilt =
                Mathf.Abs(angles.x) > 0.01f ||
                Mathf.Abs(angles.y) > 0.01f ||
                Mathf.Abs(angles.z) > 0.01f;

            if (!hasTilt && !nextHasTilt)
            {
                eulerAngles = Vector3.zero;
                return;
            }

            if (hasTilt == nextHasTilt &&
                (eulerAngles - angles).sqrMagnitude < 0.0001f)
            {
                return;
            }

            eulerAngles = nextHasTilt ? angles : Vector3.zero;
            hasTilt = nextHasTilt;
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        public void ClearTilt()
        {
            if (!hasTilt)
            {
                eulerAngles = Vector3.zero;
                return;
            }

            hasTilt = false;
            eulerAngles = Vector3.zero;
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || !hasTilt || pivotSpace == null || graphic == null)
            {
                return;
            }

            int vertexCount = vh.currentVertCount;
            if (vertexCount <= 0)
            {
                return;
            }

            RectTransform selfRect = graphic.rectTransform;
            bool isSameSpace = selfRect == pivotSpace;
            Matrix4x4 toCard = Matrix4x4.identity;
            Matrix4x4 fromCard = Matrix4x4.identity;
            if (!isSameSpace)
            {
                toCard = pivotSpace.worldToLocalMatrix * selfRect.localToWorldMatrix;
                fromCard = toCard.inverse;
            }

            Rect cardRect = pivotSpace.rect;
            Vector3 cardCenter = new Vector3(cardRect.center.x, cardRect.center.y, 0f);
            Quaternion rotation = Quaternion.Euler(eulerAngles.x, eulerAngles.y, eulerAngles.z);
            float focal = Mathf.Max(260f, focalDistance);

            List<UIVertex> verts = ListPool<UIVertex>.Get();
            vh.GetUIVertexStream(verts);
            for (int index = 0; index < verts.Count; index++)
            {
                UIVertex v = verts[index];
                Vector3 p = isSameSpace
                    ? v.position
                    : toCard.MultiplyPoint3x4(v.position);
                Vector3 centered = p - cardCenter;
                Vector3 rotated = rotation * centered;
                float denom = Mathf.Max(90f, focal - rotated.z);
                float persp = focal / denom;
                Vector3 projected = new Vector3(
                    rotated.x * persp + cardCenter.x,
                    rotated.y * persp + cardCenter.y,
                    0f);
                v.position = isSameSpace
                    ? projected
                    : fromCard.MultiplyPoint3x4(projected);
                verts[index] = v;
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
            ListPool<UIVertex>.Release(verts);
        }
    }

    /// <summary>
    /// 挂在卡牌根节点上，将 3D 透视倾角统一同步给卡牌内所有非投影子 Graphic。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CardPerspectiveRig : MonoBehaviour
    {
        private RectTransform cardRoot;
        private readonly List<CardPerspectiveEffect> effects = new List<CardPerspectiveEffect>(24);
        private Transform excludedSubtree;
        private bool collected;
        private Vector3 appliedAngles;
        private bool hasAppliedTilt;

        public void Initialize(RectTransform root, Transform excludedShadowSubtree = null)
        {
            cardRoot = root != null ? root : transform as RectTransform;
            excludedSubtree = excludedShadowSubtree;
            collected = false;
        }

        public void SetAngles(Vector3 eulerAngles)
        {
            if (cardRoot == null)
            {
                cardRoot = transform as RectTransform;
            }

            bool wantTilt =
                Mathf.Abs(eulerAngles.x) > 0.01f ||
                Mathf.Abs(eulerAngles.y) > 0.01f ||
                Mathf.Abs(eulerAngles.z) > 0.01f;

            if (!wantTilt && !hasAppliedTilt)
            {
                return;
            }

            if (wantTilt && !collected)
            {
                CollectEffects();
            }

            if (hasAppliedTilt == wantTilt &&
                (appliedAngles - eulerAngles).sqrMagnitude < 0.0001f)
            {
                return;
            }

            appliedAngles = wantTilt ? eulerAngles : Vector3.zero;
            hasAppliedTilt = wantTilt;

            Rect rect = cardRoot != null ? cardRoot.rect : new Rect(0f, 0f, 100f, 135f);
            float focal = Mathf.Max(540f, Mathf.Max(rect.width, rect.height) * 5.0f);

            for (int index = effects.Count - 1; index >= 0; index--)
            {
                CardPerspectiveEffect effect = effects[index];
                if (effect == null)
                {
                    effects.RemoveAt(index);
                    continue;
                }

                if (wantTilt)
                {
                    effect.Configure(cardRoot, appliedAngles, focal);
                }
                else
                {
                    effect.ClearTilt();
                }
            }
        }

        public void ClearImmediate()
        {
            SetAngles(Vector3.zero);
        }

        private void CollectEffects()
        {
            effects.Clear();
            collected = true;
            if (cardRoot == null)
            {
                return;
            }

            Graphic[] graphics = cardRoot.GetComponentsInChildren<Graphic>(true);
            for (int index = 0; index < graphics.Length; index++)
            {
                Graphic g = graphics[index];
                if (g == null)
                {
                    continue;
                }

                if (excludedSubtree != null &&
                    (g.transform == excludedSubtree || g.transform.IsChildOf(excludedSubtree)))
                {
                    continue;
                }

                CardPerspectiveEffect effect = g.GetComponent<CardPerspectiveEffect>();
                if (effect == null)
                {
                    effect = g.gameObject.AddComponent<CardPerspectiveEffect>();
                }

                effects.Add(effect);
            }
        }
    }
}
