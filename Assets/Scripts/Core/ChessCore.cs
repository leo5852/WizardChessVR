// Wizard Chess VR - 체스 규칙 코어
// Unity에 의존하지 않는 순수 C# 코드. 헤드셋 없이도 테스트할 수 있다.
// 좌표: x = 파일(0=a ~ 7=h), y = 랭크(0=1 ~ 7=8). 백은 y=0,1에서 시작.

using System;
using System.Collections.Generic;
using System.Text;

namespace WizardChess.Core
{
    public enum PieceType { None, Pawn, Knight, Bishop, Rook, Queen, King }
    public enum PieceColor { White, Black }
    public enum GameResult { Ongoing, WhiteWins, BlackWins, Draw }

    /// <summary>게임이 끝난 이유. 결과 화면에 그대로 보여준다. 진행 중이면 None.</summary>
    public enum GameEndReason
    {
        None,
        Checkmate,
        Stalemate,
        InsufficientMaterial,   // 기물 부족 (킹 대 킹, 킹+나이트 대 킹 등)
        ThreefoldRepetition,    // 같은 배치가 같은 차례에 세 번
        FiftyMoveRule,          // 양쪽 50수 동안 캡처도 폰 이동도 없음
        Resignation             // 기권 (Board는 모른다. GameFlow가 정한다)
    }

    public static class PieceColorExtensions
    {
        public static PieceColor Opponent(this PieceColor c)
        {
            return c == PieceColor.White ? PieceColor.Black : PieceColor.White;
        }
    }

    public struct Piece
    {
        public readonly PieceType Type;
        public readonly PieceColor Color;

        public Piece(PieceType type, PieceColor color)
        {
            Type = type;
            Color = color;
        }

        public bool IsEmpty { get { return Type == PieceType.None; } }
        public static readonly Piece Empty = new Piece(PieceType.None, PieceColor.White);

        public override string ToString() { return IsEmpty ? "-" : Color + " " + Type; }
    }

    public struct Move
    {
        public readonly int FromX, FromY, ToX, ToY;
        public readonly PieceType Promotion;   // 승진이 아니면 None
        public readonly bool IsCastle;
        public readonly bool IsEnPassant;

        public Move(int fromX, int fromY, int toX, int toY,
                    PieceType promotion = PieceType.None, bool isCastle = false, bool isEnPassant = false)
        {
            FromX = fromX; FromY = fromY; ToX = toX; ToY = toY;
            Promotion = promotion; IsCastle = isCastle; IsEnPassant = isEnPassant;
        }

        /// <summary>UCI 표기 (예: e2e4, e7e8q). Stockfish와 통신할 때 사용.</summary>
        public string ToUci()
        {
            string s = Board.SquareName(FromX, FromY) + Board.SquareName(ToX, ToY);
            if (Promotion != PieceType.None) s += char.ToLower(Board.PieceChar(Promotion));
            return s;
        }

        public override string ToString() { return ToUci(); }
    }

    public class Board
    {
        static readonly int[,] KnightOffsets = { { 1, 2 }, { 2, 1 }, { 2, -1 }, { 1, -2 }, { -1, -2 }, { -2, -1 }, { -2, 1 }, { -1, 2 } };
        static readonly int[,] KingOffsets = { { 1, 0 }, { 1, 1 }, { 0, 1 }, { -1, 1 }, { -1, 0 }, { -1, -1 }, { 0, -1 }, { 1, -1 } };
        static readonly int[,] RookDirs = { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } };
        static readonly int[,] BishopDirs = { { 1, 1 }, { 1, -1 }, { -1, 1 }, { -1, -1 } };
        static readonly PieceType[] BackRank =
            { PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen,
              PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook };

        Piece[,] squares = new Piece[8, 8];

        public PieceColor SideToMove { get; private set; }
        public bool WhiteCastleKing { get; private set; }
        public bool WhiteCastleQueen { get; private set; }
        public bool BlackCastleKing { get; private set; }
        public bool BlackCastleQueen { get; private set; }
        public int EnPassantX { get; private set; }   // 앙파상으로 잡을 수 있는 칸, 없으면 -1
        public int EnPassantY { get; private set; }
        public int HalfmoveClock { get; private set; }
        public int FullmoveNumber { get; private set; }

        public Piece this[int x, int y] { get { return squares[x, y]; } }

        Board()
        {
            EnPassantX = -1;
            EnPassantY = -1;
            FullmoveNumber = 1;
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                    squares[x, y] = Piece.Empty;
        }

        // ───────────────────────── 생성 ─────────────────────────

        public static Board CreateStandard()
        {
            var b = new Board();
            for (int x = 0; x < 8; x++)
            {
                b.squares[x, 0] = new Piece(BackRank[x], PieceColor.White);
                b.squares[x, 1] = new Piece(PieceType.Pawn, PieceColor.White);
                b.squares[x, 6] = new Piece(PieceType.Pawn, PieceColor.Black);
                b.squares[x, 7] = new Piece(BackRank[x], PieceColor.Black);
            }
            b.WhiteCastleKing = b.WhiteCastleQueen = b.BlackCastleKing = b.BlackCastleQueen = true;
            return b;
        }

        /// <summary>FEN 문자열로 보드를 만든다. 특정 상황(체크메이트 직전 등)을 테스트할 때 유용.</summary>
        /// <remarks>
        /// 형식만 검사한다(행 8개, 행마다 8칸, 기물 글자, 차례, 캐슬링, 앙파상 칸, 수 카운터).
        /// 킹이 하나씩 있는지 같은 배치의 타당성은 부르는 쪽이 본다.
        /// 뒤쪽 필드(차례 이후)는 생략할 수 있고, 생략하면 백 차례·캐슬링 없음·0·1로 본다.
        /// </remarks>
        /// <exception cref="ArgumentException">형식이 잘못된 FEN</exception>
        public static Board FromFen(string fen)
        {
            if (string.IsNullOrWhiteSpace(fen)) throw new ArgumentException("FEN이 비어 있습니다");
            var b = new Board();
            string[] parts = fen.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 6) throw new ArgumentException("잘못된 FEN(필드가 6개보다 많음): " + fen);
            string[] rows = parts[0].Split('/');
            if (rows.Length != 8) throw new ArgumentException("잘못된 FEN(행이 8개가 아님): " + fen);

            for (int r = 0; r < 8; r++)
            {
                int y = 7 - r, x = 0;
                foreach (char ch in rows[r])
                {
                    if (ch >= '1' && ch <= '8') { x += ch - '0'; }
                    else
                    {
                        var type = TypeFromChar(ch);
                        if (type == PieceType.None || x >= 8)
                            throw new ArgumentException("잘못된 FEN(" + (8 - r) + "행): " + fen);
                        var color = char.IsUpper(ch) ? PieceColor.White : PieceColor.Black;
                        b.squares[x, y] = new Piece(type, color);
                        x++;
                    }
                    if (x > 8) throw new ArgumentException("잘못된 FEN(" + (8 - r) + "행이 8칸을 넘음): " + fen);
                }
                if (x != 8) throw new ArgumentException("잘못된 FEN(" + (8 - r) + "행이 8칸이 아님): " + fen);
            }

            if (parts.Length > 1 && parts[1] != "w" && parts[1] != "b")
                throw new ArgumentException("잘못된 FEN(차례는 w 또는 b): " + fen);
            b.SideToMove = (parts.Length > 1 && parts[1] == "b") ? PieceColor.Black : PieceColor.White;

            string castling = parts.Length > 2 ? parts[2] : "-";
            if (castling != "-")
                foreach (char ch in castling)
                    if ("KQkq".IndexOf(ch) < 0) throw new ArgumentException("잘못된 FEN(캐슬링): " + fen);
            b.WhiteCastleKing = castling.Contains("K");
            b.WhiteCastleQueen = castling.Contains("Q");
            b.BlackCastleKing = castling.Contains("k");
            b.BlackCastleQueen = castling.Contains("q");

            if (parts.Length > 3 && parts[3] != "-")
            {
                string ep = parts[3];
                if (ep.Length != 2 || ep[0] < 'a' || ep[0] > 'h' || (ep[1] != '3' && ep[1] != '6'))
                    throw new ArgumentException("잘못된 FEN(앙파상 칸): " + fen);
                b.EnPassantX = ep[0] - 'a';
                b.EnPassantY = ep[1] - '1';
            }

            int n;
            if (parts.Length > 4)
            {
                if (!int.TryParse(parts[4], out n) || n < 0) throw new ArgumentException("잘못된 FEN(50수 카운터): " + fen);
                b.HalfmoveClock = n;
            }
            if (parts.Length > 5)
            {
                if (!int.TryParse(parts[5], out n) || n < 1) throw new ArgumentException("잘못된 FEN(수 번호): " + fen);
                b.FullmoveNumber = n;
            }
            return b;
        }

        /// <summary>
        /// 형식은 맞지만 둘 수 없는 배치인지 본다. 문제가 없으면 null, 있으면 이유.
        /// </summary>
        /// <remarks>
        /// 킹이 하나씩인지, 끝줄에 폰이 없는지, 차례가 아닌 쪽이 체크가 아닌지,
        /// 앙파상 칸이 "상대 폰이 방금 두 칸 전진했다"는 배치와 맞는지 본다.
        /// 앙파상 칸이 맞기만 하면, 그 칸을 잡을 수 있는 폰이 없어도 허용한다(FEN은 두 칸 전진 뒤 늘 칸을 적는다).
        /// </remarks>
        public string Validate()
        {
            int whiteKings = 0, blackKings = 0;
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = squares[x, y];
                    if (p.Type == PieceType.King)
                    {
                        if (p.Color == PieceColor.White) whiteKings++; else blackKings++;
                    }
                    if (p.Type == PieceType.Pawn && (y == 0 || y == 7))
                        return "폰이 1랭크나 8랭크에 있음 (" + SquareName(x, y) + ")";
                }
            if (whiteKings != 1 || blackKings != 1)
                return "킹이 백 " + whiteKings + "개, 흑 " + blackKings + "개 (각각 하나여야 함)";
            if (IsInCheck(SideToMove.Opponent()))
                return "차례가 아닌 쪽이 체크 상태";

            if (EnPassantX >= 0)
            {
                // 방금 두 칸 전진한 쪽 = 차례가 아닌 쪽
                PieceColor mover = SideToMove.Opponent();
                int dir = mover == PieceColor.White ? 1 : -1;
                int epRank = mover == PieceColor.White ? 2 : 5;            // 지나간 칸: 3랭크 또는 6랭크
                int x = EnPassantX;
                string name = SquareName(EnPassantX, EnPassantY);
                if (EnPassantY != epRank)
                    return "앙파상 칸 " + name + "이 차례와 맞지 않음";
                if (!squares[x, epRank].IsEmpty || !squares[x, epRank - dir].IsEmpty)
                    return "앙파상 칸 " + name + "이나 그 출발 칸이 비어 있지 않음";
                if (!IsPiece(x, epRank + dir, PieceType.Pawn, mover))
                    return "앙파상 칸 " + name + " 앞에 두 칸 전진한 폰이 없음";
            }
            return null;
        }

        public Board Clone()
        {
            var b = (Board)MemberwiseClone();
            b.squares = (Piece[,])squares.Clone();
            return b;
        }

        // ───────────────────────── 이동 생성 ─────────────────────────

        /// <summary>현재 차례인 쪽의 합법수 전체.</summary>
        public List<Move> GetLegalMoves()
        {
            var pseudo = new List<Move>();
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    var p = squares[x, y];
                    if (!p.IsEmpty && p.Color == SideToMove) AddPseudoMoves(pseudo, x, y, p);
                }

            var legal = new List<Move>(pseudo.Count);
            foreach (var m in pseudo)
            {
                var copy = Clone();
                copy.MakeMove(m);
                if (!copy.IsInCheck(SideToMove)) legal.Add(m);
            }
            return legal;
        }

        /// <summary>특정 칸에 있는 기물의 합법수. 포인터로 기물을 골랐을 때 이동 가능한 칸 표시에 사용.</summary>
        public List<Move> GetLegalMovesFrom(int x, int y)
        {
            return GetLegalMoves().FindAll(m => m.FromX == x && m.FromY == y);
        }

        void AddPseudoMoves(List<Move> moves, int x, int y, Piece p)
        {
            switch (p.Type)
            {
                case PieceType.Pawn: AddPawnMoves(moves, x, y, p.Color); break;
                case PieceType.Knight: AddStepMoves(moves, x, y, p.Color, KnightOffsets); break;
                case PieceType.Bishop: AddSlideMoves(moves, x, y, p.Color, BishopDirs); break;
                case PieceType.Rook: AddSlideMoves(moves, x, y, p.Color, RookDirs); break;
                case PieceType.Queen:
                    AddSlideMoves(moves, x, y, p.Color, RookDirs);
                    AddSlideMoves(moves, x, y, p.Color, BishopDirs);
                    break;
                case PieceType.King:
                    AddStepMoves(moves, x, y, p.Color, KingOffsets);
                    AddCastlingMoves(moves, x, y, p.Color);
                    break;
            }
        }

        void AddPawnMoves(List<Move> moves, int x, int y, PieceColor c)
        {
            int dir = c == PieceColor.White ? 1 : -1;
            int startRank = c == PieceColor.White ? 1 : 6;
            int lastRank = c == PieceColor.White ? 7 : 0;
            int ny = y + dir;
            if (!InBounds(x, ny)) return;

            if (squares[x, ny].IsEmpty)
            {
                AddPawnMove(moves, x, y, x, ny, lastRank);
                if (y == startRank && squares[x, y + 2 * dir].IsEmpty)
                    moves.Add(new Move(x, y, x, y + 2 * dir));
            }

            for (int dx = -1; dx <= 1; dx += 2)
            {
                int nx = x + dx;
                if (!InBounds(nx, ny)) continue;
                var target = squares[nx, ny];
                if (!target.IsEmpty && target.Color != c)
                    AddPawnMove(moves, x, y, nx, ny, lastRank);
                else if (nx == EnPassantX && ny == EnPassantY)
                    moves.Add(new Move(x, y, nx, ny, PieceType.None, false, true));
            }
        }

        static void AddPawnMove(List<Move> moves, int fx, int fy, int tx, int ty, int lastRank)
        {
            if (ty == lastRank)
            {
                moves.Add(new Move(fx, fy, tx, ty, PieceType.Queen));
                moves.Add(new Move(fx, fy, tx, ty, PieceType.Rook));
                moves.Add(new Move(fx, fy, tx, ty, PieceType.Bishop));
                moves.Add(new Move(fx, fy, tx, ty, PieceType.Knight));
            }
            else moves.Add(new Move(fx, fy, tx, ty));
        }

        void AddStepMoves(List<Move> moves, int x, int y, PieceColor c, int[,] offsets)
        {
            for (int i = 0; i < offsets.GetLength(0); i++)
            {
                int nx = x + offsets[i, 0], ny = y + offsets[i, 1];
                if (!InBounds(nx, ny)) continue;
                var t = squares[nx, ny];
                if (t.IsEmpty || t.Color != c) moves.Add(new Move(x, y, nx, ny));
            }
        }

        void AddSlideMoves(List<Move> moves, int x, int y, PieceColor c, int[,] dirs)
        {
            for (int i = 0; i < dirs.GetLength(0); i++)
            {
                int nx = x + dirs[i, 0], ny = y + dirs[i, 1];
                while (InBounds(nx, ny))
                {
                    var t = squares[nx, ny];
                    if (t.IsEmpty) moves.Add(new Move(x, y, nx, ny));
                    else
                    {
                        if (t.Color != c) moves.Add(new Move(x, y, nx, ny));
                        break;
                    }
                    nx += dirs[i, 0]; ny += dirs[i, 1];
                }
            }
        }

        void AddCastlingMoves(List<Move> moves, int x, int y, PieceColor c)
        {
            int rank = c == PieceColor.White ? 0 : 7;
            if (x != 4 || y != rank) return;
            bool canKing = c == PieceColor.White ? WhiteCastleKing : BlackCastleKing;
            bool canQueen = c == PieceColor.White ? WhiteCastleQueen : BlackCastleQueen;
            if (!canKing && !canQueen) return;

            var opp = c.Opponent();
            if (IsSquareAttacked(4, rank, opp)) return;   // 체크 상태에서는 캐슬링 불가

            if (canKing && squares[5, rank].IsEmpty && squares[6, rank].IsEmpty
                && IsPiece(7, rank, PieceType.Rook, c)
                && !IsSquareAttacked(5, rank, opp) && !IsSquareAttacked(6, rank, opp))
                moves.Add(new Move(4, rank, 6, rank, PieceType.None, true));

            if (canQueen && squares[1, rank].IsEmpty && squares[2, rank].IsEmpty && squares[3, rank].IsEmpty
                && IsPiece(0, rank, PieceType.Rook, c)
                && !IsSquareAttacked(3, rank, opp) && !IsSquareAttacked(2, rank, opp))
                moves.Add(new Move(4, rank, 2, rank, PieceType.None, true));
        }

        // ───────────────────────── 공격 / 체크 ─────────────────────────

        public bool IsSquareAttacked(int x, int y, PieceColor by)
        {
            // 폰: by 색의 폰은 앞쪽 대각선을 공격하므로, 공격하는 폰은 (x±1, y-dir)에 있다
            int dir = by == PieceColor.White ? 1 : -1;
            if (IsPiece(x - 1, y - dir, PieceType.Pawn, by) || IsPiece(x + 1, y - dir, PieceType.Pawn, by)) return true;

            for (int i = 0; i < 8; i++)
            {
                if (IsPiece(x + KnightOffsets[i, 0], y + KnightOffsets[i, 1], PieceType.Knight, by)) return true;
                if (IsPiece(x + KingOffsets[i, 0], y + KingOffsets[i, 1], PieceType.King, by)) return true;
            }

            if (SlideAttack(x, y, by, RookDirs, PieceType.Rook)) return true;
            if (SlideAttack(x, y, by, BishopDirs, PieceType.Bishop)) return true;
            return false;
        }

        bool SlideAttack(int x, int y, PieceColor by, int[,] dirs, PieceType slider)
        {
            for (int i = 0; i < 4; i++)
            {
                int nx = x + dirs[i, 0], ny = y + dirs[i, 1];
                while (InBounds(nx, ny))
                {
                    var t = squares[nx, ny];
                    if (!t.IsEmpty)
                    {
                        if (t.Color == by && (t.Type == slider || t.Type == PieceType.Queen)) return true;
                        break;
                    }
                    nx += dirs[i, 0]; ny += dirs[i, 1];
                }
            }
            return false;
        }

        public bool IsInCheck(PieceColor c)
        {
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                    if (IsPiece(x, y, PieceType.King, c)) return IsSquareAttacked(x, y, c.Opponent());
            return false;
        }

        // ───────────────────────── 수 두기 ─────────────────────────

        /// <summary>수를 보드에 적용한다. 합법성은 검사하지 않으므로 GetLegalMoves로 얻은 수만 넣을 것.</summary>
        public void MakeMove(Move m)
        {
            var mover = squares[m.FromX, m.FromY];
            bool isCapture = !squares[m.ToX, m.ToY].IsEmpty || m.IsEnPassant;

            squares[m.ToX, m.ToY] = m.Promotion != PieceType.None ? new Piece(m.Promotion, mover.Color) : mover;
            squares[m.FromX, m.FromY] = Piece.Empty;

            if (m.IsEnPassant) squares[m.ToX, m.FromY] = Piece.Empty;

            if (m.IsCastle)
            {
                int rank = m.FromY;
                if (m.ToX == 6) { squares[5, rank] = squares[7, rank]; squares[7, rank] = Piece.Empty; }
                else { squares[3, rank] = squares[0, rank]; squares[0, rank] = Piece.Empty; }
            }

            // 캐슬링 권리 갱신
            if (mover.Type == PieceType.King)
            {
                if (mover.Color == PieceColor.White) WhiteCastleKing = WhiteCastleQueen = false;
                else BlackCastleKing = BlackCastleQueen = false;
            }
            ClearCastlingIfRookSquare(m.FromX, m.FromY);
            ClearCastlingIfRookSquare(m.ToX, m.ToY);

            // 앙파상 대상 칸 갱신
            EnPassantX = EnPassantY = -1;
            if (mover.Type == PieceType.Pawn && Math.Abs(m.ToY - m.FromY) == 2)
            {
                EnPassantX = m.FromX;
                EnPassantY = (m.FromY + m.ToY) / 2;
            }

            HalfmoveClock = (mover.Type == PieceType.Pawn || isCapture) ? 0 : HalfmoveClock + 1;
            if (SideToMove == PieceColor.Black) FullmoveNumber++;
            SideToMove = SideToMove.Opponent();
        }

        void ClearCastlingIfRookSquare(int x, int y)
        {
            if (x == 0 && y == 0) WhiteCastleQueen = false;
            if (x == 7 && y == 0) WhiteCastleKing = false;
            if (x == 0 && y == 7) BlackCastleQueen = false;
            if (x == 7 && y == 7) BlackCastleKing = false;
        }

        // ───────────────────────── 게임 결과 ─────────────────────────

        public GameResult GetResult()
        {
            GameEndReason reason;
            return GetResult(out reason);
        }

        /// <summary>
        /// 결과와 끝난 이유를 판정한다. 무승부는 모두 자동으로 처리한다(규칙 확정서).
        /// </summary>
        /// <param name="reason">끝난 이유. 진행 중이면 None.</param>
        /// <param name="history">3회 반복을 판정할 기록. null이면 3회 반복은 보지 않는다(Board 혼자서는 지난 배치를 모른다).</param>
        public GameResult GetResult(out GameEndReason reason, PositionHistory history = null)
        {
            // 체크메이트·스테일메이트를 먼저 본다. 50수째에 체크메이트가 나면 체크메이트가 우선이다.
            if (GetLegalMoves().Count == 0)
            {
                if (!IsInCheck(SideToMove))
                {
                    reason = GameEndReason.Stalemate;
                    return GameResult.Draw;
                }
                reason = GameEndReason.Checkmate;
                return SideToMove == PieceColor.White ? GameResult.BlackWins : GameResult.WhiteWins;
            }
            if (HasInsufficientMaterial())
            {
                reason = GameEndReason.InsufficientMaterial;
                return GameResult.Draw;
            }
            if (HalfmoveClock >= 100)
            {
                reason = GameEndReason.FiftyMoveRule;
                return GameResult.Draw;
            }
            if (history != null && history.CountOf(this) >= 3)
            {
                reason = GameEndReason.ThreefoldRepetition;
                return GameResult.Draw;
            }
            reason = GameEndReason.None;
            return GameResult.Ongoing;
        }

        /// <summary>
        /// 양쪽 모두 체크메이트를 만들 수 없는 기물만 남았는지.
        /// 킹 대 킹, 킹+마이너 1개 대 킹, 그리고 남은 마이너가 모두 같은 색 칸의 비숍인 경우다.
        /// </summary>
        /// <remarks>킹+나이트 대 킹+나이트처럼 상대가 도와주면 메이트가 나는 배치는 무승부로 보지 않는다.</remarks>
        public bool HasInsufficientMaterial()
        {
            int minors = 0, knights = 0;
            bool bishopOnLight = false, bishopOnDark = false;
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    switch (squares[x, y].Type)
                    {
                        case PieceType.Pawn:
                        case PieceType.Rook:
                        case PieceType.Queen:
                            return false;
                        case PieceType.Knight:
                            minors++; knights++;
                            break;
                        case PieceType.Bishop:
                            minors++;
                            if ((x + y) % 2 == 0) bishopOnDark = true; else bishopOnLight = true;   // a1은 어두운 칸
                            break;
                    }
                }
            if (minors <= 1) return true;
            // 나이트 없이 비숍만 남았고, 모두 같은 색 칸이면 어느 쪽도 메이트를 못 만든다
            return knights == 0 && !(bishopOnLight && bishopOnDark);
        }

        /// <summary>
        /// 3회 반복 판정용 배치 키: 기물 배치, 차례, 캐슬링 권리, 앙파상 칸.
        /// </summary>
        /// <remarks>
        /// 앙파상 칸은 실제로 앙파상을 둘 수 있을 때만 넣는다. FEN은 폰이 2칸 갈 때마다 칸을 적어서,
        /// 그대로 쓰면 같은 배치를 다른 배치로 센다.
        /// </remarks>
        public string PositionKey()
        {
            string fen = ToFen();
            // FEN 앞 세 필드(배치, 차례, 캐슬링)
            int third = IndexOfNth(fen, ' ', 3);
            string key = fen.Substring(0, third);

            bool epPossible = false;
            if (EnPassantX >= 0)
                foreach (var m in GetLegalMoves())
                    if (m.IsEnPassant) { epPossible = true; break; }
            return key + (epPossible ? " " + SquareName(EnPassantX, EnPassantY) : " -");
        }

        static int IndexOfNth(string s, char c, int n)
        {
            int idx = -1;
            for (int i = 0; i < n; i++)
            {
                idx = s.IndexOf(c, idx + 1);
                if (idx < 0) return s.Length;
            }
            return idx;
        }

        // ───────────────────────── 표기 변환 ─────────────────────────

        public string ToFen()
        {
            var sb = new StringBuilder();
            for (int y = 7; y >= 0; y--)
            {
                int empty = 0;
                for (int x = 0; x < 8; x++)
                {
                    var p = squares[x, y];
                    if (p.IsEmpty) { empty++; continue; }
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    char ch = PieceChar(p.Type);
                    sb.Append(p.Color == PieceColor.White ? ch : char.ToLower(ch));
                }
                if (empty > 0) sb.Append(empty);
                if (y > 0) sb.Append('/');
            }

            sb.Append(SideToMove == PieceColor.White ? " w " : " b ");
            string castling = (WhiteCastleKing ? "K" : "") + (WhiteCastleQueen ? "Q" : "")
                            + (BlackCastleKing ? "k" : "") + (BlackCastleQueen ? "q" : "");
            sb.Append(castling.Length > 0 ? castling : "-");
            sb.Append(' ');
            sb.Append(EnPassantX >= 0 ? SquareName(EnPassantX, EnPassantY) : "-");
            sb.Append(' ').Append(HalfmoveClock).Append(' ').Append(FullmoveNumber);
            return sb.ToString();
        }

        /// <summary>UCI 문자열(예: "e2e4", "e7e8q")을 현재 보드의 합법수로 변환한다.</summary>
        public bool TryParseUci(string uci, out Move move)
        {
            move = default(Move);
            if (string.IsNullOrEmpty(uci) || uci.Length < 4) return false;
            int fx = uci[0] - 'a', fy = uci[1] - '1', tx = uci[2] - 'a', ty = uci[3] - '1';
            var promo = uci.Length >= 5 ? TypeFromChar(uci[4]) : PieceType.None;

            foreach (var m in GetLegalMoves())
            {
                if (m.FromX == fx && m.FromY == fy && m.ToX == tx && m.ToY == ty && m.Promotion == promo)
                {
                    move = m;
                    return true;
                }
            }
            return false;
        }

        // ───────────────────────── 유틸 ─────────────────────────

        public static bool InBounds(int x, int y) { return x >= 0 && x < 8 && y >= 0 && y < 8; }

        public static string SquareName(int x, int y) { return "" + (char)('a' + x) + (char)('1' + y); }

        public static char PieceChar(PieceType t)
        {
            switch (t)
            {
                case PieceType.Pawn: return 'P';
                case PieceType.Knight: return 'N';
                case PieceType.Bishop: return 'B';
                case PieceType.Rook: return 'R';
                case PieceType.Queen: return 'Q';
                case PieceType.King: return 'K';
                default: return '?';
            }
        }

        static PieceType TypeFromChar(char ch)
        {
            switch (char.ToLower(ch))
            {
                case 'p': return PieceType.Pawn;
                case 'n': return PieceType.Knight;
                case 'b': return PieceType.Bishop;
                case 'r': return PieceType.Rook;
                case 'q': return PieceType.Queen;
                case 'k': return PieceType.King;
                default: return PieceType.None;
            }
        }

        bool IsPiece(int x, int y, PieceType type, PieceColor color)
        {
            if (!InBounds(x, y)) return false;
            var p = squares[x, y];
            return p.Type == type && p.Color == color;
        }
    }

    /// <summary>
    /// 지금까지 나온 배치를 세어 3회 반복을 판정한다.
    /// </summary>
    /// <remarks>
    /// Board.MakeMove는 합법수 계산 중 복사본에서도 수없이 불리므로 Board 안에 기록을 두지 않고,
    /// 실제 게임의 수를 두는 쪽(GameFlow)이 수를 둘 때마다 Record한다.
    /// </remarks>
    public class PositionHistory
    {
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();

        /// <summary>board의 현재 배치를 한 번 센다. 센 뒤의 횟수를 돌려준다.</summary>
        public int Record(Board board)
        {
            string key = board.PositionKey();
            int n;
            counts.TryGetValue(key, out n);
            counts[key] = ++n;
            return n;
        }

        /// <summary>board의 현재 배치가 지금까지 몇 번 나왔는지</summary>
        public int CountOf(Board board)
        {
            int n;
            counts.TryGetValue(board.PositionKey(), out n);
            return n;
        }

        public void Clear() { counts.Clear(); }
    }
}
