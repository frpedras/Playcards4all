using UnityEngine;

namespace Playcards4all.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _lastSafeArea;
        private Vector2Int _lastScreenSize;
        private bool _ignoreTopSafeArea;
        private float _landscapePortraitAspect;

        public bool IgnoreTopSafeArea
        {
            get => _ignoreTopSafeArea;
            set
            {
                if (_ignoreTopSafeArea != value)
                {
                    _ignoreTopSafeArea = value;
                    if (_rectTransform != null)
                    {
                        Apply();
                    }
                }
            }
        }

        // When > 0 and the screen is wider than tall (e.g. iPad Landscape), centers a portrait column
        // of width = height * LandscapePortraitAspect so side borders stay clear of the play area.
        public float LandscapePortraitAspect
        {
            get => _landscapePortraitAspect;
            set
            {
                if (!Mathf.Approximately(_landscapePortraitAspect, value))
                {
                    _landscapePortraitAspect = value;
                    if (_rectTransform != null)
                    {
                        Apply();
                    }
                }
            }
        }

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            Apply();
        }

        private void Update()
        {
            if (_lastSafeArea != Screen.safeArea
                || _lastScreenSize.x != Screen.width
                || _lastScreenSize.y != Screen.height)
            {
                Apply();
            }
        }

        public void ForceApply()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }

            Apply();
        }

        private void Apply()
        {
            _lastSafeArea = Screen.safeArea;
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);

            if (Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            float minX = _lastSafeArea.xMin;
            float maxX = _lastSafeArea.xMax;
            float minY = _lastSafeArea.yMin;
            float maxY = _ignoreTopSafeArea ? Screen.height : _lastSafeArea.yMax;

            if (_landscapePortraitAspect > 0f && Screen.width > Screen.height)
            {
                float safeWidth = maxX - minX;
                float safeHeight = maxY - minY;
                float targetWidth = safeHeight * _landscapePortraitAspect;
                if (targetWidth < safeWidth)
                {
                    float margin = (safeWidth - targetWidth) * 0.5f;
                    minX += margin;
                    maxX -= margin;
                }
            }

            _rectTransform.anchorMin = new Vector2(minX / Screen.width, minY / Screen.height);
            _rectTransform.anchorMax = new Vector2(maxX / Screen.width, maxY / Screen.height);
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
