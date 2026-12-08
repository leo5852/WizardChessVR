using System.Collections.Generic;
using UnityEngine;
using WizardChess.Command;
using WizardChess.Core;

namespace WizardChess.Audio
{
    /// <summary>
    /// 하늘에서 울리는 음성.
    /// - 플레이어가 영창으로 둔 수: 그 수의 대사를 따라 읽는다 ("Knight takes F3.", 승진이면 이어서 "Queen!")
    /// - 어느 쪽이든 장군을 부르면: "Check." / "Checkmate." (효과음 CH-03 / CH-07도 같이)
    /// 패널 버튼으로 확정한 수와 AI의 수는 대사를 읽지 않는다. 장군만 알린다.
    /// </summary>
    /// <remarks>
    /// 음성 파일은 Resources/WizardChess/SkyVoice/ 아래 이름으로 찾는다:
    /// move_{piece}_{to|takes}_{square}, castle, tail_promote_{piece}, tail_check, tail_checkmate.
    /// 줄을 세워 하나씩 읽고, 읽는 동안 BGM을 작게 한다. 플레이어가 영창을 시작하면 마이크에 들어가지 않게 바로 멈춘다.
    /// </remarks>
    [RequireComponent(typeof(AudioSource))]
    public class SkyVoice : MonoBehaviour
    {
        const string ClipFolder = "WizardChess/SkyVoice/";
        const string DuckReason = "SkyVoice";

        [SerializeField] GameFlow flow;
        [SerializeField] VoiceCommand voice;
        [Tooltip("대사 사이 쉬는 시간 (초)")]
        [SerializeField] float gapSeconds = 0.1f;

        AudioSource source;
        readonly Queue<string> lines = new Queue<string>();
        float nextAt;
        bool wasListening;

        void Awake()
        {
            if (flow == null) flow = FindFirstObjectByType<GameFlow>();
            if (voice == null) voice = FindFirstObjectByType<VoiceCommand>();
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;   // 2D: 어디를 보든 위에서 내려오듯 같은 크기로
        }

        void OnEnable()
        {
            if (flow != null)
            {
                flow.OnGameStarted += Clear;
                flow.OnMoveDecided += OnMoveDecided;
                flow.OnBoardChanged += OnBoardChanged;
            }
            if (voice != null) voice.StateChanged += OnVoiceStateChanged;
        }

        void OnDisable()
        {
            if (flow != null)
            {
                flow.OnGameStarted -= Clear;
                flow.OnMoveDecided -= OnMoveDecided;
                flow.OnBoardChanged -= OnBoardChanged;
            }
            if (voice != null) voice.StateChanged -= OnVoiceStateChanged;
            Clear();
        }

        // 보드는 아직 수를 두기 전이다. 영창으로 확정하는 중이면 그 수를 따라 읽는다
        void OnMoveDecided(Move move)
        {
            if (voice == null || !voice.IsConfirmingBySpeech) return;
            Board board = flow.GetBoardSnapshot();
            Say(MoveLine(board, move));
            if (move.Promotion != PieceType.None) Say("tail_promote_" + PieceName(move.Promotion));
        }

        // 수가 보드에 반영됐다. 이제 둘 차례인 쪽의 킹이 공격받고 있으면 장군
        void OnBoardChanged()
        {
            if (!flow.IsInCheck(flow.SideToMove)) return;
            bool mate = flow.GetLegalMoves().Count == 0;
            Sound.Play(mate ? SoundIds.Checkmate : SoundIds.Check);
            Say(mate ? "tail_checkmate" : "tail_check");
        }

        void OnVoiceStateChanged()
        {
            bool listening = voice.IsListening;
            if (listening && !wasListening) Clear();   // 하늘 음성이 마이크에 들어가지 않게
            wasListening = listening;
        }

        /// <summary>음성 파일 이름 (예: "move_knight_takes_f3", "castle")</summary>
        public static string MoveLine(Board board, Move move)
        {
            if (move.IsCastle) return "castle";
            PieceType type = board[move.FromX, move.FromY].Type;
            bool capture = move.IsEnPassant || !board[move.ToX, move.ToY].IsEmpty;
            return "move_" + PieceName(type) + (capture ? "_takes_" : "_to_") + Board.SquareName(move.ToX, move.ToY);
        }

        static string PieceName(PieceType type) => VoiceLines.PieceWord(type).ToLowerInvariant();

        /// <summary>줄 끝에 대사 하나를 세운다</summary>
        public void Say(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lines.Enqueue(line);
        }

        public void Clear()
        {
            lines.Clear();
            if (source != null) source.Stop();
            Sound.Duck(DuckReason, false);
        }

        void Update()
        {
            if (source.isPlaying) return;
            if (lines.Count == 0) { Sound.Duck(DuckReason, false); return; }
            if (Time.unscaledTime < nextAt) return;

            string line = lines.Dequeue();
            AudioClip clip = Resources.Load<AudioClip>(ClipFolder + line);
            if (clip == null) { Debug.LogWarning("[WizardChess] 하늘 음성 파일이 없습니다: " + line); return; }
            Debug.Log("[WizardChess] 하늘 음성: " + line);
            Sound.Duck(DuckReason, true);
            source.clip = clip;
            source.volume = SoundPlayer.Instance != null ? SoundPlayer.Instance.VoiceVolume : 1f;
            source.Play();
            nextAt = Time.unscaledTime + clip.length + gapSeconds;
        }
    }
}
