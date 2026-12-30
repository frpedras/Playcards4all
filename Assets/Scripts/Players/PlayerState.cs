using System;
using System.Collections.Generic;
using Playcards4all.Table;

namespace Playcards4all.Players
{
    public sealed class PlayerState
    {
        public const int MinUsernameLength = 1;
        public const int MaxUsernameLength = 16;

        private readonly List<TableCard> _hand = new List<TableCard>();

        public string PlayerId { get; }
        public string Username { get; }
        public int SeatIndex { get; internal set; }
        public bool IsHost { get; }
        public bool IsConnected { get; set; }

        // Secret token used for same-device reconnection (host + owning client only).
        public string SessionToken { get; internal set; }

        // Privacy-safe counter incremented on hand reorder so others see a subtle hand wiggle.
        public int HandMoveCount { get; internal set; }

        public IReadOnlyList<TableCard> Hand => _hand;

        public PlayerState(string playerId, string username, int seatIndex, bool isHost, string sessionToken)
        {
            PlayerId = playerId;
            Username = username;
            SeatIndex = seatIndex;
            IsHost = isHost;
            IsConnected = true;
            SessionToken = sessionToken;
        }

        public static string NormalizeUsername(string rawUsername)
        {
            return (rawUsername ?? string.Empty).Trim();
        }

        public static bool IsValidUsername(string username, out string error)
        {
            string normalized = NormalizeUsername(username);
            if (normalized.Length < MinUsernameLength || normalized.Length > MaxUsernameLength)
            {
                error = $"Username must be {MinUsernameLength}-{MaxUsernameLength} characters.";
                return false;
            }

            error = null;
            return true;
        }

        internal void AddToHand(TableCard card)
        {
            _hand.Add(card);
        }

        internal bool RemoveFromHand(TableCard card)
        {
            return _hand.Remove(card);
        }

        internal TableCard FindCardByPublicId(string publicInstanceId)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].PublicInstanceId == publicInstanceId)
                {
                    return _hand[i];
                }
            }

            return null;
        }

        internal bool ReorderCard(string publicInstanceId, int targetIndex)
        {
            int currentIndex = -1;
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].PublicInstanceId == publicInstanceId)
                {
                    currentIndex = i;
                    break;
                }
            }

            if (currentIndex < 0)
            {
                return false;
            }

            int clampedTarget = Math.Max(0, Math.Min(_hand.Count - 1, targetIndex));
            if (currentIndex == clampedTarget)
            {
                return true;
            }

            TableCard card = _hand[currentIndex];
            _hand.RemoveAt(currentIndex);
            _hand.Insert(clampedTarget, card);
            HandMoveCount++;
            return true;
        }

        internal List<TableCard> DrainHand()
        {
            var drained = new List<TableCard>(_hand);
            _hand.Clear();
            return drained;
        }
    }
}
