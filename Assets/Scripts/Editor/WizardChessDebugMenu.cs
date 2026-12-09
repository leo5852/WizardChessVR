using UnityEditor;
using UnityEngine;

namespace WizardChess.EditorTools
{
    /// <summary>
    /// 상단 메뉴 WizardChess > 디버그. GameFlow·BoardView 컴포넌트의 "디버그/..." 메뉴와 같은 기능을
    /// 씬에서 컴포넌트를 찾아 부른다. Play 중에만 켜진다.
    /// </summary>
    /// <remarks>FEN과 UCI 수는 GameFlow 인스펙터의 Debug Fen / Debug Move Uci 값을 쓴다.
    /// 지휘 패널 항목은 CommandPanel 인스펙터의 Debug Moves 값을 쓴다.</remarks>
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

        // ── 소리 ── 판을 차려 두고 "룩 a1→a8 두기"를 누르면 장군 소리와 하늘 음성이 난다

        const string CheckFen = "4k3/8/8/8/8/8/8/R3K3 w - - 0 1";       // Ra8+ (체크)
        const string CheckmateFen = "6k1/5ppp/8/8/8/8/8/R5K1 w - - 0 1"; // Ra8# (체크메이트)

        [MenuItem(Root + "소리/체크 판 차리기", false, 70)]
        static void CheckBoard() { Flow()?.StartNewGame(Core.PieceColor.White, CheckFen); }

        [MenuItem(Root + "소리/체크메이트 판 차리기", false, 71)]
        static void CheckmateBoard() { Flow()?.StartNewGame(Core.PieceColor.White, CheckmateFen); }

        [MenuItem(Root + "소리/룩 a1→a8 두기", false, 72)]
        static void RookToA8()
        {
            var flow = Flow();
            if (flow == null) return;
            foreach (Core.Move move in flow.GetLegalMoves())
            {
                if (move.ToUci() != "a1a8") continue;
                Debug.Log("[WizardChess 디버그] a1a8 → " + (flow.TrySubmitPlayerMove(move) ? "제출됨" : "거부됨"));
                return;
            }
            Debug.LogWarning("[WizardChess 디버그] a1a8을 둘 수 없어요. 먼저 판을 차리세요");
        }

        // ── 지휘 패널 ──

        [MenuItem(Root + "지휘 패널/열기·닫기", false, 80)]
        static void PanelToggle() { Panel()?.Toggle(); PanelLog(); }

        [MenuItem(Root + "지휘 패널/다음 디버그 수 고르기", false, 81)]
        static void PanelPick() { Panel()?.DebugPickNextMove(); }

        [MenuItem(Root + "지휘 패널/확정", false, 82)]
        static void PanelConfirm() { Panel()?.DebugConfirm(); }

        [MenuItem(Root + "지휘 패널/취소", false, 83)]
        static void PanelCancel()
        {
            var panel = Panel();
            if (panel == null) return;
            panel.GetComponent<Command.CommandMode>().Cancel();
            PanelLog();
        }

        [MenuItem(Root + "지휘 패널/기권 버튼", false, 84)]
        static void PanelResign() { Panel()?.DebugPressResign(); }

        [MenuItem(Root + "지휘 패널/승진 고르기/퀸", false, 90)]
        static void PanelPromoteQueen() { Panel()?.DebugChoosePromotion(Core.PieceType.Queen); }

        [MenuItem(Root + "지휘 패널/승진 고르기/나이트", false, 91)]
        static void PanelPromoteKnight() { Panel()?.DebugChoosePromotion(Core.PieceType.Knight); }

        [MenuItem(Root + "지휘 패널/승진 고르기/룩", false, 92)]
        static void PanelPromoteRook() { Panel()?.DebugChoosePromotion(Core.PieceType.Rook); }

        [MenuItem(Root + "지휘 패널/승진 고르기/비숍", false, 93)]
        static void PanelPromoteBishop() { Panel()?.DebugChoosePromotion(Core.PieceType.Bishop); }

        [MenuItem(Root + "지휘 패널/음성 흉내/대사 읽기", false, 100)]
        static void VoiceReadLine() { Voice()?.DebugReadLine(); }

        [MenuItem(Root + "지휘 패널/음성 흉내/Cancel (Castle을 잘못 들음)", false, 101)]
        static void VoiceCancelMisheard() { Voice()?.DebugSend("Cancel"); }

        [MenuItem(Root + "지휘 패널/음성 흉내/대사 읽기 (Knight!)", false, 102)]
        static void VoiceReadLineKnight() { Voice()?.DebugReadLine(Core.PieceType.Knight); }

        [MenuItem(Root + "지휘 패널/마이크/다시 듣기 (왼손 X)", false, 130)]
        static void MicStart() { Mic()?.StartTalking(); }

        [MenuItem(Root + "지휘 패널/마이크/지금 끊고 보내기", false, 131)]
        static void MicStop() { Mic()?.StopTalking(); }

        [MenuItem(Root + "지휘 패널/음성 흉내/들은 말 보내기 (Debug Phrase)", false, 120)]
        static void VoicePhrase() { Voice()?.DebugSendPhrase(); }

        [MenuItem(Root + "지휘 패널/상태 출력", false, 85)]
        static void PanelLog()
        {
            var panel = Panel();
            if (panel != null) Debug.Log("[WizardChess 디버그] 패널: " + panel.DebugDescribe());
        }

        // 모든 항목은 Play 중에만 누를 수 있다
        [MenuItem(Root + "지휘 패널/열기·닫기", true)]
        [MenuItem(Root + "지휘 패널/다음 디버그 수 고르기", true)]
        [MenuItem(Root + "지휘 패널/확정", true)]
        [MenuItem(Root + "지휘 패널/취소", true)]
        [MenuItem(Root + "지휘 패널/기권 버튼", true)]
        [MenuItem(Root + "지휘 패널/상태 출력", true)]
        [MenuItem(Root + "지휘 패널/음성 흉내/대사 읽기", true)]
        [MenuItem(Root + "지휘 패널/음성 흉내/Cancel (Castle을 잘못 들음)", true)]
        [MenuItem(Root + "지휘 패널/음성 흉내/대사 읽기 (Knight!)", true)]
        [MenuItem(Root + "지휘 패널/음성 흉내/들은 말 보내기 (Debug Phrase)", true)]
        [MenuItem(Root + "지휘 패널/마이크/다시 듣기 (왼손 X)", true)]
        [MenuItem(Root + "지휘 패널/마이크/지금 끊고 보내기", true)]
        [MenuItem(Root + "지휘 패널/승진 고르기/퀸", true)]
        [MenuItem(Root + "지휘 패널/승진 고르기/나이트", true)]
        [MenuItem(Root + "지휘 패널/승진 고르기/룩", true)]
        [MenuItem(Root + "지휘 패널/승진 고르기/비숍", true)]
        [MenuItem(Root + "소리/체크 판 차리기", true)]
        [MenuItem(Root + "소리/체크메이트 판 차리기", true)]
        [MenuItem(Root + "소리/룩 a1→a8 두기", true)]
        [MenuItem(Root + "기권", true)]
        [MenuItem(Root + "재대결 (백)", true)]
        [MenuItem(Root + "재대결 (흑)", true)]
        [MenuItem(Root + "FEN으로 시작", true)]
        [MenuItem(Root + "수 두기 (UCI)", true)]
        [MenuItem(Root + "상태 출력", true)]
        [MenuItem(Root + "기물 수 출력", true)]
        static bool IsPlaying() { return Application.isPlaying; }

        static Command.WitVoiceInput Mic()
        {
            var mic = Object.FindAnyObjectByType<Command.WitVoiceInput>();
            if (mic == null) Debug.LogWarning("[WizardChess 디버그] 씬에 WitVoiceInput이 없어요");
            return mic;
        }

        static Command.VoiceCommand Voice()
        {
            var voice = Object.FindAnyObjectByType<Command.VoiceCommand>();
            if (voice == null) Debug.LogWarning("[WizardChess 디버그] 씬에 VoiceCommand가 없어요");
            return voice;
        }

        static Command.CommandPanel Panel()
        {
            var panel = Object.FindAnyObjectByType<Command.CommandPanel>();
            if (panel == null) Debug.LogWarning("[WizardChess 디버그] 씬에서 CommandPanel을 찾지 못했어요");
            return panel;
        }

        static GameFlow Flow()
        {
            var flow = Object.FindAnyObjectByType<GameFlow>();
            if (flow == null) Debug.LogWarning("[WizardChess 디버그] 씬에서 GameFlow를 찾지 못했어요");
            return flow;
        }
    }
}
