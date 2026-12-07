using System.Threading.Tasks;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.AI
{
    /// <summary>
    /// AI 공통 인터페이스. 랜덤 AI, Stockfish AI 등을 이 클래스를 상속해서 만든다.
    /// GameFlow는 이 타입만 알기 때문에 AI를 바꿔도 다른 코드는 수정할 필요가 없다.
    /// </summary>
    public abstract class ChessAIBase : MonoBehaviour
    {
        /// <summary>둘 수를 고른다. 실패하면 null을 돌려준다.</summary>
        public abstract Task<Move?> ChooseMoveAsync(Board board);

        /// <summary>
        /// 진행 중이거나 대기 중인 탐색을 버린다. 새 판을 시작하거나 기권할 때 GameFlow가 부른다.
        /// </summary>
        /// <remarks>버려진 요청의 Task는 null로 끝날 수 있다(GameFlow는 이미 그 결과를 기다리지 않는다).
        /// 즉시 답하는 AI는 할 일이 없으므로 기본 구현은 비어 있다.</remarks>
        public virtual void CancelSearch() { }
    }
}
