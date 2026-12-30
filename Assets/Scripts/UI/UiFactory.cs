using Playcards4all.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace Playcards4all.UI
{
    public static class UiFactory
    {
        private static Font _font;

        public static Font DefaultFont
        {
            get
            {
                if (_font == null)
                {
                    _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }

                return _font;
            }
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image CreatePanel(string name, Transform parent, Color color, bool rounded = true)
        {
            RectTransform rt = CreateRect(name, parent);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            if (rounded)
            {
                image.sprite = ProceduralCardSprites.RoundedPanel;
                image.type = Image.Type.Sliced;
            }

            return image;
        }

        public static Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleCenter,
            FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = CreateRect(name, parent);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = DefaultFont;
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.raycastTarget = false;
            return text;
        }

        public static Button CreateButton(
            string name,
            Transform parent,
            string label,
            Color background,
            Color textColor,
            int fontSize = 24)
        {
            Image panel = CreatePanel(name, parent, background, true);
            var button = panel.gameObject.AddComponent<Button>();
            button.targetGraphic = panel;

            ColorBlock colors = button.colors;
            colors.highlightedColor = Color.Lerp(background, Color.white, 0.12f);
            colors.pressedColor = Color.Lerp(background, Color.black, 0.18f);
            colors.disabledColor = new Color(background.r, background.g, background.b, 0.45f);
            button.colors = colors;

            Text text = CreateText("Label", panel.transform, label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(text.rectTransform, 10f, 4f, 10f, 4f);

            return button;
        }

        public static InputField CreateInputField(
            string name,
            Transform parent,
            string placeholderText,
            string initialValue,
            int characterLimit = 16,
            int fontSize = 26)
        {
            Image panel = CreatePanel(name, parent, new Color(0.04f, 0.14f, 0.10f, 0.95f), true);
            var input = panel.gameObject.AddComponent<InputField>();
            input.targetGraphic = panel;
            input.characterLimit = characterLimit;

            Text placeholder = CreateText("Placeholder", panel.transform, placeholderText, fontSize, new Color(0.70f, 0.78f, 0.74f, 0.65f), TextAnchor.MiddleLeft, FontStyle.Italic);
            Stretch(placeholder.rectTransform, 20f, 6f, 20f, 6f);

            Text text = CreateText("Text", panel.transform, initialValue ?? string.Empty, fontSize, Color.white, TextAnchor.MiddleLeft, FontStyle.Normal);
            Stretch(text.rectTransform, 20f, 6f, 20f, 6f);

            input.placeholder = placeholder;
            input.textComponent = text;
            input.text = initialValue ?? string.Empty;
            return input;
        }

        public static RectTransform CreateCardView(string name, Transform parent, CardData cardData, bool faceUp, Vector2 size)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.sizeDelta = size;

            var bg = rt.gameObject.AddComponent<Image>();
            bg.preserveAspect = false;

            if (!faceUp || cardData == null)
            {
                bg.sprite = ProceduralCardSprites.CardBack;
                bg.color = Color.white;
                return rt;
            }

            bg.sprite = ProceduralCardSprites.CardFace;
            bg.color = Color.white;
            bg.type = Image.Type.Sliced;

            bool isRed = cardData.Suit == Suit.Hearts || cardData.Suit == Suit.Diamonds;
            Color ink = cardData.IsJoker
                ? new Color(0.55f, 0.18f, 0.65f, 1f)
                : (isRed ? new Color(0.78f, 0.13f, 0.16f, 1f) : new Color(0.11f, 0.13f, 0.17f, 1f));

            string rankLabel = CardData.GetRankLabel(cardData.Rank);
            int cornerSize = Mathf.Max(14, Mathf.RoundToInt(size.y * 0.17f));

            Text topRank = CreateText("TopRank", rt, rankLabel, cornerSize, ink, TextAnchor.UpperLeft, FontStyle.Bold);
            topRank.rectTransform.anchorMin = new Vector2(0f, 1f);
            topRank.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            topRank.rectTransform.pivot = new Vector2(0f, 1f);
            topRank.rectTransform.anchoredPosition = new Vector2(size.x * 0.10f, -size.y * 0.06f);
            topRank.rectTransform.sizeDelta = new Vector2(0f, cornerSize * 1.4f);

            RectTransform topSuitRt = CreateRect("TopSuit", rt);
            var topSuitImg = topSuitRt.gameObject.AddComponent<Image>();
            topSuitImg.sprite = ProceduralCardSprites.GetSuitSprite(cardData.Suit);
            topSuitImg.color = ink;
            topSuitImg.raycastTarget = false;
            topSuitRt.anchorMin = new Vector2(1f, 1f);
            topSuitRt.anchorMax = new Vector2(1f, 1f);
            topSuitRt.pivot = new Vector2(1f, 1f);
            float smallSuit = size.x * 0.24f;
            topSuitRt.sizeDelta = new Vector2(smallSuit, smallSuit);
            topSuitRt.anchoredPosition = new Vector2(-size.x * 0.09f, -size.y * 0.07f);

            RectTransform centerSuitRt = CreateRect("CenterSuit", rt);
            var centerSuitImg = centerSuitRt.gameObject.AddComponent<Image>();
            centerSuitImg.sprite = ProceduralCardSprites.GetSuitSprite(cardData.Suit);
            centerSuitImg.color = ink;
            centerSuitImg.raycastTarget = false;
            centerSuitRt.anchorMin = new Vector2(0.5f, 0.44f);
            centerSuitRt.anchorMax = new Vector2(0.5f, 0.44f);
            centerSuitRt.pivot = new Vector2(0.5f, 0.5f);
            float bigSuit = size.x * 0.48f;
            centerSuitRt.sizeDelta = new Vector2(bigSuit, bigSuit);

            return rt;
        }

        public static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }
    }
}
