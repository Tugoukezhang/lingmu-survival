// 12-13 (QW, owner feedback): Keep touch and mouse drag local to the map, without moving the journal or zoom controls.
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Lingmu.UI
{
    internal sealed class MapPaintDrag : MonoBehaviour, IDragHandler, IEndDragHandler
    {
        internal Action<Vector2> Move;
        internal Action Settle;
        public void OnDrag(PointerEventData e) => Move?.Invoke(e.delta);
        public void OnEndDrag(PointerEventData e) => Settle?.Invoke();
    }
}
