using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.Board
{
    /// <summary>
    /// 四角玩家栏（`棋盘层双栏卡槽UI与拖拽交互规格.md` §2.5）。
    /// 每格显示等级、碎片、胜场、装配/预备栏占用；当前行动者高亮。
    /// 点击弹出对手档案（§2.7），这是界面上唯一能看别人装配栏的入口。
    /// </summary>
    public class PlayerCornerPanels : MonoBehaviour
    {
        private const float PanelWidth = 300f;
        private const float PanelHeight = 74f;
        private const float PanelGap = 6f;
        private const float Margin = 16f;

        private static readonly Color PanelColor = new Color(0.048f, 0.078f, 0.09f, 0.94f);
        private static readonly Color ActiveColor = new Color(0.16f, 0.14f, 0.07f, 0.97f);
        private static readonly Color Brass = new Color(0.92f, 0.69f, 0.27f, 1f);
        private static readonly Color TextColor = new Color(0.94f, 0.93f, 0.88f, 1f);
        private static readonly Color MutedColor = new Color(0.66f, 0.68f, 0.66f, 1f);

        [SerializeField] private List<PanelSlot> slots = new List<PanelSlot>();
        [SerializeField] private Font font;
        private System.Action<int> onClick;

        [System.Serializable]
        private sealed class PanelSlot
        {
            public RectTransform Root;
            public Image Background;
            public Text Title;
            public Text Economy;
            public Text Loadout;
            public Button Button;
            public int PlayerId;
        }

        public static PlayerCornerPanels Create(RectTransform parent, Font font, System.Action<int> onClick)
        {
            GameObject rootObject = new GameObject("PlayerCornerPanels", typeof(RectTransform));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            PlayerCornerPanels panels =
                rootObject.AddComponent<PlayerCornerPanelsScene>();
            panels.font = font;
            panels.onClick = onClick;
            panels.BuildSlots(rect);
            return panels;
        }

        private void BuildSlots(RectTransform root)
        {
            // 四块面板竖着叠在右上角，按座位顺序自上而下：P1、P2、P3、P4。
            for (int i = 0; i < 4; i++)
            {
                PanelSlot slot = new PanelSlot { PlayerId = i };
                slot.Root = CreatePanel(root, i, out slot.Background, out slot.Title,
                    out slot.Economy, out slot.Loadout, out slot.Button);
                int captured = i;
                slot.Button.onClick.AddListener(() => onClick?.Invoke(captured));
                slots.Add(slot);
            }
        }

        private RectTransform CreatePanel(
            RectTransform root,
            int index,
            out Image background,
            out Text title,
            out Text economy,
            out Text loadout,
            out Button button)
        {
            float top = Margin + index * (PanelHeight + PanelGap);
            GameObject panelObject = BoardHudOverlayFactory.CreateBar(
                root,
                "PlayerPanel",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-Margin - PanelWidth, -top - PanelHeight),
                new Vector2(-Margin, -top),
                PanelColor);
            RectTransform rect = panelObject.GetComponent<RectTransform>();
            background = panelObject.GetComponent<Image>();
            button = panelObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;

            title = BoardHudOverlayFactory.CreateText(
                panelObject.transform, "Title", "P" + (index + 1), font, 15, FontStyle.Bold,
                new Vector2(12f, -7f), new Vector2(PanelWidth - 24f, 20f), TextAnchor.UpperLeft);
            title.color = Brass;

            economy = BoardHudOverlayFactory.CreateText(
                panelObject.transform, "Economy", "碎片 0 · 胜场 0", font, 13, FontStyle.Normal,
                new Vector2(12f, -28f), new Vector2(PanelWidth - 24f, 18f), TextAnchor.UpperLeft);
            economy.color = TextColor;

            loadout = BoardHudOverlayFactory.CreateText(
                panelObject.transform, "Loadout", "装配 0/4c · 预备栏 0/10c", font, 12, FontStyle.Normal,
                new Vector2(12f, -47f), new Vector2(PanelWidth - 24f, 18f), TextAnchor.UpperLeft);
            loadout.color = MutedColor;
            return rect;
        }

        /// <summary>把带子高度告诉四角栏：下方两块抬到带子上沿，不然会被卡槽盖住。</summary>
        /// <summary>面板已经集中在右上角，不再随卡槽带高度移动（保留接口，避免调用方分叉）。</summary>
        public void ApplyBandTop(float bandTop)
        {
        }

        public void Refresh(MatchState state, int humanPlayerId, System.Func<MatchPlayerState, int> winsSelector = null)
        {
            if (state == null)
            {
                return;
            }

            for (int i = 0; i < slots.Count; i++)
            {
                PanelSlot slot = slots[i];
                MatchPlayerState player = state.Players.FirstOrDefault(p => p.Id == slot.PlayerId);
                if (player == null)
                {
                    slot.Root.gameObject.SetActive(false);
                    continue;
                }

                slot.Root.gameObject.SetActive(true);
                bool active = state.CurrentPlayer.Id == player.Id;
                slot.Background.color = active ? ActiveColor : PanelColor;

                string who = player.Id == humanPlayerId ? "你" : "对手";
                slot.Title.text = string.Concat(
                    "P", (player.Id + 1).ToString(), "  ", who, "  Lv.", player.Level.ToString());
                slot.Title.color = active ? Brass : TextColor;

                int displayedWins = winsSelector != null ? winsSelector(player) : player.Wins;
                slot.Economy.text = string.Concat(
                    BuildNormaProgress(player, displayedWins));

                int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
                slot.Loadout.text = string.Concat(
                    "装配 ", player.BattleCardWidth.ToString(), "/", capacity.ToString(), "c",
                    "  ·  预备栏 ", player.BagCardWidth.ToString(), "/",
                    LoadoutRules.BagCapacity.ToString(), "c");
            }
        }

        private static string BuildNormaProgress(MatchPlayerState player, int displayedWins)
        {
            const string Highlight = "#F2C14E";
            if (player.Level >= 6)
            {
                return string.Concat(
                    "满级  ·  碎片 ", player.Shards.ToString(),
                    "  ·  胜场 ", displayedWins.ToString());
            }

            if (player.Norma == NormaType.Shard)
            {
                return string.Concat(
                    "目标 碎片 <color=", Highlight, ">",
                    player.Shards.ToString(), "/",
                    NormaRules.GetThreshold(player.Level, NormaType.Shard).ToString(),
                    "</color>  ·  胜场 ", displayedWins.ToString());
            }

            return string.Concat(
                "目标 胜场 <color=", Highlight, ">",
                displayedWins.ToString(), "/",
                NormaRules.GetThreshold(player.Level, NormaType.Wins).ToString(),
                "</color>  ·  碎片 ", player.Shards.ToString());
        }

        internal void BindClick(int playerId, System.Action<int> handler)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].PlayerId == playerId)
                {
                    int captured = playerId;
                    slots[i].Button.onClick.RemoveAllListeners();
                    slots[i].Button.onClick.AddListener(() => handler?.Invoke(captured));
                }
            }
        }

        public void Bind(System.Action<int> handler)
        {
            onClick = handler;
            for (int index = 0; index < slots.Count; index++)
            {
                PanelSlot slot = slots[index];
                if (slot == null || slot.Button == null)
                {
                    continue;
                }

                int captured = slot.PlayerId;
                slot.Button.onClick.RemoveAllListeners();
                slot.Button.onClick.AddListener(() => onClick?.Invoke(captured));
            }
        }
    }

    /// <summary>
    /// 对手档案面板（`棋盘层双栏卡槽UI与拖拽交互规格.md` §2.7）。
    /// 装配栏按真实顺序渲染；预备栏只给三个数字 + 占用条，永远不渲染牌名。
    /// </summary>
    public class OpponentDossierView : MonoBehaviour
    {
        private const float PanelWidth = 372f;
        private const float PanelHeight = 452f;

        private static readonly Color PanelColor = new Color(0.048f, 0.078f, 0.09f, 0.99f);
        private static readonly Color Brass = new Color(0.92f, 0.69f, 0.27f, 1f);
        private static readonly Color TextColor = new Color(0.94f, 0.93f, 0.88f, 1f);
        private static readonly Color MutedColor = new Color(0.66f, 0.68f, 0.66f, 1f);
        private static readonly Color BarColor = new Color(0.20f, 0.16f, 0.10f, 1f);
        private static readonly Color BarFill = new Color(0.89f, 0.64f, 0.20f, 1f);

        [SerializeField] private RectTransform root;
        [SerializeField] private Text title;
        [SerializeField] private Text subtitle;
        [SerializeField] private Text battleHeader;
        [SerializeField] private RectTransform battleRow;
        [SerializeField] private Text bagHeader;
        [SerializeField] private RectTransform bagFill;
        [SerializeField] private Text bagFooter;
        [SerializeField] private Button closeButton;
        [SerializeField] private Font font;

        public bool IsOpen => root != null && root.gameObject.activeSelf;

        public static OpponentDossierView Create(RectTransform parent, Font font, System.Action onClose)
        {
            GameObject rootObject = new GameObject("OpponentDossier", typeof(RectTransform));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            rect.anchoredPosition = new Vector2(-16f, 40f);

            OpponentDossierView view =
                rootObject.AddComponent<OpponentDossierSceneView>();
            view.root = rect;
            view.font = font;
            view.Build(onClose);
            rootObject.SetActive(false);
            return view;
        }

        private void Build(System.Action onClose)
        {
            Image background = gameObject.AddComponent<Image>();
            background.color = PanelColor;
            background.raycastTarget = true;

            title = BoardHudOverlayFactory.CreateText(
                transform, "Title", "Player", font, 22, FontStyle.Bold,
                new Vector2(18f, -16f), new Vector2(PanelWidth - 36f, 30f), TextAnchor.UpperLeft);
            title.color = Brass;

            subtitle = BoardHudOverlayFactory.CreateText(
                transform, "Subtitle", string.Empty, font, 15, FontStyle.Normal,
                new Vector2(18f, -50f), new Vector2(PanelWidth - 36f, 22f), TextAnchor.UpperLeft);
            subtitle.color = TextColor;

            battleHeader = BoardHudOverlayFactory.CreateText(
                transform, "BattleHeader", "装配栏", font, 15, FontStyle.Bold,
                new Vector2(18f, -88f), new Vector2(PanelWidth - 36f, 22f), TextAnchor.UpperLeft);
            battleHeader.color = Brass;

            GameObject rowObject = new GameObject("BattleRow", typeof(RectTransform));
            battleRow = rowObject.GetComponent<RectTransform>();
            battleRow.SetParent(transform, false);
            battleRow.anchorMin = new Vector2(0f, 1f);
            battleRow.anchorMax = new Vector2(1f, 1f);
            battleRow.pivot = new Vector2(0f, 1f);
            battleRow.anchoredPosition = new Vector2(18f, -116f);
            battleRow.sizeDelta = new Vector2(-36f, 34f);

            bagHeader = BoardHudOverlayFactory.CreateText(
                transform, "BagHeader", "预备栏", font, 15, FontStyle.Bold,
                new Vector2(18f, -292f), new Vector2(PanelWidth - 36f, 22f), TextAnchor.UpperLeft);
            bagHeader.color = Brass;

            GameObject barObject = BoardHudOverlayFactory.CreateBar(
                transform, "BagBar",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -320f), new Vector2(PanelWidth - 18f, -306f),
                BarColor);
            bagFill = BoardHudOverlayFactory.CreateBar(
                barObject.transform, "Fill",
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, Vector2.zero, BarFill).GetComponent<RectTransform>();

            bagFooter = BoardHudOverlayFactory.CreateText(
                transform, "BagFooter", string.Empty, font, 13, FontStyle.Normal,
                new Vector2(18f, -330f), new Vector2(PanelWidth - 36f, 60f), TextAnchor.UpperLeft);
            bagFooter.color = MutedColor;

            GameObject closeObject = BoardHudOverlayFactory.CreateBar(
                transform, "Close",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-118f, -14f), new Vector2(-14f, -44f),
                new Color(0.24f, 0.20f, 0.10f, 1f));
            closeButton = closeObject.AddComponent<Button>();
            closeButton.transition = Selectable.Transition.None;
            closeButton.onClick.AddListener(() => onClose?.Invoke());
            Text closeLabel = BoardHudOverlayFactory.CreateText(
                closeObject.transform, "Label", "关闭", font, 14, FontStyle.Bold,
                new Vector2(0f, -6f), new Vector2(104f, 22f), TextAnchor.MiddleCenter);
            closeLabel.color = TextColor;
        }

        public void Show(MatchPlayerState player, int? displayedWinsOverride = null)
        {
            if (player == null)
            {
                Hide();
                return;
            }

            gameObject.SetActive(true);
            title.text = string.Concat("P", (player.Id + 1).ToString(), "  ", player.Name);
            int displayedWins = displayedWinsOverride ?? player.Wins;
            if (player.Level >= 6)
            {
                subtitle.text = string.Concat(
                    "Lv.6 已满级    碎片 ", player.Shards.ToString(),
                    "    胜场 ", displayedWins.ToString());
            }
            else
            {
                int target = NormaRules.GetThreshold(player.Level, player.Norma);
                int current = player.Norma == NormaType.Shard
                    ? player.Shards
                    : displayedWins;
                subtitle.text = string.Concat(
                    "Lv.", player.Level.ToString(),
                    "    目标", player.Norma == NormaType.Shard ? "碎片 " : "胜场 ",
                    current.ToString(), "/", target.ToString(),
                    "    碎片 ", player.Shards.ToString(),
                    "    胜场 ", displayedWins.ToString());
            }

            int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
            battleHeader.text = string.Concat(
                "装配栏 ", player.BattleCardWidth.ToString(), "c / ", capacity.ToString(), "c");

            for (int i = battleRow.childCount - 1; i >= 0; i--)
            {
                Destroy(battleRow.GetChild(i).gameObject);
            }

            float x = 0f;
            foreach (CardInstance card in player.BattleCards)
            {
                float width = 30f * card.Definition.SlotSize;
                CreateBattleChip(card, x, width);
                x += width + 6f;
            }

            int remaining = capacity - player.BattleCardWidth;
            for (int i = 0; i < remaining; i++)
            {
                CreateLockedChip(x);
                x += 36f;
            }

            List<CardInstance> bag = player.OwnedCards.Where(card => !player.IsEquipped(card)).ToList();
            int bagWidth = bag.Sum(card => card.Definition.SlotSize);
            int bagCount = bag.Count;
            int bagValue = player.OwnedCards.Sum(player.EffectiveCardValue);

            bagHeader.text = string.Concat(
                "预备栏 ", bagWidth.ToString(), "c / ", LoadoutRules.BagCapacity.ToString(), "c",
                "  ·  ", bagCount.ToString(), " 张",
                "  ·  总价值 ", bagValue.ToString());
            bagFooter.text = "（具体牌不公开：这里只有占用量与总价值）";

            float ratio = Mathf.Clamp01((float)bagWidth / LoadoutRules.BagCapacity);
            bagFill.anchorMin = new Vector2(0f, 0f);
            bagFill.anchorMax = new Vector2(ratio <= 0f ? 0f : ratio, 1f);
            bagFill.offsetMin = Vector2.zero;
            bagFill.offsetMax = Vector2.zero;
        }

        private void CreateBattleChip(CardInstance card, float x, float width)
        {
            GameObject chip = BoardHudOverlayFactory.CreateBar(
                battleRow, "Chip_" + card.Definition.Id,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -30f), new Vector2(x + width, 0f),
                new Color(0.30f, 0.20f, 0.12f, 1f));
            Text name = BoardHudOverlayFactory.CreateText(
                chip.transform, "Name", card.Definition.DisplayName, font, 12, FontStyle.Bold,
                new Vector2(5f, -4f), new Vector2(width - 10f, 18f), TextAnchor.UpperLeft);
            name.color = TextColor;
            Text meta = BoardHudOverlayFactory.CreateText(
                chip.transform, "Meta", CardText.Seconds(card.Definition.CooldownTicks), font, 10,
                FontStyle.Normal, new Vector2(5f, -19f), new Vector2(width - 10f, 16f), TextAnchor.UpperLeft);
            meta.color = MutedColor;
        }

        private void CreateLockedChip(float x)
        {
            GameObject chip = BoardHudOverlayFactory.CreateBar(
                battleRow, "Lock",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -30f), new Vector2(x + 30f, 0f),
                new Color(0.12f, 0.13f, 0.12f, 1f));
            Text label = BoardHudOverlayFactory.CreateText(
                chip.transform, "Label", "🔒", font, 12, FontStyle.Normal,
                new Vector2(0f, -6f), new Vector2(30f, 18f), TextAnchor.MiddleCenter);
            label.color = MutedColor;
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void BindClose(System.Action onClose)
        {
            if (closeButton == null)
            {
                return;
            }

            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(() => onClose?.Invoke());
        }
    }

    /// <summary>
    /// 融合后的局内设置页面：左栏为局内操作（继续 / 重开 / 回主页面 / 退出），
    /// 右栏为系统设置（镜头跟随 / 掉帧自动降档 / CPU 难度 / 开发者模式 / 恢复默认），
    /// 底部展示本局种子。对齐 Map2 工业风白底黑边规范。
    /// </summary>
    public class PauseOverlayView : MonoBehaviour
    {
        private const float PanelWidth = 860f;
        private const float PanelHeight = 566f;
        private const float HeaderHeight = 40f;

        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color DangerBg = new Color(0.985f, 0.92f, 0.92f, 1f);
        private static readonly Color DangerHover = new Color(0.96f, 0.84f, 0.84f, 1f);
        private static readonly Color DangerInk = new Color(0.74f, 0.16f, 0.16f, 1f);
        private static readonly Color MutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);

        [SerializeField] private Font font;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button backToMenuButton;
        [SerializeField] private Text seedText;
        [SerializeField] private ProjectArtOfAll.UI.GameSettingsPanel settingsPanel;

        private ProjectArtOfAll.UI.ResolutionDropdownControl resolutionDropdown;
        private ProjectArtOfAll.UI.DisplayModeControl displayModeControl;
#if !UNITY_EDITOR
        private int devRightClickCount;
        private bool developerUnlocked;
        private ProjectArtOfAll.UI.DeveloperModeUnlockPrompt unlockPrompt;
#endif
        private Button followButton;
        private Text followLabel;
        private Button autoButton;
        private Text autoLabel;
        private Button difficultyButton;
        private Text difficultyLabel;
        private Button developerButton;
        private Text developerLabel;
        private System.Action resumeCallback;
        private System.Action backToMenuCallback;
        private string cachedSeedDisplay = string.Empty;
        private ulong cachedSeedValue;
        private bool cachedSeedFixed;

        public bool IsOpen => gameObject.activeSelf;
        public ProjectArtOfAll.UI.GameSettingsPanel SettingsPanel => settingsPanel;

        /// <summary>若当前打开了暂停菜单内的子弹窗（如开发者密码验证窗），优先关闭并返回 true。</summary>
        public bool TryCloseSubModal()
        {
#if !UNITY_EDITOR
            if (unlockPrompt != null && unlockPrompt.IsOpen)
            {
                unlockPrompt.Hide();
                return true;
            }
#endif
            return false;
        }

        public static PauseOverlayView Create(
            RectTransform parent,
            Font font,
            System.Action onResume)
        {
            GameObject rootObject = new GameObject(
                "PauseOverlay",
                typeof(RectTransform),
                typeof(Image));
            RectTransform rect = rootObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image scrim = rootObject.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            rootObject.SetActive(false);
            PauseOverlayView view = rootObject.AddComponent<PauseOverlaySceneView>();
            view.font = font != null ? font : BoardHudOverlayFactory.CreateFont();
            view.resumeCallback = onResume;
            view.BuildUnifiedPanel();
            return view;
        }

        public void ApplyArknightsStyle()
        {
            Transform panel = transform.Find("Panel");
            // 若场景由 BakeGameplayUI 重新烘焙，运行时 lambda 与非序列化按钮字段（followButton 等）会丢失；
            // 检查关键运行时按钮引用，缺失时强制重建统一暂停面板，保证全部 5 枚按钮回调完好。
            if (panel == null ||
                followButton == null ||
                autoButton == null ||
                difficultyButton == null ||
                panel.Find("UnifiedInGameSettings") == null ||
                panel.Find("SaveMenuV1") == null ||
                panel.Find("ResolutionLabel") == null ||
                panel.Find("DisplayModeLabel") == null)
            {
                RebuildUnifiedPanel();
                panel = transform.Find("Panel");
            }

            if (panel != null)
            {
                Transform footerHint = panel.Find("SettingsFooterHint");
                if (footerHint != null)
                {
                    footerHint.gameObject.SetActive(false);
                }

                if (resolutionDropdown == null)
                {
                    resolutionDropdown = panel.GetComponentInChildren<ProjectArtOfAll.UI.ResolutionDropdownControl>(true);
                }

                if (displayModeControl == null)
                {
                    displayModeControl = panel.GetComponentInChildren<ProjectArtOfAll.UI.DisplayModeControl>(true);
                }
            }

            if (resolutionDropdown != null)
            {
                resolutionDropdown.Bind();
            }

            if (displayModeControl != null)
            {
                displayModeControl.Bind();
            }

            EnsureDeveloperToggle(panel);
            SyncOnlineModeVisuals(panel);
        }

        private void SyncOnlineModeVisuals(Transform panel)
        {
            if (panel == null)
            {
                return;
            }

            bool online = ProjectArtOfAll.Flow.GameSession.IsOnlineMatch;
            bool canRestart = !online &&
                              UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex >= 0;

            Transform restartBtn = panel.Find("Button_重开本局");
            if (restartBtn != null)
            {
                restartBtn.gameObject.SetActive(canRestart);
            }

            // 隐藏「重开本局」（联机或非 Build 场景）时将左栏其余按钮与提示整体上移，避免顶部留空洞。
            float firstY = canRestart ? 200f : 136f;
            SetTopLeftBarY(panel.Find("Button_回主页面"), firstY, 50f);
            SetTopLeftBarY(panel.Find("Button_继续游戏"), firstY + 64f, 50f);
            SetTopLeftBarY(panel.Find("Button_退出游戏"), firstY + 128f, 50f);
            SetTopLeftTextY(panel.Find("SaveHint"), firstY + 192f);

            Text settingsHint = panel.Find("SettingsHint")?.GetComponent<Text>();
            if (settingsHint != null)
            {
                settingsHint.text = online
                    ? "联机模式仅保留画面与镜头设置（即时生效）"
                    : "表现选项与本地开发工具（即时生效）";
            }

            cachedSeedDisplay = FormatSeedDisplay(cachedSeedValue, cachedSeedFixed, online);
            if (seedText != null)
            {
                seedText.text = cachedSeedDisplay;
            }

            Text standby = panel.Find("HeaderBar/StandbyTag")?.GetComponent<Text>();
            if (standby != null)
            {
                standby.text = online ? "ONLINE" : "PAUSED";
            }

            Text hint = panel.Find("Hint")?.GetComponent<Text>();
            if (hint != null)
            {
                hint.text = online ? "联机进行中 · 无法暂停时间" : "对局已暂停 · 选择操作";
            }

            Text saveHint = panel.Find("SaveHint")?.GetComponent<Text>();
            if (saveHint != null)
            {
                saveHint.text = online
                    ? "联机对局不写入本地存档，\n退出将直接离开当前房间。"
                    : "每回合初自动记录进度，\n退回主界面后可继续本局。";
            }

            Button menuBtn = backToMenuButton != null
                ? backToMenuButton
                : panel.Find("Button_回主页面")?.GetComponent<Button>();
            Text menuBtnLabel = menuBtn != null ? menuBtn.GetComponentInChildren<Text>(true) : null;
            if (menuBtnLabel != null)
            {
                menuBtnLabel.text = online ? "退出联机回主页面" : "存档并回主页面";
            }

            foreach (string childName in new[] { "Row_CPU 难度", "CPU 难度Label" })
            {
                Transform tf = panel.Find(childName);
                if (tf != null)
                {
                    tf.gameObject.SetActive(!online);
                }
            }

            if (difficultyButton != null)
            {
                difficultyButton.gameObject.SetActive(!online);
            }

            if (online)
            {
                SetDeveloperRowActive(panel, false);
            }
        }

        private void RebuildUnifiedPanel()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                child.SetActive(false);
                if (Application.isPlaying)
                {
                    child.transform.SetParent(null, false);
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }

            if (settingsPanel != null)
            {
                settingsPanel.Hide();
            }

            resumeButton = null;
            backToMenuButton = null;
            seedText = null;
            resolutionDropdown = null;
            displayModeControl = null;
            followButton = null;
            followLabel = null;
            autoButton = null;
            autoLabel = null;
            difficultyButton = null;
            difficultyLabel = null;
            developerButton = null;
            developerLabel = null;

            BuildUnifiedPanel();
        }

        private void BuildUnifiedPanel()
        {
            if (font == null)
            {
                font = BoardHudOverlayFactory.CreateFont();
            }

            Image scrim = GetComponent<Image>();
            if (scrim != null)
            {
                scrim.color = ScrimColor;
                scrim.raycastTarget = true;
            }

            GameObject panelObject = new GameObject(
                "Panel",
                typeof(RectTransform),
                typeof(Image),
                typeof(ProjectArtOfAll.UI.PixelOutline),
                typeof(ProjectArtOfAll.UI.PixelShadow));
            RectTransform panel = panelObject.GetComponent<RectTransform>();
            panel.SetParent(transform, false);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            Image panelImg = panelObject.GetComponent<Image>();
            panelImg.color = PureWhite;
            panelImg.raycastTarget = true;

            Outline panelOutline = panelObject.GetComponent<Outline>();
            panelOutline.effectColor = InkBlack;
            panelOutline.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panelObject.GetComponent<Shadow>();
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.40f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            // 标记节点：用于识别已完成双栏融合与存档返回文案
            GameObject marker = new GameObject("UnifiedInGameSettings", typeof(RectTransform));
            marker.transform.SetParent(panel, false);
            GameObject saveMarker = new GameObject("SaveMenuV1", typeof(RectTransform));
            saveMarker.transform.SetParent(panel, false);

            // 顶部 40px 工业风黑色标头条
            GameObject headerBar = BoardHudOverlayFactory.CreateBar(
                panel,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -HeaderHeight),
                Vector2.zero,
                InkBlack);

            Font timesFont = ProjectArtOfAll.UI.DynamicFontGuard.GetSerifFont() ?? font;
            Text headerTag = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "HeaderTag",
                "SYSTEM // IN-GAME SETTINGS",
                timesFont,
                14,
                FontStyle.Bold,
                new Vector2(20f, 0f),
                new Vector2(380f, HeaderHeight),
                TextAnchor.MiddleLeft);
            headerTag.color = PureWhite;

            Text standbyTag = BoardHudOverlayFactory.CreateText(
                headerBar.transform,
                "StandbyTag",
                "PAUSED",
                timesFont,
                12,
                FontStyle.Bold,
                new Vector2(PanelWidth - 140f, 0f),
                new Vector2(120f, HeaderHeight),
                TextAnchor.MiddleRight);
            standbyTag.color = TacticalYellow;

            // 左侧 6px 战术黄强调竖条
            BoardHudOverlayFactory.CreateBar(
                panel,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, -HeaderHeight),
                TacticalYellow);

            // ---- 左栏：局内操作（x = 28..284）----
            BoardHudOverlayFactory.CreateBar(
                panel,
                "LeftSwatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(28f, -86f),
                new Vector2(34f, -60f),
                TacticalYellow);

            Label(panel, "Title", "局内菜单", 44f, 56f, 240f, 32f,
                24, FontStyle.Bold, TextAnchor.MiddleLeft).color = InkBlack;
            Label(panel, "Hint", "对局已暂停 · 选择操作", 44f, 88f, 240f, 20f,
                13, FontStyle.Normal, TextAnchor.MiddleLeft).color = MutedSlate;

            BoardHudOverlayFactory.CreateBar(
                panel,
                "LeftDivider",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(28f, -118f),
                new Vector2(284f, -117f),
                DividerGray);

            MakeStyledButton(panel, "Button_重开本局", "重开本局", 28f, 136f, 256f, 50f,
                SoftPanelGray, HoverGray, InkBlack, RestartScene);
            backToMenuButton = MakeStyledButton(panel, "Button_回主页面", "存档并回主页面", 28f, 200f, 256f, 50f,
                SoftPanelGray, HoverGray, InkBlack, HandleBackToMenuClicked);
            resumeButton = MakeStyledButton(panel, "Button_继续游戏", "继续游戏", 28f, 264f, 256f, 50f,
                TacticalYellow, TacticalYellowHover, InkBlack, () => resumeCallback?.Invoke());
            MakeStyledButton(panel, "Button_退出游戏", "退出游戏", 28f, 328f, 256f, 50f,
                DangerBg, DangerHover, DangerInk, QuitGame);
            Text saveHint = Label(panel, "SaveHint", "每回合初自动记录进度，\n退回主界面后可继续本局。", 28f, 392f, 256f, 44f,
                12, FontStyle.Normal, TextAnchor.UpperLeft);
            saveHint.color = MutedSlate;
            saveHint.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 中间竖向分割线（x = 306）
            BoardHudOverlayFactory.CreateBar(
                panel,
                "VerticalDivider",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(306f, -502f),
                new Vector2(307f, -58f),
                DividerGray);

            // ---- 右栏：系统设置（x = 330..832）----
            BoardHudOverlayFactory.CreateBar(
                panel,
                "RightSwatch",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(330f, -86f),
                new Vector2(336f, -60f),
                InkBlack);

            Label(panel, "SettingsTitle", "系统设置", 346f, 56f, 460f, 32f,
                24, FontStyle.Bold, TextAnchor.MiddleLeft).color = InkBlack;
            Label(panel, "SettingsHint", "表现选项与本地开发工具（即时生效）", 346f, 88f, 460f, 20f,
                13, FontStyle.Normal, TextAnchor.MiddleLeft).color = MutedSlate;

            BoardHudOverlayFactory.CreateBar(
                panel,
                "RightDivider",
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(330f, -118f),
                new Vector2(832f, -117f),
                DividerGray);

            resolutionDropdown = ProjectArtOfAll.UI.ResolutionDropdownControl.Create(
                panel,
                font,
                330f,
                502f,
                136f,
                42f,
                208f,
                8f);

            displayModeControl = ProjectArtOfAll.UI.DisplayModeControl.Create(
                panel,
                font,
                330f,
                502f,
                186f,
                42f,
                208f,
                8f);

            followButton = MakeSettingRow(panel, "镜头跟随", 236f, () =>
                ProjectArtOfAll.Flow.GameSettings.CameraFollow = !ProjectArtOfAll.Flow.GameSettings.CameraFollow,
                out followLabel);
            autoButton = MakeSettingRow(panel, "性能优化(实验性)", 286f, () =>
                ProjectArtOfAll.Flow.GameSettings.AutoQuality = !ProjectArtOfAll.Flow.GameSettings.AutoQuality,
                out autoLabel);
            difficultyButton = MakeSettingRow(panel, "CPU 难度", 336f, () =>
                ProjectArtOfAll.Flow.GameSettings.CpuDifficultyLevel =
                    (ProjectArtOfAll.Flow.GameSettings.CpuDifficultyLevel + 1) % 3,
                out difficultyLabel);
#if UNITY_EDITOR
            developerButton = MakeSettingRow(panel, "开发者模式", 386f, () =>
                ProjectArtOfAll.Flow.GameSettings.DeveloperMode = !ProjectArtOfAll.Flow.GameSettings.DeveloperMode,
                out developerLabel,
                "Button_DeveloperMode");
#endif

            // 底部全宽分割线 + 本局种子信息
            BoardHudOverlayFactory.CreateBar(
                panel,
                "Divider",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(28f, -514f),
                new Vector2(-28f, -513f),
                DividerGray);

            seedText = Label(panel, "Seed", cachedSeedDisplay, 28f, 524f, PanelWidth - 56f, 26f,
                12, FontStyle.Normal, TextAnchor.MiddleCenter);
            seedText.color = MutedSlate;

            RefreshSettingsControls();
        }

        private Button MakeSettingRow(
            Transform parent,
            string label,
            float y,
            System.Action onClick,
            out Text valueLabel,
            string buttonName = null)
        {
            const float rowLeft = 330f;
            const float rowWidth = 502f;
            const float rowHeight = 42f;

            GameObject rowBg = BoardHudOverlayFactory.CreateBar(
                parent,
                "Row_" + label,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(rowLeft, -(y + rowHeight)),
                new Vector2(rowLeft + rowWidth, -y),
                SoftPanelGray);
            Outline rowOutline = rowBg.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            rowOutline.effectColor = DividerGray;
            rowOutline.effectDistance = new Vector2(1f, -1f);

            Label(parent, label + "Label", label, rowLeft + 16f, y, 280f, rowHeight,
                16, FontStyle.Bold, TextAnchor.MiddleLeft).color = InkBlack;

            Button btn = MakeStyledButton(
                parent,
                string.IsNullOrEmpty(buttonName) ? "Toggle_" + label : buttonName,
                "开",
                rowLeft + rowWidth - 140f,
                y + 5f,
                132f,
                32f,
                TacticalYellow,
                TacticalYellowHover,
                InkBlack,
                onClick);
            valueLabel = btn.GetComponentInChildren<Text>(true);
            return btn;
        }

        private Button MakeStyledButton(
            Transform parent,
            string objectName,
            string label,
            float x,
            float y,
            float width,
            float height,
            Color bgColor,
            Color hoverColor,
            Color textColor,
            System.Action onClick)
        {
            GameObject buttonObject = BoardHudOverlayFactory.CreateBar(
                parent,
                objectName,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(x, -(y + height)),
                new Vector2(x + width, -y),
                bgColor);
            Image image = buttonObject.GetComponent<Image>();
            image.raycastTarget = true;

            Outline outline = buttonObject.AddComponent<ProjectArtOfAll.UI.PixelOutline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = buttonObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = bgColor;
            colors.highlightedColor = hoverColor;
            colors.selectedColor = hoverColor;
            colors.pressedColor = bgColor == DangerBg ? DangerHover : TacticalYellow;
            colors.fadeDuration = 0.07f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick?.Invoke());

            Text text = BoardHudOverlayFactory.CreateText(
                buttonObject.transform, "Label", label, font, 16, FontStyle.Bold,
                Vector2.zero, new Vector2(width, height), TextAnchor.MiddleCenter);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            text.color = textColor;
            return button;
        }

        private void RefreshSettingsControls()
        {
            ProjectArtOfAll.Flow.GameSettings.EnsureLoaded();

            if (resolutionDropdown != null)
            {
                resolutionDropdown.Refresh();
            }

            if (displayModeControl != null)
            {
                displayModeControl.Refresh();
            }

            if (followLabel != null)
            {
                followLabel.text = ProjectArtOfAll.Flow.GameSettings.CameraFollow ? "开" : "关";
                ApplyToggleVisual(followButton, ProjectArtOfAll.Flow.GameSettings.CameraFollow);
            }

            if (autoLabel != null)
            {
                autoLabel.text = ProjectArtOfAll.Flow.GameSettings.AutoQuality ? "开" : "关";
                ApplyToggleVisual(autoButton, ProjectArtOfAll.Flow.GameSettings.AutoQuality);
            }

            if (difficultyLabel != null)
            {
                difficultyLabel.text = ProjectArtOfAll.Flow.GameSettings.CpuDifficultyLabel;
                ApplyToggleVisual(difficultyButton, true);
            }

            if (developerLabel != null)
            {
                developerLabel.text = ProjectArtOfAll.Flow.GameSettings.DeveloperMode ? "开" : "关";
                ApplyToggleVisual(developerButton, ProjectArtOfAll.Flow.GameSettings.DeveloperMode);
            }
        }

        private static void ApplyToggleVisual(Button button, bool active)
        {
            if (button == null)
            {
                return;
            }

            Color baseColor = active ? TacticalYellow : SoftPanelGray;
            Color hoverColor = active ? TacticalYellowHover : HoverGray;
            Image bg = button.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = baseColor;
            }

            ColorBlock colors = button.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = hoverColor;
            colors.selectedColor = hoverColor;
            colors.pressedColor = TacticalYellow;
            button.colors = colors;
        }

        private void OnSettingsChanged(string _)
        {
            RefreshSettingsControls();
        }

        private void OnDestroy()
        {
            ProjectArtOfAll.Flow.GameSettings.Changed -= OnSettingsChanged;
        }

        /// <summary>把本局种子写在局内设置面板底部：同一种子能完全复现这一局。</summary>
        public void SetSeed(ulong seed, bool fixedSeed)
        {
            cachedSeedValue = seed;
            cachedSeedFixed = fixedSeed;
            cachedSeedDisplay = FormatSeedDisplay(
                seed,
                fixedSeed,
                ProjectArtOfAll.Flow.GameSession.IsOnlineMatch);
            if (seedText != null)
            {
                seedText.text = cachedSeedDisplay;
            }
        }

        private static string FormatSeedDisplay(ulong seed, bool fixedSeed, bool online)
        {
            if (seed == 0UL)
            {
                return string.Empty;
            }

            string suffix = online
                ? " · 联机全员同步种子"
                : (fixedSeed ? "（固定）" : " · 重开本局会换种子");
            return $"本局种子 {ProjectArtOfAll.Core.Match.MatchSeed.Describe(seed)}{suffix}";
        }

        private static void SetTopLeftBarY(Transform tf, float y, float height)
        {
            if (!(tf is RectTransform rect))
            {
                return;
            }

            Vector2 min = rect.offsetMin;
            Vector2 max = rect.offsetMax;
            min.y = -(y + height);
            max.y = -y;
            rect.offsetMin = min;
            rect.offsetMax = max;
        }

        private static void SetTopLeftTextY(Transform tf, float y)
        {
            if (!(tf is RectTransform rect))
            {
                return;
            }

            Vector2 pos = rect.anchoredPosition;
            pos.y = -y;
            rect.anchoredPosition = pos;
        }

        /// <summary>左上角锚点定位的文字（x/y 从面板左上角量起，y 向下为负）。</summary>
        private Text Label(
            Transform parent,
            string name,
            string content,
            float x,
            float y,
            float width,
            float height,
            int fontSize,
            FontStyle style,
            TextAnchor alignment)
        {
            return BoardHudOverlayFactory.CreateText(
                parent, name, content, font, fontSize, style,
                new Vector2(x, -y), new Vector2(width, height), alignment);
        }

        private static void RestartScene()
        {
            if (ProjectArtOfAll.Flow.GameSession.IsOnlineMatch)
            {
                return;
            }

            int buildIndex = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex;
            if (buildIndex < 0)
            {
                return;
            }

            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(buildIndex);
        }

        private static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void Show()
        {
#if !UNITY_EDITOR
            devRightClickCount = 0;
#endif
            ApplyArknightsStyle();
            RefreshSettingsControls();
            if (seedText != null)
            {
                seedText.text = cachedSeedDisplay;
            }

            gameObject.SetActive(true);
            if (resumeButton != null)
            {
                resumeButton.Select();
            }
        }

        public void Hide()
        {
#if !UNITY_EDITOR
            devRightClickCount = 0;
            if (unlockPrompt != null)
            {
                unlockPrompt.Hide();
            }
#endif

            if (resolutionDropdown != null)
            {
                resolutionDropdown.CloseImmediate();
            }

            gameObject.SetActive(false);
        }

        private void EnsureDeveloperToggle(Transform panel)
        {
            if (panel == null)
            {
                return;
            }

            if (ProjectArtOfAll.Flow.GameSession.IsOnlineMatch)
            {
                SetDeveloperRowActive(panel, false);
                return;
            }

#if !UNITY_EDITOR
            if (!developerUnlocked && !ProjectArtOfAll.Flow.GameSettings.DeveloperMode)
            {
                SetDeveloperRowActive(panel, false);
                return;
            }

            developerUnlocked = true;
#endif
            if (developerButton == null || developerLabel == null)
            {
                if (font == null)
                {
                    font = BoardHudOverlayFactory.CreateFont();
                }

                Transform existingBtn = panel.Find("Button_DeveloperMode");
                if (existingBtn == null)
                {
                    developerButton = MakeSettingRow(panel, "开发者模式", 386f, () =>
                        ProjectArtOfAll.Flow.GameSettings.DeveloperMode = !ProjectArtOfAll.Flow.GameSettings.DeveloperMode,
                        out developerLabel,
                        "Button_DeveloperMode");
                }
                else
                {
                    developerButton = existingBtn.GetComponent<Button>();
                    developerLabel = developerButton != null ? developerButton.GetComponentInChildren<Text>(true) : null;
                }
            }

            SetDeveloperRowActive(panel, true);
            if (developerButton != null)
            {
                developerButton.onClick.RemoveAllListeners();
                developerButton.onClick.AddListener(() =>
                    ProjectArtOfAll.Flow.GameSettings.DeveloperMode = !ProjectArtOfAll.Flow.GameSettings.DeveloperMode);
            }
        }

        private static void SetDeveloperRowActive(Transform panel, bool active)
        {
            if (panel == null)
            {
                return;
            }

            foreach (string childName in new[] { "Row_开发者模式", "开发者模式Label", "Button_DeveloperMode" })
            {
                Transform tf = panel.Find(childName);
                if (tf != null)
                {
                    tf.gameObject.SetActive(active);
                }
            }
        }

#if !UNITY_EDITOR
        private void Update()
        {
            if (!gameObject.activeInHierarchy ||
                developerUnlocked ||
                ProjectArtOfAll.Flow.GameSettings.DeveloperMode ||
                ProjectArtOfAll.Flow.GameSession.IsOnlineMatch)
            {
                return;
            }

            if (unlockPrompt != null && unlockPrompt.IsOpen)
            {
                return;
            }

            if (Input.GetMouseButtonDown(1))
            {
                devRightClickCount++;
                if (devRightClickCount >= 3)
                {
                    devRightClickCount = 0;
                    ShowDeveloperUnlockPrompt();
                }
            }
        }

        private void ShowDeveloperUnlockPrompt()
        {
            if (unlockPrompt == null)
            {
                if (font == null)
                {
                    font = BoardHudOverlayFactory.CreateFont();
                }

                unlockPrompt = ProjectArtOfAll.UI.DeveloperModeUnlockPrompt.Create(transform, font, () =>
                {
                    developerUnlocked = true;
                    ProjectArtOfAll.Flow.GameSettings.DeveloperMode = true;
                    EnsureDeveloperToggle(transform.Find("Panel"));
                    RefreshSettingsControls();
                });
            }

            unlockPrompt.Show();
        }
#endif

        public void Bind(System.Action onResume)
        {
            Bind(onResume, backToMenuCallback);
        }

        public void Bind(System.Action onResume, System.Action onBackToMenu)
        {
            resumeCallback = onResume;
            backToMenuCallback = onBackToMenu;
            ApplyArknightsStyle();

            ProjectArtOfAll.Flow.GameSettings.Changed -= OnSettingsChanged;
            ProjectArtOfAll.Flow.GameSettings.Changed += OnSettingsChanged;

            if (resumeButton != null)
            {
                resumeButton.onClick.RemoveAllListeners();
                resumeButton.onClick.AddListener(() => resumeCallback?.Invoke());
            }

            if (backToMenuButton == null)
            {
                Transform found = transform.Find("Panel/Button_回主页面");
                backToMenuButton = found != null ? found.GetComponent<Button>() : null;
            }

            if (backToMenuButton != null)
            {
                backToMenuButton.onClick.RemoveAllListeners();
                backToMenuButton.onClick.AddListener(HandleBackToMenuClicked);
            }

            RefreshSettingsControls();
        }

        private void HandleBackToMenuClicked()
        {
            if (backToMenuCallback != null)
            {
                backToMenuCallback.Invoke();
                return;
            }

            ProjectArtOfAll.Flow.GameSession.BackToMenu();
        }
    }
}
