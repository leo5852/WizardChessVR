using System.Threading.Tasks;
using UnityEngine;
using WizardChess.AI;
using WizardChess.Core;

namespace WizardChess.DevTools
{
    /// <summary>
    /// 개발용 AI 껍데기. 평소에는 원래 AI(Stockfish/랜덤)에게 그대로 맡기고,
    /// 수동 모드를 켜면 AI 차례에 멈춰서 개발자 도구 창에서 고른 수를 둔다.
    /// </summary>
    /// <remarks>
    /// GameFlow는 AI가 돌려주는 수를 그대로 두므로, Submit에는 반드시 PendingBoard의 합법수를 넣어야 한다.
    /// 개발자 도구 창은 합법수 목록만 버튼으로 보여주므로 안전하다.
    /// </remarks>
    public class ManualAI : ChessAIBase
    {
        /// <summary>원래 AI. 수동 모드가 아닐 때와 "AI에게 맡기기"를 누를 때 쓴다.</summary>
        public ChessAIBase Inner { get; set; }

        /// <summary>켜면 AI 차례에 직접 수를 고를 때까지 기다린다.</summary>
        public bool ManualMode
        {
            get => manualMode;
            set
            {
                manualMode = value;
                if (!value && IsWaiting) Delegate();   // 끄면 기다리던 수는 원래 AI에게 넘긴다
            }
        }

        /// <summary>AI 차례에 수를 기다리는 중인지</summary>
        public bool IsWaiting => pending != null;
        /// <summary>기다리는 동안의 보드 (복사본). 합법수 목록을 보여줄 때 쓴다.</summary>
        public Board PendingBoard { get; private set; }

        bool manualMode;
        TaskCompletionSource<Move?> pending;

        public override Task<Move?> ChooseMoveAsync(Board board)
        {
            if (!manualMode) return AskInner(board);

            PendingBoard = board;
            pending = new TaskCompletionSource<Move?>();
            Debug.Log("[WizardChess 개발자 도구] AI 차례: 개발자 도구 창에서 수를 고르세요");
            return pending.Task;
        }

        /// <summary>고른 수를 AI의 수로 둔다. PendingBoard의 합법수여야 한다.</summary>
        public void Submit(Move move)
        {
            var p = pending;
            Clear();
            if (p != null) p.TrySetResult(move);
        }

        /// <summary>기다리던 수를 원래 AI에게 맡긴다.</summary>
        public void Delegate()
        {
            var p = pending;
            var b = PendingBoard;
            Clear();
            if (p == null) return;
            AskInner(b).ContinueWith(t => p.TrySetResult(t.IsFaulted || t.IsCanceled ? null : t.Result));
        }

        /// <summary>판을 통째로 바꿀 때 기다리던 수를 버린다 (GameFlow 쪽 코루틴은 따로 멈춘다).</summary>
        public void CancelPending()
        {
            Clear();
        }

        /// <summary>새 판·기권 때 GameFlow가 부른다. 기다리던 수와 원래 AI의 탐색을 모두 버린다.</summary>
        public override void CancelSearch()
        {
            var p = pending;
            Clear();
            if (p != null) p.TrySetResult(null);
            if (Inner != null && Inner != this) Inner.CancelSearch();
        }

        void Clear()
        {
            pending = null;
            PendingBoard = null;
        }

        Task<Move?> AskInner(Board board)
        {
            if (Inner != null && Inner != this) return Inner.ChooseMoveAsync(board);
            return Task.FromResult(RandomAI.PickMove(board));
        }
    }
}
