namespace WizardChess.Audio
{
    /// <summary>
    /// 소리 ID. 구글 시트 "사운드 에셋 목록"의 ID와 같다. 소리 파일은 SoundLibrary 에셋에서 ID에 연결한다.
    /// </summary>
    public static class SoundIds
    {
        // BGM
        /// <summary>대기 공간 (타이틀·대국 설정·결과). 루프</summary>
        public const string BgmLobby = "LB";
        /// <summary>대국 중. 루프, 영창 듣는 동안 작게</summary>
        public const string BgmGame = "GM";

        // UI
        /// <summary>버튼 클릭 (메뉴, 지휘 패널, 확인)</summary>
        public const string Click = "UI-01";

        // 체스
        public const string Move = "CH-01";
        /// <summary>착지. 나이트나 캐슬링 중인 룩이 점프해서 이동할 때만</summary>
        public const string Land = "CH-02";
        /// <summary>체크. 하늘 음성 "Check."와 같이 나온다</summary>
        /// <remarks>원본이 작아서 리미터로 키운 "Drum Hit 2 (Loud).wav"를 쓴다</remarks>
        public const string Check = "CH-03";
        public const string Castle = "CH-04";
        public const string Promotion = "CH-05";
        /// <summary>대국 시작</summary>
        public const string GameStart = "CH-06";
        /// <summary>체크메이트 (튜토리얼 끝에도 사용). 하늘 음성 "Checkmate."와 같이 나온다</summary>
        public const string Checkmate = "CH-07";
        /// <summary>기권</summary>
        public const string Resign = "CH-08";
        /// <summary>무승부</summary>
        public const string Draw = "CH-09";
        /// <summary>불가 (못 가는 칸, 영창 실패)</summary>
        public const string Denied = "CH-10";

        // 전투·이동 (연출 쪽에서 붙인다)
        /// <summary>블링크 진입, 어두워질 때 (탑승 교체, 캐슬링 때도 사용). Soft Whoosh 01</summary>
        public const string BlinkIn = "FX-01-IN";
        /// <summary>블링크 탈출, 밝아질 때. Soft Whoosh 02</summary>
        public const string BlinkOut = "FX-01-OUT";
        public const string Swing = "FX-02";
        public const string Shatter = "FX-03";
        public const string BowDraw = "FX-04";
        public const string BowShoot = "FX-05";
        public const string Footstep = "FX-06";

        // 영창
        /// <summary>듣기 시작 (다시 듣기에도 사용)</summary>
        public const string ListenStart = "VO-01";
        /// <summary>영창 성공</summary>
        public const string ChantSuccess = "VO-02";

        // AI
        /// <summary>AI 생각 (적 킹 위 마법진)</summary>
        public const string AiThinking = "AI-01";
    }
}
