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
        [Tooltip("말하기 버튼을 뗀 뒤 더 듣는 시간(초). 바로 끊으면 말끝(\"Knight to F3\"의 \"F3\")이 잘린다")]
        [SerializeField] float releaseTailSeconds = 0.5f;

        /// <summary>인스펙터 칸이 비었을 때 읽는 Resources 경로 (git에 올리지 않는 폴더)</summary>
        public const string ConfigResourcePath = "Private/WitConfiguration";

        VoiceCommand command;
        AppVoiceExperience voice;
        string notReadyMessage = "";   // 음성 인식을 켜지 못한 이유 (패널에 보여줌)
        InputAction talkAction;
        bool handledThisPress;   // 한 번 누를 때 받아쓰기를 한 번만 처리 (중복 확정 방지)
        // Wit는 한 번 말한 것을 "Knight to" / "F3"처럼 여러 조각의 확정본으로 보낼 수 있다. 요청이 끝날 때 모아서 처리한다.
        readonly System.Text.StringBuilder heard = new System.Text.StringBuilder();
        Coroutine pendingStop;   // 버튼을 뗀 뒤 조금 더 듣고 끊기
        Coroutine finishing;     // 요청이 끝난 뒤 모은 조각을 처리하기
        // 듣기를 켠 뒤 그 요청의 결과를 처리할 때까지 true. 그동안은 새로 듣지 않는다 (앞 요청의 조각과 섞이지 않게)
        bool busy;
        float stoppedAt;   // 마지막으로 듣기를 끝낸 시각 (결과가 끝내 오지 않을 때 풀어 주려고)
        /// <summary>듣기를 끝낸 뒤 이 시간(초)이 지나도 결과가 없으면 그 요청을 버리고 새로 듣는다</summary>
        const float ResultTimeoutSeconds = 10f;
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
                notReadyMessage = "음성 인식 꺼짐 (Wit 설정 없음)";
                Debug.LogWarning("[WizardChess] WitVoiceInput: Wit 설정이 없어 음성 인식을 끕니다. Meta → Voice SDK → Get Started로 만들어 "
                                 + "Assets/Resources/" + ConfigResourcePath + ".asset에 두세요");
                return;
            }
            // Get Started가 앱 정보를 못 받아오면 토큰 없는 빈 설정이 생긴다. 그대로 켜면 SDK가 "Cannot currently activate"만 남긴다.
            if (string.IsNullOrEmpty(witConfiguration.GetClientAccessToken()))
            {
                notReadyMessage = "음성 인식 꺼짐 (Wit 토큰 없음)";
                Debug.LogWarning("[WizardChess] WitVoiceInput: Wit 설정 \"" + witConfiguration.name + "\"에 Client Access Token이 없어 음성 인식을 끕니다. "
                                 + "설정 파일 인스펙터에서 앱 정보를 새로 받거나 Wit.ai 앱의 Client Access Token을 넣으세요");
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
            if (voice == null) command.SetEngineMessage(notReadyMessage);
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
            events.OnRequestCompleted.AddListener(OnRequestCompleted);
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
            events.OnRequestCompleted.RemoveListener(OnRequestCompleted);
            if (voice.Active) voice.DeactivateAndAbortRequest();
            ResetPress();
        }

        // 꺼지면 듣던 요청을 버린다. 컴포넌트만 꺼도 코루틴은 계속 돌므로 직접 멈추고,
        // 아직 처리하지 않은 SDK 알림도 버린다 (다시 켰을 때 지난 요청이 수를 확정하거나 새 듣기를 끊지 않게)
        void ResetPress()
        {
            StopAllCoroutines();
            pendingStop = null;
            finishing = null;
            while (mainThread.TryDequeue(out _)) { }
            busy = false;
            handledThisPress = true;
            heard.Clear();
            if (command != null && command.IsListening) command.SetListening(false);
        }

        void OnDestroy() => talkAction?.Dispose();

        void Update()
        {
            while (mainThread.TryDequeue(out Action action)) action();
        }

        // ───────────────────────── 말하기 버튼 ─────────────────────────

        void OnTalkPressed(InputAction.CallbackContext _) => StartTalking();
        void OnTalkReleased(InputAction.CallbackContext _) => StopTalking();

        /// <summary>듣기 시작 (말하기 버튼을 누른 것과 같다)</summary>
        public void StartTalking()
        {
            Debug.Log("[WizardChess] 음성: 듣기 시작");
            if (voice == null)
            {
                command.SetEngineMessage(notReadyMessage);
                return;
            }
            if (pendingStop != null)
            {
                // 떼고 꼬리를 듣는 사이 다시 눌렀으면 이어서 듣는다
                StopCoroutine(pendingStop);
                pendingStop = null;
                return;
            }
            if (voice.Active) return;   // 이미 듣는 중
            if (busy)
            {
                // 앞 요청의 결과를 아직 처리하지 않았다. 새로 들으면 두 요청의 받아쓰기가 섞인다.
                if (Time.realtimeSinceStartup - stoppedAt < ResultTimeoutSeconds)
                {
                    command.SetEngineMessage("앞에 한 말을 처리하는 중이에요. 잠깐 뒤에 다시 눌러 주세요");
                    return;
                }
                Debug.LogWarning("[WizardChess] 음성: 앞 요청의 결과가 오지 않아 버리고 새로 듣습니다");
                ResetPress();
            }
            handledThisPress = false;
            heard.Clear();
            // 소리 크기를 기다리지 않고 누른 순간부터 듣는다. 못 켜면 SDK가 이유를 콘솔에 남긴다.
            if (voice.ActivateImmediately(new Meta.WitAi.Requests.VoiceServiceRequestEvents()) == null)
                command.SetEngineMessage("음성을 시작하지 못했어요 (콘솔 확인)");
            else
                busy = true;
        }

        /// <summary>듣기 끝 (말하기 버튼을 뗀 것과 같다). 그때까지 들은 말을 보낸다</summary>
        public void StopTalking()
        {
            Debug.Log("[WizardChess] 음성: 듣기 끝");
            if (voice == null || !voice.Active || pendingStop != null) return;
            pendingStop = StartCoroutine(StopAfterTail());
        }

        System.Collections.IEnumerator StopAfterTail()
        {
            yield return new WaitForSecondsRealtime(releaseTailSeconds);
            pendingStop = null;
            stoppedAt = Time.realtimeSinceStartup;
            if (voice != null && voice.Active) voice.Deactivate();
        }

        // ───────────────────────── SDK 이벤트 (메인 스레드로 넘겨 처리) ─────────────────────────

        void OnStartListening() => mainThread.Enqueue(() => command.SetListening(true));
        void OnStoppedListening() => mainThread.Enqueue(() =>
        {
            stoppedAt = Time.realtimeSinceStartup;   // SDK가 스스로 끊을 때도 (최대 길이, 조용함)
            command.SetListening(false);
        });
        // 중간 받아쓰기는 지금까지 확정된 조각 뒤에 붙여 보여준다
        void OnPartial(string text) => mainThread.Enqueue(() => command.SetPartial(Join(heard.ToString(), text)));

        void OnFull(string text) => mainThread.Enqueue(() =>
        {
            Debug.Log("[WizardChess] 음성 받아쓰기 조각: \"" + text + "\"");
            if (handledThisPress || string.IsNullOrWhiteSpace(text)) return;
            string joined = Join(heard.ToString(), text);
            heard.Clear().Append(joined);
            command.SetPartial(joined);
        });

        // 요청이 끝나면 모은 조각을 한 문장으로 처리한다. 마지막 조각이 완료보다 늦게 올 수 있어 잠깐 기다린다.
        void OnRequestCompleted() => mainThread.Enqueue(() =>
        {
            if (busy && finishing == null) finishing = StartCoroutine(FinishPress());
        });

        System.Collections.IEnumerator FinishPress()
        {
            yield return new WaitForSecondsRealtime(0.3f);
            finishing = null;
            busy = false;
            command.SetListening(false);
            if (handledThisPress) yield break;
            handledThisPress = true;
            string phrase = heard.ToString();
            heard.Clear();
            if (phrase.Length == 0) { command.SetEngineMessage("아무 말도 듣지 못했어요"); yield break; }
            Debug.Log("[WizardChess] 음성 받아쓰기: \"" + phrase + "\"");
            VoiceResult result = command.HandleTranscript(phrase);
            Debug.Log("[WizardChess] 음성 결과: " + VoiceCommand.Describe(result) + " (닮음 " + command.LastScore.ToString("0.00") + ", 대사 \"" + command.LastLine + "\")");
        }

        static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + " " + b;
        }

        void OnError(string error, string message) => mainThread.Enqueue(() =>
        {
            Debug.LogWarning("[WizardChess] 음성 인식 오류: " + error + " / " + message);
            // 오류 뒤에는 완료 알림이 오지 않을 수 있다. 이 요청은 버리고 다시 누를 수 있게 한다
            if (pendingStop != null) { StopCoroutine(pendingStop); pendingStop = null; }
            if (finishing != null) { StopCoroutine(finishing); finishing = null; }
            busy = false;
            handledThisPress = true;
            heard.Clear();
            command.SetListening(false);
            command.SetEngineMessage("음성 오류: " + (string.IsNullOrEmpty(message) ? error : message));
        });
    }
}
