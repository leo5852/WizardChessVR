using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace WizardChess.Player
{
    /// <summary>
    /// 컨트롤러 진동. 기획 #6 "진동": 세기는 약·중·강 세 단계만 쓴다(실제 값은 실기기에서 맞춤).
    /// </summary>
    /// <remarks>스타터 리그의 HapticImpulsePlayer를 먼저 쓰고, 없으면 Input System 장치로 직접 보낸다.</remarks>
    public static class PlayerHaptics
    {
        /// <summary>약 (포인터 올림, 클릭, 블링크 도착, 약하게 휘두름)</summary>
        public const float Weak = 0.25f;
        /// <summary>중 (수 확정, 체크 알림)</summary>
        public const float Medium = 0.55f;
        /// <summary>강 (캡처 타격, 내 탑승 기물이 잡힘)</summary>
        public const float Strong = 1f;

        static HapticImpulsePlayer left, right;
        static Runner runner;

        /// <summary>한쪽 컨트롤러 진동. amplitude 0~1, duration 초, delay 초 뒤에.</summary>
        public static void Pulse(bool rightHand, float amplitude, float duration, float delay = 0f)
        {
            if (delay > 0f)
            {
                EnsureRunner().StartCoroutine(Delayed(rightHand, amplitude, duration, delay));
                return;
            }
            amplitude = Mathf.Clamp01(amplitude);
            try
            {
                var player = Resolve(rightHand);
                if (player != null && player.SendHapticImpulse(amplitude, duration)) return;

                var device = InputSystem.GetDevice<XRControllerWithRumble>(rightHand ? CommonUsages.RightHand : CommonUsages.LeftHand);
                if (device != null) device.SendImpulse(amplitude, duration);
            }
            catch (Exception e)
            {
                // 진동 실패로 게임 흐름이 멈추면 안 되므로 경고만 남긴다
                Debug.LogWarning("[WizardChess] 진동 실패: " + e.Message);
            }
        }

        /// <summary>양손 진동</summary>
        public static void Both(float amplitude, float duration, float delay = 0f)
        {
            Pulse(true, amplitude, duration, delay);
            Pulse(false, amplitude, duration, delay);
        }

        /// <summary>안 되는 조작: 오른손 약하게 짧게 두 번 (기획 #6)</summary>
        public static void Error()
        {
            Pulse(true, Weak, 0.04f);
            Pulse(true, Weak, 0.04f, 0.1f);
        }

        static IEnumerator Delayed(bool rightHand, float amplitude, float duration, float delay)
        {
            yield return new WaitForSeconds(delay);
            Pulse(rightHand, amplitude, duration);
        }

        static Runner EnsureRunner()
        {
            if (runner != null) return runner;
            var go = new GameObject("PlayerHapticsRunner") { hideFlags = HideFlags.HideAndDontSave };
            runner = go.AddComponent<Runner>();
            return runner;
        }

        class Runner : MonoBehaviour { }

        static HapticImpulsePlayer Resolve(bool rightHand)
        {
            var cached = rightHand ? right : left;
            if (cached != null) return cached;

            string target = rightHand ? "Right Controller" : "Left Controller";
            foreach (var p in UnityEngine.Object.FindObjectsByType<HapticImpulsePlayer>(FindObjectsSortMode.None))
            {
                for (var t = p.transform; t != null; t = t.parent)
                {
                    if (t.name != target) continue;
                    if (rightHand) right = p; else left = p;
                    return p;
                }
            }
            return null;
        }
    }
}
