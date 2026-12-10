using System;

namespace WizardChess
{
    /// <summary>
    /// 일시정지 상태 (기획 #1·#4·#6). 일시정지 메뉴(<c>Lobby.PauseMenu</c>)가 켜고 끈다.
    /// </summary>
    /// <remarks>
    /// <para>일시정지하면 Time.timeScale을 0으로 두어 AI 대기·연출·애니메이션이 그 자리에서 멈춘다(머리 추적은 그대로).
    /// 버튼 입력(A·B·X·Y·그립)과 수 제출은 이 값을 보고 무시한다.</para>
    /// </remarks>
    public static class GamePause
    {
        /// <summary>일시정지 중인지</summary>
        public static bool IsPaused { get; private set; }

        /// <summary>일시정지·재개가 바뀜. 인자는 새 상태</summary>
        public static event Action<bool> Changed;

        internal static void Set(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Changed?.Invoke(paused);
        }

        /// <summary>씬을 다시 불러올 때 등, 메뉴 없이 상태만 되돌린다</summary>
        public static void ForceResume()
        {
            UnityEngine.Time.timeScale = 1f;
            Set(false);
        }
    }
}
