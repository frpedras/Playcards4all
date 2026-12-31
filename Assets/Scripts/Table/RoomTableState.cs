using System;
using System.Collections.Generic;
using Playcards4all.Cards;
using Playcards4all.Players;
using UnityEngine;

namespace Playcards4all.Table
{
    public sealed class RoomTableState
    {
        public const int MaxPlayers = 8;

        private readonly List<PlayerState> _players = new List<PlayerState>();
        private readonly List<TableCard> _playArea = new List<TableCard>();
        private readonly List<TableCard> _discardPile = new List<TableCard>();
        private readonly HashSet<string> _activeDiscardViewers = new HashSet<string>();
        private readonly List<PendingCardRequest> _pendingRequests = new List<PendingCardRequest>();
        private readonly Dictionary<int, TableCard> _cardsById = new Dictionary<int, TableCard>();
        private readonly System.Random _random;

        private int _nextZIndex = 1;

        public string RoomId { get; set; }
        public DeckConfig DeckConfig { get; }
        public Deck Deck { get; }
        public ulong StateVersion { get; private set; }
        public ulong ShuffleSequence { get; private set; }

        public IReadOnlyList<PlayerState> Players => _players;
        public IReadOnlyList<TableCard> PlayArea => _playArea;
        public IReadOnlyList<TableCard> DiscardPile => _discardPile;
        public IReadOnlyCollection<string> ActiveDiscardViewers => _activeDiscardViewers;
        public IReadOnlyList<PendingCardRequest> PendingCardRequests => _pendingRequests;
        public int DeckCount => Deck.Count;

        public RoomTableState(string roomId, DeckConfig deckConfig, System.Random random = null)
        {
            RoomId = roomId;
            DeckConfig = deckConfig;
            _random = random ?? new System.Random();

            Deck = Deck.CreateFromConfig(deckConfig);
            Deck.Shuffle(_random);

            foreach (CardData cardData in Deck.Cards)
            {
                _cardsById[cardData.CardId] = new TableCard(cardData, GenerateOpaqueId());
            }

            StateVersion = 1;
            ShuffleSequence = 1;
        }

        public int GetTotalCardCount()
        {
            int count = Deck.Count + _playArea.Count + _discardPile.Count;
            for (int i = 0; i < _players.Count; i++)
            {
                count += _players[i].Hand.Count;
            }

            return count;
        }

        public bool AddPlayer(string rawUsername, bool isHost, out PlayerState player, out string error)
        {
            player = null;

            if (_players.Count >= MaxPlayers)
            {
                error = "Room is full.";
                return false;
            }

            if (!PlayerState.IsValidUsername(rawUsername, out error))
            {
                return false;
            }

            string username = PlayerState.NormalizeUsername(rawUsername);
            if (FindPlayerByUsername(username) != null)
            {
                error = "Username is already in use.";
                return false;
            }

            int seatIndex = FindNextOpenSeatIndex();
            player = new PlayerState(
                playerId: Guid.NewGuid().ToString("N"),
                username: username,
                seatIndex: seatIndex,
                isHost: isHost,
                sessionToken: GenerateOpaqueId());

            _players.Add(player);
            IncrementVersion();
            return true;
        }

        public PlayerState FindPlayerById(string playerId)
        {
            if (string.IsNullOrEmpty(playerId))
            {
                return null;
            }

            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].PlayerId == playerId)
                {
                    return _players[i];
                }
            }

            return null;
        }

        public PlayerState FindPlayerByUsername(string username)
        {
            string normalized = PlayerState.NormalizeUsername(username);
            for (int i = 0; i < _players.Count; i++)
            {
                if (string.Equals(_players[i].Username, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return _players[i];
                }
            }

            return null;
        }

        public PlayerState FindPlayerBySeat(int seatIndex)
        {
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].SeatIndex == seatIndex)
                {
                    return _players[i];
                }
            }

            return null;
        }

        public bool TryDrawCard(string playerId, out TableCard drawnCard)
        {
            drawnCard = null;
            PlayerState player = FindPlayerById(playerId);
            if (player == null || !Deck.TryDrawTop(out CardData cardData))
            {
                return false;
            }

            drawnCard = _cardsById[cardData.CardId];
            drawnCard.Location = CardLocation.Hand;
            drawnCard.OwnerPlayerId = player.PlayerId;
            drawnCard.IsFaceUp = false;
            drawnCard.NormalizedPosition = Vector2.zero;
            player.AddToHand(drawnCard);

            IncrementVersion();
            return true;
        }

        public bool TryDealCard(string actorPlayerId, int targetSeatIndex, out TableCard dealtCard)
        {
            dealtCard = null;
            if (FindPlayerById(actorPlayerId) == null)
            {
                return false;
            }

            PlayerState target = FindPlayerBySeat(targetSeatIndex);
            if (target == null)
            {
                return false;
            }

            return TryDrawCard(target.PlayerId, out dealtCard);
        }

        public bool TryDrawDeckToPlayArea(string actorPlayerId, Vector2 canonicalPosition, bool faceUp, out TableCard card)
        {
            card = null;
            if (FindPlayerById(actorPlayerId) == null || !Deck.TryDrawTop(out CardData cardData))
            {
                return false;
            }

            card = _cardsById[cardData.CardId];
            PlaceInPlayArea(card, canonicalPosition, faceUp);

            IncrementVersion();
            return true;
        }

        public bool TryMoveHandCardToPlayArea(
            string ownerPlayerId,
            string publicInstanceId,
            Vector2 canonicalPosition,
            bool faceUp,
            out TableCard card)
        {
            card = null;
            PlayerState owner = FindPlayerById(ownerPlayerId);
            if (owner == null)
            {
                return false;
            }

            card = owner.FindCardByPublicId(publicInstanceId);
            if (card == null)
            {
                return false;
            }

            owner.RemoveFromHand(card);
            PlaceInPlayArea(card, canonicalPosition, faceUp);

            IncrementVersion();
            return true;
        }

        public bool TryMoveHandCardToDiscard(string ownerPlayerId, string publicInstanceId, out TableCard card)
        {
            card = null;
            PlayerState owner = FindPlayerById(ownerPlayerId);
            if (owner == null)
            {
                return false;
            }

            card = owner.FindCardByPublicId(publicInstanceId);
            if (card == null)
            {
                return false;
            }

            owner.RemoveFromHand(card);
            PlaceInDiscard(card);

            IncrementVersion();
            return true;
        }

        public bool TryReturnHandCardToDeck(string ownerPlayerId, string publicInstanceId, bool toBottom)
        {
            PlayerState owner = FindPlayerById(ownerPlayerId);
            if (owner == null)
            {
                return false;
            }

            TableCard card = owner.FindCardByPublicId(publicInstanceId);
            if (card == null)
            {
                return false;
            }

            owner.RemoveFromHand(card);
            ReturnCardToDeck(card, toBottom);

            IncrementVersion();
            return true;
        }

        public bool TryReorderHandCard(string ownerPlayerId, string publicInstanceId, int targetIndex)
        {
            PlayerState owner = FindPlayerById(ownerPlayerId);
            if (owner == null || !owner.ReorderCard(publicInstanceId, targetIndex))
            {
                return false;
            }

            IncrementVersion();
            return true;
        }

        public bool TryFlipPlayAreaCardFaceUp(string actorPlayerId, string publicInstanceId, out TableCard card)
        {
            card = null;
            if (FindPlayerById(actorPlayerId) == null)
            {
                return false;
            }

            card = FindCardInList(_playArea, publicInstanceId);
            if (card == null || card.IsFaceUp)
            {
                return false;
            }

            card.IsFaceUp = true;
            card.ZIndex = _nextZIndex++;

            IncrementVersion();
            return true;
        }

        public bool TryMovePlayAreaCard(string actorPlayerId, string publicInstanceId, Vector2 canonicalPosition, out TableCard card)
        {
            card = null;
            if (FindPlayerById(actorPlayerId) == null)
            {
                return false;
            }

            card = FindCardInList(_playArea, publicInstanceId);
            if (card == null)
            {
                return false;
            }

            card.NormalizedPosition = ClampCanonicalPosition(canonicalPosition);
            card.ZIndex = _nextZIndex++;

            IncrementVersion();
            return true;
        }

        public bool TryMovePlayAreaCardToHand(string receivingPlayerId, string publicInstanceId, out TableCard card)
        {
            card = null;
            PlayerState receiver = FindPlayerById(receivingPlayerId);
            if (receiver == null)
            {
                return false;
            }

            card = FindCardInList(_playArea, publicInstanceId);
            if (card == null)
            {
                return false;
            }

            _playArea.Remove(card);
            card.Location = CardLocation.Hand;
            card.OwnerPlayerId = receiver.PlayerId;
            card.IsFaceUp = false;
            card.NormalizedPosition = Vector2.zero;
            receiver.AddToHand(card);

            IncrementVersion();
            return true;
        }

        public bool TryMovePlayAreaCardToDiscard(string actorPlayerId, string publicInstanceId, out TableCard card)
        {
            card = null;
            if (FindPlayerById(actorPlayerId) == null)
            {
                return false;
            }

            card = FindCardInList(_playArea, publicInstanceId);
            if (card == null)
            {
                return false;
            }

            _playArea.Remove(card);
            PlaceInDiscard(card);

            IncrementVersion();
            return true;
        }

        public int ClearPlayAreaToDiscard(string actorPlayerId)
        {
            if (FindPlayerById(actorPlayerId) == null || _playArea.Count == 0)
            {
                return 0;
            }

            // Preserve table stacking order when sweeping cards into the discard pile.
            _playArea.Sort((a, b) => a.ZIndex.CompareTo(b.ZIndex));
            int movedCount = _playArea.Count;
            for (int i = 0; i < movedCount; i++)
            {
                PlaceInDiscard(_playArea[i]);
            }

            _playArea.Clear();
            IncrementVersion();
            return movedCount;
        }

        public bool TryShuffleDiscardPile(string actorPlayerId)
        {
            if (FindPlayerById(actorPlayerId) == null || _discardPile.Count < 2)
            {
                return false;
            }

            for (int i = _discardPile.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                TableCard tmp = _discardPile[i];
                _discardPile[i] = _discardPile[j];
                _discardPile[j] = tmp;
            }

            IncrementVersion();
            return true;
        }

        public bool TryReturnPlayAreaCardToDeck(string actorPlayerId, string publicInstanceId, bool toBottom)
        {
            if (FindPlayerById(actorPlayerId) == null)
            {
                return false;
            }

            TableCard card = FindCardInList(_playArea, publicInstanceId);
            if (card == null)
            {
                return false;
            }

            _playArea.Remove(card);
            ReturnCardToDeck(card, toBottom);

            IncrementVersion();
            return true;
        }

        public bool TryTakeTopDiscardToHand(string receivingPlayerId, out TableCard card)
        {
            card = null;
            PlayerState receiver = FindPlayerById(receivingPlayerId);
            if (receiver == null || _discardPile.Count == 0)
            {
                return false;
            }

            int topIndex = _discardPile.Count - 1;
            card = _discardPile[topIndex];
            _discardPile.RemoveAt(topIndex);

            AssignToHand(card, receiver);
            IncrementVersion();
            return true;
        }

        public bool TryTakeDiscardCardToHand(string receivingPlayerId, string publicInstanceId, out TableCard card)
        {
            card = null;
            PlayerState receiver = FindPlayerById(receivingPlayerId);
            if (receiver == null)
            {
                return false;
            }

            card = FindCardInList(_discardPile, publicInstanceId);
            if (card == null)
            {
                return false;
            }

            _discardPile.Remove(card);
            AssignToHand(card, receiver);

            IncrementVersion();
            return true;
        }

        public bool TryTakeTopDiscardToPlayArea(string actorPlayerId, Vector2 canonicalPosition, out TableCard card)
        {
            card = null;
            if (FindPlayerById(actorPlayerId) == null || _discardPile.Count == 0)
            {
                return false;
            }

            int topIndex = _discardPile.Count - 1;
            card = _discardPile[topIndex];
            _discardPile.RemoveAt(topIndex);

            PlaceInPlayArea(card, canonicalPosition, true);
            IncrementVersion();
            return true;
        }

        public bool SetDiscardBrowsing(string playerId, bool isBrowsing)
        {
            if (FindPlayerById(playerId) == null)
            {
                return false;
            }

            bool changed = isBrowsing
                ? _activeDiscardViewers.Add(playerId)
                : _activeDiscardViewers.Remove(playerId);

            if (changed)
            {
                IncrementVersion();
            }

            return changed;
        }

        public void ShuffleDeck()
        {
            Deck.Shuffle(_random);
            ShuffleSequence++;
            IncrementVersion();
        }

        public void GatherAndShuffle()
        {
            var allCards = new List<CardData>(_cardsById.Count);

            for (int i = 0; i < _players.Count; i++)
            {
                _players[i].DrainHand();
            }

            _playArea.Clear();
            _discardPile.Clear();
            _activeDiscardViewers.Clear();
            _pendingRequests.Clear();
            _nextZIndex = 1;

            foreach (TableCard tableCard in _cardsById.Values)
            {
                tableCard.Location = CardLocation.Deck;
                tableCard.OwnerPlayerId = null;
                tableCard.IsFaceUp = false;
                tableCard.NormalizedPosition = Vector2.zero;
                tableCard.ZIndex = 0;
                // Regenerate opaque IDs so card identities cannot be correlated across rounds.
                tableCard.PublicInstanceId = GenerateOpaqueId();
                allCards.Add(tableCard.Card);
            }

            Deck.ReplaceAll(allCards);
            Deck.Shuffle(_random);

            ShuffleSequence++;
            IncrementVersion();
        }

        public bool TryCreateRandomCardRequest(string requesterPlayerId, string targetPlayerId, out PendingCardRequest request)
        {
            request = null;

            if (requesterPlayerId == targetPlayerId)
            {
                return false;
            }

            PlayerState requester = FindPlayerById(requesterPlayerId);
            PlayerState target = FindPlayerById(targetPlayerId);
            if (requester == null || target == null || target.Hand.Count == 0)
            {
                return false;
            }

            request = new PendingCardRequest(Guid.NewGuid().ToString("N"), requesterPlayerId, targetPlayerId);
            _pendingRequests.Add(request);
            IncrementVersion();
            return true;
        }

        public bool TryRespondToRandomCardRequest(
            string targetPlayerId,
            string requestId,
            bool accept,
            out TableCard transferredCard)
        {
            transferredCard = null;
            PendingCardRequest request = FindPendingRequest(requestId);
            if (request == null || request.TargetPlayerId != targetPlayerId)
            {
                return false;
            }

            _pendingRequests.Remove(request);

            if (accept)
            {
                PlayerState target = FindPlayerById(request.TargetPlayerId);
                PlayerState requester = FindPlayerById(request.RequesterPlayerId);
                if (target != null && requester != null && target.Hand.Count > 0)
                {
                    int index = _random.Next(target.Hand.Count);
                    transferredCard = target.Hand[index];
                    target.RemoveFromHand(transferredCard);
                    AssignToHand(transferredCard, requester);
                }
            }

            IncrementVersion();
            return true;
        }

        public bool RemovePlayerAndDropHandFaceDown(string playerId, out List<TableCard> droppedCards)
        {
            droppedCards = new List<TableCard>();
            PlayerState player = FindPlayerById(playerId);
            if (player == null)
            {
                return false;
            }

            Vector2 seatAnchor = SeatLayoutMath.GetCanonicalSeatAnchor(player.SeatIndex, Math.Max(2, _players.Count), 0.55f);
            List<TableCard> handCards = player.DrainHand();

            for (int i = 0; i < handCards.Count; i++)
            {
                float offset = (i - ((handCards.Count - 1) * 0.5f)) * 0.04f;
                Vector2 dropPos = ClampCanonicalPosition(seatAnchor + new Vector2(offset, 0f));
                PlaceInPlayArea(handCards[i], dropPos, false);
                droppedCards.Add(handCards[i]);
            }

            _activeDiscardViewers.Remove(playerId);
            _pendingRequests.RemoveAll(r => r.RequesterPlayerId == playerId || r.TargetPlayerId == playerId);
            _players.Remove(player);

            IncrementVersion();
            return true;
        }

        private void PlaceInPlayArea(TableCard card, Vector2 canonicalPosition, bool faceUp)
        {
            card.Location = CardLocation.PlayArea;
            card.OwnerPlayerId = null;
            card.IsFaceUp = faceUp;
            card.NormalizedPosition = ClampCanonicalPosition(canonicalPosition);
            card.ZIndex = _nextZIndex++;
            _playArea.Add(card);
        }

        private void PlaceInDiscard(TableCard card)
        {
            card.Location = CardLocation.Discard;
            card.OwnerPlayerId = null;
            card.IsFaceUp = true;
            card.NormalizedPosition = Vector2.zero;
            card.ZIndex = _nextZIndex++;
            _discardPile.Add(card);
        }

        private void ReturnCardToDeck(TableCard card, bool toBottom)
        {
            card.Location = CardLocation.Deck;
            card.OwnerPlayerId = null;
            card.IsFaceUp = false;
            card.NormalizedPosition = Vector2.zero;
            card.ZIndex = 0;
            // Regenerate opaque ID so returning to the deck breaks identity correlation.
            card.PublicInstanceId = GenerateOpaqueId();

            if (toBottom)
            {
                Deck.ReturnToBottom(card.Card);
            }
            else
            {
                Deck.ReturnToTop(card.Card);
            }
        }

        private static void AssignToHand(TableCard card, PlayerState receiver)
        {
            card.Location = CardLocation.Hand;
            card.OwnerPlayerId = receiver.PlayerId;
            card.IsFaceUp = false;
            card.NormalizedPosition = Vector2.zero;
            receiver.AddToHand(card);
        }

        private int FindNextOpenSeatIndex()
        {
            for (int seat = 0; seat < MaxPlayers; seat++)
            {
                if (FindPlayerBySeat(seat) == null)
                {
                    return seat;
                }
            }

            throw new InvalidOperationException("No open seat available.");
        }

        private PendingCardRequest FindPendingRequest(string requestId)
        {
            for (int i = 0; i < _pendingRequests.Count; i++)
            {
                if (_pendingRequests[i].RequestId == requestId)
                {
                    return _pendingRequests[i];
                }
            }

            return null;
        }

        private static TableCard FindCardInList(List<TableCard> list, string publicInstanceId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].PublicInstanceId == publicInstanceId)
                {
                    return list[i];
                }
            }

            return null;
        }

        private static Vector2 ClampCanonicalPosition(Vector2 position)
        {
            return new Vector2(
                Mathf.Clamp(position.x, -0.95f, 0.95f),
                Mathf.Clamp(position.y, -0.95f, 0.95f));
        }

        private static string GenerateOpaqueId()
        {
            return Guid.NewGuid().ToString("N");
        }

        private void IncrementVersion()
        {
            StateVersion++;
        }
    }
}
