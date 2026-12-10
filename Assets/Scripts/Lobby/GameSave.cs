using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 대국 저장 한 칸 (기획 #7 "저장과 이어하기"): 판의 배치, 내 진영, 난이도, 지금까지 둔 수의 기록.
    /// </summary>
    /// <remarks>
    /// <para>둔 수의 기록을 넣는 이유: 같은 배치 3회 반복 무승부를 이어하기 뒤에도 똑같이 판정하려면 지난 배치를 알아야 한다.
    /// 그래서 "처음 배치(FEN) + 둔 수(UCI) 목록"으로 저장하고, 이어할 때 처음부터 다시 두어 판을 만든다
    /// (<see cref="GameFlow.ResumeGame"/>). 지금 배치(FEN)는 확인용으로 같이 둔다.</para>
    /// <para>저장되는 판은 늘 "내 턴이 시작된 순간"이다. 확정하지 않은 이동은 저장되지 않는다.</para>
    /// <para>기기의 Application.persistentDataPath에 JSON 파일 하나로 둔다. 진행 기록(<see cref="GameProgress"/>)과는 따로다.</para>
    /// </remarks>
    public static class GameSave
    {
        const string FileName = "wizardchess_save.json";
        const int Version = 1;

        [Serializable]
        public class Data
        {
            public int version = Version;
            /// <summary>처음 배치 (표준 배치면 표준 FEN)</summary>
            public string startFen;
            /// <summary>지금까지 둔 수 (UCI, 예: e2e4)</summary>
            public List<string> moves = new List<string>();
            /// <summary>저장한 순간의 배치 (확인용)</summary>
            public string fen;
            /// <summary>내 진영 (0 = 백, 1 = 흑)</summary>
            public int playerColor;
            /// <summary>난이도 (Difficulty)</summary>
            public int difficulty;
            /// <summary>저장한 때 (기기 시각, 로그용)</summary>
            public string savedAt;

            public PieceColor PlayerColor => playerColor == 0 ? PieceColor.White : PieceColor.Black;
            public Difficulty Level => (Difficulty)Mathf.Clamp(difficulty, 0, DifficultyInfo.Count - 1);
        }

        static Data cached;
        static bool loaded;

        static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>대국 저장이 있는지 (타이틀의 이어하기를 켤지)</summary>
        public static bool HasSave => Load() != null;

        /// <summary>저장된 대국. 없거나 읽을 수 없으면 null</summary>
        public static Data Load()
        {
            if (loaded) return cached;
            loaded = true;
            cached = null;
            try
            {
                if (!File.Exists(FilePath)) return null;
                var data = JsonUtility.FromJson<Data>(File.ReadAllText(FilePath));
                if (data == null || string.IsNullOrEmpty(data.startFen) || data.version != Version) return null;
                cached = data;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WizardChess 저장] 대국 저장을 읽지 못했습니다: " + e.Message);
            }
            return cached;
        }

        /// <summary>저장한다 (같은 칸을 덮어쓴다)</summary>
        public static bool Write(Data data)
        {
            if (data == null) return false;
            data.version = Version;
            data.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data));
                // 쓰는 도중 꺼져도 앞의 저장이 남도록 다 쓴 뒤 바꿔 넣는다
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
                cached = data;
                loaded = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WizardChess 저장] 저장하지 못했습니다: " + e.Message);
                return false;
            }
        }

        /// <summary>대국 저장을 지운다 (결과 화면이 나올 때, 새 게임을 시작할 때)</summary>
        public static void Delete()
        {
            cached = null;
            loaded = true;
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[WizardChess 저장] 대국 저장을 지우지 못했습니다: " + e.Message);
            }
        }
    }
}
