#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace WizardChess.Player
{
    /// <summary>
    /// 에디터 XR Interaction Simulator의 화살표 키 고개 돌리기 속도를 프레임과 상관없이 초당 각도로 맞춘다.
    /// </summary>
    /// <remarks>
    /// <para>시뮬레이터는 화살표 입력을 매 프레임 같은 각도(입력 3×2 × 감도 0.2 = 1.2°)로 더한다.
    /// 그래서 에디터 프레임이 오르면(조명·후처리 정리 등) 고개가 그만큼 빨리 돈다.</para>
    /// <para>화살표를 누르는 동안만 감도를 deltaTime에 맞춰 바꾸고, 떼면 원래 감도로 돌려 마우스 시점은 건드리지 않는다.</para>
    /// <para>에디터 전용이다. 씬에 둘 필요 없이 플레이를 시작하면 스스로 생긴다.</para>
    /// </remarks>
    [DefaultExecutionOrder(-1000)]   // 시뮬레이터가 이번 프레임 회전을 계산하기 전에 감도를 바꾼다
    public class SimulatorLookSpeed : MonoBehaviour
    {
        const float DegreesPerSecond = 90f;   // 화살표로 고개를 돌리는 속도
        const float KeyboardDelta = 6f;       // 시뮬레이터 입력값: 액션 배율 3 × 바인딩 배율 2

        const float FindInterval = 1f;        // 시뮬레이터가 없을 때(Link로 실제 헤드셋 등) 다시 찾는 간격 (초)

        XRInteractionSimulator simulator;
        float baseX, baseY;
        float nextFind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindFirstObjectByType<SimulatorLookSpeed>() != null) return;   // 이미 있으면 또 만들지 않는다
            // DontSave를 붙이면 플레이를 끝내도 지워지지 않고 쌓이므로 숨기기만 한다
            var go = new GameObject(nameof(SimulatorLookSpeed)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<SimulatorLookSpeed>();
        }

        void Update()
        {
            if (simulator == null)
            {
                if (Time.unscaledTime < nextFind) return;
                nextFind = Time.unscaledTime + FindInterval;
                simulator = FindAnyObjectByType<XRInteractionSimulator>();
                if (simulator == null) return;
                baseX = simulator.rotateXSensitivity;
                baseY = simulator.rotateYSensitivity;
            }

            var kb = Keyboard.current;
            bool arrows = kb != null && (kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed);
            // 마우스가 움직이면 시뮬레이터는 화살표 대신 마우스 값을 같은 감도로 쓴다. 그때는 원래 감도로 둬서 마우스 시점이 느려지지 않게
            var mouse = Mouse.current;
            bool mouseMoving = mouse != null && mouse.delta.ReadValue() != Vector2.zero;
            if (arrows && !mouseMoving)
            {
                // 이번 프레임에 돌 각도 = 초당 각도 × 프레임 시간. 시뮬레이터는 입력값 × 감도를 더하므로 감도를 거꾸로 맞춘다
                float s = DegreesPerSecond * Time.unscaledDeltaTime / KeyboardDelta;
                simulator.rotateXSensitivity = s;
                simulator.rotateYSensitivity = s;
            }
            else
            {
                simulator.rotateXSensitivity = baseX;
                simulator.rotateYSensitivity = baseY;
            }
        }
    }
}
#endif
