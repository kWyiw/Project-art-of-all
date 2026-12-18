using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 未解锁手牌区域的斜条纹连续滚动动画。
    /// 优先通过共享 UI 着色器（LockedStripeScrollUI）在 GPU 侧滚动 UV，避免每帧修改 uvRect 触发主 HUD Canvas 重建。
    /// </summary>
    public sealed class LockedStripeScroller : MonoBehaviour
    {
        private const float ScrollSpeed = 0.20f;
        private const string ShaderResourcePath = "LockedStripeScrollUI";
        private const string ShaderName = "UI/LockedStripeScroll";
        private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");

        private static Material sharedScrollMaterial;
        private static bool shaderLookupAttempted;

        private RawImage rawImage;
        private bool usingGpuScroll;

        private void Awake()
        {
            rawImage = GetComponent<RawImage>();
            if (TryBindGpuScrollMaterial())
            {
                usingGpuScroll = true;
                enabled = false;
                return;
            }

            SyncUv();
        }

        private void OnEnable()
        {
            if (usingGpuScroll)
            {
                enabled = false;
                return;
            }

            SyncUv();
        }

        private void Update()
        {
            if (usingGpuScroll)
            {
                enabled = false;
                return;
            }

            SyncUv();
        }

        private bool TryBindGpuScrollMaterial()
        {
            if (rawImage == null)
            {
                return false;
            }

            Material mat = GetOrCreateSharedScrollMaterial();
            if (mat == null)
            {
                return false;
            }

            rawImage.material = mat;
            return true;
        }

        private static Material GetOrCreateSharedScrollMaterial()
        {
            if (sharedScrollMaterial != null)
            {
                return sharedScrollMaterial;
            }

            if (shaderLookupAttempted)
            {
                return null;
            }

            shaderLookupAttempted = true;
            Shader shader = Resources.Load<Shader>(ShaderResourcePath);
            if (shader == null)
            {
                shader = Shader.Find(ShaderName);
            }

            if (shader == null)
            {
                return null;
            }

            sharedScrollMaterial = new Material(shader)
            {
                name = "LockedStripeScroll_Shared",
                hideFlags = HideFlags.DontSave
            };
            sharedScrollMaterial.SetFloat(ScrollSpeedId, ScrollSpeed);
            return sharedScrollMaterial;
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
