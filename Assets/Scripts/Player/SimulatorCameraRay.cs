#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace WizardChess.Player
{
    /// <summary>
    /// 에디터 XR Interaction Simulator의 마우스 클릭(점 찍어 클릭)에서, 손 Ray를 카메라에서 마우스가 가리키는 쪽으로 쏘게 한다.
    /// </summary>
    /// <remarks>
    /// <para>시뮬레이터는 카메라에서 마우스 쪽으로 맞힌 점을 향해 손(컨트롤러)을 돌리지만, Ray는 눈보다 아래·옆에 있는 손에서 나간다.
    /// 그래서 마우스는 떠 있는 패널 버튼을 가리켜도, 손에서 패널까지 가는 길에 가까운 큰 기물(퀸 등)이 있으면 그 기물이 먼저 맞아 골라진다.</para>
    /// <para>점 찍어 클릭이 켜져 있는 동안만 조작 중인 손의 Ray 시작점을 카메라 위치·마우스 방향으로 바꾸고, 꺼지면 원래 손으로 돌린다.
    /// 손 모델은 그대로 손 자리에 보인다.</para>
    /// <para>에디터 전용이다. 씬에 둘 필요 없이 플레이를 시작하면 스스로 생긴다. 헤드셋에서는 손에서 나가는 원래 Ray를 쓴다.</para>
    /// </remarks>
    [DefaultExecutionOrder(-200)]   // XRInteractionManager(-105)가 Ray를 계산하기 전에 시작점을 옮긴다
    public class SimulatorCameraRay : MonoBehaviour
    {
        const float FindInterval = 1f;   // 시뮬레이터·손이 없을 때 다시 찾는 간격 (초)

        XRInteractionSimulator simulator;
        readonly List<NearFarInteractor> hands = new List<NearFarInteractor>();
        readonly Dictionary<InteractionCasterBase, Transform> originals = new Dictionary<InteractionCasterBase, Transform>();
        Transform rayOrigin;
        float nextFind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindFirstObjectByType<SimulatorCameraRay>() != null) return;   // 이미 있으면 또 만들지 않는다
            var go = new GameObject(nameof(SimulatorCameraRay)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<SimulatorCameraRay>();
        }

        void Awake()
        {
            rayOrigin = new GameObject("SimulatorCameraRayOrigin") { hideFlags = HideFlags.HideInHierarchy }.transform;
            rayOrigin.SetParent(transform, false);
        }

        void Update()
        {
            if (simulator == null || hands.Count == 0 || hands.Exists(h => h == null))
            {
                RestoreAll();
                if (Time.unscaledTime < nextFind) return;
                nextFind = Time.unscaledTime + FindInterval;
                simulator = FindAnyObjectByType<XRInteractionSimulator>();
                hands.Clear();
                hands.AddRange(FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
                if (simulator == null || hands.Count == 0) return;
            }

            var cam = Camera.main;
            var mouse = Mouse.current;
            bool active = simulator.isActiveAndEnabled && simulator.pointAndClickActive && cam != null && mouse != null;
            if (active)
            {
                var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                rayOrigin.SetPositionAndRotation(ray.origin, Quaternion.LookRotation(ray.direction, cam.transform.up));
            }

            foreach (var hand in hands)
            {
                if (!(hand.farInteractionCaster is InteractionCasterBase caster)) continue;
                bool manipulated = hand.handedness == InteractorHandedness.Right ? simulator.manipulatingRightController
                                 : hand.handedness == InteractorHandedness.Left && simulator.manipulatingLeftController;
                if (active && manipulated)
                {
                    if (!originals.ContainsKey(caster)) originals[caster] = caster.castOrigin;
                    caster.castOrigin = rayOrigin;
                }
                else Restore(caster);
            }
        }

        void Restore(InteractionCasterBase caster)
        {
            if (caster != null && originals.TryGetValue(caster, out var t)) caster.castOrigin = t;
            originals.Remove(caster);
        }

        void RestoreAll()
        {
            foreach (var pair in originals) if (pair.Key != null) pair.Key.castOrigin = pair.Value;
            originals.Clear();
        }

        void OnDisable() { RestoreAll(); }
    }
}
#endif
