using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.AI;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.DevTools
{
    /// <summary>
    /// 테스트용 개발자 도구 (런타임 쪽). 메뉴 "WizardChess > 개발자 도구 (체스판 편집)" 창과 함께 쓴다.
    /// </summary>
    /// <remarks>
    /// <para><b>할 수 있는 것</b>: 원하는 배치로 게임 시작, 실행 중에 판 통째로 바꾸기, AI 수를 직접 고르기,
    /// F9 = 시작 배치로 리셋, F10 = AI 수동 모드 켜기/끄기.</para>
    /// <para><b>방식</b>: GameFlow·BoardView에는 판을 바꾸는 공개 함수가 없어서, 개발 2의 코드를 고치지 않으려고
    /// 리플렉션으로 내부 값(board, busy 등)을 직접 바꾼다. 개발 전용이라 릴리스 빌드에서는 꺼진다.
    /// GameFlow/BoardView의 필드 이름이 바뀌면 콘솔에 어떤 이름을 못 찾았는지 나온다.
    /// 나중에 GameFlow에 공식 함수(예: DebugSetPosition)가 생기면 Restart만 그 함수로 바꾸면 된다.</para>
    /// <para>BoardView.Start보다 먼저 시작 배치를 넣어야 해서 실행 순서를 앞당겨 두었다.</para>
    /// </remarks>
    [DefaultExecutionOrder(-100)]
    public class DevBoardTools : MonoBehaviour
    {
        [Tooltip("비워두면 표준 배치. FEN을 넣으면 이 배치로 게임을 시작한다 (개발자 도구 창에서 편집)")]
        [SerializeField] string startFen = "";
        [Tooltip("켜면 AI 차례에 개발자 도구 창에서 AI의 수를 직접 고른다")]
        [SerializeField] bool manualAI;
        [Tooltip("F9: 시작 배치로 리셋, F10: AI 수동 모드 켜기/끄기")]
        [SerializeField] bool hotkeys = true;

        [Header("연결 (비워두면 자동으로 찾음)")]
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;
        [SerializeField] BoardInputAdapter inputAdapter;
        [SerializeField] PlayerBoarding boarding;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        FieldInfo fBoard, fBusy, fGameOver, fResult, fAi, fPieceObjects;
        MethodInfo mBeginTurn, mCheckGameOver, mSpawnAllPieces, mRefreshStatus;
        ManualAI manual;
        bool ready;

        /// <summary>표준 시작 배치</summary>
        public const string StandardFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        public GameFlow Flow => gameFlow;
        public PlayerBoarding Boarding => boarding;
        public ManualAI ManualAI => manual;
        /// <summary>시작 배치 FEN (비어 있으면 표준)</summary>
        public string StartFen => startFen;
        /// <summary>내부 값을 바꿀 준비가 됐는지 (실행 중이고 필요한 필드를 다 찾았을 때)</summary>
        public bool IsReady => ready;
        /// <summary>마지막 오류 메시지</summary>
        public string LastError { get; private set; }

        /// <summary>AI 수동 모드</summary>
        public bool ManualAIMode
        {
            get => manual != null ? manual.ManualMode : manualAI;
            set
            {
                manualAI = value;
                if (manual != null) manual.ManualMode = value;
            }
        }

        // ───────────────────────── 시작 ─────────────────────────

        void Start()
        {
            if (!Debug.isDebugBuild)
            {
                enabled = false;   // 릴리스 빌드에서는 아무것도 하지 않는다
                return;
            }

            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (inputAdapter == null) inputAdapter = FindAnyObjectByType<BoardInputAdapter>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();

            ready = ResolveInternals();
            if (!ready) return;

            // BoardView.Start(기물 생성)와 GameFlow.Start(첫 턴)보다 먼저 실행되므로 보드만 바꿔 두면 된다
            if (!string.IsNullOrWhiteSpace(startFen))
            {
                if (TryParseFen(startFen, out Board b, out string error))
                {
                    fBoard.SetValue(gameFlow, b);
                    Debug.Log("[WizardChess 개발자 도구] 시작 배치: " + startFen);
                }
                else
                {
                    Debug.LogWarning("[WizardChess 개발자 도구] 시작 배치가 잘못돼 표준 배치로 시작합니다: " + error);
                }
            }

            WrapAI();
        }

        bool ResolveInternals()
        {
            if (gameFlow == null || boardView == null)
            {
                LastError = "GameFlow 또는 BoardView를 찾지 못했어요";
                Debug.LogWarning("[WizardChess 개발자 도구] " + LastError);
                return false;
            }

            var gf = typeof(GameFlow);
            var bv = typeof(BoardView);
            fBoard = gf.GetField("board", Any);
            fBusy = gf.GetField("busy", Any);
            fGameOver = gf.GetField("gameOver", Any);
            fResult = gf.GetField("result", Any);
            fAi = gf.GetField("ai", Any);
            mBeginTurn = gf.GetMethod("BeginTurn", Any, null, Type.EmptyTypes, null);
            mCheckGameOver = gf.GetMethod("CheckGameOver", Any, null, Type.EmptyTypes, null);
            fPieceObjects = bv.GetField("pieceObjects", Any);
            mSpawnAllPieces = bv.GetMethod("SpawnAllPieces", Any, null, Type.EmptyTypes, null);
            mRefreshStatus = bv.GetMethod("RefreshStatus", Any, null, Type.EmptyTypes, null);   // 없어도 됨

            var missing = new List<string>();
            if (fBoard == null) missing.Add("GameFlow.board");
            if (fBusy == null) missing.Add("GameFlow.busy");
            if (fGameOver == null) missing.Add("GameFlow.gameOver");
            if (fResult == null) missing.Add("GameFlow.result");
            if (fAi == null) missing.Add("GameFlow.ai");
            if (mBeginTurn == null) missing.Add("GameFlow.BeginTurn()");
            if (mCheckGameOver == null) missing.Add("GameFlow.CheckGameOver()");
            if (fPieceObjects == null) missing.Add("BoardView.pieceObjects");
            if (mSpawnAllPieces == null) missing.Add("BoardView.SpawnAllPieces()");
            if (missing.Count == 0) return true;

            LastError = "GameFlow/BoardView 구조가 바뀌어 찾지 못한 것: " + string.Join(", ", missing);
            Debug.LogWarning("[WizardChess 개발자 도구] " + LastError);
            return false;
        }

        void WrapAI()
        {
            var inner = fAi.GetValue(gameFlow) as ChessAIBase;
            manual = inner as ManualAI;
            if (manual == null)
            {
                manual = gameObject.AddComponent<ManualAI>();
                manual.Inner = inner;
                fAi.SetValue(gameFlow, manual);
            }
            manual.ManualMode = manualAI;
        }

        // ───────────────────────── 단축키 ─────────────────────────

        void Update()
        {
            if (!hotkeys || !ready) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f9Key.wasPressedThisFrame)
                ApplyFen(string.IsNullOrWhiteSpace(startFen) ? StandardFen : startFen);
            if (kb.f10Key.wasPressedThisFrame)
            {
                ManualAIMode = !ManualAIMode;
                Debug.Log("[WizardChess 개발자 도구] AI 수동 모드 " + (ManualAIMode ? "켬" : "끔"));
            }
        }

        // ───────────────────────── 판 바꾸기 ─────────────────────────

        /// <summary>실행 중에 판을 FEN 배치로 통째로 바꾸고 그 배치의 차례부터 다시 시작한다.</summary>
        /// <returns>실패하면 false, 이유는 LastError</returns>
        public bool ApplyFen(string fen)
        {
            if (!Application.isPlaying || !ready)
            {
                LastError = ready ? "Play 중에만 판을 바꿀 수 있어요" : LastError;
                return false;
            }
            if (!TryParseFen(fen, out Board b, out string error))
            {
                LastError = error;
                Debug.LogWarning("[WizardChess 개발자 도구] " + error);
                return false;
            }
            Restart(b);
            LastError = null;
            Debug.Log("[WizardChess 개발자 도구] 판 교체: " + b.ToFen());
            return true;
        }

        void Restart(Board b)
        {
            // 1) 진행 중이던 턴·연출(AI 대기, 이동 애니메이션, 캡처 연출)을 모두 멈춘다. 연출 코루틴은 GameFlow가 돌린다.
            gameFlow.StopAllCoroutines();
            if (manual != null) manual.CancelPending();
            if (boarding != null) boarding.ResetImmediate();

            // 2) 게임 상태 교체
            fBoard.SetValue(gameFlow, b);
            fBusy.SetValue(gameFlow, true);
            fGameOver.SetValue(gameFlow, false);
            fResult.SetValue(gameFlow, GameResult.Ongoing);

            // 3) 3D 기물 다시 만들기
            boardView.ClearHighlights();
            if (inputAdapter != null) inputAdapter.ClearSelection();
            RebuildPieces();
            if (mRefreshStatus != null) mRefreshStatus.Invoke(boardView, null);

            // 4) 이미 끝난 배치가 아니면 그 배치의 차례부터 시작
            bool over = (bool)mCheckGameOver.Invoke(gameFlow, null);
            if (!over) mBeginTurn.Invoke(gameFlow, null);
        }

        void RebuildPieces()
        {
            // 칸(Square_xx)은 그대로 두고 기물과 캡처 연출 대역만 지운다
            foreach (Transform child in boardView.transform)
            {
                bool isPiece = child.GetComponent<BoardCell>() != null && !child.name.StartsWith("Square_");
                bool isStandIn = child.name.EndsWith("_StandIn");
                if (isPiece || isStandIn) Destroy(child.gameObject);
            }
            if (fPieceObjects.GetValue(boardView) is Array arr) Array.Clear(arr, 0, arr.Length);
            mSpawnAllPieces.Invoke(boardView, null);
        }

        // ───────────────────────── FEN 검사 ─────────────────────────

        /// <summary>FEN을 읽고, 게임이 진행될 수 있는 배치인지 검사한다.</summary>
        public static bool TryParseFen(string fen, out Board board, out string error)
        {
            board = null;
            error = null;
            if (string.IsNullOrWhiteSpace(fen))
            {
                error = "FEN이 비어 있어요";
                return false;
            }
            try
            {
                board = Board.FromFen(fen.Trim());
            }
            catch (Exception e)
            {
                error = "FEN 형식 오류: " + e.Message;
                return false;
            }

            int whiteKings = 0, blackKings = 0;
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = board[x, y];
                    if (p.Type == PieceType.King)
                    {
                        if (p.Color == PieceColor.White) whiteKings++; else blackKings++;
                    }
                    if (p.Type == PieceType.Pawn && (y == 0 || y == 7))
                    {
                        error = "폰은 1랭크나 8랭크에 있을 수 없어요 (" + Board.SquareName(x, y) + ")";
                        return false;
                    }
                }
            if (whiteKings != 1 || blackKings != 1)
            {
                error = "킹이 백 " + whiteKings + "개, 흑 " + blackKings + "개예요. 각각 하나씩 있어야 해요";
                return false;
            }

            PieceColor waiting = board.SideToMove == PieceColor.White ? PieceColor.Black : PieceColor.White;
            if (board.IsInCheck(waiting))
            {
                error = "차례가 아닌 쪽(" + (waiting == PieceColor.White ? "백" : "흑") + ")이 체크 상태예요. 실제로 나올 수 없는 배치예요";
                return false;
            }
            return true;
        }
    }
}
