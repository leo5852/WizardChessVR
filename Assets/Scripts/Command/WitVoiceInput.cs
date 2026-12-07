using System;
using System.Collections.Concurrent;
using Meta.WitAi.Configuration;
using Meta.WitAi.Data.Configuration;
using Oculus.Voice;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WizardChess.Command
{
    /// <summary>
    /// Meta Voice SDK(Wit.ai)로 말을 받아써서 VoiceCommand에 넘긴다.
    /// 왼손 Y(에디터 F8)를 누르는 동안 듣고, 떼면 그때까지 들은 말을 보낸다.
    /// </summary>
    /// <remarks>
    /// <para>Wit 설정(WitConfiguration)은 토큰이 들어 있어 공개 저장소에 올리지 않는다.
    /// Unity 메뉴 Meta → Voice SDK → Get Started로 만들어 Assets/Resources/Private/WitConfiguration.asset에 두면
    /// 인스펙터 칸이 비어 있어도 그 파일을 읽는다 (이 폴더는 .gitignore에 있음).
    /// 둘 다 없으면 음성 인식을 켜지 않고 패널에 그 사실만 알린다.</para>
    /// <para>AppVoiceExperience는 설정을 넣은 뒤 켜지도록 실행 중에 꺼진 자식 오브젝트에 만든다.</para>
    /// </remarks>
    [RequireComponent(typeof(VoiceCommand))]
    public class WitVoiceInput : MonoBehaviour
    {
        [Tooltip("Meta → Voice SDK → Get Started로 만든 Wit 설정. 비워 두면 Resources/" + ConfigResourcePath + "를 읽는다")]
        [SerializeField] WitConfiguration witConfiguration;

        /// <summary>인스펙터 칸이 비었을 때 읽는 Resources 경로 (git에 올리지 않는 폴더)</summary>
        public const string ConfigResourcePath = "Private/WitConfiguration";

        VoiceCommand command;
        AppVoiceExperience voice;
        InputAction talkAction;
        bool handledThisPress;   // 한 번 누를 때 받아쓰기를 한 번만 처리 (중복 확정 방지)
        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();

        /// <summary>음성 인식을 쓸 수 있는지 (Wit 설정이 있는지)</summary>
        public bool IsReady => voice != null;

        void Awake()
        {
            command = GetComponent<VoiceCommand>();

            // 개발 1이 오른손 A/B, 패널이 왼손 X를 쓰므로 왼손 Y로 말한다.
            talkAction = new InputAction("VoiceTalk", InputActionType.Button);
            talkAction.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");
            talkAction.AddBinding("<Keyboard>/f8");

            if (witConfiguration == null) witConfiguration = Resources.Load<WitConfiguration>(ConfigResourcePath);
            if (witConfiguration == null)
            {
                Debug.LogWarning("[WizardChess] WitVoiceInput: Wit 설정이 없어 음성 인식을 끕니다. Meta → Voice SDK → Get Started로 만들어 "
                                 + "Assets/Resources/" + ConfigResourcePath + ".asset에 두세요");
                return;
            }

            var go = new GameObject("WitVoice");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            voice = go.AddComponent<AppVoiceExperience>();
            voice.RuntimeConfiguration = new WitRuntimeConfiguration { witConfiguration = witConfiguration };
            go.SetActive(true);
        }

        void Start()
        {
            // VoiceCommand의 Awake가 끝난 뒤에 알린다
            if (voice == null) command.SetEngineMessage("음성 인식 꺼짐 (Wit 설정 없음)");
        }

        void OnEnable()
        {
            talkAction.started += OnTalkPressed;
            talkAction.canceled += OnTalkReleased;
            talkAction.Enable();
            if (voice == null) return;
            var events = voice.VoiceEvents;
            events.OnStartListening.AddListener(OnStartListening);
            events.OnStoppedListening.AddListener(OnStoppedListening);
            events.OnPartialTranscription.AddListener(OnPartial);
            events.OnFullTranscription.AddListener(OnFull);
            events.OnError.AddListener(OnError);
        }

        void OnDisable()
        {
            talkAction.started -= OnTalkPressed;
            talkAction.canceled -= OnTalkReleased;
            talkAction.Disable();
            if (voice == null) return;
            var events = voice.VoiceEvents;
            events.OnStartListening.RemoveListener(OnStartListening);
            events.OnStoppedListening.RemoveListener(OnStoppedListening);
            events.OnPartialTranscription.RemoveListener(OnPartial);
            events.OnFullTranscription.RemoveListener(OnFull);
            events.OnError.RemoveListener(OnError);
            if (voice.Active) voice.DeactivateAndAbortRequest();
        }

        void OnDestroy() => talkAction?.Dispose();

        void Update()
        {
            while (mainThread.TryDequeue(out Action action)) action();
        }

        // ───────────────────────── 말하기 버튼 ─────────────────────────

        void OnTalkPressed(InputAction.CallbackContext _)
        {
            if (voice == null)
            {
                command.SetEngineMessage("음성 인식 꺼짐 (Wit 설정 없음)");
                return;
            }
            if (voice.Active) return;
            handledThisPress = false;
            voice.ActivateImmediately();   // 소리 크기를 기다리지 않고 누른 순간부터 듣는다
        }

        void OnTalkReleased(InputAction.CallbackContext _)
        {
            if (voice != null && voice.Active) voice.Deactivate();   // 그때까지 들은 말을 보낸다
        }

        // ───────────────────────── SDK 이벤트 (메인 스레드로 넘겨 처리) ─────────────────────────

        void OnStartListening() => mainThread.Enqueue(() => command.SetListening(true));
        void OnStoppedListening() => mainThread.Enqueue(() => command.SetListening(false));
        void OnPartial(string text) => mainThread.Enqueue(() => command.SetPartial(text));

        void OnFull(string text) => mainThread.Enqueue(() =>
        {
            if (handledThisPress) return;
            handledThisPress = true;
            if (string.IsNullOrWhiteSpace(text)) { command.SetEngineMessage("아무 말도 듣지 못했어요"); return; }
            command.HandleTranscript(text);
        });

        void OnError(string error, string message) => mainThread.Enqueue(() =>
        {
            Debug.LogWarning("[WizardChess] 음성 인식 오류: " + error + " / " + message);
            command.SetListening(false);
            command.SetEngineMessage("음성 오류: " + (string.IsNullOrEmpty(message) ? error : message));
        });
    }
}
