using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Real Play Mode regression: leave Home with a forced two-step move, stop at
    /// the first Map2 junction, and verify the player-facing direction controls
    /// are visible and raycastable.
    /// </summary>
    [InitializeOnLoad]
    public static class ForkChoiceRuntimeProbe
    {
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string RunKey = "Paoa.ForkChoiceRuntimeProbe.Run";
        private const string PreviousDeveloperModeKey =
            "Paoa.ForkChoiceRuntimeProbe.PreviousDeveloperMode";
        private const string PreviousAutoQualityKey =
            "Paoa.ForkChoiceRuntimeProbe.PreviousAutoQuality";
        private static readonly double TimeoutSeconds = 20d;
        private static double startedAt;
        private static double nextActionAt;
        private static int stage;
        private static bool previousDeveloperMode;
        private static bool previousAutoQuality;

        static ForkChoiceRuntimeProbe()
        {
            if (!SessionState.GetBool(RunKey, false))
            {
                return;
            }

            previousDeveloperMode =
                SessionState.GetBool(PreviousDeveloperModeKey, false);
            previousAutoQuality =
                SessionState.GetBool(PreviousAutoQualityKey, true);
            stage = 0;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Single);
            previousDeveloperMode = GameSettings.DeveloperMode;
            previousAutoQuality = GameSettings.AutoQuality;
            SessionState.SetBool(RunKey, true);
            SessionState.SetBool(PreviousDeveloperModeKey, previousDeveloperMode);
            SessionState.SetBool(PreviousAutoQualityKey, previousAutoQuality);
            GameSession.Reset();
            GameSession.SelectedMapId = MapCatalog.SweetRingId;
            GameSettings.DeveloperMode = true;
            GameSettings.AutoQuality = false;

            stage = 0;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || stage != 0)
            {
                return;
            }

            stage = 1;
            nextActionAt = EditorApplication.timeSinceStartup + 1d;
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (stage == 0 && EditorApplication.isPlaying)
            {
                stage = 1;
                nextActionAt = now + 1d;
                return;
            }

            if (now - startedAt > TimeoutSeconds)
            {
                Finish(false, "timed out waiting for the fork prompt");
                return;
            }

            if (stage == 1 && now >= nextActionAt)
            {
                BoardGameplayController gameplay =
                    Object.FindObjectOfType<BoardGameplayController>();
                if (gameplay == null)
                {
                    return;
                }

                gameplay.DebugRollDice(2);
                stage = 2;
                nextActionAt = now + 1.2d;
                return;
            }

            if (stage != 2 || now < nextActionAt)
            {
                return;
            }

            BoardHudController hud = Object.FindObjectOfType<BoardHudController>();
            Transform panel = hud != null
                ? hud.transform
                    .GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(item => item.name == "ForkChoicePanel")
                : null;
            Transform arrows = hud != null
                ? hud.transform
                    .GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(item => item.name == "ForkArrowLayer")
                : null;
            if (panel == null || arrows == null)
            {
                Finish(false, "fork panel or arrow layer was not created");
                return;
            }

            Button[] panelButtons = panel.GetComponentsInChildren<Button>(true)
                .Where(button => button.gameObject.activeInHierarchy)
                .ToArray();
            int activeArrows = arrows.Cast<Transform>()
                .Count(item => item.gameObject.activeInHierarchy);
            bool panelVisible = panel.gameObject.activeInHierarchy;
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Camera uiCamera = canvas != null &&
                canvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? canvas.worldCamera
                    : null;
            int raycastButtons = panelButtons.Count(button =>
                IsRaycastable(button, canvas, uiCamera));
            for (int index = 0; index < panelButtons.Length; index++)
            {
                Image image = panelButtons[index].GetComponent<Image>();
                RectTransform rect = panelButtons[index].GetComponent<RectTransform>();
                IsRaycastable(
                    panelButtons[index],
                    canvas,
                    uiCamera,
                    out string blocker);
                Debug.Log(string.Concat(
                    "[fork-runtime-button] index=",
                    index.ToString(),
                    " image=",
                    image != null && image.enabled ? "1" : "0",
                    " raycastTarget=",
                    image != null && image.raycastTarget ? "1" : "0",
                    " alpha=",
                    image != null ? image.color.a.ToString("F2") : "n/a",
                    " scale=",
                    rect.localScale.x.ToString("F2"),
                    " sibling=",
                    rect.GetSiblingIndex().ToString(),
                    " blocker=",
                    blocker));
            }

            Debug.Log(string.Concat(
                "[fork-runtime] panel=",
                panelVisible ? "1" : "0",
                " buttons=",
                panelButtons.Length.ToString(),
                " raycast=",
                raycastButtons.ToString(),
                " arrows=",
                activeArrows.ToString()));
            Finish(
                panelVisible && panelButtons.Length == 2 &&
                raycastButtons == 2 && activeArrows >= 2,
                "runtime fork controls were incomplete");
        }

        private static bool IsRaycastable(
            Button button,
            Canvas canvas,
            Camera uiCamera)
        {
            return IsRaycastable(button, canvas, uiCamera, out _);
        }

        private static bool IsRaycastable(
            Button button,
            Canvas canvas,
            Camera uiCamera,
            out string blocker)
        {
            blocker = "none";
            if (button == null || !button.IsInteractable() ||
                canvas == null ||
                canvas.GetComponent<GraphicRaycaster>() == null ||
                EventSystem.current == null)
            {
                blocker = "missing raycast setup";
                return false;
            }

            RectTransform rect = button.GetComponent<RectTransform>();
            Vector3 screen = RectTransformUtility.WorldToScreenPoint(
                uiCamera,
                rect.TransformPoint(rect.rect.center));
            PointerEventData pointer = new PointerEventData(EventSystem.current)
            {
                position = screen
            };
            List<RaycastResult> hits = new List<RaycastResult>();
            canvas.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
            bool hitButton = hits.Any(hit =>
                hit.gameObject == button.gameObject ||
                hit.gameObject.transform.IsChildOf(button.transform));
            if (!hitButton)
            {
                blocker = hits.Count == 0
                    ? "no raycast hit"
                    : string.Join(",", hits.Select(hit => hit.gameObject.name));
            }

            Debug.Log(string.Concat(
                "[fork-runtime-ray] button=",
                button.name,
                " screen=",
                screen.x.ToString("F1"),
                ",",
                screen.y.ToString("F1"),
                " hits=",
                hits.Count == 0
                    ? "none"
                    : string.Join(",", hits.Select(hit => hit.gameObject.name))));
            return hitButton;
        }

        private static void Finish(bool passed, string failure)
        {
            if (stage >= 10)
            {
                return;
            }

            stage = 10;
            SessionState.EraseBool(RunKey);
            SessionState.EraseBool(PreviousDeveloperModeKey);
            SessionState.EraseBool(PreviousAutoQualityKey);
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            GameSettings.DeveloperMode = previousDeveloperMode;
            GameSettings.AutoQuality = previousAutoQuality;
            if (!passed)
            {
                Debug.LogError("[fork-runtime] " + failure);
            }
            else
            {
                Debug.Log("[fork-runtime] complete");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(passed ? 0 : 1);
        }
    }
}
