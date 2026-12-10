using WizardChess.AI;

namespace WizardChess.Lobby
{
    /// <summary>난이도 4단계 (기획 #7). 숫자 순서가 해금 순서다.</summary>
    public enum Difficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
        Master = 3,
    }

    /// <summary>난이도별 이름, 목표 레이팅, 설명, AI 세기</summary>
    public static class DifficultyInfo
    {
        public const int Count = 4;

        public static string Name(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return "초심자";
                case Difficulty.Normal: return "중급";
                case Difficulty.Hard: return "고급";
                default: return "마스터";
            }
        }

        /// <summary>목표 레이팅 (기획 #7)</summary>
        public static int TargetRating(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return 200;
                case Difficulty.Normal: return 550;
                case Difficulty.Hard: return 1000;
                default: return 1800;
            }
        }

        /// <summary>상대하는 느낌 (대국 설정 카드에 한 줄로)</summary>
        public static string Feel(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return "규칙만 알면 이길 수 있다";
                case Difficulty.Normal: return "몇 수 앞은 보지 못한다";
                case Difficulty.Hard: return "기본 전술을 쓴다";
                default: return "실수가 거의 없다";
            }
        }

        /// <summary>
        /// AI 세기 (초안). 수를 고르는 시간은 3초를 넘지 않는다(기획 #7): 깊이를 낮게 두고, 마스터만 1초 생각한다.
        /// </summary>
        public static AiStrength Strength(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy:
                    // 기물을 자주 그냥 내준다: 대부분 아무 수
                    return new AiStrength { weakMoveChance = 0.8f, greedyWeakMove = false, skillLevel = 0, depth = 1 };
                case Difficulty.Normal:
                    // 바로 잡을 수 있는 기물은 잡지만, 몇 수 앞은 보지 못한다
                    return new AiStrength { weakMoveChance = 0.4f, greedyWeakMove = true, skillLevel = 0, depth = 2 };
                case Difficulty.Hard:
                    // 기본 전술을 쓰고, 큰 실수는 가끔만 한다
                    return new AiStrength { weakMoveChance = 0.1f, greedyWeakMove = true, skillLevel = 4, depth = 6 };
                default:
                    // 실수가 거의 없다: Stockfish 레이팅 지정
                    return new AiStrength { weakMoveChance = 0f, skillLevel = 20, elo = 1800, moveTimeMs = 1000 };
            }
        }
    }
}
