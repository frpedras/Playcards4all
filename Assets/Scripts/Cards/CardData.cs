using System;

namespace Playcards4all.Cards
{
    [Serializable]
    public sealed class CardData
    {
        // Internal host-side identifier. Never transmit to clients for hidden cards.
        public int CardId { get; }
        public Suit Suit { get; }
        public Rank Rank { get; }

        public bool IsJoker => Suit == Suit.Joker || Rank == Rank.Joker;

        public CardData(int cardId, Suit suit, Rank rank)
        {
            CardId = cardId;
            Suit = suit;
            Rank = rank;
        }

        public string GetDisplayLabel()
        {
            if (IsJoker)
            {
                return "JK";
            }

            return $"{GetRankLabel(Rank)}{GetSuitSymbol(Suit)}";
        }

        public static string GetRankLabel(Rank rank)
        {
            switch (rank)
            {
                case Rank.Ace: return "A";
                case Rank.Jack: return "J";
                case Rank.Queen: return "Q";
                case Rank.King: return "K";
                case Rank.Joker: return "JK";
                default: return ((int)rank).ToString();
            }
        }

        public static string GetSuitSymbol(Suit suit)
        {
            switch (suit)
            {
                case Suit.Clubs: return "♣";
                case Suit.Diamonds: return "♦";
                case Suit.Hearts: return "♥";
                case Suit.Spades: return "♠";
                default: return "";
            }
        }

        public override string ToString()
        {
            return GetDisplayLabel();
        }
    }
}
