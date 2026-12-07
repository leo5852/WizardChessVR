using UnityEditor;
using UnityEngine;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 상단 메뉴 WizardChess > 디버그. GameFlow·BoardView 컴포넌트의 "디버그/..." 메뉴와 같은 기능을
    /// 씬에서 컴포넌트를 찾아 부른다. Play 중에만 켜진다.
    /// </summary>
    /// <remarks>FEN과 UCI 수는 GameFlow 인스펙터의 Debug Fen / Debug Move Uci 값을 쓴다.</remarks>
    static class WizardChessDebugMenu
    {
        const string Root = "WizardChess/디버그/";

        [MenuItem(Root + "기권", false, 0)]
        static void Resign() { Flow()?.DebugResign(); }

        [MenuItem(Root + "재대결 (백)", false, 20)]
        static void RestartWhite() { Flow()?.DebugRestartWhite(); }

        [MenuItem(Root + "재대결 (흑)", false, 21)]
        static void RestartBlack() { Flow()?.DebugRestartBlack(); }

        [MenuItem(Root + "FEN으로 시작", false, 22)]
        static void StartFromFen() { Flow()?.DebugStartFromFen(); }

        [MenuItem(Root + "수 두기 (UCI)", false, 40)]
        static void SubmitMove() { Flow()?.DebugSubmitMove(); }

        [MenuItem(Root + "상태 출력", false, 60)]
        static void LogState() { Flow()?.DebugLogState(); }

        [MenuItem(Root + "기물 수 출력", false, 61)]
        static void LogPieceCount()
        {
            var view = Object.FindAnyObjectByType<BoardView>();
            if (view != null) view.DebugLogPieceCount();
            else Debug.LogWarning("[WizardChess 디버그] 씬에서 BoardView를 찾지 못했어요");
        }

        // 모든 항목은 Play 중에만 누를 수 있다
        [MenuItem(Root + "기권", true)]
        [MenuItem(Root + "재대결 (백)", true)]
        [MenuItem(Root + "재대결 (흑)", true)]
        [MenuItem(Root + "FEN으로 시작", true)]
        [MenuItem(Root + "수 두기 (UCI)", true)]
        [MenuItem(Root + "상태 출력", true)]
        [MenuItem(Root + "기물 수 출력", true)]
        static bool IsPlaying() { return Application.isPlaying; }

        static GameFlow Flow()
        {
            var flow = Object.FindAnyObjectByType<GameFlow>();
            if (flow == null) Debug.LogWarning("[WizardChess 디버그] 씬에서 GameFlow를 찾지 못했어요");
            return flow;
        }
    }
}
