using UnityEditor;
using UnityEngine;
#if UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
#endif

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 使用 Tab + 鼠标左键拖动 模拟鼠标中键拖动（平移 Scene 视图）。
    /// 支持 2D / 3D 模式及高 DPI 屏幕，按住 Tab 时自动显示手形光标。
    /// 可通过菜单 Tools/Project Art of All/Tab + 左键模拟鼠标中键 随时开关。
    /// </summary>
    [InitializeOnLoad]
    internal static class TabMiddleMouseEmulator
    {
        private const string MenuPath = "Tools/Project Art of All/Tab + 左键模拟鼠标中键";
        private const string PrefKey = "ProjectArtOfAll.Editor.TabMiddleMouseEmulator.Enabled";
        private static readonly int ControlHash = "TabMiddleMousePan".GetHashCode();

        private static bool s_Enabled;
        private static bool s_IsPanning;
        private static int s_ActiveControlId;
        private static SceneView s_ActiveSceneView;
#if UNITY_EDITOR_WIN
        private static bool s_LastTabHeld;
#else
        private static bool s_TabHeldFallback;
#endif

#if UNITY_EDITOR_WIN
        private const int VkLButton = 0x01;
        private const int VkTab = 0x09;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
#endif

        static TabMiddleMouseEmulator()
        {
            s_Enabled = EditorPrefs.GetBool(PrefKey, true);
            SceneView.beforeSceneGui -= OnBeforeSceneGui;
            SceneView.beforeSceneGui += OnBeforeSceneGui;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            AssemblyReloadEvents.beforeAssemblyReload -= ResetPanState;
            AssemblyReloadEvents.beforeAssemblyReload += ResetPanState;
        }

        [MenuItem(MenuPath, false, 2000)]
        private static void ToggleEnabled()
        {
            s_Enabled = !s_Enabled;
            EditorPrefs.SetBool(PrefKey, s_Enabled);
            if (!s_Enabled)
            {
                ResetPanState();
            }

            SceneView.RepaintAll();
            Debug.Log($"[TabMiddleMouseEmulator] Tab + 左键模拟鼠标中键已{(s_Enabled ? "开启" : "关闭")}。");
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleEnabledValidate()
        {
            Menu.SetChecked(MenuPath, s_Enabled);
            return true;
        }

        private static void OnEditorUpdate()
        {
            if (!s_Enabled)
            {
                return;
            }

#if UNITY_EDITOR_WIN
            if (s_IsPanning && !IsLeftMouseButtonDownWin())
            {
                ResetPanState();
                SceneView.RepaintAll();
            }

            bool tabHeld = IsTabHeldWin();
            if (tabHeld != s_LastTabHeld)
            {
                s_LastTabHeld = tabHeld;
                if (EditorWindow.mouseOverWindow is SceneView hoveredSceneView)
                {
                    hoveredSceneView.Repaint();
                }
            }
#endif
        }

        private static void OnBeforeSceneGui(SceneView sceneView)
        {
            if (!s_Enabled || sceneView == null)
            {
                return;
            }

            Event e = Event.current;
            if (e == null)
            {
                return;
            }

            UpdateFallbackTabState(e);

            bool hasOtherModifiers = e.alt || e.control || e.command;
            bool tabHeld = IsTabHeld() && !hasOtherModifiers;

            // 防卡死兜底：热控件丢失或左键已松开时及时复位
            if (s_IsPanning && s_ActiveSceneView == sceneView)
            {
                if (GUIUtility.hotControl != s_ActiveControlId
#if UNITY_EDITOR_WIN
                    || !IsLeftMouseButtonDownWin()
#endif
                    )
                {
                    ResetPanState();
                }
            }

            int controlId = GUIUtility.GetControlID(ControlHash, FocusType.Passive);

            // 未在文本框输入时，拦截 Tab 防止切换 Scene 视图控件焦点
            if ((e.type == EventType.KeyDown || e.type == EventType.KeyUp)
                && e.keyCode == KeyCode.Tab
                && !hasOtherModifiers
                && !EditorGUIUtility.editingTextField)
            {
                if (e.type == EventType.KeyDown)
                {
                    e.Use();
                }

                sceneView.Repaint();
                return;
            }

            // 显示手形光标反馈
            if ((s_IsPanning && s_ActiveSceneView == sceneView)
                || (tabHeld && !EditorGUIUtility.editingTextField))
            {
                EditorGUIUtility.AddCursorRect(
                    new Rect(0f, 0f, sceneView.position.width, sceneView.position.height),
                    MouseCursor.Pan);
            }

            switch (e.type)
            {
                case EventType.MouseDown:
                    if (tabHeld
                        && e.button == 0
                        && !EditorGUIUtility.editingTextField
                        && GUIUtility.hotControl == 0)
                    {
                        s_IsPanning = true;
                        s_ActiveControlId = controlId;
                        s_ActiveSceneView = sceneView;
                        GUIUtility.hotControl = controlId;
                        e.Use();
                        sceneView.Repaint();
                    }
                    break;

                case EventType.MouseDrag:
                    if (s_IsPanning
                        && s_ActiveSceneView == sceneView
                        && GUIUtility.hotControl == s_ActiveControlId)
                    {
                        PanSceneView(sceneView, e.delta);
                        e.Use();
                        sceneView.Repaint();
                    }
                    break;

                case EventType.MouseUp:
                    if (s_IsPanning
                        && s_ActiveSceneView == sceneView
                        && e.button == 0)
                    {
                        ResetPanState();
                        e.Use();
                        sceneView.Repaint();
                    }
                    break;
            }
        }

        private static void PanSceneView(SceneView sceneView, Vector2 guiDelta)
        {
            if (guiDelta == Vector2.zero)
            {
                return;
            }

            Camera cam = sceneView.camera;
            if (cam == null)
            {
                return;
            }

            float pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            Vector3 pivotScreen = cam.WorldToScreenPoint(sceneView.pivot);
            if (pivotScreen.z <= cam.nearClipPlane)
            {
                pivotScreen.z = Mathf.Max(sceneView.cameraDistance, cam.nearClipPlane + 0.1f);
            }

            // GUI 坐标 Y 向下，Screen 坐标 Y 向上：
            // 鼠标右拖 (delta.x > 0) -> 画面右移 -> pivot 左移 (-delta.x)
            // 鼠标下拖 (delta.y > 0) -> 画面下移 -> pivot 上移 (+delta.y)
            Vector3 targetScreen = new Vector3(
                pivotScreen.x - guiDelta.x * pixelsPerPoint,
                pivotScreen.y + guiDelta.y * pixelsPerPoint,
                pivotScreen.z);

            Vector3 worldBefore = cam.ScreenToWorldPoint(pivotScreen);
            Vector3 worldAfter = cam.ScreenToWorldPoint(targetScreen);
            sceneView.pivot += worldAfter - worldBefore;
        }

        private static void ResetPanState()
        {
            if (s_IsPanning && GUIUtility.hotControl == s_ActiveControlId)
            {
                GUIUtility.hotControl = 0;
            }

            s_IsPanning = false;
            s_ActiveControlId = 0;
            s_ActiveSceneView = null;
        }

        private static bool IsTabHeld()
        {
#if UNITY_EDITOR_WIN
            return IsTabHeldWin();
#else
            return s_TabHeldFallback;
#endif
        }

        private static void UpdateFallbackTabState(Event e)
        {
#if !UNITY_EDITOR_WIN
            if (e.keyCode == KeyCode.Tab)
            {
                if (e.type == EventType.KeyDown)
                {
                    s_TabHeldFallback = true;
                }
                else if (e.type == EventType.KeyUp)
                {
                    s_TabHeldFallback = false;
                }
            }
#endif
        }

#if UNITY_EDITOR_WIN
        private static bool IsTabHeldWin()
        {
            return (GetAsyncKeyState(VkTab) & 0x8000) != 0;
        }

        private static bool IsLeftMouseButtonDownWin()
        {
            return (GetAsyncKeyState(VkLButton) & 0x8000) != 0;
        }
#endif
    }
}
