using UnityEngine;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 진행 기록 (기획 #7): 열린 난이도, 튜토리얼을 마쳤는지. 게임 전체에 하나이고 지우지 않는다.
    /// </summary>
    /// <remarks>
    /// <para>기기에 PlayerPrefs로 저장한다. 두던 판(이어하기)은 따로 <see cref="GameSave"/>가 맡는다.</para>
    /// <para>처음에는 초심자만 열려 있고, 한 단계를 이기면 바로 다음 단계가 열린다. 열린 단계는 다시 잠기지 않는다.</para>
    /// <para>발표용 빌드는 초심자·중급·고급이 처음부터 열려 있고, 마스터만 고급을 이겨야 열린다.</para>
    /// </remarks>
    public static class GameProgress
    {
        const string UnlockedKey = "WizardChess.Progress.Unlocked";       // 열린 단계 수 (1 = 초심자만)
        const string TutorialKey = "WizardChess.Progress.TutorialDone";

        /// <summary>발표용 빌드인지. 대기 공간(LobbyMenu)이 인스펙터 값으로 정한다</summary>
        public static bool DemoBuild { get; set; }

        /// <summary>열린 단계 수 (1~4)</summary>
        public static int UnlockedCount
        {
            get
            {
                int saved = Mathf.Clamp(PlayerPrefs.GetInt(UnlockedKey, 1), 1, DifficultyInfo.Count);
                return DemoBuild ? Mathf.Max(saved, (int)Difficulty.Hard + 1) : saved;
            }
        }

        public static bool IsUnlocked(Difficulty d) => (int)d < UnlockedCount;

        /// <summary>가장 높은 열린 단계</summary>
        public static Difficulty HighestUnlocked => (Difficulty)(UnlockedCount - 1);

        public static bool TutorialDone
        {
            get => PlayerPrefs.GetInt(TutorialKey, 0) == 1;
            set { PlayerPrefs.SetInt(TutorialKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>대국 저장이 있는지 (없으면 타이틀의 이어하기는 회색)</summary>
        public static bool HasSavedGame => GameSave.HasSave;

        /// <summary>
        /// 이긴 판을 기록한다. 바로 다음 단계가 새로 열렸으면 그 단계를 돌려준다.
        /// 진 판·기권·무승부는 부르지 않는다.
        /// </summary>
        public static Difficulty? RecordWin(Difficulty won)
        {
            int next = (int)won + 1;
            if (next >= DifficultyInfo.Count) return null;   // 마스터: "모든 단계를 이겼습니다"
            int saved = Mathf.Clamp(PlayerPrefs.GetInt(UnlockedKey, 1), 1, DifficultyInfo.Count);
            if (next < saved) return null;   // 이미 열려 있음
            bool wasOpen = IsUnlocked((Difficulty)next);   // 발표용 빌드는 저장값과 상관없이 열려 있을 수 있다
            PlayerPrefs.SetInt(UnlockedKey, next + 1);
            PlayerPrefs.Save();
            return wasOpen ? (Difficulty?)null : (Difficulty)next;
        }

        /// <summary>진행 기록을 처음 상태로 (개발용)</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(UnlockedKey);
            PlayerPrefs.DeleteKey(TutorialKey);
            PlayerPrefs.Save();
        }
    }
}
