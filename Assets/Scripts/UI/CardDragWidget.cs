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

        private bool _pointerDown;
        private bool _isDragging;
        private bool _holdFired;
        private bool _dragHoldFired;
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
            _pointerDownTime = Time.unscaledTime;
            _lastEventData = eventData;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            bool shouldClick = _pointerDown && !_isDragging && !_holdFired;
            _pointerDown = false;
            _lastEventData = eventData;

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
            }

            DragMoved?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _pointerDown = false;
            _isDragging = false;
            _lastEventData = eventData;
            DragEnded?.Invoke(eventData);
        }

        private void Update()
        {
            if (!_pointerDown || _lastEventData == null)
            {
                return;
            }

            if (!_isDragging && !_holdFired && (Time.unscaledTime - _pointerDownTime) >= HoldThresholdSeconds)
            {
                _holdFired = true;
                Held?.Invoke(_lastEventData);
            }
            else if (_isDragging && !_dragHoldFired && (Time.unscaledTime - _lastDragMoveTime) >= HoldThresholdSeconds)
            {
                _dragHoldFired = true;
                DragHeld?.Invoke(_lastEventData);
            }
        }
    }
}
