using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.DevTools
{
    /// <summary>
    /// 잡기 연출 테스트 (씬 Test_Capture). 기물 하나와 잡는 방식을 고르면 그 장면만 바로 만들어 재생한다.
    /// </summary>
    /// <remarks>
    /// <para><b>방식</b> ① 상대가 잡기(내가 안 탄 기물) ② 내 탑승 기물 잃기 ③ 지휘로 잡기(폰은 자동 공격) ④ 탄 기물로 잡기(휘두르기 필요, F4 = 성공).</para>
    /// <para><b>조작</b> 화면 왼쪽 위 버튼, 또는 키보드 1~6 = 킹·퀸·룩·비숍·나이트·폰으로 재생, 7 = 방식 바꾸기, 8 = 같은 장면 다시, 
    /// P = 여섯 기물 연속 재생 (Quest에서도 볼 수 있게). 숫자 9·0, 영문 키 대부분은 XR 시뮬레이터가 쓰므로 피했다.</para>
    /// <para>배치는 공격 기물과 잡힐 기물만 두고 킹은 e1·e8 (킹 장면은 공격하는 킹이 그 진영 킹). 
    /// 상대 쪽 장면(①②)은 흑 차례로 시작하고 AI 수동 모드로 잡는 수를 대신 둔다.</para>
    /// </remarks>
    public class CaptureTestBench : MonoBehaviour
    {
        public enum Mode { OpponentCaptures, LoseBoarded, CommandCaptures, BoardedCaptures }

        static readonly PieceType[] Types = { PieceType.King, PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight, PieceType.Pawn };
        static readonly string[] TypeNames = { "킹", "퀸", "룩", "비숍", "나이트", "폰" };
        static readonly string[] ModeNames = { "① 상대가 잡기", "② 내 탑승 기물 잃기", "③ 지휘로 잡기", "④ 탄 기물로 잡기" };

        [SerializeField] Mode mode = Mode.OpponentCaptures;
        [Tooltip("켜면 Play 시작 때 현재 방식으로 여섯 기물을 연속 재생한다 (Quest에서 손 안 대고 보기)")]
        [SerializeField] bool playAllOnStart;
        [Tooltip("연속 재생 때 장면 사이 쉬는 시간 (초)")]
        [SerializeField] float pauseBetween = 1.5f;
        [SerializeField] bool showPanel = true;

        [Header("연결 (비워두면 자동으로 찾음)")]
        [SerializeField] DevBoardTools dev;
        [SerializeField] PlayerBoarding boarding;

        int lastType = 1;
        string status = "기물을 고르세요";
        Coroutine running;

        bool Busy => running != null || CaptureCinematic.IsPlaying || (boarding != null && boarding.IsTransitioning);

        void Start()
        {
            if (dev == null) dev = FindAnyObjectByType<DevBoardTools>();
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            if (playAllOnStart) running = StartCoroutine(PlayAll());
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
            for (int i = 0; i < keys.Length; i++)
                if (kb[keys[i]].wasPressedThisFrame) Play(i);
            if (kb.digit7Key.wasPressedThisFrame) NextMode();
            if (kb.digit8Key.wasPressedThisFrame) Play(lastType);
            if (kb.pKey.wasPressedThisFrame && !Busy) running = StartCoroutine(PlayAll());
        }

        public void NextMode()
        {
            mode = (Mode)(((int)mode + 1) % 4);
            status = ModeNames[(int)mode] + " 선택됨";
        }

        /// <summary>고른 기물로 현재 방식 장면을 만들어 재생한다.</summary>
        public void Play(int typeIndex)
        {
            if (Busy) { status = "연출이 끝난 뒤에 눌러 주세요"; return; }
            lastType = typeIndex;
            running = StartCoroutine(RunGuarded(typeIndex));
        }

        IEnumerator RunGuarded(int typeIndex)
        {
            yield return Run(Types[typeIndex], mode);
            running = null;
        }

        IEnumerator PlayAll()
        {
            for (int i = 0; i < Types.Length; i++)
            {
                lastType = i;
                yield return Run(Types[i], mode);
                yield return WaitSceneEnd(mode == Mode.LoseBoarded);
                yield return new WaitForSeconds(pauseBetween);
            }
            status = "연속 재생 끝";
            running = null;
        }

        /// <summary>
        /// 둔 수의 연출이 시작됐다가 끝날 때까지 기다린다. 수를 둔 직후에는 GameFlow가 아직 연출을 시작하지 않았으므로 시작부터 기다린다.
        /// 잃기 장면은 "잃었습니다" 뒤 다시 고르기 화면이 뜰 때까지.
        /// </summary>
        IEnumerator WaitSceneEnd(bool lost)
        {
            yield return WaitUntil(() => CaptureCinematic.IsPlaying, 3f);
            yield return WaitUntil(() => !CaptureCinematic.IsPlaying && !boarding.IsTransitioning, 20f);
            if (lost) yield return WaitUntil(() => boarding.IsSelecting && !boarding.IsTransitioning, 10f);
            else yield return WaitUntil(() => !dev.Flow.IsBusy, 5f);
        }

        // ───────────────────────── 장면 만들기 ─────────────────────────

        IEnumerator Run(PieceType type, Mode m)
        {
            if (dev == null || !dev.IsReady || boarding == null) { status = "개발자 도구(DevBoardTools)나 PlayerBoarding이 없어요"; yield break; }

            // ④는 폰에 탈 수 없으므로 ③(자동 공격)으로 대신한다
            if (m == Mode.BoardedCaptures && type == PieceType.Pawn) m = Mode.CommandCaptures;

            bool opponent = m == Mode.OpponentCaptures || m == Mode.LoseBoarded;
            Scene s = Layout(type, opponent);
            dev.ManualAIMode = true;   // AI는 연출 장면이 끝나면 그대로 멈춰 있는다
            if (!dev.ApplyFen(s.Fen)) { status = "배치 실패: " + dev.LastError; yield break; }
            status = TypeNames[System.Array.IndexOf(Types, type)] + " · " + ModeNames[(int)m] + " 준비 중…";

            // 탈 기물 고르기
            int seatX = 0, seatY = 0;                               // 기본 자리: a1 룩
            if (m == Mode.LoseBoarded) { seatX = s.VictimX; seatY = s.VictimY; }
            if (m == Mode.BoardedCaptures) { seatX = s.FromX; seatY = s.FromY; }
            // 새 판이 열리고(GameFlow는 한 프레임 뒤 시작) 탈 기물 고르기가 다시 시작될 때까지
            yield return null;
            yield return null;
            bool boarded = false;
            for (float t = 0f; t < 3f && !boarded; t += Time.deltaTime)
            {
                if (dev.Flow.IsGameStarted && boarding.IsSelecting && !boarding.IsTransitioning) boarded = boarding.TryBoard(seatX, seatY);
                if (!boarded) yield return null;
            }
            if (!boarded) { status = "탑승 실패 (" + Board.SquareName(seatX, seatY) + ")"; yield break; }
            yield return WaitUntil(() => boarding.IsBoarded && !boarding.IsTransitioning, 5f);

            Move? move = null;
            if (opponent)
            {
                yield return WaitUntil(() => dev.ManualAI != null && dev.ManualAI.IsWaiting, 5f);
                yield return new WaitForSeconds(0.5f);
                move = FindMove(dev.ManualAI.PendingBoard != null ? dev.ManualAI.PendingBoard.GetLegalMovesFrom(s.FromX, s.FromY) : null, s);
                if (move == null) { status = "잡는 수를 찾지 못했어요"; yield break; }
                dev.ManualAI.Submit(move.Value);
            }
            else
            {
                yield return WaitUntil(() => dev.Flow.IsPlayerTurn, 5f);
                yield return new WaitForSeconds(0.3f);
                move = FindMove(dev.Flow.GetLegalMovesFrom(s.FromX, s.FromY), s);
                if (move == null || !dev.Flow.TrySubmitPlayerMove(move.Value)) { status = "잡는 수를 두지 못했어요"; yield break; }
            }
            status = TypeNames[System.Array.IndexOf(Types, type)] + " · " + ModeNames[(int)m] + " 재생 — "
                     + Board.SquareName(s.FromX, s.FromY) + "x" + Board.SquareName(s.VictimX, s.VictimY)
                     + (m == Mode.BoardedCaptures ? " (휘두르기, F4 = 성공)" : "");
        }

        static Move? FindMove(System.Collections.Generic.IReadOnlyList<Move> moves, Scene s)
        {
            if (moves == null) return null;
            foreach (Move mv in moves) if (mv.ToX == s.VictimX && mv.ToY == s.VictimY) return mv;
            return null;
        }

        static IEnumerator WaitUntil(System.Func<bool> cond, float timeout)
        {
            for (float t = 0f; t < timeout && !cond(); t += Time.deltaTime) yield return null;
        }

        struct Scene { public string Fen; public int FromX, FromY, VictimX, VictimY; }

        /// <summary>
        /// 백 기준 배치 (공격 기물 → 잡힐 기물). 상대(흑) 장면은 위아래를 뒤집는다. 이동 거리가 달라 이동 시간 차이도 볼 수 있다.
        /// 킹 d3→d4(1칸), 퀸·룩 d2→d6(4칸), 비숍 b2→e5(3칸), 나이트 c3→d5, 폰 d4→e5. 잡힐 기물은 나이트, 내 자리는 a1 룩.
        /// </summary>
        static Scene Layout(PieceType type, bool opponentAttacks)
        {
            int fx, fy, vx, vy;
            switch (type)
            {
                case PieceType.King: fx = 3; fy = 2; vx = 3; vy = 3; break;
                case PieceType.Queen: case PieceType.Rook: fx = 3; fy = 1; vx = 3; vy = 5; break;
                case PieceType.Bishop: fx = 1; fy = 1; vx = 4; vy = 4; break;
                case PieceType.Knight: fx = 2; fy = 2; vx = 3; vy = 4; break;
                default: fx = 3; fy = 3; vx = 4; vy = 4; break;
            }
            PieceColor attacker = opponentAttacks ? PieceColor.Black : PieceColor.White;
            PieceColor defender = opponentAttacks ? PieceColor.White : PieceColor.Black;
            if (opponentAttacks) { fy = 7 - fy; vy = 7 - vy; }

            var grid = new char[8, 8];
            Put(grid, 0, 0, PieceType.Rook, PieceColor.White);                       // 내가 기본으로 타는 a1 룩
            if (type != PieceType.King || attacker != PieceColor.White) Put(grid, 4, 0, PieceType.King, PieceColor.White);
            if (type != PieceType.King || attacker != PieceColor.Black) Put(grid, 4, 7, PieceType.King, PieceColor.Black);
            Put(grid, fx, fy, type, attacker);
            Put(grid, vx, vy, PieceType.Knight, defender);

            var sb = new System.Text.StringBuilder();
            for (int y = 7; y >= 0; y--)
            {
                int empty = 0;
                for (int x = 0; x < 8; x++)
                {
                    char c = grid[x, y];
                    if (c == '\0') { empty++; continue; }
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    sb.Append(c);
                }
                if (empty > 0) sb.Append(empty);
                if (y > 0) sb.Append('/');
            }
            sb.Append(opponentAttacks ? " b - - 0 1" : " w - - 0 1");
            return new Scene { Fen = sb.ToString(), FromX = fx, FromY = fy, VictimX = vx, VictimY = vy };
        }

        static void Put(char[,] grid, int x, int y, PieceType t, PieceColor c)
        {
            char ch;
            switch (t)
            {
                case PieceType.King: ch = 'k'; break;
                case PieceType.Queen: ch = 'q'; break;
                case PieceType.Rook: ch = 'r'; break;
                case PieceType.Bishop: ch = 'b'; break;
                case PieceType.Knight: ch = 'n'; break;
                default: ch = 'p'; break;
            }
            grid[x, y] = c == PieceColor.White ? char.ToUpperInvariant(ch) : ch;
        }

        // ───────────────────────── 화면 버튼 (에디터 Game 창) ─────────────────────────

        void OnGUI()
        {
            if (!showPanel) return;
            // 하늘·바닥이 밝아도 읽히게 어두운 바탕에 흰 글씨
            var area = new Rect(10, 10, 330, 170);
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = old;
            var label = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
            label.normal.textColor = Color.white;
            var small = new GUIStyle(label) { fontSize = 10 };
            small.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
            GUILayout.BeginArea(new Rect(area.x + 6, area.y + 4, area.width - 12, area.height - 8));
            GUILayout.Label("<b>잡기 연출 테스트</b>", label);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < 4; i++)
            {
                var style = new GUIStyle(GUI.skin.button) { fontStyle = (int)mode == i ? FontStyle.Bold : FontStyle.Normal, fontSize = 11 };
                if (GUILayout.Toggle((int)mode == i, ModeNames[i].Substring(2), style)) mode = (Mode)i;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Types.Length; i++)
                if (GUILayout.Button((i + 1) + " " + TypeNames[i])) Play(i);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("8 다시")) Play(lastType);
            if (GUILayout.Button("P 여섯 기물 연속") && !Busy) running = StartCoroutine(PlayAll());
            GUILayout.EndHorizontal();
            GUILayout.Label(status, label);
            GUILayout.Label("7 = 방식 바꾸기 · ④는 휘두르거나 F4 · 폰은 ④ 대신 ③(자동 공격)", small);
            GUILayout.EndArea();
        }
    }
}
