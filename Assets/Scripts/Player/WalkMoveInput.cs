using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.Audio;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 본인 이동 모드 (기획 #3): 탑승한 기물은 실제로 걸어서 옮기고, 원하는 칸에 서서 오른손 A로 확인한다.
    /// </summary>
    /// <remarks>
    /// <para>걸어간 경로는 상관없고, A를 누른 순간 머리 바로 아래 칸만 수로 본다. 걷기를 대신하는 입력은 없다.</para>
    /// <para>바닥 표시: 갈 수 있는 칸 = 초록 칸(지휘로 다른 기물을 골랐을 때와 같은 색, 12-11 회색 점이 잘 안 보여 바꿈),
    /// 잡을 수 있는 칸 = 초록 칸 위에 회색 링, 지금 서 있는 칸 = 검은 테두리,
    /// 탑승 기물 칸 = 파란 칸(걸어가 있으면 "내 자리").</para>
    /// <para>피드백: 갈 수 있는 칸 → 수 확정(오른손 중 진동). 갈 수 없는 칸 → "갈 수 없는 칸" + 짧게 두 번 진동.
    /// 보드 밖 → "보드 밖으로 나왔습니다.\n기권하시겠습니까?" 확인 창(기획 #1·#4). 아니오면 돌아오라는 안내만 남는다.
    /// 튜토리얼에서는 기권을 묻지 않고 안내만 한다.</para>
    /// </remarks>
    public class WalkMoveInput : MonoBehaviour
    {
        [SerializeField] PlayerBoarding boarding;

        const string LegalDots = "walk-dots";
        const string LegalRings = "walk-rings";
        const string Stand = "walk-stand";
        const string SeatLabel = "seat";

        InputAction confirm;
        readonly List<Move> legal = new List<Move>();
        int legalKeyX = -1, legalKeyY = -1, legalKeyMove = -1;
        Vector2Int? lastStand;
        bool showing;
        bool offBoardWarned;

        void Awake()
        {
            if (boarding == null) boarding = GetComponent<PlayerBoarding>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            confirm = PlayerButtons.CreateA("WalkConfirm");
        }

        void OnEnable() { confirm.Enable(); }

        void OnDisable()
        {
            confirm.Disable();
            HideAll();
        }

        void OnDestroy() { confirm.Dispose(); }

        void Update()
        {
            GameFlow flow = boarding != null ? boarding.Flow : null;
            // 지휘 모드(패널 열림)에서는 탑승 기물의 칸 표시를 숨기고 A도 받지 않는다 (기획 #3 "두 모드 오가기", #6)
            if (flow == null || !boarding.IsBoarded || boarding.IsTransitioning || boarding.IsSelecting || !flow.IsPlayerTurn
                || boarding.Head == null || !boarding.Geometry.IsValid || boarding.IsCommandPanelOpen)
            {
                HideAll();
                return;
            }

            RefreshLegal(flow);
            BoardGeometry geo = boarding.Geometry;
            var seat = new Vector2Int(boarding.BoardedX, boarding.BoardedY);

            // 지금 서 있는 칸 = 머리 바로 아래 칸 (경계에서는 더 가까운 칸)
            bool onBoard = geo.TryWorldToSquare(boarding.Head.position, out int x, out int y);
            Vector2Int? stand = onBoard ? new Vector2Int(x, y) : (Vector2Int?)null;

            if (!showing || stand != lastStand)
            {
                if (stand.HasValue) boarding.Markers.Set(Stand, stand.Value, MarkKind.Border);
                else boarding.Markers.Clear(Stand);

                // 확인 전에 다른 칸에 가 있으면 원래 칸에 "내 자리" 표시
                if (stand.HasValue && stand.Value == seat) boarding.Markers.ClearLabel(SeatLabel);
                else boarding.Markers.SetLabel(SeatLabel, seat, "내 자리");
                lastStand = stand;
            }
            showing = true;

            // 보드 밖으로 나감 → 기권 확인 창 (기획 #1: 확인 창 → 결과 화면(패배)). 한 번 나갈 때 한 번만 묻는다
            if (!onBoard)
            {
                if (!offBoardWarned)
                {
                    if (boarding.Hint != null) boarding.Hint.Show("보드 밖입니다. 보드 안으로 돌아오세요", 0f, HintStyle.Task);
                    if (!WizardChess.Lobby.TutorialDirector.IsRunning && !GamePause.IsPaused)
                        WizardChess.UI.ConfirmDialog.Show("보드 밖으로 나왔습니다. 기권하시겠습니까?", "기권", "돌아가기", true,
                            () => { if (flow.IsGameStarted && !flow.IsGameOver) flow.Resign(); });
                }
                offBoardWarned = true;
            }
            else if (offBoardWarned)
            {
                offBoardWarned = false;
                if (boarding.Hint != null) boarding.Hint.Hide();
                WizardChess.UI.ConfirmDialog.Dismiss();   // 돌아왔으면 묻지 않는다
            }

            if (!GamePause.IsPaused && confirm.WasPressedThisFrame()) Confirm(flow, stand, seat);
        }

        void Confirm(GameFlow flow, Vector2Int? stand, Vector2Int seat)
        {
            if (!stand.HasValue || stand.Value == seat)
            {
                Reject(stand.HasValue ? "지금 서 있는 칸이 내 자리예요" : "보드 밖입니다");
                return;
            }

            if (legal.Count == 0)
            {
                Reject("지금 탄 기물은 움직일 수 없다");   // 핀이나 막힘 (기획 #2 엣지 케이스)
                return;
            }

            foreach (Move m in legal)
            {
                // 승진은 폰만 하고 폰에는 탈 수 없으므로 실제로는 해당 없음
                if (m.ToX != stand.Value.x || m.ToY != stand.Value.y) continue;
                if (m.Promotion != PieceType.None && m.Promotion != PieceType.Queen) continue;
                string confirmSound = ConfirmSound(flow, m);   // 보드가 바뀌기 전에 정한다
                if (flow.TrySubmitPlayerMove(m))
                {
                    HideAll();
                    PlayerHaptics.Pulse(true, PlayerHaptics.Medium, 0.08f);   // 수 확정: 오른손 중, 짧게
                    if (confirmSound != null) Sound.PlayAt(confirmSound, boarding.Geometry.SquareTopWorld(m.ToX, m.ToY));
                }
                return;
            }
            Reject("갈 수 없는 칸");
        }

        /// <summary>
        /// 걸어서 둔 수의 확정 소리 (기획 #3 "확정 소리", #9). 캐슬링이면 CH-04.
        /// 보통 수의 이동 소리(CH-01)는 기물이 움직이는 동안 OpponentTurnFx가 내고 내려앉을 때 끊는다 (여기서 따로 내면 7초짜리가 겹친다).
        /// 잡는 수는 캡처 연출(휘두르기·깨짐)이, 체크가 되는 수는 하늘 음성의 체크 소리가 대신하므로 null.
        /// </summary>
        static string ConfirmSound(GameFlow flow, Move m)
        {
            Board before = flow.GetBoardSnapshot();
            if (m.IsEnPassant || !before[m.ToX, m.ToY].IsEmpty) return null;
            Board after = before.Clone();
            after.MakeMove(m);
            if (after.IsInCheck(after.SideToMove)) return null;
            return m.IsCastle ? SoundIds.Castle : null;
        }

        void Reject(string message)
        {
            if (boarding.Hint != null) boarding.Hint.Show(message, 1f, HintStyle.Muted);
            PlayerHaptics.Error();
            Sound.Play(SoundIds.Denied);   // CH-10
        }

        /// <summary>내 탑승 기물의 합법수와 바닥 점·링. 수가 바뀌거나 탑승 칸이 바뀔 때만 다시 계산한다.</summary>
        void RefreshLegal(GameFlow flow)
        {
            int moveKey = flow.FullmoveNumber * 2 + (flow.SideToMove == PieceColor.White ? 0 : 1);
            if (showing && legalKeyX == boarding.BoardedX && legalKeyY == boarding.BoardedY && legalKeyMove == moveKey) return;
            legalKeyX = boarding.BoardedX;
            legalKeyY = boarding.BoardedY;
            legalKeyMove = moveKey;

            legal.Clear();
            legal.AddRange(flow.GetLegalMovesFrom(boarding.BoardedX, boarding.BoardedY));

            var targets = new List<Vector2Int>();
            var rings = new List<Vector2Int>();
            foreach (Move m in legal)
            {
                var sq = new Vector2Int(m.ToX, m.ToY);
                if (!targets.Contains(sq)) targets.Add(sq);
                bool capture = m.IsEnPassant || !flow.GetPiece(m.ToX, m.ToY).IsEmpty;
                if (capture) rings.Add(sq);
            }
            // 갈 수 있는 칸은 모두 초록 칸, 잡을 수 있는 칸은 그 위에 링을 더해 구분한다
            boarding.Markers.Set(LegalDots, targets, MarkKind.Move);
            boarding.Markers.Set(LegalRings, rings, MarkKind.Ring);
        }

        void HideAll()
        {
            if (!showing) return;
            showing = false;
            lastStand = null;
            legalKeyX = legalKeyY = legalKeyMove = -1;
            if (boarding == null || boarding.Markers == null) return;
            boarding.Markers.Clear(LegalDots);
            boarding.Markers.Clear(LegalRings);
            boarding.Markers.Clear(Stand);
            boarding.Markers.ClearLabel(SeatLabel);
            if (offBoardWarned && boarding.Hint != null) boarding.Hint.Hide();
            if (offBoardWarned) WizardChess.UI.ConfirmDialog.Dismiss();
            offBoardWarned = false;
        }
    }
}
