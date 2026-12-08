using System.Collections;
using UnityEngine;
using WizardChess.Core;
using WizardChess.Player;

namespace WizardChess.Audio
{
    /// <summary>
    /// 게임 흐름에 맞춰 체스 기본 소리와 BGM을 낸다 (기획 #9 "사운드 지도").
    /// </summary>
    /// <remarks>
    /// <para>GameFlow 이벤트만 듣기 때문에 씬에 이것만 있으면 된다. 씬에 없으면 씬을 열 때 GameFlow가 있으면 스스로 생긴다
    /// (<see cref="AutoCreate"/>). 그래서 ChessScene을 고치지 않아도 소리가 난다.</para>
    /// <list type="bullet">
    /// <item>대국 시작(OnGameStarted): 대국 BGM. 첫 차례가 시작될 때 CH-06.</item>
    /// <item>수가 보드에 반영(OnBoardChanged): 체크면 CH-03, 아니면 캐슬링 CH-04 / 프로모션 CH-05 / 잡기 CH-02 / 이동 CH-01.
    ///   잡기는 캡처 연출이 있으면 연출이 부서지는 순간에 낸다(잡기와 깨짐이 함께 들리게).</item>
    /// <item>AI 차례: 생각하는 동안 AI 킹 위에서 AI-01 반복 (마법진은 AI 턴 연출 #8에서).</item>
    /// <item>대국 끝(OnGameOver): 대국 BGM을 멈추고 CH-07/08/09 → 끝나면 대기 BGM.</item>
    /// </list>
    /// <para>블링크·휘두르기·깨짐·활·걷기·불가는 그 일을 하는 플레이어 스크립트가 직접 낸다.
    /// 영창(VO-01·02)과 버튼(UI-01)은 지휘 패널·음성 쪽에서 <see cref="GameSound"/>를 부르면 된다.</para>
    /// </remarks>
    public class SoundDirector : MonoBehaviour
    {
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;
        [Tooltip("대국이 끝난 소리 뒤 대기 BGM이 시작될 때까지 (초)")]
        [SerializeField] float lobbyAfterEnd = 0.6f;

        BoardGeometry geometry;
        bool startSoundPending;
        bool moveDecided;
        Move lastMove;
        bool lastWasCapture;
        int thinkLoop;
        Coroutine lobbyRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (FindAnyObjectByType<SoundDirector>() != null) return;
            var flow = FindAnyObjectByType<GameFlow>();
            if (flow == null) return;
            var go = new GameObject("WizardChessSoundDirector");
            go.AddComponent<SoundDirector>();
        }

        void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            SoundSystem.Ensure();
        }

        void OnEnable()
        {
            if (gameFlow == null) return;
            gameFlow.OnGameStarted += HandleGameStarted;
            gameFlow.OnTurnStart += HandleTurnStart;
            gameFlow.OnMoveDecided += HandleMoveDecided;
            gameFlow.OnBoardChanged += HandleBoardChanged;
            gameFlow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            StopThinking();
            if (gameFlow == null) return;
            gameFlow.OnGameStarted -= HandleGameStarted;
            gameFlow.OnTurnStart -= HandleTurnStart;
            gameFlow.OnMoveDecided -= HandleMoveDecided;
            gameFlow.OnBoardChanged -= HandleBoardChanged;
            gameFlow.OnGameOver -= HandleGameOver;
        }

        void Start()
        {
            // 판이 바로 시작되지 않는 씬(타이틀·설정)은 대기 BGM
            if (gameFlow != null && !gameFlow.IsGameStarted) GameSound.PlayBgm(BgmId.Lobby);
        }

        // ───────────────────────── 이벤트 ─────────────────────────

        void HandleGameStarted()
        {
            if (lobbyRoutine != null) { StopCoroutine(lobbyRoutine); lobbyRoutine = null; }
            StopThinking();
            moveDecided = false;
            startSoundPending = true;
            GameSound.PlayBgm(BgmId.Game);
        }

        void HandleTurnStart(PieceColor side)
        {
            if (startSoundPending)
            {
                startSoundPending = false;
                GameSound.Play(SoundId.GameStart);
            }
            if (side != gameFlow.PlayerColor && !gameFlow.IsGameOver) StartThinking(side);
        }

        void HandleMoveDecided(Move move)
        {
            StopThinking();
            lastMove = move;
            lastWasCapture = !gameFlow.GetPiece(move.ToX, move.ToY).IsEmpty || move.IsEnPassant;
            moveDecided = true;
        }

        void HandleBoardChanged()
        {
            // 개발자 도구 등이 판을 통째로 바꾼 경우는 수가 아니다
            if (!moveDecided) return;
            moveDecided = false;
            StartCoroutine(MoveSoundAfterResult(lastMove, lastWasCapture));
        }

        /// <summary>
        /// 대국이 끝나는 수면 끝 소리만 내도록, 승패 판정(같은 프레임, 이 이벤트 바로 뒤)을 보고 나서 소리를 고른다.
        /// </summary>
        IEnumerator MoveSoundAfterResult(Move move, bool capture)
        {
            yield return null;
            if (gameFlow.IsGameOver) yield break;

            Vector3 at = SquarePosition(move.ToX, move.ToY);
            if (gameFlow.IsInCheck(gameFlow.SideToMove)) GameSound.Play(SoundId.Check);          // 이동·잡기 대신
            else if (move.IsCastle) GameSound.PlayAt(SoundId.Castle, at);
            else if (move.Promotion != PieceType.None) GameSound.PlayAt(SoundId.Promote, at);
            else if (capture) { if (!GameSound.CaptureHandledByCinematic) GameSound.PlayAt(SoundId.Capture, at); }
            else GameSound.PlayAt(SoundId.Move, at);
        }

        void HandleGameOver(GameResult result)
        {
            StopThinking();
            GameSound.PlayBgm(BgmId.None);
            SoundId end;
            switch (gameFlow.EndReason)
            {
                case GameEndReason.Checkmate: end = SoundId.Checkmate; break;
                case GameEndReason.Resignation: end = SoundId.Resign; break;
                default: end = SoundId.Draw; break;
            }
            GameSound.Play(end);
            if (lobbyRoutine != null) StopCoroutine(lobbyRoutine);
            lobbyRoutine = StartCoroutine(LobbyAfter(end));
        }

        IEnumerator LobbyAfter(SoundId endSound)
        {
            float wait = ProceduralSounds.Get(endSound).length + lobbyAfterEnd;
            yield return new WaitForSecondsRealtime(wait);
            lobbyRoutine = null;
            if (gameFlow.IsGameOver) GameSound.PlayBgm(BgmId.Lobby);
        }

        // ───────────────────────── AI 생각 ─────────────────────────

        void StartThinking(PieceColor side)
        {
            StopThinking();
            Vector3? king = KingPosition(side);
            thinkLoop = GameSound.StartLoop(SoundId.AiThink, king.HasValue ? king.Value + Vector3.up * 0.3f : (Vector3?)null);
        }

        void StopThinking()
        {
            if (thinkLoop != 0) GameSound.StopLoop(thinkLoop);
            thinkLoop = 0;
        }

        Vector3? KingPosition(PieceColor side)
        {
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = gameFlow.GetPiece(x, y);
                    if (p.Type == PieceType.King && p.Color == side) return SquarePosition(x, y);
                }
            return null;
        }

        Vector3 SquarePosition(int x, int y)
        {
            if (geometry == null || !geometry.IsValid) geometry = boardView != null ? new BoardGeometry(boardView) : null;
            return geometry != null && geometry.IsValid ? geometry.SquareTopWorld(x, y) : transform.position;
        }
    }
}
