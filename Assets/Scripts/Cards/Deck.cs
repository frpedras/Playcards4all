using System;
using System.Collections.Generic;

namespace Playcards4all.Cards
{
    public sealed class Deck
    {
        // Index 0 is the bottom of the deck; Count - 1 is the top for O(1) draw/return-to-top.
        private readonly List<CardData> _cards = new List<CardData>();
        private readonly Random _defaultRandom = new Random();

        public int Count => _cards.Count;
        public bool IsEmpty => _cards.Count == 0;

        public IReadOnlyList<CardData> Cards => _cards;

        public static Deck CreateFromConfig(DeckConfig config)
        {
            var deck = new Deck();
            int nextCardId = 0;

            Suit[] standardSuits =
            {
                Suit.Clubs,
                Suit.Diamonds,
                Suit.Hearts,
                Suit.Spades
            };

            Rank[] standardRanks =
            {
                Rank.Ace,
                Rank.Two,
                Rank.Three,
                Rank.Four,
                Rank.Five,
                Rank.Six,
                Rank.Seven,
                Rank.Eight,
                Rank.Nine,
                Rank.Ten,
                Rank.Jack,
                Rank.Queen,
                Rank.King
            };

            foreach (Suit suit in standardSuits)
            {
                foreach (Rank rank in standardRanks)
                {
                    if (!config.IsRankIncluded(rank))
                    {
                        continue;
                    }

                    deck._cards.Add(new CardData(nextCardId++, suit, rank));
                }
            }

            int jokers = config.ClampedJokerCount;
            for (int i = 0; i < jokers; i++)
            {
                deck._cards.Add(new CardData(nextCardId++, Suit.Joker, Rank.Joker));
            }

            return deck;
        }

        public void Shuffle(Random random = null)
        {
            Random rng = random ?? _defaultRandom;

            for (int i = _cards.Count - 1; i > 0; i--)
            {
                int swapIndex = rng.Next(i + 1);
                CardData temp = _cards[i];
                _cards[i] = _cards[swapIndex];
                _cards[swapIndex] = temp;
            }
        }

        public bool TryDrawTop(out CardData card)
        {
            if (_cards.Count == 0)
            {
                card = null;
                return false;
            }

            int topIndex = _cards.Count - 1;
            card = _cards[topIndex];
            _cards.RemoveAt(topIndex);
            return true;
        }

        public CardData DrawTop()
        {
            if (!TryDrawTop(out CardData card))
            {
                throw new InvalidOperationException("Cannot draw from an empty deck.");
            }

            return card;
        }

        public void ReturnToTop(CardData card)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            _cards.Add(card);
        }

        public void ReturnToBottom(CardData card)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            _cards.Insert(0, card);
        }

        public void ReplaceAll(IEnumerable<CardData> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            _cards.Clear();
            foreach (CardData card in cards)
            {
                if (card == null)
                {
                    throw new ArgumentException("Deck cannot contain null cards.", nameof(cards));
                }

                _cards.Add(card);
            }
        }
    }
}
