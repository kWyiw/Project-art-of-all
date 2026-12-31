using System.IO;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 离线预览 Map2 右下角正式实装的实时真 3D 投影 D6 骰子 UI（方案 B）各核心状态。
/// 菜单：Tools/Project Art of All/Preview Dice Schemes
/// 批处理入口：-executeMethod DiceSchemePreview.RenderBatch
/// </summary>
public static class DiceSchemePreview
{
    private const int Width = 1680;
    private const int Height = 920;
    private const int UiLayer = 5;
    private const string OutputPath = "_tmp/dice_schemes_unity_preview.png";

    private static readonly Color BackdropColor = new Color(0.8431f, 0.8627f, 0.8902f, 1f);      // #D7DCE3
    private static readonly Color HeaderBgColor = new Color(0.0706f, 0.0784f, 0.1020f, 1f);      // #12141A
    private static readonly Color TacticalYellow = new Color(0.9686f, 0.7804f, 0.0588f, 1f);     // #F7C70F
    private static readonly Color RhodesCyan = new Color(0.0000f, 0.6588f, 0.9804f, 1f);         // #00A8FA
    private static readonly Color CardBgColor = new Color(0.9176f, 0.9333f, 0.9569f, 1f);        // #EAEEF4
    private static readonly Color CardBorderColor = new Color(0.7529f, 0.7843f, 0.8353f, 1f);    // #C0C8D5
    private static readonly Color MutedSlate = new Color(0.3608f, 0.4000f, 0.4627f, 1f);         // #5C6676

    private readonly struct SnapshotSpec
    {
        public readonly string Tag;
        public readonly string Detail;
        public readonly DicePanelVisualState State;
        public readonly int Value;
        public readonly int Modifier;
        public readonly string StatusLabel;
        public readonly bool HoverSpin;

        public SnapshotSpec(
            string tag,
            string detail,
            DicePanelVisualState state,
            int value,
            int modifier,
            string statusLabel,
            bool hoverSpin = false)
        {
            Tag = tag;
            Detail = detail;
            State = state;
            Value = value;
            Modifier = modifier;
            StatusLabel = statusLabel;
            HoverSpin = hoverSpin;
        }
    }

    private static readonly SnapshotSpec[] Snapshots =
    {
        new SnapshotSpec("READY · IDLE", "固定轻浮 · +1 修正", DicePanelVisualState.Ready, 0, 1, null),
        new SnapshotSpec("READY · HOVER", "悬停 3D 加速旋转", DicePanelVisualState.Ready, 0, 1, null, hoverSpin: true),
        new SnapshotSpec("ROLLING", "抛起多轴 3D 狂转", DicePanelVisualState.Rolling, 4, 1, null),
        new SnapshotSpec("RESOLVED · 6+1", "精准定格 6 点 · 金角标", DicePanelVisualState.Resolved, 6, 1, null),
        new SnapshotSpec("RESOLVED · 1", "精准定格 1 点 · 红点警示", DicePanelVisualState.Resolved, 1, 0, null),
        new SnapshotSpec("STANDBY", "灰石膏贴地 · 锁定斜纹", DicePanelVisualState.Standby, 0, 0, "P2 TURN"),
    };

    [MenuItem("Tools/Project Art of All/Preview Dice Schemes")]
    public static void RenderBatch()
    {
        RenderPreviewGrid(OutputPath);
    }

    private static void RenderPreviewGrid(string path)
    {
        GameObject cameraObject = new GameObject("DiceSchemePreviewCamera", typeof(Camera));
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = BackdropColor;
        camera.orthographic = true;
        camera.orthographicSize = Height / 200f;
        camera.cullingMask = 1 << UiLayer;
        camera.transform.position = new Vector3(0f, 0f, -10f);

        RenderTexture target = new RenderTexture(Width, Height, 24);
        target.Create();
        camera.targetTexture = target;

        GameObject canvasObject = new GameObject(
            "DiceSchemePreviewCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));
        canvasObject.layer = UiLayer;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1f;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        Font uiFont = DynamicFontGuard.GetUiFont();
        if (uiFont == null)
        {
            uiFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "SimHei", "Arial" },
                22);
        }

        Font serifFont = DynamicFontGuard.GetSerifFont();
        if (serifFont == null)
        {
            serifFont = uiFont;
        }

        GameObject backdrop = CreateRectImage(canvasRect, "Backdrop", BackdropColor, 0f, 0f, Width, Height);
        Stretch(backdrop.GetComponent<RectTransform>());

        GameObject headerBar = CreateRectImage(canvasRect, "HeaderBar", HeaderBgColor, 0f, 0f, Width, 74f);
        CreateRectImage(headerBar.transform, "HeaderAccent", TacticalYellow, 0f, -70f, Width, 4f);

        CreateLabel(
            headerBar.transform,
            "Title",
            "MAP2 DICE HUD // REALTIME 3D PROJECTION D6 (SCHEME B · FINAL)",
            serifFont,
            24,
            FontStyle.Bold,
            Color.white,
            TextAnchor.MiddleLeft,
            40f,
            -6f,
            1180f,
            36f);

        CreateLabel(
            headerBar.transform,
            "Subtitle",
            "220×188 Visual Stage + 274×276 Raycast Shield  ·  uGUI Real-Time 3D Cube Projection  ·  Hover Spin + High-Toss Tumble",
            uiFont,
            13,
            FontStyle.Normal,
            new Color(0.75f, 0.78f, 0.84f, 1f),
            TextAnchor.MiddleLeft,
            40f,
            -42f,
            1240f,
            24f);

        const float SideMargin = 60f;
        const float TopMargin = 104f;
        const float ColGap = 30f;
        const float RowGap = 28f;
        const float CardW = 500f;
        const float CardH = 372f;

        for (int i = 0; i < Snapshots.Length; i++)
        {
            int col = i % 3;
            int row = i / 3;
            float x = SideMargin + col * (CardW + ColGap);
            float y = TopMargin + row * (CardH + RowGap);
            SnapshotSpec spec = Snapshots[i];

            GameObject border = CreateRectImage(
                canvasRect,
                "Card_" + i + "_Border",
                CardBorderColor,
                x - 1f,
                -(y - 1f),
                CardW + 2f,
                CardH + 2f);

            GameObject card = CreateRectImage(
                border.transform,
                "CardSurface",
                CardBgColor,
                1f,
                -1f,
                CardW,
                CardH);
            RectTransform cardRect = card.GetComponent<RectTransform>();

            Color badgeAccent = row == 0 ? TacticalYellow : RhodesCyan;
            GameObject tagBg = CreateRectImage(cardRect, "StateTagBg", HeaderBgColor, 16f, -14f, 148f, 24f);
            CreateLabel(
                tagBg.transform,
                "StateTagLabel",
                spec.Tag,
                serifFont,
                12,
                FontStyle.Bold,
                badgeAccent,
                TextAnchor.MiddleCenter,
                0f,
                0f,
                148f,
                24f);

            CreateLabel(
                cardRect,
                "StateDetailLabel",
                spec.Detail,
                uiFont,
                13,
                FontStyle.Bold,
                MutedSlate,
                TextAnchor.MiddleLeft,
                176f,
                -14f,
                308f,
                24f);

            DicePanelSchemeBView view = DicePanelSchemeBView.Create(cardRect, uiFont);
            RectTransform viewRect = view.RootRect;
            viewRect.anchorMin = new Vector2(0.5f, 0.5f);
            viewRect.anchorMax = new Vector2(0.5f, 0.5f);
            viewRect.pivot = new Vector2(0.5f, 0.5f);
            viewRect.anchoredPosition = new Vector2(0f, -24f);

            if (spec.HoverSpin)
            {
                view.SetHoverSpinPreviewSnapshot(spec.Modifier);
            }
            else
            {
                view.SetPreviewSnapshot(spec.State, spec.Value, spec.Modifier, spec.StatusLabel);
            }
        }

        SetLayerRecursively(canvasObject, UiLayer);
        Canvas.ForceUpdateCanvases();
        camera.Render();

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
        texture.Apply();
        RenderTexture.active = previous;

        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, texture.EncodeToPNG());
        Debug.Log("[DiceSchemePreview] wrote " + path);

        Object.DestroyImmediate(texture);
        Object.DestroyImmediate(canvasObject);
        Object.DestroyImmediate(cameraObject);
        target.Release();
        Object.DestroyImmediate(target);
    }

    private static GameObject CreateRectImage(
        Transform parent,
        string name,
        Color color,
        float x,
        float y,
        float width,
        float height)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);

        Image image = obj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return obj;
    }

    private static Text CreateLabel(
        Transform parent,
        string name,
        string content,
        Font font,
        int fontSize,
        FontStyle style,
        Color color,
        TextAnchor alignment,
        float x,
        float y,
        float width,
        float height)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);
        Text text = obj.GetComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.raycastTarget = false;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        root.layer = layer;
        Transform t = root.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            SetLayerRecursively(t.GetChild(i).gameObject, layer);
        }
    }
}
