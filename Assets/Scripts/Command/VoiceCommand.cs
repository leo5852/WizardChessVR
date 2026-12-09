using System;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Command
{
    /// <summary>음성 한 마디를 처리한 결과</summary>
    public enum VoiceResult
    {
        /// <summary>읽을 대사와 닮지 않음</summary>
        NotUnderstood,
        /// <summary>지금은 할 수 없음 (내 차례가 아님, 대기 수가 없음 등)</summary>
        NotNow,
        Confirmed,
        /// <summary>승진할 칸인데 승진 기물을 말하지 않음</summary>
        NeedPromotion,
    }

    /// <summary>
    /// 음성 인식이 돌려준 문장으로 대기 수를 확정한다.
    /// 인식 엔진과는 떨어져 있어서, 어떤 엔진이든 받아쓴 문장을 HandleTranscript에 넘기기만 하면 된다.
    /// 엔진은 듣는 중 상태·중간 받아쓰기·오류도 여기로 알려 화면이 한곳만 보게 한다 (예: WitVoiceInput).
    /// </summary>
    /// <remarks>
    /// <para>확정할 수는 이미 정해져 있으니, 그 수의 영어 대사(ExpectedLine, 예: "Knight takes F3.")를 보여 주고
    /// 받아쓴 문장이 그 대사와 충분히 닮았는지만 본다. 비교는 VoiceLines가 한다.</para>
    /// <para>승진할 칸이면 대사 끝의 기물("Queen!")로 승진 기물을 고르고 확정한다.</para>
    /// <para>음성으로는 취소하지 않는다. "Castle!"을 "Cancel"로 자주 잘못 들어서 뺐다. 취소는 패널의 취소 버튼으로 한다.</para>
    /// </remarks>
    [RequireComponent(typeof(CommandMode))]
    public class VoiceCommand : MonoBehaviour
    {
        [Tooltip("받아쓴 문장이 대사와 이만큼(0~1) 닮으면 확정한다")]
        [Range(0.3f, 1f)]
        [SerializeField] float matchThreshold = VoiceLines.DefaultThreshold;

        [Tooltip("디버그 메뉴 \"음성/들은 말 보내기\"가 넘기는 문장")]
        [SerializeField] string debugPhrase = "Knight to F3.";

        CommandMode mode;

        /// <summary>한 마디를 처리했다. (들은 문장, 결과)</summary>
        public event Action<string, VoiceResult> Heard;
        /// <summary>듣는 중 여부, 중간 받아쓰기, 엔진 알림이 바뀌었다</summary>
        public event Action StateChanged;

        public string LastPhrase { get; private set; } = "";
        public VoiceResult LastResult { get; private set; } = VoiceResult.NotUnderstood;
        /// <summary>마지막 문장이 대사와 닮은 정도 (0~1). 비교하지 않았으면 -1</summary>
        public float LastScore { get; private set; } = -1f;
        public bool HasHeard { get; private set; }
        /// <summary>마지막 문장을 들을 때 읽어야 했던 대사. 화면이 지난 결과를 지금 대사 밑에 보여도 되는지 가린다</summary>
        public string LastLine { get; private set; } = "";
        /// <summary>
        /// 영창으로 수를 확정하는 중이면 true. 확정하는 동안 GameFlow.OnMoveDecided가 불리므로,
        /// 그 안에서 이 값을 보면 "플레이어가 말로 둔 수"인지 알 수 있다 (하늘 음성이 그 수를 따라 읽는다)
        /// </summary>
        public bool IsConfirmingBySpeech { get; private set; }
        /// <summary>마이크로 듣는 중인지</summary>
        public bool IsListening { get; private set; }
        /// <summary>듣는 중에 받아쓴 중간 문장</summary>
        public string PartialPhrase { get; private set; } = "";
        /// <summary>엔진이 알린 상태·오류 (예: 설정 없음). 다음 한 마디를 처리하면 지워진다</summary>
        public string EngineMessage { get; private set; } = "";

        void Awake() => mode = GetComponent<CommandMode>();

        /// <summary>대국 진행. CommandMode가 찾기 전이면 null</summary>
        public GameFlow Flow => mode != null ? mode.Flow : null;

        /// <summary>
        /// 지금 읽을 대사. 대기 수가 있으면 그 수 전체 대사(예: "Pawn takes D6. En passant."),
        /// 승진 기물을 고르는 중이면 몸통과 기물 자리(예: "Pawn to E8. Queen!"). 읽을 게 없으면 "".
        /// </summary>
        public string ExpectedLine
        {
            get
            {
                if (mode == null || mode.Flow == null || !mode.Flow.IsPlayerTurn) return "";
                Move? move = ExpectedMove(out bool choosing);
                if (!move.HasValue) return "";
                Board board = mode.Flow.GetBoardSnapshot();
                return choosing ? VoiceLines.Core(board, move.Value) + " Queen!" : VoiceLines.Full(board, move.Value);
            }
        }

        /// <summary>
        /// 판·선택·대기 수·승진 고르기를 묶은 표식. 듣기 시작할 때 적어 두고, 받아쓰기가 왔을 때 달라졌으면 그 말을 버린다.
        /// 같은 대사가 다른 수일 수 있어서(g1·d2 나이트 둘 다 "Knight to F3.") 대사가 아니라 수 자체로 본다.
        /// </summary>
        public string StateKey
        {
            get
            {
                if (mode == null || mode.Flow == null) return "";
                Vector2Int sel = mode.Selected, promo = mode.PromotionSquare;
                return mode.Flow.ToFen()
                       + "|" + (mode.HasSelection ? Board.SquareName(sel.x, sel.y) : "-")
                       + "|" + (mode.PendingMove.HasValue ? mode.PendingMove.Value.ToUci() : "-")
                       + "|" + (mode.IsChoosingPromotion ? Board.SquareName(promo.x, promo.y) : "-");
            }
        }

        /// <summary>승진 기물을 고르는 중이라 대사 끝 기물을 바꿔 읽어도 되는지</summary>
        public bool ExpectsPromotionPiece => mode != null && (mode.IsChoosingPromotion
            || (mode.PendingMove.HasValue && mode.PendingMove.Value.Promotion != PieceType.None));

        // 확정할 수. 승진 기물을 고르는 중이면 선택한 폰에서 승진 칸으로 가는 (퀸 승진) 수
        Move? ExpectedMove(out bool choosing)
        {
            choosing = mode.IsChoosingPromotion;
            if (!choosing) return mode.PendingMove;
            Vector2Int from = mode.Selected, to = mode.PromotionSquare;
            foreach (Move m in mode.LegalMoves)
                if (m.FromX == from.x && m.FromY == from.y && m.ToX == to.x && m.ToY == to.y && m.Promotion == PieceType.Queen)
                    return m;
            return null;
        }

        /// <summary>
        /// 영창 없이 진행 (패널 버튼, 영창 3번 실패). 영창에 성공한 것과 똑같이 지금 수를 확정한다.
        /// 승진 기물을 고르는 중이면 문장대로 퀸으로 승진한다. 확정하지 못하면 false.
        /// </summary>
        public bool ProceedWithoutChant()
        {
            if (mode == null || mode.Flow == null || !mode.Flow.IsPlayerTurn) return false;
            if (mode.IsChoosingPromotion && !mode.ChoosePromotion(PieceType.Queen)) return false;
            return mode.Confirm();
        }

        /// <summary>인식 엔진이 받아쓴 문장을 넘긴다. 메인 스레드에서 불러야 한다.</summary>
        public VoiceResult HandleTranscript(string phrase)
        {
            LastLine = ExpectedLine;
            VoiceResult result = Interpret(phrase);
            LastPhrase = phrase ?? "";
            LastResult = result;
            HasHeard = true;
            EngineMessage = "";
            Heard?.Invoke(LastPhrase, result);
            return result;
        }

        /// <summary>엔진용: 마이크로 듣기 시작·끝</summary>
        public void SetListening(bool listening)
        {
            IsListening = listening;
            if (listening) { PartialPhrase = ""; EngineMessage = ""; }
            StateChanged?.Invoke();
        }

        /// <summary>엔진용: 듣는 중 받아쓴 중간 문장</summary>
        public void SetPartial(string phrase)
        {
            PartialPhrase = phrase ?? "";
            StateChanged?.Invoke();
        }

        /// <summary>엔진용: 상태·오류 알림. 빈 문자열이면 지운다</summary>
        public void SetEngineMessage(string message)
        {
            EngineMessage = message ?? "";
            StateChanged?.Invoke();
        }

        VoiceResult Interpret(string phrase)
        {
            LastScore = -1f;
            if (VoiceLines.Tokens(phrase).Count == 0) return VoiceResult.NotUnderstood;
            if (!mode.Flow.IsPlayerTurn) return VoiceResult.NotNow;

            Move? expected = ExpectedMove(out bool choosing);
            if (!expected.HasValue) return VoiceResult.NotNow;

            Move move = expected.Value;
            LastScore = VoiceLines.Score(phrase, VoiceLines.Core(mode.Flow.GetBoardSnapshot(), move));
            if (LastScore < matchThreshold) return VoiceResult.NotUnderstood;

            if (move.Promotion != PieceType.None)
            {
                PieceType piece = VoiceLines.FindPromotion(phrase);
                if (piece == PieceType.None)
                {
                    // 승진 기물이 이미 정해진 대기 수면 그대로 두고, 고르는 중이면 기물을 말해야 한다
                    if (choosing) return VoiceResult.NeedPromotion;
                }
                else if (piece != move.Promotion || choosing)
                {
                    // 다른 기물을 말했으면 다시 고른다 (같은 칸을 다시 누르면 고르기 단계로 돌아간다)
                    if (!choosing) mode.ClickSquare(move.ToX, move.ToY);
                    if (!mode.ChoosePromotion(piece)) return VoiceResult.NotNow;
                }
            }
            IsConfirmingBySpeech = true;
            try { return mode.Confirm() ? VoiceResult.Confirmed : VoiceResult.NotNow; }
            finally { IsConfirmingBySpeech = false; }
        }

        /// <summary>결과를 사람이 읽는 짧은 말로</summary>
        public static string Describe(VoiceResult result)
        {
            switch (result)
            {
                case VoiceResult.Confirmed: return "확정";
                case VoiceResult.NeedPromotion: return "승진 기물도 읽어 주세요 (예: Queen!)";
                case VoiceResult.NotNow: return "지금은 할 수 없음";
                default: return "대사와 달라요. 다시 읽어 주세요";
            }
        }

        /// <summary>디버그 메뉴용: 지금 대사를 그대로 읽은 것처럼. promotion을 주면 몸통 뒤에 그 기물을 붙인다</summary>
        public void DebugReadLine(PieceType promotion = PieceType.None)
        {
            string line = ExpectedLine;
            if (line.Length > 0 && promotion != PieceType.None)
            {
                Move? move = ExpectedMove(out _);
                line = VoiceLines.Core(mode.Flow.GetBoardSnapshot(), move.Value) + " " + VoiceLines.PieceWord(promotion) + "!";
            }
            DebugSend(line);
        }

        /// <summary>디버그 메뉴용: debugPhrase를 들은 것처럼</summary>
        public void DebugSendPhrase() => DebugSend(debugPhrase);

        /// <summary>디버그 메뉴용: 주어진 문장을 들은 것처럼</summary>
        public void DebugSend(string phrase)
        {
            VoiceResult r = HandleTranscript(phrase);
            Debug.Log("[WizardChess 디버그] 음성 \"" + phrase + "\" → " + Describe(r) + " (" + r + ", 닮음 " + LastScore.ToString("0.00") + ")");
        }
    }
}
