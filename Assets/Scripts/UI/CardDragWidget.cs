using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Playcards4all.UI
{
    public sealed class CardDragWidget : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler
    {
        public float HoldThresholdSeconds = 0.45f;
        public float DragHoldMoveTolerance = 20f;

        public event Action<PointerEventData> Clicked;
        public event Action<PointerEventData> Held;
        public event Action<PointerEventData> DragStarted;
        public event Action<PointerEventData> DragMoved;
        public event Action<PointerEventData> DragHeld;
        public event Action<PointerEventData> DragEnded;
        public event Action<PointerEventData, float, bool> HoldProgress;

        private bool _pointerDown;
        private bool _isDragging;
        private bool _holdFired;
        private bool _dragHoldFired;
        private bool _reportedProgress;
        private float _pointerDownTime;
        private float _lastDragMoveTime;
        private Vector2 _lastDragPosition;
        private PointerEventData _lastEventData;

        public void OnPointerDown(PointerEventData eventData)
        {
            _pointerDown = true;
            _isDragging = false;
            _holdFired = false;
            _dragHoldFired = false;
            _reportedProgress = false;
            _pointerDownTime = Time.unscaledTime;
            _lastEventData = eventData;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            bool shouldClick = _pointerDown && !_isDragging && !_holdFired;
            _pointerDown = false;
            _lastEventData = eventData;
            ClearProgress(eventData);

            if (shouldClick)
            {
                Clicked?.Invoke(eventData);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _isDragging = true;
            _dragHoldFired = false;
            _lastDragMoveTime = Time.unscaledTime;
            _lastDragPosition = eventData.position;
            _lastEventData = eventData;
            ClearProgress(eventData);
            DragStarted?.Invoke(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            _lastEventData = eventData;
            if (Vector2.Distance(eventData.position, _lastDragPosition) > DragHoldMoveTolerance)
            {
                _lastDragPosition = eventData.position;
                _lastDragMoveTime = Time.unscaledTime;
                _dragHoldFired = false;
                ClearProgress(eventData);
            }

            DragMoved?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _pointerDown = false;
            _isDragging = false;
            _lastEventData = eventData;
            ClearProgress(eventData);
            DragEnded?.Invoke(eventData);
        }

        private void ClearProgress(PointerEventData eventData)
        {
            if (_reportedProgress)
            {
                _reportedProgress = false;
                HoldProgress?.Invoke(eventData, 0f, _isDragging);
            }
        }

        private void Update()
        {
            if (!_pointerDown || _lastEventData == null)
            {
                return;
            }

            const float showDelay = 0.12f;
            float span = Mathf.Max(0.05f, HoldThresholdSeconds - showDelay);

            if (!_isDragging && !_holdFired)
            {
                float elapsed = Time.unscaledTime - _pointerDownTime;
                if (elapsed >= HoldThresholdSeconds)
                {
                    _holdFired = true;
                    ClearProgress(_lastEventData);
                    Held?.Invoke(_lastEventData);
                }
                else if (elapsed > showDelay && Held != null)
                {
                    _reportedProgress = true;
                    HoldProgress?.Invoke(_lastEventData, Mathf.Clamp01((elapsed - showDelay) / span), false);
                }
            }
            else if (_isDragging && !_dragHoldFired)
            {
                float elapsed = Time.unscaledTime - _lastDragMoveTime;
                if (elapsed >= HoldThresholdSeconds)
                {
                    _dragHoldFired = true;
                    ClearProgress(_lastEventData);
                    DragHeld?.Invoke(_lastEventData);
                }
                else if (elapsed > showDelay && DragHeld != null)
                {
                    _reportedProgress = true;
                    HoldProgress?.Invoke(_lastEventData, Mathf.Clamp01((elapsed - showDelay) / span), true);
                }
            }
        }
    }
}
