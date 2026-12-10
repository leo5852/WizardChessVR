using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace WizardChess.Player
{
    /// <summary>
    /// 실제 보드에서 탈 기물 고르기 입력 (탑승 기물 선택, 갈아타기 선택). 기획 #4 "실제 보드에서 고르는 방법".
    /// </summary>
    /// <remarks>
    /// <para>후보 칸은 옅은 파란색(PlayerBoarding이 표시). 포인터를 후보에 올리면 진한 파란색 + 기물 위에 "퀸 d1" + 약한 진동,
    /// 트리거로 클릭하면 블링크로 탄다. 폰을 클릭하면 "폰에는 탈 수 없습니다".</para>
    /// <para>멀리 있는 기물도 포인터로 가리키면 되므로 걸어갈 필요가 없다.</para>
    /// <para>탑승 교체(내 턴, 지휘 패널 길게 누르기)는 여기가 아니라 지휘 패널이 PlayerBoarding.TrySwap을 부른다.</para>
    /// </remarks>
    public class BoardingInput : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;

        readonly List<XRSimpleInteractable> hooked = new List<XRSimpleInteractable>();
        readonly Dictionary<XRSimpleInteractable, BoardCell> cellOf = new Dictionary<XRSimpleInteractable, BoardCell>();
        Vector2Int? hovered;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
        }

        void OnEnable()
        {
            BoardCell.Selected += HandleCellSelected;
            if (boarding == null) return;
            boarding.SelectionStarted += HandleSelectionStarted;
            boarding.SelectionEnded += HandleSelectionEnded;
        }

        void OnDisable()
        {
            BoardCell.Selected -= HandleCellSelected;
            if (boarding != null)
            {
                boarding.SelectionStarted -= HandleSelectionStarted;
                boarding.SelectionEnded -= HandleSelectionEnded;
            }
            Unhook();
        }

        void HandleCellSelected(BoardCell cell)
        {
            if (boarding == null || !boarding.IsSelecting || cell.Owner != boarding.View || GamePause.IsPaused) return;
            boarding.TryBoard(cell.X, cell.Y);
        }

        // ───────────────────────── 포인터 올림 (hover) ─────────────────────────

        void HandleSelectionStarted(PlayerBoarding.SelectReason reason)
        {
            Unhook();
            // 후보 기물과 그 칸 모두에 포인터 올림을 건다 (기물이 작아 칸을 가리켜도 되게)
            var wanted = new HashSet<Vector2Int>(boarding.Candidates);
            foreach (var cell in boarding.View.GetComponentsInChildren<BoardCell>())
            {
                if (!wanted.Contains(new Vector2Int(cell.X, cell.Y))) continue;
                var it = cell.GetComponent<XRSimpleInteractable>();
                if (it == null) continue;
                it.hoverEntered.AddListener(OnHoverEntered);
                it.hoverExited.AddListener(OnHoverExited);
                hooked.Add(it);
                cellOf[it] = cell;
            }
        }

        void HandleSelectionEnded()
        {
            Unhook();
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (!boarding.IsSelecting) return;
            if (!(args.interactableObject is XRSimpleInteractable it) || !cellOf.TryGetValue(it, out var cell) || cell == null) return;

            var sq = new Vector2Int(cell.X, cell.Y);
            if (hovered == sq) return;
            hovered = sq;
            var piece = boarding.Flow.GetPiece(sq.x, sq.y);
            boarding.Markers.Set("hover", sq, MarkKind.CandidateHover);
            boarding.Markers.SetLabel("hover", sq, PlayerBoarding.KoreanName(piece.Type) + " " + WizardChess.Core.Board.SquareName(sq.x, sq.y));
            PlayerHaptics.Pulse(true, PlayerHaptics.Weak, 0.02f);   // 고를 수 있는 대상에 올라감: 약, 아주 짧게
        }

        void OnHoverExited(HoverExitEventArgs args)
        {
            if (!(args.interactableObject is XRSimpleInteractable it) || !cellOf.TryGetValue(it, out var cell) || cell == null) return;
            if (hovered != new Vector2Int(cell.X, cell.Y)) return;
            // 기물에서 칸으로 옮겨 가도 같은 후보면 유지되도록, 다른 후보에 올라가지 않은 채 빠질 때만 지운다
            hovered = null;
            boarding.Markers.Clear("hover");
            boarding.Markers.ClearLabel("hover");
        }

        void Unhook()
        {
            foreach (var it in hooked)
            {
                if (it == null) continue;
                it.hoverEntered.RemoveListener(OnHoverEntered);
                it.hoverExited.RemoveListener(OnHoverExited);
            }
            hooked.Clear();
            cellOf.Clear();
            hovered = null;
        }
    }
}
