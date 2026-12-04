using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>未解锁手牌区域的斜条纹连续滚动动画（基于全局时钟，重建卡槽不会重置相位）。</summary>
    public sealed class LockedStripeScroller : MonoBehaviour
    {
        private const float ScrollSpeed = 0.20f;

        private RawImage rawImage;

        private void Awake()
        {
            rawImage = GetComponent<RawImage>();
            SyncUv();
        }

        private void OnEnable()
        {
            SyncUv();
        }

        private void Update()
        {
            SyncUv();
        }

        private void SyncUv()
        {
            if (rawImage == null)
            {
                return;
            }

            Rect uv = rawImage.uvRect;
            uv.x = Mathf.Repeat(-Time.unscaledTime * ScrollSpeed, 1f);
            rawImage.uvRect = uv;
        }
    }
}
