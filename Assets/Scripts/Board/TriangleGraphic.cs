using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>纯矢量上下三角形图标，避免字体字形缺失或被行高裁切。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TriangleGraphic : MaskableGraphic
    {
        [SerializeField] private bool pointUp;

        public void SetPointUp(bool up)
        {
            if (pointUp == up)
            {
                return;
            }

            pointUp = up;
            SetVerticesDirty();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            SetVerticesDirty();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            Color32 c = color;

            Vector2 v0;
            Vector2 v1;
            Vector2 v2;
            if (pointUp)
            {
                v0 = new Vector2(rect.xMin, rect.yMin);
                v1 = new Vector2(rect.center.x, rect.yMax);
                v2 = new Vector2(rect.xMax, rect.yMin);
            }
            else
            {
                v0 = new Vector2(rect.xMin, rect.yMax);
                v1 = new Vector2(rect.xMax, rect.yMax);
                v2 = new Vector2(rect.center.x, rect.yMin);
            }

            vh.AddVert(v0, c, Vector2.zero);
            vh.AddVert(v1, c, Vector2.zero);
            vh.AddVert(v2, c, Vector2.zero);
            vh.AddTriangle(0, 1, 2);
        }
    }
}
