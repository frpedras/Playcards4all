using UnityEngine;

namespace Playcards4all.Table
{
    public static class SeatLayoutMath
    {
        public static float GetSeatAngleRadians(int seatIndex, int seatCount)
        {
            int safeCount = Mathf.Max(1, seatCount);
            float step = (Mathf.PI * 2f) / safeCount;
            // Seat 0 starts at the bottom (-90 degrees) and seats advance counter-clockwise.
            return (-Mathf.PI * 0.5f) + (seatIndex * step);
        }

        public static Vector2 GetCanonicalSeatAnchor(int seatIndex, int seatCount, float radius = 0.7f)
        {
            float angle = GetSeatAngleRadians(seatIndex, seatCount);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        public static Vector2 TableToViewer(Vector2 canonicalPosition, int viewerSeatIndex, int seatCount)
        {
            int safeCount = Mathf.Max(1, seatCount);
            float rotation = -viewerSeatIndex * ((Mathf.PI * 2f) / safeCount);
            return Rotate(canonicalPosition, rotation);
        }

        public static Vector2 ViewerToTable(Vector2 viewerPosition, int viewerSeatIndex, int seatCount)
        {
            int safeCount = Mathf.Max(1, seatCount);
            float rotation = viewerSeatIndex * ((Mathf.PI * 2f) / safeCount);
            return Rotate(viewerPosition, rotation);
        }

        private static Vector2 Rotate(Vector2 point, float radians)
        {
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2(
                (point.x * cos) - (point.y * sin),
                (point.x * sin) + (point.y * cos));
        }
    }
}
