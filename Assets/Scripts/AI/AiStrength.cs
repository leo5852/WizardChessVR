namespace WizardChess.AI
{
    /// <summary>
    /// AI 세기. 일정 비율로 일부러 약한 수를 섞고, 나머지는 Stockfish로 둔다.
    /// </summary>
    /// <remarks>
    /// Stockfish는 가장 약한 설정에서도 목표 레이팅보다 훨씬 강하고, 레이팅 지정(UCI_Elo)은 1320 아래로 내려가지 않는다(기획 #7).
    /// 그래서 쉬움·보통·어려움은 약한 수를 섞어 목표에 맞춘다. 수치는 초안이고 팀 대국으로 보정한다.
    /// </remarks>
    public struct AiStrength
    {
        /// <summary>이 확률로 Stockfish 대신 약한 수를 둔다 (0~1)</summary>
        public float weakMoveChance;
        /// <summary>약한 수를 둘 때 바로 잡을 수 있는 기물은 잡는다 (몇 수 앞은 보지 않음). 끄면 완전히 아무 수</summary>
        public bool greedyWeakMove;
        /// <summary>Stockfish Skill Level (0~20)</summary>
        public int skillLevel;
        /// <summary>탐색 깊이. moveTimeMs가 0일 때 쓴다</summary>
        public int depth;
        /// <summary>0보다 크면 UCI_LimitStrength + UCI_Elo로 둔다 (1320 이상만 된다)</summary>
        public int elo;
        /// <summary>0보다 크면 깊이 대신 이 시간(ms)만큼 생각한다</summary>
        public int moveTimeMs;
    }
}
