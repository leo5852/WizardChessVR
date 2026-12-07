using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace WizardChess.Player
{
    /// <summary>컨트롤러 진동. 스타터 리그의 HapticImpulsePlayer를 먼저 쓰고, 없으면 Input System 장치로 직접 보낸다.</summary>
    public static class PlayerHaptics
    {
        static HapticImpulsePlayer left, right;

        /// <summary>한쪽 컨트롤러 진동. amplitude 0~1, duration 초.</summary>
        public static void Pulse(bool rightHand, float amplitude, float duration)
        {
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
        public static void Both(float amplitude, float duration)
        {
            Pulse(true, amplitude, duration);
            Pulse(false, amplitude, duration);
        }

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
