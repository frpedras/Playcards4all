using System;

namespace Playcards4all.Rooms
{
    public static class RoomCodeGenerator
    {
        // Excludes visually ambiguous characters (0, O, 1, I, L) for reading across a table.
        private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        public static string Generate(int length = 4, Random random = null)
        {
            Random rng = random ?? new Random();
            var chars = new char[Math.Max(4, length)];
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = Alphabet[rng.Next(Alphabet.Length)];
            }

            return new string(chars);
        }
    }
}
