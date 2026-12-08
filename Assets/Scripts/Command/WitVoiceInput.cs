using System;
using System.Collections.Concurrent;
using Meta.WitAi.Configuration;
using Meta.Voice;
using Meta.WitAi.Data.Configuration;
using Meta.WitAi.Requests;
using Oculus.Voice;
using Oculus.VoiceSDK.Utilities;
using UnityEngine;
using WizardChess.Audio;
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
        // 누를 때마다 하나 만든다. SDK 알림은 그 요청의 이벤트로만 받고, 지금 Press가 아니면 버린다
        // (버린 요청이 늦게 돌려준 받아쓰기·완료가 새 요청에 섞이지 않게)
        sealed class Press
        {
            public VoiceServiceRequest Request;
            // Wit는 한 번 말한 것을 "Knight to" / "F3"처럼 여러 조각의 확정본으로 보낼 수 있다. 요청이 끝날 때 모아서 처리한다.
            public readonly System.Text.StringBuilder Heard = new System.Text.StringBuilder();
            public float StoppedAt = float.MaxValue;   // 듣기를 끝낸 시각 (결과가 끝내 오지 않을 때 풀어 주려고)
            public bool Completed;   // SDK가 끝났다고 알렸다
            public bool Done;        // 처리를 마쳐 더는 조각을 받지 않는다
            public bool Released;    // 말하기 버튼을 뗐다. 떼기 전에는 SDK가 먼저 끝나도 처리하지 않는다 (떼면 확정)
            public string StateKey;  // 듣기 시작할 때의 판·선택 (VoiceCommand.StateKey). 결과가 왔을 때 달라졌으면 버린다
            public bool Listening;   // SDK가 마이크를 켰다고 알렸다
        }
        Press current;   // 결과를 처리할 때까지 남아 있다. 그동안은 새로 듣지 않는다
        Coroutine pendingStop;   // 버튼을 뗀 뒤 조금 더 듣고 끊기
        /// <summary>듣기를 끝낸 뒤 이 시간(초)이 지나도 결과가 없으면 그 요청을 취소하고 새로 듣는다</summary>
        const float ResultTimeoutSeconds = 10f;
        /// <summary>버튼을 누르고 이 시간(초) 안에 마이크가 켜지지 않으면 실패로 알린다 (헤드셋에서 조용히 실패하지 않게)</summary>
        const float StartTimeoutSeconds = 2f;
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
        }

        void OnDisable()
        {
            talkAction.started -= OnTalkPressed;
            talkAction.canceled -= OnTalkReleased;
            talkAction.Disable();
            DiscardPress();
        }

        // 듣던 요청을 취소하고 버린다. 컴포넌트만 꺼도 코루틴은 계속 돌므로 직접 멈추고,
        // 아직 처리하지 않은 알림도 버린다. 버린 요청의 늦은 알림은 Press가 달라 무시된다.
        void DiscardPress()
        {
            Press p = current;
            current = null;
            StopAllCoroutines();
            pendingStop = null;
            while (mainThread.TryDequeue(out _)) { }
            if (p != null && p.Request != null && p.Request.IsActive) p.Request.Cancel("WitVoiceInput: 버림");
            if (voice != null && voice.Active) voice.DeactivateAndAbortRequest();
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
                Fail(notReadyMessage);
                return;
            }
            // 헤드셋에서는 마이크 권한이 있어야 한다. SDK가 시작할 때 묻지만, 거절했거나 창을 놓쳤으면 다시 묻는다
            if (!MicPermissionsManager.HasMicPermission())
            {
                Debug.LogWarning("[WizardChess] 음성: 마이크 권한이 없어 다시 묻습니다");
                MicPermissionsManager.RequestMicPermission();
                Fail("마이크 권한을 허용한 뒤 다시 눌러 주세요");
                return;
            }
            if (pendingStop != null)
            {
                StopCoroutine(pendingStop);
                pendingStop = null;
                // 떼고 꼬리를 듣는 사이 다시 눌렀으면 이어서 듣는다. 그 요청이 이미 끝났으면 아래에서 새로 듣는다
                if (current != null && voice.Active)
                {
                    current.Released = false;   // 다시 누르고 있으니 이번에 뗄 때까지 기다린다
                    return;
                }
            }
            if (voice.Active) return;   // 이미 듣는 중
            if (current != null)
            {
                // 앞 요청의 결과를 아직 처리하지 않았다. 새로 들으면 두 요청의 받아쓰기가 섞인다.
                if (Time.realtimeSinceStartup - current.StoppedAt < ResultTimeoutSeconds)
                {
                    command.SetEngineMessage("앞에 한 말을 처리하는 중이에요. 잠깐 뒤에 다시 눌러 주세요");
                    return;
                }
                Debug.LogWarning("[WizardChess] 음성: 앞 요청의 결과가 오지 않아 취소하고 새로 듣습니다");
                DiscardPress();
            }

            var press = new Press { StateKey = command.StateKey };
            var events = new VoiceServiceRequestEvents();
            events.OnStartListening.AddListener(_ => OnMain(press, () =>
            {
                press.Listening = true;
                command.SetListening(true);
            }));
            events.OnStopListening.AddListener(_ => OnMain(press, () =>
            {
                press.StoppedAt = Mathf.Min(press.StoppedAt, Time.realtimeSinceStartup);   // SDK가 스스로 끊을 때도 (최대 길이, 조용함)
                command.SetListening(false);
            }));
            // 중간 받아쓰기는 지금까지 확정된 조각 뒤에 붙여 보여준다
            events.OnPartialTranscription.AddListener(text => OnMain(press, () => command.SetPartial(Join(press.Heard.ToString(), text))));
            events.OnFullTranscription.AddListener(text => OnMain(press, () => OnFull(press, text)));
            events.OnComplete.AddListener(request => OnMain(press, () => OnComplete(press, request)));

            // 소리 크기를 기다리지 않고 누른 순간부터 듣는다. 못 켜면 SDK가 이유를 콘솔에 남긴다.
            press.Request = voice.ActivateImmediately(events);
            if (press.Request == null)
            {
                Fail("음성을 시작하지 못했어요 (콘솔 확인)");
                return;
            }
            current = press;
            StartCoroutine(WatchStart(press));
        }

        // 마이크가 끝내 켜지지 않으면(권한, 마이크 장치, SDK 초기화) 그 요청을 버리고 알린다
        System.Collections.IEnumerator WatchStart(Press press)
        {
            yield return new WaitForSecondsRealtime(StartTimeoutSeconds);
            if (press != current || press.Listening || press.Completed) yield break;
            Debug.LogWarning("[WizardChess] 음성: " + StartTimeoutSeconds + "초 안에 마이크가 켜지지 않았습니다 (마이크 권한 "
                             + (MicPermissionsManager.HasMicPermission() ? "있음" : "없음") + ")");
            DiscardPress();
            Fail("마이크를 켜지 못했어요. 잠깐 뒤에 다시 눌러 주세요");
        }

        // 누른 결과가 실패일 때: 패널이 닫혀 있어도 알 수 있게 소리도 낸다
        void Fail(string message)
        {
            command.SetEngineMessage(message);
            Sound.Play(SoundIds.Denied);
        }

        /// <summary>듣기 끝 (말하기 버튼을 뗀 것과 같다). 그때까지 들은 말을 보낸다</summary>
        public void StopTalking()
        {
            Debug.Log("[WizardChess] 음성: 듣기 끝");
            if (current != null) current.Released = true;
            if (voice == null || current == null || !voice.Active || pendingStop != null) return;
            pendingStop = StartCoroutine(StopAfterTail());
        }

        System.Collections.IEnumerator StopAfterTail()
        {
            yield return new WaitForSecondsRealtime(releaseTailSeconds);
            pendingStop = null;
            if (current != null) current.StoppedAt = Mathf.Min(current.StoppedAt, Time.realtimeSinceStartup);
            if (voice != null && voice.Active) voice.Deactivate();
        }

        // ───────────────────────── SDK 이벤트 (요청별로 받아 메인 스레드에서 처리) ─────────────────────────

        // 메인 스레드에서, 그 알림이 지금 요청의 것일 때만 처리한다
        void OnMain(Press press, Action action) => mainThread.Enqueue(() =>
        {
            if (press == current) action();
        });

        void OnFull(Press press, string text)
        {
            Debug.Log("[WizardChess] 음성 받아쓰기 조각: \"" + text + "\"");
            if (press.Done || string.IsNullOrWhiteSpace(text)) return;
            string joined = Join(press.Heard.ToString(), text);
            press.Heard.Clear().Append(joined);
            command.SetPartial(joined);
        }

        // 요청이 끝나면(성공·실패·취소 모두) 한 번 온다
        void OnComplete(Press press, VoiceServiceRequest request)
        {
            if (press.Completed) return;
            press.Completed = true;
            // 끝났으니 떼고 꼬리를 듣던 것도 그만둔다 (남아 있으면 다음 누름이 "이어 듣기"로 잘못 간다)
            if (pendingStop != null) { StopCoroutine(pendingStop); pendingStop = null; }
            if (request != null && request.State == VoiceRequestState.Failed)
            {
                string message = request.Results?.Message;
                Debug.LogWarning("[WizardChess] 음성 인식 오류: " + message);
                current = null;
                command.SetListening(false);
                command.SetEngineMessage("음성 오류: " + (string.IsNullOrEmpty(message) ? "알 수 없음" : message));
                return;
            }
            if (request != null && request.State == VoiceRequestState.Canceled)
            {
                current = null;
                command.SetListening(false);
                return;
            }
            StartCoroutine(FinishPress(press));
        }

        // 모은 조각을 한 문장으로 처리한다. 마지막 조각이 완료보다 늦게 올 수 있어 잠깐 기다린다.
        System.Collections.IEnumerator FinishPress(Press press)
        {
            yield return new WaitForSecondsRealtime(0.3f);   // 기다리는 동안 늦게 온 조각도 받는다
            if (press != current) yield break;   // 그 사이 버려졌다
            if (!press.Released)
            {
                // SDK가 조용함·최대 길이로 먼저 끝냈다. 버튼을 뗄 때까지 확정하지 않는다
                command.SetEngineMessage("다 들었어요. 버튼을 떼면 처리해요");
                while (press == current && !press.Released) yield return null;
                if (press != current) yield break;
                command.SetEngineMessage("");
            }
            press.Done = true;
            current = null;
            command.SetListening(false);
            string phrase = press.Heard.ToString();
            if (command.StateKey != press.StateKey)
            {
                // 듣는 동안 판이나 고른 수가 바뀌었다. 같은 대사가 다른 수일 수 있어 그 말은 쓰지 않는다
                Debug.Log("[WizardChess] 음성: 듣는 동안 고른 수가 바뀌어 \"" + phrase + "\"를 버립니다");
                command.SetEngineMessage("듣는 동안 고른 수가 바뀌었어요. 다시 읽어 주세요");
                Sound.Play(SoundIds.Denied);
                yield break;
            }
            if (phrase.Length == 0)
            {
                command.SetEngineMessage("아무 말도 듣지 못했어요");
                Sound.Play(SoundIds.Denied);
                yield break;
            }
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

    }
}
