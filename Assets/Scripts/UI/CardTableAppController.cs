using System;
using System.Collections.Generic;
using Playcards4all.Cards;
using Playcards4all.Networking;
using Playcards4all.Rooms;
using Playcards4all.Table;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Playcards4all.UI
{
    // Main app controller driving both the Create/Join lobby and the Portrait 2D card table
    // exclusively from privacy-filtered PlayerViewSnapshot messages.
    public sealed class CardTableAppController : MonoBehaviour
    {
        private enum DragSource
        {
            None,
            Hand,
            Deck,
            PlayArea,
            Discard
        }

        private sealed class OpponentSeatView
        {
            public string PlayerId;
            public string Username;
            public int SeatIndex;
            public RectTransform Root;
            public RectTransform FanRoot;
        }

        private const string PrefKeyUsername = "Playcards4all.Username";
        private const string PrefKeyDeckInc8 = "Playcards4all.Deck.Inc8";
        private const string PrefKeyDeckInc9 = "Playcards4all.Deck.Inc9";
        private const string PrefKeyDeckInc10 = "Playcards4all.Deck.Inc10";
        private const string PrefKeyDeckJokers = "Playcards4all.Deck.Jokers";

        private static readonly Vector2 PlayCardSize = new Vector2(118f, 164f);
        private static readonly Vector2 HandCardSize = new Vector2(148f, 206f);
        private static readonly Vector2 PileSize = new Vector2(144f, 200f);

        private LocalLoopbackHub _loopbackHub;
        private HostRoomSession _hostSession;
        private readonly List<ClientRoomSession> _guestSessions = new List<ClientRoomSession>();

        private ClientRoomSession _activeGuestView;
        private PlayerViewSnapshot _currentSnapshot;

        private DeckConfig _lobbyDeckConfig = DeckConfig.Default;
        private string _selectedHandCardId;
        private string _lastNoticeShown;
        private int _nextGuestNumber = 1;

        private const float LandscapePortraitColumnAspect = 0.60f;

        private Canvas _canvas;
        private CanvasScaler _canvasScaler;
        private SafeAreaFitter _safeFitter;
        private SafeAreaFitter _tableSafeFitter;
        private RectTransform _safeRoot;
        private RectTransform _tableSafeRoot;
        private RectTransform _landscapeLeftBorder;
        private RectTransform _landscapeRightBorder;
        private Vector2Int _lastLayoutScreenSize;
        private GameObject _lobbyRoot;
        private GameObject _tableRoot;

        // Lobby UI references.
        private RectTransform _lobbyContentRect;
        private RectTransform _lobbyLogoRect;
        private InputField _usernameInput;
        private InputField _joinCodeInput;
        private Text _lobbyDeckSummaryText;
        private Text _lobbyErrorText;
        private Button _preset40Btn;
        private Button _preset52Btn;
        private Button _preset54Btn;
        private Button _toggle8Btn;
        private Button _toggle9Btn;
        private Button _toggle10Btn;
        private Button _jokersBtn;
        private Button _joinRoomBtn;
        private bool _isJoiningRoom;
        private string _joiningRoomCode;
        private float _joinSearchTimer;

        // Table UI references.
        private RectTransform _opponentsRoot;
        private RectTransform _playAreaRect;
        private RectTransform _deckRect;
        private RectTransform _discardRect;
        private RectTransform _handAreaRect;
        private RectTransform _handContentRect;
        private GameObject _emptyHandCue;
        private RectTransform _dragLayerRect;
        private RectTransform _fxLayerRect;
        private RectTransform _overlayLayerRect;
        private TableJuiceAnimator _juice;
        private bool _skipNextSnapshotAnimation;

        private Text _roomBadgeText;
        private Image _deckPileImage;
        private GameObject _deckStackLayer1;
        private GameObject _deckStackLayer2;
        private Text _deckCountText;
        private Text _discardCountText;
        private GameObject _discardEmptyHint;
        private Text _discardViewerBanner;
        private Text _viewIndicatorText;
        private Text _toastText;
        private readonly Image[] _actionLogPillBorders = new Image[VisibleLogLines];
        private readonly Image[] _actionLogPillBgs = new Image[VisibleLogLines];
        private readonly Text[] _actionLogPillTexts = new Text[VisibleLogLines];
        private Image _holdRingImage;
        private Button _infoBtn;
        private Button _leaveBtn;
        private Button _addGuestBtn;
        private Button _switchViewBtn;

        private float _toastTimer;
        private float _localLeaveFallbackTimer;
        private string _activeIncomingRequestId;
        private ulong _lastLoggedStateVersion;
        private readonly List<string> _actionLog = new List<string>();
        private const int MaxStoredLogLines = 100;
        private const int VisibleLogLines = 4;

        private readonly List<OpponentSeatView> _opponentViews = new List<OpponentSeatView>();
        private readonly List<RectTransform> _spawnedPlayCards = new List<RectTransform>();
        private readonly Dictionary<string, RectTransform> _playCardRectsById = new Dictionary<string, RectTransform>();
        private readonly List<RectTransform> _spawnedHandCards = new List<RectTransform>();
        private readonly List<Vector2> _handCardTargetPos = new List<Vector2>();
        private readonly List<float> _handCardTargetAngle = new List<float>();

        private DragSource _dragSource = DragSource.None;
        private string _dragCardId;
        private int _dragHandSourceIndex = -1;
        private RectTransform _dragGhost;
        private CanvasGroup _hiddenSourceCanvasGroup;
        private bool _dragOptionMenuActive;
        private GameObject _activeModal;
        private RectTransform _activeModalPanel;
        private float _modalPopElapsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureAppExists()
        {
            if (FindAnyObjectByType<CardTableAppController>() != null)
            {
                return;
            }

            var go = new GameObject("Playcards4allApp");
            go.AddComponent<CardTableAppController>();
        }

        private void Awake()
        {
            ConfigurePlatformOrientation();
            _lobbyDeckConfig = LoadSavedDeckConfig();
            EnsureEventSystem();
            BuildShellUi();
            BuildLobbyUi();
            BuildTableUi();
            ShowLobby();
            UpdateResponsiveOrientationLayout(true);
        }

        private static void ConfigurePlatformOrientation()
        {
#if UNITY_IOS && !UNITY_EDITOR
            bool isIpad =
                (!string.IsNullOrEmpty(SystemInfo.deviceModel)
                 && SystemInfo.deviceModel.StartsWith("iPad", StringComparison.OrdinalIgnoreCase))
                || UnityEngine.iOS.Device.generation.ToString().StartsWith("iPad", StringComparison.OrdinalIgnoreCase);

            if (isIpad)
            {
                Screen.autorotateToPortrait = true;
                Screen.autorotateToPortraitUpsideDown = true;
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                Screen.orientation = ScreenOrientation.AutoRotation;
            }
            else
            {
                Screen.autorotateToPortrait = true;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = false;
                Screen.autorotateToLandscapeRight = false;
                Screen.orientation = ScreenOrientation.Portrait;
            }
#endif
        }

        private void Update()
        {
            _hostSession?.Tick();

            for (int i = 0; i < _guestSessions.Count; i++)
            {
                _guestSessions[i].Tick();
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toastText != null)
                {
                    _toastText.text = string.Empty;
                }
            }

            if (_localLeaveFallbackTimer > 0f)
            {
                _localLeaveFallbackTimer -= Time.unscaledDeltaTime;
                if (_localLeaveFallbackTimer <= 0f)
                {
                    TeardownSessions();
                    ShowLobby();
                    _lobbyErrorText.text = "You left the room.";
                }
            }

            AnimateHandCardPositions();
            AnimateModalPopIn();
            AnimateLobbyKeyboardLift();
            AnimateLobbyAtmosphere();
            UpdateJoinSearchingFeedback();
            UpdateResponsiveOrientationLayout(false);
        }

        private void OnDestroy()
        {
            TeardownSessions();
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var esGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(esGo);
        }

        private void BuildShellUi()
        {
            var canvasGo = new GameObject("AppCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            _canvasScaler = canvasGo.GetComponent<CanvasScaler>();
            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1080f, 1920f);
            _canvasScaler.matchWidthOrHeight = 0.5f;

            // Bright cheerful sky-blue diagonal-striped arcade backdrop spanning full screen (including iPad landscape borders).
            Image bg = UiFactory.CreateRect("Background", canvasGo.transform).gameObject.AddComponent<Image>();
            bg.sprite = ProceduralCardSprites.SkyBackdrop;
            bg.type = Image.Type.Tiled;
            bg.pixelsPerUnitMultiplier = 0.85f;
            bg.color = Color.white;
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = false;

            // Subtle shaded side pillars shown only in Landscape (e.g. iPad) to frame the centered portrait column cleanly.
            Image leftBorder = UiFactory.CreatePanel("LandscapeLeftBorder", canvasGo.transform, new Color(0.02f, 0.16f, 0.34f, 0.34f), false);
            leftBorder.raycastTarget = false;
            _landscapeLeftBorder = leftBorder.rectTransform;
            _landscapeLeftBorder.gameObject.SetActive(false);

            Image rightBorder = UiFactory.CreatePanel("LandscapeRightBorder", canvasGo.transform, new Color(0.02f, 0.16f, 0.34f, 0.34f), false);
            rightBorder.raycastTarget = false;
            _landscapeRightBorder = rightBorder.rectTransform;
            _landscapeRightBorder.gameObject.SetActive(false);

            _safeRoot = UiFactory.CreateRect("SafeArea", canvasGo.transform);
            UiFactory.Stretch(_safeRoot);
            _safeFitter = _safeRoot.gameObject.AddComponent<SafeAreaFitter>();
            _safeFitter.LandscapePortraitAspect = LandscapePortraitColumnAspect;

            // Table root ignores the top camera safe area so the top bar sits cleanly near the top edge.
            _tableSafeRoot = UiFactory.CreateRect("TableSafeArea", canvasGo.transform);
            UiFactory.Stretch(_tableSafeRoot);
            _tableSafeFitter = _tableSafeRoot.gameObject.AddComponent<SafeAreaFitter>();
            _tableSafeFitter.IgnoreTopSafeArea = true;
            _tableSafeFitter.LandscapePortraitAspect = LandscapePortraitColumnAspect;
        }

        private void UpdateResponsiveOrientationLayout(bool force)
        {
            var currentSize = new Vector2Int(Screen.width, Screen.height);
            if (!force && currentSize == _lastLayoutScreenSize)
            {
                return;
            }

            _lastLayoutScreenSize = currentSize;
            bool isLandscape = Screen.width > Screen.height && Screen.height > 0;

            if (_canvasScaler != null)
            {
                // Match height in Landscape so the centered portrait column keeps exact portrait card/font proportions.
                _canvasScaler.matchWidthOrHeight = isLandscape ? 1f : 0.5f;
            }

            _safeFitter?.ForceApply();
            _tableSafeFitter?.ForceApply();

            if (_landscapeLeftBorder != null && _landscapeRightBorder != null)
            {
                _landscapeLeftBorder.gameObject.SetActive(isLandscape);
                _landscapeRightBorder.gameObject.SetActive(isLandscape);

                if (isLandscape && _tableSafeRoot != null)
                {
                    float colMinX = _tableSafeRoot.anchorMin.x;
                    float colMaxX = _tableSafeRoot.anchorMax.x;
                    SetAnchors(_landscapeLeftBorder, 0f, 0f, colMinX, 1f);
                    SetAnchors(_landscapeRightBorder, colMaxX, 0f, 1f, 1f);
                }
            }

            if (_currentSnapshot != null && _tableRoot != null && _tableRoot.activeSelf)
            {
                Canvas.ForceUpdateCanvases();
                RefreshPlayAreaCards(_currentSnapshot);
                RefreshHandCards(_currentSnapshot);
            }
        }

        private void BuildLobbyUi()
        {
            _lobbyRoot = UiFactory.CreateRect("LobbyRoot", _safeRoot).gameObject;
            UiFactory.Stretch((RectTransform)_lobbyRoot.transform);

            // Grounded curved depth shadow + decorative translucent fanned cards peeking along the bottom edge.
            Image lobbyBottomShadow = UiFactory.CreateRect("LobbyBottomShadow", _lobbyRoot.transform).gameObject.AddComponent<Image>();
            lobbyBottomShadow.sprite = ProceduralCardSprites.BottomHandShadow;
            lobbyBottomShadow.color = Color.white;
            lobbyBottomShadow.raycastTarget = false;
            SetAnchors(lobbyBottomShadow.rectTransform, 0f, -0.10f, 1f, 0.24f);

            BuildLobbyDecorativeCardFan(_lobbyRoot.transform);

            _lobbyContentRect = UiFactory.CreateRect("LobbyContent", _lobbyRoot.transform);
            UiFactory.Stretch(_lobbyContentRect);

            Texture2D logoTexture = Resources.Load<Texture2D>("Cards4AllLogo");
            if (logoTexture != null)
            {
                RectTransform logoRt = UiFactory.CreateRect("Cards4AllLogo", _lobbyContentRect);
                _lobbyLogoRect = logoRt;
                SetAnchors(logoRt, 0.02f, 0.818f, 0.98f, 0.996f);
                var logoImg = logoRt.gameObject.AddComponent<Image>();
                logoImg.sprite = Sprite.Create(
                    logoTexture,
                    new Rect(0f, 0f, logoTexture.width, logoTexture.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                logoImg.preserveAspect = true;
                logoImg.raycastTarget = false;
                var shadow = logoRt.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.03f, 0.26f, 0.50f, 0.38f);
                shadow.effectDistance = new Vector2(0f, -6f);
            }
            else
            {
                Text title = UiFactory.CreateText("Title", _lobbyContentRect, "Cards 4 All", 84, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                SetAnchors(title.rectTransform, 0.06f, 0.835f, 0.94f, 0.960f);
            }

            Text subtitle = UiFactory.CreateText(
                "Subtitle",
                _lobbyContentRect,
                "The app provides the cards. You provide the rules.",
                34,
                Color.white,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            SetAnchors(subtitle.rectTransform, 0.04f, 0.770f, 0.96f, 0.816f);
            subtitle.resizeTextForBestFit = true;
            subtitle.resizeTextMinSize = 24;
            subtitle.resizeTextMaxSize = 34;
            var subShadow = subtitle.gameObject.AddComponent<Shadow>();
            subShadow.effectColor = new Color(0.04f, 0.32f, 0.62f, 0.55f);
            subShadow.effectDistance = new Vector2(0f, -3f);

            // Compact single-row profile pill with saved name (defaults to random "Player XXXX").
            Image userCard = UiFactory.CreateElevatedCard("UsernameCard", _lobbyContentRect, AppTheme.CardSurface, AppTheme.CardSurfaceShadow, 8f);
            SetAnchors((RectTransform)userCard.transform.parent, 0.055f, 0.680f, 0.945f, 0.758f);

            Text userLabel = UiFactory.CreateText("UserLabel", userCard.transform, "NAME", 28, AppTheme.InkMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(userLabel.rectTransform, 0.02f, 0.12f, 0.20f, 0.88f);

            string initialName = LoadOrCreateDefaultUsername();
            _usernameInput = UiFactory.CreateInputField("UsernameInput", userCard.transform, "Enter name...", initialName, 16, 40);
            SetAnchors((RectTransform)_usernameInput.transform, 0.21f, 0.14f, 0.85f, 0.86f);
            _usernameInput.onEndEdit.AddListener(SaveUsernameIfValid);

            Button clearNameBtn = UiFactory.CreateButton("ClearNameBtn", userCard.transform, "×", AppTheme.Grey, AppTheme.InkDark, 38);
            SetAnchors((RectTransform)clearNameBtn.transform, 0.87f, 0.14f, 0.975f, 0.86f);
            clearNameBtn.onClick.AddListener(() =>
            {
                if (!string.IsNullOrEmpty(_usernameInput.text))
                {
                    _usernameInput.text = string.Empty;
                    _usernameInput.ActivateInputField();
                }
                else
                {
                    string generated = GenerateRandomPlayerName();
                    _usernameInput.text = generated;
                    SaveUsernameIfValid(generated);
                }
            });

            // --- MODE 1: CREATE ROOM (Clean single-screen card with 1-tap presets + custom toggles) ---
            Image createCard = UiFactory.CreateElevatedCard("CreateCard", _lobbyContentRect, AppTheme.CardSurface, AppTheme.GreenDark, 12f);
            SetAnchors((RectTransform)createCard.transform.parent, 0.055f, 0.352f, 0.945f, 0.664f);

            Text createHeader = UiFactory.CreateText("CreateHeader", createCard.transform, "DECK", 32, AppTheme.GreenDark, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(createHeader.rectTransform, 0.05f, 0.82f, 0.32f, 0.96f);

            Image deckPill = UiFactory.CreatePanel("DeckSummaryPill", createCard.transform, AppTheme.Gold, true);
            SetAnchors(deckPill.rectTransform, 0.34f, 0.82f, 0.95f, 0.96f);
            _lobbyDeckSummaryText = UiFactory.CreateText("DeckSummary", deckPill.transform, string.Empty, 28, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            _lobbyDeckSummaryText.resizeTextForBestFit = true;
            _lobbyDeckSummaryText.resizeTextMinSize = 20;
            _lobbyDeckSummaryText.resizeTextMaxSize = 28;
            UiFactory.Stretch(_lobbyDeckSummaryText.rectTransform, 8f, 0f, 8f, 0f);

            // 1-tap deck presets: 40 (Sueca/Bisca), 52 (Classic), 54 (+2 Jokers).
            _preset40Btn = UiFactory.CreateButton("Preset40", createCard.transform, "40 Cards", AppTheme.Grey, AppTheme.InkDark, 28);
            SetAnchors((RectTransform)_preset40Btn.transform, 0.05f, 0.62f, 0.335f, 0.78f);
            _preset40Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig = DeckConfig.Default;
                RefreshLobbyDeckButtons();
            });

            _preset52Btn = UiFactory.CreateButton("Preset52", createCard.transform, "52 Classic", AppTheme.Grey, AppTheme.InkDark, 28);
            SetAnchors((RectTransform)_preset52Btn.transform, 0.358f, 0.62f, 0.642f, 0.78f);
            _preset52Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig = new DeckConfig { include8 = true, include9 = true, include10 = true, jokerCount = 0 };
                RefreshLobbyDeckButtons();
            });

            _preset54Btn = UiFactory.CreateButton("Preset54", createCard.transform, "54 + Jokers", AppTheme.Grey, AppTheme.InkDark, 27);
            SetAnchors((RectTransform)_preset54Btn.transform, 0.665f, 0.62f, 0.95f, 0.78f);
            _preset54Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig = new DeckConfig { include8 = true, include9 = true, include10 = true, jokerCount = 2 };
                RefreshLobbyDeckButtons();
            });

            // Custom fine-grained toggles: [8] [9] [10] [Jokers: 0].
            _toggle8Btn = UiFactory.CreateButton("Toggle8", createCard.transform, "8", AppTheme.Grey, AppTheme.InkDark, 42);
            SetAnchors((RectTransform)_toggle8Btn.transform, 0.05f, 0.35f, 0.23f, 0.57f);
            _toggle8Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig.include8 = !_lobbyDeckConfig.include8;
                RefreshLobbyDeckButtons();
            });

            _toggle9Btn = UiFactory.CreateButton("Toggle9", createCard.transform, "9", AppTheme.Grey, AppTheme.InkDark, 42);
            SetAnchors((RectTransform)_toggle9Btn.transform, 0.255f, 0.35f, 0.435f, 0.57f);
            _toggle9Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig.include9 = !_lobbyDeckConfig.include9;
                RefreshLobbyDeckButtons();
            });

            _toggle10Btn = UiFactory.CreateButton("Toggle10", createCard.transform, "10", AppTheme.Grey, AppTheme.InkDark, 42);
            SetAnchors((RectTransform)_toggle10Btn.transform, 0.46f, 0.35f, 0.64f, 0.57f);
            _toggle10Btn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig.include10 = !_lobbyDeckConfig.include10;
                RefreshLobbyDeckButtons();
            });

            _jokersBtn = UiFactory.CreateButton("ToggleJokers", createCard.transform, "Jokers: 0", AppTheme.Grey, AppTheme.InkDark, 30);
            SetAnchors((RectTransform)_jokersBtn.transform, 0.68f, 0.35f, 0.95f, 0.57f);
            _jokersBtn.onClick.AddListener(() =>
            {
                _lobbyDeckConfig.jokerCount = (_lobbyDeckConfig.jokerCount + 1) % 3;
                RefreshLobbyDeckButtons();
            });

            Button createBtn = UiFactory.CreateButton("CreateRoomBtn", createCard.transform, "CREATE ROOM", AppTheme.Green, Color.white, 38);
            SetAnchors((RectTransform)createBtn.transform, 0.05f, 0.06f, 0.95f, 0.28f);
            createBtn.onClick.AddListener(OnCreateRoomClicked);

            // Crisp sunny divider pill between Create and Join modes.
            Image leftLine = UiFactory.CreatePanel("DividerLeft", _lobbyContentRect, new Color(1f, 1f, 1f, 0.55f), false);
            SetAnchors(leftLine.rectTransform, 0.08f, 0.321f, 0.40f, 0.325f);
            leftLine.raycastTarget = false;

            Image orPill = UiFactory.CreatePanel("OrPill", _lobbyContentRect, Color.white, true);
            SetAnchors(orPill.rectTransform, 0.42f, 0.303f, 0.58f, 0.343f);
            orPill.raycastTarget = false;
            Text orText = UiFactory.CreateText("OrLabel", orPill.transform, "OR", 29, AppTheme.BlueDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(orText.rectTransform);

            Image rightLine = UiFactory.CreatePanel("DividerRight", _lobbyContentRect, new Color(1f, 1f, 1f, 0.55f), false);
            SetAnchors(rightLine.rectTransform, 0.60f, 0.321f, 0.92f, 0.325f);
            rightLine.raycastTarget = false;

            // --- MODE 2: JOIN ROOM (Compact, elevated higher above keyboard zone) ---
            Image joinCard = UiFactory.CreateElevatedCard("JoinCard", _lobbyContentRect, AppTheme.CardSurface, AppTheme.BlueDark, 12f);
            SetAnchors((RectTransform)joinCard.transform.parent, 0.055f, 0.138f, 0.945f, 0.294f);

            Text joinHeader = UiFactory.CreateText("JoinHeader", joinCard.transform, "JOIN WITH CODE", 26, AppTheme.BlueDark, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(joinHeader.rectTransform, 0.05f, 0.68f, 0.42f, 0.94f);

            RectTransform joinSubRow = UiFactory.CreateRect("JoinSubRow", joinCard.transform);
            SetAnchors(joinSubRow, 0.38f, 0.68f, 0.95f, 0.94f);
            var joinSubLayout = joinSubRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            joinSubLayout.childAlignment = TextAnchor.MiddleRight;
            joinSubLayout.spacing = 6f;
            joinSubLayout.childControlWidth = true;
            joinSubLayout.childControlHeight = false;
            joinSubLayout.childForceExpandWidth = false;
            joinSubLayout.childForceExpandHeight = false;

            Text joinSubPrefix = UiFactory.CreateText("JoinSubPrefix", joinSubRow, "Wi-Fi - No Internet - 8", 21, AppTheme.InkMuted, TextAnchor.MiddleRight, FontStyle.Bold);
            joinSubPrefix.horizontalOverflow = HorizontalWrapMode.Overflow;
            joinSubPrefix.rectTransform.sizeDelta = new Vector2(0f, 30f);

            RectTransform playersIconRt = UiFactory.CreateRect("PlayersIcon", joinSubRow);
            playersIconRt.sizeDelta = new Vector2(24f, 24f);
            var iconLayout = playersIconRt.gameObject.AddComponent<LayoutElement>();
            iconLayout.preferredWidth = 24f;
            iconLayout.preferredHeight = 24f;
            var playersIconImg = playersIconRt.gameObject.AddComponent<Image>();
            playersIconImg.sprite = ProceduralCardSprites.PlayersIcon;
            playersIconImg.color = AppTheme.InkMuted;
            playersIconImg.preserveAspect = true;
            playersIconImg.raycastTarget = false;

            Text joinSubSuffix = UiFactory.CreateText("JoinSubSuffix", joinSubRow, "max", 21, AppTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            joinSubSuffix.horizontalOverflow = HorizontalWrapMode.Overflow;
            joinSubSuffix.rectTransform.sizeDelta = new Vector2(0f, 30f);

            _joinCodeInput = UiFactory.CreateInputField("JoinCodeInput", joinCard.transform, "CODE", string.Empty, 6, 46);
            SetAnchors((RectTransform)_joinCodeInput.transform, 0.05f, 0.12f, 0.59f, 0.64f);
            _joinCodeInput.contentType = InputField.ContentType.Alphanumeric;
            _joinCodeInput.textComponent.alignment = TextAnchor.MiddleCenter;
            if (_joinCodeInput.placeholder is Text codePlaceholder)
            {
                codePlaceholder.alignment = TextAnchor.MiddleCenter;
            }
            _joinCodeInput.onValueChanged.AddListener(raw =>
            {
                string cleaned = SanitizeRoomCodeInput(raw);
                if (cleaned != _joinCodeInput.text)
                {
                    _joinCodeInput.SetTextWithoutNotify(cleaned);
                }
            });

            _joinRoomBtn = UiFactory.CreateButton("JoinRoomBtn", joinCard.transform, "JOIN", AppTheme.Blue, Color.white, 38);
            SetAnchors((RectTransform)_joinRoomBtn.transform, 0.63f, 0.12f, 0.95f, 0.64f);
            _joinRoomBtn.onClick.AddListener(OnJoinRoomFromLobbyClicked);

            _lobbyErrorText = UiFactory.CreateText("LobbyError", _lobbyContentRect, string.Empty, 30, AppTheme.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(_lobbyErrorText.rectTransform, 0.06f, 0.068f, 0.94f, 0.132f);
            var errShadow = _lobbyErrorText.gameObject.AddComponent<Shadow>();
            errShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.70f);
            errShadow.effectDistance = new Vector2(0f, -3f);

            // Compact top-right "?" button opening the 1-screen Touch Gestures Guide.
            Button helpBtn = UiFactory.CreateButton("LobbyHelpBtn", _lobbyRoot.transform, "?", AppTheme.Gold, AppTheme.InkDark, 36);
            RectTransform helpRt = (RectTransform)helpBtn.transform;
            helpRt.anchorMin = new Vector2(1f, 1f);
            helpRt.anchorMax = new Vector2(1f, 1f);
            helpRt.pivot = new Vector2(1f, 1f);
            helpRt.anchoredPosition = new Vector2(-24f, -14f);
            helpRt.sizeDelta = new Vector2(68f, 68f);
            var helpShadow = helpRt.gameObject.AddComponent<Shadow>();
            helpShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.36f);
            helpShadow.effectDistance = new Vector2(0f, -4f);
            helpBtn.onClick.AddListener(OpenGesturesGuideModal);

            RefreshLobbyDeckButtons();
        }

        private void BuildTableUi()
        {
            _tableRoot = UiFactory.CreateRect("TableRoot", _tableSafeRoot).gameObject;
            UiFactory.Stretch((RectTransform)_tableRoot.transform);

            // Floating top controls positioned cleanly below the top screen corners beside the front camera.
            RectTransform topBar = UiFactory.CreateRect("TopBar", _tableRoot.transform);
            SetAnchors(topBar, 0.03f, 0.917f, 0.97f, 0.967f);

            Image roomPill = UiFactory.CreateElevatedCard("RoomBadgePill", topBar, AppTheme.Gold, AppTheme.GoldDark, 6f);
            RectTransform roomPillOuter = (RectTransform)roomPill.transform.parent;
            roomPillOuter.anchorMin = new Vector2(0f, 0.08f);
            roomPillOuter.anchorMax = new Vector2(0f, 0.92f);
            roomPillOuter.pivot = new Vector2(0f, 0.5f);
            roomPillOuter.anchoredPosition = new Vector2(8f, 0f);
            roomPillOuter.sizeDelta = new Vector2(168f, 0f);
            var pillShadow = roomPillOuter.gameObject.AddComponent<Shadow>();
            pillShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.35f);
            pillShadow.effectDistance = new Vector2(0f, -4f);
            _roomBadgeText = UiFactory.CreateText("RoomBadge", roomPill.transform, "----", 36, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_roomBadgeText.rectTransform, 6f, 0f, 6f, 0f);

            _leaveBtn = UiFactory.CreateIconButton("LeaveBtn", topBar, ProceduralCardSprites.LeaveIcon, AppTheme.Coral, Color.white, 11f);
            RectTransform leaveRt = (RectTransform)_leaveBtn.transform;
            leaveRt.anchorMin = new Vector2(1f, 0.06f);
            leaveRt.anchorMax = new Vector2(1f, 0.94f);
            leaveRt.pivot = new Vector2(1f, 0.5f);
            leaveRt.anchoredPosition = new Vector2(-8f, 0f);
            leaveRt.sizeDelta = new Vector2(78f, 0f);
            var leaveShadow = leaveRt.gameObject.AddComponent<Shadow>();
            leaveShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.35f);
            leaveShadow.effectDistance = new Vector2(0f, -4f);
            _leaveBtn.onClick.AddListener(OpenRoomMenuModal);

            _infoBtn = UiFactory.CreateIconButton("InfoBtn", topBar, ProceduralCardSprites.InfoIcon, AppTheme.Blue, Color.white, 11f);
            RectTransform infoRt = (RectTransform)_infoBtn.transform;
            infoRt.anchorMin = new Vector2(1f, 0.06f);
            infoRt.anchorMax = new Vector2(1f, 0.94f);
            infoRt.pivot = new Vector2(1f, 0.5f);
            infoRt.anchoredPosition = new Vector2(-98f, 0f);
            infoRt.sizeDelta = new Vector2(78f, 0f);
            var infoShadow = infoRt.gameObject.AddComponent<Shadow>();
            infoShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.35f);
            infoShadow.effectDistance = new Vector2(0f, -4f);
            _infoBtn.onClick.AddListener(OpenRoomInfoModal);

            bool showLoopbackBar = true;
#if UNITY_IOS && !UNITY_EDITOR
            showLoopbackBar = false;
#endif

            // Compact loopback test bar for testing multi-device privacy & takeover right inside Unity Editor.
            Image testBar = UiFactory.CreatePanel("LoopbackTestBar", _tableRoot.transform, new Color(0.06f, 0.40f, 0.70f, 0.85f), true);
            SetAnchors(testBar.rectTransform, 0.03f, 0.878f, 0.97f, 0.912f);
            testBar.gameObject.SetActive(showLoopbackBar);

            _viewIndicatorText = UiFactory.CreateText("ViewIndicator", testBar.transform, "View: Host", 19, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(_viewIndicatorText.rectTransform, 0.03f, 0f, 0.40f, 1f);

            _addGuestBtn = UiFactory.CreateButton("AddGuestBtn", testBar.transform, "+ Guest", AppTheme.Green, Color.white, 18);
            SetAnchors((RectTransform)_addGuestBtn.transform, 0.42f, 0.10f, 0.62f, 0.90f);
            _addGuestBtn.onClick.AddListener(SpawnLoopbackGuest);

            _switchViewBtn = UiFactory.CreateButton("SwitchViewBtn", testBar.transform, "Switch View", AppTheme.Gold, AppTheme.InkDark, 18);
            SetAnchors((RectTransform)_switchViewBtn.transform, 0.64f, 0.10f, 0.845f, 0.90f);
            _switchViewBtn.onClick.AddListener(CycleActiveView);

            Button testTakeoverBtn = UiFactory.CreateButton("TestTakeoverBtn", testBar.transform, "Takeover", AppTheme.Coral, Color.white, 16);
            SetAnchors((RectTransform)testTakeoverBtn.transform, 0.86f, 0.10f, 0.985f, 0.90f);
            testTakeoverBtn.onClick.AddListener(OpenLoopbackTakeoverTester);

            // Opponent seats area: shift upward on iOS to reclaim the hidden Editor debug bar space.
            _opponentsRoot = UiFactory.CreateRect("OpponentsRoot", _tableRoot.transform);
            SetAnchors(
                _opponentsRoot,
                0.03f,
                showLoopbackBar ? 0.768f : 0.796f,
                0.97f,
                showLoopbackBar ? 0.874f : 0.911f);

            // Expanded tactile emerald felt card mat framed in crisp cream/white.
            Image matFrame = UiFactory.CreateElevatedCard("PlayAreaFrame", _tableRoot.transform, AppTheme.FeltBorder, AppTheme.FeltShadow, 10f);
            SetAnchors(
                (RectTransform)matFrame.transform.parent,
                0.03f,
                0.354f,
                0.97f,
                showLoopbackBar ? 0.762f : 0.790f);

            RectTransform feltRt = UiFactory.CreateRect("PlayArea", matFrame.transform);
            _playAreaRect = feltRt;
            UiFactory.Stretch(_playAreaRect, 8f, 8f, 8f, 8f);
            var feltImg = feltRt.gameObject.AddComponent<Image>();
            feltImg.sprite = ProceduralCardSprites.FeltMat;
            feltImg.color = Color.white;

            // Subtle inset cream trim line echoing a real card-table felt mat.
            RectTransform innerTrimRt = UiFactory.CreateRect("PlayAreaInnerLine", _playAreaRect);
            UiFactory.Stretch(innerTrimRt, 14f, 14f, 14f, 14f);
            var innerTrimImg = innerTrimRt.gameObject.AddComponent<Image>();
            innerTrimImg.sprite = ProceduralCardSprites.RoundedOutline;
            innerTrimImg.type = Image.Type.Sliced;
            innerTrimImg.color = new Color(1f, 0.99f, 0.92f, 0.28f);
            innerTrimImg.raycastTarget = false;

            // Subtle centerpiece game logo watermark replacing the prototype "PLAY AREA" text.
            Texture2D tableLogoTex = Resources.Load<Texture2D>("Cards4AllLogo");
            if (tableLogoTex != null)
            {
                RectTransform watermarkRt = UiFactory.CreateRect("PlayAreaWatermark", _playAreaRect);
                SetAnchors(watermarkRt, 0.12f, 0.32f, 0.88f, 0.68f);
                var watermarkImg = watermarkRt.gameObject.AddComponent<Image>();
                watermarkImg.sprite = Sprite.Create(
                    tableLogoTex,
                    new Rect(0f, 0f, tableLogoTex.width, tableLogoTex.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                watermarkImg.preserveAspect = true;
                watermarkImg.color = new Color(1f, 1f, 1f, 0.18f);
                watermarkImg.raycastTarget = false;
            }

            // Floating discard-viewer & toast banners overlaid along the top/bottom edges of the play area.
            _discardViewerBanner = UiFactory.CreateText("DiscardViewerBanner", _playAreaRect, string.Empty, 28, AppTheme.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            SetAnchors(_discardViewerBanner.rectTransform, 0.04f, 0.90f, 0.96f, 0.99f);
            var discBannerShadow = _discardViewerBanner.gameObject.AddComponent<Shadow>();
            discBannerShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.70f);
            discBannerShadow.effectDistance = new Vector2(0f, -2f);

            _toastText = UiFactory.CreateText("ToastText", _playAreaRect, string.Empty, 28, Color.white, TextAnchor.LowerCenter, FontStyle.Bold);
            SetAnchors(_toastText.rectTransform, 0.04f, 0.01f, 0.96f, 0.10f);
            var toastShadow = _toastText.gameObject.AddComponent<Shadow>();
            toastShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.65f);
            toastShadow.effectDistance = new Vector2(0f, -2f);

            // Rich curved depth shadow rising right behind the fanned hand so the bottom feels grounded.
            Image handShadow = UiFactory.CreateRect("BottomHandShadow", _tableRoot.transform).gameObject.AddComponent<Image>();
            handShadow.sprite = ProceduralCardSprites.BottomHandShadow;
            handShadow.color = Color.white;
            handShadow.raycastTarget = false;
            SetAnchors(handShadow.rectTransform, 0f, -0.10f, 1f, 0.275f);

            // Floating Deck (left), frosted 4-row Action Log (middle), and Discard (right) directly over the sky backdrop.
            RectTransform pilesRow = UiFactory.CreateRect("PilesBar", _tableRoot.transform);
            SetAnchors(pilesRow, 0.03f, 0.226f, 0.97f, 0.348f);

            BuildActionLogPanel(pilesRow);
            BuildDeckWidget(pilesRow);
            BuildDiscardWidget(pilesRow);

            // Transparent bottom private hand area (no white tray) for fanned cards ("leque").
            _handAreaRect = UiFactory.CreateRect("HandArea", _tableRoot.transform);
            SetAnchors(_handAreaRect, 0.02f, 0.004f, 0.98f, 0.224f);

            BuildEmptyHandCue(_handAreaRect);

            _handContentRect = UiFactory.CreateRect("HandCards", _handAreaRect);
            UiFactory.Stretch(_handContentRect, 10f, 6f, 10f, 6f);

            _fxLayerRect = UiFactory.CreateRect("FxLayer", _tableRoot.transform);
            UiFactory.Stretch(_fxLayerRect);
            _juice = gameObject.AddComponent<TableJuiceAnimator>();
            _juice.Initialize(_fxLayerRect);

            _dragLayerRect = UiFactory.CreateRect("DragLayer", _tableRoot.transform);
            UiFactory.Stretch(_dragLayerRect);

            // Tactile radial ring shown while long-pressing Deck/Discard or holding a dragged card over a drop option.
            RectTransform holdRingRt = UiFactory.CreateRect("HoldProgressRing", _dragLayerRect);
            holdRingRt.sizeDelta = new Vector2(116f, 116f);
            _holdRingImage = holdRingRt.gameObject.AddComponent<Image>();
            _holdRingImage.sprite = ProceduralCardSprites.HoldRing;
            _holdRingImage.type = Image.Type.Filled;
            _holdRingImage.fillMethod = Image.FillMethod.Radial360;
            _holdRingImage.fillOrigin = (int)Image.Origin360.Top;
            _holdRingImage.fillClockwise = true;
            _holdRingImage.color = AppTheme.Gold;
            _holdRingImage.raycastTarget = false;
            var ringShadow = holdRingRt.gameObject.AddComponent<Shadow>();
            ringShadow.effectColor = new Color(0.03f, 0.14f, 0.28f, 0.55f);
            ringShadow.effectDistance = new Vector2(0f, -3f);
            _holdRingImage.gameObject.SetActive(false);

            _overlayLayerRect = UiFactory.CreateRect("OverlayLayer", _tableRoot.transform);
            UiFactory.Stretch(_overlayLayerRect);
        }

        private void BuildEmptyHandCue(RectTransform parent)
        {
            RectTransform cueRoot = UiFactory.CreateRect("EmptyHandCue", parent);
            UiFactory.Stretch(cueRoot);
            _emptyHandCue = cueRoot.gameObject;

            float[] offsetsX = { -46f, 0f, 46f };
            float[] offsetsY = { -16f, -6f, -16f };
            float[] angles = { 12f, 0f, -12f };
            Vector2 ghostSize = new Vector2(106f, 148f);

            for (int i = 0; i < 3; i++)
            {
                RectTransform slot = UiFactory.CreateRect($"GhostCard_{i}", cueRoot);
                slot.anchorMin = new Vector2(0.5f, 0.5f);
                slot.anchorMax = new Vector2(0.5f, 0.5f);
                slot.sizeDelta = ghostSize;
                slot.anchoredPosition = new Vector2(offsetsX[i], offsetsY[i]);
                slot.localRotation = Quaternion.Euler(0f, 0f, angles[i]);

                var fill = slot.gameObject.AddComponent<Image>();
                fill.sprite = ProceduralCardSprites.RoundedPanel;
                fill.type = Image.Type.Sliced;
                fill.color = new Color(1f, 1f, 1f, 0.06f);
                fill.raycastTarget = false;

                RectTransform outlineRt = UiFactory.CreateRect("Outline", slot);
                UiFactory.Stretch(outlineRt);
                var outline = outlineRt.gameObject.AddComponent<Image>();
                outline.sprite = ProceduralCardSprites.RoundedOutline;
                outline.type = Image.Type.Sliced;
                outline.color = new Color(1f, 1f, 1f, 0.26f);
                outline.raycastTarget = false;
            }
        }

        private void BuildActionLogPanel(RectTransform parent)
        {
            Image logBorder = UiFactory.CreatePanel("ActionLogBorder", parent, new Color(1f, 1f, 1f, 0.74f), true);
            SetAnchors(logBorder.rectTransform, 0.185f, 0.02f, 0.815f, 0.98f);
            var logShadow = logBorder.gameObject.AddComponent<Shadow>();
            logShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.30f);
            logShadow.effectDistance = new Vector2(0f, -4f);

            Image logBg = UiFactory.CreatePanel("ActionLogPanel", logBorder.transform, new Color(0.95f, 0.985f, 1f, 0.90f), true);
            UiFactory.Stretch(logBg.rectTransform, 3f, 3f, 3f, 3f);
            logBg.raycastTarget = false;

            var logButton = logBorder.gameObject.AddComponent<Button>();
            logButton.targetGraphic = logBg;
            ColorBlock logColors = logButton.colors;
            logColors.normalColor = Color.white;
            logColors.highlightedColor = new Color(1.03f, 1.03f, 1.03f, 1f);
            logColors.pressedColor = new Color(0.90f, 0.94f, 0.98f, 1f);
            logButton.colors = logColors;
            logButton.onClick.AddListener(OpenActionLogHistoryModal);

            // 1 column x 4 big stacked single-line centered pills (newest highlighted at top).
            const float padX = 0.03f;
            const float padY = 0.04f;
            const float gapY = 0.032f;
            float cellH = (1f - (padY * 2f) - (gapY * (VisibleLogLines - 1))) / VisibleLogLines;

            for (int i = 0; i < VisibleLogLines; i++)
            {
                float yMax = 1f - padY - (i * (cellH + gapY));
                float yMin = yMax - cellH;

                Image pillBorder = UiFactory.CreatePanel($"LogPill_{i}", logBg.transform, AppTheme.InsetBorder, true);
                SetAnchors(pillBorder.rectTransform, padX, yMin, 1f - padX, yMax);
                pillBorder.raycastTarget = false;

                Image pillBg = UiFactory.CreatePanel("Bg", pillBorder.transform, Color.white, true);
                UiFactory.Stretch(pillBg.rectTransform, 2f, 2f, 2f, 2f);
                pillBg.raycastTarget = false;

                Text pillText = UiFactory.CreateText("Text", pillBg.transform, string.Empty, 30, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
                pillText.supportRichText = true;
                pillText.resizeTextForBestFit = true;
                pillText.resizeTextMinSize = 20;
                pillText.resizeTextMaxSize = 30;
                UiFactory.Stretch(pillText.rectTransform, 10f, 2f, 10f, 2f);

                _actionLogPillBorders[i] = pillBorder;
                _actionLogPillBgs[i] = pillBg;
                _actionLogPillTexts[i] = pillText;
                pillBorder.gameObject.SetActive(false);
            }
        }

        private void BuildDeckWidget(RectTransform parent)
        {
            // Subtle offset stack cards behind DeckPile so the deck reads as a physical stack.
            _deckStackLayer2 = CreateDeckStackEdge("DeckStackEdge2", parent, new Vector2(9f, -9f), new Color(0.68f, 0.76f, 0.86f, 1f));
            _deckStackLayer1 = CreateDeckStackEdge("DeckStackEdge1", parent, new Vector2(4.5f, -4.5f), new Color(0.84f, 0.89f, 0.95f, 1f));

            RectTransform deckRt = UiFactory.CreateRect("DeckPile", parent);
            _deckRect = deckRt;
            deckRt.anchorMin = new Vector2(0.088f, 0.52f);
            deckRt.anchorMax = new Vector2(0.088f, 0.52f);
            deckRt.sizeDelta = PileSize;

            _deckPileImage = deckRt.gameObject.AddComponent<Image>();
            _deckPileImage.sprite = ProceduralCardSprites.CardBack;
            var deckShadow = deckRt.gameObject.AddComponent<Shadow>();
            deckShadow.effectColor = new Color(0.03f, 0.18f, 0.38f, 0.36f);
            deckShadow.effectDistance = new Vector2(0f, -5f);

            _deckCountText = UiFactory.CreateText("DeckCount", deckRt, "0", 58, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_deckCountText.rectTransform);
            UiFactory.AddCrispOutline(_deckCountText, Color.black, 3.2f);

            var drag = deckRt.gameObject.AddComponent<CardDragWidget>();
            drag.Clicked += eventData => SendAction(new ActionRequestMessage { action = RoomActionType.Draw });
            drag.Held += eventData => OpenDeckMenu();
            drag.DragStarted += data =>
            {
                if (_currentSnapshot == null || _currentSnapshot.deckCount <= 0)
                {
                    return;
                }

                StartDrag(DragSource.Deck, null, null, false, data.position, null);
            };
            drag.DragMoved += UpdateDragGhost;
            drag.DragHeld += OnDragHeld;
            drag.DragEnded += OnDragEnded;
            drag.HoldProgress += OnHoldProgress;
        }

        private static GameObject CreateDeckStackEdge(string name, RectTransform parent, Vector2 offset, Color tint)
        {
            RectTransform rt = UiFactory.CreateRect(name, parent);
            rt.anchorMin = new Vector2(0.088f, 0.52f);
            rt.anchorMax = new Vector2(0.088f, 0.52f);
            rt.sizeDelta = PileSize;
            rt.anchoredPosition = offset;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = ProceduralCardSprites.CardBack;
            img.color = tint;
            img.raycastTarget = false;
            return rt.gameObject;
        }

        private void BuildDiscardWidget(RectTransform parent)
        {
            RectTransform discardRt = UiFactory.CreateRect("DiscardPile", parent);
            _discardRect = discardRt;
            discardRt.anchorMin = new Vector2(0.912f, 0.50f);
            discardRt.anchorMax = new Vector2(0.912f, 0.50f);
            discardRt.sizeDelta = PileSize;

            // Translucent discard dock with crisp rounded outline and faint X when empty.
            var placeholder = discardRt.gameObject.AddComponent<Image>();
            placeholder.sprite = ProceduralCardSprites.RoundedPanel;
            placeholder.type = Image.Type.Sliced;
            placeholder.color = new Color(0.05f, 0.28f, 0.52f, 0.34f);

            RectTransform outlineRt = UiFactory.CreateRect("DiscardSlotOutline", discardRt);
            UiFactory.Stretch(outlineRt);
            var outlineImg = outlineRt.gameObject.AddComponent<Image>();
            outlineImg.sprite = ProceduralCardSprites.RoundedOutline;
            outlineImg.type = Image.Type.Sliced;
            outlineImg.color = new Color(1f, 1f, 1f, 0.65f);
            outlineImg.raycastTarget = false;

            Text emptyCross = UiFactory.CreateText("DiscardEmptyHint", discardRt, "×", 80, new Color(1f, 0.56f, 0.44f, 0.34f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(emptyCross.rectTransform);
            _discardEmptyHint = emptyCross.gameObject;

            _discardCountText = UiFactory.CreateText("DiscardCount", discardRt, "0", 58, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_discardCountText.rectTransform);
            UiFactory.AddCrispOutline(_discardCountText, Color.black, 3.2f);

            var drag = discardRt.gameObject.AddComponent<CardDragWidget>();
            drag.Clicked += eventData => SendAction(new ActionRequestMessage { action = RoomActionType.TakeTopDiscardToHand });
            drag.Held += eventData => OpenDiscardMenu();
            drag.DragStarted += data =>
            {
                if (_currentSnapshot == null || _currentSnapshot.discardPile == null || _currentSnapshot.discardPile.Length == 0)
                {
                    return;
                }

                PublicCardDto top = _currentSnapshot.discardPile[_currentSnapshot.discardPile.Length - 1];
                CardData visible = new CardData(-1, (Suit)top.suit, (Rank)top.rank);
                Transform topVisual = _discardRect.Find("TopDiscardVisual");
                StartDrag(DragSource.Discard, top.publicInstanceId, visible, true, data.position, topVisual as RectTransform);
            };
            drag.DragMoved += UpdateDragGhost;
            drag.DragHeld += OnDragHeld;
            drag.DragEnded += OnDragEnded;
            drag.HoldProgress += OnHoldProgress;
        }

        private static DeckConfig LoadSavedDeckConfig()
        {
            return new DeckConfig
            {
                include8 = PlayerPrefs.GetInt(PrefKeyDeckInc8, 0) == 1,
                include9 = PlayerPrefs.GetInt(PrefKeyDeckInc9, 0) == 1,
                include10 = PlayerPrefs.GetInt(PrefKeyDeckInc10, 0) == 1,
                jokerCount = Mathf.Clamp(PlayerPrefs.GetInt(PrefKeyDeckJokers, 0), 0, 2)
            };
        }

        private void SaveDeckConfig()
        {
            PlayerPrefs.SetInt(PrefKeyDeckInc8, _lobbyDeckConfig.include8 ? 1 : 0);
            PlayerPrefs.SetInt(PrefKeyDeckInc9, _lobbyDeckConfig.include9 ? 1 : 0);
            PlayerPrefs.SetInt(PrefKeyDeckInc10, _lobbyDeckConfig.include10 ? 1 : 0);
            PlayerPrefs.SetInt(PrefKeyDeckJokers, _lobbyDeckConfig.ClampedJokerCount);
            PlayerPrefs.Save();
        }

        private void RefreshLobbyDeckButtons()
        {
            SetToggleButtonVisual(_toggle8Btn, "8", _lobbyDeckConfig.include8);
            SetToggleButtonVisual(_toggle9Btn, "9", _lobbyDeckConfig.include9);
            SetToggleButtonVisual(_toggle10Btn, "10", _lobbyDeckConfig.include10);

            int jokers = _lobbyDeckConfig.ClampedJokerCount;
            UiFactory.SetButtonPalette(
                _jokersBtn,
                jokers > 0 ? AppTheme.Gold : AppTheme.Grey,
                AppTheme.InkDark,
                $"Jokers: {jokers}");

            bool is40 = !_lobbyDeckConfig.include8 && !_lobbyDeckConfig.include9 && !_lobbyDeckConfig.include10 && jokers == 0;
            bool is52 = _lobbyDeckConfig.include8 && _lobbyDeckConfig.include9 && _lobbyDeckConfig.include10 && jokers == 0;
            bool is54 = _lobbyDeckConfig.include8 && _lobbyDeckConfig.include9 && _lobbyDeckConfig.include10 && jokers == 2;

            SetPresetButtonVisual(_preset40Btn, is40);
            SetPresetButtonVisual(_preset52Btn, is52);
            SetPresetButtonVisual(_preset54Btn, is54);

            _lobbyDeckSummaryText.text = _lobbyDeckConfig.ToBadgeLabel();
            SaveDeckConfig();
        }

        private static void SetPresetButtonVisual(Button button, bool active)
        {
            UiFactory.SetButtonPalette(
                button,
                active ? AppTheme.Blue : AppTheme.InsetLight,
                active ? Color.white : AppTheme.InkMuted);
        }

        private static void SetToggleButtonVisual(Button button, string name, bool enabled)
        {
            UiFactory.SetButtonPalette(
                button,
                enabled ? AppTheme.GreenLight : AppTheme.Grey,
                enabled ? AppTheme.InkDark : AppTheme.InkMuted,
                name);
        }

        private static string GenerateRandomPlayerName()
        {
            return $"Player {UnityEngine.Random.Range(1000, 10000)}";
        }

        private static string LoadOrCreateDefaultUsername()
        {
            string saved = PlayerPrefs.GetString(PrefKeyUsername, string.Empty).Trim();
            if (Players.PlayerState.IsValidUsername(saved, out _))
            {
                return saved;
            }

            string generated = GenerateRandomPlayerName();
            PlayerPrefs.SetString(PrefKeyUsername, generated);
            PlayerPrefs.Save();
            return generated;
        }

        private static void SaveUsernameIfValid(string rawName)
        {
            if (Players.PlayerState.IsValidUsername(rawName, out _))
            {
                PlayerPrefs.SetString(PrefKeyUsername, rawName.Trim());
                PlayerPrefs.Save();
            }
        }

        private void OnCreateRoomClicked()
        {
            string rawName = _usernameInput != null ? _usernameInput.text : string.Empty;
            if (!Players.PlayerState.IsValidUsername(rawName, out string error))
            {
                _lobbyErrorText.text = error;
                return;
            }

            SaveUsernameIfValid(rawName);

            _lobbyErrorText.text = string.Empty;
            TeardownSessions();

            string roomCode = RoomCodeGenerator.Generate(4);
#if UNITY_IOS && !UNITY_EDITOR
            var hostTransport = new IosNetworkTransport();
            hostTransport.StatusChanged += ShowToast;
#else
            _loopbackHub = new LocalLoopbackHub();
            var hostTransport = new LocalLoopbackTransport(_loopbackHub);
#endif

            _hostSession = new HostRoomSession(hostTransport, roomCode, rawName, _lobbyDeckConfig);
            _hostSession.HostSnapshotUpdated += OnHostSnapshotUpdated;
            _hostSession.RoomClosed += reason =>
            {
                ShowLobby();
                _lobbyErrorText.text = reason;
            };
            _hostSession.Start();

            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            _activeGuestView = null;
            ShowTable();
        }

        private void OnJoinRoomFromLobbyClicked()
        {
            if (_isJoiningRoom)
            {
                TeardownSessions();
                _lobbyErrorText.text = "Join cancelled.";
                return;
            }

#if UNITY_IOS && !UNITY_EDITOR
            string rawName = _usernameInput != null ? _usernameInput.text : string.Empty;
            if (!Players.PlayerState.IsValidUsername(rawName, out string error))
            {
                _lobbyErrorText.text = error;
                return;
            }

            SaveUsernameIfValid(rawName);

            string roomCode = (_joinCodeInput != null ? _joinCodeInput.text : string.Empty).Trim().ToUpperInvariant();
            if (roomCode.Length < 4)
            {
                _lobbyErrorText.text = "Enter a valid room code.";
                return;
            }

            _lobbyErrorText.text = string.Empty;
            TeardownSessions();
            SetJoiningState(true, roomCode);

            var transport = new IosNetworkTransport();
            transport.StatusChanged += status =>
            {
                if (_lobbyRoot.activeSelf)
                {
                    _lobbyErrorText.text = status;
                }
                else
                {
                    ShowToast(status);
                }
            };

            var client = new ClientRoomSession(transport);
            _guestSessions.Add(client);
            _activeGuestView = client;

            client.JoinResultReceived += result =>
            {
                if (result == null)
                {
                    return;
                }

                if (result.success)
                {
                    ShowTable();
                    ShowToast($"Joined room {roomCode}.");
                    return;
                }

                if (result.requiresTakeoverConfirmation)
                {
                    OpenRemoteTakeoverConfirmModal(client, roomCode, rawName.Trim());
                    return;
                }

                _lobbyErrorText.text = result.error;
                TeardownSessions();
                ShowLobby();
            };

            client.SnapshotUpdated += snapshot =>
            {
                if (_activeGuestView == client)
                {
                    ApplySnapshot(snapshot);
                }
            };

            client.Replaced += reason =>
            {
                TeardownSessions();
                ShowLobby();
                _lobbyErrorText.text = reason;
            };

            client.RoomEnded += reason =>
            {
                TeardownSessions();
                ShowLobby();
                _lobbyErrorText.text = reason;
            };

            client.Disconnected += reason =>
            {
                if (_localLeaveFallbackTimer > 0f)
                {
                    TeardownSessions();
                    ShowLobby();
                    _lobbyErrorText.text = "You left the room.";
                    return;
                }

                if (_lobbyRoot.activeSelf)
                {
                    _lobbyErrorText.text = reason;
                }
                else
                {
                    ShowToast(reason);
                }
            };

            client.ErrorReceived += err => ShowToast(err);

            _lobbyErrorText.text = $"Searching for room {roomCode}...";
            client.ConnectAndJoin(roomCode, rawName);
#else
            _lobbyErrorText.text = "Use 'Create Room' + '+ Guest' for Editor testing. Real Wi-Fi joining activates on iPhone/iPad builds.";
#endif
        }

        private void OpenGesturesGuideModal()
        {
            _overlayLayerRect.SetParent(_safeRoot, false);
            _overlayLayerRect.SetAsLastSibling();
            UiFactory.Stretch(_overlayLayerRect);

            RectTransform panel = CreateModalPanel("Quick Gestures", 680f, 640f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            CreateGestureRow(body, "TAP DECK", "Draw top card to your hand", AppTheme.Blue, 0.85f, 0.99f);
            CreateGestureRow(body, "HOLD DECK", "Shuffle or Gather & Shuffle all", AppTheme.Blue, 0.70f, 0.84f);
            CreateGestureRow(body, "DRAG CARD", "Play face-up, deal, or reorder hand", AppTheme.Green, 0.55f, 0.69f);
            CreateGestureRow(body, "DRAG & HOLD", "Drop face-down or return to bottom", AppTheme.Green, 0.40f, 0.54f);
            CreateGestureRow(body, "HOLD DISCARD", "Browse, clear play area, or shuffle", AppTheme.Coral, 0.25f, 0.39f);
            CreateGestureRow(body, "TAP PLAYER", "Request 1 random card (Yes / No)", AppTheme.GoldDark, 0.10f, 0.24f);

            Text tip = UiFactory.CreateText(
                "OfflineTip",
                body,
                "Keep Wi-Fi ON to play nearby  •  No internet needed",
                25,
                AppTheme.InkMuted,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            tip.resizeTextForBestFit = true;
            tip.resizeTextMinSize = 18;
            tip.resizeTextMaxSize = 25;
            SetAnchors(tip.rectTransform, 0f, 0f, 1f, 0.09f);
        }

        private static void CreateGestureRow(
            RectTransform parent,
            string badge,
            string description,
            Color badgeColor,
            float yMin,
            float yMax)
        {
            Image rowBg = UiFactory.CreatePanel($"Gesture_{badge}", parent, AppTheme.InsetLight, true);
            SetAnchors(rowBg.rectTransform, 0f, yMin, 1f, yMax);

            Image pill = UiFactory.CreatePanel("Pill", rowBg.transform, badgeColor, true);
            SetAnchors(pill.rectTransform, 0.02f, 0.12f, 0.37f, 0.88f);
            Text pillTxt = UiFactory.CreateText("PillText", pill.transform, badge, 23, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            pillTxt.resizeTextForBestFit = true;
            pillTxt.resizeTextMinSize = 17;
            pillTxt.resizeTextMaxSize = 23;
            UiFactory.Stretch(pillTxt.rectTransform, 6f, 0f, 6f, 0f);

            Text descTxt = UiFactory.CreateText("Desc", rowBg.transform, description, 27, AppTheme.InkDark, TextAnchor.MiddleLeft, FontStyle.Bold);
            descTxt.resizeTextForBestFit = true;
            descTxt.resizeTextMinSize = 20;
            descTxt.resizeTextMaxSize = 27;
            SetAnchors(descTxt.rectTransform, 0.40f, 0.05f, 0.98f, 0.95f);
        }

        private void OpenRemoteTakeoverConfirmModal(ClientRoomSession client, string roomCode, string username)
        {
            // Keep overlay on top of the Lobby screen too.
            _overlayLayerRect.SetParent(_safeRoot, false);
            _overlayLayerRect.SetAsLastSibling();
            UiFactory.Stretch(_overlayLayerRect);

            RectTransform panel = CreateModalPanel($"'{username}' in use", 600f, 320f, null, AppTheme.Coral);
            RectTransform body = CreateModalBody(panel);

            Button confirmBtn = UiFactory.CreateButton("ConfirmRemoteTakeover", body, "Replace Existing Player", AppTheme.Coral, Color.white, 26);
            SetAnchors((RectTransform)confirmBtn.transform, 0f, 0.54f, 1f, 0.98f);
            confirmBtn.onClick.AddListener(() =>
            {
                CloseModal();
                client.ConfirmTakeover(roomCode, username);
            });

            Button cancelBtn = UiFactory.CreateButton("CancelRemoteTakeover", body, "Choose Another Name", AppTheme.Grey, AppTheme.InkDark, 26);
            SetAnchors((RectTransform)cancelBtn.transform, 0f, 0.02f, 1f, 0.46f);
            cancelBtn.onClick.AddListener(() =>
            {
                CloseModal();
                TeardownSessions();
                ShowLobby();
            });
        }

        private void SpawnLoopbackGuest()
        {
            if (_hostSession == null || _loopbackHub == null)
            {
                return;
            }

            string[] sampleNames = { "Mariana", "Bruno", "Carlos", "Diogo", "Eva", "Filipe", "Gabi" };
            string name = sampleNames[(_nextGuestNumber - 1) % sampleNames.Length];
            if (_hostSession.Table.FindPlayerByUsername(name) != null)
            {
                name = $"P{_nextGuestNumber}";
            }

            _nextGuestNumber++;
            CreateLoopbackClientAndJoin(name, _hostSession.Table.RoomId, false);
        }

        private void CreateLoopbackClientAndJoin(string username, string roomId, bool autoConfirmTakeover)
        {
            var transport = new LocalLoopbackTransport(_loopbackHub);
            var guest = new ClientRoomSession(transport);
            _guestSessions.Add(guest);

            guest.JoinResultReceived += result =>
            {
                if (result == null)
                {
                    return;
                }

                if (!result.success)
                {
                    if (result.requiresTakeoverConfirmation && autoConfirmTakeover)
                    {
                        guest.ConfirmTakeover(roomId, username);
                        return;
                    }

                    ShowToast(result.error);
                    if (_guestSessions.Contains(guest))
                    {
                        _guestSessions.Remove(guest);
                        if (_activeGuestView == guest)
                        {
                            _activeGuestView = null;
                            ApplySnapshot(_hostSession != null ? SnapshotBuilder.BuildForPlayer(_hostSession.Table, _hostSession.HostPlayer) : null);
                        }
                        guest.Dispose();
                    }
                    return;
                }

                ShowToast($"{username} connected.");
            };

            guest.SnapshotUpdated += snapshot =>
            {
                if (_activeGuestView == guest)
                {
                    ApplySnapshot(snapshot);
                }
            };

            guest.Replaced += reason =>
            {
                ShowToast($"[{username}] {reason}");
                RemoveGuestSession(guest);
            };

            guest.RoomEnded += reason =>
            {
                RemoveGuestSession(guest);
            };

            guest.ErrorReceived += err =>
            {
                if (_activeGuestView == guest)
                {
                    ShowToast(err);
                }
            };

            guest.ConnectAndJoin(roomId, username);
        }

        private void RemoveGuestSession(ClientRoomSession guest)
        {
            _guestSessions.Remove(guest);
            if (_activeGuestView == guest)
            {
                _activeGuestView = null;
                if (_hostSession != null && _hostSession.IsActive)
                {
                    ApplySnapshot(SnapshotBuilder.BuildForPlayer(_hostSession.Table, _hostSession.HostPlayer));
                }
            }

            guest.Dispose();
        }

        private void CycleActiveView()
        {
            if (_hostSession == null || _guestSessions.Count == 0)
            {
                ShowToast("Add a guest first (+ Guest).");
                return;
            }

            CloseModal();
            _selectedHandCardId = null;
            _skipNextSnapshotAnimation = true;
            _juice?.ClearAll();

            if (_activeGuestView == null)
            {
                _activeGuestView = _guestSessions[0];
            }
            else
            {
                int idx = _guestSessions.IndexOf(_activeGuestView);
                _activeGuestView = idx + 1 < _guestSessions.Count ? _guestSessions[idx + 1] : null;
            }

            if (_activeGuestView != null && _activeGuestView.LatestSnapshot != null)
            {
                ApplySnapshot(_activeGuestView.LatestSnapshot);
            }
            else
            {
                ApplySnapshot(SnapshotBuilder.BuildForPlayer(_hostSession.Table, _hostSession.HostPlayer));
            }
        }

        private void OnHostSnapshotUpdated(PlayerViewSnapshot snapshot)
        {
            if (_activeGuestView == null)
            {
                ApplySnapshot(snapshot);
            }
        }

        private void SendAction(ActionRequestMessage request)
        {
            if (_activeGuestView != null)
            {
                _activeGuestView.SendAction(request);
            }
            else
            {
                _hostSession?.ExecuteHostAction(request);
            }
        }

        private void ApplySnapshot(PlayerViewSnapshot snapshot)
        {
            PlayerViewSnapshot previous = _currentSnapshot;
            bool shouldAnimate = !_skipNextSnapshotAnimation && previous != null && snapshot != null
                && previous.roomId == snapshot.roomId
                && previous.myPlayerId == snapshot.myPlayerId
                && snapshot.stateVersion > previous.stateVersion;
            _skipNextSnapshotAnimation = false;

            // Capture old seat centers before UI rebuild so cards fly cleanly from departing/moving seats.
            var oldSeatPositions = new Dictionary<string, Vector2>();
            if (shouldAnimate && _juice != null)
            {
                for (int i = 0; i < _opponentViews.Count; i++)
                {
                    oldSeatPositions[_opponentViews[i].PlayerId] = _juice.GetLocalCenter(_opponentViews[i].Root);
                }
            }

            _currentSnapshot = snapshot;
            if (snapshot == null)
            {
                return;
            }

            string myName = FindPlayerName(snapshot, snapshot.myPlayerId);
            bool isHostView = _activeGuestView == null;

            _roomBadgeText.text = snapshot.roomId;
            _deckCountText.text = snapshot.deckCount.ToString();
            if (_deckPileImage != null)
            {
                _deckPileImage.color = snapshot.deckCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            }

            if (_deckStackLayer1 != null)
            {
                _deckStackLayer1.SetActive(snapshot.deckCount >= 2);
            }

            if (_deckStackLayer2 != null)
            {
                _deckStackLayer2.SetActive(snapshot.deckCount >= 10);
            }

            _discardCountText.text = (snapshot.discardPile != null ? snapshot.discardPile.Length : 0).ToString();
            _viewIndicatorText.text = isHostView ? $"View: {myName} (Host)" : $"View: {myName} (Guest)";

            RefreshDiscardTopVisual(snapshot);
            RefreshDiscardViewerBanner(snapshot);
            RefreshOpponentSeats(snapshot);
            RefreshPlayAreaCards(snapshot);
            RefreshHandCards(snapshot);

            if (shouldAnimate)
            {
                AnimateSnapshotTransition(previous, snapshot, oldSeatPositions);
            }

            if (!string.IsNullOrEmpty(snapshot.noticeText) && snapshot.stateVersion > _lastLoggedStateVersion)
            {
                _lastLoggedStateVersion = snapshot.stateVersion;
                _lastNoticeShown = snapshot.noticeText;
                AppendActionLog(snapshot.noticeText);
            }
            else if (!string.IsNullOrEmpty(snapshot.noticeText) && snapshot.noticeText != _lastNoticeShown)
            {
                _lastNoticeShown = snapshot.noticeText;
                ShowToast(snapshot.noticeText);
            }

            CheckIncomingRandomCardRequests(snapshot);
        }

        private void AppendActionLog(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                return;
            }

            _actionLog.Add(entry);
            while (_actionLog.Count > MaxStoredLogLines)
            {
                _actionLog.RemoveAt(0);
            }

            RefreshActionLogUi();
        }

        private void RefreshActionLogUi()
        {
            for (int slot = 0; slot < VisibleLogLines; slot++)
            {
                Image border = _actionLogPillBorders[slot];
                Image bg = _actionLogPillBgs[slot];
                Text txt = _actionLogPillTexts[slot];
                if (border == null || bg == null || txt == null)
                {
                    continue;
                }

                // Newest entry sits at slot 0 (top), flowing downward through the 4 stacked pills.
                int logIndex = (_actionLog.Count - 1) - slot;
                if (logIndex < 0)
                {
                    border.gameObject.SetActive(false);
                    continue;
                }

                border.gameObject.SetActive(true);
                bool isNewest = slot == 0;
                border.color = isNewest ? AppTheme.Blue : AppTheme.InsetBorder;
                bg.color = isNewest ? Color.white : new Color(0.92f, 0.96f, 1f, 0.92f);

                string baseColor = slot == 0
                    ? "#0F2744"
                    : (slot == 1 ? "#36516E" : (slot == 2 ? "#556F8C" : "#738CA6"));
                string styled = FormatActionLogSymbols(_actionLog[logIndex], isNewest);
                txt.text = $"<color={baseColor}>{styled}</color>";
            }
        }

        private static string FormatActionLogSymbols(string raw, bool highlight)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            string deckHex = highlight ? "#1565D8" : "#4E82C6";
            string tableHex = highlight ? "#168A4C" : "#529B74";
            string discardHex = highlight ? "#D8382C" : "#C06B63";
            string redSuitHex = highlight ? "#D91F26" : "#BA5B60";
            string blackSuitHex = highlight ? "#111824" : "#4A586B";

            return raw
                .Replace("■", $"<color={deckHex}>■</color>")
                .Replace("□", $"<color={tableHex}>□</color>")
                .Replace("×", $"<color={discardHex}>×</color>")
                .Replace("♥", $"<color={redSuitHex}>♥</color>")
                .Replace("♦", $"<color={redSuitHex}>♦</color>")
                .Replace("♠", $"<color={blackSuitHex}>♠</color>")
                .Replace("♣", $"<color={blackSuitHex}>♣</color>");
        }

        private void AnimateSnapshotTransition(
            PlayerViewSnapshot prev,
            PlayerViewSnapshot next,
            Dictionary<string, Vector2> oldSeatPositions)
        {
            if (_juice == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();

            Vector2 deckPos = _juice.GetLocalCenter(_deckRect);
            Vector2 discardPos = _juice.GetLocalCenter(_discardRect);
            Vector2 myHandPos = _juice.GetLocalCenter(_handAreaRect);

            var newSeatPositions = new Dictionary<string, Vector2>();
            var newSeatFans = new Dictionary<string, RectTransform>();
            for (int i = 0; i < _opponentViews.Count; i++)
            {
                OpponentSeatView view = _opponentViews[i];
                newSeatPositions[view.PlayerId] = _juice.GetLocalCenter(view.Root);
                newSeatFans[view.PlayerId] = view.FanRoot;
            }

            Vector2 GetSeatPos(string playerId)
            {
                if (playerId == next.myPlayerId) return myHandPos;
                if (newSeatPositions.TryGetValue(playerId, out Vector2 np)) return np;
                if (oldSeatPositions.TryGetValue(playerId, out Vector2 op)) return op;
                return deckPos;
            }

            Vector2 CanonicalToFxLocal(Vector2 canonical, PlayerViewSnapshot snap)
            {
                Vector2 halfSize = _playAreaRect.rect.size * 0.5f;
                if (halfSize.x <= 1f || halfSize.y <= 1f)
                {
                    halfSize = new Vector2(460f, 380f);
                }

                int seatCount = GetEffectiveSeatCount(snap);
                Vector2 viewerNorm = SeatLayoutMath.TableToViewer(canonical, snap.mySeatIndex, seatCount);
                Vector2 localInPlay = new Vector2(
                    viewerNorm.x * (halfSize.x - (PlayCardSize.x * 0.45f)),
                    viewerNorm.y * (halfSize.y - (PlayCardSize.y * 0.45f)));

                Vector3 world = _playAreaRect.TransformPoint(localInPlay);
                return _fxLayerRect.InverseTransformPoint(world);
            }

            // Detect player hand count deltas & hand reorders (privacy-safe wiggle).
            var prevPlayers = new Dictionary<string, PlayerSummaryDto>();
            if (prev.players != null)
            {
                for (int i = 0; i < prev.players.Length; i++) prevPlayers[prev.players[i].playerId] = prev.players[i];
            }

            var handGainers = new List<string>();
            var handLosers = new List<string>();
            if (next.players != null)
            {
                for (int i = 0; i < next.players.Length; i++)
                {
                    PlayerSummaryDto np = next.players[i];
                    if (!prevPlayers.TryGetValue(np.playerId, out PlayerSummaryDto pp))
                    {
                        continue;
                    }

                    int delta = np.handCount - pp.handCount;
                    if (delta > 0) handGainers.Add(np.playerId);
                    else if (delta < 0) handLosers.Add(np.playerId);

                    if (np.playerId != next.myPlayerId && np.handMoveCount > pp.handMoveCount)
                    {
                        if (newSeatFans.TryGetValue(np.playerId, out RectTransform fan))
                        {
                            _juice.PlayPunchShake(fan, 0.16f, 10f, 0.28f);
                        }
                    }
                }
            }

            int deckDelta = next.deckCount - prev.deckCount;
            int prevDiscardCount = prev.discardPile != null ? prev.discardPile.Length : 0;
            int nextDiscardCount = next.discardPile != null ? next.discardPile.Length : 0;
            int discardDelta = nextDiscardCount - prevDiscardCount;
            bool isMyOwnAction = !string.IsNullOrEmpty(next.lastActorPlayerId) && next.lastActorPlayerId == next.myPlayerId;

            // 1. Shuffle / Gather & Shuffle feedback.
            if (next.shuffleSequence > prev.shuffleSequence)
            {
                _juice.PlayPunchShake(_deckRect, 0.18f, 12f, 0.36f);

                if (!isMyOwnAction && deckDelta >= 3 && prev.playArea != null && prev.playArea.Length > 0)
                {
                    int maxReturnFx = Mathf.Min(10, prev.playArea.Length);
                    for (int i = 0; i < maxReturnFx; i++)
                    {
                        Vector2 start = CanonicalToFxLocal(prev.playArea[i].canonicalPosition, prev);
                        _juice.SpawnFlyingCard(start, deckPos, PlayCardSize * 0.72f, null, false, 0.34f + (i * 0.02f), 50f);
                    }
                }

                return;
            }

            // Index play-area cards before & after.
            var prevPlayMap = new Dictionary<string, PublicCardDto>();
            if (prev.playArea != null)
            {
                for (int i = 0; i < prev.playArea.Length; i++) prevPlayMap[prev.playArea[i].publicInstanceId] = prev.playArea[i];
            }

            var nextPlayMap = new Dictionary<string, PublicCardDto>();
            if (next.playArea != null)
            {
                for (int i = 0; i < next.playArea.Length; i++) nextPlayMap[next.playArea[i].publicInstanceId] = next.playArea[i];
            }

            var removedPlayCards = new List<PublicCardDto>();
            foreach (var pair in prevPlayMap)
            {
                if (!nextPlayMap.ContainsKey(pair.Key))
                {
                    removedPlayCards.Add(pair.Value);
                }
            }

            var addedPlayCards = new List<PublicCardDto>();
            foreach (var pair in nextPlayMap)
            {
                if (!prevPlayMap.TryGetValue(pair.Key, out PublicCardDto oldCard))
                {
                    addedPlayCards.Add(pair.Value);
                    continue;
                }

                PublicCardDto newCard = pair.Value;
                if (!oldCard.isFaceUp && newCard.isFaceUp && _playCardRectsById.TryGetValue(newCard.publicInstanceId, out RectTransform flipRt))
                {
                    _juice.PlayFlipInPlace(flipRt, 0.25f);
                }
                else if (!isMyOwnAction && Vector2.Distance(oldCard.canonicalPosition, newCard.canonicalPosition) > 0.02f)
                {
                    Vector2 oldPos = CanonicalToFxLocal(oldCard.canonicalPosition, prev);
                    Vector2 newPos = CanonicalToFxLocal(newCard.canonicalPosition, next);
                    CardData face = newCard.isFaceUp && newCard.hasIdentity
                        ? new CardData(-1, (Suit)newCard.suit, (Rank)newCard.rank)
                        : null;
                    HideCardUntilLanded(newCard.publicInstanceId, out System.Action reveal);
                    _juice.SpawnFlyingCard(oldPos, newPos, PlayCardSize, face, face != null, 0.24f, 24f, false, null, reveal);
                }
            }

            // Sweep animation when clearing multiple play-area cards into Discard (shown for everyone).
            if (isMyOwnAction && removedPlayCards.Count > 1 && discardDelta > 0)
            {
                int maxSweepFx = Mathf.Min(8, removedPlayCards.Count);
                for (int i = 0; i < maxSweepFx; i++)
                {
                    PublicCardDto swept = removedPlayCards[i];
                    Vector2 start = CanonicalToFxLocal(swept.canonicalPosition, prev);
                    CardData face = swept.isFaceUp && swept.hasIdentity
                        ? new CardData(-1, (Suit)swept.suit, (Rank)swept.rank)
                        : null;
                    _juice.SpawnFlyingCard(start, discardPos, PlayCardSize * 0.85f, face, face != null, 0.28f + (i * 0.025f), 42f);
                }

                _juice.PlayPunchShake(_discardRect, 0.14f, 8f, 0.28f);
                return;
            }

            // Skip flying card-back animations for your own actions; keep them for other players.
            if (isMyOwnAction)
            {
                return;
            }

            // 2. Cards added to Play Area (from Deck, Discard, or another player's hand).
            for (int i = 0; i < addedPlayCards.Count; i++)
            {
                PublicCardDto card = addedPlayCards[i];
                Vector2 endPos = CanonicalToFxLocal(card.canonicalPosition, next);
                CardData face = card.isFaceUp && card.hasIdentity ? new CardData(-1, (Suit)card.suit, (Rank)card.rank) : null;

                if (deckDelta < 0)
                {
                    HideCardUntilLanded(card.publicInstanceId, out System.Action reveal);
                    _juice.SpawnFlyingCard(deckPos, endPos, PlayCardSize, null, false, 0.30f, 45f, face != null, face, reveal);
                    _juice.PlayPunchShake(_deckRect, 0.08f, 4f, 0.18f);
                }
                else if (discardDelta < 0)
                {
                    HideCardUntilLanded(card.publicInstanceId, out System.Action reveal);
                    _juice.SpawnFlyingCard(discardPos, endPos, PlayCardSize, face, face != null, 0.30f, 40f, false, null, reveal);
                }
                else if (handLosers.Count > 0)
                {
                    string loserId = handLosers[Mathf.Min(i, handLosers.Count - 1)];
                    if (loserId != next.myPlayerId)
                    {
                        Vector2 startPos = GetSeatPos(loserId);
                        HideCardUntilLanded(card.publicInstanceId, out System.Action reveal);
                        _juice.SpawnFlyingCard(startPos, endPos, PlayCardSize, null, false, 0.34f, 55f, face != null, face, reveal);
                        if (newSeatFans.TryGetValue(loserId, out RectTransform fan))
                        {
                            _juice.PlayPunchShake(fan, 0.10f, 6f, 0.20f);
                        }
                    }
                    else if (_playCardRectsById.TryGetValue(card.publicInstanceId, out RectTransform landed))
                    {
                        _juice.PlayPunchShake(landed, 0.12f, 3f, 0.18f);
                    }
                }
            }

            // 3. Cards entering a player's hand (Draw, Deal, Take from Play Area/Discard, Random Transfer).
            for (int i = 0; i < handGainers.Count; i++)
            {
                string gainerId = handGainers[i];
                Vector2 endPos = GetSeatPos(gainerId);

                if (deckDelta < 0)
                {
                    _juice.SpawnFlyingCard(deckPos, endPos, PlayCardSize * 0.78f, null, false, 0.32f, 48f);
                    _juice.PlayPunchShake(_deckRect, 0.08f, 4f, 0.18f);
                }
                else if (removedPlayCards.Count > 0)
                {
                    Vector2 startPos = CanonicalToFxLocal(removedPlayCards[0].canonicalPosition, prev);
                    _juice.SpawnFlyingCard(startPos, endPos, PlayCardSize * 0.80f, null, false, 0.32f, 40f);
                }
                else if (discardDelta < 0)
                {
                    _juice.SpawnFlyingCard(discardPos, endPos, PlayCardSize * 0.78f, null, false, 0.32f, 42f);
                }
                else if (handLosers.Count > 0)
                {
                    Vector2 startPos = GetSeatPos(handLosers[0]);
                    _juice.SpawnFlyingCard(startPos, endPos, PlayCardSize * 0.76f, null, false, 0.38f, 64f);
                }

                if (newSeatFans.TryGetValue(gainerId, out RectTransform fan))
                {
                    _juice.PlayPunchShake(fan, 0.14f, 7f, 0.22f);
                }
            }

            // 4. Cards moving to Discard (single card or Clear Play Area sweep) & Discard shuffle feedback.
            if (discardDelta > 0)
            {
                PublicCardDto topDisc = next.discardPile[next.discardPile.Length - 1];
                CardData discFace = new CardData(-1, (Suit)topDisc.suit, (Rank)topDisc.rank);

                if (removedPlayCards.Count > 1)
                {
                    int maxSweepFx = Mathf.Min(8, removedPlayCards.Count);
                    for (int i = 0; i < maxSweepFx; i++)
                    {
                        PublicCardDto swept = removedPlayCards[i];
                        Vector2 start = CanonicalToFxLocal(swept.canonicalPosition, prev);
                        CardData face = swept.isFaceUp && swept.hasIdentity
                            ? new CardData(-1, (Suit)swept.suit, (Rank)swept.rank)
                            : null;
                        _juice.SpawnFlyingCard(start, discardPos, PlayCardSize * 0.85f, face, face != null, 0.28f + (i * 0.025f), 42f);
                    }

                    _juice.PlayPunchShake(_discardRect, 0.14f, 8f, 0.28f);
                }
                else if (removedPlayCards.Count == 1)
                {
                    Vector2 start = CanonicalToFxLocal(removedPlayCards[0].canonicalPosition, prev);
                    _juice.SpawnFlyingCard(start, discardPos, PlayCardSize, discFace, true, 0.28f, 36f);
                }
                else if (handLosers.Count > 0 && handLosers[0] != next.myPlayerId)
                {
                    Vector2 start = GetSeatPos(handLosers[0]);
                    _juice.SpawnFlyingCard(start, discardPos, PlayCardSize, null, false, 0.34f, 48f, true, discFace);
                }
            }
            else if (discardDelta == 0 && prevDiscardCount >= 2 && nextDiscardCount >= 2)
            {
                PublicCardDto prevTop = prev.discardPile[prevDiscardCount - 1];
                PublicCardDto nextTop = next.discardPile[nextDiscardCount - 1];
                if (prevTop.publicInstanceId != nextTop.publicInstanceId)
                {
                    _juice.PlayPunchShake(_discardRect, 0.16f, 10f, 0.32f);
                }
            }

            // 5. Cards returning to Deck (single card return).
            if (deckDelta > 0 && handGainers.Count == 0)
            {
                if (removedPlayCards.Count > 0)
                {
                    Vector2 start = CanonicalToFxLocal(removedPlayCards[0].canonicalPosition, prev);
                    _juice.SpawnFlyingCard(start, deckPos, PlayCardSize * 0.80f, null, false, 0.30f, 38f);
                    _juice.PlayPunchShake(_deckRect, 0.10f, 5f, 0.20f);
                }
                else if (handLosers.Count > 0 && handLosers[0] != next.myPlayerId)
                {
                    Vector2 start = GetSeatPos(handLosers[0]);
                    _juice.SpawnFlyingCard(start, deckPos, PlayCardSize * 0.78f, null, false, 0.32f, 46f);
                    _juice.PlayPunchShake(_deckRect, 0.10f, 5f, 0.20f);
                }
            }
        }

        private void HideCardUntilLanded(string publicInstanceId, out Action onReveal)
        {
            if (!_playCardRectsById.TryGetValue(publicInstanceId, out RectTransform target) || target == null)
            {
                onReveal = null;
                return;
            }

            var group = target.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = target.gameObject.AddComponent<CanvasGroup>();
            }

            group.alpha = 0f;
            onReveal = () =>
            {
                if (group != null)
                {
                    group.alpha = 1f;
                }
            };
        }

        private void RefreshDiscardTopVisual(PlayerViewSnapshot snapshot)
        {
            Transform existing = _discardRect.Find("TopDiscardVisual");
            if (existing != null)
            {
                Destroy(existing.gameObject);
            }

            bool hasDiscard = snapshot.discardPile != null && snapshot.discardPile.Length > 0;
            if (_discardEmptyHint != null)
            {
                _discardEmptyHint.SetActive(!hasDiscard);
            }

            if (!hasDiscard)
            {
                return;
            }

            PublicCardDto top = snapshot.discardPile[snapshot.discardPile.Length - 1];
            var cardData = new CardData(-1, (Suit)top.suit, (Rank)top.rank);
            RectTransform visual = UiFactory.CreateCardView("TopDiscardVisual", _discardRect, cardData, true, PileSize);
            visual.SetAsFirstSibling();
            visual.anchoredPosition = Vector2.zero;
            visual.GetComponent<Image>().raycastTarget = false;
            _discardCountText.rectTransform.SetAsLastSibling();
        }

        private void RefreshDiscardViewerBanner(PlayerViewSnapshot snapshot)
        {
            var viewers = new List<string>();
            if (snapshot.players != null)
            {
                for (int i = 0; i < snapshot.players.Length; i++)
                {
                    if (snapshot.players[i].isBrowsingDiscard)
                    {
                        viewers.Add(snapshot.players[i].username);
                    }
                }
            }

            _discardViewerBanner.text = viewers.Count > 0
                ? $"Viewing discard: {string.Join(", ", viewers)}"
                : string.Empty;
        }

        private void RefreshOpponentSeats(PlayerViewSnapshot snapshot)
        {
            for (int i = _opponentsRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(_opponentsRoot.GetChild(i).gameObject);
            }

            _opponentViews.Clear();
            if (snapshot.players == null)
            {
                return;
            }

            var opponents = new List<PlayerSummaryDto>();
            for (int i = 0; i < snapshot.players.Length; i++)
            {
                if (snapshot.players[i].playerId != snapshot.myPlayerId)
                {
                    opponents.Add(snapshot.players[i]);
                }
            }

            int count = opponents.Count;
            if (count == 0)
            {
                Image waitPill = UiFactory.CreatePanel("WaitingPill", _opponentsRoot, new Color(1f, 1f, 1f, 0.24f), true);
                waitPill.raycastTarget = false;
                waitPill.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                waitPill.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                waitPill.rectTransform.sizeDelta = new Vector2(520f, 62f);
                Text waitTxt = UiFactory.CreateText("WaitingText", waitPill.transform, $"Waiting for players  •  {snapshot.roomId}", 27, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                UiFactory.Stretch(waitTxt.rectTransform, 12f, 0f, 12f, 0f);
                return;
            }

            int topRowCount = count <= 4 ? count : Mathf.CeilToInt(count * 0.5f);
            int bottomRowCount = count - topRowCount;
            bool compactRow = bottomRowCount > 0;

            for (int i = 0; i < count; i++)
            {
                PlayerSummaryDto opp = opponents[i];
                bool isTopRow = i < topRowCount;
                int rowIndex = isTopRow ? i : i - topRowCount;
                int rowCount = isTopRow ? topRowCount : bottomRowCount;

                // Keep badges compact and centered instead of stretching across the entire screen for 1-2 opponents.
                float gap = 0.022f;
                float maxSlotWidth = compactRow ? 0.30f : 0.38f;
                float availablePerSlot = (1f - (gap * Mathf.Max(0, rowCount - 1))) / rowCount;
                float slotWidth = Mathf.Min(maxSlotWidth, availablePerSlot);
                float totalRowWidth = (rowCount * slotWidth) + (gap * Mathf.Max(0, rowCount - 1));
                float rowStartX = 0.5f - (totalRowWidth * 0.5f);

                float xMin = rowStartX + (rowIndex * (slotWidth + gap));
                float xMax = xMin + slotWidth;
                float yMin = !compactRow ? 0.08f : (isTopRow ? 0.52f : 0.04f);
                float yMax = !compactRow ? 0.92f : (isTopRow ? 0.96f : 0.48f);

                Color seatBgColor = opp.isConnected ? AppTheme.CardSurface : new Color(0.88f, 0.91f, 0.95f, 0.94f);
                Color seatLipColor = opp.isConnected ? AppTheme.CardSurfaceShadow : AppTheme.GreyDark;

                Image seatBg = UiFactory.CreateElevatedCard($"Seat_{opp.username}", _opponentsRoot, seatBgColor, seatLipColor, 6f);
                RectTransform seatOuter = (RectTransform)seatBg.transform.parent;
                SetAnchors(seatOuter, xMin, yMin, xMax, yMax);
                var seatShadow = seatOuter.gameObject.AddComponent<Shadow>();
                seatShadow.effectColor = new Color(0.03f, 0.22f, 0.45f, 0.28f);
                seatShadow.effectDistance = new Vector2(0f, -4f);

                // Connection / discard-browsing status dot at top-left.
                RectTransform dotRt = UiFactory.CreateRect("StatusDot", seatBg.transform);
                dotRt.anchorMin = new Vector2(0f, 1f);
                dotRt.anchorMax = new Vector2(0f, 1f);
                dotRt.pivot = new Vector2(0f, 1f);
                float dotSize = compactRow ? 14f : 18f;
                dotRt.sizeDelta = new Vector2(dotSize, dotSize);
                dotRt.anchoredPosition = new Vector2(12f, -12f);
                var dotImg = dotRt.gameObject.AddComponent<Image>();
                dotImg.sprite = ProceduralCardSprites.CircleDot;
                dotImg.color = opp.isBrowsingDiscard
                    ? AppTheme.Coral
                    : (opp.isConnected ? AppTheme.Green : AppTheme.GreyDark);
                dotImg.raycastTarget = false;

                string title = opp.isHost ? $"{opp.username} ★" : opp.username;
                Text nameTxt = UiFactory.CreateText(
                    "Name",
                    seatBg.transform,
                    title,
                    compactRow ? 24 : 30,
                    opp.isConnected ? AppTheme.InkDark : AppTheme.InkMuted,
                    TextAnchor.MiddleCenter,
                    FontStyle.Bold);
                nameTxt.resizeTextForBestFit = true;
                nameTxt.resizeTextMinSize = compactRow ? 18 : 22;
                nameTxt.resizeTextMaxSize = compactRow ? 24 : 30;
                SetAnchors(nameTxt.rectTransform, 0.14f, 0.66f, 0.86f, 0.96f);

                // Larger mini fanned card backs (strictly hidden backs — never reveals card identities).
                RectTransform fanRoot = UiFactory.CreateRect("CardBackFan", seatBg.transform);
                SetAnchors(fanRoot, 0.08f, 0.10f, 0.92f, 0.68f);
                BuildOpponentCardBackFan(fanRoot, opp.handCount, compactRow);

                // Compact count pill anchored bottom-right.
                Color countColor = opp.isBrowsingDiscard
                    ? AppTheme.Coral
                    : (opp.isConnected ? AppTheme.BlueDark : AppTheme.GreyDark);
                Image countPill = UiFactory.CreatePanel("CountPill", seatBg.transform, countColor, true);
                countPill.raycastTarget = false;
                countPill.rectTransform.anchorMin = new Vector2(1f, 0f);
                countPill.rectTransform.anchorMax = new Vector2(1f, 0f);
                countPill.rectTransform.pivot = new Vector2(1f, 0f);
                countPill.rectTransform.sizeDelta = compactRow ? new Vector2(50f, 32f) : new Vector2(60f, 38f);
                countPill.rectTransform.anchoredPosition = new Vector2(-8f, 8f);
                Text countTxt = UiFactory.CreateText(
                    "Count",
                    countPill.transform,
                    opp.isConnected ? opp.handCount.ToString() : "—",
                    compactRow ? 22 : 26,
                    Color.white,
                    TextAnchor.MiddleCenter,
                    FontStyle.Bold);
                UiFactory.Stretch(countTxt.rectTransform);

                var btn = seatOuter.gameObject.AddComponent<Button>();
                btn.targetGraphic = seatBg;
                string targetId = opp.playerId;
                string targetName = opp.username;
                int handCount = opp.handCount;
                btn.onClick.AddListener(() => OpenOpponentSeatMenu(targetId, targetName, handCount));

                _opponentViews.Add(new OpponentSeatView
                {
                    PlayerId = opp.playerId,
                    Username = opp.username,
                    SeatIndex = opp.seatIndex,
                    Root = seatOuter,
                    FanRoot = fanRoot
                });
            }
        }

        private static void BuildOpponentCardBackFan(RectTransform fanRoot, int handCount, bool compactRow)
        {
            int visible = Mathf.Min(10, Mathf.Max(0, handCount));
            if (visible == 0)
            {
                return;
            }

            Vector2 miniSize = compactRow ? new Vector2(30f, 42f) : new Vector2(46f, 64f);
            float maxSpan = compactRow ? 110f : 170f;
            float step = visible > 1 ? Mathf.Min(miniSize.x * 0.56f, maxSpan / (visible - 1)) : 0f;
            float startX = -((visible - 1) * step) * 0.5f;

            for (int i = 0; i < visible; i++)
            {
                float t = visible > 1 ? (i / (float)(visible - 1)) * 2f - 1f : 0f;
                RectTransform mini = UiFactory.CreateCardView($"Back_{i}", fanRoot, null, false, miniSize);
                mini.anchorMin = new Vector2(0.5f, 0.5f);
                mini.anchorMax = new Vector2(0.5f, 0.5f);
                mini.anchoredPosition = new Vector2(startX + (i * step), -Mathf.Abs(t) * (compactRow ? 2.5f : 5f));
                mini.localRotation = Quaternion.Euler(0f, 0f, -t * 12f);
                mini.GetComponent<Image>().raycastTarget = false;
            }
        }

        private void RefreshPlayAreaCards(PlayerViewSnapshot snapshot)
        {
            for (int i = 0; i < _spawnedPlayCards.Count; i++)
            {
                if (_spawnedPlayCards[i] != null)
                {
                    Destroy(_spawnedPlayCards[i].gameObject);
                }
            }

            _spawnedPlayCards.Clear();
            _playCardRectsById.Clear();
            if (snapshot.playArea == null || snapshot.playArea.Length == 0)
            {
                return;
            }

            var ordered = new List<PublicCardDto>(snapshot.playArea);
            ordered.Sort((a, b) => a.zIndex.CompareTo(b.zIndex));

            Vector2 halfSize = _playAreaRect.rect.size * 0.5f;
            if (halfSize.x <= 1f || halfSize.y <= 1f)
            {
                halfSize = new Vector2(460f, 400f);
            }

            int seatCount = GetEffectiveSeatCount(snapshot);
            for (int i = 0; i < ordered.Count; i++)
            {
                PublicCardDto dto = ordered[i];
                bool showFace = dto.isFaceUp && dto.hasIdentity;
                CardData cardData = showFace ? new CardData(-1, (Suit)dto.suit, (Rank)dto.rank) : null;

                Vector2 viewerNorm = SeatLayoutMath.TableToViewer(dto.canonicalPosition, snapshot.mySeatIndex, seatCount);
                RectTransform rt = UiFactory.CreateCardView($"PlayCard_{dto.publicInstanceId}", _playAreaRect, cardData, showFace, PlayCardSize);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(
                    viewerNorm.x * (halfSize.x - (PlayCardSize.x * 0.45f)),
                    viewerNorm.y * (halfSize.y - (PlayCardSize.y * 0.45f)));

                var drag = rt.gameObject.AddComponent<CardDragWidget>();
                string id = dto.publicInstanceId;
                drag.Clicked += eventData =>
                {
                    if (!showFace)
                    {
                        SendAction(new ActionRequestMessage
                        {
                            action = RoomActionType.FlipPlayAreaCard,
                            publicInstanceId = id
                        });
                    }
                };
                drag.DragStarted += data => StartDrag(DragSource.PlayArea, id, showFace ? cardData : null, showFace, data.position, rt);
                drag.DragMoved += UpdateDragGhost;
                drag.DragHeld += OnDragHeld;
                drag.DragEnded += OnDragEnded;
                drag.HoldProgress += OnHoldProgress;

                _spawnedPlayCards.Add(rt);
                _playCardRectsById[id] = rt;
            }

            // Keep floating play-area banners above spawned play-area cards.
            _discardViewerBanner?.rectTransform.SetAsLastSibling();
            _toastText?.rectTransform.SetAsLastSibling();
        }

        private void RefreshHandCards(PlayerViewSnapshot snapshot)
        {
            for (int i = 0; i < _spawnedHandCards.Count; i++)
            {
                if (_spawnedHandCards[i] != null)
                {
                    Destroy(_spawnedHandCards[i].gameObject);
                }
            }

            _spawnedHandCards.Clear();
            _handCardTargetPos.Clear();
            _handCardTargetAngle.Clear();
            PrivateCardDto[] hand = snapshot.myHand;
            bool hasCards = hand != null && hand.Length > 0;
            if (_emptyHandCue != null)
            {
                _emptyHandCue.SetActive(!hasCards);
            }

            if (!hasCards)
            {
                return;
            }

            for (int i = 0; i < hand.Length; i++)
            {
                PrivateCardDto dto = hand[i];
                bool selected = dto.publicInstanceId == _selectedHandCardId;
                var cardData = new CardData(-1, (Suit)dto.suit, (Rank)dto.rank);

                ComputeHandCardSlot(i, hand.Length, selected, out Vector2 slotPos, out float slotAngle);
                RectTransform rt = UiFactory.CreateCardView($"HandCard_{dto.publicInstanceId}", _handContentRect, cardData, true, HandCardSize);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = slotPos;
                rt.localRotation = Quaternion.Euler(0f, 0f, slotAngle);

                var cardShadow = rt.gameObject.AddComponent<Shadow>();
                cardShadow.effectColor = new Color(0.02f, 0.14f, 0.30f, 0.40f);
                cardShadow.effectDistance = new Vector2(-4f, -6f);

                var drag = rt.gameObject.AddComponent<CardDragWidget>();
                string id = dto.publicInstanceId;

                drag.Clicked += eventData =>
                {
                    _selectedHandCardId = _selectedHandCardId == id ? null : id;
                    RefreshHandCards(_currentSnapshot);
                };
                // Owner sees their own card face locally while dragging; nothing is sent over the network until drop,
                // so other players never see the card identity unless it lands face-up.
                drag.DragStarted += data => StartDrag(DragSource.Hand, id, cardData, true, data.position, rt);
                drag.DragMoved += UpdateDragGhost;
                drag.DragHeld += OnDragHeld;
                drag.DragEnded += OnDragEnded;
                drag.HoldProgress += OnHoldProgress;

                _spawnedHandCards.Add(rt);
                _handCardTargetPos.Add(slotPos);
                _handCardTargetAngle.Add(slotAngle);
            }
        }

        private void ComputeHandCardSlot(int index, int count, bool selected, out Vector2 anchoredPos, out float angleZ)
        {
            float step = CalculateHandStep(count);
            float startX = -((count - 1) * step) * 0.5f;
            float x = startX + (index * step);

            float t = count > 1 ? ((index / (float)(count - 1)) * 2f) - 1f : 0f;
            float maxAngle = Mathf.Min(17f, Mathf.Max(0, count - 1) * 2.5f);
            angleZ = -t * maxAngle;

            float arcDrop = Mathf.Min(32f, Mathf.Max(0, count - 1) * 4.2f);
            float y = -12f - (t * t * arcDrop);

            if (selected)
            {
                y += 46f;
                angleZ *= 0.35f;
            }

            anchoredPos = new Vector2(x, y);
        }

        private float CalculateHandStep(int count)
        {
            if (count <= 1)
            {
                return 0f;
            }

            float areaWidth = _handContentRect.rect.width > 10f ? _handContentRect.rect.width : 960f;
            float maxStep = HandCardSize.x * 0.80f;
            float minStep = HandCardSize.x * 0.32f;
            return Mathf.Clamp((areaWidth - HandCardSize.x) / (count - 1), minStep, maxStep);
        }

        private void AnimateHandCardPositions()
        {
            int count = Mathf.Min(_spawnedHandCards.Count, Mathf.Min(_handCardTargetPos.Count, _handCardTargetAngle.Count));
            if (count == 0)
            {
                return;
            }

            float lerpT = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            for (int i = 0; i < count; i++)
            {
                RectTransform rt = _spawnedHandCards[i];
                if (rt == null)
                {
                    continue;
                }

                Vector2 pos = rt.anchoredPosition;
                Vector2 targetPos = _handCardTargetPos[i];
                if ((pos - targetPos).sqrMagnitude > 0.1f)
                {
                    rt.anchoredPosition = Vector2.Lerp(pos, targetPos, lerpT);
                }

                Quaternion targetRot = Quaternion.Euler(0f, 0f, _handCardTargetAngle[i]);
                if (Quaternion.Angle(rt.localRotation, targetRot) > 0.1f)
                {
                    rt.localRotation = Quaternion.Slerp(rt.localRotation, targetRot, lerpT);
                }
            }
        }

        private void UpdateLiveHandReorderPreview(Vector2 screenPos)
        {
            if (_dragSource != DragSource.Hand || _dragHandSourceIndex < 0 || _spawnedHandCards.Count <= 1)
            {
                return;
            }

            int totalCount = _spawnedHandCards.Count;
            if (!IsInside(_handAreaRect, screenPos))
            {
                // Close the fan neatly while dragging outside the hand toward the play area.
                int remainingCount = totalCount - 1;
                int slot = 0;
                for (int i = 0; i < totalCount; i++)
                {
                    if (i == _dragHandSourceIndex)
                    {
                        continue;
                    }

                    bool selected = _currentSnapshot != null && _currentSnapshot.myHand != null
                        && i < _currentSnapshot.myHand.Length
                        && _currentSnapshot.myHand[i].publicInstanceId == _selectedHandCardId;
                    ComputeHandCardSlot(slot, remainingCount, selected, out Vector2 pos, out float angle);
                    _handCardTargetPos[i] = pos;
                    _handCardTargetAngle[i] = angle;
                    slot++;
                }

                return;
            }

            int targetIndex = CalculateHandInsertIndex(screenPos);

            // Match PlayerState.ReorderCard: remove source index, insert at target index.
            int visualSlot = 0;
            for (int i = 0; i < totalCount; i++)
            {
                if (i == _dragHandSourceIndex)
                {
                    continue;
                }

                if (visualSlot == targetIndex)
                {
                    visualSlot++;
                }

                bool selected = _currentSnapshot != null && _currentSnapshot.myHand != null
                    && i < _currentSnapshot.myHand.Length
                    && _currentSnapshot.myHand[i].publicInstanceId == _selectedHandCardId;
                ComputeHandCardSlot(visualSlot, totalCount, selected, out Vector2 pos, out float angle);
                _handCardTargetPos[i] = pos;
                _handCardTargetAngle[i] = angle;
                visualSlot++;
            }
        }

        private void ResetHandCardTargets()
        {
            int count = Mathf.Min(_handCardTargetPos.Count, _handCardTargetAngle.Count);
            if (count == 0)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                bool selected = _currentSnapshot != null && _currentSnapshot.myHand != null
                    && i < _currentSnapshot.myHand.Length
                    && _currentSnapshot.myHand[i].publicInstanceId == _selectedHandCardId;
                ComputeHandCardSlot(i, count, selected, out Vector2 pos, out float angle);
                _handCardTargetPos[i] = pos;
                _handCardTargetAngle[i] = angle;
            }
        }

        private int FindHandIndexById(string publicInstanceId)
        {
            if (_currentSnapshot == null || _currentSnapshot.myHand == null || string.IsNullOrEmpty(publicInstanceId))
            {
                return -1;
            }

            for (int i = 0; i < _currentSnapshot.myHand.Length; i++)
            {
                if (_currentSnapshot.myHand[i].publicInstanceId == publicInstanceId)
                {
                    return i;
                }
            }

            return -1;
        }

        private void CheckIncomingRandomCardRequests(PlayerViewSnapshot snapshot)
        {
            if (snapshot.incomingRequests == null || snapshot.incomingRequests.Length == 0)
            {
                _activeIncomingRequestId = null;
                return;
            }

            PendingRequestDto req = snapshot.incomingRequests[0];
            if (_activeIncomingRequestId == req.requestId)
            {
                return;
            }

            _activeIncomingRequestId = req.requestId;
            OpenIncomingRequestModal(req);
        }

        private void StartDrag(DragSource source, string cardId, CardData visibleCard, bool showFaceUp, Vector2 screenPos, RectTransform sourceVisual)
        {
            CloseModal();
            RestoreHiddenSource();

            _dragSource = source;
            _dragCardId = cardId;
            _dragHandSourceIndex = source == DragSource.Hand ? FindHandIndexById(cardId) : -1;
            _dragOptionMenuActive = false;

            if (sourceVisual != null)
            {
                // Keep GameObject active so EventSystem continues firing OnDrag/OnEndDrag.
                var canvasGroup = sourceVisual.GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = sourceVisual.gameObject.AddComponent<CanvasGroup>();
                }

                canvasGroup.alpha = 0f;
                _hiddenSourceCanvasGroup = canvasGroup;
            }

            if (_dragGhost != null)
            {
                Destroy(_dragGhost.gameObject);
            }

            _dragGhost = UiFactory.CreateCardView("DragGhost", _dragLayerRect, visibleCard, showFaceUp, PlayCardSize);
            _dragGhost.GetComponent<Image>().raycastTarget = false;
            UpdateDragGhostPosition(screenPos);
        }

        private void UpdateDragGhost(PointerEventData data)
        {
            UpdateDragGhostPosition(data.position);
            UpdateLiveHandReorderPreview(data.position);
        }

        private void UpdateDragGhostPosition(Vector2 screenPos)
        {
            if (_dragGhost == null)
            {
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayerRect, screenPos, _canvas.worldCamera, out Vector2 localPos);
            _dragGhost.anchoredPosition = localPos;
        }

        private void OnHoldProgress(PointerEventData data, float progress, bool isDragHold)
        {
            if (_holdRingImage == null)
            {
                return;
            }

            if (progress <= 0.001f || data == null || _dragOptionMenuActive)
            {
                _holdRingImage.gameObject.SetActive(false);
                return;
            }

            if (isDragHold && !CanTriggerDragHoldAt(data.position))
            {
                _holdRingImage.gameObject.SetActive(false);
                return;
            }

            _holdRingImage.gameObject.SetActive(true);
            _holdRingImage.rectTransform.SetAsLastSibling();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayerRect, data.position, _canvas.worldCamera, out Vector2 localPos);
            _holdRingImage.rectTransform.anchoredPosition = localPos;
            _holdRingImage.fillAmount = progress;
            float scale = Mathf.Lerp(0.84f, 1.08f, progress);
            _holdRingImage.rectTransform.localScale = new Vector3(scale, scale, 1f);
        }

        private bool CanTriggerDragHoldAt(Vector2 screenPos)
        {
            if (_dragSource == DragSource.None)
            {
                return false;
            }

            if (IsInside(_deckRect, screenPos) && (_dragSource == DragSource.Hand || _dragSource == DragSource.PlayArea))
            {
                return true;
            }

            return IsInside(_playAreaRect, screenPos)
                && !IsInside(_deckRect, screenPos)
                && !IsInside(_discardRect, screenPos)
                && (_dragSource == DragSource.Hand || _dragSource == DragSource.Deck);
        }

        private void OnDragHeld(PointerEventData data)
        {
            if (_dragOptionMenuActive || _dragSource == DragSource.None)
            {
                return;
            }

            if (IsInside(_deckRect, data.position) && (_dragSource == DragSource.Hand || _dragSource == DragSource.PlayArea))
            {
                _dragOptionMenuActive = true;
                OpenDeckReturnModal(_dragSource, _dragCardId);
                ClearDragVisual();
                return;
            }

            if (IsInside(_playAreaRect, data.position) && !IsInside(_deckRect, data.position) && !IsInside(_discardRect, data.position))
            {
                if (_dragSource == DragSource.Hand || _dragSource == DragSource.Deck)
                {
                    _dragOptionMenuActive = true;
                    Vector2 canonicalPos = ScreenToCanonicalPlayArea(data.position);
                    OpenPlayFaceChoiceModal(_dragSource, _dragCardId, canonicalPos);
                    ClearDragVisual();
                }
            }
        }

        private void OnDragEnded(PointerEventData data)
        {
            if (_dragOptionMenuActive)
            {
                _dragOptionMenuActive = false;
                return;
            }

            DragSource source = _dragSource;
            string cardId = _dragCardId;
            ClearDragVisual();

            if (source == DragSource.None || _currentSnapshot == null)
            {
                return;
            }

            if (source == DragSource.Deck)
            {
                foreach (OpponentSeatView seat in _opponentViews)
                {
                    if (IsInside(seat.Root, data.position))
                    {
                        SendAction(new ActionRequestMessage
                        {
                            action = RoomActionType.Deal,
                            targetSeatIndex = seat.SeatIndex
                        });
                        return;
                    }
                }
            }

            if ((source == DragSource.Hand || source == DragSource.PlayArea) && IsInside(_deckRect, data.position))
            {
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.ReturnHandToDeck : RoomActionType.ReturnPlayAreaToDeck,
                    publicInstanceId = cardId,
                    boolValue = false
                });
                return;
            }

            if ((source == DragSource.Hand || source == DragSource.PlayArea) && IsInside(_discardRect, data.position))
            {
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.HandToDiscard : RoomActionType.PlayAreaToDiscard,
                    publicInstanceId = cardId
                });
                return;
            }

            if (IsInside(_handAreaRect, data.position))
            {
                if (source == DragSource.Hand)
                {
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.ReorderHand,
                        publicInstanceId = cardId,
                        targetIndex = CalculateHandInsertIndex(data.position)
                    });
                }
                else if (source == DragSource.Deck)
                {
                    SendAction(new ActionRequestMessage { action = RoomActionType.Draw });
                }
                else if (source == DragSource.PlayArea)
                {
                    SendAction(new ActionRequestMessage { action = RoomActionType.PlayAreaToHand, publicInstanceId = cardId });
                }
                else if (source == DragSource.Discard)
                {
                    SendAction(new ActionRequestMessage { action = RoomActionType.TakeTopDiscardToHand });
                }

                return;
            }

            if (IsInside(_playAreaRect, data.position))
            {
                Vector2 canonicalPos = ScreenToCanonicalPlayArea(data.position);

                if (source == DragSource.Hand)
                {
                    _selectedHandCardId = null;
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.HandToPlayArea,
                        publicInstanceId = cardId,
                        canonicalPosition = canonicalPos,
                        boolValue = true
                    });
                }
                else if (source == DragSource.Deck)
                {
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.DeckToPlayArea,
                        canonicalPosition = canonicalPos,
                        boolValue = false
                    });
                }
                else if (source == DragSource.PlayArea)
                {
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.MovePlayAreaCard,
                        publicInstanceId = cardId,
                        canonicalPosition = canonicalPos
                    });
                }
                else if (source == DragSource.Discard)
                {
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.TakeTopDiscardToPlayArea,
                        canonicalPosition = canonicalPos
                    });
                }
            }
        }

        private void ClearDragVisual()
        {
            _dragSource = DragSource.None;
            _dragCardId = null;
            _dragHandSourceIndex = -1;
            RestoreHiddenSource();
            ResetHandCardTargets();

            if (_dragGhost != null)
            {
                Destroy(_dragGhost.gameObject);
                _dragGhost = null;
            }

            if (_holdRingImage != null)
            {
                _holdRingImage.gameObject.SetActive(false);
            }
        }

        private void RestoreHiddenSource()
        {
            if (_hiddenSourceCanvasGroup != null)
            {
                _hiddenSourceCanvasGroup.alpha = 1f;
                _hiddenSourceCanvasGroup = null;
            }
        }

        private int CalculateHandInsertIndex(Vector2 screenPos)
        {
            int count = _currentSnapshot.myHand != null ? _currentSnapshot.myHand.Length : 0;
            if (count <= 1)
            {
                return 0;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_handContentRect, screenPos, _canvas.worldCamera, out Vector2 localPos);
            float step = CalculateHandStep(count);
            if (step <= 0.01f)
            {
                return 0;
            }

            float startX = -((count - 1) * step) * 0.5f;
            return Mathf.Clamp(Mathf.RoundToInt((localPos.x - startX) / step), 0, count - 1);
        }

        private Vector2 ScreenToCanonicalPlayArea(Vector2 screenPos)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_playAreaRect, screenPos, _canvas.worldCamera, out Vector2 localPos);
            Vector2 halfSize = _playAreaRect.rect.size * 0.5f;
            Vector2 viewerNorm = new Vector2(
                Mathf.Clamp(localPos.x / Mathf.Max(1f, halfSize.x - (PlayCardSize.x * 0.45f)), -0.95f, 0.95f),
                Mathf.Clamp(localPos.y / Mathf.Max(1f, halfSize.y - (PlayCardSize.y * 0.45f)), -0.95f, 0.95f));

            return SeatLayoutMath.ViewerToTable(viewerNorm, _currentSnapshot.mySeatIndex, GetEffectiveSeatCount(_currentSnapshot));
        }

        private static int GetEffectiveSeatCount(PlayerViewSnapshot snapshot)
        {
            int maxSeat = snapshot.mySeatIndex;
            if (snapshot.players != null)
            {
                for (int i = 0; i < snapshot.players.Length; i++)
                {
                    if (snapshot.players[i].seatIndex > maxSeat)
                    {
                        maxSeat = snapshot.players[i].seatIndex;
                    }
                }
            }

            return Mathf.Max(2, maxSeat + 1);
        }

        private bool IsInside(RectTransform target, Vector2 screenPos)
        {
            return target != null && RectTransformUtility.RectangleContainsScreenPoint(target, screenPos, _canvas.worldCamera);
        }

        private void OpenPlayFaceChoiceModal(DragSource source, string cardId, Vector2 canonicalPos)
        {
            RectTransform panel = CreateModalPanel("Play Card", 620f, 390f, null, AppTheme.Green);
            RectTransform body = CreateModalBody(panel);

            bool faceUpIsDefault = source == DragSource.Hand;

            Button faceUpBtn = CreateVisualChoiceTile(
                "FaceUpTile",
                body,
                0f,
                0.47f,
                AppTheme.Green,
                "Face Up",
                faceUpIsDefault ? "DEFAULT" : null,
                out RectTransform faceUpIconSlot);

            RectTransform faceCardPreview = UiFactory.CreateCardView(
                "FacePreview",
                faceUpIconSlot,
                new CardData(-1, Suit.Hearts, Rank.Ace),
                true,
                new Vector2(82f, 114f));
            faceCardPreview.anchorMin = new Vector2(0.5f, 0.5f);
            faceCardPreview.anchorMax = new Vector2(0.5f, 0.5f);
            faceCardPreview.anchoredPosition = Vector2.zero;
            faceCardPreview.localRotation = Quaternion.Euler(0f, 0f, -4f);
            faceCardPreview.GetComponent<Image>().raycastTarget = false;

            faceUpBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.HandToPlayArea : RoomActionType.DeckToPlayArea,
                    publicInstanceId = cardId,
                    canonicalPosition = canonicalPos,
                    boolValue = true
                });
            });

            Button faceDownBtn = CreateVisualChoiceTile(
                "FaceDownTile",
                body,
                0.53f,
                1f,
                AppTheme.Blue,
                "Face Down",
                !faceUpIsDefault ? "DEFAULT" : null,
                out RectTransform faceDownIconSlot);

            RectTransform backCardPreview = UiFactory.CreateCardView(
                "BackPreview",
                faceDownIconSlot,
                null,
                false,
                new Vector2(82f, 114f));
            backCardPreview.anchorMin = new Vector2(0.5f, 0.5f);
            backCardPreview.anchorMax = new Vector2(0.5f, 0.5f);
            backCardPreview.anchoredPosition = Vector2.zero;
            backCardPreview.localRotation = Quaternion.Euler(0f, 0f, 4f);
            backCardPreview.GetComponent<Image>().raycastTarget = false;

            faceDownBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.HandToPlayArea : RoomActionType.DeckToPlayArea,
                    publicInstanceId = cardId,
                    canonicalPosition = canonicalPos,
                    boolValue = false
                });
            });
        }

        private void OpenDeckReturnModal(DragSource source, string cardId)
        {
            RectTransform panel = CreateModalPanel("Return to Deck", 620f, 390f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            Button topBtn = CreateVisualChoiceTile(
                "TopTile",
                body,
                0f,
                0.47f,
                AppTheme.Green,
                "↑ Top",
                "DEFAULT",
                out RectTransform topIconSlot);
            BuildDeckReturnPreview(topIconSlot, false);
            topBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.ReturnHandToDeck : RoomActionType.ReturnPlayAreaToDeck,
                    publicInstanceId = cardId,
                    boolValue = false
                });
            });

            Button bottomBtn = CreateVisualChoiceTile(
                "BottomTile",
                body,
                0.53f,
                1f,
                AppTheme.Blue,
                "↓ Bottom",
                null,
                out RectTransform bottomIconSlot);
            BuildDeckReturnPreview(bottomIconSlot, true);
            bottomBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage
                {
                    action = source == DragSource.Hand ? RoomActionType.ReturnHandToDeck : RoomActionType.ReturnPlayAreaToDeck,
                    publicInstanceId = cardId,
                    boolValue = true
                });
            });
        }

        private static Button CreateVisualChoiceTile(
            string name,
            RectTransform parent,
            float xMin,
            float xMax,
            Color bgColor,
            string label,
            string badgeText,
            out RectTransform iconSlot)
        {
            Button btn = UiFactory.CreateButton(name, parent, string.Empty, bgColor, Color.white, 26);
            SetAnchors((RectTransform)btn.transform, xMin, 0.02f, xMax, 0.98f);

            Transform face = btn.transform.Find("Face");
            Transform oldLabel = face != null ? face.Find("Label") : null;
            if (oldLabel != null)
            {
                oldLabel.gameObject.SetActive(false);
            }

            Transform contentParent = face != null ? face : btn.transform;

            if (!string.IsNullOrEmpty(badgeText))
            {
                Image badge = UiFactory.CreatePanel("DefaultBadge", contentParent, AppTheme.Gold, true);
                badge.raycastTarget = false;
                badge.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                badge.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                badge.rectTransform.pivot = new Vector2(0.5f, 1f);
                badge.rectTransform.anchoredPosition = new Vector2(0f, -10f);
                badge.rectTransform.sizeDelta = new Vector2(132f, 32f);
                Text badgeTxt = UiFactory.CreateText("BadgeText", badge.transform, badgeText, 20, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
                UiFactory.Stretch(badgeTxt.rectTransform);
            }

            iconSlot = UiFactory.CreateRect("IconSlot", contentParent);
            SetAnchors(iconSlot, 0.08f, 0.28f, 0.92f, 0.86f);

            Text title = UiFactory.CreateText("TileLabel", contentParent, label, 32, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(title.rectTransform, 0.06f, 0.05f, 0.94f, 0.27f);
            var txtShadow = title.gameObject.AddComponent<Shadow>();
            txtShadow.effectColor = new Color(0f, 0f, 0f, 0.30f);
            txtShadow.effectDistance = new Vector2(0f, -2f);

            return btn;
        }

        private static void BuildDeckReturnPreview(RectTransform slot, bool toBottom)
        {
            Vector2 cardSize = new Vector2(72f, 100f);

            RectTransform deckBack = UiFactory.CreateCardView("StackBack", slot, null, false, cardSize);
            deckBack.anchorMin = new Vector2(0.5f, 0.5f);
            deckBack.anchorMax = new Vector2(0.5f, 0.5f);
            deckBack.anchoredPosition = new Vector2(-10f, -6f);
            deckBack.GetComponent<Image>().color = new Color(0.75f, 0.84f, 0.95f, 1f);
            deckBack.GetComponent<Image>().raycastTarget = false;

            RectTransform deckFront = UiFactory.CreateCardView("StackFront", slot, null, false, cardSize);
            deckFront.anchorMin = new Vector2(0.5f, 0.5f);
            deckFront.anchorMax = new Vector2(0.5f, 0.5f);
            deckFront.anchoredPosition = new Vector2(-16f, 0f);
            deckFront.GetComponent<Image>().raycastTarget = false;

            Text arrow = UiFactory.CreateText(
                "ReturnArrow",
                slot,
                toBottom ? "↓" : "↑",
                58,
                AppTheme.Gold,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            arrow.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.sizeDelta = new Vector2(64f, 80f);
            arrow.rectTransform.anchoredPosition = new Vector2(46f, toBottom ? -12f : 12f);
            UiFactory.AddCrispOutline(arrow, Color.black, 2.2f);
        }

        private void OpenDeckMenu()
        {
            RectTransform panel = CreateModalPanel("Deck Options", 560f, 310f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            Button shuffleBtn = UiFactory.CreateButton("ShuffleBtn", body, "Shuffle Deck", AppTheme.Green, Color.white, 30);
            SetAnchors((RectTransform)shuffleBtn.transform, 0f, 0.54f, 1f, 0.98f);
            shuffleBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage { action = RoomActionType.ShuffleDeck });
            });

            Button gatherBtn = UiFactory.CreateButton("GatherOptionBtn", body, "Gather & Shuffle All", AppTheme.Coral, Color.white, 30);
            SetAnchors((RectTransform)gatherBtn.transform, 0f, 0.02f, 1f, 0.46f);
            gatherBtn.onClick.AddListener(() =>
            {
                CloseModal();
                OpenGatherConfirmModal();
            });
        }

        private void OpenRoomInfoModal()
        {
            if (_currentSnapshot == null)
            {
                return;
            }

            bool isHostView = _activeGuestView == null;
            int playCount = _currentSnapshot.playArea != null ? _currentSnapshot.playArea.Length : 0;
            int discardCount = _currentSnapshot.discardPile != null ? _currentSnapshot.discardPile.Length : 0;
            int handsTotal = 0;
            int playerCount = _currentSnapshot.players != null ? _currentSnapshot.players.Length : 0;
            if (_currentSnapshot.players != null)
            {
                for (int i = 0; i < _currentSnapshot.players.Length; i++)
                {
                    handsTotal += _currentSnapshot.players[i].handCount;
                }
            }

            RectTransform panel = CreateModalPanel("Room Info", 650f, 520f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            // Row 1: Prominent Gold Room Code badge + inline Host "New Code" button.
            Image codePill = UiFactory.CreateElevatedCard("InfoCodePill", body, AppTheme.Gold, AppTheme.GoldDark, 6f);
            RectTransform codeOuter = (RectTransform)codePill.transform.parent;
            SetAnchors(codeOuter, isHostView ? 0f : 0.22f, 0.77f, isHostView ? 0.48f : 0.78f, 0.99f);
            Text codeTxt = UiFactory.CreateText("CodeValue", codePill.transform, _currentSnapshot.roomId, 38, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(codeTxt.rectTransform);

            if (isHostView)
            {
                Button regenBtn = UiFactory.CreateButton("InfoRegenCode", body, "New Code", AppTheme.Blue, Color.white, 30);
                SetAnchors((RectTransform)regenBtn.transform, 0.52f, 0.77f, 1f, 0.99f);
                regenBtn.onClick.AddListener(() =>
                {
                    CloseModal();
                    SendAction(new ActionRequestMessage
                    {
                        action = RoomActionType.ChangeRoomId,
                        roomId = RoomCodeGenerator.Generate(4)
                    });
                });
            }

            // Row 2: Deck rules pill.
            Image deckBorder = UiFactory.CreatePanel("DeckConfigBorder", body, AppTheme.InsetBorder, true);
            SetAnchors(deckBorder.rectTransform, 0f, 0.59f, 1f, 0.73f);
            Image deckBg = UiFactory.CreatePanel("DeckConfigBg", deckBorder.transform, AppTheme.InsetLight, true);
            UiFactory.Stretch(deckBg.rectTransform, 2f, 2f, 2f, 2f);
            Text deckRuleTxt = UiFactory.CreateText(
                "DeckRuleText",
                deckBg.transform,
                $"Deck:  {_currentSnapshot.deckConfig.ToBadgeLabel()}",
                27,
                AppTheme.InkDark,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            deckRuleTxt.resizeTextForBestFit = true;
            deckRuleTxt.resizeTextMinSize = 20;
            deckRuleTxt.resizeTextMaxSize = 27;
            UiFactory.Stretch(deckRuleTxt.rectTransform, 10f, 0f, 10f, 0f);

            // Row 3: Four scannable card-count stat chips.
            CreateInfoStatChip(body, "Deck", _currentSnapshot.deckCount, AppTheme.Blue, 0.00f, 0.235f);
            CreateInfoStatChip(body, "Table", playCount, AppTheme.Green, 0.255f, 0.490f);
            CreateInfoStatChip(body, "Discard", discardCount, AppTheme.Coral, 0.510f, 0.745f);
            CreateInfoStatChip(body, "Hands", handsTotal, AppTheme.GoldDark, 0.765f, 1.00f);

            // Row 4: Player chips with online/offline status dot and host star.
            Text playersHeader = UiFactory.CreateText("PlayersHeader", body, $"Players ({playerCount}/8)", 26, AppTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetAnchors(playersHeader.rectTransform, 0.01f, 0.24f, 0.99f, 0.33f);

            RectTransform playersArea = UiFactory.CreateRect("PlayersGrid", body);
            SetAnchors(playersArea, 0f, 0.00f, 1f, 0.24f);

            if (_currentSnapshot.players != null && playerCount > 0)
            {
                int cols = playerCount <= 4 ? Mathf.Max(2, playerCount) : 4;
                int rows = playerCount <= 4 ? 1 : 2;
                float gapX = 0.02f;
                float gapY = 0.08f;
                float cellW = (1f - (gapX * (cols - 1))) / cols;
                float cellH = (1f - (gapY * (rows - 1))) / rows;

                for (int i = 0; i < playerCount; i++)
                {
                    PlayerSummaryDto p = _currentSnapshot.players[i];
                    int r = i / cols;
                    int c = i % cols;

                    float xMin = c * (cellW + gapX);
                    float xMax = xMin + cellW;
                    float yMax = 1f - (r * (cellH + gapY));
                    float yMin = yMax - cellH;

                    Image chipBorder = UiFactory.CreatePanel($"PlayerChip_{i}", playersArea, AppTheme.InsetBorder, true);
                    SetAnchors(chipBorder.rectTransform, xMin, yMin, xMax, yMax);
                    Image chipBg = UiFactory.CreatePanel("Bg", chipBorder.transform, AppTheme.InsetLight, true);
                    UiFactory.Stretch(chipBg.rectTransform, 2f, 2f, 2f, 2f);

                    RectTransform dotRt = UiFactory.CreateRect("Dot", chipBg.transform);
                    dotRt.anchorMin = new Vector2(0f, 0.5f);
                    dotRt.anchorMax = new Vector2(0f, 0.5f);
                    dotRt.pivot = new Vector2(0f, 0.5f);
                    dotRt.sizeDelta = new Vector2(14f, 14f);
                    dotRt.anchoredPosition = new Vector2(10f, 0f);
                    var dotImg = dotRt.gameObject.AddComponent<Image>();
                    dotImg.sprite = ProceduralCardSprites.CircleDot;
                    dotImg.color = p.isConnected ? AppTheme.Green : AppTheme.GreyDark;
                    dotImg.raycastTarget = false;

                    string label = p.isHost ? $"{p.username} ★" : p.username;
                    Text pTxt = UiFactory.CreateText("Name", chipBg.transform, label, rows > 1 ? 22 : 26, p.isConnected ? AppTheme.InkDark : AppTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
                    pTxt.resizeTextForBestFit = true;
                    pTxt.resizeTextMinSize = 16;
                    pTxt.resizeTextMaxSize = rows > 1 ? 22 : 26;
                    UiFactory.Stretch(pTxt.rectTransform, 30f, 0f, 8f, 0f);
                }
            }
        }

        private static void CreateInfoStatChip(RectTransform parent, string label, int value, Color accentColor, float xMin, float xMax)
        {
            Image border = UiFactory.CreatePanel($"Stat_{label}", parent, accentColor, true);
            SetAnchors(border.rectTransform, xMin, 0.35f, xMax, 0.55f);

            Image inner = UiFactory.CreatePanel("Inner", border.transform, Color.white, true);
            UiFactory.Stretch(inner.rectTransform, 3f, 3f, 3f, 3f);

            Text numTxt = UiFactory.CreateText("Value", inner.transform, value.ToString(), 36, accentColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(numTxt.rectTransform, 0.04f, 0.38f, 0.96f, 0.96f);

            Text lblTxt = UiFactory.CreateText("Label", inner.transform, label, 22, AppTheme.InkMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(lblTxt.rectTransform, 0.04f, 0.04f, 0.96f, 0.40f);
        }

        private void OpenGatherConfirmModal()
        {
            RectTransform panel = CreateModalPanel("Gather & Shuffle?", 620f, 320f, null, AppTheme.Coral);
            RectTransform body = CreateModalBody(panel);

            Text desc = UiFactory.CreateText("GatherDesc", body, "Collect every card from all hands, table, and discard back into the deck?", 28, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(desc.rectTransform, 0.02f, 0.50f, 0.98f, 0.98f);

            Button cancelBtn = UiFactory.CreateButton("CancelGather", body, "Cancel", AppTheme.Grey, AppTheme.InkDark, 30);
            SetAnchors((RectTransform)cancelBtn.transform, 0f, 0.02f, 0.47f, 0.44f);
            cancelBtn.onClick.AddListener(CloseModal);

            Button yesBtn = UiFactory.CreateButton("ConfirmGather", body, "Reset Round", AppTheme.Red, Color.white, 30);
            SetAnchors((RectTransform)yesBtn.transform, 0.53f, 0.02f, 1f, 0.44f);
            yesBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                SendAction(new ActionRequestMessage { action = RoomActionType.GatherAndShuffle });
            });
        }

        private void OpenRoomMenuModal()
        {
            bool isHostView = _activeGuestView == null;
            string title = isHostView ? "End Room?" : "Leave Room?";
            string message = isHostView
                ? "This will disconnect all players and return everyone to the lobby."
                : "Your hand cards will be placed face-down on the table.";
            string cancelLabel = isHostView ? "Cancel" : "Stay";
            string confirmLabel = isHostView ? "End Room" : "Leave";

            RectTransform panel = CreateModalPanel(title, 620f, 320f, null, AppTheme.Red);
            RectTransform body = CreateModalBody(panel);

            Text desc = UiFactory.CreateText("LeaveDesc", body, message, 28, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
            SetAnchors(desc.rectTransform, 0.02f, 0.50f, 0.98f, 0.98f);

            Button cancelBtn = UiFactory.CreateButton("CancelLeave", body, cancelLabel, AppTheme.Grey, AppTheme.InkDark, 30);
            SetAnchors((RectTransform)cancelBtn.transform, 0f, 0.02f, 0.47f, 0.44f);
            cancelBtn.onClick.AddListener(CloseModal);

            Button confirmBtn = UiFactory.CreateButton("ConfirmLeave", body, confirmLabel, AppTheme.Red, Color.white, 30);
            SetAnchors((RectTransform)confirmBtn.transform, 0.53f, 0.02f, 1f, 0.44f);
            confirmBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage
                {
                    action = isHostView ? RoomActionType.EndRoom : RoomActionType.LeaveRoom
                });

                // On a remote guest device (no local host session), guarantee return to Lobby
                // after a short flush window even if the host is unreachable or drops first.
                if (!isHostView && _hostSession == null)
                {
                    _localLeaveFallbackTimer = 0.25f;
                }
            });
        }

        private void OpenOpponentSeatMenu(string targetPlayerId, string targetName, int handCount)
        {
            bool isHostView = _activeGuestView == null;
            string cardWord = handCount == 1 ? "card" : "cards";
            RectTransform panel = CreateModalPanel($"{targetName}  •  {handCount} {cardWord}", 620f, isHostView ? 330f : 270f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            bool canRequest = handCount > 0;
            Button requestBtn = UiFactory.CreateButton(
                "RequestCard",
                body,
                canRequest ? "Request Random Card" : "No Cards in Hand",
                canRequest ? AppTheme.Blue : AppTheme.Grey,
                canRequest ? Color.white : AppTheme.InkMuted,
                30);
            SetAnchors((RectTransform)requestBtn.transform, 0f, isHostView ? 0.54f : 0.14f, 1f, isHostView ? 0.98f : 0.86f);
            requestBtn.interactable = canRequest;
            requestBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage
                {
                    action = RoomActionType.RequestRandomCard,
                    targetPlayerId = targetPlayerId
                });
                ShowToast($"Asked {targetName} for a card...");
            });

            if (isHostView)
            {
                Button kickBtn = UiFactory.CreateButton("KickPlayer", body, "Remove Player", AppTheme.Red, Color.white, 30);
                SetAnchors((RectTransform)kickBtn.transform, 0f, 0.02f, 1f, 0.46f);
                kickBtn.onClick.AddListener(() =>
                {
                    CloseModal();
                    OpenKickConfirmModal(targetPlayerId, targetName);
                });
            }
        }

        private void OpenKickConfirmModal(string targetPlayerId, string targetName)
        {
            RectTransform panel = CreateModalPanel($"Remove {targetName}?", 620f, 320f, null, AppTheme.Red);
            RectTransform body = CreateModalBody(panel);

            Text desc = UiFactory.CreateText(
                "KickDesc",
                body,
                $"{targetName}'s hand cards will be placed face-down on the table.",
                28,
                AppTheme.InkDark,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            SetAnchors(desc.rectTransform, 0.02f, 0.50f, 0.98f, 0.98f);

            Button cancelBtn = UiFactory.CreateButton("CancelKick", body, "Cancel", AppTheme.Grey, AppTheme.InkDark, 30);
            SetAnchors((RectTransform)cancelBtn.transform, 0f, 0.02f, 0.47f, 0.44f);
            cancelBtn.onClick.AddListener(CloseModal);

            Button confirmBtn = UiFactory.CreateButton("ConfirmKick", body, "Remove", AppTheme.Red, Color.white, 30);
            SetAnchors((RectTransform)confirmBtn.transform, 0.53f, 0.02f, 1f, 0.44f);
            confirmBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage
                {
                    action = RoomActionType.KickPlayer,
                    targetPlayerId = targetPlayerId
                });
            });
        }

        private void OpenIncomingRequestModal(PendingRequestDto req)
        {
            RectTransform panel = CreateModalPanel("Card Request", 640f, 325f, null, AppTheme.GoldDark);
            RectTransform body = CreateModalBody(panel);

            Text desc = UiFactory.CreateText(
                "RequestDesc",
                body,
                $"{req.requesterUsername} is asking for 1 random card from your hand.",
                29,
                AppTheme.InkDark,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            SetAnchors(desc.rectTransform, 0.02f, 0.50f, 0.98f, 0.98f);

            Button noBtn = UiFactory.CreateButton("DeclineReq", body, "Decline", AppTheme.Grey, AppTheme.InkDark, 30);
            SetAnchors((RectTransform)noBtn.transform, 0f, 0.02f, 0.47f, 0.44f);
            noBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _activeIncomingRequestId = null;
                SendAction(new ActionRequestMessage
                {
                    action = RoomActionType.RespondRandomCardRequest,
                    requestId = req.requestId,
                    boolValue = false
                });
            });

            Button yesBtn = UiFactory.CreateButton("AcceptReq", body, "Give Card", AppTheme.Green, Color.white, 30);
            SetAnchors((RectTransform)yesBtn.transform, 0.53f, 0.02f, 1f, 0.44f);
            yesBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _activeIncomingRequestId = null;
                SendAction(new ActionRequestMessage
                {
                    action = RoomActionType.RespondRandomCardRequest,
                    requestId = req.requestId,
                    boolValue = true
                });
            });
        }

        private void OpenDiscardMenu()
        {
            if (_currentSnapshot == null)
            {
                return;
            }

            int discardCount = _currentSnapshot.discardPile != null ? _currentSnapshot.discardPile.Length : 0;
            int playCount = _currentSnapshot.playArea != null ? _currentSnapshot.playArea.Length : 0;

            RectTransform panel = CreateModalPanel("Discard Options", 600f, 415f, null, AppTheme.Coral);
            RectTransform body = CreateModalBody(panel);

            bool canBrowse = discardCount > 0;
            Button browseBtn = UiFactory.CreateButton(
                "BrowseDiscardBtn",
                body,
                canBrowse ? $"Browse Discard ({discardCount})" : "Discard Pile Empty",
                canBrowse ? AppTheme.Blue : AppTheme.Grey,
                canBrowse ? Color.white : AppTheme.InkMuted,
                29);
            SetAnchors((RectTransform)browseBtn.transform, 0f, 0.69f, 1f, 0.99f);
            browseBtn.interactable = canBrowse;
            browseBtn.onClick.AddListener(() =>
            {
                CloseModal();
                OpenDiscardBrowser();
            });

            bool canClear = playCount > 0;
            Button clearPlayBtn = UiFactory.CreateButton(
                "ClearPlayToDiscardBtn",
                body,
                canClear ? $"Clear Play Area → Discard ({playCount})" : "Play Area Empty",
                canClear ? AppTheme.Coral : AppTheme.Grey,
                canClear ? Color.white : AppTheme.InkMuted,
                28);
            SetAnchors((RectTransform)clearPlayBtn.transform, 0f, 0.35f, 1f, 0.65f);
            clearPlayBtn.interactable = canClear;
            clearPlayBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage { action = RoomActionType.ClearPlayAreaToDiscard });
            });

            bool canShuffle = discardCount >= 2;
            Button shuffleDiscardBtn = UiFactory.CreateButton(
                "ShuffleDiscardBtn",
                body,
                canShuffle ? "Shuffle Discard Pile" : "Shuffle Discard (Need 2+)",
                canShuffle ? AppTheme.Green : AppTheme.Grey,
                canShuffle ? Color.white : AppTheme.InkMuted,
                29);
            SetAnchors((RectTransform)shuffleDiscardBtn.transform, 0f, 0.01f, 1f, 0.31f);
            shuffleDiscardBtn.interactable = canShuffle;
            shuffleDiscardBtn.onClick.AddListener(() =>
            {
                CloseModal();
                SendAction(new ActionRequestMessage { action = RoomActionType.ShuffleDiscardPile });
                _juice?.PlayPunchShake(_discardRect, 0.16f, 10f, 0.32f);
            });
        }

        private void OpenActionLogHistoryModal()
        {
            if (_actionLog.Count == 0)
            {
                ShowToast("No plays yet.");
                return;
            }

            int total = _actionLog.Count;
            RectTransform panel = CreateModalPanel($"History  •  {total}", 680f, 760f, null, AppTheme.Blue);
            RectTransform body = CreateModalBody(panel);

            Image trayBorder = UiFactory.CreatePanel("HistoryTrayBorder", body, AppTheme.InsetBorder, true);
            UiFactory.Stretch(trayBorder.rectTransform);

            Image trayBg = UiFactory.CreatePanel("HistoryTrayBg", trayBorder.transform, AppTheme.InsetLight, true);
            UiFactory.Stretch(trayBg.rectTransform, 3f, 3f, 3f, 3f);

            RectTransform scrollGo = UiFactory.CreateRect("HistoryScroll", trayBg.transform);
            UiFactory.Stretch(scrollGo, 8f, 8f, 8f, 8f);

            var scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.decelerationRate = 0.12f;
            scrollGo.gameObject.AddComponent<RectMask2D>();
            var viewportRay = scrollGo.gameObject.AddComponent<Image>();
            viewportRay.color = new Color(0f, 0f, 0f, 0.001f);

            RectTransform content = UiFactory.CreateRect("HistoryContent", scrollGo);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            const float itemHeight = 62f;
            const float spacing = 10f;
            const float padTop = 8f;
            float totalHeight = (padTop * 2f) + (total * itemHeight) + (Mathf.Max(0, total - 1) * spacing);
            content.sizeDelta = new Vector2(0f, totalHeight);
            scroll.content = content;
            scroll.viewport = scrollGo;
            scroll.verticalNormalizedPosition = 1f;

            for (int row = 0; row < total; row++)
            {
                int logIndex = (total - 1) - row;
                bool isNewest = row == 0;
                float yTop = -(padTop + (row * (itemHeight + spacing)));

                Image itemBorder = UiFactory.CreatePanel($"HistoryRow_{row}", content, isNewest ? AppTheme.Blue : AppTheme.InsetBorder, true);
                itemBorder.raycastTarget = false;
                itemBorder.rectTransform.anchorMin = new Vector2(0f, 1f);
                itemBorder.rectTransform.anchorMax = new Vector2(1f, 1f);
                itemBorder.rectTransform.pivot = new Vector2(0.5f, 1f);
                itemBorder.rectTransform.anchoredPosition = new Vector2(0f, yTop);
                itemBorder.rectTransform.sizeDelta = new Vector2(-8f, itemHeight);

                Image itemBg = UiFactory.CreatePanel("Bg", itemBorder.transform, isNewest ? Color.white : new Color(0.96f, 0.985f, 1f, 1f), true);
                UiFactory.Stretch(itemBg.rectTransform, 2f, 2f, 2f, 2f);
                itemBg.raycastTarget = false;

                Text numTxt = UiFactory.CreateText("Num", itemBg.transform, $"#{logIndex + 1}", 22, AppTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
                numTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
                numTxt.rectTransform.anchorMax = new Vector2(0f, 1f);
                numTxt.rectTransform.pivot = new Vector2(0f, 0.5f);
                numTxt.rectTransform.anchoredPosition = new Vector2(16f, 0f);
                numTxt.rectTransform.sizeDelta = new Vector2(76f, 0f);

                string baseColor = isNewest ? "#0F2744" : "#304B69";
                string styled = FormatActionLogSymbols(_actionLog[logIndex], isNewest);
                Text entryTxt = UiFactory.CreateText("Entry", itemBg.transform, $"<color={baseColor}>{styled}</color>", 28, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
                entryTxt.supportRichText = true;
                entryTxt.resizeTextForBestFit = true;
                entryTxt.resizeTextMinSize = 20;
                entryTxt.resizeTextMaxSize = 28;
                UiFactory.Stretch(entryTxt.rectTransform, 90f, 2f, 24f, 2f);
            }
        }

        private void OpenDiscardBrowser()
        {
            if (_currentSnapshot == null || _currentSnapshot.discardPile == null || _currentSnapshot.discardPile.Length == 0)
            {
                ShowToast("Discard pile is empty.");
                return;
            }

            int count = _currentSnapshot.discardPile.Length;
            SendAction(new ActionRequestMessage { action = RoomActionType.SetDiscardBrowsing, boolValue = true });

            RectTransform panel = CreateModalPanel($"Discard Pile  •  {count}", 880f, 455f, () =>
            {
                SendAction(new ActionRequestMessage { action = RoomActionType.SetDiscardBrowsing, boolValue = false });
            }, AppTheme.Coral);
            RectTransform body = CreateModalBody(panel);

            Image trayBorder = UiFactory.CreatePanel("DiscardTrayBorder", body, AppTheme.InsetBorder, true);
            SetAnchors(trayBorder.rectTransform, 0f, 0.14f, 1f, 0.99f);

            Image trayBg = UiFactory.CreatePanel("DiscardTrayBg", trayBorder.transform, AppTheme.InsetLight, true);
            UiFactory.Stretch(trayBg.rectTransform, 3f, 3f, 3f, 3f);

            RectTransform scrollGo = UiFactory.CreateRect("Scroll", trayBg.transform);
            UiFactory.Stretch(scrollGo, 6f, 6f, 6f, 6f);

            var scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.decelerationRate = 0.12f;
            scrollGo.gameObject.AddComponent<RectMask2D>();
            var viewportRay = scrollGo.gameObject.AddComponent<Image>();
            viewportRay.color = new Color(0f, 0f, 0f, 0.001f);

            RectTransform content = UiFactory.CreateRect("Content", scrollGo);
            content.anchorMin = new Vector2(0f, 0f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 0.5f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            float spacing = 20f;
            float itemWidth = 152f;
            float itemHeight = 212f;
            content.sizeDelta = new Vector2((count * (itemWidth + spacing)) + spacing, 0f);
            scroll.content = content;
            scroll.viewport = scrollGo;

            for (int i = count - 1; i >= 0; i--)
            {
                PublicCardDto dto = _currentSnapshot.discardPile[i];
                int slot = (count - 1) - i;
                var cardData = new CardData(-1, (Suit)dto.suit, (Rank)dto.rank);
                RectTransform cardRt = UiFactory.CreateCardView($"DiscardItem_{dto.publicInstanceId}", content, cardData, true, new Vector2(itemWidth, itemHeight));
                cardRt.anchorMin = new Vector2(0f, 0.5f);
                cardRt.anchorMax = new Vector2(0f, 0.5f);
                cardRt.pivot = new Vector2(0f, 0.5f);
                cardRt.anchoredPosition = new Vector2(spacing + (slot * (itemWidth + spacing)), -6f);

                var cardShadow = cardRt.gameObject.AddComponent<Shadow>();
                cardShadow.effectColor = new Color(0.05f, 0.16f, 0.30f, 0.25f);
                cardShadow.effectDistance = new Vector2(0f, -5f);

                if (slot == 0)
                {
                    Image topBadge = UiFactory.CreatePanel("TopBadge", cardRt, AppTheme.Gold, true);
                    topBadge.raycastTarget = false;
                    topBadge.rectTransform.anchorMin = new Vector2(0.5f, 1f);
                    topBadge.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                    topBadge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    topBadge.rectTransform.sizeDelta = new Vector2(88f, 32f);
                    topBadge.rectTransform.anchoredPosition = new Vector2(0f, 4f);
                    Text topTxt = UiFactory.CreateText("TopTxt", topBadge.transform, "TOP", 21, AppTheme.InkDark, TextAnchor.MiddleCenter, FontStyle.Bold);
                    UiFactory.Stretch(topTxt.rectTransform);
                }

                var btn = cardRt.gameObject.AddComponent<Button>();
                string id = dto.publicInstanceId;
                btn.onClick.AddListener(() =>
                {
                    CloseModal();
                    SendAction(new ActionRequestMessage { action = RoomActionType.TakeDiscardCardToHand, publicInstanceId = id });
                    SendAction(new ActionRequestMessage { action = RoomActionType.SetDiscardBrowsing, boolValue = false });
                });
            }

            Text footer = UiFactory.CreateText(
                "DiscardFooter",
                body,
                "Tap a card to take  •  Visible to table",
                26,
                AppTheme.InkMuted,
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            SetAnchors(footer.rectTransform, 0f, 0f, 1f, 0.12f);
        }

        private void OpenLoopbackTakeoverTester()
        {
            if (_hostSession == null)
            {
                return;
            }

            RectTransform panel = CreateModalPanel("Test Seat Takeover", 580f, 320f, null, AppTheme.Coral);
            RectTransform body = CreateModalBody(panel);
            InputField nameField = UiFactory.CreateInputField("TakeoverName", body, "Username to take over...", string.Empty, 16, 28);
            SetAnchors((RectTransform)nameField.transform, 0f, 0.54f, 1f, 0.96f);

            Button goBtn = UiFactory.CreateButton("ConfirmTakeover", body, "Confirm Takeover (New Device)", AppTheme.Coral, Color.white, 25);
            SetAnchors((RectTransform)goBtn.transform, 0f, 0.02f, 1f, 0.46f);
            goBtn.onClick.AddListener(() =>
            {
                string targetName = nameField.text;
                CloseModal();
                CreateLoopbackClientAndJoin(targetName, _hostSession.Table.RoomId, true);
            });
        }

        private RectTransform CreateModalPanel(
            string title,
            float width,
            float height,
            Action onClose = null,
            Color? headerColor = null)
        {
            CloseModal();

            Color resolvedHeader = headerColor ?? AppTheme.Blue;
            Color lipColor = Color.Lerp(resolvedHeader, Color.black, 0.28f);
            float resolvedWidth = Mathf.Max(width, 540f);
            float resolvedHeight = Mathf.Max(height, 260f);

            Image dim = UiFactory.CreatePanel("ModalBackdrop", _overlayLayerRect, new Color(0.03f, 0.12f, 0.24f, 0.62f), false);
            UiFactory.Stretch(dim.rectTransform);
            var backdropBtn = dim.gameObject.AddComponent<Button>();
            backdropBtn.onClick.AddListener(() =>
            {
                CloseModal();
                onClose?.Invoke();
            });

            Image panel = UiFactory.CreateElevatedCard("ModalPanel", dim.transform, AppTheme.DarkModalSurface, lipColor, 12f);
            RectTransform outer = (RectTransform)panel.transform.parent;
            outer.anchorMin = new Vector2(0.5f, 0.5f);
            outer.anchorMax = new Vector2(0.5f, 0.5f);
            outer.sizeDelta = new Vector2(resolvedWidth, resolvedHeight);
            outer.localScale = new Vector3(0.86f, 0.86f, 1f);
            var panelShadow = outer.gameObject.AddComponent<Shadow>();
            panelShadow.effectColor = new Color(0.02f, 0.08f, 0.18f, 0.45f);
            panelShadow.effectDistance = new Vector2(0f, -10f);

            // Fixed-height header band (78px) so tall and short modals have identical visual proportions.
            Image headerBand = UiFactory.CreatePanel("ModalHeader", panel.transform, resolvedHeader, true);
            headerBand.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerBand.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerBand.rectTransform.pivot = new Vector2(0.5f, 1f);
            headerBand.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            headerBand.rectTransform.sizeDelta = new Vector2(-28f, 78f);

            Text titleText = UiFactory.CreateText("Title", headerBand.transform, title, 33, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 24;
            titleText.resizeTextMaxSize = 33;
            UiFactory.Stretch(titleText.rectTransform, 64f, 0f, 64f, 0f);

            // Explicit top-right close button inside the header band.
            Image closeBg = UiFactory.CreatePanel("CloseBtn", headerBand.transform, new Color(1f, 1f, 1f, 0.24f), true);
            closeBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            closeBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            closeBg.rectTransform.pivot = new Vector2(1f, 0.5f);
            closeBg.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
            closeBg.rectTransform.sizeDelta = new Vector2(54f, 54f);
            var closeBtn = closeBg.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = closeBg;
            closeBtn.onClick.AddListener(() =>
            {
                CloseModal();
                onClose?.Invoke();
            });
            Text closeX = UiFactory.CreateText("X", closeBg.transform, "×", 36, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(closeX.rectTransform, 0f, 2f, 0f, 0f);

            _activeModal = dim.gameObject;
            _activeModalPanel = outer;
            _modalPopElapsed = 0f;
            return panel.rectTransform;
        }

        private static RectTransform CreateModalBody(RectTransform panel)
        {
            RectTransform body = UiFactory.CreateRect("ModalBody", panel);
            UiFactory.Stretch(body, 26f, 22f, 26f, 104f);
            return body;
        }

        private static string SanitizeRoomCodeInput(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToUpperInvariant(ch));
                }
            }

            return sb.ToString();
        }

        private static void BuildLobbyDecorativeCardFan(Transform parent)
        {
            RectTransform decorRoot = UiFactory.CreateRect("LobbyDecorCards", parent);
            decorRoot.anchorMin = new Vector2(0.5f, 0f);
            decorRoot.anchorMax = new Vector2(0.5f, 0f);
            decorRoot.pivot = new Vector2(0.5f, 0f);
            decorRoot.anchoredPosition = new Vector2(0f, -42f);
            decorRoot.sizeDelta = new Vector2(720f, 180f);

            Suit[] suits = { Suit.Spades, Suit.Hearts, Suit.Clubs, Suit.Diamonds, Suit.Spades };
            Rank[] ranks = { Rank.Ace, Rank.King, Rank.Queen, Rank.Jack, Rank.Seven };
            float[] xs = { -220f, -110f, 0f, 110f, 220f };
            float[] ys = { -22f, -6f, 4f, -6f, -22f };
            float[] angles = { 18f, 9f, 0f, -9f, -18f };

            for (int i = 0; i < 5; i++)
            {
                RectTransform card = UiFactory.CreateCardView(
                    $"DecorCard_{i}",
                    decorRoot,
                    new CardData(-1, suits[i], ranks[i]),
                    true,
                    new Vector2(120f, 168f));
                card.anchorMin = new Vector2(0.5f, 0.5f);
                card.anchorMax = new Vector2(0.5f, 0.5f);
                card.anchoredPosition = new Vector2(xs[i], ys[i]);
                card.localRotation = Quaternion.Euler(0f, 0f, angles[i]);
                var group = card.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0.22f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }
        }

        private void AnimateLobbyAtmosphere()
        {
            if (_lobbyLogoRect == null || _lobbyRoot == null || !_lobbyRoot.activeSelf)
            {
                return;
            }

            float t = Time.unscaledTime;
            _lobbyLogoRect.anchoredPosition = new Vector2(0f, Mathf.Sin(t * 2.1f) * 6f);
            _lobbyLogoRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.4f) * 1.15f);
        }

        private void AnimateLobbyKeyboardLift()
        {
            if (_lobbyContentRect == null || _lobbyRoot == null || !_lobbyRoot.activeSelf)
            {
                return;
            }

            bool liftForCode = _joinCodeInput != null && _joinCodeInput.isFocused;
            float targetY = 0f;
            if (liftForCode)
            {
                float keyboardFrac = TouchScreenKeyboard.visible && Screen.height > 0 && TouchScreenKeyboard.area.height > 0f
                    ? Mathf.Clamp(TouchScreenKeyboard.area.height / Screen.height, 0.28f, 0.48f)
                    : 0.34f;
                float canvasHeight = _lobbyContentRect.rect.height > 100f ? _lobbyContentRect.rect.height : 1920f;
                targetY = canvasHeight * (keyboardFrac * 0.78f);
            }

            Vector2 pos = _lobbyContentRect.anchoredPosition;
            if (Mathf.Abs(pos.y - targetY) > 0.5f)
            {
                float lerpT = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
                pos.y = Mathf.Lerp(pos.y, targetY, lerpT);
                _lobbyContentRect.anchoredPosition = pos;
            }
        }

        private void AnimateModalPopIn()
        {
            if (_activeModalPanel == null)
            {
                return;
            }

            const float duration = 0.16f;
            if (_modalPopElapsed >= duration)
            {
                return;
            }

            _modalPopElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_modalPopElapsed / duration);
            // Smooth OutBack pop-in from 0.86 -> 1.00.
            float inv = t - 1f;
            float overshoot = 1f + (2.1f * inv * inv * inv) + (1.1f * inv * inv);
            float s = Mathf.LerpUnclamped(0.86f, 1f, overshoot);
            _activeModalPanel.localScale = new Vector3(s, s, 1f);
        }

        private void CloseModal()
        {
            if (_activeModal != null)
            {
                Destroy(_activeModal);
                _activeModal = null;
                _activeModalPanel = null;
            }
        }

        private void ShowLobby()
        {
            CloseModal();
            ClearDragVisual();
            _lobbyRoot.SetActive(true);
            _tableRoot.SetActive(false);
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
        }

        private void SetJoiningState(bool searching, string roomCode = null)
        {
            _isJoiningRoom = searching;
            _joiningRoomCode = searching ? (roomCode ?? string.Empty) : string.Empty;
            _joinSearchTimer = 0f;

            if (_joinRoomBtn != null)
            {
                UiFactory.SetButtonPalette(
                    _joinRoomBtn,
                    searching ? AppTheme.Coral : AppTheme.Blue,
                    Color.white,
                    searching ? "CANCEL" : "JOIN");
            }

            if (_joinCodeInput != null)
            {
                _joinCodeInput.interactable = !searching;
            }
        }

        private void UpdateJoinSearchingFeedback()
        {
            if (!_isJoiningRoom || _lobbyRoot == null || !_lobbyRoot.activeSelf || _lobbyErrorText == null)
            {
                return;
            }

            _joinSearchTimer += Time.unscaledDeltaTime;
            int dots = (Mathf.FloorToInt(_joinSearchTimer / 0.45f) % 3) + 1;
            string current = _lobbyErrorText.text ?? string.Empty;
            if (string.IsNullOrEmpty(current) || current.StartsWith("Searching for room "))
            {
                _lobbyErrorText.text = $"Searching for room {_joiningRoomCode}{new string('.', dots)}";
            }
        }

        private void ShowTable()
        {
            SetJoiningState(false);
            CloseModal();
            _lobbyRoot.SetActive(false);
            _tableRoot.SetActive(true);
            if (_overlayLayerRect != null)
            {
                _overlayLayerRect.SetParent(_tableRoot.transform, false);
                _overlayLayerRect.SetAsLastSibling();
                UiFactory.Stretch(_overlayLayerRect);
            }
        }

        private void TeardownSessions()
        {
            for (int i = 0; i < _guestSessions.Count; i++)
            {
                _guestSessions[i].Dispose();
            }

            _guestSessions.Clear();
            _activeGuestView = null;

            if (_hostSession != null)
            {
                _hostSession.Dispose();
                _hostSession = null;
            }

            _loopbackHub = null;
            _localLeaveFallbackTimer = 0f;
            SetJoiningState(false);
            _currentSnapshot = null;
            _selectedHandCardId = null;
            _activeIncomingRequestId = null;
            _nextGuestNumber = 1;
            _skipNextSnapshotAnimation = false;
            _lastLoggedStateVersion = 0;
            _lastNoticeShown = null;
            _actionLog.Clear();
            RefreshActionLogUi();
            _juice?.ClearAll();
        }

        private static string FindPlayerName(PlayerViewSnapshot snapshot, string playerId)
        {
            if (snapshot.players != null)
            {
                for (int i = 0; i < snapshot.players.Length; i++)
                {
                    if (snapshot.players[i].playerId == playerId)
                    {
                        return snapshot.players[i].username;
                    }
                }
            }

            return "Player";
        }

        private void ShowToast(string message)
        {
            if (_toastText != null)
            {
                _toastText.text = message;
                _toastTimer = 2.8f;
            }
        }

        private static void SetAnchors(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
        {
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
