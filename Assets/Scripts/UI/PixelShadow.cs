using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>像素对齐版 Shadow，可直接替代 UnityEngine.UI.Shadow。</summary>
    [AddComponentMenu("UI/Effects/Pixel Shadow", 15)]
    public class PixelShadow : Shadow
    {
        private Vector2 lastPixelsPerUnit;

        protected override void OnEnable()
        {
            base.OnEnable();
            lastPixelsPerUnit = PixelSnapUtility.GetPixelsPerUnit(graphic);
        }

        private void LateUpdate()
        {
            if (graphic != null && PixelSnapUtility.ScaleChanged(graphic, ref lastPixelsPerUnit))
            {
                graphic.SetVerticesDirty();
            }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive())
            {
                return;
            }

            Vector2 distance = PixelSnapUtility.Snap(
                effectDistance,
                PixelSnapUtility.GetPixelsPerUnit(graphic));

            List<UIVertex> verts = ListPool<UIVertex>.Get();
            vh.GetUIVertexStream(verts);
            ApplyShadow(verts, effectColor, 0, verts.Count, distance.x, distance.y);
            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
            ListPool<UIVertex>.Release(verts);
        }
    }
}
