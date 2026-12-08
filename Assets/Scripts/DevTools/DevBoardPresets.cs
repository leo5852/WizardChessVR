namespace WizardChess.DevTools
{
    /// <summary>테스트용 배치 모음 (FEN). 플레이어는 백 기준.</summary>
    public static class DevBoardPresets
    {
        public struct Preset
        {
            public string Name;
            public string Fen;
            public string Note;
            public Preset(string name, string fen, string note) { Name = name; Fen = fen; Note = note; }
        }

        public static readonly Preset[] All =
        {
            new Preset("표준 시작",
                "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
                "일반 게임"),
            new Preset("처치 연습 (모든 기물)",
                "4k3/p6p/4p3/3p4/7Q/2N4B/5n2/R3K3 w - - 0 1",
                "나이트 c3→d5, 비숍 h3→e6, 룩 a1→a7, 퀸 h4→h7, 킹 e1→f2 모두 바로 잡을 수 있음"),
            new Preset("내 기물이 잡힘",
                "4k3/8/8/3p4/4N3/8/8/4K3 w - - 0 1",
                "나이트 e4에 탑승 → 내 수로 킹 이동 → AI 수동 모드에서 d5xe4 → 페이드·갈아타기 선택(킹만 남아 자동 탑승)"),
            new Preset("걷기 이동 (킹)",
                "4k3/8/8/8/8/8/8/4K3 w - - 0 1",
                "킹은 한 칸씩만 움직여서 실제로 걸어서 이동하기 좋음. 보드 맞추기도 확인"),
            new Preset("체크메이트 한 수 전",
                "6k1/5ppp/8/8/8/8/8/R5K1 w - - 0 1",
                "룩 a1→a8 체크메이트. 결과 처리 확인용"),
            new Preset("승진 직전",
                "4k3/1P6/8/8/8/8/8/4K3 w - - 0 1",
                "폰 b7→b8 (퀸 자동 승진)"),
            new Preset("캐슬링",
                "r3k2r/pppppppp/8/8/8/8/PPPPPPPP/R3K2R w KQkq - 0 1",
                "룩에 탑승한 채 킹으로 캐슬링하면 시점이 룩을 따라가는지 확인"),
            new Preset("앙파상",
                "4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1",
                "폰 e5→d6, 잡히는 폰이 도착 칸이 아닌 d5에 있음"),
        };
    }
}
