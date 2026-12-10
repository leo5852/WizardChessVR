using System;
using System.Collections.Concurrent;
using Meta.WitAi.Configuration;
using Meta.WitAi.Data;
using Meta.WitAi.Lib;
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
    /// 영창 문장이 뜨면 버튼 없이 바로 듣는다 (기획 #6 "언제 듣는가").
    /// </summary>
    /// <remarks>
    /// <para>듣기: 지휘 패널에 영창 문장이 뜨면 곧바로 듣는다. 약 8초 동안 말이 없으면 멈추고 "다시 듣기"로 바뀐다.
    /// 왼손 X(에디터 F8)나 패널의 문장 영역을 누르면 다시 듣는다. 다른 수를 고르거나 취소하면 듣던 것은 버리고 새 문장으로 다시 듣는다.</para>
    /// <para>판정이 실패하면 곧바로 다시 듣고, 같은 문장에서 3번 연속 실패하면 영창 없이 진행한다. 말이 없어 멈춘 것은 실패로 세지 않는다.</para>
    /// <para>Wit 설정(WitConfiguration)은 토큰이 들어 있어 공개 저장소에 올리지 않는다.
    /// Unity 메뉴 Meta → Voice SDK → Get Started로 만들어 Assets/Resources/Private/WitConfiguration.asset에 두면
    /// 인스펙터 칸이 비어 있어도 그 파일을 읽는다 (이 폴더는 .gitignore에 있음).
    /// 둘 다 없거나 마이크 권한이 없으면 저절로 듣지 않고, 대국을 시작할 때 버튼으로 진행한다고 알린다.</para>
    /// <para>AppVoiceExperience는 설정을 넣은 뒤 켜지도록 실행 중에 꺼진 자식 오브젝트에 만든다.</para>
    /// </remarks>
    [RequireComponent(typeof(VoiceCommand))]
    public class WitVoiceInput : MonoBehaviour
    {
        [Tooltip("Meta → Voice SDK → Get Started로 만든 Wit 설정. 비워 두면 Resources/" + ConfigResourcePath + "를 읽는다")]
        [SerializeField] WitConfiguration witConfiguration;
        [Tooltip("문장이 뜬 뒤 이 시간(초) 동안 말이 없으면 듣기를 멈춘다")]
        [SerializeField] float listenSeconds = 8f;
        [Tooltip("말소리가 들린 뒤 마이크가 이 시간(초) 동안 조용하면 다 말한 것으로 보고 보낸다. 너무 짧으면 말끝(\"F3\")이 잘린다")]
        [SerializeField] float endOfSpeechSeconds = 1.2f;
        [Tooltip("마이크 소리 크기(0~1, 순간 최대값)가 이 값을 넘으면 말하는 중으로 본다. 끝날 때마다 로그에 남는 최대·바닥 크기를 보고 맞춘다")]
        [Range(0.001f, 0.5f)]
        [SerializeField] float speechLevel = 0.02f;
        [Tooltip("같은 문장에서 이만큼 연속 실패하면 영창 없이 진행한다")]
        [SerializeField] int autoProceedAfterFailures = 3;
        [Tooltip("헤드셋이 켜져 있으면(Quest Link) 이 글자가 이름에 들어간 마이크를 먼저 쓴다.\n" +
                 "Voice SDK는 Windows 기본 마이크가 아니라 장치 목록의 첫 번째를 쓰기 때문에, PC에 마이크가 여럿이면 Quest 마이크를 못 듣는 일이 생긴다")]
        [SerializeField] string[] headsetMicKeywords = { "Oculus", "Quest" };

        /// <summary>인스펙터 칸이 비었을 때 읽는 Resources 경로 (git에 올리지 않는 폴더)</summary>
        public const string ConfigResourcePath = "Private/WitConfiguration";

        const string UnavailableMessage = "음성을 쓸 수 없어 버튼으로 진행합니다";

        VoiceCommand command;
        CommandPanel panel;
        AppVoiceExperience voice;
        string notReadyMessage = "";   // 음성 인식을 켜지 못한 이유 (패널에 보여줌)
        InputAction relistenAction;
        // 한 번 들을 때마다 하나 만든다. SDK 알림은 그 요청의 이벤트로만 받고, 지금 Press가 아니면 버린다
        // (버린 요청이 늦게 돌려준 받아쓰기·완료가 새 요청에 섞이지 않게)
        sealed class Press
        {
            public VoiceServiceRequest Request;
            // Wit는 한 번 말한 것을 "Knight to" / "F3"처럼 여러 조각의 확정본으로 보낼 수 있다. 요청이 끝날 때 모아서 처리한다.
            public readonly System.Text.StringBuilder Heard = new System.Text.StringBuilder();
            public float StartedAt;
            public float LastHeardAt = -1f;            // 마지막으로 받아쓰기가 온 시각
            public float LastLoudAt = -1f;             // 마이크 소리가 speechLevel을 넘은 마지막 시각 (말이 끝났는지 본다)
            public float PeakLevel, FloorLevel = 1f;   // 이번에 들은 마이크 크기의 최대·최소 (speechLevel 맞추기용 로그)
            public float StoppedAt = float.MaxValue;   // 듣기를 끝낸 시각 (결과가 끝내 오지 않을 때 풀어 주려고)
            public bool Listening;   // SDK가 마이크를 켰다고 알렸다
            public bool Completed;   // SDK가 끝났다고 알렸다
            public bool Done;        // 처리를 마쳐 더는 조각을 받지 않는다
            public string StateKey;  // 듣기 시작할 때의 판·선택 (VoiceCommand.StateKey). 결과가 왔을 때 달라졌으면 버린다
        }
        Press current;   // 결과를 처리할 때까지 남아 있다. 그동안은 새로 듣지 않는다
        string lineKey;  // 지금 떠 있는 영창 문장의 수 (StateKey). null이면 문장이 없다
        // 문장·StateKey는 판을 복사하고 FEN을 만들어 비싸므로 매 프레임 만들지 않는다.
        // CommandMode.Changed가 오거나 패널이 열리고 닫힐 때만 다시 본다
        bool lineDirty = true;
        bool lastShownOpen;
        CommandMode mode;
        bool paused;     // 말이 없거나 오류로 듣기를 멈췄다. 왼손 X나 문장 영역을 누르면 다시 듣는다
        int failures;    // 지금 문장에서 연속으로 실패한 횟수
        GameFlow hookedFlow;
        /// <summary>듣기를 끝낸 뒤 이 시간(초)이 지나도 결과가 없으면 그 요청을 취소하고 새로 듣는다</summary>
        const float ResultTimeoutSeconds = 10f;
        /// <summary>듣기를 시작하고 이 시간(초) 안에 마이크가 켜지지 않으면 실패로 알린다 (헤드셋에서 조용히 실패하지 않게)</summary>
        const float StartTimeoutSeconds = 2f;
        /// <summary>말을 계속해도 이 시간(초)이 지나면 끊고 보낸다</summary>
        const float MaxListenSeconds = 15f;
        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();

        /// <summary>음성 인식을 쓸 수 있는지 (Wit 설정이 있는지)</summary>
        public bool IsReady => voice != null;
        /// <summary>말이 없거나 오류로 듣기를 멈췄는지</summary>
        public bool IsPaused => paused && lineKey != null;

        void Awake()
        {
            command = GetComponent<VoiceCommand>();
            panel = GetComponent<CommandPanel>();
            mode = GetComponent<CommandMode>();

            // 기획 #6: 왼손 X = 다시 듣기 (왼손 Y는 패널 열기·닫기)
            relistenAction = new InputAction("VoiceRelisten", InputActionType.Button);
            relistenAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
            relistenAction.AddBinding("<Keyboard>/f8");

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
            voice.VoiceEvents.OnMicLevelChanged.AddListener(OnMicLevel);
            voice.RuntimeConfiguration = new WitRuntimeConfiguration
            {
                witConfiguration = witConfiguration,
                // SDK가 조용함이나 받아쓰기 간격으로 먼저 끊지 않게 한다. 언제 끊을지는 WatchSpeech가 마이크 크기로 정한다
                minKeepAliveTimeInSeconds = MaxListenSeconds + 2f,
                minTranscriptionKeepAliveTimeInSeconds = MaxListenSeconds + 2f,
                maxRecordingTime = MaxListenSeconds + 2f,
            };
            go.SetActive(true);   // 이때 SDK가 마이크 권한을 묻는다
        }

        void Start()
        {
            // VoiceCommand의 Awake가 끝난 뒤에 알린다
            if (voice == null) command.SetEngineMessage(notReadyMessage);
        }

        void OnEnable()
        {
            relistenAction.performed += OnRelistenPressed;
            relistenAction.Enable();
            if (mode != null) mode.Changed += MarkLineDirty;
            lineDirty = true;
        }

        void MarkLineDirty() => lineDirty = true;

        void OnDisable()
        {
            relistenAction.performed -= OnRelistenPressed;
            relistenAction.Disable();
            if (mode != null) mode.Changed -= MarkLineDirty;
            if (hookedFlow != null) { hookedFlow.OnGameStarted -= OnGameStarted; hookedFlow = null; }
            DiscardPress();
            lineKey = null;
        }

        // 듣던 요청을 취소하고 버린다. 컴포넌트만 꺼도 코루틴은 계속 돌므로 직접 멈추고,
        // 아직 처리하지 않은 알림도 버린다. 버린 요청의 늦은 알림은 Press가 달라 무시된다.
        void DiscardPress()
        {
            Press p = current;
            current = null;
            StopAllCoroutines();
            while (mainThread.TryDequeue(out _)) { }
            if (p != null && p.Request != null && p.Request.IsActive) p.Request.Cancel("WitVoiceInput: 버림");
            if (voice != null && voice.Active) voice.DeactivateAndAbortRequest();
            if (command != null && command.IsListening) command.SetListening(false);
        }

        void OnDestroy()
        {
            relistenAction?.Dispose();
            if (voice != null) voice.VoiceEvents.OnMicLevelChanged.RemoveListener(OnMicLevel);
        }

        // 마이크 크기 (SDK가 프레임마다 한 번, 메인 스레드에서 부른다). 받아쓰기는 늦게 올 수 있어 말이 끝났는지는 이것으로 본다
        void OnMicLevel(float level)
        {
            Press p = current;
            if (p == null || p.Completed || p.StoppedAt != float.MaxValue) return;
            p.PeakLevel = Mathf.Max(p.PeakLevel, level);
            p.FloorLevel = Mathf.Min(p.FloorLevel, level);
            if (level >= speechLevel) p.LastLoudAt = Time.realtimeSinceStartup;
        }

        void Update()
        {
            // CommandMode가 GameFlow를 찾은 뒤에 붙인다
            if (hookedFlow == null && command.Flow != null)
            {
                hookedFlow = command.Flow;
                hookedFlow.OnGameStarted += OnGameStarted;
            }
            while (mainThread.TryDequeue(out Action action)) action();
            UpdateAutoListen();
        }

        // 대국을 시작할 때 음성을 쓸 수 없으면 한 번 알린다 (기획 #6 "마이크를 쓸 수 없을 때")
        void OnGameStarted()
        {
            if (voice == null || !MicPermissionsManager.HasMicPermission())
            {
                Debug.LogWarning("[WizardChess] 음성: " + UnavailableMessage + " (" + (voice == null ? notReadyMessage : "마이크 권한 없음") + ")");
                command.SetEngineMessage(UnavailableMessage);
            }
        }

        // ───────────────────────── 언제 듣는가 ─────────────────────────

        // 영창 문장이 떠 있는 동안 듣는다. 문장(수)이 바뀌면 듣던 것은 버리고 새로 듣는다.
        void UpdateAutoListen()
        {
            if (voice == null) return;
            bool open = panel == null || panel.IsOpen;
            if (open != lastShownOpen) { lastShownOpen = open; lineDirty = true; }
            if (lineDirty)
            {
                lineDirty = false;
                string key = open && command.ExpectedLine.Length > 0 ? command.StateKey : null;
                if (key != lineKey) OnLineChanged(key);
            }
            if (lineKey == null || paused || current != null || voice.Active) return;
            // 권한이 없으면 저절로는 묻지 않는다 (왼손 X로 다시 들을 때 묻는다)
            if (!MicPermissionsManager.HasMicPermission()) { paused = true; return; }
            Listen();
        }

        // 문장(수)이 바뀌면 실패 횟수와 멈춤을 풀고, 듣던 것은 버린다
        void OnLineChanged(string key)
        {
            lineKey = key;
            failures = 0;
            paused = false;
            if (current != null || voice.Active) DiscardPress();
        }

        void OnRelistenPressed(InputAction.CallbackContext _)
        {
            if (WizardChess.GamePause.IsPaused) return;   // 일시정지 중에는 버튼을 받지 않는다
            StartTalking();
        }

        /// <summary>다시 듣기 (왼손 X, 문장 영역 클릭). 듣기가 멈춰 있으면 다시 듣는다</summary>
        public void StartTalking()
        {
            Debug.Log("[WizardChess] 음성: 다시 듣기");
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
                Fail("마이크 권한을 허용한 뒤 다시 들어 주세요 (왼손 X)");
                return;
            }
            if (lineKey == null)
            {
                Fail("수를 고르면 영창 문장이 떠요");
                return;
            }
            paused = false;
            if (current != null && Time.realtimeSinceStartup - current.StoppedAt > ResultTimeoutSeconds)
            {
                Debug.LogWarning("[WizardChess] 음성: 앞 요청의 결과가 오지 않아 취소하고 새로 듣습니다");
                DiscardPress();
            }
            if (current == null && !voice.Active) Listen();   // 듣는 중이면 그대로 둔다
        }

        /// <summary>지금 듣는 것을 끊고 그때까지 들은 말을 보낸다 (디버그)</summary>
        public void StopTalking()
        {
            Debug.Log("[WizardChess] 음성: 듣기 끝");
            if (current != null) StopListening(current);
        }

        /// <summary>
        /// 쓸 마이크를 고른다. 헤드셋이 켜져 있으면 헤드셋 마이크(Quest Link: "Headset Microphone (Oculus Virtual Audio Device)").
        /// 듣기 시작할 때마다 확인해서 Link를 나중에 연결해 장치 목록이 바뀌어도 따라간다. 고를 게 없으면 SDK 기본(목록 첫 번째)을 그대로 둔다.
        /// </summary>
        void SelectMic()
        {
            var mic = AudioBuffer.Instance != null ? AudioBuffer.Instance.MicInput as Mic : null;
            if (mic == null || headsetMicKeywords == null || headsetMicKeywords.Length == 0) return;
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return;   // 에디터 시뮬레이터: PC 기본 순서 그대로

            string[] devices = Microphone.devices;
            string want = null;
            foreach (string name in devices)
            {
                foreach (string key in headsetMicKeywords)
                    if (!string.IsNullOrEmpty(key) && name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) { want = name; break; }
                if (want != null) break;
            }
            if (want == null || mic.CurrentDeviceName == want) return;

            int index = mic.Devices.IndexOf(want);
            if (index < 0) return;
            string before = mic.CurrentDeviceName;
            mic.ChangeMicDevice(index);
            Debug.Log("[WizardChess] 음성: 마이크를 \"" + want + "\"로 바꿈 (전: \"" + before + "\", 목록: " + string.Join(" | ", devices) + ")");
        }

        void Listen()
        {
            SelectMic();
            var press = new Press { StateKey = command.StateKey, StartedAt = Time.realtimeSinceStartup };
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
            events.OnPartialTranscription.AddListener(text => OnMain(press, () =>
            {
                if (!string.IsNullOrWhiteSpace(text)) press.LastHeardAt = Time.realtimeSinceStartup;
                command.SetPartial(Join(press.Heard.ToString(), text));
            }));
            events.OnFullTranscription.AddListener(text => OnMain(press, () => OnFull(press, text)));
            events.OnComplete.AddListener(request => OnMain(press, () => OnComplete(press, request)));

            // 소리 크기를 기다리지 않고 바로 듣는다. 못 켜면 SDK가 이유를 콘솔에 남긴다.
            press.Request = voice.ActivateImmediately(events);
            if (press.Request == null)
            {
                paused = true;
                Fail("음성을 시작하지 못했어요. 왼손 X로 다시 들어 주세요");
                return;
            }
            current = press;
            StartCoroutine(WatchStart(press));
            StartCoroutine(WatchSpeech(press));
        }

        // 마이크가 끝내 켜지지 않으면(권한, 마이크 장치, SDK 초기화) 그 요청을 버리고 알린다
        System.Collections.IEnumerator WatchStart(Press press)
        {
            yield return new WaitForSecondsRealtime(StartTimeoutSeconds);
            if (press != current || press.Listening || press.Completed) yield break;
            Debug.LogWarning("[WizardChess] 음성: " + StartTimeoutSeconds + "초 안에 마이크가 켜지지 않았습니다 (마이크 권한 "
                             + (MicPermissionsManager.HasMicPermission() ? "있음" : "없음") + ")");
            DiscardPress();
            paused = true;
            Fail("마이크를 켜지 못했어요. 왼손 X로 다시 들어 주세요");
        }

        // 언제 끊을지 (받아쓰기가 오는 간격이 아니라 마이크 크기로 본다. 받아쓰기가 늦게 와도 말하는 중에 끊지 않게):
        // - 받아쓴 말이 있으면: 마이크가 endOfSpeechSeconds 동안 조용해진 뒤 보낸다
        // - 아직 받아쓴 말이 없으면: 마지막 큰 소리(또는 시작)부터 listenSeconds 뒤 멈춘다.
        //   듣기 시작 소리 같은 짧은 소리만으로 "말이 끝났다"고 보지 않고, 늦게 말하기 시작해도 기다린다
        System.Collections.IEnumerator WatchSpeech(Press press)
        {
            while (press == current && !press.Completed && press.StoppedAt == float.MaxValue)
            {
                float now = Time.realtimeSinceStartup;
                bool hasWords = press.LastHeardAt > 0f;
                float lastSound = Mathf.Max(press.LastLoudAt, press.LastHeardAt);
                if ((hasWords && now - lastSound > endOfSpeechSeconds)
                    || (!hasWords && now - Mathf.Max(press.StartedAt, press.LastLoudAt) > listenSeconds)
                    || now - press.StartedAt > MaxListenSeconds)
                {
                    StopListening(press);
                    yield break;
                }
                yield return null;
            }
        }

        void StopListening(Press press)
        {
            if (press.StoppedAt == float.MaxValue)
                Debug.Log("[WizardChess] 음성: 듣기 끝 (" + (Time.realtimeSinceStartup - press.StartedAt).ToString("0.0") + "초, 마이크 최대 "
                          + press.PeakLevel.ToString("0.000") + " · 바닥 " + press.FloorLevel.ToString("0.000") + ", 기준 " + speechLevel.ToString("0.000") + ")");
            press.StoppedAt = Mathf.Min(press.StoppedAt, Time.realtimeSinceStartup);
            if (voice != null && voice.Active) voice.Deactivate();
        }

        // 실패를 알린다: 패널이 닫혀 있어도 알 수 있게 불가 소리도 낸다
        void Fail(string message)
        {
            command.SetEngineMessage(message);
            Sound.Play(SoundIds.Denied);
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
            press.LastHeardAt = Time.realtimeSinceStartup;
            string joined = Join(press.Heard.ToString(), text);
            press.Heard.Clear().Append(joined);
            command.SetPartial(joined);
        }

        // 요청이 끝나면(성공·실패·취소 모두) 한 번 온다
        void OnComplete(Press press, VoiceServiceRequest request)
        {
            if (press.Completed) return;
            press.Completed = true;
            if (request != null && request.State == VoiceRequestState.Failed)
            {
                string message = request.Results?.Message;
                Debug.LogWarning("[WizardChess] 음성 인식 오류: " + message);
                current = null;
                paused = true;   // 연결이 끊긴 채 계속 다시 듣지 않게 멈춘다
                command.SetListening(false);
                Fail("음성 오류: " + (string.IsNullOrEmpty(message) ? "알 수 없음" : message) + "\n왼손 X로 다시 들어 주세요");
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
            press.Done = true;
            current = null;
            command.SetListening(false);
            string phrase = press.Heard.ToString();
            if (command.StateKey != press.StateKey)
            {
                // 듣는 동안 판이나 고른 수가 바뀌었다. 같은 대사가 다른 수일 수 있어 그 말은 쓰지 않는다 (새 문장으로 다시 듣는다)
                Debug.Log("[WizardChess] 음성: 듣는 동안 고른 수가 바뀌어 \"" + phrase + "\"를 버립니다");
                yield break;
            }
            if (phrase.Length == 0)
            {
                // 말이 없었다: 듣기를 멈추고 "다시 듣기"를 기다린다. 실패로 세지 않고 소리도 내지 않는다 (기획 #6)
                paused = true;
                command.SetEngineMessage("듣기 멈춤 · 왼손 X나 이 영역을 누르면 다시 들어요");
                yield break;
            }
            Debug.Log("[WizardChess] 음성 받아쓰기: \"" + phrase + "\"");
            VoiceResult result = command.HandleTranscript(phrase);
            Debug.Log("[WizardChess] 음성 결과: " + VoiceCommand.Describe(result) + " (닮음 " + command.LastScore.ToString("0.00") + ", 대사 \"" + command.LastLine + "\")");
            if (result != VoiceResult.NotUnderstood && result != VoiceResult.NeedPromotion) yield break;

            // 다시 말하기: 문장은 그대로 두고 곧바로 다시 듣는다 (Update). 같은 문장에서 여러 번 실패하면 영창 없이 진행한다
            failures++;
            if (failures < autoProceedAfterFailures) yield break;
            failures = 0;
            Debug.Log("[WizardChess] 음성: " + autoProceedAfterFailures + "번 연속 실패해 영창 없이 진행합니다");
            if (command.ProceedWithoutChant()) command.SetEngineMessage("영창 없이 진행합니다");
        }

        static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + " " + b;
        }
    }
}
