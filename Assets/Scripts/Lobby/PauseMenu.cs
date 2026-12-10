using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;
using WizardChess.Audio;
using WizardChess.Player;
using WizardChess.UI;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 일시정지 메뉴 (기획 #1·#4·#6): 왼손 메뉴 버튼으로 열고, 다시 누르면 재개.
    /// 보드와 방이 어둡게 가라앉고 정면에 세로로 버튼 네 개(재개, 저장, 기권, 타이틀로).
    /// </summary>
    /// <remarks>
    /// <para>대국 중 어느 상태에서든 열 수 있다(탈 기물 고르기, 상대 턴, 캡처 동작 포함). 블링크 중에 누르면 블링크가 끝나는 대로 멈춘다.</para>
    /// <para>멈추는 방법: Time.timeScale = 0. AI 대기·기물 이동·연출이 그 자리에서 멈추고, 재개하면 이어서 진행한다(기획 #8). 머리 추적은 그대로.
    /// 그동안 다른 화면(실제 보드 칸, 지휘 패널)은 포인터를 받지 않고, A·B·X·Y·그립은 <see cref="GamePause"/>를 보고 무시한다.</para>
    /// <para>기권은 확인 창을 한 번 더 거친다. 타이틀로는 지금 판을 저장하고 확인 창 없이 대기 공간으로 간다. 일시정지 메뉴에 설정은 두지 않는다.</para>
    /// <para>튜토리얼 중에는 재개 · 튜토리얼 건너뛰기 · 타이틀로만 있다(기획 #7). 튜토리얼은 저장하지 않는다.</para>
    /// </remarks>
    public class PauseMenu : MonoBehaviour
    {
        [Tooltip("머리에서 메뉴까지 거리 (m, 기획 #4: 약 1.5m 눈높이)")]
        [SerializeField] float distance = 1.5f;
        [Tooltip("방을 어둡게 하는 정도 (0 = 그대로, 1 = 까맣게)")]
        [SerializeField, Range(0f, 1f)] float dimAlpha = 0.6f;
        [Tooltip("어두워지는 시간 (초, 기획 #4: 약 0.3초)")]
        [SerializeField] float dimSeconds = 0.3f;

        const float Width = 520f, Height = 660f, MetersPerPixel = 0.0015f;

        /// <summary>일시정지 메뉴를 열 수 있는지 판단할 때 대기 공간 쪽이 보는 값 (튜토리얼 시작 창 등에서 막는다)</summary>
        public static bool Blocked { get; set; }

        GameFlow gameFlow;
        LobbyMenu lobby;
        PlayerBoarding boarding;
        InputAction menuAction;
        Canvas canvas;
        CanvasGroup group;
        TMP_Text status;
        LobbyButton saveButton;
        bool builtForTutorial;
        bool pending;              // 블링크가 끝나면 멈춘다
        float savedTimeScale = 1f;

        // 어둡게 하는 막: 머리를 감싸는 안쪽이 보이는 구
        Transform dimSphere;
        Material dimMaterial;
        float dim;                 // 0~1
        bool dimTarget;

        readonly List<Behaviour> blocked = new List<Behaviour>();

        public bool IsOpen => GamePause.IsPaused;

        void Awake()
        {
            gameFlow = FindAnyObjectByType<GameFlow>();
            lobby = GetComponent<LobbyMenu>();
            if (lobby == null) lobby = FindAnyObjectByType<LobbyMenu>();
            menuAction = new InputAction("PauseMenu", InputActionType.Button);
            menuAction.AddBinding("<XRController>{LeftHand}/{MenuButton}");
            menuAction.AddBinding("<XRController>{LeftHand}/menu");
            menuAction.AddBinding("<Keyboard>/f10");
            GamePause.ForceResume();   // 씬을 다시 불러온 경우 (타이틀로) 멈춤이 남지 않게
        }

        void OnEnable()
        {
            menuAction.performed += OnMenuPressed;
            menuAction.Enable();
        }

        void OnDisable()
        {
            menuAction.performed -= OnMenuPressed;
            menuAction.Disable();
            if (GamePause.IsPaused) Resume();
        }

        void OnDestroy()
        {
            menuAction?.Dispose();
            if (dimMaterial != null) Destroy(dimMaterial);
        }

        void OnMenuPressed(InputAction.CallbackContext _)
        {
            if (GamePause.IsPaused)
            {
                // 확인 창이 떠 있으면 확인 창만 닫는다 (아니오)
                if (ConfirmDialog.IsOpen) { ConfirmDialog.Dismiss(); return; }
                Resume();
                return;
            }
            if (!CanPause) return;
            if (boarding == null) boarding = FindAnyObjectByType<PlayerBoarding>();
            if (boarding != null && boarding.IsTransitioning) { pending = true; return; }   // 블링크가 끝나는 대로
            Pause();
        }

        /// <summary>지금 일시정지할 수 있는지: 대국(튜토리얼 포함)이 진행 중이고 메뉴 화면이 떠 있지 않을 때</summary>
        bool CanPause => gameFlow != null && gameFlow.IsGameStarted && !gameFlow.IsGameOver
                         && !LobbyMenu.IsShowing && !Blocked && !LobbyPieces.IsArriving && !LobbyEnvironment.IsTransitioning;

        void Update()
        {
            if (pending)
            {
                if (!CanPause) pending = false;
                else if (boarding == null || !boarding.IsTransitioning) { pending = false; Pause(); }
            }
            UpdateDim();
        }

        // ───────────────────────── 열기·닫기 ─────────────────────────

        public void Pause()
        {
            if (GamePause.IsPaused) return;
            bool tutorial = TutorialDirector.IsRunning;
            if (canvas == null || builtForTutorial != tutorial) Build(tutorial);

            ConfirmDialog.Dismiss();   // 보드 밖 기권 확인 등은 닫는다 (다시 나가면 또 뜬다)
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            GamePause.Set(true);
            Sound.Duck("pause", true);   // 대국 BGM을 작게 (기획 #9)
            BlockWorldInput();
            dimTarget = true;

            status.text = "";
            if (saveButton != null) saveButton.Interactable = GameSaver.CanSave;
            group.interactable = true;
            MenuUi.PlaceInFront(canvas.transform, Camera.main != null ? Camera.main.transform : null, distance, 0f);
            canvas.gameObject.SetActive(true);
            Debug.Log("[WizardChess 일시정지] 멈춤" + (tutorial ? " (튜토리얼)" : ""));
        }

        public void Resume()
        {
            if (!GamePause.IsPaused) return;
            ConfirmDialog.Dismiss();
            if (canvas != null) canvas.gameObject.SetActive(false);
            Time.timeScale = savedTimeScale;
            GamePause.Set(false);
            Sound.Duck("pause", false);
            RestoreWorldInput();
            dimTarget = false;
            Debug.Log("[WizardChess 일시정지] 재개");
        }

        // ───────────────────────── 버튼 ─────────────────────────

        void OnSave()
        {
            bool ok = GameSaver.SaveNow();
            status.text = ok ? "저장했습니다" : "저장할 판이 없습니다";
            // 안내 바에도 띄운다 (기획 #7). 일시정지 중에는 시간이 멈춰 있어 재개한 뒤 잠깐 보인다
            if (ok) FindAnyObjectByType<PlayerBoarding>()?.Hint?.Show("저장했습니다", 1.5f, HintStyle.Default);
        }

        void OnResign()
        {
            group.interactable = false;
            ConfirmDialog.Show("기권하시겠습니까?\n패배로 끝납니다", "기권", "취소", true,
                () =>
                {
                    Resume();
                    if (gameFlow != null) gameFlow.Resign();
                },
                () => { if (group != null) group.interactable = true; },
                canvas.transform);
        }

        void OnToTitle()
        {
            // 지금 판을 자동으로 저장하고 확인 창 없이 대기 공간으로 (기획 #4). 튜토리얼은 저장하지 않는다
            if (!TutorialDirector.IsRunning) GameSaver.SaveNow();
            Resume();
            if (lobby != null) lobby.ReturnToTitle();
        }

        void OnSkipTutorial()
        {
            Resume();
            var tutorial = FindAnyObjectByType<TutorialDirector>();
            if (tutorial != null) tutorial.Skip();
        }

        // ───────────────────────── 입력 막기 ─────────────────────────

        // 멈춘 동안 실제 보드 칸·기물과 다른 화면(지휘 패널 등)은 포인터를 받지 않는다. 우리가 끈 것만 기억했다가 되돌린다
        void BlockWorldInput()
        {
            blocked.Clear();
            foreach (var it in FindObjectsByType<XRBaseInteractable>(FindObjectsSortMode.None))
            {
                if (!it.enabled) continue;
                it.enabled = false;
                blocked.Add(it);
            }
            // 다른 화면의 레이 받기(일반·XR·지휘 패널의 휜 캔버스 등)를 모두 끈다
            foreach (var r in FindObjectsByType<UnityEngine.EventSystems.BaseRaycaster>(FindObjectsSortMode.None))
                Block(r);
        }

        void Block(Behaviour raycaster)
        {
            if (!raycaster.enabled || raycaster.transform.IsChildOf(canvas.transform)) return;
            var dialog = ConfirmDialog.CurrentCanvas;
            if (dialog != null && raycaster.transform.IsChildOf(dialog.transform)) return;
            raycaster.enabled = false;
            blocked.Add(raycaster);
        }

        void RestoreWorldInput()
        {
            foreach (var b in blocked) if (b != null) b.enabled = true;
            blocked.Clear();
        }

        // ───────────────────────── 어둡게 ─────────────────────────

        void UpdateDim()
        {
            float target = dimTarget ? 1f : 0f;
            if (Mathf.Approximately(dim, target) && (dimSphere == null || dimSphere.gameObject.activeSelf == dimTarget)) return;
            dim = Mathf.MoveTowards(dim, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, dimSeconds));
            if (dimSphere == null) BuildDim();
            if (dimSphere == null) return;
            dimSphere.gameObject.SetActive(dim > 0f);
            var c = new Color(0f, 0f, 0f, dim * dimAlpha);
            if (dimMaterial.HasProperty("_BaseColor")) dimMaterial.SetColor("_BaseColor", c);
            if (dimMaterial.HasProperty("_Color")) dimMaterial.SetColor("_Color", c);
        }

        void LateUpdate()
        {
            // 머리를 따라 자리만 옮긴다 (모양이 고른 구라 돌려도 보이는 것이 같다 — 멀미 없음)
            if (dimSphere != null && dimSphere.gameObject.activeSelf && Camera.main != null)
                dimSphere.position = Camera.main.transform.position;
        }

        void BuildDim()
        {
            var template = Resources.Load<Material>("WizardChess/PlayerFade");
            if (template == null) return;   // 없으면 어둡게 하지 않는다 (블링크 페이드와 같은 재질)
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "PauseDim";
            Destroy(go.GetComponent<Collider>());   // 포인터 레이가 맞지 않게
            // 안쪽에서 보이도록 면을 뒤집는다
            var mf = go.GetComponent<MeshFilter>();
            var mesh = Instantiate(mf.sharedMesh);
            var tris = mesh.triangles;
            for (int i = 0; i < tris.Length; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
            mesh.triangles = tris;
            mf.sharedMesh = mesh;
            go.transform.localScale = Vector3.one * 1.2f;   // 반지름 0.6m: 손·무기는 안쪽이라 어두워지지 않는다
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            dimMaterial = new Material(template) { name = "PauseDim" };
            dimMaterial.renderQueue = 2999;   // 불투명 물체 뒤, 메뉴(3100)보다 먼저
            r.sharedMaterial = dimMaterial;
            dimSphere = go.transform;
            go.SetActive(false);
        }

        // ───────────────────────── 만들기 ─────────────────────────

        void Build(bool tutorial)
        {
            if (canvas != null) Destroy(canvas.gameObject);
            builtForTutorial = tutorial;
            saveButton = null;
            canvas = MenuUi.CreateCanvas("PauseMenuCanvas", transform, Width, Height, MetersPerPixel, 150);
            var rect = (RectTransform)canvas.transform;
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            MenuUi.NewPaper("Paper", rect, 0f, 0f, Width, Height);

            var title = MenuUi.NewText("Title", rect, 44f, true, MenuUi.Ink);
            title.text = tutorial ? "튜토리얼 일시정지" : "일시정지";
            MenuUi.Place(title.rectTransform, 0f, 50f, Width - 100f, 60f);

            const float w = 340f, h = 78f, gap = 98f;
            float top = 140f;
            if (tutorial)
            {
                MenuUi.NewButton("Resume", rect, "재개", 0f, top, w, h, Resume);
                MenuUi.NewButton("SkipTutorial", rect, "튜토리얼 건너뛰기", 0f, top + gap, w, h, OnSkipTutorial);
                MenuUi.NewButton("ToTitle", rect, "타이틀로", 0f, top + gap * 2f, w, h, OnToTitle);
            }
            else
            {
                MenuUi.NewButton("Resume", rect, "재개", 0f, top, w, h, Resume);
                saveButton = MenuUi.NewButton("Save", rect, "저장", 0f, top + gap, w, h, OnSave);
                MenuUi.NewButton("Resign", rect, "기권", 0f, top + gap * 2f, w, h, OnResign);
                MenuUi.NewButton("ToTitle", rect, "타이틀로", 0f, top + gap * 3f, w, h, OnToTitle);
            }

            status = MenuUi.NewText("Status", rect, 28f, true, new Color(0.35f, 0.22f, 0.08f));
            MenuUi.Place(status.rectTransform, 0f, Height - 120f, Width - 80f, 40f);
            var hint = MenuUi.NewText("Hint", rect, 22f, false, new Color(0.35f, 0.25f, 0.15f, 0.85f));
            hint.text = "왼손 메뉴 버튼: 재개";
            MenuUi.Place(hint.rectTransform, 0f, Height - 76f, Width - 80f, 30f);

            MenuUi.DrawOnTop(canvas.transform);
            canvas.gameObject.SetActive(false);
        }
    }
}
