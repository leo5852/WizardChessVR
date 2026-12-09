using System;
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
    /// F11 = 시작 배치로 리셋, F10 = AI 수동 모드 켜기/끄기.</para>
    /// <para>판 교체는 GameFlow의 공식 함수 <see cref="GameFlow.StartNewGame"/>를 쓴다(3회 반복 기록, 종료 이유 등 GameFlow 상태가 함께 초기화됨).
    /// AI 수동 모드만 GameFlow의 ai 칸을 리플렉션으로 바꿔 끼운다. 개발 전용이라 릴리스 빌드에서는 꺼진다.</para>
    /// <para>GameFlow.Start보다 먼저 시작 배치로 StartNewGame을 불러야 해서 실행 순서를 앞당겨 두었다
    /// (GameFlow는 이미 시작된 판이 있으면 Start에서 새 판을 만들지 않는다).</para>
    /// </remarks>
    [DefaultExecutionOrder(-100)]
    public class DevBoardTools : MonoBehaviour
    {
        [Tooltip("비워두면 표준 배치. FEN을 넣으면 이 배치로 게임을 시작한다 (개발자 도구 창에서 편집)")]
        [SerializeField] string startFen = "";
        [Tooltip("켜면 AI 차례에 개발자 도구 창에서 AI의 수를 직접 고른다")]
        [SerializeField] bool manualAI;
        [Tooltip("F11: 시작 배치로 리셋, F10: AI 수동 모드 켜기/끄기")]
        [SerializeField] bool hotkeys = true;

        [Header("연결 (비워두면 자동으로 찾음)")]
        [SerializeField] GameFlow gameFlow;
        [SerializeField] PlayerBoarding boarding;

        ManualAI manual;
        bool ready;

        /// <summary>표준 시작 배치</summary>
        public const string StandardFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        public GameFlow Flow => gameFlow;
        public PlayerBoarding Boarding => boarding;
        public ManualAI ManualAI => manual;
        /// <summary>시작 배치 FEN (비어 있으면 표준)</summary>
        public string StartFen => startFen;
        /// <summary>실행 중이고 GameFlow를 찾았는지</summary>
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
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            if (gameFlow == null)
            {
                LastError = "GameFlow를 찾지 못했어요";
                Debug.LogWarning("[WizardChess 개발자 도구] " + LastError);
                return;
            }
            ready = true;

            WrapAI();

            // GameFlow.Start보다 먼저 시작 배치로 새 판을 연다
            if (!string.IsNullOrWhiteSpace(startFen))
            {
                if (!ApplyFen(startFen))
                    Debug.LogWarning("[WizardChess 개발자 도구] 시작 배치가 잘못돼 표준 배치로 시작합니다: " + LastError);
            }
        }

        /// <summary>GameFlow의 AI를 수동 조작이 가능한 껍데기로 감싼다.</summary>
        void WrapAI()
        {
            FieldInfo fAi = typeof(GameFlow).GetField("ai", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fAi == null)
            {
                Debug.LogWarning("[WizardChess 개발자 도구] GameFlow.ai 필드를 찾지 못해 AI 수동 모드를 쓸 수 없어요");
                return;
            }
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

            if (kb.f11Key.wasPressedThisFrame)
                ApplyFen(string.IsNullOrWhiteSpace(startFen) ? StandardFen : startFen);
            if (kb.f10Key.wasPressedThisFrame)
            {
                ManualAIMode = !ManualAIMode;
                Debug.Log("[WizardChess 개발자 도구] AI 수동 모드 " + (ManualAIMode ? "켬" : "끔"));
            }
        }

        // ───────────────────────── 판 바꾸기 ─────────────────────────

        /// <summary>FEN 배치로 새 판을 시작한다. 플레이어 진영은 그대로 둔다.</summary>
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

            if (manual != null) manual.CancelPending();
            if (!gameFlow.StartNewGame(gameFlow.PlayerColor, b.ToFen()))
            {
                LastError = "GameFlow가 이 배치를 거부했어요 (콘솔 참고)";
                return false;
            }
            LastError = null;
            Debug.Log("[WizardChess 개발자 도구] 새 판: " + b.ToFen());
            return true;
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

            // GameFlow.StartNewGame과 같은 검사 (킹 수, 폰 위치, 차례 아닌 쪽 체크, 앙파상 칸 등)
            string invalid = board.Validate();
            if (invalid != null)
            {
                error = invalid;
                return false;
            }
            return true;
        }
    }
}
