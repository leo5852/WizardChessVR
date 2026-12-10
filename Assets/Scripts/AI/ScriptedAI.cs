using System.Collections.Generic;
using System.Threading.Tasks;
using WizardChess.Core;

namespace WizardChess.AI
{
    /// <summary>
    /// 미리 정한 대본대로만 두는 상대 (튜토리얼, 기획 #7). 수는 UCI(예: g8f6)로 차례대로 준다.
    /// </summary>
    /// <remarks>대본의 수가 그 판에서 둘 수 없는 수이거나 대본이 끝나면 null(GameFlow가 무작위 수로 대신 둔다).</remarks>
    public class ScriptedAI : ChessAIBase
    {
        readonly Queue<string> script = new Queue<string>();

        /// <summary>대본을 새로 넣는다</summary>
        public void SetScript(IEnumerable<string> movesUci)
        {
            script.Clear();
            foreach (var m in movesUci) script.Enqueue(m);
        }

        public override Task<Move?> ChooseMoveAsync(Board board)
        {
            if (script.Count == 0) return Task.FromResult<Move?>(null);
            string uci = script.Dequeue();
            if (board.TryParseUci(uci, out Move move)) return Task.FromResult<Move?>(move);
            UnityEngine.Debug.LogWarning("[WizardChess 튜토리얼] 대본의 수를 둘 수 없습니다: " + uci + "  FEN: " + board.ToFen());
            return Task.FromResult<Move?>(null);
        }
    }
}
