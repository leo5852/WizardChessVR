using UnityEngine;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.Audio
{
    /// <summary>
    /// 판 위 기물이 움직일 때의 소리 (기획 #9, 사운드 시트). 소리 재생은 <see cref="Sound"/>를 쓴다.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>CH-01 이동(미끄러지기): 수가 정해져 기물이 움직이기 시작할 때. 나이트·잡는 수는 제외</item>
    /// <item>CH-02 착지: 나이트, 캐슬링 룩이 도착했을 때 (보드에 반영될 때)</item>
    /// <item>CH-04 캐슬링: 캐슬링을 둘 때 (킹 도착 칸)</item>
    /// <item>CH-05 프로모션: 폰이 바뀔 때</item>
    /// <item>AI-01 생각: AI 차례 동안 AI 킹 위에서 반복 (마법진은 AI 턴 연출 #8)</item>
    /// </list>
    /// <para>체크가 되는 수는 이동·착지·캐슬링 소리 대신 SkyVoice의 체크 소리만 난다(기획 #9 "이동·잡기 대신").
    /// 잡는 수는 캡처 연출(휘두르기·깨짐) 소리가 대신한다.</para>
    /// <para>GameSounds처럼 씬에 GameFlow가 있으면 스스로 만들어진다.</para>
    /// </remarks>
    public class BoardSounds : MonoBehaviour
    {
        [SerializeField] GameFlow flow;
        [SerializeField] BoardView boardView;
        [Tooltip("AI 생각 소리가 커지고 작아지는 시간 (초)")]
        [SerializeField] float thinkFade = 0.3f;

        BoardGeometry geometry;
        bool landPending;
        Vector3 landAt;
        AudioSource think;
        float thinkVolume, thinkTarget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateIfMissing()
        {
            if (FindFirstObjectByType<BoardSounds>() != null) return;
            if (FindFirstObjectByType<GameFlow>() == null) return;
            new GameObject("BoardSounds").AddComponent<BoardSounds>();
        }

        void Awake()
        {
            if (flow == null) flow = FindFirstObjectByType<GameFlow>();
            if (boardView == null) boardView = FindFirstObjectByType<BoardView>();

            think = gameObject.AddComponent<AudioSource>();
            think.playOnAwake = false;
            think.loop = true;
            think.spatialBlend = 1f;
            think.rolloffMode = AudioRolloffMode.Logarithmic;
            think.minDistance = 1f;
            think.maxDistance = 30f;
            think.volume = 0f;
        }

        void OnEnable()
        {
            if (flow == null) return;
            flow.OnGameStarted += StopThinking;
            flow.OnTurnStart += HandleTurnStart;
            flow.OnMoveDecided += HandleMoveDecided;
            flow.OnPromotion += HandlePromotion;
            flow.OnBoardChanged += HandleBoardChanged;
            flow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            StopThinking();
            if (flow == null) return;
            flow.OnGameStarted -= StopThinking;
            flow.OnTurnStart -= HandleTurnStart;
            flow.OnMoveDecided -= HandleMoveDecided;
            flow.OnPromotion -= HandlePromotion;
            flow.OnBoardChanged -= HandleBoardChanged;
            flow.OnGameOver -= HandleGameOver;
        }

        // ───────────────────────── 기물 이동 ─────────────────────────

        // 보드는 아직 수를 두기 전이다
        void HandleMoveDecided(Move move)
        {
            StopThinking();
            landPending = false;

            Board before = flow.GetBoardSnapshot();
            Piece mover = before[move.FromX, move.FromY];
            bool capture = move.IsEnPassant || !before[move.ToX, move.ToY].IsEmpty;
            Board after = before.Clone();
            after.MakeMove(move);
            if (after.IsInCheck(after.SideToMove)) return;   // 체크 소리가 대신한다 (SkyVoice)

            if (move.IsCastle)
            {
                Sound.PlayAt(SoundIds.Castle, Square(move.ToX, move.ToY));
                int rookX = move.ToX > move.FromX ? move.ToX - 1 : move.ToX + 1;
                landPending = true;
                landAt = Square(rookX, move.ToY);
            }
            else if (capture)
            {
                // 캡처 연출의 휘두르기·깨짐 소리가 대신한다
            }
            else if (mover.Type == PieceType.Knight)
            {
                landPending = true;
                landAt = Square(move.ToX, move.ToY);
            }
            else
            {
                Sound.PlayAt(SoundIds.Move, Vector3.Lerp(Square(move.FromX, move.FromY), Square(move.ToX, move.ToY), 0.5f));
            }
        }

        void HandlePromotion(Move move) => Sound.PlayAt(SoundIds.Promotion, Square(move.ToX, move.ToY));

        // 연출이 끝나고 기물이 칸에 놓였다
        void HandleBoardChanged()
        {
            if (!landPending) return;
            landPending = false;
            Sound.PlayAt(SoundIds.Land, landAt);
        }

        // ───────────────────────── AI 생각 ─────────────────────────

        void HandleTurnStart(PieceColor side)
        {
            if (side == flow.PlayerColor || flow.IsGameOver) { StopThinking(); return; }
            var lib = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
            SoundLibrary.Entry e = lib != null ? lib.Find(SoundIds.AiThinking) : null;
            if (e == null || e.clip == null) return;

            Vector3? king = KingSquare(side);
            think.transform.position = (king ?? transform.position) + Vector3.up * 0.3f;
            think.spatialBlend = e.spatial ? 1f : 0f;
            if (think.clip != e.clip || !think.isPlaying)
            {
                think.clip = e.clip;
                think.volume = thinkVolume = 0f;
                think.Play();
            }
            thinkTarget = e.volume;
        }

        void HandleGameOver(GameResult _) => StopThinking();

        void StopThinking() => thinkTarget = 0f;

        void Update()
        {
            if (!think.isPlaying) return;
            thinkVolume = Mathf.MoveTowards(thinkVolume, thinkTarget, Time.unscaledDeltaTime / Mathf.Max(0.01f, thinkFade));
            think.volume = thinkVolume;
            if (thinkTarget <= 0f && thinkVolume <= 0f) think.Stop();
        }

        Vector3? KingSquare(PieceColor side)
        {
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = flow.GetPiece(x, y);
                    if (p.Type == PieceType.King && p.Color == side) return Square(x, y);
                }
            return null;
        }

        Vector3 Square(int x, int y)
        {
            if (geometry == null || !geometry.IsValid) geometry = boardView != null ? new BoardGeometry(boardView) : null;
            return geometry != null && geometry.IsValid ? geometry.SquareTopWorld(x, y) : transform.position;
        }
    }
}
