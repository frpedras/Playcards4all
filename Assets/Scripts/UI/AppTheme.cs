using UnityEngine;

namespace Playcards4all.UI
{
    // Bright, joyful, high-contrast arcade palette inspired by Mario Kart mobile UI.
    public static class AppTheme
    {
        // Backdrop & table mat.
        public static readonly Color SkyBlue = new Color(0.12f, 0.63f, 0.94f, 1f);
        public static readonly Color SkyStripe = new Color(0.22f, 0.71f, 0.98f, 1f);
        public static readonly Color FeltBright = new Color(0.14f, 0.73f, 0.45f, 1f);
        public static readonly Color FeltBorder = new Color(1.00f, 0.99f, 0.95f, 1f);
        public static readonly Color FeltShadow = new Color(0.05f, 0.34f, 0.56f, 0.45f);

        // Surfaces.
        public static readonly Color CardSurface = new Color(0.99f, 0.995f, 1.00f, 1f);
        public static readonly Color CardSurfaceShadow = new Color(0.72f, 0.80f, 0.89f, 1f);
        public static readonly Color InsetLight = new Color(0.90f, 0.95f, 0.99f, 1f);
        public static readonly Color InsetBorder = new Color(0.75f, 0.84f, 0.93f, 1f);
        public static readonly Color DarkModalSurface = new Color(0.98f, 0.99f, 1.00f, 1f);

        // Primary mode colors (Create = vibrant green, Join = royal sky blue).
        public static readonly Color Green = new Color(0.14f, 0.78f, 0.40f, 1f);
        public static readonly Color GreenDark = new Color(0.07f, 0.53f, 0.26f, 1f);
        public static readonly Color GreenLight = new Color(0.32f, 0.87f, 0.50f, 1f);

        public static readonly Color Blue = new Color(0.13f, 0.58f, 0.96f, 1f);
        public static readonly Color BlueDark = new Color(0.06f, 0.38f, 0.72f, 1f);

        // Accent / action colors.
        public static readonly Color Gold = new Color(1.00f, 0.82f, 0.16f, 1f);
        public static readonly Color GoldDark = new Color(0.84f, 0.58f, 0.02f, 1f);
        public static readonly Color Coral = new Color(1.00f, 0.44f, 0.24f, 1f);
        public static readonly Color CoralDark = new Color(0.76f, 0.24f, 0.10f, 1f);
        public static readonly Color Red = new Color(0.94f, 0.26f, 0.28f, 1f);
        public static readonly Color RedDark = new Color(0.68f, 0.12f, 0.16f, 1f);

        // Neutral / toggle off.
        public static readonly Color Grey = new Color(0.86f, 0.90f, 0.94f, 1f);
        public static readonly Color GreyDark = new Color(0.68f, 0.75f, 0.82f, 1f);

        // Text inks.
        public static readonly Color InkDark = new Color(0.09f, 0.17f, 0.27f, 1f);
        public static readonly Color InkMuted = new Color(0.34f, 0.44f, 0.56f, 1f);
        public static readonly Color InkWhite = Color.white;

        // Playing-card inks.
        public static readonly Color SuitRed = new Color(0.91f, 0.16f, 0.20f, 1f);
        public static readonly Color SuitBlack = new Color(0.11f, 0.14f, 0.20f, 1f);
        public static readonly Color SuitJoker = new Color(0.58f, 0.20f, 0.85f, 1f);
    }
}
