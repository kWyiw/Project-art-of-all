using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>未解锁手牌区域的斜条纹滚动动画。</summary>
    public sealed class LockedStripeScroller : MonoBehaviour
    {
        private const float ScrollSpeed = 0.20f;

        private RawImage rawImage;

        private void Awake()
        {
            rawImage = GetComponent<RawImage>();
        }

        private void Update()
        {
            if (rawImage == null)
            {
                return;
            }

            Rect uv = rawImage.uvRect;
            uv.x = Mathf.Repeat(uv.x - Time.unscaledDeltaTime * ScrollSpeed, 1f);
            rawImage.uvRect = uv;
        }
    }
}
