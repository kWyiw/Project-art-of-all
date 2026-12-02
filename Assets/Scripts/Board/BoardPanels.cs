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
    /// 每格显示等级、碎片、胜场、装配/背包占用；当前行动者高亮。
    /// 点击弹出对手档案（§2.7），这是界面上唯一能看别人战斗栏的入口。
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
                panelObject.transform, "Loadout", "装配 0/4c · 背包 0/10c", font, 12, FontStyle.Normal,
                new Vector2(12f, -47f), new Vector2(PanelWidth - 24f, 18f), TextAnchor.UpperLeft);
            loadout.color = MutedColor;
            return rect;
        }

        /// <summary>把带子高度告诉四角栏：下方两块抬到带子上沿，不然会被卡槽盖住。</summary>
        /// <summary>面板已经集中在右上角，不再随卡槽带高度移动（保留接口，避免调用方分叉）。</summary>
        public void ApplyBandTop(float bandTop)
        {
        }

        public void Refresh(MatchState state, int humanPlayerId)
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

                slot.Economy.text = string.Concat(
                    BuildNormaProgress(player));

                int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
                slot.Loadout.text = string.Concat(
                    "装配 ", player.BattleCardWidth.ToString(), "/", capacity.ToString(), "c",
                    "  ·  背包 ", player.BagCardWidth.ToString(), "/",
                    LoadoutRules.BagCapacity.ToString(), "c");
            }
        }

        private static string BuildNormaProgress(MatchPlayerState player)
        {
            const string Highlight = "#F2C14E";
            if (player.Level >= 6)
            {
                return string.Concat(
                    "满级  ·  碎片 ", player.Shards.ToString(),
                    "  ·  胜场 ", player.Wins.ToString());
            }

            if (player.Norma == NormaType.Shard)
            {
                return string.Concat(
                    "目标 碎片 <color=", Highlight, ">",
                    player.Shards.ToString(), "/",
                    NormaRules.GetThreshold(player.Level, NormaType.Shard).ToString(),
                    "</color>  ·  胜场 ", player.Wins.ToString());
            }

            return string.Concat(
                "目标 胜场 <color=", Highlight, ">",
                player.Wins.ToString(), "/",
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
    /// 战斗栏按真实顺序渲染；背包只给三个数字 + 占用条，永远不渲染牌名。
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
                transform, "BattleHeader", "战斗栏", font, 15, FontStyle.Bold,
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
                transform, "BagHeader", "背包", font, 15, FontStyle.Bold,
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

        public void Show(MatchPlayerState player)
        {
            if (player == null)
            {
                Hide();
                return;
            }

            gameObject.SetActive(true);
            title.text = string.Concat("P", (player.Id + 1).ToString(), "  ", player.Name);
            if (player.Level >= 6)
            {
                subtitle.text = string.Concat(
                    "Lv.6 已满级    碎片 ", player.Shards.ToString(),
                    "    胜场 ", player.Wins.ToString());
            }
            else
            {
                int target = NormaRules.GetThreshold(player.Level, player.Norma);
                int current = player.Norma == NormaType.Shard
                    ? player.Shards
                    : player.Wins;
                subtitle.text = string.Concat(
                    "Lv.", player.Level.ToString(),
                    "    目标", player.Norma == NormaType.Shard ? "碎片 " : "胜场 ",
                    current.ToString(), "/", target.ToString(),
                    "    碎片 ", player.Shards.ToString(),
                    "    胜场 ", player.Wins.ToString());
            }

            int capacity = player.Level >= 6 ? 10 : LoadoutRules.GetBattleCapacity(player.Level);
            battleHeader.text = string.Concat(
                "战斗栏 ", player.BattleCardWidth.ToString(), "c / ", capacity.ToString(), "c");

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
                "背包 ", bagWidth.ToString(), "c / ", LoadoutRules.BagCapacity.ToString(), "c",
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
    /// 局内辅助面板：继续 / 重开本局。Esc 已改为全局设置入口，此面板保留给后续页面操作调用。
    /// </summary>
    public class PauseOverlayView : MonoBehaviour
    {
        private static readonly Color ScrimColor = new Color(0.012f, 0.02f, 0.024f, 0.72f);
        private static readonly Color PanelColor = new Color(0.048f, 0.078f, 0.09f, 0.99f);
        private static readonly Color Brass = new Color(0.92f, 0.69f, 0.27f, 1f);
        private static readonly Color TextColor = new Color(0.94f, 0.93f, 0.88f, 1f);
        private static readonly Color MutedText = new Color(0.64f, 0.66f, 0.63f, 1f);

        [SerializeField] private Font font;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Text seedText;
        [SerializeField] private ProjectArtOfAll.UI.GameSettingsPanel settingsPanel;

        public bool IsOpen => gameObject.activeSelf;
        public ProjectArtOfAll.UI.GameSettingsPanel SettingsPanel => settingsPanel;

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

            PauseOverlayView view =
                rootObject.AddComponent<PauseOverlaySceneView>();
            view.font = font;
            view.Build(onResume);
            view.ApplyArknightsStyle();
            rootObject.SetActive(false);
            return view;
        }

        private const float PanelWidth = 520f;
        private const float PanelHeight = 520f;

        public void ApplyArknightsStyle()
        {
            Color inkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
            Color tacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
            Color mutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
            Color dividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
            Color secondaryBtnBg = new Color(0.94f, 0.95f, 0.97f, 1f);

            Image scrim = GetComponent<Image>();
            if (scrim != null)
            {
                scrim.color = new Color(0f, 0f, 0f, 0.60f);
                scrim.raycastTarget = true;
            }

            Transform panel = transform.Find("Panel");
            if (panel == null)
            {
                return;
            }

            Image panelBg = panel.GetComponent<Image>();
            if (panelBg != null)
            {
                panelBg.color = Color.white;
            }

            Outline panelBorder = panel.GetComponent<Outline>();
            if (panelBorder == null)
            {
                panelBorder = panel.gameObject.AddComponent<Outline>();
            }
            panelBorder.effectColor = inkBlack;
            panelBorder.effectDistance = new Vector2(2f, -2f);

            Shadow panelShadow = panel.GetComponent<Shadow>();
            if (panelShadow == null)
            {
                panelShadow = panel.gameObject.AddComponent<Shadow>();
            }
            panelShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            panelShadow.effectDistance = new Vector2(8f, -10f);

            Font useFont = font != null ? font : BoardHudOverlayFactory.CreateFont();
            if (panel.Find("HeaderBar") == null)
            {
                GameObject header = BoardHudOverlayFactory.CreateBar(
                    panel, "HeaderBar",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -36f), Vector2.zero,
                    inkBlack);
                Font timesFont = Font.CreateDynamicFontFromOSFont("Times New Roman", 18);
                Text headerTag = BoardHudOverlayFactory.CreateText(
                    header.transform, "HeaderTag", "SYSTEM // PAUSE",
                    timesFont != null ? timesFont : useFont, 15, FontStyle.Bold,
                    new Vector2(16f, 0f), new Vector2(240f, 36f), TextAnchor.MiddleLeft);
                headerTag.color = Color.white;

                Text standbyTag = BoardHudOverlayFactory.CreateText(
                    header.transform, "StandbyTag", "STANDBY",
                    useFont, 11, FontStyle.Bold,
                    new Vector2(PanelWidth - 136f, 0f), new Vector2(120f, 36f), TextAnchor.MiddleRight);
                standbyTag.color = tacticalYellow;
            }

            Transform leftStrip = panel.Find("LeftYellowStrip");
            if (leftStrip != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(leftStrip.gameObject);
                }
                else
                {
                    DestroyImmediate(leftStrip.gameObject);
                }
            }

            Text titleText = panel.Find("Title")?.GetComponent<Text>();
            if (titleText != null)
            {
                titleText.color = inkBlack;
                titleText.rectTransform.anchoredPosition = new Vector2(24f, -62f);
            }

            Text hintText = panel.Find("Hint")?.GetComponent<Text>();
            if (hintText != null)
            {
                hintText.gameObject.SetActive(false);
            }

            Transform divider = panel.Find("Divider");
            if (divider != null)
            {
                RectTransform divRect = divider as RectTransform;
                if (divRect != null)
                {
                    float divLeft = PanelWidth * 0.5f - 70f;
                    divRect.offsetMin = new Vector2(divLeft, -412f);
                    divRect.offsetMax = new Vector2(divLeft + 140f, -410.5f);
                }
                Image divImg = divider.GetComponent<Image>();
                if (divImg != null)
                {
                    divImg.color = dividerGray;
                }
            }

            Text footerText = panel.Find("Footer")?.GetComponent<Text>();
            if (footerText != null)
            {
                footerText.gameObject.SetActive(false);
            }

            if (seedText != null)
            {
                seedText.color = mutedSlate;
                seedText.rectTransform.anchoredPosition = new Vector2(24f, -428f);
            }

            string[] btnOrder =
            {
                "Button_继续游戏",
                "Button_重开本局",
                "Button_回主页面",
                "Button_设置",
                "Button_退出游戏"
            };
            for (int b = 0; b < btnOrder.Length; b++)
            {
                Transform btnTf = panel.Find(btnOrder[b]);
                if (btnTf is RectTransform btnRect)
                {
                    float y = 114f + b * 54f;
                    float btnLeft = (PanelWidth - 184f) * 0.5f;
                    btnRect.offsetMin = new Vector2(btnLeft, -(y + 44f));
                    btnRect.offsetMax = new Vector2(btnLeft + 184f, -y);
                }
            }

            Button[] buttons = panel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                bool isPrimary = btn.gameObject.name == "Button_继续游戏";
                Image btnImg = btn.GetComponent<Image>();
                if (btnImg != null)
                {
                    btnImg.color = isPrimary ? tacticalYellow : secondaryBtnBg;
                }

                Outline btnBorder = btn.GetComponent<Outline>();
                if (btnBorder == null)
                {
                    btnBorder = btn.gameObject.AddComponent<Outline>();
                }
                btnBorder.effectColor = inkBlack;
                btnBorder.effectDistance = new Vector2(2f, -2f);

                Text btnText = btn.GetComponentInChildren<Text>(true);
                if (btnText != null)
                {
                    btnText.color = inkBlack;
                }
            }
        }

        private void Build(System.Action onResume)
        {
            GameObject panelObject = BoardHudOverlayFactory.CreateBar(
                transform, "Panel",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-PanelWidth * 0.5f, -PanelHeight * 0.5f),
                new Vector2(PanelWidth * 0.5f, PanelHeight * 0.5f),
                PanelColor);

            Text title = Label(
                panelObject.transform, "Title", "已暂停", 24f, 24f, 472f, 34f,
                26, FontStyle.Bold, TextAnchor.MiddleCenter);
            title.color = Brass;

            Text hint = Label(
                panelObject.transform, "Hint", "玩法进行中 · 点击继续返回对局", 24f, 60f, 472f, 22f,
                13, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.color = MutedText;

            resumeButton = MakeButton(panelObject.transform, "继续游戏", 96f, onResume);
            MakeButton(panelObject.transform, "重开本局", 150f, RestartScene);
            MakeButton(panelObject.transform, "回主页面", 204f, ProjectArtOfAll.Flow.GameSession.BackToMenu);
            MakeButton(panelObject.transform, "设置", 258f, OpenSettings);
            MakeButton(panelObject.transform, "退出游戏", 312f, QuitGame);

            BoardHudOverlayFactory.CreateBar(
                panelObject.transform, "Divider",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -368f), new Vector2(PanelWidth - 24f, -367f),
                new Color(0.86f, 0.62f, 0.20f, 0.55f));

            Text footer = Label(
                panelObject.transform, "Footer", "数值与规则不受设置影响", 24f, 380f, 472f, 22f,
                12, FontStyle.Normal, TextAnchor.MiddleCenter);
            footer.color = MutedText;

            seedText = Label(
                panelObject.transform, "Seed", string.Empty, 24f, 404f, 472f, 22f,
                11, FontStyle.Normal, TextAnchor.MiddleCenter);
            seedText.color = new Color(0.52f, 0.56f, 0.54f, 1f);
        }

        /// <summary>把本局种子写在暂停菜单底部：同一种子能完全复现这一局。</summary>
        public void SetSeed(ulong seed, bool fixedSeed)
        {
            if (seedText == null)
            {
                return;
            }

            seedText.text = seed == 0UL
                ? string.Empty
                : $"本局种子 {ProjectArtOfAll.Core.Match.MatchSeed.Describe(seed)}" +
                  (fixedSeed ? "（固定）" : " · 重开本局会换种子");
        }

        /// <summary>打开共用设置面板（与主菜单里的是同一个类、同一份 GameSettings）。</summary>
        private void OpenSettings()
        {
            if (settingsPanel == null)
            {
                settingsPanel = ProjectArtOfAll.UI.GameSettingsPanel.Create(
                    (RectTransform)transform.parent, font);
                settingsPanel.Bind();
            }

            settingsPanel.Show();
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

        private Button MakeButton(Transform parent, string label, float y, System.Action onClick)
        {
            const float width = 184f;
            return MakeTopButton(
                parent, label, (PanelWidth - width) * 0.5f, y, width, 44f, onClick);
        }

        private Button MakeTopButton(
            Transform parent,
            string label,
            float x,
            float y,
            float width,
            float height,
            System.Action onClick)
        {
            GameObject buttonObject = BoardHudOverlayFactory.CreateBar(
                parent, "Button_" + label,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -(y + height)), new Vector2(x + width, -y),
                new Color(0.89f, 0.64f, 0.20f, 1f));
            Image image = buttonObject.GetComponent<Image>();
            image.raycastTarget = true;

            Button button = buttonObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick?.Invoke());

            Text text = BoardHudOverlayFactory.CreateText(
                buttonObject.transform, "Label", label, font, 15, FontStyle.Bold,
                Vector2.zero, new Vector2(width, height), TextAnchor.MiddleCenter);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            text.color = new Color(0.09f, 0.08f, 0.05f, 1f);
            return button;
        }

        private static void RestartScene()
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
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
            gameObject.SetActive(true);
            if (resumeButton != null)
            {
                resumeButton.Select();
            }
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void Bind(System.Action onResume)
        {
            ApplyArknightsStyle();
            if (settingsPanel != null)
            {
                settingsPanel.Bind();
            }

            Button[] buttons = GetComponentsInChildren<Button>(true);
            for (int index = 0; index < buttons.Length; index++)
            {
                Button button = buttons[index];
                button.onClick.RemoveAllListeners();
                switch (button.gameObject.name)
                {
                    case "Button_继续游戏":
                        resumeButton = button;
                        button.onClick.AddListener(() => onResume?.Invoke());
                        break;
                    case "Button_重开本局":
                        button.onClick.AddListener(RestartScene);
                        break;
                    case "Button_回主页面":
                        button.onClick.AddListener(
                            ProjectArtOfAll.Flow.GameSession.BackToMenu);
                        break;
                    case "Button_设置":
                        button.onClick.AddListener(OpenSettings);
                        break;
                    case "Button_退出游戏":
                        button.onClick.AddListener(QuitGame);
                        break;
                }
            }
        }
    }
}
