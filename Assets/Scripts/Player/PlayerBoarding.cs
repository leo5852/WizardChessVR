using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using WizardChess.Audio;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 기물 탑승. 플레이어는 대국 내내 폰이 아닌 아군 기물 하나에 타고 있다(기획 #2 "탑승 규칙").
    /// </summary>
    /// <remarks>
    /// <para><b>룸 스케일</b>: 플레이어는 실제 키 그대로, 보드는 플레이 영역에 맞춰 바닥에 깔린다(RoomBoardPlacer).
    /// 블링크로 자리를 옮길 때는 보드를 옮겨 새 칸이 발밑에 오게 하고, 바라보는 방향은 그대로 둔다(기획 #3·#5).</para>
    /// <para><b>탑승이 바뀌는 경우</b>(기획 #5):
    /// ① 탑승 기물 선택(대국 시작) ② 탑승 교체(내 턴, 지휘 패널 길게 누르기, 턴당 1회 → <see cref="TrySwap"/>)
    /// ③ 다른 기물로 잡기(자동, 개발 1 3단계에서 연결) ④ 갈아타기 선택(내 탑승 기물이 잡혔을 때).
    /// ①④는 실제 보드에서 포인터로 고른다(BoardingInput). 고르는 동안에는 BoardInputAdapter를 잠시 끈다.</para>
    /// <para><b>보드 맞추기</b>: 내 턴 시작에 갈 수 있는 칸 중 플레이 영역 밖 칸이 있으면 방 가운데 표시로 걸어가게 하고,
    /// 도착하면 블링크로 보드를 영역 안으로 다시 맞춘다(기획 #3).</para>
    /// <para>대국 중 스틱 이동·회전·텔레포트·중력·몸 충돌체는 모두 끈다(기획 #6·#10).</para>
    /// </remarks>
    public class PlayerBoarding : MonoBehaviour, IMovePresenter, IGameStartGate
    {
        /// <summary>탑승할 기물을 고르는 이유</summary>
        public enum SelectReason { Initial, Lost }

        // ───────────────────────── 설정 ─────────────────────────

        [Header("연결 (비워두면 씬에서 자동으로 찾음)")]
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;
        [SerializeField] BoardInputAdapter inputAdapter;
        [SerializeField] XROrigin xrOrigin;
        [SerializeField] RoomBoardPlacer placer;
        [SerializeField] FloorMarkers markers;
        [Tooltip("무기를 쥘 손. 비워두면 XR Origin 아래 'Right Controller'")]
        [SerializeField] Transform weaponHand;
        [SerializeField] PlayerHint hint;

        [Header("블링크 (기획 #5: 0.15 + 0.1 + 0.15초)")]
        [SerializeField] float fadeOutTime = 0.15f;
        [SerializeField] float darkHoldTime = 0.1f;
        [SerializeField] float fadeInTime = 0.15f;
        [Tooltip("탑승 기물을 잃을 때 서서히 어두워지는 시간 (기획 #8: 0.5초)")]
        [SerializeField] float lostFadeTime = 0.5f;

        [Header("보드 맞추기")]
        [Tooltip("방 가운데 표시에서 이 거리(m) 안에 들어오면 보드를 맞춘다")]
        [SerializeField] float refitRadius = 0.3f;

        [Header("무기")]
        [SerializeField] PieceWeaponSet weapons = new PieceWeaponSet();
        [Tooltip("임시 도형 무기에 쓸 머티리얼. 비워두면 Resources/WizardChess/BoardPrimitive")]
        [SerializeField] Material defaultWeaponMaterial;

        // ───────────────────────── 상태 ─────────────────────────

        /// <summary>기물에 타고 있는지 (탑승 기물을 잃고 다시 고르기 전에는 false)</summary>
        public bool IsBoarded { get; private set; }
        public int BoardedX { get; private set; } = -1;
        public int BoardedY { get; private set; } = -1;
        public PieceType BoardedType { get; private set; }
        /// <summary>실제 보드에서 탈 기물을 고르는 중인지</summary>
        public bool IsSelecting { get; private set; }
        public SelectReason CurrentSelectReason { get; private set; }
        /// <summary>블링크 등으로 시점을 옮기는 중인지. 이때는 입력을 받지 않는다.</summary>
        public bool IsTransitioning { get; private set; }
        /// <summary>이번 내 턴에 탑승 교체를 이미 썼는지 (턴당 1회)</summary>
        public bool SwapUsedThisTurn { get; private set; }
        /// <summary>보드 맞추기를 안내하는 중인지</summary>
        public bool RefitPending { get; private set; }
        /// <summary>지금 고를 수 있는 탑승 후보 칸</summary>
        public IReadOnlyList<Vector2Int> Candidates => candidates;

        /// <summary>
        /// 대국 시작 때 고르지 않고 바로 탈 칸 (튜토리얼: d4의 퀸으로 고정, 기획 #7). null이면 실제 보드에서 고른다.
        /// </summary>
        public Vector2Int? ForcedInitialSquare { get; set; }

        /// <summary>
        /// 탑승 교체를 더 거를 조건 (튜토리얼: 그 단계에서 탈 기물만). 막을 이유 문구를 돌려주면 막는다. null이면 규칙대로.
        /// </summary>
        public Func<int, int, string> SwapFilter { get; set; }

        /// <summary>OnMoveDecided 시점(연출 전)에 타고 있던 칸. 연출끼리 동시에 돌아서 이 값으로 판단한다.</summary>
        public bool WasBoardedBeforeMove { get; private set; }
        public int PreMoveBoardedX { get; private set; } = -1;
        public int PreMoveBoardedY { get; private set; } = -1;

        public GameFlow Flow => gameFlow;
        public BoardView View => boardView;
        public XROrigin Origin => xrOrigin;
        public RoomBoardPlacer Placer => placer;
        public FloorMarkers Markers => markers;
        public Transform OriginRoot => xrOrigin == null ? null : (xrOrigin.Origin != null ? xrOrigin.Origin.transform : xrOrigin.transform);
        public Transform Head => xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera.transform : null;
        public Transform WeaponHand => weaponHand;
        public PlayerHint Hint => hint;
        public GameObject CurrentWeapon { get; private set; }
        /// <summary>지금 무기의 끝·활 시위 위치</summary>
        public WeaponInstance CurrentWeaponInfo { get; private set; }
        public BoardGeometry Geometry => placer != null ? placer.Geometry : new BoardGeometry(boardView);

        /// <summary>탑승 완료 (처음 탑승, 교체, 갈아타기 모두). 인자는 칸 x, y.</summary>
        public event Action<int, int> Boarded;
        /// <summary>내 탑승 기물이 잡혔다</summary>
        public event Action BoardedPieceLost;
        /// <summary>실제 보드에서 탈 기물 고르기 시작/끝</summary>
        public event Action<SelectReason> SelectionStarted;
        public event Action SelectionEnded;
        /// <summary>탑승 교체 가능 여부가 바뀜 (손목 표시의 교체 아이콘용)</summary>
        public event Action<bool> SwapAvailabilityChanged;

        ScreenFader fader;
        WeaponPointer pointer;
        bool pointerFromHand;   // 지휘 패널이 열려 레이를 손에서 쏘는 중
        GameObject hiddenPiece;
        readonly List<Vector2Int> candidates = new List<Vector2Int>();
        bool adapterDisabledByUs;
        bool locomotionFrozen;

        // ───────────────────────── 초기화 ─────────────────────────

        void Awake()
        {
            ResolveReferences();
            if (GetComponent<OpponentTurnFx>() == null) gameObject.AddComponent<OpponentTurnFx>();   // 상대 턴 연출 (기획 #8)
            if (GetComponent<StickLocomotion>() == null) gameObject.AddComponent<StickLocomotion>();   // 왼손 스틱 이동 (12-14 사용자 요청)
        }

        void OnEnable()
        {
            ResolveReferences();
            RoomBoardPlacer.PlayerShifted += HandlePlayerShifted;
            if (gameFlow == null) return;
            gameFlow.AddPresenter(this);
            gameFlow.AddStartGate(this);
            gameFlow.OnGameStarted += HandleGameStarted;
            gameFlow.OnTurnStart += HandleTurnStart;
            gameFlow.OnMoveDecided += HandleMoveDecided;
            gameFlow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            RoomBoardPlacer.PlayerShifted -= HandlePlayerShifted;
            if (gameFlow == null) return;
            gameFlow.RemovePresenter(this);
            gameFlow.RemoveStartGate(this);
            gameFlow.OnGameStarted -= HandleGameStarted;
            gameFlow.OnTurnStart -= HandleTurnStart;
            gameFlow.OnMoveDecided -= HandleMoveDecided;
            gameFlow.OnGameOver -= HandleGameOver;
            RestoreAdapter();
        }

        void Start()
        {
            FreezeLocomotion();
        }

        void ResolveReferences()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (inputAdapter == null) inputAdapter = FindAnyObjectByType<BoardInputAdapter>();
            if (xrOrigin == null) xrOrigin = FindAnyObjectByType<XROrigin>();
            if (placer == null) placer = GetComponent<RoomBoardPlacer>();
            if (placer == null) placer = gameObject.AddComponent<RoomBoardPlacer>();
            if (markers == null) markers = GetComponent<FloorMarkers>();
            if (markers == null) markers = gameObject.AddComponent<FloorMarkers>();
            if (hint == null) hint = GetComponent<PlayerHint>();
            if (weaponHand == null && xrOrigin != null) weaponHand = BoardGeometry.FindDeepChild(xrOrigin.transform, "Right Controller");
            if (fader == null && Head != null)
            {
                fader = Head.GetComponent<ScreenFader>();
                if (fader == null) fader = Head.gameObject.AddComponent<ScreenFader>();
            }
        }

        /// <summary>
        /// 스틱 이동·회전·텔레포트·중력·점프와 몸 충돌체를 끈다. 보드는 방에 고정되어 실제 걸음과 1:1로 맞물리므로
        /// 스틱으로 움직이면 방과 보드가 어긋난다(기획 #6). 대국 씬에서는 계속 꺼 둔다.
        /// </summary>
        void FreezeLocomotion()
        {
            if (locomotionFrozen) return;
            locomotionFrozen = true;
            foreach (var p in FindObjectsByType<LocomotionProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None)) p.enabled = false;
            foreach (var b in FindObjectsByType<XRBodyTransformer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) b.enabled = false;
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cc.enabled = false;
            // 텔레포트 레이도 숨긴다 (스타터 리그의 "Teleport Interactor")
            foreach (var ray in FindObjectsByType<XRRayInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (ray.name.Contains("Teleport")) ray.gameObject.SetActive(false);
        }

        // ───────────────────────── 공개 API ─────────────────────────

        /// <summary>(x, y)가 내가 탄 기물의 칸인지. 지휘 쪽에서 "직접 이동하세요" 안내를 띄울 때 쓴다.</summary>
        public bool IsBoardedSquare(int x, int y) => IsBoarded && BoardedX == x && BoardedY == y;

        /// <summary>
        /// 실제 보드에서 고른 후보에 탄다 (탑승 기물 선택, 갈아타기 선택). 고르는 중이 아니거나 후보가 아니면 false.
        /// </summary>
        public bool TryBoard(int x, int y)
        {
            if (!IsSelecting || IsTransitioning) return false;
            if (!candidates.Contains(new Vector2Int(x, y)))
            {
                Piece p = gameFlow.GetPiece(x, y);
                if (!p.IsEmpty && p.Color == gameFlow.PlayerColor && p.Type == PieceType.Pawn)
                {
                    ShowHint("폰에는 탈 수 없습니다", 1f, HintStyle.Muted);
                    PlayerHaptics.Error();
                    Sound.Play(SoundIds.Denied);
                }
                return false;
            }
            EndSelection();
            StartCoroutine(BoardRoutine(x, y, false));
            return true;
        }

        /// <summary>탑승 교체를 할 수 없는 이유. 할 수 있으면 null. (지휘 패널의 길게 누르기 판정용)</summary>
        public string WhyCannotSwap(int x, int y)
        {
            if (!IsBoarded || IsSelecting) return "아직 탑승하지 않았습니다";
            if (IsTransitioning) return "시점 이동 중입니다";
            if (!gameFlow.IsPlayerTurn) return "내 차례에만 갈아탈 수 있습니다";
            if (SwapUsedThisTurn) return "이번 턴에는 이미 갈아탔습니다";
            if (IsBoardedSquare(x, y)) return "지금 탄 기물입니다";
            Piece p = gameFlow.GetPiece(x, y);
            if (p.IsEmpty || p.Color != gameFlow.PlayerColor) return "내 기물이 아닙니다";
            if (p.Type == PieceType.Pawn) return "폰에는 탈 수 없습니다";
            return SwapFilter != null ? SwapFilter(x, y) : null;
        }

        /// <summary>탑승 교체: 내 턴에 수를 두기 전, 턴당 한 번 (지휘 패널에서 길게 누르기로 부른다).</summary>
        public bool TrySwap(int x, int y)
        {
            string why = WhyCannotSwap(x, y);
            if (why != null)
            {
                ShowHint(why, 1.5f, HintStyle.Muted);
                return false;
            }
            SwapUsedThisTurn = true;
            SwapAvailabilityChanged?.Invoke(false);
            if (inputAdapter != null) inputAdapter.ClearSelection();
            StartCoroutine(BoardRoutine(x, y, false));
            return true;
        }

        /// <summary>개발자 도구용: 규칙과 상관없이 (x, y)의 내 기물(폰 제외)에 바로 탄다.</summary>
        public bool DebugForceBoard(int x, int y)
        {
            if (IsTransitioning) return false;
            Piece p = gameFlow.GetPiece(x, y);
            if (p.IsEmpty || p.Color != gameFlow.PlayerColor || p.Type == PieceType.Pawn) return false;
            if (IsSelecting) EndSelection();
            StartCoroutine(BoardRoutine(x, y, false));
            return true;
        }

        // ───────────────────────── 대국 시작 ─────────────────────────

        void HandleGameStarted()
        {
            // 새 판(재대결·이어하기·개발자 도구 포함): 이전 판의 탑승 상태를 버리고 처음부터
            StopAllCoroutines();
            ResetState();
            StartCoroutine(BeginGameRoutine());
        }

        /// <summary>
        /// 시작 대기 (IGameStartGate): 탑승할 기물을 고르고 올라탈 때까지 첫 턴을 미룬다 (기획 #4).
        /// 백이면 탄 뒤에 내 턴이, 흑이면 탄 뒤에 "상대 차례"와 상대의 첫 수가 나온다.
        /// </summary>
        public IEnumerator BeforeFirstTurn()
        {
            yield return null;   // HandleGameStarted가 한 프레임 뒤에 고르기를 시작한다
            while (isActiveAndEnabled && (!IsBoarded || IsTransitioning)) yield return null;
        }

        IEnumerator BeginGameRoutine()
        {
            // BoardView가 같은 이벤트에서 기물을 다시 만들므로 한 프레임 기다린다
            yield return null;
            if (placer != null) placer.PlaceInRoom(gameFlow.PlayerColor, Head);
            // 벽 가까이(플레이 영역 가장자리·밖)에서 시작해 판이 홀 벽에 걸리면 홀을 민다 (홀이 솟는 연출 직전이라 티 나지 않는다)
            var hall = FindAnyObjectByType<WizardChess.Environment.DungeonHall>();
            if (hall != null && hall.IsBuilt) hall.ContainBoard(Geometry);
            // 대기 공간에서 시작했으면 떠다니던 기물이 다 내려앉은 뒤에 고른다 (기획 #4 "기물이 다 놓이면 탑승 기물 선택")
            while (WizardChess.Lobby.LobbyPieces.IsArriving || WizardChess.Lobby.LobbyEnvironment.IsTransitioning) yield return null;
            BeginSelection(SelectReason.Initial, null);
        }

        void ResetState()
        {
            BoardGeometry.SetVisible(hiddenPiece, true);
            hiddenPiece = null;
            DestroyWeapon();
            IsBoarded = false;
            IsSelecting = false;
            IsTransitioning = false;
            RefitPending = false;
            SwapUsedThisTurn = false;
            BoardedX = BoardedY = -1;
            WasBoardedBeforeMove = false;
            PreMoveBoardedX = PreMoveBoardedY = -1;
            candidates.Clear();
            if (markers != null) markers.ClearAll();
            if (placer != null) placer.ShowCenterMarker(false);
            if (fader != null) fader.ClearImmediate();
            if (hint != null) hint.Hide();
            RestoreAdapter();
        }

        // ───────────────────────── 대국 끝 ─────────────────────────

        void HandleGameOver(GameResult result)
        {
            // 기권하면 BoardView가 기물을 모두 다시 만든다. 그러면 내가 탄 기물도 새로 보이게 되어
            // 발밑(=내 자리)에 기물이 생겨 몸과 겹친다. 다시 만든 뒤(다음 프레임)에 탄 기물을 다시 숨긴다.
            if (IsSelecting) EndSelection();
            if (IsBoarded) StartCoroutine(RehideBoardedPiece());
        }

        IEnumerator RehideBoardedPiece()
        {
            yield return null;
            if (!IsBoarded) yield break;
            var now = Geometry.FindPieceObject(BoardedX, BoardedY);
            if (now == null || now == hiddenPiece) yield break;
            hiddenPiece = now;
            BoardGeometry.SetVisible(hiddenPiece, false);
        }

        // ───────────────────────── 탑승 기물 고르기 ─────────────────────────

        /// <summary>실제 보드에서 탈 기물 고르기를 시작한다. 후보가 킹뿐이면 고르지 않고 킹에 탄다(기획 #2).</summary>
        /// <param name="excluded">후보에서 뺄 칸 (방금 잡힌 내 탑승 기물 칸. 보드에는 아직 남아 있다)</param>
        void BeginSelection(SelectReason reason, Vector2Int? excluded)
        {
            candidates.Clear();
            for (int x = 0; x < 8; x++)
                for (int y = 0; y < 8; y++)
                {
                    Piece p = gameFlow.GetPiece(x, y);
                    if (p.IsEmpty || p.Color != gameFlow.PlayerColor || p.Type == PieceType.Pawn) continue;
                    if (excluded.HasValue && excluded.Value == new Vector2Int(x, y)) continue;
                    candidates.Add(new Vector2Int(x, y));
                }
            if (candidates.Count == 0) return;   // 킹은 잡히지 않으므로 대국 중에는 일어나지 않는다
            CloseCommandPanel();   // 탑승 기물을 고르는 동안은 지휘하지 않는다

            CurrentSelectReason = reason;

            // 튜토리얼처럼 탈 기물이 정해져 있으면 고르지 않고 바로 탄다
            if (reason == SelectReason.Initial && ForcedInitialSquare.HasValue && candidates.Contains(ForcedInitialSquare.Value))
            {
                Vector2Int f = ForcedInitialSquare.Value;
                candidates.Clear();
                StartCoroutine(BoardRoutine(f.x, f.y, false));
                return;
            }

            if (candidates.Count == 1)
            {
                // 남은 게 킹뿐: 고르는 화면 없이 바로 탄다
                ShowHint("킹에 탑승합니다", 1.5f, HintStyle.Default);
                Vector2Int k = candidates[0];
                candidates.Clear();
                StartCoroutine(BoardRoutine(k.x, k.y, false));
                return;
            }

            IsSelecting = true;
            // 고르는 동안 지휘용 클릭 처리(기물 선택·이동)가 끼어들지 않게 잠시 끈다
            if (inputAdapter != null && inputAdapter.enabled)
            {
                inputAdapter.ClearSelection();
                inputAdapter.enabled = false;
                adapterDisabledByUs = true;
            }
            if (markers != null) markers.Set("candidates", candidates, MarkKind.Candidate);
            ShowHint(reason == SelectReason.Initial ? "탑승할 기물을 고르세요" : "탈 기물을 고르세요", 0f, HintStyle.Task);
            SelectionStarted?.Invoke(reason);
        }

        void EndSelection()
        {
            IsSelecting = false;
            if (markers != null)
            {
                markers.Clear("candidates");
                markers.Clear("hover");
                markers.ClearLabel("hover");
            }
            if (hint != null) hint.Hide();
            RestoreAdapter();
            SelectionEnded?.Invoke();
        }

        void RestoreAdapter()
        {
            if (adapterDisabledByUs && inputAdapter != null) inputAdapter.enabled = true;
            adapterDisabledByUs = false;
        }

        // ───────────────────────── 블링크 ─────────────────────────

        /// <summary>
        /// 블링크로 (x, y) 기물에 탄다: 어두워짐 → 새 칸이 발밑에 오도록 보드 이동, 무기 교체 → 밝아짐 → 진동(기획 #5).
        /// </summary>
        IEnumerator BoardRoutine(int x, int y, bool keepTransitioningFlag)
        {
            IsTransitioning = true;
            CloseCommandPanel();   // 기획 #5: 어두워질 때 지휘 패널이 열려 있으면 닫힌다
            Sound.Play(SoundIds.BlinkIn);   // FX-01-IN 어두워짐
            yield return fader.FadeOut(fadeOutTime);

            if (IsBoarded)
            {
                // 전에 타던 기물은 자기 칸에 다시 나타나 보통 기물이 된다
                BoardGeometry.SetVisible(hiddenPiece, true);
                DestroyWeapon();
            }

            IsBoarded = true;
            BoardedX = x;
            BoardedY = y;
            BoardedType = gameFlow.GetPiece(x, y).Type;

            if (placer != null && Head != null) placer.MoveSquareUnder(Head.position, x, y);
            hiddenPiece = Geometry.FindPieceObject(x, y);
            BoardGeometry.SetVisible(hiddenPiece, false);   // 탑승 중 내 기물 모델은 보이지 않는다
            SpawnWeapon(BoardedType);
            RefreshBoardedMark();

            yield return new WaitForSeconds(darkHoldTime);
            Sound.Play(SoundIds.BlinkOut);   // FX-01-OUT 밝아짐
            yield return fader.FadeIn(fadeInTime);
            if (!keepTransitioningFlag) IsTransitioning = false;

            PlayerHaptics.Pulse(true, PlayerHaptics.Weak, 0.06f);   // 블링크 도착: 오른손 약, 짧게
            Boarded?.Invoke(x, y);

            if (gameFlow.IsPlayerTurn) CheckRefit();
        }

        WizardChess.Command.CommandPanel commandPanel;

        /// <summary>블링크·잃음 페이드가 시작될 때 지휘 패널을 닫는다 (기획 #3·#4·#5). 패널이 없는 씬이면 아무 일도 없다.</summary>
        void CloseCommandPanel()
        {
            if (commandPanel == null) commandPanel = FindAnyObjectByType<WizardChess.Command.CommandPanel>();
            if (commandPanel != null && commandPanel.IsOpen) commandPanel.Close();
        }

        /// <summary>지휘 패널이 열려 있는지 (= 지휘 모드). 열려 있으면 본인 이동의 바닥 표시와 A 확인을 멈춘다 (기획 #3·#6).</summary>
        public bool IsCommandPanelOpen
        {
            get
            {
                if (commandPanel == null) commandPanel = FindAnyObjectByType<WizardChess.Command.CommandPanel>();
                return commandPanel != null && commandPanel.IsOpen;
            }
        }

        IEnumerator Blink(Action whileDark)
        {
            IsTransitioning = true;
            CloseCommandPanel();   // 기획 #5: 어두워질 때 지휘 패널이 열려 있으면 닫힌다
            Sound.Play(SoundIds.BlinkIn);   // FX-01-IN 어두워짐
            yield return fader.FadeOut(fadeOutTime);
            whileDark();
            yield return new WaitForSeconds(darkHoldTime);
            Sound.Play(SoundIds.BlinkOut);   // FX-01-OUT 밝아짐
            yield return fader.FadeIn(fadeInTime);
            IsTransitioning = false;
            PlayerHaptics.Pulse(true, PlayerHaptics.Weak, 0.06f);
        }

        void RefreshBoardedMark()
        {
            if (markers == null) return;
            if (IsBoarded) markers.Set("boarded", new Vector2Int(BoardedX, BoardedY), MarkKind.Boarded);
            else markers.Clear("boarded");
        }

        // ───────────────────────── 보드 맞추기 ─────────────────────────

        /// <summary>내 탑승 기물이 갈 수 있는 칸 중 플레이 영역 밖 칸이 있으면 보드 맞추기를 안내한다.</summary>
        void CheckRefit()
        {
            // 12-10 기획 변경: 보드가 방보다 커서 보드 맞추기는 쓰지 않는다 (순간이동으로 다닌다). 예전 방식일 때만
            if (!IsBoarded || placer == null || !placer.IsPlaced || !placer.FitToRoom) return;
            bool outside = false;
            foreach (Move m in gameFlow.GetLegalMovesFrom(BoardedX, BoardedY))
                if (!placer.IsSquareInside(m.ToX, m.ToY)) { outside = true; break; }

            RefitPending = outside;
            placer.ShowCenterMarker(outside);
            if (outside) ShowHint("보드 맞추기: 방 가운데 표시까지 걸어가세요", 0f, HintStyle.Task);
        }

        void Update()
        {
            UpdatePointerOrigin();
            if (!RefitPending || IsTransitioning || Head == null || placer == null) return;
            if (placer.Area.HorizontalDistanceToCenter(Head.position) > refitRadius) return;

            // 걸어가는 동안 보드는 움직이지 않고, 도착하면 깜빡이는 동안 보드를 영역 안으로 맞춘다
            RefitPending = false;
            StartCoroutine(Blink(() =>
            {
                placer.Recenter();
                placer.ShowCenterMarker(false);
            }));
            if (hint != null) hint.Hide();
        }

        // ───────────────────────── GameFlow 연동 ─────────────────────────

        void HandleMoveDecided(Move move)
        {
            WasBoardedBeforeMove = IsBoarded;
            PreMoveBoardedX = BoardedX;
            PreMoveBoardedY = BoardedY;
        }

        void HandleTurnStart(PieceColor side)
        {
            if (side != gameFlow.PlayerColor)
            {
                // 내가 흑이라 판의 첫 수가 상대 차례면 1초 더 길게 보여 준다 (기획 #8 "첫 수")
                ShowHint("상대 차례", gameFlow.PlayedMoves.Count == 0 ? 2.5f : 1.5f, HintStyle.Default);
                return;
            }

            SwapUsedThisTurn = false;
            SwapAvailabilityChanged?.Invoke(true);
            if (IsSelecting) return;   // 탈 기물을 고르는 중이면 그 안내를 유지

            if (gameFlow.IsInCheck(side))
            {
                ShowHint("체크!", 3f, HintStyle.Alert);
                PlayerHaptics.Both(PlayerHaptics.Medium, 0.08f);
                PlayerHaptics.Both(PlayerHaptics.Medium, 0.08f, 0.15f);
            }
            else ShowHint("내 차례", 1.5f, HintStyle.Default);

            CheckRefit();
        }

        /// <summary>
        /// 수 연출(IMovePresenter). 내 탑승 기물이 움직이면 따라가고, 잡히면 페이드 후 갈아타기 선택이 끝날 때까지 기다린다.
        /// </summary>
        public IEnumerator PresentMove(MoveInfo info)
        {
            if (!WasBoardedBeforeMove || !IsBoarded) yield break;
            int bx = PreMoveBoardedX, by = PreMoveBoardedY;

            // ── 내 탑승 기물이 잡힘 (기획 #8) ──
            if (info.IsCapture && info.CaptureX == bx && info.CaptureY == by)
            {
                yield return LostRoutine(info);
                yield break;
            }

            // ── 내 탑승 기물이 움직임 ──
            Move m = info.Move;
            int nx = bx, ny = by;
            if (m.FromX == bx && m.FromY == by)
            {
                nx = m.ToX;
                ny = m.ToY;
            }
            else if (m.IsCastle && m.FromY == by)
            {
                // 내가 룩이면 룩과 함께 블링크한다 (기획 #2)
                int rookFrom = m.ToX == 6 ? 7 : 0, rookTo = m.ToX == 6 ? 5 : 3;
                if (bx == rookFrom) nx = rookTo;
            }
            if (nx == bx && ny == by) yield break;

            BoardedX = nx;
            BoardedY = ny;
            RefreshBoardedMark();

            // 걸어서 둔 수면 이미 그 칸에 서 있다. 그 외(캐슬링 룩 등)는 블링크로 따라간다.
            BoardGeometry geo = Geometry;
            bool standingThere = Head != null && geo.TryWorldToSquare(Head.position, out int hx, out int hy) && hx == nx && hy == ny;
            if (!standingThere)
                yield return Blink(() => placer.MoveSquareUnder(Head.position, nx, ny));
        }

        /// <summary>
        /// 탑승 기물을 잃음: 강한 진동 → 0.5초 페이드 → 무기 없이 밝아짐 → "잃었습니다" → 갈아타기 선택.
        /// 고르기 전에는 내 턴이 시작되지 않는다(기획 #4) → 고를 때까지 이 연출이 GameFlow를 붙잡아 둔다.
        /// </summary>
        IEnumerator LostRoutine(MoveInfo info)
        {
            // 기획 #8: 잡는 기물이 내 앞까지 다가와 무기를 들 때까지 기다린다 (CaptureCinematic.LostAttack)
            yield return null;
            float waited = 0f;
            while (CaptureCinematic.LostAttackApproaching && waited < 4f) { waited += Time.deltaTime; yield return null; }
            if (waited <= 0f) yield return new WaitForSeconds(0.35f);   // 연출이 없는 씬

            // 맞는 순간 대신 화면을 어둡게 넘긴다: 짧고 묵직한 진동 (기획 #6·#8)
            PlayerHaptics.Both(PlayerHaptics.Strong, 0.25f);
            if (Head != null) Sound.PlayAt(SoundIds.Shatter, Head.position);   // 기획 #9: 잃었을 때는 있는 소리만

            IsTransitioning = true;
            CloseCommandPanel();   // 기획 #5: 어두워질 때 지휘 패널이 열려 있으면 닫힌다
            yield return fader.FadeOut(lostFadeTime);
            DestroyWeapon();
            hiddenPiece = null;   // 잡힌 기물은 BoardView가 지운다
            IsBoarded = false;
            BoardedX = BoardedY = -1;
            RefreshBoardedMark();
            BoardedPieceLost?.Invoke();
            ShowHint("탑승한 기물을 잃었습니다", 2f, HintStyle.Alert);
            yield return new WaitForSeconds(0.2f);
            yield return fader.FadeIn(fadeInTime);
            IsTransitioning = false;
            yield return new WaitForSeconds(2f);

            // 이 수로 대국이 끝나면(체크메이트 등) 고르지 않고 결과로 간다 (기획 #2 엣지 케이스)
            Board after = gameFlow.GetBoardSnapshot();
            after.MakeMove(info.Move);
            if (after.GetResult() != GameResult.Ongoing) yield break;

            BeginSelection(SelectReason.Lost, new Vector2Int(info.CaptureX, info.CaptureY));
            while (IsSelecting || IsTransitioning) yield return null;
        }

        // ───────────────────────── 무기 ─────────────────────────

        void SpawnWeapon(PieceType type)
        {
            DestroyWeapon();
            if (weaponHand == null) return;

            if (defaultWeaponMaterial == null) defaultWeaponMaterial = Resources.Load<Material>("WizardChess/BoardPrimitive");
            CurrentWeaponInfo = WeaponFactory.Create(type, WeaponPrefab(type, gameFlow != null ? gameFlow.PlayerColor : PieceColor.White), defaultWeaponMaterial);
            GameObject w = CurrentWeaponInfo.Root;
            // 손(컨트롤러)의 자식: 무기는 버튼을 누르지 않아도 늘 손에 있다 (기획 #6)
            w.transform.SetParent(weaponHand, false);
            CurrentWeapon = w;
            SetHandModelVisible(false);   // 컨트롤러 모양이 무기와 겹쳐 보이지 않게 (무기가 손을 대신한다)
            // 무기 룬도 기물과 같은 발광 색·번짐으로 (보드 밖이라 PieceGlow가 따로 챙기게 한다)
            WizardChess.Environment.PieceGlow.Include(w.transform);

            if (CurrentWeaponInfo.BowTop != null && CurrentWeaponInfo.BowBottom != null)
            {
                var bow = w.AddComponent<BowString>();
                bow.top = CurrentWeaponInfo.BowTop;
                bow.bottom = CurrentWeaponInfo.BowBottom;
                bow.detector = GetComponent<SwingGestureDetector>();
                // 당기는 동안 시위에 걸 화살 (내 진영)
                WeaponLibrary library = WeaponLibrary.Load();
                bow.arrowPrefab = library != null ? library.Arrow(gameFlow != null ? gameFlow.PlayerColor : PieceColor.White) : null;
            }

            // 무기는 포인터를 겸한다: 빛줄기가 무기 끝에서 나간다 (기획 #5)
            if (pointer == null) pointer = new WeaponPointer(weaponHand);
            pointer.AttachTo(CurrentWeaponInfo.Tip);
            pointerFromHand = false;   // 패널이 열려 있으면 다음 Update에서 손으로 옮긴다
        }

        // 무기를 쥔 동안 숨겨 둔 오른손 컨트롤러 모양 (컨트롤러 본체·찌르기 포인터 구). 레이저 선은 그대로 둔다
        readonly List<Renderer> hiddenHandModel = new List<Renderer>();

        void SetHandModelVisible(bool visible)
        {
            if (visible)
            {
                foreach (var r in hiddenHandModel) if (r != null) r.enabled = true;
                hiddenHandModel.Clear();
                return;
            }
            if (weaponHand == null) return;
            foreach (var r in weaponHand.GetComponentsInChildren<Renderer>(true))
            {
                if (r is LineRenderer || r is TrailRenderer) continue;                              // 레이저·궤적
                if (CurrentWeapon != null && r.transform.IsChildOf(CurrentWeapon.transform)) continue;   // 무기 자신
                if (!r.enabled) continue;
                r.enabled = false;
                hiddenHandModel.Add(r);
            }
        }

        void DestroyWeapon()
        {
            if (CurrentWeapon != null) Destroy(CurrentWeapon);
            CurrentWeapon = null;
            SetHandModelVisible(true);   // 무기가 없으면(탈 기물 고를 때) 컨트롤러 모양을 다시 보여 준다
            CurrentWeaponInfo = default;
            // 무기가 없으면 빈 손에서 포인터가 나간다 (갈아탈 기물 고를 때)
            if (pointer != null) pointer.AttachTo(null);
        }

        // ───────────────────────── 캡처 연출용 (CaptureCinematic) ─────────────────────────

        /// <summary>블링크: 어두워짐 → whileDark 실행 → 밝아짐 → 오른손 약한 진동. 입력은 막힌다(IsTransitioning).</summary>
        public IEnumerator BlinkRoutine(Action whileDark) => Blink(whileDark);

        /// <summary>기물 종류·진영에 맞는 무기를 하나 만든다(손에 붙이지 않음). 상대 기물의 공격 연출에 쓴다 (기획 #8).</summary>
        public WeaponInstance CreateWeapon(PieceType type, PieceColor color)
        {
            if (defaultWeaponMaterial == null) defaultWeaponMaterial = Resources.Load<Material>("WizardChess/BoardPrimitive");
            return WeaponFactory.Create(type, WeaponPrefab(type, color), defaultWeaponMaterial);
        }

        /// <summary>
        /// 무기 프리팹: 인스펙터 weapons 칸에 넣은 게 있으면 그것(진영 구분 없음), 없으면 WeaponLibrary의 진영별 무기.
        /// 둘 다 없으면 null → WeaponFactory가 도형 무기를 만든다.
        /// </summary>
        GameObject WeaponPrefab(PieceType type, PieceColor color)
        {
            GameObject prefab = weapons != null ? weapons.Get(type) : null;
            if (prefab != null) return prefab;
            WeaponLibrary library = WeaponLibrary.Load();
            return library != null ? library.Get(type, color) : null;
        }

        /// <summary>
        /// 포인터는 무기 끝에서 나가지만(기획 #5), 지휘 패널이 열려 있는 동안은 손에서 쏜다.
        /// 패널은 눈앞 0.8~1m(기획 #4)라 90cm 무기의 끝이 패널을 지나쳐 버려 레이가 패널에 닿지 않기 때문이다.
        /// </summary>
        void UpdatePointerOrigin()
        {
            if (pointer == null || CurrentWeaponInfo.Tip == null) return;
            bool fromHand = IsCommandPanelOpen;
            if (fromHand == pointerFromHand) return;
            pointerFromHand = fromHand;
            pointer.AttachTo(fromHand ? null : CurrentWeaponInfo.Tip);
        }

        /// <summary>
        /// 칸 순간이동 (12-10 기획 변경, 로드뷰처럼): 실제 보드의 칸을 트리거로 누르면 그 칸이 발밑에 오도록 블링크한다.
        /// 걸어간 것과 같아서 수가 아니고, 그 칸에서 A를 눌러야 확정된다. 바라보는 방향은 그대로.
        /// 내 턴에 탑승한 상태에서만 되고, 블링크·캡처 중에는 받지 않는다.
        /// </summary>
        public bool TryTeleportTo(int x, int y)
        {
            if (!IsBoarded || IsSelecting || IsTransitioning || CaptureCinematic.IsPlaying) return false;
            if (!gameFlow.IsPlayerTurn || Head == null || !Geometry.IsValid) return false;
            if (Geometry.TryWorldToSquare(Head.position, out int hx, out int hy) && hx == x && hy == y) return false;
            PlayerHaptics.Pulse(true, PlayerHaptics.Weak, 0.04f);
            StartCoroutine(Blink(() => MoveSquareUnderHead(x, y)));
            return true;
        }

        /// <summary>
        /// (블링크로 어두운 동안 부른다) 지휘로 잡을 때 잡는 기물로 갈아탄다. 교체 횟수에 세지 않는다(기획 #2).
        /// </summary>
        /// <param name="x">잡는 기물의 지금 칸 (수 반영 전)</param>
        /// <param name="pieceObject">그 기물 오브젝트 (연출 시작 때 찾아 둔 것)</param>
        public void SwitchBoardingNow(int x, int y, PieceType type, GameObject pieceObject)
        {
            BoardGeometry.SetVisible(hiddenPiece, true);   // 전에 타던 기물은 보통 기물로 돌아간다
            IsBoarded = true;
            BoardedX = x;
            BoardedY = y;
            BoardedType = type;
            hiddenPiece = pieceObject;
            BoardGeometry.SetVisible(hiddenPiece, false);
            SpawnWeapon(type);
            RefreshBoardedMark();
        }

        /// <summary>탑승 칸만 바꾼다 (수가 끝나 잡는 기물이 도착 칸으로 갔을 때).</summary>
        public void SetBoardedSquare(int x, int y)
        {
            BoardedX = x;
            BoardedY = y;
            RefreshBoardedMark();
        }

        /// <summary>(블링크로 어두운 동안 부른다) worldPoint가 내가 보는 방향 정면 distance(m)에 오게 한다 (큰 판이면 플레이어를, 예전 방식이면 보드를 옮긴다). 방향은 그대로.</summary>
        public void PlaceBoardSoPointIsAhead(Vector3 worldPoint, float distance)
        {
            if (Head == null || placer == null || !placer.Geometry.IsValid) return;
            Vector3 fwd = Vector3.ProjectOnPlane(Head.forward, Vector3.up);
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 want = Head.position + fwd * distance;
            Vector3 delta = want - worldPoint;
            delta.y = 0f;
            if (placer.MovesPlayer) placer.MovePlayerBy(-delta);   // 큰 판: 판은 두고 플레이어를 옮긴다
            else placer.Geometry.Board.position += delta;
        }

        Transform commandPanelCanvas;

        // 플레이어가 옮겨지면(블링크·스틱) 공중에 놓인 지휘 패널도 같은 만큼 따라온다 (패널은 열 때만 자리를 잡는다)
        void HandlePlayerShifted(Vector3 delta)
        {
            if (commandPanelCanvas == null)
            {
                var panel = FindAnyObjectByType<WizardChess.Command.CommandPanel>();
                if (panel != null) commandPanelCanvas = panel.transform.Find("CommandPanelCanvas");
            }
            if (commandPanelCanvas != null) commandPanelCanvas.position += delta;
        }

        /// <summary>(블링크로 어두운 동안 부른다) (x, y) 칸이 발밑에 오게 한다 (큰 판이면 플레이어를 옮긴다).</summary>
        public void MoveSquareUnderHead(int x, int y)
        {
            if (placer != null && Head != null) placer.MoveSquareUnder(Head.position, x, y);
        }

        /// <summary>오른손 포인터 (무기 끝). 캡처 동작 중에는 끈다.</summary>
        public WeaponPointer Pointer
        {
            get
            {
                if (pointer == null && weaponHand != null) pointer = new WeaponPointer(weaponHand);
                return pointer;
            }
        }

        // ───────────────────────── 유틸 ─────────────────────────

        void ShowHint(string message, float seconds, HintStyle style)
        {
            if (hint != null) hint.Show(message, seconds, style);
        }

        public static string KoreanName(PieceType t)
        {
            switch (t)
            {
                case PieceType.Pawn: return "폰";
                case PieceType.Knight: return "나이트";
                case PieceType.Bishop: return "비숍";
                case PieceType.Rook: return "룩";
                case PieceType.Queen: return "퀸";
                case PieceType.King: return "킹";
                default: return "";
            }
        }
    }
}
