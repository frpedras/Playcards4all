using System;
using System.Collections.Generic;
using Playcards4all.Cards;
using Playcards4all.Players;
using Playcards4all.Table;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Playcards4all.UI
{
    public sealed class TablePrototypeController : MonoBehaviour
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
            public int SeatIndex;
            public RectTransform Root;
            public Image Background;
            public Text NameText;
            public Text StatusText;
        }

        private const string LocalRoomId = "LOCAL";
        private static readonly Vector2 PlayCardSize = new Vector2(124f, 172f);
        private static readonly Vector2 HandCardSize = new Vector2(146f, 202f);
        private static readonly Vector2 PileSize = new Vector2(124f, 172f);

        private RoomTableState _table;
        private PlayerState _localPlayer;
        private string _selectedHandCardId;

        private Canvas _canvas;
        private RectTransform _canvasRect;
        private RectTransform _playAreaRect;
        private RectTransform _deckRect;
        private RectTransform _discardRect;
        private RectTransform _handAreaRect;
        private RectTransform _handContentRect;
        private RectTransform _dragLayerRect;
        private RectTransform _overlayLayerRect;

        private Text _deckCountText;
        private Text _deckBadgeText;
        private Text _discardCountText;
        private Text _discardViewerBanner;
        private Text _toastText;
        private float _toastTimer;

        private readonly List<OpponentSeatView> _opponentViews = new List<OpponentSeatView>();
        private readonly List<RectTransform> _spawnedPlayCards = new List<RectTransform>();
        private readonly List<RectTransform> _spawnedHandCards = new List<RectTransform>();

        private DragSource _dragSource = DragSource.None;
        private string _dragCardId;
        private RectTransform _dragGhost;
        private bool _dragOptionMenuActive;
        private Vector2 _pendingCanonicalPos;
        private GameObject _activeModal;

        // Replaced by CardTableAppController as the default runtime entry point.
        // Kept intact for standalone prototype reference.
        private static void EnsurePrototypeExists()
        {
            if (FindAnyObjectByType<TablePrototypeController>() != null)
            {
                return;
            }

            var host = new GameObject("TablePrototype");
            host.AddComponent<TablePrototypeController>();
        }

        private void Awake()
        {
            EnsureEventSystem();
            InitializeTableState();
            BuildUi();
            RefreshTableUi();
            ShowToast("Prototype ready (40-card default). Tap Deck to draw.");
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toastText != null)
                {
                    _toastText.text = string.Empty;
                }
            }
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

        private void InitializeTableState()
        {
            _table = new RoomTableState(LocalRoomId, DeckConfig.Default);
            _table.AddPlayer("You", true, out _localPlayer, out _);
            _table.AddPlayer("Mariana", false, out PlayerState mariana, out _);
            _table.AddPlayer("Bruno", false, out PlayerState bruno, out _);
            _table.AddPlayer("Carlos", false, out PlayerState carlos, out _);

            // Deal a small starting hand so drag, inspect, reorder, and random-request can be tested right away.
            for (int i = 0; i < 4; i++)
            {
                _table.TryDrawCard(_localPlayer.PlayerId, out _);
                _table.TryDrawCard(mariana.PlayerId, out _);
                _table.TryDrawCard(bruno.PlayerId, out _);
                _table.TryDrawCard(carlos.PlayerId, out _);
            }
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("CardTableCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvasRect = (RectTransform)canvasGo.transform;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            // Table background (fills full screen including notch/home indicator).
            Image bg = UiFactory.CreatePanel("Background", canvasGo.transform, new Color(0.08f, 0.30f, 0.21f, 1f), false);
            UiFactory.Stretch(bg.rectTransform);
            bg.raycastTarget = false;

            // Safe-area container for interactive UI.
            RectTransform safeRoot = UiFactory.CreateRect("SafeArea", canvasGo.transform);
            UiFactory.Stretch(safeRoot);
            safeRoot.gameObject.AddComponent<SafeAreaFitter>();

            BuildTopBar(safeRoot);
            BuildPlayArea(safeRoot);
            BuildHandArea(safeRoot);
            BuildOpponentSeats(safeRoot);

            _dragLayerRect = UiFactory.CreateRect("DragLayer", safeRoot);
            UiFactory.Stretch(_dragLayerRect);

            _overlayLayerRect = UiFactory.CreateRect("OverlayLayer", safeRoot);
            UiFactory.Stretch(_overlayLayerRect);
        }

        private void BuildTopBar(RectTransform parent)
        {
            Image bar = UiFactory.CreatePanel("TopBar", parent, new Color(0.05f, 0.19f, 0.13f, 0.92f), true);
            bar.rectTransform.anchorMin = new Vector2(0.03f, 0.925f);
            bar.rectTransform.anchorMax = new Vector2(0.97f, 0.985f);
            bar.rectTransform.offsetMin = Vector2.zero;
            bar.rectTransform.offsetMax = Vector2.zero;

            _deckBadgeText = UiFactory.CreateText(
                "DeckBadge",
                bar.transform,
                _table.DeckConfig.ToBadgeLabel(),
                26,
                new Color(0.93f, 0.96f, 0.93f, 1f),
                TextAnchor.MiddleLeft,
                FontStyle.Bold);
            _deckBadgeText.rectTransform.anchorMin = new Vector2(0.03f, 0f);
            _deckBadgeText.rectTransform.anchorMax = new Vector2(0.46f, 1f);
            _deckBadgeText.rectTransform.offsetMin = Vector2.zero;
            _deckBadgeText.rectTransform.offsetMax = Vector2.zero;

            Button shuffleBtn = UiFactory.CreateButton(
                "ShuffleButton",
                bar.transform,
                "Shuffle",
                new Color(0.18f, 0.42f, 0.30f, 1f),
                Color.white,
                22);
            ((RectTransform)shuffleBtn.transform).anchorMin = new Vector2(0.48f, 0.16f);
            ((RectTransform)shuffleBtn.transform).anchorMax = new Vector2(0.68f, 0.84f);
            ((RectTransform)shuffleBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)shuffleBtn.transform).offsetMax = Vector2.zero;
            shuffleBtn.onClick.AddListener(() =>
            {
                _table.ShuffleDeck();
                RefreshTableUi();
                ShowToast("Deck shuffled (order stays hidden on host).");
            });

            Button gatherBtn = UiFactory.CreateButton(
                "GatherButton",
                bar.transform,
                "Gather & Shuffle",
                new Color(0.62f, 0.32f, 0.18f, 1f),
                Color.white,
                21);
            ((RectTransform)gatherBtn.transform).anchorMin = new Vector2(0.70f, 0.16f);
            ((RectTransform)gatherBtn.transform).anchorMax = new Vector2(0.97f, 0.84f);
            ((RectTransform)gatherBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)gatherBtn.transform).offsetMax = Vector2.zero;
            gatherBtn.onClick.AddListener(OpenGatherConfirmModal);

            _discardViewerBanner = UiFactory.CreateText(
                "DiscardViewerBanner",
                parent,
                string.Empty,
                24,
                new Color(1f, 0.86f, 0.35f, 1f),
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            _discardViewerBanner.rectTransform.anchorMin = new Vector2(0.05f, 0.89f);
            _discardViewerBanner.rectTransform.anchorMax = new Vector2(0.95f, 0.923f);
            _discardViewerBanner.rectTransform.offsetMin = Vector2.zero;
            _discardViewerBanner.rectTransform.offsetMax = Vector2.zero;

            _toastText = UiFactory.CreateText(
                "ToastText",
                parent,
                string.Empty,
                24,
                new Color(0.90f, 0.96f, 0.91f, 0.95f),
                TextAnchor.MiddleCenter,
                FontStyle.Italic);
            _toastText.rectTransform.anchorMin = new Vector2(0.05f, 0.255f);
            _toastText.rectTransform.anchorMax = new Vector2(0.95f, 0.288f);
            _toastText.rectTransform.offsetMin = Vector2.zero;
            _toastText.rectTransform.offsetMax = Vector2.zero;
        }

        private void BuildPlayArea(RectTransform parent)
        {
            Image felt = UiFactory.CreatePanel("PlayArea", parent, new Color(0.11f, 0.37f, 0.26f, 0.92f), true);
            _playAreaRect = felt.rectTransform;
            _playAreaRect.anchorMin = new Vector2(0.04f, 0.295f);
            _playAreaRect.anchorMax = new Vector2(0.96f, 0.815f);
            _playAreaRect.offsetMin = Vector2.zero;
            _playAreaRect.offsetMax = Vector2.zero;

            Text hint = UiFactory.CreateText(
                "PlayAreaHint",
                _playAreaRect,
                "PLAY AREA",
                22,
                new Color(1f, 1f, 1f, 0.14f),
                TextAnchor.MiddleCenter,
                FontStyle.Bold);
            hint.rectTransform.anchorMin = new Vector2(0.2f, 0.42f);
            hint.rectTransform.anchorMax = new Vector2(0.8f, 0.58f);
            hint.rectTransform.offsetMin = Vector2.zero;
            hint.rectTransform.offsetMax = Vector2.zero;

            BuildDeckWidget(_playAreaRect);
            BuildDiscardWidget(_playAreaRect);
        }

        private void BuildDeckWidget(RectTransform parent)
        {
            RectTransform deckRt = UiFactory.CreateRect("DeckPile", parent);
            _deckRect = deckRt;
            deckRt.anchorMin = new Vector2(0.37f, 0.50f);
            deckRt.anchorMax = new Vector2(0.37f, 0.50f);
            deckRt.sizeDelta = PileSize;

            var img = deckRt.gameObject.AddComponent<Image>();
            img.sprite = ProceduralCardSprites.CardBack;

            Image countPill = UiFactory.CreatePanel("DeckCountPill", deckRt, new Color(0f, 0f, 0f, 0.65f), true);
            countPill.rectTransform.anchorMin = new Vector2(0.15f, -0.22f);
            countPill.rectTransform.anchorMax = new Vector2(0.85f, -0.02f);
            countPill.rectTransform.offsetMin = Vector2.zero;
            countPill.rectTransform.offsetMax = Vector2.zero;
            countPill.raycastTarget = false;

            _deckCountText = UiFactory.CreateText("DeckCount", countPill.transform, "0", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_deckCountText.rectTransform);

            var drag = deckRt.gameObject.AddComponent<CardDragWidget>();
            drag.Clicked += eventData =>
            {
                if (_table.TryDrawCard(_localPlayer.PlayerId, out _))
                {
                    RefreshTableUi();
                    ShowToast("Drew top card.");
                }
                else
                {
                    ShowToast("Deck is empty.");
                }
            };
            drag.Held += _ => OpenDeckMenu();
            drag.DragStarted += data => StartDrag(DragSource.Deck, null, null, false, data.position);
            drag.DragMoved += UpdateDragGhost;
            drag.DragHeld += OnDragHeld;
            drag.DragEnded += OnDragEnded;
        }

        private void BuildDiscardWidget(RectTransform parent)
        {
            RectTransform discardRt = UiFactory.CreateRect("DiscardPile", parent);
            _discardRect = discardRt;
            discardRt.anchorMin = new Vector2(0.63f, 0.50f);
            discardRt.anchorMax = new Vector2(0.63f, 0.50f);
            discardRt.sizeDelta = PileSize;

            var placeholder = discardRt.gameObject.AddComponent<Image>();
            placeholder.sprite = ProceduralCardSprites.RoundedPanel;
            placeholder.type = Image.Type.Sliced;
            placeholder.color = new Color(0.06f, 0.21f, 0.14f, 0.72f);

            Image countPill = UiFactory.CreatePanel("DiscardCountPill", discardRt, new Color(0f, 0f, 0f, 0.65f), true);
            countPill.rectTransform.anchorMin = new Vector2(0.10f, -0.22f);
            countPill.rectTransform.anchorMax = new Vector2(0.90f, -0.02f);
            countPill.rectTransform.offsetMin = Vector2.zero;
            countPill.rectTransform.offsetMax = Vector2.zero;
            countPill.raycastTarget = false;

            _discardCountText = UiFactory.CreateText("DiscardCount", countPill.transform, "Disc: 0", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_discardCountText.rectTransform);

            var drag = discardRt.gameObject.AddComponent<CardDragWidget>();
            drag.Clicked += eventData =>
            {
                if (_table.TryTakeTopDiscardToHand(_localPlayer.PlayerId, out _))
                {
                    RefreshTableUi();
                    ShowToast("Took top discard card.");
                }
            };
            drag.Held += _ => OpenDiscardBrowser();
            drag.DragStarted += data =>
            {
                if (_table.DiscardPile.Count == 0)
                {
                    return;
                }

                TableCard top = _table.DiscardPile[_table.DiscardPile.Count - 1];
                StartDrag(DragSource.Discard, top.PublicInstanceId, top.Card, true, data.position);
            };
            drag.DragMoved += UpdateDragGhost;
            drag.DragHeld += OnDragHeld;
            drag.DragEnded += OnDragEnded;
        }

        private void BuildHandArea(RectTransform parent)
        {
            Image handPanel = UiFactory.CreatePanel("HandArea", parent, new Color(0.05f, 0.19f, 0.13f, 0.90f), true);
            _handAreaRect = handPanel.rectTransform;
            _handAreaRect.anchorMin = new Vector2(0.03f, 0.02f);
            _handAreaRect.anchorMax = new Vector2(0.97f, 0.25f);
            _handAreaRect.offsetMin = Vector2.zero;
            _handAreaRect.offsetMax = Vector2.zero;

            _handContentRect = UiFactory.CreateRect("HandCards", _handAreaRect);
            UiFactory.Stretch(_handContentRect, 12f, 10f, 12f, 10f);
        }

        private void BuildOpponentSeats(RectTransform parent)
        {
            _opponentViews.Clear();

            var opponents = new List<PlayerState>();
            for (int i = 0; i < _table.Players.Count; i++)
            {
                if (_table.Players[i].PlayerId != _localPlayer.PlayerId)
                {
                    opponents.Add(_table.Players[i]);
                }
            }

            Vector2[] anchors =
            {
                new Vector2(0.84f, 0.855f),
                new Vector2(0.50f, 0.855f),
                new Vector2(0.16f, 0.855f)
            };

            for (int i = 0; i < opponents.Count; i++)
            {
                PlayerState opp = opponents[i];
                Vector2 anchor = i < anchors.Length ? anchors[i] : new Vector2(0.5f, 0.855f);

                Image seatBg = UiFactory.CreatePanel($"Seat_{opp.Username}", parent, new Color(0.06f, 0.21f, 0.15f, 0.95f), true);
                seatBg.rectTransform.anchorMin = anchor;
                seatBg.rectTransform.anchorMax = anchor;
                seatBg.rectTransform.sizeDelta = new Vector2(220f, 94f);

                Text nameTxt = UiFactory.CreateText("Name", seatBg.transform, opp.Username, 25, Color.white, TextAnchor.UpperCenter, FontStyle.Bold);
                nameTxt.rectTransform.anchorMin = new Vector2(0.05f, 0.45f);
                nameTxt.rectTransform.anchorMax = new Vector2(0.95f, 0.92f);
                nameTxt.rectTransform.offsetMin = Vector2.zero;
                nameTxt.rectTransform.offsetMax = Vector2.zero;

                Text statusTxt = UiFactory.CreateText("Status", seatBg.transform, "0 cards", 20, new Color(0.82f, 0.92f, 0.84f, 1f), TextAnchor.LowerCenter);
                statusTxt.rectTransform.anchorMin = new Vector2(0.05f, 0.08f);
                statusTxt.rectTransform.anchorMax = new Vector2(0.95f, 0.48f);
                statusTxt.rectTransform.offsetMin = Vector2.zero;
                statusTxt.rectTransform.offsetMax = Vector2.zero;

                var btn = seatBg.gameObject.AddComponent<Button>();
                string targetId = opp.PlayerId;
                btn.onClick.AddListener(() => OpenOpponentSeatMenu(targetId));

                _opponentViews.Add(new OpponentSeatView
                {
                    PlayerId = opp.PlayerId,
                    SeatIndex = opp.SeatIndex,
                    Root = seatBg.rectTransform,
                    Background = seatBg,
                    NameText = nameTxt,
                    StatusText = statusTxt
                });
            }
        }

        private void RefreshTableUi()
        {
            _deckBadgeText.text = _table.DeckConfig.ToBadgeLabel();
            _deckCountText.text = _table.DeckCount.ToString();
            _discardCountText.text = $"Disc: {_table.DiscardPile.Count}";

            RefreshDiscardTopVisual();
            RefreshDiscardViewerBanner();
            RefreshOpponentSeats();
            RefreshPlayAreaCards();
            RefreshHandCards();
        }

        private void RefreshDiscardTopVisual()
        {
            Transform existing = _discardRect.Find("TopDiscardVisual");
            if (existing != null)
            {
                Destroy(existing.gameObject);
            }

            if (_table.DiscardPile.Count == 0)
            {
                return;
            }

            TableCard top = _table.DiscardPile[_table.DiscardPile.Count - 1];
            RectTransform visual = UiFactory.CreateCardView("TopDiscardVisual", _discardRect, top.Card, true, PileSize);
            visual.SetAsFirstSibling();
            visual.anchoredPosition = Vector2.zero;
            Image img = visual.GetComponent<Image>();
            if (img != null)
            {
                img.raycastTarget = false;
            }
        }

        private void RefreshDiscardViewerBanner()
        {
            if (_table.ActiveDiscardViewers.Count == 0)
            {
                _discardViewerBanner.text = string.Empty;
                return;
            }

            var names = new List<string>();
            foreach (string id in _table.ActiveDiscardViewers)
            {
                PlayerState viewer = _table.FindPlayerById(id);
                if (viewer != null)
                {
                    names.Add(viewer.Username);
                }
            }

            _discardViewerBanner.text = names.Count > 0
                ? $"Viewing discard: {string.Join(", ", names)}"
                : string.Empty;
        }

        private void RefreshOpponentSeats()
        {
            foreach (OpponentSeatView view in _opponentViews)
            {
                PlayerState player = _table.FindPlayerById(view.PlayerId);
                if (player == null)
                {
                    view.Root.gameObject.SetActive(false);
                    continue;
                }

                bool isBrowsing = System.Linq.Enumerable.Contains(_table.ActiveDiscardViewers, player.PlayerId);
                view.NameText.text = player.Username;
                view.StatusText.text = isBrowsing
                    ? $"{player.Hand.Count} cards • Discard"
                    : $"{player.Hand.Count} cards";
            }
        }

        private void RefreshPlayAreaCards()
        {
            for (int i = 0; i < _spawnedPlayCards.Count; i++)
            {
                if (_spawnedPlayCards[i] != null)
                {
                    Destroy(_spawnedPlayCards[i].gameObject);
                }
            }

            _spawnedPlayCards.Clear();

            var ordered = new List<TableCard>(_table.PlayArea);
            ordered.Sort((a, b) => a.ZIndex.CompareTo(b.ZIndex));

            Vector2 halfSize = _playAreaRect.rect.size * 0.5f;
            if (halfSize.x <= 1f || halfSize.y <= 1f)
            {
                halfSize = new Vector2(460f, 460f);
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                TableCard card = ordered[i];
                Vector2 viewerNorm = SeatLayoutMath.TableToViewer(card.NormalizedPosition, _localPlayer.SeatIndex, _table.Players.Count);

                RectTransform rt = UiFactory.CreateCardView($"PlayCard_{card.PublicInstanceId}", _playAreaRect, card.Card, card.IsFaceUp, PlayCardSize);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(
                    viewerNorm.x * (halfSize.x - (PlayCardSize.x * 0.45f)),
                    viewerNorm.y * (halfSize.y - (PlayCardSize.y * 0.45f)));

                var drag = rt.gameObject.AddComponent<CardDragWidget>();
                string id = card.PublicInstanceId;
                bool isFaceUp = card.IsFaceUp;
                CardData cardData = card.Card;

                drag.Clicked += eventData =>
                {
                    if (!isFaceUp && _table.TryFlipPlayAreaCardFaceUp(_localPlayer.PlayerId, id, out _))
                    {
                        RefreshTableUi();
                        ShowToast("Card flipped face-up.");
                    }
                };
                drag.DragStarted += data => StartDrag(DragSource.PlayArea, id, isFaceUp ? cardData : null, isFaceUp, data.position);
                drag.DragMoved += UpdateDragGhost;
                drag.DragHeld += OnDragHeld;
                drag.DragEnded += OnDragEnded;

                _spawnedPlayCards.Add(rt);
            }
        }

        private void RefreshHandCards()
        {
            for (int i = 0; i < _spawnedHandCards.Count; i++)
            {
                if (_spawnedHandCards[i] != null)
                {
                    Destroy(_spawnedHandCards[i].gameObject);
                }
            }

            _spawnedHandCards.Clear();

            IReadOnlyList<TableCard> hand = _localPlayer.Hand;
            int count = hand.Count;
            if (count == 0)
            {
                return;
            }

            float areaWidth = _handContentRect.rect.width > 10f ? _handContentRect.rect.width : 940f;
            float maxStep = HandCardSize.x * 0.85f;
            float minStep = HandCardSize.x * 0.36f;
            float step = count > 1
                ? Mathf.Clamp((areaWidth - HandCardSize.x) / (count - 1), minStep, maxStep)
                : 0f;

            float totalWidth = (count - 1) * step;
            float startX = -totalWidth * 0.5f;

            for (int i = 0; i < count; i++)
            {
                TableCard card = hand[i];
                bool selected = card.PublicInstanceId == _selectedHandCardId;

                RectTransform rt = UiFactory.CreateCardView($"HandCard_{card.PublicInstanceId}", _handContentRect, card.Card, true, HandCardSize);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(startX + (i * step), selected ? 34f : 0f);

                var drag = rt.gameObject.AddComponent<CardDragWidget>();
                string id = card.PublicInstanceId;

                // Tap safely raises/inspects the card in hand without exposing or playing it.
                drag.Clicked += _ =>
                {
                    _selectedHandCardId = _selectedHandCardId == id ? null : id;
                    RefreshHandCards();
                };

                // Hand cards are dragged face-down so they never reveal prematurely mid-drag.
                drag.DragStarted += data => StartDrag(DragSource.Hand, id, null, false, data.position);
                drag.DragMoved += UpdateDragGhost;
                drag.DragHeld += OnDragHeld;
                drag.DragEnded += OnDragEnded;

                _spawnedHandCards.Add(rt);
            }
        }

        private void StartDrag(DragSource source, string cardId, CardData visibleCard, bool showFaceUp, Vector2 screenPos)
        {
            CloseModal();
            _dragSource = source;
            _dragCardId = cardId;
            _dragOptionMenuActive = false;

            if (_dragGhost != null)
            {
                Destroy(_dragGhost.gameObject);
            }

            _dragGhost = UiFactory.CreateCardView("DragGhost", _dragLayerRect, visibleCard, showFaceUp, PlayCardSize);
            Image img = _dragGhost.GetComponent<Image>();
            if (img != null)
            {
                img.raycastTarget = false;
            }

            UpdateDragGhostPosition(screenPos);
        }

        private void UpdateDragGhost(PointerEventData data)
        {
            UpdateDragGhostPosition(data.position);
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

        private void OnDragHeld(PointerEventData data)
        {
            if (_dragOptionMenuActive || _dragSource == DragSource.None)
            {
                return;
            }

            if (IsScreenPointInside(_deckRect, data.position) && (_dragSource == DragSource.Hand || _dragSource == DragSource.PlayArea))
            {
                _dragOptionMenuActive = true;
                OpenDeckReturnModal(_dragSource, _dragCardId);
                ClearDragVisual();
                return;
            }

            if (IsScreenPointInside(_playAreaRect, data.position) && !IsScreenPointInside(_deckRect, data.position) && !IsScreenPointInside(_discardRect, data.position))
            {
                if (_dragSource == DragSource.Hand || _dragSource == DragSource.Deck)
                {
                    _dragOptionMenuActive = true;
                    _pendingCanonicalPos = ScreenToCanonicalPlayArea(data.position);
                    OpenPlayFaceChoiceModal(_dragSource, _dragCardId, _pendingCanonicalPos);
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

            if (source == DragSource.None)
            {
                return;
            }

            // 1. Check opponent seat drop (dealing from deck).
            if (source == DragSource.Deck)
            {
                foreach (OpponentSeatView seat in _opponentViews)
                {
                    if (IsScreenPointInside(seat.Root, data.position))
                    {
                        if (_table.TryDealCard(_localPlayer.PlayerId, seat.SeatIndex, out _))
                        {
                            RefreshTableUi();
                            ShowToast($"Dealt top card to {seat.NameText.text}.");
                        }

                        return;
                    }
                }
            }

            // 2. Check return to deck (defaults to top).
            if ((source == DragSource.Hand || source == DragSource.PlayArea) && IsScreenPointInside(_deckRect, data.position))
            {
                bool returned = source == DragSource.Hand
                    ? _table.TryReturnHandCardToDeck(_localPlayer.PlayerId, cardId, false)
                    : _table.TryReturnPlayAreaCardToDeck(_localPlayer.PlayerId, cardId, false);

                if (returned)
                {
                    _selectedHandCardId = null;
                    RefreshTableUi();
                    ShowToast("Returned card to top of deck.");
                }

                return;
            }

            // 3. Check discard pile drop.
            if ((source == DragSource.Hand || source == DragSource.PlayArea) && IsScreenPointInside(_discardRect, data.position))
            {
                bool discarded = source == DragSource.Hand
                    ? _table.TryMoveHandCardToDiscard(_localPlayer.PlayerId, cardId, out _)
                    : _table.TryMovePlayAreaCardToDiscard(_localPlayer.PlayerId, cardId, out _);

                if (discarded)
                {
                    _selectedHandCardId = null;
                    RefreshTableUi();
                    ShowToast("Card discarded face-up.");
                }

                return;
            }

            // 4. Check hand area drop (reorder, draw, take from play area or discard).
            if (IsScreenPointInside(_handAreaRect, data.position))
            {
                if (source == DragSource.Hand)
                {
                    int targetIndex = CalculateHandInsertIndex(data.position);
                    _table.TryReorderHandCard(_localPlayer.PlayerId, cardId, targetIndex);
                    RefreshHandCards();
                }
                else if (source == DragSource.Deck)
                {
                    if (_table.TryDrawCard(_localPlayer.PlayerId, out _))
                    {
                        RefreshTableUi();
                        ShowToast("Drew top card.");
                    }
                }
                else if (source == DragSource.PlayArea)
                {
                    if (_table.TryMovePlayAreaCardToHand(_localPlayer.PlayerId, cardId, out _))
                    {
                        RefreshTableUi();
                        ShowToast("Moved card to your hand.");
                    }
                }
                else if (source == DragSource.Discard)
                {
                    if (_table.TryTakeTopDiscardToHand(_localPlayer.PlayerId, out _))
                    {
                        RefreshTableUi();
                        ShowToast("Took top discard card.");
                    }
                }

                return;
            }

            // 5. Check playing area drop.
            if (IsScreenPointInside(_playAreaRect, data.position))
            {
                Vector2 canonicalPos = ScreenToCanonicalPlayArea(data.position);

                if (source == DragSource.Hand)
                {
                    // Hand -> Play area defaults to face-up on drop.
                    if (_table.TryMoveHandCardToPlayArea(_localPlayer.PlayerId, cardId, canonicalPos, true, out _))
                    {
                        _selectedHandCardId = null;
                        RefreshTableUi();
                    }
                }
                else if (source == DragSource.Deck)
                {
                    // Deck -> Play area defaults to face-down on drop.
                    if (_table.TryDrawDeckToPlayArea(_localPlayer.PlayerId, canonicalPos, false, out _))
                    {
                        RefreshTableUi();
                        ShowToast("Placed card face-down (tap to flip).");
                    }
                }
                else if (source == DragSource.PlayArea)
                {
                    if (_table.TryMovePlayAreaCard(_localPlayer.PlayerId, cardId, canonicalPos, out _))
                    {
                        RefreshPlayAreaCards();
                    }
                }
                else if (source == DragSource.Discard)
                {
                    if (_table.TryTakeTopDiscardToPlayArea(_localPlayer.PlayerId, canonicalPos, out _))
                    {
                        RefreshTableUi();
                    }
                }
            }
        }

        private void ClearDragVisual()
        {
            _dragSource = DragSource.None;
            _dragCardId = null;

            if (_dragGhost != null)
            {
                Destroy(_dragGhost.gameObject);
                _dragGhost = null;
            }
        }

        private int CalculateHandInsertIndex(Vector2 screenPos)
        {
            int count = _localPlayer.Hand.Count;
            if (count <= 1)
            {
                return 0;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_handContentRect, screenPos, _canvas.worldCamera, out Vector2 localPos);
            float width = Mathf.Max(1f, _handContentRect.rect.width);
            float t = Mathf.Clamp01((localPos.x + (width * 0.5f)) / width);
            return Mathf.Clamp(Mathf.RoundToInt(t * (count - 1)), 0, count - 1);
        }

        private Vector2 ScreenToCanonicalPlayArea(Vector2 screenPos)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_playAreaRect, screenPos, _canvas.worldCamera, out Vector2 localPos);
            Vector2 halfSize = _playAreaRect.rect.size * 0.5f;
            Vector2 viewerNorm = new Vector2(
                Mathf.Clamp(localPos.x / Mathf.Max(1f, halfSize.x - (PlayCardSize.x * 0.45f)), -0.95f, 0.95f),
                Mathf.Clamp(localPos.y / Mathf.Max(1f, halfSize.y - (PlayCardSize.y * 0.45f)), -0.95f, 0.95f));

            return SeatLayoutMath.ViewerToTable(viewerNorm, _localPlayer.SeatIndex, _table.Players.Count);
        }

        private bool IsScreenPointInside(RectTransform target, Vector2 screenPos)
        {
            return target != null && RectTransformUtility.RectangleContainsScreenPoint(target, screenPos, _canvas.worldCamera);
        }

        private void OpenPlayFaceChoiceModal(DragSource source, string cardId, Vector2 canonicalPos)
        {
            RectTransform panel = CreateModalPanel("Drop Face Option", 420f, 260f);

            Button faceUpBtn = UiFactory.CreateButton("FaceUpBtn", panel, "Drop Face Up", new Color(0.18f, 0.48f, 0.34f, 1f), Color.white, 24);
            ((RectTransform)faceUpBtn.transform).anchorMin = new Vector2(0.08f, 0.42f);
            ((RectTransform)faceUpBtn.transform).anchorMax = new Vector2(0.92f, 0.68f);
            ((RectTransform)faceUpBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)faceUpBtn.transform).offsetMax = Vector2.zero;
            faceUpBtn.onClick.AddListener(() =>
            {
                CloseModal();
                ApplyPlayFaceChoice(source, cardId, canonicalPos, true);
            });

            Button faceDownBtn = UiFactory.CreateButton("FaceDownBtn", panel, "Drop Face Down", new Color(0.16f, 0.28f, 0.46f, 1f), Color.white, 24);
            ((RectTransform)faceDownBtn.transform).anchorMin = new Vector2(0.08f, 0.10f);
            ((RectTransform)faceDownBtn.transform).anchorMax = new Vector2(0.92f, 0.36f);
            ((RectTransform)faceDownBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)faceDownBtn.transform).offsetMax = Vector2.zero;
            faceDownBtn.onClick.AddListener(() =>
            {
                CloseModal();
                ApplyPlayFaceChoice(source, cardId, canonicalPos, false);
            });
        }

        private void ApplyPlayFaceChoice(DragSource source, string cardId, Vector2 canonicalPos, bool faceUp)
        {
            bool ok = source == DragSource.Hand
                ? _table.TryMoveHandCardToPlayArea(_localPlayer.PlayerId, cardId, canonicalPos, faceUp, out _)
                : _table.TryDrawDeckToPlayArea(_localPlayer.PlayerId, canonicalPos, faceUp, out _);

            if (ok)
            {
                _selectedHandCardId = null;
                RefreshTableUi();
                ShowToast(faceUp ? "Placed face-up." : "Placed face-down (tap to flip).");
            }
        }

        private void OpenDeckReturnModal(DragSource source, string cardId)
        {
            RectTransform panel = CreateModalPanel("Return Card to Deck", 440f, 260f);

            Button topBtn = UiFactory.CreateButton("TopBtn", panel, "Return to Top", new Color(0.18f, 0.48f, 0.34f, 1f), Color.white, 24);
            ((RectTransform)topBtn.transform).anchorMin = new Vector2(0.08f, 0.42f);
            ((RectTransform)topBtn.transform).anchorMax = new Vector2(0.92f, 0.68f);
            ((RectTransform)topBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)topBtn.transform).offsetMax = Vector2.zero;
            topBtn.onClick.AddListener(() =>
            {
                CloseModal();
                ApplyDeckReturn(source, cardId, false);
            });

            Button bottomBtn = UiFactory.CreateButton("BottomBtn", panel, "Return to Bottom", new Color(0.16f, 0.28f, 0.46f, 1f), Color.white, 24);
            ((RectTransform)bottomBtn.transform).anchorMin = new Vector2(0.08f, 0.10f);
            ((RectTransform)bottomBtn.transform).anchorMax = new Vector2(0.92f, 0.36f);
            ((RectTransform)bottomBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)bottomBtn.transform).offsetMax = Vector2.zero;
            bottomBtn.onClick.AddListener(() =>
            {
                CloseModal();
                ApplyDeckReturn(source, cardId, true);
            });
        }

        private void ApplyDeckReturn(DragSource source, string cardId, bool toBottom)
        {
            bool ok = source == DragSource.Hand
                ? _table.TryReturnHandCardToDeck(_localPlayer.PlayerId, cardId, toBottom)
                : _table.TryReturnPlayAreaCardToDeck(_localPlayer.PlayerId, cardId, toBottom);

            if (ok)
            {
                _selectedHandCardId = null;
                RefreshTableUi();
                ShowToast(toBottom ? "Returned to bottom of deck." : "Returned to top of deck.");
            }
        }

        private void OpenDeckMenu()
        {
            RectTransform panel = CreateModalPanel("Deck Options", 420f, 220f);

            Button shuffleBtn = UiFactory.CreateButton("ShuffleOpt", panel, "Shuffle Deck", new Color(0.18f, 0.48f, 0.34f, 1f), Color.white, 24);
            ((RectTransform)shuffleBtn.transform).anchorMin = new Vector2(0.08f, 0.28f);
            ((RectTransform)shuffleBtn.transform).anchorMax = new Vector2(0.92f, 0.62f);
            ((RectTransform)shuffleBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)shuffleBtn.transform).offsetMax = Vector2.zero;
            shuffleBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _table.ShuffleDeck();
                RefreshTableUi();
                ShowToast("Deck shuffled.");
            });
        }

        private void OpenGatherConfirmModal()
        {
            RectTransform panel = CreateModalPanel("Gather & Shuffle All?", 500f, 240f);

            Button confirmBtn = UiFactory.CreateButton("ConfirmGather", panel, "Yes, Reset Round", new Color(0.66f, 0.26f, 0.18f, 1f), Color.white, 24);
            ((RectTransform)confirmBtn.transform).anchorMin = new Vector2(0.08f, 0.24f);
            ((RectTransform)confirmBtn.transform).anchorMax = new Vector2(0.56f, 0.58f);
            ((RectTransform)confirmBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)confirmBtn.transform).offsetMax = Vector2.zero;
            confirmBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _selectedHandCardId = null;
                _table.GatherAndShuffle();
                RefreshTableUi();
                ShowToast("All cards gathered and shuffled.");
            });

            Button cancelBtn = UiFactory.CreateButton("CancelGather", panel, "Cancel", new Color(0.26f, 0.30f, 0.33f, 1f), Color.white, 24);
            ((RectTransform)cancelBtn.transform).anchorMin = new Vector2(0.60f, 0.24f);
            ((RectTransform)cancelBtn.transform).anchorMax = new Vector2(0.92f, 0.58f);
            ((RectTransform)cancelBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)cancelBtn.transform).offsetMax = Vector2.zero;
            cancelBtn.onClick.AddListener(CloseModal);
        }

        private void OpenOpponentSeatMenu(string targetPlayerId)
        {
            PlayerState target = _table.FindPlayerById(targetPlayerId);
            if (target == null)
            {
                return;
            }

            RectTransform panel = CreateModalPanel($"{target.Username} ({target.Hand.Count} cards)", 520f, 300f);

            Button requestBtn = UiFactory.CreateButton("RequestCard", panel, "Request Random Card", new Color(0.18f, 0.44f, 0.56f, 1f), Color.white, 24);
            ((RectTransform)requestBtn.transform).anchorMin = new Vector2(0.08f, 0.44f);
            ((RectTransform)requestBtn.transform).anchorMax = new Vector2(0.92f, 0.68f);
            ((RectTransform)requestBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)requestBtn.transform).offsetMax = Vector2.zero;
            requestBtn.interactable = target.Hand.Count > 0;
            requestBtn.onClick.AddListener(() =>
            {
                CloseModal();
                if (_table.TryCreateRandomCardRequest(_localPlayer.PlayerId, target.PlayerId, out PendingCardRequest req))
                {
                    OpenSimulatedConsentPrompt(target.Username, req);
                }
            });

            Button dropLeaveBtn = UiFactory.CreateButton("SimulateLeave", panel, "Test Leave (Drop Face-Down)", new Color(0.55f, 0.28f, 0.22f, 1f), Color.white, 21);
            ((RectTransform)dropLeaveBtn.transform).anchorMin = new Vector2(0.08f, 0.14f);
            ((RectTransform)dropLeaveBtn.transform).anchorMax = new Vector2(0.92f, 0.38f);
            ((RectTransform)dropLeaveBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)dropLeaveBtn.transform).offsetMax = Vector2.zero;
            dropLeaveBtn.onClick.AddListener(() =>
            {
                CloseModal();
                if (_table.RemovePlayerAndDropHandFaceDown(target.PlayerId, out List<TableCard> dropped))
                {
                    RefreshTableUi();
                    ShowToast($"{target.Username} left: {dropped.Count} cards dropped face-down.");
                }
            });
        }

        private void OpenSimulatedConsentPrompt(string targetName, PendingCardRequest request)
        {
            RectTransform panel = CreateModalPanel($"Simulated {targetName}: Allow?", 520f, 240f);

            Button yesBtn = UiFactory.CreateButton("AcceptReq", panel, "Yes", new Color(0.18f, 0.48f, 0.34f, 1f), Color.white, 24);
            ((RectTransform)yesBtn.transform).anchorMin = new Vector2(0.10f, 0.22f);
            ((RectTransform)yesBtn.transform).anchorMax = new Vector2(0.47f, 0.56f);
            ((RectTransform)yesBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)yesBtn.transform).offsetMax = Vector2.zero;
            yesBtn.onClick.AddListener(() =>
            {
                CloseModal();
                if (_table.TryRespondToRandomCardRequest(request.TargetPlayerId, request.RequestId, true, out _))
                {
                    RefreshTableUi();
                    ShowToast($"{targetName} accepted — received 1 random card.");
                }
            });

            Button noBtn = UiFactory.CreateButton("DeclineReq", panel, "No", new Color(0.58f, 0.22f, 0.22f, 1f), Color.white, 24);
            ((RectTransform)noBtn.transform).anchorMin = new Vector2(0.53f, 0.22f);
            ((RectTransform)noBtn.transform).anchorMax = new Vector2(0.90f, 0.56f);
            ((RectTransform)noBtn.transform).offsetMin = Vector2.zero;
            ((RectTransform)noBtn.transform).offsetMax = Vector2.zero;
            noBtn.onClick.AddListener(() =>
            {
                CloseModal();
                _table.TryRespondToRandomCardRequest(request.TargetPlayerId, request.RequestId, false, out _);
                ShowToast($"{targetName} declined the card request.");
            });
        }

        private void OpenDiscardBrowser()
        {
            if (_table.DiscardPile.Count == 0)
            {
                ShowToast("Discard pile is empty.");
                return;
            }

            _table.SetDiscardBrowsing(_localPlayer.PlayerId, true);
            RefreshDiscardViewerBanner();

            RectTransform panel = CreateModalPanel("Discard Pile (Visible to Table)", 760f, 520f, () =>
            {
                _table.SetDiscardBrowsing(_localPlayer.PlayerId, false);
                RefreshDiscardViewerBanner();
            });

            var scrollGo = UiFactory.CreateRect("Scroll", panel);
            scrollGo.anchorMin = new Vector2(0.05f, 0.08f);
            scrollGo.anchorMax = new Vector2(0.95f, 0.78f);
            scrollGo.offsetMin = Vector2.zero;
            scrollGo.offsetMax = Vector2.zero;

            var scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            var viewportMask = scrollGo.gameObject.AddComponent<Image>();
            viewportMask.color = new Color(0f, 0f, 0f, 0.20f);
            scrollGo.gameObject.AddComponent<Mask>().showMaskGraphic = true;

            RectTransform content = UiFactory.CreateRect("Content", scrollGo);
            content.anchorMin = new Vector2(0f, 0f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 0.5f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            float spacing = 18f;
            float itemWidth = 136f;
            int count = _table.DiscardPile.Count;
            content.sizeDelta = new Vector2((count * (itemWidth + spacing)) + spacing, 0f);
            scroll.content = content;
            scroll.viewport = scrollGo;

            for (int i = count - 1; i >= 0; i--)
            {
                TableCard card = _table.DiscardPile[i];
                int slot = (count - 1) - i;
                RectTransform cardRt = UiFactory.CreateCardView($"DiscardItem_{card.PublicInstanceId}", content, card.Card, true, new Vector2(itemWidth, 190f));
                cardRt.anchorMin = new Vector2(0f, 0.5f);
                cardRt.anchorMax = new Vector2(0f, 0.5f);
                cardRt.pivot = new Vector2(0f, 0.5f);
                cardRt.anchoredPosition = new Vector2(spacing + (slot * (itemWidth + spacing)), 0f);

                var btn = cardRt.gameObject.AddComponent<Button>();
                string id = card.PublicInstanceId;
                btn.onClick.AddListener(() =>
                {
                    _table.TryTakeDiscardCardToHand(_localPlayer.PlayerId, id, out _);
                    _table.SetDiscardBrowsing(_localPlayer.PlayerId, false);
                    CloseModal();
                    RefreshTableUi();
                    ShowToast("Picked card from discard pile.");
                });
            }
        }

        private RectTransform CreateModalPanel(string title, float width, float height, Action onClose = null)
        {
            CloseModal();

            Image dim = UiFactory.CreatePanel("ModalBackdrop", _overlayLayerRect, new Color(0f, 0f, 0f, 0.55f), false);
            UiFactory.Stretch(dim.rectTransform);
            var backdropBtn = dim.gameObject.AddComponent<Button>();
            backdropBtn.onClick.AddListener(() =>
            {
                CloseModal();
                onClose?.Invoke();
            });

            Image panel = UiFactory.CreatePanel("ModalPanel", dim.transform, new Color(0.08f, 0.22f, 0.16f, 0.98f), true);
            panel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            panel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            panel.rectTransform.sizeDelta = new Vector2(width, height);

            Text titleText = UiFactory.CreateText("Title", panel.transform, title, 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            titleText.rectTransform.anchorMin = new Vector2(0.05f, 0.72f);
            titleText.rectTransform.anchorMax = new Vector2(0.95f, 0.95f);
            titleText.rectTransform.offsetMin = Vector2.zero;
            titleText.rectTransform.offsetMax = Vector2.zero;

            _activeModal = dim.gameObject;
            return panel.rectTransform;
        }

        private void CloseModal()
        {
            if (_activeModal != null)
            {
                Destroy(_activeModal);
                _activeModal = null;
            }
        }

        private void ShowToast(string message)
        {
            if (_toastText != null)
            {
                _toastText.text = message;
                _toastTimer = 2.6f;
            }
        }
    }
}
