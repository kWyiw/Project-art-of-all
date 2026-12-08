using System.Collections.Generic;
using ProjectArtOfAll.Board;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 全局动态字体缓存与图集重排保护：
    /// 1) 整个进程共享同一份中文 UI 字体与衬线数字字体，避免多份独立图集频繁扩容。
    /// 2) 预先将高频数字、ASCII 与常见中文字符写入图集，降低局内弹窗时的动态重建频率。
    /// 3) 监听 <see cref="Font.textureRebuilt"/>，在下一帧渲染前对使用该字体的活跃 <see cref="Text"/>
    ///    强制标脏重绘顶点 UV，防止图集扩容重排后出现旧 UV 导致的文字撕裂/错切。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DynamicFontGuard : MonoBehaviour
    {
        private static readonly string[] UiFontNames =
        {
            "Microsoft YaHei UI",
            "Microsoft YaHei",
            "PingFang SC",
            "Noto Sans CJK SC",
            "Arial"
        };

        private static readonly string[] SerifFontNames =
        {
            "Times New Roman",
            "Times",
            "Liberation Serif",
            "Consolas",
            "Arial"
        };

        private const string AsciiPrewarmChars =
            "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz" +
            "+-*/%.:,;!?()[]{}<>~@#$&=_ \"'\\|∞";

        private const string CommonCjkPrewarmChars =
            "的一是在不了有和人这中大为上个国我以要他时来用们生到作地于出就分对成会可主发年动同工也能下过子说产种面而方后多定行学法所民得经十三之进着等部度家电力里如水化高自二理起小物现实加量都两体制机当使点从业本去把性好应开它合还因由其些然前外天政四日那社义事平形相全表间样与关各重新线内数正心反你明看原又么利比或但质气第向道命此变条只没结解问意建月公无系军很情者最立代想已通并提直题党程展五果料象员革位入常文总次品式活设及管特件长求老头基资边流路级少图山统接知较将组见计别她手角期根论运农指几九区强放决西被干做必战先回则任取据处队南给色光门即保治北造百规热领七海口东导器压志世金增争济阶油思术极交受联什认六共权收证改清己美再采转更单风切打白教速花带安场身车例真务具万每目至达走积示议声报斗完类八离华名确才科张信马节话米整空元况今集温传土许步群广石记需段研界拉林律叫且究观越织装影算低持音众书布复容儿须际商非验连断深难近矿千周委素技备半办青省列习响约支般史感劳便团往酸历市克何除消构府称太准精值号率族维划选标写存候毛亲快效斯院查江型眼王按格养易置派层片始却专状育厂京识适属圆包火住调满县局照参红细引听该铁价严" +
            "点击投骰撕毁确认取消返回关闭开局对局准备房间商店奖励事件传送玩家等级金币胜场回合当前选择分辨率窗口化全屏显示模式镜头跟随性能优化难度普通新手困难开发者模式设置恢复默认继续重开退出走开免费跳过战斗攻击防御生命护盾卡槽牌库弃牌手牌工具伙伴武器道具阵营触发效果状态数值获得失去秒回合结束移动" +
            "碎片目标装配背包满中毒灼烧再生充能减速加速首领轮次连击窃取伤害治疗永久融合改造额外随机摧毁邻格双方平局获胜失败逃跑避开路障铁丝网未知小径委托神秘饮料黑市粉碎机①②③预备栏";

        private static readonly int[] UiPrewarmSizes =
        {
            10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28, 30, 34
        };
        private static readonly int[] SerifPrewarmSizes = { 14, 16, 18, 20, 22, 24, 30, 42, 48, 52, 54, 55, 56, 104 };

        private static DynamicFontGuard instance;
        private static Font sharedUiFont;
        private static Font sharedSerifFont;
        private static readonly HashSet<Font> PendingRebuiltFonts = new HashSet<Font>();
        private static bool hookRegistered;
        private static bool isRefreshing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (hookRegistered)
            {
                Font.textureRebuilt -= OnFontTextureRebuilt;
                hookRegistered = false;
            }

            PendingRebuiltFonts.Clear();
            isRefreshing = false;
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureGuardRegistered();
            GetUiFont();
            GetSerifFont();
        }

        public static Font GetUiFont()
        {
            if (Application.isPlaying)
            {
                EnsureGuardRegistered();
            }

            if (sharedUiFont != null)
            {
                return sharedUiFont;
            }

            sharedUiFont = Font.CreateDynamicFontFromOSFont(UiFontNames, 22);
            if (sharedUiFont == null)
            {
                sharedUiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            if (sharedUiFont != null)
            {
                sharedUiFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
                PrewarmUiFont(sharedUiFont);
            }

            return sharedUiFont;
        }

        public static Font GetSerifFont()
        {
            if (Application.isPlaying)
            {
                EnsureGuardRegistered();
            }

            if (sharedSerifFont != null)
            {
                return sharedSerifFont;
            }

            sharedSerifFont = Font.CreateDynamicFontFromOSFont(SerifFontNames, 42);
            if (sharedSerifFont == null)
            {
                return GetUiFont();
            }

            sharedSerifFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
            PrewarmSerifFont(sharedSerifFont);
            return sharedSerifFont;
        }

        private static void EnsureGuardRegistered()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (!hookRegistered)
            {
                Font.textureRebuilt -= OnFontTextureRebuilt;
                Font.textureRebuilt += OnFontTextureRebuilt;
                hookRegistered = true;
            }

            if (instance != null)
            {
                return;
            }

            GameObject guardObject = new GameObject("DynamicFontGuard");
            guardObject.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(guardObject);
            instance = guardObject.AddComponent<DynamicFontGuard>();
        }

        private static void OnFontTextureRebuilt(Font rebuiltFont)
        {
            if (isRefreshing || rebuiltFont == null)
            {
                return;
            }

            PendingRebuiltFonts.Add(rebuiltFont);
        }

        private void LateUpdate()
        {
            if (PendingRebuiltFonts.Count == 0)
            {
                return;
            }

            isRefreshing = true;
            try
            {
                Text[] activeTexts = FindObjectsByType<Text>(
                    FindObjectsInactive.Exclude,
                    FindObjectsSortMode.None);
                for (int index = 0; index < activeTexts.Length; index++)
                {
                    Text label = activeTexts[index];
                    if (label == null || !label.isActiveAndEnabled)
                    {
                        continue;
                    }

                    if (PendingRebuiltFonts.Contains(label.font))
                    {
                        label.SetVerticesDirty();
                        label.SetMaterialDirty();
                    }
                }
            }
            finally
            {
                PendingRebuiltFonts.Clear();
                isRefreshing = false;
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        public static void PrewarmUiText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Font font = GetUiFont();
            if (font == null)
            {
                return;
            }

            int[] sizes = { 12, 13, 14, 15, 16, 18, 24 };
            for (int index = 0; index < sizes.Length; index++)
            {
                int size = sizes[index];
                font.RequestCharactersInTexture(text, size, FontStyle.Normal);
                font.RequestCharactersInTexture(text, size, FontStyle.Bold);
            }
        }

        private static void PrewarmUiFont(Font font)
        {
            if (font == null)
            {
                return;
            }

            for (int index = 0; index < UiPrewarmSizes.Length; index++)
            {
                int size = UiPrewarmSizes[index];
                font.RequestCharactersInTexture(AsciiPrewarmChars, size, FontStyle.Normal);
                font.RequestCharactersInTexture(AsciiPrewarmChars, size, FontStyle.Bold);
            }

            int[] cjkSizes = { 10, 11, 12, 13, 14, 15, 16, 18, 22, 24, 28, 30 };
            for (int index = 0; index < cjkSizes.Length; index++)
            {
                int size = cjkSizes[index];
                font.RequestCharactersInTexture(CommonCjkPrewarmChars, size, FontStyle.Normal);
                font.RequestCharactersInTexture(CommonCjkPrewarmChars, size, FontStyle.Bold);
            }
        }

        private static void PrewarmSerifFont(Font font)
        {
            if (font == null)
            {
                return;
            }

            for (int index = 0; index < SerifPrewarmSizes.Length; index++)
            {
                int size = SerifPrewarmSizes[index];
                font.RequestCharactersInTexture(AsciiPrewarmChars, size, FontStyle.Normal);
                font.RequestCharactersInTexture(AsciiPrewarmChars, size, FontStyle.Bold);
            }
        }
    }

    /// <summary>
    /// 全局 UI 点击音效分发器：复刻主界面聚焦音效（SFX/paper_hover，音量 0.65），
    /// 自动应用于所有可交互 UI 点击，但排除主界面五个选项按钮、卡牌点击看详情以及卡槽内部调整。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiClickSfx : MonoBehaviour
    {
        private const string ClipResourcePath = "SFX/paper_hover";
        private const float SfxVolume = 0.65f;

        private static UiClickSfx instance;
        private static AudioClip sharedClip;

        private AudioSource audioSource;
        private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(16);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
        }

        public static void Play()
        {
            EnsureInstance();
            if (instance != null && instance.audioSource != null && sharedClip != null)
            {
                instance.audioSource.PlayOneShot(sharedClip, SfxVolume);
            }
        }

        private static void EnsureInstance()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (sharedClip == null)
            {
                sharedClip = Resources.Load<AudioClip>(ClipResourcePath);
            }

            if (instance != null)
            {
                return;
            }

            GameObject go = new GameObject("UiClickSfx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UiClickSfx>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }

            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = 1f;

            if (sharedClip == null)
            {
                sharedClip = Resources.Load<AudioClip>(ClipResourcePath);
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void Update()
        {
            if (!Input.GetMouseButtonDown(0))
            {
                return;
            }

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return;
            }

            PointerEventData pointerData = new PointerEventData(eventSystem)
            {
                position = Input.mousePosition
            };

            raycastResults.Clear();
            eventSystem.RaycastAll(pointerData, raycastResults);
            if (raycastResults.Count == 0)
            {
                return;
            }

            GameObject hit = raycastResults[0].gameObject;
            if (hit == null || IsExcludedUiTarget(hit))
            {
                return;
            }

            GameObject clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            if (clickHandler == null || IsExcludedClickHandler(clickHandler))
            {
                return;
            }

            Selectable selectable = clickHandler.GetComponent<Selectable>();
            if (selectable != null && (!selectable.IsActive() || !selectable.IsInteractable()))
            {
                return;
            }

            Play();
        }

        private static bool IsExcludedUiTarget(GameObject hit)
        {
            if (hit.GetComponentInParent<StartMenuOptionView>() != null ||
                hit.GetComponentInParent<StartMenuOptionHitArea>() != null)
            {
                return true;
            }

            if (hit.GetComponentInParent<CardBandSceneView>() != null ||
                hit.GetComponentInParent<CardBandLayoutDriver>() != null ||
                hit.GetComponentInParent<CardBandDragHandler>() != null ||
                hit.GetComponentInParent<TopEnemyCardBandView>() != null ||
                hit.GetComponentInParent<CodexSimCardBandView>() != null)
            {
                return true;
            }

            return false;
        }

        private static bool IsExcludedClickHandler(GameObject clickHandler)
        {
            return clickHandler.GetComponent<CardHoverTarget>() != null;
        }
    }
}
