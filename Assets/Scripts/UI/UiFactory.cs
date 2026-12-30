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
            // Glossy candy-style mobile button with chunky 3D bottom lip & top sheen.
            Color lipColor = Color.Lerp(background, Color.black, 0.30f);
            Image lip = CreatePanel(name, parent, lipColor, true);
            var button = lip.gameObject.AddComponent<Button>();

            Image face = CreatePanel("Face", lip.transform, background, true);
            Stretch(face.rectTransform, 0f, 8f, 0f, 0f);
            face.raycastTarget = false;

            Image gloss = CreatePanel("Gloss", face.transform, new Color(1f, 1f, 1f, 0.24f), true);
            gloss.rectTransform.anchorMin = new Vector2(0.03f, 0.54f);
            gloss.rectTransform.anchorMax = new Vector2(0.97f, 0.94f);
            gloss.rectTransform.offsetMin = Vector2.zero;
            gloss.rectTransform.offsetMax = Vector2.zero;
            gloss.raycastTarget = false;

            button.targetGraphic = face;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.50f);
            button.colors = colors;

            Text text = CreateText("Label", face.transform, label, fontSize, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(text.rectTransform, 10f, 2f, 10f, 2f);

            return button;
        }

        public static Button CreateIconButton(
            string name,
            Transform parent,
            Sprite iconSprite,
            Color background,
            Color iconColor,
            float iconPadding = 12f)
        {
            Color lipColor = Color.Lerp(background, Color.black, 0.30f);
            Image lip = CreatePanel(name, parent, lipColor, true);
            var button = lip.gameObject.AddComponent<Button>();

            Image face = CreatePanel("Face", lip.transform, background, true);
            Stretch(face.rectTransform, 0f, 7f, 0f, 0f);
            face.raycastTarget = false;

            Image gloss = CreatePanel("Gloss", face.transform, new Color(1f, 1f, 1f, 0.24f), true);
            gloss.rectTransform.anchorMin = new Vector2(0.05f, 0.54f);
            gloss.rectTransform.anchorMax = new Vector2(0.95f, 0.94f);
            gloss.rectTransform.offsetMin = Vector2.zero;
            gloss.rectTransform.offsetMax = Vector2.zero;
            gloss.raycastTarget = false;

            button.targetGraphic = face;

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.50f);
            button.colors = colors;

            RectTransform iconRt = CreateRect("Icon", face.transform);
            Stretch(iconRt, iconPadding, iconPadding, iconPadding, iconPadding);
            var iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.color = iconColor;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            return button;
        }

        public static void AddCrispOutline(Graphic graphic, Color outlineColor, float thickness = 2.5f)
        {
            if (graphic == null)
            {
                return;
            }

            // Two stacked outlines (diagonal + cardinal) produce a solid 360-degree stroke around digits.
            var diag = graphic.gameObject.AddComponent<Outline>();
            diag.effectColor = outlineColor;
            diag.effectDistance = new Vector2(thickness, -thickness);

            var horiz = graphic.gameObject.AddComponent<Outline>();
            horiz.effectColor = outlineColor;
            horiz.effectDistance = new Vector2(thickness, 0f);

            var vert = graphic.gameObject.AddComponent<Outline>();
            vert.effectColor = outlineColor;
            vert.effectDistance = new Vector2(0f, thickness);
        }

        public static void SetButtonPalette(Button button, Color background, Color textColor, string labelText = null)
        {
            if (button == null)
            {
                return;
            }

            Image lip = button.GetComponent<Image>();
            if (lip != null)
            {
                lip.color = Color.Lerp(background, Color.black, 0.30f);
            }

            Transform faceTransform = button.transform.Find("Face");
            if (faceTransform != null)
            {
                Image face = faceTransform.GetComponent<Image>();
                if (face != null)
                {
                    face.color = background;
                }
            }
            else if (lip != null)
            {
                lip.color = background;
            }

            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.color = textColor;
                if (labelText != null)
                {
                    label.text = labelText;
                }
            }
        }

        public static Image CreateElevatedCard(string name, Transform parent, Color surfaceColor, Color lipColor, float lipHeight = 10f)
        {
            Image shadow = CreatePanel(name, parent, lipColor, true);
            Image face = CreatePanel("Surface", shadow.transform, surfaceColor, true);
            Stretch(face.rectTransform, 0f, lipHeight, 0f, 0f);
            return face;
        }

        public static InputField CreateInputField(
            string name,
            Transform parent,
            string placeholderText,
            string initialValue,
            int characterLimit = 16,
            int fontSize = 26)
        {
            Image border = CreatePanel(name, parent, AppTheme.InsetBorder, true);
            Image panel = CreatePanel("InputBg", border.transform, AppTheme.InsetLight, true);
            Stretch(panel.rectTransform, 3f, 3f, 3f, 3f);

            var input = border.gameObject.AddComponent<InputField>();
            input.targetGraphic = panel;
            input.characterLimit = characterLimit;

            Text placeholder = CreateText("Placeholder", panel.transform, placeholderText, fontSize, AppTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Italic);
            Stretch(placeholder.rectTransform, 20f, 4f, 20f, 4f);

            Text text = CreateText("Text", panel.transform, initialValue ?? string.Empty, fontSize, AppTheme.InkDark, TextAnchor.MiddleLeft, FontStyle.Bold);
            Stretch(text.rectTransform, 20f, 4f, 20f, 4f);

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
                ? AppTheme.SuitJoker
                : (isRed ? AppTheme.SuitRed : AppTheme.SuitBlack);

            string rankLabel = CardData.GetRankLabel(cardData.Rank);
            int cornerSize = Mathf.Max(14, Mathf.RoundToInt(size.y * 0.17f));
            float indexColumnX = size.x * 0.19f;
            float topInsetY = size.y * 0.055f;

            // Classic playing-card corner index: Rank + small Suit stacked vertically on the top-left
            // so tightly fanned cards never clip the suit symbol behind their right neighbor.
            Text topRank = CreateText("TopRank", rt, rankLabel, cornerSize, ink, TextAnchor.UpperCenter, FontStyle.Bold);
            topRank.rectTransform.anchorMin = new Vector2(0f, 1f);
            topRank.rectTransform.anchorMax = new Vector2(0f, 1f);
            topRank.rectTransform.pivot = new Vector2(0.5f, 1f);
            topRank.rectTransform.anchoredPosition = new Vector2(indexColumnX, -topInsetY);
            topRank.rectTransform.sizeDelta = new Vector2(size.x * 0.36f, cornerSize * 1.3f);

            RectTransform topSuitRt = CreateRect("TopSuit", rt);
            var topSuitImg = topSuitRt.gameObject.AddComponent<Image>();
            topSuitImg.sprite = ProceduralCardSprites.GetSuitSprite(cardData.Suit);
            topSuitImg.color = ink;
            topSuitImg.raycastTarget = false;
            topSuitRt.anchorMin = new Vector2(0f, 1f);
            topSuitRt.anchorMax = new Vector2(0f, 1f);
            topSuitRt.pivot = new Vector2(0.5f, 1f);
            float smallSuit = size.x * 0.21f;
            topSuitRt.sizeDelta = new Vector2(smallSuit, smallSuit);
            topSuitRt.anchoredPosition = new Vector2(indexColumnX, -(topInsetY + (cornerSize * 1.12f)));

            RectTransform centerSuitRt = CreateRect("CenterSuit", rt);
            var centerSuitImg = centerSuitRt.gameObject.AddComponent<Image>();
            centerSuitImg.sprite = ProceduralCardSprites.GetSuitSprite(cardData.Suit);
            centerSuitImg.color = ink;
            centerSuitImg.raycastTarget = false;
            centerSuitRt.anchorMin = new Vector2(0.54f, 0.41f);
            centerSuitRt.anchorMax = new Vector2(0.54f, 0.41f);
            centerSuitRt.pivot = new Vector2(0.5f, 0.5f);
            float bigSuit = size.x * 0.44f;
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
