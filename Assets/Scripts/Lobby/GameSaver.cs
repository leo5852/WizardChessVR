using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 대국 저장 시점 (기획 #7): ① 내 턴이 시작될 때마다 자동 저장 ② 일시정지 메뉴의 저장 ③ 나갈 때
    /// (타이틀로, Quest 홈 메뉴, 헤드셋을 벗어 앱이 멈출 때). 대국이 끝나 결과 화면이 나오면 지운다.
    /// </summary>
    /// <remarks>
    /// <para>어느 경우든 저장되는 판은 "지금 내 턴이 시작된 순간"이다. 그래서 내 턴이 시작될 때 찍어 둔 판을
    /// ②·③에서 다시 쓴다. 확정하지 않은 이동은 저장되지 않는다.</para>
    /// <para>대기 공간에서 시작한 판(새 게임·이어하기)만 저장한다. 튜토리얼과 개발자 도구 판은 저장하지 않는다(<see cref="Active"/>).</para>
    /// </remarks>
    public class GameSaver : MonoBehaviour
    {
        [SerializeField] GameFlow gameFlow;

        /// <summary>지금 판을 저장하는지. 대기 공간이 새 게임·이어하기를 시작할 때 켠다</summary>
        public static bool Active { get; set; }
        /// <summary>지금 판의 난이도 (저장에 같이 넣는다)</summary>
        public static Difficulty CurrentDifficulty { get; set; }

        static GameSaver instance;
        GameSave.Data snapshot;

        void Awake()
        {
            instance = this;
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            Active = false;   // 씬을 다시 불러오면 대기 공간부터
        }

        void OnEnable()
        {
            if (gameFlow == null) return;
            gameFlow.OnTurnStart += HandleTurnStart;
            gameFlow.OnGameOver += HandleGameOver;
            gameFlow.OnGameStarted += HandleGameStarted;
        }

        void OnDisable()
        {
            if (gameFlow == null) return;
            gameFlow.OnTurnStart -= HandleTurnStart;
            gameFlow.OnGameOver -= HandleGameOver;
            gameFlow.OnGameStarted -= HandleGameStarted;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void HandleGameStarted()
        {
            snapshot = null;
        }

        void HandleTurnStart(PieceColor side)
        {
            if (!Active || gameFlow.IsGameOver || side != gameFlow.PlayerColor) return;
            gameFlow.GetRecord(out string firstFen, out var moves);
            snapshot = new GameSave.Data
            {
                startFen = firstFen,
                moves = moves,
                fen = gameFlow.ToFen(),
                playerColor = gameFlow.PlayerColor == PieceColor.White ? 0 : 1,
                difficulty = (int)CurrentDifficulty,
            };
            if (GameSave.Write(snapshot))
                Debug.Log("[WizardChess 저장] 자동 저장: " + moves.Count + "수, " + snapshot.fen);
        }

        void HandleGameOver(GameResult result)
        {
            if (!Active) return;
            // 대국이 끝나 결과 화면이 나올 때 지운다 (기권도 패배라 같이 지운다)
            GameSave.Delete();
            snapshot = null;
            Active = false;
            Debug.Log("[WizardChess 저장] 대국이 끝나 저장을 지웠습니다");
        }

        /// <summary>
        /// 지금 판을 저장한다 (일시정지 메뉴의 저장, 타이틀로). 저장되는 판은 이번 내 턴이 시작된 순간이다.
        /// </summary>
        /// <returns>저장할 판이 없으면 false (튜토리얼, 아직 첫 내 턴 전 등)</returns>
        public static bool SaveNow()
        {
            if (instance == null || !Active || instance.snapshot == null) return false;
            return GameSave.Write(instance.snapshot);
        }

        /// <summary>저장할 수 있는 판인지 (일시정지 메뉴의 저장 버튼을 켤지)</summary>
        public static bool CanSave => instance != null && Active && instance.snapshot != null;

        // 나갈 때 저장: Quest 홈 메뉴로 가거나 헤드셋을 벗으면 앱이 멈추거나 포커스를 잃는다
        void OnApplicationPause(bool paused)
        {
            if (paused) SaveNow();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) SaveNow();
        }

        void OnApplicationQuit()
        {
            SaveNow();
        }
    }
}
