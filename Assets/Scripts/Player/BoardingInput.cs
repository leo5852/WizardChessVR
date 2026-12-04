using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 탑승·교체·하차 버튼. 레이저로 내 기물을 고른 뒤 A = 탑승(이미 타고 있으면 갈아타기), B = 내리기.
    /// </summary>
    /// <remarks>
    /// 기물 선택은 원래 있는 BoardInputAdapter의 선택을 그대로 쓴다. 따로 선택 UI를 만들지 않아서
    /// 지휘 모드(개발 2)와 같은 조작으로 기물을 고를 수 있다.
    /// </remarks>
    public class BoardingInput : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;
        [SerializeField] WalkMoveInput walk;
        [SerializeField] BoardInputAdapter inputAdapter;

        InputAction boardAction;
        InputAction unboardAction;
        int selectedX = -1, selectedY = -1;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (walk == null) walk = GetComponent<WalkMoveInput>();
            if (inputAdapter == null) inputAdapter = FindAnyObjectByType<BoardInputAdapter>();
            boardAction = PlayerButtons.CreateA("Board");
            unboardAction = PlayerButtons.CreateB("Unboard");
        }

        void OnEnable()
        {
            boardAction.Enable();
            unboardAction.Enable();
            if (inputAdapter != null)
            {
                inputAdapter.OnSelectionChanged += HandleSelectionChanged;
                inputAdapter.OnSelectionCleared += HandleSelectionCleared;
            }
        }

        void OnDisable()
        {
            boardAction.Disable();
            unboardAction.Disable();
            if (inputAdapter != null)
            {
                inputAdapter.OnSelectionChanged -= HandleSelectionChanged;
                inputAdapter.OnSelectionCleared -= HandleSelectionCleared;
            }
        }

        void OnDestroy()
        {
            boardAction.Dispose();
            unboardAction.Dispose();
        }

        void HandleSelectionChanged(int x, int y, IReadOnlyList<Move> moves)
        {
            selectedX = x;
            selectedY = y;
        }

        void HandleSelectionCleared()
        {
            selectedX = selectedY = -1;
        }

        void Update()
        {
            if (boarding == null) return;

            if (unboardAction.WasPressedThisFrame())
            {
                boarding.Unboard();
                return;
            }

            if (!boardAction.WasPressedThisFrame()) return;
            if (walk != null && walk.HasTarget) return;   // A는 걷기 이동 확정이 우선

            if (selectedX < 0)
            {
                if (!boarding.IsBoarded && boarding.Hint != null)
                    boarding.Hint.Show("레이저로 내 기물(폰 제외)을 고른 뒤 A를 누르세요", 2.5f);
                return;
            }
            // 탑승 중에는 내 기물이 자동으로 선택돼 있으므로 같은 칸이면 무시
            if (boarding.IsBoarded && selectedX == boarding.BoardedX && selectedY == boarding.BoardedY) return;

            boarding.TryBoard(selectedX, selectedY);
        }
    }
}
