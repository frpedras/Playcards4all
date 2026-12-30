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
        private static readonly Dictionary<Suit, Sprite> _suitSprites = new Dictionary<Suit, Sprite>();

        public static Sprite CardFace
        {
            get
            {
                if (_cardFace == null)
                {
                    _cardFace = CreateRoundedRectSprite(128, 176, 18f, Color.white, new Color(0.80f, 0.82f, 0.86f, 1f), 4f);
                }

                return _cardFace;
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

            Color outerWhite = new Color(0.95f, 0.96f, 0.98f, 1f);
            Color navy = new Color(0.11f, 0.22f, 0.42f, 1f);
            Color accent = new Color(0.18f, 0.34f, 0.60f, 1f);
            Color gold = new Color(0.84f, 0.72f, 0.42f, 1f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f - halfW;
                    float py = y + 0.5f - halfH;
                    float outerD = SignedDistanceRoundedRect(px, py, halfW - 1f, halfH - 1f, radius);
                    float alpha = Mathf.Clamp01(0.5f - outerD);

                    float innerD = SignedDistanceRoundedRect(px, py, halfW - 11f, halfH - 11f, Mathf.Max(4f, radius - 8f));
                    Color c = outerWhite;

                    if (innerD < 0f)
                    {
                        float pattern = Mathf.Sin((x + y) * 0.45f) * Mathf.Sin((x - y) * 0.45f);
                        c = pattern > 0f ? navy : accent;

                        if (innerD > -2.5f)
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
