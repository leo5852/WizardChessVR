using System;
using System.Collections.Generic;
using System.Text;
using WizardChess.Core;

namespace WizardChess.Command
{
    /// <summary>
    /// 수 하나를 영어 대사로 만들고, 받아쓴 문장이 그 대사와 얼마나 닮았는지 잰다.
    /// 대사 형식: "Knight takes F3." "Pawn to E8. Queen!" "Castles kingside." "Pawn takes D6. En passant."
    /// 장군(Check/Checkmate)은 플레이어가 읽지 않는다. 하늘 음성이 알린다 (다른 작업).
    /// Unity에 의존하지 않아서 에디터 밖에서도 테스트할 수 있다.
    /// </summary>
    /// <remarks>
    /// 비교는 몸통(기물·동작·도착 칸, 캐슬링이면 "Castles kingside")만 본다. 꼬리(En passant)는 읽지 않아도 된다.
    /// 승진 기물은 무엇으로 승진할지 정하는 말이라 따로 FindPromotion으로 찾는다.
    /// 한국 사람이 읽는 영어를 받아쓰므로 발음이 비슷한 낱말(night→knight, see→c, two→2 등)을 같은 말로 보고,
    /// 띄어쓰기를 지운 글자열끼리 편집 거리로 비교한다.
    /// </remarks>
    public static class VoiceLines
    {
        /// <summary>몸통이 이 점수(0~1) 이상 닮으면 맞게 읽은 것으로 본다</summary>
        public const float DefaultThreshold = 0.6f;

        // ───────────────────────── 대사 만들기 ─────────────────────────

        /// <summary>몸통 대사. 예: "Knight takes F3." "Castles queenside."</summary>
        public static string Core(Board board, Move move)
        {
            if (move.IsCastle) return move.ToX > move.FromX ? "Castles kingside." : "Castles queenside.";
            PieceType type = board[move.FromX, move.FromY].Type;
            bool capture = move.IsEnPassant || !board[move.ToX, move.ToY].IsEmpty;
            return PieceWord(type) + (capture ? " takes " : " to ") + Board.SquareName(move.ToX, move.ToY).ToUpperInvariant() + ".";
        }

        /// <summary>읽을 대사 전체. 몸통 + 승진 기물 + En passant. 장군은 붙이지 않는다 (하늘 음성이 알린다)</summary>
        public static string Full(Board board, Move move)
        {
            var sb = new StringBuilder(Core(board, move));
            if (move.Promotion != PieceType.None) sb.Append(' ').Append(PieceWord(move.Promotion)).Append('!');
            if (move.IsEnPassant) sb.Append(" En passant.");
            return sb.ToString();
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
            string target = Fold(Compact(want));
            string text = Fold(Compact(got));
            if (target.Length == 0 || text.Length == 0) return 0f;
            float dist = SubstringDistance(target, text);
            float score = 1f - dist / target.Length;
            Heard square = SquareCheck(want, got);
            if (square == Heard.Unclear && !HasDestination(got)) return 0f;   // 칸을 아예 말하지 않았다 ("Knight to")
            score -= Penalty(square, SquarePenalty, UnclearPenalty);
            score -= Penalty(PieceCheck(want, got), PiecePenalty, UnclearPenalty);
            score -= Penalty(ActionCheck(want, got), PiecePenalty, 0f);
            return Math.Max(0f, score);
        }

        enum Heard { Same, Unclear, Other }

        static float Penalty(Heard h, float other, float unclear) =>
            h == Heard.Other ? other : h == Heard.Unclear ? unclear : 0f;

        /// <summary>대사와 다른 기물을 들었을 때 깎는 점수. 이것만으로도 기준 아래로 떨어진다</summary>
        public const float PiecePenalty = 0.5f;

        /// <summary>
        /// 기물·칸을 알아듣지 못했지만 다른 것으로 들리지도 않았을 때 깎는 점수.
        /// 한국식 발음은 받아쓰기가 엉뚱한 낱말로 나오기 쉬워 조금만 깎는다
        /// </summary>
        public const float UnclearPenalty = 0.1f;

        static readonly HashSet<string> PieceTokens = new HashSet<string> { "king", "queen", "rook", "bishop", "knight", "pawn" };

        // 대사가 기물로 시작하면 받아쓴 문장에서 칸 앞에 들린 마지막 기물이 그 기물인지.
        // 칸 뒤의 기물은 승진 기물("Pawn to B8. Knight!")이라 보지 않는다. 캐슬링처럼 기물이 없으면 true
        // 기물을 못 알아들었으면 칸 앞 낱말 중 발음이 그 기물에 가장 가까운 것이 있는지 본다 ("palm" → pawn)
        static Heard PieceCheck(List<string> want, List<string> got)
        {
            if (want.Count > 0 && want[0] == "castles")
            {
                // 캐슬링은 방향(king/queen)이 기물 자리다. 반대쪽만 들렸으면 다른 수
                // "kingside"처럼 붙여 쓴 것도 있어 이어 붙인 글자열에서 찾는다
                string wantText = Compact(want), gotText = Compact(got);
                string side = wantText.Contains("king") ? "king" : "queen";
                string otherSide = side == "king" ? "queen" : "king";
                return gotText.Contains(side) ? Heard.Same : gotText.Contains(otherSide) ? Heard.Other : Heard.Unclear;
            }
            if (want.Count == 0 || !PieceTokens.Contains(want[0])) return Heard.Same;
            int end = LastSquare(got);
            if (end < 0) end = got.Count;
            string piece = null;
            for (int i = 0; i < end; i++)
            {
                if (!PieceTokens.Contains(got[i])) continue;
                piece = got[i];
                if (end == got.Count) break;   // 칸을 못 찾았으면 처음 들린 기물로 본다
            }
            if (piece != null) return piece == want[0] ? Heard.Same : Heard.Other;
            for (int i = 0; i < end; i++)
                if (ClosestPiece(got[i]) == want[0]) return Heard.Same;
            return Heard.Unclear;
        }

        // 대사의 동작(to / takes)과 반대 동작만 들렸으면 Other. 둘 다 안 들렸으면 편집 거리만 본다
        static Heard ActionCheck(List<string> want, List<string> got)
        {
            string action = want.Contains("takes") ? "takes" : want.Contains("to") ? "to" : null;
            if (action == null) return Heard.Same;   // 캐슬링
            string other = action == "takes" ? "to" : "takes";
            // 명령 안(칸 앞에 들린 마지막 기물 ~ 도착 칸)만 본다. "I would like to say Knight takes F3"의 앞말 "to"는 세지 않는다
            int end = LastSquare(got);
            if (end < 0) end = got.Count;
            int start = 0;
            for (int k = end - 1; k >= 0; k--)
                if (PieceTokens.Contains(got[k])) { start = k; break; }
            bool hasAction = false, hasOther = false;
            for (int k = start; k < end; k++)
            {
                if (got[k] == action) hasAction = true;
                else if (got[k] == other) hasOther = true;
            }
            return hasAction ? Heard.Same : hasOther ? Heard.Other : Heard.Unclear;
        }

        // 발음을 접은 낱말이 기물 이름 하나와만 편집 거리 1 이내로 가까우면 그 기물. 아니면 null
        static string ClosestPiece(string word)
        {
            string w = Fold(word);
            if (w.Length < 3) return null;
            string best = null;
            float bestDist = float.MaxValue;
            bool tie = false;
            foreach (string piece in PieceTokens)
            {
                string p = Fold(piece);
                float d = SubstringDistance(p, w) + Math.Max(0, w.Length - p.Length);
                if (d < bestDist) { bestDist = d; best = piece; tie = false; }
                else if (d == bestDist) tie = true;
            }
            return !tie && bestDist <= 1f ? best : null;
        }

        // 동작(to/takes) 뒤에, 동작이 없으면 기물 뒤에 무슨 말이든 들렸는지. 칸을 못 알아들어도 뭔가 말했으면 발음 탓으로 본다.
        // "Knight to"처럼 말이 끝나 버렸으면(받아쓰기가 끝을 잘라 먹었을 때도) 칸을 듣지 못한 것이다
        static bool HasDestination(List<string> got)
        {
            int last = -1;
            for (int k = got.Count - 1; k >= 0; k--)
                if (got[k] == "to" || got[k] == "takes") { last = k; break; }
            if (last < 0)
                for (int k = got.Count - 1; k >= 0; k--)
                    if (PieceTokens.Contains(got[k])) { last = k; break; }
            return last < got.Count - 1;
        }

        // 받아쓴 문장에서 마지막으로 들린 칸(파일 글자 + 랭크 숫자)의 자리. 그것을 도착 칸으로 본다. 없으면 -1.
        // "Knight from F3 to F5"처럼 칸이 여럿이면 앞의 것은 출발 칸이다
        static int LastSquare(List<string> got)
        {
            for (int j = got.Count - 2; j >= 0; j--)
                if (IsSquareAt(got, j)) return j;
            return -1;
        }

        // 숫자 낱말이면 true. "F30"의 0처럼 랭크 뒤에 숫자가 더 붙으면 그 칸이 아니다
        static bool DigitAt(List<string> t, int i) => i < t.Count && t[i].Length > 0 && char.IsDigit(t[i][0]);

        static bool IsSquareAt(List<string> t, int i) =>
            t[i].Length == 1 && t[i][0] >= 'a' && t[i][0] <= 'h' && t[i + 1].Length == 1 && char.IsDigit(t[i + 1][0]);

        /// <summary>대사와 다른 칸을 들었을 때 깎는 점수. 이것만으로도 기준 아래로 떨어진다</summary>
        public const float SquarePenalty = 0.5f;

        // 마지막으로 들린 칸(도착 칸)이 대사의 칸이면 Same. 다른 칸이거나 랭크 뒤에 숫자가 더 붙었으면 Other ("F5", "F30"),
        // 칸은 못 알아들었는데 다른 랭크 숫자가 들렸으면 Other ("84"), 아무것도 못 알아들었으면 Unclear. 캐슬링처럼 칸이 없으면 Same
        static Heard SquareCheck(List<string> want, List<string> got)
        {
            for (int i = 0; i + 1 < want.Count; i++)
            {
                if (!IsSquareAt(want, i)) continue;
                int j = LastSquare(got);
                if (j >= 0)
                    return got[j] == want[i] && got[j + 1] == want[i + 1] && !DigitAt(got, j + 2) ? Heard.Same : Heard.Other;
                for (int k = 0; k < got.Count; k++)
                    if (DigitAt(got, k) && got[k] != want[i + 1]) return Heard.Other;
                return Heard.Unclear;
            }
            return Heard.Same;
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
            { "palm", "pawn" }, { "prone", "pawn" }, { "want", "pawn" }, { "pone", "pawn" }, { "pawned", "pawn" }, { "bone", "pawn" }, { "fun", "pawn" },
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

        // 칸 하나가 한 낱말로 받아써진 것 ("에프 포" → "airport", "이 포" → "equal") → 파일 글자 + 랭크 숫자
        static readonly Dictionary<string, string> SquareWords = new Dictionary<string, string>
        {
            { "airport", "f4" }, { "effort", "f4" }, { "afford", "f4" }, { "fo", "f4" }, { "efo", "f4" },
            { "equal", "e4" }, { "eapo", "e4" }, { "ipo", "e4" }, { "deepo", "d4" }, { "depot", "d4" },
            { "seafood", "c4" }, { "jeepo", "g4" },
        };

        // 랭크 숫자로 들리는 낱말 → 1~8. 파일 글자 바로 뒤에서만 쓴다 ("to"가 "2"가 되지 않게)
        static readonly Dictionary<string, string> RankWords = new Dictionary<string, string>
        {
            { "1", "1" }, { "one", "1" }, { "won", "1" }, { "wan", "1" },
            { "2", "2" }, { "two", "2" }, { "to", "2" }, { "too", "2" }, { "tu", "2" }, { "do", "2" },
            { "3", "3" }, { "three", "3" }, { "tree", "3" }, { "free", "3" }, { "sri", "3" }, { "street", "3" },
            { "4", "4" }, { "four", "4" }, { "for", "4" }, { "fore", "4" }, { "poe", "4" }, { "po", "4" }, { "pour", "4" }, { "poor", "4" }, { "poop", "4" }, { "pho", "4" }, { "foe", "4" }, { "fo", "4" }, { "far", "4" },
            { "paul", "4" }, { "pole", "4" }, { "pool", "4" }, { "pork", "4" }, { "ford", "4" }, { "fall", "4" },
            { "5", "5" }, { "five", "5" }, { "fife", "5" }, { "pipe", "5" }, { "pie", "5" }, { "fight", "5" }, { "pi", "5" }, { "paipu", "5" },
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
                if (SquareWords.TryGetValue(t, out string sq))
                {
                    tokens.Add(sq.Substring(0, 1));
                    tokens.Add(sq.Substring(1));
                    continue;
                }
                if (t == "two" || t == "too" || t == "2")
                {
                    // 칸 바로 뒤면 랭크에 붙은 숫자다 ("F3 2" → f 3 2, 두 자리 랭크로 거절된다). 아니면 "to" ("Pawn 2 E4")
                    tokens.Add(tokens.Count >= 2 && IsSquareAt(tokens, tokens.Count - 2) ? "2" : "to");
                    continue;
                }   // 파일 글자 뒤가 아니면 "to" ("Pawn 2 E4")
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

        /// <summary>
        /// 한국어에서 잘 구분되지 않는 소리를 하나로 접는다: f·v·b→p, d→t, g→k, z→j, r→l, ph→p, th→t, 겹친 글자는 하나로.
        /// 그래서 "fawn"·"born"·"palm"이 "pawn"과 가까워진다
        /// </summary>
        static string Fold(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                char next = i + 1 < s.Length ? s[i + 1] : '\0';
                if ((c == 'p' || c == 't') && next == 'h') { i++; }
                else if (c == 'f' || c == 'v' || c == 'b') c = 'p';
                else if (c == 'd') c = 't';
                else if (c == 'g' || c == 'q') c = 'k';
                else if (c == 'z') c = 'j';
                else if (c == 'r') c = 'l';
                if (sb.Length > 0 && sb[sb.Length - 1] == c) continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        static bool IsVowel(char c) => c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u' || c == 'y' || c == 'w';

        /// <summary>
        /// target을 text의 어느 부분 문자열과 맞출 때 가장 작은 편집 거리 (앞뒤에 붙은 말은 공짜).
        /// 모음끼리 바뀐 것은 반만 센다 (한국식 발음은 모음이 자주 달리 받아써진다)
        /// </summary>
        static float SubstringDistance(string target, string text)
        {
            int n = target.Length, m = text.Length;
            var prev = new float[m + 1];
            var cur = new float[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = 0;
            for (int i = 1; i <= n; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= m; j++)
                {
                    char a = target[i - 1], b = text[j - 1];
                    float cost = a == b ? 0f : IsVowel(a) && IsVowel(b) ? 0.5f : 1f;
                    cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                }
                var tmp = prev; prev = cur; cur = tmp;
            }
            float best = float.MaxValue;
            for (int j = 0; j <= m; j++) best = Math.Min(best, prev[j]);
            return best;
        }
    }
}
