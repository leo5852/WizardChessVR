using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using WizardChess.Core;

namespace WizardChess.Player
{
    /// <summary>
    /// 기물 탑승: 플레이어를 체스 기물 크기로 줄여서 그 기물이 서 있는 칸에 세운다.
    /// </summary>
    /// <remarks>
    /// <para><b>방식</b>: 보드를 키우는 대신 XR Origin을 축소한다. 칸이 0.1m이면 XR Origin을 0.1배로 줄이고,
    /// 그러면 실제로 1m 걸을 때 보드 위에서 정확히 한 칸을 간다. BoardView는 전혀 건드리지 않는다.</para>
    /// <para><b>탑승 순서</b>: 블링크로 어둡게 → 이동 기능 끄기 → 축소 → 상대 진영 바라보기 → 머리를 칸 중앙에 → 내 기물 숨기기 → 무기 쥐기 → 밝게</para>
    /// <para><b>내 기물이 움직이면</b>: IMovePresenter로 등록해 두고, 내 기물이 다른 칸으로 가면 머리를 새 칸에 맞춘다.
    /// 걸어서 도착했으면 거의 그대로 두고, 레이저로 멀리 갔으면 블링크로 옮긴다.</para>
    /// <para><b>내 기물이 잡히면</b>: 자동으로 하차하고 BoardedPieceLost를 쏜다. 다른 기물을 골라 다시 탑승하면 된다(기물 교체).</para>
    /// </remarks>
    public class PlayerBoarding : MonoBehaviour, IMovePresenter
    {
        // ───────────────────────── 설정 ─────────────────────────

        [Header("연결 (비워두면 씬에서 자동으로 찾음)")]
        [SerializeField] GameFlow gameFlow;
        [SerializeField] BoardView boardView;
        [SerializeField] BoardInputAdapter inputAdapter;
        [SerializeField] XROrigin xrOrigin;
        [Tooltip("무기를 쥘 손. 비워두면 XR Origin 아래 'Right Controller'")]
        [SerializeField] Transform weaponHand;
        [SerializeField] PlayerHint hint;

        [Header("1인칭 스케일")]
        [Tooltip("실제로 몇 m 걸으면 한 칸을 가는지. 1이면 실제 1m = 한 칸")]
        [SerializeField] float realMetersPerSquare = 1f;
        [Tooltip("블링크(어두워졌다 밝아지는) 시간, 초")]
        [SerializeField] float fadeDuration = 0.2f;
        [Tooltip("탑승 중 카메라 near clip (실제 공간 기준 m). 몸이 작아져도 무기가 눈앞에서 잘리지 않게 한다")]
        [SerializeField] float boardedNearClip = 0.01f;
        [Tooltip("내 기물이 움직인 뒤 머리가 새 칸 중앙에서 이만큼(칸 한 변=1) 넘게 떨어져 있으면 블링크로 중앙에 맞춘다")]
        [SerializeField] float recenterThreshold = 0.35f;

        [Header("무기")]
        [SerializeField] PieceWeaponSet weapons = new PieceWeaponSet();
        [Tooltip("임시 도형 무기에 쓸 머티리얼. 비워두면 Resources/WizardChess/BoardPrimitive")]
        [SerializeField] Material defaultWeaponMaterial;

        [Header("기타")]
        [SerializeField] bool unboardOnGameOver = true;

        // ───────────────────────── 상태 ─────────────────────────

        /// <summary>기물에 타고 있는지</summary>
        public bool IsBoarded { get; private set; }
        /// <summary>탄 기물이 있는 칸 x (0=a)</summary>
        public int BoardedX { get; private set; } = -1;
        /// <summary>탄 기물이 있는 칸 y (0=1)</summary>
        public int BoardedY { get; private set; } = -1;
        /// <summary>탄 기물 종류</summary>
        public PieceType BoardedType { get; private set; }
        /// <summary>블링크로 시점을 옮기는 중인지. 이때는 입력을 받지 않는다.</summary>
        public bool IsTransitioning { get; private set; }

        /// <summary>OnMoveDecided 시점(연출 전)에 타고 있던 칸. 연출 코드가 "내 기물이 둔 수인가"를 판단할 때 쓴다.</summary>
        public bool WasBoardedBeforeMove { get; private set; }
        public int PreMoveBoardedX { get; private set; } = -1;
        public int PreMoveBoardedY { get; private set; } = -1;

        public GameFlow Flow => gameFlow;
        public XROrigin Origin => xrOrigin;
        public Transform OriginRoot => xrOrigin == null ? null : (xrOrigin.Origin != null ? xrOrigin.Origin.transform : xrOrigin.transform);
        public Transform Head => xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera.transform : null;
        public Transform WeaponHand => weaponHand;
        public PlayerHint Hint => hint;
        public GameObject CurrentWeapon { get; private set; }

        /// <summary>보드 좌표 계산기. BoardView가 칸을 만들기 전에는 IsValid가 false.</summary>
        public BoardGeometry Geometry
        {
            get
            {
                if (geometry == null || !geometry.IsValid) geometry = new BoardGeometry(boardView);
                return geometry;
            }
        }

        /// <summary>탑승 완료. 인자는 칸 x, y.</summary>
        public event Action<int, int> Boarded;
        /// <summary>하차 완료</summary>
        public event Action Unboarded;
        /// <summary>탄 기물이 잡혀서 강제로 내렸음</summary>
        public event Action BoardedPieceLost;

        BoardGeometry geometry;
        ScreenFader fader;
        GameObject hiddenPiece;

        // 탑승 전 리그 상태 (하차할 때 그대로 되돌린다)
        Vector3 savedPosition;
        Quaternion savedRotation;
        Vector3 savedScale;
        float savedNearClip;
        readonly List<Behaviour> disabledBehaviours = new List<Behaviour>();
        readonly List<(LineRenderer line, float width)> scaledLines = new List<(LineRenderer, float)>();
        CharacterController characterController;
        bool characterControllerWasEnabled;

        // ───────────────────────── 초기화 ─────────────────────────

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            if (gameFlow == null) return;
            gameFlow.AddPresenter(this);
            gameFlow.OnTurnStart += HandleTurnStart;
            gameFlow.OnMoveDecided += HandleMoveDecided;
            gameFlow.OnGameOver += HandleGameOver;
        }

        void OnDisable()
        {
            if (gameFlow != null)
            {
                gameFlow.RemovePresenter(this);
                gameFlow.OnTurnStart -= HandleTurnStart;
                gameFlow.OnMoveDecided -= HandleMoveDecided;
                gameFlow.OnGameOver -= HandleGameOver;
            }
            // 탑승한 채로 꺼지면 플레이어가 작은 몸으로 남지 않게 바로 되돌린다
            if (IsBoarded) RestoreRig();
        }

        void ResolveReferences()
        {
            if (gameFlow == null) gameFlow = FindAnyObjectByType<GameFlow>();
            if (boardView == null) boardView = FindAnyObjectByType<BoardView>();
            if (inputAdapter == null) inputAdapter = FindAnyObjectByType<BoardInputAdapter>();
            if (xrOrigin == null) xrOrigin = FindAnyObjectByType<XROrigin>();
            if (hint == null) hint = GetComponent<PlayerHint>();
            if (weaponHand == null && xrOrigin != null) weaponHand = BoardGeometry.FindDeepChild(xrOrigin.transform, "Right Controller");
            if (fader == null && Head != null)
            {
                fader = Head.GetComponent<ScreenFader>();
                if (fader == null) fader = Head.gameObject.AddComponent<ScreenFader>();
            }
        }

        // ───────────────────────── 공개 API ─────────────────────────

        /// <summary>(x, y) 기물에 탈 수 없는 이유. 탈 수 있으면 null.</summary>
        public string WhyCannotBoard(int x, int y)
        {
            if (gameFlow == null || xrOrigin == null) return "GameFlow나 XR Origin을 찾지 못했어요";
            if (fader == null) ResolveReferences();
            if (fader == null) return "XR Origin의 카메라를 찾지 못했어요";
            if (IsTransitioning) return "시점 이동 중이에요";
            if (gameFlow.IsGameOver) return "게임이 끝났어요";
            if (gameFlow.IsBusy) return "상대 차례가 끝난 뒤에 탈 수 있어요";
            if (!Geometry.IsValid) return "보드가 아직 준비되지 않았어요";
            if (x < 0 || x > 7 || y < 0 || y > 7) return "보드 밖이에요";
            Piece p = gameFlow.GetPiece(x, y);
            if (p.IsEmpty || p.Color != gameFlow.PlayerColor) return "내 기물만 탈 수 있어요";
            if (p.Type == PieceType.Pawn) return "폰은 탈 수 없어요";
            if (IsBoarded && BoardedX == x && BoardedY == y) return "이미 타고 있어요";
            return null;
        }

        /// <summary>(x, y)의 내 기물에 탄다. 이미 다른 기물에 타고 있으면 갈아탄다.</summary>
        public bool TryBoard(int x, int y)
        {
            string reason = WhyCannotBoard(x, y);
            if (reason != null)
            {
                if (hint != null) hint.Show(reason, 2f);
                return false;
            }
            StartCoroutine(BoardRoutine(x, y));
            return true;
        }

        /// <summary>
        /// 블링크 없이 즉시 내려서 처음 상태로 돌린다. 개발자 도구가 판을 통째로 바꿀 때 쓴다.
        /// </summary>
        public void ResetImmediate()
        {
            StopAllCoroutines();
            if (IsBoarded) RestoreRig();
            IsTransitioning = false;
            WasBoardedBeforeMove = false;
            PreMoveBoardedX = PreMoveBoardedY = -1;
            if (fader != null) fader.ClearImmediate();
            if (hint != null) hint.Hide();
        }

        /// <summary>내려서 원래 자리(지휘 위치)로 돌아간다.</summary>
        public void Unboard()
        {
            if (!IsBoarded || IsTransitioning) return;
            StartCoroutine(UnboardRoutine());
        }

        // ───────────────────────── 탑승 / 하차 ─────────────────────────

        IEnumerator BoardRoutine(int x, int y)
        {
            IsTransitioning = true;
            yield return fader.FadeOut(fadeDuration);

            if (!IsBoarded)
            {
                SaveAndFreezeRig();
            }
            else
            {
                // 기물 교체: 이전 기물을 다시 보이게 하고 무기를 내려놓는다
                BoardGeometry.SetVisible(hiddenPiece, true);
                DestroyWeapon();
            }

            IsBoarded = true;
            BoardedX = x;
            BoardedY = y;
            BoardedType = gameFlow.GetPiece(x, y).Type;

            ApplyBoardedScale();
            FaceOpponent();
            PlaceHeadOnSquare(x, y);

            hiddenPiece = Geometry.FindPieceObject(x, y);
            BoardGeometry.SetVisible(hiddenPiece, false);   // 내 몸 안에 기물 모델이 겹쳐 보이지 않게
            SpawnWeapon(BoardedType);

            yield return fader.FadeIn(fadeDuration);
            IsTransitioning = false;

            PlayerHaptics.Both(0.3f, 0.1f);
            if (hint != null)
                hint.Show(KoreanName(BoardedType) + " 탑승 · 걸어서 이동, 먼 칸은 레이저 · B: 내리기", 4f);
            SelectBoardedIfMyTurn();
            Boarded?.Invoke(x, y);
        }

        IEnumerator UnboardRoutine()
        {
            IsTransitioning = true;
            yield return fader.FadeOut(fadeDuration);
            RestoreRig();
            yield return fader.FadeIn(fadeDuration);
            IsTransitioning = false;
            Unboarded?.Invoke();
        }

        void SaveAndFreezeRig()
        {
            Transform root = OriginRoot;
            savedPosition = root.position;
            savedRotation = root.rotation;
            savedScale = root.localScale;
            savedNearClip = xrOrigin.Camera.nearClipPlane;

            // 스틱 이동·회전·텔레포트·중력·점프 등은 칸 단위 이동과 충돌하므로 탑승 중에는 끈다
            disabledBehaviours.Clear();
            foreach (var p in FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None)) Disable(p);
            foreach (var b in FindObjectsByType<XRBodyTransformer>(FindObjectsSortMode.None)) Disable(b);

            // 보드는 공중(테이블 높이)에 있고 칸 큐브에 콜라이더가 있어서, 몸 충돌체가 있으면 밀리거나 떨어질 수 있다
            characterController = root.GetComponentInChildren<CharacterController>();
            if (characterController != null)
            {
                characterControllerWasEnabled = characterController.enabled;
                characterController.enabled = false;
            }
        }

        void Disable(Behaviour b)
        {
            if (b == null || !b.enabled) return;
            b.enabled = false;
            disabledBehaviours.Add(b);
        }

        void RestoreRig()
        {
            BoardGeometry.SetVisible(hiddenPiece, true);
            hiddenPiece = null;
            DestroyWeapon();

            Transform root = OriginRoot;
            if (root != null)
            {
                root.localScale = savedScale;
                root.SetPositionAndRotation(savedPosition, savedRotation);
            }
            if (xrOrigin != null && xrOrigin.Camera != null) xrOrigin.Camera.nearClipPlane = savedNearClip;
            foreach (var (line, width) in scaledLines) if (line != null) line.widthMultiplier = width;
            scaledLines.Clear();

            if (characterController != null) characterController.enabled = characterControllerWasEnabled;
            foreach (var b in disabledBehaviours) if (b != null) b.enabled = true;
            disabledBehaviours.Clear();

            IsBoarded = false;
            BoardedX = BoardedY = -1;
        }

        void ApplyBoardedScale()
        {
            float s = Geometry.SquareSizeWorld / Mathf.Max(0.01f, realMetersPerSquare);
            OriginRoot.localScale = savedScale * s;
            // near clip은 월드 단위라 몸이 작아져도 자동으로 줄지 않는다
            xrOrigin.Camera.nearClipPlane = boardedNearClip * s;

            // 레이저 선 굵기도 월드 단위라, 줄이지 않으면 작아진 눈에는 10배 굵게 보인다.
            // 기물 교체 때 다시 불려도 두 번 줄이지 않도록 처음 한 번만 한다.
            if (scaledLines.Count > 0) return;
            foreach (var line in OriginRoot.GetComponentsInChildren<LineRenderer>(true))
            {
                scaledLines.Add((line, line.widthMultiplier));
                line.widthMultiplier *= s;
            }
        }

        /// <summary>상대 진영을 바라보게 돌린다 (백이면 보드 +Z, 흑이면 -Z).</summary>
        void FaceOpponent()
        {
            Vector3 forward = Geometry.Forward * (gameFlow.PlayerColor == PieceColor.White ? 1f : -1f);
            xrOrigin.MatchOriginUpCameraForward(Geometry.Up, forward);
        }

        /// <summary>
        /// 머리(카메라)가 칸 중앙 위에 오고 발이 보드 면에 닿도록 XR Origin을 옮긴다.
        /// </summary>
        /// <remarks>XR Origin 원점이 아니라 머리를 기준으로 맞춘다. 플레이어가 방 한가운데 서 있지 않아도 정확히 칸 위에 선다.</remarks>
        public void PlaceHeadOnSquare(int x, int y)
        {
            Transform root = OriginRoot;
            Vector3 up = Geometry.Up;
            Vector3 target = Geometry.SquareTopWorld(x, y);

            Vector3 horizontal = Vector3.ProjectOnPlane(target - Head.position, up);
            root.position += horizontal;
            float height = Vector3.Dot(target - root.position, up);
            root.position += up * height;
        }

        // ───────────────────────── 무기 ─────────────────────────

        void SpawnWeapon(PieceType type)
        {
            DestroyWeapon();
            if (weaponHand == null) return;

            GameObject prefab = weapons != null ? weapons.Get(type) : null;
            GameObject w;
            if (prefab != null)
            {
                w = Instantiate(prefab, weaponHand, false);
                StripPhysics(w);
            }
            else
            {
                w = BuildPlaceholderWeapon(type);
                w.transform.SetParent(weaponHand, false);
            }
            // 손(컨트롤러)의 자식이라 XR Origin과 같이 축소된다. 프리팹은 실제 크기(m)로 만들면 된다.
            w.name = "Weapon_" + type;
            CurrentWeapon = w;
        }

        void DestroyWeapon()
        {
            if (CurrentWeapon != null) Destroy(CurrentWeapon);
            CurrentWeapon = null;
        }

        static void StripPhysics(GameObject go)
        {
            foreach (var i in go.GetComponentsInChildren<XRBaseInteractable>(true)) Destroy(i);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            // 콜라이더가 남으면 내 레이저가 무기에 막힌다
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        }

        /// <summary>무기 모델이 오기 전까지 쓰는 도형 무기. 길이 단위는 실제 m.</summary>
        GameObject BuildPlaceholderWeapon(PieceType type)
        {
            var root = new GameObject("Weapon");
            Color metal = new Color(0.78f, 0.8f, 0.85f);
            Color wood = new Color(0.45f, 0.3f, 0.18f);
            Color gold = new Color(0.95f, 0.78f, 0.3f);

            switch (type)
            {
                case PieceType.Knight:   // 창: 찌르기
                    Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.45f), new Vector3(0.03f, 0.6f, 0.03f), true, wood);
                    Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 1.1f), new Vector3(0.05f, 0.05f, 0.16f), false, metal);
                    break;
                case PieceType.Rook:     // 망치: 내려치기
                    Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.25f), new Vector3(0.035f, 0.3f, 0.035f), true, wood);
                    Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0.58f), new Vector3(0.22f, 0.14f, 0.14f), false, metal);
                    break;
                case PieceType.Bishop:   // 지팡이: 휘두르기
                    Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.35f), new Vector3(0.03f, 0.55f, 0.03f), true, wood);
                    Part(root, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.93f), new Vector3(0.1f, 0.1f, 0.1f), false, new Color(0.5f, 0.7f, 1f));
                    break;
                default:                 // 퀸·킹: 검, 베기
                    Color trim = type == PieceType.King ? gold : metal;
                    Part(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.035f, 0.09f, 0.035f), true, wood);
                    Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0.1f), new Vector3(0.2f, 0.03f, 0.04f), false, trim);
                    Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0.52f), new Vector3(0.06f, 0.012f, 0.8f), false, metal);
                    break;
            }
            return root;
        }

        void Part(GameObject root, PrimitiveType shape, Vector3 position, Vector3 scale, bool alongZ, Color color)
        {
            var go = GameObject.CreatePrimitive(shape);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = position;
            // 실린더는 기본이 세로(Y)라 앞(Z)으로 눕힌다
            go.transform.localRotation = alongZ ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            go.transform.localScale = scale;

            var r = go.GetComponent<Renderer>();
            if (defaultWeaponMaterial == null) defaultWeaponMaterial = Resources.Load<Material>("WizardChess/BoardPrimitive");
            if (defaultWeaponMaterial != null) r.sharedMaterial = defaultWeaponMaterial;
            r.material.color = color;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ───────────────────────── GameFlow 연동 ─────────────────────────

        void HandleMoveDecided(Move move)
        {
            // 연출이 시작되기 전 상태를 남겨 둔다. 연출끼리는 동시에 돌기 때문에 이 값을 기준으로 판단해야 순서가 꼬이지 않는다.
            WasBoardedBeforeMove = IsBoarded;
            PreMoveBoardedX = BoardedX;
            PreMoveBoardedY = BoardedY;
        }

        void HandleTurnStart(PieceColor side)
        {
            if (side == gameFlow.PlayerColor) SelectBoardedIfMyTurn();
        }

        /// <summary>
        /// 내 차례에 탄 기물을 선택 상태로 만든다. 갈 수 있는 칸이 초록색으로 보이고,
        /// 레이저로 초록 칸을 누르면 BoardInputAdapter가 그대로 수를 낸다(먼 칸 이동 = 대체 입력).
        /// </summary>
        void SelectBoardedIfMyTurn()
        {
            if (!IsBoarded || IsTransitioning || inputAdapter == null || !gameFlow.IsPlayerTurn) return;
            inputAdapter.Select(BoardedX, BoardedY);
        }

        void HandleGameOver(GameResult result)
        {
            if (unboardOnGameOver && IsBoarded) StartCoroutine(UnboardAfter(2f));
        }

        IEnumerator UnboardAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            while (IsTransitioning) yield return null;
            if (IsBoarded) yield return UnboardRoutine();
        }

        /// <summary>
        /// 수 연출(IMovePresenter). 내 기물이 움직이면 시점을 따라가고, 내 기물이 잡히면 내린다.
        /// </summary>
        public IEnumerator PresentMove(MoveInfo info)
        {
            if (!WasBoardedBeforeMove || !IsBoarded) yield break;

            int bx = PreMoveBoardedX, by = PreMoveBoardedY;

            // 내 기물이 잡힘 → 공격자가 도착하는 걸 잠깐 보여준 뒤 하차
            if (info.IsCapture && info.CaptureX == bx && info.CaptureY == by)
            {
                PlayerHaptics.Both(0.8f, 0.3f);
                yield return new WaitForSeconds(0.35f);
                while (IsTransitioning) yield return null;
                yield return UnboardRoutine();
                if (hint != null) hint.Show("기물이 잡혔어요! 다른 기물을 레이저로 고르고 A로 탑승하세요", 4f);
                BoardedPieceLost?.Invoke();
                yield break;
            }

            // 내 기물의 새 칸 계산 (캐슬링이면 룩도 움직인다)
            Move m = info.Move;
            int nx = bx, ny = by;
            if (m.FromX == bx && m.FromY == by)
            {
                nx = m.ToX;
                ny = m.ToY;
            }
            else if (m.IsCastle && m.FromY == by)
            {
                int rookFrom = m.ToX == 6 ? 7 : 0, rookTo = m.ToX == 6 ? 5 : 3;
                if (bx == rookFrom) nx = rookTo;
            }
            if (nx == bx && ny == by) yield break;

            BoardedX = nx;
            BoardedY = ny;

            // 걸어서 이미 그 칸에 서 있으면 그대로 둔다. 레이저로 멀리 갔으면 블링크로 옮긴다.
            if (Geometry.OffsetFromCenterInSquares(Head.position, nx, ny) > recenterThreshold)
            {
                IsTransitioning = true;
                yield return fader.FadeOut(fadeDuration);
                PlaceHeadOnSquare(nx, ny);
                yield return fader.FadeIn(fadeDuration);
                IsTransitioning = false;
            }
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
