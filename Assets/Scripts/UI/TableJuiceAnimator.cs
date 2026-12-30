using System.Collections.Generic;
using Playcards4all.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace Playcards4all.UI
{
    // Lightweight UI animation runner for flying cards, flips, deck shakes, and seat fan wiggles.
    // All animations run strictly on a non-raycast FX layer so drag/touch input stays responsive.
    public sealed class TableJuiceAnimator : MonoBehaviour
    {
        private sealed class FlyingCardAnim
        {
            public RectTransform Rect;
            public Vector2 StartPos;
            public Vector2 EndPos;
            public float StartAngle;
            public float EndAngle;
            public float ArcHeight;
            public float Elapsed;
            public float Duration;
            public bool FlipAtEnd;
            public CardData RevealCard;
            public bool SwappedToFace;
            public System.Action OnComplete;
        }

        private sealed class ShakeAnim
        {
            public RectTransform Target;
            public Vector3 BaseScale;
            public Quaternion BaseRotation;
            public float Elapsed;
            public float Duration;
            public float ScalePunch;
            public float AngleAmplitude;
        }

        private sealed class FlipAnim
        {
            public RectTransform Target;
            public float Elapsed;
            public float Duration;
        }

        private RectTransform _fxLayer;
        private readonly List<FlyingCardAnim> _flyingCards = new List<FlyingCardAnim>();
        private readonly List<ShakeAnim> _shakes = new List<ShakeAnim>();
        private readonly List<FlipAnim> _flips = new List<FlipAnim>();

        public void Initialize(RectTransform fxLayer)
        {
            _fxLayer = fxLayer;
        }

        public Vector2 GetLocalCenter(RectTransform target)
        {
            if (_fxLayer == null || target == null)
            {
                return Vector2.zero;
            }

            Vector3 worldCenter = target.TransformPoint(target.rect.center);
            return _fxLayer.InverseTransformPoint(worldCenter);
        }

        public void SpawnFlyingCard(
            Vector2 startLocal,
            Vector2 endLocal,
            Vector2 size,
            CardData visibleCard,
            bool startFaceUp,
            float duration = 0.34f,
            float arcHeight = 46f,
            bool flipOnLand = false,
            CardData revealCard = null,
            System.Action onComplete = null)
        {
            if (_fxLayer == null)
            {
                return;
            }

            RectTransform rt = UiFactory.CreateCardView("FxFlyingCard", _fxLayer, startFaceUp ? visibleCard : null, startFaceUp, size);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = startLocal;

            Image img = rt.GetComponent<Image>();
            if (img != null)
            {
                img.raycastTarget = false;
            }

            float dir = endLocal.x >= startLocal.x ? -1f : 1f;
            _flyingCards.Add(new FlyingCardAnim
            {
                Rect = rt,
                StartPos = startLocal,
                EndPos = endLocal,
                StartAngle = dir * 10f,
                EndAngle = 0f,
                ArcHeight = arcHeight,
                Elapsed = 0f,
                Duration = Mathf.Max(0.08f, duration),
                FlipAtEnd = flipOnLand && revealCard != null,
                RevealCard = revealCard,
                SwappedToFace = false,
                OnComplete = onComplete
            });
        }

        public void PlayFlipInPlace(RectTransform target, float duration = 0.24f)
        {
            if (target == null)
            {
                return;
            }

            _flips.Add(new FlipAnim
            {
                Target = target,
                Elapsed = 0f,
                Duration = Mathf.Max(0.10f, duration)
            });
        }

        public void PlayPunchShake(RectTransform target, float scalePunch = 0.14f, float angleAmplitude = 9f, float duration = 0.28f)
        {
            if (target == null)
            {
                return;
            }

            for (int i = 0; i < _shakes.Count; i++)
            {
                if (_shakes[i].Target == target)
                {
                    _shakes[i].Elapsed = 0f;
                    _shakes[i].ScalePunch = Mathf.Max(_shakes[i].ScalePunch, scalePunch);
                    _shakes[i].AngleAmplitude = Mathf.Max(_shakes[i].AngleAmplitude, angleAmplitude);
                    return;
                }
            }

            _shakes.Add(new ShakeAnim
            {
                Target = target,
                BaseScale = target.localScale,
                BaseRotation = target.localRotation,
                Elapsed = 0f,
                Duration = Mathf.Max(0.10f, duration),
                ScalePunch = scalePunch,
                AngleAmplitude = angleAmplitude
            });
        }

        public void ClearAll()
        {
            for (int i = 0; i < _flyingCards.Count; i++)
            {
                if (_flyingCards[i].Rect != null)
                {
                    Destroy(_flyingCards[i].Rect.gameObject);
                }
            }

            _flyingCards.Clear();
            _shakes.Clear();
            _flips.Clear();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            UpdateFlyingCards(dt);
            UpdateShakes(dt);
            UpdateFlips(dt);
        }

        private void UpdateFlyingCards(float dt)
        {
            for (int i = _flyingCards.Count - 1; i >= 0; i--)
            {
                FlyingCardAnim anim = _flyingCards[i];
                if (anim.Rect == null)
                {
                    _flyingCards.RemoveAt(i);
                    continue;
                }

                anim.Elapsed += dt;
                float t = Mathf.Clamp01(anim.Elapsed / anim.Duration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                Vector2 pos = Vector2.LerpUnclamped(anim.StartPos, anim.EndPos, ease);
                pos.y += Mathf.Sin(t * Mathf.PI) * anim.ArcHeight;
                anim.Rect.anchoredPosition = pos;

                float scale = 1f + (Mathf.Sin(t * Mathf.PI) * 0.14f);
                float scaleX = scale;

                if (anim.FlipAtEnd && t > 0.55f)
                {
                    float flipT = Mathf.InverseLerp(0.55f, 1f, t);
                    float flipCos = Mathf.Abs(Mathf.Cos(flipT * Mathf.PI));
                    scaleX = scale * Mathf.Max(0.05f, flipCos);

                    if (!anim.SwappedToFace && flipT >= 0.5f)
                    {
                        anim.SwappedToFace = true;
                        Vector2 size = anim.Rect.sizeDelta;
                        Vector2 anchored = anim.Rect.anchoredPosition;
                        Destroy(anim.Rect.gameObject);

                        RectTransform faceRt = UiFactory.CreateCardView("FxFlyingFace", _fxLayer, anim.RevealCard, true, size);
                        faceRt.anchorMin = new Vector2(0.5f, 0.5f);
                        faceRt.anchorMax = new Vector2(0.5f, 0.5f);
                        faceRt.anchoredPosition = anchored;
                        Image img = faceRt.GetComponent<Image>();
                        if (img != null)
                        {
                            img.raycastTarget = false;
                        }

                        anim.Rect = faceRt;
                    }
                }

                anim.Rect.localScale = new Vector3(scaleX, scale, 1f);
                anim.Rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(anim.StartAngle, anim.EndAngle, ease));

                if (t >= 1f)
                {
                    Destroy(anim.Rect.gameObject);
                    _flyingCards.RemoveAt(i);
                    anim.OnComplete?.Invoke();
                }
            }
        }

        private void UpdateShakes(float dt)
        {
            for (int i = _shakes.Count - 1; i >= 0; i--)
            {
                ShakeAnim anim = _shakes[i];
                if (anim.Target == null)
                {
                    _shakes.RemoveAt(i);
                    continue;
                }

                anim.Elapsed += dt;
                float t = Mathf.Clamp01(anim.Elapsed / anim.Duration);
                float decay = 1f - t;

                float scale = 1f + (Mathf.Sin(t * Mathf.PI) * anim.ScalePunch * decay);
                float angle = Mathf.Sin(t * Mathf.PI * 5f) * anim.AngleAmplitude * decay;

                anim.Target.localScale = anim.BaseScale * scale;
                anim.Target.localRotation = anim.BaseRotation * Quaternion.Euler(0f, 0f, angle);

                if (t >= 1f)
                {
                    anim.Target.localScale = anim.BaseScale;
                    anim.Target.localRotation = anim.BaseRotation;
                    _shakes.RemoveAt(i);
                }
            }
        }

        private void UpdateFlips(float dt)
        {
            for (int i = _flips.Count - 1; i >= 0; i--)
            {
                FlipAnim anim = _flips[i];
                if (anim.Target == null)
                {
                    _flips.RemoveAt(i);
                    continue;
                }

                anim.Elapsed += dt;
                float t = Mathf.Clamp01(anim.Elapsed / anim.Duration);
                // Ease from edge-on (0.05) to full width (1.0) so freshly revealed face feels flipped in place.
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float scaleX = Mathf.Lerp(0.05f, 1f, ease);
                float popY = 1f + (Mathf.Sin(t * Mathf.PI) * 0.12f);

                anim.Target.localScale = new Vector3(scaleX, popY, 1f);

                if (t >= 1f)
                {
                    anim.Target.localScale = Vector3.one;
                    _flips.RemoveAt(i);
                }
            }
        }
    }
}
