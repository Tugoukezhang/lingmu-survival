// 12-13 (QW, owner feedback): Keep platform calls out of the editor, test players and fixed-frame captures.
using UnityEngine;

namespace Lingmu.Game
{
    internal static class Haptics
    {
#if UNITY_ANDROID && !UNITY_EDITOR && !UNITY_INCLUDE_TESTS
        // 12-13 (QW, owner feedback): Cache the service and capabilities, including devices with no motor. 建议
        static AndroidJavaObject motor;
        static AndroidJavaClass effects;
        static bool checkedMotor, amplitude;
        static int lastFrame = -1, lastStrength;

        static void Connect()
        {
            checkedMotor = true;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            // 12-13 (QW, owner feedback): An activity can be absent during an interrupted launch.
            if (activity == null) { checkedMotor = false; return; }
            motor = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            if (motor == null || !motor.Call<bool>("hasVibrator")) { motor = null; return; }
            using var os = new AndroidJavaClass("android.os.Build$VERSION");
            if (os.GetStatic<int>("SDK_INT") < 26) return;
            effects = new AndroidJavaClass("android.os.VibrationEffect");
            amplitude = motor.Call<bool>("hasAmplitudeControl");
        }
#endif
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR && !UNITY_INCLUDE_TESTS
        // 12-13 (QW, owner feedback): Merge a critical finish into a single long iPhone vibration.
        static float nextMajor;
#endif
        // 12-13 (QW, owner feedback): One short accent per contact. iOS has only a long fallback, reserved for crit and finish. 建议
        internal static void Pulse(int ms, int strength, float speed, bool major = false)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR && !UNITY_INCLUDE_TESTS
            if (!Application.isPlaying || Application.isBatchMode || Time.captureDeltaTime > 0 ||
                PlayerPrefs.GetInt("lm_haptics", 1) == 0) return;
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                // 12-13 (QW, owner feedback): Do not restart the fallback while the motor is still ringing. 建议
                if (major && Time.time >= nextMajor) { nextMajor = Time.time + .4f; Handheld.Vibrate(); }
                return;
            }
#if UNITY_ANDROID
            // 12-13 (QW, owner feedback): Old motors take a duration only. A missing service or permission must not stop replay. 建议
            try
            {
                // 12-13 (QW, owner feedback): A weak ricochet in the same frame cannot override the strongest pulse.
                if (lastFrame == Time.frameCount && strength <= lastStrength) return;
                lastFrame = Time.frameCount; lastStrength = strength;
                if (!checkedMotor) Connect();
                if (motor == null) return;
                long duration = Mathf.Max(1, Mathf.RoundToInt(ms / speed));
                if (effects == null) { motor.Call("vibrate", duration); return; }
                using var pulse = effects.CallStatic<AndroidJavaObject>("createOneShot", duration, amplitude ? strength : -1);
                motor.Call("vibrate", pulse);
            }
            catch (AndroidJavaException) { motor = null; }
#endif
#endif
        }
    }
}
