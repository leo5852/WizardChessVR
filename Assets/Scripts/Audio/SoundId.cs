namespace WizardChess.Audio
{
    /// <summary>
    /// 효과음 20개 (기획 #9 "효과음"). 이름 옆 주석이 기획서 ID다.
    /// </summary>
    public enum SoundId
    {
        // 체스 기본 (Chess.com 방식)
        Move,           // CH-01 이동: 기물이 칸에 놓일 때
        Capture,        // CH-02 잡기
        Check,          // CH-03 체크 (이동·잡기 대신)
        Castle,         // CH-04 캐슬링
        Promote,        // CH-05 프로모션
        GameStart,      // CH-06 대국 시작: 첫 차례가 시작될 때
        Checkmate,      // CH-07 체크메이트
        Resign,         // CH-08 기권
        Draw,           // CH-09 무승부
        Illegal,        // CH-10 불가: 못 가는 칸에서 확인, 영창 실패

        // 게임 전용
        Blink,          // FX-01 블링크
        Swing,          // FX-02 무기 휘두르기
        Shatter,        // FX-03 기물 깨짐
        PawnAttack,     // FX-04 폰 공격
        BowShot,        // FX-05 활 쏘기
        Footstep,       // FX-06 걷기
        ListenStart,    // VO-01 듣기 시작 (다시 듣기 X도)
        ChantSuccess,   // VO-02 영창 성공
        AiThink,        // AI-01 생각 (반복)
        ButtonClick,    // UI-01 버튼 클릭
    }

    /// <summary>BGM 2곡 (기획 #9 "BGM")</summary>
    public enum BgmId
    {
        None,
        Lobby,          // LB 대기 공간: 타이틀, 대국 설정, 결과
        Game,           // GM 대국: 기물이 떨어지기 시작할 때부터 대국이 끝날 때까지
    }

    /// <summary>소리마다 정해진 성질: 겹칠 때의 순위, 3D/2D, 기본 크기.</summary>
    public readonly struct SoundSpec
    {
        /// <summary>기획서 ID (CH-01 등)</summary>
        public readonly string Code;
        public readonly string Name;
        /// <summary>겹칠 때 살리는 순위 (기획 #9 "소리 크기와 위치"). 1이 가장 중요, BGM은 5.</summary>
        public readonly int Tier;
        /// <summary>true면 3D 공간 음향(월드 고정), false면 2D(헤드 고정)</summary>
        public readonly bool Spatial;
        public readonly float Volume;
        /// <summary>같은 소리가 반복될 때 덜 지겹게 음높이를 이만큼 흔든다 (0.05 = ±5%)</summary>
        public readonly float PitchJitter;

        public SoundSpec(string code, string name, int tier, bool spatial, float volume, float pitchJitter = 0f)
        {
            Code = code; Name = name; Tier = tier; Spatial = spatial; Volume = volume; PitchJitter = pitchJitter;
        }

        public static SoundSpec Of(SoundId id) => Table[(int)id];

        // SoundId 순서와 같아야 한다
        static readonly SoundSpec[] Table =
        {
            new SoundSpec("CH-01", "이동",       3, true,  0.8f, 0.04f),
            new SoundSpec("CH-02", "잡기",       2, true,  1f, 0.03f),
            new SoundSpec("CH-03", "체크",       1, false, 0.8f),
            new SoundSpec("CH-04", "캐슬링",     3, true,  0.8f),
            new SoundSpec("CH-05", "프로모션",   3, true,  0.8f),
            new SoundSpec("CH-06", "대국 시작",  2, false, 0.7f),
            new SoundSpec("CH-07", "체크메이트", 1, false, 0.9f),
            new SoundSpec("CH-08", "기권",       1, false, 0.8f),
            new SoundSpec("CH-09", "무승부",     1, false, 0.8f),
            new SoundSpec("CH-10", "불가",       1, false, 0.4f),
            new SoundSpec("FX-01", "블링크",     3, false, 0.45f, 0.05f),
            new SoundSpec("FX-02", "무기 휘두르기", 3, true, 0.7f, 0.08f),
            new SoundSpec("FX-03", "기물 깨짐",  2, true,  0.9f, 0.06f),
            new SoundSpec("FX-04", "폰 공격",    3, true,  0.8f, 0.05f),
            new SoundSpec("FX-05", "활 쏘기",    3, true,  0.8f, 0.04f),
            new SoundSpec("FX-06", "걷기",       3, true,  0.35f, 0.1f),
            new SoundSpec("VO-01", "듣기 시작",  3, false, 0.5f),
            new SoundSpec("VO-02", "영창 성공",  2, false, 0.7f),
            new SoundSpec("AI-01", "생각",       4, true,  0.35f),
            new SoundSpec("UI-01", "버튼 클릭",  4, false, 0.4f, 0.05f),
        };

        public static int Count => Table.Length;
    }
}
