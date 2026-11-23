// A flat card that always turns to face the camera (the fog spirit, painted effects).
using UnityEngine;

namespace Lingmu.World
{
    public class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
        }
    }
}
