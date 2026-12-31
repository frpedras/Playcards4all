using System.Collections.Generic;
using Playcards4all.Cards;
using UnityEngine;

namespace Playcards4all.UI
{
    public static class ProceduralCardSprites
    {
        private static Sprite _cardFace;
        private static Sprite _cardBack;
        private static Sprite _roundedPanel;
        private static Sprite _skyBackdrop;
        private static Sprite _infoIcon;
        private static Sprite _leaveIcon;
        private static Sprite _bottomHandShadow;
        private static Sprite _circleDot;
        private static Sprite _feltMat;
        private static Sprite _roundedOutline;
        private static Sprite _holdRing;
        private static Sprite _playersIcon;
        private static readonly Dictionary<Suit, Sprite> _suitSprites = new Dictionary<Suit, Sprite>();

        public static Sprite CardFace
        {
            get
            {
                if (_cardFace == null)
                {
                    _cardFace = CreateRoundedRectSprite(128, 176, 20f, Color.white, new Color(0.68f, 0.76f, 0.86f, 1f), 4.5f);
                }

                return _cardFace;
            }
        }

        public static Sprite SkyBackdrop
        {
            get
            {
                if (_skyBackdrop == null)
                {
                    _skyBackdrop = CreateStripedBackdropSprite(256, 256, AppTheme.SkyBlue, AppTheme.SkyStripe);
                }

                return _skyBackdrop;
            }
        }

        public static Sprite CardBack
        {
            get
            {
                if (_cardBack == null)
                {
                    _cardBack = CreateCardBackSprite(128, 176, 18f);
                }

                return _cardBack;
            }
        }

        public static Sprite RoundedPanel
        {
            get
            {
                if (_roundedPanel == null)
                {
                    _roundedPanel = CreateRoundedRectSprite(64, 64, 14f, Color.white, Color.clear, 0f);
                }

                return _roundedPanel;
            }
        }

        public static Sprite InfoIcon
        {
            get
            {
                if (_infoIcon == null)
                {
                    _infoIcon = CreateInfoIconSprite(96);
                }

                return _infoIcon;
            }
        }

        public static Sprite LeaveIcon
        {
            get
            {
                if (_leaveIcon == null)
                {
                    _leaveIcon = CreateLeaveIconSprite(96);
                }

                return _leaveIcon;
            }
        }

        public static Sprite BottomHandShadow
        {
            get
            {
                if (_bottomHandShadow == null)
                {
                    _bottomHandShadow = CreateBottomHandShadowSprite(256, 128);
                }

                return _bottomHandShadow;
            }
        }

        public static Sprite CircleDot
        {
            get
            {
                if (_circleDot == null)
                {
                    _circleDot = CreateCircleSprite(48);
                }

                return _circleDot;
            }
        }

        public static Sprite FeltMat
        {
            get
            {
                if (_feltMat == null)
                {
                    _feltMat = CreateFeltMatSprite(256, 256, 18f);
                }

                return _feltMat;
            }
        }

        public static Sprite RoundedOutline
        {
            get
            {
                if (_roundedOutline == null)
                {
                    _roundedOutline = CreateHollowRoundedBorderSprite(96, 96, 16f, 3f);
                }

                return _roundedOutline;
            }
        }

        public static Sprite HoldRing
        {
            get
            {
                if (_holdRing == null)
                {
                    _holdRing = CreateRingSprite(96, 0.76f, 0.14f);
                }

                return _holdRing;
            }
        }

        public static Sprite PlayersIcon
        {
            get
            {
                if (_playersIcon == null)
                {
                    _playersIcon = CreatePlayersIconSprite(96);
                }

                return _playersIcon;
            }
        }

        public static Sprite GetSuitSprite(Suit suit)
        {
            if (_suitSprites.TryGetValue(suit, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite created = CreateSuitSprite(suit, 64);
            _suitSprites[suit] = created;
            return created;
        }

        private static Sprite CreateRoundedRectSprite(int width, int height, float radius, Color fill, Color border, float borderThickness)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float d = SignedDistanceRoundedRect(x + 0.5f - halfW, y + 0.5f - halfH, halfW - 1f, halfH - 1f, radius);
                    float alpha = Mathf.Clamp01(0.5f - d);

                    Color c = fill;
                    if (borderThickness > 0f && d > -borderThickness)
                    {
                        float borderT = Mathf.Clamp01((d + borderThickness + 0.5f));
                        c = Color.Lerp(fill, border, borderT);
                    }

                    c.a *= alpha;
                    pixels[(y * width) + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int borderSlice = Mathf.CeilToInt(radius + borderThickness + 1f);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(borderSlice, borderSlice, borderSlice, borderSlice));
        }

        private static Sprite CreateCardBackSprite(int width, int height, float radius)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            var pixels = new Color32[width * height];

            Color outerWhite = Color.white;
            Color royalBlue = new Color(0.11f, 0.48f, 0.92f, 1f);
            Color skyCyan = new Color(0.24f, 0.68f, 0.98f, 1f);
            Color gold = new Color(1.00f, 0.82f, 0.16f, 1f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f - halfW;
                    float py = y + 0.5f - halfH;
                    float outerD = SignedDistanceRoundedRect(px, py, halfW - 1f, halfH - 1f, radius);
                    float alpha = Mathf.Clamp01(0.5f - outerD);

                    float innerD = SignedDistanceRoundedRect(px, py, halfW - 10f, halfH - 10f, Mathf.Max(4f, radius - 7f));
                    Color c = outerWhite;

                    if (innerD < 0f)
                    {
                        // Playful diagonal arcade stripe + diamond motif.
                        bool stripe = (((x + y) / 16) % 2) == 0;
                        c = stripe ? royalBlue : skyCyan;

                        float centerDiamond = (Mathf.Abs(px) * 1.15f + Mathf.Abs(py)) - 22f;
                        if (centerDiamond < 0f)
                        {
                            c = centerDiamond > -4f ? outerWhite : gold;
                        }

                        if (innerD > -3.5f)
                        {
                            c = gold;
                        }
                    }

                    c.a *= alpha;
                    pixels[(y * width) + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateStripedBackdropSprite(int width, int height, Color baseColor, Color stripeColor)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int band = ((x + y) / 32) % 2;
                    pixels[(y * width) + x] = band == 0 ? baseColor : stripeColor;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateSuitSprite(Suit suit, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;
                    float coverage = EvaluateSuitMask(suit, nx, ny);
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, coverage);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float EvaluateSuitMask(Suit suit, float x, float y)
        {
            float d = 1f;
            switch (suit)
            {
                case Suit.Diamonds:
                    d = (Mathf.Abs(x) * 1.32f + Mathf.Abs(y)) - 0.82f;
                    break;

                case Suit.Hearts:
                    float hx = Mathf.Abs(x);
                    float leftLobe = Vector2.Distance(new Vector2(hx, y), new Vector2(0.32f, 0.25f)) - 0.37f;
                    float lowerPoint = (hx * 1.1f - y) - 0.72f;
                    d = y > 0.05f ? leftLobe : Mathf.Max(lowerPoint, hx - 0.68f);
                    if (y < 0.26f && y > -0.78f && hx < 0.68f)
                    {
                        float tri = (hx * 1.05f - y) - 0.74f;
                        d = Mathf.Min(d, tri);
                    }
                    break;

                case Suit.Spades:
                    float sx = Mathf.Abs(x);
                    float top = (sx * 1.08f + y) - 0.78f;
                    float lobes = Vector2.Distance(new Vector2(sx, y), new Vector2(0.31f, -0.14f)) - 0.35f;
                    float blade = y > -0.14f ? Mathf.Max(top, sx - 0.68f) : lobes;
                    float stem = SignedDistanceRoundedRect(x, y + 0.56f, 0.14f, 0.26f, 0.05f);
                    if (y < -0.5f && sx < 0.28f)
                    {
                        float flare = (sx * 1.2f - (y + 0.65f)) - 0.26f;
                        stem = Mathf.Min(stem, flare);
                    }
                    d = Mathf.Min(blade, stem);
                    break;

                case Suit.Clubs:
                    float topLobe = Vector2.Distance(new Vector2(x, y), new Vector2(0f, 0.38f)) - 0.33f;
                    float lLobe = Vector2.Distance(new Vector2(x, y), new Vector2(-0.35f, -0.06f)) - 0.32f;
                    float rLobe = Vector2.Distance(new Vector2(x, y), new Vector2(0.35f, -0.06f)) - 0.32f;
                    float cStem = SignedDistanceRoundedRect(x, y + 0.52f, 0.13f, 0.28f, 0.04f);
                    d = Mathf.Min(Mathf.Min(topLobe, lLobe), Mathf.Min(rLobe, cStem));
                    break;

                case Suit.Joker:
                    float r = Mathf.Sqrt((x * x) + (y * y));
                    float a = Mathf.Atan2(y, x);
                    float star = 0.52f + (0.28f * Mathf.Cos(a * 5f + Mathf.PI * 0.5f));
                    d = r - star;
                    break;
            }

            return Mathf.Clamp01(0.5f - (d / 0.06f));
        }

        private static Sprite CreateInfoIconSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;

                    float ring = Mathf.Abs(Mathf.Sqrt((nx * nx) + (ny * ny)) - 0.74f) - 0.11f;
                    float dot = Vector2.Distance(new Vector2(nx, ny), new Vector2(0f, 0.34f)) - 0.125f;
                    float stem = SignedDistanceRoundedRect(nx, ny + 0.14f, 0.105f, 0.30f, 0.06f);
                    float d = Mathf.Min(ring, Mathf.Min(dot, stem));

                    float alpha = Mathf.Clamp01(0.5f - (d / 0.05f));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateLeaveIconSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            Vector2 arrowTip = new Vector2(0.74f, 0f);
            Vector2 arrowTop = new Vector2(0.32f, 0.38f);
            Vector2 arrowBot = new Vector2(0.32f, -0.38f);
            Vector2 shaftStart = new Vector2(-0.18f, 0f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;
                    var p = new Vector2(nx, ny);

                    // Left door frame (C-bracket).
                    float leftBar = SignedDistanceRoundedRect(nx + 0.62f, ny, 0.11f, 0.68f, 0.06f);
                    float topBar = SignedDistanceRoundedRect(nx + 0.35f, ny - 0.57f, 0.37f, 0.11f, 0.06f);
                    float botBar = SignedDistanceRoundedRect(nx + 0.35f, ny + 0.57f, 0.37f, 0.11f, 0.06f);

                    // Right-pointing exit arrow.
                    float shaft = SignedDistanceSegment(p, shaftStart, arrowTip) - 0.105f;
                    float headTop = SignedDistanceSegment(p, arrowTop, arrowTip) - 0.105f;
                    float headBot = SignedDistanceSegment(p, arrowBot, arrowTip) - 0.105f;

                    float door = Mathf.Min(leftBar, Mathf.Min(topBar, botBar));
                    float arrow = Mathf.Min(shaft, Mathf.Min(headTop, headBot));
                    float d = Mathf.Min(door, arrow);

                    float alpha = Mathf.Clamp01(0.5f - (d / 0.05f));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateFeltMatSprite(int width, int height, float radius)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            var pixels = new Color32[width * height];

            Color centerFelt = new Color(0.18f, 0.79f, 0.49f, 1f);
            Color edgeFelt = new Color(0.09f, 0.58f, 0.35f, 1f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f - halfW;
                    float py = y + 0.5f - halfH;
                    float d = SignedDistanceRoundedRect(px, py, halfW - 1f, halfH - 1f, radius);
                    float alpha = Mathf.Clamp01(0.5f - d);

                    float nx = px / halfW;
                    float ny = py / halfH;
                    float radial = Mathf.Clamp01(Mathf.Sqrt((nx * nx) + (ny * ny)) * 0.86f);
                    Color c = Color.Lerp(centerFelt, edgeFelt, radial * radial);

                    // Subtle recessed shadow along the inner rim of the mat.
                    if (d > -9f)
                    {
                        float rimT = Mathf.Clamp01((d + 9f) / 9f);
                        c = Color.Lerp(c, new Color(0.03f, 0.32f, 0.18f, 1f), rimT * 0.40f);
                    }

                    // Fine woven felt micro-grain.
                    uint hash = (uint)((x * 374761393) + (y * 668265263));
                    hash = (hash ^ (hash >> 13)) * 1274126177;
                    float grain = (((hash & 255) / 255f) - 0.5f) * 0.028f;
                    c.r = Mathf.Clamp01(c.r + grain);
                    c.g = Mathf.Clamp01(c.g + grain);
                    c.b = Mathf.Clamp01(c.b + grain);
                    c.a = alpha;

                    pixels[(y * width) + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateHollowRoundedBorderSprite(int width, int height, float radius, float thickness)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float d = SignedDistanceRoundedRect(x + 0.5f - halfW, y + 0.5f - halfH, halfW - 2f, halfH - 2f, radius);
                    float ring = Mathf.Abs(d + (thickness * 0.5f)) - (thickness * 0.5f);
                    float alpha = Mathf.Clamp01(0.5f - ring);
                    pixels[(y * width) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int borderSlice = Mathf.CeilToInt(radius + thickness + 2f);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(borderSlice, borderSlice, borderSlice, borderSlice));
        }

        private static Sprite CreatePlayersIconSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;

                    // Front player silhouette.
                    float head1 = Vector2.Distance(new Vector2(nx, ny), new Vector2(-0.18f, 0.36f)) - 0.27f;
                    float body1 = Mathf.Max(
                        SignedDistanceRoundedRect(nx + 0.18f, ny + 0.42f, 0.44f, 0.38f, 0.34f),
                        -0.68f - ny);

                    // Second player silhouette peeking behind on the right.
                    float head2 = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.42f, 0.30f)) - 0.21f;
                    float body2 = Mathf.Max(
                        SignedDistanceRoundedRect(nx - 0.42f, ny + 0.40f, 0.34f, 0.30f, 0.26f),
                        -0.68f - ny);

                    float p1 = Mathf.Min(head1, body1);
                    float p2 = Mathf.Min(head2, body2);
                    float d = Mathf.Min(p1, p2);

                    float alpha = Mathf.Clamp01(0.5f - (d / 0.05f));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateRingSprite(int size, float radius, float halfStroke)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;
                    float r = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float d = Mathf.Abs(r - radius) - halfStroke;
                    float alpha = Mathf.Clamp01(0.5f - (d / 0.05f));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (((x + 0.5f) / size) * 2f) - 1f;
                    float ny = (((y + 0.5f) / size) * 2f) - 1f;
                    float d = Mathf.Sqrt((nx * nx) + (ny * ny)) - 0.86f;
                    float alpha = Mathf.Clamp01(0.5f - (d / 0.08f));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateBottomHandShadowSprite(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float cx = (u - 0.5f) * 2f;

                    // Strong arched shadow echoing the hand fan so empty hand space feels grounded.
                    float archTop = 1.0f - (0.22f * cx * cx);
                    float t = Mathf.Clamp01(v / archTop);
                    float fade = Mathf.Pow(1f - t, 1.35f);
                    float alpha = fade * (0.78f + (0.08f * cx * cx));

                    pixels[(y * width) + x] = new Color(0.01f, 0.08f, 0.20f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SignedDistanceSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 0.0001f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - (ba * h)).magnitude;
        }

        private static float SignedDistanceRoundedRect(float px, float py, float halfW, float halfH, float radius)
        {
            float qx = Mathf.Abs(px) - halfW + radius;
            float qy = Mathf.Abs(py) - halfH + radius;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - radius;
        }
    }
}
