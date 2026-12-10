using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using WizardChess.AI;
using WizardChess.Audio;
using WizardChess.Core;
using WizardChess.Player;
using WizardChess.UI;

namespace WizardChess.Lobby
{
    /// <summary>
    /// 대기 공간의 메뉴: 타이틀(새 게임 · 이어하기 · 종료)과 대국 설정(난이도 · 진영 · 시작). 기획 #1·#4·#7.
    /// </summary>
    /// <remarks>
    /// <para>대국 씬(ChessScene) 안에 있다. Play하면 판은 비어 있고 기물이 홀 위를 떠다니며(LobbyPieces), 정면 약 2m 눈높이에 메뉴가 뜬다.
    /// 시작을 누르면 난이도를 AI에 넣고 <see cref="GameFlow.StartNewGame"/>을 부른다. 기물이 내려앉은 뒤 탑승 기물 고르기로 넘어간다.</para>
    /// <para>메뉴는 뜰 때 정면에 놓이고 그 뒤로는 움직이지 않는다(방에 고정). 화면이 바뀔 때는 버튼 묶음만 바뀐다.</para>
    /// <para>GameFlow의 Start Game On Play가 켜져 있거나 개발자 도구가 먼저 판을 시작했으면 대기 공간을 띄우지 않는다.</para>
    /// <para>이어하기: 대국 저장(<see cref="GameSave"/>)이 있을 때만 누를 수 있다. 저장된 자리로 기물이 내려앉고, 탈 기물을 고른 뒤 내 턴부터 (기획 #7).
    /// 저장이 있는데 새 게임을 고르면 "저장된 대국이 사라집니다" 확인 창을 띄운다.</para>
    /// <para>튜토리얼을 마치지 않은 채 새 게임을 고르면 "튜토리얼부터 해 볼까요?"(시작 · 건너뛰기). 대국 설정의 튜토리얼 버튼으로 언제든 다시 한다.</para>
    /// <para>같은 오브젝트에 일시정지 메뉴(<see cref="PauseMenu"/>), 저장 시점(<see cref="GameSaver"/>), 튜토리얼(<see cref="TutorialDirector"/>)을 붙인다 (씬 파일을 고치지 않게 코드로).</para>
    /// </remarks>
    public class LobbyMenu : MonoBehaviour
    {
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;
        [SerializeField] LobbyPieces pieces;
        [SerializeField] LobbyEnvironment environment;

        [Tooltip("발표용 빌드: 초심자·중급·고급이 처음부터 열려 있고 마스터만 잠겨 있다 (기획 #7)")]
        [SerializeField] bool demoBuild;

        [Header("배치 (기획 #4)")]
        [Tooltip("머리에서 메뉴까지 거리 (m)")]
        [SerializeField] float distance = 2f;
        [Tooltip("캔버스 1픽셀의 크기 (m). 0.002면 2m에서 버튼 글자 30px ≈ 6cm (약 1.8°)")]
        [SerializeField] float metersPerPixel = 0.002f;
        [Tooltip("메뉴 가운데가 눈높이보다 이만큼(m) 아래")]
        [SerializeField] float belowEye = 0.15f;

        [Header("색")]
        [SerializeField] Color logoColor = new Color(1f, 0.84f, 0.45f);
        [Tooltip("타이틀 로고 그림 (비우면 글자 로고). 메뉴 \"WizardChess/타이틀: 대기 공간 연결\"이 넣는다")]
        [SerializeField] Sprite logoSprite;
        [Tooltip("로고 너비 (픽셀, 1px = metersPerPixel m → 기본 0.002면 470px = 0.94m). Play 중에도 바로 바뀐다. 아래끝은 버튼 위에 고정")]
        [SerializeField, Range(150f, 900f)] float logoWidth = 500f;
        [Tooltip("로고를 기본 자리(버튼 바로 위)에서 위로 올리는 거리 (픽셀). Play 중에도 바로 바뀐다")]
        [SerializeField, Range(-100f, 400f)] float logoRaise = 60f;
        [Header("결과 화면")]
        [Tooltip("대국이 끝나고 결과 화면이 뜨기까지 (초). 체크메이트 연출을 먼저 보여 준다")]
        [SerializeField] float resultDelay = 2.5f;
        [Tooltip("결과 화면을 머리 앞 몇 m에 띄울지. 탑승 중에는 큰 기물 사이라 메뉴보다 가깝게")]
        [SerializeField] float resultDistance = 1.5f;
        [Header("잠긴 난이도 카드")]
        [Tooltip("자물쇠 아이콘 크기 (픽셀, 카드 높이 190). Play 중에도 바로 바뀐다")]
        [SerializeField, Range(20f, 190f)] float lockSize = 90f;
        [Tooltip("자물쇠 진하기 (0 = 투명, 1 = 흰색 그대로)")]
        [SerializeField, Range(0f, 1f)] float lockAlpha = 0.3f;
        [Tooltip("로고가 둥둥 뜨는 폭 (픽셀, 1px = metersPerPixel m)과 한 번 오르내리는 시간 (초)")]
        [SerializeField] float logoBob = 14f;
        [SerializeField] float logoBobPeriod = 8f;
        [SerializeField] Color borderIdle = new Color(0.36f, 0.22f, 0.1f, 0.9f);

        /// <summary>대기 공간 메뉴가 떠 있는지 (지휘 패널 등은 이때 입력을 받지 않는다)</summary>
        public static bool IsShowing { get; private set; }
        /// <summary>대기 공간에서 시작한 판의 난이도 (해금 기록용)</summary>
        public static Difficulty CurrentDifficulty { get; private set; }
        /// <summary>씬을 다시 불러온 뒤 타이틀 대신 대국 설정을 이 난이도로 띄운다 (튜토리얼을 마치거나 건너뛸 때, 결과 화면의 난이도 선택)</summary>
        public static Difficulty? OpenSetupOnLoad { get; set; }
        /// <summary>씬을 다시 불러온 뒤 메뉴 없이 바로 이 난이도·진영으로 새 판을 시작한다 (결과 화면의 재대결)</summary>
        static (Difficulty difficulty, PieceColor color)? rematchOnLoad;
        /// <summary>대국 설정에서 마지막으로 고른 진영 (씬을 다시 불러와도 그대로)</summary>
        static Side lastSide = Side.White;

        enum Side { White, Black, Random }

        const float Width = 1000f, Height = 760f;
        const float BigTitle = 96f, ScreenTitle = 40f, ButtonText = 30f, Body = 24f, Small = 18f;

        Canvas canvas;
        CanvasGroup titleGroup, setupGroup, resultGroup;
        TMP_Text resultTitle, resultDetail, resultUnlock;
        LobbyButton levelButton;
        Difficulty? lastOpened;   // 방금 열린 난이도 (결과 화면의 난이도 선택이 그 단계를 골라 둔다)
        LobbyButton continueButton, tutorialButton, startButton;
        readonly LobbyButton[] cards = new LobbyButton[DifficultyInfo.Count];
        readonly Image[] cardLocks = new Image[DifficultyInfo.Count];
        readonly TMP_Text[] cardNames = new TMP_Text[DifficultyInfo.Count];
        readonly LobbyButton[] sides = new LobbyButton[3];
        Sprite roundedSprite;
        UiTheme theme;
        Difficulty chosen = Difficulty.Easy;
        Side chosenSide = Side.White;
        bool startedFromLobby;
        Coroutine fade;

        void Awake()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (pieces == null) pieces = FindAnyObjectByType<LobbyPieces>();
            GameProgress.DemoBuild = demoBuild;
            // 일시정지 메뉴·저장·튜토리얼 (기획 #1·#4·#7). 씬 파일을 고치지 않도록 여기서 붙인다
            if (GetComponent<GameSaver>() == null) gameObject.AddComponent<GameSaver>();
            if (GetComponent<PauseMenu>() == null) gameObject.AddComponent<PauseMenu>();
            if (GetComponent<TutorialDirector>() == null) gameObject.AddComponent<TutorialDirector>();
        }

        void OnEnable()
        {
            if (gameFlow != null) gameFlow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            if (gameFlow != null) gameFlow.OnGameOver -= HandleGameOver;
            IsShowing = false;
        }

        IEnumerator Start()
        {
            if (gameFlow == null) yield break;
            yield return null;   // 다른 Start(개발자 도구의 판 교체 등)가 먼저 판을 시작했는지 본다
            if (gameFlow.IsGameStarted)
            {
                Debug.Log("[WizardChess 대기 공간] 판이 이미 시작돼 대기 공간을 띄우지 않습니다 (GameFlow의 Start Game On Play 확인)");
                yield break;
            }
            yield return ShowLobby();
        }

        // ───────────────────────── 대기 공간 ─────────────────────────

        IEnumerator ShowLobby()
        {
            IsShowing = true;
            LockMovement();   // 타이틀에서는 제자리에서 고개만 돌려 둘러본다
            if (boardView != null) boardView.SetStatusVisible(false);

            // 헤드셋 위치가 잡힐 때까지 잠깐 기다린다 (처음 몇 프레임은 머리가 원점에 있다)
            for (int i = 0; i < 10; i++) yield return null;
            Transform head = Camera.main != null ? Camera.main.transform : null;

            // 탑승 쪽(통합 씬)은 대국을 시작할 때 보드를 방에 깐다. 대기 공간에서도 보드와 홀이 보이도록 먼저 한 번 깐다
            var placer = FindAnyObjectByType<RoomBoardPlacer>();
            if (placer != null && !placer.IsPlaced) placer.PlaceInRoom(PieceColor.White, head);

            if (boardView != null)
            {
                var geo = new BoardGeometry(boardView);
                Vector3 center = geo.IsValid ? (geo.SquareTopWorld(0, 0) + geo.SquareTopWorld(7, 7)) * 0.5f : boardView.transform.position;
                if (environment == null) environment = FindAnyObjectByType<LobbyEnvironment>();
                if (environment != null) environment.EnterLobby(center);
                if (pieces != null) pieces.BeginFloating(center);
            }

            if (canvas == null) Build();
            PlaceInFront(head);
            chosenSide = lastSide;
            if (rematchOnLoad.HasValue)
            {
                // 재대결: 메뉴 없이 같은 난이도·진영으로 바로. 떠다니던 기물이 다시 내려앉고 탑승 기물은 다시 고른다 (기획 #1·#4)
                var r = rematchOnLoad.Value;
                rematchOnLoad = null;
                chosen = r.difficulty;
                Debug.Log("[WizardChess 대기 공간] 재대결");
                StartGameWith(r.difficulty, r.color, false);
                yield break;
            }
            if (OpenSetupOnLoad.HasValue)
            {
                // 튜토리얼을 마치거나 건너뛰면 대국 설정으로, 쉬움을 골라 둔다 (기획 #7)
                chosen = OpenSetupOnLoad.Value;
                OpenSetupOnLoad = null;
                ShowPage(setupGroup);
            }
            else ShowPage(titleGroup);
            canvas.gameObject.SetActive(true);
        }

        void PlaceInFront(Transform head) => PlaceInFront(head, distance);

        void PlaceInFront(Transform head, float distance)
        {
            if (head == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 pos = head.position + forward * distance + Vector3.down * belowEye;
            canvas.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward, Vector3.up));
        }

        void ShowPage(CanvasGroup page)
        {
            titleGroup.gameObject.SetActive(page == titleGroup);
            setupGroup.gameObject.SetActive(page == setupGroup);
            resultGroup.gameObject.SetActive(page == resultGroup);
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeIn(page));
            if (page == titleGroup) continueButton.Interactable = GameProgress.HasSavedGame;
            if (page == setupGroup) RefreshSetup();
        }

        IEnumerator FadeIn(CanvasGroup g)
        {
            // 메뉴 화면 내용이 바뀔 때 약 0.15초 페이드 (기획 #4)
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.15f)
            {
                g.alpha = t;
                yield return null;
            }
            g.alpha = 1f;
        }

        // ───────────────────────── 버튼 동작 ─────────────────────────

        void OnNewGame()
        {
            // 대국 저장이 있으면 사라진다고 먼저 묻는다 (기획 #7)
            if (GameProgress.HasSavedGame)
            {
                AskOverLobby("저장된 대국이 사라집니다.\n새 게임을 시작할까요?", "새 게임", "취소", true, () =>
                {
                    GameSave.Delete();
                    continueButton.Interactable = false;
                    NewGameAfterSave();
                });
                return;
            }
            NewGameAfterSave();
        }

        void NewGameAfterSave()
        {
            // 튜토리얼을 마치지 않았으면 권한다. 건너뛰면 바로 대국 설정 (기획 #7)
            if (!GameProgress.TutorialDone)
            {
                AskOverLobby("튜토리얼부터 해 볼까요?", "시작", "건너뛰기", false, StartTutorial, () =>
                {
                    GameProgress.TutorialDone = true;   // 건너뛰어도 다시 묻지 않는다 (대국 설정의 튜토리얼 버튼으로 언제든)
                    OpenSetup();
                });
                return;
            }
            OpenSetup();
        }

        void OpenSetup()
        {
            // 진행 기록 기준으로 가장 높은 열린 단계를 골라 둔다
            chosen = GameProgress.HighestUnlocked;
            ShowPage(setupGroup);
        }

        /// <summary>대기 공간 메뉴 앞에 확인 창을 띄운다. 떠 있는 동안 메뉴 버튼은 누르지 않게 한다</summary>
        void AskOverLobby(string question, string yes, string no, bool danger, System.Action onYes, System.Action onNo = null)
        {
            var page = titleGroup.gameObject.activeSelf ? titleGroup : setupGroup;
            page.interactable = false;
            ConfirmDialog.Show(question, yes, no, danger,
                () => { page.interactable = true; onYes?.Invoke(); },
                () => { page.interactable = true; onNo?.Invoke(); },
                canvas.transform);
        }

        // ───────────────────────── 이어하기 ─────────────────────────

        void OnContinue()
        {
            var save = GameSave.Load();
            if (save == null)
            {
                continueButton.Interactable = false;
                return;
            }
            PieceColor color = save.PlayerColor;
            ConfigureAi(save.Level);
            CurrentDifficulty = save.Level;
            startedFromLobby = true;
            GameSaver.Active = true;
            GameSaver.CurrentDifficulty = save.Level;
            LeaveLobby();
            Debug.Log("[WizardChess 대기 공간] 이어하기: " + DifficultyInfo.Name(save.Level) + ", " + (color == PieceColor.White ? "백" : "흑")
                      + ", " + save.moves.Count + "수 (" + save.savedAt + " 저장)");

            // 저장된 자리로 기물이 내려앉고, 살아 있는 폰이 아닌 기물 중 하나를 골라 탄 뒤 내 턴부터 (기획 #7)
            if (!gameFlow.ResumeGame(color, save.startFen, save.moves))
            {
                Debug.LogWarning("[WizardChess 대기 공간] 저장된 대국을 이어하지 못해 지웁니다");
                GameSave.Delete();
                GameSaver.Active = false;
                ReturnToTitle();
                return;
            }
            // 상대 턴 연출은 다시 나오지 않는다. 대신 상대의 마지막 수 문장을 안내 바에 보여 준다 (기획 #8)
            System.Action<PieceColor> once = null;
            once = side =>
            {
                if (side != color) return;
                gameFlow.OnTurnStart -= once;
                string line = LastOpponentMoveLine();
                var hint = FindAnyObjectByType<PlayerBoarding>()?.Hint;
                if (line != null && hint != null) hint.Show(line, 3f, HintStyle.Default);
            };
            gameFlow.OnTurnStart += once;
        }

        /// <summary>"상대: Knight to F6." 마지막 수가 상대 수가 아니면 null</summary>
        string LastOpponentMoveLine()
        {
            var moves = gameFlow.PlayedMoves;
            if (moves.Count == 0) return null;
            Board before = gameFlow.GetBoardBeforeLastMove();
            if (before == null || before.SideToMove == gameFlow.PlayerColor) return null;
            return "상대: " + WizardChess.Command.VoiceLines.Full(before, moves[moves.Count - 1]);
        }

        // ───────────────────────── 튜토리얼 ─────────────────────────

        void StartTutorial()
        {
            var tutorial = GetComponent<TutorialDirector>();
            if (tutorial == null) return;
            startedFromLobby = false;   // 해금·결과 화면에 세지 않는다
            GameSaver.Active = false;
            LeaveLobby();
            tutorial.Begin();
        }

        void ConfigureAi(Difficulty d)
        {
            var ai = gameFlow.GetComponent<StockfishAI>();
            if (ai == null) ai = FindAnyObjectByType<StockfishAI>();
            if (ai != null) ai.Configure(DifficultyInfo.Strength(d));
            else Debug.LogWarning("[WizardChess 대기 공간] StockfishAI가 없어 난이도를 적용하지 못했습니다 (무작위 AI로 둡니다)");
        }

        /// <summary>메뉴를 닫고 대국 공간으로: 가짜 판이 꺼지고 던전이 지어진다</summary>
        void LeaveLobby()
        {
            ConfirmDialog.Dismiss();
            canvas.gameObject.SetActive(false);
            IsShowing = false;
            StartCoroutine(ShowStatusAfterTransition());   // 홀이 다 지어진 뒤에 차례 배너 (기둥·천장 자리 맞추기도 그때)
            UnlockMovement();   // 대국에서는 원래대로 (탑승 씬은 PlayerBoarding이 다시 잠근다)
            if (environment != null) environment.ExitLobby();
        }

        void OnQuit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnChooseDifficulty(Difficulty d)
        {
            if (!GameProgress.IsUnlocked(d)) return;
            chosen = d;
            RefreshSetup();
        }

        void OnChooseSide(Side s)
        {
            chosenSide = s;
            lastSide = s;
            RefreshSetup();
        }

        void OnStart()
        {
            if (!GameProgress.IsUnlocked(chosen)) return;
            PieceColor color = chosenSide == Side.White ? PieceColor.White
                             : chosenSide == Side.Black ? PieceColor.Black
                             : (Random.value < 0.5f ? PieceColor.White : PieceColor.Black);
            StartGameWith(chosen, color, chosenSide == Side.Random);
        }

        /// <summary>새 판을 시작한다 (대국 설정의 시작, 재대결). announceSide면 랜덤으로 정해진 진영을 알린다</summary>
        void StartGameWith(Difficulty difficulty, PieceColor color, bool announceSide)
        {
            ConfigureAi(difficulty);

            CurrentDifficulty = difficulty;
            startedFromLobby = true;
            // 새 게임을 시작하면 대국 저장은 지워지고, 이 판을 내 턴마다 새로 저장한다 (기획 #7)
            GameSave.Delete();
            GameSaver.Active = true;
            GameSaver.CurrentDifficulty = difficulty;
            Debug.Log("[WizardChess 대기 공간] 대국 시작: " + DifficultyInfo.Name(difficulty) + ", " + (color == PieceColor.White ? "백" : "흑")
                      + (announceSide ? " (랜덤)" : ""));

            LeaveLobby();
            if (!gameFlow.StartNewGame(color)) return;
            // 진영이 랜덤이면 정해진 진영을 알린다 (기획 #4)
            if (announceSide)
            {
                var hint = FindAnyObjectByType<PlayerBoarding>()?.Hint;
                if (hint != null) hint.Show(color == PieceColor.White ? "당신은 백입니다" : "당신은 흑입니다", 2.5f, HintStyle.Default);
            }
        }

        IEnumerator ShowStatusAfterTransition()
        {
            yield return null;
            while (LobbyEnvironment.IsTransitioning) yield return null;
            if (boardView != null) boardView.SetStatusVisible(true);
        }

        // ───────────────────────── 이동 막기 ─────────────────────────

        readonly System.Collections.Generic.List<Behaviour> lockedProviders = new System.Collections.Generic.List<Behaviour>();
        readonly System.Collections.Generic.List<GameObject> hiddenTeleportRays = new System.Collections.Generic.List<GameObject>();

        /// <summary>걷기·순간이동·회전을 끈다 (머리 추적은 그대로라 둘러보기는 된다). 우리가 끈 것만 기억해 두었다가 되돌린다</summary>
        void LockMovement()
        {
            foreach (var p in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(FindObjectsSortMode.None))
            {
                if (!p.enabled) continue;
                p.enabled = false;
                lockedProviders.Add(p);
            }
            // 텔레포트 레이도 숨긴다 (스타터 리그의 "Teleport Interactor")
            foreach (var ray in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(FindObjectsSortMode.None))
            {
                if (!ray.name.Contains("Teleport") || !ray.gameObject.activeSelf) continue;
                ray.gameObject.SetActive(false);
                hiddenTeleportRays.Add(ray.gameObject);
            }
        }

        void UnlockMovement()
        {
            foreach (var p in lockedProviders) if (p != null) p.enabled = true;
            foreach (var g in hiddenTeleportRays) if (g != null) g.SetActive(true);
            lockedProviders.Clear();
            hiddenTeleportRays.Clear();
        }

        void HandleGameOver(GameResult result)
        {
            if (TutorialDirector.IsRunning) return;   // 튜토리얼은 결과 화면 없이 대국 설정으로 (TutorialDirector)
            bool won = (result == GameResult.WhiteWins && gameFlow.PlayerColor == PieceColor.White)
                    || (result == GameResult.BlackWins && gameFlow.PlayerColor == PieceColor.Black);
            bool draw = result == GameResult.Draw;

            // 이긴 판만 해금으로 친다 (진 판, 기권, 무승부는 아님)
            string unlock = null;
            lastOpened = null;
            if (won && startedFromLobby)
            {
                Difficulty? opened = GameProgress.RecordWin(CurrentDifficulty);
                lastOpened = opened;
                unlock = opened.HasValue ? WithSubject(DifficultyInfo.Name(opened.Value)) + " 열렸습니다"
                       : CurrentDifficulty == Difficulty.Master ? "모든 단계를 이겼습니다" : null;
                Debug.Log("[WizardChess 대기 공간] 승리 기록: " + DifficultyInfo.Name(CurrentDifficulty) + (unlock != null ? " → " + unlock : ""));
            }

            string title = won ? "승리" : draw ? "무승부" : "패배";
            string detail = BoardView.EndReasonText(gameFlow.EndReason);
            if (startedFromLobby) detail = "난이도: " + DifficultyInfo.Name(CurrentDifficulty) + "\n" + detail;
            if (resultRoutine != null) StopCoroutine(resultRoutine);
            resultRoutine = StartCoroutine(ShowResult(title, detail, unlock));
        }

        Coroutine resultRoutine;

        // 결과 화면: 잠깐 판을 보여 준 뒤 머리 앞에 띄운다. 재대결·난이도 선택·타이틀로 모두 씬을 다시 불러 대기 공간부터 (재대결은 메뉴 없이 바로 시작)
        IEnumerator ShowResult(string title, string detail, string unlock)
        {
            yield return new WaitForSeconds(resultDelay);
            if (canvas == null) Build();
            resultTitle.text = title;
            resultDetail.text = detail;
            resultUnlock.text = unlock ?? "";
            // 새 단계가 열렸으면 난이도 선택 버튼을 강조해 바로 새 단계로 가도록 이끈다 (기획 #7)
            levelButton.Selected = lastOpened.HasValue;
            IsShowing = true;   // 지휘 패널 입력을 막는다 (다시 열리지 않는다)
            // 열려 있던 지휘 패널은 결과 화면과 겹치므로 닫는다
            var panel = FindAnyObjectByType<WizardChess.Command.CommandPanel>();
            if (panel != null && panel.IsOpen) panel.Close();
            PlaceInFront(Camera.main != null ? Camera.main.transform : null, resultDistance);
            DrawOnTop(resultGroup.transform);
            StopPieceRays();
            ShowPage(resultGroup);
            canvas.gameObject.SetActive(true);
            Debug.Log("[WizardChess 대기 공간] 결과 화면: " + title + " (" + detail + ")" + (unlock != null ? " / " + unlock : ""));
        }

        bool drawnOnTop;

        // 탑승 중에는 큰 기물들 사이에 서 있어 결과 화면이 기물에 가릴 수 있다.
        // 지휘 패널처럼 깊이 검사를 끈 재질로 바꿔 늘 기물 위에 그린다.
        void DrawOnTop(Transform root)
        {
            if (drawnOnTop) return;
            drawnOnTop = true;
            Material image = null;
            var texts = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_Text t)
                {
                    var src = t.fontSharedMaterial;
                    if (src == null) continue;
                    if (!texts.TryGetValue(src, out var m)) texts[src] = m = AlwaysOnTop(src);
                    t.fontSharedMaterial = m;
                }
                else
                {
                    if (image == null) image = AlwaysOnTop(Graphic.defaultGraphicMaterial);
                    g.material = image;
                }
            }
        }

        static Material AlwaysOnTop(Material source)
        {
            var m = new Material(source) { name = source.name + " (Always On Top)" };
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            return m;
        }

        // 대국이 끝나면 기물을 누를 일이 없다. 기물 충돌체가 레이를 먼저 받아 버튼이 안 눌리지 않게 끈다
        void StopPieceRays()
        {
            if (boardView == null) return;
            foreach (var c in boardView.GetComponentsInChildren<Collider>())
                if (!c.name.StartsWith("Square_")) c.enabled = false;
        }

        bool returning;

        /// <summary>타이틀로: 화면을 어둡게 한 뒤 지금 씬을 다시 불러온다. 판·탑승·던전·조명이 모두 처음 상태가 되고 대기 공간이 다시 뜬다</summary>
        public void ReturnToTitle()
        {
            if (returning) return;
            returning = true;
            StartCoroutine(ReturnToTitleRoutine());
        }

        IEnumerator ReturnToTitleRoutine()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                var fader = cam.GetComponent<ScreenFader>();
                if (fader == null) fader = cam.gameObject.AddComponent<ScreenFader>();
                yield return fader.FadeOut(0.5f);
            }
            Debug.Log("[WizardChess 대기 공간] 타이틀로 돌아갑니다 (씬 다시 불러오기)");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // 에디터에서는 빌드 목록에 없는 씬(Test_Integration 등)도 그대로 다시 불러온다
            if (scene.buildIndex < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
                    new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                yield break;
            }
#endif
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene.buildIndex);
        }

        /// <summary>받침이 있으면 "이", 없으면 "가" (예: 고급이, 마스터가)</summary>
        static string WithSubject(string word)
        {
            char last = word[word.Length - 1];
            bool batchim = last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
            return word + (batchim ? "이" : "가");
        }

        void RefreshSetup()
        {
            if (!GameProgress.IsUnlocked(chosen)) chosen = GameProgress.HighestUnlocked;
            for (int i = 0; i < cards.Length; i++)
            {
                var d = (Difficulty)i;
                bool open = GameProgress.IsUnlocked(d);
                cards[i].Interactable = open;
                cards[i].Selected = open && d == chosen;
                // 잠긴 카드: 이름 위에 반투명 자물쇠. 이름은 회색 카드 위에서도 읽히게 조금만 옅게
                cardLocks[i].gameObject.SetActive(!open);
                cardNames[i].canvasRenderer.SetAlpha(open ? 1f : LockedNameAlpha);
            }
            for (int i = 0; i < sides.Length; i++) sides[i].Selected = (Side)i == chosenSide;
            tutorialButton.Interactable = true;   // 튜토리얼은 언제든 다시 할 수 있다 (기획 #7)
        }

        // ───────────────────────── UI 만들기 ─────────────────────────

        RectTransform logoFloat;
        Vector3 logoRest;
        const float LogoBottom = 225f;   // 로고 아래끝 (캔버스 위에서 px). 첫 버튼(250)보다 조금 위

        void ApplyLogoSize(RectTransform holder)
        {
            float h = logoWidth * logoSprite.rect.height / logoSprite.rect.width;
            holder.sizeDelta = new Vector2(logoWidth, h);
            logoRest = new Vector3(0f, -(LogoBottom - logoRaise), 0f);
        }

        // 로고가 공중에 둥둥: 위아래로 천천히 오르내리고, 살짝 기울었다 돌아오며, 앞뒤로 조금 다가온다
        void ApplyLockLook()
        {
            foreach (var l in cardLocks)
            {
                if (l == null) continue;
                l.rectTransform.sizeDelta = new Vector2(lockSize, lockSize);
                l.rectTransform.anchoredPosition = Vector2.zero;
                l.color = new Color(1f, 1f, 1f, lockAlpha);
            }
        }

        void Update()
        {
            ApplyLockLook();   // 인스펙터에서 바꾼 자물쇠 크기·진하기를 Play 중에도 바로
            if (logoFloat == null || !logoFloat.gameObject.activeInHierarchy) return;
            ApplyLogoSize(logoFloat);   // 인스펙터에서 바꾼 크기를 Play 중에도 바로
            float t = Time.time * (2f * Mathf.PI / Mathf.Max(0.1f, logoBobPeriod));
            logoFloat.anchoredPosition3D = logoRest + new Vector3(
                Mathf.Sin(t * 0.5f) * logoBob * 0.25f,
                Mathf.Sin(t) * logoBob,
                -40f + Mathf.Sin(t * 0.73f) * logoBob * 0.8f);   // 캔버스보다 조금 앞에 떠 있다
            logoFloat.localRotation = Quaternion.Euler(
                Mathf.Sin(t * 0.61f + 1f) * 3f,
                Mathf.Sin(t * 0.47f) * 5f,
                Mathf.Sin(t * 0.83f + 2f) * 1.5f);
        }

        void Build()
        {
            theme = UiTheme.Load();
            roundedSprite = MakeRoundedSprite(96, 48f);

            var go = new GameObject("LobbyMenuCanvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<GraphicRaycaster>();               // 에디터 마우스
            go.AddComponent<TrackedDeviceGraphicRaycaster>();  // XR 레이
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(Width, Height);
            rect.localScale = Vector3.one * metersPerPixel;

            titleGroup = NewGroup("Title", rect);
            setupGroup = NewGroup("Setup", rect);
            BuildTitle((RectTransform)titleGroup.transform);
            BuildSetup((RectTransform)setupGroup.transform);
            resultGroup = NewGroup("Result", rect);
            BuildResult((RectTransform)resultGroup.transform);
            go.SetActive(false);
        }

        // 타이틀: 게임 제목, 그 아래 큰 버튼 세 개 (기획 #4)
        void BuildTitle(RectTransform page)
        {
            if (logoSprite != null)
            {
                // 그림 로고: 버튼 위에 크게, 캔버스 위쪽 밖까지 올라가도 된다 (캔버스는 잘라내지 않는다)
                var holder = new GameObject("LogoFloat", typeof(RectTransform)).GetComponent<RectTransform>();
                holder.SetParent(page, false);
                // 아래끝(피벗)을 버튼 바로 위에 두고 위로 커진다: 크기를 바꿔도 버튼을 덮지 않는다
                holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 1f);
                holder.pivot = new Vector2(0.5f, 0f);
                ApplyLogoSize(holder);
                holder.anchoredPosition3D = logoRest;
                var img = NewImage("Logo", holder, Color.white, logoSprite);
                img.preserveAspect = true;
                img.raycastTarget = false;
                var r = img.rectTransform;
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
                r.offsetMin = r.offsetMax = Vector2.zero;
                logoFloat = holder;
                NewMenuButton("NewGame", page, "새 게임", 0f, 250f, 380f, 84f, OnNewGame);
                continueButton = NewMenuButton("Continue", page, "이어하기", 0f, 354f, 380f, 84f, OnContinue);
                NewMenuButton("Quit", page, "종료", 0f, 458f, 380f, 84f, OnQuit);
                return;
            }

            var logo = NewText("Logo", page, BigTitle, true, logoColor);
            logo.text = "WIZARD CHESS";
            logo.characterSpacing = 6f;
            logo.outlineWidth = 0.12f;
            logo.outlineColor = new Color32(40, 22, 8, 255);
            Place(logo.rectTransform, 0f, 40f, Width, 130f);


            NewMenuButton("NewGame", page, "새 게임", 0f, 250f, 380f, 84f, OnNewGame);
            continueButton = NewMenuButton("Continue", page, "이어하기", 0f, 354f, 380f, 84f, OnContinue);
            NewMenuButton("Quit", page, "종료", 0f, 458f, 380f, 84f, OnQuit);
        }

        // ───────────────────────── 결과 화면 버튼 (기획 #1·#4·#7) ─────────────────────────

        /// <summary>재대결: 같은 난이도·진영으로 다시. 씬을 다시 불러 기물이 다시 내려앉고 탑승 기물은 다시 고른다</summary>
        void OnRematch()
        {
            if (returning) return;
            rematchOnLoad = (CurrentDifficulty, gameFlow.PlayerColor);
            ReturnToTitle();
        }

        /// <summary>난이도 선택: 대국 설정으로. 새 단계가 열렸으면 그 단계를 골라 둔다</summary>
        void OnChooseLevel()
        {
            if (returning) return;
            OpenSetupOnLoad = lastOpened ?? CurrentDifficulty;
            ReturnToTitle();
        }

        // 결과: 양피지 위에 승리/패배/무승부, 난이도·끝난 이유, 해금 안내, 재대결·난이도 선택·타이틀로 버튼
        void BuildResult(RectTransform page)
        {
            const float w = 640f, h = 560f, top = 100f;
            if (theme != null && theme.scrollSprite != null)
            {
                var paper = NewImage("Paper", page, Color.white, theme.scrollSprite);
                paper.type = Image.Type.Sliced;
                paper.pixelsPerUnitMultiplier = theme.scrollSprite.rect.height / (h * 1.1f);
                Place(paper.rectTransform, 0f, top, w, h);
            }
            resultTitle = NewText("Title", page, 84f, true, Ink);
            Place(resultTitle.rectTransform, 0f, top + 50f, w - 120f, 110f);
            // 두 줄: "난이도: 초심자" / 끝난 이유 (예: 기권)
            resultDetail = NewText("Detail", page, 38f, true, Ink);
            resultDetail.lineSpacing = 10f;
            Place(resultDetail.rectTransform, 0f, top + 160f, w - 120f, 100f);
            resultUnlock = NewText("Unlock", page, 32f, true, new Color(0.55f, 0.18f, 0.06f));
            Place(resultUnlock.rectTransform, 0f, top + 262f, w - 120f, 40f);
            // 윗줄: 재대결 · 난이도 선택, 아랫줄: 타이틀로
            NewMenuButton("Rematch", page, "재대결", -130f, top + 320f, 240f, 80f, OnRematch);
            levelButton = NewMenuButton("ChooseLevel", page, "난이도 선택", 130f, top + 320f, 240f, 80f, OnChooseLevel);
            NewMenuButton("ToTitle", page, "타이틀로", 0f, top + 414f, 240f, 80f, ReturnToTitle);
        }

        // 대국 설정: 난이도 카드 한 줄, 진영 버튼 세 개, 맨 아래 시작·튜토리얼 (기획 #4)
        void BuildSetup(RectTransform page)
        {
            var title = NewText("Header", page, ScreenTitle, true, logoColor);
            title.text = "대국 설정";
            title.outlineWidth = 0.1f;
            title.outlineColor = new Color32(40, 22, 8, 255);
            Place(title.rectTransform, 0f, 20f, Width, 56f);

            const float cardW = 226f, cardH = CardH, gap = 20f;
            float x0 = -(cardW + gap) * 1.5f;
            for (int i = 0; i < cards.Length; i++)
            {
                var d = (Difficulty)i;
                var card = NewMenuButton("Card_" + d, page, "", x0 + i * (cardW + gap), 96f, cardW, cardH, () => OnChooseDifficulty(d));
                var face = (RectTransform)card.transform;
                // 자물쇠: 이름 위에 덮인다 (아래에서 맨 마지막 자식으로 옮긴다)
                if (lockSprite == null) lockSprite = MakeLockSprite(128);
                var lockIcon = NewImage("Lock", face, Color.white, lockSprite);   // 흰색 반투명 (크기·진하기는 ApplyLockLook)
                lockIcon.preserveAspect = true;
                lockIcon.rectTransform.anchorMin = lockIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);   // 카드 가운데 기준
                var name = NewText("Name", face, ButtonText + 8f, true, Ink);
                name.text = DifficultyInfo.Name(d);
                Place(name.rectTransform, 0f, cardH * 0.5f - 30f, cardW - 40f, 60f);   // 카드 가운데
                cards[i] = card;
                lockIcon.transform.SetAsLastSibling();   // UI는 뒤 자식이 위에 그려진다
                cardLocks[i] = lockIcon;
                cardNames[i] = name;
                // 이름의 흐림은 RefreshSetup이 직접 정한다 (LobbyButton의 0.45는 잠긴 카드에서 너무 연하다)
                card.Init(card.Button, null, card.transform.Find("Face").GetComponent<Image>(), borderIdle, null);
            }

            var sideLabel = NewText("SideLabel", page, Body, false, logoColor);
            sideLabel.text = "진영";
            Place(sideLabel.rectTransform, 0f, 318f, Width, 34f);
            string[] sideNames = { "백", "흑", "랜덤" };
            for (int i = 0; i < sides.Length; i++)
            {
                var s = (Side)i;
                sides[i] = NewMenuButton("Side_" + s, page, sideNames[i], (i - 1) * 230f, 360f, 210f, 76f, () => OnChooseSide(s));
            }

            startButton = NewMenuButton("Start", page, "시작", 0f, 486f, 360f, 92f, OnStart);
            tutorialButton = NewMenuButton("Tutorial", page, "튜토리얼", 300f, 494f, 200f, 76f, StartTutorial);
            NewMenuButton("Back", page, "타이틀로", -300f, 494f, 200f, 76f, () => ShowPage(titleGroup));
        }

        const float CardH = 190f;

        Color Ink => theme != null ? theme.ink : new Color(0.22f, 0.13f, 0.06f);

        /// <summary>
        /// 양피지 판 모양 버튼 (뒤의 홀 위에서도 글자가 읽히게, 기획 #4). 테두리는 상태에 따라 갈색·노란색.
        /// top은 페이지 위에서부터의 거리(픽셀), x는 가운데 기준.
        /// </summary>
        LobbyButton NewMenuButton(string name, RectTransform parent, string label, float x, float top, float w, float h, System.Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Place(rt, x, top, w, h);

            // 뒤에 덧대는 테두리 판은 두지 않는다: 양피지 그림만 보인다
            Image face;
            if (theme != null && theme.scrollSprite != null)
            {
                face = NewImage("Face", rt, Color.white, theme.scrollSprite);
                face.type = Image.Type.Sliced;
                face.pixelsPerUnitMultiplier = theme.scrollSprite.rect.height / (h * 1.1f);
            }
            else
            {
                face = NewImage("Face", rt, new Color(0.93f, 0.86f, 0.7f), roundedSprite);
                face.type = Image.Type.Sliced;
                face.pixelsPerUnitMultiplier = 48f / 14f;
            }
            Stretch(face.rectTransform, 0f);
            face.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.97f, 0.85f);
            colors.pressedColor = new Color(1f, 0.85f, 0.45f);   // 눌림: 노란색으로 채워짐
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 1f);
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(Sound.Click);
            button.onClick.AddListener(() => onClick());

            var lb = go.AddComponent<LobbyButton>();
            TMP_Text text = null;
            if (!string.IsNullOrEmpty(label))
            {
                text = NewText("Label", rt, ButtonText, true, Ink);
                text.text = label;
                Stretch(text.rectTransform, 0f);
            }
            lb.Init(button, null, face, borderIdle, text != null ? new Graphic[] { text } : null);   // 바탕은 Button 색(회색)이 맡는다
            return lb;
        }

        CanvasGroup NewGroup(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform, 0f);
            return go.AddComponent<CanvasGroup>();
        }

        Image NewImage(string name, RectTransform parent, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        TMP_Text NewText(string name, RectTransform parent, float size, bool bold, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset f = theme != null ? (bold && theme.boldFont != null ? theme.boldFont : theme.font) : null;
            if (f != null) t.font = f;   // 게임 전체 글꼴 (국립박물관문화재단 클래식)
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>가운데에서 x만큼 옆, 위에서 top만큼 아래에 w×h로 놓는다 (픽셀)</summary>
        static void Place(RectTransform rt, float x, float top, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -top);
        }

        static void Stretch(RectTransform rt, float outset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-outset, -outset);
            rt.offsetMax = new Vector2(outset, outset);
        }

        // 9-slice용 둥근 사각형 (테두리·양피지 없을 때의 바탕)
        Sprite lockSprite;
        const float LockedNameAlpha = 0.9f;    // 잠긴 카드 이름 진하기

        /// <summary>자물쇠 아이콘 (흰색, 색은 Image.color로): 둥근 몸통 + 위 고리 + 열쇠 구멍. 거리장으로 그려 가장자리가 부드럽다</summary>
        static Sprite MakeLockSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    // 몸통: 둥근 사각형
                    Vector2 q = new Vector2(Mathf.Abs(p.x - 0.5f) - 0.26f, Mathf.Abs(p.y - 0.33f) - 0.2f);
                    float body = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - 0.06f;
                    // 고리: 위쪽 반원 + 몸통까지 내려오는 두 다리
                    Vector2 c = new Vector2(0.5f, 0.6f);
                    float shackle = p.y >= c.y
                        ? Mathf.Abs((p - c).magnitude - 0.17f) - 0.045f
                        : Mathf.Max(Mathf.Abs(Mathf.Abs(p.x - c.x) - 0.17f) - 0.045f, p.y < 0.45f ? 1f : -1f);
                    float shape = Mathf.Min(body, shackle);
                    // 열쇠 구멍: 동그라미 + 아래로 좁은 홈
                    float hole = Mathf.Min((p - new Vector2(0.5f, 0.37f)).magnitude - 0.055f,
                                           Mathf.Max(Mathf.Abs(p.x - 0.5f) - 0.022f, Mathf.Abs(p.y - 0.29f) - 0.07f));
                    float d = Mathf.Max(shape, -hole) * size;
                    byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite MakeRoundedSprite(int size, float radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    byte a = (byte)(Mathf.Clamp01(0.5f - d) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        // ───────────────────────── 디버그 ─────────────────────────

        /// <summary>개발용: 버튼을 누른 것처럼 (에디터 메뉴 "WizardChess/타이틀: ..."에서 부른다)</summary>
        public void DebugPressNewGame() { if (IsShowing && titleGroup.gameObject.activeSelf) OnNewGame(); }

        /// <summary>개발용: 대국 설정에서 난이도·진영을 고르고 시작을 누른 것처럼</summary>
        public void DebugStart(Difficulty d, PieceColor color)
        {
            if (!IsShowing) return;
            if (!setupGroup.gameObject.activeSelf) ShowPage(setupGroup);
            OnChooseDifficulty(d);
            OnChooseSide(color == PieceColor.White ? Side.White : Side.Black);
            OnStart();
        }

        [ContextMenu("디버그/진행 기록 지우기 (초심자만 열림)")]
        void DebugResetProgress()
        {
            GameProgress.ResetAll();
            Debug.Log("[WizardChess 대기 공간] 진행 기록을 지웠습니다");
            if (setupGroup != null && setupGroup.gameObject.activeSelf) RefreshSetup();
        }

        [ContextMenu("디버그/다음 단계 열기")]
        void DebugUnlockNext()
        {
            var opened = GameProgress.RecordWin(GameProgress.HighestUnlocked);
            Debug.Log("[WizardChess 대기 공간] " + (opened.HasValue ? DifficultyInfo.Name(opened.Value) + " 열림" : "더 열 단계가 없습니다"));
            if (setupGroup != null && setupGroup.gameObject.activeSelf) RefreshSetup();
        }
    }
}
