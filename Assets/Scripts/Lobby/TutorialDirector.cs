using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WizardChess.AI;
using WizardChess.Audio;
using WizardChess.Command;
using WizardChess.Core;
using WizardChess.Player;
using WizardChess.UI;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 튜토리얼 (기획 #7): 기물 몇 개만 놓인 연습 보드에서 실제 대국처럼 나와 상대가 번갈아 두며 조작 7가지를 차례로 익힌다.
    /// 상대 수는 AI가 아니라 대본대로, 실패는 없다.
    /// </summary>
    /// <remarks>
    /// <para>연습 보드: 백 퀸 d4 · 킹 e1 · 폰 e2 · 룩 a1, 흑 킹 e8 · 나이트 g8 · 폰 b7 · h7. 진영은 백, 처음 탑승은 d4 퀸 고정.</para>
    /// <para>대본: 1. Qd5 Nf6 2. Qxb7 Ng4 3. e3 h5 4. Ra8# (Ra8# 전까지 체크 없음).
    /// 단계: ① 둘러보기(5초) ② 포인터("다음" 버튼) ③ 걸어서 두기(d5) ④ 캡처(b7) ⑤ 지휘 패널 열기 ⑥ 지휘와 영창(e2→e3) ⑦ 탑승 교체(a1 룩 → a8).</para>
    /// <para>안내는 안내 바에, 해야 할 칸은 바닥 표시(노란 칸)로. 5초 동안 진행이 없으면 안내를 다시 강조한다.
    /// 그 단계에서 둘 수 있는 수·갈아탈 수 있는 기물만 받는다(<see cref="GameFlow.PlayerMoveFilter"/>, <see cref="PlayerBoarding.SwapFilter"/>).</para>
    /// <para>튜토리얼은 저장하지 않고 해금·결과 화면에도 세지 않는다. 마치면 진행 기록에 "튜토리얼 마침"을 남기고 쉬움이 골라진 대국 설정으로 간다.</para>
    /// </remarks>
    public class TutorialDirector : MonoBehaviour
    {
        public const string BoardFen = "4k1n1/1p5p/8/8/3Q4/8/4P3/R3K3 w - - 0 1";
        static readonly string[] OpponentScript = { "g8f6", "f6g4", "h7h5" };

        [Tooltip("1단계(둘러보기)가 자동으로 넘어가기까지 (초)")]
        [SerializeField] float lookAroundSeconds = 5f;
        [Tooltip("이만큼(초) 진행이 없으면 안내를 다시 강조한다 (기획 #7: 5초)")]
        [SerializeField] float idleEmphasizeSeconds = 5f;
        [Tooltip("마지막 문구를 보여 준 뒤 대국 설정으로 가기까지 (초)")]
        [SerializeField] float finishDelay = 4f;

        /// <summary>튜토리얼 중인지</summary>
        public static bool IsRunning { get; private set; }

        enum Step { None, LookAround, Pointer, Walk, Capture, OpenPanel, Command, Swap, Done }

        const string MarkLayer = "tutorial";

        GameFlow flow;
        PlayerBoarding boarding;
        CommandPanel panel;
        LobbyMenu lobby;
        ScriptedAI scripted;
        ChessAIBase previousAi;
        Step step = Step.None;
        string message;
        float stepStartedAt, emphasizeAt;
        bool myTurn;
        Canvas nextCanvas;

        static readonly Vector2Int D4 = new Vector2Int(3, 3), D5 = new Vector2Int(3, 4), B7 = new Vector2Int(1, 6),
                                   E2 = new Vector2Int(4, 1), E3 = new Vector2Int(4, 2), A1 = new Vector2Int(0, 0), A8 = new Vector2Int(0, 7);

        void Awake()
        {
            IsRunning = false;   // 씬을 다시 불러오면 처음부터
        }

        void OnDestroy()
        {
            if (IsRunning) Cleanup();
        }

        void OnEnable() => RoomBoardPlacer.PlayerShifted += HandlePlayerShifted;
        void OnDisable() => RoomBoardPlacer.PlayerShifted -= HandlePlayerShifted;

        // 플레이어가 옮겨지면(순간이동·스틱) "다음" 버튼도 따라온다
        void HandlePlayerShifted(Vector3 delta)
        {
            if (nextCanvas != null) nextCanvas.transform.position += delta;
        }

        // ───────────────────────── 시작·끝 ─────────────────────────

        /// <summary>튜토리얼을 시작한다 (대기 공간이 부른다: "튜토리얼부터 해 볼까요?"의 시작, 대국 설정의 튜토리얼 버튼)</summary>
        public void Begin()
        {
            flow = FindAnyObjectByType<GameFlow>();
            boarding = FindAnyObjectByType<PlayerBoarding>();
            panel = FindAnyObjectByType<CommandPanel>();
            lobby = GetComponent<LobbyMenu>();
            if (lobby == null) lobby = FindAnyObjectByType<LobbyMenu>();
            if (flow == null) { Debug.LogWarning("[WizardChess 튜토리얼] GameFlow가 없어 시작하지 못했습니다"); return; }

            IsRunning = true;
            GameSaver.Active = false;   // 튜토리얼은 저장하지 않는다

            // 상대는 대본대로
            if (scripted == null) scripted = gameObject.AddComponent<ScriptedAI>();
            scripted.SetScript(OpponentScript);
            previousAi = flow.AI;
            flow.AI = scripted;

            flow.PlayerMoveFilter = AllowMove;
            if (boarding != null)
            {
                boarding.ForcedInitialSquare = D4;   // d4의 퀸으로 고정 (검 휘두르기가 가장 쉬운 캡처 동작)
                boarding.SwapFilter = AllowSwap;
            }

            flow.OnTurnStart += HandleTurnStart;
            flow.OnMoveDecided += HandleMoveDecided;
            flow.OnGameOver += HandleGameOver;

            step = Step.None;
            myTurn = false;
            Debug.Log("[WizardChess 튜토리얼] 시작");
            if (!flow.StartNewGame(PieceColor.White, BoardFen))
            {
                Debug.LogWarning("[WizardChess 튜토리얼] 연습 보드를 시작하지 못했습니다");
                Cleanup();
            }
        }

        /// <summary>튜토리얼 건너뛰기 (일시정지 메뉴): 마친 것으로 치고 대국 설정으로 간다</summary>
        public void Skip()
        {
            if (!IsRunning) return;
            Debug.Log("[WizardChess 튜토리얼] 건너뛰기");
            GameProgress.TutorialDone = true;
            GoToSetup();
        }

        void Finish()
        {
            GameProgress.TutorialDone = true;
            Debug.Log("[WizardChess 튜토리얼] 마침");
            GoToSetup();
        }

        void GoToSetup()
        {
            Cleanup();
            // 씬을 다시 불러 대기 공간의 대국 설정으로, 쉬움(초심자)을 골라 둔다
            LobbyMenu.OpenSetupOnLoad = Difficulty.Easy;
            if (lobby != null) lobby.ReturnToTitle();
        }

        void Cleanup()
        {
            IsRunning = false;
            HideNextButton();
            if (flow != null)
            {
                flow.OnTurnStart -= HandleTurnStart;
                flow.OnMoveDecided -= HandleMoveDecided;
                flow.OnGameOver -= HandleGameOver;
                flow.PlayerMoveFilter = null;
                if (flow.AI == scripted && previousAi != null) flow.AI = previousAi;
            }
            if (boarding != null)
            {
                boarding.ForcedInitialSquare = null;
                boarding.SwapFilter = null;
                if (boarding.Markers != null) boarding.Markers.Clear(MarkLayer);
            }
        }

        // ───────────────────────── 차례·수 ─────────────────────────

        void HandleTurnStart(PieceColor side)
        {
            myTurn = side == PieceColor.White;
            if (!myTurn)
            {
                // 내 수 다음에는 늘 상대 턴: 실제 대국과 같은 상대 턴 표시 + "상대가 수를 둡니다"
                ClearMarks();
                Show("상대가 수를 둡니다", HintStyle.Default, false);
                return;
            }
            switch (step)
            {
                case Step.None: Enter(Step.LookAround); break;       // 1번째 차례: 둘러보기 → 포인터 → 걸어서
                case Step.Walk: Enter(Step.Capture); break;          // 2번째: 캡처
                case Step.Capture: Enter(Step.OpenPanel); break;     // 3번째: 지휘 패널 → 지휘와 영창
                case Step.Command: Enter(Step.Swap); break;          // 4번째: 탑승 교체 → Ra8#
            }
        }

        void HandleMoveDecided(Move m)
        {
            if (!myTurn || flow.SideToMove != PieceColor.White) return;
            myTurn = false;
            ClearMarks();
            HideNextButton();
            // 수가 정해지면 그 단계는 끝. 다음 단계는 상대 수가 끝나고 내 턴이 시작될 때
            if (step == Step.Capture) Show("잘했어요! 적 폰을 잡았습니다", HintStyle.Default, false);
        }

        void HandleGameOver(GameResult result)
        {
            if (!IsRunning) return;
            step = Step.Done;
            ClearMarks();
            StartCoroutine(FinishRoutine(result == GameResult.WhiteWins));
        }

        IEnumerator FinishRoutine(bool won)
        {
            // 마지막 수의 연출(룩이 a8에 앉음)을 잠깐 보여 준 뒤
            yield return new WaitForSeconds(1f);
            Show(won ? "체크메이트! 승리했습니다.\n튜토리얼을 마쳤습니다" : "튜토리얼을 마쳤습니다", HintStyle.Task, true);
            yield return new WaitForSeconds(finishDelay);
            Finish();
        }

        // ───────────────────────── 단계 ─────────────────────────

        void Enter(Step s)
        {
            step = s;
            stepStartedAt = Time.time;
            emphasizeAt = Time.time + idleEmphasizeSeconds;
            ClearMarks();
            HideNextButton();
            switch (s)
            {
                case Step.LookAround:
                    message = "발밑의 파란 칸(d4)이 지금 내가 탄 퀸입니다.\n주위를 둘러보세요.";
                    emphasizeAt = float.MaxValue;   // 5초 뒤 자동으로 넘어간다
                    break;
                case Step.Pointer:
                    message = "아래의 다음 버튼을 무기 끝으로 가리키고\n트리거를 누르세요.";
                    ShowNextButton();
                    break;
                case Step.Walk:
                    message = "한 칸 앞, 노랗게 빛나는 d5까지 걸어간 뒤 A로 확인하세요.\n(칸을 트리거로 눌러 순간이동해도 됩니다)";
                    Mark(D5);
                    break;
                case Step.Capture:
                    message = "대각선으로 두 칸, b7의 적 폰에게 걸어가 A로 확인한 뒤\n검을 크게 휘두르세요.";
                    Mark(B7);
                    break;
                case Step.OpenPanel:
                    message = "왼손 Y를 눌러 지휘 패널을 여세요.";
                    break;
                case Step.Command:
                    message = "패널에서 e2 폰을 e3으로 끌어 놓고, 뜬 문장 \"Pawn to E3\"을 소리 내어 읽으세요.\n말하기 어렵다면 영창 없이 진행을 누르세요.";
                    Mark(E2);
                    Mark(E3);
                    break;
                case Step.Swap:
                    message = "패널에서 a1 룩을 길게 눌러 갈아탄 뒤,\na8까지 걸어가(또는 칸을 눌러 이동해) A로 확인하세요.";
                    Mark(A1);
                    break;
            }
            Show(message, HintStyle.Task, true);
            Debug.Log("[WizardChess 튜토리얼] " + (int)s + "단계: " + s);
        }

        void Update()
        {
            if (!IsRunning || flow == null || GamePause.IsPaused) return;

            if (myTurn)
            {
                switch (step)
                {
                    case Step.LookAround:
                        if (Time.time - stepStartedAt >= lookAroundSeconds) Enter(Step.Pointer);
                        break;
                    case Step.OpenPanel:
                        if (panel != null && panel.IsOpen) Enter(Step.Command);
                        break;
                    case Step.Swap:
                        // 룩에 올라탔으면 표시를 a8로 옮긴다
                        if (boarding != null && boarding.IsBoarded && boarding.BoardedType == PieceType.Rook && boarding.BoardedX == A1.x && boarding.BoardedY == A1.y
                            && !boarding.IsTransitioning && marked != A8)
                        {
                            ClearMarks();
                            Mark(A8);
                            message = "a8까지 걸어가거나 칸을 눌러 이동한 뒤 A로 확인하세요.";
                            Show(message, HintStyle.Task, true);
                            emphasizeAt = Time.time + idleEmphasizeSeconds;
                        }
                        break;
                }

                // 안내가 다른 문구(내 차례, 갈 수 없는 칸 등)에 덮였다가 사라지면 다시 띄운다. 캡처 동작 중에는 그쪽 안내를 둔다
                var hint = boarding != null ? boarding.Hint : null;
                if (hint != null && message != null && !hint.IsVisible && !CaptureCinematic.IsPlaying && !boarding.IsTransitioning)
                    Show(message, HintStyle.Task, false);

                // 5초 동안 진행이 없으면 안내를 다시 강조: 다시 펼치며 진동, 표시한 칸도 다시
                if (Time.time >= emphasizeAt && !CaptureCinematic.IsPlaying)
                {
                    emphasizeAt = Time.time + idleEmphasizeSeconds * 1.6f;
                    Show(message, HintStyle.Task, true);
                    PlayerHaptics.Pulse(true, PlayerHaptics.Weak, 0.05f);
                    if (marked.HasValue) { var sq = marked.Value; ClearMarks(); Mark(sq); }
                }
            }
        }

        // ───────────────────────── 거르기 ─────────────────────────

        bool AllowMove(Move m)
        {
            bool ok;
            switch (step)
            {
                case Step.Walk: ok = Is(m, D4, D5); break;
                case Step.Capture: ok = Is(m, D5, B7); break;
                case Step.Command: ok = Is(m, E2, E3); break;
                case Step.Swap: ok = Is(m, A1, A8); break;
                default: ok = false; break;
            }
            if (!ok)
            {
                // 그 단계에서 둘 수만 받는다. 실패는 없으므로 꾸짖지 않고 안내만
                boarding?.Hint?.Show("지금은 안내를 따라 해 보세요", 1.5f, HintStyle.Muted);
                PlayerHaptics.Error();
                Sound.Play(SoundIds.Denied);
            }
            return ok;
        }

        string AllowSwap(int x, int y)
        {
            if (step == Step.Swap && x == A1.x && y == A1.y) return null;
            return step == Step.Swap ? "a1의 룩을 길게 누르세요" : "지금은 갈아타지 않아요. 안내를 따라 해 보세요";
        }

        static bool Is(Move m, Vector2Int from, Vector2Int to) => m.FromX == from.x && m.FromY == from.y && m.ToX == to.x && m.ToY == to.y;

        // ───────────────────────── 표시 ─────────────────────────

        Vector2Int? marked;

        void Mark(Vector2Int sq)
        {
            if (boarding == null || boarding.Markers == null) return;
            boarding.Markers.Set(MarkLayer + sq, sq, MarkKind.Yellow);   // 해야 할 칸은 빛(노란 칸)으로
            marked = sq;
        }

        void ClearMarks()
        {
            if (boarding == null || boarding.Markers == null) return;
            foreach (var sq in new[] { D4, D5, B7, E2, E3, A1, A8 }) boarding.Markers.Clear(MarkLayer + sq);
            marked = null;
        }

        void Show(string text, HintStyle style, bool unroll)
        {
            var hint = boarding != null ? boarding.Hint : null;
            if (hint == null) return;
            if (unroll) hint.Hide();   // 다시 펼쳐지며 나타나게
            hint.Show(text, 0f, style);
        }

        // ───────────────────────── "다음" 버튼 (2단계) ─────────────────────────

        void ShowNextButton()
        {
            HideNextButton();
            nextCanvas = MenuUi.CreateCanvas("TutorialNext", transform, 260f, 90f, 0.0015f, 140);
            MenuUi.NewButton("Next", (RectTransform)nextCanvas.transform, "다음", 0f, 0f, 260f, 90f, OnNext);
            MenuUi.DrawOnTop(nextCanvas.transform);
            // 안내 바 바로 아래, 머리 쪽을 보게
            Transform head = Camera.main != null ? Camera.main.transform : null;
            var hint = boarding != null ? boarding.Hint : null;
            if (head != null)
            {
                MenuUi.PlaceInFront(nextCanvas.transform, head, 1.45f, 0.62f);
                if (hint != null && hint.Anchor != null)
                {
                    Vector3 p = hint.Anchor.position + Vector3.down * 0.16f;
                    Vector3 fwd = Vector3.ProjectOnPlane(p - head.position, Vector3.up);
                    if (fwd.sqrMagnitude > 1e-4f) nextCanvas.transform.SetPositionAndRotation(p, Quaternion.LookRotation(fwd.normalized, Vector3.up));
                }
            }
        }

        void HideNextButton()
        {
            if (nextCanvas != null) Destroy(nextCanvas.gameObject);
            nextCanvas = null;
        }

        void OnNext()
        {
            if (step != Step.Pointer || GamePause.IsPaused) return;
            HideNextButton();
            Enter(Step.Walk);
        }
    }
}
