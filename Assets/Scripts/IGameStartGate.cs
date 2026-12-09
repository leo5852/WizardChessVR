using System.Collections;

namespace WizardChess
{
    /// <summary>
    /// 판이 시작된 뒤 첫 턴 전에 끝나기를 기다릴 일 (예: 플레이어가 탑승할 기물을 고르는 것, 기획 #4).
    /// </summary>
    /// <remarks>
    /// <para>GameFlow.AddStartGate로 등록하고(보통 OnEnable), RemoveStartGate로 해제한다(OnDisable).</para>
    /// <para>OnGameStarted 다음에 등록된 순서대로 하나씩 돌리고, 모두 끝나야 첫 OnTurnStart가 나간다.
    /// 그동안 GameFlow는 바쁜 상태라 플레이어도 AI도 수를 두지 못한다.</para>
    /// <para>새 판·기권으로 GameFlow가 코루틴을 멈추면 기다리던 것도 같이 멈춘다.</para>
    /// </remarks>
    public interface IGameStartGate
    {
        /// <summary>첫 턴을 시작해도 될 때 끝나는 코루틴.</summary>
        IEnumerator BeforeFirstTurn();
    }
}
