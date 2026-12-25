using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using ProjectArtOfAll.Net;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectArtOfAll.UI
{
    /// <summary>
    /// 主菜单内联联机等待界面：严格遵循 Map2 视觉常量，
    /// 提供 4 个横向席位卡片（左侧头像/身份角标，右侧 1P~4P 顺位块 + 互斥角色下拉框）
    /// 与底部三操作按钮（添加人机 / 邀请好友 / 开始游戏或预备）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineRoomOverlayView : MonoBehaviour
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float PanelWidth = 1380f;
        private const float PanelHeight = 880f;
        private const float HeaderBarHeight = 40f;
        private const float CardWidth = 1280f;
        private const float CardHeight = 128f;
        private const float CardGap = 12f;
        private const float FriendRowHeight = 56f;
        private const float FriendRowPitch = 64f;

        // Map2 Arknights 工业白底视觉规范（与 PauseOverlayView / BoardVictoryView 对齐）
        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.06f, 0.72f);
        private static readonly Color PureWhite = Color.white;
        private static readonly Color InkBlack = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color TacticalYellow = new Color(0.97f, 0.78f, 0.06f, 1f);
        private static readonly Color TacticalYellowHover = new Color(1f, 0.84f, 0.22f, 1f);
        private static readonly Color SoftPanelGray = new Color(0.945f, 0.955f, 0.97f, 1f);
        private static readonly Color HoverGray = new Color(0.89f, 0.91f, 0.94f, 1f);
        private static readonly Color LocalCardBg = new Color(1f, 0.98f, 0.90f, 1f);
        private static readonly Color PortraitBg = new Color(0.92f, 0.935f, 0.955f, 1f);
        private static readonly Color DividerGray = new Color(0.84f, 0.86f, 0.89f, 1f);
        private static readonly Color BodyInk = new Color(0.22f, 0.25f, 0.30f, 1f);
        private static readonly Color MutedSlate = new Color(0.42f, 0.46f, 0.52f, 1f);
        private static readonly Color AccentAmberInk = new Color(0.68f, 0.42f, 0.02f, 1f);
        private static readonly Color CpuCyanInk = new Color(0.00f, 0.52f, 0.80f, 1f);
        private static readonly Color ReadyInk = new Color(0.10f, 0.52f, 0.24f, 1f);
        private static readonly Color ReadyBg = new Color(0.88f, 0.96f, 0.90f, 1f);
        private static readonly Color DangerBg = new Color(0.985f, 0.92f, 0.92f, 1f);
        private static readonly Color DangerHover = new Color(0.96f, 0.84f, 0.84f, 1f);
        private static readonly Color DangerInk = new Color(0.74f, 0.16f, 0.16f, 1f);

        private sealed class SeatCardWidgets
        {
            public RectTransform Root;
            public Image CardBackground;
            public Outline CardOutline;
            public Image AccentBar;
            public Outline PortraitOutline;
            public Image PortraitImage;
            public Text PortraitPlaceholder;
            public Text SeatBadgeText;
            public Text RoleBadgeText;
            public Text NameText;
            public Text ReadyBadgeText;
            public Button SeatPrevButton;
            public Button SeatNextButton;
            public Text SeatValueText;
            public Dropdown CharacterDropdown;
            public Button RemoveCpuButton;
            public bool SuppressDropdownCallback;
        }

        private sealed class SteamFriendEntry
        {
            public CSteamID Id;
            public string DisplayName;
            public EPersonaState State;
            public bool InLobby;
        }

        private readonly SeatCardWidgets[] seatCards = new SeatCardWidgets[LobbyState.SeatCount];
        private readonly List<GameObject> friendRows = new List<GameObject>();

        private Font uiFont;
        private RectTransform panelRect;
        private Text headerStatusText;
        private Text noticeText;

        private Button addCpuButton;
        private Image addCpuBg;
        private Outline addCpuOutline;
        private Text addCpuButtonLabel;
        private Button inviteButton;
        private Image inviteBg;
        private Outline inviteOutline;
        private Text inviteButtonLabel;
        private Button rightActionButton;
        private Image rightActionBg;
        private Outline rightActionOutline;
        private Text rightActionLabel;

        private GameObject cpuPickerPopup;
        private GameObject friendListPopup;
        private RectTransform friendListContent;
        private ScrollRect friendListScroll;
        private Text friendListStatusText;
        private Text difficultyToggleLabel;
        private CpuDifficulty selectedCpuDifficulty = CpuDifficulty.Normal;
        private Action onClosed;

        public static OnlineRoomOverlayView Create(Transform canvasParent, Font font = null, Action onClosed = null)
        {
            GameObject rootObj = new GameObject("OnlineRoomOverlay", typeof(RectTransform), typeof(Image));
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            rootRect.SetParent(canvasParent, false);
            Stretch(rootRect);

            Image scrim = rootObj.GetComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            OnlineRoomOverlayView view = rootObj.AddComponent<OnlineRoomOverlayView>();
            view.uiFont = font != null ? font : DynamicFontGuard.GetUiFont();
            view.onClosed = onClosed;
            view.BuildUi(rootRect);
            rootObj.SetActive(false);
            return view;
        }

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (cpuPickerPopup != null)
            {
                cpuPickerPopup.SetActive(false);
            }

            if (friendListPopup != null)
            {
                friendListPopup.SetActive(false);
            }

            BindServiceEvents();
            RefreshAll();
        }

        public void Hide()
        {
            UnbindServiceEvents();
            if (cpuPickerPopup != null)
            {
                cpuPickerPopup.SetActive(false);
            }

            if (friendListPopup != null)
            {
                friendListPopup.SetActive(false);
            }

            gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (panelRect != null)
            {
                BindServiceEvents();
            }
        }

        private void OnDisable()
        {
            UnbindServiceEvents();
        }

        private void BindServiceEvents()
        {
            LobbyState.Changed -= OnLobbyUpdated;
            LobbyState.Changed += OnLobbyUpdated;

            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (service == null)
            {
                return;
            }

            service.LobbyStateUpdated -= OnLobbyUpdated;
            service.LobbyStateUpdated += OnLobbyUpdated;
            service.NoticeRaised -= OnNoticeRaised;
            service.NoticeRaised += OnNoticeRaised;
        }

        private void UnbindServiceEvents()
        {
            LobbyState.Changed -= OnLobbyUpdated;

            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (service == null)
            {
                return;
            }

            service.LobbyStateUpdated -= OnLobbyUpdated;
            service.NoticeRaised -= OnNoticeRaised;
        }

        private void OnLobbyUpdated()
        {
            if (gameObject.activeInHierarchy)
            {
                RefreshAll();
            }
        }

        private void OnNoticeRaised(string message)
        {
            if (noticeText != null && !string.IsNullOrEmpty(message))
            {
                noticeText.text = message;
                noticeText.color = AccentAmberInk;
            }

            if (friendListStatusText != null &&
                friendListPopup != null &&
                friendListPopup.activeSelf)
            {
                friendListStatusText.text = message;
                friendListStatusText.color = AccentAmberInk;
            }
        }

        private void BuildUi(RectTransform root)
        {
            GameObject panelObj = new GameObject(
                "RoomPanel",
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline),
                typeof(PixelShadow));
            panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.SetParent(root, false);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            Image panelBg = panelObj.GetComponent<Image>();
            panelBg.color = PureWhite;
            panelBg.raycastTarget = true;

            Outline outline = panelObj.GetComponent<Outline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = panelObj.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.40f);
            shadow.effectDistance = new Vector2(8f, -10f);

            // 顶部 40px 工业风黑色标头条
            GameObject headerBar = CreateBar(
                panelRect,
                "HeaderBar",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -HeaderBarHeight),
                Vector2.zero,
                InkBlack);

            Font serifFont = DynamicFontGuard.GetSerifFont() ?? uiFont;
            Text headerTag = CreateTextWithFont(
                headerBar.transform,
                "HeaderTag",
                "MULTIPLAYER // FRIENDS LOBBY",
                serifFont,
                new Vector2(22f, 0f),
                new Vector2(460f, HeaderBarHeight),
                14,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                PureWhite);

            Text mapTag = CreateTextWithFont(
                headerBar.transform,
                "MapTag",
                "MAP2 · SWEET CORRIDOR",
                serifFont,
                new Vector2(PanelWidth - 320f, 0f),
                new Vector2(298f, HeaderBarHeight),
                12,
                FontStyle.Bold,
                TextAnchor.MiddleRight,
                TacticalYellow);
            mapTag.name = "MapTag";

            // 左侧 6px 战术黄竖向装饰条
            CreateBar(
                panelRect,
                "LeftAccentStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, -HeaderBarHeight),
                TacticalYellow);

            // 标题 & 状态
            Text title = CreateText(
                panelRect, "Title", "联机模式 · 好友等待大厅",
                new Vector2(48f, -52f), new Vector2(820f, 40f),
                30, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            title.raycastTarget = false;

            headerStatusText = CreateText(
                panelRect, "Subtitle", "固定地图：map2 · 4 人开局 · 1P~4P 与角色全房互斥",
                new Vector2(48f, -92f), new Vector2(1020f, 26f),
                15, FontStyle.Normal, TextAnchor.MiddleLeft, MutedSlate);

            // 右上角返回/离开房间按钮
            Button leaveBtn = CreateButton(
                panelRect,
                "LeaveRoomButton",
                "离开房间",
                new Vector2(PanelWidth - 218f, -58f),
                new Vector2(170f, 46f),
                SoftPanelGray,
                InkBlack,
                16,
                OnLeaveClicked);
            ConfigureButtonColors(leaveBtn, SoftPanelGray, HoverGray, DividerGray);
            Outline leaveOutline = leaveBtn.gameObject.AddComponent<PixelOutline>();
            leaveOutline.effectColor = InkBlack;
            leaveOutline.effectDistance = new Vector2(1.5f, -1.5f);

            CreateBar(panelRect, "HeaderDivider", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(48f, -126f), new Vector2(-48f, -124.5f), DividerGray);

            // 4 个横向长方形席位卡片
            float cardStartX = (PanelWidth - CardWidth) * 0.5f;
            float cardStartY = 140f;
            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                float y = cardStartY + index * (CardHeight + CardGap);
                seatCards[index] = BuildSeatCard(panelRect, index, cardStartX, y);
            }

            // 提示行
            noticeText = CreateText(
                panelRect, "NoticeText", string.Empty,
                new Vector2(50f, -708f), new Vector2(PanelWidth - 100f, 30f),
                16, FontStyle.Bold, TextAnchor.MiddleCenter, AccentAmberInk);

            // 底部 3 个操作按钮（左 / 中 / 右）
            float btnY = -768f;
            float btnHeight = 60f;

            addCpuButton = CreateButton(
                panelRect,
                "AddCpuButton",
                "添加人机",
                new Vector2(50f, btnY),
                new Vector2(280f, btnHeight),
                SoftPanelGray,
                InkBlack,
                19,
                OnAddCpuClicked);
            addCpuBg = addCpuButton.GetComponent<Image>();
            addCpuButtonLabel = addCpuButton.GetComponentInChildren<Text>();
            ConfigureButtonColors(addCpuButton, SoftPanelGray, HoverGray, DividerGray);
            addCpuOutline = addCpuButton.gameObject.AddComponent<PixelOutline>();
            addCpuOutline.effectColor = InkBlack;
            addCpuOutline.effectDistance = new Vector2(1.5f, -1.5f);

            inviteButton = CreateButton(
                panelRect,
                "InviteFriendsButton",
                "邀请好友",
                new Vector2((PanelWidth - 280f) * 0.5f, btnY),
                new Vector2(280f, btnHeight),
                InkBlack,
                PureWhite,
                19,
                OnInviteClicked);
            inviteBg = inviteButton.GetComponent<Image>();
            inviteButtonLabel = inviteButton.GetComponentInChildren<Text>();
            ConfigureButtonColors(inviteButton, InkBlack, new Color(0.16f, 0.19f, 0.24f, 1f), new Color(0.03f, 0.04f, 0.06f, 1f));
            inviteOutline = inviteButton.gameObject.AddComponent<PixelOutline>();
            inviteOutline.effectColor = TacticalYellow;
            inviteOutline.effectDistance = new Vector2(2f, -2f);

            rightActionButton = CreateButton(
                panelRect,
                "RightActionButton",
                "开始游戏",
                new Vector2(PanelWidth - 330f, btnY),
                new Vector2(280f, btnHeight),
                SoftPanelGray,
                MutedSlate,
                21,
                OnRightActionClicked);
            rightActionBg = rightActionButton.GetComponent<Image>();
            rightActionLabel = rightActionButton.GetComponentInChildren<Text>();
            rightActionOutline = rightActionButton.gameObject.AddComponent<PixelOutline>();
            rightActionOutline.effectColor = DividerGray;
            rightActionOutline.effectDistance = new Vector2(2f, -2f);

            BuildCpuPickerPopup();
            BuildFriendListPopup();
        }

        private SeatCardWidgets BuildSeatCard(RectTransform parent, int seatIndex, float x, float y)
        {
            GameObject cardObj = new GameObject(
                "SeatCard_" + seatIndex,
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline));
            RectTransform cardRect = cardObj.GetComponent<RectTransform>();
            cardRect.SetParent(parent, false);
            cardRect.anchorMin = new Vector2(0f, 1f);
            cardRect.anchorMax = new Vector2(0f, 1f);
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.anchoredPosition = new Vector2(x, -y);
            cardRect.sizeDelta = new Vector2(CardWidth, CardHeight);

            Image cardBg = cardObj.GetComponent<Image>();
            cardBg.color = PureWhite;
            cardBg.raycastTarget = true;

            Outline cardOutline = cardObj.GetComponent<Outline>();
            cardOutline.effectColor = DividerGray;
            cardOutline.effectDistance = new Vector2(1.5f, -1.5f);

            // 左侧色条
            GameObject accentObj = CreateBar(
                cardRect,
                "AccentBar",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(6f, 0f),
                DividerGray);
            Image accentImg = accentObj.GetComponent<Image>();

            // 左侧头像框
            GameObject portraitFrame = new GameObject(
                "PortraitFrame",
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline));
            RectTransform frameRect = portraitFrame.GetComponent<RectTransform>();
            frameRect.SetParent(cardRect, false);
            frameRect.anchorMin = new Vector2(0f, 0.5f);
            frameRect.anchorMax = new Vector2(0f, 0.5f);
            frameRect.pivot = new Vector2(0f, 0.5f);
            frameRect.anchoredPosition = new Vector2(24f, 0f);
            frameRect.sizeDelta = new Vector2(94f, 94f);

            Image frameBg = portraitFrame.GetComponent<Image>();
            frameBg.color = PortraitBg;
            frameBg.raycastTarget = false;
            Outline frameOutline = portraitFrame.GetComponent<Outline>();
            frameOutline.effectColor = InkBlack;
            frameOutline.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject pImgObj = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
            pImgObj.transform.SetParent(frameRect, false);
            Image pImg = pImgObj.GetComponent<Image>();
            pImg.preserveAspect = true;
            pImg.raycastTarget = false;
            Stretch(pImg.rectTransform);

            Text pPlaceholder = CreateText(
                frameRect, "Placeholder", "空",
                Vector2.zero, new Vector2(94f, 94f),
                24, FontStyle.Bold, TextAnchor.MiddleCenter, MutedSlate);
            Stretch(pPlaceholder.rectTransform);

            // 左侧文字与角标
            Text seatBadge = CreateText(
                cardRect, "SeatBadge", (seatIndex + 1) + "P",
                new Vector2(142f, -15f), new Vector2(56f, 28f),
                20, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            Text roleBadge = CreateText(
                cardRect, "RoleBadge", "空席位",
                new Vector2(202f, -15f), new Vector2(260f, 28f),
                16, FontStyle.Bold, TextAnchor.MiddleLeft, MutedSlate);

            Text nameText = CreateText(
                cardRect, "NameText", "等待好友加入或添加人机",
                new Vector2(142f, -46f), new Vector2(440f, 38f),
                23, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            Text readyBadge = CreateText(
                cardRect, "ReadyBadge", "○ 未预备",
                new Vector2(142f, -88f), new Vector2(320f, 26f),
                15, FontStyle.Bold, TextAnchor.MiddleLeft, MutedSlate);

            // 右侧控件区：顺位选择块（< 1P >）
            float slotBlockX = 636f;
            float ctrlCenterY = -64f;
            Button prevBtn = CreateCenteredButton(
                cardRect, "SlotPrev", "<",
                new Vector2(slotBlockX, ctrlCenterY),
                new Vector2(44f, 46f),
                SoftPanelGray, InkBlack, 19,
                () => SteamLobbyService.Instance.RequestCycleSeat(seatIndex, -1));
            ConfigureButtonColors(prevBtn, SoftPanelGray, HoverGray, DividerGray);
            Outline prevOutline = prevBtn.gameObject.AddComponent<PixelOutline>();
            prevOutline.effectColor = InkBlack;
            prevOutline.effectDistance = new Vector2(1f, -1f);

            GameObject slotBox = CreateBar(
                cardRect, "SlotValueBox",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(slotBlockX + 50f, ctrlCenterY - 23f),
                new Vector2(slotBlockX + 138f, ctrlCenterY + 23f),
                PureWhite);
            Outline slotOutline = slotBox.AddComponent<PixelOutline>();
            slotOutline.effectColor = InkBlack;
            slotOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Text slotVal = CreateText(
                slotBox.transform, "Value", (seatIndex + 1) + "P",
                Vector2.zero, new Vector2(88f, 46f),
                19, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);
            Stretch(slotVal.rectTransform);

            Button nextBtn = CreateCenteredButton(
                cardRect, "SlotNext", ">",
                new Vector2(slotBlockX + 144f, ctrlCenterY),
                new Vector2(44f, 46f),
                SoftPanelGray, InkBlack, 19,
                () => SteamLobbyService.Instance.RequestCycleSeat(seatIndex, 1));
            ConfigureButtonColors(nextBtn, SoftPanelGray, HoverGray, DividerGray);
            Outline nextOutline = nextBtn.gameObject.AddComponent<PixelOutline>();
            nextOutline.effectColor = InkBlack;
            nextOutline.effectDistance = new Vector2(1f, -1f);

            // 右侧控件区：角色下拉框 Dropdown
            Dropdown dropdown = CreateCharacterDropdown(cardRect, seatIndex, 846f, ctrlCenterY, 276f, 46f);

            // 人机右上角移除按钮
            Button removeBtn = CreateButton(
                cardRect, "RemoveCpuButton", "移除人机",
                new Vector2(CardWidth - 134f, -41f),
                new Vector2(114f, 46f),
                DangerBg, DangerInk, 15,
                () => SteamLobbyService.Instance.HostRemoveCpu(seatIndex));
            ConfigureButtonColors(removeBtn, DangerBg, DangerHover, new Color(0.92f, 0.78f, 0.78f, 1f));
            Outline removeOutline = removeBtn.gameObject.AddComponent<PixelOutline>();
            removeOutline.effectColor = DangerInk;
            removeOutline.effectDistance = new Vector2(1.5f, -1.5f);

            SeatCardWidgets widgets = new SeatCardWidgets
            {
                Root = cardRect,
                CardBackground = cardBg,
                CardOutline = cardOutline,
                AccentBar = accentImg,
                PortraitOutline = frameOutline,
                PortraitImage = pImg,
                PortraitPlaceholder = pPlaceholder,
                SeatBadgeText = seatBadge,
                RoleBadgeText = roleBadge,
                NameText = nameText,
                ReadyBadgeText = readyBadge,
                SeatPrevButton = prevBtn,
                SeatNextButton = nextBtn,
                SeatValueText = slotVal,
                CharacterDropdown = dropdown,
                RemoveCpuButton = removeBtn
            };

            dropdown.onValueChanged.AddListener(val =>
            {
                if (widgets.SuppressDropdownCallback)
                {
                    return;
                }

                OnCharacterDropdownChanged(seatIndex, val);
            });

            return widgets;
        }

        private Dropdown CreateCharacterDropdown(
            RectTransform parent,
            int seatIndex,
            float x,
            float centerY,
            float width,
            float height)
        {
            GameObject ddObj = new GameObject(
                "CharacterDropdown_" + seatIndex,
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline),
                typeof(Dropdown));
            RectTransform ddRect = ddObj.GetComponent<RectTransform>();
            ddRect.SetParent(parent, false);
            ddRect.anchorMin = new Vector2(0f, 1f);
            ddRect.anchorMax = new Vector2(0f, 1f);
            ddRect.pivot = new Vector2(0f, 0.5f);
            ddRect.anchoredPosition = new Vector2(x, centerY);
            ddRect.sizeDelta = new Vector2(width, height);

            Image ddBg = ddObj.GetComponent<Image>();
            ddBg.color = PureWhite;
            ddBg.raycastTarget = true;

            Outline ddOutline = ddObj.GetComponent<Outline>();
            ddOutline.effectColor = InkBlack;
            ddOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Text caption = CreateText(
                ddRect, "Label", "选择角色",
                Vector2.zero, new Vector2(width - 42f, height),
                17, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            RectTransform capRect = caption.rectTransform;
            capRect.anchorMin = Vector2.zero;
            capRect.anchorMax = Vector2.one;
            capRect.offsetMin = new Vector2(14f, 0f);
            capRect.offsetMax = new Vector2(-34f, 0f);

            Text arrow = CreateText(
                ddRect, "Arrow", "▼",
                Vector2.zero, new Vector2(28f, height),
                13, FontStyle.Bold, TextAnchor.MiddleCenter, InkBlack);
            arrow.rectTransform.anchorMin = new Vector2(1f, 0f);
            arrow.rectTransform.anchorMax = new Vector2(1f, 1f);
            arrow.rectTransform.pivot = new Vector2(1f, 0.5f);
            arrow.rectTransform.offsetMin = new Vector2(-34f, 0f);
            arrow.rectTransform.offsetMax = new Vector2(-8f, 0f);

            // Dropdown Template
            GameObject templateObj = new GameObject(
                "Template",
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline),
                typeof(ScrollRect));
            RectTransform templateRect = templateObj.GetComponent<RectTransform>();
            templateRect.SetParent(ddRect, false);
            templateRect.anchorMin = new Vector2(0f, 0f);
            templateRect.anchorMax = new Vector2(1f, 0f);
            templateRect.pivot = new Vector2(0.5f, 1f);
            templateRect.anchoredPosition = new Vector2(0f, -2f);
            templateRect.sizeDelta = new Vector2(0f, 176f);

            Image templateImg = templateObj.GetComponent<Image>();
            templateImg.color = PureWhite;
            Outline templateOutline = templateObj.GetComponent<Outline>();
            templateOutline.effectColor = InkBlack;
            templateOutline.effectDistance = new Vector2(2f, -2f);

            GameObject viewportObj = new GameObject(
                "Viewport",
                typeof(RectTransform),
                typeof(Image),
                typeof(Mask));
            RectTransform viewportRect = viewportObj.GetComponent<RectTransform>();
            viewportRect.SetParent(templateRect, false);
            Stretch(viewportRect);
            viewportObj.GetComponent<Image>().color = Color.white;
            viewportObj.GetComponent<Mask>().showMaskGraphic = false;

            GameObject contentObj = new GameObject("Content", typeof(RectTransform));
            RectTransform contentRect = contentObj.GetComponent<RectTransform>();
            contentRect.SetParent(viewportRect, false);
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 44f);

            GameObject itemObj = new GameObject(
                "Item",
                typeof(RectTransform),
                typeof(Toggle));
            RectTransform itemRect = itemObj.GetComponent<RectTransform>();
            itemRect.SetParent(contentRect, false);
            itemRect.anchorMin = new Vector2(0f, 0.5f);
            itemRect.anchorMax = new Vector2(1f, 0.5f);
            itemRect.sizeDelta = new Vector2(0f, 44f);

            GameObject itemBgObj = new GameObject("Item Background", typeof(RectTransform), typeof(Image));
            itemBgObj.transform.SetParent(itemRect, false);
            Stretch(itemBgObj.GetComponent<RectTransform>());
            Image itemBg = itemBgObj.GetComponent<Image>();
            itemBg.color = PureWhite;

            GameObject itemCheckObj = new GameObject("Item Checkmark", typeof(RectTransform), typeof(Image));
            itemCheckObj.transform.SetParent(itemRect, false);
            Stretch(itemCheckObj.GetComponent<RectTransform>());
            Image itemCheck = itemCheckObj.GetComponent<Image>();
            itemCheck.color = LocalCardBg;

            Text itemLabel = CreateText(
                itemRect, "Item Label", "角色",
                Vector2.zero, new Vector2(width - 24f, 44f),
                16, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);
            itemLabel.rectTransform.anchorMin = Vector2.zero;
            itemLabel.rectTransform.anchorMax = Vector2.one;
            itemLabel.rectTransform.offsetMin = new Vector2(14f, 0f);
            itemLabel.rectTransform.offsetMax = new Vector2(-10f, 0f);

            Toggle itemToggle = itemObj.GetComponent<Toggle>();
            itemToggle.targetGraphic = itemBg;
            itemToggle.graphic = itemCheck;
            itemToggle.isOn = false;
            ConfigureSelectableColors(itemToggle, PureWhite, SoftPanelGray, HoverGray);

            ScrollRect scroll = templateObj.GetComponent<ScrollRect>();
            scroll.content = contentRect;
            scroll.viewport = viewportRect;
            scroll.horizontal = false;
            scroll.vertical = true;

            templateObj.SetActive(false);

            Dropdown dd = ddObj.GetComponent<Dropdown>();
            dd.targetGraphic = ddBg;
            dd.template = templateRect;
            dd.captionText = caption;
            dd.itemText = itemLabel;
            return dd;
        }

        private void BuildCpuPickerPopup()
        {
            cpuPickerPopup = new GameObject(
                "CpuArchetypePopup",
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline),
                typeof(PixelShadow));
            RectTransform rect = cpuPickerPopup.GetComponent<RectTransform>();
            rect.SetParent(panelRect, false);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(50f, 118f);
            rect.sizeDelta = new Vector2(280f, 278f);

            Image bg = cpuPickerPopup.GetComponent<Image>();
            bg.color = PureWhite;
            bg.raycastTarget = true;

            Outline outline = cpuPickerPopup.GetComponent<Outline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = cpuPickerPopup.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(6f, -8f);

            CreateBar(rect, "PopupTopStrip", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -4f), Vector2.zero, TacticalYellow);

            CreateText(
                rect, "PopupTitle", "选择人机倾向",
                new Vector2(16f, -12f), new Vector2(248f, 28f),
                16, FontStyle.Bold, TextAnchor.MiddleLeft, InkBlack);

            CpuArchetype[] archetypes =
            {
                CpuArchetype.Aggressive,
                CpuArchetype.Economist,
                CpuArchetype.Guardian,
                CpuArchetype.Hunter
            };

            for (int index = 0; index < archetypes.Length; index++)
            {
                CpuArchetype archetype = archetypes[index];
                Button pickBtn = CreateButton(
                    rect,
                    "PickCpu_" + archetype,
                    LobbyState.ArchetypeLabel(archetype),
                    new Vector2(16f, -46f - index * 42f),
                    new Vector2(248f, 36f),
                    SoftPanelGray,
                    InkBlack,
                    15,
                    () =>
                    {
                        cpuPickerPopup.SetActive(false);
                        SteamLobbyService.Instance.HostAddCpu(archetype, selectedCpuDifficulty);
                    });
                ConfigureButtonColors(pickBtn, SoftPanelGray, HoverGray, DividerGray);
                Outline pickOutline = pickBtn.gameObject.AddComponent<PixelOutline>();
                pickOutline.effectColor = DividerGray;
                pickOutline.effectDistance = new Vector2(1f, -1f);
            }

            Button diffBtn = CreateButton(
                rect,
                "CpuDifficultyToggle",
                "难度：普通",
                new Vector2(16f, -220f),
                new Vector2(248f, 38f),
                TacticalYellow,
                InkBlack,
                15,
                CycleSelectedCpuDifficulty);
            ConfigureButtonColors(diffBtn, TacticalYellow, TacticalYellowHover, new Color(0.85f, 0.66f, 0.04f, 1f));
            Outline diffOutline = diffBtn.gameObject.AddComponent<PixelOutline>();
            diffOutline.effectColor = InkBlack;
            diffOutline.effectDistance = new Vector2(1.5f, -1.5f);
            difficultyToggleLabel = diffBtn.GetComponentInChildren<Text>();
            cpuPickerPopup.SetActive(false);
        }

        private void CycleSelectedCpuDifficulty()
        {
            switch (selectedCpuDifficulty)
            {
                case CpuDifficulty.Easy:
                    selectedCpuDifficulty = CpuDifficulty.Normal;
                    break;
                case CpuDifficulty.Normal:
                    selectedCpuDifficulty = CpuDifficulty.Hard;
                    break;
                default:
                    selectedCpuDifficulty = CpuDifficulty.Easy;
                    break;
            }

            if (difficultyToggleLabel != null)
            {
                difficultyToggleLabel.text = "难度：" + LobbyState.DifficultyLabel(selectedCpuDifficulty);
            }
        }

        private void BuildFriendListPopup()
        {
            friendListPopup = new GameObject(
                "SteamFriendListPopup",
                typeof(RectTransform),
                typeof(Image));
            RectTransform popupRect = friendListPopup.GetComponent<RectTransform>();
            popupRect.SetParent(panelRect, false);
            Stretch(popupRect);

            Image blocker = friendListPopup.GetComponent<Image>();
            blocker.color = new Color(0.03f, 0.04f, 0.06f, 0.48f);
            blocker.raycastTarget = true;

            GameObject card = new GameObject(
                "FriendListCard",
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline),
                typeof(PixelShadow));
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.SetParent(popupRect, false);
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.sizeDelta = new Vector2(840f, 650f);

            Image cardBg = card.GetComponent<Image>();
            cardBg.color = PureWhite;
            cardBg.raycastTarget = true;

            Outline outline = card.GetComponent<Outline>();
            outline.effectColor = InkBlack;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = card.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            shadow.effectDistance = new Vector2(8f, -10f);

            CreateBar(
                cardRect,
                "FriendListTopStrip",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(0f, -5f),
                Vector2.zero,
                TacticalYellow);

            CreateText(
                cardRect,
                "Title",
                "邀请 Steam 好友",
                new Vector2(22f, -13f),
                new Vector2(420f, 34f),
                22,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                InkBlack);

            Button refreshButton = CreateButton(
                cardRect,
                "RefreshFriendsButton",
                "刷新",
                new Vector2(612f, -13f),
                new Vector2(96f, 38f),
                SoftPanelGray,
                InkBlack,
                15,
                RefreshFriendList);
            ConfigureButtonColors(refreshButton, SoftPanelGray, HoverGray, DividerGray);
            Outline refreshOutline = refreshButton.gameObject.AddComponent<PixelOutline>();
            refreshOutline.effectColor = InkBlack;
            refreshOutline.effectDistance = new Vector2(1.5f, -1.5f);

            Button closeButton = CreateButton(
                cardRect,
                "CloseFriendsButton",
                "关闭",
                new Vector2(720f, -13f),
                new Vector2(96f, 38f),
                InkBlack,
                PureWhite,
                15,
                () => friendListPopup.SetActive(false));
            ConfigureButtonColors(
                closeButton,
                InkBlack,
                new Color(0.16f, 0.19f, 0.24f, 1f),
                new Color(0.03f, 0.04f, 0.06f, 1f));
            Outline closeOutline = closeButton.gameObject.AddComponent<PixelOutline>();
            closeOutline.effectColor = TacticalYellow;
            closeOutline.effectDistance = new Vector2(1.5f, -1.5f);

            friendListStatusText = CreateText(
                cardRect,
                "FriendListStatus",
                "正在读取 Steam 好友…",
                new Vector2(22f, -54f),
                new Vector2(796f, 24f),
                14,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                MutedSlate);

            GameObject viewport = new GameObject(
                "FriendListViewport",
                typeof(RectTransform),
                typeof(Image),
                typeof(Mask));
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.SetParent(cardRect, false);
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = new Vector2(20f, 64f);
            viewportRect.offsetMax = new Vector2(-20f, -88f);

            Image viewportImage = viewport.GetComponent<Image>();
            viewportImage.color = new Color(0.96f, 0.97f, 0.98f, 1f);
            viewportImage.raycastTarget = true;
            viewport.GetComponent<Mask>().showMaskGraphic = true;

            GameObject content = new GameObject("FriendListContent", typeof(RectTransform));
            friendListContent = content.GetComponent<RectTransform>();
            friendListContent.SetParent(viewportRect, false);
            friendListContent.anchorMin = new Vector2(0f, 1f);
            friendListContent.anchorMax = new Vector2(1f, 1f);
            friendListContent.pivot = new Vector2(0.5f, 1f);
            friendListContent.anchoredPosition = Vector2.zero;
            friendListContent.sizeDelta = Vector2.zero;

            friendListScroll = viewport.GetComponent<ScrollRect>();
            if (friendListScroll == null)
            {
                friendListScroll = viewport.AddComponent<ScrollRect>();
            }

            friendListScroll.content = friendListContent;
            friendListScroll.viewport = viewportRect;
            friendListScroll.horizontal = false;
            friendListScroll.vertical = true;
            friendListScroll.movementType = ScrollRect.MovementType.Clamped;
            friendListScroll.scrollSensitivity = 34f;

            CreateText(
                cardRect,
                "Footer",
                "仅显示 Steam 即时好友。邀请会直接进入当前房间，不依赖 Steam Overlay。",
                new Vector2(22f, -612f),
                new Vector2(796f, 22f),
                13,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                MutedSlate);

            friendListPopup.SetActive(false);
        }

        private void RefreshFriendList()
        {
            if (friendListPopup == null || friendListContent == null)
            {
                return;
            }

            for (int index = 0; index < friendRows.Count; index++)
            {
                if (friendRows[index] != null)
                {
                    Destroy(friendRows[index]);
                }
            }

            friendRows.Clear();

            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (!SteamManager.IsInitialized || service == null || !service.IsOnlineLobbyActive)
            {
                friendListStatusText.text = "Steam 好友列表不可用，请确认 Steam 已登录且房间仍然有效。";
                friendListStatusText.color = AccentAmberInk;
                friendListContent.sizeDelta = Vector2.zero;
                return;
            }

            int friendCount = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            List<SteamFriendEntry> entries = new List<SteamFriendEntry>(friendCount);
            CSteamID localId = SteamUser.GetSteamID();
            int onlineCount = 0;
            for (int index = 0; index < friendCount; index++)
            {
                CSteamID friendId = SteamFriends.GetFriendByIndex(
                    index,
                    EFriendFlags.k_EFriendFlagImmediate);
                if (!friendId.IsValid() || friendId == localId)
                {
                    continue;
                }

                string displayName = SteamFriends.GetFriendPersonaName(friendId);
                if (string.IsNullOrEmpty(displayName))
                {
                    displayName = friendId.m_SteamID.ToString();
                }

                EPersonaState state = SteamFriends.GetFriendPersonaState(friendId);
                if (state != EPersonaState.k_EPersonaStateOffline)
                {
                    onlineCount++;
                }

                entries.Add(new SteamFriendEntry
                {
                    Id = friendId,
                    DisplayName = displayName,
                    State = state,
                    InLobby = service.IsMemberInCurrentLobby(friendId)
                });
            }

            entries.Sort((left, right) =>
            {
                int leftRank = left.InLobby ? 0 : left.State == EPersonaState.k_EPersonaStateOffline ? 2 : 1;
                int rightRank = right.InLobby ? 0 : right.State == EPersonaState.k_EPersonaStateOffline ? 2 : 1;
                int rankCompare = leftRank.CompareTo(rightRank);
                return rankCompare != 0
                    ? rankCompare
                    : StringComparer.CurrentCultureIgnoreCase.Compare(left.DisplayName, right.DisplayName);
            });

            friendListStatusText.text = entries.Count == 0
                ? "未找到 Steam 好友。"
                : string.Concat(
                    "共 ",
                    entries.Count.ToString(),
                    " 位好友 · ",
                    onlineCount.ToString(),
                    " 位在线 · 点击右侧按钮发送房间邀请");
            friendListStatusText.color = MutedSlate;

            int visibleCount = Mathf.Min(entries.Count, 100);
            for (int index = 0; index < visibleCount; index++)
            {
                friendRows.Add(CreateFriendRow(friendListContent, entries[index], index));
            }

            friendListContent.sizeDelta = new Vector2(
                0f,
                Mathf.Max(1, visibleCount) * FriendRowPitch + 8f);
            friendListContent.anchoredPosition = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            friendListScroll.verticalNormalizedPosition = 1f;
        }

        private GameObject CreateFriendRow(
            RectTransform parent,
            SteamFriendEntry friend,
            int rowIndex)
        {
            GameObject row = new GameObject(
                "Friend_" + friend.Id.m_SteamID,
                typeof(RectTransform),
                typeof(Image),
                typeof(PixelOutline));
            RectTransform rowRect = row.GetComponent<RectTransform>();
            rowRect.SetParent(parent, false);
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0.5f, 1f);
            rowRect.anchoredPosition = new Vector2(0f, -rowIndex * FriendRowPitch - 4f);
            rowRect.sizeDelta = new Vector2(0f, FriendRowHeight);

            bool offline = friend.State == EPersonaState.k_EPersonaStateOffline;
            Image rowBg = row.GetComponent<Image>();
            rowBg.color = friend.InLobby
                ? ReadyBg
                : offline
                    ? SoftPanelGray
                    : PureWhite;
            rowBg.raycastTarget = false;

            Outline rowOutline = row.GetComponent<Outline>();
            rowOutline.effectColor = DividerGray;
            rowOutline.effectDistance = new Vector2(1f, -1f);

            CreateBar(
                rowRect,
                "StatusStrip",
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                Vector2.zero,
                new Vector2(5f, 0f),
                friend.InLobby
                    ? ReadyInk
                    : offline ? MutedSlate : CpuCyanInk);

            Text nameText = CreateText(
                rowRect,
                "Name",
                friend.DisplayName,
                new Vector2(18f, -5f),
                new Vector2(560f, 25f),
                17,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                friend.InLobby ? ReadyInk : offline ? MutedSlate : InkBlack);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;

            Text stateText = CreateText(
                rowRect,
                "State",
                friend.InLobby ? "已在当前房间" : PersonaStateLabel(friend.State),
                new Vector2(18f, -29f),
                new Vector2(560f, 19f),
                13,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                friend.InLobby ? ReadyInk : MutedSlate);

            Button invite = CreateButton(
                rowRect,
                "InviteFriend",
                friend.InLobby ? "已在房间" : offline ? "离线" : "邀请",
                new Vector2(0f, -7f),
                new Vector2(150f, 42f),
                friend.InLobby || offline ? SoftPanelGray : TacticalYellow,
                friend.InLobby || offline ? MutedSlate : InkBlack,
                15,
                null);
            RectTransform inviteRect = invite.GetComponent<RectTransform>();
            inviteRect.anchorMin = new Vector2(1f, 1f);
            inviteRect.anchorMax = new Vector2(1f, 1f);
            inviteRect.pivot = new Vector2(1f, 1f);
            inviteRect.anchoredPosition = new Vector2(-10f, -7f);

            Outline inviteOutline = invite.gameObject.AddComponent<PixelOutline>();
            inviteOutline.effectColor = friend.InLobby || offline ? DividerGray : InkBlack;
            inviteOutline.effectDistance = new Vector2(1.5f, -1.5f);
            ConfigureButtonColors(
                invite,
                friend.InLobby || offline ? SoftPanelGray : TacticalYellow,
                friend.InLobby || offline ? SoftPanelGray : TacticalYellowHover,
                friend.InLobby || offline ? SoftPanelGray : new Color(0.85f, 0.66f, 0.04f, 1f));
            invite.interactable = !friend.InLobby && !offline;

            Text inviteLabel = invite.GetComponentInChildren<Text>();
            CSteamID targetId = friend.Id;
            invite.onClick.AddListener(() =>
            {
                SteamLobbyService activeService = SteamLobbyService.InstanceOrNull;
                if (activeService != null && activeService.InviteSteamFriend(targetId))
                {
                    invite.interactable = false;
                    if (inviteLabel != null)
                    {
                        inviteLabel.text = "已发送";
                    }
                }
            });

            return row;
        }

        private static string PersonaStateLabel(EPersonaState state)
        {
            switch (state)
            {
                case EPersonaState.k_EPersonaStateOnline:
                    return "● 在线";
                case EPersonaState.k_EPersonaStateBusy:
                    return "● 忙碌";
                case EPersonaState.k_EPersonaStateAway:
                    return "● 离开";
                case EPersonaState.k_EPersonaStateSnooze:
                    return "● 打盹";
                case EPersonaState.k_EPersonaStateLookingToTrade:
                    return "● 想交易";
                case EPersonaState.k_EPersonaStateLookingToPlay:
                    return "● 想玩游戏";
                case EPersonaState.k_EPersonaStateInvisible:
                    return "● 隐身";
                default:
                    return "○ 离线";
            }
        }

        public void RefreshAll()
        {
            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            bool online = service != null && service.IsOnlineLobbyActive;
            bool isHost = service == null || !online || service.IsHost;

            if (headerStatusText != null)
            {
                headerStatusText.text = online
                    ? $"固定地图：map2 · 房间人数 {LobbyState.FilledSeatCount}/4 · {(isHost ? "你是房主" : "等待房主开始")}"
                    : "固定地图：map2 · 正在连接 Steam 好友房…";
            }

            if (noticeText != null && service != null && !string.IsNullOrEmpty(service.StatusMessage) &&
                string.IsNullOrEmpty(noticeText.text))
            {
                noticeText.text = service.StatusMessage;
                noticeText.color = MutedSlate;
            }

            IReadOnlyList<CharacterSpec> allChars = CharacterCatalog.All;

            for (int index = 0; index < LobbyState.SeatCount; index++)
            {
                SeatCardWidgets card = seatCards[index];
                if (card == null)
                {
                    continue;
                }

                LobbySeat seat = LobbyState.Get(index);
                CharacterSpec charSpec = CharacterCatalog.Get(seat.CharacterId);
                bool isLocal = seat.Kind == LobbySeatKind.LocalHuman;
                bool isCpu = seat.Kind == LobbySeatKind.Cpu;
                bool isEmpty = seat.IsEmpty;

                card.CardBackground.color = isEmpty
                    ? SoftPanelGray
                    : (isLocal ? LocalCardBg : PureWhite);
                if (card.CardOutline != null)
                {
                    card.CardOutline.effectColor = isLocal ? InkBlack : DividerGray;
                    card.CardOutline.effectDistance = isLocal
                        ? new Vector2(2f, -2f)
                        : new Vector2(1.5f, -1.5f);
                }

                card.AccentBar.color = isEmpty ? DividerGray : charSpec.AccentColor;
                if (card.PortraitOutline != null)
                {
                    card.PortraitOutline.effectColor = isEmpty ? DividerGray : InkBlack;
                }

                card.SeatBadgeText.text = (index + 1) + "P";
                card.SeatBadgeText.color = isEmpty ? MutedSlate : InkBlack;
                card.SeatValueText.text = (index + 1) + "P";

                if (isEmpty)
                {
                    card.PortraitImage.sprite = null;
                    card.PortraitImage.enabled = false;
                    card.PortraitPlaceholder.gameObject.SetActive(true);
                    card.PortraitPlaceholder.text = "空";
                    card.PortraitPlaceholder.color = MutedSlate;
                    card.RoleBadgeText.text = "空席位";
                    card.RoleBadgeText.color = MutedSlate;
                    card.NameText.text = "等待好友加入或添加人机";
                    card.NameText.color = MutedSlate;
                    card.ReadyBadgeText.text = "○ 待加入";
                    card.ReadyBadgeText.color = MutedSlate;
                }
                else
                {
                    Sprite portrait = CharacterCatalog.LoadPortrait(charSpec.Id);
                    card.PortraitImage.sprite = portrait;
                    card.PortraitImage.enabled = portrait != null;
                    card.PortraitPlaceholder.gameObject.SetActive(portrait == null);
                    if (portrait == null)
                    {
                        card.PortraitPlaceholder.text = charSpec.DisplayName.Substring(0, 1);
                        card.PortraitPlaceholder.color = InkBlack;
                    }

                    bool isHostSeat = online && service != null
                        ? (seat.IsHuman && seat.SteamId == service.GetHostSteamId().m_SteamID)
                        : (index == LobbyState.HostSeat);

                    if (seat.Kind == LobbySeatKind.Cpu)
                    {
                        card.RoleBadgeText.text = "人机 · " + LobbyState.ArchetypeLabel(seat.Archetype);
                        card.RoleBadgeText.color = CpuCyanInk;
                        card.NameText.text = $"人机 {index + 1}（{LobbyState.DifficultyLabel(seat.Difficulty)}）";
                        card.ReadyBadgeText.text = "● 已就绪";
                        card.ReadyBadgeText.color = ReadyInk;
                    }
                    else
                    {
                        card.RoleBadgeText.text = isHostSeat
                            ? (isLocal ? "房主 · 你" : "房主")
                            : (isLocal ? "好友 · 你" : "Steam 好友");
                        card.RoleBadgeText.color = isHostSeat ? AccentAmberInk : BodyInk;
                        card.NameText.text = !string.IsNullOrEmpty(seat.DisplayName)
                            ? seat.DisplayName
                            : (isLocal ? "本机玩家" : "远程玩家");
                        card.ReadyBadgeText.text = isHostSeat
                            ? "● 房主"
                            : (seat.Ready ? "● 已预备" : "○ 未预备");
                        card.ReadyBadgeText.color = (isHostSeat || seat.Ready) ? ReadyInk : MutedSlate;
                    }

                    card.NameText.color = InkBlack;
                }

                bool canEditSlotAndChar = !isEmpty && online &&
                    (isHost ? (isLocal || isCpu) : isLocal);
                card.SeatPrevButton.gameObject.SetActive(!isEmpty);
                card.SeatNextButton.gameObject.SetActive(!isEmpty);
                card.SeatValueText.transform.parent.gameObject.SetActive(!isEmpty);
                card.CharacterDropdown.gameObject.SetActive(!isEmpty);

                card.SeatPrevButton.interactable = canEditSlotAndChar;
                card.SeatNextButton.interactable = canEditSlotAndChar;

                if (!isEmpty)
                {
                    card.SuppressDropdownCallback = true;
                    List<Dropdown.OptionData> options = new List<Dropdown.OptionData>(allChars.Count);
                    int selectedIdx = 0;
                    for (int c = 0; c < allChars.Count; c++)
                    {
                        CharacterSpec optSpec = allChars[c];
                        bool isCurrent = string.Equals(optSpec.Id, charSpec.Id, StringComparison.Ordinal);
                        if (isCurrent)
                        {
                            selectedIdx = c;
                        }

                        bool takenByOther = !isCurrent && LobbyState.IsCharacterTaken(optSpec.Id, excludeSeat: index);
                        string label = takenByOther
                            ? optSpec.DisplayName + " (已选)"
                            : optSpec.DisplayName;
                        options.Add(new Dropdown.OptionData(label));
                    }

                    card.CharacterDropdown.options = options;
                    card.CharacterDropdown.SetValueWithoutNotify(selectedIdx);
                    card.CharacterDropdown.RefreshShownValue();
                    card.CharacterDropdown.interactable = canEditSlotAndChar;
                    card.SuppressDropdownCallback = false;
                }

                card.RemoveCpuButton.gameObject.SetActive(isCpu && isHost && online);
            }

            // 底部按钮刷新
            bool canAddCpu = online && isHost && !LobbyState.AllSeatsFilled;
            addCpuButton.gameObject.SetActive(isHost);
            addCpuButton.interactable = canAddCpu;
            if (addCpuBg != null)
            {
                addCpuBg.color = canAddCpu ? SoftPanelGray : new Color(0.96f, 0.965f, 0.975f, 1f);
            }

            if (addCpuOutline != null)
            {
                addCpuOutline.effectColor = canAddCpu ? InkBlack : DividerGray;
            }

            if (addCpuButtonLabel != null)
            {
                addCpuButtonLabel.color = canAddCpu ? InkBlack : MutedSlate;
            }

            inviteButton.interactable = online;
            if (inviteBg != null)
            {
                inviteBg.color = online ? InkBlack : SoftPanelGray;
            }

            if (inviteOutline != null)
            {
                inviteOutline.effectColor = online ? TacticalYellow : DividerGray;
            }

            if (inviteButtonLabel != null)
            {
                inviteButtonLabel.color = online ? PureWhite : MutedSlate;
            }

            if (isHost)
            {
                bool canStart = online && LobbyState.CanStart;
                rightActionButton.interactable = canStart;
                rightActionBg.color = canStart ? TacticalYellow : SoftPanelGray;
                ConfigureButtonColors(
                    rightActionButton,
                    canStart ? TacticalYellow : SoftPanelGray,
                    canStart ? TacticalYellowHover : SoftPanelGray,
                    canStart ? new Color(0.85f, 0.66f, 0.04f, 1f) : SoftPanelGray);
                rightActionOutline.effectColor = canStart ? InkBlack : DividerGray;
                rightActionLabel.text = "开始游戏";
                rightActionLabel.color = canStart ? InkBlack : MutedSlate;
            }
            else
            {
                int localSeat = LobbyState.LocalHumanSeat;
                bool hasLocalSeat = localSeat >= 0 &&
                                    localSeat < LobbyState.SeatCount &&
                                    LobbyState.Get(localSeat).Kind == LobbySeatKind.LocalHuman;
                bool isReady = hasLocalSeat && LobbyState.Get(localSeat).Ready;
                bool canToggleReady = online && hasLocalSeat;
                rightActionButton.interactable = canToggleReady;
                Color bgCol = !canToggleReady
                    ? SoftPanelGray
                    : (isReady ? ReadyBg : TacticalYellow);
                Color hoverCol = !canToggleReady
                    ? SoftPanelGray
                    : (isReady ? new Color(0.80f, 0.93f, 0.84f, 1f) : TacticalYellowHover);
                rightActionBg.color = bgCol;
                ConfigureButtonColors(rightActionButton, bgCol, hoverCol, bgCol);
                rightActionOutline.effectColor = !canToggleReady
                    ? DividerGray
                    : (isReady ? ReadyInk : InkBlack);
                rightActionLabel.text = !hasLocalSeat ? "同步中…" : (isReady ? "已预备 ✓" : "预备");
                rightActionLabel.color = !canToggleReady
                    ? MutedSlate
                    : (isReady ? ReadyInk : InkBlack);
            }

            if (friendListPopup != null && friendListPopup.activeSelf)
            {
                RefreshFriendList();
            }
        }

        private void OnCharacterDropdownChanged(int seatIndex, int optionIndex)
        {
            IReadOnlyList<CharacterSpec> all = CharacterCatalog.All;
            if (optionIndex < 0 || optionIndex >= all.Count)
            {
                return;
            }

            CharacterSpec target = all[optionIndex];
            if (LobbyState.IsCharacterTaken(target.Id, excludeSeat: seatIndex))
            {
                OnNoticeRaised("该角色已被选择");
                RefreshAll();
                return;
            }

            SteamLobbyService.Instance.RequestCharacter(seatIndex, target.Id);
            BindServiceEvents();
            RefreshAll();
        }

        private void OnAddCpuClicked()
        {
            if (cpuPickerPopup == null)
            {
                return;
            }

            if (friendListPopup != null)
            {
                friendListPopup.SetActive(false);
            }

            cpuPickerPopup.SetActive(!cpuPickerPopup.activeSelf);
            if (cpuPickerPopup.activeSelf)
            {
                cpuPickerPopup.transform.SetAsLastSibling();
            }
        }

        private void OnInviteClicked()
        {
            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (service == null || !service.IsOnlineLobbyActive)
            {
                OnNoticeRaised("当前未连接到 Steam 房间。");
                return;
            }

            if (friendListPopup == null)
            {
                BuildFriendListPopup();
            }

            if (friendListPopup == null)
            {
                OnNoticeRaised("好友列表界面创建失败。");
                return;
            }

            bool open = !friendListPopup.activeSelf;
            if (cpuPickerPopup != null)
            {
                cpuPickerPopup.SetActive(false);
            }

            friendListPopup.SetActive(open);
            if (open)
            {
                friendListPopup.transform.SetAsLastSibling();
                RefreshFriendList();
            }
        }

        private void OnRightActionClicked()
        {
            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (SceneTransitionOverlay.IsActive ||
                service == null ||
                !service.IsOnlineLobbyActive ||
                service.MatchStartTriggered)
            {
                return;
            }

            if (service.IsHost)
            {
                service.HostStartMatch();
            }
            else
            {
                service.RequestToggleReady();
            }
        }

        private void OnLeaveClicked()
        {
            SteamLobbyService service = SteamLobbyService.InstanceOrNull;
            if (SceneTransitionOverlay.IsActive ||
                (service != null && service.MatchStartTriggered))
            {
                return;
            }

            SteamLobbyService.LeaveActiveLobbyIfAny();
            Hide();
            onClosed?.Invoke();
        }

        // ------------------------------------------------------------------ UI 工厂工具

        private Text CreateText(
            Transform parent,
            string name,
            string content,
            Vector2 anchoredPos,
            Vector2 size,
            int fontSize,
            FontStyle style,
            TextAnchor alignment,
            Color color)
        {
            return CreateTextWithFont(
                parent,
                name,
                content,
                uiFont != null ? uiFont : DynamicFontGuard.GetUiFont(),
                anchoredPos,
                size,
                fontSize,
                style,
                alignment,
                color);
        }

        private Text CreateTextWithFont(
            Transform parent,
            string name,
            string content,
            Font font,
            Vector2 anchoredPos,
            Vector2 size,
            int fontSize,
            FontStyle style,
            TextAnchor alignment,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Text text = go.GetComponent<Text>();
            text.font = font != null ? font : DynamicFontGuard.GetUiFont();
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.text = content;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private static void ConfigureButtonColors(Button btn, Color normal, Color highlighted, Color pressed)
        {
            ConfigureSelectableColors(btn, normal, highlighted, pressed);
        }

        private static void ConfigureSelectableColors(Selectable sel, Color normal, Color highlighted, Color pressed)
        {
            if (sel == null)
            {
                return;
            }

            // targetGraphic.color 已经单独设置底色时，ColorBlock 用纯白缩放系，
            // 防止 disabled/highlighted 阶段再次乘上暗色把按钮文字/底图压黑。
            ColorBlock colors = sel.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.93f, 0.94f, 0.96f, 1f);
            colors.pressedColor = new Color(0.84f, 0.86f, 0.90f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = Color.white;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            sel.colors = colors;
        }

        private Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color labelColor,
            int fontSize,
            Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Image bg = go.GetComponent<Image>();
            bg.color = bgColor;
            bg.raycastTarget = true;

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick());
            }

            Text txt = CreateText(rect, "Label", label, Vector2.zero, size, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, labelColor);
            Stretch(txt.rectTransform);
            return btn;
        }

        private Button CreateCenteredButton(
            Transform parent,
            string name,
            string label,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Color labelColor,
            int fontSize,
            Action onClick)
        {
            Button btn = CreateButton(parent, name, label, anchoredPos, size, bgColor, labelColor, fontSize, onClick);
            RectTransform rect = btn.GetComponent<RectTransform>();
            rect.pivot = new Vector2(0f, 0.5f);
            return btn;
        }

        private static GameObject CreateBar(
            Transform parent,
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
