using System;
using System.Collections.Generic;
using UnityEngine;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.Command
{
    /// <summary>
    /// 지휘 모드의 "고르기 → 확정" 상태를 관리한다. 화면(CommandPanel)이나 음성은 이 상태를 읽고 바꾸기만 한다.
    /// </summary>
    /// <remarks>
    /// <para>흐름: 내 기물 고르기 → 합법 칸 고르기(아직 두지 않음, "대기 수") → Confirm()으로 확정.
    /// 승진 칸을 고르면 먼저 승진 기물 고르기 단계(IsChoosingPromotion)가 끼고, ChoosePromotion()으로 대기 수가 된다.</para>
    /// <para>기물 선택은 BoardInputAdapter의 선택을 그대로 쓴다. 그래서 3D 보드에서 고른 기물도 패널에 보이고,
    /// 패널에서 고른 기물도 3D 보드에 하이라이트된다. 3D 보드에서 목적지를 누르면 기존처럼 바로 둔다.</para>
    /// <para>음성은 VoiceCommand가 받아쓴 문장을 Confirm() / Cancel() / ChoosePromotion()으로 바꿔 부른다.</para>
    /// </remarks>
    public class CommandMode : MonoBehaviour
    {
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardInputAdapter input;
        [Tooltip("대기 수를 3D 보드에 표시할 때 사용. 비워두면 GameFlow 오브젝트에서 찾음")]
        [SerializeField] BoardView boardView;
        [Tooltip("내 탑승 기물 판정용 (개발 1). 비워두면 씬에서 찾는다. 없는 씬이면 제한 없음")]
        [SerializeField] PlayerBoarding boarding;

        // ───────────────────────── 상태 ─────────────────────────

        readonly List<Move> legalMoves = new List<Move>();   // 선택한 기물의 합법수
        int selectedX = -1, selectedY = -1;
        Move? pendingMove;
        int promotionX = -1, promotionY = -1;   // 승진 기물을 고르는 중인 목적지 칸
        Move? lastMove;
        Move? decidedMove;   // 정해졌지만 아직 보드에 반영되지 않은 수 (연출 중 기권하면 버려진다)

        /// <summary>선택·대기 수·판 상태가 바뀌었다. 화면은 이걸 받고 다시 그린다.</summary>
        public event Action Changed;
        /// <summary>대기 수가 확정되어 GameFlow에 제출됐다.</summary>
        public event Action<Move> Confirmed;
        /// <summary>고른 기물이 갈 수 없는 칸을 눌렀다 (선택은 풀린다)</summary>
        public event Action Denied;

        public GameFlow Flow => gameFlow;
        public bool HasSelection => selectedX >= 0;
        public Vector2Int Selected => new Vector2Int(selectedX, selectedY);
        public IReadOnlyList<Move> LegalMoves => legalMoves;
        public Move? PendingMove => pendingMove;
        public Move? LastMove => lastMove;
        public bool CanConfirm => pendingMove.HasValue && gameFlow.IsPlayerTurn;
        /// <summary>승진 칸을 골라 승진 기물을 기다리는 중인지</summary>
        public bool IsChoosingPromotion => promotionX >= 0;
        /// <summary>승진 기물을 고르는 중인 목적지 칸. 아니면 (-1, -1)</summary>
        public Vector2Int PromotionSquare => new Vector2Int(promotionX, promotionY);

        /// <summary>승진 기물 보기의 순서 (자주 쓰는 순)</summary>
        public static readonly PieceType[] PromotionChoices = { PieceType.Queen, PieceType.Knight, PieceType.Rook, PieceType.Bishop };

        // ───────────────────────── 초기화·구독 ─────────────────────────

        void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (input == null && gameFlow != null) input = gameFlow.GetComponent<BoardInputAdapter>();
            if (input == null) input = FindAnyObjectByType<BoardInputAdapter>();
            if (boardView == null && gameFlow != null) boardView = gameFlow.GetComponent<BoardView>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
        }

        /// <summary>내가 탄 기물의 칸인지 (그 기물은 지휘로 움직이지 않고 걸어서 옮긴다, 기획 #3)</summary>
        public bool IsBoardedSquare(int x, int y) => boarding != null && boarding.IsBoardedSquare(x, y);

        /// <summary>내 탑승 기물을 지정하려 했다: 지정하지 않고 "직접 이동하세요" (기획 #3 특수한 경우, #4 안 되는 조작)</summary>
        public void RejectBoardedPiece()
        {
            if (boarding != null && boarding.Hint != null) boarding.Hint.Show("직접 이동하세요", 1f, HintStyle.Muted);
            PlayerHaptics.Error();
            Denied?.Invoke();   // 불가 소리 (GameSounds)
        }

        void OnEnable()
        {
            if (gameFlow == null || input == null)
            {
                Debug.LogError("[WizardChess] CommandMode: GameFlow나 BoardInputAdapter를 찾지 못했어요");
                enabled = false;
                return;
            }
            input.OnSelectionChanged += HandleSelectionChanged;
            input.OnSelectionCleared += HandleSelectionCleared;
            gameFlow.OnGameStarted += HandleGameStarted;
            gameFlow.OnMoveDecided += HandleMoveDecided;
            gameFlow.OnTurnStart += HandleTurnStart;
            gameFlow.OnBoardChanged += HandleBoardChanged;
            gameFlow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            if (gameFlow == null || input == null) return;
            input.OnSelectionChanged -= HandleSelectionChanged;
            input.OnSelectionCleared -= HandleSelectionCleared;
            gameFlow.OnGameStarted -= HandleGameStarted;
            gameFlow.OnMoveDecided -= HandleMoveDecided;
            gameFlow.OnTurnStart -= HandleTurnStart;
            gameFlow.OnBoardChanged -= HandleBoardChanged;
            gameFlow.OnGameOver -= HandleGameOver;
        }

        // ───────────────────────── 공개 API ─────────────────────────

        /// <summary>
        /// 패널의 칸을 눌렀다. 선택한 기물의 합법 칸이면 대기 수로 잡고(아직 두지 않음),
        /// 승진 칸이면 승진 기물 고르기를 시작하고, 내 기물이면 그 기물을 고르고, 그 밖에는 선택을 푼다.
        /// </summary>
        public void ClickSquare(int x, int y)
        {
            if (!gameFlow.IsPlayerTurn) return;
            promotionX = promotionY = -1;   // 다른 칸을 누르면 승진 고르기는 그만둔다 (같은 칸이면 아래에서 다시 시작)

            if (HasSelection && HasMoveTo(x, y))
            {
                pendingMove = null;
                if (IsPromotionSquare(x, y))
                {
                    promotionX = x;
                    promotionY = y;
                    ShowPromotionOnBoard();
                }
                else
                {
                    pendingMove = FindMoveTo(x, y, PieceType.None);
                    ShowPendingOnBoard();
                }
                RaiseChanged();
                return;
            }

            Piece piece = gameFlow.GetPiece(x, y);
            if (!piece.IsEmpty && piece.Color == gameFlow.PlayerColor)
            {
                if (IsBoardedSquare(x, y)) { RejectBoardedPiece(); return; }   // 지금 지정은 그대로 둔다
                if (x == selectedX && y == selectedY && !pendingMove.HasValue) { Cancel(); return; }   // 같은 기물 다시 누르면 해제
                input.Select(x, y);   // HandleSelectionChanged로 돌아와 상태가 갱신된다
            }
            else
            {
                bool hadSelection = HasSelection;
                Cancel();
                if (hadSelection) Denied?.Invoke();   // 고른 기물이 갈 수 없는 칸을 눌렀다
            }
        }

        /// <summary>
        /// 승진 기물을 고른다. 고르는 중이 아니거나 그 기물로 승진할 수 없으면 false.
        /// 고르면 대기 수가 되고, 확정은 따로 Confirm()으로 한다.
        /// </summary>
        public bool ChoosePromotion(PieceType type)
        {
            if (!IsChoosingPromotion || !gameFlow.IsPlayerTurn) return false;
            Move? move = FindMoveTo(promotionX, promotionY, type);
            if (!move.HasValue) return false;
            promotionX = promotionY = -1;
            pendingMove = move;
            ShowPendingOnBoard();
            RaiseChanged();
            return true;
        }

        /// <summary>승진 기물 고르기만 그만두고 기물 선택은 남긴다.</summary>
        public void CancelPromotion()
        {
            if (!IsChoosingPromotion) return;
            promotionX = promotionY = -1;
            if (boardView != null && HasSelection) boardView.ShowSelection(selectedX, selectedY, legalMoves);
            RaiseChanged();
        }

        /// <summary>대기 수를 둔다. 둘 수 없으면 false. (확정 버튼, 나중에 영창)</summary>
        public bool Confirm()
        {
            if (!CanConfirm) return false;
            Move move = pendingMove.Value;
            if (!gameFlow.TrySubmitPlayerMove(move)) return false;
            PlayerHaptics.Pulse(true, PlayerHaptics.Medium, 0.08f);   // 수 확정: 오른손 중, 짧게 (영창·버튼·자동 진행 모두 같게, 기획 #6)
            // 선택 해제는 OnMoveDecided → BoardInputAdapter.ClearSelection → HandleSelectionCleared로 온다.
            Confirmed?.Invoke(move);
            return true;
        }

        /// <summary>
        /// 한 단계 전으로 (오른손 B, 기획 #6). 대기 수나 승진 고르기면 기물만 고른 상태로, 기물만 골랐으면 선택을 푼다.
        /// </summary>
        public void Back()
        {
            if (IsChoosingPromotion) { CancelPromotion(); return; }
            if (pendingMove.HasValue)
            {
                pendingMove = null;
                if (boardView != null && HasSelection) boardView.ShowSelection(selectedX, selectedY, legalMoves);
                RaiseChanged();
                return;
            }
            if (HasSelection) Cancel();
        }

        /// <summary>대기 수와 선택을 모두 푼다.</summary>
        public void Cancel()
        {
            bool had = HasSelection || pendingMove.HasValue || IsChoosingPromotion;
            ClearLocal();
            input.ClearSelection();   // 어댑터에 선택이 있었으면 3D 하이라이트도 지워진다
            if (boardView != null) boardView.ClearHighlights();
            if (had) RaiseChanged();
        }

        /// <summary>대기 수를 사람이 읽는 문장으로. 예: "나이트 g1 → f3"</summary>
        public string Describe(Move move)
        {
            Piece piece = gameFlow.GetPiece(move.FromX, move.FromY);
            string text = PieceName(piece.Type) + " " + Board.SquareName(move.FromX, move.FromY)
                          + " → " + Board.SquareName(move.ToX, move.ToY);
            Piece victim = gameFlow.GetPiece(move.ToX, move.ToY);
            if (!victim.IsEmpty) text += " (" + PieceName(victim.Type) + " 잡기)";
            else if (move.IsEnPassant) text += " (앙파상)";
            if (move.IsCastle) text += " (캐슬링)";
            if (move.Promotion != PieceType.None) text += " (" + PieceName(move.Promotion) + " 승진)";
            return text;
        }

        public static string PieceName(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return "킹";
                case PieceType.Queen: return "퀸";
                case PieceType.Rook: return "룩";
                case PieceType.Bishop: return "비숍";
                case PieceType.Knight: return "나이트";
                case PieceType.Pawn: return "폰";
                default: return "";
            }
        }

        // ───────────────────────── 내부 ─────────────────────────

        bool HasMoveTo(int x, int y)
        {
            foreach (Move m in legalMoves)
                if (m.ToX == x && m.ToY == y) return true;
            return false;
        }

        bool IsPromotionSquare(int x, int y)
        {
            foreach (Move m in legalMoves)
                if (m.ToX == x && m.ToY == y && m.Promotion != PieceType.None) return true;
            return false;
        }

        Move? FindMoveTo(int x, int y, PieceType promotion)
        {
            foreach (Move m in legalMoves)
                if (m.ToX == x && m.ToY == y && m.Promotion == promotion) return m;
            return null;
        }

        // 3D 보드에는 출발 칸과 승진 칸만 남긴다 (승진 수 네 개가 모두 같은 칸).
        void ShowPromotionOnBoard()
        {
            if (boardView == null || !IsChoosingPromotion) return;
            var moves = new List<Move>();
            foreach (Move m in legalMoves)
                if (m.ToX == promotionX && m.ToY == promotionY) moves.Add(m);
            boardView.ShowSelection(selectedX, selectedY, moves);
        }

        // 3D 보드에는 출발 칸(노랑)과 대기 수 목적지(초록)만 남긴다.
        void ShowPendingOnBoard()
        {
            if (boardView == null || !pendingMove.HasValue) return;
            Move m = pendingMove.Value;
            boardView.ShowSelection(m.FromX, m.FromY, new[] { m });
        }

        void ClearLocal()
        {
            selectedX = selectedY = -1;
            legalMoves.Clear();
            pendingMove = null;
            promotionX = promotionY = -1;
        }

        void RaiseChanged() => Changed?.Invoke();

        void HandleSelectionChanged(int x, int y, IReadOnlyList<Move> moves)
        {
            selectedX = x;
            selectedY = y;
            legalMoves.Clear();
            legalMoves.AddRange(moves);
            pendingMove = null;
            promotionX = promotionY = -1;
            RaiseChanged();
        }

        void HandleSelectionCleared()
        {
            ClearLocal();
            RaiseChanged();
        }

        void HandleGameStarted()
        {
            lastMove = null;
            decidedMove = null;
            ClearLocal();
            RaiseChanged();
        }

        // OnMoveDecided는 연출과 board.MakeMove 전에 온다. 그 사이 기권하면 수가 취소되므로 아직 마지막 수로 삼지 않는다.
        void HandleMoveDecided(Move move)
        {
            decidedMove = move;
            ClearLocal();
            RaiseChanged();
        }

        void HandleBoardChanged()
        {
            if (decidedMove.HasValue)
            {
                lastMove = decidedMove;
                decidedMove = null;
            }
            RaiseChanged();
        }

        void HandleTurnStart(PieceColor side) => RaiseChanged();

        void HandleGameOver(GameResult result)
        {
            // 보통 끝난 판은 OnBoardChanged가 먼저 와서 이미 확정됐다. 남아 있으면 연출 중 기권으로 취소된 수다.
            decidedMove = null;
            ClearLocal();
            RaiseChanged();
        }
    }
}
