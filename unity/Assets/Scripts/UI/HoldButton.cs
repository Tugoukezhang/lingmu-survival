// Whether a finger is still on a button, plus a call the moment it goes down (docs/28 #1: hold to keep working).
// Sits next to the Button on the same object; Unity sends the pointer events to both.
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Lingmu.UI
{
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action Down;
        public bool Held { get; private set; }
        public void OnPointerDown(PointerEventData e) { Held = true; Down?.Invoke(); }
        public void OnPointerUp(PointerEventData e) => Held = false;
        void OnDisable() => Held = false;
    }
}
