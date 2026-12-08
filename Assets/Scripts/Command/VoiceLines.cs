using System;
using System.Collections.Generic;
using System.Text;
using WizardChess.Core;

namespace WizardChess.Command
{
    /// <summary>
    /// 수 하나를 영어 대사로 만들고, 받아쓴 문장이 그 대사와 얼마나 닮았는지 잰다.
    /// 대사 형식은 Docs/VoiceLines.xlsx와 같다: "Knight takes F3." "Pawn to E8. Queen!" "Castles kingside. Check."
    /// Unity에 의존하지 않아서 에디터 밖에서도 테스트할 수 있다.
    /// </summary>
    /// <remarks>
    /// 비교는 몸통(기물·동작·도착 칸, 캐슬링이면 "Castles kingside")만 본다. 꼬리(En passant, Check)는 읽지 않아도 된다.
    /// 승진 기물은 무엇으로 승진할지 정하는 말이라 따로 FindPromotion으로 찾는다.
    /// 한국 사람이 읽는 영어를 받아쓰므로 발음이 비슷한 낱말(night→knight, see→c, two→2 등)을 같은 말로 보고,
    /// 띄어쓰기를 지운 글자열끼리 편집 거리로 비교한다.
    /// </remarks>
    public static class VoiceLines
    {
        /// <summary>몸통이 이 점수(0~1) 이상 닮으면 맞게 읽은 것으로 본다</summary>
        public const float DefaultThreshold = 0.7f;

        // ───────────────────────── 대사 만들기 ─────────────────────────

        /// <summary>몸통 대사. 예: "Knight takes F3." "Castles queenside."</summary>
        public static string Core(Board board, Move move)
        {
            if (move.IsCastle) return move.ToX > move.FromX ? "Castles kingside." : "Castles queenside.";
            PieceType type = board[move.FromX, move.FromY].Type;
            bool capture = move.IsEnPassant || !board[move.ToX, move.ToY].IsEmpty;
            return PieceWord(type) + (capture ? " takes " : " to ") + Board.SquareName(move.ToX, move.ToY).ToUpperInvariant() + ".";
        }

        /// <summary>
        /// 읽을 대사 전체. 몸통 + 승진 기물 + En passant + Check/Checkmate.
        /// withCheck가 false면 장군 꼬리를 붙이지 않는다 (승진 기물이 정해지기 전처럼 결과를 모를 때).
        /// </summary>
        public static string Full(Board board, Move move, bool withCheck = true)
        {
            var sb = new StringBuilder(Core(board, move));
            if (move.Promotion != PieceType.None) sb.Append(' ').Append(PieceWord(move.Promotion)).Append('!');
            if (move.IsEnPassant) sb.Append(" En passant.");
            if (withCheck)
            {
                string check = CheckTail(board, move);
                if (check.Length > 0) sb.Append(' ').Append(check);
            }
            return sb.ToString();
        }

        /// <summary>이 수를 두면 "Check." / "Checkmate." / ""</summary>
        public static string CheckTail(Board board, Move move)
        {
            Board after = board.Clone();
            PieceColor mover = after[move.FromX, move.FromY].Color;
            after.MakeMove(move);
            PieceColor opponent = mover.Opponent();
            if (!after.IsInCheck(opponent)) return "";
            return after.GetLegalMoves().Count == 0 ? "Checkmate." : "Check.";
        }

        public static string PieceWord(PieceType type)
        {
            switch (type)
            {
                case PieceType.King: return "King";
                case PieceType.Queen: return "Queen";
                case PieceType.Rook: return "Rook";
                case PieceType.Bishop: return "Bishop";
                case PieceType.Knight: return "Knight";
                case PieceType.Pawn: return "Pawn";
                default: return "";
            }
        }

        // ───────────────────────── 받아쓴 문장 읽기 ─────────────────────────

        /// <summary>몸통 대사와 받아쓴 문장이 닮은 정도 (0~1). 문장 속 어디에 있어도 된다.</summary>
        /// <remarks>도착 칸(예: f 3)이 그대로 들리지 않으면 SquarePenalty만큼 깎는다. 다른 칸을 읽고 통과하지 않게.</remarks>
        public static float Score(string heard, string expectedCore)
        {
            List<string> want = Tokens(expectedCore);
            List<string> got = Tokens(heard);
            string target = Compact(want);
            string text = Compact(got);
            if (target.Length == 0 || text.Length == 0) return 0f;
            int dist = SubstringDistance(target, text);
            float score = 1f - (float)dist / target.Length;
            if (!SquareHeard(want, got)) score -= SquarePenalty;
            if (!PieceHeard(want, got)) score -= PiecePenalty;
            return Math.Max(0f, score);
        }

        /// <summary>대사의 기물을 못 들었거나 다른 기물을 들었을 때 깎는 점수. 이것만으로도 기준 아래로 떨어진다</summary>
        public const float PiecePenalty = 0.5f;

        static readonly HashSet<string> PieceTokens = new HashSet<string> { "king", "queen", "rook", "bishop", "knight", "pawn" };

        // 대사가 기물로 시작하면 받아쓴 문장에서 칸 앞에 들린 마지막 기물이 그 기물인지.
        // 칸 뒤의 기물은 승진 기물("Pawn to B8. Knight!")이라 보지 않는다. 캐슬링처럼 기물이 없으면 true
        static bool PieceHeard(List<string> want, List<string> got)
        {
            if (want.Count == 0 || !PieceTokens.Contains(want[0])) return true;
            int end = SquareIndex(want, got);
            if (end < 0) end = got.Count;
            string piece = null;
            for (int i = 0; i < end; i++)
            {
                if (!PieceTokens.Contains(got[i])) continue;
                piece = got[i];
                if (end == got.Count) break;   // 칸을 못 찾았으면 처음 들린 기물로 본다
            }
            return piece == want[0];
        }

        // 대사의 칸(파일 글자 + 랭크 숫자)이 받아쓴 문장에서 시작하는 자리. 없으면 -1
        static int SquareIndex(List<string> want, List<string> got)
        {
            for (int i = 0; i + 1 < want.Count; i++)
            {
                if (!IsSquareAt(want, i)) continue;
                for (int j = 0; j + 1 < got.Count; j++)
                    if (got[j] == want[i] && got[j + 1] == want[i + 1]) return j;
                return -1;
            }
            return -1;
        }

        static bool IsSquareAt(List<string> t, int i) =>
            t[i].Length == 1 && t[i][0] >= 'a' && t[i][0] <= 'h' && t[i + 1].Length == 1 && char.IsDigit(t[i + 1][0]);

        /// <summary>도착 칸을 못 들었을 때 깎는 점수</summary>
        public const float SquarePenalty = 0.25f;

        // 대사에 칸 이름이 있으면 받아쓴 문장에도 같은 칸(파일 글자 + 랭크 숫자)이 붙어 있는지. 캐슬링처럼 칸이 없으면 true
        static bool SquareHeard(List<string> want, List<string> got)
        {
            for (int i = 0; i + 1 < want.Count; i++)
            {
                if (want[i].Length != 1 || want[i][0] < 'a' || want[i][0] > 'h' || want[i + 1].Length != 1 || !char.IsDigit(want[i + 1][0])) continue;
                for (int j = 0; j + 1 < got.Count; j++)
                    if (got[j] == want[i] && got[j + 1] == want[i + 1]) return true;
                return false;
            }
            return true;
        }

        /// <summary>문장에서 마지막으로 말한 승진 기물 (Queen·Knight·Rook·Bishop). 없으면 None</summary>
        public static PieceType FindPromotion(string heard)
        {
            List<string> tokens = Tokens(heard);
            for (int i = tokens.Count - 1; i >= 0; i--)
            {
                // "queen side"는 승진이 아니다
                if (i + 1 < tokens.Count && tokens[i + 1] == "side") continue;
                switch (tokens[i])
                {
                    case "queen": return PieceType.Queen;
                    case "knight": return PieceType.Knight;
                    case "rook": return PieceType.Rook;
                    case "bishop": return PieceType.Bishop;
                }
            }
            return PieceType.None;
        }

        static readonly HashSet<string> CancelWords = new HashSet<string>
        {
            "cancel", "canceled", "cancelled", "cancels", "council", "counsel", "stop", "undo", "nope",
        };

        /// <summary>취소 낱말("Cancel", "Stop", "Undo")이 들어 있는지</summary>
        public static bool IsCancel(string heard)
        {
            foreach (string t in Tokens(heard)) if (CancelWords.Contains(t)) return true;
            return false;
        }

        // 발음이 비슷해 잘못 받아쓰기 쉬운 낱말 → 대사의 낱말
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "kings", "king" }, { "king's", "king" },
            { "queens", "queen" }, { "quinn", "queen" }, { "quin", "queen" }, { "queeen", "queen" },
            { "rooks", "rook" }, { "rock", "rook" }, { "rocks", "rook" }, { "brook", "rook" }, { "ruk", "rook" }, { "look", "rook" },
            { "bishops", "bishop" }, { "bishup", "bishop" },
            { "knights", "knight" }, { "night", "knight" }, { "nights", "knight" }, { "nite", "knight" }, { "nait", "knight" }, { "nice", "knight" }, { "light", "knight" },
            { "pawns", "pawn" }, { "pon", "pawn" }, { "porn", "pawn" }, { "pond", "pawn" }, { "prawn", "pawn" }, { "paun", "pawn" }, { "pown", "pawn" },
            { "pun", "pawn" }, { "pan", "pawn" }, { "phone", "pawn" }, { "fawn", "pawn" }, { "pong", "pawn" }, { "pound", "pawn" }, { "born", "pawn" }, { "upon", "pawn" },
            { "take", "takes" }, { "took", "takes" }, { "taking", "takes" }, { "taken", "takes" }, { "tex", "takes" }, { "tax", "takes" }, { "tick", "takes" },
            { "castle", "castles" }, { "castling", "castles" }, { "cassel", "castles" }, { "castel", "castles" }, { "castile", "castles" },
            { "sides", "side" }, { "site", "side" }, { "sight", "side" },
        };

        // 칸 이름의 파일 글자로 들리는 낱말 → a~h. 한국식 발음 받아쓰기 포함 ("이 포" → "eat for"). 랭크 숫자 바로 앞에서만 쓴다
        static readonly Dictionary<string, string> FileWords = new Dictionary<string, string>
        {
            { "a", "a" }, { "ay", "a" }, { "hey", "a" }, { "eh", "a" }, { "ei", "a" }, { "hay", "a" },
            { "b", "b" }, { "be", "b" }, { "bee", "b" }, { "bi", "b" }, { "v", "b" }, { "vee", "b" }, { "beat", "b" },
            { "c", "c" }, { "see", "c" }, { "sea", "c" }, { "cee", "c" }, { "si", "c" }, { "she", "c" },
            { "d", "d" }, { "dee", "d" }, { "di", "d" }, { "the", "d" }, { "de", "d" }, { "t", "d" },
            { "e", "e" }, { "ee", "e" }, { "eee", "e" }, { "eat", "e" }, { "it", "e" }, { "ye", "e" }, { "yi", "e" },
            { "f", "f" }, { "ef", "f" }, { "eff", "f" }, { "if", "f" }, { "after", "f" }, { "app", "f" }, { "s", "f" },
            { "g", "g" }, { "gee", "g" }, { "jee", "g" }, { "ji", "g" }, { "jeez", "g" },
            { "h", "h" }, { "aitch", "h" }, { "age", "h" }, { "each", "h" }, { "ach", "h" }, { "edge", "h" }, { "etch", "h" }, { "itchy", "h" },
        };

        // 랭크 숫자로 들리는 낱말 → 1~8. 파일 글자 바로 뒤에서만 쓴다 ("to"가 "2"가 되지 않게)
        static readonly Dictionary<string, string> RankWords = new Dictionary<string, string>
        {
            { "1", "1" }, { "one", "1" }, { "won", "1" }, { "wan", "1" },
            { "2", "2" }, { "two", "2" }, { "to", "2" }, { "too", "2" }, { "tu", "2" }, { "do", "2" },
            { "3", "3" }, { "three", "3" }, { "tree", "3" }, { "free", "3" }, { "sri", "3" }, { "street", "3" },
            { "4", "4" }, { "four", "4" }, { "for", "4" }, { "fore", "4" }, { "poe", "4" }, { "po", "4" }, { "pour", "4" }, { "poor", "4" }, { "poop", "4" }, { "pho", "4" }, { "foe", "4" }, { "fo", "4" }, { "far", "4" },
            { "5", "5" }, { "five", "5" }, { "fife", "5" }, { "pipe", "5" }, { "pie", "5" },
            { "6", "6" }, { "six", "6" }, { "sex", "6" }, { "sicks", "6" }, { "sick", "6" }, { "seeks", "6" }, { "sucks", "6" },
            { "7", "7" }, { "seven", "7" }, { "sevens", "7" }, { "heaven", "7" },
            { "8", "8" }, { "eight", "8" }, { "ate", "8" }, { "eighth", "8" }, { "ait", "8" },
        };

        /// <summary>
        /// 문장을 대사 낱말로 쪼갠다. "Night take F three!" → knight takes f 3
        /// 소문자로 바꾸고 문장부호를 지운 뒤, 글자·숫자 경계("f3")를 가르고, 비슷한 낱말을 대사 낱말로 바꾼다.
        /// </summary>
        public static List<string> Tokens(string s)
        {
            var raw = new List<string>();
            if (string.IsNullOrEmpty(s)) return raw;

            var word = new StringBuilder();
            int kind = 0;   // 0 없음, 1 글자, 2 숫자
            void Flush() { if (word.Length > 0) { raw.Add(word.ToString()); word.Clear(); } kind = 0; }
            foreach (char ch in s.ToLowerInvariant())
            {
                int k = char.IsDigit(ch) ? 2 : (char.IsLetter(ch) || ch == '\'') ? 1 : 0;
                if (k == 0) { Flush(); continue; }
                if (kind != 0 && k != kind) Flush();
                word.Append(ch);
                kind = k;
            }
            Flush();

            var tokens = new List<string>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                string t = raw[i];
                string next = i + 1 < raw.Count ? raw[i + 1] : null;

                // 칸 이름: 파일 글자 + 랭크 숫자 ("f 3", "eff three", "see too")
                if (next != null && FileWords.TryGetValue(t, out string file) && RankWords.TryGetValue(next, out string rank))
                {
                    tokens.Add(file);
                    tokens.Add(rank);
                    i++;
                    continue;
                }
                if (t == "two" || t == "too" || t == "2") { tokens.Add("to"); continue; }   // 파일 글자 뒤가 아니면 "to" ("Pawn 2 E4")
                // 숫자 여러 자리("84")는 한 자리씩 (받아쓰기가 "A4"를 "84"로 쓰는 경우 등)
                if (char.IsDigit(t[0]))
                {
                    foreach (char d in t) tokens.Add(d.ToString());
                    continue;
                }
                tokens.Add(Words.TryGetValue(t, out string w) ? w : t);
            }
            return tokens;
        }

        static string Compact(List<string> tokens)
        {
            var sb = new StringBuilder();
            foreach (string t in tokens) sb.Append(t.Replace("'", ""));
            return sb.ToString();
        }

        /// <summary>target을 text의 어느 부분 문자열과 맞출 때 가장 작은 편집 거리 (앞뒤에 붙은 말은 공짜)</summary>
        static int SubstringDistance(string target, string text)
        {
            int n = target.Length, m = text.Length;
            var prev = new int[m + 1];
            var cur = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = 0;
            for (int i = 1; i <= n; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    int cost = target[i - 1] == text[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                }
                var tmp = prev; prev = cur; cur = tmp;
            }
            int best = int.MaxValue;
            for (int j = 0; j <= m; j++) best = Math.Min(best, prev[j]);
            return best;
        }
    }
}
