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

        XRInteractionSimulator simulator;
        float baseX, baseY;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject(nameof(SimulatorLookSpeed)) { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<SimulatorLookSpeed>();
        }

        void Update()
        {
            if (simulator == null)
            {
                simulator = FindAnyObjectByType<XRInteractionSimulator>();
                if (simulator == null) return;
                baseX = simulator.rotateXSensitivity;
                baseY = simulator.rotateYSensitivity;
            }

            var kb = Keyboard.current;
            bool arrows = kb != null && (kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed);
            if (arrows)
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
