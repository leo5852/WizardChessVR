using UnityEngine;
using WizardChess.Command;
using WizardChess.Core;

namespace WizardChess.Audio
{
    /// <summary>
    /// 게임 흐름·영창·지휘 패널 이벤트를 소리로 바꾼다.
    /// - BGM: 대국 전·끝난 뒤 LB, 대국 중 GM. 영창을 듣는 동안 BGM을 작게
    /// - 대국 시작 CH-06, 기권 CH-08, 무승부 CH-09 (체크·체크메이트는 SkyVoice가 음성과 같이 낸다)
    /// - 영창: 듣기 시작 VO-01, 성공 VO-02, 실패 CH-10. 패널에서 못 가는 칸 CH-10
    /// </summary>
    /// <remarks>
    /// 씬에 따로 두지 않아도 된다. 씬이 열린 뒤 GameFlow가 있으면 "Audio" 오브젝트에 SkyVoice와 함께 스스로 만들어진다.
    /// 연출 효과음(이동·전투·탑승)은 연출 코드에서 Sound.PlayAt(SoundIds.…, 위치)로 직접 부른다.
    /// </remarks>
    public class GameSounds : MonoBehaviour
    {
        const string ListenDuck = "Listening";

        [SerializeField] GameFlow flow;
        [SerializeField] VoiceCommand voice;
        [SerializeField] CommandMode mode;

        bool wasListening;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateIfMissing()
        {
            if (FindFirstObjectByType<GameSounds>() != null) return;
            if (FindFirstObjectByType<GameFlow>() == null) return;
            var go = new GameObject("Audio");
            go.AddComponent<GameSounds>();
            if (FindFirstObjectByType<SkyVoice>() == null) go.AddComponent<SkyVoice>();
        }

        void Awake()
        {
            if (flow == null) flow = FindFirstObjectByType<GameFlow>();
            if (voice == null) voice = FindFirstObjectByType<VoiceCommand>();
            if (mode == null) mode = FindFirstObjectByType<CommandMode>();
        }

        void OnEnable()
        {
            if (flow != null)
            {
                flow.OnGameStarted += OnGameStarted;
                flow.OnGameOver += OnGameOver;
            }
            if (voice != null)
            {
                voice.StateChanged += OnVoiceStateChanged;
                voice.Heard += OnHeard;
            }
            if (mode != null) { mode.Denied += OnDenied; mode.Confirmed += OnConfirmed; }
        }

        void OnDisable()
        {
            if (flow != null)
            {
                flow.OnGameStarted -= OnGameStarted;
                flow.OnGameOver -= OnGameOver;
            }
            if (voice != null)
            {
                voice.StateChanged -= OnVoiceStateChanged;
                voice.Heard -= OnHeard;
            }
            if (mode != null) { mode.Denied -= OnDenied; mode.Confirmed -= OnConfirmed; }
            Sound.Duck(ListenDuck, false);
        }

        void Start()
        {
            // 판이 아직 시작되지 않았으면 대기 공간 BGM (startGameOnPlay면 이미 OnGameStarted가 지나갔을 수 있다)
            if (flow == null) return;
            Sound.PlayBgm(flow.IsGameStarted && !flow.IsGameOver ? SoundIds.BgmGame : SoundIds.BgmLobby);
        }

        void OnGameStarted()
        {
            Sound.Play(SoundIds.GameStart);
            Sound.PlayBgm(SoundIds.BgmGame);
        }

        void OnGameOver(GameResult result)
        {
            switch (flow.EndReason)
            {
                case GameEndReason.Checkmate: break;   // SkyVoice가 CH-07과 "Checkmate."를 낸다
                case GameEndReason.Resignation: Sound.Play(SoundIds.Resign); break;
                default: Sound.Play(SoundIds.Draw); break;   // 스테일메이트, 기물 부족, 3회 반복, 50수
            }
            Sound.PlayBgm(SoundIds.BgmLobby);
        }

        void OnVoiceStateChanged()
        {
            bool listening = voice.IsListening;
            if (listening && !wasListening) Sound.Play(SoundIds.ListenStart);
            Sound.Duck(ListenDuck, listening);
            wasListening = listening;
        }

        void OnHeard(string phrase, VoiceResult result)
        {
            switch (result)
            {
                // 성공 소리는 OnConfirmed에서 낸다 (영창 없이 진행해도 같은 소리, 기획 #6)
                case VoiceResult.NotUnderstood:
                case VoiceResult.NeedPromotion:
                case VoiceResult.NotNow: Sound.Play(SoundIds.Denied); break;
            }
        }

        void OnDenied() => Sound.Play(SoundIds.Denied);
        void OnConfirmed(Core.Move move) => Sound.Play(SoundIds.ChantSuccess);
    }
}
