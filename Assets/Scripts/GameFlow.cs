using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WizardChess.AI;
using WizardChess.Core;

namespace WizardChess
{
    /// <summary>
    /// 게임 상태를 소유하고 턴을 진행한다: Board, 누구 차례인지, busy / 게임 종료, AI 호출, 승패 판정.
    /// </summary>
    /// <remarks>
    /// <para>화면 쪽(3D 보드, 지휘 패널 등)은 Board를 직접 바꾸지 않는다.
    /// 이 클래스의 조회 API로 읽고, 이벤트를 구독하고, 수는 TrySubmitPlayerMove로 낸다.</para>
    /// <para>한 판의 시작: StartNewGame(또는 Start Game On Play) → 한 프레임 뒤 OnGameStarted
    /// → 등록된 시작 대기(IGameStartGate, 예: 탑승할 기물 고르기)가 모두 끝나면 첫 OnTurnStart.</para>
    /// <para>한 수의 이벤트 순서: OnMoveDecided → OnCapture(캡처일 때만) → 연출 대기 → 보드 반영
    /// → OnPromotion(승진일 때만) → OnBoardChanged → OnGameOver 또는 다음 차례의 OnTurnStart.</para>
    /// <para>기권(Resign)은 진행 중인 AI·연출을 멈추고 바로 OnGameOver를 쏜다.</para>
    /// </remarks>
    public class GameFlow : MonoBehaviour
    {
        // ───────────────────────── 설정 (인스펙터) ─────────────────────────

        [Tooltip("Start Game On Play로 시작할 때의 진영. StartNewGame을 부르면 그 인자로 바뀐다")]
        [SerializeField] PieceColor playerColor = PieceColor.White;
        [Tooltip("켜면 Play하자마자 표준 배치로 대국을 시작한다.\n" +
                 "끄면 타이틀·대국 설정 화면이 StartNewGame을 부를 때까지 시작하지 않는다")]
        [SerializeField] bool startGameOnPlay = true;
        [Tooltip("비워두면 RandomAI를 자동으로 사용")]
        [SerializeField] ChessAIBase ai;
        [SerializeField] float aiThinkDelay = 0.3f;
        [Tooltip("AI가 수를 일찍 정해도 상대 차례 시작부터 이만큼(초)은 생각하는 모습(상대 킹 위 마법진)을 보여 준다 (기획 #8 \"최소 1.5초\")")]
        [SerializeField] float minAiThinkTime = 1.5f;
        [Tooltip("판의 첫 수가 AI 차례면(내가 흑) 생각하는 모습을 이만큼(초) 더 보여 준다. 탑승 블링크 직후라 \"상대 차례\"를 알아챌 틈을 준다 (기획 #8)")]
        [SerializeField] float firstMoveExtraThink = 1f;

        [Header("디버그 (컴포넌트 ⋮ 메뉴의 \"디버그/...\"에서 사용, Play 중에만)")]
        [Tooltip("\"디버그/FEN으로 시작\"에 쓸 배치. 진영은 Player Color를 따른다")]
        [SerializeField] string debugFen = "8/8/4k3/8/8/3K4/8/6N1 w - - 0 1";
        [Tooltip("\"디버그/수 두기 (UCI)\"에 쓸 수. 예: e2e4, e7e8q")]
        [SerializeField] string debugMoveUci = "e2e4";

        // ───────────────────────── 게임 상태 ─────────────────────────

        // 이 게임의 유일한 보드. GameFlow만 MakeMove를 호출한다.
        private Board board;
        // 수를 연출하는 중이거나 AI가 생각 중이면 true. 이때는 플레이어 입력을 받지 않는다.
        private bool busy = true;
        private bool gameOver;
        // 게임이 끝난 뒤에도 결과를 물어볼 수 있도록 저장해 둔다.
        private GameResult result = GameResult.Ongoing;
        private GameEndReason endReason = GameEndReason.None;
        // StartNewGame이 한 번이라도 불렸는지. Start에서 자동 시작이 덮어쓰지 않게 한다.
        private bool gameStarted;

        // 3회 반복 판정용 배치 기록. historyBoard는 기록이 어느 Board 것인지 표시한다.
        // 개발자 도구처럼 board를 통째로 바꾸는 쪽이 있어도, Board가 바뀌면 기록을 새로 시작한다.
        private readonly PositionHistory history = new PositionHistory();
        private Board historyBoard;

        // 대국 저장용 기록 (기획 #7): 처음 배치와 지금까지 둔 수. 이어하기는 처음 배치에서 이 수들을 다시 두어 판을 만든다.
        private string startFen;
        private readonly List<Move> playedMoves = new List<Move>();

        // 수를 보드에 반영하기 전에 끝나기를 기다릴 연출 목록 (RunPresenters에서 실행)
        private readonly List<IMovePresenter> presenters = new List<IMovePresenter>();

        // 첫 턴 전에 끝나기를 기다릴 일 목록 (BeginGame에서 실행)
        private readonly List<IGameStartGate> startGates = new List<IGameStartGate>();

        // ───────────────────────── 이벤트 ─────────────────────────

        /// <summary>새 판이 시작됨(재대결·이어하기 포함). 보드가 통째로 바뀌었으니 화면은 처음부터 다시 그린다. 첫 OnTurnStart 직전에 발생.</summary>
        public event Action OnGameStarted;

        /// <summary>한 쪽의 차례가 시작됨 (게임 시작 시에도 한 번 발생). 인자는 둘 차례인 진영.</summary>
        public event Action<PieceColor> OnTurnStart;
        /// <summary>수가 정해짐 (플레이어 또는 AI). 보드는 아직 수를 두기 전 상태.</summary>
        public event Action<Move> OnMoveDecided;
        /// <summary>정해진 수가 기물을 잡음. 인자는 그 수와 잡힌 기물. OnMoveDecided 직후, 연출 전에 발생.</summary>
        public event Action<Move, Piece> OnCapture;
        /// <summary>승진이 적용됨. 보드에는 이미 승진한 기물이 있다.</summary>
        public event Action<Move> OnPromotion;
        /// <summary>수가 보드에 반영됨. 화면은 여기서 보드를 다시 읽으면 된다.</summary>
        public event Action OnBoardChanged;
        /// <summary>게임이 끝남. 인자는 결과.</summary>
        public event Action<GameResult> OnGameOver;

        // ───────────────────────── 읽기 전용 상태 ─────────────────────────

        /// <summary>플레이어가 맡은 진영</summary>
        public PieceColor PlayerColor => playerColor;
        /// <summary>지금 둘 차례인 진영</summary>
        public PieceColor SideToMove => board.SideToMove;
        /// <summary>수를 연출하는 중이거나 AI가 생각 중이면 true</summary>
        public bool IsBusy => busy;
        /// <summary>게임이 끝났는지</summary>
        public bool IsGameOver => gameOver;
        /// <summary>게임 결과. 진행 중이면 Ongoing.</summary>
        public GameResult Result => result;
        /// <summary>게임이 끝난 이유(체크메이트, 스테일메이트, 기권 등). 진행 중이면 None. OnGameOver 시점에 이미 채워져 있다.</summary>
        public GameEndReason EndReason => endReason;
        /// <summary>현재 수 번호(백이 둘 때 늘어남, 1부터). 결과 화면의 "둔 수"에 쓴다.</summary>
        public int FullmoveNumber => board.FullmoveNumber;
        /// <summary>판이 시작됐는지. startGameOnPlay를 끄면 StartNewGame 전까지 false.</summary>
        public bool IsGameStarted => gameStarted;
        /// <summary>지금 플레이어가 수를 낼 수 있으면 true</summary>
        public bool IsPlayerTurn => gameStarted && !busy && !gameOver && board.SideToMove == playerColor;

        // ───────────────────────── 보드 조회 ─────────────────────────
        // Board는 MakeMove가 public이라 통째로 내주지 않고, 필요한 조회만 열어 둔다.

        /// <summary>(x, y) 칸의 기물. 빈 칸이면 Piece.Empty.</summary>
        public Piece GetPiece(int x, int y) => board[x, y];
        /// <summary>color 진영의 킹이 체크 상태인지</summary>
        public bool IsInCheck(PieceColor color) => board.IsInCheck(color);
        /// <summary>현재 보드의 FEN 문자열</summary>
        public string ToFen() => board.ToFen();
        /// <summary>둘 차례인 진영의 합법수 전체. 부를 때마다 새로 계산한다.</summary>
        public IReadOnlyList<Move> GetLegalMoves() => board.GetLegalMoves();
        /// <summary>(x, y)에 있는 기물의 합법수. 그 기물의 차례가 아니면 비어 있다.</summary>
        public IReadOnlyList<Move> GetLegalMovesFrom(int x, int y) => board.GetLegalMovesFrom(x, y);
        /// <summary>현재 보드의 복사본. 수정해도 게임에는 영향이 없다.</summary>
        public Board GetBoardSnapshot() => board.Clone();

        // ───────────────────────── 저장·튜토리얼용 ─────────────────────────

        /// <summary>
        /// 이 판의 처음 배치(FEN)와 지금까지 둔 수(UCI). 대국 저장(기획 #7)에 쓴다.
        /// 개발자 도구가 보드를 통째로 바꾼 판이면 지금 배치를 처음 배치로 본다.
        /// </summary>
        public void GetRecord(out string firstFen, out List<string> movesUci)
        {
            movesUci = new List<string>();
            if (historyBoard != board || string.IsNullOrEmpty(startFen))
            {
                firstFen = board.ToFen();
                return;
            }
            firstFen = startFen;
            foreach (var m in playedMoves) movesUci.Add(m.ToUci());
        }

        /// <summary>지금까지 둔 수 (이 판의 처음 배치부터). 마지막 수 문장 등에 쓴다.</summary>
        public IReadOnlyList<Move> PlayedMoves => playedMoves;

        /// <summary>마지막 수를 두기 전의 보드 (수 문장을 만들 때 기물 종류·잡기 여부를 보려고). 둔 수가 없으면 null.</summary>
        public Board GetBoardBeforeLastMove()
        {
            if (playedMoves.Count == 0 || string.IsNullOrEmpty(startFen)) return null;
            Board b = Board.FromFen(startFen);
            for (int i = 0; i < playedMoves.Count - 1; i++) b.MakeMove(playedMoves[i]);
            return b;
        }

        /// <summary>상대 차례에 수를 고르는 AI. 튜토리얼은 대본대로 두는 AI로 바꾼다 (기획 #7).</summary>
        public ChessAIBase AI
        {
            get => ai;
            set
            {
                if (ai == value) return;
                if (ai != null) ai.CancelSearch();
                ai = value;
            }
        }

        /// <summary>
        /// 플레이어의 수를 더 거를 조건 (튜토리얼: 그 단계에서 둘 수만). null이면 합법수는 모두 받는다.
        /// false를 돌려주면 TrySubmitPlayerMove가 거부한다.
        /// </summary>
        public Func<Move, bool> PlayerMoveFilter { get; set; }

        // ───────────────────────── 초기화 ─────────────────────────

        private void Awake()
        {
            // 화면 쪽이 자기 Start에서 보드를 읽을 수 있도록 Start가 아니라 Awake에서 만든다.
            board = Board.CreateStandard();
            if (ai == null)
            {
                // ChessAIBase는 MonoBehaviour라 new 대신 컴포넌트로 붙인다.
                ai = gameObject.AddComponent<RandomAI>();
            }
        }

        private void Start()
        {
            // 다른 스크립트가 먼저 StartNewGame을 불렀으면 그 판을 그대로 둔다.
            if (startGameOnPlay && !gameStarted) StartNewGame(playerColor);
        }

        // ───────────────────────── 판 시작·기권 ─────────────────────────

        /// <summary>
        /// 새 판을 시작한다. 진행 중이던 판(AI 생각, 연출)은 버린다. 재대결, 대국 설정의 시작, 이어하기에 쓴다.
        /// </summary>
        /// <remarks>
        /// <para>진영 랜덤은 부르는 쪽(대국 설정 화면)이 정해서 넘긴다.</para>
        /// <para>fen으로 이어하면 3회 반복 기록은 그 배치부터 다시 센다.</para>
        /// </remarks>
        /// <param name="color">플레이어 진영</param>
        /// <param name="fen">시작 배치. 비우면 표준 배치. 이어하기는 저장해 둔 ToFen() 값을 넘긴다.</param>
        /// <returns>FEN이 잘못돼 시작하지 못하면 false (진행 중이던 판은 그대로 둔다)</returns>
        public bool StartNewGame(PieceColor color, string fen = null) => StartGame(color, fen, null);

        /// <summary>
        /// 저장된 대국을 이어서 시작한다 (기획 #7). 처음 배치에서 둔 수를 차례로 다시 두어 판을 만들므로,
        /// 3회 반복 판정과 수 번호가 저장 전과 똑같이 이어진다.
        /// </summary>
        /// <param name="color">플레이어 진영</param>
        /// <param name="firstFen">처음 배치 (비우면 표준 배치)</param>
        /// <param name="movesUci">지금까지 둔 수 (UCI)</param>
        /// <returns>배치나 수가 잘못돼 시작하지 못하면 false (진행 중이던 판은 그대로 둔다)</returns>
        public bool ResumeGame(PieceColor color, string firstFen, IList<string> movesUci) => StartGame(color, firstFen, movesUci);

        private bool StartGame(PieceColor color, string fen, IList<string> movesUci)
        {
            Board first;
            try
            {
                first = string.IsNullOrWhiteSpace(fen) ? Board.CreateStandard() : Board.FromFen(fen);
            }
            catch (Exception e)
            {
                Debug.LogError("[WizardChess] 잘못된 FEN이라 새 판을 시작하지 못했습니다: " + fen + "\n" + e.Message);
                return false;
            }
            string invalid = first.Validate();
            if (invalid != null)
            {
                Debug.LogError("[WizardChess] 둘 수 없는 배치라 새 판을 시작하지 못했습니다: " + invalid + "\n" + fen);
                return false;
            }

            // 이어하기: 처음 배치에서 둔 수를 다시 둔다. 하나라도 둘 수 없으면 시작하지 않는다
            Board next = first.Clone();
            var replay = new List<Move>();
            if (movesUci != null)
            {
                foreach (string uci in movesUci)
                {
                    if (!next.TryParseUci(uci, out Move m))
                    {
                        Debug.LogError("[WizardChess] 저장된 수를 다시 둘 수 없어 이어하지 못했습니다: " + uci + " (" + replay.Count + "번째)");
                        return false;
                    }
                    next.MakeMove(m);
                    replay.Add(m);
                }
            }

            // 이전 판의 AI 대기와 연출 코루틴을 모두 멈추고, AI가 하던 탐색도 버린다.
            // 연출 코루틴도 GameFlow가 돌리므로 같이 멈춘다.
            StopAllCoroutines();
            if (ai != null) ai.CancelSearch();

            gameStarted = true;
            playerColor = color;
            board = next;
            busy = true;
            gameOver = false;
            result = GameResult.Ongoing;
            endReason = GameEndReason.None;

            // 저장 기록과 3회 반복 기록: 처음 배치부터 둔 수마다 센다
            startFen = first.ToFen();
            playedMoves.Clear();
            playedMoves.AddRange(replay);
            history.Clear();
            historyBoard = board;
            Board walk = first.Clone();
            history.Record(walk);
            foreach (Move m in replay)
            {
                walk.MakeMove(m);
                history.Record(walk);
            }

            StartCoroutine(BeginGame());
            return true;
        }

        /// <summary>
        /// 플레이어가 기권한다. 상대 턴이나 연출 중에도 할 수 있다(규칙 확정서). 결과는 패배.
        /// </summary>
        /// <remarks>확인 창은 부르는 쪽(일시정지 메뉴, 보드 밖으로 나감)이 띄운다. 음성으로는 부르지 않는다.</remarks>
        /// <returns>아직 시작하지 않았거나 이미 끝난 판이면 false</returns>
        public bool Resign()
        {
            if (!gameStarted || gameOver) return false;

            // 진행 중인 AI 차례와 연출을 멈추고 AI 탐색도 버린다. 수는 보드에 반영되지 않는다.
            StopAllCoroutines();
            if (ai != null) ai.CancelSearch();
            EndGame(playerColor == PieceColor.White ? GameResult.BlackWins : GameResult.WhiteWins,
                    GameEndReason.Resignation);
            return true;
        }

        /// <summary>화면들이 새 보드를 그리게 한 뒤 첫 턴을 시작한다.</summary>
        private IEnumerator BeginGame()
        {
            // 모든 화면의 Start가 끝난 뒤 첫 이벤트가 나가도록 한 프레임 기다린다
            yield return null;
            OnGameStarted?.Invoke();
            // 이어하기·개발용 FEN은 이미 끝난 배치일 수도 있다
            if (CheckGameOver()) yield break;

            // 첫 턴 전에 기다릴 일 (기획 #4: 탑승할 기물을 고르기 전에는 내 턴이 시작되지 않고,
            // 흑이면 고른 뒤에 상대의 첫 수를 본다). 그동안 busy라 플레이어도 AI도 수를 두지 못한다.
            foreach (IGameStartGate gate in startGates.ToArray())
                if (gate != null) yield return StartCoroutine(gate.BeforeFirstTurn());

            BeginTurn();
        }

        /// <summary>
        /// 첫 턴 전에 끝나기를 기다릴 일을 등록한다. 같은 것은 한 번만 들어간다.
        /// </summary>
        /// <remarks>보통 OnEnable에서 부른다.</remarks>
        public void AddStartGate(IGameStartGate gate)
        {
            if (gate != null && !startGates.Contains(gate)) startGates.Add(gate);
        }

        /// <summary>등록한 시작 대기를 뺀다. 보통 OnDisable에서 부른다.</summary>
        public void RemoveStartGate(IGameStartGate gate) => startGates.Remove(gate);

        // ───────────────────────── 연출 등록 ─────────────────────────

        /// <summary>
        /// 수가 보드에 반영되기 전에 기다릴 연출을 등록한다. 같은 연출은 한 번만 들어간다.
        /// </summary>
        /// <remarks>보통 연출 쪽의 OnEnable에서 부른다.</remarks>
        public void AddPresenter(IMovePresenter presenter)
        {
            if (presenter != null && !presenters.Contains(presenter)) presenters.Add(presenter);
        }

        /// <summary>
        /// 등록한 연출을 뺀다.
        /// </summary>
        /// <remarks>보통 연출 쪽의 OnDisable에서 부른다. 빼먹으면 파괴된 오브젝트가 목록에 남는다.</remarks>
        public void RemovePresenter(IMovePresenter presenter)
        {
            presenters.Remove(presenter);
        }

        // ───────────────────────── 플레이어 입력 ─────────────────────────

        /// <summary>
        /// 플레이어의 수를 제출한다. 출발·도착 칸과 승진 기물만 비교한다.
        /// </summary>
        /// <remarks>
        /// 음성·걷기처럼 직접 만든 Move에는 IsCastle/IsEnPassant 플래그가 없으므로,
        /// 받은 move가 아니라 합법수 목록에서 찾은 수로 진행한다.
        /// </remarks>
        /// <returns>플레이어 차례가 아니거나 합법수가 아니면 false</returns>
        public bool TrySubmitPlayerMove(Move move)
        {
            if (!IsPlayerTurn || GamePause.IsPaused) return false;
            foreach (var m in GetLegalMoves())
            {
                // 합법수 목록에서 출발 칸, 도착 칸, 프로모션 기물이 같은 수를 찾는다.
                if (m.FromX == move.FromX && m.FromY == move.FromY
                                          && m.ToX == move.ToX && m.ToY == move.ToY
                                          && m.Promotion == move.Promotion)
                {
                    if (PlayerMoveFilter != null && !PlayerMoveFilter(m)) return false;
                    StartCoroutine(RunPlayerMove(m));
                    return true;
                }
            }
            return false;
        }

        // ───────────────────────── 턴 진행 ─────────────────────────

        /// <summary>
        /// 둘 차례인 쪽의 턴을 시작한다: 플레이어면 입력을 풀고, AI면 AI를 실행한다.
        /// </summary>
        /// <remarks>
        /// busy를 푸는 곳은 여기(플레이어 차례)와 CheckGameOver 두 곳뿐이다.
        /// 코루틴을 중첩해서 AI를 기다리지 않는 이유: 플레이어 차례가 시작된 직후 새 수가 들어오면
        /// 바깥 코루틴이 나중에 깨어나 busy를 덮어쓰기 때문이다.
        /// </remarks>
        private void BeginTurn()
        {
            // 개발자 도구가 StartNewGame 없이 board를 바꾸고 BeginTurn을 부르는 경우도 시작한 판으로 본다
            gameStarted = true;
            if (SideToMove == PlayerColor)
            {
                busy = false;
                OnTurnStart?.Invoke(SideToMove);
            }
            else
            {
                busy = true;
                OnTurnStart?.Invoke(SideToMove);
                StartCoroutine(RunAITurn());
            }
        }

        /// <summary>플레이어의 수를 진행하고, 게임이 안 끝났으면 다음 턴(AI)을 시작한다.</summary>
        private IEnumerator RunPlayerMove(Move move)
        {
            busy = true;
            yield return ApplyMove(move, true);
            if (!CheckGameOver()) BeginTurn();
        }

        /// <summary>AI가 수를 고르고 진행한 뒤, 게임이 안 끝났으면 다음 턴(플레이어)을 시작한다.</summary>
        private IEnumerator RunAITurn()
        {
            busy = true;
            float thinkStart = Time.time;
            // 너무 빨리 두면 플레이어가 상황을 못 보므로 잠깐 기다린다.
            yield return new WaitForSeconds(aiThinkDelay);

            // AI에는 복사본을 넘긴다. 엔진이 생각하는 동안 원본 보드가 바뀌지 않게 하기 위해서다.
            var task = ai.ChooseMoveAsync(board.Clone());
            yield return new WaitUntil(() => task.IsCompleted);
            // 바로 답해도 최소 시간은 생각하는 모습을 보여 준다. 너무 빨리 두면 내 수를 제대로 봤는지 의심스럽다 (기획 #8)
            float minThink = minAiThinkTime + (playedMoves.Count == 0 && historyBoard == board ? firstMoveExtraThink : 0f);
            float left = minThink - (Time.time - thinkStart);
            if (left > 0f) yield return new WaitForSeconds(left);

            Move? move = task.IsFaulted ? null : task.Result;
            if (task.IsFaulted) Debug.LogException(task.Exception);
            // Stockfish가 실패하거나 없는 환경(Mac 에디터)이면 무작위 수로 대신 둔다.
            if (move == null)
            {
                Debug.LogWarning("AI가 수를 고르지 못해 랜덤 수로 대신 둡니다.");
                move = RandomAI.PickMove(board);
            }

            if (move.HasValue)
            {
                yield return ApplyMove(move.Value, false);
                if (!CheckGameOver()) BeginTurn();
            }
            else
            {
                busy = false;
            }
        }

        /// <summary>
        /// 한 수를 진행한다: 이벤트 → 연출 대기 → 보드 반영 → 이벤트.
        /// </summary>
        /// <remarks>승패 판정과 다음 턴 시작은 부르는 쪽(RunPlayerMove, RunAITurn)이 한다.</remarks>
        /// <param name="move">합법수 목록에서 나온 수</param>
        /// <param name="isPlayerMove">플레이어가 둔 수인지</param>
        private IEnumerator ApplyMove(Move move, bool isPlayerMove)
        {
            // 보드가 바뀌기 전에 연출에 넘길 정보를 모은다. MakeMove 뒤에는 출발 칸과 잡힌 기물을 알 수 없다.
            Piece mover = board[move.FromX, move.FromY];
            int capX = move.ToX;
            int capY = move.IsEnPassant ? move.FromY : move.ToY;
            Piece captured = board[capX, capY];
            var info = new MoveInfo(move,mover, captured, capX, capY, isPlayerMove);   // 연출에 넘길 정보
            
            OnMoveDecided?.Invoke(move);
            if (!captured.IsEmpty) OnCapture?.Invoke(move, captured);
            
            // 등록된 연출이 모두 끝날 때까지 보드를 바꾸지 않는다.
            yield return RunPresenters(info);
            
            // 여기서 보드가 바뀌고 차례도 상대에게 넘어간다.
            board.MakeMove(move);
            bool sameRecord = historyBoard == board;
            RecordPosition();
            if (sameRecord) playedMoves.Add(move);
            else { startFen = null; playedMoves.Clear(); }   // 보드가 바깥에서 바뀐 판은 처음 배치를 알 수 없다
            if (info.IsPromotion) OnPromotion?.Invoke(move);
            
            // 분리 전과 같은 로그
            Debug.Log("수: " + move.ToUci() + "   FEN: " + board.ToFen());
            OnBoardChanged?.Invoke();
        }

        /// <summary>
        /// 승패를 판정한다. 끝났으면 상태를 정리하고 OnGameOver를 쏜다.
        /// </summary>
        /// <returns>게임이 끝났으면 true</returns>
        private bool CheckGameOver()
        {
            // board가 바깥에서 통째로 바뀌었으면 그 배치부터 다시 센다
            if (historyBoard != board) RecordPosition();

            GameEndReason reason;
            GameResult r = board.GetResult(out reason, history);
            
            if (r != GameResult.Ongoing)
            {
                EndGame(r, reason);
                return true;
            }

            endReason = GameEndReason.None;
            return false;
        }

        /// <summary>판을 끝내고 OnGameOver를 쏜다.</summary>
        private void EndGame(GameResult r, GameEndReason reason)
        {
            gameOver = true;
            result = r;
            endReason = reason;
            busy = false;
            OnGameOver?.Invoke(result);
        }

        /// <summary>현재 배치를 3회 반복 기록에 센다. 기록이 다른 Board 것이면 비우고 새로 시작한다.</summary>
        private void RecordPosition()
        {
            if (historyBoard != board)
            {
                history.Clear();
                historyBoard = board;
            }
            history.Record(board);
        }

        // ───────────────────────── 디버그 메뉴 ─────────────────────────
        // 타이틀·일시정지 UI가 생기기 전에 에디터에서 새 판·기권을 눌러 보기 위한 메뉴.
        // 인스펙터에서 GameFlow 컴포넌트의 ⋮(또는 우클릭) 메뉴와, 상단 메뉴 WizardChess > 디버그(Editor/WizardChessDebugMenu.cs)에 나온다.

        [ContextMenu("디버그/기권")]
        public void DebugResign()
        {
            if (!DebugPlaying()) return;
            Debug.Log("[WizardChess 디버그] 기권 → " + (Resign() ? "처리됨" : "무시됨(시작 전이거나 이미 끝남)"));
        }

        [ContextMenu("디버그/재대결 (백)")]
        public void DebugRestartWhite()
        {
            if (DebugPlaying()) StartNewGame(PieceColor.White);
        }

        [ContextMenu("디버그/재대결 (흑)")]
        public void DebugRestartBlack()
        {
            if (DebugPlaying()) StartNewGame(PieceColor.Black);
        }

        [ContextMenu("디버그/FEN으로 시작")]
        public void DebugStartFromFen()
        {
            if (DebugPlaying()) StartNewGame(playerColor, debugFen);
        }

        [ContextMenu("디버그/수 두기 (UCI)")]
        public void DebugSubmitMove()
        {
            if (!DebugPlaying()) return;
            Move move;
            bool ok = IsPlayerTurn && board.TryParseUci(debugMoveUci, out move) && TrySubmitPlayerMove(move);
            Debug.Log("[WizardChess 디버그] 수 " + debugMoveUci + " → "
                      + (ok ? "제출됨" : "거부됨 (내 차례가 아니거나 합법수가 아님)"));
        }

        [ContextMenu("디버그/상태 출력")]
        public void DebugLogState()
        {
            if (!DebugPlaying()) return;
            Debug.Log("[WizardChess 디버그] 진영=" + playerColor + " 차례=" + SideToMove + " busy=" + busy
                      + " 종료=" + gameOver + " 결과=" + result + " 이유=" + endReason
                      + " 반복=" + history.CountOf(board) + "\nFEN: " + board.ToFen());
        }

        bool DebugPlaying()
        {
            if (Application.isPlaying) return true;
            Debug.LogWarning("[WizardChess 디버그] Play 중에만 쓸 수 있어요");
            return false;
        }

        // ───────────────────────── 연출 실행 ─────────────────────────

        /// <summary>
        /// 등록된 연출을 모두 동시에 시작하고, 전부 끝날 때까지 기다린다.
        /// </summary>
        /// <remarks>가장 오래 걸리는 연출이 끝날 때 이 코루틴도 끝난다.</remarks>
        private IEnumerator RunPresenters(MoveInfo info)
        {
            // 등록된 연출이 없으면 기다리지 않는다.
            if (presenters.Count == 0) yield break;
            // 연출 도중 누가 등록·해제해도 반복이 깨지지 않도록 복사본으로 돈다.
            IMovePresenter[] snapshot = presenters.ToArray();

            // 1) 전부 먼저 시작해 둔다. 여기서 하나씩 기다리면 연출이 동시가 아니라 차례대로 돈다.
            List<Coroutine> running = new List<Coroutine>();
            foreach (IMovePresenter p in snapshot)
            {
                Coroutine c = StartCoroutine(p.PresentMove(info));
                running.Add(c);
            }
            
            // 2) 하나씩 기다린다. 이미 끝난 연출은 기다리지 않고 바로 지나간다.
            foreach (var c in running) yield return c;
        }
    }
}
