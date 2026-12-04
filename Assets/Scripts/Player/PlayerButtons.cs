using UnityEngine.InputSystem;

namespace WizardChess.Player
{
    /// <summary>개발 1 입력에서 쓰는 버튼 액션을 코드로 만든다. 입력 에셋을 고치지 않아도 돼서 다른 팀원 작업과 충돌하지 않는다.</summary>
    /// <remarks>
    /// Quest 오른손 기준 A = PrimaryButton, B = SecondaryButton.
    /// 에디터에서 XR Interaction Simulator를 쓰면 시뮬레이터의 버튼 키로도 눌린다. 키보드 대체 키도 함께 건다.
    /// </remarks>
    public static class PlayerButtons
    {
        /// <summary>오른손 A (키보드 대체: F5). 탑승, 걷기 이동 확정</summary>
        public static InputAction CreateA(string name)
        {
            var a = new InputAction(name, InputActionType.Button);
            a.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
            a.AddBinding("<Keyboard>/f5");
            return a;
        }

        /// <summary>오른손 B (키보드 대체: F6). 하차</summary>
        public static InputAction CreateB(string name)
        {
            var a = new InputAction(name, InputActionType.Button);
            a.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            a.AddBinding("<Keyboard>/f6");
            return a;
        }
    }
}
