using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WizardChess.Core;
using Debug = UnityEngine.Debug;

namespace WizardChess.AI
{
    /// <summary>
    /// Stockfish 엔진과 UCI 프로토콜로 통신하는 AI.
    /// 지원 플랫폼:
    ///  - Quest 단독 실행(Android): Assets/Plugins/Android/libs/arm64-v8a/libstockfish.so를
    ///    네이티브 라이브러리로 패키징하고, 설치 시 풀린 파일을 nativeLibraryDir에서 실행한다.
    ///  - Windows 에디터: Engines/Windows/stockfish.exe
    ///  - macOS 에디터: Engines/macOS/stockfish-macos-universal (Intel·Apple Silicon 공용)
    ///  에디터용 엔진은 Assets 밖에 두어 APK에 포함되지 않게 한다.
    /// 그 외 환경은 null을 반환하고, GameFlow가 RandomAI로 대체한다.
    /// </summary>
    public class StockfishAI : ChessAIBase
    {
#pragma warning disable 0414   // 플랫폼마다 둘 중 하나만 읽으므로 나머지는 미사용 경고가 뜬다
        [Tooltip("Windows 에디터용 실행 파일 경로 (프로젝트 루트 기준)")]
        [SerializeField] string windowsEnginePath = "Engines/Windows/stockfish.exe";
        [Tooltip("macOS 에디터용 실행 파일 경로 (프로젝트 루트 기준)")]
        [SerializeField] string macEnginePath = "Engines/macOS/stockfish-macos-universal";
#pragma warning restore 0414

        [Tooltip("탐색 깊이. 낮을수록 약하고 빠르다. (난이도 조절 1)")]
        [Range(1, 30)] [SerializeField] int searchDepth = 8;

        [Tooltip("Stockfish Skill Level. 0이 가장 약하고 20이 최강. (난이도 조절 2)")]
        [Range(0, 20)] [SerializeField] int skillLevel = 5;

        [Tooltip("이 확률(0~1)로 Stockfish 대신 일부러 약한 수를 둔다. 대국 설정의 난이도가 Configure로 바꾼다 (난이도 조절 3)")]
        [Range(0f, 1f)] [SerializeField] float weakMoveChance = 0f;
        [Tooltip("약한 수를 둘 때 바로 잡을 수 있는 기물은 잡는다. 끄면 완전히 아무 수")]
        [SerializeField] bool greedyWeakMove = true;
        [Tooltip("0보다 크면 UCI_Elo로 레이팅을 지정한다 (Stockfish는 1320 이상만 된다)")]
        [SerializeField] int limitElo = 0;
        [Tooltip("0보다 크면 깊이 대신 이 시간(ms)만큼 생각한다")]
        [SerializeField] int moveTimeMs = 0;

        // 패키지 매니저가 압축을 풀도록 파일 이름은 "lib"로 시작하고 ".so"로 끝나야 한다.
        const string AndroidEngineFileName = "libstockfish.so";

        static readonly System.Random Rng = new System.Random();

        /// <summary>난이도에 맞춰 세기를 바꾼다. 다음에 고르는 수부터 적용된다.</summary>
        public void Configure(AiStrength s)
        {
            weakMoveChance = Mathf.Clamp01(s.weakMoveChance);
            greedyWeakMove = s.greedyWeakMove;
            skillLevel = Mathf.Clamp(s.skillLevel, 0, 20);
            searchDepth = Mathf.Clamp(s.depth, 1, 30);
            limitElo = s.elo > 0 ? Mathf.Max(1320, s.elo) : 0;
            moveTimeMs = Mathf.Max(0, s.moveTimeMs);
        }

        /// <summary>
        /// 일부러 둔 약한 수. greedy면 바로 잡을 수 있는 기물 중 가장 값진 것을 잡고(지켜지는지는 보지 않음), 잡을 게 없으면 아무 수.
        /// </summary>
        static Move? WeakMove(Board board, bool greedy)
        {
            var moves = board.GetLegalMoves();
            if (moves.Count == 0) return null;
            if (greedy)
            {
                int best = 0;
                var picks = new System.Collections.Generic.List<Move>();
                foreach (var m in moves)
                {
                    int v = m.IsEnPassant ? 1 : PieceValue(board[m.ToX, m.ToY].Type, board[m.ToX, m.ToY].IsEmpty);
                    if (v <= 0 || v < best) continue;
                    if (v > best) { best = v; picks.Clear(); }
                    picks.Add(m);
                }
                if (picks.Count > 0) return picks[Rng.Next(picks.Count)];
            }
            return moves[Rng.Next(moves.Count)];
        }

        static int PieceValue(PieceType t, bool empty)
        {
            if (empty) return 0;
            switch (t)
            {
                case PieceType.Pawn: return 1;
                case PieceType.Knight:
                case PieceType.Bishop: return 3;
                case PieceType.Rook: return 5;
                case PieceType.Queen: return 9;
                default: return 0;   // 킹은 잡히지 않는다
            }
        }

        Process process;
        // 엔진과 주고받는 한 번의 탐색(명령 → bestmove 읽기)을 한 스레드만 하게 한다.
        readonly object sync = new object();
        // 엔진 입력은 탐색 스레드와 CancelSearch(메인 스레드)가 같이 쓰므로 쓰기만 따로 잠근다.
        // 탐색 스레드의 세대 검사~go 전송과 CancelSearch의 세대 증가~stop 전송도 이 잠금으로 서로 막는다.
        readonly object writeSync = new object();
        // CancelSearch마다 1씩 오른다. 요청을 만든 뒤 값이 바뀌었으면 그 요청은 버려진 것이다.
        int generation;

        public override Task<Move?> ChooseMoveAsync(Board board)
        {
            // 난이도: 일정 비율로 일부러 약한 수 (같은 수에 늘 같은 답을 하지 않게 하는 효과도 있다, 기획 #7)
            if (weakMoveChance > 0f && Rng.NextDouble() < weakMoveChance)
                return Task.FromResult(WeakMove(board, greedyWeakMove));

            // Unity / Java API는 메인 스레드에서 읽고, 엔진 입출력은 백그라운드 스레드에서 돌려 게임이 멈추지 않게 한다
            string fullPath;
            if (!TryGetEnginePath(out fullPath))
            {
                Debug.LogWarning("StockfishAI는 이 플랫폼에서 지원되지 않습니다. 랜덤 AI로 대신 둡니다.");
                return Task.FromResult<Move?>(null);
            }

            string fen = board.ToFen();
            int depth = searchDepth, skill = skillLevel, elo = limitElo, moveTime = moveTimeMs;
            int requestGeneration = Volatile.Read(ref generation);

            return Task.Run(() =>
            {
                try
                {
                    string bestLine;
                    lock (sync)
                    {
                        EnsureStarted(fullPath);
                        // 세대 검사부터 go 전송까지를 CancelSearch와 같은 잠금으로 묶는다.
                        // 그래야 취소는 "go 전"(여기서 걸러짐) 아니면 "go 후"(stop이 탐색을 멈춤) 둘 중 하나가 된다.
                        // 검사와 go 사이에 취소가 끼면, 쉬고 있는 엔진이 stop을 무시하고 버려진 탐색을 끝까지 한다.
                        lock (writeSync)
                        {
                            // 기다리는 동안 새 판이 시작됐거나 기권했으면 탐색하지 않는다
                            if (requestGeneration != Volatile.Read(ref generation)) return (Move?)null;
                            Send("setoption name UCI_LimitStrength value " + (elo > 0 ? "true" : "false"));
                            if (elo > 0) Send("setoption name UCI_Elo value " + elo);
                            Send("setoption name Skill Level value " + skill);
                            Send("position fen " + fen);
                            Send(moveTime > 0 ? "go movetime " + moveTime : "go depth " + depth);
                        }
                        // 응답 읽기는 writeSync 밖에서 해야 CancelSearch가 stop을 보낼 수 있다
                        bestLine = ReadUntil("bestmove");   // 예: "bestmove e2e4 ponder e7e5"
                    }
                    // stop으로 끝난 탐색의 수는 쓰지 않는다
                    if (requestGeneration != Volatile.Read(ref generation)) return (Move?)null;

                    string[] parts = bestLine.Split(' ');
                    if (parts.Length < 2 || parts[1] == "(none)") return (Move?)null;

                    Move move;
                    if (board.TryParseUci(parts[1], out move)) return move;
                    Debug.LogWarning("Stockfish가 알 수 없는 수를 반환: " + parts[1]);
                    return (Move?)null;
                }
                catch (Exception e)
                {
                    Debug.LogError("Stockfish 오류: " + e.Message);
                    return (Move?)null;
                }
            });
        }

        /// <summary>
        /// 진행 중인 탐색을 멈추고(UCI stop), 잠금을 기다리는 요청은 탐색하지 않고 끝나게 한다.
        /// </summary>
        /// <remarks>stop을 받은 엔진은 바로 bestmove를 내므로, 탐색 중이던 스레드가 그 줄을 읽고 잠금을 푼다.
        /// 엔진이 쉬고 있으면 stop은 무시된다.</remarks>
        public override void CancelSearch()
        {
            // 탐색 스레드의 "세대 검사 → go 전송"과 겹치지 않도록 writeSync 안에서 세대를 올리고 stop을 보낸다
            lock (writeSync)
            {
                Interlocked.Increment(ref generation);
                try
                {
                    if (process != null && !process.HasExited) Send("stop");
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Stockfish stop 전송 실패: " + e.Message);
                }
            }
        }

        string cachedEnginePath;

        /// <summary>현재 플랫폼에 맞는 엔진 실행 파일 경로를 구한다. 메인 스레드에서 호출해야 한다.</summary>
        bool TryGetEnginePath(out string path)
        {
            if (cachedEnginePath == null) cachedEnginePath = ResolveEnginePath();
            path = cachedEnginePath;
            return path != null;
        }

        /// <summary>현재 플랫폼에 엔진 파일이 없으면 null을 반환한다.</summary>
        string ResolveEnginePath()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var appInfo = activity.Call<AndroidJavaObject>("getApplicationInfo"))
                {
                    return Path.Combine(appInfo.Get<string>("nativeLibraryDir"), AndroidEngineFileName);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("Stockfish 경로 조회 실패: " + e.Message);
                return null;
            }
#elif UNITY_EDITOR_WIN
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", windowsEnginePath));
#elif UNITY_EDITOR_OSX
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", macEnginePath));
#else
            return null;
#endif
        }

        void EnsureStarted(string path)
        {
            if (process != null && !process.HasExited) return;
            if (!File.Exists(path)) throw new FileNotFoundException("Stockfish 실행 파일을 찾을 수 없습니다: " + path
                + " (Android: useLegacyPackaging이 꺼져 있으면 네이티브 라이브러리가 추출되지 않음."
                + " 에디터: Git LFS로 받았는지 확인. 파일이 1KB 남짓이면 LFS 포인터만 받은 것)");

            process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                }
            };
            process.Start();

            Send("uci");
            ReadUntil("uciok");
            Send("ucinewgame");
            Send("isready");
            ReadUntil("readyok");
            Debug.Log("Stockfish 시작됨");
        }

        void Send(string command)
        {
            lock (writeSync)
            {
                process.StandardInput.WriteLine(command);
                process.StandardInput.Flush();
            }
        }

        string ReadUntil(string prefix)
        {
            while (true)
            {
                string line = process.StandardOutput.ReadLine();
                if (line == null) throw new IOException("Stockfish 프로세스가 응답 없이 종료되었습니다.");
                if (line.StartsWith(prefix)) return line;
            }
        }

        void OnDestroy()
        {
            try
            {
                if (process != null && !process.HasExited)
                {
                    Send("quit");
                    if (!process.WaitForExit(500)) process.Kill();
                }
            }
            catch (Exception) { /* 종료 중 오류는 무시 */ }
        }
    }
}
