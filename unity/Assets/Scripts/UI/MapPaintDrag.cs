// 12-13 (QW, owner feedback): Keep touch and mouse drag local to the map, without moving the journal or zoom controls.
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Lingmu.UI
{
    internal sealed class MapPaintDrag : MonoBehaviour, IDragHandler, IEndDragHandler, IScrollHandler, IPointerDownHandler, IPointerUpHandler
    {
        internal Action<Vector2> Move;
        internal Action<PointerEventData> Slide, Wheel;
        internal Action Settle;
        public void OnScroll(PointerEventData e) => Wheel?.Invoke(e);
        public void OnPointerDown(PointerEventData e) => Slide?.Invoke(e);
        public void OnPointerUp(PointerEventData e) { if (Slide != null) Settle?.Invoke(); }
        public void OnDrag(PointerEventData e)
        {
            if (Slide != null) Slide(e);
            else Move?.Invoke(e.delta);
        }
        public void OnEndDrag(PointerEventData e) { if (Slide == null) Settle?.Invoke(); }
    }
}
