using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 把 uGUI 描边/投影的偏移量换算成整数个屏幕像素（至少 1px），
    /// 避免在非 1080p 分辨率下 CanvasScaler 产生半像素偏移导致的描边断层、粗细不一。
    /// </summary>
    internal static class PixelSnapUtility
    {
        public static Vector2 GetPixelsPerUnit(Graphic graphic)
        {
            if (graphic == null)
            {
                return Vector2.one;
            }

            Canvas canvas = graphic.canvas;
            if (canvas != null &&
                canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                float factor = Mathf.Max(0.0001f, canvas.scaleFactor);
                return new Vector2(factor, factor);
            }

            // Overlay Canvas：lossyScale 即“每个本地单位对应的屏幕像素数”，
            // 同时包含 CanvasScaler 缩放和父节点缩放。
            Vector3 lossy = graphic.rectTransform.lossyScale;
            return new Vector2(
                Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
                Mathf.Max(0.0001f, Mathf.Abs(lossy.y)));
        }

        public static float Snap(float value, float pixelsPerUnit)
        {
            if (Mathf.Approximately(value, 0f))
            {
                return 0f;
            }

            float pixels = Mathf.Max(1f, Mathf.Round(Mathf.Abs(value) * pixelsPerUnit));
            return Mathf.Sign(value) * pixels / pixelsPerUnit;
        }

        public static Vector2 Snap(Vector2 distance, Vector2 pixelsPerUnit)
        {
            return new Vector2(
                Snap(distance.x, pixelsPerUnit.x),
                Snap(distance.y, pixelsPerUnit.y));
        }

        public static bool ScaleChanged(Graphic graphic, ref Vector2 lastPixelsPerUnit)
        {
            Vector2 current = GetPixelsPerUnit(graphic);
            if ((current - lastPixelsPerUnit).sqrMagnitude < 1e-8f)
            {
                return false;
            }

            lastPixelsPerUnit = current;
            return true;
        }
    }

    /// <summary>像素对齐版 Outline，可直接替代 UnityEngine.UI.Outline（GetComponent&lt;Outline&gt; 仍可取到）。</summary>
    [AddComponentMenu("UI/Effects/Pixel Outline", 16)]
    public class PixelOutline : Outline
    {
        private Vector2 lastPixelsPerUnit;

        protected override void OnEnable()
        {
            base.OnEnable();
            lastPixelsPerUnit = PixelSnapUtility.GetPixelsPerUnit(graphic);
        }

        private void LateUpdate()
        {
            // 分辨率/缩放变化后重新生成网格，让描边重新对齐整像素。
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

            int neededCapacity = verts.Count * 5;
            if (verts.Capacity < neededCapacity)
            {
                verts.Capacity = neededCapacity;
            }

            int start = 0;
            int end = verts.Count;
            ApplyShadowZeroAlloc(verts, effectColor, start, verts.Count, distance.x, distance.y);

            start = end;
            end = verts.Count;
            ApplyShadowZeroAlloc(verts, effectColor, start, verts.Count, distance.x, -distance.y);

            start = end;
            end = verts.Count;
            ApplyShadowZeroAlloc(verts, effectColor, start, verts.Count, -distance.x, distance.y);

            start = end;
            ApplyShadowZeroAlloc(verts, effectColor, start, verts.Count, -distance.x, -distance.y);

            vh.Clear();
            vh.AddUIVertexTriangleStream(verts);
            ListPool<UIVertex>.Release(verts);
        }
    }
}
