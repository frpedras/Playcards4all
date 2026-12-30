using Playcards4all.Cards;
using UnityEngine;

namespace Playcards4all.Table
{
    public sealed class TableCard
    {
        // Authoritative host-only card identity.
        public CardData Card { get; }

        // Opaque non-sequential token for tracking visual instances without leaking identity.
        public string PublicInstanceId { get; internal set; }

        public CardLocation Location { get; internal set; }
        public string OwnerPlayerId { get; internal set; }
        public bool IsFaceUp { get; internal set; }

        // Canonical table-space coordinate rotated per viewer seat so piles stay beside their seat.
        public Vector2 NormalizedPosition { get; internal set; }
        public int ZIndex { get; internal set; }

        public TableCard(CardData card, string publicInstanceId)
        {
            Card = card;
            PublicInstanceId = publicInstanceId;
            Location = CardLocation.Deck;
            OwnerPlayerId = null;
            IsFaceUp = false;
            NormalizedPosition = Vector2.zero;
            ZIndex = 0;
        }
    }
}
