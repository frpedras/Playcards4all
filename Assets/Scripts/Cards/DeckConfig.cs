using System;
using System.Collections.Generic;

namespace Playcards4all.Cards
{
    [Serializable]
    public struct DeckConfig
    {
        public bool include8;
        public bool include9;
        public bool include10;
        public int jokerCount;

        public static DeckConfig Default => new DeckConfig
        {
            include8 = false,
            include9 = false,
            include10 = false,
            jokerCount = 0
        };

        public int ClampedJokerCount => Math.Max(0, Math.Min(2, jokerCount));

        public int ExpectedCardCount
        {
            get
            {
                int ranksPerSuit = 10
                    + (include8 ? 1 : 0)
                    + (include9 ? 1 : 0)
                    + (include10 ? 1 : 0);

                return (ranksPerSuit * 4) + ClampedJokerCount;
            }
        }

        public bool IsRankIncluded(Rank rank)
        {
            if (rank == Rank.Eight) return include8;
            if (rank == Rank.Nine) return include9;
            if (rank == Rank.Ten) return include10;
            if (rank == Rank.Joker) return ClampedJokerCount > 0;
            return true;
        }

        public string ToBadgeLabel()
        {
            var excluded = new List<string>();
            if (!include8) excluded.Add("8");
            if (!include9) excluded.Add("9");
            if (!include10) excluded.Add("10");

            string rankPart = excluded.Count == 0
                ? "All"
                : $"No {string.Join("/", excluded)}";

            int jokers = ClampedJokerCount;
            string jokerPart = jokers > 0 ? $" + {jokers}J" : string.Empty;

            return $"{ExpectedCardCount} ({rankPart}{jokerPart})";
        }
    }
}
