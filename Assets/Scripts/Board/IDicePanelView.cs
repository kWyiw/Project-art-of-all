using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    public enum DicePanelVisualState
    {
        Ready = 0,
        Rolling = 1,
        Resolved = 2,
        Standby = 3,
        DebugInput = 4,
    }

    /// <summary>
    /// 局内右下角 D6 骰子 HUD 视图接口。
    /// </summary>
    public interface IDicePanelView
    {
        RectTransform RootRect { get; }
        Button InteractableButton { get; }
        GameObject RootObject { get; }
        bool IsRollingAnimationActive { get; }

        void SetInteractable(bool interactable);
        void SetModifier(int modifier);
        void SetResult(int displayValue, int appliedModifier, bool animateRoll = true, string actorLabel = null);
        void ResetToReady(int activeModifier);
        void SetStandby(string statusLabel = null);
        void SetDebugInput(string buffer, string hintText);
        void CancelDebugInput();

        /// <summary>
        /// 直接将视图切换到指定静态快照，供离线预览或截图检查使用。
        /// </summary>
        void SetPreviewSnapshot(
            DicePanelVisualState state,
            int value,
            int modifier,
            string statusLabel = null);
    }
}
