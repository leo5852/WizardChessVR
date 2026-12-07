using System;
using System.Text;
using UnityEngine;
using WizardChess.Core;

namespace WizardChess.Command
{
    /// <summary>음성 한 마디를 처리한 결과</summary>
    public enum VoiceResult
    {
        /// <summary>알아듣지 못함 (아는 낱말이 없음)</summary>
        NotUnderstood,
        /// <summary>알아들었지만 지금은 할 수 없음 (내 차례가 아님, 대기 수가 없음 등)</summary>
        NotNow,
        Confirmed,
        Cancelled,
        /// <summary>승진 기물만 고름 (확정은 아직)</summary>
        PromotionChosen,
    }

    /// <summary>
    /// 음성 인식이 돌려준 문장을 지휘 모드 동작(확정·취소·승진 기물)으로 바꾼다.
    /// 인식 엔진과는 떨어져 있어서, 어떤 엔진이든 받아쓴 문장을 HandleTranscript에 넘기기만 하면 된다.
    /// 엔진은 듣는 중 상태·중간 받아쓰기·오류도 여기로 알려 화면이 한곳만 보게 한다 (예: WitVoiceInput).
    /// </summary>
    /// <remarks>
    /// <para>문장은 띄어쓰기·문장부호를 지우고 낱말이 들어 있는지로 본다. 예: "퀸으로 확정!" → 퀸 승진 고르고 확정.</para>
    /// <para>취소 낱말이 있으면 다른 낱말보다 먼저 취소한다. 잘못 들은 확정보다 잘못 들은 취소가 덜 위험하다.</para>
    /// </remarks>
    [RequireComponent(typeof(CommandMode))]
    public class VoiceCommand : MonoBehaviour
    {
        [Tooltip("확정 영창. 하나라도 들어 있으면 대기 수를 둔다")]
        [SerializeField] string[] confirmWords = { "확정", "실행", "출격", "confirm" };
        [Tooltip("취소 낱말. 하나라도 들어 있으면 선택과 대기 수를 푼다")]
        [SerializeField] string[] cancelWords = { "취소", "멈춰", "그만", "cancel" };
        [SerializeField] string[] queenWords = { "퀸", "여왕", "queen" };
        [SerializeField] string[] knightWords = { "나이트", "기사", "knight" };
        [SerializeField] string[] rookWords = { "룩", "rook" };
        [SerializeField] string[] bishopWords = { "비숍", "주교", "bishop" };

        [Tooltip("디버그 메뉴 \"음성/들은 말 보내기\"가 넘기는 문장")]
        [SerializeField] string debugPhrase = "퀸으로 확정";

        CommandMode mode;

        /// <summary>한 마디를 처리했다. (들은 문장, 결과)</summary>
        public event Action<string, VoiceResult> Heard;
        /// <summary>듣는 중 여부, 중간 받아쓰기, 엔진 알림이 바뀌었다</summary>
        public event Action StateChanged;

        public string LastPhrase { get; private set; } = "";
        public VoiceResult LastResult { get; private set; } = VoiceResult.NotUnderstood;
        public bool HasHeard { get; private set; }
        /// <summary>마이크로 듣는 중인지</summary>
        public bool IsListening { get; private set; }
        /// <summary>듣는 중에 받아쓴 중간 문장</summary>
        public string PartialPhrase { get; private set; } = "";
        /// <summary>엔진이 알린 상태·오류 (예: 설정 없음). 다음 한 마디를 처리하면 지워진다</summary>
        public string EngineMessage { get; private set; } = "";

        void Awake() => mode = GetComponent<CommandMode>();

        /// <summary>인식 엔진이 받아쓴 문장을 넘긴다. 메인 스레드에서 불러야 한다.</summary>
        public VoiceResult HandleTranscript(string phrase)
        {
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
            string text = Normalize(phrase);
            if (text.Length == 0) return VoiceResult.NotUnderstood;

            bool cancel = ContainsAny(text, cancelWords);
            bool confirm = ContainsAny(text, confirmWords);
            PieceType promotion = FindPromotion(text);
            if (!cancel && !confirm && promotion == PieceType.None) return VoiceResult.NotUnderstood;

            if (!mode.Flow.IsPlayerTurn) return VoiceResult.NotNow;

            if (cancel)
            {
                // 승진 고르는 중이면 승진 고르기만 그만두고, 아니면 전부 푼다 (패널의 덮개·취소 버튼과 같은 순서)
                if (mode.IsChoosingPromotion) { mode.CancelPromotion(); return VoiceResult.Cancelled; }
                if (!mode.HasSelection && !mode.PendingMove.HasValue) return VoiceResult.NotNow;
                mode.Cancel();
                return VoiceResult.Cancelled;
            }

            bool chose = false;
            if (promotion != PieceType.None)
            {
                // 이미 승진 대기 수가 있으면 기물만 바꿔 다시 고를 수 있게 한다
                if (!mode.IsChoosingPromotion && mode.PendingMove.HasValue && mode.PendingMove.Value.Promotion != PieceType.None)
                {
                    Move p = mode.PendingMove.Value;
                    mode.ClickSquare(p.ToX, p.ToY);
                }
                chose = mode.ChoosePromotion(promotion);
                if (!chose && !confirm) return VoiceResult.NotNow;
            }

            if (confirm)
            {
                // 승진 칸인데 기물을 말하지 않았으면 두지 않는다 (무엇으로 승진할지 모름)
                if (mode.IsChoosingPromotion) return chose ? VoiceResult.PromotionChosen : VoiceResult.NotNow;
                return mode.Confirm() ? VoiceResult.Confirmed : (chose ? VoiceResult.PromotionChosen : VoiceResult.NotNow);
            }
            return VoiceResult.PromotionChosen;
        }

        PieceType FindPromotion(string text)
        {
            if (ContainsAny(text, queenWords)) return PieceType.Queen;
            if (ContainsAny(text, knightWords)) return PieceType.Knight;
            if (ContainsAny(text, rookWords)) return PieceType.Rook;
            if (ContainsAny(text, bishopWords)) return PieceType.Bishop;
            return PieceType.None;
        }

        static bool ContainsAny(string text, string[] words)
        {
            if (words == null) return false;
            foreach (string w in words)
            {
                string n = Normalize(w);
                if (n.Length > 0 && text.Contains(n)) return true;
            }
            return false;
        }

        // 글자와 숫자만 남기고 소문자로. "퀸으로, 확정!" → "퀸으로확정"
        static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        /// <summary>결과를 사람이 읽는 짧은 말로</summary>
        public static string Describe(VoiceResult result)
        {
            switch (result)
            {
                case VoiceResult.Confirmed: return "확정";
                case VoiceResult.Cancelled: return "취소";
                case VoiceResult.PromotionChosen: return "승진 기물 고름";
                case VoiceResult.NotNow: return "지금은 할 수 없음";
                default: return "알아듣지 못함";
            }
        }

        /// <summary>디버그 메뉴용: debugPhrase를 들은 것처럼</summary>
        public void DebugSendPhrase() => DebugSend(debugPhrase);

        /// <summary>디버그 메뉴용: 주어진 문장을 들은 것처럼</summary>
        public void DebugSend(string phrase)
        {
            VoiceResult r = HandleTranscript(phrase);
            Debug.Log("[WizardChess 디버그] 음성 \"" + phrase + "\" → " + Describe(r) + " (" + r + ")");
        }
    }
}
